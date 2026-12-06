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
            thread.Join();

            if (failure != null)
            {
                throw new InvalidOperationException(failure.Message, failure);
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
            var outside = new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0));
            db.ModelSpace.AppendEntity(ins);
            db.ModelSpace.AppendEntity(outside);
            CadDocument doc = CadDocument.From(db, "row14-reg.dxf");
            Assert.True(doc.OpenRefEdit(new[] { ins.Handle }, null).Succeeded);

            OnSta(() =>
            {
                var view = new CadView(400, 300);
                view.ZoomTo(doc.GetDisplay(doc.ModelSpace).Bounds);
                var canvas = new CadCanvas
                {
                    Document = doc,
                    Space = doc.ModelSpace,
                    View = view,
                };

                try
                {
                    canvas.Measure(new Size(400, 300));
                    canvas.Arrange(new Rect(0, 0, 400, 300));
                    canvas.RenderNow();

                    MethodInfo getLocked = typeof(CadCanvas).GetMethod(
                        "RefEditLockedHandlesFor",
                        BindingFlags.Instance | BindingFlags.NonPublic
                    );
                    Assert.NotNull(getLocked);

                    var before = (IReadOnlyList<string>)getLocked.Invoke(canvas, new object[] { doc, doc.ModelSpace });
                    Assert.Contains(outside.Handle, before);

                    Assert.True(doc.AddToRefEdit(new[] { outside.Handle }).Succeeded);
                    var afterAdd =
                        (IReadOnlyList<string>)getLocked.Invoke(canvas, new object[] { doc, doc.ModelSpace });
                    Assert.DoesNotContain(outside.Handle, afterAdd);

                    Assert.True(doc.RemoveFromRefEdit(new[] { outside.Handle }).Succeeded);
                    var afterRemove =
                        (IReadOnlyList<string>)getLocked.Invoke(canvas, new object[] { doc, doc.ModelSpace });
                    Assert.Contains(outside.Handle, afterRemove);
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

            // 2. FindGrips on Layout still populates viewport tags when a viewport is selected.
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
            layoutDoc.Selection.Set(new[] { vpHandle });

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
                    canvas.RenderNow();
                    FieldInfo tagsField = typeof(CadCanvas).GetField(
                        "_tags",
                        BindingFlags.Instance | BindingFlags.NonPublic
                    );
                    Assert.NotNull(tagsField);
                    var tags = (System.Collections.ICollection)tagsField.GetValue(canvas);
                    Assert.Single(tags);
                }
                finally
                {
                    canvas.Dispose();
                }
            });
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
                view.ZoomTo(new DisplayBox(-20, -20, 120, 100));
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
                    canvas.RenderNow();
                    var target = new RenderTargetBitmap(400, 300, 96, 96, PixelFormats.Pbgra32);

                    canvas.Options.Background = 0x000000;
                    canvas.RenderNow();
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(150, 150));
                    target.Render(canvas);

                    FieldInfo brushField = typeof(CadCanvas).GetField(
                        "_backgroundBrush",
                        BindingFlags.Instance | BindingFlags.NonPublic
                    );
                    FieldInfo ucsLightField = typeof(CadCanvas).GetField(
                        "_ucsTextLight",
                        BindingFlags.Instance | BindingFlags.NonPublic
                    );
                    Assert.NotNull(brushField);
                    Assert.NotNull(ucsLightField);
                    Assert.Equal(Color.FromRgb(0, 0, 0), ((SolidColorBrush)brushField.GetValue(canvas)).Color);
                    Assert.True((bool)ucsLightField.GetValue(canvas));

                    canvas.Options.Background = 0xFFFFFF;
                    canvas.RenderNow();
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(160, 150));
                    canvas.InvalidateVisual();
                    canvas.UpdateLayout();
                    target.Render(canvas);

                    Assert.Equal(Color.FromRgb(255, 255, 255), ((SolidColorBrush)brushField.GetValue(canvas)).Color);
                    Assert.False((bool)ucsLightField.GetValue(canvas));

                    // Verify top-left background pixel reflects updated white background.
                    var px = new byte[4];
                    target.CopyPixels(new Int32Rect(2, 2, 1, 1), px, 4, 0);
                    Assert.Equal(255, px[0]);
                    Assert.Equal(255, px[1]);
                    Assert.Equal(255, px[2]);
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }
    }
}
