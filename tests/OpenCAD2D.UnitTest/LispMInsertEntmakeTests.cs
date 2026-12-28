using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>entmake</c>, <c>entmakex</c> and <c>entmod</c> of an INSERT with the columns (70), rows (71) and spacings (44, 45)
    /// of a MINSERT, as AutoCAD 2021 takes them in accoreconsole, but that a count of 0, which AutoCAD keeps and its AUDIT
    /// then reports, is 1 here.
    /// </summary>
    public class LispMInsertEntmakeTests
    {
        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed("(progn (princ \"\\n#V \") (prin1 " + form + ") (princ))");
            return session.History.Skip(before).Last(l => l.StartsWith("#V ", StringComparison.Ordinal)).Substring(3);
        }

        private static CadCommandSession Drawn()
        {
            CadCommandSession session = Session(CadDocument.From(new DxfDatabase("AC1032"), "minsert.dxf"));
            session.Feed(
                "(progn (entmake '((0 . \"BLOCK\") (2 . \"B\") (70 . 0) (10 0.0 0.0 0.0))) (entmake '((0 . \"CIRCLE\") (10 0.0 0.0 0.0) (40 . 1.0))) (entmake '((0 . \"ENDBLK\"))) (princ))"
            );
            session.Feed(
                "(defun kind (e) (list (cdr (assoc 100 (reverse (entget e)))) (cdr (assoc 70 (entget e))) (cdr (assoc 71 (entget e))) (cdr (assoc 44 (entget e))) (cdr (assoc 45 (entget e)))))"
            );
            session.Feed(
                "(defun mk (codes) (entmake (append (list '(0 . \"INSERT\") '(2 . \"B\") '(10 0.0 0.0 0.0)) codes)) (kind (entlast)))"
            );
            return session;
        }

        private const string Full = "'((70 . 3) (71 . 2) (44 . 10.0) (45 . 20.0))";

        [Theory]
        [InlineData(Full, "(\"AcDbMInsertBlock\" 3 2 10.0 20.0)")]
        [InlineData("'((70 . 3))", "(\"AcDbMInsertBlock\" 3 1 0.0 0.0)")]
        [InlineData("'((71 . 2))", "(\"AcDbMInsertBlock\" 1 2 0.0 0.0)")]
        [InlineData("'((70 . 1) (71 . 1))", "(\"AcDbMInsertBlock\" 1 1 0.0 0.0)")]
        [InlineData("'((70 . -2) (71 . 2) (44 . 10.0))", "(\"AcDbMInsertBlock\" -2 2 10.0 0.0)")]
        [InlineData("'((70 . 2) (71 . 2) (44 . -10.0) (45 . -5.0))", "(\"AcDbMInsertBlock\" 2 2 -10.0 -5.0)")]
        [InlineData("'((70 . 3) (70 . 4))", "(\"AcDbMInsertBlock\" 4 1 0.0 0.0)")]
        [InlineData("'((44 . 10.0) (45 . 20.0))", "(\"AcDbBlockReference\" 0 0 0.0 0.0)")]
        [InlineData("'((70 . 0) (71 . 0) (44 . 10.0))", "(\"AcDbBlockReference\" 0 0 0.0 0.0)")]
        public void Entmake_OfAnInsertWithColumnsOrRows_MakesAMInsert(string codes, string expected)
        {
            Assert.Equal(expected, Value(Drawn(), "(mk " + codes + ")"));
        }

        [Fact]
        public void Entmakex_AndAnInsertWithAttributes_MakeAMInsertToo()
        {
            CadCommandSession session = Drawn();

            Assert.Equal(
                "(\"AcDbMInsertBlock\" 3 2 10.0 20.0)",
                Value(
                    session,
                    "(kind (entmakex (list '(0 . \"INSERT\") '(2 . \"B\") '(10 0.0 50.0 0.0) '(70 . 3) '(71 . 2) '(44 . 10.0) '(45 . 20.0))))"
                )
            );
            session.Feed(
                "(progn (entmake '((0 . \"INSERT\") (2 . \"B\") (10 0.0 80.0 0.0) (66 . 1) (70 . 3) (44 . 10.0))) (entmake '((0 . \"ATTRIB\") (10 0.0 80.0 0.0) (40 . 1.0) (1 . \"v\") (2 . \"T\") (70 . 0))) (entmake '((0 . \"SEQEND\"))) (princ))"
            );
            Assert.Equal(
                "(\"AcDbMInsertBlock\" 3 1 10.0 0.0)",
                Value(session, "(kind (ssname (ssget \"_X\" '((66 . 1))) 0))")
            );
        }

        [Fact]
        public void Entmake_OfAMInsert_DrawsEveryCell_AndUndoAndRedoTakeItBack()
        {
            CadCommandSession session = Drawn();
            session.Feed("(command \"_.UNDO\" \"_M\")");
            session.Feed("(progn (mk " + Full + ") (princ))");
            session.Feed("(command \"_.ZOOM\" \"_E\")");

            // Three columns 10 apart and two rows 20 apart of a circle of radius 1.
            Assert.Equal(
                "(22.0 22.0)",
                Value(
                    session,
                    "(list (- (car (getvar \"EXTMAX\")) (car (getvar \"EXTMIN\"))) (- (cadr (getvar \"EXTMAX\")) (cadr (getvar \"EXTMIN\"))))"
                )
            );
            session.Feed("(command \"_.UNDO\" \"_B\")");
            Assert.Equal("nil", Value(session, "(ssget \"_X\" '((0 . \"INSERT\")))"));
            session.Feed("REDO");
            Assert.Equal("(\"AcDbMInsertBlock\" 3 2 10.0 20.0)", Value(session, "(kind (entlast))"));
        }

        [Fact]
        public void Entmod_OfAMInsert_ChangesItsCounts_AndKeepsWhatIsLeftOut()
        {
            CadCommandSession session = Drawn();
            session.Feed("(progn (mk " + Full + ") (setq e (entlast)) (princ))");
            session.Feed(
                "(defun md (pairs / d) (setq d (entget e)) (foreach pr pairs (setq d (subst pr (assoc (car pr) d) d))) (entmod d) (kind e))"
            );

            Assert.Equal("(\"AcDbMInsertBlock\" 5 2 7.0 20.0)", Value(session, "(md '((70 . 5) (44 . 7.0)))"));
            Assert.Equal("(\"AcDbMInsertBlock\" 1 1 7.0 20.0)", Value(session, "(md '((70 . 0) (71 . 0)))"));
            Assert.Equal("(\"AcDbMInsertBlock\" -4 1 -3.0 20.0)", Value(session, "(md '((70 . -4) (44 . -3.0)))"));
            session.Feed(
                "(progn (entmod (vl-remove-if '(lambda (g) (member (car g) '(70 71 44 45))) (entget e))) (princ))"
            );
            Assert.Equal("(\"AcDbMInsertBlock\" -4 1 -3.0 20.0)", Value(session, "(kind e)"));
        }

        // AutoCAD 2021 stops on this entmod; a plain INSERT stays one here.
        [Fact]
        public void Entmod_GivingAPlainInsertColumns_LeavesItAPlainInsert()
        {
            CadCommandSession session = Drawn();
            session.Feed("(progn (mk '()) (setq e (entlast)) (princ))");

            session.Feed("(progn (entmod (append (entget e) '((70 . 3) (71 . 2) (44 . 10.0)))) (princ))");
            Assert.Equal("(\"AcDbBlockReference\" 0 0 0.0 0.0)", Value(session, "(kind e)"));
            session.Feed("(progn (entmod (subst '(70 . 3) (assoc 70 (entget e)) (entget e))) (princ))");
            Assert.Equal("(\"AcDbBlockReference\" 0 0 0.0 0.0)", Value(session, "(kind e)"));
        }

        [Theory]
        [InlineData("m.dxf", "AC1024")]
        [InlineData("m.dxf", "AC1032")]
        [InlineData("m.dwg", "AC1024")]
        [InlineData("m.dwg", "AC1032")]
        public void AMInsertMadeByEntmake_IsSavedAndReadBack(string name, string version)
        {
            CadCommandSession session = Drawn();
            session.Feed("(progn (mk " + Full + ") (mk '((70 . 3))) (mk '((70 . -2) (71 . 2))) (princ))");
            string folder = Path.Combine(Path.GetTempPath(), "c43-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, name);
                session.Document.SaveAs(path, version, null);
                CadCommandSession read = Session(CadDocument.Open(path));
                read.Feed("(progn (setq s (ssget \"_X\" '((0 . \"INSERT\")))) (princ))");

                Assert.Equal("3", Value(read, "(sslength s)"));
                read.Feed(
                    "(defun kind (e) (list (cdr (assoc 100 (reverse (entget e)))) (cdr (assoc 70 (entget e))) (cdr (assoc 71 (entget e))) (cdr (assoc 44 (entget e))) (cdr (assoc 45 (entget e)))))"
                );
                Assert.Equal("(\"AcDbMInsertBlock\" 3 2 10.0 20.0)", Value(read, "(kind (ssname s 2))"));
                Assert.Equal("(\"AcDbMInsertBlock\" 3 1 0.0 0.0)", Value(read, "(kind (ssname s 1))"));
                Assert.Equal("(\"AcDbMInsertBlock\" -2 2 0.0 0.0)", Value(read, "(kind (ssname s 0))"));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
