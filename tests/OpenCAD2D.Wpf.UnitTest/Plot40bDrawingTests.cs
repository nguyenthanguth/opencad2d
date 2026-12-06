using System;
using System.IO;
using System.Linq;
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
    }
}
