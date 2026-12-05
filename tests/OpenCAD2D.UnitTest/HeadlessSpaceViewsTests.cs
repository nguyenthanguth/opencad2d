using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Headless (window-free) per-space views pinned against AutoCAD 2021 (<c>accoreconsole.exe</c>):
    /// separate console views for model space, each layout (restoring paper-space viewport 1 or fitting
    /// <see cref="CadSpace.PaperBounds"/> independently of entities drawn afterwards) and Block Editor spaces
    /// (fitting block extents instead of model space's <c>*Active</c> VPORT), <c>MVIEW</c> + <c>MSPACE</c> on an
    /// empty model space fitting <c>LIMMIN..LIMMAX</c>, and cross-space <c>-VIEW Restore</c> applying
    /// <see cref="CadSpace.PendingView"/> without a window.
    /// </summary>
    public sealed class HeadlessSpaceViewsTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Value(CadCommandSession session, string expression)
        {
            Run(session, expression);
            return session.History.Last();
        }

        private static double ViewSize(CadCommandSession session) =>
            Assert.IsType<double>(session.Editor.GetVariable("VIEWSIZE"));

        private static double[] ViewCenter(CadCommandSession session) =>
            Assert.IsType<double[]>(session.Editor.GetVariable("VIEWCTR"));

        private static void AssertCenter(double x, double y, CadCommandSession session)
        {
            double[] ctr = ViewCenter(session);
            Assert.Equal(x, ctr[0], 6);
            Assert.Equal(y, ctr[1], 6);
            Assert.Equal(0.0, ctr[2], 6);
        }

        [Fact]
        public void HeadlessLayoutView_AfterTilemode0_SeparatesSpaces_IsOrderIndependent_AndRestoresSavedViewportOne()
        {
            // AutoCAD 2021 (layout-mview.out): model ZOOM C 0,0 50 stays 50/(0,0,0) across TILEMODE 0 -> paper ZOOM
            // C 100,50 200 -> TILEMODE 1 -> TILEMODE 0. On Blank(), OpenCAD2D's PaperBounds is Layout.Limits (0,0)-(12,9)
            // fitted with CadView.ZoomTo's 5% margin (VIEWSIZE 10.0, VIEWCTR (6.0, 4.5, 0.0)), matching the window
            // (AutoCAD synthesizes an ANSI A 11x8.5 sheet with 0.25" margins and 1.058 factor -> 8.993, (5.25, 4.0, 0.0)).
            CadCommandSession session = Session(Blank());
            Assert.Null(session.View);

            Run(session, "ZOOM", "C", "0,0", "50");
            Assert.Equal(50.0, ViewSize(session), 6);
            AssertCenter(0.0, 0.0, session);

            Run(session, "TILEMODE", "0");
            Assert.Equal(10.0, ViewSize(session), 6);
            AssertCenter(6.0, 4.5, session);
            Assert.Equal("(6.0 4.5 0.0)", Value(session, "(getvar \"VIEWCTR\")"));

            Run(session, "ZOOM", "C", "100,50", "200");
            Assert.Equal(200.0, ViewSize(session), 6);
            AssertCenter(100.0, 50.0, session);

            Run(session, "TILEMODE", "1");
            Assert.Equal(50.0, ViewSize(session), 6);
            AssertCenter(0.0, 0.0, session);

            Run(session, "TILEMODE", "0");
            Assert.Equal(200.0, ViewSize(session), 6);
            AssertCenter(100.0, 50.0, session);

            // Undo across spaces restores each space's own view independently.
            Run(session, "U");
            Assert.True(session.Document.CurrentSpace.IsModel);
            Assert.Equal(50.0, ViewSize(session), 6);
            Run(session, "U");
            Assert.False(session.Document.CurrentSpace.IsModel);
            Assert.Equal(200.0, ViewSize(session), 6);
            Run(session, "U");
            Assert.Equal(10.0, ViewSize(session), 6);
            AssertCenter(6.0, 4.5, session);

            // Order independence (AutoCAD 2021 layout-order.out): drawing a large line before reading VIEWSIZE/VIEWCTR
            // must give the exact same initial paper view as reading before drawing.
            CadCommandSession readFirst = Session(Blank());
            Run(readFirst, "TILEMODE", "0");
            double sizeBefore = ViewSize(readFirst);
            double[] ctrBefore = ViewCenter(readFirst);
            Run(readFirst, "LINE", P(0, 0), P(1000, 500), Enter);
            Assert.Equal(sizeBefore, ViewSize(readFirst), 6);

            CadCommandSession drawFirst = Session(Blank());
            Run(drawFirst, "TILEMODE", "0");
            Run(drawFirst, "LINE", P(0, 0), P(1000, 500), Enter);
            Assert.Equal(sizeBefore, ViewSize(drawFirst), 6);
            AssertCenter(ctrBefore[0], ctrBefore[1], drawFirst);

            // Running MVIEW (or UCSICON) before the first read synthesizes viewport 1 via Layout.Initialize; the
            // layout's initial headless view must still match reading before MVIEW (10.0, not viewport 1's 9.9).
            CadCommandSession mviewFirst = Session(Blank());
            Run(mviewFirst, "TILEMODE", "0");
            Run(mviewFirst, "MVIEW", "10,10", "60,30");
            Assert.Equal(sizeBefore, ViewSize(mviewFirst), 6);
            AssertCenter(ctrBefore[0], ctrBefore[1], mviewFirst);

            CadCommandSession ucsiconFirst = Session(Blank());
            Run(ucsiconFirst, "TILEMODE", "0");
            Run(ucsiconFirst, "UCSICON", "OFF");
            Assert.Equal(sizeBefore, ViewSize(ucsiconFirst), 6);
            AssertCenter(ctrBefore[0], ctrBefore[1], ucsiconFirst);

            // Configured metric sheet (ISO A3 420x297, PaperBounds (-5,-5)-(415,292)): matches window ZoomTo (297 / 0.9 = 330).
            CadCommandSession metric = Session(CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf"));
            Run(metric, "TILEMODE", "0");
            Assert.Equal(330.0, ViewSize(metric), 6);
            AssertCenter(205.0, 143.5, metric);

            // Saved paper-space viewport 1 restores its saved ViewHeight and ViewCenter.
            var savedDb = new DxfDatabase("AC1027");
            DxfLayout layout1 = savedDb.Layouts.Single(l => l.LayoutName == "Layout1");
            DxfViewport sheet = layout1.Initialize();
            sheet.ViewCenter = new GeoPoint2(120.0, 80.0);
            sheet.ViewHeight = 250.0;
            CadCommandSession withSheet = Session(CadDocument.From(savedDb, "sheet.dxf"));
            Run(withSheet, "TILEMODE", "0");
            Assert.Equal(250.0, ViewSize(withSheet), 6);
            AssertCenter(120.0, 80.0, withSheet);
        }

        [Fact]
        public void HeadlessMviewAndMspace_OnEmptyModel_FitsModelLimits()
        {
            // AutoCAD 2021 (layout-mview.out & mview-limits.out): on an empty model space, MVIEW fits LIMMIN..LIMMAX
            // (centre (6.0, 4.5) on blank.dxf's 12x9 limits, (210.0, 148.5) on 420x297 limits). OpenCAD2D keeps its
            // 0%-margin MVIEW fit (9.0 / 297.0 / 1050.0; AutoCAD adds a 3-pixel console viewport border margin ->
            // 9.0 * 58/52 = 10.0385 on 12x9, 297.0 * 58/52 = 331.2692 on 420x297).
            CadCommandSession session = Session(Blank());
            Assert.Null(session.View);
            Run(session, "LIMITS", "0,0", "12,9");

            Run(session, "TILEMODE", "0");
            Run(session, "ZOOM", "C", "100,50", "200");
            Run(session, "MVIEW", "10,10", "60,30");
            Run(session, "MSPACE");
            Assert.NotNull(session.Document.ActiveViewport);

            Assert.Equal(9.0, ViewSize(session), 6);
            AssertCenter(6.0, 4.5, session);
            Assert.Equal("(6.0 4.5 0.0)", Value(session, "(getvar \"VIEWCTR\")"));

            Run(session, "PSPACE");
            Assert.Equal(200.0, ViewSize(session), 6);
            AssertCenter(100.0, 50.0, session);

            // Metric template limits (0,0)-(420,297): wide 50x20 viewport -> height 297, tall 20x50 -> height 1050.
            CadCommandSession metric = Session(CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf"));
            Run(metric, "TILEMODE", "0");
            Run(metric, "MVIEW", "10,10", "60,30");
            Run(metric, "MSPACE");
            Assert.Equal(297.0, ViewSize(metric), 6);
            AssertCenter(210.0, 148.5, metric);

            Run(metric, "PSPACE");
            Run(metric, "MVIEW", "70,10", "90,60");
            DxfViewport tall = All<DxfViewport>(metric.Document.CurrentSpace).Last(v => v.Number > 1);
            Assert.True(metric.Document.EnterViewport(tall.Handle));
            Assert.Equal(1050.0, ViewSize(metric), 6);
            AssertCenter(210.0, 148.5, metric);
        }

        [Fact]
        public void HeadlessBedit_UsesOwnExtentsView_NotModelActiveVport_AndRestoresPreviousSpaceViewOnBclose()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            var door = new DxfBlockTableRecord { Name = "DOOR" };
            db.BlockTable.Add(door);
            door.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 50, 0)));

            var far = new DxfBlockTableRecord { Name = "FARBLK" };
            db.BlockTable.Add(far);
            far.AppendEntity(new DxfLine(new GeoPoint3(500, 500, 0), new GeoPoint3(700, 600, 0)));

            var empty = new DxfBlockTableRecord { Name = "EMPTYBLK" };
            db.BlockTable.Add(empty);

            CadCommandSession session = Session(CadDocument.From(db, "bedit.dxf"));
            Assert.Null(session.View);

            Run(session, "ZOOM", "C", "0,0", "50");
            Assert.Equal(50.0, ViewSize(session), 6);
            AssertCenter(0.0, 0.0, session);

            // Entering BEDIT opens a block space (IsModel true, IsBlockEditor true) fitted to DOOR's extents
            // (0,0)-(100,50) rather than sharing Model's 50.0 or reading Model's *Active VPORT (10.0).
            Run(session, "-BEDIT", "DOOR");
            Assert.True(session.Document.CurrentSpace.IsModel);
            Assert.True(session.Document.CurrentSpace.IsBlockEditor);
            Assert.NotSame(session.Document.ModelSpace, session.Document.CurrentSpace);

            var expectedDoor = new CadView(942.0, 534.0);
            expectedDoor.ZoomTo(new DisplayBox(0.0, 0.0, 100.0, 50.0));
            Assert.Equal(expectedDoor.Height / expectedDoor.PixelsPerUnit, ViewSize(session), 6);
            AssertCenter(50.0, 25.0, session);

            Run(session, "ZOOM", "C", "10,20", "30");
            Assert.Equal(30.0, ViewSize(session), 6);
            AssertCenter(10.0, 20.0, session);

            // BCLOSE restores Model Space's view untouched (Discard answers the prompt after ZOOM's step inside BEDIT).
            Run(session, "BCLOSE", "D");
            Assert.Same(session.Document.ModelSpace, session.Document.CurrentSpace);
            Assert.Equal(50.0, ViewSize(session), 6);
            AssertCenter(0.0, 0.0, session);

            // Re-opening DOOR starts fresh fitted to DOOR's extents.
            Run(session, "-BEDIT", "DOOR");
            Assert.Equal(expectedDoor.Height / expectedDoor.PixelsPerUnit, ViewSize(session), 6);
            AssertCenter(50.0, 25.0, session);
            Run(session, "BCLOSE");

            // Block with offset geometry centres on its own extents.
            Run(session, "-BEDIT", "FARBLK");
            AssertCenter(600.0, 550.0, session);
            Run(session, "BCLOSE");

            // Empty block falls back to 10.0 about the origin headless.
            Run(session, "-BEDIT", "EMPTYBLK");
            Assert.Equal(10.0, ViewSize(session), 6);
            AssertCenter(0.0, 0.0, session);
            Run(session, "BCLOSE");

            // Entering BEDIT from Paper Space and zooming inside it keeps Paper Space's view intact on BCLOSE.
            Run(session, "TILEMODE", "0");
            Run(session, "ZOOM", "C", "100,50", "200");
            Run(session, "-BEDIT", "DOOR");
            Run(session, "ZOOM", "C", "5,5", "15");
            Run(session, "BCLOSE", "D");
            Assert.False(session.Document.CurrentSpace.IsModel);
            Assert.Equal(200.0, ViewSize(session), 6);
            AssertCenter(100.0, 50.0, session);
        }

        [Fact]
        public void HeadlessViewRestore_AcrossSpaces_SwitchesSpaceAndAppliesPendingView()
        {
            // AutoCAD 2021 (view-restore.out & mview-detail.out):
            // -VIEW R PV1 from Model -> CTAB=Layout1, TILEMODE=0, VIEWSIZE=200.0, VIEWCTR=(100.0 50.0 0.0)
            // -VIEW R L2V from Model -> CTAB=L2, TILEMODE=0, VIEWSIZE=80.0, VIEWCTR=(30.0 40.0 0.0)
            CadCommandSession session = Session(Blank());
            Assert.Null(session.View);

            Run(session, "ZOOM", "C", "0,0", "50");
            Run(session, "-VIEW", "S", "MV1");

            Run(session, "TILEMODE", "0");
            Run(session, "ZOOM", "C", "100,50", "200");
            Run(session, "-VIEW", "S", "PV1");
            // Move Layout1 away before restoring PV1 from Model Space.
            Run(session, "ZOOM", "C", "10,10", "40");

            Run(session, "-LAYOUT", "N", "L2");
            Run(session, "-LAYOUT", "S", "L2");
            Run(session, "ZOOM", "C", "30,40", "80");
            Run(session, "-VIEW", "S", "L2V");
            Run(session, "ZOOM", "C", "1,2", "15");

            Run(session, "TILEMODE", "1");
            Assert.Equal(50.0, ViewSize(session), 6);
            AssertCenter(0.0, 0.0, session);

            Run(session, "-VIEW", "R", "PV1");
            Assert.Equal("Layout1", session.Document.CurrentSpace.Name);
            Assert.Equal("0", Value(session, "(getvar \"TILEMODE\")"));
            Assert.Equal(200.0, ViewSize(session), 6);
            AssertCenter(100.0, 50.0, session);
            Assert.Null(session.Document.CurrentSpace.PendingView);

            // Restore a view belonging to another layout (L2) from Layout1.
            Run(session, "-VIEW", "R", "L2V");
            Assert.Equal("L2", session.Document.CurrentSpace.Name);
            Assert.Equal(80.0, ViewSize(session), 6);
            AssertCenter(30.0, 40.0, session);

            // Restore a model view from Paper Space via CadEditor.RestoreView (which switches to Model and sets
            // PendingView, whereas typed -VIEW R asks for a viewport on paper as AutoCAD 2021 does).
            Run(session, "TILEMODE", "1");
            Run(session, "ZOOM", "C", "5,5", "25");
            Run(session, "TILEMODE", "0");
            session.Editor.RestoreView("MV1");
            Assert.True(session.Document.CurrentSpace.IsModel);
            Assert.Equal("1", Value(session, "(getvar \"TILEMODE\")"));
            Assert.Equal(50.0, ViewSize(session), 6);
            AssertCenter(0.0, 0.0, session);

            // Restoring a paper view on a layout never visited in this session also applies PendingView on first read.
            DxfDatabase savedDb = DxfDatabase.Parse(session.Document.Database.ToText());
            CadCommandSession fresh = Session(CadDocument.From(savedDb, "fresh.dxf"));
            Assert.True(fresh.Document.CurrentSpace.IsModel);
            fresh.Editor.RestoreView("PV1");
            Assert.Equal("Layout1", fresh.Document.CurrentSpace.Name);
            Assert.Equal(200.0, ViewSize(fresh), 6);
            AssertCenter(100.0, 50.0, fresh);
        }
    }
}
