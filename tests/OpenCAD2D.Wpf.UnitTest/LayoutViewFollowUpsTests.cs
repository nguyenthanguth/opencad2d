using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Window-path (offscreen <see cref="MainViewModel"/>, no real window) tests for layout initial view parity with
    /// headless sessions and cross-space <c>-VIEW Restore</c> undo and <c>ZOOM Previous</c> via <c>ShowPendingView</c>.
    /// </summary>
    public sealed class LayoutViewFollowUpsTests
    {
        private static void Run(MainViewModel model, params string[] lines)
        {
            foreach (string line in lines)
            {
                model.Execute(line);
            }
        }

        private static double ViewSize(MainViewModel model) => model.View.Height / model.View.PixelsPerUnit;

        [Fact]
        public void WindowLayoutInitialView_RestoresSavedViewportOneAndMatchesHeadless_AcrossCanvasResize()
        {
            using (var folder = new TestFolder())
            {
                var db = new DxfDatabase("AC1027");
                DxfLayout layout1 = db.Layouts.Single(l => l.LayoutName == "Layout1");
                DxfViewport sheet = layout1.Initialize();
                sheet.ViewCenter = new GeoPoint2(120.0, 80.0);
                sheet.ViewHeight = 250.0;
                string path = folder.Write("saved-vp1.dxf", db);

                // Headless reference at the same pixel size (942 x 534).
                CadDocument headlessDoc = CadDocument.Open(path);
                var headless = new CadCommandSession(headlessDoc, CadCommandRegistry.CreateDefault());
                headless.Feed("TILEMODE");
                headless.Feed("0");
                double expectedSize = Assert.IsType<double>(headless.Editor.GetVariable("VIEWSIZE"));
                double[] expectedCenter = Assert.IsType<double[]>(headless.Editor.GetVariable("VIEWCTR"));

                // Window path through MainViewModel (offscreen, no real window).
                var model = new MainViewModel();
                model.SetCanvasSize(CadZoom.ConsoleWidth, CadZoom.ConsoleHeight);
                Assert.True(model.Open(path));
                model.SelectSpace(model.Document.Spaces.Single(s => s.Name == "Layout1"));

                Assert.Equal(250.0, ViewSize(model), 6);
                Assert.Equal(expectedSize, ViewSize(model), 6);
                Assert.Equal(expectedCenter[0], model.View.CenterX, 6);
                Assert.Equal(expectedCenter[1], model.View.CenterY, 6);

                // Resizing the canvas while FitPending is still true keeps the saved viewport 1 view.
                model.SetCanvasSize(1000.0, 600.0);
                Assert.Equal(250.0, ViewSize(model), 6);
                Assert.Equal(120.0, model.View.CenterX, 6);
                Assert.Equal(80.0, model.View.CenterY, 6);
            }
        }

        [Fact]
        public void WindowLayoutInitialView_WithoutSavedViewportOne_MatchesHeadlessPaperBounds_AndZoomExtentsStillFitsAll()
        {
            using (var folder = new TestFolder())
            {
                var db = new DxfDatabase("AC1027");
                DxfLayout layout1 = db.Layouts.Single(l => l.LayoutName == "Layout1");
                layout1.BlockTableRecord.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 500, 0)));
                string path = folder.Write("paper-outside.dxf", db);

                CadDocument headlessDoc = CadDocument.Open(path);
                var headless = new CadCommandSession(headlessDoc, CadCommandRegistry.CreateDefault());
                headless.Feed("TILEMODE");
                headless.Feed("0");
                double expectedSize = Assert.IsType<double>(headless.Editor.GetVariable("VIEWSIZE"));
                double[] expectedCenter = Assert.IsType<double[]>(headless.Editor.GetVariable("VIEWCTR"));

                var model = new MainViewModel();
                model.SetCanvasSize(CadZoom.ConsoleWidth, CadZoom.ConsoleHeight);
                Assert.True(model.Open(path));
                model.SelectSpace(model.Document.Spaces.Single(s => s.Name == "Layout1"));

                Assert.Equal(10.0, ViewSize(model), 6);
                Assert.Equal(expectedSize, ViewSize(model), 6);
                Assert.Equal(expectedCenter[0], model.View.CenterX, 6);
                Assert.Equal(expectedCenter[1], model.View.CenterY, 6);

                // Explicit ZoomExtents still fits the full 1000 x 500 line and survives SetCanvasSize.
                model.ZoomExtents();
                double extentsSize = ViewSize(model);
                Assert.True(extentsSize > 400.0);
                model.SetCanvasSize(1000.0, 600.0);
                Assert.True(ViewSize(model) > 400.0);
            }
        }

        [Fact]
        public void WindowViewRestore_AcrossSpaces_IsOneUndoStep_AndRecordsZoomPrevious()
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel();
                model.SetCanvasSize(CadZoom.ConsoleWidth, CadZoom.ConsoleHeight);
                Assert.True(model.Open(folder.Write("blank.dxf", new DxfDatabase("AC1027"))));

                Run(model, "ZOOM", "C", "0,0", "50");
                Assert.Equal(50.0, ViewSize(model), 6);

                Run(model, "TILEMODE", "0");
                Run(model, "ZOOM", "C", "100,50", "200");
                Run(model, "-VIEW", "S", "PV1");
                Run(model, "ZOOM", "C", "10,10", "40");
                Run(model, "TILEMODE", "1");
                Assert.True(model.Space.IsModel);
                Assert.Equal(50.0, ViewSize(model), 6);

                // Cross-space -VIEW Restore from Model -> Layout1.
                Run(model, "-VIEW", "R", "PV1");
                Assert.Equal("Layout1", model.Space.Name);
                Assert.Equal("-VIEW", model.Document.NextUndo.Name);
                Assert.Null(model.Space.PendingView);
                Assert.Equal(200.0, ViewSize(model), 6);
                Assert.Equal(100.0, model.View.CenterX, 6);
                Assert.Equal(50.0, model.View.CenterY, 6);

                // ZOOM P returns to Layout1's previous view (40 @ 10,10).
                Run(model, "ZOOM", "P");
                Assert.Equal("Layout1", model.Space.Name);
                Assert.Equal(40.0, ViewSize(model), 6);
                Assert.Equal(10.0, model.View.CenterX, 6);
                Assert.Equal(10.0, model.View.CenterY, 6);

                // U undoes ZOOM P (back to 200 @ 100,50).
                Run(model, "U");
                Assert.Equal(200.0, ViewSize(model), 6);
                Assert.Equal(100.0, model.View.CenterX, 6);
                Assert.Equal(50.0, model.View.CenterY, 6);

                // One U undoes -VIEW back to Model (50 @ 0,0) and puts Layout1 back at 40 @ 10,10.
                Run(model, "U");
                Assert.True(model.Space.IsModel);
                Assert.Equal(50.0, ViewSize(model), 6);
                Assert.Equal(0.0, model.View.CenterX, 6);
                Assert.Equal(0.0, model.View.CenterY, 6);

                // Second U undoes TILEMODE 1: Layout1 is at 40 @ (10,10), not 200 @ (100,50).
                Run(model, "U");
                Assert.Equal("Layout1", model.Space.Name);
                Assert.Equal(40.0, ViewSize(model), 6);
                Assert.Equal(10.0, model.View.CenterX, 6);
                Assert.Equal(10.0, model.View.CenterY, 6);

                // REDO x2 returns to Layout1 at 200 @ (100,50); the space change clears ZOOM Previous as AutoCAD 2021
                // does (view-restore-redo-l2.out), so ZOOM P prints "No previous view saved." and stays at 200 @ (100,50).
                Run(model, "REDO");
                Assert.True(model.Space.IsModel);
                Run(model, "REDO");
                Assert.Equal("Layout1", model.Space.Name);
                Assert.Equal(200.0, ViewSize(model), 6);
                Assert.Equal(100.0, model.View.CenterX, 6);
                Assert.Equal(50.0, model.View.CenterY, 6);

                Run(model, "ZOOM", "P");
                Assert.Equal("No previous view saved.", model.Session.History.Last());
                Assert.Equal(200.0, ViewSize(model), 6);
                Assert.Equal(100.0, model.View.CenterX, 6);
                Assert.Equal(50.0, model.View.CenterY, 6);

                // Cross-layout restore (Layout1 -> L2) through ShowPendingView: ZOOM P and U restore L2's previous view.
                Run(model, "-LAYOUT", "N", "L2");
                Run(model, "-LAYOUT", "S", "L2");
                Run(model, "ZOOM", "C", "30,40", "80");
                Run(model, "-VIEW", "S", "L2V");
                Run(model, "ZOOM", "C", "1,2", "15");
                Run(model, "-LAYOUT", "S", "Layout1");

                Run(model, "-VIEW", "R", "L2V");
                Assert.Equal("L2", model.Space.Name);
                Assert.Equal(80.0, ViewSize(model), 6);
                Assert.Equal(30.0, model.View.CenterX, 6);
                Assert.Equal(40.0, model.View.CenterY, 6);

                Run(model, "ZOOM", "P");
                Assert.Equal(15.0, ViewSize(model), 6);
                Assert.Equal(1.0, model.View.CenterX, 6);
                Assert.Equal(2.0, model.View.CenterY, 6);

                Run(model, "U");
                Assert.Equal(80.0, ViewSize(model), 6);
                Run(model, "U");
                Assert.Equal("Layout1", model.Space.Name);
                Assert.Equal(200.0, ViewSize(model), 6);
                Run(model, "-LAYOUT", "S", "L2");
                Assert.Equal(15.0, ViewSize(model), 6);
                Assert.Equal(1.0, model.View.CenterX, 6);
                Assert.Equal(2.0, model.View.CenterY, 6);
            }
        }

        [Fact]
        public void WindowSpaceChange_ClearsZoomPreviousList()
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel();
                model.SetCanvasSize(CadZoom.ConsoleWidth, CadZoom.ConsoleHeight);
                Assert.True(model.Open(folder.Write("blank.dxf", new DxfDatabase("AC1027"))));
                Run(model, "-LAYOUT", "N", "L2");

                // Model -> Layout1 (via tab SelectSpace) -> Model clears Model's ZOOM Previous list.
                Run(model, "ZOOM", "C", "0,0", "50");
                Run(model, "ZOOM", "C", "10,10", "20");
                CadSpace layout1 = model.Document.Spaces.Single(s => s.Name == "Layout1");
                CadSpace layout2 = model.Document.Spaces.Single(s => s.Name == "L2");
                model.SelectSpace(layout1);
                model.SelectSpace(model.Document.ModelSpace);
                Run(model, "ZOOM", "P");
                Assert.Equal("No previous view saved.", model.Session.History.Last());
                Assert.Equal(20.0, ViewSize(model), 6);

                // Layout1 -> L2 -> Layout1 via tab SelectSpace clears Layout1's ZOOM Previous list.
                model.SelectSpace(layout1);
                Run(model, "ZOOM", "C", "100,50", "200");
                Run(model, "ZOOM", "C", "10,10", "40");
                model.SelectSpace(layout2);
                model.SelectSpace(layout1);
                Run(model, "ZOOM", "P");
                Assert.Equal("No previous view saved.", model.Session.History.Last());
                Assert.Equal(40.0, ViewSize(model), 6);

                // No-op SelectSpace to the current layout keeps ZOOM Previous.
                Run(model, "ZOOM", "C", "100,50", "200");
                Run(model, "ZOOM", "C", "10,10", "40");
                model.SelectSpace(layout1);
                Run(model, "ZOOM", "P");
                Assert.Equal(200.0, ViewSize(model), 6);

                // C5 (window): Layout1 -> SelectSpace(Model) -> U (lands in Layout1) clears Layout1's list.
                Run(model, "ZOOM", "C", "10,10", "40");
                model.SelectSpace(model.Document.ModelSpace);
                Run(model, "U");
                Assert.Equal("Layout1", model.Space.Name);
                Run(model, "ZOOM", "P");
                Assert.Equal("No previous view saved.", model.Session.History.Last());
                Assert.Equal(40.0, ViewSize(model), 6);

                // Save PV1 on Layout1 for D2 below.
                Run(model, "ZOOM", "C", "100,50", "200");
                Run(model, "-VIEW", "S", "PV1");
                Run(model, "ZOOM", "C", "10,10", "40");

                // C3, D3, D2 (window): U landing back in Model keeps Model's ZOOM Previous list.
                model.SelectSpace(model.Document.ModelSpace);
                Run(model, "ZOOM", "C", "0,0", "50");
                Run(model, "ZOOM", "C", "10,10", "20");
                Run(model, "TILEMODE", "0");
                Run(model, "U");
                Assert.True(model.Space.IsModel);
                Run(model, "ZOOM", "P");
                Assert.Equal(50.0, ViewSize(model), 6);
                Assert.Equal(0.0, model.View.CenterX, 6);
                Assert.Equal(0.0, model.View.CenterY, 6);

                Run(model, "ZOOM", "C", "10,10", "20");
                Run(model, "CTAB", "Layout1");
                Run(model, "U");
                Assert.True(model.Space.IsModel);
                Run(model, "ZOOM", "P");
                Assert.Equal(50.0, ViewSize(model), 6);

                Run(model, "ZOOM", "C", "10,10", "20");
                Run(model, "-VIEW", "R", "PV1");
                Assert.Equal("Layout1", model.Space.Name);
                Run(model, "U");
                Assert.True(model.Space.IsModel);
                Run(model, "ZOOM", "P");
                Assert.Equal(50.0, ViewSize(model), 6);

                // R3 (window): -LAYOUT Rename of the current layout keeps its paper view and paper ZOOM Previous list.
                model.SelectSpace(layout1);
                Run(model, "ZOOM", "C", "100,50", "200");
                Run(model, "ZOOM", "C", "10,10", "40");
                Run(model, "-LAYOUT", "R", "Layout1", "XX");
                Assert.Equal("XX", model.Space.Name);
                Assert.Equal(40.0, ViewSize(model), 6);
                Run(model, "ZOOM", "P");
                Assert.Equal(200.0, ViewSize(model), 6);
                Assert.Equal(100.0, model.View.CenterX, 6);
                Assert.Equal(50.0, model.View.CenterY, 6);
            }
        }
    }
}
