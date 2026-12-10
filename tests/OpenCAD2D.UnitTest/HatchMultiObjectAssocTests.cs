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
    }
}
