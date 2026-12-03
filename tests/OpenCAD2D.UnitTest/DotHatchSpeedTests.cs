using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Timing and allocation guards for dense dot-only hatches (500 000 dots tinted instead of drawn dot by dot) and
    /// thread-static path reuse in <see cref="SkiaCanvasRenderer"/> for filled rings.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class DotHatchSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public DotHatchSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void AFiveHundredThousandDotHatchAtDenseZoom_IsTintedWithinSpeedBudget()
        {
            const int columns = 1000;
            const int rows = 500;
            const double spacing = 1.5;
            double width = columns * spacing;
            double height = rows * spacing;

            var xy = new double[columns * rows * 4];
            int k = 0;

            for (int r = 0; r < rows; r++)
            {
                double y = (r + 0.5) * spacing;

                for (int c = 0; c < columns; c++)
                {
                    double x = (c + 0.5) * spacing;
                    xy[k++] = x;
                    xy[k++] = y;
                    xy[k++] = x;
                    xy[k++] = y;
                }
            }

            var style = new DisplayStyle(0xFF0000, 0.0, null);
            var hatch = new DisplaySegments2(xy, style, "H1", "0")
            {
                Rings = new[] { new[] { 0.0, 0.0, width, 0.0, width, height, 0.0, height } },
            };
            var items = new DisplayItem2[] { hatch };
            CadDocument document = CadDocument.From(new DxfDatabase("AC1018"), "dots-500k.dxf");
            var view = new CadView(800, 400);
            view.ZoomTo(new DisplayBox(0, 0, width, height), 0.0);
            var options = new CanvasOptions();

            using (var bitmap = new SKBitmap(800, 400, SKColorType.Rgba8888, SKAlphaType.Premul))
            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                // Warmup JIT and Spacings cache.
                canvas.Clear(SKColors.Black);
                renderer.RenderItems(canvas, document, document.ModelSpace, view, options, items);

                TimeSpan best = SpeedGuard.AssertWithin(0.05, () =>
                {
                    canvas.Clear(SKColors.Black);
                    renderer.RenderItems(canvas, document, document.ModelSpace, view, options, items);
                });

                _output.WriteLine(
                    "500 000-dot hatch dense render: "
                        + best.TotalMilliseconds.ToString("0.00", CultureInfo.InvariantCulture)
                        + " ms"
                );

                // At zoom = 800 / 1500 = 0.533 px/unit, spacing * zoom = 0.8 px (< 1 px), so squared coverage saturates to full red.
                SKColor tint = bitmap.GetPixel(400, 200);
                Assert.Equal(255, tint.Red);
                Assert.Equal(0, tint.Green);
                Assert.Equal(0, tint.Blue);
                Assert.Equal(tint, bitmap.GetPixel(100, 100));
                Assert.Equal(tint, bitmap.GetPixel(700, 300));
            }
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TenThousandFilledRingsHighlighted_ReuseThreadPathWithoutPerItemPathAllocations()
        {
            const int count = 10_000;
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "FILLS" };
            database.BlockTable.Add(block);

            for (int i = 0; i < count; i++)
            {
                double x = (i % 100) * 10.0;
                double y = (i / 100) * 10.0;
                var hatch = new DxfHatch();
                hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
                hatch.AppendLoop(
                    DxfHatchLoopTypes.External,
                    new[]
                    {
                        new GeoPoint2(x + 1.0, y + 1.0),
                        new GeoPoint2(x + 9.0, y + 1.0),
                        new GeoPoint2(x + 9.0, y + 9.0),
                        new GeoPoint2(x + 1.0, y + 9.0),
                    },
                    null
                );
                hatch.ColorIndex = 1;
                block.AppendEntity(hatch);
            }

            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);
            CadDocument document = CadDocument.From(database, "fills-10k.dxf");
            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            var view = new CadView(1000, 1000);
            view.ZoomTo(list.Bounds, 0.0);
            var options = new CanvasOptions();
            var handles = new[] { insert.Handle };

            using (var bitmap = new SKBitmap(1000, 1000, SKColorType.Rgba8888, SKAlphaType.Premul))
            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                // Warmup.
                renderer.RenderHighlight(canvas, document, document.ModelSpace, view, options, handles, true);

                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                long before = GC.GetAllocatedBytesForCurrentThread();
                renderer.RenderHighlight(canvas, document, document.ModelSpace, view, options, handles, true);
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

                _output.WriteLine(
                    "10 000 solid fills hover alloc: "
                        + (allocated / 1024.0).ToString("0.0", CultureInfo.InvariantCulture)
                        + " KB"
                );

                // Without thread-static path reuse, 10 000 SKPathBuilder + SKPath pairs allocate > 2.2 MB;
                // reusing the thread path cuts per-item allocations in half (well under 1.4 MB).
                Assert.True(
                    allocated < 1400 * 1024,
                    "Expected < 1400 KB allocated for 10 000 fills, got "
                        + (allocated / 1024.0).ToString("0.0", CultureInfo.InvariantCulture)
                        + " KB."
                );
            }
        }
    }
}
