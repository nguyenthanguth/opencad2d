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
            // C 100,50 200 -> TILEMODE 1 -> TILEMODE 0. On an unconfigured imperial layout (Blank()), AutoCAD
            // synthesizes an ANSI A / Letter 11x8.5 sheet with 0.25" margins (-0.25,-0.25)-(10.75,8.25) and fits it
            // with factor 1.058 -> VIEWSIZE = 8.5 * 1.058 = 8.993, VIEWCTR = (5.25, 4.0, 0.0).
            CadCommandSession session = Session(Blank());
            Assert.Null(session.View);

            Run(session, "ZOOM", "C", "0,0", "50");
            Assert.Equal(50.0, ViewSize(session), 6);
            AssertCenter(0.0, 0.0, session);

            Run(session, "TILEMODE", "0");
            Assert.Equal(8.993, ViewSize(session), 6);
            AssertCenter(5.25, 4.0, session);
            Assert.Equal("(5.25 4.0 0.0)", Value(session, "(getvar \"VIEWCTR\")"));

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
            Assert.Equal(8.993, ViewSize(session), 6);
            AssertCenter(5.25, 4.0, session);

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
            // layout's initial headless view must still match reading before MVIEW (8.993, not viewport 1's 9.9).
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

            // Configured metric sheet (ISO A3 420x297, PaperBounds (-5,-5)-(415,292)): AutoCAD 1.058 factor (297 * 1.058 = 314.226).
            CadCommandSession metric = Session(CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf"));
            Run(metric, "TILEMODE", "0");
            Assert.Equal(314.226, ViewSize(metric), 6);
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
            // view read must still give AutoCAD's default sheet fit (8.993, matching read-then-rename), not 9.9.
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

            // Undoing the rename rebuilds Layout1 via Rebind; switching back to Layout1 must still read 8.993, not 9.9.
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
        public void HeadlessViewRestore_AcrossSpaces_RecordsOneUndoStepAndZoomPrevious()
        {
            // Measured in AutoCAD 2021 (view-restore-undo-zoomp.out, view-restore-cross-layout.out,
            // view-restore-redo-l2.out):
            // Model (50 @ 0,0) -> -VIEW R PV1 (Layout1 was 40 @ 10,10, PV1 is 200 @ 100,50):
            //   - ZOOM P returns Layout1 to 40 @ (10,10)
            //   - U undoes -VIEW in one step back to Model (50 @ 0,0) and restores Layout1 to 40 @ (10,10)
            //   - Second U (undoing TILEMODE 1) lands on Layout1 at 40 @ (10,10), not 200 @ (100,50)
            //   - A single REDO after one U returns to Layout1 at 200 @ (100,50) (AutoCAD's REDO only redoes one
            //     step and clears paper-space ZOOM Previous on space switch, so ZOOM P prints "No previous view
            //     saved." and stays at 200; OpenCAD2D's multi-step REDO and per-space ViewHistory are pinned below).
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

            // OpenCAD2D's own multi-step REDO and preserved per-space ViewHistory: REDO x2 returns to Layout1 at
            // 200 @ (100,50) and restores 40 @ (10,10) onto Layout1's ZOOM Previous list. AutoCAD 2021 differs: its
            // REDO redoes only one step ("REDO must immediately follow the U or UNDO command." on the second REDO),
            // and after one U then REDO of -VIEW R PV1, ZOOM P prints "No previous view saved." and stays at 200
            // (view-restore-undo-zoomp.out, view-restore-redo-l2.out).
            Run(session, "REDO");
            Assert.True(session.Document.CurrentSpace.IsModel);
            Run(session, "REDO");
            Assert.Equal("Layout1", session.Document.CurrentSpace.Name);
            Assert.Equal(200.0, ViewSize(session), 6);
            AssertCenter(100.0, 50.0, session);

            Run(session, "ZOOM", "P");
            Assert.Equal(40.0, ViewSize(session), 6);
            AssertCenter(10.0, 10.0, session);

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
            Assert.Equal(40.0, ViewSize(session), 6);
            AssertCenter(10.0, 10.0, session);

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

            // 2. Unconfigured layout with an entity outside limits: both headless and window fit the default sheet.
            var drawnDb = new DxfDatabase("AC1027");
            DxfLayout drawnLayout = drawnDb.Layouts.Single(l => l.LayoutName == "Layout1");
            drawnLayout.BlockTableRecord.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 500, 0)));
            CadDocument drawnDoc = CadDocument.From(drawnDb, "drawn.dxf");
            CadSpace drawnSpace = drawnDoc.Spaces.Single(s => s.Name == "Layout1");

            var headlessDrawn = new CadView(CadZoom.ConsoleWidth, CadZoom.ConsoleHeight);
            var windowDrawn = new CadView(CadZoom.ConsoleWidth, CadZoom.ConsoleHeight);
            CadZoom.FitInitialView(drawnDoc, drawnSpace, headlessDrawn, headless: true);
            CadZoom.FitInitialView(drawnDoc, drawnSpace, windowDrawn, headless: false);
            Assert.Equal(8.993, headlessDrawn.Height / headlessDrawn.PixelsPerUnit, 6);
            Assert.Equal(
                headlessDrawn.Height / headlessDrawn.PixelsPerUnit,
                windowDrawn.Height / windowDrawn.PixelsPerUnit,
                6
            );
            Assert.Equal(5.25, headlessDrawn.CenterX, 6);
            Assert.Equal(4.0, headlessDrawn.CenterY, 6);
            Assert.Equal(headlessDrawn.CenterX, windowDrawn.CenterX, 6);
            Assert.Equal(headlessDrawn.CenterY, windowDrawn.CenterY, 6);
        }

        [Fact]
        public void FitLayoutInitialView_FollowsAutoCadSheetAndAspectRule_AcrossTemplatesSetupsAndScreenSizes()
        {
            // 1. Imperial template (unconfigured Layout1, $MEASUREMENT = 0): Letter 11x8.5 with 0.25" margins.
            //    Wide 942x534 (height-limited) -> 8.5 * 1.058 = 8.993 at (5.25, 4.0).
            //    Narrow 500x800 (width-limited, aspect 0.625) -> (11.0 / 0.625) * 1.058 = 18.6208 at (5.25, 4.0).
            CadDocument imperialDoc = CadDocument.From(CadTemplate.CreateImperial(), "imperial.dxf");
            CadSpace imperialLayout = imperialDoc.Spaces.Single(s => s.Name == "Layout1");

            var impWide = new CadView(CadZoom.ConsoleWidth, CadZoom.ConsoleHeight);
            CadZoom.FitLayoutInitialView(imperialLayout, impWide);
            Assert.Equal(8.993, impWide.Height / impWide.PixelsPerUnit, 6);
            Assert.Equal(5.25, impWide.CenterX, 6);
            Assert.Equal(4.0, impWide.CenterY, 6);

            var impNarrow = new CadView(500.0, 800.0);
            CadZoom.FitLayoutInitialView(imperialLayout, impNarrow);
            Assert.Equal(11.0 / (500.0 / 800.0) * 1.058, impNarrow.Height / impNarrow.PixelsPerUnit, 6);
            Assert.Equal(5.25, impNarrow.CenterX, 6);
            Assert.Equal(4.0, impNarrow.CenterY, 6);

            // 2. Unconfigured metric ($MEASUREMENT = 1, PlotPaperSize = 0x0): ISO A4 297x210 with 20/7.5 mm margins
            //    -> (-20,-7.5)-(277,202.5), height 210 * 1.058 = 222.18 at (128.5, 97.5) (AutoCAD acadiso.dwt).
            var metricUnconfDb = new DxfDatabase("AC1027");
            metricUnconfDb.SetHeader("$MEASUREMENT", new DxfTypedValue(70, "1"));
            CadDocument metricUnconfDoc = CadDocument.From(metricUnconfDb, "metric-unconf.dxf");
            CadSpace metricUnconfLayout = metricUnconfDoc.Spaces.Single(s => s.Name == "Layout1");

            var metUnconfView = new CadView(CadZoom.ConsoleWidth, CadZoom.ConsoleHeight);
            CadZoom.FitLayoutInitialView(metricUnconfLayout, metUnconfView);
            Assert.Equal(222.18, metUnconfView.Height / metUnconfView.PixelsPerUnit, 6);
            Assert.Equal(128.5, metUnconfView.CenterX, 6);
            Assert.Equal(97.5, metUnconfView.CenterY, 6);

            // 3. Configured ISO A3 landscape (CadTemplate.CreateMetric: 420x297 mm, 5 mm margins) at two SCREENSIZE values.
            CadDocument a3Doc = CadDocument.From(CadTemplate.CreateMetric(), "a3.dxf");
            CadSpace a3Layout = a3Doc.Spaces.Single(s => s.Name == "Layout1");

            var a3Wide = new CadView(CadZoom.ConsoleWidth, CadZoom.ConsoleHeight);
            CadZoom.FitLayoutInitialView(a3Layout, a3Wide);
            Assert.Equal(297.0 * 1.058, a3Wide.Height / a3Wide.PixelsPerUnit, 6);
            Assert.Equal(205.0, a3Wide.CenterX, 6);
            Assert.Equal(143.5, a3Wide.CenterY, 6);

            var a3Narrow = new CadView(500.0, 800.0);
            CadZoom.FitLayoutInitialView(a3Layout, a3Narrow);
            Assert.Equal(420.0 / (500.0 / 800.0) * 1.058, a3Narrow.Height / a3Narrow.PixelsPerUnit, 6);
            Assert.Equal(205.0, a3Narrow.CenterX, 6);
            Assert.Equal(143.5, a3Narrow.CenterY, 6);

            // 4. Configured ISO A3 portrait (297x420 mm, 5 mm margins) -> 420 * 1.058 = 444.36 at (143.5, 205.0).
            var a3PortDb = new DxfDatabase("AC1027");
            DxfLayout a3Port = a3PortDb.Layouts.Single(l => l.LayoutName == "Layout1");
            a3Port.CanonicalMediaName = "ISO_A3_(297.00_x_420.00_MM)";
            a3Port.PlotPaperMargins = new DxfExtents2d(new GeoPoint2(5.0, 5.0), new GeoPoint2(5.0, 5.0));
            a3Port.PlotPaperUnits = DxfPlotPaperUnit.Millimeters;
            CadDocument a3PortDoc = CadDocument.From(a3PortDb, "a3-port.dxf");
            var a3PortView = new CadView(CadZoom.ConsoleWidth, CadZoom.ConsoleHeight);
            CadZoom.FitLayoutInitialView(a3PortDoc.Spaces.Single(s => s.Name == "Layout1"), a3PortView);
            Assert.Equal(420.0 * 1.058, a3PortView.Height / a3PortView.PixelsPerUnit, 6);
            Assert.Equal(143.5, a3PortView.CenterX, 6);
            Assert.Equal(205.0, a3PortView.CenterY, 6);

            // 5. Configured Letter landscape (zero margins, rot=90) and Letter portrait (zero margins, rot=0),
            //    matching AutoCAD 2021 Microsoft Print to PDF (8.993 @ (5.5, 4.25) and 11.638 @ (4.25, 5.5)).
            var letterDb = new DxfDatabase("AC1027");
            DxfLayout letter = letterDb.Layouts.Single(l => l.LayoutName == "Layout1");
            letter.CanonicalMediaName = "ANSI_A_(215.90_x_279.40_MM)";
            letter.PlotPaperMargins = new DxfExtents2d(new GeoPoint2(0.0, 0.0), new GeoPoint2(0.0, 0.0));
            letter.PlotPaperUnits = DxfPlotPaperUnit.Inches;
            letter.PlotRotation = DxfPlotRotation.Degrees090;
            CadDocument letterLandDoc = CadDocument.From(letterDb, "letter-land.dxf");
            var letterLandView = new CadView(CadZoom.ConsoleWidth, CadZoom.ConsoleHeight);
            CadZoom.FitLayoutInitialView(letterLandDoc.Spaces.Single(s => s.Name == "Layout1"), letterLandView);
            Assert.Equal(8.5 * 1.058, letterLandView.Height / letterLandView.PixelsPerUnit, 6);
            Assert.Equal(5.5, letterLandView.CenterX, 6);
            Assert.Equal(4.25, letterLandView.CenterY, 6);

            var letterPortDb = new DxfDatabase("AC1027");
            DxfLayout letterPort = letterPortDb.Layouts.Single(l => l.LayoutName == "Layout1");
            letterPort.CanonicalMediaName = "ANSI_A_(215.90_x_279.40_MM)";
            letterPort.PlotPaperMargins = new DxfExtents2d(new GeoPoint2(0.0, 0.0), new GeoPoint2(0.0, 0.0));
            letterPort.PlotPaperUnits = DxfPlotPaperUnit.Inches;
            letterPort.PlotRotation = DxfPlotRotation.Degrees000;
            CadDocument letterPortDoc = CadDocument.From(letterPortDb, "letter-port.dxf");
            var letterPortView = new CadView(CadZoom.ConsoleWidth, CadZoom.ConsoleHeight);
            CadZoom.FitLayoutInitialView(letterPortDoc.Spaces.Single(s => s.Name == "Layout1"), letterPortView);
            Assert.Equal(11.0 * 1.058, letterPortView.Height / letterPortView.PixelsPerUnit, 6);
            Assert.Equal(4.25, letterPortView.CenterX, 6);
            Assert.Equal(5.5, letterPortView.CenterY, 6);

            // 6. Wide sheet (235x105 mm, aspect 2.238 > 942/534 = 1.764) is width-limited on 942x534 with 1.058 factor.
            var wideDb = new DxfDatabase("AC1027");
            DxfLayout wideLayout = wideDb.Layouts.Single(l => l.LayoutName == "Layout1");
            wideLayout.CanonicalMediaName = "Wide_(235.00_x_105.00_MM)";
            wideLayout.PlotPaperMargins = new DxfExtents2d(new GeoPoint2(0.0, 0.0), new GeoPoint2(0.0, 0.0));
            wideLayout.PlotPaperUnits = DxfPlotPaperUnit.Millimeters;
            CadDocument wideDoc = CadDocument.From(wideDb, "wide.dxf");
            var wideView = new CadView(CadZoom.ConsoleWidth, CadZoom.ConsoleHeight);
            CadZoom.FitLayoutInitialView(wideDoc.Spaces.Single(s => s.Name == "Layout1"), wideView);
            double expectedWideHeight = 235.0 / (CadZoom.ConsoleWidth / CadZoom.ConsoleHeight) * 1.058;
            Assert.Equal(expectedWideHeight, wideView.Height / wideView.PixelsPerUnit, 6);
            Assert.Equal(117.5, wideView.CenterX, 6);
            Assert.Equal(52.5, wideView.CenterY, 6);

            // 7. Asymmetric margins + PlotOrigin centre on the full paper sheet (not printable area), matching AutoCAD.
            var offsetDb = new DxfDatabase("AC1027");
            DxfLayout offsetLayout = offsetDb.Layouts.Single(l => l.LayoutName == "Layout1");
            offsetLayout.CanonicalMediaName = "ISO_A3_(420.00_x_297.00_MM)";
            offsetLayout.PlotPaperMargins = new DxfExtents2d(new GeoPoint2(10.0, 20.0), new GeoPoint2(30.0, 40.0));
            offsetLayout.PlotOrigin = new GeoPoint2(15.0, 5.0);
            offsetLayout.PlotPaperUnits = DxfPlotPaperUnit.Millimeters;
            CadDocument offsetDoc = CadDocument.From(offsetDb, "offset.dxf");
            var offsetView = new CadView(CadZoom.ConsoleWidth, CadZoom.ConsoleHeight);
            CadZoom.FitLayoutInitialView(offsetDoc.Spaces.Single(s => s.Name == "Layout1"), offsetView);
            // PaperBounds = (-25, -25) .. (395, 272) -> centre (185.0, 123.5), height 297 * 1.058 = 314.226.
            Assert.Equal(297.0 * 1.058, offsetView.Height / offsetView.PixelsPerUnit, 6);
            Assert.Equal(185.0, offsetView.CenterX, 6);
            Assert.Equal(123.5, offsetView.CenterY, 6);
        }
    }
}
