using System;
using GeometryHelper.Dxf;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for AutoLISP entity-creation and entity-data parity findings from audit64
    /// (package le64b: rows 6, 13, 15, 17, 20, 21), verified against AutoCAD 2021 headless <c>accoreconsole.exe</c>.
    /// </summary>
    [Collection("LispSerial")]
    public sealed class LispAudit64Le64bTests : IDisposable
    {
        public void Dispose()
        {
            WaitingRoutines.EndAll();
            LispApplication.Reset();
        }

        private static CadCommandSession NewSession() => Session(CadDocument.From(new DxfDatabase("AC1027"), null));

        private static string Value(CadCommandSession session, string expression) =>
            session.Lisp.Run(expression).Output;

        #region Row 6: entmake/entmakex for HATCH, LEADER, DIMENSION and fit-point SPLINE

        [Fact]
        public void Row06_EntmakeAndEntmakex_MakeHatchWithBoundaryOrZeroLoops_AndRejectMissingFields()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (03-entmake-entmakex-nav.txt [em-min-hatch-solid], le64b-probe [r6-hatch-solid]):
            Assert.Equal(
                "(ENAME \"SOLID\" 1)",
                Value(
                    session,
                    "(progn (setq eh (entmakex '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"SOLID\") (70 . 1) (71 . 0) (91 . 1) (92 . 2) (72 . 0) (73 . 1) (93 . 3) (10 0 0) (10 10 0) (10 5 10) (97 . 0) (75 . 0) (76 . 1) (98 . 0)))) (list (type eh) (cdr (assoc 2 (entget eh))) (cdr (assoc 91 (entget eh)))))"
                )
            );

            // AutoCAD 2021 (le64b-probe [r6-hatch-min0loop]): 0-loop solid hatch succeeds.
            Assert.NotEqual(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"SOLID\") (70 . 1) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (98 . 0)))"
                )
            );

            // AutoCAD 2021 (le64b-probe2 [r6-hatch-no*]): missing any required group returns nil.
            Assert.Equal(
                "nil",
                Value(session, "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\")))")
            );
            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (70 . 1) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (98 . 0)))"
                )
            );
            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"HATCH\") (100 . \"AcDbEntity\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"SOLID\") (70 . 1) (71 . 0) (75 . 0) (76 . 1) (98 . 0)))"
                )
            );
        }

        [Fact]
        public void Row06_EntmakeAndEntmakex_MakeLeaderWithVertices_AndFallbackUnknownDimStyle()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (03-entmake-entmakex-nav.txt [em-min-leader], le64b-probe [r6-leader-2pts], le64b-probe3 [leader-no3]):
            // missing group 3 takes the current DIMSTYLE (ISO-25 on a metric blank database).
            Assert.Equal(
                "(ENAME 2 \"ISO-25\")",
                Value(
                    session,
                    "(progn (setq el (entmakex '((0 . \"LEADER\") (100 . \"AcDbEntity\") (100 . \"AcDbLeader\") (10 0 0 0) (10 5 5 0)))) (list (type el) (cdr (assoc 76 (entget el))) (cdr (assoc 3 (entget el)))))"
                )
            );

            // AutoCAD 2021 (le64b-probe [r6-leader-0pt]): 0 vertices returns nil; 3 vertices succeeds.
            // Note: GeometryHelper's DxfLeader.Appending currently requires >= 2 vertices (1-vertex LEADER noted in HANDBACK).
            Assert.Equal(
                "(ENAME 3 \"ISO-25\")",
                Value(
                    session,
                    "(progn (setq el3 (entmakex '((0 . \"LEADER\") (100 . \"AcDbEntity\") (100 . \"AcDbLeader\") (10 0 0 0) (10 5 5 0) (10 10 5 0)))) (list (type el3) (cdr (assoc 76 (entget el3))) (cdr (assoc 3 (entget el3)))))"
                )
            );
            Assert.Equal(
                "nil",
                Value(session, "(entmake '((0 . \"LEADER\") (100 . \"AcDbEntity\") (100 . \"AcDbLeader\")))")
            );

            // AutoCAD 2021 (le64b-probe2 [r6-leader-badstyle-get], le64b-probe3 [leader-bad3]): unknown style falls back to current DIMSTYLE.
            Assert.Equal(
                "(3 . \"ISO-25\")",
                Value(
                    session,
                    "(progn (setq el2 (entmakex '((0 . \"LEADER\") (100 . \"AcDbEntity\") (100 . \"AcDbLeader\") (3 . \"NO_SUCH_STYLE\") (10 0 0 0) (10 5 5 0)))) (assoc 3 (entget el2)))"
                )
            );
        }

        [Fact]
        public void Row06_EntmakeAndEntmakex_MakeAllDimensionKinds_WithPictureBlockAndMeasurement()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (06-deep-verify.txt [em-dim-min], le64b-probe [r6-dim-*]):
            Assert.Equal(
                "(ENAME T 32 10.0)",
                Value(
                    session,
                    "(progn (setq d1 (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 3 0) (11 5 3 0) (70 . 32) (1 . \"\") (3 . \"Standard\") (100 . \"AcDbAlignedDimension\") (13 0 0 0) (14 10 0 0) (100 . \"AcDbRotatedDimension\")))) (list (type d1) (wcmatch (cdr (assoc 2 (entget d1))) \"`*D*\") (cdr (assoc 70 (entget d1))) (cdr (assoc 42 (entget d1)))))"
                )
            );
            Assert.Equal(
                "(ENAME T 33 10.0)",
                Value(
                    session,
                    "(progn (setq d2 (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 3 0) (11 5 3 0) (70 . 33) (1 . \"\") (3 . \"Standard\") (100 . \"AcDbAlignedDimension\") (13 0 0 0) (14 10 0 0)))) (list (type d2) (wcmatch (cdr (assoc 2 (entget d2))) \"`*D*\") (cdr (assoc 70 (entget d2))) (cdr (assoc 42 (entget d2)))))"
                )
            );
            Assert.Equal(
                "(ENAME T 36 5.0)",
                Value(
                    session,
                    "(progn (setq d3 (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 0 0 0) (70 . 36) (3 . \"Standard\") (100 . \"AcDbRadialDimension\") (15 5 0 0)))) (list (type d3) (wcmatch (cdr (assoc 2 (entget d3))) \"`*D*\") (cdr (assoc 70 (entget d3))) (cdr (assoc 42 (entget d3)))))"
                )
            );
            Assert.Equal(
                "(ENAME T 35 10.0)",
                Value(
                    session,
                    "(progn (setq d4 (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 -5 0 0) (70 . 35) (3 . \"Standard\") (100 . \"AcDbDiametricDimension\") (15 5 0 0)))) (list (type d4) (wcmatch (cdr (assoc 2 (entget d4))) \"`*D*\") (cdr (assoc 70 (entget d4))) (cdr (assoc 42 (entget d4)))))"
                )
            );
            Assert.Equal(
                "(ENAME T 102 5.0)",
                Value(
                    session,
                    "(progn (setq d5 (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 0 0 0) (70 . 102) (3 . \"Standard\") (100 . \"AcDbOrdinateDimension\") (13 5 5 0) (14 5 10 0)))) (list (type d5) (wcmatch (cdr (assoc 2 (entget d5))) \"`*D*\") (cdr (assoc 70 (entget d5))) (cdr (assoc 42 (entget d5)))))"
                )
            );
            Assert.Equal(
                "(ENAME T 34 T)",
                Value(
                    session,
                    "(progn (setq d6 (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 0 0) (70 . 34) (3 . \"Standard\") (100 . \"AcDb2LineAngularDimension\") (13 0 0 0) (14 0 10 0) (15 0 0 0) (16 3 3 0)))) (list (type d6) (wcmatch (cdr (assoc 2 (entget d6))) \"`*D*\") (cdr (assoc 70 (entget d6))) (< (abs (- (cdr (assoc 42 (entget d6))) (/ pi 2.0))) 1e-4)))"
                )
            );
            Assert.Equal(
                "(ENAME T T)",
                Value(
                    session,
                    "(progn (setq d7 (entmakex '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 3 3 0) (70 . 37) (3 . \"Standard\") (100 . \"AcDb3PointAngularDimension\") (13 10 0 0) (14 0 10 0) (15 0 0 0)))) (list (type d7) (wcmatch (cdr (assoc 2 (entget d7))) \"`*D*\") (< (abs (- (cdr (assoc 42 (entget d7))) (/ pi 2.0))) 1e-4)))"
                )
            );

            // AutoCAD 2021 (le64b-probe [r6-dim-no100], [r6-dim-onlybase100], le64b-probe2 [r6-dim-rot-no-rot100], [r6-dim-badstyle]):
            Assert.NotEqual(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"DIMENSION\") (10 10 3 0) (11 5 3 0) (70 . 32) (1 . \"\") (3 . \"Standard\") (13 0 0 0) (14 10 0 0)))"
                )
            );
            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 3 0) (70 . 32) (13 0 0 0) (14 10 0 0)))"
                )
            );
            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 3 0) (70 . 32) (100 . \"AcDbAlignedDimension\") (13 0 0 0) (14 10 0 0)))"
                )
            );
            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"DIMENSION\") (100 . \"AcDbEntity\") (100 . \"AcDbDimension\") (10 10 3 0) (11 5 3 0) (70 . 32) (1 . \"\") (3 . \"NO_SUCH_STYLE\") (100 . \"AcDbAlignedDimension\") (13 0 0 0) (14 10 0 0) (100 . \"AcDbRotatedDimension\")))"
                )
            );
        }

        [Fact]
        public void Row06_EntmakeAndEntmakex_MakeSplineFromFitPointsOnly_AndRejectInvalidInputs()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (03-entmake-entmakex-nav.txt [em-min-spline], le64b-probe [r6-spline-fit]):
            Assert.Equal(
                "(ENAME 3 3 5 9)",
                Value(
                    session,
                    "(progn (setq es (entmakex '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (71 . 3) (74 . 3) (11 0 0 0) (11 5 5 0) (11 10 0 0)))) (list (type es) (cdr (assoc 71 (entget es))) (cdr (assoc 74 (entget es))) (cdr (assoc 73 (entget es))) (cdr (assoc 72 (entget es)))))"
                )
            );

            // AutoCAD 2021 (le64b-probe [r6-spline-fit-no74], [r6-spline-fit-2pts]):
            Assert.NotEqual(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (71 . 3) (11 0 0 0) (11 5 5 0) (11 10 0 0)))"
                )
            );
            Assert.NotEqual(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (71 . 3) (74 . 2) (11 0 0 0) (11 10 0 0)))"
                )
            );

            // AutoCAD 2021 (le64b-probe [r6-spline-fit-1pt], [r6-spline-empty], le64b-probe2 [r6-spline-ctrl-noknot]):
            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (71 . 3) (74 . 1) (11 0 0 0)))"
                )
            );
            Assert.Equal(
                "nil",
                Value(session, "(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\")))")
            );
            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (71 . 3) (10 0 0 0) (10 2 4 0) (10 6 4 0) (10 8 0 0)))"
                )
            );
        }

        #endregion

        #region Row 13: group 5 before 102 and owner 330 after 102 for any 102 block

        [Fact]
        public void Row13_Entget_PlacesGroup5Before102AndOwner330After102_WhenOnlyReactors102Present()
        {
            // Entity with {ACAD_REACTORS (330) and NO {ACAD_XDICTIONARY (360):
            // AutoCAD 2021 (01-entget-types.txt [LEADER-cmd], 02-entmod-entupd.txt [entmod-neg-radius]):
            // order is (-1 0 5 102 330 102 330 100 ...), not (-1 0 330 5 102 330 102 100 ...).
            const string dxf =
                "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1027\n0\nENDSEC\n"
                + "0\nSECTION\n2\nENTITIES\n"
                + "0\nCIRCLE\n5\n200\n"
                + "102\n{ACAD_REACTORS\n330\n201\n102\n}\n"
                + "330\n1F\n100\nAcDbEntity\n8\n0\n100\nAcDbCircle\n10\n0\n20\n0\n30\n0\n40\n5\n"
                + "0\nENDSEC\n0\nEOF\n";

            CadDocument document = CadDocument.From(DxfDatabase.Parse(dxf), null);
            CadCommandSession session = Session(document);

            Assert.Equal(
                "(-1 0 5 102 330 102 330 100 67 410 8 100 10 40 210)",
                Value(session, "(mapcar 'car (entget (handent \"200\")))")
            );
        }

        #endregion

        #region Row 15: -3 XDATA checks for 1003 layer, 1005 null handle, 1004 odd-length hex

        [Fact]
        public void Row15_XdataMinus3_Checks1003Layer_AllowsNull1005Handle_TruncatesOdd1004Hex()
        {
            CadCommandSession session = NewSession();
            Value(session, "(regapp \"XAPP1\")");
            Value(session, "(setq e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))))");

            // 1. 1003 missing layer: AutoCAD 2021 (06-deep-verify.txt [xd-1003-nolay], le64b-probe [r15-em-1003-nolay]):
            Assert.Equal(
                "Invalid layer name in 1003 groupnil",
                Value(session, "(entmod (append (entget e) '((-3 (\"XAPP1\" (1003 . \"NO_SUCH_LAY\"))))))")
            );
            Assert.Equal(
                "Invalid layer name in 1003 groupnil",
                Value(
                    session,
                    "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0) (-3 (\"XAPP1\" (1003 . \"NO_SUCH_LAY\")))))"
                )
            );
            Assert.Equal("nil", Value(session, "(assoc -3 (entget e '(\"XAPP1\")))"));

            // 2. 1005 null handles: AutoCAD 2021 (06-deep-verify.txt [xd-1005-zero], le64b-probe [r15-em-1005-*]):
            Assert.NotEqual("nil", Value(session, "(entmod (append (entget e) '((-3 (\"XAPP1\" (1005 . \"0\"))))))"));
            Assert.Equal("(-3 (\"XAPP1\" (1005 . \"0\")))", Value(session, "(assoc -3 (entget e '(\"XAPP1\")))"));

            Assert.Equal(
                "(-3 (\"XAPP1\" (1005 . \"0\")))",
                Value(
                    session,
                    "(progn (setq e0 (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0) (-3 (\"XAPP1\" (1005 . \"00\")))))) (assoc -3 (entget e0 '(\"XAPP1\"))))"
                )
            );
            Assert.Equal(
                "(-3 (\"XAPP1\" (1005 . \"0\")))",
                Value(
                    session,
                    "(progn (setq ee (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0) (-3 (\"XAPP1\" (1005 . \"\")))))) (assoc -3 (entget ee '(\"XAPP1\"))))"
                )
            );
            Assert.Equal(
                "(-3 (\"XAPP1\" (1005 . \"0\")))",
                Value(
                    session,
                    "(progn (setq ez (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0) (-3 (\"XAPP1\" (1005 . \"ZZZ\")))))) (assoc -3 (entget ez '(\"XAPP1\"))))"
                )
            );
            Assert.Equal("nil", Value(session, "(entmod (append (entget e) '((-3 (\"XAPP1\" (1005 . \"FFFFF\"))))))"));

            // 3. 1004 odd-length hex truncation + uppercasing: AutoCAD 2021 (06-deep-verify.txt [xd-oddhex-read], le64b-probe [r15-em-1004-*]):
            Assert.Equal(
                "((-3 (\"XAPP1\" (1004 . \"AB\"))) 16377)",
                Value(
                    session,
                    "(progn (entmod (append (entget e) '((-3 (\"XAPP1\" (1004 . \"ABC\")))))) (list (assoc -3 (entget e '(\"XAPP1\"))) (xdroom e)))"
                )
            );
            Assert.Equal(
                "(-3 (\"XAPP1\" (1004 . \"\")))",
                Value(
                    session,
                    "(progn (setq ea (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0) (-3 (\"XAPP1\" (1004 . \"A\")))))) (assoc -3 (entget ea '(\"XAPP1\"))))"
                )
            );
            Assert.Equal(
                "(-3 (\"XAPP1\" (1004 . \"ABCD\")))",
                Value(
                    session,
                    "(progn (setq elow (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0) (-3 (\"XAPP1\" (1004 . \"abCd\")))))) (assoc -3 (entget elow '(\"XAPP1\"))))"
                )
            );
        }

        #endregion

        #region Row 17: entmakex of complex entities and blocks

        [Fact]
        public void Row17_Entmakex_OpensPendingPolylineInsertAndBlock_MatchingAutoCad2021Returns()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (06-deep-verify.txt [emx-poly-opens]): entmakex opens POLYLINE with <Entity name: 0>.
            Assert.Equal(
                "(<Entity name: 0> T T)",
                Value(
                    session,
                    "(progn (setq r1 (entmakex '((0 . \"POLYLINE\") (66 . 1) (70 . 0))) r2 (entmake '((0 . \"VERTEX\") (10 0 0 0))) r3 (entmake '((0 . \"SEQEND\")))) (list r1 (not (null r2)) (not (null r3))))"
                )
            );

            // AutoCAD 2021 (le64b-probe [r17-poly-emx-all]): entmakex VERTEX -> <Entity name: 0>, entmakex SEQEND -> SEQEND ename.
            Assert.Equal(
                "(<Entity name: 0> <Entity name: 0> <Entity name: 0> ENAME nil \"SEQEND\")",
                Value(
                    session,
                    "(progn (setq p1 (entmakex '((0 . \"POLYLINE\") (66 . 1) (70 . 0))) p2 (entmakex '((0 . \"VERTEX\") (10 0 0 0))) p3 (entmakex '((0 . \"VERTEX\") (10 5 0 0))) p4 (entmakex '((0 . \"SEQEND\")))) (list p1 p2 p3 (type p4) (equal p4 (entlast)) (cdr (assoc 0 (entget p4)))))"
                )
            );

            // AutoCAD 2021 (le64b-probe [r17-ins-emx-all]): INSERT 66=1 + ATTRIB + SEQEND via entmakex.
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"B17\") (70 . 2) (10 0 0 0)))");
            Value(
                session,
                "(entmake '((0 . \"ATTDEF\") (10 0 0 0) (40 . 1.0) (1 . \"v\") (2 . \"T\") (3 . \"P\") (70 . 0)))"
            );
            Value(session, "(entmake '((0 . \"ENDBLK\")))");
            Assert.Equal(
                "(<Entity name: 0> <Entity name: 0> ENAME nil \"SEQEND\")",
                Value(
                    session,
                    "(progn (setq i1 (entmakex '((0 . \"INSERT\") (2 . \"B17\") (10 0 0 0) (66 . 1))) i2 (entmakex '((0 . \"ATTRIB\") (10 0 0 0) (40 . 1.0) (1 . \"val\") (2 . \"T\") (70 . 0))) i3 (entmakex '((0 . \"SEQEND\")))) (list i1 i2 (type i3) (equal i3 (entlast)) (cdr (assoc 0 (entget i3)))))"
                )
            );

            // AutoCAD 2021 (le64b-probe [r17-blk-emx-all], [r17-blk-emx-em], le64b-probe2 [r17-poly-in-blk-emx]):
            Assert.Equal(
                "(<Entity name: 0> <Entity name: 0> nil T)",
                Value(
                    session,
                    "(progn (setq b1 (entmakex '((0 . \"BLOCK\") (2 . \"B17X\") (70 . 0) (10 0 0 0))) b2 (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))) b3 (entmakex '((0 . \"ENDBLK\")))) (list b1 b2 b3 (not (null (tblsearch \"BLOCK\" \"B17X\")))))"
                )
            );
            Assert.Equal(
                "(<Entity name: 0> T \"B17Y\")",
                Value(
                    session,
                    "(progn (setq b4 (entmakex '((0 . \"BLOCK\") (2 . \"B17Y\") (70 . 0) (10 0 0 0))) b5 (entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))) b6 (entmake '((0 . \"ENDBLK\")))) (list b4 (not (null b5)) b6))"
                )
            );
            Assert.Equal(
                "(<Entity name: 0> <Entity name: 0> <Entity name: 0> <Entity name: 0> \"B17P\")",
                Value(
                    session,
                    "(progn (setq a (entmakex '((0 . \"BLOCK\") (2 . \"B17P\") (70 . 0) (10 0 0 0))) b (entmakex '((0 . \"POLYLINE\") (66 . 1) (70 . 0))) c (entmakex '((0 . \"VERTEX\") (10 0 0 0))) d (entmakex '((0 . \"SEQEND\"))) e (entmake '((0 . \"ENDBLK\")))) (list a b c d e))"
                )
            );

            // AutoCAD 2021 (le64b-probe2 [r17-poly-emx-refuse]): refusing entity while complex pending.
            Assert.Equal(
                "Invalid complex object.nil",
                Value(
                    session,
                    "(progn (entmakex '((0 . \"POLYLINE\") (66 . 1) (70 . 0))) (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))))"
                )
            );
        }

        #endregion

        #region Row 20: required 100 subclass markers for R13+ entities and group 13 for SOLID/TRACE/3DFACE

        [Theory]
        // AutoCAD 2021 (03-entmake-entmakex-nav.txt, le64b-probe [r20-*], le64b-probe2 [r20-*]):
        [InlineData("(entmake '((0 . \"MTEXT\") (10 0 0 0) (40 . 2.5) (1 . \"hi\")))")]
        [InlineData("(entmake '((0 . \"MTEXT\") (100 . \"AcDbEntity\") (10 0 0 0) (1 . \"hi\")))")]
        [InlineData("(entmake '((0 . \"MTEXT\") (100 . \"AcDbMText\") (10 0 0 0) (1 . \"hi\")))")]
        [InlineData(
            "(entmake '((0 . \"MTEXT\") (100 . \"AcDbMText\") (100 . \"AcDbEntity\") (10 0 0 0) (1 . \"hi\")))"
        )]
        [InlineData(
            "(entmake '((0 . \"MTEXT\") (100 . \"acdbentity\") (100 . \"acdbmtext\") (10 0 0 0) (1 . \"hi\")))"
        )]
        [InlineData("(entmake '((0 . \"LWPOLYLINE\") (90 . 2) (10 0 0) (10 5 0)))")]
        [InlineData("(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbPolyline\") (90 . 2) (10 0 0) (10 5 0)))")]
        [InlineData("(entmake '((0 . \"ELLIPSE\") (10 0 0 0) (11 5 0 0) (40 . 0.5)))")]
        [InlineData("(entmake '((0 . \"ELLIPSE\") (100 . \"AcDbEllipse\") (10 0 0 0) (11 5 0 0) (40 . 0.5)))")]
        [InlineData("(entmake '((0 . \"SPLINE\") (71 . 3) (74 . 3) (11 0 0 0) (11 5 5 0) (11 10 0 0)))")]
        [InlineData(
            "(entmake '((0 . \"SPLINE\") (100 . \"AcDbSpline\") (71 . 3) (74 . 3) (11 0 0 0) (11 5 5 0) (11 10 0 0)))"
        )]
        [InlineData("(entmake '((0 . \"RAY\") (10 0 0 0) (11 1 0 0)))")]
        [InlineData("(entmake '((0 . \"RAY\") (100 . \"AcDbRay\") (10 0 0 0) (11 1 0 0)))")]
        [InlineData("(entmake '((0 . \"XLINE\") (10 0 0 0) (11 1 0 0)))")]
        [InlineData("(entmake '((0 . \"XLINE\") (100 . \"AcDbXline\") (10 0 0 0) (11 1 0 0)))")]
        [InlineData("(entmake '((0 . \"LEADER\") (10 0 0 0) (10 5 5 0)))")]
        [InlineData("(entmake '((0 . \"LEADER\") (100 . \"AcDbLeader\") (10 0 0 0) (10 5 5 0)))")]
        [InlineData(
            "(entmake '((0 . \"HATCH\") (10 0 0 0) (210 0 0 1) (2 . \"SOLID\") (70 . 1) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (98 . 0)))"
        )]
        [InlineData(
            "(entmake '((0 . \"HATCH\") (100 . \"AcDbHatch\") (10 0 0 0) (210 0 0 1) (2 . \"SOLID\") (70 . 1) (71 . 0) (91 . 0) (75 . 0) (76 . 1) (98 . 0)))"
        )]
        [InlineData("(entmake '((0 . \"SOLID\") (10 0 0 0) (11 1 0 0) (12 0 1 0)))")]
        [InlineData("(entmake '((0 . \"TRACE\") (10 0 0 0) (11 1 0 0) (12 0 1 0)))")]
        [InlineData("(entmake '((0 . \"3DFACE\") (10 0 0 0) (11 1 0 0) (12 0 1 0)))")]
        public void Row20_Entmake_RejectsMissing100MarkersOnR13PlusEntities_AndMissingGroup13OnFourCornerEntities(
            string form
        )
        {
            CadCommandSession session = NewSession();
            Assert.Equal("nil", Value(session, form));
            Assert.Equal(0, session.Document.EntityCount);
        }

        #endregion

        #region Row 21: group 420 true colour derives nearest ACI group 62

        [Fact]
        public void Row21_EntmakexWithTrueColor420_SetsNearestAci62_AndDoesNotMatchByLayerFilter()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (07-edge-cases.txt [ssget-truecolor-62-256]):
            Assert.Equal(
                "((62 . 1) (420 . 16711680) nil)",
                Value(
                    session,
                    "(progn (setq e1 (entmakex '((0 . \"POINT\") (10 99 99 0) (420 . 16711680)))) (list (assoc 62 (entget e1)) (assoc 420 (entget e1)) (not (null (ssget \"X\" '((0 . \"POINT\") (62 . 256)))))))"
                )
            );

            // AutoCAD 2021 (le64b-probe [r21-tc-orange], [r21-tc-black], [r21-tc-with62-5], [r21-tc-with62-256], [r21-tc-cecolor5]):
            Assert.Equal(
                "((62 . 30) (420 . 16744448))",
                Value(
                    session,
                    "(progn (setq e2 (entmakex '((0 . \"POINT\") (10 0 0 0) (420 . 16744448)))) (list (assoc 62 (entget e2)) (assoc 420 (entget e2))))"
                )
            );
            Assert.Equal(
                "((62 . 18) (420 . 0))",
                Value(
                    session,
                    "(progn (setq e3 (entmakex '((0 . \"POINT\") (10 0 0 0) (420 . 0)))) (list (assoc 62 (entget e3)) (assoc 420 (entget e3))))"
                )
            );
            Assert.Equal(
                "((62 . 1) (420 . 16711680))",
                Value(
                    session,
                    "(progn (setq e4 (entmakex '((0 . \"POINT\") (10 0 0 0) (62 . 5) (420 . 16711680)))) (list (assoc 62 (entget e4)) (assoc 420 (entget e4))))"
                )
            );
            Assert.Equal(
                "((62 . 1) (420 . 16711680))",
                Value(
                    session,
                    "(progn (setq e5 (entmakex '((0 . \"POINT\") (10 0 0 0) (62 . 256) (420 . 16711680)))) (list (assoc 62 (entget e5)) (assoc 420 (entget e5))))"
                )
            );

            Value(session, "(setvar \"CECOLOR\" \"5\")");
            Assert.Equal(
                "((62 . 1) (420 . 16711680))",
                Value(
                    session,
                    "(progn (setq e6 (entmakex '((0 . \"POINT\") (10 0 0 0) (420 . 16711680)))) (list (assoc 62 (entget e6)) (assoc 420 (entget e6))))"
                )
            );
            Value(session, "(setvar \"CECOLOR\" \"BYLAYER\")");
        }

        #endregion
    }
}
