using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for AutoLISP entity data parity findings from audit64 (package le64c: rows 1, 3, 4, 5, 9, 14, 19,
    /// 22, 26, 27, 28), verified against AutoCAD 2021 headless <c>accoreconsole.exe</c>.
    /// </summary>
    [Collection("LispSerial")]
    public sealed class LispAudit64Le64cTests : IDisposable
    {
        public void Dispose()
        {
            WaitingRoutines.EndAll();
            LispApplication.Reset();
        }

        private static CadCommandSession NewSession() => Session(CadDocument.From(new DxfDatabase("AC1027"), null));

        private static string Value(CadCommandSession session, string expression) =>
            session.Lisp.Run(expression).Output;

        private static string SessionErr(CadCommandSession session, string expression)
        {
            LispResult result = session.Lisp.Run(expression);
            Assert.True(result.Failed, "Expected error for: " + expression + ", got: " + result.Output);
            return result.Error;
        }

        [Fact]
        public void Row01_Xdsize_AcceptsLeadingMinus3Form_AndRejectsMalformedVariants()
        {
            CadCommandSession session = NewSession();
            Value(session, "(regapp \"XAPP1\")");
            Value(session, "(regapp \"XAPP2\")");

            // AutoCAD 2021 (06-deep-verify.txt [xdsize-neg3-*], probe.txt [xdsize-neg3-*]):
            Assert.Equal("12", Value(session, "(xdsize '(-3 (\"XAPP1\" (1000 . \"abc\"))))"));
            Assert.Equal("18", Value(session, "(xdsize '(-3 (\"XAPP1\" (1000 . \"abc\")) (\"XAPP2\" (1070 . 1))))"));
            Assert.Equal("0", Value(session, "(xdsize '(-3 (\"XAPP1\")))"));
            Assert.Equal("6", Value(session, "(xdsize '(-3 (\"XAPP1\" (1004 . \"ABC\"))))"));
            Assert.Equal("nil", Value(session, "(xdsize '(-3 (\"NO_APP\" (1000 . \"abc\"))))"));
            Assert.Equal("nil", Value(session, "(xdsize '(-3 (\"XAPP1\" (1003 . \"NO_SUCH_LAY\"))))"));

            // Malformed -3 forms still raise bad xdata list with the original list.
            Assert.Equal("bad xdata list: (-3)", SessionErr(session, "(xdsize '(-3))"));
            Assert.Equal("bad xdata list: (-3 . 1)", SessionErr(session, "(xdsize '(-3 . 1))"));
            Assert.Equal(
                "bad xdata list: (-3 (-3 (\"XAPP1\" (1000 . \"abc\"))))",
                SessionErr(session, "(xdsize '(-3 (-3 (\"XAPP1\" (1000 . \"abc\")))))")
            );
            Assert.Equal(
                "bad xdata list: ((-3 (\"XAPP1\" (1000 . \"abc\"))))",
                SessionErr(session, "(xdsize '((-3 (\"XAPP1\" (1000 . \"abc\")))))")
            );
        }

        [Fact]
        public void Row03_Tblobjname_FindsModelSpaceAndPaperSpaceBlocks_WhileTblsearchReturnsNil()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (06-deep-verify.txt [blk-tblo-ms]/[blk-tblo-ps], probe.txt [tblo-ms]/[tblo-ps]):
            Assert.Equal("T", Value(session, "(not (null (tblobjname \"BLOCK\" \"*Model_Space\")))"));
            Assert.Equal("T", Value(session, "(not (null (tblobjname \"BLOCK\" \"*model_space\")))"));
            Assert.Equal("T", Value(session, "(not (null (tblobjname \"BLOCK\" \"*Paper_Space\")))"));
            Assert.Equal(
                "\"BLOCK\"",
                Value(session, "(cdr (assoc 0 (entget (tblobjname \"BLOCK\" \"*Model_Space\"))))")
            );
            Assert.Equal(
                "\"*Model_Space\"",
                Value(session, "(cdr (assoc 2 (entget (tblobjname \"BLOCK\" \"*Model_Space\"))))")
            );
            Assert.Equal(
                "\"*Paper_Space\"",
                Value(session, "(cdr (assoc 2 (entget (tblobjname \"BLOCK\" \"*Paper_Space\"))))")
            );
            Assert.Equal("nil", Value(session, "(tblsearch \"BLOCK\" \"*Model_Space\")"));
            Assert.Equal("nil", Value(session, "(tblsearch \"BLOCK\" \"*Paper_Space\")"));
        }

        [Fact]
        public void Row04_Ssadd_RejectsTableRecordsObjectsBlockEntitiesAndSeqend_WhileAcceptingSpaceAndSubEntities()
        {
            CadCommandSession session = NewSession();
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"TB1\") (70 . 0) (10 0 0 0)))");
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0)))");
            Value(session, "(entmake '((0 . \"ENDBLK\")))");
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"TBEMPTY\") (70 . 0) (10 0 0 0)))");
            Value(session, "(entmake '((0 . \"ENDBLK\")))");
            Value(session, "(setq _eBlkLine (cdr (assoc -2 (tblsearch \"BLOCK\" \"TB1\"))))");
            Value(session, "(setq _eBlkEnd (cdr (assoc -2 (tblsearch \"BLOCK\" \"TBEMPTY\"))))");
            Value(session, "(entmake '((0 . \"POLYLINE\") (66 . 1) (70 . 0)))");
            Value(session, "(entmake '((0 . \"VERTEX\") (10 0 0 0)))");
            Value(session, "(entmake '((0 . \"SEQEND\")))");
            Value(session, "(setq _ePl (entlast) _eV1 (entnext _ePl) _eSeq (entnext _eV1))");
            Value(session, "(setq _eXr (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"v\"))))");
            Value(session, "(setq _eLine (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))))");
            Value(session, "(setq _ePsLine (entmakex '((0 . \"LINE\") (67 . 1) (10 0 0 0) (11 1 0 0))))");
            Value(session, "(setq _eErased (entmakex '((0 . \"LINE\") (10 2 0 0) (11 3 0 0))))");
            Value(session, "(entdel _eErased)");
            Value(session, "(setq _ss (ssadd _eLine))");

            // AutoCAD 2021 (05-ssget-ssops.txt, 06-deep-verify.txt, probe.txt, probe2.txt):
            Assert.Equal("nil", Value(session, "(ssadd (tblobjname \"LAYER\" \"0\"))"));
            Assert.Equal("(nil 1)", Value(session, "(list (ssadd (tblobjname \"LAYER\" \"0\") _ss) (sslength _ss))"));
            Assert.Equal("nil", Value(session, "(ssadd (tblobjname \"STYLE\" \"Standard\"))"));
            Assert.Equal("nil", Value(session, "(ssadd (namedobjdict))"));
            Assert.Equal("(nil 1)", Value(session, "(list (ssadd (namedobjdict) _ss) (sslength _ss))"));
            Assert.Equal("nil", Value(session, "(ssadd _eXr)"));
            Assert.Equal("nil", Value(session, "(ssadd (tblobjname \"BLOCK\" \"TB1\"))"));
            Assert.Equal("nil", Value(session, "(ssadd (tblobjname \"BLOCK\" \"*Model_Space\"))"));
            Assert.Equal("nil", Value(session, "(ssadd _eBlkLine)"));
            Assert.Equal("nil", Value(session, "(ssadd _eBlkEnd)"));
            Assert.Equal("nil", Value(session, "(ssadd _eSeq)"));

            // Space entities, VERTEX, Paper Space entities, and erased graphic entities are accepted.
            Assert.Equal("T", Value(session, "(not (null (ssadd _eV1)))"));
            Assert.Equal("T", Value(session, "(not (null (ssadd _ePsLine)))"));
            Assert.Equal("T", Value(session, "(not (null (ssadd _eErased)))"));
            Assert.Equal("T", Value(session, "(not (null (ssadd _eV1 _ss)))"));
            Assert.Equal("2", Value(session, "(sslength _ss)"));
        }

        [Fact]
        public void Row05_Ssget_FilterNumericTolerance_MatchesAutoCad2021()
        {
            CadCommandSession session = NewSession();
            Value(session, "(setq _c1 (entmakex '((0 . \"CIRCLE\") (10 50 50 0) (40 . 1.0005))))");

            // AutoCAD 2021 (06-deep-verify.txt [ssget-tol-0005], [ssget-tol-1e8]): 1.0005 and 1.00000001 do not equal 1.0.
            Assert.Equal("nil", Value(session, "(ssget \"X\" '((0 . \"CIRCLE\") (40 . 1.0)))"));
            Assert.Equal("1", Value(session, "(sslength (ssget \"X\" '((0 . \"CIRCLE\") (-4 . \">\") (40 . 1.0))))"));
            Value(session, "(entdel _c1)");

            Value(session, "(setq _c2 (entmakex '((0 . \"CIRCLE\") (10 60 60 0) (40 . 1.00000001))))");
            Assert.Equal("nil", Value(session, "(ssget \"X\" '((0 . \"CIRCLE\") (40 . 1.0)))"));
            Value(session, "(entdel _c2)");

            // AutoCAD 2021 (probe2.txt): relative tolerance 1e-10, absolute floor 1e-12; > and <= are strict.
            Value(session, "(setq _c3 (entmakex (list '(0 . \"CIRCLE\") '(10 0 0 0) (cons 40 (+ 1.0 1e-11)))))");
            Assert.Equal("1", Value(session, "(sslength (ssget \"X\" '((0 . \"CIRCLE\") (40 . 1.0))))"));
            Assert.Equal("nil", Value(session, "(ssget \"X\" '((0 . \"CIRCLE\") (-4 . \"/=\") (40 . 1.0)))"));
            Assert.Equal("1", Value(session, "(sslength (ssget \"X\" '((0 . \"CIRCLE\") (-4 . \">\") (40 . 1.0))))"));
            Assert.Equal("nil", Value(session, "(ssget \"X\" '((0 . \"CIRCLE\") (-4 . \"<=\") (40 . 1.0)))"));
            Value(session, "(entdel _c3)");

            // Near zero: 1e-12 does not match 0.0, 5e-13 does.
            Value(session, "(setq _p1 (entmakex (list '(0 . \"POINT\") (list 10 1e-12 0.0 0.0))))");
            Assert.Equal("nil", Value(session, "(ssget \"X\" '((0 . \"POINT\") (10 0.0 0.0 0.0)))"));
            Value(session, "(entdel _p1)");

            Value(session, "(setq _p2 (entmakex (list '(0 . \"POINT\") (list 10 5e-13 0.0 0.0))))");
            Assert.Equal("1", Value(session, "(sslength (ssget \"X\" '((0 . \"POINT\") (10 0.0 0.0 0.0))))"));
            Value(session, "(entdel _p2)");
        }

        [Fact]
        public void Row09_ViewAndVportAngles_ConvertDegreesToRadiansAndBack()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (06-deep-verify.txt [view-twist-*], [vport-twist-*]):
            Value(
                session,
                "(entmake '((0 . \"VIEW\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbViewTableRecord\") (2 . \"VWTW\") (70 . 0) (40 . 10.0) (10 1 2) (41 . 10.0) (11 0 0 1) (12 0 0 0) (50 . 0.7853981633974483)))"
            );
            Value(
                session,
                "(entmake '((0 . \"VPORT\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbViewportTableRecord\") (2 . \"VPTW\") (70 . 0) (10 0 0) (11 1 1) (12 0 0) (40 . 10.0) (50 . 0.5) (51 . 0.7853981633974483)))"
            );

            // DXF stores degrees (ViewTwist and SnapAngle properties read degrees * pi/180 back to radians).
            Assert.Equal(Math.PI / 4.0, session.Document.Database.ViewTable["VWTW"].ViewTwist, 6);
            Assert.Equal(0.5, session.Document.Database.ViewportTable["VPTW"].SnapAngle, 6);

            // AutoLISP tblsearch and entget return radians.
            Assert.Equal(
                "T",
                Value(session, "(equal (cdr (assoc 50 (tblsearch \"VIEW\" \"VWTW\"))) 0.7853981634 1e-6)")
            );
            Assert.Equal(
                "T",
                Value(session, "(equal (cdr (assoc 50 (entget (tblobjname \"VIEW\" \"VWTW\")))) 0.7853981634 1e-6)")
            );
            Assert.Equal("T", Value(session, "(equal (cdr (assoc 50 (tblsearch \"VPORT\" \"VPTW\"))) 0.5 1e-6)"));
            Assert.Equal(
                "T",
                Value(session, "(equal (cdr (assoc 51 (tblsearch \"VPORT\" \"VPTW\"))) 0.7853981634 1e-6)")
            );
            Assert.Equal(
                "T",
                Value(session, "(equal (cdr (assoc 50 (entget (tblobjname \"VPORT\" \"VPTW\")))) 0.5 1e-6)")
            );
            Assert.Equal(
                "T",
                Value(session, "(equal (cdr (assoc 51 (entget (tblobjname \"VPORT\" \"VPTW\")))) 0.7853981634 1e-6)")
            );
        }

        [Fact]
        public void Row14_Vport_TblnextSkipsActive_AndRecordListIncludesUcsCodesExcluding60_61_63()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (04-tables-dicts-xdata.txt [TBLNEXT-VPORT], [tbls-vport-act]):
            Assert.Equal("nil", Value(session, "(tblnext \"VPORT\" T)"));

            // tblsearch "*Active" still finds it, includes 65/110/111/112/79/146 and excludes 60/61/63.
            Assert.Equal("\"*Active\"", Value(session, "(cdr (assoc 2 (tblsearch \"VPORT\" \"*Active\")))"));
            Assert.Equal("(110 0.0 0.0 0.0)", Value(session, "(assoc 110 (tblsearch \"VPORT\" \"*Active\"))"));
            Assert.Equal("(111 1.0 0.0 0.0)", Value(session, "(assoc 111 (tblsearch \"VPORT\" \"*Active\"))"));
            Assert.Equal("(112 0.0 1.0 0.0)", Value(session, "(assoc 112 (tblsearch \"VPORT\" \"*Active\"))"));
            Assert.Equal("(79 . 0)", Value(session, "(assoc 79 (tblsearch \"VPORT\" \"*Active\"))"));
            Assert.Equal("(146 . 0.0)", Value(session, "(assoc 146 (tblsearch \"VPORT\" \"*Active\"))"));
            Assert.Equal("nil", Value(session, "(assoc 60 (tblsearch \"VPORT\" \"*Active\"))"));
            Assert.Equal("nil", Value(session, "(assoc 61 (tblsearch \"VPORT\" \"*Active\"))"));
            Assert.Equal("nil", Value(session, "(assoc 63 (tblsearch \"VPORT\" \"*Active\"))"));

            // Named VPORTs are walked by tblnext; tblsearch "*Active" T positions before them (probe2.txt [vp-walk-after-act-mid]).
            Value(
                session,
                "(entmake '((0 . \"VPORT\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbViewportTableRecord\") (2 . \"VP1\") (70 . 0) (10 0 0) (11 1 1) (12 0 0) (40 . 10.0)))"
            );
            Assert.Equal("\"VP1\"", Value(session, "(cdr (assoc 2 (tblnext \"VPORT\" T)))"));
            Assert.Equal("nil", Value(session, "(tblnext \"VPORT\")"));
            Assert.Equal(
                "\"VP1\"",
                Value(session, "(progn (tblsearch \"VPORT\" \"*Active\" T) (cdr (assoc 2 (tblnext \"VPORT\"))))")
            );
        }

        [Fact]
        public void Row19_Handent_AcceptsLeadingZerosAndLeadingSpaces_RejectsTrailingSpaceAndTab()
        {
            CadCommandSession session = NewSession();
            Value(session, "(setq _e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))))");
            Value(session, "(setq _h (cdr (assoc 5 (entget _e))))");
            Value(session, "(setq _hd (cdr (assoc 5 (entget (namedobjdict)))))");

            // AutoCAD 2021 (03-entmake-entmakex-nav.txt, 07-edge-cases.txt, probe.txt):
            Assert.Equal("T", Value(session, "(equal (handent (strcat \"00\" _h)) _e)"));
            Assert.Equal("T", Value(session, "(equal (handent (strcat \"  00\" _h)) _e)"));
            Assert.Equal("T", Value(session, "(equal (handent (strcat \"   \" _h)) _e)"));
            Assert.Equal("T", Value(session, "(equal (handent (strcat \"00\" _hd)) (namedobjdict))"));
            Assert.Equal("nil", Value(session, "(handent (strcat _h \" \"))"));
            Assert.Equal("nil", Value(session, "(handent (strcat _hd \" \"))"));
            Assert.Equal("nil", Value(session, "(handent (strcat \"\\t\" _h))"));
            Assert.Equal("nil", Value(session, "(handent \"0000\")"));
            // The 16-character cap counts the typed digits, leading zeros included (AutoCAD 2021: 16 gives T, 17 nil).
            Value(session, "(setq _z \"00000000000000000000\")");
            Assert.Equal("T", Value(session, "(equal (handent (strcat (substr _z 1 (- 16 (strlen _h))) _h)) _e)"));
            Assert.Equal("nil", Value(session, "(handent (strcat (substr _z 1 (- 17 (strlen _h))) _h))"));
            Assert.Equal(
                "T",
                Value(session, "(equal (handent (strcat \"    \" (substr _z 1 (- 16 (strlen _h))) _h)) _e)")
            );
            Assert.Equal("nil", Value(session, "(handent (strcat \"+\" _h))"));
            Assert.Equal("nil", Value(session, "(handent (strcat \"0x\" _h))"));
        }

        [Fact]
        public void Row22_Xdroom_ResolvesHandleAgainstDocumentAfterUndo()
        {
            CadCommandSession session = NewSession();
            LispEntityTests.Value(session, "(setq _e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))))");
            Run(session, "REGEN");
            LispEntityTests.Value(session, "(entdel _e)");
            LispEntityTests.Value(session, "(entdel _e)");
            Run(session, "U");

            Assert.Equal("16383", Value(session, "(xdroom _e)"));
        }

        [Fact]
        public void Row26_ViewAndVportPoints_Are3DInEntget_And2DInTblsearch()
        {
            CadCommandSession session = NewSession();
            Value(
                session,
                "(entmake '((0 . \"VIEW\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbViewTableRecord\") (2 . \"VW1\") (70 . 0) (40 . 10.0) (10 1 2) (41 . 20.0) (11 0 0 1) (12 0 0 0)))"
            );
            Value(
                session,
                "(entmake '((0 . \"VIEW\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbViewTableRecord\") (2 . \"VW3D\") (70 . 0) (40 . 10.0) (10 1 2 5) (41 . 20.0) (11 0 0 1) (12 0 0 0)))"
            );

            // AutoCAD 2021 (04-tables-dicts-xdata.txt, 07-edge-cases.txt, probe.txt):
            Assert.Equal("(10 1.0 2.0)", Value(session, "(assoc 10 (tblsearch \"VIEW\" \"VW1\"))"));
            Assert.Equal("(10 1.0 2.0 0.0)", Value(session, "(assoc 10 (entget (tblobjname \"VIEW\" \"VW1\")))"));
            Assert.Equal("(10 1.0 2.0)", Value(session, "(assoc 10 (tblsearch \"VIEW\" \"VW3D\"))"));
            Assert.Equal("(10 1.0 2.0 0.0)", Value(session, "(assoc 10 (entget (tblobjname \"VIEW\" \"VW3D\")))"));

            Assert.Equal("(10 0.0 0.0)", Value(session, "(assoc 10 (tblsearch \"VPORT\" \"*Active\"))"));
            Assert.Equal("(10 0.0 0.0 0.0)", Value(session, "(assoc 10 (entget (tblobjname \"VPORT\" \"*Active\")))"));
            Assert.Equal("(11 1.0 1.0 0.0)", Value(session, "(assoc 11 (entget (tblobjname \"VPORT\" \"*Active\")))"));
            Assert.Equal("(12 0.0 0.0 0.0)", Value(session, "(assoc 12 (entget (tblobjname \"VPORT\" \"*Active\")))"));
            Assert.Equal("(13 0.0 0.0 0.0)", Value(session, "(assoc 13 (entget (tblobjname \"VPORT\" \"*Active\")))"));
            Assert.Equal(
                "(14 10.0 10.0 0.0)",
                Value(session, "(assoc 14 (entget (tblobjname \"VPORT\" \"*Active\")))")
            );
            Assert.Equal(
                "(15 10.0 10.0 0.0)",
                Value(session, "(assoc 15 (entget (tblobjname \"VPORT\" \"*Active\")))")
            );
        }

        [Fact]
        public void Row27_Tblsearch_LtypeByLayerOrByBlockWithSetnext_EndsWalk()
        {
            CadCommandSession session = NewSession();
            Value(
                session,
                "(entmake '((0 . \"LTYPE\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbLinetypeTableRecord\") (2 . \"ZLT\") (70 . 0) (3 . \"Z\") (72 . 65) (73 . 0) (40 . 0.0)))"
            );

            // AutoCAD 2021 (07-edge-cases.txt [tbls-ltype-bylayer-setnext], probe.txt [ltype-bylayer-mid]):
            Assert.Equal("nil", Value(session, "(progn (tblsearch \"LTYPE\" \"ByLayer\" T) (tblnext \"LTYPE\"))"));
            Assert.Equal(
                "nil",
                Value(session, "(progn (tblnext \"LTYPE\" T) (tblsearch \"LTYPE\" \"ByLayer\" T) (tblnext \"LTYPE\"))")
            );
            Assert.Equal(
                "nil",
                Value(session, "(progn (tblnext \"LTYPE\" T) (tblsearch \"LTYPE\" \"ByBlock\" T) (tblnext \"LTYPE\"))")
            );
            Assert.Equal(
                "\"ZLT\"",
                Value(session, "(progn (tblsearch \"LTYPE\" \"Continuous\" T) (cdr (assoc 2 (tblnext \"LTYPE\"))))")
            );
        }

        [Fact]
        public void Row28_Ssget_CommaRelationalOperatorsOnScalars_MatchAutoCad2021()
        {
            CadCommandSession session = NewSession();
            Value(session, "(entmakex '((0 . \"TEXT\") (10 0 0 0) (40 . 2.5) (62 . 5) (1 . \"hi\")))");
            Value(
                session,
                "(entmakex '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 2) (70 . 1) (10 0 0) (10 5 0)))"
            );

            // AutoCAD 2021 (07-edge-cases.txt [ssget-2ops-scalar], probe2.txt [op-scalar *], [op-int *]):
            Assert.Equal("1", Value(session, "(sslength (ssget \"X\" '((0 . \"TEXT\") (-4 . \">,*\" ) (40 . 1.0))))"));
            Assert.Equal(
                "1",
                Value(session, "(sslength (ssget \"X\" '((0 . \"TEXT\") (-4 . \">,*,*\" ) (40 . 1.0))))")
            );
            Assert.Equal("1", Value(session, "(sslength (ssget \"X\" '((0 . \"TEXT\") (-4 . \"*,*\" ) (40 . 1.0))))"));
            Assert.Equal("1", Value(session, "(sslength (ssget \"X\" '((0 . \"TEXT\") (-4 . \">,*\" ) (62 . 1))))"));
            Assert.Equal(
                "1",
                Value(session, "(sslength (ssget \"X\" '((0 . \"LWPOLYLINE\") (-4 . \"&,*\" ) (70 . 1))))")
            );

            // Non-wildcard trailing operators fail on scalars in AutoCAD 2021.
            Assert.Equal("nil", Value(session, "(ssget \"X\" '((0 . \"TEXT\") (-4 . \"<,*\" ) (40 . 1.0)))"));
            Assert.Equal("nil", Value(session, "(ssget \"X\" '((0 . \"TEXT\") (-4 . \"*,>\" ) (40 . 1.0)))"));
            Assert.Equal("nil", Value(session, "(ssget \"X\" '((0 . \"TEXT\") (-4 . \">,=\" ) (40 . 1.0)))"));
            Assert.Equal("nil", Value(session, "(ssget \"X\" '((0 . \"TEXT\") (-4 . \">,=,=\" ) (40 . 1.0)))"));
            Assert.Equal("nil", Value(session, "(ssget \"X\" '((0 . \"TEXT\") (-4 . \">,=\" ) (62 . 1)))"));
            Assert.Equal("nil", Value(session, "(ssget \"X\" '((0 . \"TEXT\") (-4 . \">,*\" ) (1 . \"a\")))"));
        }

        [Fact]
        public void EntmakeAndEntmodOfArc_NormaliseAnglesIntoZeroToTwoPi()
        {
            // AutoCAD 2021 (accoreconsole, p1.utf8.txt):
            // (entmake '((0 . "ARC") (10 0 0 0) (40 . 5.0) (50 . 33.33) (51 . 123.46))) stores 50=1.9140734641 (109.668331 deg)
            // and 51=4.0794791636 (233.736939 deg); negative and >=2*pi angles wrap into [0, 2*pi) / [0, 360) for both entmake and entmod.
            CadCommandSession session = NewSession();

            Value(
                session,
                "(setq _r1 (entmake '((0 . \"ARC\") (10 0.0 0.0 0.0) (40 . 5.0) (50 . 33.33) (51 . 123.46))))"
            );
            Assert.NotEqual("nil", Value(session, "_r1"));
            double ReadAngle(string expr) => double.Parse(Value(session, expr).Trim('"'), CultureInfo.InvariantCulture);

            Assert.Equal(1.9140734641, ReadAngle("(rtos (cdr (assoc 50 (entget (entlast)))) 2 10)"), 8);
            Assert.Equal(4.0794791636, ReadAngle("(rtos (cdr (assoc 51 (entget (entlast)))) 2 10)"), 8);

            // Stored DXF angles must also be in [0, 360) so AutoCAD AUDIT reports 0 errors.
            DxfArc arc1 = All<DxfArc>(session.Document.ModelSpace).Single();
            Assert.InRange(arc1.StartAngle * 180.0 / Math.PI, 0.0, 360.0);
            Assert.InRange(arc1.EndAngle * 180.0 / Math.PI, 0.0, 360.0);
            Assert.Equal(109.668331, arc1.StartAngle * 180.0 / Math.PI, 5);
            Assert.Equal(233.736939, arc1.EndAngle * 180.0 / Math.PI, 5);

            // Negative angles wrap into [0, 2*pi): -0.5 -> 5.7831853072, -7.0 -> 5.5663706144.
            Value(session, "(entmake '((0 . \"ARC\") (10 10.0 0.0 0.0) (40 . 5.0) (50 . -0.5) (51 . -7.0)))");
            Assert.Equal(5.7831853072, ReadAngle("(rtos (cdr (assoc 50 (entget (entlast)))) 2 10)"), 8);
            Assert.Equal(5.5663706144, ReadAngle("(rtos (cdr (assoc 51 (entget (entlast)))) 2 10)"), 8);

            // Multiples of 2*pi wrap to 0.0 (and 3*pi wraps to pi).
            Value(
                session,
                "(entmake (list '(0 . \"ARC\") '(10 20.0 0.0 0.0) '(40 . 5.0) (cons 50 (* -2.0 pi)) (cons 51 (* 3.0 pi))))"
            );
            Assert.Equal(0.0, ReadAngle("(rtos (cdr (assoc 50 (entget (entlast)))) 2 10)"), 8);
            Assert.Equal(Math.PI, ReadAngle("(rtos (cdr (assoc 51 (entget (entlast)))) 2 10)"), 8);

            // entmod also normalises 50/51 into [0, 2*pi).
            Value(
                session,
                "(setq _em (entlast)) (entmod (subst '(50 . 33.33) (assoc 50 (entget _em)) (subst '(51 . -1.5) (assoc 51 (entget _em)) (entget _em))))"
            );
            Assert.Equal(1.9140734641, ReadAngle("(rtos (cdr (assoc 50 (entget _em))) 2 10)"), 8);
            Assert.Equal(4.7831853072, ReadAngle("(rtos (cdr (assoc 51 (entget _em))) 2 10)"), 8);
        }
    }

    /// <summary>Speed test for <c>ssadd</c> over 100 000 adds, isolated in <see cref="ViewerSpeedCollection"/>.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class LispSsAddSpeedTests : IDisposable
    {
        private readonly ITestOutputHelper _output;

        public LispSsAddSpeedTests(ITestOutputHelper output) => _output = output;

        public void Dispose()
        {
            WaitingRoutines.EndAll();
            LispApplication.Reset();
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Ssadd_OneHundredThousandAddsIntoOneSet_StaysFast()
        {
            var db = new DxfDatabase("AC1027");
            var line = new DxfLine(GeoPoint3.Origin, new GeoPoint3(10, 0, 0));
            db.ModelSpace.AppendEntity(line);
            CadCommandSession session = Session(CadDocument.From(db, "ssadd-speed.dxf"));
            session.Lisp.Run("(setq _e (entlast))");

            // Case 1: 100 000 repeated (ssadd _e _s) calls into one set (same benchmark as le64c review: 108 ms base -> 194 ms).
            string expr = "(progn (setq _s (ssadd)) (repeat 100000 (ssadd _e _s)) (sslength _s))";
            Assert.Equal("1", session.Lisp.Run(expr).Output);

            long bestRepeatMs = long.MaxValue;
            for (int i = 0; i < 5; i++)
            {
                var sw = Stopwatch.StartNew();
                LispResult res = session.Lisp.Run(expr);
                sw.Stop();
                Assert.Equal("1", res.Output);
                if (sw.ElapsedMilliseconds < bestRepeatMs)
                {
                    bestRepeatMs = sw.ElapsedMilliseconds;
                }
            }

            // Case 2: 100 000 distinct entities added into one set via (ssadd e s).
            var dbMany = new DxfDatabase("AC1027");
            for (int i = 0; i < 100000; i++)
            {
                dbMany.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 1, 0)));
            }

            CadCommandSession manySession = Session(CadDocument.From(dbMany, "ssadd-many.dxf"));
            Assert.Equal("100000", manySession.Lisp.Run("(setq _all (ssget \"X\")) (sslength _all)").Output);
            string distinctExpr =
                "(progn (setq _dst (ssadd) _i 0 _n (sslength _all)) (while (< _i _n) (ssadd (ssname _all _i) _dst) (setq _i (1+ _i))) (sslength _dst))";
            Assert.Equal("100000", manySession.Lisp.Run(distinctExpr).Output);

            long bestDistinctMs = long.MaxValue;
            for (int i = 0; i < 5; i++)
            {
                var sw = Stopwatch.StartNew();
                LispResult res = manySession.Lisp.Run(distinctExpr);
                sw.Stop();
                Assert.Equal("100000", res.Output);
                if (sw.ElapsedMilliseconds < bestDistinctMs)
                {
                    bestDistinctMs = sw.ElapsedMilliseconds;
                }
            }

            _output.WriteLine(
                "ssadd 100 000 adds min-of-5: repeat=" + bestRepeatMs + " ms, distinct=" + bestDistinctMs + " ms"
            );
            Assert.True(
                bestRepeatMs < 500,
                "Expected 100 000 repeated ssadd calls under 500 ms, took " + bestRepeatMs + " ms."
            );
            Assert.True(
                bestDistinctMs < 2000,
                "Expected 100 000 distinct ssadd calls under 2000 ms, took " + bestDistinctMs + " ms."
            );
        }
    }
}
