using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Drawing and plotting fixes from audit40 (plot40b): pattern hatch background colour, wide polyline corner joins,
    /// plot transparency with PLOTTRANSPARENCYOVERRIDE, and real gradient hatches.
    /// </summary>
    public class Plot40bDrawingTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "plot40b-" + Guid.NewGuid().ToString("N")
        );

        public Plot40bDrawingTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static void AddRectLoop(DxfHatch hatch, double x0, double y0, double x1, double y1)
        {
            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(x0, y0), new GeoPoint2(x1, y0), new GeoPoint2(x1, y1), new GeoPoint2(x0, y1) },
                null
            );
        }

        private static SKColor PixelAt(string pngPath, double fx, double fy)
        {
            using (SKBitmap bmp = SKBitmap.Decode(pngPath))
            {
                int px = Math.Max(0, Math.Min(bmp.Width - 1, (int)Math.Round(fx * (bmp.Width - 1))));
                int py = Math.Max(0, Math.Min(bmp.Height - 1, (int)Math.Round(fy * (bmp.Height - 1))));
                return bmp.GetPixel(px, py);
            }
        }

        [Fact]
        public void PatternHatchWithBackgroundColor_DrawsFillUnderLines_OnScreenAndInPlots()
        {
            var db = new DxfDatabase("AC1027");
            var cyanLayer = new DxfLayerTableRecord
            {
                Name = "CyanBg",
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 4),
            };
            db.LayerTable.Add(cyanLayer);

            var def = new DxfPatternDefinition(45.0, 0.0, 0.0, 0.0, 12.0, new double[0]);

            var h1 = new DxfHatch();
            db.ModelSpace.AppendEntity(h1);
            h1.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3);
            h1.SetHatchPattern(DxfHatchPatternType.PreDefined, "ANSI31");
            h1.SetPatternDefinitions(new[] { def });
            h1.BackgroundColor = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 2);
            AddRectLoop(h1, 0, 0, 50, 50);

            var h2 = new DxfHatch();
            db.ModelSpace.AppendEntity(h2);
            h2.Layer = "CyanBg";
            h2.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3);
            h2.SetHatchPattern(DxfHatchPatternType.PreDefined, "ANSI31");
            h2.SetPatternDefinitions(new[] { def });
            h2.BackgroundColor = DxfColor.ByLayer;
            AddRectLoop(h2, 60, 0, 110, 50);

            CadDocument doc = CadDocument.From(db, "hatch-bg.dxf");
            DisplayList2 list = doc.GetDisplay(doc.ModelSpace);

            var h1Items = list.Items.Where(it => it.Handle == h1.Handle).ToList();
            Assert.Equal(2, h1Items.Count);
            DisplayFill2 bg1 = Assert.IsType<DisplayFill2>(h1Items[0]);
            Assert.IsType<DisplaySegments2>(h1Items[1]);
            Assert.Equal(0xFFFF00, bg1.Style.Rgb);
            Assert.Equal(2, bg1.Style.ColorIndex);

            var h2Items = list.Items.Where(it => it.Handle == h2.Handle).ToList();
            Assert.Equal(2, h2Items.Count);
            DisplayFill2 bg2 = Assert.IsType<DisplayFill2>(h2Items[0]);
            Assert.IsType<DisplaySegments2>(h2Items[1]);
            Assert.Equal(0x00FFFF, bg2.Style.Rgb);
            Assert.Equal(4, bg2.Style.ColorIndex);

            // Screen render: pixels inside h1 have yellow background fill (and green lines).
            CadRenderImage screen = CadRender.Draw(doc, new CadRenderOptions { Width = 320, Height = 160 });
            int yellowPixels = 0;
            int cyanPixels = 0;

            for (int i = 0; i < screen.Rgb.Length; i += 3)
            {
                if (screen.Rgb[i] > 240 && screen.Rgb[i + 1] > 240 && screen.Rgb[i + 2] < 20)
                {
                    yellowPixels++;
                }
                else if (screen.Rgb[i] < 20 && screen.Rgb[i + 1] > 240 && screen.Rgb[i + 2] > 240)
                {
                    cyanPixels++;
                }
            }

            Assert.True(yellowPixels > 500, "Expected yellow background fill pixels on screen, got " + yellowPixels);
            Assert.True(cyanPixels > 500, "Expected cyan ByLayer background fill pixels on screen, got " + cyanPixels);

            // Raster plot without CTB: yellow fill present.
            var colorSettings = new CadPlotSettings
            {
                Area = CadPlotArea.Extents,
                Centered = true,
                FitToPaper = true,
            };
            colorSettings.UseDevice(CadPlotSettings.PngDevice);
            colorSettings.Paper = CadPaper.Pixels(320, 160);
            colorSettings.StyleTable = CadPlotStyleTable.None;
            string colorPng = Path.Combine(_folder, "bg-color.png");
            CadRasterWriter.WritePlot(colorPng, doc, doc.ModelSpace, colorSettings, DisplayBox.Empty);
            using (SKBitmap bmp = SKBitmap.Decode(colorPng))
            {
                int foundYellow = 0;

                for (int y = 0; y < bmp.Height; y++)
                {
                    for (int x = 0; x < bmp.Width; x++)
                    {
                        SKColor c = bmp.GetPixel(x, y);

                        if (c.Red > 240 && c.Green > 240 && c.Blue < 20)
                        {
                            foundYellow++;
                        }
                    }
                }

                Assert.True(foundYellow > 500, "Expected yellow background fill in color plot, got " + foundYellow);
            }

            // Raster plot with monochrome.ctb: ACI 2 yellow maps to black (0,0,0), as in AutoCAD 2021.
            colorSettings.StyleTable = CadPlotStyleTable.Monochrome;
            string monoPng = Path.Combine(_folder, "bg-mono.png");
            CadRasterWriter.WritePlot(monoPng, doc, doc.ModelSpace, colorSettings, DisplayBox.Empty);
            using (SKBitmap bmp = SKBitmap.Decode(monoPng))
            {
                int foundBlack = 0;

                for (int y = 0; y < bmp.Height; y++)
                {
                    for (int x = 0; x < bmp.Width; x++)
                    {
                        SKColor c = bmp.GetPixel(x, y);

                        if (c.Red < 10 && c.Green < 10 && c.Blue < 10)
                        {
                            foundBlack++;
                        }
                    }
                }

                // Both 50x50 hatches are filled black under monochrome.ctb (far more than line pixels alone).
                Assert.True(
                    foundBlack > 4000,
                    "Expected black background fills under monochrome.ctb, got " + foundBlack
                );
            }

            // PDF plot without CTB: yellow fill written to stream.
            var pdfSettings = new CadPlotSettings
            {
                Area = CadPlotArea.Extents,
                Centered = true,
                FitToPaper = true,
                StyleTable = CadPlotStyleTable.None,
            };
            string pdfPath = Path.Combine(_folder, "bg-color.pdf");
            CadPdfWriter.Write(pdfPath, doc, doc.ModelSpace, pdfSettings, DisplayBox.Empty);
            byte[] pdfBytes = File.ReadAllBytes(pdfPath);
            Pdf.AssertCrossReferencesPointAtTheirObjects(pdfBytes);
            string streams = string.Join("\n", Pdf.Streams(pdfBytes));
            Assert.Contains("1 1 0 rg", streams);
        }

        [Fact]
        public void WidePolylineCorners_JoinAsAutoCad2021_On90DegSharp20DegAndBulgeNextToLine()
        {
            var db = new DxfDatabase("AC1027");
            var tol = new Tolerance(1E-2, 1E-6);

            // 1. 90-degree corner, width 6 -> mitered to outer (53, 7) and inner (47, 13).
            var p90 = new DxfPolyline { Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5) };
            p90.AddVertexAt(0, new GeoPoint2(10, 10), 0.0, 6.0, 6.0);
            p90.AddVertexAt(1, new GeoPoint2(50, 10), 0.0, 6.0, 6.0);
            p90.AddVertexAt(2, new GeoPoint2(50, 50), 0.0, 6.0, 6.0);
            db.ModelSpace.AppendEntity(p90);

            // 2. Sharp 20-degree interior angle, width 6 -> unjoined (square-cut) as AutoCAD 2021 cuts below ~28.96 deg.
            double rad20 = 20.0 * Math.PI / 180.0;
            var p20 = new DxfPolyline { Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5) };
            p20.AddVertexAt(0, new GeoPoint2(75, 10), 0.0, 6.0, 6.0);
            p20.AddVertexAt(1, new GeoPoint2(120, 10), 0.0, 6.0, 6.0);
            p20.AddVertexAt(2, new GeoPoint2(120 - 45 * Math.Cos(rad20), 10 + 45 * Math.Sin(rad20)), 0.0, 6.0, 6.0);
            db.ModelSpace.AppendEntity(p20);

            // 3. 29-degree interior angle, width 6 -> mitered as AutoCAD 2021 joins at/above 2*asin(0.25) = 28.955 deg.
            double rad29 = 29.0 * Math.PI / 180.0;
            var p29 = new DxfPolyline { Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5) };
            p29.AddVertexAt(0, new GeoPoint2(190, 15), 0.0, 6.0, 6.0);
            p29.AddVertexAt(1, new GeoPoint2(230, 15), 0.0, 6.0, 6.0);
            p29.AddVertexAt(2, new GeoPoint2(230 - 35 * Math.Cos(rad29), 15 + 35 * Math.Sin(rad29)), 0.0, 6.0, 6.0);
            db.ModelSpace.AppendEntity(p29);

            // 4. Line next to non-tangent bulge=0.5, width 6 -> line end cut along arc's radial line at (54,83) and (46,77).
            var pBulge = new DxfPolyline { Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5) };
            pBulge.AddVertexAt(0, new GeoPoint2(10, 80), 0.0, 6.0, 6.0);
            pBulge.AddVertexAt(1, new GeoPoint2(50, 80), 0.5, 6.0, 6.0);
            pBulge.AddVertexAt(2, new GeoPoint2(90, 80), 0.0, 6.0, 6.0);
            db.ModelSpace.AppendEntity(pBulge);

            // 5. Closed rectangle, width 6 -> vertex 0 mitered at outer (117, 67).
            var pRect = new DxfPolyline { Closed = true, Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5) };
            pRect.AddVertexAt(0, new GeoPoint2(120, 70), 0.0, 6.0, 6.0);
            pRect.AddVertexAt(1, new GeoPoint2(160, 70), 0.0, 6.0, 6.0);
            pRect.AddVertexAt(2, new GeoPoint2(160, 110), 0.0, 6.0, 6.0);
            pRect.AddVertexAt(3, new GeoPoint2(120, 110), 0.0, 6.0, 6.0);
            db.ModelSpace.AppendEntity(pRect);

            CadDocument doc = CadDocument.From(db, "wide-corners.dxf");
            DisplayList2 list = doc.GetDisplay(doc.ModelSpace);

            // Check 90-degree outer corner (52, 8) is filled (no notch) and reaches (53, 7).
            var f90 = list.Items.OfType<DisplayFill2>().Where(f => f.Handle == p90.Handle).ToList();
            Assert.Equal(2, f90.Count);
            Assert.True(
                f90.Any(f => f.Contains(52.0, 8.0)),
                "90-degree outer corner (52, 8) must be filled, not notched."
            );
            Assert.True(Math.Abs(f90[0].Bounds.MaxX - 53.0) <= tol.EqualPoint, "Seg 0 miter maxX should be 53.");
            Assert.True(Math.Abs(f90[1].Bounds.MinY - 7.0) <= tol.EqualPoint, "Seg 1 miter minY should be 7.");

            // Check sharp 20-degree corner stays unjoined (square-cut): seg 0 maxX == 120.
            var f20 = list.Items.OfType<DisplayFill2>().Where(f => f.Handle == p20.Handle).ToList();
            Assert.Equal(2, f20.Count);
            Assert.True(
                Math.Abs(f20[0].Bounds.MaxX - 120.0) <= tol.EqualPoint,
                "Sharp 20-degree corner must stay square-cut at x=120, got " + f20[0].Bounds.MaxX
            );

            // Check 29-degree corner IS mitered: seg 0 outer miter extends past 241 (230 + 3/tan(14.5 deg) = 241.6).
            var f29 = list.Items.OfType<DisplayFill2>().Where(f => f.Handle == p29.Handle).ToList();
            Assert.Equal(2, f29.Count);
            Assert.True(f29[0].Bounds.MaxX > 241.0, "29-degree corner must miter to ~241.6, got " + f29[0].Bounds.MaxX);

            // Check line next to bulge=0.5: line end reaches (54, 83) and (46, 77).
            var fBulge = list.Items.OfType<DisplayFill2>().Where(f => f.Handle == pBulge.Handle).ToList();
            Assert.Equal(2, fBulge.Count);
            Assert.True(
                Math.Abs(fBulge[0].Bounds.MaxX - 54.0) <= tol.EqualPoint,
                "Line next to bulge=0.5 should extend to x=54 along arc radial cap, got " + fBulge[0].Bounds.MaxX
            );

            // Check closed rectangle vertex 0 outer corner (118, 68) is filled.
            var fRect = list.Items.OfType<DisplayFill2>().Where(f => f.Handle == pRect.Handle).ToList();
            Assert.Equal(4, fRect.Count);
            Assert.True(fRect.Any(f => f.Contains(118.0, 68.0)), "Closed rectangle corner (118, 68) must be filled.");

            // Screen render also shows the filled 90-degree outer corner (no notch).
            var dbSingle = new DxfDatabase("AC1027");
            var single = new DxfPolyline { Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5) };
            single.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 20.0, 20.0);
            single.AddVertexAt(1, new GeoPoint2(50, 0), 0.0, 20.0, 20.0);
            single.AddVertexAt(2, new GeoPoint2(50, 50), 0.0, 20.0, 20.0);
            dbSingle.ModelSpace.AppendEntity(single);
            CadDocument docSingle = CadDocument.From(dbSingle, "corner90.dxf");
            CadRenderImage img = CadRender.Draw(
                docSingle,
                new CadRenderOptions
                {
                    Width = 200,
                    Height = 200,
                    Box = new DisplayBox(0, -10, 60, 50),
                }
            );
            // Drawing bounds are X:[0..60], Y:[-10..50]; (53, -7) and (57, -3) lie in the mitered outer corner
            // (both were empty background in the old square-cut 10x10 notch).
            foreach ((double wx, double wy) in new[] { (53.0, -7.0), (57.0, -3.0) })
            {
                int px = (int)Math.Round(wx / 60.0 * (img.Width - 1));
                int py = (int)Math.Round((50.0 - wy) / 60.0 * (img.Height - 1));
                int off = (py * img.Width + px) * 3;
                Assert.True(
                    img.Rgb[off + 2] > 240 && img.Rgb[off] < 20,
                    "Expected solid blue pixel at 90-deg outer corner ("
                        + wx
                        + ","
                        + wy
                        + ") on screen, got RGB("
                        + img.Rgb[off]
                        + ","
                        + img.Rgb[off + 1]
                        + ","
                        + img.Rgb[off + 2]
                        + ")"
                );
            }
        }

        [Fact]
        public void PlotTransparency_BlendsEntityAndLayerTransparency_WhenEnabledAndStaysSolidWhenOff()
        {
            var db = new DxfDatabase("AC1027");
            var transpLayer = new DxfLayerTableRecord
            {
                Name = "Transp50",
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3),
                Transparency = new DxfTransparency(127),
            };
            db.LayerTable.Add(transpLayer);

            var red = new DxfHatch { Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1) };
            db.ModelSpace.AppendEntity(red);
            red.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            AddRectLoop(red, 0, 0, 120, 60);

            var blue = new DxfHatch
            {
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5),
                Transparency = new DxfTransparency(127),
            };
            db.ModelSpace.AppendEntity(blue);
            blue.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            AddRectLoop(blue, 15, 15, 55, 90);

            var green = new DxfHatch { Layer = "Transp50" };
            db.ModelSpace.AppendEntity(green);
            green.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            AddRectLoop(green, 70, 15, 110, 90);

            CadDocument doc = CadDocument.From(db, "transp.dxf");

            // 1. PlotTransparency = false -> solid blue over red (0, 0, 255) and solid green over red (0, 255, 0).
            var settings = new CadPlotSettings
            {
                Area = CadPlotArea.Window,
                Window = new DisplayBox(0, 0, 120, 90),
                Centered = false,
                FitToPaper = true,
                PlotTransparency = false,
            };
            settings.UseDevice(CadPlotSettings.PngDevice);
            settings.Paper = CadPaper.Pixels(240, 180);
            settings.StyleTable = CadPlotStyleTable.None;

            string solidPng = Path.Combine(_folder, "transp-solid.png");
            CadRasterWriter.WritePlot(solidPng, doc, doc.ModelSpace, settings, DisplayBox.Empty);
            // Window (0,0)-(120,90) mapped to 240x180 (2 px/mm):
            // blue+red center (35, 35) -> fx=35/120, fy=(90-35)/90
            // green+red center (90, 35) -> fx=90/120, fy=(90-35)/90
            SKColor solidBlueRed = PixelAt(solidPng, 35.0 / 120.0, 55.0 / 90.0);
            SKColor solidGreenRed = PixelAt(solidPng, 90.0 / 120.0, 55.0 / 90.0);
            Assert.True(
                solidBlueRed.Red < 10 && solidBlueRed.Blue > 245,
                "Expected solid blue when off, got " + solidBlueRed
            );
            Assert.True(
                solidGreenRed.Red < 10 && solidGreenRed.Green > 245,
                "Expected solid green when off, got " + solidGreenRed
            );

            // 2. PlotTransparency = true -> blended purple (~128,0,127), light blue (~128,128,255), olive (~128,127,0).
            settings.PlotTransparency = true;
            string blendPng = Path.Combine(_folder, "transp-blend.png");
            CadRasterWriter.WritePlot(blendPng, doc, doc.ModelSpace, settings, DisplayBox.Empty);
            SKColor blendBlueRed = PixelAt(blendPng, 35.0 / 120.0, 55.0 / 90.0);
            SKColor blendBlueWhite = PixelAt(blendPng, 35.0 / 120.0, 15.0 / 90.0);
            SKColor blendGreenRed = PixelAt(blendPng, 90.0 / 120.0, 55.0 / 90.0);
            Assert.True(
                Math.Abs(blendBlueRed.Red - 128) <= 4
                    && blendBlueRed.Green <= 4
                    && Math.Abs(blendBlueRed.Blue - 127) <= 4,
                "Expected 50% blue over red (~128,0,127), got " + blendBlueRed
            );
            Assert.True(
                Math.Abs(blendBlueWhite.Red - 128) <= 4
                    && Math.Abs(blendBlueWhite.Green - 128) <= 4
                    && blendBlueWhite.Blue >= 250,
                "Expected 50% blue over white (~128,128,255), got " + blendBlueWhite
            );
            Assert.True(
                Math.Abs(blendGreenRed.Red - 128) <= 4
                    && Math.Abs(blendGreenRed.Green - 127) <= 4
                    && blendGreenRed.Blue <= 4,
                "Expected 50% layer green over red (~128,127,0), got " + blendGreenRed
            );

            // 3. PDF output carries alpha ExtGState (/ca ~0.5) when PlotTransparency is on, and not when off.
            var pdfSettings = new CadPlotSettings
            {
                Area = CadPlotArea.Window,
                Window = new DisplayBox(0, 0, 120, 90),
                Centered = true,
                FitToPaper = true,
                StyleTable = CadPlotStyleTable.None,
                PlotTransparency = true,
            };
            string blendPdf = Path.Combine(_folder, "transp-blend.pdf");
            CadPdfWriter.Write(blendPdf, doc, doc.ModelSpace, pdfSettings, DisplayBox.Empty);
            byte[] pdfBytes = File.ReadAllBytes(blendPdf);
            Pdf.AssertCrossReferencesPointAtTheirObjects(pdfBytes);
            string rawPdf = System.Text.Encoding.GetEncoding(28591).GetString(pdfBytes);
            Assert.Matches(@"/ca\s+0?\.49", rawPdf);

            // 4. PLOTTRANSPARENCYOVERRIDE = 0 forces solid even when PlotTransparency = true;
            //    PLOTTRANSPARENCYOVERRIDE = 2 forces blended even when PlotTransparency = false.
            settings.PlotTransparency = true;
            settings.PlotTransparencyOverride = 0;
            Assert.False(settings.EffectivePlotTransparency);
            string pto0Png = Path.Combine(_folder, "transp-pto0.png");
            CadRasterWriter.WritePlot(pto0Png, doc, doc.ModelSpace, settings, DisplayBox.Empty);
            SKColor pto0BlueRed = PixelAt(pto0Png, 35.0 / 120.0, 55.0 / 90.0);
            Assert.True(
                pto0BlueRed.Red < 10 && pto0BlueRed.Blue > 245,
                "Expected solid under PTO=0, got " + pto0BlueRed
            );

            settings.PlotTransparency = false;
            settings.PlotTransparencyOverride = 2;
            Assert.True(settings.EffectivePlotTransparency);
            string pto2Png = Path.Combine(_folder, "transp-pto2.png");
            CadRasterWriter.WritePlot(pto2Png, doc, doc.ModelSpace, settings, DisplayBox.Empty);
            SKColor pto2BlueRed = PixelAt(pto2Png, 35.0 / 120.0, 55.0 / 90.0);
            Assert.True(
                Math.Abs(pto2BlueRed.Red - 128) <= 4 && Math.Abs(pto2BlueRed.Blue - 127) <= 4,
                "Expected blended under PTO=2 even with PlotTransparency=false, got " + pto2BlueRed
            );

            // 5. PLOTTRANSPARENCYOVERRIDE system variable (0/1/2, default 1 matching AutoCAD 2021).
            var session = new CadCommandSession(doc);
            session.Start("PLOTTRANSPARENCYOVERRIDE");
            Assert.Equal("Enter new value for PLOTTRANSPARENCYOVERRIDE <1>:", session.PromptText);
            session.Feed("2");
            session.Start("PLOTTRANSPARENCYOVERRIDE");
            Assert.Equal("Enter new value for PLOTTRANSPARENCYOVERRIDE <2>:", session.PromptText);
            session.Feed("0");
            session.Start("PLOTTRANSPARENCYOVERRIDE");
            Assert.Equal("Enter new value for PLOTTRANSPARENCYOVERRIDE <0>:", session.PromptText);
            session.Escape();
        }

        [Fact]
        public void GradientHatch_DrawsRealGradientWithAngleShiftAndModes_OnScreenRasterAndPdfUnderMonochromeCtb()
        {
            var db = new DxfDatabase("AC1027");
            DxfColor blue = DxfColor.FromRgb(0, 0, 255);
            DxfColor yellow = DxfColor.FromRgb(255, 255, 0);
            DxfColor red = DxfColor.FromRgb(255, 0, 0);

            DxfHatch AddGrad(
                string name,
                double x0,
                double y0,
                double angle,
                float shift,
                bool oneColor,
                float shadeTint,
                DxfColor c0,
                DxfColor c1
            )
            {
                var h = new DxfHatch();
                db.ModelSpace.AppendEntity(h);
                h.SetGradient(DxfGradientPatternType.PreDefinedGradient, name);
                h.GradientOneColorMode = oneColor;

                if (oneColor)
                {
                    h.SetGradientColors(new[] { new DxfGradientColor(c0, 0f) });
                    h.ShadeTintValue = shadeTint;
                }
                else
                {
                    h.SetGradientColors(new[] { new DxfGradientColor(c0, 0f), new DxfGradientColor(c1, 1f) });
                }

                h.GradientAngle = angle;
                h.GradientShift = shift;
                AddRectLoop(h, x0, y0, x0 + 50, y0 + 30);
                return h;
            }

            AddGrad("LINEAR", 0, 0, 0.0, 0f, false, 0f, blue, yellow);
            AddGrad("LINEAR", 60, 0, Math.PI / 4.0, 0f, false, 0f, blue, yellow);
            AddGrad("LINEAR", 120, 0, 0.0, 1f, false, 0f, blue, yellow);
            AddGrad("SPHERICAL", 0, 40, 0.0, 0f, false, 0f, blue, yellow);
            AddGrad("CYLINDER", 60, 40, 0.0, 0f, false, 0f, blue, yellow);
            AddGrad("LINEAR", 120, 40, 0.0, 0f, true, 1f, red, null);

            CadDocument doc = CadDocument.From(db, "gradients.dxf");

            // 1. Screen render (window (0,0)-(170,70) mapped to 340x140 = 2 px/mm).
            CadRenderImage screen = CadRender.Draw(
                doc,
                new CadRenderOptions
                {
                    Width = 340,
                    Height = 140,
                    Box = new DisplayBox(0, 0, 170, 70),
                }
            );

            SKColor ScreenAt(double wx, double wy)
            {
                int px = Math.Max(0, Math.Min(screen.Width - 1, (int)Math.Round(wx / 170.0 * (screen.Width - 1))));
                int py = Math.Max(
                    0,
                    Math.Min(screen.Height - 1, (int)Math.Round((70.0 - wy) / 70.0 * (screen.Height - 1)))
                );
                int off = (py * screen.Width + px) * 3;
                return new SKColor(screen.Rgb[off], screen.Rgb[off + 1], screen.Rgb[off + 2]);
            }

            // LINEAR 0 deg: left blue, right yellow (not flat middle color).
            SKColor linL = ScreenAt(3, 15);
            SKColor linR = ScreenAt(47, 15);
            Assert.True(linL.Blue > 200 && linL.Red < 50, "LINEAR 0 left should be blue, got " + linL);
            Assert.True(
                linR.Red > 200 && linR.Green > 200 && linR.Blue < 50,
                "LINEAR 0 right should be yellow, got " + linR
            );

            // LINEAR 45 deg: bottom-left blue, top-right yellow, bottom-right warmer than top-left.
            SKColor angBL = ScreenAt(63, 3);
            SKColor angTR = ScreenAt(107, 27);
            SKColor angBR = ScreenAt(107, 3);
            SKColor angTL = ScreenAt(63, 27);
            Assert.True(
                angBL.Blue > 180 && angTR.Red > 180,
                "LINEAR 45 should run BL->TR, got BL=" + angBL + " TR=" + angTR
            );
            Assert.True(
                angBR.Red > angTL.Red + 30,
                "LINEAR 45 BR should be warmer than TL, got BR=" + angBR + " TL=" + angTL
            );

            // LINEAR shift=1: midpoint shifts from 0.5 to ~0.3, so center x=145 has t ~ 0.64 (R > 150).
            SKColor shiftMid = ScreenAt(145, 15);
            Assert.True(shiftMid.Red > 150, "LINEAR shift=1 center should be past 0.5 (R>150), got " + shiftMid);

            // SPHERICAL: center yellow, corner blue.
            SKColor sphC = ScreenAt(25, 55);
            SKColor sphCorner = ScreenAt(2, 42);
            Assert.True(sphC.Red > 220 && sphC.Blue < 40, "SPHERICAL center should be yellow, got " + sphC);
            Assert.True(
                sphCorner.Blue > 220 && sphCorner.Red < 40,
                "SPHERICAL corner should be blue, got " + sphCorner
            );

            // CYLINDER: center yellow, left and right blue.
            SKColor cylC = ScreenAt(85, 55);
            SKColor cylL = ScreenAt(62, 55);
            SKColor cylR = ScreenAt(108, 55);
            Assert.True(cylC.Red > 220 && cylC.Blue < 40, "CYLINDER center should be yellow, got " + cylC);
            Assert.True(
                cylL.Blue > 180 && cylR.Blue > 180,
                "CYLINDER edges should be blue, got L=" + cylL + " R=" + cylR
            );

            // One-color mode: red (255,0,0) tinted to white (ShadeTintValue=1.0).
            SKColor oneL = ScreenAt(123, 55);
            SKColor oneR = ScreenAt(167, 55);
            Assert.True(
                oneL.Red > 220 && oneL.Green < 50 && oneL.Blue < 50,
                "One-color left should be red, got " + oneL
            );
            Assert.True(
                oneR.Red > 220 && oneR.Green > 200 && oneR.Blue > 200,
                "One-color right (tint=1) should be near white, got " + oneR
            );

            // 2. Raster plot under monochrome.ctb: keeps gradient TrueColors (not turned black), as AutoCAD 2021 does.
            var rasterSettings = new CadPlotSettings
            {
                Area = CadPlotArea.Window,
                Window = new DisplayBox(0, 0, 170, 70),
                Centered = false,
                FitToPaper = true,
            };
            rasterSettings.UseDevice(CadPlotSettings.PngDevice);
            rasterSettings.Paper = CadPaper.Pixels(340, 140);
            rasterSettings.StyleTable = CadPlotStyleTable.Monochrome;
            string monoPng = Path.Combine(_folder, "grad-mono.png");
            CadRasterWriter.WritePlot(monoPng, doc, doc.ModelSpace, rasterSettings, DisplayBox.Empty);
            SKColor monoLinL = PixelAt(monoPng, 3.0 / 170.0, (70.0 - 15.0) / 70.0);
            SKColor monoLinR = PixelAt(monoPng, 47.0 / 170.0, (70.0 - 15.0) / 70.0);
            Assert.True(
                monoLinL.Blue > 200 && monoLinL.Red < 50,
                "Gradient under monochrome.ctb must keep blue, got " + monoLinL
            );
            Assert.True(
                monoLinR.Red > 200 && monoLinR.Green > 200 && monoLinR.Blue < 50,
                "Gradient under monochrome.ctb must keep yellow, got " + monoLinR
            );

            // 3. PDF plot under monochrome.ctb: writes native PDF shading (/ShadingType) with valid xref.
            var pdfSettings = new CadPlotSettings
            {
                Area = CadPlotArea.Window,
                Window = new DisplayBox(0, 0, 170, 70),
                Centered = true,
                FitToPaper = true,
                StyleTable = CadPlotStyleTable.Monochrome,
            };
            string monoPdf = Path.Combine(_folder, "grad-mono.pdf");
            CadPdfWriter.Write(monoPdf, doc, doc.ModelSpace, pdfSettings, DisplayBox.Empty);
            byte[] pdfBytes = File.ReadAllBytes(monoPdf);
            Pdf.AssertCrossReferencesPointAtTheirObjects(pdfBytes);
            string rawPdf = System.Text.Encoding.GetEncoding(28591).GetString(pdfBytes);
            Assert.Contains("/ShadingType", rawPdf);

            // 4. All remaining AutoCAD gradient kinds produce DisplayGradient2 with distinct shaded pixels.
            foreach (
                string kind in new[]
                {
                    "INVCYLINDER",
                    "INVSPHERICAL",
                    "HEMISPHERICAL",
                    "INVHEMISPHERICAL",
                    "CURVED",
                    "INVCURVED",
                }
            )
            {
                var dbKind = new DxfDatabase("AC1027");
                var hk = new DxfHatch();
                dbKind.ModelSpace.AppendEntity(hk);
                hk.SetGradient(DxfGradientPatternType.PreDefinedGradient, kind);
                hk.SetGradientColors(new[] { new DxfGradientColor(blue, 0f), new DxfGradientColor(yellow, 1f) });
                AddRectLoop(hk, 0, 0, 50, 30);
                CadDocument docKind = CadDocument.From(dbKind, kind + ".dxf");
                DisplayGradient2 item = Assert.IsType<DisplayGradient2>(
                    Assert.Single(docKind.GetDisplay(docKind.ModelSpace).Items)
                );
                Assert.Equal(DisplayGradient2.KindOf(kind), item.Kind);
                CadRenderImage imgKind = CadRender.Draw(
                    docKind,
                    new CadRenderOptions
                    {
                        Width = 100,
                        Height = 60,
                        Box = new DisplayBox(0, 0, 50, 30),
                    }
                );
                byte minR = 255,
                    maxR = 0;

                for (int i = 0; i < imgKind.Rgb.Length; i += 3)
                {
                    if (imgKind.Rgb[i] < minR)
                    {
                        minR = imgKind.Rgb[i];
                    }

                    if (imgKind.Rgb[i] > maxR)
                    {
                        maxR = imgKind.Rgb[i];
                    }
                }

                Assert.True(
                    maxR - minR > 120,
                    "Gradient " + kind + " should shade across the hatch, got red range " + minR + ".." + maxR
                );
            }
        }
    }
}
