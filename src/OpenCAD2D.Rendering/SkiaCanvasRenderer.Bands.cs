using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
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

        /// <summary>The items a picture (an image or an OLE sheet) in view counts for, before its size: setting up its clip and paint costs as much as several lines.</summary>
        private const double PictureItems = 8.0;

        /// <summary>The pixels of a picture that count for one more item: a picture is drawn by the pixel, a 300 by 300 pixel one taking about as long as a thousand lines.</summary>
        private const double PicturePixelsPerItem = 80.0;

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

        /// <summary>Gets or sets the processors <see cref="BandsFor"/> counts on: the machine's, by default. A test sets it to see what a machine with fewer would do.</summary>
        internal int Processors { get; set; } = Environment.ProcessorCount;

        /// <summary>Gets how many bands the scene last drawn by <see cref="RenderSceneBanded"/> was drawn in: 1 where it was drawn by one thread, as a band that failed leaves it.</summary>
        internal int LastBands { get; private set; } = 1;

        /// <summary>
        /// The most a text's letters are slanted for a band to know where they reach, in radians (about 86 degrees): the lean of
        /// a letter is its height times the tangent of the slant, which has no end towards 90 degrees, and a text slanted
        /// further is drawn by every band.
        /// </summary>
        private const double MostOblique = 1.5;

        /// <summary>The pictures of a display list, in the order of the list, kept as long as the list is: a frame looks only at these to see how heavy its pictures are.</summary>
        private static readonly ConditionalWeakTable<DisplayList2, DisplayImage2[]> PicturesOf =
            new ConditionalWeakTable<DisplayList2, DisplayImage2[]>();

        /// <summary>
        /// The boxes of the items of a display list as four floats each (least X, least Y, greatest X, greatest Y), grown a little
        /// so each holds the item's own box, and the whole line for a text or a ray (which a band never rejects by its box): a band
        /// that must look at every item of a list too large to look up reads these in turn, a few bytes each, and touches an item
        /// only where its box can reach the band.
        /// </summary>
        private static readonly ConditionalWeakTable<DisplayList2, float[]> BoxesOf =
            new ConditionalWeakTable<DisplayList2, float[]>();

        /// <summary>The texts of a display list sorted out for the bands (<see cref="TextInks"/>): how far their letters reach past their boxes, and the few a band looks at itself.</summary>
        private static readonly ConditionalWeakTable<DisplayList2, TextInks> TextsOf =
            new ConditionalWeakTable<DisplayList2, TextInks>();

        /// <summary>
        /// How many bands a frame is drawn in: one for a frame that shows few items, where the threads would cost more than they
        /// save, and up to 8 (never more than the processors, nor one to each 48 rows) for one that shows many. The choice is
        /// based on the items left after view culling (through the pick index, stopping once the band cap is reached), so a
        /// stray far-off entity cannot inflate extents and disable banding, and the answer depends only on the drawing, the view
        /// and the machine, never on timing. A picture of the space in view counts for more than an item, by its size on the
        /// canvas (<see cref="PicturesLoad"/>): 37 OLE sheets filling the canvas take as long to draw as about 15 000 lines, and a
        /// frame of them is drawn in bands though it shows 37 items.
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

            int most = Math.Min(MostBands, Math.Min(Processors, height / LeastBandRows));

            if (most < 2)
            {
                return 1;
            }

            DisplayList2 list = document.GetShownDisplay(space);
            DisplayBox seen = view.VisibleBox;
            int cap = (int)Math.Ceiling(Math.Max(most * ItemsPerBand, LeastBandedItems));
            double items = CountVisibleItems(document, space, list, seen, cap);

            if (items < cap)
            {
                items += PicturesLoad(list, seen, view);
            }

            return items < LeastBandedItems ? 1 : (int)Math.Max(1.0, Math.Min(most, Math.Floor(items / ItemsPerBand)));
        }

        /// <summary>
        /// What the pictures of a list that lie in view add to the count of items of a frame: <see cref="PictureItems"/> for
        /// each, and one more for each <see cref="PicturePixelsPerItem"/> pixels of the canvas its frame covers (a picture
        /// held to the canvas's size, as one much larger shows no more of itself).
        /// </summary>
        private static double PicturesLoad(DisplayList2 list, DisplayBox seen, CadView view)
        {
            DisplayImage2[] pictures = PicturesOf.GetValue(list, MakePictures);
            double scale = view.PixelsPerUnit;
            double canvasPixels = view.Width * view.Height;
            double load = 0.0;

            for (int i = 0; i < pictures.Length; i++)
            {
                DisplayImage2 picture = pictures[i];
                DisplayBox box = picture.BlockClip == null ? picture.Bounds : picture.VisibleBounds;

                if (!box.Intersects(seen))
                {
                    continue;
                }

                double pixels = Math.Abs(picture.Ux * picture.Vy - picture.Uy * picture.Vx) * scale * scale;
                load += PictureItems + Math.Min(pixels, canvasPixels) / PicturePixelsPerItem;
            }

            return load;
        }

        /// <summary>
        /// The boxes of the items of a list for <see cref="BoxesOf"/>. Each is grown by a millionth of its size and a millionth of a
        /// millimetre, which is more than a float rounds by, so that an item whose float box misses a region has its own box miss it.
        /// </summary>
        private static float[] MakeBoxes(DisplayList2 list)
        {
            IReadOnlyList<DisplayItem2> items = list.Items;
            var boxes = new float[4 * items.Count];

            for (int i = 0; i < items.Count; i++)
            {
                DisplayItem2 item = items[i];
                int k = 4 * i;

                if (item is DisplayText2 || item is DisplayRay2)
                {
                    boxes[k] = boxes[k + 1] = float.NegativeInfinity;
                    boxes[k + 2] = boxes[k + 3] = float.PositiveInfinity;
                    continue;
                }

                DisplayBox box = item.Bounds;
                boxes[k] = (float)(box.MinX - (Math.Abs(box.MinX) * 1E-6 + 1E-6));
                boxes[k + 1] = (float)(box.MinY - (Math.Abs(box.MinY) * 1E-6 + 1E-6));
                boxes[k + 2] = (float)(box.MaxX + (Math.Abs(box.MaxX) * 1E-6 + 1E-6));
                boxes[k + 3] = (float)(box.MaxY + (Math.Abs(box.MaxY) * 1E-6 + 1E-6));
            }

            return boxes;
        }

        /// <summary>The pictures among the items of a list, in the order of the list.</summary>
        private static DisplayImage2[] MakePictures(DisplayList2 list)
        {
            var pictures = new List<DisplayImage2>();

            foreach (DisplayItem2 item in list.Items)
            {
                if (item is DisplayImage2 picture)
                {
                    pictures.Add(picture);
                }
            }

            return pictures.ToArray();
        }

        /// <summary>
        /// Counts the items left in <paramref name="seen"/> after culling, capped at <paramref name="cap"/>, including model
        /// items shown through visible viewports when <paramref name="space"/> is a layout.
        /// </summary>
        private static int CountVisibleItems(
            CadDocument document,
            CadSpace space,
            DisplayList2 list,
            DisplayBox seen,
            int cap
        )
        {
            if (seen.IsEmpty || cap <= 0)
            {
                return 0;
            }

            if (space.IsModel)
            {
                if (list.Items.Count < LeastBandedItems)
                {
                    return list.Items.Count;
                }

                return document.GetShownIndex(space).CountIn(seen, cap);
            }

            int items = 0;
            var viewports = new List<DisplayViewport2>();
            IReadOnlyList<DisplayItem2> paper = list.Items;

            if (paper.Count < LeastBandedItems)
            {
                for (int i = 0; i < paper.Count; i++)
                {
                    DisplayItem2 item = paper[i];
                    DisplayBox box = item.BlockClip == null ? item.Bounds : item.VisibleBounds;

                    if (!box.Intersects(seen))
                    {
                        continue;
                    }

                    if (item is DisplayViewport2 vp)
                    {
                        viewports.Add(vp);
                    }

                    if (++items >= cap)
                    {
                        return cap;
                    }
                }
            }
            else
            {
                PickIndex paperIndex = document.GetShownIndex(space);
                items = paperIndex.CountIn(seen, cap);

                if (items >= cap)
                {
                    return cap;
                }

                IReadOnlyList<int> visiblePaper = paperIndex.IndicesIn(seen);

                for (int k = 0; k < visiblePaper.Count; k++)
                {
                    if (paper[visiblePaper[k]] is DisplayViewport2 vp)
                    {
                        viewports.Add(vp);
                    }
                }
            }

            if (viewports.Count == 0)
            {
                return items;
            }

            DisplayList2 modelDisplay = document.GetShownDisplay(document.ModelSpace);
            PickIndex modelIndex = null;

            for (int v = 0; v < viewports.Count && items < cap; v++)
            {
                DisplayViewport2 vp = viewports[v];
                DisplayList2 vpModel = vp.Model;

                if (vpModel == null || vpModel.Items.Count == 0 || !ViewportHasModel(vp))
                {
                    continue;
                }

                DisplayBox vpBox = vp.ModelReach;

                if (ReferenceEquals(vpModel, modelDisplay) && vpModel.Items.Count >= LeastBandedItems)
                {
                    if (modelIndex == null)
                    {
                        modelIndex = document.GetShownIndex(document.ModelSpace);
                    }

                    items += modelIndex.CountIn(vpBox, cap - items);
                }
                else
                {
                    IReadOnlyList<DisplayItem2> vpItems = vpModel.Items;

                    for (int i = 0; i < vpItems.Count && items < cap; i++)
                    {
                        DisplayItem2 item = vpItems[i];
                        DisplayBox box = item.BlockClip == null ? item.Bounds : item.VisibleBounds;

                        if (box.Intersects(vpBox))
                        {
                            items++;
                        }
                    }
                }
            }

            return items;
        }

        /// <summary>
        /// Draws a space as <see cref="RenderScene"/> does into the pixels of a picture, in as many bands of rows as
        /// <see cref="BandsFor"/> says, each on a thread of its own. Every band is drawn on the whole picture's pixels with the
        /// canvas clipped to its rows, so that each pixel is drawn by one thread and by the same strokes, in the order of the
        /// drawing, as it would be alone. The picture is the one a single thread draws but for the items a band's edge cuts, which
        /// Skia clips and may shade or round in another way: they come out a shade or a pixel different, 0.0 to 0.8 per cent of the
        /// pixels of a busy frame in the cases measured (none by more than half the range of a colour, 101 of 255 at the most measured), the same on every run for the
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

            // A plot preview shares one style resolver, which keeps what it looks up and is not safe to use from two threads.
            int bands = options.PlotPreview != null ? 1 : BandsFor(document, space, view, info.Height);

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
                BeginFrame(surface.Canvas, info, pixels, rowBytes);

                try
                {
                    RenderScene(surface.Canvas, document, space, view, options);
                }
                finally
                {
                    EndFrame();
                }

                surface.Canvas.Flush();
            }
        }

        /// <summary>
        /// Notes the canvas that draws a picture's pixels and where they are, so that the one-pixel dots of a list drawn on it can
        /// be written into them (<see cref="WriteDotsDirectly"/>). Only a picture of 32-bit blue, green, red, alpha, with no colour space or sRGB, is.
        /// </summary>
        private void BeginFrame(SKCanvas canvas, SKImageInfo info, IntPtr pixels, int rowBytes)
        {
            _frameCanvas = canvas;
            _framePixels =
                info.ColorType == SKColorType.Bgra8888
                && info.AlphaType != SKAlphaType.Unpremul
                && (info.ColorSpace == null || info.ColorSpace.IsSrgb)
                    ? pixels
                    : IntPtr.Zero;
            _frameRowBytes = rowBytes;
            _frameSize = new SKSizeI(info.Width, info.Height);
        }

        /// <summary>Forgets the canvas and pixels <see cref="BeginFrame"/> noted.</summary>
        private void EndFrame()
        {
            _frameCanvas = null;
            _framePixels = IntPtr.Zero;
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
            var indexes = new Dictionary<CadSpace, PickIndex> { [space] = document.GetShownIndex(space) };
            TextsFor(indexes[space].List, options.FontName);
            BoxesOf.GetValue(indexes[space].List, MakeBoxes);

            if (!space.IsModel)
            {
                // The viewports of a layout draw model space (the Block Editor's space, like model space's, has none).
                indexes[document.ModelSpace] = document.GetShownIndex(document.ModelSpace);
                TextsFor(indexes[document.ModelSpace].List, options.FontName);
                BoxesOf.GetValue(indexes[document.ModelSpace].List, MakeBoxes);

                // The words of the complex linetypes of each viewport that scales the patterns are set here, for the bands to read.
                foreach (DisplayItem2 item in indexes[space].List.Items)
                {
                    if (item is DisplayViewport2 viewport && ViewportHasModel(viewport))
                    {
                        double factor = ViewportDashes.FactorOf(viewport);

                        if (!ViewportDashes.IsLaidOut(factor))
                        {
                            LinetypeTextsOf(document, viewport, factor);
                        }
                    }
                }
            }

            while (_bandHelpers.Count < bands - 1)
            {
                _bandHelpers.Add(new SkiaCanvasRenderer());
            }

            HashSet<string> lockedLayers = null;
            double lockedLayerFade = 0.0;

            if (options.FadeLockedLayers && options.PlotPreview == null && options.IdOf == null)
            {
                InitLockedLayers(document, out lockedLayers, out lockedLayerFade);
            }

            for (int k = 1; k < bands; k++)
            {
                SkiaCanvasRenderer helper = _bandHelpers[k - 1];
                helper.LazyImages = LazyImages;
                helper._bandIndexes = indexes;
                helper._lockedLayers = lockedLayers;
                helper._lockedLayerFade = lockedLayerFade;
            }

            Exception failure = null;
            _bandIndexes = indexes;
            _lockedLayers = lockedLayers;
            _lockedLayerFade = lockedLayerFade;

            try
            {
                // Band k is rows from k * height / bands to (k + 1) * height / bands: a whole number of rows each, none left over.
                RenderWorkerPool.Run(bands, k =>
                {
                    if (Volatile.Read(ref failure) != null)
                    {
                        return;
                    }

                    SkiaCanvasRenderer renderer = k == 0 ? this : _bandHelpers[k - 1];
                    int top = (int)((long)k * info.Height / bands);
                    int bottom = (int)((long)(k + 1) * info.Height / bands);

                    try
                    {
                        renderer.DrawBand(info, pixels, rowBytes, document, space, view, options, top, bottom);
                    }
                    catch (Exception ex)
                    {
                        Interlocked.CompareExchange(ref failure, ex, null);
                    }
                });
            }
            catch (Exception ex)
            {
                Interlocked.CompareExchange(ref failure, ex, null);
            }
            finally
            {
                _bandIndexes = null;
                _lockedLayers = null;
                _lockedLayerFade = 0.0;

                foreach (SkiaCanvasRenderer helper in _bandHelpers)
                {
                    helper._bandIndexes = null;
                    helper._lockedLayers = null;
                    helper._lockedLayerFade = 0.0;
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

        /// <summary>
        /// Reusable background worker pool shared by <see cref="DrawBands"/> and <see cref="HighlightTiles"/> so frames do
        /// not create and tear down OS threads or their thread-static <see cref="_chainPath"/> buffers on every render.
        /// Concurrent or nested calls fall back to the .NET thread pool without blocking.
        /// </summary>
        private static class RenderWorkerPool
        {
            private sealed class Slot
            {
                private readonly int _index;
                private readonly AutoResetEvent _wake = new AutoResetEvent(false);
                private readonly Thread _thread;

                public Slot(int index)
                {
                    _index = index;
                    _thread = new Thread(Loop) { IsBackground = true, Name = "OpenCAD2D.RenderWorker." + index };
                    _thread.Start();
                }

                public void Wake() => _wake.Set();

                private void Loop()
                {
                    while (true)
                    {
                        _wake.WaitOne();
                        RunBody();
                    }
                }

                /// <summary>
                /// Runs the slice of this slot. It is a method of its own, never inlined, so that the delegate of the frame, which holds
                /// the drawing it draws, sits in a frame that is gone when the slice is done: <see cref="Loop"/> lives as long as the
                /// thread, and a frame of unoptimised code (the first one a long-lived loop runs in) keeps the last delegate it loaded
                /// until the next frame replaces it, which for a slot the next frame does not use is never.
                /// </summary>
                [MethodImpl(MethodImplOptions.NoInlining)]
                private void RunBody()
                {
                    try
                    {
                        _body(_index);
                    }
                    catch (Exception ex)
                    {
                        Interlocked.CompareExchange(ref _unhandled, ex, null);
                    }
                    finally
                    {
                        TrimChainPath();

                        if (Interlocked.Decrement(ref _remaining) == 0)
                        {
                            _done.Set();
                        }
                    }
                }
            }

            private static readonly object GrowLock = new object();
            private static readonly List<Slot> Slots = new List<Slot>();
            private static readonly ManualResetEventSlim _done = new ManualResetEventSlim(false);
            private static int _busy;
            private static Action<int> _body;
            private static int _remaining;
            private static Exception _unhandled;

            public static void Run(int count, Action<int> body)
            {
                if (!TryRun(count, body))
                {
                    RunOnThreadPool(count, body);
                }
            }

            /// <summary>
            /// Runs <paramref name="count"/> slices across dedicated reusable pool threads plus the calling thread;
            /// returns false without queuing onto the .NET thread pool when the worker pool is already held by another
            /// caller (so cooperative spin-waiting callers such as <see cref="HighlightTiles"/> can fall back to one thread).
            /// </summary>
            public static bool TryRun(int count, Action<int> body)
            {
                if (count <= 1)
                {
                    body(0);
                    return true;
                }

                if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
                {
                    return false;
                }

                try
                {
                    int needed = count - 1;

                    if (Slots.Count < needed)
                    {
                        lock (GrowLock)
                        {
                            while (Slots.Count < needed)
                            {
                                Slots.Add(new Slot(Slots.Count + 1));
                            }
                        }
                    }

                    _body = body;
                    _unhandled = null;
                    _remaining = needed;
                    _done.Reset();

                    for (int i = 0; i < needed; i++)
                    {
                        Slots[i].Wake();
                    }

                    try
                    {
                        body(0);
                    }
                    finally
                    {
                        TrimChainPath();
                        _done.Wait();
                    }

                    Exception unhandled = _unhandled;

                    if (unhandled != null)
                    {
                        ExceptionDispatchInfo.Capture(unhandled).Throw();
                    }

                    return true;
                }
                finally
                {
                    _body = null;
                    _unhandled = null;
                    Volatile.Write(ref _busy, 0);
                }
            }

            private static void RunOnThreadPool(int count, Action<int> body)
            {
                int remaining = count - 1;
                Exception unhandled = null;

                using (var done = new ManualResetEventSlim(false))
                {
                    for (int k = 1; k < count; k++)
                    {
                        int worker = k;
                        ThreadPool.QueueUserWorkItem(_ =>
                        {
                            try
                            {
                                body(worker);
                            }
                            catch (Exception ex)
                            {
                                Interlocked.CompareExchange(ref unhandled, ex, null);
                            }
                            finally
                            {
                                ReleaseChainPath();

                                if (Interlocked.Decrement(ref remaining) == 0)
                                {
                                    done.Set();
                                }
                            }
                        });
                    }

                    try
                    {
                        body(0);
                    }
                    finally
                    {
                        TrimChainPath();
                        done.Wait();
                    }
                }

                if (unhandled != null)
                {
                    ExceptionDispatchInfo.Capture(unhandled).Throw();
                }
            }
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
                BeginFrame(canvas, info, pixels, rowBytes);

                try
                {
                    Draw(canvas, document, space, view, options, null, null);
                }
                finally
                {
                    _banded = false;
                    EndFrame();
                }

                canvas.Flush();
            }
        }

        /// <summary>
        /// The box of the drawing that holds whatever can touch the rows of a clip, taken back through <paramref name="m"/> and
        /// grown by the reach of a stroke of the widest lineweight, and then by <paramref name="letters"/>, and within
        /// <paramref name="visible"/>; <paramref name="visible"/> itself where the view cannot be turned back. The pick index
        /// finds an item by its box, so this box holds the box of every item that can touch the rows: the letters of a text
        /// reach past its box (<see cref="ReachOf"/>), by at most <paramref name="letters"/> where the text is one of the many.
        /// </summary>
        private static DisplayBox NarrowToRows(
            DisplayBox visible,
            SKRectI rows,
            Affine2 m,
            CanvasOptions options,
            double letters
        )
        {
            double det = m.Determinant;

            if (!CadRender.IsFinite(det) || Math.Abs(det) <= 1e-300)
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
                )
                .Inflate(letters);

            return new DisplayBox(
                Math.Max(visible.MinX, box.MinX),
                Math.Max(visible.MinY, box.MinY),
                Math.Min(visible.MaxX, box.MaxX),
                Math.Min(visible.MaxY, box.MaxY)
            );
        }

        /// <summary>The texts the pick index cannot be trusted to find for a band, and how far the others reach.</summary>
        private sealed class TextInks
        {
            /// <summary>
            /// The farthest, in drawing units, the letters of any text but the few lie past the box of the text (<see cref="ReachOf"/>):
            /// the pick index query of a band is grown by it, so that it finds every such text that reaches the band's rows.
            /// </summary>
            public double MaxReach;

            /// <summary>
            /// The places, ascending, of the few texts a band looks at itself instead: those whose letters cannot be bounded and the
            /// <see cref="MostFew"/> that reach farthest, a title among the labels of a drawing, whose reach would otherwise make
            /// every band's query look at all that the view shows.
            /// </summary>
            public int[] Few;

            /// <summary>The canvas's own font, which a text with no face of its own is drawn and so bounded
            /// in.</summary>
            public string DrawingFont;
        }

        /// <summary>The sorted texts of a list, made again where the canvas's own font is another than the one
        /// kept.</summary>
        private static TextInks TextsFor(DisplayList2 list, string drawingFont)
        {
            lock (TextsOf)
            {
                if (TextsOf.TryGetValue(list, out TextInks texts) && texts.DrawingFont == drawingFont)
                {
                    return texts;
                }

                TextInks made = MakeTexts(list, drawingFont);
                TextsOf.Remove(list);
                TextsOf.Add(list, made);
                return made;
            }
        }

        /// <summary>
        /// Up to this many finite-reach TrueType texts are kept directly in <see cref="TextInks.Few"/> so
        /// <see cref="NarrowToRows"/> does not inflate the spatial query of every non-text item when a drawing has a few
        /// dozen or hundred large notes. Above this count, the top <see cref="MostFew"/> farthest-reaching texts stay in
        /// <see cref="TextInks.Few"/> and the rest are bounded by <see cref="TextInks.MaxReach"/>.
        /// </summary>
        private const int MaxDirectTexts = 2048;

        /// <summary>The most finite-reach texts kept as the few once a drawing exceeds <see cref="MaxDirectTexts"/> TrueType texts.</summary>
        private const int MostFew = 256;

        /// <summary>
        /// The texts of a list sorted into those the pick index finds for a band and the few it does not: one walk over the items
        /// with no allocation for a text but its reach (<see cref="ReachOf"/>, arithmetic on its height, words and slant), made
        /// by the window's thread for the first frame drawn in bands after a drawing's display list is made, which an edit does
        /// (the list is made again, its items mostly the same).
        /// </summary>
        private static TextInks MakeTexts(DisplayList2 list, string drawingFont)
        {
            IReadOnlyList<DisplayItem2> items = list.Items;
            var unbounded = new List<int>();
            var directPlaces = new List<int>();
            var directReaches = new List<double>();
            double[] heapReach = null;
            int[] heapPlace = null;
            int kept = 0;
            double rest = 0.0;

            void HeapSiftUp(int index)
            {
                double r = heapReach[index];
                int p = heapPlace[index];

                while (index > 0)
                {
                    int parent = (index - 1) >> 1;

                    if (heapReach[parent] <= r)
                    {
                        break;
                    }

                    heapReach[index] = heapReach[parent];
                    heapPlace[index] = heapPlace[parent];
                    index = parent;
                }

                heapReach[index] = r;
                heapPlace[index] = p;
            }

            void HeapSiftDown(int index)
            {
                double r = heapReach[index];
                int p = heapPlace[index];
                int half = kept >> 1;

                while (index < half)
                {
                    int child = (index << 1) + 1;
                    int right = child + 1;

                    if (right < kept && heapReach[right] < heapReach[child])
                    {
                        child = right;
                    }

                    if (heapReach[child] >= r)
                    {
                        break;
                    }

                    heapReach[index] = heapReach[child];
                    heapPlace[index] = heapPlace[child];
                    index = child;
                }

                heapReach[index] = r;
                heapPlace[index] = p;
            }

            void HeapPush(int place, double reach)
            {
                if (kept < MostFew)
                {
                    heapReach[kept] = reach;
                    heapPlace[kept] = place;
                    HeapSiftUp(kept++);
                }
                else if (reach > heapReach[0])
                {
                    rest = Math.Max(rest, heapReach[0]);
                    heapReach[0] = reach;
                    heapPlace[0] = place;
                    HeapSiftDown(0);
                }
                else
                {
                    rest = Math.Max(rest, reach);
                }
            }

            for (int i = 0; i < items.Count; i++)
            {
                if (!(items[i] is DisplayText2 text))
                {
                    continue;
                }

                double reach = ReachOf(text, drawingFont);

                if (reach == 0.0)
                {
                    continue;
                }

                if (double.IsInfinity(reach) || double.IsNaN(reach))
                {
                    unbounded.Add(i);
                }
                else if (heapReach == null)
                {
                    if (directPlaces.Count < MaxDirectTexts)
                    {
                        directPlaces.Add(i);
                        directReaches.Add(reach);
                    }
                    else
                    {
                        heapReach = new double[MostFew];
                        heapPlace = new int[MostFew];

                        for (int k = 0; k < directPlaces.Count; k++)
                        {
                            HeapPush(directPlaces[k], directReaches[k]);
                        }

                        directPlaces = null;
                        directReaches = null;
                        HeapPush(i, reach);
                    }
                }
                else
                {
                    HeapPush(i, reach);
                }
            }

            if (heapReach == null)
            {
                if (unbounded.Count == 0)
                {
                    return new TextInks
                    {
                        DrawingFont = drawingFont,
                        MaxReach = 0.0,
                        Few = directPlaces.ToArray(),
                    };
                }

                directPlaces.AddRange(unbounded);
                directPlaces.Sort();
                return new TextInks
                {
                    DrawingFont = drawingFont,
                    MaxReach = 0.0,
                    Few = directPlaces.ToArray(),
                };
            }

            var few = new List<int>(unbounded.Count + kept);
            few.AddRange(unbounded);

            for (int k = 0; k < kept; k++)
            {
                few.Add(heapPlace[k]);
            }

            few.Sort();
            return new TextInks
            {
                DrawingFont = drawingFont,
                MaxReach = rest,
                Few = few.ToArray(),
            };
        }

        /// <summary>
        /// The ascending places among <see cref="TextInks.Few"/> whose letters may touch <paramref name="rows"/> and that
        /// <paramref name="visible"/> shows; null where none qualifies.
        /// </summary>
        private static List<int> FewTextsForRows(
            TextInks texts,
            IReadOnlyList<DisplayItem2> items,
            DisplayBox visible,
            Affine2 m,
            CanvasOptions options,
            SKRectI rows
        )
        {
            List<int> more = null;
            int[] few = texts.Few;

            for (int i = 0; i < few.Length; i++)
            {
                int place = few[i];
                DisplayItem2 text = items[place];

                if (
                    ReachesRows(text, m, options, rows)
                    && (text.BlockClip == null ? text.Bounds : text.VisibleBounds).Intersects(visible)
                )
                {
                    if (more == null)
                    {
                        more = new List<int>();
                    }

                    more.Add(place);
                }
            }

            return more;
        }

        /// <summary>
        /// The places a band draws: those the pick index gave for its rows and, in order and each once, those of the few texts of
        /// the list whose letters may touch the rows (<see cref="ReachesRows"/>) and that the whole view shows, as a single thread
        /// draws them.
        /// </summary>
        private static IReadOnlyList<int> WithFewTexts(
            IReadOnlyList<int> shown,
            TextInks texts,
            IReadOnlyList<DisplayItem2> items,
            DisplayBox visible,
            Affine2 m,
            CanvasOptions options,
            SKRectI rows
        )
        {
            List<int> more = FewTextsForRows(texts, items, visible, m, options, rows);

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

                if (!InkOf(text, options.FontName, ref box))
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
        /// How wide, in the text's own height, the widest line of a text can be whatever the font: a letter below U+2000 is
        /// at the most 1.22 of the em wide (1.7 heights at an em of a height over 0.72), and any from U+2000 up
        /// (punctuation, symbols, CJK, the forms of Arabic) at the most 3.6 ems (5 heights: the three-em dash, U+2E3B,
        /// is 3), the width factor on top and <see cref="LargeEm"/> for a face set at a larger em. A glyph a font draws
        /// wider than that is cut at a seam.
        /// </summary>
        private static double WidthBound(DisplayText2 text, string drawingFont)
        {
            double longest = 0.0;
            double line = 0.0;

            foreach (char c in text.Text)
            {
                if (c == '\n')
                {
                    longest = Math.Max(longest, line);
                    line = 0.0;
                }
                else
                {
                    line += c >= '\u2000' ? 5.0 : 1.7;
                }
            }

            return Math.Max(longest, line) * text.Height * text.WidthFactor * LargeEm(text, drawingFont);
        }

        /// <summary>
        /// How many times larger than a height over 0.72 the em of a text's face is, 1 where it is not: 1.26 for
        /// Courier New, whose capital A is 0.57 of its em. The bounds of what a text can draw grow by it.
        /// </summary>
        private static double LargeEm(DisplayText2 text, string drawingFont)
        {
            string name = text.FontName ?? drawingFont;
            SKTypeface face = DrawnFace(text.FontName, drawingFont, text.IsBold, text.IsItalic);
            return Math.Max(1.0, EmPerHeightOf(face, name) / CadTextInk.UnreadEmPerHeight);
        }

        /// <summary>
        /// How far, in drawing units, what a text draws can lie past its box in any direction, by arithmetic on its height,
        /// words and slant alone (the box of the letters is <see cref="InkOf"/>): its letters' frame outgrows the box by the
        /// width <see cref="WidthBound"/> allows and a slant's lean of twice the height along the baseline and by 1.5 heights
        /// across it, whatever its turn. An SHX text and a quick text draw within their box; an MTEXT reaches as far as its
        /// farthest part. Infinity where the letters cannot be bounded (see <see cref="InkOf"/>).
        /// </summary>
        private static double ReachOf(DisplayText2 text, string drawingFont)
        {
            if (text.IsQuick || (text.Parts == null && text.Strokes != null))
            {
                return 0.0;
            }

            if (text.Parts != null)
            {
                double most = 0.0;

                foreach (DisplayItem2 part in text.Parts)
                {
                    if (part is DisplayText2 run)
                    {
                        most = Math.Max(most, ReachOf(run, drawingFont));
                    }
                    else if (part is DisplayRay2)
                    {
                        return double.PositiveInfinity;
                    }
                }

                return most;
            }

            double height = text.Height;

            if (!(height > 0.0) || double.IsInfinity(height) || !(Math.Abs(text.Oblique) <= MostOblique))
            {
                return double.PositiveInfinity;
            }

            double lean = Math.Abs(text.Oblique) < 1e-9 ? 0.0 : Math.Abs(Math.Tan(text.Oblique)) * 2.0 * height;
            double along = Math.Max(text.EstimatedWidth * 1.25, WidthBound(text, drawingFont)) + lean;
            double across = 1.5 * height * LargeEm(text, drawingFont);
            return Math.Sqrt(along * along + across * across);
        }

        /// <summary>
        /// Grows a box of the drawing to hold everything a text can draw, which its own box does not: the letters of a font
        /// reach below the baseline (a g, j, p, q or y by about 0.3 of the height, a letter of another font more), above the
        /// capitals, past the width the display list estimates (<see cref="WidthBound"/>: a letter is up to 1.7 heights wide,
        /// 5 from U+2000 up, where the box counts 0.6) and, slanted, lean over by the tangent of the slant times their height.
        /// So that no letter is left out the text is taken to fill a frame of the estimated width and up to that wide (its
        /// alignment as drawn), 1.5 heights above and below its lines, and a slant's lean of twice the height each side,
        /// turned and placed as the text is. The strokes of an SHX font and the box a quick text shows lie within the text's
        /// box, and an MTEXT's parts, each with its own height and slant, are taken one by one.
        /// </summary>
        /// <returns>False where the letters cannot be bounded: a slant of more than 1.5 radians, or a height that is no
        /// number above nought, which every band must draw.</returns>
        private static bool InkOf(DisplayText2 text, string drawingFont, ref DisplayBox box)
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
                        if (!InkOf(run, drawingFont, ref box))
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

            double wide = Math.Max(text.EstimatedWidth * 1.25, WidthBound(text, drawingFont));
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
            double past = 1.5 * height * LargeEm(text, drawingFont);
            y0 -= past;
            y1 += past;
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
