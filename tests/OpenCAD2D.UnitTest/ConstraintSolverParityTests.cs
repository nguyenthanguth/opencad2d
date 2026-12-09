using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoCAD 2021 parity tests for the constraint solver (audit62 H4, H5, H6, H10): stretching one end of a constrained
    /// line, GCFIX Object on lines/circles/arcs/polylines, GCSYMMETRIC between two lines, and preserving length and the
    /// picked pivot end when applying GCHORIZONTAL, GCVERTICAL, GCPARALLEL, GCPERPENDICULAR and GCCOLLINEAR.
    /// </summary>
    public class ConstraintSolverParityTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static CadConstraintSet SetOf(CadDocument document) =>
            CadConstraints.Open(document, document.ModelSpace).Set;

        private static DxfLine LineAt(CadDocument document, int index) => All<DxfLine>(document.ModelSpace)[index];

        private static CadDocument Reopened(CadDocument document) =>
            CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "again.dxf");

        private static CadEditResult Edit(CadDocument document, string handle, Action<DxfEntity> change) =>
            document.ApplyEdit("GRIP", new[] { new CadEditRecord(CadEditRecordKind.Reshaped, handle) }, s =>
                change(document.FindEntity(handle))
            );

        #region H4 — Dragging / stretching one end of a constrained line

        [Fact]
        public void H4_StretchEndOfDimensionConstrainedHorizontalLine_TranslatesOtherEnd()
        {
            // AutoCAD 2021 (05b-dim-rest.utf8.txt, probe.utf8.txt):
            // LINE (0,50)-(10,50) + GCHORIZONTAL + DCHORIZONTAL d=10:
            //   STRETCH right end (10,50)->(18,50) => (8,50)->(18,50)
            //   STRETCH right end (18,50)->(18,55) => (8,55)->(18,55)
            //   STRETCH left  end (8,55)->(3,55)   => (3,55)->(13,55)
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "LINE",
                P(0, 50),
                P(10, 50),
                Enter,
                "GCHORIZONTAL",
                P(5, 50),
                "DCHORIZONTAL",
                "Object",
                P(5, 50),
                P(5, 53),
                Enter
            );

            Run(session, "STRETCH", "C", P(9, 49), P(11, 51), Enter, P(10, 50), P(18, 50));
            DxfLine line = LineAt(document, 0);
            Near(new GeoPoint3(8, 50, 0), line.StartPoint, 1E-5);
            Near(new GeoPoint3(18, 50, 0), line.EndPoint, 1E-5);

            Run(session, "STRETCH", "C", P(17, 49), P(19, 51), Enter, P(18, 50), P(18, 55));
            Near(new GeoPoint3(8, 55, 0), line.StartPoint, 1E-5);
            Near(new GeoPoint3(18, 55, 0), line.EndPoint, 1E-5);

            Run(session, "STRETCH", "C", P(7, 54), P(9, 56), Enter, P(8, 55), P(3, 55));
            Near(new GeoPoint3(3, 55, 0), line.StartPoint, 1E-5);
            Near(new GeoPoint3(13, 55, 0), line.EndPoint, 1E-5);

            // When Start is point-fixed (as in AutoCAD 2021 probe.utf8.txt H4C), stretching End cannot move Start.
            Run(
                session,
                "LINE",
                P(0, 100),
                P(10, 100),
                Enter,
                "GCFIX",
                P(0, 100),
                "GCHORIZONTAL",
                P(5, 100),
                "DCHORIZONTAL",
                "Object",
                P(5, 100),
                P(5, 103),
                Enter
            );
            DxfLine fixedStartLine = LineAt(document, 1);
            Run(session, "STRETCH", "C", P(9, 99), P(11, 101), Enter, P(10, 100), P(18, 100));
            Near(new GeoPoint3(0, 100, 0), fixedStartLine.StartPoint, 1E-5);
            Near(new GeoPoint3(10, 100, 0), fixedStartLine.EndPoint, 1E-5);
        }

        [Fact]
        public void H4_GripDragEndOfAlignedConstrainedLine_KeepsDraggedEndAndPullsStart()
        {
            // AutoCAD 2021 (probe.utf8.txt H4D_DCALIGNED_STRETCH_END):
            // LINE (0,120)-(10,120) + DCALIGNED d=10, End dragged to (18,125) => (8.36482, 122.32356)->(18, 125).
            CadDocument document = Blank();
            Start(document, "LINE", P(0, 120), P(10, 120), Enter, "DCALIGNED", "Object", P(5, 120), P(5, 123), Enter);
            string handle = LineAt(document, 0).Handle;

            CadEditResult result = Edit(document, handle, e => ((DxfLine)e).EndPoint = new GeoPoint3(18, 125, 0));

            Assert.True(result.Succeeded, result.Message);
            DxfLine line = LineAt(document, 0);
            Near(new GeoPoint3(18, 125, 0), line.EndPoint, 1E-5);
            Near(new GeoPoint3(8.364821, 122.323561, 0), line.StartPoint, 1E-4);
            Assert.Equal(10.0, line.Length, 5);
        }

        [Fact]
        public void H4_StretchOneLineOfEqualPair_KeepsEditedLineUnmovedEndAndGrowsPeer()
        {
            // AutoCAD 2021 (04d-geom-all.utf8.txt MS1_AFTER_STRETCH / MS2_AFTER_STRETCH):
            // ms1=(250,0)-(260,0) GCHORIZONTAL, ms2=(260,0)-(260,10) GCVERTICAL, GCEQUAL(ms1, ms2).
            // STRETCH ms1.Start (250,0)->(245,0) => ms1=(245,0)-(260,0), ms2=(260,0)-(260,15).
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "LINE",
                P(250, 0),
                P(260, 0),
                Enter,
                "LINE",
                P(260, 0),
                P(260, 10),
                Enter,
                "GCHORIZONTAL",
                P(255, 0),
                "GCVERTICAL",
                P(260, 5),
                "GCEQUAL",
                P(255, 0),
                P(260, 5)
            );

            Run(session, "STRETCH", "C", P(249, -1), P(251, 1), Enter, P(250, 0), P(245, 0));

            DxfLine ms1 = LineAt(document, 0);
            DxfLine ms2 = LineAt(document, 1);
            Near(new GeoPoint3(245, 0, 0), ms1.StartPoint, 1E-5);
            Near(new GeoPoint3(260, 0, 0), ms1.EndPoint, 1E-5);
            Near(new GeoPoint3(260, 0, 0), ms2.StartPoint, 1E-5);
            Near(new GeoPoint3(260, 15, 0), ms2.EndPoint, 1E-5);
        }

        #endregion

        #region H5 — GCFIX Object

        [Fact]
        public void H5_GcFixObjectOnLine_FixesInfiniteLineInOneUndoStepAndRoundTripsDxfAndDwg()
        {
            // AutoCAD 2021 (04d-geom-all.utf8.txt LFIX_OBJ_ALONG / LFIX_OBJ_PERP, gcfix.dxf):
            // GCFIX _O creates 1 AcFixedConstraint on the bounded line node, 1 undo step,
            // allows stretching along the line and keeps endpoints on the fixed infinite line.
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "LINE", P(200, 0), P(210, 0), Enter);
            string beforeFix = document.Database.ToText();

            Run(session, "GCFIX", "Object", P(205, 0));
            CadConstraintSet set = SetOf(document);
            CadGeoConstraint fix = Assert.Single(set.Geometric);
            Assert.Equal(CadGeoKind.Fix, fix.Kind);
            Assert.False(fix.Refs[0].IsPoint);

            // One single Undo removes the GCFIX Object constraint cleanly.
            Assert.True(document.Undo());
            Assert.Equal(beforeFix, document.Database.ToText());
            Assert.True(SetOf(document).IsEmpty);
            Assert.True(document.Redo());
            Assert.Single(SetOf(document).Geometric);

            // Stretching along the fixed infinite line succeeds; perpendicular stretch stays on the line.
            Run(session, "STRETCH", "C", P(208, -2), P(212, 2), Enter, P(210, 0), P(225, 0));
            DxfLine line = LineAt(document, 0);
            Near(new GeoPoint3(200, 0, 0), line.StartPoint, 1E-5);
            Near(new GeoPoint3(225, 0, 0), line.EndPoint, 1E-5);

            Run(session, "STRETCH", "C", P(220, -2), P(230, 2), Enter, P(225, 0), P(225, 10));
            Near(new GeoPoint3(200, 0, 0), line.StartPoint, 1E-5);
            Near(new GeoPoint3(225, 0, 0), line.EndPoint, 1E-5);

            // DXF round-trip reads without refusal.
            CadDocument reopened = Reopened(document);
            CadConstraintSet again = SetOf(reopened);
            Assert.Null(again.Refusal);
            CadGeoConstraint readFix = Assert.Single(again.Geometric);
            Assert.Equal(CadGeoKind.Fix, readFix.Kind);
            Assert.False(readFix.Refs[0].IsPoint);

            // DWG round-trip reads without refusal.
            string path = Path.Combine(Path.GetTempPath(), "gcfix-obj-" + Guid.NewGuid().ToString("N") + ".dwg");

            try
            {
                DwgWriter.Write(document.Database, path);
                CadDocument back = CadDocument.From(DwgReader.Open(path), "back.dwg");
                CadConstraintSet dwgSet = SetOf(back);
                Assert.Null(dwgSet.Refusal);
                Assert.False(Assert.Single(dwgSet.Geometric).Refs[0].IsPoint);
            }
            finally
            {
                File.Delete(path);
            }

            // A point Fix on Start can be added on top of GCFIX Object (AutoCAD 2021 probe3.utf8.txt).
            Run(session, "GCFIX", P(200, 0));
            Assert.Equal(2, SetOf(document).Geometric.Count(c => c.Kind == CadGeoKind.Fix));
            Run(session, "STRETCH", "C", P(199, -1), P(201, 1), Enter, P(200, 0), P(195, 0));
            Near(new GeoPoint3(200, 0, 0), line.StartPoint, 1E-5);
            Run(session, "STRETCH", "C", P(224, -1), P(226, 1), Enter, P(225, 0), P(230, 0));
            Near(new GeoPoint3(230, 0, 0), line.EndPoint, 1E-5);
        }

        [Fact]
        public void H5_GcFixObjectOnCircleAndArc_FixesCenterAndRadius_WhilePointFixOnCenterAllowsScaling()
        {
            // AutoCAD 2021 (04d-geom-all.utf8.txt CFIX_OBJ_SCALE, probe.utf8.txt H5CP / H5A):
            // GCFIX _O on CIRCLE fixes center and radius (SCALE 2x stays R=5).
            // GCFIX point on CIRCLE center fixes only center (SCALE 2x becomes R=10).
            // GCFIX _O on ARC fixes center and radius while allowing endpoint to slide along the circle.
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "CIRCLE",
                P(205, 20),
                "5",
                "CIRCLE",
                P(230, 20),
                "5",
                "ARC",
                "C",
                P(205, 40),
                P(210, 40),
                P(205, 45)
            );
            DxfCircle fixedCircle = All<DxfCircle>(document.ModelSpace)[0];
            DxfCircle centerFixedCircle = All<DxfCircle>(document.ModelSpace)[1];
            DxfArc fixedArc = All<DxfArc>(document.ModelSpace).Single();

            Run(session, "GCFIX", "Object", P(210, 20));
            Run(session, "GCFIX", P(235, 20));
            Run(session, "GCFIX", "Object", P(208.5355, 43.5355));

            Run(session, "SCALE", new[] { fixedCircle.Handle }, Enter, P(205, 20), "2");
            Near(new GeoPoint3(205, 20, 0), fixedCircle.Center, 1E-5);
            Assert.Equal(5.0, fixedCircle.Radius, 5);

            Run(session, "SCALE", new[] { centerFixedCircle.Handle }, Enter, P(230, 20), "2");
            Near(new GeoPoint3(230, 20, 0), centerFixedCircle.Center, 1E-5);
            Assert.Equal(10.0, centerFixedCircle.Radius, 5);

            Run(session, "SCALE", new[] { fixedArc.Handle }, Enter, P(205, 40), "2");
            Near(new GeoPoint3(205, 40, 0), fixedArc.Center, 1E-5);
            Assert.Equal(5.0, fixedArc.Radius, 5);

            // Dragging arc endpoint along the fixed circle moves EndAngle to pi (180 deg) while keeping center and radius.
            CadEditResult stretchArc = Edit(document, fixedArc.Handle, e => ((DxfArc)e).EndAngle = Math.PI);
            Assert.True(stretchArc.Succeeded, stretchArc.Message);
            Near(new GeoPoint3(205, 40, 0), fixedArc.Center, 1E-5);
            Assert.Equal(5.0, fixedArc.Radius, 5);
            Assert.Equal(Math.PI, fixedArc.EndAngle, 5);

            // DXF reopen reads all three Fix constraints with no refusal.
            CadConstraintSet again = SetOf(Reopened(document));
            Assert.Null(again.Refusal);
            Assert.Equal(3, again.Geometric.Count(c => c.Kind == CadGeoKind.Fix));
        }

        [Fact]
        public void H5_GcFixObjectOnPolylineSegment_AllowsStretchAlongSegmentAndBlocksPerpendicular()
        {
            // AutoCAD 2021 (probe.utf8.txt H5P_PLINE_SEG0_ALONG / H5P_PLINE_SEG0_PERP).
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "PLINE",
                P(200, 60),
                P(210, 60),
                P(210, 70),
                Enter,
                "GCFIX",
                "Object",
                P(205, 60)
            );
            DxfPolyline pline = All<DxfPolyline>(document.ModelSpace).Single();

            Run(session, "STRETCH", "C", P(209, 59), P(211, 61), Enter, P(210, 60), P(220, 60));
            Assert.Equal(200.0, pline.GetPoint2dAt(0).X, 5);
            Assert.Equal(60.0, pline.GetPoint2dAt(0).Y, 5);
            Assert.Equal(220.0, pline.GetPoint2dAt(1).X, 5);
            Assert.Equal(60.0, pline.GetPoint2dAt(1).Y, 5);

            Run(session, "STRETCH", "C", P(219, 59), P(221, 61), Enter, P(220, 60), P(220, 65));
            Assert.Equal(220.0, pline.GetPoint2dAt(1).X, 5);
            Assert.Equal(60.0, pline.GetPoint2dAt(1).Y, 5);
        }

        #endregion

        #region H6 — GCSYMMETRIC between two lines

        [Fact]
        public void H6_GcSymmetricBetweenTwoLines_MirrorsInfiniteLinesPreservingLengthAndAllowsGcEqual()
        {
            // AutoCAD 2021 (04d-geom-all.utf8.txt LS1_SYM / LS2_SYM):
            // laxis=(150,0)-(150,20), ls1=(140,2)-(145,10) (L=9.4340), ls2=(165,3)-(170,12) (L=10.2956).
            // GCSYMMETRIC => ls2=(160.955, 0.47191)->(155.498, 9.20259) keeping length 10.2956; GCEQUAL then succeeds.
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "LINE",
                P(150, 0),
                P(150, 20),
                Enter,
                "LINE",
                P(140, 2),
                P(145, 10),
                Enter,
                "LINE",
                P(165, 3),
                P(170, 12),
                Enter
            );
            double originalLength = LineAt(document, 2).Length;

            Run(session, "GCSYMMETRIC", P(142.5, 6), P(167.5, 7.5), P(150, 10));

            DxfLine ls1 = LineAt(document, 1);
            DxfLine ls2 = LineAt(document, 2);
            Near(new GeoPoint3(140, 2, 0), ls1.StartPoint, 1E-5);
            Near(new GeoPoint3(145, 10, 0), ls1.EndPoint, 1E-5);
            Near(new GeoPoint3(160.955056, 0.471910, 0), ls2.StartPoint, 1E-4);
            Near(new GeoPoint3(155.498377, 9.202596, 0), ls2.EndPoint, 1E-4);
            Assert.Equal(originalLength, ls2.Length, 5);

            // Adding GCEQUAL must succeed (not be refused as over-constrained).
            Run(session, "GCEQUAL", P(142.5, 6), P(158.2, 4.8));
            Assert.Equal(2, SetOf(document).Geometric.Count);
            Assert.Contains(SetOf(document).Geometric, c => c.Kind == CadGeoKind.EqualLength);
            Assert.Equal(ls1.Length, ls2.Length, 5);
        }

        [Fact]
        public void H6_GcSymmetricWithReversedSecondLine_PreservesDirectionAndLength()
        {
            // AutoCAD 2021 (probe.utf8.txt H6_REV_L2 / H6_AFTER_EQUAL_L2):
            // laxis=(150,200)-(150,220), s_l1=(140,202)-(145,210), s_l2rev=(170,212)-(165,203).
            // GCSYMMETRIC => s_l2rev=(158.315, 204.697)->(163.771, 195.966), GCEQUAL => (158.315, 204.697)->(163.315, 196.697).
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "LINE",
                P(150, 200),
                P(150, 220),
                Enter,
                "LINE",
                P(140, 202),
                P(145, 210),
                Enter,
                "LINE",
                P(170, 212),
                P(165, 203),
                Enter
            );
            double originalLength = LineAt(document, 2).Length;

            Run(session, "GCSYMMETRIC", P(142.5, 206), P(167.5, 207.5), P(150, 210));

            DxfLine l2 = LineAt(document, 2);
            Near(new GeoPoint3(158.314607, 204.696629, 0), l2.StartPoint, 1E-4);
            Near(new GeoPoint3(163.771286, 195.965943, 0), l2.EndPoint, 1E-4);
            Assert.Equal(originalLength, l2.Length, 5);

            Run(session, "GCEQUAL", P(142.5, 206), P(161.0, 200.3));
            Near(new GeoPoint3(158.314607, 204.696629, 0), l2.StartPoint, 1E-4);
            Near(new GeoPoint3(163.314607, 196.696629, 0), l2.EndPoint, 1E-4);
        }

        #endregion

        #region H10 — Length preservation and picked pivot end on GCHORIZONTAL/VERTICAL/PARALLEL/PERPENDICULAR/COLLINEAR

        [Fact]
        public void H10_GcHorizontalAndVertical_PreserveLengthAndPivotAroundPickedEnd()
        {
            // AutoCAD 2021 (04d-geom-all.utf8.txt, probe2.utf8.txt):
            // LH1 (0,20)-(10,22) near start (2,20.4) => (0,20)->(10.198039,20)
            // LH2 (0,26)-(10,28) near end   (8,27.6) => (-0.198039,28)->(10,28)
            // T1  (0,0)-(10,2)   exact mid  (5,1)    => (0,0)->(10.198039,0)
            // T3  (10,42)-(0,40) RTL near end (2,40.4) => (10.198039,40)->(0,40)
            // LV  (20,20)-(21,30) near start (20.2,22) => (20,20)->(20,30.049876)
            // V1  (50,0)-(51,10) near end   (50.8,8)   => (51,-0.049876)->(51,10)
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "LINE",
                P(0, 20),
                P(10, 22),
                Enter,
                "LINE",
                P(0, 26),
                P(10, 28),
                Enter,
                "LINE",
                P(0, 0),
                P(10, 2),
                Enter,
                "LINE",
                P(10, 42),
                P(0, 40),
                Enter,
                "LINE",
                P(20, 20),
                P(21, 30),
                Enter,
                "LINE",
                P(50, 0),
                P(51, 10),
                Enter
            );

            Run(session, "GCHORIZONTAL", P(2, 20.4));
            Run(session, "GCHORIZONTAL", P(8, 27.6));
            Run(session, "GCHORIZONTAL", P(5, 1));
            Run(session, "GCHORIZONTAL", P(2, 40.4));
            Run(session, "GCVERTICAL", P(20.2, 22));
            Run(session, "GCVERTICAL", P(50.8, 8));

            double len10_2 = Math.Sqrt(104.0);
            double len1_10 = Math.Sqrt(101.0);
            Near(new GeoPoint3(0, 20, 0), LineAt(document, 0).StartPoint, 1E-5);
            Near(new GeoPoint3(len10_2, 20, 0), LineAt(document, 0).EndPoint, 1E-5);

            Near(new GeoPoint3(10.0 - len10_2, 28, 0), LineAt(document, 1).StartPoint, 1E-5);
            Near(new GeoPoint3(10, 28, 0), LineAt(document, 1).EndPoint, 1E-5);

            Near(new GeoPoint3(0, 0, 0), LineAt(document, 2).StartPoint, 1E-5);
            Near(new GeoPoint3(len10_2, 0, 0), LineAt(document, 2).EndPoint, 1E-5);

            Near(new GeoPoint3(len10_2, 40, 0), LineAt(document, 3).StartPoint, 1E-5);
            Near(new GeoPoint3(0, 40, 0), LineAt(document, 3).EndPoint, 1E-5);

            Near(new GeoPoint3(20, 20, 0), LineAt(document, 4).StartPoint, 1E-5);
            Near(new GeoPoint3(20, 20.0 + len1_10, 0), LineAt(document, 4).EndPoint, 1E-5);

            Near(new GeoPoint3(51, 10.0 - len1_10, 0), LineAt(document, 5).StartPoint, 1E-5);
            Near(new GeoPoint3(51, 10, 0), LineAt(document, 5).EndPoint, 1E-5);
        }

        [Fact]
        public void H10_GcParallelPerpendicularCollinear_PreserveLengthAndPivotAroundPickedEnd()
        {
            // AutoCAD 2021 (04d-geom-all.utf8.txt, probe2.utf8.txt, probe3.utf8.txt):
            // GCPARALLEL p1=(0,40)-(10,40), p2=(0,50)-(10,53) near start => (0,50)->(10.440307,50)
            // GCPARALLEL p3=(100,0)-(110,0), p4=(100,10)-(110,13) near end => (99.559693,13)->(110,13)
            // GCPARALLEL p5=(0,80)-(10,83) free, p6=(0,90)-(10,90) GCFIX _O => p5=(0,80)->(10.440307,80), p6 unchanged
            // GCPERPENDICULAR q1=(20,40)-(30,40), q2=(25,45)-(27,55) near start => (25,45)->(25,55.198039)
            // GCPERPENDICULAR q3=(150,0)-(160,0), q4=(155,5)-(157,15) near end => (157,4.801961)->(157,15)
            // GCCOLLINEAR c1=(0,70)-(10,70), c2=(15,72)-(25,73) => (15,70)->(25.049876,70)
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "LINE",
                P(0, 40),
                P(10, 40),
                Enter,
                "LINE",
                P(0, 50),
                P(10, 53),
                Enter,
                "LINE",
                P(100, 0),
                P(110, 0),
                Enter,
                "LINE",
                P(100, 10),
                P(110, 13),
                Enter,
                "LINE",
                P(0, 80),
                P(10, 83),
                Enter,
                "LINE",
                P(0, 90),
                P(10, 90),
                Enter,
                "LINE",
                P(20, 40),
                P(30, 40),
                Enter,
                "LINE",
                P(25, 45),
                P(27, 55),
                Enter,
                "LINE",
                P(150, 0),
                P(160, 0),
                Enter,
                "LINE",
                P(155, 5),
                P(157, 15),
                Enter,
                "LINE",
                P(0, 70),
                P(10, 70),
                Enter,
                "LINE",
                P(15, 72),
                P(25, 73),
                Enter
            );

            Run(session, "GCPARALLEL", P(5, 40), P(2, 50.6));
            Run(session, "GCPARALLEL", P(105, 0), P(108, 12.4));
            Run(session, "GCFIX", "Object", P(5, 90));
            Run(session, "GCPARALLEL", P(2, 80.6), P(5, 90));
            Run(session, "GCPERPENDICULAR", P(25, 40), P(25.4, 47));
            Run(session, "GCPERPENDICULAR", P(155, 0), P(156.6, 13));
            Run(session, "GCCOLLINEAR", P(5, 70), P(23, 72.8));

            double len10_3 = Math.Sqrt(109.0);
            double len2_10 = Math.Sqrt(104.0);
            double len10_1 = Math.Sqrt(101.0);

            Near(new GeoPoint3(0, 50, 0), LineAt(document, 1).StartPoint, 1E-5);
            Near(new GeoPoint3(len10_3, 50, 0), LineAt(document, 1).EndPoint, 1E-5);

            Near(new GeoPoint3(110.0 - len10_3, 13, 0), LineAt(document, 3).StartPoint, 1E-5);
            Near(new GeoPoint3(110, 13, 0), LineAt(document, 3).EndPoint, 1E-5);

            Near(new GeoPoint3(0, 80, 0), LineAt(document, 4).StartPoint, 1E-5);
            Near(new GeoPoint3(len10_3, 80, 0), LineAt(document, 4).EndPoint, 1E-5);
            Near(new GeoPoint3(0, 90, 0), LineAt(document, 5).StartPoint, 1E-5);
            Near(new GeoPoint3(10, 90, 0), LineAt(document, 5).EndPoint, 1E-5);

            Near(new GeoPoint3(25, 45, 0), LineAt(document, 7).StartPoint, 1E-5);
            Near(new GeoPoint3(25, 45.0 + len2_10, 0), LineAt(document, 7).EndPoint, 1E-5);

            Near(new GeoPoint3(157, 15.0 - len2_10, 0), LineAt(document, 9).StartPoint, 1E-5);
            Near(new GeoPoint3(157, 15, 0), LineAt(document, 9).EndPoint, 1E-5);

            Near(new GeoPoint3(15, 70, 0), LineAt(document, 11).StartPoint, 1E-5);
            Near(new GeoPoint3(15.0 + len10_1, 70, 0), LineAt(document, 11).EndPoint, 1E-5);
        }

        #endregion
    }
}
