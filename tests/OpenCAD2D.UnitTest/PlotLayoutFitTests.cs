using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Fit to paper with the Layout plot area. AutoCAD 2021 takes that area for the printable area of the sheet, so that its
    /// fit is 1:1: the offset and the paper image origin move the plot as at 1:1, turned with it, whatever the sheet's margins.
    /// An origin of (10, 15) on A4 puts (10, 20) at (20, 35) plus the margins, on paper and in pixels alike.
    /// </summary>
    public sealed class PlotLayoutFitTests
    {
        private static CadDocument Laid(out CadSpace plan, out CadPlotSettings settings)
        {
            CadDocument document = LayoutTests.TwoViewports();
            plan = document.Spaces.Single(s => s.Name == "Plan");
            var layout = (DxfLayout)document.Database.LayoutDictionary["Plan"];
            CadLayouts.SetSubclassGroups(
                layout,
                "AcDbPlotSettings",
                new[] { new KeyValuePair<int, string>(148, "10"), new KeyValuePair<int, string>(149, "15") },
                147,
                142
            );
            settings = CadPlotSettings.Read(document, plan);
            settings.OffsetX = 7;
            settings.OffsetY = 3;
            return document;
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(true, true)]
        [InlineData(false, false)]
        [InlineData(false, true)]
        public void FittedTheLayoutLiesAsAtOneToOne_InEveryTurn(bool landscape, bool upsideDown)
        {
            CadDocument document = Laid(out CadSpace plan, out CadPlotSettings settings);
            settings.Landscape = landscape;
            settings.UpsideDown = upsideDown;
            CadPlotPage oneToOne = CadPlotPage.Compute(document, plan, settings, DisplayBox.Empty);
            settings.FitToPaper = true;

            CadPlotPage fitted = CadPlotPage.Compute(document, plan, settings, DisplayBox.Empty);

            Assert.Equal(1.0, fitted.Scale, 9);
            Assert.Equal(oneToOne.DrawingToSheet.X(10, 20), fitted.DrawingToSheet.X(10, 20), 9);
            Assert.Equal(oneToOne.DrawingToSheet.Y(10, 20), fitted.DrawingToSheet.Y(10, 20), 9);
            Assert.Equal(7.0, fitted.OffsetX, 9);
            Assert.Equal(3.0, fitted.OffsetY, 9);
        }

        [Fact]
        public void FittedInInches_AUnitIsAnInch()
        {
            CadDocument document = Laid(out CadSpace plan, out CadPlotSettings settings);
            settings.PaperUnitsKind = DxfPlotPaperUnit.Inches;
            settings.FitToPaper = true;

            CadPlotPage fitted = CadPlotPage.Compute(document, plan, settings, DisplayBox.Empty);

            Assert.Equal(25.4, fitted.Scale, 9);
        }

        [Fact]
        public void APageSetupSavedWithFit_KeepsItsPlace()
        {
            CadDocument document = Laid(out CadSpace plan, out CadPlotSettings settings);
            settings.FitToPaper = true;
            Assert.True(settings.ApplyTo(document, plan).Succeeded);

            CadPlotSettings read = CadPlotSettings.Read(document, plan);
            CadPlotPage page = CadPlotPage.Compute(document, plan, read, DisplayBox.Empty);

            Assert.True(read.FitToPaper);
            Assert.Equal(1.0, page.Scale, 9);
            // The margin of 7.5, the origin of 10, the offset of 7 and the unit's place of 10.
            Assert.Equal(34.5, page.DrawingToSheet.X(10, 0), 9);
        }

        [Fact]
        public void AFitAskedOfAHeadlessPlot_StillTakesTheWholePaper()
        {
            CadDocument document = Laid(out CadSpace plan, out CadPlotSettings settings);
            settings.FitToPaper = true;
            settings.FitsLayoutPaper = true;

            CadPlotPage page = CadPlotPage.Compute(document, plan, settings, DisplayBox.Empty);

            Assert.True(page.Scale < 1.0);
            Assert.True(page.DrawingToSheet.X(plan.PaperBounds.MinX, 0) >= page.Printable.MinX - 1e-6);
            Assert.True(page.DrawingToSheet.X(plan.PaperBounds.MaxX, 0) <= page.Printable.MaxX + 1e-6);
        }
    }
}
