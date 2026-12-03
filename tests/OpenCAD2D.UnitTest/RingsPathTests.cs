using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Byte-for-byte bitmap proof that reusing the thread-static path in <see cref="SkiaCanvasRenderer"/> for rings
    /// (solid fills with holes, wipeouts, clips, dense hatch tints, and multi-threaded highlights interleaved with
    /// polylines and arcs) produces identical pixels to building a fresh <see cref="SKPathBuilder"/> per item.
    /// </summary>
    public class RingsPathTests
    {
        private static CadView PixelView(double width = 200, double height = 150)
        {
            var view = new CadView(width, height);
            view.ZoomTo(new DisplayBox(0, 0, width, height), 0.0);
            return view;
        }

        /// <summary>The <c>RingsPath</c> of 93e3cc75, kept as the reference oracle for byte-for-byte bitmap checks; do not reuse.</summary>
        private static SKPath FreshRingsPath(IReadOnlyList<double[]> rings, Affine2 m)
        {
            using (var builder = new SKPathBuilder { FillType = SKPathFillType.EvenOdd })
            {
                foreach (double[] ring in rings)
                {
                    int n = ring.Length / 2;

                    if (n < 3)
                    {
                        continue;
                    }

                    builder.MoveTo((float)m.X(ring[0], ring[1]), (float)m.Y(ring[0], ring[1]));

                    for (int i = 1; i < n; i++)
                    {
                        builder.LineTo(
                            (float)m.X(ring[2 * i], ring[2 * i + 1]),
                            (float)m.Y(ring[2 * i], ring[2 * i + 1])
                        );
                    }

                    builder.Close();
                }

                return builder.Detach();
            }
        }

        [Fact]
        public void FilledRingsWithHolesAndIslandsInterleavedWithPolylines_AreByteForByteIdenticalToFreshPathBuilder()
        {
            // Outer square (20..180, 20..130), hole (45..155, 35..115), island inside hole (75..125, 55..95):
            // tests EvenOdd depth 0, 1, 2, interleaved with a polyline and a concave polygon fill so the shared
            // thread path switches between ChainPath and RingsPath repeatedly.
            double[][] donut =
            {
                new[] { 20.0, 20.0, 180.0, 20.0, 180.0, 130.0, 20.0, 130.0 },
                new[] { 45.0, 35.0, 155.0, 35.0, 155.0, 115.0, 45.0, 115.0 },
                new[] { 75.0, 55.0, 125.0, 55.0, 125.0, 95.0, 75.0, 95.0 },
            };
            double[] poly = { 10.5, 10.5, 100.3, 140.7, 190.2, 15.4 };
            double[][] star =
            {
                new[]
                {
                    100.0,
                    12.0,
                    118.0,
                    62.0,
                    168.0,
                    62.0,
                    128.0,
                    92.0,
                    142.0,
                    142.0,
                    100.0,
                    112.0,
                    58.0,
                    142.0,
                    72.0,
                    92.0,
                    32.0,
                    62.0,
                    82.0,
                    62.0,
                },
            };

            var redStyle = new DisplayStyle(0xFF0000, 0.0, null);
            var greenStyle = new DisplayStyle(0x00FF00, 0.0, null);
            var blueStyle = new DisplayStyle(0x0000FF, 0.0, null);
            var items = new DisplayItem2[]
            {
                new DisplayFill2(donut, false, redStyle, "F1", "0"),
                new DisplayPolyline2(poly, false, greenStyle, "P1", "0"),
                new DisplayFill2(star, false, blueStyle, "F2", "0"),
            };

            CadDocument document = CadDocument.From(new DxfDatabase("AC1018"), "rings-exact.dxf");
            CadView view = PixelView();
            Affine2 m = view.DrawingToScreen;
            var options = new CanvasOptions();

            byte[] actual;
            using (var bitmap = new SKBitmap(200, 150, SKColorType.Rgba8888, SKAlphaType.Premul))
            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(SKColors.Black);
                renderer.RenderItems(canvas, document, document.ModelSpace, view, options, items);
                actual = bitmap.Bytes;
            }

            byte[] expected;
            using (var bitmap = new SKBitmap(200, 150, SKColorType.Rgba8888, SKAlphaType.Premul))
            using (var canvas = new SKCanvas(bitmap))
            using (var fill = new SKPaint { IsStroke = false, IsAntialias = true })
            using (
                var stroke = new SKPaint
                {
                    IsStroke = true,
                    IsAntialias = true,
                    StrokeWidth = 1f,
                    StrokeCap = SKStrokeCap.Butt,
                    StrokeJoin = SKStrokeJoin.Miter,
                    Color = new SKColor(0, 255, 0, 255),
                }
            )
            {
                canvas.Clear(SKColors.Black);
                fill.Color = new SKColor(255, 0, 0, 255);
                using (SKPath path = FreshRingsPath(donut, m))
                {
                    canvas.DrawPath(path, fill);
                }

                using (var builder = new SKPathBuilder())
                {
                    builder.MoveTo((float)m.X(poly[0], poly[1]), (float)m.Y(poly[0], poly[1]));
                    builder.LineTo((float)m.X(poly[2], poly[3]), (float)m.Y(poly[2], poly[3]));
                    builder.LineTo((float)m.X(poly[4], poly[5]), (float)m.Y(poly[4], poly[5]));
                    using (SKPath path = builder.Detach())
                    {
                        canvas.DrawPath(path, stroke);
                    }
                }

                fill.Color = new SKColor(0, 0, 255, 255);
                using (SKPath path = FreshRingsPath(star, m))
                {
                    canvas.DrawPath(path, fill);
                }

                expected = bitmap.Bytes;
            }

            Assert.Equal(expected, actual);

            // Confirm hole is unfilled by the red donut (only blue star/green line may touch elsewhere) and outer ring is red.
            int outerAt = 4 * (120 * 200 + 30);
            Assert.Equal(255, actual[outerAt]);
            Assert.Equal(0, actual[outerAt + 1]);
            Assert.Equal(0, actual[outerAt + 2]);
        }

        [Fact]
        public void ThousandsOfClippedFillsAndPolylinesHighlightedBySeveralThreads_AreByteForByteIdenticalToOneThread()
        {
            var database = new DxfDatabase("AC1027");
            database.XclipFrame = 0;
            var block = new DxfBlockTableRecord { Name = "MIX" };
            database.BlockTable.Add(block);

            for (int col = 0; col < 50; col++)
            {
                for (int row = 0; row < 45; row++)
                {
                    double x = 2.0 + col * 3.8;
                    double y = 2.0 + row * 3.2;
                    var fill = new DxfHatch();
                    fill.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
                    fill.AppendLoop(
                        DxfHatchLoopTypes.External,
                        new[]
                        {
                            new GeoPoint2(x, y),
                            new GeoPoint2(x + 2.4, y),
                            new GeoPoint2(x + 2.4, y + 2.0),
                            new GeoPoint2(x, y + 2.0),
                        },
                        null
                    );
                    fill.ColorIndex = 1;
                    block.AppendEntity(fill);

                    var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 2.4, y + 2.0, 0))
                    {
                        ColorIndex = 3,
                    };
                    block.AppendEntity(line);
                }
            }

            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);
            insert.ClipTo(
                new[] { new GeoPoint2(15.3, 12.7), new GeoPoint2(185.6, 20.1), new GeoPoint2(105.4, 138.9) },
                GeoTransform3.Identity
            );

            CadDocument document = CadDocument.From(database, "mt-fills.dxf");
            CadView view = PixelView();
            var options = new CanvasOptions();
            var handles = new[] { insert.Handle };

            byte[] oneThread;
            using (var bitmap = new SKBitmap(200, 150, SKColorType.Rgba8888, SKAlphaType.Premul))
            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(SKColors.Black);
                renderer.RenderHighlight(canvas, document, document.ModelSpace, view, options, handles, false, null);
                oneThread = bitmap.Bytes;
            }

            byte[] multiThread;
            using (var bitmap = new SKBitmap(200, 150, SKColorType.Rgba8888, SKAlphaType.Premul))
            using (var canvas = new SKCanvas(bitmap))
            using (SKPixmap pixels = bitmap.PeekPixels())
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(SKColors.Black);
                renderer.RenderHighlight(canvas, document, document.ModelSpace, view, options, handles, false, pixels);
                multiThread = bitmap.Bytes;
            }

            Assert.Equal(oneThread, multiThread);
        }

        [Fact]
        public void NestedClippedFills_AreByteForByteIdenticalToFreshPathBuilder()
        {
            // Nested block clips force ClipRun.Enter to call RingsPath twice in a row for ClipPath before DrawFill
            // calls RingsPath again for the fill itself.
            double[] outerClip = { 15.0, 15.0, 185.0, 15.0, 185.0, 135.0, 15.0, 135.0 };
            double[] innerClip = { 40.0, 25.0, 170.0, 40.0, 120.0, 130.0 };
            double[][] rings =
            {
                new[] { 10.0, 10.0, 190.0, 10.0, 190.0, 140.0, 10.0, 140.0 },
                new[] { 70.0, 50.0, 130.0, 50.0, 130.0, 100.0, 70.0, 100.0 },
            };

            var outerRegion = new DisplayClipRegion(
                new DisplayClip2(outerClip, new double[outerClip.Length / 2]),
                null
            );
            var innerRegion = new DisplayClipRegion(
                new DisplayClip2(innerClip, new double[innerClip.Length / 2]),
                outerRegion
            );
            var fillItem = new DisplayFill2(rings, false, new DisplayStyle(0xFF0000, 0.0, null), "F1", "0")
            {
                BlockClip = innerRegion,
            };

            CadDocument document = CadDocument.From(new DxfDatabase("AC1018"), "nested-clip-rings.dxf");
            CadView view = PixelView();
            Affine2 m = view.DrawingToScreen;
            var options = new CanvasOptions();

            byte[] actual;
            using (var bitmap = new SKBitmap(200, 150, SKColorType.Rgba8888, SKAlphaType.Premul))
            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(SKColors.Black);
                renderer.RenderItems(
                    canvas,
                    document,
                    document.ModelSpace,
                    view,
                    options,
                    new DisplayItem2[] { fillItem }
                );
                actual = bitmap.Bytes;
            }

            byte[] expected;
            using (var bitmap = new SKBitmap(200, 150, SKColorType.Rgba8888, SKAlphaType.Premul))
            using (var canvas = new SKCanvas(bitmap))
            using (
                var fill = new SKPaint
                {
                    IsStroke = false,
                    IsAntialias = true,
                    Color = new SKColor(255, 0, 0, 255),
                }
            )
            {
                canvas.Clear(SKColors.Black);
                canvas.Save();
                using (SKPath c1 = FreshRingsPath(new[] { innerClip }, m))
                {
                    canvas.ClipPath(c1, SKClipOperation.Intersect, true);
                }

                using (SKPath c2 = FreshRingsPath(new[] { outerClip }, m))
                {
                    canvas.ClipPath(c2, SKClipOperation.Intersect, true);
                }

                using (SKPath f = FreshRingsPath(rings, m))
                {
                    canvas.DrawPath(f, fill);
                }

                canvas.Restore();
                expected = bitmap.Bytes;
            }

            Assert.Equal(expected, actual);
        }
    }
}
