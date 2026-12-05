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

        [Fact]
        public void LayoutRename_CarriesHadSavedSheetViewFlagAcrossSpaceRebuildAndUndo()
        {
            // MVIEW synthesizes viewport 1 (ViewHeight 9.9), then -LAYOUT Rename rebuilds the CadSpace; the first
            // view read must still give PaperBounds' 10.0 (matching read-then-rename), not 9.9.
            CadCommandSession readFirst = Session(Blank());
            Run(readFirst, "TILEMODE", "0");
            double expectedSize = ViewSize(readFirst);
            double[] expectedCenter = ViewCenter(readFirst);
            Run(readFirst, "-LAYOUT", "R", "Layout1", "Sheet9");
            Assert.Equal(expectedSize, ViewSize(readFirst), 6);
            AssertCenter(expectedCenter[0], expectedCenter[1], readFirst);

            CadCommandSession mviewThenRename = Session(Blank());
            Run(mviewThenRename, "TILEMODE", "0");
            Run(mviewThenRename, "MVIEW", "10,10", "60,30");
            Run(mviewThenRename, "-LAYOUT", "R", "Layout1", "Sheet9");
            Assert.Equal(expectedSize, ViewSize(mviewThenRename), 6);
            AssertCenter(expectedCenter[0], expectedCenter[1], mviewThenRename);

            // Undoing the rename rebuilds Layout1 via Rebind; switching back to Layout1 must still read 10.0, not 9.9.
            CadCommandSession mviewRenameUndo = Session(Blank());
            Run(mviewRenameUndo, "TILEMODE", "0");
            Run(mviewRenameUndo, "MVIEW", "10,10", "60,30");
            Run(mviewRenameUndo, "-LAYOUT", "R", "Layout1", "Sheet9");
            Run(mviewRenameUndo, "U");
            Run(mviewRenameUndo, "TILEMODE", "0");
            Assert.Equal("Layout1", mviewRenameUndo.Document.CurrentSpace.Name);
            Assert.Equal(expectedSize, ViewSize(mviewRenameUndo), 6);
            AssertCenter(expectedCenter[0], expectedCenter[1], mviewRenameUndo);

            // A layout that genuinely carried a saved viewport 1 at open still honours it after -LAYOUT Rename.
            var savedDb = new DxfDatabase("AC1027");
            DxfLayout layout1 = savedDb.Layouts.Single(l => l.LayoutName == "Layout1");
            DxfViewport sheet = layout1.Initialize();
            sheet.ViewCenter = new GeoPoint2(120.0, 80.0);
            sheet.ViewHeight = 250.0;
            CadCommandSession savedThenRename = Session(CadDocument.From(savedDb, "saved-rename.dxf"));
            Run(savedThenRename, "TILEMODE", "0");
            Run(savedThenRename, "-LAYOUT", "R", "Layout1", "SheetSaved");
            Assert.Equal(250.0, ViewSize(savedThenRename), 6);
            AssertCenter(120.0, 80.0, savedThenRename);
        }

        [Fact]
        public void LayoutDeleteThenUndo_CarriesHadSavedSheetViewFlag()
        {
            // Measured in AutoCAD 2021 (probeA): -LAYOUT N L2, TILEMODE 0, MVIEW, -LAYOUT D Layout1, U,
            // switch to Layout1 keeps Layout1's initial view unchanged. In OpenCAD2D, Layout1 without a saved
            // viewport 1 at open must still read PaperBounds' 10.0 after delete+U, not MVIEW's synthesized 9.9.
            CadCommandSession readFirst = Session(Blank());
            Run(readFirst, "TILEMODE", "0");
            double expectedSize = ViewSize(readFirst);
            double[] expectedCenter = ViewCenter(readFirst);

            CadCommandSession session = Session(Blank());
            Run(session, "-LAYOUT", "N", "L2");
            Run(session, "TILEMODE", "0");
            Run(session, "MVIEW", "10,10", "60,30");
            Run(session, "-LAYOUT", "D", "Layout1");
            Run(session, "U");
            Run(session, "-LAYOUT", "S", "Layout1");
            Assert.Equal("Layout1", session.Document.CurrentSpace.Name);
            Assert.Equal(expectedSize, ViewSize(session), 6);
            AssertCenter(expectedCenter[0], expectedCenter[1], session);

            // Repeated REDO then U still preserves the flag.
            Run(session, "U");
            Run(session, "REDO");
            Run(session, "U");
            Run(session, "-LAYOUT", "S", "Layout1");
            Assert.Equal(expectedSize, ViewSize(session), 6);

            // A layout that genuinely carried a saved viewport 1 at open still honours it after delete+U.
            var savedDb = new DxfDatabase("AC1027");
            DxfLayout layout1 = savedDb.Layouts.Single(l => l.LayoutName == "Layout1");
            DxfViewport sheet = layout1.Initialize();
            sheet.ViewCenter = new GeoPoint2(120.0, 80.0);
            sheet.ViewHeight = 250.0;
            CadCommandSession saved = Session(CadDocument.From(savedDb, "saved-delete.dxf"));
            Run(saved, "-LAYOUT", "N", "L2");
            Run(saved, "TILEMODE", "0");
            Run(saved, "-LAYOUT", "D", "Layout1");
            Run(saved, "U");
            Run(saved, "-LAYOUT", "S", "Layout1");
            Assert.Equal(250.0, ViewSize(saved), 6);
            AssertCenter(120.0, 80.0, saved);
        }

        [Fact]
        public void HeadlessViewRestore_AcrossSpaces_RecordsOneUndoStepAndZoomPrevious()
        {
            // Measured in AutoCAD 2021 (view-restore-undo-zoomp.out, view-restore-cross-layout.out,
            // view-restore-redo-l2.out):
            // Model (50 @ 0,0) -> -VIEW R PV1 (Layout1 was 40 @ 10,10, PV1 is 200 @ 100,50):
            //   - ZOOM P returns Layout1 to 40 @ (10,10)
            //   - U undoes -VIEW in one step back to Model (50 @ 0,0) and restores Layout1 to 40 @ (10,10)
            //   - Second U (undoing TILEMODE 1) lands on Layout1 at 40 @ (10,10), not 200 @ (100,50)
            //   - A single REDO after one U returns to Layout1 at 200 @ (100,50); because switching spaces clears
            //     ZOOM Previous (as AutoCAD 2021 does in view-restore-undo-zoomp.out and view-restore-redo-l2.out),
            //     ZOOM P after U then REDO prints "No previous view saved." and stays at 200.
            CadCommandSession session = Session(Blank());
            Assert.Null(session.View);

            Run(session, "ZOOM", "C", "0,0", "50");
            Run(session, "TILEMODE", "0");
            Run(session, "ZOOM", "C", "100,50", "200");
            Run(session, "-VIEW", "S", "PV1");
            Run(session, "ZOOM", "C", "10,10", "40");
            Run(session, "TILEMODE", "1");

            Run(session, "-VIEW", "R", "PV1");
            Assert.Equal("Layout1", session.Document.CurrentSpace.Name);
            Assert.Equal("-VIEW", session.Document.NextUndo.Name);
            Assert.Equal(200.0, ViewSize(session), 6);
            AssertCenter(100.0, 50.0, session);

            // ZOOM P returns to Layout1's previous view (40 @ 10,10).
            Run(session, "ZOOM", "P");
            Assert.Equal("Layout1", session.Document.CurrentSpace.Name);
            Assert.Equal(40.0, ViewSize(session), 6);
            AssertCenter(10.0, 10.0, session);

            // U undoes ZOOM P (back to 200 @ 100,50), then one U undoes -VIEW back to Model (50 @ 0,0).
            Run(session, "U");
            Assert.Equal(200.0, ViewSize(session), 6);
            AssertCenter(100.0, 50.0, session);

            Run(session, "U");
            Assert.True(session.Document.CurrentSpace.IsModel);
            Assert.Equal(50.0, ViewSize(session), 6);
            AssertCenter(0.0, 0.0, session);

            // Second U undoes TILEMODE 1: Layout1 must be back at 40 @ (10,10), not 200 @ (100,50).
            Run(session, "U");
            Assert.Equal("Layout1", session.Document.CurrentSpace.Name);
            Assert.Equal(40.0, ViewSize(session), 6);
            AssertCenter(10.0, 10.0, session);

            // REDO x2 returns to Layout1 at 200 @ (100,50); the space change clears ZOOM Previous as AutoCAD 2021
            // does (view-restore-redo-l2.out), so ZOOM P prints "No previous view saved." and stays at 200 @ (100,50).
            Run(session, "REDO");
            Assert.True(session.Document.CurrentSpace.IsModel);
            Run(session, "REDO");
            Assert.Equal("Layout1", session.Document.CurrentSpace.Name);
            Assert.Equal(200.0, ViewSize(session), 6);
            AssertCenter(100.0, 50.0, session);

            Run(session, "ZOOM", "P");
            Assert.Equal("No previous view saved.", session.History.Last());
            Assert.Equal(200.0, ViewSize(session), 6);
            AssertCenter(100.0, 50.0, session);

            // Cross-layout restore (Layout1 -> L2): ZOOM P returns to L2's previous view, U returns to Layout1
            // and leaves L2 at its previous view.
            Run(session, "-LAYOUT", "N", "L2");
            Run(session, "-LAYOUT", "S", "L2");
            Run(session, "ZOOM", "C", "30,40", "80");
            Run(session, "-VIEW", "S", "L2V");
            Run(session, "ZOOM", "C", "1,2", "15");
            Run(session, "-LAYOUT", "S", "Layout1");

            Run(session, "-VIEW", "R", "L2V");
            Assert.Equal("L2", session.Document.CurrentSpace.Name);
            Assert.Equal(80.0, ViewSize(session), 6);
            AssertCenter(30.0, 40.0, session);

            Run(session, "ZOOM", "P");
            Assert.Equal(15.0, ViewSize(session), 6);
            AssertCenter(1.0, 2.0, session);

            Run(session, "U");
            Assert.Equal(80.0, ViewSize(session), 6);
            Run(session, "U");
            Assert.Equal("Layout1", session.Document.CurrentSpace.Name);
            Assert.Equal(200.0, ViewSize(session), 6);
            AssertCenter(100.0, 50.0, session);

            // Manually switching to L2 after undoing -VIEW R L2V shows L2's previous view (15 @ 1,2).
            Run(session, "-LAYOUT", "S", "L2");
            Assert.Equal(15.0, ViewSize(session), 6);
            AssertCenter(1.0, 2.0, session);

            // Cross-space -VIEW Restore with a layer snapshot undoes space, view and layer state in one step.
            var layeredDb = new DxfDatabase("AC1027");
            layeredDb.LayerTable.Add(new DxfLayerTableRecord { Name = "A", ColorIndex = 1 });
            CadCommandSession layered = Session(CadDocument.From(layeredDb, "layered-view.dxf"));
            Run(layered, "TILEMODE", "0");
            Run(layered, "ZOOM", "C", "100,50", "200");
            Run(layered, "-VIEW", "S", "PVL");
            Run(layered, "-VIEW", "E", "L", "PVL", "S");
            Run(layered, "ZOOM", "C", "10,10", "40");
            Run(layered, "TILEMODE", "1");
            CadLayerEditor.SetOn(layered.Document, "A", false);
            Assert.True(layered.Document.Database.LayerTable["A"].IsOff);

            Run(layered, "-VIEW", "R", "PVL");
            Assert.Equal("Layout1", layered.Document.CurrentSpace.Name);
            Assert.Equal(200.0, ViewSize(layered), 6);
            Assert.False(layered.Document.Database.LayerTable["A"].IsOff);

            Run(layered, "U");
            Assert.True(layered.Document.CurrentSpace.IsModel);
            Assert.True(layered.Document.Database.LayerTable["A"].IsOff);
            Run(layered, "TILEMODE", "0");
            Assert.Equal(40.0, ViewSize(layered), 6);
            AssertCenter(10.0, 10.0, layered);

            // An UNDO BEgin/End group that both switches space and edits the drawing returns to the starting space
            // on U and switches back on REDO, matching AutoCAD 2021 (undogroup.out: AFTER_U CTAB=Model, AFTER_REDO
            // CTAB=Layout1).
            CadCommandSession grouped = Session(Blank());
            Run(grouped, "UNDO", "BE");
            Run(grouped, "TILEMODE", "0");
            Run(grouped, "LINE", P(0, 0), P(5, 5), Enter);
            Run(grouped, "UNDO", "E");
            Assert.Equal("Layout1", grouped.Document.CurrentSpace.Name);

            Run(grouped, "U");
            Assert.True(grouped.Document.CurrentSpace.IsModel);

            Run(grouped, "REDO");
            Assert.Equal("Layout1", grouped.Document.CurrentSpace.Name);
        }

        [Fact]
        public void SpaceChange_ClearsZoomPreviousList_InHeadlessSession()
        {
            // Measured in AutoCAD 2021 (probeC, probeD, probeR2, zoomp): changing space clears paper-space and
            // floating-viewport ZOOM Previous lists (including U/REDO landing in a layout), and switching forward
            // into Model clears Model's list while U landing back in Model keeps Model's list; no-op switches,
            // MSPACE/PSPACE on the same layout, -LAYOUT Rename of the current layout, and BEDIT/BCLOSE keep the lists.
            CadCommandSession session = Session(Blank());
            Run(session, "-LAYOUT", "N", "L2");

            // Model -> Layout1 -> Model via TILEMODE clears Model's list.
            Run(session, "ZOOM", "C", "0,0", "50");
            Run(session, "ZOOM", "C", "10,10", "20");
            Run(session, "TILEMODE", "0");
            Run(session, "TILEMODE", "1");
            Run(session, "ZOOM", "P");
            Assert.Equal("No previous view saved.", session.History.Last());
            Assert.Equal(20.0, ViewSize(session), 6);

            // Model -> Layout1 -> Model via CTAB clears Model's list.
            Run(session, "ZOOM", "C", "0,0", "50");
            Run(session, "ZOOM", "C", "10,10", "20");
            Run(session, "CTAB", "Layout1");
            Run(session, "CTAB", "Model");
            Run(session, "ZOOM", "P");
            Assert.Equal("No previous view saved.", session.History.Last());

            // Layout1 -> Model -> Layout1 via TILEMODE clears Layout1's list.
            Run(session, "TILEMODE", "0");
            Run(session, "ZOOM", "C", "100,50", "200");
            Run(session, "ZOOM", "C", "10,10", "40");
            Run(session, "TILEMODE", "1");
            Run(session, "TILEMODE", "0");
            Run(session, "ZOOM", "P");
            Assert.Equal("No previous view saved.", session.History.Last());
            Assert.Equal(40.0, ViewSize(session), 6);

            // Layout1 -> Model -> U (back to Layout1) clears Layout1's list.
            Run(session, "ZOOM", "C", "100,50", "200");
            Run(session, "ZOOM", "C", "10,10", "40");
            Run(session, "TILEMODE", "1");
            Run(session, "U");
            Run(session, "ZOOM", "P");
            Assert.Equal("No previous view saved.", session.History.Last());

            // Layout1 -> L2 -> Layout1 via -LAYOUT Set clears Layout1's list.
            Run(session, "ZOOM", "C", "100,50", "200");
            Run(session, "ZOOM", "C", "10,10", "40");
            Run(session, "-LAYOUT", "S", "L2");
            Run(session, "-LAYOUT", "S", "Layout1");
            Run(session, "ZOOM", "P");
            Assert.Equal("No previous view saved.", session.History.Last());

            // No-op switch (same layout via TILEMODE 0, CTAB, -LAYOUT Set) keeps the list.
            Run(session, "ZOOM", "C", "100,50", "200");
            Run(session, "ZOOM", "C", "10,10", "40");
            Run(session, "TILEMODE", "0");
            Run(session, "CTAB", "Layout1");
            Run(session, "-LAYOUT", "S", "Layout1");
            Run(session, "ZOOM", "P");
            Assert.Equal(200.0, ViewSize(session), 6);

            // Floating viewport ZOOM Previous survives MSPACE/PSPACE on the same layout, but clears across tab switch.
            Run(session, "ZOOM", "C", "10,10", "40");
            Run(session, "MVIEW", "0,0", "10,10");
            Run(session, "MSPACE");
            Run(session, "ZOOM", "C", "5,5", "30");
            Run(session, "ZOOM", "C", "6,6", "12");
            Run(session, "PSPACE");
            Run(session, "ZOOM", "P");
            Assert.Equal(200.0, ViewSize(session), 6);
            Run(session, "MSPACE");
            Run(session, "ZOOM", "P");
            Assert.Equal(30.0, ViewSize(session), 6);

            Run(session, "ZOOM", "C", "6,6", "12");
            Run(session, "TILEMODE", "1");
            Run(session, "TILEMODE", "0");
            Run(session, "ZOOM", "P");
            Assert.Equal("No previous view saved.", session.History.Last());
            Assert.Equal(12.0, ViewSize(session), 6);

            // C9: Viewport -> TILEMODE 1 -> U (back to Layout1) clears viewport's list.
            Run(session, "ZOOM", "C", "5,5", "30");
            Run(session, "ZOOM", "C", "6,6", "12");
            Run(session, "TILEMODE", "1");
            Run(session, "U");
            Run(session, "ZOOM", "P");
            Assert.Equal("No previous view saved.", session.History.Last());
            Assert.Equal(12.0, ViewSize(session), 6);
            Run(session, "PSPACE");

            // Save PV1 on Layout1 for D2 below.
            Run(session, "ZOOM", "C", "100,50", "200");
            Run(session, "-VIEW", "S", "PV1");
            Run(session, "ZOOM", "C", "10,10", "40");

            // C3, D3, R1, D2: U landing back in Model keeps Model's ZOOM Previous list (measured in AutoCAD 2021).
            Run(session, "TILEMODE", "1");
            Run(session, "ZOOM", "C", "0,0", "50");
            Run(session, "ZOOM", "C", "10,10", "20");
            Run(session, "TILEMODE", "0");
            Run(session, "U");
            Run(session, "ZOOM", "P");
            Assert.Equal(50.0, ViewSize(session), 6);
            AssertCenter(0.0, 0.0, session);

            Run(session, "ZOOM", "C", "10,10", "20");
            Run(session, "CTAB", "Layout1");
            Run(session, "U");
            Run(session, "ZOOM", "P");
            Assert.Equal(50.0, ViewSize(session), 6);
            AssertCenter(0.0, 0.0, session);

            Run(session, "ZOOM", "C", "10,10", "20");
            Run(session, "-LAYOUT", "S", "Layout1");
            Run(session, "U");
            Run(session, "ZOOM", "P");
            Assert.Equal(50.0, ViewSize(session), 6);
            AssertCenter(0.0, 0.0, session);

            Run(session, "ZOOM", "C", "10,10", "20");
            Run(session, "-VIEW", "R", "PV1");
            Assert.Equal("Layout1", session.Document.CurrentSpace.Name);
            Run(session, "U");
            Assert.True(session.Document.CurrentSpace.IsModel);
            Run(session, "ZOOM", "P");
            Assert.Equal(50.0, ViewSize(session), 6);
            AssertCenter(0.0, 0.0, session);

            // R2: Model -> TILEMODE 0 -> TILEMODE 1 -> U -> REDO (lands in Model after forward TM1 cleared it) says none.
            Run(session, "ZOOM", "C", "10,10", "20");
            Run(session, "TILEMODE", "0");
            Run(session, "TILEMODE", "1");
            Run(session, "U");
            Run(session, "REDO");
            Run(session, "ZOOM", "P");
            Assert.Equal("No previous view saved.", session.History.Last());
            Assert.Equal(20.0, ViewSize(session), 6);

            // R3: -LAYOUT Rename of the current layout keeps both its paper ZOOM Previous list (200) and its
            // viewport's ZOOM Previous list (30), matching AutoCAD 2021 (probeR2).
            Run(session, "TILEMODE", "0");
            Run(session, "ZOOM", "C", "100,50", "200");
            Run(session, "ZOOM", "C", "10,10", "40");
            Run(session, "MSPACE");
            Run(session, "ZOOM", "C", "5,5", "30");
            Run(session, "ZOOM", "C", "6,6", "12");
            Run(session, "PSPACE");
            Run(session, "-LAYOUT", "R", "Layout1", "XX");
            Assert.Equal("XX", session.Document.CurrentSpace.Name);
            Assert.Equal(40.0, ViewSize(session), 6);
            Run(session, "ZOOM", "P");
            Assert.Equal(200.0, ViewSize(session), 6);
            AssertCenter(100.0, 50.0, session);
            Run(session, "MSPACE");
            Run(session, "ZOOM", "P");
            Assert.Equal(30.0, ViewSize(session), 6);
            AssertCenter(5.0, 5.0, session);
            Run(session, "PSPACE");

            // BEDIT / BCLOSE must not clear Model's or a layout's/viewport's ZOOM Previous lists.
            var blk = new DxfBlockTableRecord { Name = "B1" };
            session.Document.Database.BlockTable.Add(blk);
            blk.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));

            Run(session, "ZOOM", "C", "100,50", "200");
            Run(session, "ZOOM", "C", "10,10", "40");
            Run(session, "MSPACE");
            Run(session, "ZOOM", "C", "5,5", "30");
            Run(session, "ZOOM", "C", "6,6", "12");
            Run(session, "PSPACE");
            Run(session, "-BEDIT", "B1");
            Run(session, "BCLOSE");
            Run(session, "ZOOM", "P");
            Assert.Equal(200.0, ViewSize(session), 6);
            Run(session, "MSPACE");
            Run(session, "ZOOM", "P");
            Assert.Equal(30.0, ViewSize(session), 6);
            Run(session, "PSPACE");

            Run(session, "TILEMODE", "1");
            Run(session, "ZOOM", "C", "0,0", "50");
            Run(session, "ZOOM", "C", "10,10", "20");
            Run(session, "-BEDIT", "B1");
            Run(session, "BCLOSE");
            Run(session, "ZOOM", "P");
            Assert.Equal(50.0, ViewSize(session), 6);
        }

        [Fact]
        public void UndoOfEdit_TakeBack_AndBcloseDiscard_AfterMultipleSpaceSwitches_KeepZoomPreviousLists()
        {
            // Case A (CTAB x3 -> zooms -> LINE -> U -> ZOOM P): ReplaySettings must not clear paper ZOOM Previous.
            CadCommandSession ctab = Session(Blank());
            Run(ctab, "CTAB", "Layout1");
            Run(ctab, "CTAB", "Model");
            Run(ctab, "CTAB", "Layout1");
            Run(ctab, "ZOOM", "C", "100,50", "200");
            Run(ctab, "ZOOM", "C", "10,10", "40");
            Run(ctab, "LINE", P(0, 0), P(10, 10), Enter);
            Run(ctab, "U");
            Run(ctab, "ZOOM", "P");
            Assert.Equal(200.0, ViewSize(ctab), 6);
            AssertCenter(100.0, 50.0, ctab);

            // Case C (TILEMODE 0/1/0 -> zooms -> LINE -> U -> ZOOM P).
            CadCommandSession tm = Session(Blank());
            Run(tm, "TILEMODE", "0");
            Run(tm, "TILEMODE", "1");
            Run(tm, "TILEMODE", "0");
            Run(tm, "ZOOM", "C", "100,50", "200");
            Run(tm, "ZOOM", "C", "10,10", "40");
            Run(tm, "LINE", P(0, 0), P(10, 10), Enter);
            Run(tm, "U");
            Run(tm, "ZOOM", "P");
            Assert.Equal(200.0, ViewSize(tm), 6);
            AssertCenter(100.0, 50.0, tm);

            // Floating viewport list survives LINE + U after multiple space switches since the last kept drawing.
            CadCommandSession vp = Session(Blank());
            Run(vp, "TILEMODE", "0");
            Run(vp, "MVIEW", "0,0", "10,10");
            Run(vp, "CTAB", "Model");
            Run(vp, "CTAB", "Layout1");
            Run(vp, "CTAB", "Model");
            Run(vp, "CTAB", "Layout1");
            Run(vp, "MSPACE");
            Run(vp, "ZOOM", "C", "5,5", "30");
            Run(vp, "ZOOM", "C", "6,6", "12");
            Run(vp, "PSPACE");
            Run(vp, "LINE", P(0, 0), P(10, 10), Enter);
            Run(vp, "U");
            Run(vp, "MSPACE");
            Run(vp, "ZOOM", "P");
            Assert.Equal(30.0, ViewSize(vp), 6);
            AssertCenter(5.0, 5.0, vp);

            // TakeBack (cancelled group rolling back a real edit via Reload + ReplaySettings) keeps paper list.
            CadCommandSession rollback = Session(Blank());
            Run(rollback, "CTAB", "Layout1");
            Run(rollback, "CTAB", "Model");
            Run(rollback, "CTAB", "Layout1");
            Run(rollback, "ZOOM", "C", "100,50", "200");
            Run(rollback, "ZOOM", "C", "10,10", "40");
            rollback.Document.BeginGroup("ROLLBACK");
            rollback.Document.ApplyEdit(
                "LINE",
                new[] { new CadEditRecord(CadEditRecordKind.Added, null, "LINE", null, null) },
                s =>
                    s.Document.CurrentSpace.Block.AppendEntity(
                        new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 5, 0))
                    )
            );
            rollback.Document.CancelGroup();
            Run(rollback, "ZOOM", "P");
            Assert.Equal(200.0, ViewSize(rollback), 6);
            AssertCenter(100.0, 50.0, rollback);

            // BCLOSE Discard (Reload + ReplaySettings + Leave) after multiple space switches keeps paper list.
            CadCommandSession bclose = Session(Blank());
            var blk = new DxfBlockTableRecord { Name = "B1" };
            bclose.Document.Database.BlockTable.Add(blk);
            blk.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            Run(bclose, "CTAB", "Layout1");
            Run(bclose, "CTAB", "Model");
            Run(bclose, "CTAB", "Layout1");
            Run(bclose, "ZOOM", "C", "100,50", "200");
            Run(bclose, "ZOOM", "C", "10,10", "40");
            Run(bclose, "-BEDIT", "B1");
            Run(bclose, "LINE", P(0, 0), P(5, 5), Enter);
            Run(bclose, "BCLOSE", "D");
            Assert.Equal("Layout1", bclose.Document.CurrentSpace.Name);
            Run(bclose, "ZOOM", "P");
            Assert.Equal(200.0, ViewSize(bclose), 6);
            AssertCenter(100.0, 50.0, bclose);
        }

        [Fact]
        public void FailedBSaveAs_OfUnsavedNewBlock_KeepsZoomPreviousLists()
        {
            // From Model: a block EXISTING exists before BEDIT, is purged inside BEDIT of a brand-new unsaved block
            // NEWBLK, then BSAVEAS EXISTING fails after Discard restores EXISTING (hitting Leave with IsBlockEditor
            // already false). Model's ZOOM Previous list must survive.
            CadCommandSession modelSession = Session(Blank());
            modelSession.Document.Database.BlockTable.Add(new DxfBlockTableRecord { Name = "EXISTING" });
            Run(modelSession, "ZOOM", "C", "0,0", "50");
            Run(modelSession, "ZOOM", "C", "10,10", "20");
            Run(modelSession, "-BEDIT", "NEWBLK");
            Assert.NotNull(modelSession.Document.BlockEditor);
            Run(modelSession, "-PURGE", "B", "EXISTING", "N");
            CadEditResult failedModel = modelSession.Document.SaveBlockAs("EXISTING");
            Assert.False(failedModel.Succeeded);
            Assert.Null(modelSession.Document.BlockEditor);
            Assert.True(modelSession.Document.CurrentSpace.IsModel);
            Run(modelSession, "ZOOM", "P");
            Assert.Equal(50.0, ViewSize(modelSession), 6);
            AssertCenter(0.0, 0.0, modelSession);

            // From Layout1 (with a real edit before the zooms so ReplaySettings has no CTAB step): failed BSAVEAS
            // calls TakeBack (Rebind -> ModelSpace) and Leave (ModelSpace -> Layout1) with IsBlockEditor already false;
            // Layout1's paper ZOOM Previous list must still survive.
            CadCommandSession layoutSession = Session(Blank());
            layoutSession.Document.Database.BlockTable.Add(new DxfBlockTableRecord { Name = "EXISTING" });
            Run(layoutSession, "TILEMODE", "0");
            Run(layoutSession, "LINE", P(0, 0), P(1, 1), Enter);
            Run(layoutSession, "ZOOM", "C", "100,50", "200");
            Run(layoutSession, "ZOOM", "C", "10,10", "40");
            Run(layoutSession, "-BEDIT", "NEWBLK2");
            Assert.NotNull(layoutSession.Document.BlockEditor);
            Run(layoutSession, "-PURGE", "B", "EXISTING", "N");
            CadEditResult failedLayout = layoutSession.Document.SaveBlockAs("EXISTING");
            Assert.False(failedLayout.Succeeded);
            Assert.Null(layoutSession.Document.BlockEditor);
            Assert.Equal("Layout1", layoutSession.Document.CurrentSpace.Name);
            Run(layoutSession, "ZOOM", "P");
            Assert.Equal(200.0, ViewSize(layoutSession), 6);
            AssertCenter(100.0, 50.0, layoutSession);
        }

        [Fact]
        public void FitInitialView_ForLayout_ProducesSameViewForHeadlessAndWindow()
        {
            // 1. Saved paper-space viewport 1: both headless and window restore it.
            var savedDb = new DxfDatabase("AC1027");
            DxfLayout layout1 = savedDb.Layouts.Single(l => l.LayoutName == "Layout1");
            DxfViewport sheet = layout1.Initialize();
            sheet.ViewCenter = new GeoPoint2(120.0, 80.0);
            sheet.ViewHeight = 250.0;
            CadDocument savedDoc = CadDocument.From(savedDb, "saved.dxf");
            CadSpace savedSpace = savedDoc.Spaces.Single(s => s.Name == "Layout1");

            var headlessView = new CadView(CadZoom.ConsoleWidth, CadZoom.ConsoleHeight);
            var windowView = new CadView(CadZoom.ConsoleWidth, CadZoom.ConsoleHeight);
            CadZoom.FitInitialView(savedDoc, savedSpace, headlessView, headless: true);
            CadZoom.FitInitialView(savedDoc, savedSpace, windowView, headless: false);
            Assert.Equal(250.0, headlessView.Height / headlessView.PixelsPerUnit, 6);
            Assert.Equal(
                headlessView.Height / headlessView.PixelsPerUnit,
                windowView.Height / windowView.PixelsPerUnit,
                6
            );
            Assert.Equal(headlessView.CenterX, windowView.CenterX, 6);
            Assert.Equal(headlessView.CenterY, windowView.CenterY, 6);

            // 2. Unconfigured layout with an entity outside limits: both headless and window fit PaperBounds.
            var drawnDb = new DxfDatabase("AC1027");
            DxfLayout drawnLayout = drawnDb.Layouts.Single(l => l.LayoutName == "Layout1");
            drawnLayout.BlockTableRecord.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 500, 0)));
            CadDocument drawnDoc = CadDocument.From(drawnDb, "drawn.dxf");
            CadSpace drawnSpace = drawnDoc.Spaces.Single(s => s.Name == "Layout1");

            var headlessDrawn = new CadView(CadZoom.ConsoleWidth, CadZoom.ConsoleHeight);
            var windowDrawn = new CadView(CadZoom.ConsoleWidth, CadZoom.ConsoleHeight);
            CadZoom.FitInitialView(drawnDoc, drawnSpace, headlessDrawn, headless: true);
            CadZoom.FitInitialView(drawnDoc, drawnSpace, windowDrawn, headless: false);
            Assert.Equal(10.0, headlessDrawn.Height / headlessDrawn.PixelsPerUnit, 6);
            Assert.Equal(
                headlessDrawn.Height / headlessDrawn.PixelsPerUnit,
                windowDrawn.Height / windowDrawn.PixelsPerUnit,
                6
            );
            Assert.Equal(headlessDrawn.CenterX, windowDrawn.CenterX, 6);
            Assert.Equal(headlessDrawn.CenterY, windowDrawn.CenterY, 6);
        }
    }
}
