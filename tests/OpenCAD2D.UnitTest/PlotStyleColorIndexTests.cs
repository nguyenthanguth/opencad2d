using System;
using System.Collections.Generic;
using System.IO;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A colour-dependent plot style table is read by the object's colour index, not by the nearest index to its RGB:
    /// colours 10, 50, 90, 130, 170, 210 and 255 have the RGB of colours 1 to 7 and each plots with its own style.
    /// </summary>
    public class PlotStyleColorIndexTests
    {
        private static readonly string Folder = TestRun.Folder("plotstyles-aci");

        private const int PerMillimetre = 10;

        /// <summary>A table giving colours 1, 10, 255, 7, 50 and 130 a lineweight each, all plotted in black.</summary>
        private static string Table(string folderName)
        {
            string folder = Path.Combine(Folder, folderName + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            CadPlotStyleSheet sheet = CadPlotStyleSheet.NewColorDependent();
            sheet.StyleForColorIndex(1).LineWeightIndex = sheet.LineWeightIndexOf(0.13);
            sheet.StyleForColorIndex(10).LineWeightIndex = sheet.LineWeightIndexOf(0.50);
            sheet.StyleForColorIndex(255).LineWeightIndex = sheet.LineWeightIndexOf(0.70);
            sheet.StyleForColorIndex(7).LineWeightIndex = sheet.LineWeightIndexOf(0.18);
            sheet.StyleForColorIndex(50).LineWeightIndex = sheet.LineWeightIndexOf(0.35);
            sheet.StyleForColorIndex(130).LineWeightIndex = sheet.LineWeightIndexOf(0.60);
            for (int index = 1; index <= CadPlotStyleSheet.ColorCount; index++)
            {
                sheet.StyleForColorIndex(index).Rgb = 0x000000;
            }

            sheet.Save(Path.Combine(folder, "weights.ctb"));
            return folder;
        }

        /// <summary>
        /// Seven horizontal lines 40 mm long, 5 mm apart from the bottom: colour 10, colour 1, colour 255, colour 7, ByLayer on
        /// a layer of colour 50, ByBlock in a block inserted in colour 130, and a true colour of 255, 0, 0.
        /// </summary>
        private static CadDocument Drawing(string folder)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "aci.dxf");
            DxfDatabase db = document.Database;
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L50", ColorIndex = 50 });
            var block = new DxfBlockTableRecord { Name = "BB", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(40, 0, 0)) { ColorIndex = 0 });
            Line(db, 5, 10);
            Line(db, 10, 1);
            Line(db, 15, 255);
            Line(db, 20, 7);
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 25, 0), new GeoPoint3(40, 25, 0)) { Layer = "L50", ColorIndex = 256 }
            );
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 30, 0), block) { ColorIndex = 130 });
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 35, 0), new GeoPoint3(40, 35, 0)) { Color = DxfColor.FromRgb(255, 0, 0) }
            );
            document.PlotStyleFolder = folder;
            document.Regen();
            return document;
        }

        private static void Line(DxfDatabase db, double y, short colorIndex) =>
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, y, 0), new GeoPoint3(40, y, 0)) { ColorIndex = colorIndex }
            );

        /// <summary>The thickness in millimetres of each line, from the top of the sheet, read down the middle of the lines.</summary>
        private static List<double> Thicknesses(CadDocument document)
        {
            var settings = new CadPlotSettings
            {
                Area = CadPlotArea.Window,
                Window = new DisplayBox(0, 0, 40, 40),
                FitToPaper = false,
                PaperUnits = 1,
                DrawingUnits = 1,
                StyleSheet = "weights.ctb",
            };
            CadPlotPage page = CadPlotPage.Compute(document, document.ModelSpace, settings, DisplayBox.Empty);
            int width = (int)Math.Ceiling(page.SheetWidth * PerMillimetre);
            int height = (int)Math.Ceiling(page.SheetHeight * PerMillimetre);
            var result = new List<double>();

            using (var bitmap = new SKBitmap(width, height))
            {
                using (var canvas = new SKCanvas(bitmap))
                using (var renderer = new SkiaCanvasRenderer())
                {
                    canvas.Clear(SKColors.White);
                    renderer.RenderPlot(
                        canvas,
                        document,
                        document.ModelSpace,
                        page,
                        settings,
                        new Affine2(PerMillimetre, 0.0, 0.0, -PerMillimetre, 0.0, height),
                        PerMillimetre
                    );
                }

                // A line of the plot is in the column its middle is in: the first column that has seven runs of ink.
                for (int x = 0; x < width; x++)
                {
                    List<double> runs = RunsOf(bitmap, x);

                    if (runs.Count == 7)
                    {
                        return runs;
                    }
                }
            }

            return result;
        }

        private static List<double> RunsOf(SKBitmap bitmap, int x)
        {
            var runs = new List<double>();
            double current = 0.0;

            for (int y = 0; y < bitmap.Height; y++)
            {
                double ink = (255 - bitmap.GetPixel(x, y).Green) / 255.0;

                if (ink > 0.01)
                {
                    current += ink;
                }
                else if (current > 0.0)
                {
                    runs.Add(current / PerMillimetre);
                    current = 0.0;
                }
            }

            return runs;
        }

        private static void Near(double expected, double actual) =>
            Assert.InRange(actual, expected - 0.03, expected + 0.03);

        [Fact]
        public void ALineOfColour10_PlotsWithTheStyleOfColour10_NotTheStyleOfColour1()
        {
            string folder = Table("weights");
            CadDocument document = Drawing(folder);

            List<double> runs = Thicknesses(document);

            // From the top of the sheet: the true colour (bypasses CTB and keeps its 0.25 mm default lineweight, as AutoCAD 2021),
            // the block's, ByLayer, 7, 255, 1 and 10.
            Assert.Equal(7, runs.Count);
            Near(0.25, runs[0]);
            Near(0.60, runs[1]);
            Near(0.35, runs[2]);
            Near(0.18, runs[3]);
            Near(0.70, runs[4]);
            Near(0.13, runs[5]);
            Near(0.50, runs[6]);
        }

        [Fact]
        public void ThePenOfAnItem_ByItsColourIndex_KeepsTheRgbForAColourThatIsNotOfTheIndex()
        {
            string folder = Table("pen");
            CadDocument document = Drawing(folder);
            CadPlotStyleResolver resolver = CadPlotStyleResolver.Create(document, "weights.ctb");
            var weights = new List<double>();

            foreach (DisplayItem2 item in document.GetDisplay(document.ModelSpace).Items)
            {
                weights.Add(resolver.PenFor(item).LineWeight);
            }

            weights.Sort();
            // TrueColor line bypasses the CTB (LineWeight 0.0 / HasLineWeight false, keeping the object's own).
            Assert.Equal(new[] { 0.0, 0.13, 0.18, 0.35, 0.50, 0.60, 0.70 }, weights.ToArray());
        }
    }
}
