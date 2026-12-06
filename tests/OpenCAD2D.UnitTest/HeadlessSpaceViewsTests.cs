using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.SheetSets;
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
            // AutoCAD 2021 (layout-mview.out, r2_imp_lim_dbmod): model ZOOM C 0,0 50 stays 50/(0,0,0) across
            // TILEMODE 0 -> paper ZOOM C 100,50 200 -> TILEMODE 1 -> TILEMODE 0. On an unconfigured imperial layout
            // (Blank()), AutoCAD initializes Letter 11x8.5 with 0.25" margins (-0.25,-0.25)-(10.75,8.25), resets
            // LIMMIN/LIMMAX to that sheet, and fits it with factor 1.058 -> VIEWSIZE 8.993, VIEWCTR (5.25, 4.0, 0.0).
            CadCommandSession session = Session(Blank());
            Assert.Null(session.View);

            Run(session, "ZOOM", "C", "0,0", "50");
            Assert.Equal(50.0, ViewSize(session), 6);
            AssertCenter(0.0, 0.0, session);

            Run(session, "TILEMODE", "0");
            Assert.Equal(8.993, ViewSize(session), 6);
            AssertCenter(5.25, 4.0, session);
            Assert.Equal("(5.25 4.0 0.0)", Value(session, "(getvar \"VIEWCTR\")"));
            Assert.Equal("(-0.25 -0.25)", Value(session, "(getvar \"LIMMIN\")"));
            Assert.Equal("(10.75 8.25)", Value(session, "(getvar \"LIMMAX\")"));
            DisplayBox paper = session.Document.CurrentSpace.PaperBounds;
            Assert.Equal(-0.25, paper.MinX, 6);
            Assert.Equal(-0.25, paper.MinY, 6);
            Assert.Equal(10.75, paper.MaxX, 6);
            Assert.Equal(8.25, paper.MaxY, 6);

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

            // OpenCAD2D's metric template configures Layout1 as ISO A3 (420 x 297, 5 mm margins -> (-5,-5)..(415,292))
            // and keeps $PLIMMIN/$PLIMMAX in step with the sheet, so its first view frames the full A3 sheet
            // (VIEWSIZE 297.0, VIEWCTR (-5 + 297 * 941/533 / 2, 143.5), matching AutoCAD's ly_plim_a3 limits fit).
            CadCommandSession metric = Session(CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf"));
            Run(metric, "TILEMODE", "0");
            Assert.Equal(297.0, ViewSize(metric), 6);
            AssertCenter(-5.0 + 297.0 * (941.0 / 533.0) / 2.0, 143.5, metric);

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
        public void FitLayoutInitialView_FollowsAutoCadRule_ForUnconfigured_SessionConfigured_AndLoadedPageSetups()
        {
            const double consoleAspect = 941.0 / 533.0;

            // --- Case (b1): Unconfigured layout at load (PlotPaperSize 0x0) ---
            // Imperial template ($MEASUREMENT = 0, AutoCAD tpl_acad_dwt, r2_imp_lim_dbmod): initializes Letter
            // 11x8.5 in with 0.25" margins, updates PaperBounds and LIMMIN/LIMMAX to (-0.25,-0.25)..(10.75,8.25),
            // and fits with 1.058 -> VIEWSIZE 8.993 at (5.25, 4.0); drawn paper and view frame the exact same sheet.
            CadCommandSession impSession = Session(CadDocument.From(CadTemplate.CreateImperial(), "imperial.dxf"));
            Run(impSession, "TILEMODE", "0");
            Assert.Equal(8.993, ViewSize(impSession), 6);
            AssertCenter(5.25, 4.0, impSession);
            Assert.Equal("(-0.25 -0.25)", Value(impSession, "(getvar \"LIMMIN\")"));
            Assert.Equal("(10.75 8.25)", Value(impSession, "(getvar \"LIMMAX\")"));
            DisplayBox impPaper = impSession.Document.CurrentSpace.PaperBounds;
            Assert.Equal(-0.25, impPaper.MinX, 6);
            Assert.Equal(-0.25, impPaper.MinY, 6);
            Assert.Equal(10.75, impPaper.MaxX, 6);
            Assert.Equal(8.25, impPaper.MaxY, 6);
            DisplayBox impVisible = impSession.CommandView.VisibleBox;
            Assert.True(impVisible.MinX < impPaper.MinX && impVisible.MaxX > impPaper.MaxX);
            Assert.True(impVisible.MinY < impPaper.MinY && impVisible.MaxY > impPaper.MaxY);

            // Unconfigured metric ($MEASUREMENT = 1, AutoCAD tpl_acadiso_dwt, r2_met_lim_dbmod): initializes ISO A4
            // 297x210 mm with 20/7.5 mm margins, updates PaperBounds and LIMMIN/LIMMAX to (-20,-7.5)..(277,202.5),
            // and fits with 1.058 -> VIEWSIZE 222.18 at (128.5, 97.5).
            var metricUnconfDb = new DxfDatabase("AC1027");
            metricUnconfDb.SetHeader("$MEASUREMENT", new DxfTypedValue(70, "1"));
            CadCommandSession metSession = Session(CadDocument.From(metricUnconfDb, "metric-unconf.dxf"));
            Run(metSession, "TILEMODE", "0");
            Assert.Equal(222.18, ViewSize(metSession), 6);
            AssertCenter(128.5, 97.5, metSession);
            Assert.Equal("(-20.0 -7.5)", Value(metSession, "(getvar \"LIMMIN\")"));
            Assert.Equal("(277.0 202.5)", Value(metSession, "(getvar \"LIMMAX\")"));
            DisplayBox metPaper = metSession.Document.CurrentSpace.PaperBounds;
            Assert.Equal(-20.0, metPaper.MinX, 6);
            Assert.Equal(-7.5, metPaper.MinY, 6);
            Assert.Equal(277.0, metPaper.MaxX, 6);
            Assert.Equal(202.5, metPaper.MaxY, 6);
            DisplayBox metVisible = metSession.CommandView.VisibleBox;
            Assert.True(metVisible.MinX < metPaper.MinX && metVisible.MaxX > metPaper.MaxX);
            Assert.True(metVisible.MinY < metPaper.MinY && metVisible.MaxY > metPaper.MaxY);

            // Switching back to Model space still reports Model space's LIMMIN/LIMMAX (r2_met_lim_dbmod).
            Run(metSession, "TILEMODE", "1");
            Assert.Equal("(0.0 0.0)", Value(metSession, "(getvar \"LIMMIN\")"));
            Assert.Equal("(420.0 297.0)", Value(metSession, "(getvar \"LIMMAX\")"));

            // --- Case (b2): Layout unconfigured at load, given a page setup in session before first visit ---
            // Matches AutoCAD 2021 mspdf_a3_land, mspdf_a3_port, mspdf_env_wide_land, mspdf_env_tall_port,
            // mspdf_letter_land, mspdf_letter_port, mspdf_a3_orig, and onenote_letter.
            void AssertSessionSetup(
                string canonical,
                DxfPlotPaperUnit units,
                DxfPlotRotation rotation,
                DxfExtents2d margins,
                GeoPoint2 origin,
                double expectedHeight,
                double expectedCx,
                double expectedCy,
                double expectedMinX,
                double expectedMinY,
                double expectedMaxX,
                double expectedMaxY
            )
            {
                CadDocument doc = Blank();
                CadSpace layoutSpace = doc.Spaces.Single(s => s.Name == "Layout1");
                DxfLayout layout = layoutSpace.Layout;
                layout.CanonicalMediaName = canonical;
                layout.PlotPaperUnits = units;
                layout.PlotRotation = rotation;
                layout.PlotPaperMargins = margins;
                layout.PlotOrigin = origin;
                layoutSpace.ForgetPaper();

                CadCommandSession s = Session(doc);
                Run(s, "TILEMODE", "0");
                Assert.Equal(expectedHeight, ViewSize(s), 4);
                AssertCenter(expectedCx, expectedCy, s);
                double[] lmin = Assert.IsType<double[]>(s.Editor.GetVariable("LIMMIN"));
                double[] lmax = Assert.IsType<double[]>(s.Editor.GetVariable("LIMMAX"));
                Assert.Equal(expectedMinX, lmin[0], 3);
                Assert.Equal(expectedMinY, lmin[1], 3);
                Assert.Equal(expectedMaxX, lmax[0], 3);
                Assert.Equal(expectedMaxY, lmax[1], 3);
            }

            var zeroMargins = new DxfExtents2d(new GeoPoint2(0.0, 0.0), new GeoPoint2(0.0, 0.0));
            // mspdf_a3_land: 297.011 x 419.989 rot=90 -> 314.2373 at (209.9945, 148.5055)
            AssertSessionSetup(
                "A3_(297.01_x_419.99_MM)",
                DxfPlotPaperUnit.Millimeters,
                DxfPlotRotation.Degrees090,
                zeroMargins,
                new GeoPoint2(0.0, 0.0),
                297.01 * 1.058,
                209.995,
                148.505,
                0.0,
                0.0,
                419.99,
                297.01
            );
            // mspdf_a3_port: 297.011 x 419.989 rot=0 -> 444.3494 at (148.505, 209.995)
            AssertSessionSetup(
                "A3_(297.01_x_419.99_MM)",
                DxfPlotPaperUnit.Millimeters,
                DxfPlotRotation.Degrees000,
                zeroMargins,
                new GeoPoint2(0.0, 0.0),
                419.99 * 1.058,
                148.505,
                209.995,
                0.0,
                0.0,
                297.01,
                419.99
            );
            // mspdf_env_wide_land: 104.987 x 234.992 rot=90 (width-limited on 941/533) -> 140.824 at (117.496, 52.4935)
            AssertSessionSetup(
                "Envelope_(104.99_x_234.99_MM)",
                DxfPlotPaperUnit.Millimeters,
                DxfPlotRotation.Degrees090,
                zeroMargins,
                new GeoPoint2(0.0, 0.0),
                234.99 / consoleAspect * 1.058,
                117.495,
                52.495,
                0.0,
                0.0,
                234.99,
                104.99
            );
            Assert.Equal(140.823, 234.99 / consoleAspect * 1.058, 2);
            // mspdf_env_tall_port: 104.99 x 234.99 rot=0 -> 248.6194 at (52.495, 117.495)
            AssertSessionSetup(
                "Envelope_(104.99_x_234.99_MM)",
                DxfPlotPaperUnit.Millimeters,
                DxfPlotRotation.Degrees000,
                zeroMargins,
                new GeoPoint2(0.0, 0.0),
                234.99 * 1.058,
                52.495,
                117.495,
                0.0,
                0.0,
                104.99,
                234.99
            );
            // mspdf_letter_land & mspdf_letter_port: 8.993 @ (5.5, 4.25) and 11.638 @ (4.25, 5.5)
            AssertSessionSetup(
                "Letter_(215.90_x_279.40_MM)",
                DxfPlotPaperUnit.Inches,
                DxfPlotRotation.Degrees090,
                zeroMargins,
                new GeoPoint2(0.0, 0.0),
                8.993,
                5.5,
                4.25,
                0.0,
                0.0,
                11.0,
                8.5
            );
            AssertSessionSetup(
                "Letter_(215.90_x_279.40_MM)",
                DxfPlotPaperUnit.Inches,
                DxfPlotRotation.Degrees000,
                zeroMargins,
                new GeoPoint2(0.0, 0.0),
                11.638,
                4.25,
                5.5,
                0.0,
                0.0,
                8.5,
                11.0
            );
            // mspdf_a3_orig: PlotOrigin (10, 20) shifts PaperBounds to (-10, -20)..(409.99, 277.01) -> centre (199.995, 128.505)
            AssertSessionSetup(
                "A3_(297.01_x_419.99_MM)",
                DxfPlotPaperUnit.Millimeters,
                DxfPlotRotation.Degrees090,
                zeroMargins,
                new GeoPoint2(10.0, 20.0),
                297.01 * 1.058,
                199.995,
                128.505,
                -10.0,
                -20.0,
                409.99,
                277.01
            );
            // onenote_letter: asymmetric margins (bottom=0.375", left=0.375", top=0.2917", right=0.2917" after 90 deg)
            // centres on full sheet (-0.375, -0.375)..(10.625, 8.125) -> 8.993 at (5.125, 3.875).
            AssertSessionSetup(
                "Letter_(215.90_x_279.40_MM)",
                DxfPlotPaperUnit.Inches,
                DxfPlotRotation.Degrees090,
                new DxfExtents2d(new GeoPoint2(9.525, 9.525), new GeoPoint2(7.40834, 7.40833)),
                new GeoPoint2(0.0, 0.0),
                8.993,
                5.125,
                3.875,
                -0.375,
                -0.375,
                10.625,
                8.125
            );

            // Pure arithmetic aspect check (not an AutoCAD console SCREENSIZE, which is fixed at 942x534):
            // fitting Letter 11x8.5 onto a 500x800 CadView switches to width-limited using (W-1)/(H-1) = 499/799.
            CadDocument narrowDoc = CadDocument.From(CadTemplate.CreateImperial(), "narrow.dxf");
            var narrowView = new CadView(500.0, 800.0);
            CadZoom.FitLayoutInitialView(narrowDoc.Spaces.Single(s => s.Name == "Layout1"), narrowView);
            Assert.Equal(11.0 / (499.0 / 799.0) * 1.058, narrowView.Height / narrowView.PixelsPerUnit, 6);
            Assert.Equal(5.25, narrowView.CenterX, 6);
            Assert.Equal(4.0, narrowView.CenterY, 6);

            // --- Case (a): Layout already carrying a page setup at load and no saved viewport 1 ---
            // AutoCAD 2021 does NOT re-initialize; it fits paper limits with lower-left pinned to LIMMIN on 941/533:
            //   ly_a3_pdf_lim12, ly_a3_none_lim12, ly_a3_port_pdf, ly_wide_1000x200, ly2_a3_*, ly2_wide_pt5 -> 9.0 @ (7.94465, 4.5)
            //   ly_plim_a3 (-5,-5)..(415,292) -> 297.0 @ (257.174, 143.5)
            //   r2_plim_wide (0,0)..(1000,100) -> 566.418704 @ (500.0, 283.209)
            //   r2_plim_wide_off (10,20)..(1010,120) -> 566.418704 @ (510.0, 303.209)
            //   r2_plim_tall (10,20)..(60,220) -> 200.0 @ (186.548, 120.0)
            void AssertLoadedConfigured(
                string canonical,
                GeoPoint2? plimMin,
                GeoPoint2? plimMax,
                double expectedHeight,
                double expectedCx,
                double expectedCy
            )
            {
                var db = new DxfDatabase("AC1027");
                db.SetHeader("$MEASUREMENT", new DxfTypedValue(70, "1"));
                DxfLayout layout = db.Layouts.Single(l => l.LayoutName == "Layout1");
                layout.CanonicalMediaName = canonical;
                layout.PlotPaperMargins = new DxfExtents2d(new GeoPoint2(5.0, 5.0), new GeoPoint2(5.0, 5.0));
                layout.PlotPaperUnits = DxfPlotPaperUnit.Millimeters;
                layout.PlotType = DxfPlotType.Layout;

                CadLimits.SetPrimaryPaperLimits(db, plimMin, plimMax);

                CadDocument parsed = CadDocument.From(DxfDatabase.Parse(db.ToText()), "loaded-setup.dxf");
                CadCommandSession s = Session(parsed);
                Run(s, "TILEMODE", "0");
                Assert.Equal(expectedHeight, ViewSize(s), 5);
                AssertCenter(expectedCx, expectedCy, s);
            }

            // ly_a3_pdf_lim12, ly_a3_none_lim12, ly2_a3_ptype5, ly2_a3_lim_a3 (A3 landscape, no $PLIMMIN/$PLIMMAX)
            AssertLoadedConfigured("ISO_A3_(420.00_x_297.00_MM)", null, null, 9.0, 9.0 * consoleAspect / 2.0, 4.5);
            // ly_a3_port_pdf, ly2_a3_port_pt5 (A3 portrait, no $PLIMMIN/$PLIMMAX)
            AssertLoadedConfigured("ISO_A3_(297.00_x_420.00_MM)", null, null, 9.0, 9.0 * consoleAspect / 2.0, 4.5);
            // ly_wide_1000x200, ly2_wide_pt5 (wide 1000x200, no $PLIMMIN/$PLIMMAX)
            AssertLoadedConfigured("Wide_(1000.00_x_200.00_MM)", null, null, 9.0, 9.0 * consoleAspect / 2.0, 4.5);
            // ly_plim_a3 ($PLIMMIN=(-5,-5), $PLIMMAX=(415,292))
            AssertLoadedConfigured(
                "ISO_A3_(420.00_x_297.00_MM)",
                new GeoPoint2(-5.0, -5.0),
                new GeoPoint2(415.0, 292.0),
                297.0,
                -5.0 + 297.0 * consoleAspect / 2.0,
                143.5
            );
            // r2_plim_wide ($PLIMMIN=(0,0), $PLIMMAX=(1000,100))
            double wideLimH = 1000.0 / consoleAspect;
            AssertLoadedConfigured(
                "ISO_A3_(420.00_x_297.00_MM)",
                new GeoPoint2(0.0, 0.0),
                new GeoPoint2(1000.0, 100.0),
                wideLimH,
                500.0,
                wideLimH / 2.0
            );
            // r2_plim_wide_off ($PLIMMIN=(10,20), $PLIMMAX=(1010,120))
            AssertLoadedConfigured(
                "ISO_A3_(420.00_x_297.00_MM)",
                new GeoPoint2(10.0, 20.0),
                new GeoPoint2(1010.0, 120.0),
                wideLimH,
                510.0,
                20.0 + wideLimH / 2.0
            );
            // r2_plim_tall ($PLIMMIN=(10,20), $PLIMMAX=(60,220))
            AssertLoadedConfigured(
                "ISO_A3_(420.00_x_297.00_MM)",
                new GeoPoint2(10.0, 20.0),
                new GeoPoint2(60.0, 220.0),
                200.0,
                10.0 + 200.0 * consoleAspect / 2.0,
                120.0
            );
        }

        [Fact]
        public void MetricTemplate_AndShippedTemplates_FrameFullSheet_RespectLimits_AndSyncPageSetupLimits()
        {
            const double consoleAspect = 941.0 / 533.0;
            double expectedA3Cx = -5.0 + 297.0 * consoleAspect / 2.0;

            // 1. CadTemplate.CreateMetric() frames the full A3 sheet and carries matching $PLIMMIN/$PLIMMAX.
            CadDocument metricDoc = CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf");
            CadCommandSession metric = Session(metricDoc);
            Run(metric, "TILEMODE", "0");
            Assert.Equal(297.0, ViewSize(metric), 6);
            AssertCenter(expectedA3Cx, 143.5, metric);
            double[] limMin = Assert.IsType<double[]>(metric.Editor.GetVariable("LIMMIN"));
            double[] limMax = Assert.IsType<double[]>(metric.Editor.GetVariable("LIMMAX"));
            Assert.Equal(-5.0, limMin[0], 6);
            Assert.Equal(-5.0, limMin[1], 6);
            Assert.Equal(415.0, limMax[0], 6);
            Assert.Equal(292.0, limMax[1], 6);

            // 2. SaveAs DXF and reopen of CadTemplate.CreateMetric() keeps the full A3 sheet in view.
            CadDocument reopenedMetric = CadDocument.From(
                DxfDatabase.Parse(metricDoc.Database.ToText()),
                "metric-reopened.dxf"
            );
            CadCommandSession reopenedSession = Session(reopenedMetric);
            Run(reopenedSession, "TILEMODE", "0");
            Assert.Equal(297.0, ViewSize(reopenedSession), 6);
            AssertCenter(expectedA3Cx, 143.5, reopenedSession);

            // 3. Shipped OpenCAD2D-mm.dwt opens A3 with the whole A3 sheet in view.
            string samplePath = Path.Combine(
                CadSupportFolders.Default.FolderOf(CadSupportKind.DrawingTemplates),
                CadTemplate.SampleFileName
            );
            CadDocument sampleDoc = CadDocument.Open(samplePath);
            CadCommandSession sampleSession = Session(sampleDoc);
            Run(sampleSession, "-LAYOUT", "S", "A3");
            Assert.Equal(297.0, ViewSize(sampleSession), 6);
            AssertCenter(expectedA3Cx, 143.5, sampleSession);

            // 4. Shipped OpenCAD2D-sheets-mm.dwt opens "A1 sheet" with the whole A1 sheet in view.
            string sheetsPath = Path.Combine(CadSheetSetExamples.ShippedFolder, CadSheetSetExamples.TemplateFileName);
            CadDocument sheetsDoc = CadDocument.Open(sheetsPath);
            CadCommandSession sheetsSession = Session(sheetsDoc);
            Run(sheetsSession, "-LAYOUT", "S", CadSheetSetExamples.TemplateLayout);
            Assert.Equal(594.0, ViewSize(sheetsSession), 6);
            AssertCenter(-5.0 + 594.0 * consoleAspect / 2.0, 292.0, sheetsSession);

            // 5. New metric drawing with LIMITS ON accepts LINE 100,100 in Layout1 (inside A3 sheet).
            CadCommandSession limCheck = Session(CadDocument.From(CadTemplate.CreateMetric(), "limcheck.dxf"));
            Run(limCheck, "LIMITS", "ON");
            Run(limCheck, "TILEMODE", "0");
            Run(limCheck, "LINE", P(100, 100), P(200, 100), Enter);
            Assert.DoesNotContain(limCheck.History, line => line.Contains("**Outside limits"));
            Assert.Single(All<DxfLine>(limCheck.Document.CurrentSpace));

            // 6. PAGESETUP after a visit updates LIMMIN/LIMMAX ($PLIMMIN/$PLIMMAX) to the new sheet.
            CadSpace layout1 = metric.Document.CurrentSpace;
            CadPlotSettings settings = CadPlotSettings.Read(metric.Document, layout1);
            settings.Paper = CadPaper.Standard.First(p => p.Name == "ISO A4");
            settings.Landscape = true;
            Assert.True(settings.ApplyTo(metric.Document, layout1).Succeeded);
            double[] a4Min = Assert.IsType<double[]>(metric.Editor.GetVariable("LIMMIN"));
            double[] a4Max = Assert.IsType<double[]>(metric.Editor.GetVariable("LIMMAX"));
            DisplayBox a4Sheet = layout1.PaperBounds;
            Assert.Equal(a4Sheet.MinX, a4Min[0], 6);
            Assert.Equal(a4Sheet.MinY, a4Min[1], 6);
            Assert.Equal(a4Sheet.MaxX, a4Max[0], 6);
            Assert.Equal(a4Sheet.MaxY, a4Max[1], 6);

            // 7. CadTemplate.CreateImperial() writes $PLIMMIN/$PLIMMAX=(0,0)..(12,9) and initializes Letter on first visit.
            DxfDatabase impDb = CadTemplate.CreateImperial();
            Assert.NotNull(impDb.GetHeader("$PLIMMAX"));
            Assert.Equal(12.0, impDb.Plimmax.X, 6);
            Assert.Equal(9.0, impDb.Plimmax.Y, 6);
            CadCommandSession impSession = Session(CadDocument.From(impDb, "imp.dxf"));
            Run(impSession, "TILEMODE", "0");
            Assert.Equal(8.993, ViewSize(impSession), 6);
            AssertCenter(5.25, 4.0, impSession);
        }

        [Fact]
        public void UnconfiguredLayout_FirstVisitCreatesViewportOne_ExactHeaderLimits_AndRoundTripsSaveReopen()
        {
            // Measured in AutoCAD 2021 (r3_imp_save, r3_imp_reopen, r3_met_save, r3_met_reopen):
            // first visit creates paper-space viewport 1 with the fitted view, so SaveAs DXF + reopen shows the exact same view.
            CadDocument impDoc = Blank();
            CadCommandSession imp = Session(impDoc);
            Run(imp, "TILEMODE", "0");
            Assert.Equal(8.993, ViewSize(imp), 6);
            AssertCenter(5.25, 4.0, imp);

            DxfViewport impVp1 = impDoc.CurrentSpace.Layout.GetViewports().SingleOrDefault(v => v.Number == 1);
            Assert.NotNull(impVp1);
            Assert.Equal(8.993, impVp1.ViewHeight, 6);
            Assert.Equal(5.25, impVp1.ViewCenter.X, 6);
            Assert.Equal(4.0, impVp1.ViewCenter.Y, 6);

            string impDxf = impDoc.Database.ToText();
            // D4: exact -0.25 and 10.75 in $PLIMMIN/$PLIMMAX (no 6.35/25.4 IEEE-754 noise).
            Assert.DoesNotContain("-0.24999999999999997", impDxf);
            Assert.DoesNotContain("10.749999999999998", impDxf);
            Assert.Equal(-0.25, impDoc.Database.Plimmin.X, 15);
            Assert.Equal(-0.25, impDoc.Database.Plimmin.Y, 15);
            Assert.Equal(10.75, impDoc.Database.Plimmax.X, 15);
            Assert.Equal(8.25, impDoc.Database.Plimmax.Y, 15);

            CadCommandSession impReopened = Session(CadDocument.From(DxfDatabase.Parse(impDxf), "imp-reopened.dxf"));
            Run(impReopened, "TILEMODE", "0");
            Assert.Equal(8.993, ViewSize(impReopened), 6);
            AssertCenter(5.25, 4.0, impReopened);

            // Metric unconfigured ($MEASUREMENT = 1, 0x0 paper): 222.18 @ (128.5, 97.5) before and after save/reopen.
            var metDb = new DxfDatabase("AC1027");
            metDb.SetHeader("$MEASUREMENT", new DxfTypedValue(70, "1"));
            CadDocument metDoc = CadDocument.From(metDb, "met-unconf.dxf");
            CadCommandSession met = Session(metDoc);
            Run(met, "TILEMODE", "0");
            Assert.Equal(222.18, ViewSize(met), 6);
            AssertCenter(128.5, 97.5, met);

            DxfViewport metVp1 = metDoc.CurrentSpace.Layout.GetViewports().SingleOrDefault(v => v.Number == 1);
            Assert.NotNull(metVp1);
            Assert.Equal(222.18, metVp1.ViewHeight, 6);
            Assert.Equal(128.5, metVp1.ViewCenter.X, 6);
            Assert.Equal(97.5, metVp1.ViewCenter.Y, 6);

            CadCommandSession metReopened = Session(
                CadDocument.From(DxfDatabase.Parse(metDoc.Database.ToText()), "met-reopened.dxf")
            );
            Run(metReopened, "TILEMODE", "0");
            Assert.Equal(222.18, ViewSize(metReopened), 6);
            AssertCenter(128.5, 97.5, metReopened);
        }

        [Fact]
        public void SetvarLimminLimmax_InNonPrimaryLayout_RefusesAsReadOnly()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "-LAYOUT", "N", "L9");
            Run(session, "-LAYOUT", "S", "L9");
            Assert.Equal("L9", session.Document.CurrentSpace.Name);

            double[] beforeMin = Assert.IsType<double[]>(session.Editor.GetVariable("LIMMIN"));
            double[] beforeMax = Assert.IsType<double[]>(session.Editor.GetVariable("LIMMAX"));
            DxfExtents2d beforeLimits = session.Document.CurrentSpace.Layout.Limits;

            // AutoCAD 2021 refuses (setvar "LIMMIN"/"LIMMAX" ...) in a layout when paper margins/background are shown.
            Assert.Contains("AutoCAD variable setting rejected", Value(session, "(setvar \"LIMMIN\" '(1.0 2.0))"));
            Assert.Contains("AutoCAD variable setting rejected", Value(session, "(setvar \"LIMMAX\" '(100.0 80.0))"));

            // Typed SETVAR, typed variable name, and System Variables window (SetFromText) refuse with AutoCAD's words.
            Run(session, "SETVAR", "LIMMIN");
            Assert.Contains("Cannot set LIMMIN when paper margins or background are displayed.", session.History);

            Run(session, "LIMMAX");
            Assert.Contains("Cannot set LIMMAX when paper margins or background are displayed.", session.History);

            Assert.Equal(
                "Cannot set LIMMIN when paper margins or background are displayed.",
                session.Registry.FindVariable("LIMMIN").SetFromText(session, "5,6")
            );
            Assert.Equal(
                "Cannot set LIMMAX when paper margins or background are displayed.",
                session.Registry.FindVariable("LIMMAX").SetFromText(session, "100,80")
            );

            double[] afterMin = Assert.IsType<double[]>(session.Editor.GetVariable("LIMMIN"));
            double[] afterMax = Assert.IsType<double[]>(session.Editor.GetVariable("LIMMAX"));
            Assert.Equal(beforeMin[0], afterMin[0], 6);
            Assert.Equal(beforeMin[1], afterMin[1], 6);
            Assert.Equal(beforeMax[0], afterMax[0], 6);
            Assert.Equal(beforeMax[1], afterMax[1], 6);

            DxfExtents2d layoutLimits = session.Document.CurrentSpace.Layout.Limits;
            Assert.Equal(beforeLimits.MinPoint.X, layoutLimits.MinPoint.X, 6);
            Assert.Equal(beforeLimits.MinPoint.Y, layoutLimits.MinPoint.Y, 6);
            Assert.Equal(beforeLimits.MaxPoint.X, layoutLimits.MaxPoint.X, 6);
            Assert.Equal(beforeLimits.MaxPoint.Y, layoutLimits.MaxPoint.Y, 6);
        }

        [Fact]
        public void NewLayout_SwitchedWithLayoutSet_UsesFitLayoutInitialView()
        {
            // -LAYOUT N L9 then -LAYOUT S L9 must route through FitLayoutInitialView (1.058 * sheet height = 314.226
            // on the default 420 x 297 A3 sheet), not DxfLayout.Initialize's 1.1x (326.7).
            CadCommandSession session = Session(Blank());
            Run(session, "-LAYOUT", "N", "L9");
            Run(session, "-LAYOUT", "S", "L9");
            Assert.Equal(297.0 * 1.058, ViewSize(session), 6);
            AssertCenter(202.5, 128.5, session);

            // CadLayouts.Add with ISO A4 landscape then -LAYOUT S Detail fits A4 (210 * 1.058 = 222.18), not A3 326.7.
            CadDocument doc = CadDocument.From(CadTemplate.CreateMetric(), "layouts-add.dxf");
            CadLayouts.Add(doc, "Detail", "ISO_A4", true);
            CadCommandSession detail = Session(doc);
            Run(detail, "-LAYOUT", "S", "Detail");
            DisplayBox a4 = doc.CurrentSpace.PaperBounds;
            Assert.Equal(210.0 * 1.058, ViewSize(detail), 6);
            AssertCenter((a4.MinX + a4.MaxX) / 2.0, (a4.MinY + a4.MaxY) / 2.0, detail);
        }

        [Fact]
        public void UnconfiguredLayout_FirstVisitUndo_RestoresUnconfiguredPageSetupAndRemovesViewportOne()
        {
            // Measured in AutoCAD 2021 (r3_imp_undo, r3_met_undo):
            // TILEMODE 0 initializes default page setup + viewport 1; one U returns to Model and reverts Layout1 to
            // unconfigured 0x0 paper with no viewport 1; REDO / revisiting re-initializes cleanly.
            foreach (bool metric in new[] { false, true })
            {
                var db = new DxfDatabase("AC1027");
                if (metric)
                {
                    db.SetHeader("$MEASUREMENT", new DxfTypedValue(70, "1"));
                }

                CadDocument doc = CadDocument.From(db, metric ? "met-undo.dxf" : "imp-undo.dxf");
                CadCommandSession session = Session(doc);

                Run(session, "TILEMODE", "0");
                Assert.Equal("Layout1", doc.CurrentSpace.Name);
                DxfLayout layout1 = doc.Spaces.Single(s => s.Name == "Layout1").Layout;
                Assert.True(layout1.PlotPaperSize.X > 0.0 && layout1.PlotPaperSize.Y > 0.0);
                Assert.Single(layout1.GetViewports(), v => v.Number == 1);

                Run(session, "U");
                Assert.True(doc.CurrentSpace.IsModel);
                layout1 = doc.Spaces.Single(s => s.Name == "Layout1").Layout;
                Assert.Equal(0.0, layout1.PlotPaperSize.X, 6);
                Assert.Equal(0.0, layout1.PlotPaperSize.Y, 6);
                Assert.Empty(layout1.GetViewports());

                // Revisiting re-initializes to the exact expected view.
                Run(session, "TILEMODE", "0");
                Assert.Equal("Layout1", doc.CurrentSpace.Name);
                Assert.Equal(metric ? 222.18 : 8.993, ViewSize(session), 6);
                AssertCenter(metric ? 128.5 : 5.25, metric ? 97.5 : 4.0, session);
                Assert.Single(doc.CurrentSpace.Layout.GetViewports(), v => v.Number == 1);

                // U then REDO restores Layout1 with its page setup and viewport 1.
                Run(session, "U");
                Assert.True(doc.CurrentSpace.IsModel);
                Run(session, "REDO");
                Assert.Equal("Layout1", doc.CurrentSpace.Name);
                Assert.Single(doc.CurrentSpace.Layout.GetViewports(), v => v.Number == 1);
            }
        }

        [Fact]
        public void UndoOfLayoutRename_KeepsPaperAndViewportZoomPreviousLists()
        {
            // Measured in AutoCAD 2021 (fu-acad/row4a.utf8.txt, row4c.utf8.txt):
            // U of -LAYOUT Rename keeps both the layout's paper ZOOM Previous list and its viewport's ZOOM Previous list.
            CadCommandSession session = Session(Blank());
            Run(session, "TILEMODE", "0");
            Run(session, "ZOOM", "C", "100,50", "200");
            Run(session, "ZOOM", "C", "10,10", "40");
            Run(session, "-LAYOUT", "R", "Layout1", "XX");
            Assert.Equal("XX", session.Document.CurrentSpace.Name);
            Assert.Equal(40.0, ViewSize(session), 6);

            Run(session, "U");
            Assert.Equal("Layout1", session.Document.CurrentSpace.Name);
            Assert.Equal(40.0, ViewSize(session), 6);
            AssertCenter(10.0, 10.0, session);

            Run(session, "ZOOM", "P");
            Assert.Equal(200.0, ViewSize(session), 6);
            AssertCenter(100.0, 50.0, session);

            Run(session, "ZOOM", "P");
            Assert.Equal(8.993, ViewSize(session), 6);
            AssertCenter(5.25, 4.0, session);

            // Paper and floating-viewport ZOOM P both survive rename + U, and REDO keeps them too.
            CadCommandSession withVp = Session(Blank());
            Run(withVp, "TILEMODE", "0");
            Run(withVp, "MVIEW", "1,1", "5,4");
            Run(withVp, "MSPACE");
            Run(withVp, "ZOOM", "C", "10,20", "30");
            Run(withVp, "ZOOM", "C", "50,60", "80");
            Run(withVp, "PSPACE");
            Run(withVp, "ZOOM", "C", "100,50", "200");
            Run(withVp, "ZOOM", "C", "10,10", "40");
            Run(withVp, "-LAYOUT", "R", "Layout1", "XX");
            Run(withVp, "U");

            Assert.Equal("Layout1", withVp.Document.CurrentSpace.Name);
            Assert.Equal(40.0, ViewSize(withVp), 6);
            Run(withVp, "ZOOM", "P");
            Assert.Equal(200.0, ViewSize(withVp), 6);
            AssertCenter(100.0, 50.0, withVp);

            Run(withVp, "MSPACE");
            Assert.Equal(80.0, ViewSize(withVp), 6);
            AssertCenter(50.0, 60.0, withVp);
            Run(withVp, "ZOOM", "P");
            Assert.Equal(30.0, ViewSize(withVp), 6);
            AssertCenter(10.0, 20.0, withVp);
        }

        [Fact]
        public void TwoHeadlessSessions_OnSameDocument_KeepSeparateConsoleViews()
        {
            CadDocument doc = Blank();
            CadCommandSession a = Session(doc);
            Run(a, "ZOOM", "C", "0,0", "50");
            Assert.Equal(50.0, ViewSize(a), 6);
            AssertCenter(0.0, 0.0, a);

            CadCommandSession b = Session(doc);
            Run(b, "ZOOM", "C", "7,7", "9");
            Assert.Equal(9.0, ViewSize(b), 6);
            AssertCenter(7.0, 7.0, b);

            // Session b must not have mutated session a's console view.
            Assert.Equal(50.0, ViewSize(a), 6);
            AssertCenter(0.0, 0.0, a);

            // Same isolation for layouts, while session a still keeps its own view across -LAYOUT Rename.
            Run(a, "TILEMODE", "0");
            Run(a, "ZOOM", "C", "100,50", "200");
            Run(b, "ZOOM", "C", "15,25", "30");
            Assert.Equal(200.0, ViewSize(a), 6);
            AssertCenter(100.0, 50.0, a);
            Assert.Equal(30.0, ViewSize(b), 6);
            AssertCenter(15.0, 25.0, b);

            Run(a, "-LAYOUT", "R", "Layout1", "SheetA");
            Assert.Equal(200.0, ViewSize(a), 6);
            AssertCenter(100.0, 50.0, a);
        }

        [Fact]
        public void UnconfiguredLayout_FirstVisit_CreatesViewportTwo_AndRespectsLayoutCreateViewport()
        {
            // Measured in AutoCAD 2021 (fu-acad/row6a..row6f):
            // 1. Blank imperial (Letter 11x8.5, margins 0.25 -> printable 10.5x8.0): first visit creates VP1 + VP2
            //    centred at (5.25, 4.0) with size 8.4 x 6.4 (80% of printable), fitting Model limits (6.0, 4.5).
            CadDocument impDoc = Blank();
            CadCommandSession imp = Session(impDoc);
            Run(imp, "LIMITS", "0,0", "12,9");
            Assert.Equal("1", Value(imp, "(getvar \"LAYOUTCREATEVIEWPORT\")"));
            Run(imp, "TILEMODE", "0");

            DxfViewport impVp2 = impDoc.CurrentSpace.Layout.GetViewports().SingleOrDefault(v => v.Number == 2);
            Assert.NotNull(impVp2);
            Assert.True(impVp2.On);
            Assert.Equal("0", impVp2.Layer);
            Assert.Equal(5.25, impVp2.CenterPoint.X, 6);
            Assert.Equal(4.0, impVp2.CenterPoint.Y, 6);
            Assert.Equal(8.4, impVp2.Width, 6);
            Assert.Equal(6.4, impVp2.Height, 6);
            Assert.Equal(6.0, impVp2.ViewCenter.X, 6);
            Assert.Equal(4.5, impVp2.ViewCenter.Y, 6);
            Assert.Equal(12.0 * 6.4 / 8.4, impVp2.ViewHeight, 6);

            // U removes both VP1 and VP2; REDO recreates both (row6a).
            Run(imp, "U");
            Assert.Empty(impDoc.Spaces.Single(s => s.Name == "Layout1").Layout.GetViewports());
            Run(imp, "REDO");
            Assert.Single(impDoc.CurrentSpace.Layout.GetViewports(), v => v.Number == 1);
            Assert.Single(impDoc.CurrentSpace.Layout.GetViewports(), v => v.Number == 2);

            // Erasing VP2 and revisiting Layout1 does not recreate VP2 (row6d).
            string vp2Handle = impDoc.CurrentSpace.Layout.GetViewports().Single(v => v.Number == 2).Handle;
            Run(imp, "ERASE", new[] { vp2Handle }, Enter);
            Assert.DoesNotContain(impDoc.CurrentSpace.Layout.GetViewports(), v => !v.IsErased && v.Number > 1);
            Run(imp, "TILEMODE", "1");
            Run(imp, "TILEMODE", "0");
            Assert.DoesNotContain(impDoc.CurrentSpace.Layout.GetViewports(), v => !v.IsErased && v.Number > 1);

            // 2. Non-empty Model (LINE 0,0 100,50) + non-default CLAYER ("WALLS"): VP2 takes current layer and fits extents (row6b, row6d).
            CadDocument lineDoc = Blank();
            CadCommandSession lineSession = Session(lineDoc);
            Run(lineSession, "-LAYER", "M", "WALLS", "");
            Run(lineSession, "LINE", "0,0", "100,50", "");
            Run(lineSession, "TILEMODE", "0");
            DxfViewport lineVp2 = lineDoc.CurrentSpace.Layout.GetViewports().SingleOrDefault(v => v.Number == 2);
            Assert.NotNull(lineVp2);
            Assert.Equal("WALLS", lineVp2.Layer);
            Assert.Equal(50.0, lineVp2.ViewCenter.X, 6);
            Assert.Equal(25.0, lineVp2.ViewCenter.Y, 6);
            Assert.Equal(100.0 * 6.4 / 8.4, lineVp2.ViewHeight, 6);

            // 3. Metric unconfigured ($MEASUREMENT = 1, ISO A4 297x210, margins 20 / 7.5 -> printable 257x195): VP2 is 205.6 x 156.0 at (128.5, 97.5) (row6c).
            var metDb = new DxfDatabase("AC1027");
            metDb.SetHeader("$MEASUREMENT", new DxfTypedValue(70, "1"));
            CadDocument metDoc = CadDocument.From(metDb, "met-vp2.dxf");
            CadCommandSession met = Session(metDoc);
            Run(met, "TILEMODE", "0");
            DxfViewport metVp2 = metDoc.CurrentSpace.Layout.GetViewports().SingleOrDefault(v => v.Number == 2);
            Assert.NotNull(metVp2);
            Assert.Equal(128.5, metVp2.CenterPoint.X, 6);
            Assert.Equal(97.5, metVp2.CenterPoint.Y, 6);
            Assert.Equal(205.6, metVp2.Width, 6);
            Assert.Equal(156.0, metVp2.Height, 6);

            // 4. Configured layout at load (CreateMetric, no viewports) does NOT create VP2 on first visit (row6f).
            CadDocument confDoc = CadDocument.From(CadTemplate.CreateMetric(), "conf-no-vp2.dxf");
            CadCommandSession conf = Session(confDoc);
            Run(conf, "TILEMODE", "0");
            Assert.DoesNotContain(confDoc.CurrentSpace.Layout.GetViewports(), v => !v.IsErased && v.Number > 1);

            // 5. LAYOUTCREATEVIEWPORT 0 suppresses VP2 on Layout1 and -LAYOUT N L2, while turning it back to 1 creates VP2 on L3 (row6e).
            CadDocument lcvDoc = Blank();
            CadCommandSession lcv = Session(lcvDoc);
            Run(lcv, "LAYOUTCREATEVIEWPORT", "2", "0");
            Assert.Contains("Requires 0 or 1 only, or option keyword.", lcv.History);
            Assert.Equal("0", Value(lcv, "(getvar \"LAYOUTCREATEVIEWPORT\")"));
            Run(lcv, "TILEMODE", "0");
            Assert.Single(lcvDoc.CurrentSpace.Layout.GetViewports(), v => v.Number == 1);
            Assert.DoesNotContain(lcvDoc.CurrentSpace.Layout.GetViewports(), v => !v.IsErased && v.Number > 1);

            Run(lcv, "-LAYOUT", "N", "L2");
            Run(lcv, "-LAYOUT", "S", "L2");
            Assert.DoesNotContain(lcvDoc.CurrentSpace.Layout.GetViewports(), v => !v.IsErased && v.Number > 1);

            Run(lcv, "LAYOUTCREATEVIEWPORT", "1");
            Run(lcv, "-LAYOUT", "N", "L3");
            Run(lcv, "-LAYOUT", "S", "L3");
            DxfViewport l3Vp2 = lcvDoc.CurrentSpace.Layout.GetViewports().SingleOrDefault(v => v.Number == 2);
            Assert.NotNull(l3Vp2);
            Assert.Equal(202.5, l3Vp2.CenterPoint.X, 6);
            Assert.Equal(128.5, l3Vp2.CenterPoint.Y, 6);
            Assert.Equal(405.0 * 0.8, l3Vp2.Width, 6);
            Assert.Equal(257.0 * 0.8, l3Vp2.Height, 6);
        }
    }
}
