using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using SkiaSharp;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// What the frame of a large drawing no longer does: the one-pixel dots of a view of many small items written into the
    /// pixels, not drawn by a call for each run of one colour; and a frame of a few large pictures drawn in bands, as one of many
    /// lines is. Each is the same picture as before, and each is faster, in the cases measured below.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class CanvasFrameCutTests
    {
        private const int Width = 1200;
        private const int Height = 800;
        private readonly ITestOutputHelper _output;

        /// <summary>Initializes the tests with xUnit output.</summary>
        public CanvasFrameCutTests(ITestOutputHelper output) => _output = output;

        /// <summary>
        /// <paramref name="count"/> lines 0.4 mm long on a grid 10 mm apart across 500 columns, the colour changing every 6 lines
        /// through the seven first colours, as the blocks of a drawing in layers do: shown whole each is a dot.
        /// </summary>
        private static CadDocument Specks(int count)
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < count; i++)
            {
                double x = i % 500 * 10.0;
                double y = i / 500 * 10.0;
                var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 0.3, y + 0.2, 0));
                line.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)(1 + i / 6 % 7));
                db.ModelSpace.AppendEntity(line);
            }

            return CadDocument.From(db, "specks.dxf");
        }

        /// <summary>A bitmap file of 24 bits, 4 pixels across and 2 up: red on its left half, blue on its right.</summary>
        private static byte[] RedAndBlueBitmap()
        {
            const int width = 4;
            const int height = 2;
            int row = (width * 3 + 3) & ~3;
            var file = new List<byte>();
            file.AddRange(new byte[] { (byte)'B', (byte)'M' });
            file.AddRange(BitConverter.GetBytes(14 + 40 + row * height));
            file.AddRange(new byte[4]);
            file.AddRange(BitConverter.GetBytes(14 + 40));
            file.AddRange(BitConverter.GetBytes(40));
            file.AddRange(BitConverter.GetBytes(width));
            file.AddRange(BitConverter.GetBytes(height));
            file.AddRange(BitConverter.GetBytes((short)1));
            file.AddRange(BitConverter.GetBytes((short)24));
            file.AddRange(new byte[24]);

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    file.AddRange(x < 2 ? new byte[] { 0, 0, 255 } : new byte[] { 255, 0, 0 });
                }

                file.AddRange(new byte[row - width * 3]);
            }

            return file.ToArray();
        }

        /// <summary>
        /// <paramref name="count"/> OLE frames of a bitmap on a grid of 8 across, each 100 mm wide and 60 high at 120 mm apart, with
        /// no other item: a drawing of a few items that takes long to draw.
        /// </summary>
        private static CadDocument Sheets(int count)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            byte[] picture = RedAndBlueBitmap();

            for (int i = 0; i < count; i++)
            {
                double x = i % 8 * 120.0;
                double y = i / 8 * 80.0;
                var frame = new DxfOle2Frame(picture);
                database.ModelSpace.AppendEntity(frame);
                frame.Position3d = new DxfRectangle3d(
                    new GeoPoint3(x, y + 60.0, 0),
                    new GeoPoint3(x + 100.0, y + 60.0, 0),
                    new GeoPoint3(x, y, 0),
                    new GeoPoint3(x + 100.0, y, 0)
                );
            }

            return CadDocument.From(database, "sheets.dxf");
        }

        private static CadView Whole(CadDocument document)
        {
            var view = new CadView(Width, Height);
            view.ZoomTo(document.GetDisplay(document.ModelSpace).Bounds);
            return view;
        }

        /// <summary>The scene drawn as <see cref="SkiaCanvasRenderer.RenderScene"/> does through a canvas of its own, which no pixel is written outside of.</summary>
        private static void ThroughTheCanvas(
            SkiaCanvasRenderer renderer,
            SKBitmap bitmap,
            CadDocument document,
            CadView view,
            CanvasOptions options
        )
        {
            using (var surface = SKSurface.Create(bitmap.Info, bitmap.GetPixels(), bitmap.RowBytes))
            {
                renderer.RenderScene(surface.Canvas, document, document.ModelSpace, view, options);
                surface.Canvas.Flush();
            }
        }

        private static void IntoThePixels(
            SkiaCanvasRenderer renderer,
            SKBitmap bitmap,
            CadDocument document,
            CadView view,
            CanvasOptions options
        ) =>
            renderer.RenderSceneBanded(
                bitmap.Info,
                bitmap.GetPixels(),
                bitmap.RowBytes,
                document,
                document.ModelSpace,
                view,
                options
            );

        private static double Best(Action work, int runs)
        {
            double best = double.MaxValue;

            for (int i = 0; i < runs; i++)
            {
                GC.Collect();
                var watch = Stopwatch.StartNew();
                work();
                best = Math.Min(best, watch.Elapsed.TotalMilliseconds);
            }

            return best;
        }

        [Fact]
        public void DotsWrittenIntoThePixelsAreThePixelsTheCanvasDraws()
        {
            CadDocument document = Specks(20000);
            CadView view = Whole(document);
            var info = new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul);

            foreach (bool ids in new[] { false, true })
            {
                var options = new CanvasOptions();

                if (ids)
                {
                    // In id mode a pixel holds an id or none (alpha 0, for an id under 0): nothing blended, some dots not there.
                    options.IdOf = item =>
                        item.Handle == null ? -1
                        : (item.Handle.GetHashCode() & 1) == 0 ? -1
                        : 0x010203;
                }

                foreach (int bands in new[] { 1, 4 })
                {
                    using (var viaCanvas = new SKBitmap(info))
                    using (var viaPixels = new SKBitmap(info))
                    using (var renderer = new SkiaCanvasRenderer { ForceBands = bands })
                    {
                        // Drawn through RenderScene the canvas draws every dot; through RenderSceneBanded they are written. Every item is
                        // a dot, a pixel that no seam between bands cuts, so the pictures are one in any number of bands.
                        ThroughTheCanvas(renderer, viaCanvas, document, view, options);
                        IntoThePixels(renderer, viaPixels, document, view, options);
                        int differ = 0;

                        for (int y = 0; y < Height; y++)
                        {
                            for (int x = 0; x < Width; x++)
                            {
                                if (viaCanvas.GetPixel(x, y) != viaPixels.GetPixel(x, y))
                                {
                                    differ++;
                                }
                            }
                        }

                        Assert.True(
                            differ == 0,
                            string.Format(
                                CultureInfo.InvariantCulture,
                                "{0} band(s), ids {1}: {2} pixels differ",
                                bands,
                                ids,
                                differ
                            )
                        );
                    }
                }
            }
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void AFrameOfADotPerItemIsDrawnFasterWithTheDotsWrittenIntoThePixelsThanThroughTheCanvas()
        {
            // 300 000 lines, each a dot: a call each time the colour changes, which is every 6, was 50 000 calls and an array each.
            CadDocument document = Specks(300000);
            CadView view = Whole(document);
            var info = new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            var options = new CanvasOptions();

            using (var bitmap = new SKBitmap(info))
            using (var renderer = new SkiaCanvasRenderer { ForceBands = 1 })
            {
                IntoThePixels(renderer, bitmap, document, view, options);

                // The two are timed in turn, so a thread moved to a slower core of a hybrid processor slows both alike.
                double canvas = double.MaxValue;
                double pixels = double.MaxValue;
                for (int i = 0; i < 7; i++)
                {
                    canvas = Math.Min(
                        canvas,
                        Best(() => ThroughTheCanvas(renderer, bitmap, document, view, options), 1)
                    );
                    pixels = Math.Min(pixels, Best(() => IntoThePixels(renderer, bitmap, document, view, options), 1));
                }
                _output.WriteLine(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "300 000 dots: through the canvas {0:F1} ms, into the pixels {1:F1} ms, {2:F2} times",
                        canvas,
                        pixels,
                        canvas / pixels
                    )
                );

                // 1.3 times is below the least measured (1.6 on net48 for dots in runs of six), above noise.
                Assert.True(
                    canvas / pixels >= 1.3,
                    "through the canvas " + canvas + " ms, into the pixels " + pixels + " ms"
                );
            }
        }

        [Fact]
        public void AFrameOfFewLargePicturesIsDrawnInBandsAndOneOfTinyPicturesIsNot()
        {
            CadDocument document = Sheets(40);
            var view = new CadView(Width, Height);

            using (var renderer = new SkiaCanvasRenderer { Processors = 8 })
            {
                // Forty frames of about 110 by 66 pixels, 40 items: each takes as long as a hundred lines, 4 000 in all.
                view.ZoomTo(document.GetDisplay(document.ModelSpace).Bounds);
                Assert.InRange(renderer.BandsFor(document, document.ModelSpace, view, Height), 2, 8);

                // The same drawing seen from so far that each frame is under a pixel: 8 items' worth each, 320 in all.
                view.ZoomAt(Width / 2.0, Height / 2.0, 0.001);
                Assert.Equal(1, renderer.BandsFor(document, document.ModelSpace, view, Height));
            }
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void AFrameOfFewLargePicturesIsDrawnFasterInBandsThanByOneThread()
        {
            if (Environment.ProcessorCount < 4)
            {
                return;
            }

            CadDocument document = Sheets(64);
            CadView view = Whole(document);
            var info = new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            var options = new CanvasOptions();

            using (var bitmap = new SKBitmap(info))
            using (var renderer = new SkiaCanvasRenderer())
            {
                // Pictures are made on first use: the first frames draw what is there as it comes.
                renderer.LazyImages = false;
                renderer.ForceBands = 1;
                IntoThePixels(renderer, bitmap, document, view, options);
                double single = Best(() => IntoThePixels(renderer, bitmap, document, view, options), 5);

                // As the canvas draws it: the bands the frame says.
                renderer.ForceBands = 0;
                Assert.True(renderer.BandsFor(document, document.ModelSpace, view, Height) >= 2);
                IntoThePixels(renderer, bitmap, document, view, options);
                double banded = Best(() => IntoThePixels(renderer, bitmap, document, view, options), 5);
                _output.WriteLine(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "64 sheets: one thread {0:F1} ms, in {1} bands {2:F1} ms, {3:F2} times",
                        single,
                        renderer.LastBands,
                        banded,
                        single / banded
                    )
                );
                Assert.True(single / banded >= 1.5, "one thread " + single + " ms, in bands " + banded + " ms");
            }
        }

        [Fact]
        public void TheBoxesAFrameLooksAtFirstNeverLeaveOutAnItemTheBandReaches()
        {
            // Lines of every length and slope on and across the seams between bands, in the picture of 6 bands, against 6 bands of
            // the picture drawn on the one thread: the rows of the bands, cut where they are, hold the same pixels.
            var db = new DxfDatabase("AC1027");
            var random = new Random(7);

            for (int i = 0; i < 4000; i++)
            {
                double x = random.NextDouble() * 4000.0;
                double y = random.NextDouble() * 2400.0;
                double length =
                    i % 3 == 0 ? 0.3
                    : i % 3 == 1 ? 40.0
                    : 900.0;
                double angle = random.NextDouble() * Math.PI;
                var line = new DxfLine(
                    new GeoPoint3(x, y, 0),
                    new GeoPoint3(x + length * Math.Cos(angle), y + length * Math.Sin(angle), 0)
                );
                line.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)(1 + i % 7));
                db.ModelSpace.AppendEntity(line);
            }

            CadDocument document = CadDocument.From(db, "boxes.dxf");
            CadView view = Whole(document);
            var info = new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            var options = new CanvasOptions { ShowLineWeights = true };

            using (var one = new SKBitmap(info))
            using (var six = new SKBitmap(info))
            using (var renderer = new SkiaCanvasRenderer())
            {
                renderer.ForceBands = 1;
                IntoThePixels(renderer, one, document, view, options);
                renderer.ForceBands = 6;
                IntoThePixels(renderer, six, document, view, options);
                int far = 0;

                for (int y = 0; y < Height; y++)
                {
                    for (int x = 0; x < Width; x++)
                    {
                        SKColor p = one.GetPixel(x, y);
                        SKColor q = six.GetPixel(x, y);

                        if (
                            Math.Abs(p.Red - q.Red) > 32
                            || Math.Abs(p.Green - q.Green) > 32
                            || Math.Abs(p.Blue - q.Blue) > 32
                        )
                        {
                            far++;
                        }
                    }
                }

                // A line cut by a seam comes out a shade different (by 8 of 255 at the most measured, on a quarter of a frame of
                // long lines); one left out whole would differ over its length by the whole of its colour.
                Assert.Equal(0, far);
            }
        }
    }
}
