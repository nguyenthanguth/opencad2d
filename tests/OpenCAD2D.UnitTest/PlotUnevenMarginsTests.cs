using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A plot upside down, or turned and upside down on a sheet whose margins differ, as AutoCAD 2021 lays it: its console's -PLOT to Microsoft
    /// Print to PDF, sheet "SuperB" 305 by 487 with a bottom margin of 4.4 and no other, window (0, 0) to (600, 600) at 1 to 1
    /// and offset (0, 0), the point (10, 20) measured in the PDF written.
    /// </summary>
    public class PlotUnevenMarginsTests
    {
        [Theory]
        // Portrait: the printable corner is (0, 4.4); upside down it is the corner diagonally across, (305, 487).
        [InlineData(false, false, 0.0, 4.4, 0.0, 0.0, 10.0, 24.4)]
        [InlineData(false, true, 0.0, 4.4, 0.0, 0.0, 295.0, 467.0)]
        // Turned a quarter and upside down, the sheet 487 by 305: AutoCAD's point is 472.6 from the left.
        [InlineData(true, true, 0.0, 4.4, 0.0, 0.0, 472.6, 285.0)]
        // Side margins that differ, by the same rule (the measured sheet had none): 5 left and 25 right.
        [InlineData(false, true, 5.0, 4.4, 25.0, 0.0, 270.0, 467.0)]
        [InlineData(true, true, 5.0, 4.4, 25.0, 0.0, 472.6, 260.0)]
        // Turned a quarter, the top margin comes to the left and the left one to the bottom.
        [InlineData(true, false, 0.0, 4.4, 0.0, 0.0, 10.0, 20.0)]
        [InlineData(true, false, 5.0, 4.4, 25.0, 7.0, 17.0, 25.0)]
        public void ThePointLandsWhereAutoCadPutsIt(
            bool landscape,
            bool upsideDown,
            double left,
            double bottom,
            double right,
            double top,
            double x,
            double y
        )
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1032"), "plot.dxf");
            var settings = new CadPlotSettings
            {
                Paper = new CadPaper("SuperB", 305, 487, left, bottom, right, top),
                Area = CadPlotArea.Window,
                Window = new DisplayBox(0, 0, 600, 600),
                FitToPaper = false,
                Centered = false,
                Landscape = landscape,
                UpsideDown = upsideDown,
                PaperUnits = 1,
                DrawingUnits = 1,
            };

            CadPlotPage page = CadPlotPage.Compute(document, document.ModelSpace, settings, DisplayBox.Empty);

            Assert.Equal(x, page.DrawingToSheet.X(10, 20), 9);
            Assert.Equal(y, page.DrawingToSheet.Y(10, 20), 9);
        }
    }
}
