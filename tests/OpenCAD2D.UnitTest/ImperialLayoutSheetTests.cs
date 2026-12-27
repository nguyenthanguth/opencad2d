using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A layout a program makes: with no paper named, an imperial drawing's is ANSI A in inches.</summary>
    public class ImperialLayoutSheetTests
    {
        private static CadPlotSettings Sheet(CadDocument document, string name) =>
            CadPlotSettings.Read(document, CadLayouts.Find(document, name));

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void WithNoPaperAnImperialDrawingGetsAnsiAInInches(bool landscape)
        {
            CadDocument document = InchBlank();

            CadLayouts.Add(document, "Sheet", null, landscape);

            CadPlotSettings sheet = Sheet(document, "Sheet");
            Assert.Equal(279.4, sheet.Paper.Width, 3);
            Assert.Equal(215.9, sheet.Paper.Height, 3);
            Assert.Equal(landscape, sheet.Landscape);
            Assert.Equal(DxfPlotPaperUnit.Inches, sheet.PaperUnitsKind);
            Assert.Equal(25.4, sheet.PaperUnits, 6);
            Assert.Equal(1.0, sheet.DrawingUnits, 6);
        }

        [Fact]
        public void PaperTheCallerNamesIsTakenAsItIs()
        {
            CadDocument document = InchBlank();

            CadLayouts.Add(document, "Sheet", "ISO A3", true);

            CadPlotSettings sheet = Sheet(document, "Sheet");
            Assert.Equal(420.0, sheet.Paper.Width, 3);
            Assert.Equal(1.0, sheet.PaperUnits, 6);
        }

        [Fact]
        public void AMetricDrawingStillGetsIsoA3()
        {
            CadDocument document = Blank();

            CadLayouts.Add(document, "Sheet", null, true);

            Assert.Equal(420.0, Sheet(document, "Sheet").Paper.Width, 3);
        }

        [Fact]
        public void TheWizardWithNoPaperMakesTheInchSheetInAnImperialDrawing()
        {
            CadDocument document = InchBlank();

            CadMake.Run(document, "layout_wizard", new CadMakeArgs().Set("name", "Sheet"));

            CadPlotSettings sheet = Sheet(document, "Sheet");
            Assert.Equal(279.4, sheet.Paper.Width, 3);
            Assert.Equal(DxfPlotPaperUnit.Inches, sheet.PaperUnitsKind);
        }
    }
}
