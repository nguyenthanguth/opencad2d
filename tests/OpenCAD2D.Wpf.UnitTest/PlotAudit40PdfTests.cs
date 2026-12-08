using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for audit40 rows 8, 9 and 10: rectangular unclipped viewport borders plotting at 0.0 mm hairline
    /// while clipped boundaries keep their lineweight and screen display stays unchanged; PDF /Rotate (0/90/180/270)
    /// matching AutoCAD 2021 for upside-down and rotated sheets; and Object line end/join styles plotting round/round
    /// while explicit CTB butt/square/miter/bevel overrides still win.
    /// </summary>
    public sealed class PlotAudit40PdfTests
    {
        private static byte[] Written(CadDocument document, CadSpace space, CadPlotSettings settings)
        {
            using (var memory = new MemoryStream())
            {
                CadPdfWriter.Write(memory, document, space, settings, DisplayBox.Empty);
                return memory.ToArray();
            }
        }

        private static string Latin(byte[] bytes) => Encoding.GetEncoding(28591).GetString(bytes);

        // ---- Row 8: Unclipped rectangular viewport border plots hairline (0.0 mm), clipped keeps clip boundary LW, screen unchanged

        [Fact]
        public void Row8_UnclippedViewportBorderPlotsHairline_ClippedKeepsBoundaryLineweight_ScreenUnchanged()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "VpThick", LineWeight = DxfLineWeight.LineWeight070 });
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 50, 0))
                {
                    LineWeight = DxfLineWeight.LineWeight025,
                }
            );

            CadDocument doc = CadDocument.From(db, "vp-lw.dxf");
            CadSpace layout = doc.Spaces.Single(s => s.Name == "Layout1");

            // Unclipped viewport on thick layer with 1.00 mm entity lineweight.
            string unclippedHandle = CadLayouts.AddViewport(
                doc,
                "Layout1",
                new[] { 20.0, 20.0, 120.0, 100.0 },
                "1:1",
                new[] { 25.0, 25.0 },
                null
            );
            var unclipped = (DxfViewport)doc.FindEntity(unclippedHandle);
            unclipped.Layer = "VpThick";
            unclipped.LineWeight = DxfLineWeight.LineWeight100;

            // Clipped viewport with 0.50 mm polyline clip boundary.
            string clippedHandle = CadLayouts.AddViewport(
                doc,
                "Layout1",
                new[] { 150.0, 20.0, 250.0, 100.0 },
                "1:1",
                new[] { 25.0, 25.0 },
                null
            );
            var clipped = (DxfViewport)doc.FindEntity(clippedHandle);
            var clipPoly = new DxfPolyline { Closed = true, LineWeight = DxfLineWeight.LineWeight050 };
            clipPoly.AddVertexAt(0, new GeoPoint2(150, 20), 0, 0, 0);
            clipPoly.AddVertexAt(1, new GeoPoint2(250, 20), 0, 0, 0);
            clipPoly.AddVertexAt(2, new GeoPoint2(250, 100), 0, 0, 0);
            clipPoly.AddVertexAt(3, new GeoPoint2(150, 100), 0, 0, 0);
            layout.Layout.BlockTableRecord.AppendEntity(clipPoly);
            clipped.ClipTo(clipPoly);
            doc.Regen();

            CadPlotSettings settings = CadPlotSettings.Read(doc, layout);
            settings.Area = CadPlotArea.Layout;
            settings.PlotLineweights = true;
            settings.StyleTable = CadPlotStyleTable.Monochrome;

            byte[] pdf = Written(doc, layout, settings);
            string text = Latin(pdf);
            string content = string.Join("\n", Pdf.Streams(pdf));

            // 1.00 mm (2.8346 pt) and 0.70 mm (1.9843 pt) must NOT appear for the unclipped rectangular viewport border;
            // it plots as hairline (0 w).
            Assert.DoesNotMatch(@"/LW 2\.83", text);
            Assert.DoesNotMatch(@"/LW 1\.98", text);
            Assert.Contains("/LW 0\n", text.Replace("\r\n", "\n"));

            // 0.50 mm (1.4173 pt) MUST still appear for the clipped viewport's polyline boundary.
            Assert.Matches(@"/LW 1\.417", text);

            // Screen display with ShowLineWeights=true must STILL draw the 1.00 mm unclipped viewport border thick (> 1 px).
            var view = new CadView(400, 300);
            view.ZoomTo(new DisplayBox(0, 0, 140, 120));
            var options = new CanvasOptions
            {
                ShowLineWeights = true,
                Paper = 0xFFFFFF,
                Background = 0x202020,
            };

            using (var bmp = new SKBitmap(400, 300, SKColorType.Bgra8888, SKAlphaType.Premul))
            using (var canvas = new SKCanvas(bmp))
            using (var renderer = new SkiaCanvasRenderer())
            {
                renderer.RenderScene(canvas, doc, layout, view, options);
                // Count dark border pixels vertically across the horizontal bottom edge at x = 70 mm (mid-edge).
                int sx = (int)Math.Round(view.DrawingToScreen.X(70.0, 20.0));
                int sy = (int)Math.Round(view.DrawingToScreen.Y(70.0, 20.0));
                int darkCount = 0;

                for (int y = Math.Max(0, sy - 6); y <= Math.Min(299, sy + 6); y++)
                {
                    SKColor c = bmp.GetPixel(sx, y);

                    if (c.Red < 100 && c.Green < 100 && c.Blue < 100)
                    {
                        darkCount++;
                    }
                }

                Assert.True(
                    darkCount >= 3,
                    "Screen display must keep thick 1.00 mm unclipped viewport border, got " + darkCount + " px."
                );
            }
        }

        // ---- Row 9: /Rotate (0, 90, 180, 270) and physical MediaBox match AutoCAD 2021

        [Theory]
        // Landscape media (297 x 210):
        [InlineData("ISO_A4_(297.00_x_210.00_MM)", true, false, 841.89, 595.28, 0)]
        [InlineData("ISO_A4_(297.00_x_210.00_MM)", true, true, 841.89, 595.28, 180)]
        [InlineData("ISO_A4_(297.00_x_210.00_MM)", false, false, 841.89, 595.28, 270)]
        [InlineData("ISO_A4_(297.00_x_210.00_MM)", false, true, 841.89, 595.28, 90)]
        // Portrait media (210 x 297):
        [InlineData("ISO_A4_(210.00_x_297.00_MM)", false, false, 595.28, 841.89, 0)]
        [InlineData("ISO_A4_(210.00_x_297.00_MM)", false, true, 595.28, 841.89, 180)]
        [InlineData("ISO_A4_(210.00_x_297.00_MM)", true, false, 595.28, 841.89, 270)]
        [InlineData("ISO_A4_(210.00_x_297.00_MM)", true, true, 595.28, 841.89, 90)]
        public void Row9_PdfMediaBoxAndRotate_MatchAutoCad2021_ForAllFourRotations(
            string canonicalPaper,
            bool landscape,
            bool upsideDown,
            double expectedBoxW,
            double expectedBoxH,
            int expectedRotate
        )
        {
            CadDocument doc = PlotPdfTests.Plan();
            var settings = new CadPlotSettings
            {
                Paper = CadPaper.Standard.Single(p => p.CanonicalName == canonicalPaper),
                Landscape = landscape,
                UpsideDown = upsideDown,
                Area = CadPlotArea.Extents,
                FitToPaper = true,
                Centered = true,
            };

            byte[] pdf = Written(doc, doc.ModelSpace, settings);
            string text = Latin(pdf);

            Match box = Regex.Match(text, @"/MediaBox \[0 0 ([0-9.]+) ([0-9.]+)\]");
            Assert.True(box.Success, "Missing /MediaBox.");
            Assert.Equal(expectedBoxW, double.Parse(box.Groups[1].Value, CultureInfo.InvariantCulture), 2);
            Assert.Equal(expectedBoxH, double.Parse(box.Groups[2].Value, CultureInfo.InvariantCulture), 2);

            Match rot = Regex.Match(text, @"/Rotate (\d+)");

            if (expectedRotate == 0)
            {
                Assert.False(rot.Success, "Unrotated page should not carry non-zero /Rotate.");
            }
            else
            {
                Assert.True(rot.Success, "Expected /Rotate " + expectedRotate + ".");
                Assert.Equal(expectedRotate, int.Parse(rot.Groups[1].Value, CultureInfo.InvariantCulture));
            }

            Pdf.AssertCrossReferencesPointAtTheirObjects(pdf);
        }

        // ---- Row 10: Object end/join styles plot round/round; explicit CTB butt/square/miter/bevel still wins

        [Fact]
        public void Row10_ObjectEndAndJoinPlotRoundRound_WhileExplicitCtbOverridesStillWin()
        {
            var db = new DxfDatabase("AC1027");
            var polyDefault = new DxfPolyline { ColorIndex = 2, LineWeight = DxfLineWeight.LineWeight211 };
            polyDefault.AddVertexAt(0, new GeoPoint2(10, 10), 0, 0, 0);
            polyDefault.AddVertexAt(1, new GeoPoint2(60, 10), 0, 0, 0);
            polyDefault.AddVertexAt(2, new GeoPoint2(60, 40), 0, 0, 0);
            db.ModelSpace.AppendEntity(polyDefault);

            CadDocument doc = CadDocument.From(db, "caps.dxf");
            var settings = new CadPlotSettings
            {
                Area = CadPlotArea.Window,
                Window = new DisplayBox(0, 0, 100, 60),
                FitToPaper = false,
                PaperUnits = 1,
                DrawingUnits = 1,
                StyleTable = CadPlotStyleTable.None,
            };

            // Default (no CTB -> Object end/join): Skia PDF writes /LC 1 (Round) and /LJ 1 (Round) in ExtGState.
            string defaultPdf = Latin(Written(doc, doc.ModelSpace, settings));
            Assert.Contains("/LC 1", defaultPdf);
            Assert.Contains("/LJ 1", defaultPdf);

            // Explicit CTB setting Butt (0) + Miter (0) on ACI 2 must override Object round/round.
            using (var folder = new TestFolder())
            {
                CadPlotStyleSheet sheet = CadPlotStyleSheet.NewColorDependent();
                CadPlotStyle c2 = sheet.StyleForColorIndex(2);
                c2.LineEnd = CadPlotLineEnd.Butt;
                c2.LineJoin = CadPlotLineJoin.Miter;
                sheet.Save(Path.Combine(folder.FullPath, "butt.ctb"));

                doc.PlotStyleFolder = folder.FullPath;
                settings.StyleSheet = "butt.ctb";
                string buttPdf = Latin(Written(doc, doc.ModelSpace, settings));
                Assert.DoesNotContain("/LC 1", buttPdf);
                Assert.DoesNotContain("/LJ 1", buttPdf);

                // Square (2 in PDF /LC) + Bevel (2 in PDF /LJ) must also win.
                c2.LineEnd = CadPlotLineEnd.Square;
                c2.LineJoin = CadPlotLineJoin.Bevel;
                sheet.Save(Path.Combine(folder.FullPath, "square.ctb"));
                settings.StyleSheet = "square.ctb";
                string squarePdf = Latin(Written(doc, doc.ModelSpace, settings));
                Assert.Contains("/LC 2", squarePdf);
                Assert.Contains("/LJ 2", squarePdf);
            }
        }
    }
}
