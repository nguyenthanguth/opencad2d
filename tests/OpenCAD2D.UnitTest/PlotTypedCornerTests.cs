using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A plot window's corner built of typed values with no text of its own (FROM, M2P, a point filter, the tooltip's two
    /// fields) is a paper point, as one typed is, in a layout worked through a viewport: AutoCAD 2021 takes a corner of 15,25
    /// built by FROM and one of 110,120 built by M2P as they are. A corner picked through the viewport is still taken to
    /// where it stands on the paper.
    /// </summary>
    public class PlotTypedCornerTests
    {
        // A viewport of 200 by 100 mm about the paper point (110, 60) at 1:1 about the model origin, worked through: a model
        // point (x, y) stands at the paper point (110 + x, 60 + y).
        private static CadPlotJob PlotWindowOf(Action<CadCommandSession> pick)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            DxfViewport frame = All<DxfViewport>(document.CurrentSpace).Last();
            frame.ViewHeight = 100;
            frame.ViewCenter = new GeoPoint2(0, 0);
            Assert.True(document.EnterViewport(frame.Handle));
            document.Regen();
            CadPlotJob job = null;
            int shown = 0;
            session.UiRequested += (sender, e) =>
            {
                job = e.Plot;
                e.Plot.PicksWindow = shown++ == 0;
                e.Handled = true;
            };

            pick(session);

            Assert.Equal(2, shown);
            return job;
        }

        private static void AssertWindow(CadPlotJob job, double minX, double minY, double maxX, double maxY)
        {
            Assert.Equal(CadPlotArea.Window, job.Settings.Area);
            Assert.Equal(minX, job.Settings.Window.MinX, 6);
            Assert.Equal(minY, job.Settings.Window.MinY, 6);
            Assert.Equal(maxX, job.Settings.Window.MaxX, 6);
            Assert.Equal(maxY, job.Settings.Window.MaxY, 6);
        }

        [Fact]
        public void CornersBuiltByFromAndM2pOfTypedPoints_ArePaperPoints()
        {
            CadPlotJob job = PlotWindowOf(session =>
                Run(session, "PLOT", "FROM", "5,5", "@10,20", "M2P", "100,100", "120,140")
            );

            AssertWindow(job, 15, 25, 110, 120);
        }

        [Fact]
        public void CornersBuiltByPointFiltersOfTypedPoints_ArePaperPoints()
        {
            CadPlotJob job = PlotWindowOf(session =>
                Run(session, "PLOT", ".X", "15,0", "0,25", ".Y", "0,120", "110,0")
            );

            AssertWindow(job, 15, 25, 110, 120);
        }

        [Fact]
        public void CornersOfTheTooltipsFields_ArePaperPoints_AndARelativeOneStandsFromTheCornerBefore()
        {
            CadPlotJob typed = PlotWindowOf(session =>
            {
                Run(session, "PLOT");
                Assert.True(session.FeedFields(new GeoPoint2(15, 25), false));
                Assert.True(session.FeedFields(new GeoPoint2(110, 120), true));
            });
            AssertWindow(typed, 15, 25, 110, 120);

            // The first corner picked at the model point (0, 0), at (110, 60) on the paper; the second typed 30,40 from it.
            CadPlotJob picked = PlotWindowOf(session =>
            {
                Run(session, "PLOT", P(0, 0));
                Assert.True(session.FeedFields(new GeoPoint2(30, 40), true));
            });
            AssertWindow(picked, 110, 60, 140, 100);
        }

        [Fact]
        public void ACornerBuiltByFromOfAPickedPoint_IsStillTakenToThePaper()
        {
            CadPlotJob job = PlotWindowOf(session =>
                Run(session, "PLOT", "FROM", P(0, 0), "@10,20", "M2P", P(20, 20), P(40, 40))
            );

            AssertWindow(job, 120, 80, 140, 90);
        }
    }
}
