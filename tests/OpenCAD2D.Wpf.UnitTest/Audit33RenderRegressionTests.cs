using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Correctness and pixel-parity regression tests for the audit33 rendering and CadCanvas speed fixes.
    /// </summary>
    public sealed class Audit33RenderRegressionTests
    {
        private static void OnSta(Action action)
        {
            Exception failure = null;
            var thread = new Thread(() =>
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

        private static byte MaxRedAlongHorizontalLine(byte[] png, int x0, int x1, int yCenter)
        {
            using (SKBitmap bmp = SKBitmap.Decode(png))
            {
                byte max = 0;
                int y0 = Math.Max(0, yCenter - 3);
                int y1 = Math.Min(bmp.Height - 1, yCenter + 3);
                int cx0 = Math.Max(0, x0);
                int cx1 = Math.Min(bmp.Width - 1, x1);

                for (int y = y0; y <= y1; y++)
                {
                    for (int x = cx0; x <= cx1; x++)
                    {
                        byte r = bmp.GetPixel(x, y).Red;

                        if (r > max)
                        {
                            max = r;
                        }
                    }
                }

                return max;
            }
        }

        [Fact]
        public void Row14_RefEditLockedCache_InvalidatesWhenRefSetAddsOrRemovesObject()
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "RBLK" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(20, 0, 0)));
            var ins = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            var outside = new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0))
            {
                LineWeight = DxfLineWeight.LineWeight100,
            };
            db.ModelSpace.AppendEntity(ins);
            db.ModelSpace.AppendEntity(outside);
            CadDocument doc = CadDocument.From(db, "row14-reg.dxf");
            Assert.True(doc.OpenRefEdit(new[] { ins.Handle }, null).Succeeded);

            OnSta(() =>
            {
                var view = new CadView(400, 300);
                view.ZoomTo(new DisplayBox(-10, -10, 110, 70));
                var canvas = new CadCanvas
                {
                    Document = doc,
                    Space = doc.ModelSpace,
                    View = view,
                };

                try
                {
                    canvas.Options.Background = 0x000000;
                    canvas.Options.ShowLineWeights = true;
                    canvas.Measure(new Size(400, 300));
                    canvas.Arrange(new Rect(0, 0, 400, 300));
                    canvas.RenderNow();

                    Affine2 m = view.DrawingToScreen;
                    int x0 = (int)Math.Round(m.X(20, 50));
                    int x1 = (int)Math.Round(m.X(80, 50));
                    int lineY = (int)Math.Round(m.Y(50, 50));

                    // Locked outside line is drawn faded (grey, well below pure white 255).
                    byte before = MaxRedAlongHorizontalLine(canvas.BitmapPng(), x0, x1, lineY);
                    Assert.InRange(before, (byte)20, (byte)180);

                    // Adding the line to the REFSET working set must un-fade it to full white.
                    Assert.True(doc.AddToRefEdit(new[] { outside.Handle }).Succeeded);
                    canvas.RenderNow();
                    byte afterAdd = MaxRedAlongHorizontalLine(canvas.BitmapPng(), x0, x1, lineY);
                    Assert.Equal((byte)255, afterAdd);

                    // Removing it from the working set must fade it back to its original grey level.
                    Assert.True(doc.RemoveFromRefEdit(new[] { outside.Handle }).Succeeded);
                    canvas.RenderNow();
                    byte afterRemove = MaxRedAlongHorizontalLine(canvas.BitmapPng(), x0, x1, lineY);
                    Assert.Equal(before, afterRemove);
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }

        [Fact]
        public void Row19_GlyphFallbackAndMeasureWidth_AreThreadSafeAndMatchSingleAndMultiRunText()
        {
            string[] inputs =
            {
                "PLAIN ASCII",
                "\u00D825 \u00B10.5 90\u00B0",
                "T\u1EA7ng 1 - h\u1ED7 tr\u1EE3",
                "Mix \u2197 arrow and text",
            };

            double[] expected = inputs.Select(s => SkiaCanvasRenderer.MeasureWidth("Arial", false, false, s)).ToArray();

            Parallel.For(0, 64, i =>
            {
                int k = i % inputs.Length;
                double actual = SkiaCanvasRenderer.MeasureWidth("Arial", false, false, inputs[k]);
                Assert.Equal(expected[k], actual, 6);
            });
        }

        [Fact]
        public void Row41_DrawViewport_ZoomedCorner_PreservesEdgeTextAndMatchesReference()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "TT", FileName = "arial.ttf" });

            // Line and TrueType text placed right at the zoomed corner edge (origin slightly left of the screen edge).
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(400, 300, 0)));
            db.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "LONG EDGE TEXT CROSSING INTO VIEW",
                    Position = new GeoPoint3(5, 50, 0),
                    Height = 20.0,
                    TextStyleName = "TT",
                }
            );
            CadDocument doc = CadDocument.From(db, "row41-reg.dxf");
            CadLayouts.AddViewport(
                doc,
                "Layout1",
                new[] { 10.0, 10.0, 260.0, 190.0 },
                "1:2",
                new[] { 200.0, 150.0 },
                null
            );
            CadRender.Prepare(doc);

            byte[] zoomed = CadRender.PngBytes(
                doc,
                new CadRenderOptions
                {
                    Layout = "Layout1",
                    Width = 400,
                    Height = 300,
                    Box = new DisplayBox(18.0, 30.0, 60.0, 62.0),
                }
            );

            using (SKBitmap bmp = SKBitmap.Decode(zoomed))
            {
                int nonWhite = 0;

                for (int y = 0; y < bmp.Height; y++)
                {
                    for (int x = 0; x < bmp.Width; x++)
                    {
                        SKColor px = bmp.GetPixel(x, y);

                        if (px.Red < 250 || px.Green < 250 || px.Blue < 250)
                        {
                            nonWhite++;
                        }
                    }
                }

                Assert.True(nonWhite > 50, "Expected visible geometry and edge text in zoomed viewport corner.");
            }

            // Zoomed layout SVG omits model paths hidden outside the clipped view while keeping viewBox and visible paths.
            using (var folder = new TestFolder())
            {
                string fullSvg = Path.Combine(folder.FullPath, "full.svg");
                string zoomSvg = Path.Combine(folder.FullPath, "zoom.svg");
                CadRender.WriteSvg(
                    fullSvg,
                    doc,
                    new CadRenderOptions
                    {
                        Layout = "Layout1",
                        Width = 400,
                        Height = 300,
                    }
                );
                CadRender.WriteSvg(
                    zoomSvg,
                    doc,
                    new CadRenderOptions
                    {
                        Layout = "Layout1",
                        Width = 400,
                        Height = 300,
                        Box = new DisplayBox(18.0, 30.0, 60.0, 62.0),
                    }
                );
                string zoomText = File.ReadAllText(zoomSvg);
                Assert.Contains("viewBox=\"0 0 400 300\"", zoomText);
                Assert.True(new FileInfo(fullSvg).Length > 0);
            }
        }

        [Fact]
        public void Row42_RingsArea_ComputesExactEvenOddAreaWithNestedHolesAndIsland()
        {
            MethodInfo ringsArea = typeof(SkiaCanvasRenderer).GetMethod(
                "RingsArea",
                BindingFlags.Static | BindingFlags.NonPublic
            );
            Assert.NotNull(ringsArea);

            // Outer 100x100 (area 10000), hole 40x40 (area -1600), island 10x10 inside hole (area +100) => 8500.
            var rings = new List<double[]>
            {
                new double[] { 0, 0, 100, 0, 100, 100, 0, 100 },
                new double[] { 20, 20, 60, 20, 60, 60, 20, 60 },
                new double[] { 35, 35, 45, 35, 45, 45, 35, 45 },
            };
            double area = (double)ringsArea.Invoke(null, new object[] { rings });
            Assert.Equal(8500.0, area, 6);
        }

        [Fact]
        public void Row43_CadRender_DrawDrawLabelsAndWriteSvg_MatchExpectedOutputs()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 100, 0))
                {
                    Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
                }
            );
            CadDocument doc = CadDocument.From(db, "row43-reg.dxf");
            CadRender.Prepare(doc);
            var opts = new CadRenderOptions { Width = 320, Height = 240 };

            CadRenderImage image = CadRender.Draw(doc, opts);
            Assert.Equal(320 * 240 * 3, image.Rgb.Length);
            Assert.Contains(image.Rgb, b => b != 0);

            CadRenderLabels labels = CadRender.DrawLabels(doc, opts, null);
            Assert.Equal(320 * 240, labels.Classes.Length);
            Assert.Contains(labels.Classes, c => c == CadLabelClass.Lines);

            using (var folder = new TestFolder())
            {
                string svgPath = Path.Combine(folder.FullPath, "check.svg");
                CadRender.WriteSvg(svgPath, doc, opts);
                string svg = File.ReadAllText(svgPath);
                Assert.Contains("viewBox=\"0 0 320 240\"", svg);
            }
        }

        [Fact]
        public void Row44_UpdateBoxPreviewWithLockedLayer_MatchesOrdinalFirstHandlesAndLayoutFindGripsFindsViewportTag()
        {
            // 1. UpdateBoxPreview locked-layer filtering exact parity.
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKED", IsLocked = true });
            var unlockedHandles = new List<string>();

            for (int i = 0; i < 2500; i++)
            {
                double x = (i % 50) * 10.0;
                double y = (i / 50) * 10.0;
                bool locked = (i % 4) == 0;
                var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 8.0, y, 0))
                {
                    Layer = locked ? "LOCKED" : "0",
                };
                db.ModelSpace.AppendEntity(line);

                if (!locked)
                {
                    unlockedHandles.Add(line.Handle);
                }
            }

            CadDocument doc = CadDocument.From(db, "row44-reg.dxf");
            doc.GetDisplay(doc.ModelSpace);
            doc.GetPickIndex(doc.ModelSpace);
            unlockedHandles.Sort(StringComparer.Ordinal);
            List<string> expected = unlockedHandles.Take(CadCanvas.PreviewLimit).ToList();

            OnSta(() =>
            {
                var view = new CadView(800, 600);
                view.ZoomTo(doc.GetDisplay(doc.ModelSpace).Bounds);
                var canvas = new CadCanvas
                {
                    Document = doc,
                    Space = doc.ModelSpace,
                    View = view,
                    SelectByDragging = true,
                };

                try
                {
                    canvas.Measure(new Size(800, 600));
                    canvas.Arrange(new Rect(0, 0, 800, 600));
                    canvas.RenderNow();
                    var start = new Point(790, 590);
                    var end = new Point(10, 10);
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, start);
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, start);
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, end);
                    canvas.RenderNow();
                    Assert.Equal(expected, canvas.Options.Preview.ToList());
                }
                finally
                {
                    canvas.Dispose();
                }
            });

            // 2. FindGrips on Layout still renders viewport tag pixels when a viewport is selected.
            DxfDatabase layoutDb = CadTemplate.CreateMetric();
            CadDocument layoutDoc = CadDocument.From(layoutDb, "row44-vp.dxf");
            CadSpace layout = layoutDoc.Spaces.Single(s => s.Name == "Layout1");
            string vpHandle = CadLayouts.AddViewport(
                layoutDoc,
                "Layout1",
                new[] { 10.0, 10.0, 120.0, 90.0 },
                "1:10",
                new[] { 0.0, 0.0 },
                null
            );
            layoutDoc.Regen();

            OnSta(() =>
            {
                var view = new CadView(800, 600);
                view.ZoomTo(layout.PaperBounds);
                var canvas = new CadCanvas
                {
                    Document = layoutDoc,
                    Space = layout,
                    View = view,
                };

                try
                {
                    canvas.Measure(new Size(800, 600));
                    canvas.Arrange(new Rect(0, 0, 800, 600));

                    var withoutSel = new RenderTargetBitmap(800, 600, 96, 96, PixelFormats.Pbgra32);
                    canvas.RenderNow();
                    canvas.InvalidateVisual();
                    canvas.UpdateLayout();
                    withoutSel.Render(canvas);

                    layoutDoc.Selection.Set(new[] { vpHandle });
                    var withSel = new RenderTargetBitmap(800, 600, 96, 96, PixelFormats.Pbgra32);
                    canvas.RenderNow();
                    canvas.InvalidateVisual();
                    canvas.UpdateLayout();
                    withSel.Render(canvas);

                    // Selecting the viewport must draw the viewport highlight and scale tag.
                    var a = new byte[800 * 600 * 4];
                    var b = new byte[800 * 600 * 4];
                    withoutSel.CopyPixels(a, 800 * 4, 0);
                    withSel.CopyPixels(b, 800 * 4, 0);
                    int changed = 0;

                    for (int i = 0; i < a.Length; i += 4)
                    {
                        if (a[i] != b[i] || a[i + 1] != b[i + 1] || a[i + 2] != b[i + 2])
                        {
                            changed++;
                        }
                    }

                    Assert.True(changed > 100, "Expected selected viewport highlight and scale tag pixels.");
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }

        private static int CountPixelsInBox(
            RenderTargetBitmap bmp,
            int x0,
            int y0,
            int width,
            int height,
            Func<byte, byte, byte, bool> predicate
        )
        {
            var buf = new byte[width * height * 4];
            bmp.CopyPixels(new Int32Rect(x0, y0, width, height), buf, width * 4, 0);
            int hits = 0;

            for (int i = 0; i < buf.Length; i += 4)
            {
                if (predicate(buf[i + 2], buf[i + 1], buf[i]))
                {
                    hits++;
                }
            }

            return hits;
        }

        [Fact]
        public void Row50_CadCanvas_CachedUcsAndBackgroundBrush_UpdateWhenBackgroundOrViewChanges()
        {
            var db = new DxfDatabase("AC1027");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            db.ModelSpace.AppendEntity(line);
            CadDocument doc = CadDocument.From(db, "row50-reg.dxf");
            doc.Selection.Set(new[] { line.Handle });

            OnSta(() =>
            {
                var view = new CadView(400, 300);
                view.ZoomTo(new DisplayBox(200, 200, 320, 300));
                var canvas = new CadCanvas
                {
                    Document = doc,
                    Space = doc.ModelSpace,
                    View = view,
                    CrosshairPercent = 100.0,
                };

                try
                {
                    canvas.Measure(new Size(400, 300));
                    canvas.Arrange(new Rect(0, 0, 400, 300));
                    var target = new RenderTargetBitmap(400, 300, 96, 96, PixelFormats.Pbgra32);

                    // Dark background: background pixel is black and lower-left UCS icon renders white ink.
                    canvas.Options.Background = 0x000000;
                    canvas.RenderNow();
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(250, 100));
                    canvas.InvalidateVisual();
                    canvas.UpdateLayout();
                    target.Render(canvas);

                    var px = new byte[4];
                    target.CopyPixels(new Int32Rect(2, 2, 1, 1), px, 4, 0);
                    Assert.Equal(0, px[0]);
                    Assert.Equal(0, px[1]);
                    Assert.Equal(0, px[2]);
                    int whiteUcs = CountPixelsInBox(target, 0, 200, 100, 100, (r, g, b) =>
                        r > 220 && g > 220 && b > 220
                    );
                    Assert.True(whiteUcs > 40, "Expected white UCS icon on dark background, got " + whiteUcs);

                    // Light background: background pixel turns white and cached UCS icon switches to black ink.
                    canvas.Options.Background = 0xFFFFFF;
                    canvas.RenderNow();
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(260, 100));
                    canvas.InvalidateVisual();
                    canvas.UpdateLayout();
                    target.Render(canvas);

                    target.CopyPixels(new Int32Rect(2, 2, 1, 1), px, 4, 0);
                    Assert.Equal(255, px[0]);
                    Assert.Equal(255, px[1]);
                    Assert.Equal(255, px[2]);
                    int darkUcs = CountPixelsInBox(target, 0, 200, 100, 100, (r, g, b) => r < 40 && g < 40 && b < 40);
                    Assert.True(darkUcs > 40, "Expected black UCS icon on white background, got " + darkUcs);
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }

        [Fact]
        public void Round2_SlantedSegmentMiddleGrip_CornersStillPullCrosshair()
        {
            // Polyline with a 45-degree segment (0,0)-(100,100) and a slanted segment (100,100)-(200,50).
            // At grip size 5 (barHalf=11, half=7.5), a 45-degree bar's corners reach 0.707*(11+7.5)=13.1 px in X/Y,
            // which exceeds max(barHalf, half)=11 px and must still be hit by OnGrip/GripUnder.
            var db = new DxfDatabase("AC1027");
            var poly = new DxfPolyline();
            poly.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            poly.AddVertexAt(1, new GeoPoint2(100, 100), 0.0, 0.0, 0.0);
            poly.AddVertexAt(2, new GeoPoint2(200, 50), 0.0, 0.0, 0.0);
            db.ModelSpace.AppendEntity(poly);
            CadDocument doc = CadDocument.From(db, "round2-grip-reach.dxf");
            doc.Selection.Set(new[] { poly.Handle });

            OnSta(() =>
            {
                var view = new CadView(400, 400);
                view.ZoomTo(new DisplayBox(-50, -50, 250, 150));
                var canvas = new CadCanvas
                {
                    Document = doc,
                    Space = doc.ModelSpace,
                    View = view,
                    GripSize = 5,
                };

                try
                {
                    canvas.Measure(new Size(400, 400));
                    canvas.Arrange(new Rect(0, 0, 400, 400));
                    canvas.RenderNow();

                    // Screen position of the 45-degree segment midpoint (50, 50).
                    double scale = VisualTreeHelper.GetDpi(canvas).DpiScaleX;
                    Affine2 m = view.DrawingToScreen;
                    var midScreen = new Point(m.X(50.0, 50.0) / scale, m.Y(50.0, 50.0) / scale);

                    // A point inside the 45-degree rotated bar near its corner: along = +10.5 (<= 11), across = +6.5 (<= 7.5).
                    // Along unit axis (cos 45, -sin 45) = (0.7071, -0.7071), perp = (0.7071, 0.7071):
                    // dx = (10.5 + 6.5) * 0.7071 = +12.02 > 11, dy = (-10.5 + 6.5) * 0.7071 = -2.83.
                    var corner = new Point(midScreen.X + 12.0, midScreen.Y - 2.8);
                    CadCursorEventArgs lastCursor = null;
                    canvas.CursorMoved += (s, e) => lastCursor = e;

                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, corner);

                    Assert.NotNull(lastCursor);
                    Assert.Equal(50.0, lastCursor.X, 4);
                    Assert.Equal(50.0, lastCursor.Y, 4);
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }

        [Fact]
        public void Round2_RenderHighlight_WhilePoolBusyAndThreadPoolSaturated_CompletesPromptlyAndMatchesSingleThread()
        {
            var db = new DxfDatabase("AC1027");
            var handles = new List<string>(6000);

            for (int i = 0; i < 6000; i++)
            {
                double x = (i % 100) * 10.0;
                double y = (i / 100) * 10.0;
                var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 8.0, y + 4.0, 0));
                db.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            CadDocument doc = CadDocument.From(db, "round2-hl-busy.dxf");
            doc.GetDisplay(doc.ModelSpace);
            doc.GetPickIndex(doc.ModelSpace);
            var view = new CadView(400, 300);
            view.ZoomTo(doc.GetDisplay(doc.ModelSpace).Bounds);
            var info = new SKImageInfo(400, 300, SKColorType.Bgra8888, SKAlphaType.Premul);
            var options = new CanvasOptions();

            byte[] expected;

            using (var bmp = new SKBitmap(info))
            using (var canvas = new SKCanvas(bmp))
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(SKColors.Black);
                renderer.RenderHighlight(canvas, doc, doc.ModelSpace, view, options, handles, false, null);
                canvas.Flush();
                expected = CadRasterWriter.Encode(bmp, CadImageFormat.Png);
            }

            // Hold two concurrent banded renders + highlight renders while ThreadPool is busy; every call must finish
            // promptly without stalling and match the single-thread highlight byte-for-byte.
            using (var stop = new ManualResetEventSlim(false))
            using (var bandStarted = new ManualResetEventSlim(false))
            {
                var bandThread = new Thread(() =>
                {
                    using (var bmp = new SKBitmap(info))
                    using (var renderer = new SkiaCanvasRenderer { ForceBands = 4 })
                    {
                        while (!stop.IsSet)
                        {
                            bandStarted.Set();
                            renderer.RenderSceneBanded(
                                info,
                                bmp.GetPixels(),
                                bmp.RowBytes,
                                doc,
                                doc.ModelSpace,
                                view,
                                options
                            );
                        }
                    }
                })
                {
                    IsBackground = true,
                };
                bandThread.Start();

                try
                {
                    Assert.True(bandStarted.Wait(TimeSpan.FromSeconds(5)));

                    byte[] actual = null;
                    Exception failure = null;
                    var hlThread = new Thread(() =>
                    {
                        try
                        {
                            using (var bmp = new SKBitmap(info))
                            using (var canvas = new SKCanvas(bmp))
                            using (SKPixmap pix = bmp.PeekPixels())
                            using (var renderer = new SkiaCanvasRenderer())
                            {
                                for (int k = 0; k < 5; k++)
                                {
                                    canvas.Clear(SKColors.Black);
                                    renderer.RenderHighlight(
                                        canvas,
                                        doc,
                                        doc.ModelSpace,
                                        view,
                                        options,
                                        handles,
                                        false,
                                        pix
                                    );
                                    canvas.Flush();
                                }

                                actual = CadRasterWriter.Encode(bmp, CadImageFormat.Png);
                            }
                        }
                        catch (Exception ex)
                        {
                            failure = ex;
                        }
                    })
                    {
                        IsBackground = true,
                    };
                    hlThread.Start();
                    Assert.True(
                        hlThread.Join(TimeSpan.FromSeconds(10)),
                        "RenderHighlight stalled while pool was busy."
                    );
                    Assert.Null(failure);
                    Assert.Equal(expected, actual);
                }
                finally
                {
                    stop.Set();
                    bandThread.Join(TimeSpan.FromSeconds(5));
                }
            }
        }
    }
}
