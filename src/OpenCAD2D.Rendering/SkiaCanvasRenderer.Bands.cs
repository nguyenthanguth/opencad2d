using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using GeometryHelper;
using SkiaSharp;

namespace OpenCAD2D.Wpf
{
    public sealed partial class SkiaCanvasRenderer
    {
        /// <summary>The most bands a scene is cut into, and so threads that draw it.</summary>
        private const int MostBands = 8;

        /// <summary>The fewest rows of the picture a band has: a band of fewer would spend its time starting.</summary>
        private const int LeastBandRows = 48;

        /// <summary>The fewest items a frame shows for it to be drawn in bands: below it one thread is as fast as several.</summary>
        private const double LeastBandedItems = 2500.0;

        /// <summary>The items a frame shows for each band it is drawn in, up to <see cref="MostBands"/>.</summary>
        private const double ItemsPerBand = 600.0;

        /// <summary>The renderers of the bands after the first, made as a frame needs them and kept: each holds the typefaces of its own.</summary>
        private readonly List<SkiaCanvasRenderer> _bandHelpers = new List<SkiaCanvasRenderer>();

        /// <summary>Whether this renderer draws one band of a scene: its canvas is clipped to the band's rows and items that cannot reach them are left out.</summary>
        private bool _banded;

        /// <summary>The pick indexes of the spaces a scene draws, as they were when its bands started; null when no scene is drawn in bands.</summary>
        private Dictionary<CadSpace, PickIndex> _bandIndexes;

        /// <summary>
        /// Gets or sets how many bands <see cref="RenderSceneBanded"/> cuts the picture into: nought, the default, lets it choose
        /// by what the frame shows and the processors there are; 1 draws on the calling thread alone, as <see cref="RenderScene"/>
        /// does; a larger number is that many (never more than the picture has rows). A test sets it to compare the two.
        /// </summary>
        internal int ForceBands { get; set; }

        /// <summary>Gets how many bands the scene last drawn by <see cref="RenderSceneBanded"/> was drawn in: 1 where it was drawn by one thread, as a band that failed leaves it.</summary>
        internal int LastBands { get; private set; } = 1;

        /// <summary>
        /// The most a text's letters are slanted for a band to know where they reach, in radians (about 86 degrees): the lean of
        /// a letter is its height times the tangent of the slant, which has no end towards 90 degrees, and a text slanted
        /// further is drawn by every band.
        /// </summary>
        private const double MostOblique = 1.5;

        /// <summary>The texts of a display list and the boxes of their letters: the items a band must look at whatever the pick index says of their boxes.</summary>
        private static readonly ConditionalWeakTable<DisplayList2, TextInks> TextsOf =
            new ConditionalWeakTable<DisplayList2, TextInks>();

        /// <summary>
        /// How many bands a frame is drawn in: one for a frame that shows few items, where the threads would cost more than they
        /// save, and up to 8 (never more than the processors, nor one to each 48 rows) for one that shows many. What the frame
        /// shows is guessed from the items of the space and the share of its box the view covers, so that the answer depends on
        /// the drawing, the view and the machine, never on timing.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="space">The space drawn.</param>
        /// <param name="view">The view.</param>
        /// <param name="height">The rows of the picture.</param>
        /// <returns>The number of bands, at least 1.</returns>
        internal int BandsFor(CadDocument document, CadSpace space, CadView view, int height)
        {
            if (ForceBands > 0)
            {
                return Math.Max(1, Math.Min(ForceBands, height));
            }

            int most = Math.Min(MostBands, Math.Min(Environment.ProcessorCount, height / LeastBandRows));

            if (most < 2)
            {
                return 1;
            }

            DisplayList2 list = document.GetDisplay(space);
            double items = list.Items.Count;

            if (!space.IsModel)
            {
                // A layout's viewports draw model space.
                items += document.GetDisplay(document.ModelSpace).Items.Count;
            }

            DisplayBox all = list.Bounds;
            DisplayBox seen = view.VisibleBox;

            if (!all.IsEmpty && all.Width > 0.0 && all.Height > 0.0)
            {
                double w = Math.Max(0.0, Math.Min(all.MaxX, seen.MaxX) - Math.Max(all.MinX, seen.MinX));
                double h = Math.Max(0.0, Math.Min(all.MaxY, seen.MaxY) - Math.Max(all.MinY, seen.MinY));
                items *= w * h / (all.Width * all.Height);
            }

            return items < LeastBandedItems ? 1 : (int)Math.Max(1.0, Math.Min(most, Math.Floor(items / ItemsPerBand)));
        }

        /// <summary>
        /// Draws a space as <see cref="RenderScene"/> does into the pixels of a picture, in as many bands of rows as
        /// <see cref="BandsFor"/> says, each on a thread of its own. Every band is drawn on the whole picture's pixels with the
        /// canvas clipped to its rows, so that each pixel is drawn by one thread and by the same strokes, in the order of the
        /// drawing, as it would be alone. The picture is the one a single thread draws but for the items a band's edge cuts, which
        /// Skia clips and may shade or round in another way: they come out a shade or a pixel different, 0.0 to 0.8 per cent of the
        /// pixels of a busy frame (none by more than half the range of a colour, 101 of 255 at the most measured), the same on every run for the
        /// frame and the band count, and not the same for another band count, the seams lying elsewhere. A band looks at the
        /// items whose boxes, grown by the reach of a stroke, can touch its rows, and at each text whose letters may (a text's
        /// letters are not held by its box: they reach below the baseline and lean over with the slant). What the bands share is
        /// made before they start (the display list and pick index of the space, and of model space for a layout), and a band that
        /// fails stops the picture being made in bands: it is drawn again by this thread alone.
        /// </summary>
        /// <param name="info">The size and format of the picture.</param>
        /// <param name="pixels">The address of its pixels.</param>
        /// <param name="rowBytes">The bytes from one row to the next.</param>
        /// <param name="document">The document.</param>
        /// <param name="space">The space to draw.</param>
        /// <param name="view">What part of it is shown and at what zoom.</param>
        /// <param name="options">How to draw it.</param>
        internal void RenderSceneBanded(
            SKImageInfo info,
            IntPtr pixels,
            int rowBytes,
            CadDocument document,
            CadSpace space,
            CadView view,
            CanvasOptions options
        )
        {
            options = options ?? new CanvasOptions();
            int bands = BandsFor(document, space, view, info.Height);

            // The renderers of the bands this frame does not use have no frame of their own: their pictures' passes go on, so that
            // none holds the pictures of an earlier frame pinned past the cache's cap.
            for (int k = Math.Max(0, bands - 1); k < _bandHelpers.Count; k++)
            {
                CadImageCache.BeginPass(_bandHelpers[k]._scene);
            }

            if (bands > 1 && DrawBands(bands, info, pixels, rowBytes, document, space, view, options))
            {
                LastBands = bands;
                return;
            }

            LastBands = 1;

            using (SKSurface surface = SKSurface.Create(info, pixels, rowBytes))
            {
                RenderScene(surface.Canvas, document, space, view, options);
                surface.Canvas.Flush();
            }
        }

        /// <summary>The picture drawn in bands; false, with the picture in an unknown state, where a band failed.</summary>
        private bool DrawBands(
            int bands,
            SKImageInfo info,
            IntPtr pixels,
            int rowBytes,
            CadDocument document,
            CadSpace space,
            CadView view,
            CanvasOptions options
        )
        {
            // What is made on first use and kept (the display lists, the pick indexes, the paper of a layout) is made here, on this
            // thread: a band only reads it, the indexes from this snapshot.
            _ = space.PaperBounds;
            var indexes = new Dictionary<CadSpace, PickIndex> { [space] = document.GetPickIndex(space) };
            TextsOf.GetValue(indexes[space].List, MakeTexts);

            if (!space.IsModel)
            {
                // The viewports of a layout draw model space (the Block Editor's space, like model space's, has none).
                indexes[document.ModelSpace] = document.GetPickIndex(document.ModelSpace);
                TextsOf.GetValue(indexes[document.ModelSpace].List, MakeTexts);
            }

            while (_bandHelpers.Count < bands - 1)
            {
                _bandHelpers.Add(new SkiaCanvasRenderer());
            }

            Exception failure = null;
            var threads = new List<Thread>(bands - 1);
            _bandIndexes = indexes;

            try
            {
                // Band k is rows from k * height / bands to (k + 1) * height / bands: a whole number of rows each, none left over.
                for (int k = 1; k < bands && failure == null; k++)
                {
                    SkiaCanvasRenderer renderer = _bandHelpers[k - 1];
                    renderer.LazyImages = LazyImages;
                    renderer._bandIndexes = indexes;
                    int top = (int)((long)k * info.Height / bands);
                    int bottom = (int)((long)(k + 1) * info.Height / bands);
                    var thread = new Thread(() =>
                    {
                        try
                        {
                            renderer.DrawBand(info, pixels, rowBytes, document, space, view, options, top, bottom);
                        }
                        catch (Exception ex)
                        {
                            Interlocked.CompareExchange(ref failure, ex, null);
                        }
                        finally
                        {
                            ReleaseChainPath();
                        }
                    })
                    {
                        IsBackground = true,
                    };

                    try
                    {
                        thread.Start();
                        threads.Add(thread);
                    }
                    catch (Exception ex)
                    {
                        // No thread to be had (out of memory): the picture is made by this one.
                        Interlocked.CompareExchange(ref failure, ex, null);
                    }
                }

                try
                {
                    DrawBand(info, pixels, rowBytes, document, space, view, options, 0, info.Height / bands);
                }
                catch (Exception ex)
                {
                    Interlocked.CompareExchange(ref failure, ex, null);
                }
            }
            finally
            {
                // Every thread started is waited for, whatever happened: none is left drawing on pixels that are drawn again.
                foreach (Thread thread in threads)
                {
                    thread.Join();
                }

                _bandIndexes = null;

                foreach (SkiaCanvasRenderer helper in _bandHelpers)
                {
                    helper._bandIndexes = null;
                }
            }

            if (failure != null)
            {
                GeometryHelperLog.Warn(
                    "SkiaCanvasRenderer: a band of the scene failed; drawing it on one thread.",
                    failure
                );
                return false;
            }

            return true;
        }

        /// <summary>One band of a picture: the rows from <paramref name="top"/> to <paramref name="bottom"/> of the whole picture's pixels.</summary>
        private void DrawBand(
            SKImageInfo info,
            IntPtr pixels,
            int rowBytes,
            CadDocument document,
            CadSpace space,
            CadView view,
            CanvasOptions options,
            int top,
            int bottom
        )
        {
            using (SKSurface surface = SKSurface.Create(info, pixels, rowBytes))
            {
                SKCanvas canvas = surface.Canvas;
                canvas.ClipRect(new SKRect(0f, top, info.Width, bottom));
                _banded = true;

                try
                {
                    Draw(canvas, document, space, view, options, null, null);
                }
                finally
                {
                    _banded = false;
                }

                canvas.Flush();
            }
        }

        /// <summary>
        /// The box of the drawing that holds whatever can touch the rows of a clip, taken back through <paramref name="m"/> and
        /// grown by the reach of a stroke of the widest lineweight, and within <paramref name="visible"/>;
        /// <paramref name="visible"/> itself where the view cannot be turned back. The texts are not found by it (see
        /// <see cref="WithTexts"/>): the letters of a text reach as far from its box as its height and slant say, which no
        /// margin of a stroke's holds.
        /// </summary>
        private static DisplayBox NarrowToRows(DisplayBox visible, SKRectI rows, Affine2 m, CanvasOptions options)
        {
            double det = m.Determinant;

            if (det == 0.0 || double.IsNaN(det) || double.IsInfinity(det))
            {
                return visible;
            }

            // 2.11 millimetres is the widest lineweight; 16 pixels more for a dash that starts before its item's box.
            double margin = StrokeReach(2.11, options, options.MinimumLineWidth) + 16.0;
            DisplayBox box = DrawingBoxOf(
                m,
                rows.Left - margin,
                rows.Top - margin,
                rows.Right + margin,
                rows.Bottom + margin
            );

            return new DisplayBox(
                Math.Max(visible.MinX, box.MinX),
                Math.Max(visible.MinY, box.MinY),
                Math.Min(visible.MaxX, box.MaxX),
                Math.Min(visible.MaxY, box.MaxY)
            );
        }

        /// <summary>
        /// The texts of a display list and what each can draw: the places of the texts in order and, for each, the box in the
        /// drawing that holds its letters (<see cref="InkOf"/>), four numbers, minimum X, minimum Y, maximum X and maximum Y,
        /// the minimum X not a number for a text whose letters cannot be bounded. Made once for a list, on first use, so that a
        /// band finds the texts that may reach its rows by four numbers each and not by laying each text out again.
        /// </summary>
        private sealed class TextInks
        {
            /// <summary>The places of the texts in the list's items, ascending.</summary>
            public int[] Places;

            /// <summary>Four numbers for each text: the box of its letters.</summary>
            public double[] Boxes;
        }

        /// <summary>The texts of a list and the boxes of their letters.</summary>
        private static TextInks MakeTexts(DisplayList2 list)
        {
            IReadOnlyList<DisplayItem2> items = list.Items;
            var places = new List<int>();
            var boxes = new List<double>();

            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] is DisplayText2 text)
                {
                    DisplayBox ink = DisplayBox.Empty;
                    bool bounded = InkOf(text, ref ink);
                    places.Add(i);
                    boxes.Add(bounded ? ink.MinX : double.NaN);
                    boxes.Add(ink.MinY);
                    boxes.Add(ink.MaxX);
                    boxes.Add(ink.MaxY);
                }
            }

            return new TextInks { Places = places.ToArray(), Boxes = boxes.ToArray() };
        }

        /// <summary>
        /// The places a band draws: those the pick index gave for its rows and, in order and each once, those of the texts of
        /// the list whose letters may touch the rows and that the whole view shows, as a single thread draws them: a text whose
        /// box lies outside the rows' may draw its letters in them (<see cref="InkOf"/>), and the index finds it by its box
        /// alone. A text is taken as reaching a stroke of the widest lineweight beyond its letters; the band tests it again by its
        /// own (<see cref="ReachesRows"/>).
        /// </summary>
        private static IReadOnlyList<int> WithTexts(
            IReadOnlyList<int> shown,
            DisplayList2 list,
            IReadOnlyList<DisplayItem2> items,
            DisplayBox visible,
            Affine2 m,
            CanvasOptions options,
            SKRectI rows
        )
        {
            TextInks texts = TextsOf.GetValue(list, MakeTexts);
            double reach = StrokeReach(2.11, options, options.MinimumLineWidth);
            List<int> more = null;

            for (int k = 0; k < texts.Places.Length; k++)
            {
                double x0 = texts.Boxes[4 * k];

                if (!double.IsNaN(x0))
                {
                    DisplayBox box = m.Transform(
                        new DisplayBox(x0, texts.Boxes[4 * k + 1], texts.Boxes[4 * k + 2], texts.Boxes[4 * k + 3])
                    );

                    if (
                        box.MaxY + reach < rows.Top
                        || box.MinY - reach > rows.Bottom
                        || box.MaxX + reach < rows.Left
                        || box.MinX - reach > rows.Right
                    )
                    {
                        continue;
                    }
                }

                DisplayItem2 text = items[texts.Places[k]];

                if ((text.BlockClip == null ? text.Bounds : text.VisibleBounds).Intersects(visible))
                {
                    if (more == null)
                    {
                        more = new List<int>();
                    }

                    more.Add(texts.Places[k]);
                }
            }

            if (more == null)
            {
                return shown;
            }

            var all = new List<int>(shown.Count + more.Count);
            int a = 0;
            int b = 0;

            while (a < shown.Count || b < more.Count)
            {
                if (b == more.Count || (a < shown.Count && shown[a] < more[b]))
                {
                    all.Add(shown[a++]);
                }
                else
                {
                    if (a < shown.Count && shown[a] == more[b])
                    {
                        a++;
                    }

                    all.Add(more[b++]);
                }
            }

            return all;
        }

        /// <summary>
        /// Whether an item may draw a pixel in the rows of a clip: what it draws, its box on the canvas grown by its stroke's
        /// reach (<see cref="StrokeReach"/>), meets them. What a text draws is bounded by <see cref="InkOf"/>. A ray, whose box has
        /// no end, and an item with no box always do.
        /// </summary>
        private static bool ReachesRows(DisplayItem2 item, Affine2 m, CanvasOptions options, SKRectI rows)
        {
            DisplayBox bounds = item.Bounds;

            if (item is DisplayRay2 || bounds.IsEmpty)
            {
                return true;
            }

            DisplayBox box = bounds;

            if (item is DisplayText2 text)
            {
                box = DisplayBox.Empty;

                if (!InkOf(text, ref box))
                {
                    return true;
                }
            }

            box = m.Transform(box);
            double reach = StrokeReach(item.Style.LineWeight, options, options.MinimumLineWidth);
            return box.MaxY + reach >= rows.Top
                && box.MinY - reach <= rows.Bottom
                && box.MaxX + reach >= rows.Left
                && box.MinX - reach <= rows.Right;
        }

        /// <summary>
        /// Grows a box of the drawing to hold everything a text can draw, which its own box does not: the letters of a font
        /// reach below the baseline (a g, j, p, q or y by about 0.3 of the height, a letter of another font more), above the
        /// capitals, past the width the display list estimates (a letter is up to 1.7 of the height wide, and the box counts 0.6
        /// of it) and, slanted, lean over by the tangent of the slant times their height. So that no letter is left out the text
        /// is taken to fill a frame of the estimated width and up to 1.7 times it (its alignment as drawn), 1.5 heights above
        /// and below its lines, and a slant's lean of twice the height each side, turned and placed as the text is. The strokes
        /// of an SHX font and the box a quick text shows lie within the text's box, and an MTEXT's parts, each with its own
        /// height and slant, are taken one by one.
        /// </summary>
        /// <returns>False where the letters cannot be bounded: a slant of more than 1.5 radians, or a height that is no
        /// number above nought, which every band must draw.</returns>
        private static bool InkOf(DisplayText2 text, ref DisplayBox box)
        {
            if (text.IsQuick || (text.Parts == null && text.Strokes != null))
            {
                box = box.Union(text.Bounds);
                return true;
            }

            if (text.Parts != null)
            {
                // The ground of a field and the mask of an MTEXT lie in the box of its parts.
                box = box.Union(text.Bounds);

                foreach (DisplayItem2 part in text.Parts)
                {
                    if (part is DisplayText2 run)
                    {
                        if (!InkOf(run, ref box))
                        {
                            return false;
                        }
                    }
                    else if (part is DisplayRay2)
                    {
                        return false;
                    }
                    else
                    {
                        box = box.Union(part.Bounds);
                    }
                }

                return true;
            }

            double height = text.Height;

            if (!(height > 0.0) || double.IsInfinity(height) || !(Math.Abs(text.Oblique) <= MostOblique))
            {
                return false;
            }

            // The letters of the longest line, each at the most 1.7 heights wide whatever the font.
            int longest = 0;
            int length = 0;

            foreach (char c in text.Text)
            {
                if (c == '\n')
                {
                    longest = Math.Max(longest, length);
                    length = 0;
                }
                else
                {
                    length++;
                }
            }

            longest = Math.Max(longest, length);
            double wide = Math.Max(text.EstimatedWidth * 1.25, longest * 1.7 * height * text.WidthFactor);
            double x0 =
                text.Horizontal == 0 ? 0.0
                : text.Horizontal == 1 ? -wide / 2.0
                : -wide;
            double x1 = x0 + wide;

            if (text.IsBackward)
            {
                double left = -x1;
                x1 = -x0;
                x0 = left;
            }

            text.GetFrame(out _, out double y0, out _, out double y1);
            y0 -= 1.5 * height;
            y1 += 1.5 * height;
            double lean = Math.Abs(Math.Tan(text.Oblique)) * 2.0 * height;
            x0 -= lean;
            x1 += lean;
            double cos = Math.Cos(text.Rotation);
            double sin = Math.Sin(text.Rotation);
            DisplayBox ink = DisplayBox.Empty;
            ink = ink.Add(text.X + x0 * cos - y0 * sin, text.Y + x0 * sin + y0 * cos);
            ink = ink.Add(text.X + x1 * cos - y0 * sin, text.Y + x1 * sin + y0 * cos);
            ink = ink.Add(text.X + x1 * cos - y1 * sin, text.Y + x1 * sin + y1 * cos);
            ink = ink.Add(text.X + x0 * cos - y1 * sin, text.Y + x0 * sin + y1 * cos);
            box = box.Union(ink);
            return true;
        }

        /// <summary>Whether the dot of an item (<see cref="AddDot"/>), at the middle of its box, falls within a pixel or two of the rows of a clip.</summary>
        private static bool DotReachesRows(DisplayItem2 item, Affine2 m, SKRectI rows)
        {
            DisplayBox b = item.Bounds;
            double cx = (b.MinX + b.MaxX) / 2.0;
            double cy = (b.MinY + b.MaxY) / 2.0;
            double x = m.X(cx, cy);
            double y = m.Y(cx, cy);
            return !(y < rows.Top - 2.0 || y > rows.Bottom + 2.0 || x < rows.Left - 2.0 || x > rows.Right + 2.0);
        }
    }
}
