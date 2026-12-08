using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for audit43 row 2: PSLTSCALE = 1 scales model-space linetypes inside layout viewports to paper
    /// space units (1 / CustomScale) on both screen rendering and PDF plot, while PSLTSCALE = 0 leaves them in model units.
    /// </summary>
    public sealed class PsltscaleRenderAudit43bTests
    {
        [Fact]
        public void Psltscale_OneScalesViewportDashesToPaperUnits_ZeroUsesModelUnits_InScreenAndPdf()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            CadDocument doc = CadDocument.From(db, "psltscale-render.dxf");
            CadLinetypeDefinition dashed = CadLinetypeFile.BuiltIn.First(l => l.Name == "DASHED");
            Assert.True(
                CadLinetypes.Load(doc, new[] { dashed }, CadLinetypeFile.BuiltInName, "LINETYPE").Result.Succeeded
            );

            // A 1 000 mm horizontal DASHED line in Model space (metric DASHED pattern: 12.7 mm dash, 6.35 mm gap).
            Assert.True(doc.ApplyEdit("LINE", null, s => s.Append(
                        doc.ModelSpace,
                        new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0))
                        {
                            Linetype = "DASHED",
                            ColorIndex = 1,
                            LineWeight = DxfLineWeight.LineWeight100,
                        }
                    )).Succeeded);

            // A 200 x 100 mm viewport on Layout1 at 1:5 (CustomScale = 0.2), centered on Model (500, 0).
            CadLayouts.AddViewport(
                doc,
                "Layout1",
                new[] { 10.0, 10.0, 210.0, 110.0 },
                "1:5",
                new[] { 500.0, 0.0 },
                null
            );
            CadSpace layout = doc.Spaces.Single(s => s.Name == "Layout1");
            var session = new CadCommandSession(doc, CadCommandRegistry.CreateDefault());
            doc.CurrentSpace = layout;

            // PSLTSCALE = 1 (default): in 1:5 viewport, DASHED (12.7 mm / 6.35 mm) renders in paper mm (~36 pt in PDF).
            byte[] pdfOn = PlotPdf(doc, layout);
            int transitionsOn = CountHorizontalDashTransitions(doc, layout);

            // Switch Layout1 to PSLTSCALE = 0: dashes shrink by CustomScale (0.2) to 2.54 mm on paper (~7.2 pt in PDF).
            session.Feed("PSLTSCALE");
            session.Feed("0");
            byte[] pdfOff = PlotPdf(doc, layout);
            int transitionsOff = CountHorizontalDashTransitions(doc, layout);

            // On screen across ~190 mm: PSLTSCALE=1 gives ~10 dashes (~20 transitions);
            // PSLTSCALE=0 gives ~50 dashes (~100 transitions), ~5x denser.
            Assert.InRange(transitionsOn, 14, 28);
            Assert.InRange(transitionsOff, 75, 130);
            Assert.True(
                transitionsOff >= transitionsOn * 3,
                "Expected PSLTSCALE=0 ("
                    + transitionsOff
                    + ") to produce many more dashes than PSLTSCALE=1 ("
                    + transitionsOn
                    + ")."
            );

            // In PDF: Skia emits rounded-cap capsules whose horizontal top edge x0 y m / x1 y l equals the dash length.
            // At PSLTSCALE=1 each dash is 12.7 mm (~36.0 pt); at PSLTSCALE=0 each dash is 2.54 mm (~7.2 pt).
            double medianDashOn = MedianHorizontalPdfDashLength(string.Join("\n", Pdf.Streams(pdfOn)));
            double medianDashOff = MedianHorizontalPdfDashLength(string.Join("\n", Pdf.Streams(pdfOff)));
            Assert.InRange(medianDashOn, 34.0, 38.0);
            Assert.InRange(medianDashOff, 6.0, 8.5);
        }

        private static byte[] PlotPdf(CadDocument doc, CadSpace layout)
        {
            CadPlotSettings settings = CadPlotSettings.Read(doc, layout);
            settings.Area = CadPlotArea.Layout;
            settings.FitToPaper = false;
            settings.PaperUnits = 1.0;
            settings.DrawingUnits = 1.0;
            settings.StyleTable = CadPlotStyleTable.None;

            using (var memory = new MemoryStream())
            {
                CadPdfWriter.Write(memory, doc, layout, settings, DisplayBox.Empty);
                return memory.ToArray();
            }
        }

        private static int CountHorizontalDashTransitions(CadDocument doc, CadSpace layout)
        {
            // Render the viewport interior [15..205] x [55..65] mm onto an 800x40 offscreen bitmap.
            var view = new CadView(800, 40);
            view.ZoomTo(new DisplayBox(15.0, 55.0, 205.0, 65.0));
            var options = new CanvasOptions
            {
                Background = 0xFFFFFF,
                Paper = 0xFFFFFF,
                ShowLineWeights = true,
            };

            using (var bitmap = new SKBitmap(800, 40, SKColorType.Bgra8888, SKAlphaType.Premul))
            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                renderer.RenderScene(canvas, doc, layout, view, options);
                int transitions = 0;
                bool prevRed = false;

                for (int x = 20; x < 780; x++)
                {
                    bool isRed = false;

                    for (int y = 0; y < 40; y++)
                    {
                        SKColor px = bitmap.GetPixel(x, y);

                        if (px.Red > 200 && px.Green < 120 && px.Blue < 120)
                        {
                            isRed = true;
                            break;
                        }
                    }

                    if (x > 20 && isRed != prevRed)
                    {
                        transitions++;
                    }

                    prevRed = isRed;
                }

                return transitions;
            }
        }

        private static double MedianHorizontalPdfDashLength(string pdfText)
        {
            var lengths = new List<double>();
            MatchCollection matches = Regex.Matches(
                pdfText,
                @"([+-]?\d*\.?\d+)\s+([+-]?\d*\.?\d+)\s+m\s*\r?\n\s*([+-]?\d*\.?\d+)\s+([+-]?\d*\.?\d+)\s+l\b"
            );

            foreach (Match m in matches)
            {
                double x0 = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                double y0 = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                double x1 = double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
                double y1 = double.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture);

                if (Math.Abs(y1 - y0) < 0.05 && Math.Abs(x1 - x0) > 1.0 && Math.Abs(x1 - x0) < 200.0)
                {
                    lengths.Add(Math.Abs(x1 - x0));
                }
            }

            Assert.NotEmpty(lengths);
            lengths.Sort();
            return lengths[lengths.Count / 2];
        }
    }
}
