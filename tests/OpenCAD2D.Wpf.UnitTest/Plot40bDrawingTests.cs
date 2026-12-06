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
    }
}
