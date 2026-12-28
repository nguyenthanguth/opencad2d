using System;
using System.IO;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A plot style table beside the drawing, which -PLOT of AutoCAD 2021 finds by its name, by its full path and by a path to a
    /// folder that is not there with its name (package c52, measured by lt1).
    /// </summary>
    public sealed class C52PlotStyleTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c52ps-" + Guid.NewGuid().ToString("N"));

        private readonly string _drawing;

        public C52PlotStyleTests()
        {
            _drawing = Path.Combine(_folder, "drawings");
            Directory.CreateDirectory(_drawing);
            CadPlotStyleFolder.EnsureBuiltIns(Path.Combine(_folder, "styles"));
            CadPlotStyleSheet sheet = CadPlotStyleSheet.NewColorDependent();

            foreach (CadPlotStyle style in sheet.Styles)
            {
                style.Rgb = 0xFF0000;
            }

            sheet.Save(Path.Combine(_drawing, "site.ctb"));
        }

        public void Dispose() => Directory.Delete(_folder, true);

        [Fact]
        public void ANamedTableBesideTheDrawing_GivesItsStylesToTheList()
        {
            CadPlotStyleSheet sheet = CadPlotStyleSheet.NewNamed();
            sheet.AddStyle("Beside");
            sheet.Save(Path.Combine(_drawing, "site.stb"));
            var database = new GeometryHelper.Dxf.DxfDatabase("AC1027");
            database.SetHeader("$PSTYLEMODE", new GeometryHelper.Dxf.DxfTypedValue(290, "0"));
            CadDocument document = CadDocument.From(database, "named.dxf");
            document.SaveAs(Path.Combine(_drawing, "named.dxf"));
            document.PlotStyleFolder = Path.Combine(_folder, "styles");

            Assert.Contains("Beside", CadCurrentPlotStyle.Names(document, "site.stb"));
        }

        private CadDocument Saved()
        {
            CadDocument document = PlotTests.Plan();
            document.SaveAs(Path.Combine(_drawing, "plan.dxf"));
            document.PlotStyleFolder = Path.Combine(_folder, "styles");
            return document;
        }

        [Theory]
        [InlineData("site")]
        [InlineData("SITE.ctb")]
        [InlineData("D:/no such folder/site.ctb")]
        public void ATableBesideTheDrawing_IsTaken_AndPlotsByIt(string typed)
        {
            CadDocument document = Saved();
            CadCommandSession session = Session(document);
            Run(session, "-PLOT", "Y");
            Run(session, Enter, CadPlotSettings.PdfDevice, Enter, Enter, Enter, Enter, "Extents", "Fit", "Center", "Y");

            Run(session, typed);

            Assert.StartsWith("Plot with lineweights?", session.PromptText);
            Run(session, Enter, Enter, Enter, "Y", "N");
            string stored = CadPlotSettings.Read(document, document.ModelSpace).StyleSheet;
            Assert.Equal(0xFF0000, CadPlotStyleResolver.Create(document, stored).PlottedColor(0x0000FF));
        }
    }
}
