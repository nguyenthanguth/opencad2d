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

            // 5. Closed rectangle, width 6 -> single hollow fill with 2 rings, vertex 0 mitered at outer (117, 67).
            var pRect = new DxfPolyline { Closed = true, Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5) };
            pRect.AddVertexAt(0, new GeoPoint2(120, 70), 0.0, 6.0, 6.0);
            pRect.AddVertexAt(1, new GeoPoint2(160, 70), 0.0, 6.0, 6.0);
            pRect.AddVertexAt(2, new GeoPoint2(160, 110), 0.0, 6.0, 6.0);
            pRect.AddVertexAt(3, new GeoPoint2(120, 110), 0.0, 6.0, 6.0);
            db.ModelSpace.AppendEntity(pRect);

            // 6. Near-duplicate vertex (1e-10 mm apart) at a 90-degree corner still joins cleanly.
            var pDup = new DxfPolyline { Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5) };
            pDup.AddVertexAt(0, new GeoPoint2(10, 140), 0.0, 6.0, 6.0);
            pDup.AddVertexAt(1, new GeoPoint2(50, 140), 0.0, 6.0, 6.0);
            pDup.AddVertexAt(2, new GeoPoint2(50 + 1E-10, 140), 0.0, 6.0, 6.0);
            pDup.AddVertexAt(3, new GeoPoint2(50, 180), 0.0, 6.0, 6.0);
            db.ModelSpace.AppendEntity(pDup);

            CadDocument doc = CadDocument.From(db, "wide-corners.dxf");
            DisplayList2 list = doc.GetDisplay(doc.ModelSpace);

            // Check 90-degree corner is emitted as ONE single ring (no seam), filling outer corner (52, 8) and reaching (53, 7).
            DisplayFill2 f90 = Assert.Single(list.Items.OfType<DisplayFill2>(), f => f.Handle == p90.Handle);
            Assert.True(f90.Contains(52.0, 8.0), "90-degree outer corner (52, 8) must be filled, not notched.");
            Assert.True(Math.Abs(f90.Bounds.MaxX - 53.0) <= tol.EqualPoint, "Miter maxX should be 53.");
            Assert.True(Math.Abs(f90.Bounds.MinY - 7.0) <= tol.EqualPoint, "Miter minY should be 7.");

            // Check sharp 20-degree corner stays unjoined (2 separate square-cut rings): seg 0 maxX == 120.
            var f20 = list.Items.OfType<DisplayFill2>().Where(f => f.Handle == p20.Handle).ToList();
            Assert.Equal(2, f20.Count);
            Assert.True(
                Math.Abs(f20[0].Bounds.MaxX - 120.0) <= tol.EqualPoint,
                "Sharp 20-degree corner must stay square-cut at x=120, got " + f20[0].Bounds.MaxX
            );

            // Check 29-degree corner IS mitered into ONE ring: outer miter extends past 241 (230 + 3/tan(14.5 deg) = 241.6).
            DisplayFill2 f29 = Assert.Single(list.Items.OfType<DisplayFill2>(), f => f.Handle == p29.Handle);
            Assert.True(f29.Bounds.MaxX > 241.0, "29-degree corner must miter to ~241.6, got " + f29.Bounds.MaxX);

            // Check line next to bulge=0.5 stays 2 fills (arc cap separate), with line end reaching (54, 83) and (46, 77).
            var fBulge = list.Items.OfType<DisplayFill2>().Where(f => f.Handle == pBulge.Handle).ToList();
            Assert.Equal(2, fBulge.Count);
            Assert.True(
                Math.Abs(fBulge[0].Bounds.MaxX - 54.0) <= tol.EqualPoint,
                "Line next to bulge=0.5 should extend to x=54 along arc radial cap, got " + fBulge[0].Bounds.MaxX
            );

            // Check closed rectangle is ONE fill with 2 rings (outer + inner), filling (118, 68) and hollow at center (140, 90).
            DisplayFill2 fRect = Assert.Single(list.Items.OfType<DisplayFill2>(), f => f.Handle == pRect.Handle);
            Assert.Equal(2, fRect.Rings.Count);
            Assert.True(fRect.Contains(118.0, 68.0), "Closed rectangle corner (118, 68) must be filled.");
            Assert.False(fRect.Contains(140.0, 90.0), "Closed rectangle interior (140, 90) must be hollow.");

            // Check near-duplicate vertex at 90-degree corner still joins into ONE ring reaching (53, 137).
            DisplayFill2 fDup = Assert.Single(list.Items.OfType<DisplayFill2>(), f => f.Handle == pDup.Handle);
            Assert.True(fDup.Contains(52.0, 138.0), "Corner with 1e-10 duplicate vertex must still join.");

            // Screen render shows full blue (255) across both the outer corner AND directly along the miter diagonal (zero seam).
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
            foreach (
                (double wx, double wy) in new[] { (53.0, -7.0), (57.0, -3.0), (45.0, 5.0), (50.0, 0.0), (55.0, -5.0) }
            )
            {
                int px = (int)Math.Round(wx / 60.0 * (img.Width - 1));
                int py = (int)Math.Round((50.0 - wy) / 60.0 * (img.Height - 1));
                int off = (py * img.Width + px) * 3;
                Assert.True(
                    img.Rgb[off] == 0 && img.Rgb[off + 1] == 0 && img.Rgb[off + 2] == 255,
                    "Expected solid blue (0,0,255) at ("
                        + wx
                        + ","
                        + wy
                        + ") with no miter seam, got RGB("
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

            // 6. Transparency inside blocks (entity own alpha in ByLayer INSERT, ByBlock in transparent INSERT,
            //    opaque ByLayer inside 50% INSERT) and xref layer transparency override (CadXrefLayers.Transparency).
            string xrefPath = Path.Combine(_folder, "xref_tr.dxf");
            var xDb = new DxfDatabase("AC1027");
            var xLayer = new DxfLayerTableRecord { Name = "XLayer", Color = DxfColor.FromRgb(0, 0, 255) };
            xDb.LayerTable.Add(xLayer);
            var xHatch = new DxfHatch { Layer = "XLayer" };
            xDb.ModelSpace.AppendEntity(xHatch);
            xHatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            AddRectLoop(xHatch, 0, 0, 30, 30);
            xDb.Save(xrefPath);

            var blkDb = new DxfDatabase("AC1027");
            var redBg = new DxfHatch { Color = DxfColor.FromRgb(255, 0, 0) };
            blkDb.ModelSpace.AppendEntity(redBg);
            redBg.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            AddRectLoop(redBg, 0, 0, 160, 40);

            // Case B: entity 50% inside a block, INSERT is ByLayer -> must blend (~128, 0, 127).
            var blkOwn = new DxfBlockTableRecord { Name = "BLK_OWN50" };
            blkDb.BlockTable.Add(blkOwn);
            var hOwn = new DxfHatch { Color = DxfColor.FromRgb(0, 0, 255), Transparency = new DxfTransparency(127) };
            blkOwn.AppendEntity(hOwn);
            hOwn.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            AddRectLoop(hOwn, 0, 0, 30, 30);
            blkDb.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(5, 5, 0), blkOwn));

            // Case C: entity ByBlock inside a block, INSERT is 50% -> must blend (~128, 0, 127).
            var blkByBlock = new DxfBlockTableRecord { Name = "BLK_BYBLK" };
            blkDb.BlockTable.Add(blkByBlock);
            var hByBlock = new DxfHatch { Color = DxfColor.FromRgb(0, 0, 255), Transparency = DxfTransparency.ByBlock };
            blkByBlock.AppendEntity(hByBlock);
            hByBlock.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            AddRectLoop(hByBlock, 0, 0, 30, 30);
            blkDb.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(45, 5, 0), blkByBlock) { Transparency = new DxfTransparency(127) }
            );

            // Case D: opaque ByLayer entity inside a 50% INSERT -> must stay solid blue (0, 0, 255).
            var blkByLayer = new DxfBlockTableRecord { Name = "BLK_BYLYR" };
            blkDb.BlockTable.Add(blkByLayer);
            var hByLayer = new DxfHatch { Color = DxfColor.FromRgb(0, 0, 255), Transparency = DxfTransparency.ByLayer };
            blkByLayer.AppendEntity(hByLayer);
            hByLayer.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            AddRectLoop(hByLayer, 0, 0, 30, 30);
            blkDb.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(85, 5, 0), blkByLayer) { Transparency = new DxfTransparency(127) }
            );

            // Case E: xref entity on XLayer (solid in xref), host overrides xref_tr|XLayer to 50% transparency.
            string hostPath = Path.Combine(_folder, "host_tr.dxf");
            blkDb.Save(hostPath);

            CadDocument hostDoc = CadDocument.Open(hostPath);
            var hostSession = new CadCommandSession(hostDoc);
            hostSession.Start("-XREF");
            hostSession.Feed("A");
            hostSession.Feed(xrefPath);
            hostSession.Feed("125,5");
            hostSession.Feed("");
            hostSession.Feed("");
            hostSession.Feed("");
            CadEditResult setXrefTr = CadLayerEditor.SetTransparency(hostDoc, "xref_tr|XLayer", 50);
            Assert.True(setXrefTr.Succeeded, setXrefTr.Message);

            var blkPlot = new CadPlotSettings
            {
                Area = CadPlotArea.Window,
                Window = new DisplayBox(0, 0, 160, 40),
                Centered = false,
                FitToPaper = true,
                PlotTransparency = true,
            };
            blkPlot.UseDevice(CadPlotSettings.PngDevice);
            blkPlot.Paper = CadPaper.Pixels(320, 80);
            blkPlot.StyleTable = CadPlotStyleTable.None;

            string blkPng = Path.Combine(_folder, "transp-blocks.png");
            CadRasterWriter.WritePlot(blkPng, hostDoc, hostDoc.ModelSpace, blkPlot, DisplayBox.Empty);

            SKColor pxB = PixelAt(blkPng, 20.0 / 160.0, 20.0 / 40.0);
            SKColor pxC = PixelAt(blkPng, 60.0 / 160.0, 20.0 / 40.0);
            SKColor pxD = PixelAt(blkPng, 100.0 / 160.0, 20.0 / 40.0);
            SKColor pxE = PixelAt(blkPng, 140.0 / 160.0, 20.0 / 40.0);

            Assert.True(
                Math.Abs(pxB.Red - 128) <= 4 && pxB.Green <= 4 && Math.Abs(pxB.Blue - 127) <= 4,
                "Case B (50% entity inside ByLayer INSERT) must blend (~128,0,127), got " + pxB
            );
            Assert.True(
                Math.Abs(pxC.Red - 128) <= 4 && pxC.Green <= 4 && Math.Abs(pxC.Blue - 127) <= 4,
                "Case C (ByBlock entity inside 50% INSERT) must blend (~128,0,127), got " + pxC
            );
            Assert.True(
                pxD.Red <= 4 && pxD.Green <= 4 && pxD.Blue >= 250,
                "Case D (opaque ByLayer entity inside 50% INSERT) must plot solid blue, got " + pxD
            );
            Assert.True(
                Math.Abs(pxE.Red - 128) <= 4 && pxE.Green <= 4 && Math.Abs(pxE.Blue - 127) <= 4,
                "Case E (xref layer transparency override 50%) must blend (~128,0,127), got " + pxE
            );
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

        [Fact]
        public void MirroredBlockGradient_MatchesAutoCad2021_AndHoverDrawsNormalGradient()
        {
            var db = new DxfDatabase("AC1027");
            DxfColor blue = DxfColor.FromRgb(0, 0, 255);
            DxfColor yellow = DxfColor.FromRgb(255, 255, 0);

            var gradBlk = new DxfBlockTableRecord { Name = "GRADBLK" };
            db.BlockTable.Add(gradBlk);
            var hLin = new DxfHatch();
            gradBlk.AppendEntity(hLin);
            hLin.SetGradient(DxfGradientPatternType.PreDefinedGradient, "LINEAR");
            hLin.SetGradientColors(new[] { new DxfGradientColor(blue, 0f), new DxfGradientColor(yellow, 1f) });
            hLin.GradientAngle = Math.PI / 4.0;
            AddRectLoop(hLin, 0, 0, 40, 20);

            var hemiBlk = new DxfBlockTableRecord { Name = "HEMIBLK" };
            db.BlockTable.Add(hemiBlk);
            var hHemi = new DxfHatch();
            hemiBlk.AppendEntity(hHemi);
            hHemi.SetGradient(DxfGradientPatternType.PreDefinedGradient, "HEMISPHERICAL");
            hHemi.SetGradientColors(new[] { new DxfGradientColor(blue, 0f), new DxfGradientColor(yellow, 1f) });
            hHemi.GradientAngle = 0.0;
            AddRectLoop(hHemi, 0, 0, 40, 20);

            // 1. Y-mirrored 45-degree LINEAR block at (0,20) -> box (0,0)-(40,20), runs TL(blue) -> BR(yellow).
            var insY = new DxfBlockReference(new GeoPoint3(0, 20, 0), gradBlk)
            {
                ScaleFactors = new GeoVector3(1.0, -1.0, 1.0),
            };
            db.ModelSpace.AppendEntity(insY);

            // 2. X-mirrored 45-degree LINEAR block at (90,0) -> box (50,0)-(90,20), runs BR(blue) -> TL(yellow).
            var insX = new DxfBlockReference(new GeoPoint3(90, 0, 0), gradBlk)
            {
                ScaleFactors = new GeoVector3(-1.0, 1.0, 1.0),
            };
            db.ModelSpace.AppendEntity(insX);

            // 3. Y-mirrored HEMISPHERICAL block at (0,50) -> box (0,30)-(40,50), bright at TOP, darker at BOTTOM.
            var insHemiY = new DxfBlockReference(new GeoPoint3(0, 50, 0), hemiBlk)
            {
                ScaleFactors = new GeoVector3(1.0, -1.0, 1.0),
            };
            db.ModelSpace.AppendEntity(insHemiY);

            CadDocument doc = CadDocument.From(db, "mirror-grad.dxf");
            CadRenderImage img = CadRender.Draw(
                doc,
                new CadRenderOptions
                {
                    Width = 270,
                    Height = 150,
                    Box = new DisplayBox(0, 0, 90, 50),
                }
            );

            SKColor At(double wx, double wy)
            {
                int px = Math.Max(0, Math.Min(img.Width - 1, (int)Math.Round(wx / 90.0 * (img.Width - 1))));
                int py = Math.Max(0, Math.Min(img.Height - 1, (int)Math.Round((50.0 - wy) / 50.0 * (img.Height - 1))));
                int off = (py * img.Width + px) * 3;
                return new SKColor(img.Rgb[off], img.Rgb[off + 1], img.Rgb[off + 2]);
            }

            // Y-mirrored 45 deg: TL is blue (t~0), BR is yellow (t~1).
            SKColor yTL = At(2, 18);
            SKColor yBR = At(38, 2);
            Assert.True(yTL.Blue > 200 && yTL.Red < 60, "Y-mirrored 45 deg TL should be blue, got " + yTL);
            Assert.True(yBR.Red > 200 && yBR.Blue < 60, "Y-mirrored 45 deg BR should be yellow, got " + yBR);

            // X-mirrored 45 deg: BR is blue (t~0), TL is yellow (t~1).
            SKColor xBR = At(88, 2);
            SKColor xTL = At(52, 18);
            Assert.True(xBR.Blue > 200 && xBR.Red < 60, "X-mirrored 45 deg BR should be blue, got " + xBR);
            Assert.True(xTL.Red > 200 && xTL.Blue < 60, "X-mirrored 45 deg TL should be yellow, got " + xTL);

            // Y-mirrored HEMISPHERICAL: top-center much warmer (more red/yellow) than bottom-center.
            SKColor hemiTC = At(20, 48);
            SKColor hemiBC = At(20, 32);
            Assert.True(
                hemiTC.Red > hemiBC.Red + 80,
                "Y-mirrored HEMISPHERICAL should peak at top, got TC=" + hemiTC + " BC=" + hemiBC
            );

            // Also verify the batched screen atlas path (<= 32 px per hatch) produces the same mirrored orientations.
            CadRenderImage smallImg = CadRender.Draw(
                doc,
                new CadRenderOptions
                {
                    Width = 63,
                    Height = 35,
                    Box = new DisplayBox(0, 0, 90, 50),
                }
            );
            SKColor SmallAt(double wx, double wy)
            {
                int px = Math.Max(0, Math.Min(smallImg.Width - 1, (int)Math.Round(wx / 90.0 * (smallImg.Width - 1))));
                int py = Math.Max(
                    0,
                    Math.Min(smallImg.Height - 1, (int)Math.Round((50.0 - wy) / 50.0 * (smallImg.Height - 1)))
                );
                int off = (py * smallImg.Width + px) * 3;
                return new SKColor(smallImg.Rgb[off], smallImg.Rgb[off + 1], smallImg.Rgb[off + 2]);
            }

            SKColor syTL = SmallAt(2, 18);
            SKColor syBR = SmallAt(38, 2);
            SKColor sxBR = SmallAt(88, 2);
            SKColor sxTL = SmallAt(52, 18);
            SKColor sHemiTC = SmallAt(20, 48);
            SKColor sHemiBC = SmallAt(20, 32);
            Assert.True(syTL.Blue > 180 && syTL.Red < 80, "Atlas Y-mirrored 45 deg TL should be blue, got " + syTL);
            Assert.True(syBR.Red > 180 && syBR.Blue < 80, "Atlas Y-mirrored 45 deg BR should be yellow, got " + syBR);
            Assert.True(sxBR.Blue > 180 && sxBR.Red < 80, "Atlas X-mirrored 45 deg BR should be blue, got " + sxBR);
            Assert.True(sxTL.Red > 180 && sxTL.Blue < 80, "Atlas X-mirrored 45 deg TL should be yellow, got " + sxTL);
            Assert.True(
                sHemiTC.Red > sHemiBC.Red + 80,
                "Atlas Y-mirrored HEMISPHERICAL should peak at top, got TC=" + sHemiTC + " BC=" + sHemiBC
            );

            // Hover draws the gradient as normal draw does (not flattened to one middle colour).
            using (var renderer = new SkiaCanvasRenderer())
            using (var surface = SKSurface.Create(new SKImageInfo(270, 150)))
            {
                var view = new CadView(270, 150);
                view.ZoomTo(new DisplayBox(0, 0, 90, 50), 0.0);
                var hoverOptions = new CanvasOptions { Hover = insY.Handle };
                renderer.Render(surface.Canvas, doc, doc.ModelSpace, view, hoverOptions);
                using (SKImage snap = surface.Snapshot())
                using (SKBitmap bmp = SKBitmap.FromImage(snap))
                {
                    SKColor hTL = bmp.GetPixel(6, bmp.Height - 1 - 54);
                    SKColor hBR = bmp.GetPixel(114, bmp.Height - 1 - 6);
                    Assert.True(hTL.Blue > 200 && hTL.Red < 60, "Hovered gradient TL must remain blue, got " + hTL);
                    Assert.True(hBR.Red > 200 && hBR.Blue < 60, "Hovered gradient BR must remain yellow, got " + hBR);
                }

                // Faded draw (e.g. viewport / MSPACE fade) blends the gradient toward the background even at small scale.
                var smallView = new CadView(90, 50);
                smallView.ZoomTo(new DisplayBox(0, 0, 90, 50), 0.0);
                using (var smallSurface = SKSurface.Create(new SKImageInfo(90, 50)))
                {
                    renderer.Render(
                        smallSurface.Canvas,
                        doc,
                        doc.ModelSpace,
                        smallView,
                        new CanvasOptions { Background = 0x000000, Fade = 0.5 }
                    );
                    using (SKImage snap = smallSurface.Snapshot())
                    using (SKBitmap bmp = SKBitmap.FromImage(snap))
                    {
                        SKColor fTL = bmp.GetPixel(2, bmp.Height - 1 - 18);
                        SKColor fBR = bmp.GetPixel(38, bmp.Height - 1 - 2);
                        Assert.True(
                            fTL.Blue >= 90 && fTL.Blue <= 150 && fTL.Red < 40,
                            "Faded gradient TL should be ~50% blue over black, got " + fTL
                        );
                        Assert.True(
                            fBR.Red >= 90 && fBR.Red <= 150 && fBR.Blue < 40,
                            "Faded gradient BR should be ~50% yellow over black, got " + fBR
                        );
                    }
                }
            }

            // PLOTTRANSPARENCYOVERRIDE is persisted via GlobalSettings (matching AutoCAD's profile registry).
            CadSystemVariable ptoVar = CadCommandRegistry.CreateDefault().FindVariable("PLOTTRANSPARENCYOVERRIDE");
            Assert.NotNull(ptoVar);
            Assert.Equal(CadVariableStorage.App, ptoVar.Storage);
            string tempDir = Path.Combine(Path.GetTempPath(), "opencad2d-pto-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tempDir);
                string settingsPath = Path.Combine(tempDir, "settings.json");
                var gs = new GlobalSettings { PlotTransparencyOverride = 2 };
                gs.Save(settingsPath);
                GlobalSettings loaded = GlobalSettings.Load(settingsPath);
                Assert.Equal(2, loaded.PlotTransparencyOverride);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }
    }
}
