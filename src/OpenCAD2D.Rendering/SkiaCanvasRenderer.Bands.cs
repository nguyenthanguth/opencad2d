using System;
using System.Collections.Generic;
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
        /// <see cref="BandsFor"/> says, each on a thread of its own. Every band
        /// is drawn on the whole picture's pixels with the canvas clipped to its rows, so that each pixel is drawn by one thread
        /// and by the same strokes, in the order of the drawing, as it would be alone: the picture is the one a single thread
        /// draws, but for an item a band's edge cuts, which Skia clips and may flatten or round in another way, so that it
        /// comes out a shade or a pixel different (0.2 to 0.5 per cent of the pixels of a busy frame). A band looks only at the items whose
        /// boxes, grown by the reach of a stroke, can touch its rows. What the bands share is made before they start (the
        /// display list and pick index of the space, and of model space for a layout), and a band that fails stops the picture
        /// being made in bands: it is drawn again by this thread alone.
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

            if (bands > 1 && DrawBands(bands, info, pixels, rowBytes, document, space, view, options))
            {
                return;
            }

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

            if (!space.IsModel)
            {
                indexes[document.ModelSpace] = document.GetPickIndex(document.ModelSpace);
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
        /// How far, in pixels, what an item draws can lie from its box on the canvas: its stroke, half its width and four times
        /// over at a mitred corner, and the shade of its edge; and for a text a half of its height, as its letters may reach
        /// past its box.
        /// </summary>
        private static double Reach(DisplayItem2 item, double zoom, CanvasOptions options)
        {
            double width = Math.Max(
                options.MinimumLineWidth,
                options.ShowLineWeights ? item.Style.LineWeight * 96.0 / 25.4 * options.LineweightScale : 1.0
            );
            double reach = 2.0 * width + 3.0;
            return item is DisplayText2 text ? reach + 0.5 * text.Height * zoom : reach;
        }

        /// <summary>
        /// The box of the drawing that holds whatever can touch the rows of a clip, taken back through <paramref name="m"/> and
        /// grown by the reach of a stroke of the widest lineweight and of a text's letters, and within <paramref name="visible"/>;
        /// <paramref name="visible"/> itself where the view cannot be turned back.
        /// </summary>
        private static DisplayBox NarrowToRows(DisplayBox visible, SKRectI rows, Affine2 m, CanvasOptions options)
        {
            double det = m.Determinant;

            if (det == 0.0 || double.IsNaN(det) || double.IsInfinity(det))
            {
                return visible;
            }

            double widest = options.ShowLineWeights
                ? Math.Max(options.MinimumLineWidth, 2.11 * 96.0 / 25.4 * options.LineweightScale)
                : options.MinimumLineWidth;
            double margin = 2.0 * widest + 3.0 + 16.0;
            DisplayBox box = DisplayBox.Empty;

            foreach (
                double[] corner in new[]
                {
                    new[] { rows.Left - margin, rows.Top - margin },
                    new[] { rows.Right + margin, rows.Top - margin },
                    new[] { rows.Right + margin, rows.Bottom + margin },
                    new[] { rows.Left - margin, rows.Bottom + margin },
                }
            )
            {
                double sx = corner[0] - m.E;
                double sy = corner[1] - m.F;
                box = box.Add((m.D * sx - m.C * sy) / det, (m.A * sy - m.B * sx) / det);
            }

            return new DisplayBox(
                Math.Max(visible.MinX, box.MinX),
                Math.Max(visible.MinY, box.MinY),
                Math.Min(visible.MaxX, box.MaxX),
                Math.Min(visible.MaxY, box.MaxY)
            );
        }

        /// <summary>Whether an item may draw a pixel in the rows of a clip: its box on the canvas grown by its <see cref="Reach"/> meets them. A ray, whose box has no end, and an item with no box always do.</summary>
        private static bool ReachesRows(DisplayItem2 item, Affine2 m, double zoom, CanvasOptions options, SKRectI rows)
        {
            DisplayBox bounds = item.Bounds;

            if (item is DisplayRay2 || bounds.IsEmpty)
            {
                return true;
            }

            DisplayBox box = m.Transform(bounds);
            double reach = Reach(item, zoom, options);
            return box.MaxY + reach >= rows.Top
                && box.MinY - reach <= rows.Bottom
                && box.MaxX + reach >= rows.Left
                && box.MinX - reach <= rows.Right;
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
