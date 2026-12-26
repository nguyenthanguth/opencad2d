using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The paper image origin of a page setup (148, 149). The expected values are those of AutoCAD 2021: with an origin of
    /// (10, 15) on A4, a layout plot put (10, 20) at (20, 35), turned with the plot, and a window plot at (10, 20).
    /// </summary>
    public sealed class PaperImageOriginPlotTests
    {
        private static CadDocument WithOrigin(out CadSpace plan)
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
            return document;
        }

        private static CadPlotPage Page(CadDocument document, CadSpace plan, CadPlotSettings settings) =>
            CadPlotPage.Compute(document, plan, settings, DisplayBox.Empty);

        [Fact]
        public void ALayoutPlot_MovesByThePaperImageOrigin_TurnedWithThePlot()
        {
            CadDocument document = WithOrigin(out CadSpace plan);
            CadPlotSettings settings = CadPlotSettings.Read(document, plan);

            CadPlotPage page = Page(document, plan, settings);

            // The margins of 7.5 and 20 and the origin of (10, 15).
            Assert.Equal(17.5, page.DrawingToSheet.X(0, 0), 9);
            Assert.Equal(35.0, page.DrawingToSheet.Y(0, 0), 9);

            settings.UpsideDown = true;
            CadPlotPage turned = Page(document, plan, settings);
            settings.UpsideDown = false;
            CadPlotPage upright = Page(document, plan, settings);
            Assert.Equal(-10.0, upright.DrawingToSheet.X(0, 0) - 27.5, 9);
            Assert.True(turned.DrawingToSheet.X(10, 0) < turned.DrawingToSheet.X(0, 0));
        }

        [Fact]
        public void AWindowPlot_DoesNotMoveByThePaperImageOrigin()
        {
            CadDocument document = WithOrigin(out CadSpace plan);
            CadPlotSettings settings = CadPlotSettings.Read(document, plan);
            settings.Area = CadPlotArea.Window;
            settings.Window = new DisplayBox(0, 0, 100, 100);
            settings.FitToPaper = false;
            settings.Centered = false;
            settings.OffsetX = 0;
            settings.OffsetY = 0;

            CadPlotPage page = Page(document, plan, settings);

            Assert.Equal(7.5, page.DrawingToSheet.X(0, 0), 9);
            Assert.Equal(20.0, page.DrawingToSheet.Y(0, 0), 9);
        }

        [Fact]
        public void AnotherSheet_TakesNoneOfTheOrigin_AndApplyingItWritesZero()
        {
            CadDocument document = WithOrigin(out CadSpace plan);
            CadPlotSettings settings = CadPlotSettings.Read(document, plan);
            settings.Paper = CadPaper.Standard.First(p => p.Name == "ISO A4");

            CadPlotPage page = Page(document, plan, settings);
            Assert.True(settings.ApplyTo(document, plan).Succeeded);

            Assert.Equal(page.Printable.MinX, page.DrawingToSheet.X(0, 0), 9);
            Assert.Equal(default, CadPlotSettings.Read(document, plan).PaperImageOrigin);
        }

        [Fact]
        public void ApplyingTheSameSheet_KeepsTheOrigin()
        {
            CadDocument document = WithOrigin(out CadSpace plan);
            CadPlotSettings settings = CadPlotSettings.Read(document, plan);

            Assert.True(settings.ApplyTo(document, plan).Succeeded);

            Assert.Equal(10.0, CadPlotSettings.Read(document, plan).PaperImageOrigin.X, 9);
            Assert.Equal(15.0, CadPlotSettings.Read(document, plan).PaperImageOrigin.Y, 9);
        }
    }
}
