using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    [Collection(ViewerSpeedCollection.Name)]
    public class HighlightSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public HighlightSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        /// <summary>
        /// All of a drawing of 100 000 entities selected and drawn highlighted over its picture at its extents, 1 600 by 1 000
        /// pixels, as the canvas draws a selection: by several threads at once, pixel for pixel as one thread draws it, and
        /// where there are 4 processors or more and three quarters of the threads run at once (a spin of the same threads shows it), in at most
        /// three quarters of one thread's time; where the machine is too busy for that, only the pixels are compared. Each way is the best of three
        /// runs, each run after a full collection and with none let in while it runs. On the maintainer's 24 processors under
        /// .NET Framework 4.8 one thread takes about 300 ms and the threads 150; the times are written to the test's output.
        /// </summary>
        [Fact]
        [Trait("Category", "Timing")]
        public void AllOfAHundredThousandEntitiesSelected_AreHighlightedByThreadsPixelForPixelAsByOne()
        {
            double runningBefore = ThreadsRunningAtOnce();
            CadDocument document = CadDocument.From(DxfDatabase.Parse(BigDrawing.Text(100000)), "speed-100k.dxf");
            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            var handles = new List<string>();

            foreach (DxfEntity entity in document.ModelSpace.Block)
            {
                handles.Add(entity.Handle);
            }

            var view = new CadView(1600, 1000);
            view.ZoomTo(list.Bounds);
            var options = new CanvasOptions();
            byte[] alone = null,
                together = null;
            double one = double.MaxValue,
                threads = double.MaxValue;
            var ones = new List<double>();
            var threadRuns = new List<double>();

            using (var bitmap = new SKBitmap(1600, 1000))
            using (var canvas = new SKCanvas(bitmap))
            using (SKPixmap pixels = bitmap.PeekPixels())
            using (var renderer = new SkiaCanvasRenderer())
            {
                renderer.RenderScene(canvas, document, document.ModelSpace, view, options);
                byte[] scene = bitmap.Bytes;

                for (int run = 0; run < Runs; run++)
                {
                    Marshal.Copy(scene, 0, bitmap.GetPixels(), scene.Length);
                    ones.Add(
                        Time(() =>
                            renderer.RenderHighlight(
                                canvas,
                                document,
                                document.ModelSpace,
                                view,
                                options,
                                handles,
                                false
                            )
                        )
                    );
                    one = Math.Min(one, ones[ones.Count - 1]);
                    alone = bitmap.Bytes;
                    Marshal.Copy(scene, 0, bitmap.GetPixels(), scene.Length);
                    threadRuns.Add(
                        Time(() =>
                            renderer.RenderHighlight(
                                canvas,
                                document,
                                document.ModelSpace,
                                view,
                                options,
                                handles,
                                false,
                                pixels
                            )
                        )
                    );
                    threads = Math.Min(threads, threadRuns[threadRuns.Count - 1]);
                    together = bitmap.Bytes;
                }

                Assert.NotEqual(scene, alone);
            }

            _output.WriteLine(
                "one thread "
                    + one.ToString("0")
                    + " ms, "
                    + Math.Min(16, Environment.ProcessorCount)
                    + " threads "
                    + threads.ToString("0")
                    + " ms"
            );
            Assert.Equal(alone, together);

            // Threads can only beat one where the processors are free: with other builds on the machine the pool gets one or two of
            // them and runs no faster than one thread. So the speed-up is asked of the threads where a spin of the same threads shows
            // at least three quarters of them running at once before the runs and after them, and where it does not (the pool is then slower than one thread, 2 974 ms to 560 seen) only the pixels are compared.
            double running = Math.Min(runningBefore, ThreadsRunningAtOnce());
            _output.WriteLine("threads running at once " + running.ToString("0.0"));

            if (Environment.ProcessorCount >= 4 && running >= Math.Min(16, Environment.ProcessorCount) * 3 / 4.0)
            {
                Assert.True(
                    threads < one * 3 / 4,
                    "threads "
                        + threads
                        + " ms, one thread "
                        + one
                        + " ms (every run: one thread "
                        + SpeedGuard.Describe(ones)
                        + "; threads "
                        + SpeedGuard.Describe(threadRuns)
                        + ")"
                );
            }
        }

        /// <summary>
        /// A block of 1 500 lines, each followed by a dot (a circle of radius 0.1, under half a pixel at one pixel to the unit),
        /// clipped to a triangle, as a sheet of a plan comes in as an XREF: the lines are bounded by the view and are the items a
        /// highlight draws one by one, with the dots between them.
        /// </summary>
        private static CadDocument ClippedBlockOfLinesAndDots(
            out List<string> handles,
            int pairs = 1500,
            int columns = 50
        )
        {
            var database = new DxfDatabase("AC1027");
            database.XclipFrame = 0;
            var block = new DxfBlockTableRecord { Name = "SHEET" };
            database.BlockTable.Add(block);

            for (int k = 0; k < pairs; k++)
            {
                double x = 10 + (k % columns) * (1500.0 / columns);
                double y = 10 + (k / columns) * (850.0 * columns / pairs);
                block.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 12, y + 9, 0)));
                block.AppendEntity(new DxfCircle(new GeoPoint3(x + 20, y + 3, 0), new GeoVector3(0, 0, 1), 0.1));
            }

            // A dot outside the clip, the last of the block: the highlight leaves it out.
            block.AppendEntity(new DxfCircle(new GeoPoint3(20.5, 900.5, 0), new GeoVector3(0, 0, 1), 0.1));

            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);
            insert.ClipTo(
                new[] { new GeoPoint2(0, 0), new GeoPoint2(1600, 0), new GeoPoint2(800, 1000) },
                GeoTransform3.Identity
            );
            handles = new List<string> { insert.Handle };
            return CadDocument.From(database, "sheet-clip.dxf");
        }

        /// <summary>
        /// The block reference of <see cref="ClippedBlockOfLinesAndDots"/> hovered, as the canvas draws the entity under the cursor,
        /// 1 600 by 1 000 pixels: the pixels are those of the highlight with the canvas given no pixels to write the dots into, and
        /// the best of five runs takes under 60 ms. A dot is drawn whole, with no clip, so each dot between two lines took the clip
        /// off and the next line put it on again, 3 000 times: see the times in the output of the test, where the
        /// whole sheet of a plan under the cursor took 300 to 1 200 ms to highlight and the mouse stuttered.
        /// </summary>
        [Fact]
        [Trait("Category", "Timing")]
        public void ABlockOfLinesAndDotsUnderAClip_IsHighlightedWithTheClipPutOnOnce_PixelForPixelAsWithoutDirectDots()
        {
            CadDocument document = ClippedBlockOfLinesAndDots(out List<string> handles);
            var view = new CadView(1600, 1000);
            view.ZoomTo(new DisplayBox(0, 0, 1600, 1000), 0.0);
            var options = new CanvasOptions();
            byte[] withoutPixels;
            byte[] withPixels;
            TimeSpan best;

            using (var bitmap = new SKBitmap(1600, 1000))
            using (var canvas = new SKCanvas(bitmap))
            using (SKPixmap pixels = bitmap.PeekPixels())
            using (var renderer = new SkiaCanvasRenderer())
            {
                renderer.RenderScene(canvas, document, document.ModelSpace, view, options);
                byte[] scene = bitmap.Bytes;
                renderer.RenderHighlight(canvas, document, document.ModelSpace, view, options, handles, true);
                withoutPixels = bitmap.Bytes;
                Assert.NotEqual(scene, withoutPixels);
                best = SpeedGuard.AssertWithin(
                    0.06,
                    () =>
                    {
                        Marshal.Copy(scene, 0, bitmap.GetPixels(), scene.Length);
                        renderer.RenderHighlight(
                            canvas,
                            document,
                            document.ModelSpace,
                            view,
                            options,
                            handles,
                            true,
                            pixels
                        );
                    },
                    attempts: 5
                );
                withPixels = bitmap.Bytes;

                // The dot outside the clip (pixel 20, 99) keeps the colour the scene gave it: a dot is left out where its middle is
                // outside the clip, written into the pixels or not.
                int outside = 4 * (99 * 1600 + 20);
                Assert.Equal(scene.Skip(outside).Take(4), withPixels.Skip(outside).Take(4));
            }

            _output.WriteLine("highlight of the block: best " + best.TotalMilliseconds.ToString("0.0") + " ms");
            Assert.Equal(withoutPixels, withPixels);
        }

        /// <summary>
        /// The same block with 12 000 lines and dots in turn, so many that the highlight is drawn by several threads, each tile with
        /// its own clip of the block: the pixels are those of one thread drawing with the dots through the canvas. Each thread
        /// took its clip off and put it on again at each dot, as one thread did: 200 ms before, 12 ms after, the best of five runs
        /// on 24 processors; the limit is 60 ms.
        /// </summary>
        [Fact]
        [Trait("Category", "Timing")]
        public void ABlockOfThousandsOfLinesAndDotsUnderAClip_HighlightedByThreads_IsPixelForPixelThatOfOneThread()
        {
            CadDocument document = ClippedBlockOfLinesAndDots(out List<string> handles, 6000, 100);
            var view = new CadView(1600, 1000);
            view.ZoomTo(new DisplayBox(0, 0, 1600, 1000), 0.0);
            var options = new CanvasOptions();
            byte[] alone;
            byte[] together;
            TimeSpan best;
            int tiles = 0;

            using (var bitmap = new SKBitmap(1600, 1000))
            using (var canvas = new SKCanvas(bitmap))
            using (SKPixmap pixels = bitmap.PeekPixels())
            using (var renderer = new SkiaCanvasRenderer())
            {
                renderer.RenderScene(canvas, document, document.ModelSpace, view, options);
                byte[] scene = bitmap.Bytes;
                renderer.RenderHighlight(canvas, document, document.ModelSpace, view, options, handles, true);
                alone = bitmap.Bytes;
                Assert.NotEqual(scene, alone);
                best = SpeedGuard.AssertWithin(
                    TileLimitSeconds,
                    () =>
                    {
                        Marshal.Copy(scene, 0, bitmap.GetPixels(), scene.Length);
                        renderer.RenderHighlight(
                            canvas,
                            document,
                            document.ModelSpace,
                            view,
                            options,
                            handles,
                            true,
                            pixels
                        );
                        tiles = renderer.LastHighlightTiles;
                    },
                    attempts: 5
                );
                together = bitmap.Bytes;
            }

            _output.WriteLine(
                "highlight of the block by threads: best "
                    + best.TotalMilliseconds.ToString("0.0")
                    + " ms in "
                    + tiles
                    + " tiles"
            );
            Assert.Equal(alone, together);

            // The run that was within the limit was drawn by threads, not by the calling thread alone (which, with dots written into
            // the pixels, would be inside the limit too). Below four processors the two or three tiles of this block are too uneven
            // for the tile path, which leaves a tile that would hold more than half the items to the calling thread.
            if (Environment.ProcessorCount >= 4)
            {
                Assert.True(tiles > 1, "the highlight was drawn by the calling thread alone, not by tiles");
            }
        }

        private const double TileLimitSeconds = 0.06;

        private const int Runs = 3;

        /// <summary>
        /// How many of the threads the highlight uses really run at once now: the time one thread takes to spin a fixed number of
        /// turns, over the time the same spin takes on all of them at once, times their number; the best of three. 16 on 16 free
        /// processors, 2 where two are free.
        /// </summary>
        private static double ThreadsRunningAtOnce()
        {
            int count = Math.Min(16, Environment.ProcessorCount);
            double best = 0.0;

            for (int run = 0; run < Runs; run++)
            {
                double alone = Spin(1);
                double together = Spin(count);
                best = Math.Max(best, count * alone / together);
            }

            return best;
        }

        /// <summary>The milliseconds that <paramref name="threads"/> threads take, each spinning the same number of turns.</summary>
        private static double Spin(int threads)
        {
            var workers = new System.Threading.Thread[threads];
            double sink = 0.0;

            for (int i = 0; i < threads; i++)
            {
                workers[i] = new System.Threading.Thread(() =>
                {
                    double x = 1.0;

                    for (int k = 0; k < 20000000; k++)
                    {
                        x = x * 1.0000001 + 1e-9;
                    }

                    sink += x;
                });
            }

            var watch = Stopwatch.StartNew();

            foreach (System.Threading.Thread worker in workers)
            {
                worker.Start();
            }

            foreach (System.Threading.Thread worker in workers)
            {
                worker.Join();
            }

            return watch.Elapsed.TotalMilliseconds + (sink < 0 ? 1 : 0);
        }

        /// <summary>The milliseconds a drawing takes, timed after a full collection and with none let in while it runs.</summary>
        private static double Time(Action draw)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            GC.TryStartNoGCRegion(200L * 1024 * 1024);
            var watch = Stopwatch.StartNew();
            draw();
            double elapsed = watch.Elapsed.TotalMilliseconds;

            // A collection the drawing forced may leave the region open although the latency mode no longer says so
            // (seen under .NET Framework 4.8 with other tests running beside this one), so it is ended in any case.
            try
            {
                GC.EndNoGCRegion();
            }
            catch (InvalidOperationException) { }

            return elapsed;
        }
    }
}
