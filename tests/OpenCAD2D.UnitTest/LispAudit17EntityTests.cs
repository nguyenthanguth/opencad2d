using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for the <c>fix3-a17ent</c> package (audit17 AutoLISP findings in entity, complex entity,
    /// entity data, table record, record modification and object handling).
    /// </summary>
    public sealed class LispAudit17EntityTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Eval(CadCommandSession session, string code)
        {
            LispResult result = session.Lisp.Run(code);
            return result.Failed ? "error: " + result.Error : LispInterpreter.Print(result.Value, true);
        }

        private static string BigXdataForm(string appName) => "(let-big \"" + appName + "\")";

        private static void DefineBigXdataHelper(CadCommandSession session)
        {
            Eval(
                session,
                "(defun let-big (app / s lst) "
                    + "(setq s \"0123456789012345678901234567890123456789012345678901234567890123456789012345678901234567890123456789\") "
                    + "(setq lst nil) "
                    + "(repeat 170 (setq lst (cons (cons 1000 s) lst))) "
                    + "(list -3 (cons app lst)))"
            );
        }

        [Fact]
        public void Row08_EntdelRestoreThenUndo_ResolvesOriginalHandleInEntgetEntmodEntdel()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(setq e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))))");
            Run(session, "REGEN");
            Value(session, "(entdel e)");
            Value(session, "(entdel e)");
            Run(session, "U");

            Assert.Equal("T", Eval(session, "(not (null (entget e)))"));
            Assert.Equal(
                "T",
                Eval(session, "(not (null (entmod (subst '(8 . \"L8\") (assoc 8 (entget e)) (entget e)))))")
            );
            Assert.Equal("\"L8\"", Eval(session, "(cdr (assoc 8 (entget e)))"));
            Assert.Equal("T", Eval(session, "(not (null (entdel e)))"));
            Assert.Equal("nil", Eval(session, "(entget e)"));
        }

        [Fact]
        public void Row13_EntmakexXrecordAndDictionary_RejectsOversizedXdata()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(regapp \"APP13\")");
            DefineBigXdataHelper(session);

            Assert.Equal(
                "nil",
                Eval(
                    session,
                    "(entmakex (list '(0 . \"XRECORD\") '(100 . \"AcDbXrecord\") " + BigXdataForm("APP13") + "))"
                )
            );
            Assert.Equal(
                "nil",
                Eval(
                    session,
                    "(entmakex (list '(0 . \"DICTIONARY\") '(100 . \"AcDbDictionary\") " + BigXdataForm("APP13") + "))"
                )
            );
        }

        [Fact]
        public void Row19_AttribGroup280_PreservesLockPositionOnNoopAndAppendEntmod()
        {
            string block = TestDrawings.Block("B19", string.Empty);
            string insert =
                "0\nINSERT\n5\nB1\n8\n0\n66\n1\n2\nB19\n10\n0\n20\n0\n30\n0\n"
                + "0\nATTRIB\n5\nB2\n100\nAcDbEntity\n8\n0\n100\nAcDbText\n10\n0\n20\n0\n30\n0\n40\n2.5\n1\nVAL\n"
                + "100\nAcDbAttribute\n2\nTAG1\n70\n0\n280\n1\n"
                + "0\nSEQEND\n5\nB3\n8\n0\n";
            CadCommandSession dxfSession = Session(
                CadDocument.From(TestDrawings.Drawing(null, block, insert), "attrib280.dxf")
            );
            Value(dxfSession, "(setq a (entnext (entlast)))");
            Value(dxfSession, "(entmod (entget a))");

            Assert.Equal("(280 . 1)", Eval(dxfSession, "(last (entget a))"));

            // Also on a regular ATTRIB: appending (280 . 1) updates lock position to 1 (AutoCAD 2021).
            CadCommandSession session = Session(Blank());
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"B19B\") (70 . 0) (10 0 0 0)))");
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0)))");
            Value(session, "(entmake '((0 . \"ENDBLK\")))");
            Value(session, "(entmake '((0 . \"INSERT\") (2 . \"B19B\") (66 . 1) (10 0 0 0)))");
            Value(session, "(entmake '((0 . \"ATTRIB\") (10 0 0 0) (40 . 2.5) (1 . \"V\") (2 . \"T\") (70 . 0)))");
            Value(session, "(entmake '((0 . \"SEQEND\")))");
            Value(session, "(setq a2 (entnext (entlast)))");
            Value(session, "(entmod (append (entget a2) '((280 . 1))))");

            Assert.Equal("(280 . 1)", Eval(session, "(last (entget a2))"));

            Value(session, "(entmod (entget a2))");
            Assert.Equal("(280 . 1)", Eval(session, "(last (entget a2))"));
        }

        [Fact]
        public void Row22_EntmodVertexAndAttribInsideBlockDefinition_UpdatesSubentities()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"B22P\") (70 . 0) (10 0 0 0)))");
            Value(session, "(entmake '((0 . \"POLYLINE\") (66 . 1)))");
            Value(session, "(entmake '((0 . \"VERTEX\") (10 1 1 0)))");
            Value(session, "(entmake '((0 . \"VERTEX\") (10 2 2 0)))");
            Value(session, "(entmake '((0 . \"SEQEND\")))");
            Value(session, "(entmake '((0 . \"ENDBLK\")))");

            Assert.Equal(
                "(T (10 5.0 5.0 0.0))",
                Eval(
                    session,
                    "(setq v (entnext (cdr (assoc -2 (tblsearch \"BLOCK\" \"B22P\"))))) "
                        + "(setq r (entmod (subst '(10 5.0 5.0 0.0) (assoc 10 (entget v)) (entget v)))) "
                        + "(list (not (null r)) (assoc 10 (entget v)))"
                )
            );

            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"B22Inner\") (70 . 0) (10 0 0 0)))");
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0)))");
            Value(session, "(entmake '((0 . \"ENDBLK\")))");
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"B22A\") (70 . 0) (10 0 0 0)))");
            Value(session, "(entmake '((0 . \"INSERT\") (2 . \"B22Inner\") (66 . 1) (10 0 0 0)))");
            Value(session, "(entmake '((0 . \"ATTRIB\") (10 0 0 0) (40 . 2.5) (1 . \"OLD\") (2 . \"TAG\") (70 . 0)))");
            Value(session, "(entmake '((0 . \"SEQEND\")))");
            Value(session, "(entmake '((0 . \"ENDBLK\")))");

            Assert.Equal(
                "(T (1 . \"NEW\"))",
                Eval(
                    session,
                    "(setq att (entnext (cdr (assoc -2 (tblsearch \"BLOCK\" \"B22A\"))))) "
                        + "(setq r2 (entmod (subst '(1 . \"NEW\") (assoc 1 (entget att)) (entget att)))) "
                        + "(list (not (null r2)) (assoc 1 (entget att)))"
                )
            );
        }

        [Fact]
        public void Row23_EntmodLtypeDashes_GrowsShrinksAndClearsDashes()
        {
            CadCommandSession session = Session(Blank());
            Value(
                session,
                "(entmake '((0 . \"LTYPE\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbLinetypeTableRecord\") "
                    + "(2 . \"LT23\") (70 . 0) (3 . \"d\") (72 . 65) (73 . 0) (40 . 0.0)))"
            );

            // Grow from 0 dashes to 2 dashes.
            Assert.Equal(
                "((49 . 0.5) (49 . -0.25))",
                Eval(
                    session,
                    "(setq lt (tblobjname \"LTYPE\" \"LT23\")) "
                        + "(setq d (entget lt)) "
                        + "(setq d (subst '(73 . 2) (assoc 73 d) d)) "
                        + "(setq d (subst '(40 . 0.75) (assoc 40 d) d)) "
                        + "(entmod (append d '((49 . 0.5) (74 . 0) (49 . -0.25) (74 . 0)))) "
                        + "(vl-remove-if-not '(lambda (x) (= (car x) 49)) (entget lt))"
                )
            );

            // Shrink from 2 dashes to 1 dash.
            Assert.Equal(
                "((49 . 0.5))",
                Eval(
                    session,
                    "(setq d2 (vl-remove-if '(lambda (x) (member (car x) '(49 74))) (entget lt))) "
                        + "(setq d2 (subst '(73 . 1) (assoc 73 d2) d2)) "
                        + "(setq d2 (subst '(40 . 0.5) (assoc 40 d2) d2)) "
                        + "(entmod (append d2 '((49 . 0.5) (74 . 0)))) "
                        + "(vl-remove-if-not '(lambda (x) (= (car x) 49)) (entget lt))"
                )
            );

            // Shrink to 0 dashes.
            Assert.Equal(
                "nil",
                Eval(
                    session,
                    "(setq d3 (vl-remove-if '(lambda (x) (member (car x) '(49 74))) (entget lt))) "
                        + "(setq d3 (subst '(73 . 0) (assoc 73 d3) d3)) "
                        + "(setq d3 (subst '(40 . 0.0) (assoc 40 d3) d3)) "
                        + "(entmod d3) "
                        + "(vl-remove-if-not '(lambda (x) (= (car x) 49)) (entget lt))"
                )
            );
        }

        [Fact]
        public void Row23_EntmodHatch_MatchesAutoCad2021ForAppendedAndPartialBodyGroups()
        {
            CadCommandSession session = Session(
                CadDocument.From(
                    TestDrawings.Drawing(
                        null,
                        null,
                        "0\nHATCH\n5\n3A\n100\nAcDbEntity\n8\n0\n100\nAcDbHatch\n10\n0\n20\n0\n30\n0\n210\n0\n220\n0\n230\n1\n"
                            + "2\nANSI31\n70\n0\n71\n0\n91\n1\n92\n1\n93\n1\n72\n2\n10\n5\n20\n5\n40\n3\n50\n270\n51\n450\n73\n1\n97\n0\n"
                            + "75\n1\n76\n1\n52\n0\n41\n1\n77\n0\n78\n1\n53\n45\n43\n0\n44\n0\n45\n-1.4142135623730951\n"
                            + "46\n1.4142135623730951\n79\n0\n98\n0\n"
                    ),
                    "hatch-r3.dxf"
                )
            );
            Value(session, "(setq h (entlast))");

            // AutoCAD 2021 (probe-r2b.utf8.txt [H1-append53], [H1-append40], [H1-partial-dup53], [H1-partial-one53]):
            // appending 53 or 40 to a full HATCH list succeeds and leaves the old body value;
            // a partial list with one or two 53 groups returns nil and leaves the HATCH unchanged.
            Assert.Equal(
                "(T ((78 . 1) (53 . 0.785398)))",
                Eval(
                    session,
                    "(setq r (entmod (append (entget h) '((53 . 1.0))))) "
                        + "(list (not (null r)) (vl-remove-if-not '(lambda (x) (member (car x) '(78 53))) (entget h)))"
                )
            );
            Assert.Equal(
                "(T ((93 . 1) (40 . 3.0)))",
                Eval(
                    session,
                    "(setq r (entmod (append (entget h) '((40 . 9.0))))) "
                        + "(list (not (null r)) (vl-remove-if-not '(lambda (x) (member (car x) '(93 40))) (entget h)))"
                )
            );
            Assert.Equal(
                "(nil ((78 . 1) (53 . 0.785398)))",
                Eval(
                    session,
                    "(setq r (entmod (list (cons -1 h) '(53 . 0.5) '(53 . 1.0)))) "
                        + "(list (not (null r)) (vl-remove-if-not '(lambda (x) (member (car x) '(78 53))) (entget h)))"
                )
            );
            Assert.Equal(
                "(nil ((78 . 1) (53 . 0.785398)))",
                Eval(
                    session,
                    "(setq r (entmod (list (cons -1 h) '(53 . 1.0)))) "
                        + "(list (not (null r)) (vl-remove-if-not '(lambda (x) (member (car x) '(78 53))) (entget h)))"
                )
            );

            // AutoCAD 2021 (probe-r3.utf8.txt [H-append-8], [H-subst-53]):
            // appending a header group (layer 8) takes the appended value, and substituting 53 in place updates it.
            Assert.Equal(
                "(T (8 . \"L23\"))",
                Eval(
                    session,
                    "(setq r (entmod (append (entget h) '((8 . \"L23\"))))) "
                        + "(list (not (null r)) (assoc 8 (entget h)))"
                )
            );
            Assert.Equal(
                "(T ((78 . 1) (53 . 1.0)))",
                Eval(
                    session,
                    "(setq r (entmod (subst '(53 . 1.0) (assoc 53 (entget h)) (entget h)))) "
                        + "(list (not (null r)) (vl-remove-if-not '(lambda (x) (member (car x) '(78 53))) (entget h)))"
                )
            );
        }

        [Fact]
        public void Row24_EntmakeComplexAndBlockWithInvalidNegativeGroup_ThrowsBadDxfGroup()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"B24Base\") (70 . 0) (10 0 0 0)))");
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0)))");
            Value(session, "(entmake '((0 . \"ENDBLK\")))");

            Assert.Equal("error: bad DXF group: (-2 . T)", Eval(session, "(entmake '((0 . \"POLYLINE\") (-2 . T)))"));
            Assert.Equal(
                "error: bad DXF group: (-2 . T)",
                Eval(session, "(entmake '((0 . \"BLOCK\") (2 . \"B24\") (70 . 0) (10 0 0 0) (-2 . T)))")
            );

            Value(session, "(entmake '((0 . \"POLYLINE\")))");
            Assert.Equal(
                "error: bad DXF group: (-2 . T)",
                Eval(session, "(entmake '((0 . \"VERTEX\") (10 0 0 0) (-2 . T)))")
            );
            Value(session, "(entmake '((0 . \"VERTEX\") (10 0 0 0)))");
            Assert.Equal("error: bad DXF group: (-2 . T)", Eval(session, "(entmake '((0 . \"SEQEND\") (-2 . T)))"));
            Value(session, "(entmake '((0 . \"SEQEND\")))");

            Value(session, "(entmake '((0 . \"INSERT\") (2 . \"B24Base\") (66 . 1) (10 0 0 0)))");
            Assert.Equal(
                "error: bad DXF group: (-2 . T)",
                Eval(
                    session,
                    "(entmake '((0 . \"ATTRIB\") (10 0 0 0) (40 . 2.5) (1 . \"V\") (2 . \"T\") (70 . 0) (-2 . T)))"
                )
            );
        }

        [Fact]
        public void Row25_EntmakeVertexAndAttribWithOversizedXdata_ReturnsNilAndAbortsComplex()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(regapp \"APP25\")");
            DefineBigXdataHelper(session);
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"B25\") (70 . 0) (10 0 0 0)))");
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0)))");
            Value(session, "(entmake '((0 . \"ENDBLK\")))");

            Assert.Equal(
                "(nil nil)",
                Eval(
                    session,
                    "(entmake '((0 . \"POLYLINE\"))) "
                        + "(setq r1 (entmake (list '(0 . \"VERTEX\") '(10 0 0 0) "
                        + BigXdataForm("APP25")
                        + "))) "
                        + "(setq r2 (entmake '((0 . \"SEQEND\")))) "
                        + "(list r1 r2)"
                )
            );
            Assert.Equal(
                "(nil nil)",
                Eval(
                    session,
                    "(entmake '((0 . \"INSERT\") (2 . \"B25\") (66 . 1) (10 0 0 0))) "
                        + "(setq r3 (entmake (list '(0 . \"ATTRIB\") '(10 0 0 0) '(40 . 2.5) '(1 . \"V\") '(2 . \"T\") '(70 . 0) "
                        + BigXdataForm("APP25")
                        + "))) "
                        + "(setq r4 (entmake '((0 . \"SEQEND\")))) "
                        + "(list r3 r4)"
                )
            );
        }

        [Fact]
        public void Row27_EntmakeAttribWithUnknownLinetype_ReturnsNilAndAbortsInsert()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"B27\") (70 . 0) (10 0 0 0)))");
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0)))");
            Value(session, "(entmake '((0 . \"ENDBLK\")))");

            Assert.Equal(
                "(nil nil)",
                Eval(
                    session,
                    "(entmake '((0 . \"INSERT\") (2 . \"B27\") (66 . 1) (10 0 0 0))) "
                        + "(setq r1 (entmake '((0 . \"ATTRIB\") (10 0 0 0) (40 . 2.5) (1 . \"V\") (2 . \"T\") (70 . 0) (6 . \"NOSUCH27\")))) "
                        + "(setq r2 (entmake '((0 . \"SEQEND\")))) "
                        + "(list r1 r2)"
                )
            );
        }

        [Fact]
        public void Row28_LtypeAndStyle_RejectControlCharsInGroup3AndInfiniteDashLength()
        {
            CadCommandSession session = Session(Blank());

            Assert.Equal(
                "nil",
                Eval(
                    session,
                    "(entmake '((0 . \"LTYPE\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbLinetypeTableRecord\") "
                        + "(2 . \"LT28A\") (70 . 0) (3 . \"bad\\ndesc\") (72 . 65) (73 . 0) (40 . 0.0)))"
                )
            );
            Assert.Equal(
                "nil",
                Eval(
                    session,
                    "(entmake '((0 . \"STYLE\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbTextStyleTableRecord\") "
                        + "(2 . \"ST28A\") (70 . 0) (3 . \"bad\\nfont\")))"
                )
            );

            Value(
                session,
                "(entmake '((0 . \"STYLE\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbTextStyleTableRecord\") "
                    + "(2 . \"ST28B\") (70 . 0) (3 . \"txt\")))"
            );
            Assert.Equal(
                "nil",
                Eval(
                    session,
                    "(setq st (tblobjname \"STYLE\" \"ST28B\")) "
                        + "(entmod (subst '(3 . \"bad\\nfont\") (assoc 3 (entget st)) (entget st)))"
                )
            );

            Assert.Equal(
                "nil",
                Eval(
                    session,
                    "(entmake '((0 . \"LTYPE\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbLinetypeTableRecord\") "
                        + "(2 . \"LT28B\") (70 . 0) (3 . \"big\") (72 . 65) (73 . 2) (49 . 1e308) (74 . 0) (49 . 1e308) (74 . 0)))"
                )
            );
        }

        [Fact]
        public void Row30_DuplicateDxfGroupsInEntmake_LastGroupWins()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"B30\") (70 . 0) (10 0 0 0)))");
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0)))");
            Value(session, "(entmake '((0 . \"ENDBLK\")))");

            // Duplicate layer 8: last wins.
            Assert.Equal(
                "\"L30B\"",
                Eval(
                    session,
                    "(entmake '((0 . \"LINE\") (8 . \"L30A\") (10 0 0 0) (11 1 0 0))) "
                        + "(entmake (append (entget (entlast)) '((8 . \"L30B\")))) "
                        + "(cdr (assoc 8 (entget (entlast))))"
                )
            );

            // Duplicate colour 62 ending with 256 (ByLayer): ByLayer wins.
            Assert.Equal(
                "nil",
                Eval(
                    session,
                    "(entmake '((0 . \"LINE\") (62 . 1) (10 0 0 0) (11 1 0 0))) "
                        + "(entmake (append (entget (entlast)) '((62 . 256)))) "
                        + "(assoc 62 (entget (entlast)))"
                )
            );

            // Duplicate group 66 on INSERT ending with 0: plain INSERT, not complex.
            Assert.Equal(
                "(T T \"LINE\")",
                Eval(
                    session,
                    "(entmake '((0 . \"INSERT\") (2 . \"B30\") (66 . 1) (10 0 0 0))) "
                        + "(entmake '((0 . \"ATTRIB\") (10 0 0 0) (40 . 2.5) (1 . \"V\") (2 . \"T\") (70 . 0))) "
                        + "(entmake '((0 . \"SEQEND\"))) "
                        + "(setq ins (entlast)) "
                        + "(setq r1 (entmake (append (entget ins) '((66 . 0))))) "
                        + "(setq r2 (entmake '((0 . \"LINE\") (10 0 0 0) (11 2 0 0)))) "
                        + "(list (not (null r1)) (not (null r2)) (cdr (assoc 0 (entget (entlast)))))"
                )
            );

            // Duplicate group 72 on TEXT ending with 0: alignment point 11 is cleared to (0 0 0).
            Assert.Equal(
                "(11 0.0 0.0 0.0)",
                Eval(
                    session,
                    "(entmake '((0 . \"TEXT\") (10 0 0 0) (40 . 2.5) (1 . \"hi\") (11 5 5 0) (72 . 1) (72 . 0))) "
                        + "(assoc 11 (entget (entlast)))"
                )
            );

            // Duplicate groups on LAYER record: last name and colour win.
            Assert.Equal(
                "(T nil T 2)",
                Eval(
                    session,
                    "(setq r (entmake '((0 . \"LAYER\") (100 . \"AcDbSymbolTableRecord\") "
                        + "(100 . \"AcDbLayerTableRecord\") (2 . \"LA30\") (2 . \"LB30\") (70 . 0) (62 . 1) (62 . 2)))) "
                        + "(list (not (null r)) (not (null (tblsearch \"LAYER\" \"LA30\"))) "
                        + "(not (null (tblsearch \"LAYER\" \"LB30\"))) (cdr (assoc 62 (tblsearch \"LAYER\" \"LB30\"))))"
                )
            );

            // Duplicate groups on INSERT: last scale, colour and layer win.
            Assert.Equal(
                "((41 . 3.0) (62 . 3) (8 . \"LB30I\"))",
                Eval(
                    session,
                    "(entmake '((0 . \"INSERT\") (2 . \"B30\") (10 0 0 0) (41 . 2.0) (41 . 3.0) (62 . 1) (62 . 3) (8 . \"LA30I\") (8 . \"LB30I\"))) "
                        + "(setq d (entget (entlast))) "
                        + "(list (assoc 41 d) (assoc 62 d) (assoc 8 d))"
                )
            );

            // Duplicate origin 10 on BLOCK: last origin wins.
            Assert.Equal(
                "(\"B30D\" (10 3.0 4.0 0.0))",
                Eval(
                    session,
                    "(entmake '((0 . \"BLOCK\") (2 . \"B30D\") (70 . 0) (10 1 2 0) (10 3 4 0))) "
                        + "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))) "
                        + "(setq bn (entmake '((0 . \"ENDBLK\")))) "
                        + "(list bn (assoc 10 (tblsearch \"BLOCK\" \"B30D\")))"
                )
            );
        }

        [Fact]
        public void Row30_EntmakexTextAppendJustification72And73_UsesLastJustificationAtOldInsertionPoint()
        {
            CadCommandSession session = Session(Blank());

            // AutoCAD 2021 (probe-r2 [T-append72]): centred text t1 -> (entmakex (append (entget t1) '((72 . 0))))
            // produces left-aligned text at t1's group 10 with a single (72 . 0) and (11 0.0 0.0 0.0).
            Assert.Equal(
                "(T ((72 . 0)) (11 0.0 0.0 0.0))",
                Eval(
                    session,
                    "(setq t1 (entmakex '((0 . \"TEXT\") (10 0.0 0.0 0.0) (40 . 2.5) (1 . \"hi\") (72 . 1) (11 5.0 0.0 0.0)))) "
                        + "(setq p10 (assoc 10 (entget t1))) "
                        + "(setq t2 (entmakex (append (entget t1) '((72 . 0))))) "
                        + "(setq d2 (entget t2)) "
                        + "(list (equal p10 (assoc 10 d2)) (vl-remove-if-not '(lambda (x) (= (car x) 72)) d2) (assoc 11 d2))"
                )
            );
            DxfDBText madeLeft = session.Document.ModelSpace.Block.OfType<DxfDBText>().Last();
            Assert.Equal(DxfTextHorizontalMode.TextLeft, madeLeft.HorizontalMode);

            // AutoCAD 2021 (probe-r2 [T-append73]): middle-aligned text t3 -> (entmakex (append (entget t3) '((73 . 0))))
            // produces baseline-aligned text at t3's group 10 with a single (73 . 0) and (11 0.0 0.0 0.0).
            Assert.Equal(
                "(T ((73 . 0)) (11 0.0 0.0 0.0))",
                Eval(
                    session,
                    "(setq t3 (entmakex '((0 . \"TEXT\") (10 0.0 0.0 0.0) (40 . 2.5) (1 . \"hi\") (72 . 0) (73 . 2) (11 5.0 5.0 0.0)))) "
                        + "(setq q10 (assoc 10 (entget t3))) "
                        + "(setq t4 (entmakex (append (entget t3) '((73 . 0))))) "
                        + "(setq d4 (entget t4)) "
                        + "(list (equal q10 (assoc 10 d4)) (vl-remove-if-not '(lambda (x) (= (car x) 73)) d4) (assoc 11 d4))"
                )
            );
            DxfDBText madeBase = session.Document.ModelSpace.Block.OfType<DxfDBText>().Last();
            Assert.Equal(DxfTextVerticalMode.TextBase, madeBase.VerticalMode);

            // AutoCAD 2021 (probe-r2 [T-dup72-direct]): direct list with (72 . 1) then (72 . 0) keeps single (72 . 0).
            Assert.Equal(
                "((10 2.0 3.0 0.0) ((72 . 0)) (11 0.0 0.0 0.0))",
                Eval(
                    session,
                    "(setq t5 (entmakex '((0 . \"TEXT\") (10 2.0 3.0 0.0) (40 . 2.5) (1 . \"hi\") (72 . 1) (11 5.0 0.0 0.0) (72 . 0)))) "
                        + "(setq d5 (entget t5)) "
                        + "(list (assoc 10 d5) (vl-remove-if-not '(lambda (x) (= (car x) 72)) d5) (assoc 11 d5))"
                )
            );
        }

        [Fact]
        public void Row35_EntmakexDictionary_RejectsControlCharsInEntryName()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(setq xr (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"hi\"))))");

            Assert.Equal(
                "nil",
                Eval(
                    session,
                    "(entmakex (list '(0 . \"DICTIONARY\") '(100 . \"AcDbDictionary\") '(3 . \"a\\nb\") (cons 350 xr)))"
                )
            );
        }

        [Fact]
        public void Row58_RejectInvalidNegativeGroupWithPointValue_PrintsAsListNotClrTypeName()
        {
            CadCommandSession session = Session(Blank());
            string error = Eval(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0) (-2 1 2)))");

            Assert.Contains("(-2 1.0 2.0)", error);
            Assert.DoesNotContain("System.Double[]", error);
        }

        [Fact]
        public void Row59_MinimalLwpolylineWithoutMarkerOrCount_InsertsGroup90BeforeFirstVertex()
        {
            var record = new List<KeyValuePair<int, object>>
            {
                LispEntityData.Pair(5, "100"),
                LispEntityData.Pair(8, "0"),
                LispEntityData.Pair(10, new[] { 0.0, 0.0 }),
                LispEntityData.Pair(10, new[] { 10.0, 0.0 }),
            };
            var changes = new List<KeyValuePair<int, object>>
            {
                LispEntityData.Pair(10, new[] { 1.0, 2.0 }),
                LispEntityData.Pair(10, new[] { 3.0, 4.0 }),
            };

            LispEntityData.Apply("LWPOLYLINE", record, changes);

            int countAt = record.FindIndex(p => p.Key == 90);
            int firstVertexAt = record.FindIndex(p => p.Key == 10);

            Assert.True(countAt >= 0 && firstVertexAt >= 0);
            Assert.True(countAt < firstVertexAt, "Expected group 90 before first vertex 10.");
            Assert.Equal(2, (int)record[countAt].Value);
        }

        [Fact]
        public void Row61_EntmakeAttrib_PreservesNormal210AndFieldLength73()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"B61\") (70 . 0) (10 0 0 0)))");
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0)))");
            Value(session, "(entmake '((0 . \"ENDBLK\")))");

            Assert.Equal(
                "((210 0.0 0.0 -1.0) (73 . 12))",
                Eval(
                    session,
                    "(entmake '((0 . \"INSERT\") (2 . \"B61\") (66 . 1) (10 0 0 0))) "
                        + "(entmake '((0 . \"ATTRIB\") (10 0 0 0) (40 . 2.5) (1 . \"V\") (2 . \"T\") (70 . 0) (210 0.0 0.0 -1.0) (73 . 12))) "
                        + "(entmake '((0 . \"SEQEND\"))) "
                        + "(setq a (entnext (entlast))) "
                        + "(list (assoc 210 (entget a)) (assoc 73 (entget a)))"
                )
            );
        }
    }
}
