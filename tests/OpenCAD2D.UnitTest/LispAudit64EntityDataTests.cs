using System;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for AutoLISP entity data parity findings from audit64
    /// (package le64a: rows 2, 8, 10, 11, 12, 16, 18, 23, 24, 25, 29),
    /// verified against AutoCAD 2021 headless <c>accoreconsole.exe</c>.
    /// </summary>
    [Collection("LispSerial")]
    public sealed class LispAudit64EntityDataTests : IDisposable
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
        public void Row02_EntmodEntmakeEntmakex_BadGroupValueTypeOrKeyOrAtom_RaisesBadDxfGroup()
        {
            CadCommandSession session = NewSession();
            Value(session, "(setq e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 10 0 0))))");

            // AutoCAD 2021 (02-entmod-entupd.txt, 06-deep-verify.txt, le64a probe.txt):
            Assert.Equal(
                "bad DXF group: (10 . \"notpt\")",
                SessionErr(session, "(entmod (subst '(10 . \"notpt\") (assoc 10 (entget e)) (entget e)))")
            );
            Assert.Equal(
                "bad DXF group: (62 . \"red\")",
                SessionErr(session, "(entmod (append (entget e) '((62 . \"red\"))))")
            );
            Assert.Equal("bad DXF group: (\"a\" . 1)", SessionErr(session, "(entmod (list (cons -1 e) '(\"a\" . 1)))"));
            Assert.Equal("bad DXF group: 1", SessionErr(session, "(entmod (list (cons -1 e) 1))"));
            Assert.Equal("bad DXF group: (10 . \"notpt\")", SessionErr(session, "(entmod '((10 . \"notpt\")))"));

            Assert.Equal(
                "bad DXF group: (10 . \"notpt\")",
                SessionErr(session, "(entmake '((0 . \"LINE\") (10 . \"notpt\") (11 1 0 0)))")
            );
            Assert.Equal(
                "bad DXF group: (62 . \"red\")",
                SessionErr(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0) (62 . \"red\")))")
            );
            Assert.Equal(
                "bad DXF group: (\"a\" . 1)",
                SessionErr(session, "(entmake '((0 . \"LINE\") (\"a\" . 1) (10 0 0 0) (11 1 0 0)))")
            );
            Assert.Equal(
                "bad DXF group: 1",
                SessionErr(session, "(entmake '((0 . \"LINE\") 1 (10 0 0 0) (11 1 0 0)))")
            );
            Assert.Equal("bad DXF group: nil", SessionErr(session, "(entmake '(nil))"));
            Assert.Equal("bad DXF group: (10 1)", SessionErr(session, "(entmake '((0 . \"LINE\") (10 1) (11 1 0 0)))"));
            Assert.Equal(
                "bad DXF group: (10 1 2 3 4)",
                SessionErr(session, "(entmake '((0 . \"LINE\") (10 1 2 3 4) (11 1 0 0)))")
            );
            Assert.Equal(
                "bad DXF group: (330 . \"155\")",
                SessionErr(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0) (330 . \"155\")))")
            );
            Assert.Equal(
                "bad DXF group: (1000 . \"abc\")",
                SessionErr(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0) (1000 . \"abc\")))")
            );
            Assert.Equal(
                "bad DXF group: (\"a\" . 1)",
                SessionErr(session, "(entmake '((0 . \"DICTIONARY\") (100 . \"AcDbDictionary\") (\"a\" . 1)))")
            );
            Assert.Equal(
                "bad DXF group: 1",
                SessionErr(session, "(entmake '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") 1))")
            );

            Assert.Equal(
                "bad DXF group: (10 . \"notpt\")",
                SessionErr(session, "(entmakex '((0 . \"LINE\") (10 . \"notpt\") (11 1 0 0)))")
            );
            Assert.Equal(
                "bad DXF group: (\"a\" . 1)",
                SessionErr(session, "(entmakex '((0 . \"LINE\") (\"a\" . 1) (10 0 0 0) (11 1 0 0)))")
            );
            Assert.Equal(
                "bad DXF group: 1",
                SessionErr(session, "(entmakex '((0 . \"LINE\") 1 (10 0 0 0) (11 1 0 0)))")
            );

            Assert.Equal("nil", Value(session, "(entmake '())"));
            Assert.Equal("nil", Value(session, "(entmod '())"));
        }

        [Fact]
        public void Row08_Entmod_Group5RefusesDifferentHandle_Group67MovesSpace_Group410Ignored()
        {
            CadCommandSession session = NewSession();
            Value(session, "(setq e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 10 0 0))))");
            Value(session, "(setq h (cdr (assoc 5 (entget e))))");

            // AutoCAD 2021 (02-entmod-entupd.txt, probe.txt): different handle or padded handle -> nil; same handle (any case) -> ok.
            Assert.Equal("nil", Value(session, "(entmod (subst '(5 . \"FFFF\") (assoc 5 (entget e)) (entget e)))"));
            Assert.Equal("nil", Value(session, "(entmod (list (cons -1 e) '(5 . \"FFFF\")))"));
            Assert.Equal("nil", Value(session, "(entmod (list (cons -1 e) (cons 5 (strcat \"00\" h))))"));
            Assert.Equal("T", Value(session, "(not (null (entmod (list (cons -1 e) (cons 5 (strcase h T))))))"));
            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(setq l0 (entget (tblobjname \"LAYER\" \"0\"))) (entmod (subst '(5 . \"FFFF\") (assoc 5 l0) l0))"
                )
            );

            // AutoCAD 2021 (02-entmod-entupd.txt, probe.txt): (67 . 1) moves Model entity to active Paper Space; (67 . 0) moves back.
            Assert.Equal(
                "T",
                Value(session, "(not (null (entmod (subst '(67 . 1) (assoc 67 (entget e)) (entget e)))))")
            );
            Assert.Equal(
                "((67 . 1) (410 . \"Layout1\"))",
                Value(session, "(list (assoc 67 (entget e)) (assoc 410 (entget e)))")
            );

            Assert.Equal("T", Value(session, "(not (null (entmod (list (cons -1 e) '(67 . 0)))))"));
            Assert.Equal(
                "((67 . 0) (410 . \"Model\"))",
                Value(session, "(list (assoc 67 (entget e)) (assoc 410 (entget e)))")
            );

            // AutoCAD 2021 (probe.txt): non-0/1 group 67 and group 410 alone are ignored without error.
            Assert.Equal("T", Value(session, "(not (null (entmod (list (cons -1 e) '(67 . 2)))))"));
            Assert.Equal(
                "((67 . 0) (410 . \"Model\"))",
                Value(session, "(list (assoc 67 (entget e)) (assoc 410 (entget e)))")
            );
            Assert.Equal("T", Value(session, "(not (null (entmod (list (cons -1 e) '(410 . \"Layout1\")))))"));
            Assert.Equal(
                "((67 . 0) (410 . \"Model\"))",
                Value(session, "(list (assoc 67 (entget e)) (assoc 410 (entget e)))")
            );
        }

        [Fact]
        public void Row10_Entmod_ShrinksRepeatedGroupsOnLeaderAndSpline()
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1027"), null);
            var leader = new DxfLeader();
            leader.AppendVertex(new GeoPoint3(0.0, 0.0, 0.0));
            leader.AppendVertex(new GeoPoint3(5.0, 5.0, 0.0));
            leader.AppendVertex(new GeoPoint3(10.0, 5.0, 0.0));
            document.Database.ModelSpace.AppendEntity(leader);
            document.RefreshEntity(leader.Handle);

            CadCommandSession session = Session(document);
            Value(session, "(setq eLead (handent \"" + leader.Handle + "\"))");

            // AutoCAD 2021 (07-edge-cases.txt [lead-after-cnt], probe.txt [r10-lead-no76-shrink]):
            // Shrinking LEADER from 3 vertices to 2 drops the surplus vertex and keeps 76 synced.
            Value(
                session,
                "(setq dLead (vl-remove-if (function (lambda (p) (or (= (car p) 10) (= (car p) 76)))) (entget eLead)))"
            );
            Assert.Equal("T", Value(session, "(not (null (entmod (append dLead '((76 . 2) (10 0 0 0) (10 5 5 0))))))"));
            Assert.Equal(
                "(2 2)",
                Value(
                    session,
                    "(list (cdr (assoc 76 (entget eLead))) (length (vl-remove-if-not (function (lambda (p) (= (car p) 10))) (entget eLead))))"
                )
            );

            // AutoCAD 2021 (07-edge-cases.txt [spl-after-cnt], probe3.txt [r10-spl-weight-shrink]):
            // Shrinking SPLINE from 4 control points / 7 knots / 4 weights to 3 / 6 / 3 drops surplus old groups.
            Value(
                session,
                "(setq eSpl (entmakex '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") "
                    + "(70 . 12) (71 . 2) (72 . 7) (73 . 4) (74 . 0) "
                    + "(40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 0.5) (40 . 1.0) (40 . 1.0) (40 . 1.0) "
                    + "(10 0 0 0) (10 2 4 0) (10 6 4 0) (10 8 0 0) "
                    + "(41 . 1.0) (41 . 2.0) (41 . 2.0) (41 . 1.0))))"
            );
            Value(
                session,
                "(setq dSpl (vl-remove-if (function (lambda (p) (member (car p) '(10 40 41 72 73)))) (entget eSpl)))"
            );
            Assert.Equal(
                "T",
                Value(
                    session,
                    "(not (null (entmod (append dSpl '((72 . 6) (73 . 3) "
                        + "(40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) "
                        + "(10 0 0 0) (10 4 4 0) (10 8 0 0) "
                        + "(41 . 1.0) (41 . 2.0) (41 . 1.0))))))"
                )
            );
            Assert.Equal(
                "(6 3 6 3 3)",
                Value(
                    session,
                    "(list (cdr (assoc 72 (entget eSpl))) (cdr (assoc 73 (entget eSpl))) "
                        + "(length (vl-remove-if-not (function (lambda (p) (= (car p) 40))) (entget eSpl))) "
                        + "(length (vl-remove-if-not (function (lambda (p) (= (car p) 10))) (entget eSpl))) "
                        + "(length (vl-remove-if-not (function (lambda (p) (= (car p) 41))) (entget eSpl))))"
                )
            );
        }

        [Fact]
        public void Row11_EntgetLwpolyline_Omits43WhenWidthsVaryAndFillsPerVertexFromConstant43()
        {
            CadCommandSession session = NewSession();

            // AutoCAD 2021 (01-entget-types.txt [LWPOLYLINE-cmd], probe.txt [r11-var-vtx-w]): varying widths -> no group 43.
            Value(
                session,
                "(setq eVar (entmakex '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") "
                    + "(90 . 2) (70 . 0) (10 0 0) (40 . 1.0) (41 . 2.0) (10 10 0) (40 . 2.0) (41 . 2.0))))"
            );
            Assert.Equal("nil", Value(session, "(assoc 43 (entget eVar))"));

            // AutoCAD 2021 (02-entmod-entupd.txt [LWPOLYLINE-constw]): constant 43 fills each vertex's 40 and 41.
            Value(
                session,
                "(setq eConst (entmakex '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") "
                    + "(90 . 2) (70 . 0) (43 . 1.5) (10 0 0) (10 10 0))))"
            );
            Assert.Equal("(43 . 1.5)", Value(session, "(assoc 43 (entget eConst))"));
            Assert.Equal(
                "((40 . 1.5) (41 . 1.5) (40 . 1.5) (41 . 1.5))",
                Value(session, "(vl-remove-if-not (function (lambda (p) (member (car p) '(40 41)))) (entget eConst))")
            );

            // AutoCAD 2021 (probe.txt [r11-same-vtx-w]): uniform per-vertex widths emit matching 43.
            Value(
                session,
                "(setq eSame (entmakex '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") "
                    + "(90 . 2) (70 . 0) (10 0 0) (40 . 2.0) (41 . 2.0) (10 10 0) (40 . 2.0) (41 . 2.0))))"
            );
            Assert.Equal("(43 . 2.0)", Value(session, "(assoc 43 (entget eSame))"));
        }

        [Fact]
        public void Row12_EntgetDimension_RadialDiametricOrdinateAngular_IncludeAllSixSubclassDefaults()
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1027"), null);
            DxfBlockTableRecord ms = document.Database.ModelSpace;
            DxfDimStyleTableRecord dimStyle = document.Database.DimStyleTable["Standard"];

            var rad = new DxfRadialDimension(
                new GeoPoint3(5.0, 5.0, 0.0),
                new GeoPoint3(8.0, 5.0, 0.0),
                0.0,
                string.Empty,
                dimStyle
            );
            var dia = new DxfDiametricDimension(
                new GeoPoint3(5.0, 0.0, 0.0),
                new GeoPoint3(-5.0, 0.0, 0.0),
                0.0,
                string.Empty,
                dimStyle
            );
            var ord = new DxfOrdinateDimension(
                true,
                new GeoPoint3(5.0, 5.0, 0.0),
                new GeoPoint3(5.0, 10.0, 0.0),
                string.Empty,
                dimStyle
            );
            var ang2 = new DxfLineAngularDimension2(
                new GeoPoint3(0.0, 0.0, 0.0),
                new GeoPoint3(10.0, 0.0, 0.0),
                new GeoPoint3(0.0, 0.0, 0.0),
                new GeoPoint3(0.0, 10.0, 0.0),
                new GeoPoint3(3.0, 3.0, 0.0),
                string.Empty,
                dimStyle
            );
            var ang3 = new DxfPoint3AngularDimension(
                new GeoPoint3(0.0, 0.0, 0.0),
                new GeoPoint3(10.0, 0.0, 0.0),
                new GeoPoint3(0.0, 10.0, 0.0),
                new GeoPoint3(3.0, 3.0, 0.0),
                string.Empty,
                dimStyle
            );

            var dims = new DxfDimension[] { rad, dia, ord, ang2, ang3 };

            for (int i = 0; i < dims.Length; i++)
            {
                var block = new DxfBlockTableRecord { Name = "DIMBLK_" + (i + 1) };
                document.Database.BlockTable.Add(block);
                dims[i].DimBlock = block;
                ms.AppendEntity(dims[i]);
            }

            CadCommandSession session = Session(document);

            // AutoCAD 2021 (01-entget-types.txt, 06-deep-verify.txt, probe2.txt):
            // Every DIMENSION subclass always lists (13) (14) (15) (16) (40) (50) after its subclass marker.
            foreach (DxfDimension dim in dims)
            {
                string expr =
                    "(setq d (entget (handent \""
                    + dim.Handle
                    + "\"))) "
                    + "(mapcar (function (lambda (c) (not (null (assoc c d))))) '(13 14 15 16 40 50))";
                Assert.Equal("(T T T T T T)", Value(session, expr));
            }
        }

        [Fact]
        public void Row16_Entmod_UpdatesDictionaryFlagsAndEntriesAndXdata()
        {
            CadCommandSession session = NewSession();
            Value(session, "(setq d (entmakex '((0 . \"DICTIONARY\") (100 . \"AcDbDictionary\"))))");
            Value(session, "(setq x1 (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"A\"))))");
            Value(session, "(setq x2 (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"B\"))))");

            // AutoCAD 2021 (07-edge-cases.txt [dict-entmod], probe.txt [r16-*], probe3.txt [r16-*]):
            Assert.Equal(
                "T",
                Value(session, "(not (null (entmod (subst '(280 . 1) (assoc 280 (entget d)) (entget d)))))")
            );
            Assert.Equal("(280 . 1)", Value(session, "(assoc 280 (entget d))"));

            Assert.Equal(
                "T",
                Value(session, "(not (null (entmod (list (cons -1 d) '(100 . \"AcDbDictionary\") '(281 . 2)))))")
            );
            Assert.Equal(
                "((280 . 1) (281 . 2))",
                Value(session, "(list (assoc 280 (entget d)) (assoc 281 (entget d)))")
            );

            // Adding an entry via entmod on a hard-owner dictionary stores code 360 and sets owner 330.
            Assert.Equal(
                "T",
                Value(session, "(not (null (entmod (append (entget d) (list '(3 . \"KA\") (cons 350 x1))))))")
            );
            Assert.Equal("T", Value(session, "(equal (cdr (assoc 360 (entget d))) x1)"));
            Assert.Equal("T", Value(session, "(equal (cdr (assoc 330 (entget x1))) d)"));

            // Replacing entries clears old entries and updates 280/281.
            Assert.Equal(
                "T",
                Value(
                    session,
                    "(not (null (entmod (list (cons -1 d) '(0 . \"DICTIONARY\") '(100 . \"AcDbDictionary\") "
                        + "'(280 . 0) '(281 . 1) '(3 . \"KB\") (cons 350 x2)))))"
                )
            );
            Assert.Equal("nil", Value(session, "(dictsearch d \"KA\")"));
            Assert.Equal("T", Value(session, "(equal (cdr (assoc 350 (entget d))) x2)"));

            // Wrong handle returns nil; invalid value types throw bad DXF group.
            Assert.Equal("nil", Value(session, "(entmod (subst '(5 . \"FFFF\") (assoc 5 (entget d)) (entget d)))"));
            Assert.Equal(
                "bad DXF group: (280 . \"x\")",
                SessionErr(
                    session,
                    "(entmod (list (cons -1 d) '(0 . \"DICTIONARY\") '(100 . \"AcDbDictionary\") '(280 . \"x\")))"
                )
            );
        }

        [Fact]
        public void Row18_Entupd_ReturnsNilForSeqendAndKeepsVertexAndAttribWorking()
        {
            CadCommandSession session = NewSession();
            Value(session, "(entmake '((0 . \"POLYLINE\") (66 . 1) (70 . 0)))");
            Value(session, "(entmake '((0 . \"VERTEX\") (10 0 0 0)))");
            Value(session, "(entmake '((0 . \"VERTEX\") (10 10 0 0)))");
            Value(session, "(entmake '((0 . \"SEQEND\")))");
            Value(session, "(setq ePl (entlast) eV1 (entnext ePl) eV2 (entnext eV1) ePlSeq (entnext eV2))");

            // AutoCAD 2021 (02-entmod-entupd.txt [entupd-pl-seq]): SEQEND -> nil, VERTEX and POLYLINE -> ename.
            Assert.Equal("T", Value(session, "(eq ePl (entupd ePl))"));
            Assert.Equal("T", Value(session, "(eq eV1 (entupd eV1))"));
            Assert.Equal("nil", Value(session, "(entupd ePlSeq)"));

            // Also verify INSERT's ATTRIB and SEQEND (probe.txt [r18-entupd-att], [r18-entupd-ins-seq]).
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"BA18\") (70 . 2) (10 0 0 0)))");
            Value(
                session,
                "(entmake '((0 . \"ATTDEF\") (10 0 0 0) (40 . 1.0) (1 . \"v\") (3 . \"P\") (2 . \"T\") (70 . 0)))"
            );
            Value(session, "(entmake '((0 . \"ENDBLK\")))");
            Value(session, "(entmake '((0 . \"INSERT\") (2 . \"BA18\") (10 0 0 0) (66 . 1)))");
            Value(session, "(entmake '((0 . \"ATTRIB\") (10 0 0 0) (40 . 1.0) (1 . \"val\") (2 . \"T\") (70 . 0)))");
            Value(session, "(entmake '((0 . \"SEQEND\")))");
            Value(session, "(setq eIns (entlast) eAtt (entnext eIns) eInsSeq (entnext eAtt))");

            Assert.Equal("T", Value(session, "(eq eAtt (entupd eAtt))"));
            Assert.Equal("nil", Value(session, "(entupd eInsSeq)"));
        }

        [Fact]
        public void Row23_Groups999AndMinus4_MatchAutoCad2021InEntmakeEntmakexAndEntmod()
        {
            CadCommandSession session = NewSession();
            Value(session, "(setq e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 10 0 0))))");

            // AutoCAD 2021 (02-entmod-entupd.txt [entmod-bad-code-999], probe.txt [r23-*]):
            // Group 999 with string returns nil in entmod, entmake, entmakex; non-string raises bad DXF group.
            Assert.Equal("nil", Value(session, "(entmod (append (entget e) '((999 . \"comment\"))))"));
            Assert.Equal(
                "nil",
                Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0) (999 . \"comment\")))")
            );
            Assert.Equal(
                "nil",
                Value(session, "(entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0) (999 . \"comment\")))")
            );
            Assert.Equal(
                "nil",
                Value(session, "(entmod (append (entget (tblobjname \"LAYER\" \"0\")) '((999 . \"comment\"))))")
            );
            Assert.Equal(
                "bad DXF group: (999 . 123)",
                SessionErr(session, "(entmod (append (entget e) '((999 . 123))))")
            );

            // AutoCAD 2021 (06-deep-verify.txt [em-bad-neg4], probe.txt [r23-*]):
            // (-4 . "x") is ignored and succeeds in entmake/entmakex, returns nil in entmod, and (-4 . 123) throws bad DXF group.
            Assert.Equal(
                "T",
                Value(session, "(not (null (entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0) (-4 . \"x\")))))")
            );
            Assert.Equal(
                "(T nil)",
                Value(
                    session,
                    "(setq en4 (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0) (-4 . \"x\")))) "
                        + "(list (not (null en4)) (assoc -4 (entget en4)))"
                )
            );
            Assert.Equal("nil", Value(session, "(entmod (append (entget e) '((-4 . \"x\"))))"));
            Assert.Equal(
                "bad DXF group: (-4 . 123)",
                SessionErr(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0) (-4 . 123)))")
            );
            Assert.Equal(
                "bad DXF group: (-4 . 123)",
                SessionErr(session, "(entmod (append (entget e) '((-4 . 123))))")
            );
        }

        [Fact]
        public void Row24_EntgetAcDbEntityHead_OrdersDisplayGroupsLikeAutoCad2021()
        {
            CadCommandSession session = NewSession();
            Value(
                session,
                "(setq eAll (entmakex '((0 . \"LINE\") (8 . \"0\") (62 . 1) (420 . 16711680) "
                    + "(430 . \"RAL CLASSIC$RAL 1000\") (6 . \"Continuous\") (48 . 2.0) (370 . 30) "
                    + "(60 . 1) (440 . 33554559) (10 0 0 0) (11 1 0 0))))"
            );

            // AutoCAD 2021 (07-edge-cases.txt [line-allhead-codes], probe.txt [r24-with-430]):
            // ... 8 62 420 430 6 440 48 60 370 100 10 11 210
            Assert.Equal(
                "(-1 0 330 5 100 67 410 8 62 420 430 6 440 48 60 370 100 10 11 210)",
                Value(session, "(mapcar 'car (entget eAll))")
            );
        }

        [Fact]
        public void Row25_EntgetSolidAndTrace_IncludeDefaultThickness39AndExtrusion210()
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1027"), null);
            var solid = new DxfSolid(
                new GeoPoint3(0.0, 0.0, 0.0),
                new GeoPoint3(1.0, 0.0, 0.0),
                new GeoPoint3(0.0, 1.0, 0.0),
                new GeoPoint3(1.0, 1.0, 0.0)
            );
            document.Database.ModelSpace.AppendEntity(solid);

            CadCommandSession session = Session(document);

            // AutoCAD 2021 (01-entget-types.txt [SOLID-cmd], probe.txt [r25-trace]):
            // ... (100 . "AcDbTrace") (10) (11) (12) (13) (39 . 0.0) (210 0.0 0.0 1.0)
            Assert.Equal(
                "(-1 0 330 5 100 67 410 8 100 10 11 12 13 39 210)",
                Value(session, "(mapcar 'car (entget (handent \"" + solid.Handle + "\")))")
            );
            Assert.Equal(
                "((39 . 0.0) (210 0.0 0.0 1.0))",
                Value(
                    session,
                    "(setq ds (entget (handent \"" + solid.Handle + "\"))) (list (assoc 39 ds) (assoc 210 ds))"
                )
            );

            Value(session, "(setq eTr (entmakex '((0 . \"TRACE\") (10 0 0 0) (11 1 0 0) (12 0 1 0) (13 1 1 0))))");
            Assert.Equal(
                "((39 . 0.0) (210 0.0 0.0 1.0))",
                Value(session, "(list (assoc 39 (entget eTr)) (assoc 210 (entget eTr)))")
            );
        }

        [Fact]
        public void Row29_EntmodEllipse_NormalizesEndParameter42IntoStartToStartPlusTwoPi()
        {
            CadCommandSession session = NewSession();
            Value(
                session,
                "(setq eEl (entmakex '((0 . \"ELLIPSE\") (100 . \"AcDbEntity\") (100 . \"AcDbEllipse\") "
                    + "(10 0 0 0) (11 5 0 0) (40 . 0.5) (41 . 0.0) (42 . 3.14159265358979))))"
            );

            // AutoCAD 2021 (07-edge-cases.txt [ell-after]): 41 = -1.0, 42 = 20.0 -> 42 clamped to -1.0 + 2*pi.
            Value(session, "(entmod (subst '(41 . -1.0) (assoc 41 (entget eEl)) (entget eEl)))");
            Value(session, "(entmod (subst '(42 . 20.0) (assoc 42 (entget eEl)) (entget eEl)))");
            Assert.Equal("T", Value(session, "(< (abs (- (cdr (assoc 42 (entget eEl))) (+ -1.0 (* 2.0 pi)))) 1e-6)"));

            // AutoCAD 2021 (probe2.txt [r29-2-1], [r29-2-neg5]): 42 < 41 shifts up by multiples of 2*pi.
            Value(
                session,
                "(setq d (entget eEl) d (subst '(41 . 2.0) (assoc 41 d) d) d (subst '(42 . 1.0) (assoc 42 d) d)) (entmod d)"
            );
            Assert.Equal("T", Value(session, "(< (abs (- (cdr (assoc 42 (entget eEl))) (+ 1.0 (* 2.0 pi)))) 1e-6)"));

            Value(
                session,
                "(setq d (entget eEl) d (subst '(41 . 2.0) (assoc 41 d) d) d (subst '(42 . -5.0) (assoc 42 d) d)) (entmod d)"
            );
            Assert.Equal("T", Value(session, "(< (abs (- (cdr (assoc 42 (entget eEl))) (+ -5.0 (* 4.0 pi)))) 1e-6)"));

            // AutoCAD 2021 (probe2.txt [r29-1-1]): 42 == 41 is refused (nil).
            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(setq d (entget eEl) d (subst '(41 . 1.0) (assoc 41 d) d) d (subst '(42 . 1.0) (assoc 42 d) d)) (entmod d)"
                )
            );
        }
    }
}
