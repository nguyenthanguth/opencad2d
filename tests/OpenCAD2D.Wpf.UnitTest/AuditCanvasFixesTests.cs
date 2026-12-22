using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for the canvas rendering findings from audit10 and audit24 (after R1 bands).
    /// </summary>
    public class AuditCanvasFixesTests
    {
        private static SKBitmap RenderToBitmap(int width, int height, Action<SKCanvas, SkiaCanvasRenderer> draw)
        {
            var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));

            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                draw(canvas, renderer);
                canvas.Flush();
            }

            return bitmap;
        }

        private static string WriteSolidPng(TestFolder folder, string name, SKColor color, int size = 32)
        {
            string path = Path.Combine(folder.FullPath, name);

            using (var bmp = new SKBitmap(size, size, SKColorType.Bgra8888, SKAlphaType.Premul))
            {
                bmp.Erase(color);

                using (SKImage img = SKImage.FromBitmap(bmp))
                using (SKData data = img.Encode(SKEncodedImageFormat.Png, 100))
                using (FileStream fs = File.Create(path))
                {
                    data.SaveTo(fs);
                }
            }

            return path;
        }

        [Fact]
        public void H3_DrawViewport_RotatedLayoutView_DrawsModelAndFrameAtRotatedPosition()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var redLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 100, 0))
            {
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
                LineWeight = DxfLineWeight.LineWeight200,
            };
            db.ModelSpace.AppendEntity(redLine);
            CadDocument doc = CadDocument.From(db, "h3.dxf");
            string layout = "Layout1";
            CadSpace space = doc.Spaces.Single(s => s.Name == layout);
            string vpHandle = CadLayouts.AddViewport(
                doc,
                layout,
                new[] { 20.0, 20.0, 180.0, 140.0 },
                "1:1",
                new[] { 50.0, 50.0 },
                null
            );
            var vp = (DxfViewport)doc.FindEntity(vpHandle);
            vp.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5);
            vp.LineWeight = DxfLineWeight.LineWeight200;
            doc.Regen();

            // Twist = 45 deg about the viewport's middle (100, 80) at scale 2.5: transforming only two corners
            // collapses the unrotated clip rect to y in [264.6, 335.4], clipping model point (95, 95) -> paper (145, 125)
            // and placing the viewport border away from the rotated corner (180, 140).
            var twistedView = new CadView(600, 600);
            twistedView.Set(100.0, 80.0, 2.5, Math.PI / 4.0);

            using (SKBitmap bmp = RenderToBitmap(600, 600, (canvas, renderer) => renderer.RenderScene(
                        canvas,
                        doc,
                        space,
                        twistedView,
                        new CanvasOptions
                        {
                            Background = 0x202020,
                            Paper = 0xFFFFFF,
                            ShowLineWeights = true,
                        }
                    )))
            {
                int modelX = (int)Math.Round(twistedView.DrawingToScreen.X(145.0, 125.0));
                int modelY = (int)Math.Round(twistedView.DrawingToScreen.Y(145.0, 125.0));
                int redNearModel = 0;

                for (int dy = -4; dy <= 4; dy++)
                {
                    for (int dx = -4; dx <= 4; dx++)
                    {
                        SKColor c = bmp.GetPixel(modelX + dx, modelY + dy);

                        if (c.Red > 200 && c.Green < 50 && c.Blue < 50)
                        {
                            redNearModel++;
                        }
                    }
                }

                Assert.True(
                    redNearModel > 5,
                    "Twisted layout view must draw red model line at rotated paper (145, 125) -> screen ("
                        + modelX
                        + ", "
                        + modelY
                        + "), got "
                        + redNearModel
                        + " red pixels."
                );

                int cornerX = (int)Math.Round(twistedView.DrawingToScreen.X(180.0, 140.0));
                int cornerY = (int)Math.Round(twistedView.DrawingToScreen.Y(180.0, 140.0));
                int blueNearCorner = 0;

                for (int dy = -4; dy <= 4; dy++)
                {
                    for (int dx = -4; dx <= 4; dx++)
                    {
                        SKColor c = bmp.GetPixel(cornerX + dx, cornerY + dy);

                        if (c.Blue > 200 && c.Red < 50 && c.Green < 50)
                        {
                            blueNearCorner++;
                        }
                    }
                }

                Assert.True(
                    blueNearCorner > 3,
                    "Twisted layout view must draw blue viewport border at rotated corner (180, 140) -> screen ("
                        + cornerX
                        + ", "
                        + cornerY
                        + "), got "
                        + blueNearCorner
                        + " blue pixels."
                );
            }
        }

        [Fact]
        public void H4_HighlightTiles_HugeScreenCoordinates_DoesNotOverflowTileIndex()
        {
            var db = new DxfDatabase("AC1027");
            var handles = new List<string>(4001);

            for (int i = 0; i < 4000; i++)
            {
                double x = (i % 100) * 10.0;
                double y = (i / 100) * 1.0;
                var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 5.0, y, 0));
                db.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            // Polyline whose screen x0 = 500, x1 = 1e13 (so x1 / tileWidth overflows Int32.MaxValue).
            var huge = new DxfLine(new GeoPoint3(500.0, 50.0, 0), new GeoPoint3(1e13, 50.0, 0));
            db.ModelSpace.AppendEntity(huge);
            handles.Add(huge.Handle);

            CadDocument doc = CadDocument.From(db, "h4.dxf");
            var view = new CadView(1600, 100);
            view.ZoomTo(new DisplayBox(0, 0, 1600, 100));
            var options = new CanvasOptions { SelectionColor = 0xFF0000 };

            byte[] single;
            byte[] tiled;

            using (var bmp1 = new SKBitmap(1600, 100, SKColorType.Bgra8888, SKAlphaType.Premul))
            using (var c1 = new SKCanvas(bmp1))
            using (var bmp2 = new SKBitmap(1600, 100, SKColorType.Bgra8888, SKAlphaType.Premul))
            using (var c2 = new SKCanvas(bmp2))
            using (SKPixmap pix2 = bmp2.PeekPixels())
            using (var renderer = new SkiaCanvasRenderer())
            {
                c1.Clear(SKColors.Black);
                renderer.RenderHighlight(c1, doc, doc.ModelSpace, view, options, handles, false, null);
                c1.Flush();
                single = bmp1.Bytes;

                c2.Clear(SKColors.Black);
                renderer.RenderHighlight(c2, doc, doc.ModelSpace, view, options, handles, false, pix2);
                c2.Flush();
                tiled = bmp2.Bytes;

                int redTiled = 0;

                for (int y = 0; y < 100; y++)
                {
                    SKColor p = bmp2.GetPixel(1200, y);

                    if (p.Red > 200 && p.Green < 50 && p.Blue < 50)
                    {
                        redTiled++;
                    }
                }

                Assert.True(redTiled > 0, "Huge-coordinate line was dropped in tiled highlight due to Int32 overflow.");
            }

            Assert.Equal(single, tiled);
        }

        [Fact]
        public void H5_SmallFieldTextWhenBarsOff_DrawsNoFieldGround_AndQuickTextNotMarkedDrawsNothing()
        {
            var db = new DxfDatabase("AC1027");
            var t = new DxfDBText
            {
                TextString = "FIELD TEXT",
                Position = new GeoPoint3(100, 50, 0),
                Height = 2.0,
            };
            db.ModelSpace.AppendEntity(t);
            CadDocument doc = CadDocument.From(db, "h5.dxf");
            DisplayList2 list = doc.GetDisplay(doc.ModelSpace);
            DisplayText2 item = list.Items.OfType<DisplayText2>().Single();
            item.IsField = true;

            var view = new CadView(400, 200);
            view.ZoomTo(new DisplayBox(0, 0, 400, 200));
            var options = new CanvasOptions { Background = 0x000000, SmallTextAsBars = false };

            // Height * zoom < 3.0 -> text is omitted, so field ground must also be omitted.
            using (
                SKBitmap bmp = RenderToBitmap(400, 200, (canvas, renderer) =>
                    renderer.RenderScene(canvas, doc, doc.ModelSpace, view, options)
                )
            )
            {
                int nonBlack = 0;

                for (int y = 0; y < 200; y++)
                {
                    for (int x = 0; x < 400; x++)
                    {
                        SKColor c = bmp.GetPixel(x, y);

                        if (c.Red != 0 || c.Green != 0 || c.Blue != 0)
                        {
                            nonBlack++;
                        }
                    }
                }

                Assert.Equal(0, nonBlack);
            }

            // Also verify HighlightTiles.DrawsNothing returns false for IsQuick text under threshold.
            Type tilesType = typeof(SkiaCanvasRenderer).GetNestedType("HighlightTiles", BindingFlags.NonPublic);
            MethodInfo drawsNothing = tilesType.GetMethod("DrawsNothing", BindingFlags.Static | BindingFlags.NonPublic);
            item.IsQuick = true;

            using (var renderer = new SkiaCanvasRenderer())
            {
                bool result = (bool)drawsNothing.Invoke(null, new object[] { item, 1.0, renderer, options });
                Assert.False(result, "DrawsNothing must return false for QTEXTMODE (IsQuick) text.");
            }
        }

        [Fact]
        public void H6_DrawWhole_MTextParts_DoNotInheritOuterOwnedPlotDashEffect()
        {
            using (var folder = new TestFolder())
            {
                var db = new DxfDatabase("AC1027");
                var mtext = new DxfMText
                {
                    Location = new GeoPoint3(10, 50, 0),
                    TextHeight = 10.0,
                    Width = 200.0,
                    Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
                    Contents = @"{\C2;\LMMMMMMMMMM}",
                };
                db.ModelSpace.AppendEntity(mtext);
                CadDocument doc = CadDocument.From(db, "h6.dxf");
                doc.PlotStyleFolder = folder.FullPath;

                // Custom CTB: ACI 1 gets a coarse dashed linetype override; ACI 2 uses object linetype (solid) and plots blue.
                CadPlotStyleSheet sheet = CadPlotStyleSheet.NewColorDependent();
                CadPlotStyle s1 = sheet.StyleForColorIndex(1);
                s1.Linetype = 1; // Dashed
                s1.Rgb = 0xFF0000;
                CadPlotStyle s2 = sheet.StyleForColorIndex(2);
                s2.Linetype = 31; // Use object linetype (Continuous)
                s2.Rgb = 0x0000FF;
                s2.LineWeightIndex = sheet.LineWeightIndexOf(2.00);
                sheet.Save(Path.Combine(folder.FullPath, "h6.ctb"));

                var settings = new CadPlotSettings
                {
                    Area = CadPlotArea.Window,
                    Window = new DisplayBox(0, 0, 150, 100),
                    FitToPaper = true,
                    StyleSheet = "h6.ctb",
                    PlotLineweights = true,
                };
                CadPlotPage page = CadPlotPage.Compute(doc, doc.ModelSpace, settings, DisplayBox.Empty);

                int width = 600;
                int height = 400;
                double scale = Math.Min(width / page.SheetWidth, height / page.SheetHeight);
                var sheetToCanvas = new Affine2(scale, 0, 0, -scale, 0, page.SheetHeight * scale);

                using (SKBitmap bmp = RenderToBitmap(width, height, (canvas, renderer) =>
                    {
                        canvas.Clear(SKColors.White);
                        renderer.RenderPlot(canvas, doc, doc.ModelSpace, page, settings, sheetToCanvas);
                    }))
                {
                    int underlineY = -1;

                    for (int y = height - 1; y >= 0; y--)
                    {
                        int blue = 0;

                        for (int x = 0; x < width; x++)
                        {
                            SKColor c = bmp.GetPixel(x, y);

                            if (c.Blue > 150 && c.Red < 100)
                            {
                                blue++;
                            }
                        }

                        if (blue > 10)
                        {
                            underlineY = y;
                            break;
                        }
                    }

                    Assert.True(underlineY >= 0, "Expected to find blue underline pixels.");

                    int firstX = -1,
                        lastX = -1;

                    for (int x = 0; x < width; x++)
                    {
                        SKColor c = bmp.GetPixel(x, underlineY);

                        if (c.Blue > 150 && c.Red < 100)
                        {
                            if (firstX < 0)
                            {
                                firstX = x;
                            }

                            lastX = x;
                        }
                    }

                    Assert.True(lastX - firstX > 50, "Expected underline span wider than 50 px.");
                    int gaps = 0;

                    for (int x = firstX; x <= lastX; x++)
                    {
                        SKColor c = bmp.GetPixel(x, underlineY);

                        if (c.Red > 200 && c.Green > 200 && c.Blue > 200)
                        {
                            gaps++;
                        }
                    }

                    Assert.Equal(0, gaps);
                }
            }
        }

        [Fact]
        public void H7_RenderFaded_ZeroShare_BlanksSolidFillAndFieldWithoutErasingLineBehindField()
        {
            var db = new DxfDatabase("AC1027");
            var solid = new DxfSolid(
                new GeoPoint3(20, 20, 0),
                new GeoPoint3(80, 20, 0),
                new GeoPoint3(20, 80, 0),
                new GeoPoint3(80, 80, 0)
            )
            {
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 7),
            };
            db.ModelSpace.AppendEntity(solid);
            var behindField = new DxfLine(new GeoPoint3(120, 50, 0), new GeoPoint3(210, 50, 0))
            {
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3),
                LineWeight = DxfLineWeight.LineWeight200,
            };
            db.ModelSpace.AppendEntity(behindField);
            var text = new DxfDBText
            {
                TextString = "FIELD",
                Position = new GeoPoint3(120, 40, 0),
                Height = 20,
            };
            db.ModelSpace.AppendEntity(text);
            CadDocument doc = CadDocument.From(db, "h7.dxf");
            DisplayText2 fieldItem = doc.GetDisplay(doc.ModelSpace).Items.OfType<DisplayText2>().Single();
            fieldItem.IsField = true;

            var view = new CadView(300, 150);
            view.ZoomTo(new DisplayBox(0, 0, 300, 150));
            var options = new CanvasOptions { Background = 0x000000, ShowLineWeights = true };

            // Measure the scene's single-coat field ground colour before fading.
            SKColor sceneFieldGround;
            int bgSampleX = (int)Math.Round(view.DrawingToScreen.X(123, 58));
            int bgSampleY = (int)Math.Round(view.DrawingToScreen.Y(123, 58));

            using (
                SKBitmap sceneBmp = RenderToBitmap(300, 150, (canvas, renderer) =>
                    renderer.RenderScene(canvas, doc, doc.ModelSpace, view, options)
                )
            )
            {
                sceneFieldGround = sceneBmp.GetPixel(bgSampleX, bgSampleY);
            }

            using (SKBitmap bmp = RenderToBitmap(300, 150, (canvas, renderer) =>
                {
                    renderer.RenderScene(canvas, doc, doc.ModelSpace, view, options);
                    renderer.RenderFaded(
                        canvas,
                        doc,
                        doc.ModelSpace,
                        view,
                        options,
                        new[] { solid.Handle, text.Handle },
                        0.0
                    );
                }))
            {
                int solidX = (int)Math.Round(view.DrawingToScreen.X(50, 50));
                int solidY = (int)Math.Round(view.DrawingToScreen.Y(50, 50));
                Assert.Equal(new SKColor(0, 0, 0, 255), bmp.GetPixel(solidX, solidY));

                // Field ground must not receive a second coat of grey (which made it brighter on base).
                SKColor afterFieldGround = bmp.GetPixel(bgSampleX, bgSampleY);
                Assert.True(
                    afterFieldGround.Red <= sceneFieldGround.Red,
                    "Field ground must not brighten during RenderFaded: before="
                        + sceneFieldGround
                        + ", after="
                        + afterFieldGround
                );

                // Non-faded green line strictly inside the field box must stay green (not erased by an opaque box).
                int greenBehindField = 0;
                int fMinX = (int)Math.Ceiling(view.DrawingToScreen.X(fieldItem.Bounds.MinX + 4.0, 50));
                int fMaxX = (int)Math.Floor(view.DrawingToScreen.X(fieldItem.Bounds.MaxX - 4.0, 50));
                int fLineY = (int)Math.Round(view.DrawingToScreen.Y(120, 50));

                for (int x = fMinX; x <= fMaxX; x++)
                {
                    SKColor c = bmp.GetPixel(x, fLineY);

                    if (c.Green > 150 && c.Red < 100 && c.Blue < 100)
                    {
                        greenBehindField++;
                    }
                }

                Assert.True(
                    greenBehindField > 10,
                    "Non-faded green line behind field text must stay drawn during RenderFaded, got "
                        + greenBehindField
                        + " green pixels."
                );
            }
        }

        [Fact]
        public void H7_RenderFaded_Viewport_BlanksModelContentWithoutErasingPaperNotesOverViewport()
        {
            DxfDatabase vpDb = CadTemplate.CreateMetric();
            vpDb.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0))
                {
                    Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
                    LineWeight = DxfLineWeight.LineWeight200,
                }
            );
            // Thin diagonal model line: 1 px stroke-based blanking leaves antialiased ghosts (>32 levels off white).
            vpDb.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 45, 0), new GeoPoint3(100, 82, 0))
                {
                    Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
                }
            );
            CadDocument vpDoc = CadDocument.From(vpDb, "h7-vp.dxf");
            CadSpace layout = vpDoc.Spaces.Single(s => s.Name == "Layout1");
            string vpHandle = CadLayouts.AddViewport(
                vpDoc,
                "Layout1",
                new[] { 10.0, 10.0, 110.0, 110.0 },
                "1:1",
                new[] { 50.0, 50.0 },
                null
            );
            var paperNote = new DxfLine(new GeoPoint3(20, 30, 0), new GeoPoint3(100, 30, 0))
            {
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3),
                LineWeight = DxfLineWeight.LineWeight200,
            };
            layout.Block.AppendEntity(paperNote);
            vpDoc.Regen();
            var vpView = new CadView(200, 200);
            vpView.ZoomTo(new DisplayBox(0, 0, 120, 120));
            var vpOptions = new CanvasOptions
            {
                Background = 0x202020,
                Paper = 0xFFFFFF,
                ShowLineWeights = true,
            };

            using (SKBitmap bmp = RenderToBitmap(200, 200, (canvas, renderer) =>
                {
                    renderer.RenderScene(canvas, vpDoc, layout, vpView, vpOptions);
                    renderer.RenderFaded(canvas, vpDoc, layout, vpView, vpOptions, new[] { vpHandle }, 0.0);
                }))
            {
                int redPixels = 0;
                int greenPixels = 0;

                for (int y = 0; y < 200; y++)
                {
                    for (int x = 0; x < 200; x++)
                    {
                        SKColor c = bmp.GetPixel(x, y);

                        if (c.Red > 200 && c.Green < 50 && c.Blue < 50)
                        {
                            redPixels++;
                        }

                        if (c.Green > 180 && c.Red < 50 && c.Blue < 50)
                        {
                            greenPixels++;
                        }
                    }
                }

                Assert.Equal(0, redPixels);
                Assert.True(
                    greenPixels > 20,
                    "Non-faded paper-space line sitting over a faded viewport must stay drawn, got "
                        + greenPixels
                        + " green pixels."
                );

                // Every pixel in the upper interior of the viewport (covering both the horizontal red line at y = 50
                // and the thin diagonal line from y = 45 to y = 82, well clear of the green paper note at y = 30 and
                // the viewport frame) must stay within 32 levels of white paper.
                int bandMinX = (int)Math.Ceiling(vpView.DrawingToScreen.X(18, 95));
                int bandMaxX = (int)Math.Floor(vpView.DrawingToScreen.X(102, 95));
                int bandMinY = (int)Math.Ceiling(vpView.DrawingToScreen.Y(18, 95));
                int bandMaxY = (int)Math.Floor(vpView.DrawingToScreen.Y(18, 42));
                int worstDev = 0;
                SKColor worstColor = default;
                int off32 = 0;

                for (int y = bandMinY; y <= bandMaxY; y++)
                {
                    for (int x = bandMinX; x <= bandMaxX; x++)
                    {
                        SKColor c = bmp.GetPixel(x, y);
                        int dev = 255 - Math.Min(c.Red, Math.Min(c.Green, c.Blue));

                        if (dev > 32)
                        {
                            off32++;
                        }

                        if (dev > worstDev)
                        {
                            worstDev = dev;
                            worstColor = c;
                        }
                    }
                }

                Assert.True(
                    off32 == 0,
                    $"Every pixel in the faded viewport band around the faded lines must be within 32 levels of white, got {off32} pixels >32 off white (worst dev={worstDev}, color={worstColor})."
                );
            }
        }

        [Fact]
        public void H7_RenderFaded_Layout_BlanksInUnderneathColourWithoutDarkBandsOrGhosts()
        {
            DxfDatabase db = CadTemplate.CreateMetric();

            for (int k = 0; k < 6; k++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, k * 14, 0), new GeoPoint3(120, k * 14 + 37, 0))
                    {
                        Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
                    }
                );
                db.ModelSpace.AppendEntity(
                    new DxfCircle(new GeoPoint3(60, 50, 0), new GeoVector3(0, 0, 1), 8 + k * 6)
                    {
                        Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3),
                    }
                );
            }

            CadDocument doc = CadDocument.From(db, "h7-layout-darkband.dxf");
            CadSpace layout = doc.Spaces.Single(s => s.Name == "Layout1");
            // Viewport on white paper.
            string vpOnPaper = CadLayouts.AddViewport(
                doc,
                "Layout1",
                new[] { 20.0, 20.0, 160.0, 130.0 },
                "1:1",
                new[] { 60.0, 50.0 },
                null
            );
            // Non-faded paper note lying over the on-paper viewport.
            var noteOverVp = new DxfLine(new GeoPoint3(10, 35, 0), new GeoPoint3(180, 35, 0))
            {
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5),
                LineWeight = DxfLineWeight.LineWeight200,
            };
            layout.Block.AppendEntity(noteOverVp);
            doc.Regen();

            var view = new CadView(600, 400);
            view.ZoomTo(new DisplayBox(0, 0, 190, 160));
            var options = new CanvasOptions
            {
                Background = 0x202020,
                Paper = 0xFFFFFF,
                ShowLineWeights = true,
            };

            using (SKBitmap bmp = RenderToBitmap(600, 400, (canvas, renderer) =>
                {
                    renderer.RenderScene(canvas, doc, layout, view, options);
                    renderer.RenderFaded(canvas, doc, layout, view, options, new[] { vpOnPaper }, 0.0);
                }))
            {
                // 1. Inside the on-paper viewport (above the blue note at y = 35): no pixel >32 off white, no dark bands.
                int minX = (int)Math.Ceiling(view.DrawingToScreen.X(28, 122));
                int maxX = (int)Math.Floor(view.DrawingToScreen.X(152, 122));
                int minY = (int)Math.Ceiling(view.DrawingToScreen.Y(28, 122));
                int maxY = (int)Math.Floor(view.DrawingToScreen.Y(28, 45));
                int offWhite = 0;
                int darkPixels = 0;
                int worstDev = 0;

                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        SKColor c = bmp.GetPixel(x, y);
                        int dev = 255 - Math.Min(c.Red, Math.Min(c.Green, c.Blue));

                        if (dev > 32)
                        {
                            offWhite++;
                        }

                        if (c.Red < 64 && c.Green < 64 && c.Blue < 64)
                        {
                            darkPixels++;
                        }

                        if (dev > worstDev)
                        {
                            worstDev = dev;
                        }
                    }
                }

                Assert.Equal(0, darkPixels);
                Assert.True(
                    offWhite == 0,
                    $"On-paper faded viewport must leave no ghosts or dark bands, got {offWhite} pixels >32 off white (worst dev={worstDev})."
                );

                // 2. Non-faded blue line crossing the on-paper viewport must remain drawn inside the viewport.
                int blueInVp = 0;
                int noteY = (int)Math.Round(view.DrawingToScreen.Y(90, 35));

                for (int x = minX; x <= maxX; x++)
                {
                    SKColor c = bmp.GetPixel(x, noteY);

                    if (c.Blue > 180 && c.Red < 50 && c.Green < 50)
                    {
                        blueInVp++;
                    }
                }

                Assert.True(
                    blueInVp > 80,
                    "Non-faded blue paper line over faded viewport must stay drawn, got " + blueInVp
                );
            }
        }

        [Fact]
        public void H7_RenderFaded_Layout_OffPaperViewportAndLine_BlankToCanvasBackground()
        {
            DxfDatabase db = CadTemplate.CreateMetric();

            for (int k = 0; k < 6; k++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, k * 14, 0), new GeoPoint3(120, k * 14 + 37, 0))
                    {
                        Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
                    }
                );
                db.ModelSpace.AppendEntity(
                    new DxfCircle(new GeoPoint3(60, 50, 0), new GeoVector3(0, 0, 1), 8 + k * 6)
                    {
                        Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3),
                    }
                );
            }

            CadDocument doc = CadDocument.From(db, "h7-layout-offpaper.dxf");
            CadSpace layout = doc.Spaces.Single(s => s.Name == "Layout1");
            // Viewport straddling the left edge of the A3 paper sheet (paper starts near x = -5).
            string vpStraddling = CadLayouts.AddViewport(
                doc,
                "Layout1",
                new[] { -50.0, 20.0, 10.0, 130.0 },
                "1:1",
                new[] { 60.0, 50.0 },
                null
            );
            // Faded paper-space line sitting on the dark pasteboard outside the paper sheet.
            var offPaperLine = new DxfLine(new GeoPoint3(-45, 145, 0), new GeoPoint3(-15, 145, 0))
            {
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
                LineWeight = DxfLineWeight.LineWeight200,
            };
            layout.Block.AppendEntity(offPaperLine);
            doc.Regen();

            var view = new CadView(600, 400);
            view.ZoomTo(new DisplayBox(-60, 0, 190, 160));
            var options = new CanvasOptions
            {
                Background = 0x202020,
                Paper = 0xFFFFFF,
                ShowLineWeights = true,
            };

            using (SKBitmap bmp = RenderToBitmap(600, 400, (canvas, renderer) =>
                {
                    renderer.RenderScene(canvas, doc, layout, view, options);
                    renderer.RenderFaded(
                        canvas,
                        doc,
                        layout,
                        view,
                        options,
                        new[] { vpStraddling, offPaperLine.Handle },
                        0.0
                    );
                }))
            {
                // 1. Straddling viewport: off-paper left half (x = -40..-18) must blank to dark canvas 0x202020, not white.
                int offMinX = (int)Math.Ceiling(view.DrawingToScreen.X(-40, 115));
                int offMaxX = (int)Math.Floor(view.DrawingToScreen.X(-18, 115));
                int offMinY = (int)Math.Ceiling(view.DrawingToScreen.Y(-40, 115));
                int offMaxY = (int)Math.Floor(view.DrawingToScreen.Y(-40, 45));
                int brightOnPasteboard = 0;

                for (int y = offMinY; y <= offMaxY; y++)
                {
                    for (int x = offMinX; x <= offMaxX; x++)
                    {
                        SKColor c = bmp.GetPixel(x, y);

                        if (
                            Math.Abs(c.Red - 0x20) > 32
                            || Math.Abs(c.Green - 0x20) > 32
                            || Math.Abs(c.Blue - 0x20) > 32
                        )
                        {
                            brightOnPasteboard++;
                        }
                    }
                }

                Assert.True(
                    brightOnPasteboard == 0,
                    "Off-paper half of a faded viewport must blank to canvas background 0x202020, got "
                        + brightOnPasteboard
                        + " pixels >32 off 0x202020."
                );

                // 2. Faded paper-space line sitting off the paper must also blank to 0x202020, not white paper.
                int lineMinX = (int)Math.Ceiling(view.DrawingToScreen.X(-43, 145));
                int lineMaxX = (int)Math.Floor(view.DrawingToScreen.X(-17, 145));
                int lineY = (int)Math.Round(view.DrawingToScreen.Y(-30, 145));
                int offBgOnLine = 0;

                for (int y = lineY - 4; y <= lineY + 4; y++)
                {
                    for (int x = lineMinX; x <= lineMaxX; x++)
                    {
                        SKColor c = bmp.GetPixel(x, y);

                        if (
                            Math.Abs(c.Red - 0x20) > 32
                            || Math.Abs(c.Green - 0x20) > 32
                            || Math.Abs(c.Blue - 0x20) > 32
                        )
                        {
                            offBgOnLine++;
                        }
                    }
                }

                Assert.True(
                    offBgOnLine == 0,
                    "Faded paper-space line outside PaperBounds must blank to canvas background 0x202020, got "
                        + offBgOnLine
                        + " pixels >32 off 0x202020."
                );
            }
        }

        [Fact]
        public void H7_RenderFaded_Viewport_RedrawsAdjacentTextWhoseLettersCrossIntoViewport()
        {
            DxfDatabase db = CadTemplate.CreateMetric();

            for (int k = 0; k < 6; k++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, k * 8, 0), new GeoPoint3(100, k * 8 + 37, 0))
                    {
                        Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
                    }
                );
            }

            CadDocument doc = CadDocument.From(db, "h7-vp-text-reach.dxf");
            CadSpace layout = doc.Spaces.Single(s => s.Name == "Layout1");
            CadLayouts.AddViewport(
                doc,
                "Layout1",
                new[] { 20.0, 20.0, 180.0, 140.0 },
                "1:1",
                new[] { 50.0, 50.0 },
                null
            );
            string vpB = CadLayouts.AddViewport(
                doc,
                "Layout1",
                new[] { 120.0, 60.0, 260.0, 180.0 },
                "1:2",
                new[] { 40.0, 40.0 },
                null
            );
            var note = new DxfDBText
            {
                TextString = "NOTE OVER VP",
                Position = new GeoPoint3(40, 100, 0),
                Height = 8,
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 6),
            };
            layout.Block.AppendEntity(note);
            doc.Regen();

            // Verify the precondition: the text's estimated display box stops short of viewport B (x = 120),
            // while its rendered glyphs cross into viewport B.
            DisplayText2 noteItem = doc.GetDisplay(layout).Items.OfType<DisplayText2>().Single();
            Assert.True(noteItem.VisibleBounds.MaxX < 120.0);

            var view = new CadView(1000, 700);
            view.ZoomTo(new DisplayBox(0, 0, 280, 200));
            var options = new CanvasOptions
            {
                Background = 0x202020,
                Paper = 0xFFFFFF,
                ShowLineWeights = true,
            };
            List<string> withoutB = doc.GetDisplay(layout)
                .Items.Select(i => i.Handle)
                .Where(h => h != null && !string.Equals(h, vpB, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            using (
                SKBitmap expected = RenderToBitmap(1000, 700, (c, r) =>
                    r.RenderOnly(c, doc, layout, view, options, withoutB)
                )
            )
            using (SKBitmap actual = RenderToBitmap(1000, 700, (c, r) =>
                {
                    r.RenderScene(c, doc, layout, view, options);
                    r.RenderFaded(c, doc, layout, view, options, new[] { vpB }, 0.0);
                }))
            {
                int off32 = 0;
                int worst = 0;

                for (int y = 0; y < 700; y++)
                {
                    for (int x = 0; x < 1000; x++)
                    {
                        SKColor a = actual.GetPixel(x, y);
                        SKColor e = expected.GetPixel(x, y);
                        int d = Math.Max(
                            Math.Abs(a.Red - e.Red),
                            Math.Max(Math.Abs(a.Green - e.Green), Math.Abs(a.Blue - e.Blue))
                        );

                        if (d > 32)
                        {
                            off32++;
                        }

                        if (d > worst)
                        {
                            worst = d;
                        }
                    }
                }

                Assert.True(
                    off32 == 0,
                    $"Fading viewport B must not clip letters of adjacent text 'NOTE OVER VP', got {off32} pixels >32 off (worst={worst})."
                );
            }
        }

        [Fact]
        public void H7_RenderFaded_ThroughViewport_Mspace_BlanksInPaperColourAndPreservesPaperLineOverHatch()
        {
            DxfDatabase db = CadTemplate.CreateMetric();

            for (int k = 0; k < 6; k++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, k * 12, 0), new GeoPoint3(100, k * 12 + 30, 0))
                    {
                        Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
                    }
                );
            }

            var solidHatch = new DxfHatch();
            solidHatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            solidHatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(40, 10), new GeoPoint2(90, 10), new GeoPoint2(90, 50), new GeoPoint2(40, 50) },
                null
            );
            solidHatch.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 4);
            db.ModelSpace.AppendEntity(solidHatch);

            CadDocument doc = CadDocument.From(db, "h7-through-mspace.dxf");
            CadSpace layout = doc.Spaces.Single(s => s.Name == "Layout1");
            // Viewport 20..180 x 20..140 at 1:1 centred on model (50, 50): paper (100, 80) = model (50, 50).
            // So model hatch (40..90, 10..50) lies at paper (90..140, 40..80).
            CadLayouts.AddViewport(
                doc,
                "Layout1",
                new[] { 20.0, 20.0, 180.0, 140.0 },
                "1:1",
                new[] { 50.0, 50.0 },
                null
            );
            // Non-faded blue paper-space line crossing right across the middle of the solid hatch at paper y = 60.
            var paperLine = new DxfLine(new GeoPoint3(10, 60, 0), new GeoPoint3(200, 60, 0))
            {
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5),
                LineWeight = DxfLineWeight.LineWeight100,
            };
            layout.Block.AppendEntity(paperLine);
            doc.Regen();

            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    var view = new CadView(800, 600);
                    var session = new CadCommandSession(doc);
                    var canvas = new CadCanvas
                    {
                        Document = doc,
                        Space = layout,
                        View = view,
                        Session = session,
                        ShowGrid = false,
                    };
                    canvas.Options.Background = 0x202020;
                    canvas.Options.Paper = 0xFFFFFF;
                    canvas.Options.ShowLineWeights = true;
                    canvas.Measure(new Size(800, 600));
                    canvas.Arrange(new Rect(0, 0, 800, 600));

                    try
                    {
                        view.Resize(canvas.ActualWidth, canvas.ActualHeight);
                        view.ZoomTo(new DisplayBox(0, 0, 220, 160));
                        doc.CurrentSpace = layout;
                        session.Feed("MSPACE");
                        Assert.NotNull(doc.ActiveViewport);

                        // Select all model entities (lines + solid hatch) and start MOVE waiting for second point so CadCanvas.Fade runs.
                        doc.Selection.Set(
                            doc.GetDisplay(doc.ModelSpace)
                                .Items.Select(i => i.Handle)
                                .Where(h => h != null)
                                .Distinct(StringComparer.OrdinalIgnoreCase)
                                .ToList()
                        );
                        session.Feed("MOVE");
                        session.Feed(new GeoPoint2(0, 0));
                        Assert.NotEmpty(canvas.Faded());

                        canvas.RenderNow();
                        byte[] png = canvas.BitmapPng();
                        Assert.NotNull(png);

                        using (SKBitmap bmp = SKBitmap.Decode(png))
                        {
                            // 1. Inside the viewport (inset from the black viewport border): zero dark pixels (< 64) on white paper.
                            int vpMinX = (int)Math.Ceiling(view.DrawingToScreen.X(26, 134));
                            int vpMaxX = (int)Math.Floor(view.DrawingToScreen.X(174, 134));
                            int vpMinY = (int)Math.Ceiling(view.DrawingToScreen.Y(26, 134));
                            int vpMaxY = (int)Math.Floor(view.DrawingToScreen.Y(26, 26));
                            int darkPixels = 0;

                            for (int y = vpMinY; y <= vpMaxY; y++)
                            {
                                for (int x = vpMinX; x <= vpMaxX; x++)
                                {
                                    SKColor c = bmp.GetPixel(x, y);

                                    if (c.Red < 64 && c.Green < 64 && c.Blue < 64)
                                    {
                                        darkPixels++;
                                    }
                                }
                            }

                            Assert.True(
                                darkPixels == 0,
                                $"Fading model entities through a viewport (MSPACE) must blank in white paper colour with no dark copies, got {darkPixels} dark (<64) pixels."
                            );

                            // 2. Non-faded blue paper-space line crossing the faded solid hatch (paper x = 95..135, y = 60) must stay drawn.
                            int lineMinX = (int)Math.Ceiling(view.DrawingToScreen.X(95, 60));
                            int lineMaxX = (int)Math.Floor(view.DrawingToScreen.X(135, 60));
                            int lineY = (int)Math.Round(view.DrawingToScreen.Y(115, 60));
                            int blueOnHatch = 0;

                            for (int x = lineMinX; x <= lineMaxX; x++)
                            {
                                SKColor c = bmp.GetPixel(x, lineY);

                                if (c.Blue > 180 && c.Red < 60 && c.Green < 60)
                                {
                                    blueOnHatch++;
                                }
                            }

                            Assert.True(
                                blueOnHatch > 40,
                                $"Non-faded blue paper line crossing a faded model hatch inside a viewport must stay drawn, got {blueOnHatch} blue pixels."
                            );
                        }
                    }
                    finally
                    {
                        canvas.Dispose();
                    }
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
        public void H7_RenderFaded_ThroughViewport_Mspace_DoesNotDarkenUntouchedPaperNoteEdges()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var modelHandles = new List<string>();

            for (int k = 0; k < 6; k++)
            {
                var line = new DxfLine(new GeoPoint3(0, k * 12, 0), new GeoPoint3(100, k * 12 + 30, 0))
                {
                    Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
                };
                db.ModelSpace.AppendEntity(line);
                modelHandles.Add(line.Handle);
            }

            var solidHatch = new DxfHatch();
            solidHatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            solidHatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(60, 10), new GeoPoint2(90, 10), new GeoPoint2(90, 30), new GeoPoint2(60, 30) },
                null
            );
            solidHatch.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 4);
            db.ModelSpace.AppendEntity(solidHatch);
            modelHandles.Add(solidHatch.Handle);

            CadDocument doc = CadDocument.From(db, "h7-through-edges.dxf");
            CadSpace layout = doc.Spaces.Single(s => s.Name == "Layout1");
            string vpHandle = CadLayouts.AddViewport(
                doc,
                "Layout1",
                new[] { 20.0, 20.0, 180.0, 140.0 },
                "1:1",
                new[] { 50.0, 50.0 },
                null
            );
            layout.Block.AppendEntity(
                new DxfLine(new GeoPoint3(10, 60, 0), new GeoPoint3(200, 60, 0))
                {
                    Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5),
                    LineWeight = DxfLineWeight.LineWeight050,
                }
            );
            layout.Block.AppendEntity(
                new DxfDBText
                {
                    TextString = "NOTE OVER VP",
                    Position = new GeoPoint3(40, 100, 0),
                    Height = 8,
                    Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 6),
                }
            );
            doc.Regen();

            DxfDatabase emptyDb = CadTemplate.CreateMetric();
            CadDocument emptyDoc = CadDocument.From(emptyDb, "h7-through-edges-empty.dxf");
            CadSpace emptyLayout = emptyDoc.Spaces.Single(s => s.Name == "Layout1");
            CadLayouts.AddViewport(
                emptyDoc,
                "Layout1",
                new[] { 20.0, 20.0, 180.0, 140.0 },
                "1:1",
                new[] { 50.0, 50.0 },
                null
            );
            emptyLayout.Block.AppendEntity(
                new DxfLine(new GeoPoint3(10, 60, 0), new GeoPoint3(200, 60, 0))
                {
                    Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5),
                    LineWeight = DxfLineWeight.LineWeight050,
                }
            );
            emptyLayout.Block.AppendEntity(
                new DxfDBText
                {
                    TextString = "NOTE OVER VP",
                    Position = new GeoPoint3(40, 100, 0),
                    Height = 8,
                    Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 6),
                }
            );
            emptyDoc.Regen();

            var view = new CadView(1000, 700);
            view.ZoomTo(new DisplayBox(0, 0, 220, 160));
            var options = new CanvasOptions
            {
                Background = 0x202020,
                Paper = 0xFFFFFF,
                ShowLineWeights = true,
            };
            var through = (DxfViewport)doc.FindEntity(vpHandle);
            CadView modelView = CadViewports.ModelView(view, through);

            using (
                SKBitmap noModel = RenderToBitmap(1000, 700, (c, r) =>
                    r.RenderScene(c, emptyDoc, emptyLayout, view, options)
                )
            )
            using (SKBitmap scene = RenderToBitmap(1000, 700, (c, r) => r.RenderScene(c, doc, layout, view, options)))
            {
                foreach (double share in new[] { 0.0, 0.2 })
                {
                    using (SKBitmap faded = RenderToBitmap(1000, 700, (c, r) =>
                        {
                            r.RenderScene(c, doc, layout, view, options);
                            r.RenderFadedThrough(
                                c,
                                doc,
                                layout,
                                through,
                                view,
                                modelView,
                                options,
                                modelHandles,
                                share
                            );
                        }))
                    {
                        int untouchedOff32 = 0;
                        int untouchedWorst = 0;

                        for (int y = 0; y < 700; y++)
                        {
                            for (int x = 0; x < 1000; x++)
                            {
                                SKColor s = scene.GetPixel(x, y);
                                SKColor e = noModel.GetPixel(x, y);

                                // Pixels equal in scene and noModel are untouched by the faded model entities (including
                                // antialiased edges of paper notes over the viewport).
                                if (s != e)
                                {
                                    continue;
                                }

                                SKColor f = faded.GetPixel(x, y);
                                int d = Math.Max(
                                    Math.Abs(f.Red - e.Red),
                                    Math.Max(Math.Abs(f.Green - e.Green), Math.Abs(f.Blue - e.Blue))
                                );

                                if (d > 32)
                                {
                                    untouchedOff32++;
                                }

                                if (d > untouchedWorst)
                                {
                                    untouchedWorst = d;
                                }
                            }
                        }

                        Assert.True(
                            untouchedOff32 == 0,
                            $"MSPACE fade (share={share}) must not darken untouched paper-note edges over the viewport, got {untouchedOff32} pixels >32 off (worst={untouchedWorst})."
                        );

                        if (share == 0.0)
                        {
                            // Model hatch (60..90, 10..30) maps to paper (110..140, 40..60); verify the hatch and its
                            // entire outline leave no >32-level edge trace against the no-model scene.
                            int hMinX = (int)Math.Floor(view.DrawingToScreen.X(108, 62));
                            int hMaxX = (int)Math.Ceiling(view.DrawingToScreen.X(142, 62));
                            int hMinY = (int)Math.Floor(view.DrawingToScreen.Y(108, 62));
                            int hMaxY = (int)Math.Ceiling(view.DrawingToScreen.Y(108, 38));
                            int hatchOff32 = 0;
                            int hatchWorst = 0;

                            for (int y = hMinY; y <= hMaxY; y++)
                            {
                                for (int x = hMinX; x <= hMaxX; x++)
                                {
                                    SKColor f = faded.GetPixel(x, y);
                                    SKColor e = noModel.GetPixel(x, y);
                                    int d = Math.Max(
                                        Math.Abs(f.Red - e.Red),
                                        Math.Max(Math.Abs(f.Green - e.Green), Math.Abs(f.Blue - e.Blue))
                                    );

                                    if (d > 32)
                                    {
                                        hatchOff32++;
                                    }

                                    if (d > hatchWorst)
                                    {
                                        hatchWorst = d;
                                    }
                                }
                            }

                            Assert.True(
                                hatchOff32 == 0,
                                $"MSPACE fade at share 0 must erase the solid fill and its outline cleanly against the no-model scene, got {hatchOff32} pixels >32 off (worst={hatchWorst})."
                            );
                        }
                    }
                }
            }
        }

        [Fact]
        public void H7_RenderFaded_PolygonalClippedViewport_MatchesSceneWithoutViewportAlongBoundary()
        {
            DxfDatabase db = CadTemplate.CreateMetric();

            for (int k = 0; k < 8; k++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, k * 10, 0), new GeoPoint3(120, k * 10 + 37, 0))
                    {
                        Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
                    }
                );
            }

            CadDocument doc = CadDocument.From(db, "h7-poly-vp.dxf");
            CadSpace layout = doc.Spaces.Single(s => s.Name == "Layout1");
            string vpHandle = CadLayouts.AddViewport(
                doc,
                "Layout1",
                new[] { 20.0, 20.0, 180.0, 140.0 },
                "1:1",
                new[] { 50.0, 50.0 },
                null
            );
            var poly = new DxfPolyline { Closed = true, Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 6) };
            GeoPoint2[] pts =
            {
                new GeoPoint2(30, 30),
                new GeoPoint2(170, 40),
                new GeoPoint2(150, 130),
                new GeoPoint2(90, 100),
                new GeoPoint2(40, 135),
            };

            for (int i = 0; i < pts.Length; i++)
            {
                poly.AddVertexAt(i, pts[i], 0, 0, 0);
            }

            layout.Block.AppendEntity(poly);
            ((DxfViewport)doc.FindEntity(vpHandle)).ClipTo(poly);
            layout.Block.AppendEntity(
                new DxfLine(new GeoPoint3(10, 60, 0), new GeoPoint3(200, 60, 0))
                {
                    Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5),
                    LineWeight = DxfLineWeight.LineWeight050,
                }
            );
            doc.Regen();

            var view = new CadView(1000, 700);
            view.ZoomTo(new DisplayBox(0, 0, 220, 160));
            var options = new CanvasOptions
            {
                Background = 0x202020,
                Paper = 0xFFFFFF,
                ShowLineWeights = true,
            };
            List<string> withoutVp = doc.GetDisplay(layout)
                .Items.Select(i => i.Handle)
                .Where(h => h != null && !string.Equals(h, vpHandle, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            using (
                SKBitmap expected = RenderToBitmap(1000, 700, (c, r) =>
                    r.RenderOnly(c, doc, layout, view, options, withoutVp)
                )
            )
            using (SKBitmap actual = RenderToBitmap(1000, 700, (c, r) =>
                {
                    r.RenderScene(c, doc, layout, view, options);
                    r.RenderFaded(c, doc, layout, view, options, new[] { vpHandle }, 0.0);
                }))
            {
                int off32 = 0;
                int worst = 0;

                for (int y = 0; y < 700; y++)
                {
                    for (int x = 0; x < 1000; x++)
                    {
                        SKColor a = actual.GetPixel(x, y);
                        SKColor e = expected.GetPixel(x, y);
                        int d = Math.Max(
                            Math.Abs(a.Red - e.Red),
                            Math.Max(Math.Abs(a.Green - e.Green), Math.Abs(a.Blue - e.Blue))
                        );

                        if (d > 32)
                        {
                            off32++;
                        }

                        if (d > worst)
                        {
                            worst = d;
                        }
                    }
                }

                Assert.True(
                    off32 == 0,
                    $"Fading a polygonal clipped viewport at share 0 must match the scene without the viewport along its boundary too, got {off32} pixels >32 off (worst={worst})."
                );
            }
        }

        [Fact]
        public void H7_RenderFaded_ClippedViewport_BlanksInteriorAndPreservesBoundaryAndNotes()
        {
            DxfDatabase db = CadTemplate.CreateMetric();

            for (int k = 0; k < 5; k++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 10 + k * 20, 0), new GeoPoint3(120, 25 + k * 20, 0))
                    {
                        Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
                    }
                );
            }

            CadDocument doc = CadDocument.From(db, "h7-clipped-vp.dxf");
            CadSpace layout = doc.Spaces.Single(s => s.Name == "Layout1");
            string vpHandle = CadLayouts.AddViewport(
                doc,
                "Layout1",
                new[] { 20.0, 20.0, 140.0, 140.0 },
                "1:1",
                new[] { 60.0, 60.0 },
                null
            );
            var vp = (DxfViewport)doc.FindEntity(vpHandle);
            var boundary = new DxfCircle(new GeoPoint3(80, 80, 0), new GeoVector3(0, 0, 1), 50)
            {
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3),
                LineWeight = DxfLineWeight.LineWeight200,
            };
            layout.Block.AppendEntity(boundary);
            vp.ClipTo(boundary);
            var note = new DxfLine(new GeoPoint3(40, 50, 0), new GeoPoint3(120, 50, 0))
            {
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5),
                LineWeight = DxfLineWeight.LineWeight200,
            };
            layout.Block.AppendEntity(note);
            doc.Regen();

            var view = new CadView(300, 300);
            view.ZoomTo(new DisplayBox(10, 10, 150, 150));
            var options = new CanvasOptions
            {
                Background = 0x202020,
                Paper = 0xFFFFFF,
                ShowLineWeights = true,
            };

            using (SKBitmap bmp = RenderToBitmap(300, 300, (canvas, renderer) =>
                {
                    renderer.RenderScene(canvas, doc, layout, view, options);
                    renderer.RenderFaded(canvas, doc, layout, view, options, new[] { vpHandle }, 0.0);
                }))
            {
                // Upper interior of the circular clip (clear of the blue note at y = 50 and the circle border at r = 50).
                int minX = (int)Math.Ceiling(view.DrawingToScreen.X(55, 110));
                int maxX = (int)Math.Floor(view.DrawingToScreen.X(105, 110));
                int minY = (int)Math.Ceiling(view.DrawingToScreen.Y(55, 110));
                int maxY = (int)Math.Floor(view.DrawingToScreen.Y(55, 65));
                int offWhite = 0;

                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        SKColor c = bmp.GetPixel(x, y);
                        int dev = 255 - Math.Min(c.Red, Math.Min(c.Green, c.Blue));

                        if (dev > 32)
                        {
                            offWhite++;
                        }
                    }
                }

                Assert.Equal(0, offWhite);

                // Non-faded green boundary circle and non-faded blue paper note must remain drawn.
                int greenBorder = 0;
                int blueNote = 0;

                for (int y = 0; y < 300; y++)
                {
                    for (int x = 0; x < 300; x++)
                    {
                        SKColor c = bmp.GetPixel(x, y);

                        if (c.Green > 180 && c.Red < 50 && c.Blue < 50)
                        {
                            greenBorder++;
                        }

                        if (c.Blue > 180 && c.Red < 50 && c.Green < 50)
                        {
                            blueNote++;
                        }
                    }
                }

                Assert.True(greenBorder > 100, "Non-faded clip boundary entity must stay drawn, got " + greenBorder);
                Assert.True(
                    blueNote > 80,
                    "Non-faded blue paper note over clipped viewport must stay drawn, got " + blueNote
                );
            }
        }

        [Fact]
        public void H7_RenderFaded_TransparentImage_BlanksOpaquePixelsAndPreservesWorkingSetLines()
        {
            using (var folder = new TestFolder())
            {
                // 64x64 PNG: left half opaque blue, right half fully clear (transparent).
                string halfClearPng = Path.Combine(folder.FullPath, "half-clear.png");

                using (var src = new SKBitmap(64, 64, SKColorType.Bgra8888, SKAlphaType.Premul))
                {
                    for (int y = 0; y < 64; y++)
                    {
                        for (int x = 0; x < 64; x++)
                        {
                            src.SetPixel(x, y, x < 32 ? new SKColor(30, 60, 220, 255) : new SKColor(0, 0, 0, 0));
                        }
                    }

                    using (SKImage encoded = SKImage.FromBitmap(src))
                    using (SKData data = encoded.Encode(SKEncodedImageFormat.Png, 100))
                    using (FileStream fs = File.Create(halfClearPng))
                    {
                        data.SaveTo(fs);
                    }
                }

                var imgDb = new DxfDatabase("AC1027");
                var workingLine = new DxfLine(new GeoPoint3(10, 50, 0), new GeoPoint3(90, 50, 0))
                {
                    Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3),
                    LineWeight = DxfLineWeight.LineWeight200,
                };
                imgDb.ModelSpace.AppendEntity(workingLine);
                DxfDBDictionary dict = DxfRasterImageDef.CreateImageDictionary(imgDb);
                var def = new DxfRasterImageDef(halfClearPng, new GeoVector2(64, 64));
                dict.SetAt("half-clear", def);
                var img = new DxfRasterImage(def) { ImageTransparency = true };
                img.SetOrientation(new GeoPoint3(10, 10, 0), new GeoVector3(80, 0, 0), new GeoVector3(0, 80, 0));
                imgDb.ModelSpace.AppendEntity(img);
                CadDocument imgDoc = CadDocument.From(imgDb, Path.Combine(folder.FullPath, "h7-img.dxf"));
                var imgView = new CadView(200, 200);
                imgView.ZoomTo(new DisplayBox(0, 0, 100, 100));
                var imgOptions = new CanvasOptions { Background = 0x000000, ShowLineWeights = true };

                using (SKBitmap bmp = RenderToBitmap(200, 200, (canvas, renderer) =>
                    {
                        renderer.RenderScene(canvas, imgDoc, imgDoc.ModelSpace, imgView, imgOptions);
                        renderer.RenderFaded(
                            canvas,
                            imgDoc,
                            imgDoc.ModelSpace,
                            imgView,
                            imgOptions,
                            new[] { img.Handle },
                            0.0
                        );
                    }))
                {
                    int bluePixels = 0;
                    int greenUnderClearHalf = 0;
                    int midX = (int)Math.Round(imgView.DrawingToScreen.X(50, 50));

                    for (int y = 0; y < 200; y++)
                    {
                        for (int x = 0; x < 200; x++)
                        {
                            SKColor c = bmp.GetPixel(x, y);

                            if (c.Blue > 150 && c.Red < 80 && c.Green < 100)
                            {
                                bluePixels++;
                            }

                            if (x > midX + 2 && c.Green > 180 && c.Red < 50 && c.Blue < 50)
                            {
                                greenUnderClearHalf++;
                            }
                        }
                    }

                    Assert.True(
                        bluePixels == 0,
                        "Opaque pixels of a transparent faded image must be blanked at share 0, got "
                            + bluePixels
                            + " blue pixels."
                    );
                    Assert.True(
                        greenUnderClearHalf > 20,
                        "Non-faded line under the clear half of a transparent faded image must stay drawn, got "
                            + greenUnderClearHalf
                            + " green pixels."
                    );
                }
            }
        }

        [Fact]
        public void M1_Render_SelectedImage_KeepsPictureVisibleWithHighlightFrame_AndRenderFadedBlanksIt()
        {
            using (var folder = new TestFolder())
            {
                string png = WriteSolidPng(folder, "green.png", new SKColor(0, 200, 0, 255));
                var db = new DxfDatabase("AC1027");
                DxfDBDictionary dict = DxfRasterImageDef.CreateImageDictionary(db);
                var def = new DxfRasterImageDef(png, new GeoVector2(32, 32));
                dict.SetAt("green", def);
                var img = new DxfRasterImage(def);
                img.SetOrientation(new GeoPoint3(10, 10, 0), new GeoVector3(80, 0, 0), new GeoVector3(0, 80, 0));
                db.ModelSpace.AppendEntity(img);
                CadDocument doc = CadDocument.From(db, Path.Combine(folder.FullPath, "m1.dxf"));
                var view = new CadView(200, 200);
                view.ZoomTo(new DisplayBox(0, 0, 100, 100));
                int cx = (int)Math.Round(view.DrawingToScreen.X(50, 50));
                int cy = (int)Math.Round(view.DrawingToScreen.Y(50, 50));

                using (
                    SKBitmap bmp = RenderToBitmap(200, 200, (canvas, renderer) =>
                        renderer.Render(
                            canvas,
                            doc,
                            doc.ModelSpace,
                            view,
                            new CanvasOptions { Background = 0x000000, Selected = new[] { img.Handle } }
                        )
                    )
                )
                {
                    SKColor center = bmp.GetPixel(cx, cy);
                    Assert.True(
                        center.Green > 150,
                        "Selected image must remain visible in single-pass Render, got " + center
                    );
                }

                using (SKBitmap bmp = RenderToBitmap(200, 200, (canvas, renderer) =>
                    {
                        var opts = new CanvasOptions { Background = 0x000000 };
                        renderer.RenderScene(canvas, doc, doc.ModelSpace, view, opts);
                        renderer.RenderFaded(canvas, doc, doc.ModelSpace, view, opts, new[] { img.Handle }, 0.0);
                    }))
                {
                    Assert.Equal(new SKColor(0, 0, 0, 255), bmp.GetPixel(cx, cy));
                }
            }
        }

        [Fact]
        public void M2_RenderHighlight_XClippedWipeout_ClipsOutlineToBlockClip()
        {
            CadDocument doc = CadDocument.From(new DxfDatabase("AC1027"), "m2.dxf");
            RenderDrawings.Run(new CadCommandSession(doc), "WIPEOUTFRAME;0;WIPEOUT;0,0;100,0;100,100;0,100;;");
            DisplayList2 list = doc.GetDisplay(doc.ModelSpace);
            DisplayFill2 mask = list.Items.OfType<DisplayFill2>().Single(f => f.IsMask);
            mask.BlockClip = new DisplayClipRegion(
                new DisplayClip2(new[] { 0.0, 0.0, 50.0, 0.0, 50.0, 100.0, 0.0, 100.0 }, new double[4]),
                null
            );

            var view = new CadView(200, 200);
            view.ZoomTo(new DisplayBox(-10, -10, 110, 110));
            var options = new CanvasOptions { Background = 0x000000, SelectionColor = 0xFF0000 };

            using (SKBitmap bmp = RenderToBitmap(200, 200, (canvas, renderer) =>
                {
                    canvas.Clear(SKColors.Black);
                    renderer.RenderHighlight(canvas, doc, doc.ModelSpace, view, options, new[] { mask.Handle }, false);
                }))
            {
                int outsideX = (int)Math.Round(view.DrawingToScreen.X(100, 50));
                int midY = (int)Math.Round(view.DrawingToScreen.Y(100, 50));
                int redOutside = 0;

                for (int dx = -3; dx <= 3; dx++)
                {
                    SKColor p = bmp.GetPixel(outsideX + dx, midY);

                    if (p.Red > 150)
                    {
                        redOutside++;
                    }
                }

                Assert.Equal(0, redOutside);
            }
        }

        [Fact]
        public void M3_FontResolution_InvalidPathCharsAndFontFileMeasureWidth()
        {
            double w = SkiaCanvasRenderer.MeasureWidth("bad|font<name>", false, false, "ABC");
            Assert.True(w > 0.0);

            var db = new DxfDatabase("AC1027");
            var style = new DxfTextStyleTableRecord { Name = "BADSTYLE", FileName = "bad|font<name>" };
            db.TextStyleTable.Add(style);
            db.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "SAFE",
                    TextStyleName = "BADSTYLE",
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 10,
                }
            );
            CadDocument doc = CadDocument.From(db, "m3.dxf");
            var view = new CadView(100, 100);
            view.ZoomTo(new DisplayBox(0, 0, 50, 20));

            using (
                SKBitmap bmp = RenderToBitmap(100, 100, (canvas, renderer) =>
                    renderer.Render(canvas, doc, doc.ModelSpace, view, new CanvasOptions())
                )
            )
            {
                Assert.NotNull(bmp);
            }

            string courPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "cour.ttf");

            if (File.Exists(courPath))
            {
                double fromFile = SkiaCanvasRenderer.MeasureWidth("cour.ttf", false, false, "IIII");
                double fromFamily = SkiaCanvasRenderer.MeasureWidth("Courier New", false, false, "IIII");
                Assert.Equal(fromFamily, fromFile, 4);
            }

            double missingBold = SkiaCanvasRenderer.MeasureWidth("NoSuchFont_Audit24_XYZ", true, false, "MMMM");
            double arialBold = SkiaCanvasRenderer.MeasureWidth("Arial", true, false, "MMMM");
            Assert.Equal(arialBold, missingBold, 4);
        }

        [Fact]
        public void M5_NonFiniteInputs_DoNotThrowOrProduceNaNCoordinates()
        {
            var style = new DisplayStyle(0xFFFFFF, 0.25, new[] { 5.0, 2.5 });
            var items = new DisplayItem2[]
            {
                new DisplayArc2(50, 50, 20, double.NaN, 1.0, style, "1", "0"),
                new DisplayArc2(50, 50, 20, 0.0, double.NaN, style, "2", "0"),
                new DisplayRay2(0, 0, 1, 0, true, style, "3", "0"),
                new DisplayText2("A", 10, 10, 10, 0, 1, 0, 0, style, "4", "0", "Arial", Math.PI / 2.0, false),
            };

            var db = new DxfDatabase("AC1027");
            CadDocument doc = CadDocument.From(db, "m5.dxf");
            var view = new CadView(200, 200);
            view.ZoomTo(new DisplayBox(0, 0, 100, 100));

            using (var bmp = new SKBitmap(200, 200, SKColorType.Bgra8888, SKAlphaType.Premul))
            using (var canvas = new SKCanvas(bmp))
            using (var renderer = new SkiaCanvasRenderer())
            {
                renderer.RenderItems(canvas, doc, doc.ModelSpace, view, new CanvasOptions(), items);

                IReadOnlyList<double[]> rings = renderer.LetterRings((DisplayText2)items[3], new CanvasOptions());
                Assert.NotEmpty(rings);

                foreach (double[] ring in rings)
                {
                    foreach (double coord in ring)
                    {
                        Assert.True(
                            !double.IsNaN(coord) && !double.IsInfinity(coord) && Math.Abs(coord) < 1e4,
                            "Coordinate out of range: " + coord
                        );
                    }
                }
            }
        }

        [Fact]
        public void M6_HighlightTiles_EmptyPixmap_FallsBackToSingleThreadWithoutThrowing()
        {
            var db = new DxfDatabase("AC1027");
            var handles = new List<string>(4000);

            for (int i = 0; i < 4000; i++)
            {
                var line = new DxfLine(new GeoPoint3(i % 100, i / 100, 0), new GeoPoint3(i % 100 + 0.5, i / 100, 0));
                db.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            CadDocument doc = CadDocument.From(db, "m6.dxf");
            var view = new CadView(200, 200);
            view.ZoomTo(new DisplayBox(0, 0, 100, 50));

            using (var bmp = new SKBitmap(200, 200, SKColorType.Bgra8888, SKAlphaType.Premul))
            using (var canvas = new SKCanvas(bmp))
            using (var emptyPixmap = new SKPixmap())
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(SKColors.Black);
                renderer.RenderHighlight(
                    canvas,
                    doc,
                    doc.ModelSpace,
                    view,
                    new CanvasOptions(),
                    handles,
                    false,
                    emptyPixmap
                );
            }

            Type tilesType = typeof(SkiaCanvasRenderer).GetNestedType("HighlightTiles", BindingFlags.NonPublic);
            MethodInfo pixelBox = tilesType.GetMethod("PixelBox", BindingFlags.Static | BindingFlags.NonPublic);
            var lineItem = new DisplayPolyline2(
                new[] { 10.0, 10.0, 20.0, 10.0 },
                false,
                new DisplayStyle(0xFFFFFF, 0.25, null),
                "1",
                "0"
            );
            var opts = new CanvasOptions { SelectedLineWidth = 10f };
            ParameterInfo[] parameters = pixelBox.GetParameters();
            object[] args =
                parameters.Length == 8
                    ? new object[] { lineItem, Affine2.Identity, opts, true, 0.0, 0.0, 0.0, 0.0 }
                    : new object[] { lineItem, Affine2.Identity, opts, 0.0, 0.0, 0.0, 0.0 };
            bool ok = (bool)pixelBox.Invoke(null, args);
            Assert.True(ok);
            double x0 = (double)args[parameters.Length - 4];
            Assert.True(x0 <= -13.0, "PixelBox ignored SelectedLineWidth=10f: x0=" + x0);

            // Also check tiled vs single-thread pixel parity with wide SelectedLineWidth=10f and hover=true.
            byte[] singleWide;
            byte[] tiledWide;

            using (var b1 = new SKBitmap(200, 200, SKColorType.Bgra8888, SKAlphaType.Premul))
            using (var c1 = new SKCanvas(b1))
            using (var b2 = new SKBitmap(200, 200, SKColorType.Bgra8888, SKAlphaType.Premul))
            using (var c2 = new SKCanvas(b2))
            using (SKPixmap p2 = b2.PeekPixels())
            using (var renderer = new SkiaCanvasRenderer())
            {
                c1.Clear(SKColors.Black);
                renderer.RenderHighlight(c1, doc, doc.ModelSpace, view, opts, handles, true, null);
                c1.Flush();
                singleWide = b1.Bytes;

                c2.Clear(SKColors.Black);
                renderer.RenderHighlight(c2, doc, doc.ModelSpace, view, opts, handles, true, p2);
                c2.Flush();
                tiledWide = b2.Bytes;
            }

            Assert.Equal(singleWide, tiledWide);
        }

        [Fact]
        public void M7_DrawViewport_UsesEntityColorAndPlotStyle()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = CadTemplate.CreateMetric();
                CadDocument doc = CadDocument.From(db, "m7.dxf");
                doc.PlotStyleFolder = folder.FullPath;
                CadSpace layout = doc.Spaces.Single(s => s.Name == "Layout1");
                string vpHandle = CadLayouts.AddViewport(
                    doc,
                    "Layout1",
                    new[] { 20.0, 20.0, 120.0, 120.0 },
                    "1:1",
                    new[] { 0.0, 0.0 },
                    null
                );
                var vp = (DxfViewport)doc.FindEntity(vpHandle);
                vp.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
                vp.LineWeight = DxfLineWeight.LineWeight050;
                doc.Regen();

                var view = new CadView(200, 200);
                view.ZoomTo(new DisplayBox(0, 0, 140, 140));
                var options = new CanvasOptions
                {
                    Background = 0x202020,
                    Paper = 0xFFFFFF,
                    ShowLineWeights = true,
                };

                using (
                    SKBitmap bmp = RenderToBitmap(200, 200, (canvas, renderer) =>
                        renderer.RenderScene(canvas, doc, layout, view, options)
                    )
                )
                {
                    int redPixels = 0;

                    for (int y = 0; y < 200; y++)
                    {
                        for (int x = 0; x < 200; x++)
                        {
                            SKColor c = bmp.GetPixel(x, y);

                            if (c.Red > 200 && c.Green < 50 && c.Blue < 50)
                            {
                                redPixels++;
                            }
                        }
                    }

                    Assert.True(
                        redPixels > 50,
                        "Red viewport frame must render red (not hardcoded grey 0x808080), got "
                            + redPixels
                            + " red pixels."
                    );
                }

                // Plot with CTB mapping ACI 1 -> blue (0x0000FF): frame must plot blue, not grey.
                CadPlotStyleSheet sheet = CadPlotStyleSheet.NewColorDependent();
                CadPlotStyle s1 = sheet.StyleForColorIndex(1);
                s1.Rgb = 0x0000FF;
                s1.LineWeightIndex = sheet.LineWeightIndexOf(2.00);
                sheet.Save(Path.Combine(folder.FullPath, "m7.ctb"));

                CadPlotSettings plotSettings = CadPlotSettings.Read(doc, layout);
                plotSettings.Area = CadPlotArea.Layout;
                plotSettings.StyleSheet = "m7.ctb";
                plotSettings.PlotLineweights = true;
                CadPlotPage page = CadPlotPage.Compute(doc, layout, plotSettings, DisplayBox.Empty);
                double scale = Math.Min(600.0 / page.SheetWidth, 600.0 / page.SheetHeight);
                var toCanvas = new Affine2(scale, 0, 0, -scale, 0, page.SheetHeight * scale);

                using (SKBitmap bmp = RenderToBitmap(600, 600, (canvas, renderer) =>
                    {
                        canvas.Clear(SKColors.White);
                        renderer.RenderPlot(canvas, doc, layout, page, plotSettings, toCanvas);
                    }))
                {
                    int bluePixels = 0;

                    for (int y = 0; y < 600; y++)
                    {
                        for (int x = 0; x < 600; x++)
                        {
                            SKColor c = bmp.GetPixel(x, y);

                            if (c.Blue > 200 && c.Red < 50 && c.Green < 50)
                            {
                                bluePixels++;
                            }
                        }
                    }

                    Assert.True(bluePixels > 50, "CTB-mapped viewport frame must plot blue, got " + bluePixels);
                }
            }
        }

        [Fact]
        public void M8_CadLabeller_BlockEditorAndWipeout_UseZeroGround()
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "B1" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0)));
            CadDocument doc = CadDocument.From(db, "m8.dxf");
            Assert.True(doc.OpenBlockEditor("B1").Succeeded);

            var options = new CanvasOptions
            {
                Background = 0x123456,
                BlockEditorBackground = 0x3B4049,
                IdOf = _ => 9,
            };
            var view = new CadView(100, 100);
            view.ZoomTo(new DisplayBox(-10, -10, 60, 60));

            using (
                SKBitmap bmp = RenderToBitmap(100, 100, (canvas, renderer) =>
                    renderer.Render(canvas, doc, doc.BlockEditor.Space, view, options)
                )
            )
            {
                Assert.Equal(new SKColor(0, 0, 0, 255), bmp.GetPixel(0, 0));
            }

            CadDocument wDoc = CadDocument.From(new DxfDatabase("AC1027"), "m8-w.dxf");
            RenderDrawings.Run(new CadCommandSession(wDoc), "WIPEOUT;0,0;100,0;100,100;0,100;;");
            var wView = new CadView(100, 100);
            wView.ZoomTo(new DisplayBox(0, 0, 100, 100));

            using (
                SKBitmap bmp = RenderToBitmap(100, 100, (canvas, renderer) =>
                    renderer.Render(
                        canvas,
                        wDoc,
                        wDoc.ModelSpace,
                        wView,
                        new CanvasOptions { Background = 0x123456, IdOf = _ => 11 }
                    )
                )
            )
            {
                Assert.Equal(new SKColor(0, 0, 0, 255), bmp.GetPixel(50, 50));
            }
        }

        [Fact]
        public void M9_Dispose_ReleasesThreadStaticChainBuffers()
        {
            var db = new DxfDatabase("AC1027");
            var poly = new DxfPolyline();

            for (int i = 0; i < 20000; i++)
            {
                poly.AddVertexAt(i, new GeoPoint2(i, i % 10), 0, 0, 0);
            }

            db.ModelSpace.AppendEntity(poly);
            CadDocument doc = CadDocument.From(db, "m9.dxf");
            var view = new CadView(200, 100);
            view.ZoomTo(new DisplayBox(0, 0, 20000, 10));

            using (var bmp = new SKBitmap(200, 100, SKColorType.Bgra8888, SKAlphaType.Premul))
            using (var canvas = new SKCanvas(bmp))
            using (var renderer = new SkiaCanvasRenderer())
            {
                renderer.Render(canvas, doc, doc.ModelSpace, view, new CanvasOptions());
            }

            FieldInfo pathField = typeof(SkiaCanvasRenderer).GetField(
                "_chainPath",
                BindingFlags.Static | BindingFlags.NonPublic
            );
            FieldInfo pointsField = typeof(SkiaCanvasRenderer).GetField(
                "_chainPoints",
                BindingFlags.Static | BindingFlags.NonPublic
            );
            Assert.Null(pathField.GetValue(null));
            Assert.Null(pointsField.GetValue(null));
        }

        [Fact]
        public void L1_DrawPaper_TwistedLayoutView_DrawsRotatedPaperRectangle()
        {
            var db = new DxfDatabase("AC1027");
            CadDocument doc = CadDocument.From(db, "l1.dxf");
            CadSpace layout = doc.Spaces.Single(s => s.Name == "Layout1");
            DisplayBox paper = layout.PaperBounds;
            double cx = (paper.MinX + paper.MaxX) / 2.0;
            double cy = (paper.MinY + paper.MaxY) / 2.0;
            var view = new CadView(300, 300);
            double zoom = 200.0 / Math.Max(paper.Width, paper.Height);
            view.Set(cx, cy, zoom, Math.PI);

            using (SKBitmap bmp = RenderToBitmap(300, 300, (canvas, renderer) => renderer.RenderScene(
                        canvas,
                        doc,
                        layout,
                        view,
                        new CanvasOptions
                        {
                            Background = 0x202020,
                            Paper = 0xFFFFFF,
                            ShowLineWeights = true,
                        }
                    )))
            {
                Assert.Equal(new SKColor(255, 255, 255, 255), bmp.GetPixel(150, 150));
            }

            view.Set(cx, cy, zoom * 0.7, Math.PI / 4.0);

            using (SKBitmap bmp = RenderToBitmap(300, 300, (canvas, renderer) => renderer.RenderScene(
                        canvas,
                        doc,
                        layout,
                        view,
                        new CanvasOptions
                        {
                            Background = 0x202020,
                            Paper = 0xFFFFFF,
                            ShowLineWeights = true,
                        }
                    )))
            {
                int px = (int)
                    Math.Round(view.DrawingToScreen.X(paper.MinX + paper.Width * 0.1, paper.MinY + paper.Height * 0.1));
                int py = (int)
                    Math.Round(view.DrawingToScreen.Y(paper.MinX + paper.Width * 0.1, paper.MinY + paper.Height * 0.1));
                Assert.Equal(new SKColor(255, 255, 255, 255), bmp.GetPixel(px, py));
            }
        }

        [Fact]
        public void L2_RotatedMultiPartMText_QuickTextUsesRotatedBox_AndEmptyShxStrokeSafe()
        {
            var db = new DxfDatabase("AC1027") { Qtextmode = true };
            var mtext = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                Direction = new GeoVector3(Math.Cos(Math.PI / 4.0), Math.Sin(Math.PI / 4.0), 0),
                TextHeight = 10.0,
                Width = 300.0,
                Contents = @"{\C1;AAAAAAAAAA} {\C2;BBBBBBBBBB}",
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument doc = CadDocument.From(db, "l2.dxf");
            DisplayText2 item = doc.GetDisplay(doc.ModelSpace).Items.OfType<DisplayText2>().Single();
            Assert.NotNull(item.Parts);

            var view = new CadView(400, 400);
            view.ZoomTo(item.Bounds.Inflate(20));

            using (
                SKBitmap bmp = RenderToBitmap(400, 400, (canvas, renderer) =>
                    renderer.RenderScene(canvas, doc, doc.ModelSpace, view, new CanvasOptions { Background = 0x000000 })
                )
            )
            {
                int cornerX = (int)Math.Round(view.DrawingToScreen.X(item.Bounds.MinX, item.Bounds.MaxY));
                int cornerY = (int)Math.Round(view.DrawingToScreen.Y(item.Bounds.MinX, item.Bounds.MaxY));
                int lit = 0;

                for (int dy = -2; dy <= 2; dy++)
                {
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        SKColor c = bmp.GetPixel(cornerX + dx, cornerY + dy);

                        if (c.Red > 50 || c.Green > 50 || c.Blue > 50)
                        {
                            lit++;
                        }
                    }
                }

                Assert.Equal(0, lit);
            }

            var shx = new DisplayText2(
                "X",
                0,
                0,
                10,
                0,
                1,
                0,
                0,
                new DisplayStyle(0xFFFFFF, 0.25, null),
                "1",
                "0",
                "txt.shx",
                0.0,
                false,
                new[] { Array.Empty<double>(), new[] { 0.0, 0.0, 10.0, 0.0 } },
                10.0,
                0.0
            );

            using (var bmp = new SKBitmap(100, 100, SKColorType.Bgra8888, SKAlphaType.Premul))
            using (var canvas = new SKCanvas(bmp))
            using (var renderer = new SkiaCanvasRenderer())
            {
                renderer.RenderItems(
                    canvas,
                    doc,
                    doc.ModelSpace,
                    view,
                    new CanvasOptions(),
                    new DisplayItem2[] { shx }
                );
            }
        }

        [Fact]
        public void L3_GlyphFallback_KeepsMatchedCharacterFaceWhenStyledFamilyLacksGlyph()
        {
            // Arial Italic and every italic face in the default fallback list lack NORTH EAST ARROW (U+2197);
            // MatchCharacter finds a linked face that has it, whereas re-matching by FamilyName + Italic returns
            // a face that lacks U+2197.
            SKTypeface arialItalic = SKFontManager.Default.MatchFamily("Arial", SKFontStyle.Italic);
            Assert.NotNull(arialItalic);

            List<KeyValuePair<string, SKTypeface>> runs = CadGlyphFallback.Runs(arialItalic, "\u2197");
            KeyValuePair<string, SKTypeface> run = Assert.Single(runs);

            using (var font = new SKFont(run.Value))
            {
                Assert.True(
                    font.ContainsGlyph(0x2197),
                    "Fallback face " + run.Value.FamilyName + " must contain glyph U+2197."
                );
            }
        }
    }
}
