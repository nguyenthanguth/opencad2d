using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Pixel accuracy and 100 000-circle rendering performance guards for native circle and arc drawing in
    /// <see cref="SkiaCanvasRenderer"/> (PS-001 P2): full circles drawn with <see cref="SKCanvas.DrawCircle"/> and
    /// un-dashed arcs drawn with <see cref="SKCanvas.DrawArc"/> stay within antialiasing of flattened chords while
    /// avoiding per-circle <c>double[]</c> flattening allocations.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class CircleRenderSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public CircleRenderSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static SKBitmap RenderFlattenedReference(DisplayArc2 arc, Affine2 worldToScreen, int width, int height)
        {
            var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);

            using (var canvas = new SKCanvas(bitmap))
            using (
                var paint = new SKPaint
                {
                    Style = SKPaintStyle.Stroke,
                    Color = SKColors.White,
                    StrokeWidth = 1f,
                    IsAntialias = true,
                }
            )
            using (var builder = new SKPathBuilder())
            {
                canvas.Clear(SKColors.Black);
                double[] xy = arc.Flatten(0.3 / worldToScreen.Scale);
                int count = xy.Length / 2;

                if (count > 0)
                {
                    builder.MoveTo((float)worldToScreen.X(xy[0], xy[1]), (float)worldToScreen.Y(xy[0], xy[1]));

                    for (int i = 1; i < count; i++)
                    {
                        builder.LineTo(
                            (float)worldToScreen.X(xy[2 * i], xy[2 * i + 1]),
                            (float)worldToScreen.Y(xy[2 * i], xy[2 * i + 1])
                        );
                    }

                    if (arc.IsCircle)
                    {
                        builder.Close();
                    }
                }

                using (SKPath path = builder.Detach())
                {
                    canvas.DrawPath(path, paint);
                }
            }

            return bitmap;
        }

        private static SKBitmap RenderActual(DisplayArc2 arc, int width, int height)
        {
            var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
            CadDocument document = CadDocument.From(new DxfDatabase("AC1027"), "circle-check.dxf");
            var view = new CadView(width, height);
            view.ZoomTo(new DisplayBox(0.0, 0.0, width, height), 0.0);

            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(SKColors.Black);
                renderer.RenderItems(
                    canvas,
                    document,
                    document.ModelSpace,
                    view,
                    new CanvasOptions(),
                    new DisplayItem2[] { arc }
                );
            }

            return bitmap;
        }

        private static double DiffPercentOver32(SKBitmap a, SKBitmap b)
        {
            Assert.Equal(a.Width, b.Width);
            Assert.Equal(a.Height, b.Height);
            int total = a.Width * a.Height;
            int differing = 0;

            for (int y = 0; y < a.Height; y++)
            {
                for (int x = 0; x < a.Width; x++)
                {
                    SKColor ca = a.GetPixel(x, y);
                    SKColor cb = b.GetPixel(x, y);

                    if (
                        Math.Abs(ca.Red - cb.Red) > 32
                        || Math.Abs(ca.Green - cb.Green) > 32
                        || Math.Abs(ca.Blue - cb.Blue) > 32
                    )
                    {
                        differing++;
                    }
                }
            }

            return 100.0 * differing / total;
        }

        [Theory]
        [InlineData(0.5, 256.0, 256.0)]
        [InlineData(50.0, 256.0, 256.0)]
        [InlineData(5000.0, -4744.0, 256.0)]
        public void FullCirclesAtSmallMediumAndLargePixelRadii_MatchFlattenedPixelsWithinAntialiasing(
            double radius,
            double cx,
            double cy
        )
        {
            const int size = 512;
            var view = new CadView(size, size);
            view.ZoomTo(new DisplayBox(0.0, 0.0, size, size), 0.0);
            var style = new DisplayStyle(0xFFFFFF, 0.0, null);
            var circle = new DisplayArc2(cx, cy, radius, 0.0, 2.0 * Math.PI, style, "C1", "0");

            using (SKBitmap reference = RenderFlattenedReference(circle, view.DrawingToScreen, size, size))
            using (SKBitmap rendered = RenderActual(circle, size, size))
            {
                double diffPercent = DiffPercentOver32(reference, rendered);
                _output.WriteLine(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Circle r={0} px: differing pixels (>32) = {1:F4} %",
                        radius,
                        diffPercent
                    )
                );
                Assert.True(
                    diffPercent < 0.5,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Circle r={0} px differed by {1:F4} % (> 0.5 %).",
                        radius,
                        diffPercent
                    )
                );
            }
        }

        [Theory]
        [InlineData(50.0, 256.0, 256.0, 0.3, 2.2)]
        [InlineData(50.0, 256.0, 256.0, 1.0, -4.5)]
        [InlineData(5000.0, -4744.0, 256.0, -0.1, 0.2)]
        public void OpenArcs_MatchFlattenedPixelsWithinAntialiasing(
            double radius,
            double cx,
            double cy,
            double start,
            double sweep
        )
        {
            const int size = 512;
            var view = new CadView(size, size);
            view.ZoomTo(new DisplayBox(0.0, 0.0, size, size), 0.0);
            var style = new DisplayStyle(0xFFFFFF, 0.0, null);
            var arc = new DisplayArc2(cx, cy, radius, start, sweep, style, "A1", "0");

            using (SKBitmap reference = RenderFlattenedReference(arc, view.DrawingToScreen, size, size))
            using (SKBitmap rendered = RenderActual(arc, size, size))
            {
                double diffPercent = DiffPercentOver32(reference, rendered);
                _output.WriteLine(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Arc r={0} px start={1} sweep={2}: differing pixels (>32) = {3:F4} %",
                        radius,
                        start,
                        sweep,
                        diffPercent
                    )
                );
                Assert.True(
                    diffPercent < 0.5,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Arc r={0} px differed by {1:F4} % (> 0.5 %).",
                        radius,
                        diffPercent
                    )
                );
            }
        }

        [Fact]
        public void ArcsAndCirclesInRotatedMirroredAndNonUniformBlocks_MatchExpectedScreenOrientation()
        {
            const int size = 512;
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "CURVES" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 30.0));
            // Top-right quadrant arc (0 to 90 deg).
            block.AppendEntity(new DxfArc(new GeoPoint3(0, 0, 0), 45.0, 0.0, Math.PI / 2.0));

            // Plain, rotated +90 deg, mirrored X=-1, non-uniform (sx=1.5, sy=0.6).
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(120, 120, 0), block));
            database.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(360, 120, 0), block) { Rotation = Math.PI / 2.0 }
            );
            database.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(120, 360, 0), block)
                {
                    ScaleFactors = new GeoVector3(-1.0, 1.0, 1.0),
                }
            );
            database.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(360, 360, 0), block)
                {
                    ScaleFactors = new GeoVector3(1.5, 0.6, 1.0),
                }
            );

            CadDocument document = CadDocument.From(database, "arcs-transforms.dxf");
            var view = new CadView(size, size);
            view.ZoomTo(new DisplayBox(0.0, 0.0, size, size), 0.0);

            using (var bitmap = new SKBitmap(size, size, SKColorType.Rgba8888, SKAlphaType.Premul))
            {
                using (var canvas = new SKCanvas(bitmap))
                using (var renderer = new SkiaCanvasRenderer())
                {
                    renderer.Render(canvas, document, document.ModelSpace, view, new CanvasOptions());
                }

                // Helper checking whether any bright pixel sits within 2 px of drawing point (x, y).
                bool LitNear(double wx, double wy)
                {
                    int px = (int)Math.Round(view.DrawingToScreen.X(wx, wy));
                    int py = (int)Math.Round(view.DrawingToScreen.Y(wx, wy));

                    for (int dy = -2; dy <= 2; dy++)
                    {
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            SKColor c = bitmap.GetPixel(px + dx, py + dy);

                            if (c.Red > 64 || c.Green > 64 || c.Blue > 64)
                            {
                                return true;
                            }
                        }
                    }

                    return false;
                }

                double d45 = 45.0 * Math.Sqrt(0.5);

                // Plain at (120,120): arc in Q1 (+d45, +d45), NOT in Q2/Q3/Q4.
                Assert.True(LitNear(120 + d45, 120 + d45));
                Assert.False(LitNear(120 - d45, 120 + d45));
                Assert.False(LitNear(120 - d45, 120 - d45));

                // Rotated +90 deg at (360,120): arc moves to Q2 (-d45, +d45), NOT Q1.
                Assert.True(LitNear(360 - d45, 120 + d45));
                Assert.False(LitNear(360 + d45, 120 + d45));

                // Mirrored X=-1 at (120,360): arc moves to Q2 (-d45, +d45), NOT Q1.
                Assert.True(LitNear(120 - d45, 360 + d45));
                Assert.False(LitNear(120 + d45, 360 + d45));

                // Non-uniform (sx=1.5, sy=0.6) at (360,360): circle reaches (360 + 45, 360) and (360, 360 + 18), not (360, 360 + 35).
                Assert.True(LitNear(360 + 45.0, 360.0));
                Assert.True(LitNear(360.0, 360 + 18.0));
                Assert.False(LitNear(360.0, 360 + 35.0));
            }
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void OneHundredThousandCircles_DrawDirectlyWithoutFlatteningAllocations()
        {
            const int count = 100_000;
            const int columns = 500;
            const int rows = count / columns;
            const double spacing = 10.0;
            const double radius = 4.0;
            var style = new DisplayStyle(0xFFFFFF, 0.0, null);
            var items = new DisplayItem2[count];

            for (int i = 0; i < count; i++)
            {
                double cx = (i % columns + 0.5) * spacing;
                double cy = (i / columns + 0.5) * spacing;
                items[i] = new DisplayArc2(cx, cy, radius, 0.0, 2.0 * Math.PI, style, "C" + i, "0");
            }

            CadDocument document = CadDocument.From(new DxfDatabase("AC1027"), "circles-100k.dxf");
            var view = new CadView(1600, 1000);
            view.ZoomTo(new DisplayBox(0.0, 0.0, columns * spacing, rows * spacing), 0.0);
            var options = new CanvasOptions();

            using (var bitmap = new SKBitmap(1600, 1000, SKColorType.Rgba8888, SKAlphaType.Premul))
            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                // Warmup JIT.
                canvas.Clear(SKColors.Black);
                renderer.RenderItems(canvas, document, document.ModelSpace, view, options, items);

                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();
                canvas.Clear(SKColors.Black);
                renderer.RenderItems(canvas, document, document.ModelSpace, view, options, items);
                long allocated = GC.GetAllocatedBytesForCurrentThread() - beforeAlloc;

                double[] times = new double[3];

                for (int run = 0; run < times.Length; run++)
                {
                    var sw = Stopwatch.StartNew();
                    canvas.Clear(SKColors.Black);
                    renderer.RenderItems(canvas, document, document.ModelSpace, view, options, items);
                    sw.Stop();
                    times[run] = sw.Elapsed.TotalMilliseconds;
                }

                Array.Sort(times);
                _output.WriteLine(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "100 000 circles: median {0:F2} ms (runs {1:F2}, {2:F2}, {3:F2} ms), alloc {4:F1} KB",
                        times[1],
                        times[0],
                        times[1],
                        times[2],
                        allocated / 1024.0
                    )
                );

                // Flattening 100 000 circles allocates 100 000 double[] chord arrays (> 20 MB);
                // drawing directly with SKCanvas.DrawCircle allocates virtually nothing (< 1 MB).
                Assert.True(
                    allocated < 1024 * 1024,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Expected < 1024 KB allocated for 100 000 circles, got {0:F1} KB.",
                        allocated / 1024.0
                    )
                );
            }
        }
    }
}
