using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// VPLAYER's Color, Ltype, LWeight, TRansparency and PStyle in paper space override the layer on the sheet's own viewport,
    /// as AutoCAD 2021 writes it (viewport 1 for Current, 1 and 2 for All, measured in accoreconsole), and the paper's
    /// objects on the layer, parts of blocks included, are drawn and plotted so.
    /// </summary>
    // Its CadRender test sets the process-wide letter measure for a moment, as Me1ViewportPlotStyleTests does.
    [Collection(ViewerSpeedCollection.Name)]
    public class PaperSpaceViewportOverrideTests
    {
        private const int Red = 0xFF0000;

        // A layout with a viewport, a line of model space on the layer A, and on the paper a line on A and a block inserted on
        // layer 0 whose one line is on A.
        private static CadCommandSession Sheet(out CadDocument document, out string line, out string insert)
        {
            var db = new DxfDatabase("AC1032");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "A", ColorIndex = 3 });
            var block = new DxfBlockTableRecord { Name = "K" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(20, 0, 0)) { Layer = "A" });
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)) { Layer = "A" });
            document = CadDocument.From(db, "sheet-overrides.dxf");
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            Run(session, "CLAYER", "A");
            Run(session, "LINE", P(0, 150), P(100, 150), Enter);
            Run(session, "CLAYER", "0");
            Run(session, "-INSERT", "K", "20,170", "1", "1", "0");
            line = All<DxfLine>(document.CurrentSpace).Single().Handle;
            insert = All<DxfBlockReference>(document.CurrentSpace).Single().Handle;
            return session;
        }

        private static DisplayStyle StyleOf(CadDocument document, string handle) =>
            document.GetDisplay(document.CurrentSpace).Items.Single(i => i.Handle == handle).Style;

        private static DxfViewport Viewport(CadDocument document, int number) =>
            All<DxfViewport>(document.CurrentSpace).Single(v => v.Number == number);

        private static DxfLayerViewportProperties Look(CadDocument document, int number) =>
            document.Database.LayerTable["A"].GetViewportOverrides(Viewport(document, number));

        [Fact]
        public void ColorCurrentInPaperSpaceColoursThePapersObjectsAndNotTheModelInOneUndoStep()
        {
            CadCommandSession session = Sheet(out CadDocument document, out string line, out string insert);
            int green = StyleOf(document, line).Rgb;

            Run(session, "VPLAYER", "Color", "1", "A", "Current", Enter);

            Assert.True(Look(document, 1).IsColorOverridden);
            Assert.False(Look(document, 2).IsColorOverridden);
            Assert.Equal(Red, StyleOf(document, line).Rgb);
            Assert.Equal(Red, StyleOf(document, insert).Rgb);
            DisplayViewport2 through = document
                .GetDisplay(document.CurrentSpace)
                .Items.OfType<DisplayViewport2>()
                .Single();
            Assert.Equal(green, Assert.Single(through.Model.Items).Style.Rgb);
            Assert.True(document.Undo());
            Assert.Equal(green, StyleOf(document, line).Rgb);
            Assert.Equal(green, StyleOf(document, insert).Rgb);
            Assert.True(document.Redo());
            Assert.Equal(Red, StyleOf(document, line).Rgb);

            Run(session, "VPLAYER", "reMoveoverrides", "Color", "A", "Current", Enter);

            Assert.False(Look(document, 1).IsColorOverridden);
            Assert.Equal(green, StyleOf(document, line).Rgb);
        }

        [Fact]
        public void LinetypeLineweightAndTransparencyOfTheSheetReachThePapersObjects()
        {
            CadCommandSession session = Sheet(out CadDocument document, out string line, out _);
            Assert.Null(StyleOf(document, line).Dashes);

            Run(session, "VPLAYER", "Ltype", "HIDDEN", "A", "Current", "LWeight", "0.50", "A", "Current");
            Run(session, "TRansparency", "50", "A", "Current", Enter);

            Assert.NotNull(StyleOf(document, line).Dashes);
            Assert.Equal(0.5, StyleOf(document, line).LineWeight, 9);
            DisplayItem2 plotted = document
                .GetPlotDisplay(document.CurrentSpace, true)
                .Items.Single(i => i.Handle == line);
            Assert.Equal(127, plotted.Style.Alpha);
            Assert.Equal(0.5, plotted.Style.LineWeight, 9);
        }

        [Fact]
        public void AllInPaperSpaceOverridesTheSheetAndTheViewports()
        {
            CadCommandSession session = Sheet(out CadDocument document, out string line, out _);

            Run(session, "VPLAYER", "Color", "1", "A", "All", Enter);

            Assert.True(Look(document, 1).IsColorOverridden);
            Assert.True(Look(document, 2).IsColorOverridden);
            Assert.Equal(Red, StyleOf(document, line).Rgb);
            DisplayViewport2 through = document
                .GetDisplay(document.CurrentSpace)
                .Items.OfType<DisplayViewport2>()
                .Single();
            Assert.Equal(Red, Assert.Single(through.Model.Items).Style.Rgb);

            Run(session, "VPLAYER", "reMoveoverrides", "All", "A", "All", Enter);

            Assert.False(document.Database.LayerTable["A"].HasOverrides);
            Assert.NotEqual(Red, StyleOf(document, line).Rgb);
        }

        [Fact]
        public void ALineDrawnAfterwardsAndAMoveTakeTheSheetsColour()
        {
            CadCommandSession session = Sheet(out CadDocument document, out string line, out _);
            Run(session, "VPLAYER", "Color", "1", "A", "Current", Enter);
            Assert.Equal(Red, StyleOf(document, line).Rgb);

            Run(session, "CLAYER", "A");
            Run(session, "MOVE", new[] { line }, Enter, P(0, 0), P(0, 5));
            Run(session, "LINE", P(0, 190), P(100, 190), Enter);

            foreach (DxfLine drawn in All<DxfLine>(document.CurrentSpace))
            {
                Assert.Equal(Red, StyleOf(document, drawn.Handle).Rgb);
            }
        }

        [Fact]
        public void APlotStyleOfTheSheetIsThePapersPenStyle()
        {
            string folder = Path.Combine(Path.GetTempPath(), "c5-stb-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                CadPlotStyleSheet table = CadPlotStyleSheet.NewNamed();
                table.AddStyle("Red Screen");
                table.StyleNamed("Red Screen").Rgb = Red;
                table.Save(Path.Combine(folder, "c5.stb"));
                var db = new DxfDatabase("AC1032");
                db.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "A" });
                CadDocument document = CadDocument.From(db, "sheet-pstyle.dxf");
                document.PlotStyleFolder = folder;
                CadCommandSession session = Session(document);
                document.CurrentSpace = document.Spaces[1];
                CadPlotSettings.LayoutOf(document, document.CurrentSpace).CurrentStyleSheet = "c5.stb";
                Run(session, "MV", P(10, 10), P(210, 110));
                Run(session, "CLAYER", "A");
                Run(session, "LINE", P(0, 150), P(100, 150), Enter);
                string line = All<DxfLine>(document.CurrentSpace).Single().Handle;

                Assert.Equal(0, RedPixels(document));

                Run(session, "VPLAYER", "PStyle", "Red Screen", "A", "Current", Enter);

                Assert.True(Look(document, 1).IsPlotStyleOverridden);
                Assert.True(RedPixels(document) > 50);
                Assert.True(document.Undo());
                Assert.Equal(0, RedPixels(document));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        private static int RedPixels(CadDocument document)
        {
            // CadRender sets the process-wide letter measure to Skia's; the other UnitTest classes expect it unset.
            Func<string, bool, bool, string, double> measure = CadTrueTypeFonts.MeasureWidth;

            try
            {
                CadRenderImage image = CadRender.Draw(
                    document,
                    new CadRenderOptions
                    {
                        Layout = document.Spaces[1].Name,
                        Width = 600,
                        Height = 420,
                        PlotPreview = true,
                        PlotStyle = "c5.stb",
                    }
                );
                int red = 0;

                for (int i = 0; i < image.Rgb.Length; i += 3)
                {
                    if (image.Rgb[i] > 200 && image.Rgb[i + 1] < 150 && image.Rgb[i + 2] < 150)
                    {
                        red++;
                    }
                }

                return red;
            }
            finally
            {
                CadTrueTypeFonts.MeasureWidth = measure;
            }
        }

        [Theory]
        [InlineData("dxf", "AC1024")]
        [InlineData("dxf", "AC1032")]
        [InlineData("dwg", "AC1024")]
        [InlineData("dwg", "AC1032")]
        public void TheSheetsOverridesAreSavedAndReadBack(string type, string version)
        {
            string folder = Path.Combine(Path.GetTempPath(), "c5-save-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                CadCommandSession session = Sheet(out CadDocument document, out string line, out _);
                Run(session, "VPLAYER", "Color", "1", "A", "Current", "LWeight", "0.50", "A", "Current", Enter);
                string path = Path.Combine(folder, "o." + type);
                CadDrawingFile.Save(document.Database, path, version, null, null);

                CadDocument read = CadDocument.Open(path);
                read.CurrentSpace = read.Spaces[1];

                Assert.True(Look(read, 1).IsColorOverridden);
                DisplayStyle style = StyleOf(read, line);
                Assert.Equal(Red, style.Rgb);
                Assert.Equal(0.5, style.LineWeight, 9);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void ALayerOfAnExternalReferenceOverriddenOnTheSheetIsDrawnSo()
        {
            string folder = Path.Combine(Path.GetTempPath(), "c5-xref-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                var grid = new DxfDatabase("AC1032");
                grid.LayerTable.Add(new DxfLayerTableRecord { Name = "G", ColorIndex = 3 });
                grid.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "G" }
                );
                CadDrawingFile.Save(grid, Path.Combine(folder, "grid.dxf"), null, null, null);
                var host = new DxfDatabase("AC1032");
                DxfBlockTableRecord xref = host.AttachXref("grid.dxf", "grid");
                host.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), xref));
                string path = Path.Combine(folder, "host.dxf");
                CadDrawingFile.Save(host, path, null, null, null);
                CadDocument document = CadDocument.Open(path);
                CadCommandSession session = Session(document);
                document.CurrentSpace = document.Spaces[1];
                Run(session, "MV", P(100, 100), P(150, 150));
                Run(session, "-XREF", "R", "grid");
                Run(session, "-INSERT", "grid", "20,20", "1", "1", "0");
                string insert = All<DxfBlockReference>(document.CurrentSpace).Single().Handle;
                Assert.NotEqual(Red, StyleOf(document, insert).Rgb);

                Run(session, "VPLAYER", "Color", "1", "grid|G", "Current", Enter);

                Assert.Equal(Red, StyleOf(document, insert).Rgb);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
