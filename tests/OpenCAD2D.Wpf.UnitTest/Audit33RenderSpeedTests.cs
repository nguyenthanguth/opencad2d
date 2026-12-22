using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using SkiaSharp;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Timing regression tests for the audit33 rendering and CadCanvas speed fixes (rows 14, 19, 20, 21, 41, 42, 43, 44, 49, 50).
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class Audit33RenderSpeedTests
    {
        private readonly ITestOutputHelper _output;

        /// <summary>Initializes the timing tests with xUnit output.</summary>
        public Audit33RenderSpeedTests(ITestOutputHelper output) => _output = output;

        private static string FormatRuns(double[] times) =>
            string.Join(", ", times.Select(t => t.ToString("F2", CultureInfo.InvariantCulture) + " ms"));

        private static double Measure(Action work, out double[] runs, int warmup = 1, int count = 3)
        {
            for (int w = 0; w < warmup; w++)
            {
                work();
            }

            runs = new double[count];

            for (int r = 0; r < count; r++)
            {
                var sw = Stopwatch.StartNew();
                work();
                sw.Stop();
                runs[r] = sw.Elapsed.TotalMilliseconds;
            }

            double[] sorted = (double[])runs.Clone();
            Array.Sort(sorted);
            return sorted[count / 2];
        }

        private static void OnSta(Action action)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            if (failure != null)
            {
                throw new InvalidOperationException(failure.Message, failure);
            }
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row14_RefEditHoverFrames_StayFastWithTwentyThousandEntities()
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "REFBLK" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0)));
            var ins = new DxfBlockReference(new GeoPoint3(10, 10, 0), block);
            db.ModelSpace.AppendEntity(ins);

            for (int i = 0; i < 20000; i++)
            {
                double x = (i % 200) * 10.0;
                double y = (i / 200) * 10.0;
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 8.0, y, 0)));
            }

            CadDocument doc = CadDocument.From(db, "row14-speed.dxf");
            Assert.True(doc.OpenRefEdit(new[] { ins.Handle }, null).Succeeded);
            doc.GetDisplay(doc.ModelSpace);
            doc.GetPickIndex(doc.ModelSpace);

            OnSta(() =>
            {
                var view = new CadView(800, 600);
                view.ZoomTo(doc.GetDisplay(doc.ModelSpace).Bounds);
                var canvas = new CadCanvas
                {
                    Document = doc,
                    Space = doc.ModelSpace,
                    View = view,
                };

                try
                {
                    canvas.Measure(new Size(800, 600));
                    canvas.Arrange(new Rect(0, 0, 800, 600));
                    canvas.RenderNow();

                    string h1 = doc.ModelSpace.Block.OfType<DxfLine>().Skip(10).First().Handle;
                    string h2 = doc.ModelSpace.Block.OfType<DxfLine>().Skip(20).First().Handle;
                    int step = 0;

                    TimeSpan best = SpeedGuard.AssertWithin(
                        0.15,
                        () =>
                        {
                            for (int k = 0; k < 20; k++)
                            {
                                canvas.Options.Hover = (step++ & 1) == 0 ? h1 : h2;
                                canvas.RenderNow();
                            }
                        },
                        attempts: 3
                    );
                    _output.WriteLine(
                        "Row14 20 hover frames (20k): best="
                            + best.TotalMilliseconds.ToString("F2", CultureInfo.InvariantCulture)
                            + " ms"
                    );
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row19_TrueTypeLettersAndMeasureWidth_StayFast()
        {
            string[] samples =
            {
                "BEAM B12 300x600",
                "\u00D825 @ 150 c/c \u00B12.5 90\u00B0",
                "T\u1EA7ng 1 - C\u1ED9t C12 (h\u1ED7 tr\u1EE3)",
            };

            // Warm up font cache.
            foreach (string s in samples)
            {
                SkiaCanvasRenderer.MeasureWidth("Arial", false, false, s);
            }

            TimeSpan best = SpeedGuard.AssertWithin(
                0.08,
                () =>
                {
                    double sum = 0.0;

                    for (int i = 0; i < 15000; i++)
                    {
                        sum += SkiaCanvasRenderer.MeasureWidth("Arial", false, false, samples[i % samples.Length]);
                    }

                    Assert.True(sum > 0.0);
                },
                attempts: 3
            );
            _output.WriteLine(
                "Row19 MeasureWidth(15k): best="
                    + best.TotalMilliseconds.ToString("F2", CultureInfo.InvariantCulture)
                    + " ms"
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row20_ShxStrokesAndVerticalBars_StayFast()
        {
            var info = new SKImageInfo(1200, 800, SKColorType.Bgra8888, SKAlphaType.Premul);
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < 20000; i++)
            {
                double x = (i % 200) * 50.0;
                double y = (i / 200) * 50.0;
                db.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        TextString = "VERT" + i,
                        Position = new GeoPoint3(x, y, 0),
                        Height = 10.0,
                        Rotation = Math.PI / 2.0,
                    }
                );
            }

            CadDocument doc = CadDocument.From(db, "row20-speed.dxf");
            doc.GetDisplay(doc.ModelSpace);
            doc.GetPickIndex(doc.ModelSpace);
            var view = new CadView(1200, 800);
            view.ZoomTo(doc.GetDisplay(doc.ModelSpace).Bounds);
            var options = new CanvasOptions { SmallTextAsBars = true };

            using (var bmp = new SKBitmap(info))
            using (var renderer = new SkiaCanvasRenderer { ForceBands = 1 })
            {
                TimeSpan best = SpeedGuard.AssertWithin(
                    0.12,
                    () =>
                    {
                        using (var canvas = new SKCanvas(bmp))
                        {
                            renderer.RenderScene(canvas, doc, doc.ModelSpace, view, options);
                            canvas.Flush();
                        }
                    },
                    attempts: 3
                );
                _output.WriteLine(
                    "Row20 vertical bars(20k): best="
                        + best.TotalMilliseconds.ToString("F2", CultureInfo.InvariantCulture)
                        + " ms"
                );
            }
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row21_BandedRenderWithFortyLargeNotesAndHighlightTiles_StayFast()
        {
            var info = new SKImageInfo(1200, 800, SKColorType.Bgra8888, SKAlphaType.Premul);
            var db = new DxfDatabase("AC1027");
            var handles = new List<string>(20000);

            for (int i = 0; i < 20000; i++)
            {
                double x = (i % 200) * 20.0;
                double y = (i / 200) * 20.0;
                var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 15.0, y + 5.0, 0));
                db.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            for (int t = 0; t < 40; t++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        TextString = "LONG NOTE TITLE FOR BAND REACH TEST " + t,
                        Position = new GeoPoint3(t * 100.0, t * 50.0, 0),
                        Height = 150.0,
                    }
                );
            }

            CadDocument doc = CadDocument.From(db, "row21-speed.dxf");
            doc.GetDisplay(doc.ModelSpace);
            doc.GetPickIndex(doc.ModelSpace);
            var view = new CadView(1200, 800);
            view.ZoomTo(doc.GetDisplay(doc.ModelSpace).Bounds);
            var options = new CanvasOptions();

            using (var bmp = new SKBitmap(info))
            using (var renderer = new SkiaCanvasRenderer { ForceBands = 8 })
            {
                TimeSpan bestBands = SpeedGuard.AssertWithin(
                    0.30,
                    () =>
                        renderer.RenderSceneBanded(
                            info,
                            bmp.GetPixels(),
                            bmp.RowBytes,
                            doc,
                            doc.ModelSpace,
                            view,
                            options
                        ),
                    attempts: 3
                );
                TimeSpan bestHl = SpeedGuard.AssertWithin(
                    0.30,
                    () =>
                    {
                        using (var canvas = new SKCanvas(bmp))
                        using (SKPixmap pix = bmp.PeekPixels())
                        {
                            renderer.RenderHighlight(canvas, doc, doc.ModelSpace, view, options, handles, false, pix);
                            canvas.Flush();
                        }
                    },
                    attempts: 3
                );
                _output.WriteLine(
                    "Row21 8-band(20k+40 notes): best="
                        + bestBands.TotalMilliseconds.ToString("F2", CultureInfo.InvariantCulture)
                        + " ms, HighlightTiles(20k): best="
                        + bestHl.TotalMilliseconds.ToString("F2", CultureInfo.InvariantCulture)
                        + " ms"
                );
            }
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row41_DrawViewportZoomedCorner_StaysWithinBudget()
        {
            var info = new SKImageInfo(1200, 800, SKColorType.Bgra8888, SKAlphaType.Premul);
            DxfDatabase db = CadTemplate.CreateMetric();

            for (int i = 0; i < 200000; i++)
            {
                double x = (i % 500) * 10.0;
                double y = (i / 500) * 10.0;
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 8.0, y + 4.0, 0)));
            }

            CadDocument doc = CadDocument.From(db, "row41-speed.dxf");
            CadSpace space = doc.Spaces.Single(s => s.Name == "Layout1");
            CadLayouts.AddViewport(
                doc,
                "Layout1",
                new[] { 10.0, 10.0, 280.0, 200.0 },
                "1:20",
                new[] { 2500.0, 2000.0 },
                null
            );
            doc.GetDisplay(space);
            doc.GetPickIndex(space);
            doc.GetPickIndex(doc.ModelSpace);

            var view = new CadView(1200, 800);
            view.ZoomTo(new DisplayBox(12.0, 12.0, 25.5, 21.5));
            var options = new CanvasOptions();

            using (var bmp = new SKBitmap(info))
            using (var renderer = new SkiaCanvasRenderer { ForceBands = 1 })
            {
                TimeSpan best = SpeedGuard.AssertWithin(
                    0.10,
                    () =>
                    {
                        using (var canvas = new SKCanvas(bmp))
                        {
                            renderer.RenderScene(canvas, doc, space, view, options);
                            canvas.Flush();
                        }
                    },
                    attempts: 3
                );
                _output.WriteLine(
                    "Row41 DrawViewport zoomed corner (200k): best="
                        + best.TotalMilliseconds.ToString("F2", CultureInfo.InvariantCulture)
                        + " ms"
                );
            }
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row42_RingsAreaWithTwoThousandHoles_StaysWithinBudget()
        {
            var info = new SKImageInfo(800, 600, SKColorType.Bgra8888, SKAlphaType.Premul);
            var db = new DxfDatabase("AC1027");
            CadDocument doc = CadDocument.From(db, "row42-speed.dxf");
            var style = new DisplayStyle(0xFFFFFF, 0.25, null);

            const int holes = 2000;
            const int verts = 40;
            var rings = new List<double[]>(holes + 1) { new double[] { 0, 0, 10000, 0, 10000, 10000, 0, 10000 } };

            for (int h = 0; h < holes; h++)
            {
                double cx = (h % 50) * 180.0 + 90.0;
                double cy = (h / 50) * 180.0 + 90.0;
                var ring = new double[verts * 2];

                for (int v = 0; v < verts; v++)
                {
                    double a = 2.0 * Math.PI * v / verts;
                    ring[2 * v] = cx + 40.0 * Math.Cos(a);
                    ring[2 * v + 1] = cy + 40.0 * Math.Sin(a);
                }

                rings.Add(ring);
            }

            double[] segXy = { 0, 0, 10000, 0, 0, 5, 10000, 5 };
            var view = new CadView(800, 600);
            view.ZoomTo(new DisplayBox(0, 0, 10000, 10000));
            var options = new CanvasOptions();

            using (var bmp = new SKBitmap(info))
            using (var renderer = new SkiaCanvasRenderer())
            {
                TimeSpan best = SpeedGuard.AssertWithin(
                    0.15,
                    () =>
                    {
                        var seg = new DisplaySegments2(segXy, style, "H1", "0") { Rings = rings };

                        using (var canvas = new SKCanvas(bmp))
                        {
                            renderer.RenderItems(
                                canvas,
                                doc,
                                doc.ModelSpace,
                                view,
                                options,
                                new DisplayItem2[] { seg }
                            );
                            canvas.Flush();
                        }
                    },
                    attempts: 3
                );
                _output.WriteLine(
                    "Row42 RingsArea (2000 holes x 40v): best="
                        + best.TotalMilliseconds.ToString("F2", CultureInfo.InvariantCulture)
                        + " ms"
                );
            }
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row43_DotsFlushAndWriteSvg_StayFast()
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < 50000; i++)
            {
                double x = (i % 500) * 100.0;
                double y = (i / 500) * 100.0;
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 1.0, y, 0))
                    {
                        Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)(1 + (i % 6))),
                    }
                );
            }

            CadDocument doc = CadDocument.From(db, "row43-speed.dxf");
            doc.GetDisplay(doc.ModelSpace);
            doc.GetPickIndex(doc.ModelSpace);
            var view = new CadView(1200, 800);
            view.ZoomTo(doc.GetDisplay(doc.ModelSpace).Bounds);
            var info = new SKImageInfo(1200, 800, SKColorType.Bgra8888, SKAlphaType.Premul);

            using (var bmp = new SKBitmap(info))
            using (var renderer = new SkiaCanvasRenderer { ForceBands = 1 })
            {
                TimeSpan best = SpeedGuard.AssertWithin(
                    0.12,
                    () =>
                    {
                        using (var canvas = new SKCanvas(bmp))
                        {
                            renderer.RenderScene(canvas, doc, doc.ModelSpace, view, new CanvasOptions());
                            canvas.Flush();
                        }
                    },
                    attempts: 3
                );
                _output.WriteLine(
                    "Row43 Dots.Flush(50k alternating): best="
                        + best.TotalMilliseconds.ToString("F2", CultureInfo.InvariantCulture)
                        + " ms"
                );
            }
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row44_LayoutFindGripsWithThirtyThousandPaperItems_StaysFast()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            CadDocument doc = CadDocument.From(db, "row44-speed.dxf");
            CadSpace layout = doc.Spaces.Single(s => s.Name == "Layout1");
            string firstHandle = null;

            for (int i = 0; i < 30000; i++)
            {
                double x = (i % 200) * 1.0;
                double y = (i / 200) * 1.0;
                var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 0.8, y, 0));
                layout.Block.AppendEntity(line);
                firstHandle = firstHandle ?? line.Handle;
            }

            CadLayouts.AddViewport(doc, "Layout1", new[] { 10.0, 10.0, 100.0, 80.0 }, "1:1", new[] { 0.0, 0.0 }, null);
            doc.Regen();
            doc.GetDisplay(layout);
            doc.GetPickIndex(layout);
            doc.Selection.Set(new[] { firstHandle });

            OnSta(() =>
            {
                var view = new CadView(800, 600);
                view.ZoomTo(layout.PaperBounds);
                var canvas = new CadCanvas
                {
                    Document = doc,
                    Space = layout,
                    View = view,
                };

                try
                {
                    canvas.Measure(new Size(800, 600));
                    canvas.Arrange(new Rect(0, 0, 800, 600));
                    MethodInfo findGrips = typeof(CadCanvas).GetMethod(
                        "FindGrips",
                        BindingFlags.Instance | BindingFlags.NonPublic
                    );
                    Assert.NotNull(findGrips);

                    TimeSpan best = SpeedGuard.AssertWithin(
                        0.02,
                        () =>
                        {
                            for (int k = 0; k < 50; k++)
                            {
                                findGrips.Invoke(canvas, null);
                            }
                        },
                        attempts: 3
                    );
                    _output.WriteLine(
                        "Row44 FindGrips(50x on 30k layout): best="
                            + best.TotalMilliseconds.ToString("F2", CultureInfo.InvariantCulture)
                            + " ms"
                    );
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row49_RenderFadedXClipFiveThousandItems_StaysFast()
        {
            var info = new SKImageInfo(1200, 800, SKColorType.Bgra8888, SKAlphaType.Premul);
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "CLIPBLK" };
            db.BlockTable.Add(block);

            for (int i = 0; i < 5000; i++)
            {
                double x = (i % 100) * 10.0;
                double y = (i / 100) * 10.0;
                block.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 8.0, y + 4.0, 0)));
            }

            var ins = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            db.ModelSpace.AppendEntity(ins);
            CadDocument doc = CadDocument.From(db, "row49-speed.dxf");
            var session = new CadCommandSession(doc);
            session.Start("XCLIP");
            session.FeedSelection(new[] { ins.Handle });
            session.Enter();
            session.Enter();
            session.Enter();
            session.Feed(new GeoPoint2(100, 100));
            session.Feed(new GeoPoint2(900, 400));
            doc.GetDisplay(doc.ModelSpace);
            doc.GetPickIndex(doc.ModelSpace);
            var view = new CadView(1200, 800);
            view.ZoomTo(new DisplayBox(0, 0, 1000, 500));
            string[] handles = { ins.Handle };

            using (var bmp = new SKBitmap(info))
            using (var renderer = new SkiaCanvasRenderer())
            {
                double med = Measure(
                    () =>
                    {
                        using (var canvas = new SKCanvas(bmp))
                        {
                            renderer.RenderFaded(canvas, doc, doc.ModelSpace, view, new CanvasOptions(), handles, 0.5);
                            canvas.Flush();
                        }
                    },
                    out double[] runs
                );
                Assert.True(med < 100.0, "RenderFaded XCLIP took " + med + " ms (" + FormatRuns(runs) + ")");
                _output.WriteLine(
                    "Row49 RenderFaded XCLIP(5k): median="
                        + med.ToString("F2", CultureInfo.InvariantCulture)
                        + " ms ("
                        + FormatRuns(runs)
                        + ")"
                );
            }
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Row50_MouseMoveOnRenderFiveThousandVertexPolyline_StaysFast()
        {
            var db = new DxfDatabase("AC1027");
            var poly = new DxfPolyline();

            for (int i = 0; i < 5000; i++)
            {
                poly.AddVertexAt(i, new GeoPoint2(i * 2.0, (i % 10) * 5.0), 0.0, 0.0, 0.0);
            }

            db.ModelSpace.AppendEntity(poly);
            CadDocument doc = CadDocument.From(db, "row50-speed.dxf");
            doc.GetDisplay(doc.ModelSpace);
            doc.GetPickIndex(doc.ModelSpace);
            doc.Selection.Set(new[] { poly.Handle });

            OnSta(() =>
            {
                var view = new CadView(800, 600);
                view.ZoomTo(doc.GetDisplay(doc.ModelSpace).Bounds);
                var canvas = new CadCanvas
                {
                    Document = doc,
                    Space = doc.ModelSpace,
                    View = view,
                    CrosshairPercent = 100.0,
                };

                try
                {
                    canvas.Measure(new Size(800, 600));
                    canvas.Arrange(new Rect(0, 0, 800, 600));
                    canvas.RenderNow();
                    var target = new RenderTargetBitmap(800, 600, 96, 96, PixelFormats.Pbgra32);

                    TimeSpan best = SpeedGuard.AssertWithin(
                        0.30,
                        () =>
                        {
                            for (int k = 0; k < 50; k++)
                            {
                                var pt = new Point(100 + k * 5, 200 + (k % 7) * 5);
                                CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, pt);
                                target.Render(canvas);
                            }
                        },
                        attempts: 3
                    );
                    _output.WriteLine(
                        "Row50 MouseMove+OnRender(50x, 5k-vert poly): best="
                            + best.TotalMilliseconds.ToString("F2", CultureInfo.InvariantCulture)
                            + " ms"
                    );
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }
    }
}
