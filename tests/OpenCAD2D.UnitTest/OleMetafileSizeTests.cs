using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A metafile of an OLE frame played at the size it is shown at: a small request gives a small bitmap, a larger one later plays
    /// it again larger, a smaller one later keeps what is held; the canvas and a plot ask for the size they draw at; hundreds
    /// asked for together wait for the two places to play in without each holding a thread of the pool; a bitmap file is as before.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class OleMetafileSizeTests
    {
        private static bool IsWindows => Environment.OSVersion.Platform == PlatformID.Win32NT;

        /// <summary>A placeable metafile of a colour, its box 10 by 5 inches: 1 500 by 750 pixels at 150 dots an inch.</summary>
        private static byte[] Metafile(byte colour)
        {
            byte[] placeable = OleObjects.Placeable(OleObjects.RectangleMetafile(colour, 20, 30));
            BitConverter.GetBytes((short)14400).CopyTo(placeable, 10);
            BitConverter.GetBytes((short)7200).CopyTo(placeable, 12);
            return placeable;
        }

        private static string NewKey() => CadMetafileBitmap.KeyPrefix + "size-" + Guid.NewGuid().ToString("N");

        [Fact]
        public void AMetafileAskedForSmall_IsPlayedSmall()
        {
            if (!IsWindows)
            {
                return;
            }

            SKImage image = CadImageCache.Get(NewKey(), Metafile(1), true, null, 100);

            // 100 pixels asked for are played at 128 across, the next power of two, and 64 down.
            Assert.Equal(128, image.Width);
            Assert.Equal(64, image.Height);
        }

        [Fact]
        public void AMetafileAskedForAtLeast20Pixels_IsPlayedAtNoLessThan64()
        {
            if (!IsWindows)
            {
                return;
            }

            SKImage image = CadImageCache.Get(NewKey(), Metafile(2), true, null, 20);

            Assert.Equal(64, image.Width);
            Assert.Equal(32, image.Height);
        }

        [Fact]
        public void ALargerLaterRequest_PlaysTheMetafileAgainLarger_AndASmallerOneKeepsWhatIsHeld()
        {
            if (!IsWindows)
            {
                return;
            }

            string key = NewKey();
            byte[] bytes = Metafile(3);
            SKImage small = CadImageCache.Get(key, bytes, true, null, 100);
            Assert.Equal(128, small.Width);

            // Up to 1.5 times what is held (192) it is kept; the same picture comes back.
            Assert.Same(small, CadImageCache.Get(key, bytes, true, null, 150));
            Assert.Same(small, CadImageCache.Get(key, bytes, true, null, 192));

            // 300 is more than 192: played again at 512.
            SKImage larger = CadImageCache.Get(key, bytes, true, null, 300);
            Assert.NotSame(small, larger);
            Assert.Equal(512, larger.Width);
            Assert.Equal(256, larger.Height);

            // Zooming out keeps the larger picture, however far.
            Assert.Same(larger, CadImageCache.Get(key, bytes, true, null, 100));
            Assert.Same(larger, CadImageCache.Get(key, bytes, true, null, 20));
            Assert.Same(larger, CadImageCache.Get(key, bytes, true, null, 700));

            // Far in, it is played at the picture's own size, 1 500 across (the 150 dots an inch), and then never again.
            SKImage whole = CadImageCache.Get(key, bytes, true, null, 5000);
            Assert.Equal(1500, whole.Width);
            Assert.Equal(750, whole.Height);
            Assert.Same(whole, CadImageCache.Get(key, bytes, true, null, 9000));
        }

        [Fact]
        public void APictureAlreadyAtItsOwnSize_IsNotPlayedAgainByALargerRequest()
        {
            if (!IsWindows)
            {
                return;
            }

            string key = NewKey();
            byte[] bytes = Metafile(4);

            // 2 000 pixels are asked for of a picture of 1 500: it is played at 1 500 and that is all it has.
            SKImage whole = CadImageCache.Get(key, bytes, true, null, 2000);
            Assert.Equal(1500, whole.Width);
            Assert.Same(whole, CadImageCache.Get(key, bytes, true, null, 5000));
        }

        [Fact]
        public void AMetafileAskedForNoSize_IsPlayedAsBeforeAtTheLargest()
        {
            if (!IsWindows)
            {
                return;
            }

            string key = NewKey();
            byte[] bytes = Metafile(5);
            SKImage image = CadImageCache.Get(key, bytes, true);

            Assert.Equal(1500, image.Width);
            Assert.Equal(750, image.Height);
            Assert.Same(image, CadImageCache.Get(key, bytes, true, null, 100));
            Assert.Same(image, CadImageCache.Get(key, bytes, true, null, 5000));

            // Where it is held smaller, a request for no size plays it at the largest.
            string small = NewKey();
            Assert.Equal(128, CadImageCache.Get(small, bytes, true, null, 100).Width);
            Assert.Equal(1500, CadImageCache.Get(small, bytes, true).Width);
        }

        [Fact]
        public void ABitmapFile_IsDecodedAsBeforeWhateverSizeIsAsked()
        {
            // A bitmap file of 4 by 2 pixels, the kind an OLE frame holds.
            byte[] bitmap = OleFrameDisplayTests.RedAndBlueBitmap();

            string key = "bmp:size-" + Guid.NewGuid().ToString("N");
            SKImage image = CadImageCache.Get(key, bitmap, true, null, 10);

            Assert.Equal(4, image.Width);
            Assert.Equal(2, image.Height);
            Assert.Same(image, CadImageCache.Get(key, bitmap, true, null, 5000));
        }

        /// <summary>The picture the cache holds of an item, asked for at a size so small that it is never played again.</summary>
        private static SKImage Held(DisplayImage2 picture) =>
            CadImageCache.Get(picture.PictureKey, picture.Picture, true, null, 1);

        private static DisplayImage2 FrameOf(byte colour, out CadDocument document)
        {
            // A sheet 300 by 150 millimetres (1 772 by 886 pixels at 150 dots an inch) in a frame 40 by 20 millimetres.
            byte[] sheet = OleObjects.ExcelSheet(
                OleObjects.Presentation(OleObjects.RectangleMetafile(colour, 9, 9), 30000, 15000)
            );
            document = OleObjects.Drawing(sheet, out _);
            return document.GetDisplay(document.ModelSpace).Items.OfType<DisplayImage2>().Single();
        }

        private static void Render(CadDocument document, CadView view)
        {
            using (var bitmap = new SKBitmap((int)view.Width, (int)view.Height))
            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                renderer.Render(
                    canvas,
                    document,
                    document.ModelSpace,
                    view,
                    new CanvasOptions { Background = 0x203040 }
                );
            }
        }

        [Fact]
        public void TheCanvas_AsksForThePixelsTheFrameIsDrawnAcross()
        {
            if (!IsWindows)
            {
                return;
            }

            DisplayImage2 picture = FrameOf(11, out CadDocument document);

            // The frame, 40 millimetres, fills a view 200 pixels across: played at 256.
            var view = new CadView(200, 100);
            view.ZoomTo(new DisplayBox(10, 20, 50, 40));
            Render(document, view);
            Assert.Equal(256, Held(picture).Width);

            // Zoomed in to 10 millimetres of it, the frame is 800 pixels: played again, at 1 024.
            view.ZoomTo(new DisplayBox(20, 25, 30, 30));
            Render(document, view);
            Assert.Equal(1024, Held(picture).Width);

            // Zoomed out, the picture it has is kept.
            view.ZoomTo(new DisplayBox(-300, -100, 300, 100));
            Render(document, view);
            Assert.Equal(1024, Held(picture).Width);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void ThePicturePlayedOnTheCanvasWithLazyImages_IsReplayedOffTheThreadAndTheOldOneDrawnMeanwhile()
        {
            if (!IsWindows)
            {
                return;
            }

            DisplayImage2 picture = FrameOf(12, out CadDocument document);
            var view = new CadView(200, 100);
            view.ZoomTo(new DisplayBox(10, 20, 50, 40));

            using (var bitmap = new SKBitmap(200, 100))
            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer { LazyImages = true })
            {
                var options = new CanvasOptions { Background = 0x203040 };
                var stopwatch = Stopwatch.StartNew();

                // The first frames draw the frame alone until the picture is ready.
                while (CadImageCache.Get(picture.PictureKey, picture.Picture, false, null, 200)?.Width != 256)
                {
                    renderer.Render(canvas, document, document.ModelSpace, view, options);
                    Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(30), "the picture is never ready");
                    Thread.Sleep(10);
                }

                SKImage small = CadImageCache.Get(picture.PictureKey, picture.Picture, false, null, 200);

                // Zoomed in, the render draws the small one at once and the larger comes later.
                view.ZoomTo(new DisplayBox(20, 25, 30, 30));
                renderer.Render(canvas, document, document.ModelSpace, view, options);

                while (CadImageCache.Get(picture.PictureKey, picture.Picture, false, null, 200)?.Width != 1024)
                {
                    renderer.Render(canvas, document, document.ModelSpace, view, options);
                    Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(60), "the larger picture is never ready");
                    Thread.Sleep(10);
                }

                Assert.NotSame(small, CadImageCache.Get(picture.PictureKey, picture.Picture, false, null, 200));
            }
        }

        private static CadPlotSettings OneToOne() =>
            new CadPlotSettings
            {
                Area = CadPlotArea.Window,
                Window = new DisplayBox(0, 0, 100, 60),
                FitToPaper = false,
                PaperUnits = 1,
                DrawingUnits = 1,
            };

        private static SKBitmap Plot(CadDocument document, double pixelsPerUnit)
        {
            CadPlotSettings settings = OneToOne();
            CadPlotPage page = CadPlotPage.Compute(document, document.ModelSpace, settings, DisplayBox.Empty);
            const int perMillimetre = 4;
            int width = (int)Math.Ceiling(page.SheetWidth * perMillimetre);
            int height = (int)Math.Ceiling(page.SheetHeight * perMillimetre);

            var bitmap = new SKBitmap(width, height);

            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(SKColors.White);
                renderer.RenderPlot(
                    canvas,
                    document,
                    document.ModelSpace,
                    page,
                    settings,
                    new Affine2(perMillimetre, 0.0, 0.0, -perMillimetre, 0.0, height),
                    pixelsPerUnit: pixelsPerUnit
                );
            }

            return bitmap;
        }

        /// <summary>The picture a plot of the output side given holds, asked for at a size so small that it is never played again.</summary>
        private static SKImage HeldByPlot(DisplayImage2 picture, int side) =>
            CadImageCache.Get(picture.PictureKey + "@" + side, picture.Picture, true, null, 1);

        private static bool Same(SKBitmap one, SKBitmap other)
        {
            if (one.Width != other.Width || one.Height != other.Height)
            {
                return false;
            }

            for (int y = 0; y < one.Height; y++)
            {
                for (int x = 0; x < one.Width; x++)
                {
                    if (one.GetPixel(x, y) != other.GetPixel(x, y))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        [Fact]
        public void APlot_AsksForThePixelsOfItsOutput()
        {
            if (!IsWindows)
            {
                return;
            }

            // At 4 pixels a millimetre the frame of 40 is 160 across: 256. Where a unit of the canvas is 3 pixels of the output
            // (a PDF page of points kept at 216 dots an inch) it is 480: 512.
            DisplayImage2 pixels = FrameOf(13, out CadDocument one);
            Plot(one, 1.0).Dispose();
            Assert.Equal(256, HeldByPlot(pixels, 256).Width);

            DisplayImage2 points = FrameOf(14, out CadDocument other);
            Plot(other, 3.0).Dispose();
            Assert.Equal(512, HeldByPlot(points, 512).Width);
        }

        [Fact]
        public void APlotAfterACanvasZoom_PlaysAtTheSizeOfItsOwnOutput_AsInAFreshCache()
        {
            if (!IsWindows)
            {
                return;
            }

            // The canvas zoomed in holds the picture at 1 024; a plot of a frame 160 pixels across is 256, as in a cache with nothing.
            DisplayImage2 shown = FrameOf(15, out CadDocument zoomed);
            var view = new CadView(200, 100);
            view.ZoomTo(new DisplayBox(20, 25, 30, 30));
            Render(zoomed, view);
            Assert.Equal(1024, Held(shown).Width);
            Plot(zoomed, 1.0).Dispose();
            Assert.Equal(256, HeldByPlot(shown, 256).Width);

            DisplayImage2 fresh = FrameOf(16, out CadDocument other);
            Plot(other, 1.0).Dispose();
            Assert.Equal(256, HeldByPlot(fresh, 256).Width);
        }

        [Fact]
        public void APlot_NeitherEnlargesNorReplacesThePictureTheCanvasHolds()
        {
            if (!IsWindows)
            {
                return;
            }

            DisplayImage2 picture = FrameOf(17, out CadDocument document);
            var view = new CadView(200, 100);
            view.ZoomTo(new DisplayBox(10, 20, 50, 40));
            Render(document, view);
            SKImage held = Held(picture);
            Assert.Equal(256, held.Width);

            // A plot far larger (12 pixels of output to a canvas unit: 1 920 across, played at the 2 048 of the side it asks for,
            // past the picture's own 1 772: a plot is not held to the 150 dots an inch of the picture's size) and one of a
            // PDF's size leave the canvas's picture as it was, and in a canvas drawn again.
            Plot(document, 12.0).Dispose();
            Plot(document, 3.0).Dispose();
            Assert.Same(held, Held(picture));
            Assert.Equal(2048, HeldByPlot(picture, 2048).Width);
            Render(document, view);
            Assert.Same(held, Held(picture));
        }

        [Fact]
        public void TwoPlotsOfOneOutput_AreTheSamePixels_WhateverTheCanvasHeldBetween()
        {
            if (!IsWindows)
            {
                return;
            }

            DisplayImage2 picture = FrameOf(18, out CadDocument document);

            using (SKBitmap first = Plot(document, 1.0))
            {
                var view = new CadView(200, 100);
                view.ZoomTo(new DisplayBox(20, 25, 30, 30));
                Render(document, view);
                Assert.Equal(1024, Held(picture).Width);

                using (SKBitmap second = Plot(document, 1.0))
                {
                    Assert.True(Same(first, second), "the second plot differs from the first");
                }
            }
        }

        private const System.Reflection.BindingFlags Private =
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;

        /// <summary>
        /// What waits at a semaphore now: the threads blocked in <c>Wait</c> and the callers waiting in <c>WaitAsync</c> without a
        /// thread. Read from the semaphore itself, so that the work of other tests on the pool, which comes and goes while this
        /// one measures, is never counted.
        /// </summary>
        private static void Waiters(SemaphoreSlim gate, out int blockedThreads, out int asyncWaiters)
        {
            Type type = typeof(SemaphoreSlim);
            object monitor = type.GetField("m_lockObj", Private)?.GetValue(gate);
            System.Reflection.FieldInfo count = type.GetField("m_waitCount", Private);
            System.Reflection.FieldInfo head = type.GetField("m_asyncHead", Private);
            Assert.True(
                monitor != null && count != null && head != null,
                "SemaphoreSlim has other private fields here"
            );

            lock (monitor)
            {
                blockedThreads = (int)count.GetValue(gate);
                asyncWaiters = 0;
                System.Reflection.FieldInfo next = null;

                for (object node = head.GetValue(gate); node != null; )
                {
                    next = next ?? node.GetType().GetField("Next", Private);
                    node = next.GetValue(node);
                    asyncWaiters++;
                }
            }
        }

        [Fact]
        [Trait("Category", "Timing")]
        public async Task ManyMetafilesAskedForTogether_WaitWithoutHoldingAThreadEach()
        {
            if (!IsWindows)
            {
                return;
            }

            byte[] bytes = Metafile(6);
            ThreadPool.GetMinThreads(out int minimum, out _);
            string[] keys = Enumerable.Range(0, minimum * 2 + 8).Select(_ => NewKey()).ToArray();

            // Both places to play in are taken, so that none of them can play: twice as many as the pool starts threads, and more.
            CadImageCache.MetafileGate.Wait();
            CadImageCache.MetafileGate.Wait();

            try
            {
                Waiters(CadImageCache.MetafileGate, out int blockedBefore, out int asyncBefore);

                foreach (string key in keys)
                {
                    Assert.Null(CadImageCache.Get(key, bytes, false, null, 100));
                }

                // Were each to wait for a place on a thread of the pool, they would sit on it: the first threads of the pool blocked in
                // the gate, the rest queued behind them. Waiting without a thread, every one is a waiter of the gate and none a thread
                // blocked in it. What else keeps the pool busy does not matter: only the gate is asked.
                int blocked;
                int waiting;
                var settle = Stopwatch.StartNew();

                while (true)
                {
                    Waiters(CadImageCache.MetafileGate, out blocked, out waiting);
                    blocked -= blockedBefore;
                    waiting -= asyncBefore;

                    if (blocked > 0 || waiting >= keys.Length || settle.Elapsed > TimeSpan.FromSeconds(30))
                    {
                        break;
                    }

                    await Task.Delay(5);
                }

                Assert.True(
                    blocked == 0,
                    blocked + " threads of the pool are blocked at the gate while the metafiles wait to be played"
                );
                Assert.True(
                    waiting >= keys.Length,
                    "only " + waiting + " of " + keys.Length + " metafiles wait at the gate to be played"
                );
            }
            finally
            {
                CadImageCache.MetafileGate.Release(2);
            }

            var stopwatch = Stopwatch.StartNew();

            foreach (string key in keys)
            {
                while (CadImageCache.Get(key, bytes, false, null, 100) == null)
                {
                    Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(60), "a metafile is never played");
                    Thread.Sleep(5);
                }
            }
        }
    }
}
