using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit47 selection and group parity rows (rows 6, 7, 8, 9, 10, 11, 12, 14, 15, 19, 20),
    /// verified against AutoCAD 2021 headless accoreconsole transcripts.
    /// </summary>
    public sealed class Audit47SelectionGroupTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession MakeSessionWithAssocHatch(
            bool associative,
            out DxfPolyline boundary,
            out DxfHatch hatch
        )
        {
            CadDocument doc = CadDocument.From(new DxfDatabase("AC1027"), "assoc-hatch.dxf");
            CadCommandSession session = Session(doc);
            Run(session, "RECTANG", "0,0", "10,10");
            boundary = doc.ModelSpace.Block.OfType<DxfPolyline>().Single();
            Run(
                session,
                "-HATCH",
                "_A",
                "_A",
                associative ? "_Y" : "_N",
                Enter,
                "_S",
                new[] { boundary.Handle },
                Enter,
                Enter
            );
            hatch = doc.ModelSpace.Block.OfType<DxfHatch>().Single();
            Assert.Equal(associative, hatch.Associative);
            return session;
        }

        private static string[] Members(CadDocument document, string groupName) =>
            ((DxfGroup)document.Database.GroupDictionary.GetAt(groupName))
                .GetAllEntityIds()
                .Select(e => e.Handle)
                .ToArray();

        [Fact]
        public void Row06_PickStyle2_SelectingAssociativeHatchSelectsBoundary_AndBoundaryAloneDoesNot()
        {
            CadCommandSession session = MakeSessionWithAssocHatch(true, out DxfPolyline boundary, out DxfHatch hatch);
            CadDocument doc = session.Document;
            doc.PickStyle = 2;

            // Selecting associative hatch with PICKSTYLE=2 selects both hatch and boundary (AutoCAD 09:116-126: "2 found").
            int before = session.History.Count;
            Run(session, "SELECT", new[] { hatch.Handle }, Enter);
            Assert.Contains("2 found", session.History.Skip(before));
            Assert.Equal(2, session.PreviousSelection.Count);
            Assert.Contains(hatch.Handle, session.PreviousSelection);
            Assert.Contains(boundary.Handle, session.PreviousSelection);
            Assert.DoesNotContain(session.History.Skip(before), l => l.Contains("group"));

            // Picking the boundary alone does NOT expand to the hatch (AutoCAD probe: [PS2_PICK_BOUNDARY] (1)).
            doc.Selection.Clear();
            Run(session, "SELECT", new[] { boundary.Handle }, Enter);
            Assert.Single(session.PreviousSelection);
            Assert.Equal(boundary.Handle, session.PreviousSelection[0]);

            // PICKSTYLE=0 selects only the hatch (AutoCAD 09:137-147: "1 found").
            doc.PickStyle = 0;
            doc.Selection.Clear();
            Run(session, "SELECT", new[] { hatch.Handle }, Enter);
            Assert.Single(session.PreviousSelection);
            Assert.Equal(hatch.Handle, session.PreviousSelection[0]);
        }

        [Fact]
        public void Row06_PickStyle2_NonAssociativeHatchDoesNotExpand_AndFrozenBoundaryIsSkipped()
        {
            CadCommandSession nonAssoc = MakeSessionWithAssocHatch(false, out _, out DxfHatch nonAssocHatch);
            nonAssoc.Document.PickStyle = 2;
            Assert.Single(nonAssoc.Document.WithGroups(new[] { nonAssocHatch.Handle }));

            CadCommandSession assoc = MakeSessionWithAssocHatch(true, out DxfPolyline boundary, out DxfHatch hatch);
            assoc.Document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "L_FROZ", IsFrozen = true });
            boundary.Layer = "L_FROZ";
            assoc.Document.PickStyle = 2;
            Assert.Equal(new[] { hatch.Handle }, assoc.Document.WithGroups(new[] { hatch.Handle }));
        }

        [Fact]
        public void Row07_SelectGroup_HonoursSelectableFrozenLayersAndLoopsOnInvalidGroup()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L_OFF", IsOff = true });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L_FROZ", IsFrozen = true });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L_LOCK", IsLocked = true });

            var eVis = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "0" };
            var eOff = new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0)) { Layer = "L_OFF" };
            var eFroz = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0)) { Layer = "L_FROZ" };
            var eLock = new DxfLine(new GeoPoint3(0, 15, 0), new GeoPoint3(10, 15, 0)) { Layer = "L_LOCK" };
            var eHid = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(10, 20, 0)) { Layer = "0", Visible = false };
            db.ModelSpace.AppendEntity(eVis);
            db.ModelSpace.AppendEntity(eOff);
            db.ModelSpace.AppendEntity(eFroz);
            db.ModelSpace.AppendEntity(eLock);
            db.ModelSpace.AppendEntity(eHid);

            var gmix = new DxfGroup("Mix", true);
            db.GroupDictionary.SetAt("GMIX", gmix);
            gmix.Append(new DxfEntity[] { eVis, eOff, eFroz, eLock, eHid });

            var gnonsel = new DxfGroup("NonSel", false);
            db.GroupDictionary.SetAt("GNONSEL", gnonsel);
            gnonsel.Append(new DxfEntity[] { eVis });

            CadDocument doc = CadDocument.From(db, "gmix.dxf");
            CadCommandSession session = Session(doc);

            // AutoCAD 08:213-231: SELECT _G GMIX -> 4 found (vis, off, lock, hid; frozen excluded).
            int before = session.History.Count;
            Run(session, "SELECT", "_G", "GMIX", Enter);
            Assert.Contains("4 found", session.History.Skip(before));
            Assert.Equal(4, session.PreviousSelection.Count);
            Assert.Contains(eVis.Handle, session.PreviousSelection);
            Assert.Contains(eOff.Handle, session.PreviousSelection);
            Assert.Contains(eLock.Handle, session.PreviousSelection);
            Assert.Contains(eHid.Handle, session.PreviousSelection);
            Assert.DoesNotContain(eFroz.Handle, session.PreviousSelection);

            // WithGroups also filters frozen members.
            doc.PickStyle = 1;
            IReadOnlyList<string> expanded = doc.WithGroups(new[] { eVis.Handle });
            Assert.Equal(4, expanded.Count);
            Assert.DoesNotContain(eFroz.Handle, expanded);

            // AutoCAD 08:236-245: GNONSEL writes "That group is not selectable.", "Invalid group name.", stays at "Enter group name:".
            doc.Selection.Clear();
            before = session.History.Count;
            Run(session, "SELECT", "_G", "GNONSEL");
            string[] lines = session.History.Skip(before).ToArray();
            Assert.Contains("That group is not selectable.", lines);
            Assert.Contains("Invalid group name.", lines);
            Assert.Equal("Enter group name:", session.PromptText);

            // AutoCAD 01:527-531: Unknown group writes "Invalid group name." and stays at "Enter group name:".
            before = session.History.Count;
            Run(session, "NO_SUCH_GROUP");
            Assert.Contains("Invalid group name.", session.History.Skip(before));
            Assert.Equal("Enter group name:", session.PromptText);

            // Enter at "Enter group name:" writes "0 found" and returns to "Select objects:".
            before = session.History.Count;
            Run(session, Enter);
            Assert.Contains("0 found", session.History.Skip(before));
            Assert.Equal("Select objects:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void Row08_Select_KeepsLockedLayerEntities_DefaultPickAddIs2_AndImpliedOnlyWhenPickAdd2()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKED", IsLocked = true });
            var unlockedLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "0" };
            var lockedLine = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(10, 20, 0)) { Layer = "LOCKED" };
            db.ModelSpace.AppendEntity(unlockedLine);
            db.ModelSpace.AppendEntity(lockedLine);

            CadDocument doc = CadDocument.From(db, "select-locked.dxf");
            // AutoCAD 2021 default PICKADD is 2.
            Assert.Equal(2, doc.PickAdd);

            CadCommandSession session = Session(doc);

            // AutoCAD 01:710-729: SELECT _W over locked layer selects it with "1 found" and no locked message.
            int before = session.History.Count;
            Run(session, "SELECT", "_W", "-1,19", "11,21", Enter);
            string[] selectOut = session.History.Skip(before).ToArray();
            Assert.Contains("1 found", selectOut);
            Assert.DoesNotContain(selectOut, l => l.Contains("locked layer"));
            Assert.Equal(new[] { lockedLine.Handle }, session.PreviousSelection);
            Assert.Equal(new[] { lockedLine.Handle }, doc.Selection.Handles.ToArray());

            // ERASE _P then reports "1 was on a locked layer." and does not erase it.
            doc.Selection.Clear();
            before = session.History.Count;
            Run(session, "ERASE", "_P", Enter);
            Assert.Contains("1 was on a locked layer.", session.History.Skip(before));
            Assert.NotNull(doc.FindEntity(lockedLine.Handle));

            // AutoCAD 10:83-132 & probe:351-396: typed SELECT keeps implied selection (_I) ONLY when PICKADD=2.
            foreach (int pa in new[] { 0, 1, 2, 3 })
            {
                doc.PickAdd = pa;
                doc.Selection.Clear();
                Run(session, "SELECT", "5,0", Enter);
                Assert.Single(session.PreviousSelection);
                Assert.Equal(pa == 2 ? 1 : 0, doc.Selection.Count);
            }
        }

        [Fact]
        public void Row09_WPolygonAndCPolygon_RefuseSelfIntersectingAndZeroLengthPoints()
        {
            CadDocument doc = Blank();
            doc.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            CadCommandSession session = Session(doc);

            foreach (string mode in new[] { "_WP", "_CP" })
            {
                Run(session, "SELECT", mode, "0,0", "10,10", "10,0");
                int before = session.History.Count;
                Run(session, "0,10");
                Assert.Contains("Invalid point, polygon segments cannot intersect.", session.History.Skip(before));
                Assert.Equal("Specify endpoint of line or [Undo]:", session.PromptText);

                // Zero-length segment also refused (AutoCAD probe:507-510).
                before = session.History.Count;
                Run(session, "10,0");
                Assert.Contains("Invalid point, polygon segment is zero length.", session.History.Skip(before));
                Assert.Equal("Specify endpoint of line or [Undo]:", session.PromptText);
                Run(session, Esc);
            }

            // Closing-edge crossing also refused (AutoCAD probe:416-428).
            Run(session, "SELECT", "_WP", "0,0", "10,0", "10,10", "5,10");
            int beforeClose = session.History.Count;
            Run(session, "5,-5");
            Assert.Contains("Invalid point, polygon segments cannot intersect.", session.History.Skip(beforeClose));
            Run(session, Esc);
        }

        [Fact]
        public void Row10_WindowCrossingAndWPolygonAreLimitedToTheCurrentView_WhileCPolygonAndFenceAreNot()
        {
            var db = new DxfDatabase("AC1027");
            var visible = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var offscreen = new DxfLine(new GeoPoint3(500, 500, 0), new GeoPoint3(510, 500, 0));
            db.ModelSpace.AppendEntity(visible);
            db.ModelSpace.AppendEntity(offscreen);
            CadDocument doc = CadDocument.From(db, "inview.dxf");
            CadCommandSession session = Session(doc);

            // Establish a view covering roughly [-5,-5]..[15,5] so (500,500) is offscreen.
            var view = new CadView(800, 600);
            view.ZoomTo(new DisplayBox(-5, -5, 15, 5), 0.0);
            session.View = view;

            // Corrected from the original audit47 row 10 probe (07-deep-probes:462-480), where (500,500) was entmade
            // without REGEN/ZOOM _E and therefore sat outside accoreconsole's initial virtual screen
            // VSMIN=(-58,-33)..VSMAX=(65.6,37). Re-measured in AutoCAD 2021 after REGEN / ZOOM _E
            // (sel49-acad/probe2.utf8.txt): W, C and WP are held to the current view (NIL / 0 found offscreen),
            // whereas CP and F are not held to the current view and find the offscreen line in both ssget and SELECT.
            Assert.Equal("nil", LispEntityTests.Value(session, "(ssget \"_W\" '(495 495) '(515 505))"));
            Assert.Equal("nil", LispEntityTests.Value(session, "(ssget \"_C\" '(495 495) '(515 505))"));
            Assert.Equal(
                "nil",
                LispEntityTests.Value(session, "(ssget \"_WP\" '((495 495) (515 495) (515 505) (495 505)))")
            );
            Assert.Equal(
                "1",
                LispEntityTests.Value(session, "(sslength (ssget \"_CP\" '((495 495) (515 495) (515 505) (495 505))))")
            );
            Assert.Equal("1", LispEntityTests.Value(session, "(sslength (ssget \"_F\" '((505 495) (505 505))))"));

            // Onscreen still succeeds.
            Assert.Equal(
                "1",
                LispEntityTests.Value(session, "(sslength (ssget \"_CP\" '((-1 -1) (11 -1) (11 1) (-1 1))))")
            );
            Assert.Equal("1", LispEntityTests.Value(session, "(sslength (ssget \"_F\" '((5 -2) (5 2))))"));

            // Interactive SELECT matches ssget: W/C/WP offscreen find 0; CP/F offscreen find 1.
            doc.Selection.Clear();
            int before = session.History.Count;
            Run(session, "SELECT", "_W", "495,495", "515,505", Enter);
            Assert.Contains("0 found", session.History.Skip(before));

            doc.Selection.Clear();
            before = session.History.Count;
            Run(session, "SELECT", "_C", "495,495", "515,505", Enter);
            Assert.Contains("0 found", session.History.Skip(before));

            doc.Selection.Clear();
            before = session.History.Count;
            Run(session, "SELECT", "_WP", "495,495", "515,495", "515,505", "495,505", Enter, Enter);
            Assert.Contains("0 found", session.History.Skip(before));

            doc.Selection.Clear();
            before = session.History.Count;
            Run(session, "SELECT", "_CP", "495,495", "515,495", "515,505", "495,505", Enter, Enter);
            Assert.Contains("1 found", session.History.Skip(before));
            Assert.Equal(new[] { offscreen.Handle }, session.PreviousSelection);

            doc.Selection.Clear();
            before = session.History.Count;
            Run(session, "SELECT", "_F", "505,495", "505,505", Enter, Enter);
            Assert.Contains("1 found", session.History.Skip(before));
            Assert.Equal(new[] { offscreen.Handle }, session.PreviousSelection);
        }

        [Fact]
        public void Row11_SelectSimilar_UpdatesPreviousSelectionSet()
        {
            var db = new DxfDatabase("AC1027");
            var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var l2 = new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0));
            var l3 = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0));
            db.ModelSpace.AppendEntity(l1);
            db.ModelSpace.AppendEntity(l2);
            db.ModelSpace.AppendEntity(l3);
            CadDocument doc = CadDocument.From(db, "similar-prev.dxf");
            CadCommandSession session = Session(doc);

            // AutoCAD 03:325-338: SELECTSIMILAR updates both _I and _P.
            Run(session, "SELECTSIMILARMODE", "0", "SELECTSIMILAR", new[] { l1.Handle }, Enter);
            Assert.Equal(3, doc.Selection.Count);
            Assert.Equal(3, session.PreviousSelection.Count);
            Assert.Equal("3", LispEntityTests.Value(session, "(sslength (ssget \"_P\"))"));
        }

        [Fact]
        public void Row12_MinusGroupCreateRedefine_OrderReverse_AddPickStyle_RemoveUnable_GroupEditSingleOption()
        {
            var db = new DxfDatabase("AC1027");
            var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var l2 = new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0));
            var l3 = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0));
            var l4 = new DxfLine(new GeoPoint3(0, 15, 0), new GeoPoint3(10, 15, 0));
            db.ModelSpace.AppendEntity(l1);
            db.ModelSpace.AppendEntity(l2);
            db.ModelSpace.AppendEntity(l3);
            db.ModelSpace.AppendEntity(l4);
            CadDocument doc = CadDocument.From(db, "group-row12.dxf");
            CadCommandSession session = Session(doc);

            // Create G1 with 1 member (silent in -GROUP Create per AutoCAD 04b:111-126).
            Run(session, "-GROUP", "_C", "G1", "First", new[] { l1.Handle }, Enter);

            // (b) -GROUP Order with < 2 members refuses with "Less than 2 members, nothing to order."
            int before = session.History.Count;
            Run(session, "-GROUP", "_O", "G1");
            Assert.Contains("Less than 2 members, nothing to order.", session.History.Skip(before));
            Assert.False(session.IsRunning);

            // (a) -GROUP Create existing name asks "Redefine it? <N>". N keeps original; Y redefines.
            before = session.History.Count;
            Run(session, "-GROUP", "_C", "G1");
            Assert.Contains("Group G1 already exists.", session.History.Skip(before));
            Assert.Equal("Redefine it? <N>", session.PromptText);
            Run(session, "_N");
            Assert.False(session.IsRunning);
            Assert.Equal("First", ((DxfGroup)doc.Database.GroupDictionary.GetAt("G1")).Description);

            Run(session, "-GROUP", "_C", "G1", "_Y", "Redefined", new[] { l1.Handle, l2.Handle }, Enter);
            Assert.Equal("Redefined", ((DxfGroup)doc.Database.GroupDictionary.GetAt("G1")).Description);
            Assert.Equal(2, Members(doc, "G1").Length);

            // (b) -GROUP Order Reverse order reverses members and prints "Object order has been reversed."
            string[] beforeOrder = Members(doc, "G1");
            before = session.History.Count;
            Run(session, "-GROUP", "_O", "G1", "_R");
            Assert.Contains("Object order has been reversed.", session.History.Skip(before));
            Assert.Equal(Enumerable.Reverse(beforeOrder).ToArray(), Members(doc, "G1"));

            // (c) -GROUP Add keeps PICKSTYLE bit 1 expansion (picking l3 expands G2={l3,l4} and adds both to G1).
            Run(session, "-GROUP", "_C", "G2", "Pair", new[] { l3.Handle, l4.Handle }, Enter);
            doc.PickStyle = 1;
            Run(session, "-GROUP", "_A", "G1", new[] { l3.Handle }, Enter);
            Assert.Equal(4, Members(doc, "G1").Length);
            Assert.Contains(l4.Handle, Members(doc, "G1"));

            // (c) -GROUP Remove non-member prints "1 found, unable to remove" and "Nothing selected." on Enter.
            before = session.History.Count;
            Run(session, "-GROUP", "_R", "G2", new[] { l1.Handle }, Enter);
            string[] remOut = session.History.Skip(before).ToArray();
            Assert.Contains("1 found, unable to remove", remOut);
            Assert.Contains("Nothing selected.", remOut);

            // (d) GROUPEDIT exits immediately after one option (no infinite loop).
            Run(session, "GROUPEDIT", "_N", "G2", "_REN", "G2_REN");
            Assert.False(session.IsRunning);
            Assert.True(doc.Database.GroupDictionary.Contains("G2_REN"));
            Assert.False(doc.Database.GroupDictionary.Contains("G2"));
        }

        [Fact]
        public void Row14_Select_ListsAndAcceptsSubobjectAndObjectOptions()
        {
            CadDocument doc = Blank();
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            doc.Database.ModelSpace.AppendEntity(line);
            CadCommandSession session = Session(doc);

            int before = session.History.Count;
            Run(session, "SELECT", "?");
            Assert.Contains(
                "Expects a point or Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon/Group/Add/Remove/Multiple/Previous/Undo/AUto/SIngle/SUbobject/Object",
                session.History.Skip(before)
            );

            before = session.History.Count;
            Run(session, "_SU", "_O", "5,0", Enter);
            Assert.DoesNotContain("*Invalid selection*", session.History.Skip(before));
            Assert.Equal(new[] { line.Handle }, session.PreviousSelection);
        }

        [Fact]
        public void Row15_SelectLastAndSsgetL_IncludeHiddenObjects_AndSsgetASkipsVpFrozenAndTakesViewport1()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L_OFF", IsOff = true });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "L_FROZ", IsFrozen = true });
            var vis = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "0" };
            var hidden = new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0)) { Layer = "0", Visible = false };
            var off = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0)) { Layer = "L_OFF" };
            var froz = new DxfLine(new GeoPoint3(0, 15, 0), new GeoPoint3(10, 15, 0)) { Layer = "L_FROZ" };
            db.ModelSpace.AppendEntity(vis);
            db.ModelSpace.AppendEntity(hidden);
            db.ModelSpace.AppendEntity(off);
            db.ModelSpace.AppendEntity(froz);

            CadDocument doc = CadDocument.From(db, "last-hidden.dxf");
            CadCommandSession session = Session(doc);

            // AutoCAD 01:320-329 & probe:134-150: SELECT _L and (ssget "_L") pick hidden entity, skipping OFF and FROZEN.
            Run(session, "SELECT", "_L", Enter);
            Assert.Equal(new[] { hidden.Handle }, session.PreviousSelection);
            Assert.Equal(
                "\"" + hidden.Handle + "\"",
                LispEntityTests.Value(session, "(cdr (assoc 5 (entget (ssname (ssget \"_L\") 0))))")
            );

            // (ssget "_A") skips VP-frozen layers and takes Paper Viewport 1.
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "VP_F" });
            var vpFrozenLine = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(10, 20, 0)) { Layer = "VP_F" };
            db.ModelSpace.AppendEntity(vpFrozenLine);

            CadSpace layout = doc.Spaces.First(s => !s.IsModel);
            Assert.True(doc.ShowSpace(layout).Succeeded);
            Run(session, "MVIEW", "0,0", "100,80");
            DxfViewport vp1 = layout.Block.OfType<DxfViewport>().First(v => v.Number == 1);
            DxfViewport vp2 = layout.Block.OfType<DxfViewport>().First(v => v.Number > 1);
            vp2.FreezeLayersInViewport(new[] { db.LayerTable["VP_F"] });
            var paperLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0));
            layout.Block.AppendEntity(paperLine);

            // AutoCAD 2021, accoreconsole: (ssget "_A") and "_X" hold the viewport 69 = 1 of each layout.
            string paperHandles = LispEntityTests.Value(
                session,
                "(progn (setq s (ssget \"_A\") i 0 out \"\") (while (< i (sslength s)) (setq out (strcat out \",\" (cdr (assoc 5 (entget (ssname s i)))))) (setq i (1+ i))) out)"
            );
            Assert.Contains(vp1.Handle, paperHandles);
            Assert.Contains(paperLine.Handle, paperHandles);

            // In Model Space through vp2: (ssget "_A") must NOT include VP-frozen layer VP_F.
            Assert.True(doc.EnterViewport(vp2.Handle));
            string msHandles = LispEntityTests.Value(
                session,
                "(progn (setq s (ssget \"_A\") i 0 out \"\") (while (< i (sslength s)) (setq out (strcat out \",\" (cdr (assoc 5 (entget (ssname s i)))))) (setq i (1+ i))) out)"
            );
            Assert.DoesNotContain(vpFrozenLine.Handle, msHandles);
            Assert.Contains(vis.Handle, msHandles);
        }

        [Fact]
        public void Row19_SelectionCountMessages_MultipleRemoveEmptyAndGroupCount()
        {
            var db = new DxfDatabase("AC1027");
            var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var l2 = new DxfLine(new GeoPoint3(20, 0, 0), new GeoPoint3(30, 0, 0));
            var l3 = new DxfLine(new GeoPoint3(40, 0, 0), new GeoPoint3(50, 0, 0));
            db.ModelSpace.AppendEntity(l1);
            db.ModelSpace.AppendEntity(l2);
            db.ModelSpace.AppendEntity(l3);

            var g1 = new DxfGroup("G1", true);
            db.GroupDictionary.SetAt("G1", g1);
            g1.Append(new DxfEntity[] { l2, l3 });

            CadDocument doc = CadDocument.From(db, "counts.dxf");
            CadCommandSession session = Session(doc);
            doc.PickStyle = 1;

            // (a) SELECT _M writes "N selected, ..." and reports duplicates when picking same spot twice.
            int before = session.History.Count;
            Run(session, "SELECT", "_M", "5,0", "5,0", "99,99", Enter, Enter);
            Assert.Contains("3 selected, 2 found (1 duplicate)", session.History.Skip(before));

            // (b) SELECT _R on empty selection writes "1 found" (not "1 found, 0 removed, 0 total").
            doc.Selection.Clear();
            before = session.History.Count;
            Run(session, "SELECT", "_R", "_W", "-1,-1", "11,1", Enter);
            Assert.Contains("1 found", session.History.Skip(before));
            Assert.DoesNotContain("1 found, 0 removed, 0 total", session.History.Skip(before));

            // (c) Picking a group with PICKSTYLE=1 appends ", 1 group" on Add and Remove.
            doc.Selection.Clear();
            before = session.History.Count;
            Run(session, "SELECT", "25,0");
            Assert.Contains("2 found, 1 group", session.History.Skip(before));
            before = session.History.Count;
            Run(session, "_R", "25,0", Enter);
            Assert.Contains("2 found, 2 removed, 1 group, 0 total", session.History.Skip(before));
        }

        [Fact]
        public void Row20_GroupWordingAndListFormat_MatchAutoCad2021()
        {
            var db = new DxfDatabase("AC1027");
            var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var l2 = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0));
            db.ModelSpace.AppendEntity(l1);
            db.ModelSpace.AppendEntity(l2);
            CadDocument doc = CadDocument.From(db, "group-wording.dxf");
            CadCommandSession session = Session(doc);

            // -GROUP Create is silent; creates named G1 and unnamed *A1.
            int before = session.History.Count;
            Run(session, "-GROUP", "_C", "G1", "First desc", new[] { l1.Handle }, Enter);
            Assert.DoesNotContain(session.History.Skip(before), l => l.Contains("has been created"));
            Run(session, "-GROUP", "_C", "*", "Unnamed desc", new[] { l2.Handle }, Enter);

            // -GROUP ? * prints Selectable column, Description: prefix, and omits unnamed *A1.
            before = session.History.Count;
            Run(session, "-GROUP", "?", "*");
            string[] listOut = session.History.Skip(before).ToArray();
            Assert.Contains("Defined groups.                 Selectable", listOut);
            Assert.Contains("  G1                              Yes", listOut);
            Assert.Contains("Description: First desc", listOut);
            Assert.DoesNotContain(listOut, l => l.Contains("*A1"));

            // -GROUP Selectable uses AutoCAD's exact prompt wording.
            Run(session, "-GROUP", "_S", "G1");
            Assert.Equal("This group is selectable, do you want to change it [Yes/No]? <Y>", session.PromptText);
            Run(session, "_Y");
            Run(session, "-GROUP", "_S", "G1");
            Assert.Equal("This group is not selectable. do you want to change it [Yes/No]? <Y>", session.PromptText);
            Run(session, "_Y");

            // Nonexistent group -> "Group G3 is not defined.", invalid name -> "*Invalid*".
            before = session.History.Count;
            Run(session, "-GROUP", "_S", "G3");
            Assert.Contains("Group G3 is not defined.", session.History.Skip(before));
            before = session.History.Count;
            Run(session, "A/B");
            Assert.Contains("*Invalid*", session.History.Skip(before));
            Run(session, Esc);

            // GROUPEDIT -> REName includes default <currentName>.
            Run(session, "GROUPEDIT", "_N", "G1", "_REN");
            Assert.Equal("Enter a new name for group or [?] <G1>:", session.PromptText);
            Run(session, "G1_REN");

            // UNGROUP prints "Group G1_REN exploded." (no quotes, no "has been").
            before = session.History.Count;
            Run(session, "UNGROUP", "_N", "G1_REN");
            Assert.Contains("Group G1_REN exploded.", session.History.Skip(before));

            // -GROUP Explode is silent.
            Run(session, "-GROUP", "_C", "G2", "", new[] { l1.Handle }, Enter);
            before = session.History.Count;
            Run(session, "-GROUP", "_E", "G2");
            Assert.DoesNotContain(session.History.Skip(before), l => l.Contains("exploded"));
        }

        [Fact]
        public void Row20_MinusGroupList_SortsDeterministicallyMatchingAutoCadOrder()
        {
            var db = new DxfDatabase("AC1027");
            var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            db.ModelSpace.AppendEntity(l1);

            // Add groups in reverse/mixed order, including '-', '\'', '$', '_' and digits.
            foreach (
                string name in new[] { "GEMPTY", "G_NODE", "coop", "co-op", "AA", "A_B", "A1", "A-B", "A'C", "A$B" }
            )
            {
                var g = new DxfGroup("", true);
                db.GroupDictionary.SetAt(name, g);
                g.Append(l1);
            }

            CadDocument doc = CadDocument.From(db, "group-sort.dxf");
            CadCommandSession session = Session(doc);
            int before = session.History.Count;
            Run(session, "-GROUP", "?", "*");

            string[] listed = session
                .History.Skip(before)
                .Where(l => l.StartsWith("  ", StringComparison.Ordinal))
                .Select(l => l.Trim().Split(' ')[0])
                .ToArray();

            // AutoCAD 2021 (probe-r2b.utf8.txt:227-242): lowercase-folded ordinal order, identical on net48 and net8.
            Assert.Equal(new[] { "A$B", "A'C", "A-B", "A1", "A_B", "AA", "co-op", "coop", "G_NODE", "GEMPTY" }, listed);
        }

        [Fact]
        public void Row12b_MinusGroupOrder_CountPromptHasNoDefault_AndEnterCancelsWithoutReordering()
        {
            var db = new DxfDatabase("AC1027");
            var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var l2 = new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0));
            var l3 = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0));
            var l4 = new DxfLine(new GeoPoint3(0, 15, 0), new GeoPoint3(10, 15, 0));
            db.ModelSpace.AppendEntity(l1);
            db.ModelSpace.AppendEntity(l2);
            db.ModelSpace.AppendEntity(l3);
            db.ModelSpace.AppendEntity(l4);

            var g4 = new DxfGroup("Four", true);
            db.GroupDictionary.SetAt("G4", g4);
            g4.Append(new DxfEntity[] { l1, l2, l3, l4 });

            CadDocument doc = CadDocument.From(db, "group-order-enter.dxf");
            CadCommandSession session = Session(doc);
            string[] original = Members(doc, "G4");

            // AutoCAD 2021 (probe-r2.utf8.txt:119-128): no <1> default, and Enter cancels without reordering.
            Run(session, "-GROUP", "_O", "G4", "0", "2");
            Assert.Equal("Enter number of objects to reorder (1 - 2):", session.PromptText);
            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal(original, Members(doc, "G4"));

            // AutoCAD 2021 (probe-r2b.utf8.txt:258-263): maxMany=1 still prompts (1 - 1); Enter cancelling is assumed from the measured (1 - 2) case.
            Run(session, "-GROUP", "_O", "G4", "0", "3");
            Assert.Equal("Enter number of objects to reorder (1 - 1):", session.PromptText);
            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal(original, Members(doc, "G4"));

            // Explicit count "1" reorders as expected.
            Run(session, "-GROUP", "_O", "G4", "0", "3", "1");
            Assert.Equal(new[] { l2.Handle, l3.Handle, l4.Handle, l1.Handle }, Members(doc, "G4"));
        }

        [Fact]
        public void Row20_MinusGroupCreate_ValidatesGroupNameCharactersAndLengthAsAutoCad2021()
        {
            var db = new DxfDatabase("AC1027");
            var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            db.ModelSpace.AppendEntity(l1);
            CadDocument doc = CadDocument.From(db, "group-names.dxf");
            CadCommandSession session = Session(doc);

            // AutoCAD 2021 (probe-r2c.utf8.txt): '.', '\'', '#', '@', '+', '~', '!', '(', '[', '{', '^', '&', '%', >31 chars refused with *Invalid*.
            Run(session, "-GROUP", "_C");

            foreach (
                string bad in new[] { "A.B", "A'C", "A#B", "A@B", "A+B", "A~B", "N1234567890123456789012345678901" }
            )
            {
                int before = session.History.Count;
                Run(session, bad);
                Assert.Contains("*Invalid*", session.History.Skip(before));
                Assert.Equal("Enter a group name or [?]:", session.PromptText);
            }

            Run(session, Esc);

            // Letters, digits, '$', '-', '_' up to 31 chars are accepted (probe-r2b.utf8.txt:187-218).
            foreach (string good in new[] { "T-1", "T_1", "T$1", "N123456789012345678901234567890" })
            {
                Run(session, "-GROUP", "_C", good, "", new[] { l1.Handle }, Enter);
                Assert.True(doc.Database.GroupDictionary.Contains(good));
            }
        }
    }
}
