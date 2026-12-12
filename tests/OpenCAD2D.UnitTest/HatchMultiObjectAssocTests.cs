using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Parity tests for multi-object associative hatches (ht70), measured against AutoCAD 2021
    /// (transcripts under <c>.claude/tmp/ht70-acad/probe2..4.utf8.txt</c>).
    /// </summary>
    public sealed class HatchMultiObjectAssocTests
    {
        private static (CadDocument Doc, DxfLine L1, DxfLine L2, DxfLine L3, DxfLine L4) FourLineRect(
            double x0 = 0.0,
            double y0 = 0.0,
            double x1 = 20.0,
            double y1 = 20.0,
            string name = "four-lines.dxf"
        )
        {
            var db = new DxfDatabase("AC1027");
            var l1 = new DxfLine(new GeoPoint3(x0, y0, 0), new GeoPoint3(x1, y0, 0));
            var l2 = new DxfLine(new GeoPoint3(x1, y0, 0), new GeoPoint3(x1, y1, 0));
            var l3 = new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x0, y1, 0));
            var l4 = new DxfLine(new GeoPoint3(x0, y1, 0), new GeoPoint3(x0, y0, 0));
            db.ModelSpace.AppendEntity(l1);
            db.ModelSpace.AppendEntity(l2);
            db.ModelSpace.AppendEntity(l3);
            db.ModelSpace.AppendEntity(l4);
            return (CadDocument.From(db, name), l1, l2, l3, l4);
        }

        private static (CadDocument Doc, DxfLine L1, DxfLine L2, DxfArc Arc, DxfLine L3) ThreeLineOneArc(
            double x0 = 0.0,
            double y0 = 80.0,
            string name = "line-arc.dxf"
        )
        {
            var db = new DxfDatabase("AC1027");
            var l1 = new DxfLine(new GeoPoint3(x0, y0, 0), new GeoPoint3(x0 + 20.0, y0, 0));
            var l2 = new DxfLine(new GeoPoint3(x0 + 20.0, y0, 0), new GeoPoint3(x0 + 20.0, y0 + 20.0, 0));
            var arc = new DxfArc(new GeoPoint3(x0 + 10.0, y0 + 20.0, 0), 10.0, 0.0, Math.PI);
            var l3 = new DxfLine(new GeoPoint3(x0, y0 + 20.0, 0), new GeoPoint3(x0, y0, 0));
            db.ModelSpace.AppendEntity(l1);
            db.ModelSpace.AppendEntity(l2);
            db.ModelSpace.AppendEntity(arc);
            db.ModelSpace.AppendEntity(l3);
            return (CadDocument.From(db, name), l1, l2, arc, l3);
        }

        [Fact]
        public void SelectObjects_FourLines_EntmodOneEndOpensWithNotClosed_ThenNeighbourRecloses()
        {
            // AutoCAD 2021 (probe2.utf8.txt A1):
            // - Before: ASSOC=1, AREA=400, 92=1 (External), 93=4, 97=4.
            // - entmod l2 end (20,20)->(30,25): no notice, ASSOC=1, 92=33 (External|NotClosed), 93=4 with updated edge, 97=4.
            // - entmod l3 start (20,20)->(30,25): no notice, ASSOC=1, 92=1 (External), 93=4, 97=4, AREA=550.
            var (doc, l1, l2, l3, l4) = FourLineRect(0, 0, 20, 20, "a1.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(
                session,
                "-HATCH",
                "P",
                "U",
                "0",
                "1",
                "N",
                "S",
                new[] { l1.Handle, l2.Handle, l3.Handle, l4.Handle },
                Enter,
                Enter
            );
            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(hatch.Associative);
            Assert.Equal(DxfHatchLoopTypes.External, hatch.LoopTypeAt(0));
            Assert.Equal(4, hatch.GetAssociatedObjectsAt(0).Count);
            Assert.Equal(400.0, hatch.Area, 4);

            // Open one end via AutoLISP entmod.
            int beforeOpen = session.History.Count;
            session.Feed(
                "(setq eg2 (entget (handent \""
                    + l2.Handle
                    + "\"))) (entmod (subst '(11 30.0 25.0 0.0) (assoc 11 eg2) eg2))"
            );
            Assert.True(hatch.Associative);
            Assert.DoesNotContain(session.History.Skip(beforeOpen), line =>
                line.Contains(CadHatchAssociation.DisassociatedNotice)
            );
            Assert.Equal(DxfHatchLoopTypes.External | DxfHatchLoopTypes.NotClosed, hatch.LoopTypeAt(0));
            DxfHatchLoop openLoop = hatch.GetLoopAt(0);
            Assert.False(openLoop.IsPolyline);
            Assert.Equal(4, openLoop.Curves.Count);
            Assert.Equal(4, hatch.GetAssociatedObjectsAt(0).Count);
            GeoLine3 movedEdge = Assert.IsType<GeoLine3>(openLoop.Curves[1]);
            Assert.Equal(20.0, movedEdge.StartPoint.X, 6);
            Assert.Equal(0.0, movedEdge.StartPoint.Y, 6);
            Assert.Equal(30.0, movedEdge.EndPoint.X, 6);
            Assert.Equal(25.0, movedEdge.EndPoint.Y, 6);

            // Re-close by moving neighbour l3's start to (30, 25).
            int beforeClose = session.History.Count;
            session.Feed(
                "(setq eg3 (entget (handent \""
                    + l3.Handle
                    + "\"))) (entmod (subst '(10 30.0 25.0 0.0) (assoc 10 eg3) eg3))"
            );
            Assert.True(hatch.Associative);
            Assert.DoesNotContain(session.History.Skip(beforeClose), line =>
                line.Contains(CadHatchAssociation.DisassociatedNotice)
            );
            Assert.Equal(DxfHatchLoopTypes.External, hatch.LoopTypeAt(0));
            Assert.Equal(4, hatch.GetLoopAt(0).Curves.Count);
            Assert.Equal(4, hatch.GetAssociatedObjectsAt(0).Count);
            Assert.Equal(550.0, hatch.Area, 4);
        }

        [Fact]
        public void SelectObjects_FourLines_StretchCorner_StaysClosedAndUpdatesArea()
        {
            // AutoCAD 2021 (probe2.utf8.txt A2): STRETCH corner (60,20) by (10,5) -> ASSOC=1, 92=1, 93=4, 97=4, AREA=550.
            var (doc, l1, l2, l3, l4) = FourLineRect(40, 0, 60, 20, "a2.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(
                session,
                "-HATCH",
                "P",
                "U",
                "0",
                "1",
                "N",
                "S",
                new[] { l1.Handle, l2.Handle, l3.Handle, l4.Handle },
                Enter,
                Enter
            );
            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.Equal(400.0, hatch.Area, 4);

            Run(session, "STRETCH", "C", P(65, 25), P(55, 15), Enter, P(0, 0), P(10, 5));
            Assert.True(hatch.Associative);
            Assert.Equal(DxfHatchLoopTypes.External, hatch.LoopTypeAt(0));
            Assert.Equal(4, hatch.GetLoopAt(0).Curves.Count);
            Assert.Equal(4, hatch.GetAssociatedObjectsAt(0).Count);
            Assert.Equal(550.0, hatch.Area, 4);
        }

        [Fact]
        public void SelectObjects_FourLines_MoveOneLineAwayInwardAndBack_KeepsAssociativityAndUpdatesNotClosed()
        {
            // AutoCAD 2021 (probe2.utf8.txt A3 & probe4.utf8.txt Q3):
            // - MOVE l2 (+10,0): ASSOC=1, no notice, 92=33 (External|NotClosed), 93=4, 97=4, edge 2 at x=110.
            // - MOVE l2 (-15,0) inward crossing top/bottom: ASSOC=1, STILL 92=33 (no intersection trimming!), 93=4, edge 2 at x=95.
            // - MOVE l2 (+5,0) back to x=100: ASSOC=1, 92=1 (External), 93=4, 97=4, AREA=400.
            // - With HPGAPTOL=5 and MOVE l2 (+2,0): STILL 92=33 (Select objects ignores HPGAPTOL).
            var (doc, l1, l2, l3, l4) = FourLineRect(80, 0, 100, 20, "a3.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(
                session,
                "-HATCH",
                "P",
                "U",
                "0",
                "1",
                "N",
                "S",
                new[] { l1.Handle, l2.Handle, l3.Handle, l4.Handle },
                Enter,
                Enter
            );
            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.Equal(400.0, hatch.Area, 4);

            int beforeMove = session.History.Count;
            Run(session, "MOVE", new[] { l2.Handle }, Enter, P(0, 0), P(10, 0));
            Assert.True(hatch.Associative);
            Assert.DoesNotContain(session.History.Skip(beforeMove), line =>
                line.Contains(CadHatchAssociation.DisassociatedNotice)
            );
            Assert.Equal(DxfHatchLoopTypes.External | DxfHatchLoopTypes.NotClosed, hatch.LoopTypeAt(0));
            DxfHatchLoop openLoop = hatch.GetLoopAt(0);
            Assert.Equal(4, openLoop.Curves.Count);
            Assert.Equal(4, hatch.GetAssociatedObjectsAt(0).Count);
            GeoLine3 edgeAway = Assert.IsType<GeoLine3>(openLoop.Curves[1]);
            Assert.Equal(110.0, edgeAway.StartPoint.X, 6);
            Assert.Equal(110.0, edgeAway.EndPoint.X, 6);

            // Undo MOVE restores closed External loop (Area = 400); Redo restores External | NotClosed.
            doc.Undo();
            DxfHatch undone = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(undone.Associative);
            Assert.Equal(DxfHatchLoopTypes.External, undone.LoopTypeAt(0));
            Assert.Equal(400.0, undone.Area, 4);
            doc.Redo();
            hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(hatch.Associative);
            Assert.Equal(DxfHatchLoopTypes.External | DxfHatchLoopTypes.NotClosed, hatch.LoopTypeAt(0));

            // MOVE l2 inward by (-15, 0) to x=95 (crossing top/bottom): stays External|NotClosed with full unclipped edges.
            Run(session, "MOVE", new[] { l2.Handle }, Enter, P(0, 0), P(-15, 0));
            Assert.True(hatch.Associative);
            Assert.Equal(DxfHatchLoopTypes.External | DxfHatchLoopTypes.NotClosed, hatch.LoopTypeAt(0));
            DxfHatchLoop crossLoop = hatch.GetLoopAt(0);
            Assert.Equal(4, crossLoop.Curves.Count);
            GeoLine3 edgeInward = Assert.IsType<GeoLine3>(crossLoop.Curves[1]);
            Assert.Equal(95.0, edgeInward.StartPoint.X, 6);
            Assert.Equal(95.0, edgeInward.EndPoint.X, 6);

            // MOVE l2 back by (+5, 0) to x=100: re-closes and clears NotClosed.
            Run(session, "MOVE", new[] { l2.Handle }, Enter, P(0, 0), P(5, 0));
            Assert.True(hatch.Associative);
            Assert.Equal(DxfHatchLoopTypes.External, hatch.LoopTypeAt(0));
            Assert.Equal(4, hatch.GetAssociatedObjectsAt(0).Count);
            Assert.Equal(400.0, hatch.Area, 4);

            // With HPGAPTOL=5 and MOVE l2 (+2, 0): still External|NotClosed (no synthetic gap bridge).
            doc.HatchSettings.GapTolerance = 5.0;
            Run(session, "MOVE", new[] { l2.Handle }, Enter, P(0, 0), P(2, 0));
            Assert.True(hatch.Associative);
            Assert.Equal(DxfHatchLoopTypes.External | DxfHatchLoopTypes.NotClosed, hatch.LoopTypeAt(0));
            Assert.Equal(4, hatch.GetLoopAt(0).Curves.Count);
            GeoLine3 edgeGap = Assert.IsType<GeoLine3>(hatch.GetLoopAt(0).Curves[1]);
            Assert.Equal(102.0, edgeGap.StartPoint.X, 6);
        }

        [Fact]
        public void SelectObjects_FourLines_EraseOneLine_DisassociatesWhetherClosedOrAlreadyOpen()
        {
            // AutoCAD 2021 (probe2.utf8.txt A4 & probe3.utf8.txt P6):
            // - Closed then ERASE l2: prints notice, ASSOC=0, 92=1, 93=4, 97=0, AREA=400.
            // - Open (92=33) then ERASE l2: prints notice, ASSOC=0, 92=33, 93=4, 97=0.
            var (docA4, a1, a2, a3, a4) = FourLineRect(120, 0, 140, 20, "a4.dxf");
            CadCommandSession sA4 = Session(docA4);
            sA4.Tolerance = Tolerance.Default;
            Run(
                sA4,
                "-HATCH",
                "P",
                "U",
                "0",
                "1",
                "N",
                "S",
                new[] { a1.Handle, a2.Handle, a3.Handle, a4.Handle },
                Enter,
                Enter
            );
            DxfHatch hA4 = Assert.Single(docA4.ModelSpace.Block.OfType<DxfHatch>());

            int beforeA4 = sA4.History.Count;
            Run(sA4, "ERASE", new[] { a2.Handle }, Enter);
            Assert.False(hA4.Associative);
            Assert.Empty(hA4.GetAssociatedObjects());
            Assert.Equal(DxfHatchLoopTypes.External, hA4.LoopTypeAt(0));
            Assert.Equal(4, hA4.GetLoopAt(0).Curves.Count);
            Assert.Equal(400.0, hA4.Area, 4);
            Assert.Contains(CadHatchAssociation.DisassociatedNotice, sA4.History.Skip(beforeA4));

            // P6: open first, then ERASE.
            var (docP6, p1, p2, p3, p4) = FourLineRect(160, 80, 180, 100, "p6.dxf");
            CadCommandSession sP6 = Session(docP6);
            sP6.Tolerance = Tolerance.Default;
            Run(
                sP6,
                "-HATCH",
                "P",
                "U",
                "0",
                "1",
                "N",
                "S",
                new[] { p1.Handle, p2.Handle, p3.Handle, p4.Handle },
                Enter,
                Enter
            );
            DxfHatch hP6 = Assert.Single(docP6.ModelSpace.Block.OfType<DxfHatch>());

            Run(sP6, "MOVE", new[] { p2.Handle }, Enter, P(0, 0), P(10, 0));
            Assert.True(hP6.Associative);
            Assert.Equal(DxfHatchLoopTypes.External | DxfHatchLoopTypes.NotClosed, hP6.LoopTypeAt(0));

            int beforeP6 = sP6.History.Count;
            Run(sP6, "ERASE", new[] { p2.Handle }, Enter);
            Assert.False(hP6.Associative);
            Assert.Empty(hP6.GetAssociatedObjects());
            Assert.Equal(DxfHatchLoopTypes.External | DxfHatchLoopTypes.NotClosed, hP6.LoopTypeAt(0));
            Assert.Equal(4, hP6.GetLoopAt(0).Curves.Count);
            Assert.Contains(CadHatchAssociation.DisassociatedNotice, sP6.History.Skip(beforeP6));
        }

        [Fact]
        public void SelectObjects_ThreeLinesAndOneArc_StretchMoveOpenRecloseAndErase_MatchesAutoCad()
        {
            // AutoCAD 2021 (probe2.utf8.txt C1):
            // - Before: ASSOC=1, 92=1, 93=4 (3 lines + 1 arc), AREA=400 + pi*50 = 557.0796.
            // - STRETCH bottom by (0,-10): ASSOC=1, 92=1, AREA=600 + pi*50 = 757.0796.
            // - MOVE arc by (0,10): ASSOC=1, no notice, 92=33 (External|NotClosed), 93=4, arc center=(10,110), 97=4.
            // - MOVE arc back by (0,-10): ASSOC=1, 92=1, 93=4, AREA=757.0796.
            // - ERASE arc: notice, ASSOC=0, 92=1, 97=0, AREA=757.0796.
            var (doc, l1, l2, arc, l3) = ThreeLineOneArc(0, 80, "c1.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(
                session,
                "-HATCH",
                "P",
                "U",
                "0",
                "1",
                "N",
                "S",
                new[] { l1.Handle, l2.Handle, arc.Handle, l3.Handle },
                Enter,
                Enter
            );
            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(hatch.Associative);
            Assert.Equal(DxfHatchLoopTypes.External, hatch.LoopTypeAt(0));
            Assert.Equal(400.0 + Math.PI * 50.0, hatch.Area, 3);

            Run(session, "STRETCH", "C", P(-5, 75), P(25, 85), Enter, P(0, 0), P(0, -10));
            Assert.True(hatch.Associative);
            Assert.Equal(DxfHatchLoopTypes.External, hatch.LoopTypeAt(0));
            Assert.Equal(600.0 + Math.PI * 50.0, hatch.Area, 3);

            int beforeMove = session.History.Count;
            Run(session, "MOVE", new[] { arc.Handle }, Enter, P(0, 0), P(0, 10));
            Assert.True(hatch.Associative);
            Assert.DoesNotContain(session.History.Skip(beforeMove), line =>
                line.Contains(CadHatchAssociation.DisassociatedNotice)
            );
            Assert.Equal(DxfHatchLoopTypes.External | DxfHatchLoopTypes.NotClosed, hatch.LoopTypeAt(0));
            DxfHatchLoop openLoop = hatch.GetLoopAt(0);
            Assert.Equal(4, openLoop.Curves.Count);
            Assert.Equal(4, hatch.GetAssociatedObjectsAt(0).Count);
            GeoArc3 movedArc = Assert.IsType<GeoArc3>(openLoop.Curves[2]);
            Assert.Equal(10.0, movedArc.Center.X, 6);
            Assert.Equal(110.0, movedArc.Center.Y, 6);
            Assert.Equal(10.0, movedArc.Radius, 6);

            Run(session, "MOVE", new[] { arc.Handle }, Enter, P(0, 0), P(0, -10));
            Assert.True(hatch.Associative);
            Assert.Equal(DxfHatchLoopTypes.External, hatch.LoopTypeAt(0));
            Assert.Equal(600.0 + Math.PI * 50.0, hatch.Area, 3);

            int beforeErase = session.History.Count;
            Run(session, "ERASE", new[] { arc.Handle }, Enter);
            Assert.False(hatch.Associative);
            Assert.Empty(hatch.GetAssociatedObjects());
            Assert.Equal(DxfHatchLoopTypes.External, hatch.LoopTypeAt(0));
            Assert.Equal(600.0 + Math.PI * 50.0, hatch.Area, 3);
            Assert.Contains(CadHatchAssociation.DisassociatedNotice, session.History.Skip(beforeErase));
        }

        [Fact]
        public void SelectObjects_TwoOpenPolylines_MoveOpenAndMoveBack_MatchesAutoCad()
        {
            // AutoCAD 2021 (probe4.utf8.txt Q5): 2 open LWPOLYLINEs forming a 20x20 square.
            // MOVE p2 (-5,0) -> ASSOC=1, 92=33, 93=4 edges, 97=2 handles.
            // MOVE p2 (+5,0) -> ASSOC=1, 92=1, 93=4 edges, 97=2 handles, AREA=400.
            var db = new DxfDatabase("AC1027");
            var p1 = new DxfPolyline { Closed = false };
            p1.AddVertexAt(0, new GeoPoint2(140, 0), 0.0, 0.0, 0.0);
            p1.AddVertexAt(1, new GeoPoint2(160, 0), 0.0, 0.0, 0.0);
            p1.AddVertexAt(2, new GeoPoint2(160, 20), 0.0, 0.0, 0.0);
            var p2 = new DxfPolyline { Closed = false };
            p2.AddVertexAt(0, new GeoPoint2(160, 20), 0.0, 0.0, 0.0);
            p2.AddVertexAt(1, new GeoPoint2(140, 20), 0.0, 0.0, 0.0);
            p2.AddVertexAt(2, new GeoPoint2(140, 0), 0.0, 0.0, 0.0);
            db.ModelSpace.AppendEntity(p1);
            db.ModelSpace.AppendEntity(p2);
            CadDocument doc = CadDocument.From(db, "q5.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", "P", "U", "0", "1", "N", "S", new[] { p1.Handle, p2.Handle }, Enter, Enter);
            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(hatch.Associative);
            Assert.Equal(400.0, hatch.Area, 4);
            Assert.Equal(2, hatch.GetAssociatedObjectsAt(0).Count);

            Run(session, "MOVE", new[] { p2.Handle }, Enter, P(0, 0), P(-5, 0));
            Assert.True(hatch.Associative);
            Assert.Equal(DxfHatchLoopTypes.External | DxfHatchLoopTypes.NotClosed, hatch.LoopTypeAt(0));
            Assert.Equal(4, hatch.GetLoopAt(0).Curves.Count);
            Assert.Equal(2, hatch.GetAssociatedObjectsAt(0).Count);

            Run(session, "MOVE", new[] { p2.Handle }, Enter, P(0, 0), P(5, 0));
            Assert.True(hatch.Associative);
            Assert.Equal(DxfHatchLoopTypes.External, hatch.LoopTypeAt(0));
            Assert.Equal(4, hatch.GetLoopAt(0).Curves.Count);
            Assert.Equal(2, hatch.GetAssociatedObjectsAt(0).Count);
            Assert.Equal(400.0, hatch.Area, 4);
        }

        [Fact]
        public void SelectObjects_ReversedOrSwappedLinesAndCwArc_StayAssociativeOnOpenAndClosedEdits()
        {
            // AutoCAD 2021 (probe4.utf8.txt Q2 & probe3.utf8.txt P7):
            // - Swapping start/end of one line while loop stays closed keeps ASSOC=1, 92=1, AREA=400.
            // - Shuffled/reversed 4 lines opened by MOVE keep ASSOC=1, 92=33, 93=4, 97=4.
            var (docQ2, q1, q2, q3, q4) = FourLineRect(0, 0, 20, 20, "q2.dxf");
            CadCommandSession sQ2 = Session(docQ2);
            sQ2.Tolerance = Tolerance.Default;
            Run(
                sQ2,
                "-HATCH",
                "P",
                "U",
                "0",
                "1",
                "N",
                "S",
                new[] { q1.Handle, q3.Handle, q2.Handle, q4.Handle },
                Enter,
                Enter
            );
            DxfHatch hQ2 = Assert.Single(docQ2.ModelSpace.Block.OfType<DxfHatch>());
            Assert.Equal(400.0, hQ2.Area, 4);

            sQ2.Feed(
                "(setq eg (entget (handent \""
                    + q2.Handle
                    + "\"))) (entmod (subst '(10 20.0 20.0 0.0) (assoc 10 eg) (subst '(11 20.0 0.0 0.0) (assoc 11 eg) eg)))"
            );
            Assert.True(hQ2.Associative);
            Assert.Equal(DxfHatchLoopTypes.External, hQ2.LoopTypeAt(0));
            Assert.Equal(400.0, hQ2.Area, 4);

            Run(sQ2, "MOVE", new[] { q2.Handle }, Enter, P(0, 0), P(5, 0));
            Assert.True(hQ2.Associative);
            Assert.Equal(DxfHatchLoopTypes.External | DxfHatchLoopTypes.NotClosed, hQ2.LoopTypeAt(0));
            Assert.Equal(4, hQ2.GetLoopAt(0).Curves.Count);
            Assert.Equal(4, hQ2.GetAssociatedObjectsAt(0).Count);

            // AutoCAD 2021 (probe4.utf8.txt Q4): 3 lines + bottom CCW arc reversed in closed loop -> MOVE arc down
            // emits natural CCW arc edge with 92=33, ASSOC=1, 97=4.
            var dbQ4 = new DxfDatabase("AC1027");
            var ql1 = new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 20, 0));
            var ql2 = new DxfLine(new GeoPoint3(100, 20, 0), new GeoPoint3(120, 20, 0));
            var ql3 = new DxfLine(new GeoPoint3(120, 20, 0), new GeoPoint3(120, 0, 0));
            var qArc = new DxfArc(new GeoPoint3(110, 0, 0), 10.0, Math.PI, 2.0 * Math.PI);
            dbQ4.ModelSpace.AppendEntity(ql1);
            dbQ4.ModelSpace.AppendEntity(ql2);
            dbQ4.ModelSpace.AppendEntity(ql3);
            dbQ4.ModelSpace.AppendEntity(qArc);
            CadDocument docQ4 = CadDocument.From(dbQ4, "q4.dxf");
            CadCommandSession sQ4 = Session(docQ4);
            sQ4.Tolerance = Tolerance.Default;

            Run(
                sQ4,
                "-HATCH",
                "P",
                "U",
                "0",
                "1",
                "N",
                "S",
                new[] { ql1.Handle, ql2.Handle, ql3.Handle, qArc.Handle },
                Enter,
                Enter
            );
            DxfHatch hQ4 = Assert.Single(docQ4.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(hQ4.Associative);
            Assert.Equal(400.0 + Math.PI * 50.0, hQ4.Area, 3);

            Run(sQ4, "MOVE", new[] { qArc.Handle }, Enter, P(0, 0), P(0, -5));
            Assert.True(hQ4.Associative);
            Assert.Equal(DxfHatchLoopTypes.External | DxfHatchLoopTypes.NotClosed, hQ4.LoopTypeAt(0));
            DxfHatchLoop q4Open = hQ4.GetLoopAt(0);
            Assert.Equal(4, q4Open.Curves.Count);
            GeoArc3 arcEdge = Assert.IsType<GeoArc3>(q4Open.Curves[3]);
            Assert.Equal(110.0, arcEdge.Center.X, 6);
            Assert.Equal(-5.0, arcEdge.Center.Y, 6);
            Assert.Equal(10.0, arcEdge.Radius, 6);
            Assert.True(arcEdge.Normal.Z > 0.0);
        }

        [Fact]
        public void SelectObjects_FourLineIslandInsideClosedPolyline_MoveOpenBackAndEraseOneLine_MatchesAutoCad()
        {
            // AutoCAD 2021 (probe3.utf8.txt P5):
            // - Outer 40x40 PLINE + inner 20x20 4-LINE island selected via -HATCH _S: AREA=1200, loop 1 92=16 (Outermost).
            // - MOVE one island line (+5,0): ASSOC=1, no notice, loop 1 92=48 (Outermost|NotClosed), 93=4, 97=4.
            // - MOVE island line back (-5,0): ASSOC=1, loop 1 92=16, AREA=1200.
            // - ERASE one island line: ASSOC=1, no notice, loop 1 92=48 (Outermost|NotClosed), 93=3, 97=3.
            var db = new DxfDatabase("AC1027");
            var outer = new DxfPolyline { Closed = true };
            outer.AddVertexAt(0, new GeoPoint2(100, 80), 0.0, 0.0, 0.0);
            outer.AddVertexAt(1, new GeoPoint2(140, 80), 0.0, 0.0, 0.0);
            outer.AddVertexAt(2, new GeoPoint2(140, 120), 0.0, 0.0, 0.0);
            outer.AddVertexAt(3, new GeoPoint2(100, 120), 0.0, 0.0, 0.0);
            var l1 = new DxfLine(new GeoPoint3(110, 90, 0), new GeoPoint3(130, 90, 0));
            var l2 = new DxfLine(new GeoPoint3(130, 90, 0), new GeoPoint3(130, 110, 0));
            var l3 = new DxfLine(new GeoPoint3(130, 110, 0), new GeoPoint3(110, 110, 0));
            var l4 = new DxfLine(new GeoPoint3(110, 110, 0), new GeoPoint3(110, 90, 0));
            db.ModelSpace.AppendEntity(outer);
            db.ModelSpace.AppendEntity(l1);
            db.ModelSpace.AppendEntity(l2);
            db.ModelSpace.AppendEntity(l3);
            db.ModelSpace.AppendEntity(l4);
            CadDocument doc = CadDocument.From(db, "p5.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(
                session,
                "-HATCH",
                "P",
                "U",
                "0",
                "1",
                "N",
                "S",
                new[] { outer.Handle, l1.Handle, l2.Handle, l3.Handle, l4.Handle },
                Enter,
                Enter
            );
            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(hatch.Associative);
            Assert.Equal(2, hatch.NumberOfLoops);
            Assert.Equal(1200.0, hatch.Area, 4);
            Assert.Equal(DxfHatchLoopTypes.Outermost, hatch.LoopTypeAt(1));

            int beforeMove = session.History.Count;
            Run(session, "MOVE", new[] { l2.Handle }, Enter, P(0, 0), P(5, 0));
            Assert.True(hatch.Associative);
            Assert.DoesNotContain(session.History.Skip(beforeMove), line =>
                line.Contains(CadHatchAssociation.DisassociatedNotice)
            );
            Assert.Equal(2, hatch.NumberOfLoops);
            Assert.Equal(DxfHatchLoopTypes.External, hatch.LoopTypeAt(0));
            Assert.Equal(DxfHatchLoopTypes.Outermost | DxfHatchLoopTypes.NotClosed, hatch.LoopTypeAt(1));
            Assert.Equal(4, hatch.GetLoopAt(1).Curves.Count);
            Assert.Equal(4, hatch.GetAssociatedObjectsAt(1).Count);

            Run(session, "MOVE", new[] { l2.Handle }, Enter, P(0, 0), P(-5, 0));
            Assert.True(hatch.Associative);
            Assert.Equal(DxfHatchLoopTypes.Outermost, hatch.LoopTypeAt(1));
            Assert.Equal(1200.0, hatch.Area, 4);

            int beforeErase = session.History.Count;
            Run(session, "ERASE", new[] { l2.Handle }, Enter);
            Assert.True(hatch.Associative);
            Assert.DoesNotContain(session.History.Skip(beforeErase), line =>
                line.Contains(CadHatchAssociation.DisassociatedNotice)
            );
            Assert.Equal(2, hatch.NumberOfLoops);
            Assert.Equal(DxfHatchLoopTypes.Outermost | DxfHatchLoopTypes.NotClosed, hatch.LoopTypeAt(1));
            Assert.Equal(3, hatch.GetLoopAt(1).Curves.Count);
            Assert.Equal(3, hatch.GetAssociatedObjectsAt(1).Count);
        }

        [Fact]
        public void PickInternalPoint_FourLines_EntmodOpenDisassociates_InwardCrossUpdates_AndOpenedIslandDropsLoop()
        {
            // AutoCAD 2021 (probe3.utf8.txt P3, P4 & probe2.utf8.txt D1):
            // Pick-internal-point (derived/polyline) loops disassociate when an unconstrained outer boundary opens,
            // trim cleanly when a boundary line moves inward across adjacent lines, and drop an opened island loop.
            var (docP3, _, p3l2, _, _) = FourLineRect(0, 80, 20, 100, "p3.dxf");
            CadCommandSession sP3 = Session(docP3);
            sP3.Tolerance = Tolerance.Default;
            Run(sP3, "-HATCH", "P", "U", "0", "1", "N", P(10, 90), Enter);
            DxfHatch hP3 = Assert.Single(docP3.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(hP3.Associative);

            int beforeEntmod = sP3.History.Count;
            sP3.Feed(
                "(setq eg (entget (handent \""
                    + p3l2.Handle
                    + "\"))) (entmod (subst '(11 30.0 105.0 0.0) (assoc 11 eg) eg))"
            );
            Assert.False(hP3.Associative);
            Assert.Empty(hP3.GetAssociatedObjects());
            Assert.Equal(400.0, hP3.Area, 4);
            Assert.Contains(CadHatchAssociation.DisassociatedNotice, sP3.History.Skip(beforeEntmod));

            // P4: MOVE inward crossing -> trims to 15x20 = 300, stays associative.
            var (docP4, _, p4l2, _, _) = FourLineRect(40, 80, 60, 100, "p4.dxf");
            CadCommandSession sP4 = Session(docP4);
            sP4.Tolerance = Tolerance.Default;
            Run(sP4, "-HATCH", "P", "U", "0", "1", "N", P(50, 90), Enter);
            DxfHatch hP4 = Assert.Single(docP4.ModelSpace.Block.OfType<DxfHatch>());
            Run(sP4, "MOVE", new[] { p4l2.Handle }, Enter, P(0, 0), P(-5, 0));
            Assert.True(hP4.Associative);
            Assert.Equal(300.0, hP4.Area, 4);

            // D1: Pick internal point with 4-LINE island, MOVE one island line -> island loop dropped, outer stays associative (AREA=1600).
            var dbD1 = new DxfDatabase("AC1027");
            var outer = new DxfPolyline { Closed = true };
            outer.AddVertexAt(0, new GeoPoint2(160, 0), 0.0, 0.0, 0.0);
            outer.AddVertexAt(1, new GeoPoint2(200, 0), 0.0, 0.0, 0.0);
            outer.AddVertexAt(2, new GeoPoint2(200, 40), 0.0, 0.0, 0.0);
            outer.AddVertexAt(3, new GeoPoint2(160, 40), 0.0, 0.0, 0.0);
            var dl1 = new DxfLine(new GeoPoint3(170, 10, 0), new GeoPoint3(190, 10, 0));
            var dl2 = new DxfLine(new GeoPoint3(190, 10, 0), new GeoPoint3(190, 30, 0));
            var dl3 = new DxfLine(new GeoPoint3(190, 30, 0), new GeoPoint3(170, 30, 0));
            var dl4 = new DxfLine(new GeoPoint3(170, 30, 0), new GeoPoint3(170, 10, 0));
            dbD1.ModelSpace.AppendEntity(outer);
            dbD1.ModelSpace.AppendEntity(dl1);
            dbD1.ModelSpace.AppendEntity(dl2);
            dbD1.ModelSpace.AppendEntity(dl3);
            dbD1.ModelSpace.AppendEntity(dl4);
            CadDocument docD1 = CadDocument.From(dbD1, "d1.dxf");
            CadCommandSession sD1 = Session(docD1);
            sD1.Tolerance = Tolerance.Default;
            Run(sD1, "-HATCH", "P", "U", "0", "1", "N", P(165, 5), Enter);
            DxfHatch hD1 = Assert.Single(docD1.ModelSpace.Block.OfType<DxfHatch>());
            Assert.Equal(2, hD1.NumberOfLoops);
            Assert.Equal(1200.0, hD1.Area, 4);

            int beforeD1 = sD1.History.Count;
            Run(sD1, "MOVE", new[] { dl2.Handle }, Enter, P(0, 0), P(5, 0));
            Assert.True(hD1.Associative);
            Assert.Equal(1, hD1.NumberOfLoops);
            Assert.Equal(1600.0, hD1.Area, 4);
            Assert.DoesNotContain(sD1.History.Skip(beforeD1), line =>
                line.Contains(CadHatchAssociation.DisassociatedNotice)
            );
        }

        [Fact]
        public void Picked_LineArcSplineLine_MoveBottomOpen_DisassociatesWithNotice_AndWritesDerivedAndPixelSize()
        {
            // AutoCAD 2021 (ht70-review-acad/r1.utf8.txt I4):
            // Picked LINE+ARC+SPLINE+LINE writes 92 = 5 (External | Derived) and group 47 (pixel size).
            // MOVE bottom line by (0,-10) opens the boundary -> ASSOC = 0 with notice, keeps area ~7031.7477.
            var db = new DxfDatabase("AC1027");
            var bottom = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var arc = new DxfArc(new GeoPoint3(100, 25, 0), 25.0, -Math.PI / 2.0, Math.PI / 2.0);
            var spline = new DxfSpline(
                3,
                false,
                false,
                false,
                new[]
                {
                    new GeoPoint3(100, 50, 0),
                    new GeoPoint3(75, 70, 0),
                    new GeoPoint3(25, 70, 0),
                    new GeoPoint3(0, 50, 0),
                },
                new[] { 0.0, 0.0, 0.0, 0.0, 1.0, 1.0, 1.0, 1.0 },
                null,
                1E-10,
                1E-10
            );
            var left = new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(0, 0, 0));
            db.ModelSpace.AppendEntity(bottom);
            db.ModelSpace.AppendEntity(arc);
            db.ModelSpace.AppendEntity(spline);
            db.ModelSpace.AppendEntity(left);
            CadDocument doc = CadDocument.From(db, "i4.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", P(50, 25), Enter);
            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(hatch.Associative);
            Assert.Equal(DxfHatchLoopTypes.External | DxfHatchLoopTypes.Derived, hatch.LoopTypeAt(0));
            int hatchStart = CadHatchOrigin.AcDbHatchStart(hatch, out _, out IReadOnlyList<DxfTypedValue> groups);
            Assert.Contains(groups.Skip(hatchStart), g => g.TypeCode == 47);
            double areaBefore = hatch.Area;
            Assert.InRange(areaBefore, 7025.0, 7040.0);

            int beforeMove = session.History.Count;
            Run(session, "MOVE", new[] { bottom.Handle }, Enter, P(0, 0), P(0, -10));
            Assert.False(hatch.Associative);
            Assert.Empty(hatch.GetAssociatedObjects());
            Assert.Equal(DxfHatchLoopTypes.External | DxfHatchLoopTypes.Derived, hatch.LoopTypeAt(0));
            Assert.Equal(areaBefore, hatch.Area, 3);
            Assert.Contains(CadHatchAssociation.DisassociatedNotice, session.History.Skip(beforeMove));
        }

        [Fact]
        public void Picked_HalfEllipseAndOvershootingLine_MoveLineUp_StaysClosedTrimmedAndDerived()
        {
            // AutoCAD 2021 (ht70-review-acad/r1.utf8.txt I5):
            // Half ELLIPSE (center 50,0, major 50,0, ratio 0.5, 0..pi) + LINE (-10,0)-(110,0), picked at (50,10).
            // Before: 92 = 5 (External | Derived), AREA = 1963.4954.
            // MOVE line by (0,5): ASSOC = 1, 92 = 5 (closed, trimmed ellipse + trimmed line), AREA = 1466.8490.
            var db = new DxfDatabase("AC1027");
            var ellipse = new DxfEllipse(
                new GeoPoint3(50, 0, 0),
                GeoVector3.ZAxis,
                new GeoVector3(50, 0, 0),
                0.5,
                0.0,
                Math.PI
            );
            var line = new DxfLine(new GeoPoint3(-10, 0, 0), new GeoPoint3(110, 0, 0));
            db.ModelSpace.AppendEntity(ellipse);
            db.ModelSpace.AppendEntity(line);
            CadDocument doc = CadDocument.From(db, "i5.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", P(50, 10), Enter);
            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(hatch.Associative);
            Assert.Equal(DxfHatchLoopTypes.External | DxfHatchLoopTypes.Derived, hatch.LoopTypeAt(0));
            Assert.Equal(1963.4954, hatch.Area, 2);

            Run(session, "MOVE", new[] { line.Handle }, Enter, P(0, 0), P(0, 5));
            Assert.True(hatch.Associative);
            Assert.Equal(DxfHatchLoopTypes.External | DxfHatchLoopTypes.Derived, hatch.LoopTypeAt(0));
            Assert.Equal(0, (int)(hatch.LoopTypeAt(0) & DxfHatchLoopTypes.NotClosed));
            Assert.Equal(1466.8490, hatch.Area, 2);
        }

        [Fact]
        public void PreHt70PickedLoopsWithoutDerivedFlag_StillDisassociateOnOpenAndTrimOnCrossing()
        {
            // Legacy (pre-ht70) drawings saved picked spline/ellipse loops without the Derived bit (92 = 1)
            // and without group 47, but with a non-origin picked seed point inside the loop.
            void ClearDerivedBit(DxfHatch hatch)
            {
                DxfHatchLoop existing = hatch.GetLoopAt(0);
                IReadOnlyList<DxfEntity> sources = hatch.GetAssociatedObjectsAt(0);
                GeoPoint2[] seeds = Enumerable.Range(0, hatch.NumSeedPoints).Select(hatch.GetSeedPointAt).ToArray();
                hatch.RemoveLoopAt(0);
                hatch.AppendLoop(
                    CadHatchBoundaries.BuildEdgeLoop(
                        existing.LoopType & ~DxfHatchLoopTypes.Derived,
                        existing.Curves,
                        hatch.Normal,
                        hatch.Elevation
                    )
                );
                hatch.SetAssociatedObjects(new[] { sources });

                for (int s = hatch.NumSeedPoints - 1; s >= 0; s--)
                {
                    hatch.RemoveSeedPointAt(s);
                }

                foreach (GeoPoint2 seed in seeds)
                {
                    hatch.AppendSeedPoint(seed);
                }
            }

            // Legacy I4 (without Derived): opening bottom line still disassociates with notice.
            var dbI4 = new DxfDatabase("AC1027");
            var bottom = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var arc = new DxfArc(new GeoPoint3(100, 25, 0), 25.0, -Math.PI / 2.0, Math.PI / 2.0);
            var spline = new DxfSpline(
                3,
                false,
                false,
                false,
                new[]
                {
                    new GeoPoint3(100, 50, 0),
                    new GeoPoint3(75, 70, 0),
                    new GeoPoint3(25, 70, 0),
                    new GeoPoint3(0, 50, 0),
                },
                new[] { 0.0, 0.0, 0.0, 0.0, 1.0, 1.0, 1.0, 1.0 },
                null,
                1E-10,
                1E-10
            );
            var left = new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(0, 0, 0));
            dbI4.ModelSpace.AppendEntity(bottom);
            dbI4.ModelSpace.AppendEntity(arc);
            dbI4.ModelSpace.AppendEntity(spline);
            dbI4.ModelSpace.AppendEntity(left);
            CadDocument docI4 = CadDocument.From(dbI4, "legacy-i4.dxf");
            CadCommandSession sI4 = Session(docI4);
            sI4.Tolerance = Tolerance.Default;
            Run(sI4, "-HATCH", P(50, 25), Enter);
            DxfHatch hI4 = Assert.Single(docI4.ModelSpace.Block.OfType<DxfHatch>());
            ClearDerivedBit(hI4);
            Assert.Equal(DxfHatchLoopTypes.External, hI4.LoopTypeAt(0));

            int beforeOpen = sI4.History.Count;
            Run(sI4, "MOVE", new[] { bottom.Handle }, Enter, P(0, 0), P(0, -10));
            Assert.False(hI4.Associative);
            Assert.Contains(CadHatchAssociation.DisassociatedNotice, sI4.History.Skip(beforeOpen));

            // Legacy I5 (without Derived): moving overshooting line up 5 still trims to area 1466.85.
            var dbI5 = new DxfDatabase("AC1027");
            var ellipse = new DxfEllipse(
                new GeoPoint3(50, 0, 0),
                GeoVector3.ZAxis,
                new GeoVector3(50, 0, 0),
                0.5,
                0.0,
                Math.PI
            );
            var line = new DxfLine(new GeoPoint3(-10, 0, 0), new GeoPoint3(110, 0, 0));
            dbI5.ModelSpace.AppendEntity(ellipse);
            dbI5.ModelSpace.AppendEntity(line);
            CadDocument docI5 = CadDocument.From(dbI5, "legacy-i5.dxf");
            CadCommandSession sI5 = Session(docI5);
            sI5.Tolerance = Tolerance.Default;
            Run(sI5, "-HATCH", P(50, 10), Enter);
            DxfHatch hI5 = Assert.Single(docI5.ModelSpace.Block.OfType<DxfHatch>());
            ClearDerivedBit(hI5);
            Assert.Equal(DxfHatchLoopTypes.External, hI5.LoopTypeAt(0));

            Run(sI5, "MOVE", new[] { line.Handle }, Enter, P(0, 0), P(0, 5));
            Assert.True(hI5.Associative);
            Assert.Equal(0, (int)(hI5.LoopTypeAt(0) & DxfHatchLoopTypes.NotClosed));
            Assert.Equal(1466.8490, hI5.Area, 2);
        }

        [Fact]
        public void IslandClosedPolylineOpenedByEntmod_PickedDropsIsland_SelectObjectsKeepsNotClosedIsland()
        {
            // AutoCAD 2021 (ht70-review-acad/r1.utf8.txt I1 & I2):
            // - I1 (picked): entmod 70=0 on closed island polyline drops the island loop (91=1, ASSOC=1, AREA=1600).
            // - I2 (Select objects): entmod 70=0 on closed island polyline keeps island as 92=48 (Outermost|NotClosed)
            //   with 3 edges and 1 source handle, ASSOC=1, no notice; re-closing 70=1 restores 92=16 and AREA=1200.
            CadDocument MakeTwoSquares(string name, out DxfPolyline outer, out DxfPolyline island)
            {
                var db = new DxfDatabase("AC1027");
                outer = new DxfPolyline { Closed = true };
                outer.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
                outer.AddVertexAt(1, new GeoPoint2(40, 0), 0, 0, 0);
                outer.AddVertexAt(2, new GeoPoint2(40, 40), 0, 0, 0);
                outer.AddVertexAt(3, new GeoPoint2(0, 40), 0, 0, 0);
                island = new DxfPolyline { Closed = true };
                island.AddVertexAt(0, new GeoPoint2(10, 10), 0, 0, 0);
                island.AddVertexAt(1, new GeoPoint2(30, 10), 0, 0, 0);
                island.AddVertexAt(2, new GeoPoint2(30, 30), 0, 0, 0);
                island.AddVertexAt(3, new GeoPoint2(10, 30), 0, 0, 0);
                db.ModelSpace.AppendEntity(outer);
                db.ModelSpace.AppendEntity(island);
                return CadDocument.From(db, name);
            }

            // I1: Pick internal point.
            CadDocument docI1 = MakeTwoSquares("i1.dxf", out _, out DxfPolyline i1Island);
            CadCommandSession sI1 = Session(docI1);
            sI1.Tolerance = Tolerance.Default;
            Run(sI1, "-HATCH", P(5, 5), Enter);
            DxfHatch hI1 = Assert.Single(docI1.ModelSpace.Block.OfType<DxfHatch>());
            Assert.Equal(2, hI1.NumberOfLoops);
            Assert.Equal(1200.0, hI1.Area, 4);

            int beforeI1 = sI1.History.Count;
            sI1.Feed(
                "(setq eg (entget (handent \"" + i1Island.Handle + "\"))) (entmod (subst '(70 . 0) (assoc 70 eg) eg))"
            );
            Assert.True(hI1.Associative);
            Assert.Equal(1, hI1.NumberOfLoops);
            Assert.Equal(1600.0, hI1.Area, 4);
            Assert.DoesNotContain(sI1.History.Skip(beforeI1), line =>
                line.Contains(CadHatchAssociation.DisassociatedNotice)
            );

            // I2: Select objects.
            CadDocument docI2 = MakeTwoSquares("i2.dxf", out DxfPolyline i2Outer, out DxfPolyline i2Island);
            CadCommandSession sI2 = Session(docI2);
            sI2.Tolerance = Tolerance.Default;
            Run(sI2, "-HATCH", "S", new[] { i2Outer.Handle, i2Island.Handle }, Enter, Enter);
            DxfHatch hI2 = Assert.Single(docI2.ModelSpace.Block.OfType<DxfHatch>());
            Assert.Equal(2, hI2.NumberOfLoops);
            Assert.Equal(1200.0, hI2.Area, 4);

            int beforeI2 = sI2.History.Count;
            sI2.Feed(
                "(setq eg (entget (handent \"" + i2Island.Handle + "\"))) (entmod (subst '(70 . 0) (assoc 70 eg) eg))"
            );
            Assert.True(hI2.Associative);
            Assert.DoesNotContain(sI2.History.Skip(beforeI2), line =>
                line.Contains(CadHatchAssociation.DisassociatedNotice)
            );
            Assert.Equal(2, hI2.NumberOfLoops);
            Assert.Equal(DxfHatchLoopTypes.External, hI2.LoopTypeAt(0));
            Assert.Equal(DxfHatchLoopTypes.Outermost | DxfHatchLoopTypes.NotClosed, hI2.LoopTypeAt(1));
            Assert.Equal(3, hI2.GetLoopAt(1).Curves.Count);
            Assert.Same(i2Island, Assert.Single(hI2.GetAssociatedObjectsAt(1)));

            // Re-closing the island polyline restores Outermost (16) and area 1200.
            sI2.Feed(
                "(setq eg (entget (handent \"" + i2Island.Handle + "\"))) (entmod (subst '(70 . 1) (assoc 70 eg) eg))"
            );
            Assert.True(hI2.Associative);
            Assert.Equal(DxfHatchLoopTypes.Outermost, hI2.LoopTypeAt(1));
            Assert.Equal(4, hI2.GetLoopAt(1).Curves.Count);
            Assert.Equal(1200.0, hI2.Area, 4);
        }

        [Fact]
        public void SelectObjects_LineAndEllipticArc_MoveOpenPreservesEllipticArcEdgeCode72Equals3()
        {
            // Review Finding 3: Select-objects LINE + open elliptic arc moved open must keep DXF edge type 72 = 3
            // (elliptic arc) rather than downgrading to 72 = 4 (spline), reusing CadBoundaryFinder.OpenPieceOf.
            var db = new DxfDatabase("AC1027");
            var ellipse = new DxfEllipse(
                new GeoPoint3(50, 0, 0),
                GeoVector3.ZAxis,
                new GeoVector3(50, 0, 0),
                0.5,
                0.0,
                Math.PI
            );
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            db.ModelSpace.AppendEntity(ellipse);
            db.ModelSpace.AppendEntity(line);
            CadDocument doc = CadDocument.From(db, "ell-open.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", "S", new[] { ellipse.Handle, line.Handle }, Enter, Enter);
            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(hatch.Associative);
            Assert.Equal(DxfHatchLoopTypes.External, hatch.LoopTypeAt(0));
            Assert.Equal(1963.4954, hatch.Area, 2);

            Run(session, "MOVE", new[] { line.Handle }, Enter, P(0, 0), P(0, -10));
            Assert.True(hatch.Associative);
            Assert.Equal(DxfHatchLoopTypes.External | DxfHatchLoopTypes.NotClosed, hatch.LoopTypeAt(0));
            DxfHatchLoop openLoop = hatch.GetLoopAt(0);
            Assert.Equal(2, openLoop.Curves.Count);
            int openStart = CadHatchOrigin.AcDbHatchStart(hatch, out _, out IReadOnlyList<DxfTypedValue> openGroups);
            Assert.Contains(openGroups.Skip(openStart), g => g.TypeCode == 72 && g.Value?.Trim() == "3");
            Assert.DoesNotContain(openGroups.Skip(openStart), g => g.TypeCode == 72 && g.Value?.Trim() == "4");

            Run(session, "MOVE", new[] { line.Handle }, Enter, P(0, 0), P(0, 10));
            Assert.True(hatch.Associative);
            Assert.Equal(DxfHatchLoopTypes.External, hatch.LoopTypeAt(0));
            Assert.Equal(1963.4954, hatch.Area, 2);
        }

        [Fact]
        public void SelectObjects_HalfEllipseAndLine_MoveBothThenMoveLineOpen_KeepsOriginSeedAndAssociativity()
        {
            // AutoCAD 2021:
            // Select-objects hatch on half ELLIPSE + LINE keeps its (0,0) seed when both boundary objects are moved,
            // and stays associative (92 = 33, External | NotClosed, seed (0,0)) when the line is then moved open.
            var db = new DxfDatabase("AC1027");
            var ellipse = new DxfEllipse(
                new GeoPoint3(0, -10, 0),
                GeoVector3.ZAxis,
                new GeoVector3(50, 0, 0),
                0.5,
                0.0,
                Math.PI
            );
            var line = new DxfLine(new GeoPoint3(-50, -10, 0), new GeoPoint3(50, -10, 0));
            db.ModelSpace.AppendEntity(ellipse);
            db.ModelSpace.AppendEntity(line);
            CadDocument doc = CadDocument.From(db, "r4-f.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", "S", new[] { ellipse.Handle, line.Handle }, Enter, Enter);
            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(hatch.Associative);
            Assert.Equal(DxfHatchLoopTypes.External, hatch.LoopTypeAt(0));
            Assert.Equal(1, hatch.NumSeedPoints);
            Assert.Equal(0.0, hatch.GetSeedPointAt(0).X, 6);
            Assert.Equal(0.0, hatch.GetSeedPointAt(0).Y, 6);

            // F1: MOVE both boundary objects by (10, 5) without the hatch -> seed must remain (0, 0).
            Run(session, "MOVE", new[] { ellipse.Handle, line.Handle }, Enter, P(0, 0), P(10, 5));
            Assert.True(hatch.Associative);
            Assert.Equal(DxfHatchLoopTypes.External, hatch.LoopTypeAt(0));
            Assert.Equal(1, hatch.NumSeedPoints);
            Assert.Equal(0.0, hatch.GetSeedPointAt(0).X, 6);
            Assert.Equal(0.0, hatch.GetSeedPointAt(0).Y, 6);

            // F2: MOVE line alone by (0, -10) -> stays associative, External | NotClosed (33), no notice, seed (0, 0).
            int beforeOpen = session.History.Count;
            Run(session, "MOVE", new[] { line.Handle }, Enter, P(0, 0), P(0, -10));
            Assert.True(hatch.Associative);
            Assert.DoesNotContain(session.History.Skip(beforeOpen), l =>
                l.Contains(CadHatchAssociation.DisassociatedNotice)
            );
            Assert.Equal(DxfHatchLoopTypes.External | DxfHatchLoopTypes.NotClosed, hatch.LoopTypeAt(0));
            Assert.Equal(1, hatch.NumSeedPoints);
            Assert.Equal(0.0, hatch.GetSeedPointAt(0).X, 6);
            Assert.Equal(0.0, hatch.GetSeedPointAt(0).Y, 6);
        }

        [Fact]
        public void PreHt70LegacyPickedHatchWithSplineIsland_OpeningSplineIslandDropsIslandLoop()
        {
            // Round 2 review Finding 2: a legacy (pre-ht70) picked hatch with no Derived flag on any loop and a
            // non-origin seed inside its outer loop must also treat its spline island as picked, dropping the
            // island loop when opened rather than keeping it as a NotClosed island.
            var db = new DxfDatabase("AC1027");
            var outer = new DxfPolyline { Closed = true };
            outer.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            outer.AddVertexAt(1, new GeoPoint2(100, 0), 0, 0, 0);
            outer.AddVertexAt(2, new GeoPoint2(100, 100), 0, 0, 0);
            outer.AddVertexAt(3, new GeoPoint2(0, 100), 0, 0, 0);
            var spline = new DxfSpline(
                3,
                false,
                false,
                false,
                new[]
                {
                    new GeoPoint3(20, 50, 0),
                    new GeoPoint3(40, 75, 0),
                    new GeoPoint3(60, 75, 0),
                    new GeoPoint3(80, 50, 0),
                },
                new[] { 0.0, 0.0, 0.0, 0.0, 1.0, 1.0, 1.0, 1.0 },
                null,
                1E-10,
                1E-10
            );
            var islandLine = new DxfLine(new GeoPoint3(80, 50, 0), new GeoPoint3(20, 50, 0));
            db.ModelSpace.AppendEntity(outer);
            db.ModelSpace.AppendEntity(spline);
            db.ModelSpace.AppendEntity(islandLine);
            CadDocument doc = CadDocument.From(db, "legacy-spline-island.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", P(10, 10), Enter);
            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.Equal(2, hatch.NumberOfLoops);

            // Strip Derived from both loops to simulate a pre-ht70 saved drawing.
            DxfHatchLoop outerLoop = hatch.GetLoopAt(0);
            DxfHatchLoop islandLoop = hatch.GetLoopAt(1);
            IReadOnlyList<DxfEntity> outerSources = hatch.GetAssociatedObjectsAt(0);
            IReadOnlyList<DxfEntity> islandSources = hatch.GetAssociatedObjectsAt(1);
            GeoPoint2[] seeds = Enumerable.Range(0, hatch.NumSeedPoints).Select(hatch.GetSeedPointAt).ToArray();
            hatch.RemoveLoopAt(1);
            hatch.RemoveLoopAt(0);
            hatch.AppendLoop(
                new DxfHatchLoop(outerLoop.LoopType & ~DxfHatchLoopTypes.Derived, (GeoPolygonArc3)outerLoop.Polyline)
            );
            hatch.AppendLoop(
                CadHatchBoundaries.BuildEdgeLoop(
                    islandLoop.LoopType & ~DxfHatchLoopTypes.Derived,
                    islandLoop.Curves,
                    hatch.Normal,
                    hatch.Elevation
                )
            );
            hatch.SetAssociatedObjects(new[] { outerSources, islandSources });

            for (int s = hatch.NumSeedPoints - 1; s >= 0; s--)
            {
                hatch.RemoveSeedPointAt(s);
            }

            foreach (GeoPoint2 seed in seeds)
            {
                hatch.AppendSeedPoint(seed);
            }

            Assert.Equal(DxfHatchLoopTypes.External | DxfHatchLoopTypes.Polyline, hatch.LoopTypeAt(0));
            Assert.Equal(DxfHatchLoopTypes.Outermost, hatch.LoopTypeAt(1));

            int beforeMove = session.History.Count;
            Run(session, "MOVE", new[] { islandLine.Handle }, Enter, P(0, 0), P(0, -10));
            Assert.True(hatch.Associative);
            Assert.Equal(1, hatch.NumberOfLoops);
            Assert.Equal(10000.0, hatch.Area, 4);
            Assert.DoesNotContain(session.History.Skip(beforeMove), l =>
                l.Contains(CadHatchAssociation.DisassociatedNotice)
            );
        }

        [Fact]
        public void TiltedLegacyPickedHatch_SeedInOcsRecognizedAsPickedAndDisassociatesWhenOpened()
        {
            // Round 2 review Finding 3: a tilted legacy picked hatch (Normal != Z, Elevation != 0, no Derived flag)
            // stores its seed in OCS. Projecting the OCS seed through the hatch's OCS axes must recognise it as inside
            // the tilted loop so opening the boundary disassociates instead of falling into the Select-objects path.
            GeoVector3 normal = new GeoVector3(0.0, 1.0, 1.0).Normalize();
            const double elevation = 15.0;
            // DXF Arbitrary Axis Algorithm for |normal.Y| >= 1/64: ax = Z x N, ay = N x ax.
            GeoVector3 ocsX = GeoVector3.ZAxis.CrossProduct(normal).Normalize();
            GeoVector3 ocsY = normal.CrossProduct(ocsX).Normalize();
            var ocsOrigin = new GeoPoint3(normal.X * elevation, normal.Y * elevation, normal.Z * elevation);

            GeoPoint3 OcsToWorld(double u, double v) => ocsOrigin + ocsX * u + ocsY * v;

            var db = new DxfDatabase("AC1027");
            GeoPoint3 p0 = OcsToWorld(40, 40);
            GeoPoint3 p1 = OcsToWorld(60, 40);
            GeoPoint3 p2 = OcsToWorld(60, 60);
            GeoPoint3 p3 = OcsToWorld(40, 60);
            var l1 = new DxfLine(p0, p1);
            var l2 = new DxfLine(p1, p2);
            var spline = new DxfSpline(
                3,
                false,
                false,
                false,
                new[] { p2, OcsToWorld(55, 65), OcsToWorld(45, 65), p3 },
                new[] { 0.0, 0.0, 0.0, 0.0, 1.0, 1.0, 1.0, 1.0 },
                null,
                1E-10,
                1E-10
            );
            var l4 = new DxfLine(p3, p0);
            db.ModelSpace.AppendEntity(l1);
            db.ModelSpace.AppendEntity(l2);
            db.ModelSpace.AppendEntity(spline);
            db.ModelSpace.AppendEntity(l4);

            var hatch = new DxfHatch { Normal = normal, Elevation = elevation };
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            hatch.AppendLoop(
                new DxfHatchLoop(
                    DxfHatchLoopTypes.External,
                    new object[]
                    {
                        new GeoLine3(p0, p1),
                        new GeoLine3(p1, p2),
                        spline.ToGeoSpline3(),
                        new GeoLine3(p3, p0),
                    }
                )
            );
            hatch.AppendSeedPoint(new GeoPoint2(200, 200));
            Assert.False(CadHatchAssociation.IsLegacyPickedHatch(hatch, Tolerance.Default));

            hatch.RemoveSeedPointAt(0);
            hatch.AppendSeedPoint(new GeoPoint2(0, 0));
            Assert.False(CadHatchAssociation.IsLegacyPickedHatch(hatch, Tolerance.Default));

            hatch.RemoveSeedPointAt(0);
            hatch.AppendSeedPoint(new GeoPoint2(50, 50));
            Assert.True(CadHatchAssociation.IsLegacyPickedHatch(hatch, Tolerance.Default));

            db.ModelSpace.AppendEntity(hatch);
            hatch.Associative = true;
            hatch.SetAssociatedObjects(new IReadOnlyList<DxfEntity>[] { new DxfEntity[] { l1, l2, spline, l4 } });
            Assert.True(hatch.Associative);

            CadDocument doc = CadDocument.From(db, "tilted-legacy.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            int beforeMove = session.History.Count;
            Run(session, "MOVE", new[] { l1.Handle }, Enter, P(0, 0), P(0, -20));
            Assert.False(hatch.Associative);
            Assert.Empty(hatch.GetAssociatedObjects());
            Assert.Contains(CadHatchAssociation.DisassociatedNotice, session.History.Skip(beforeMove));
        }
    }
}
