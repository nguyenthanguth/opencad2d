using System;
using System.IO;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A multiline ATTRIB and ATTDEF through <c>entmake</c>, <c>entget</c> and <c>entmod</c>: after the lock of the position come
    /// the 71, 72 and alignment point of the lines, then <c>(101 . "Embedded Object")</c> and the MTEXT's own groups, as
    /// AutoCAD 2021's console lists and takes them (2026-12-24).
    /// </summary>
    public sealed class LispEntmakeMultilineAttributeTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private const string Head =
            "(100 . \"AcDbEntity\") (100 . \"AcDbText\") (10 10.0 7.5 0.0) (40 . 2.5) (1 . \"\") ";

        private const string Definition =
            "(0 . \"ATTDEF\") "
            + Head
            + "(100 . \"AcDbAttributeDefinition\") (3 . \"P\") (2 . \"TAG1\") (70 . 0) (74 . 3) (280 . 1) "
            + "(71 . 4) (72 . 0) (11 10.0 10.0 0.0) ";

        private const string Attribute =
            "(0 . \"ATTRIB\") "
            + Head
            + "(100 . \"AcDbAttribute\") (2 . \"TAG1\") (70 . 0) (74 . 3) (280 . 1) (71 . 2) (72 . 0) (11 10.0 10.0 0.0) ";

        private const string Lines =
            "(101 . \"Embedded Object\") (10 10.0 10.0 0.0) (40 . 2.5) (41 . 20.0) (71 . 1) (72 . 5) "
            + "(1 . \"first\\\\Psecond\")";

        // The groups of the lines as entget lists them, without the measured 42 and 43.
        private const string Listed =
            "((101 . \"Embedded Object\") (10 10.0 10.0 0.0) (40 . 2.5) (41 . 20.0) (46 . 0.0) (71 . 1) (72 . 5) "
            + "(1 . \"first\\\\Psecond\") (7 . \"Standard\") (210 0.0 0.0 1.0) (11 1.0 0.0 0.0) (50 . 0.0) (73 . 1) "
            + "(44 . 1.0))";

        private static CadCommandSession NewSession()
        {
            var session = new CadCommandSession(CadDocument.From(CadTemplate.CreateMetric(), "em2c.dxf"));
            session.Feed(
                "(defun tail (e) (vl-remove-if '(lambda (g) (member (car g) '(42 43))) "
                    + "(member (assoc 101 (entget e)) (entget e))))"
            );
            session.Feed("(defun head (l) (if (and l (/= (car (car l)) 101)) (cons (car l) (head (cdr l)))))");
            session.Feed("(defun val (e c) (cdr (assoc c (entget e))))");
            session.Feed("(defun lin (e c) (cdr (assoc c (member (assoc 101 (entget e)) (entget e)))))");
            session.Feed(
                "(defun setin (l c v / r d) (foreach g l (if (and (not d) (= (car g) c)) (setq r (cons (cons c v) r) d T) "
                    + "(setq r (cons g r)))) (reverse r))"
            );
            session.Feed(
                "(defun chg (e c v / l) (setq l (entget e)) (entmod (append (head l) "
                    + "(setin (member (assoc 101 l) l) c v))))"
            );
            session.Feed(
                "(defun both (e c v / l) (setq l (entget e)) (entmod (append (setin (head l) c v) "
                    + "(member (assoc 101 l) l))))"
            );
            session.Feed("(entmake '((0 . \"BLOCK\") (2 . \"MB\") (10 0.0 0.0 0.0) (70 . 2)))");
            session.Feed("(entmake '(" + Definition + Lines + "))");
            session.Feed("(entmake '((0 . \"ENDBLK\")))");
            return session;
        }

        private static string Ask(CadCommandSession session, string form)
        {
            session.Feed(form);
            return session.History[session.History.Count - 1];
        }

        // Puts a reference to the block with one multiline attribute in model space, named a.
        private static CadCommandSession WithAttribute(string attribute = Attribute + Lines)
        {
            CadCommandSession session = NewSession();
            session.Feed("(entmake '((0 . \"INSERT\") (66 . 1) (2 . \"MB\") (10 0.0 0.0 0.0)))");
            session.Feed("(entmake '(" + attribute + "))");
            session.Feed("(entmake '((0 . \"SEQEND\")))");
            session.Feed("(setq a (entnext (entlast)))");
            return session;
        }

        [Fact]
        public void AnAttributeMadeWithItsLines_ListsThemAfterTheLock()
        {
            CadCommandSession session = WithAttribute();

            Assert.Equal(Listed, Ask(session, "(tail a)"));
            Assert.Equal(
                "((280 . 1) (71 . 2) (72 . 0) (11 10.0 10.0 0.0))",
                Ask(
                    session,
                    "(progn (setq l (cdr (member (assoc 74 (entget a)) (entget a)))) "
                        + "(list (car l) (cadr l) (caddr l) (cadddr l)))"
                )
            );
        }

        [Fact]
        public void AMultilineAttributeOfTheCommands_ListsItsLinesAfterTheLockToo()
        {
            CadCommandSession session = NewSession();
            session.Feed(
                "(progn (command \"_.-ATTDEF\" \"_M\" \"\" \"T2\" \"P\" \"one\" \"two\" \"\" \"10,10\" \"30,0\") (command))"
            );

            Assert.Equal(
                "(280 71 72 11 101)",
                Ask(
                    session,
                    "(progn (setq l (entget (entlast)) l (member (assoc 74 l) l)) "
                        + "(mapcar 'car (list (cadr l) (caddr l) (cadddr l) (nth 4 l) (nth 5 l))))"
                )
            );
        }

        [Fact]
        public void AnAttributeDefinitionMadeWithItsLines_ListsThem()
        {
            CadCommandSession session = NewSession();
            session.Feed("(setq d (entnext (tblobjname \"BLOCK\" \"MB\")))");

            Assert.Equal(Listed, Ask(session, "(tail d)"));
            Assert.Equal("4", Ask(session, "(cdr (assoc 71 (member (assoc 74 (entget d)) (entget d))))"));
        }

        [Fact]
        public void LinesOfA101Alone_StandAtTheAlignmentPointWithTheAttributesHeight()
        {
            // The 10 and 40 the list gives its lines are not taken.
            CadCommandSession session = WithAttribute(
                Attribute + "(101 . \"Embedded Object\") (10 70.0 70.0 0.0) (40 . 9.0) (1 . \"x\")"
            );

            Assert.Equal(
                "((10.0 10.0 0.0) 2.5 0.0 \"x\")",
                Ask(session, "(mapcar '(lambda (c) (lin a c)) '(10 40 41 1))")
            );
        }

        [Fact]
        public void TheListOfAnAttribute_MakesTheSameAttributeAgain()
        {
            CadCommandSession session = WithAttribute();
            session.Feed("(setq il (entget (ssname (ssget \"_X\" '((0 . \"INSERT\"))) 0)) al (entget a) t1 (tail a))");
            session.Feed("(progn (entmake il) (entmake al) (entmake '((0 . \"SEQEND\"))) nil)");
            session.Feed("(setq b (entnext (entlast)))");

            Assert.Equal("T", Ask(session, "(and (not (equal a b)) (equal t1 (tail b)))"));
        }

        [Theory]
        // A group of the lines given otherwise than listed is changed; their point and height are not.
        [InlineData("(chg a 1 \"new\")", "(list (lin a 1) (val a 1))", "(\"new\" \"\")")]
        [InlineData("(chg a 41 5.0)", "(lin a 41)", "5.0")]
        [InlineData("(chg a 10 (list 70.0 70.0 0.0))", "(lin a 10)", "(10.0 10.0 0.0)")]
        [InlineData("(chg a 40 9.0)", "(lin a 40)", "2.5")]
        // The attribute's own text does not go into lines the list gives, its height does.
        [InlineData("(both a 1 \"MAIN\")", "(list (lin a 1) (val a 1))", "(\"first\\\\Psecond\" \"MAIN\")")]
        [InlineData("(both a 40 4.0)", "(list (lin a 40) (val a 40))", "(4.0 4.0)")]
        // A list with no lines changes them with the text it gives, and else leaves them.
        [InlineData("(entmod (list (cons -1 a) '(1 . \"PART\")))", "(list (lin a 1) (val a 1))", "(\"PART\" \"PART\")")]
        [InlineData("(entmod (head (entget a)))", "(lin a 1)", "\"first\\\\Psecond\"")]
        public void EntmodOfAMultilineAttribute_ChangesItsLinesAsAutoCadDoes(string change, string ask, string expected)
        {
            CadCommandSession session = WithAttribute();
            session.Feed(change);

            Assert.Equal(expected, Ask(session, ask));
        }

        [Fact]
        public void APointGivenToAMultilineAttribute_StaysWhereItIsPut()
        {
            CadCommandSession session = WithAttribute();
            session.Feed("(both a 10 (list 30.0 40.0 0.0))");

            Assert.Equal("(30.0 40.0 0.0)", Ask(session, "(val a 10)"));
        }

        [Fact]
        public void UndoTakesBackAChangeOfTheLines()
        {
            CadCommandSession session = WithAttribute();

            // A command between: the expressions before it are a step of their own.
            foreach (string line in new[] { "LINE", "0,0", "1,1", "" })
            {
                session.Feed(line);
            }

            session.Feed("(chg a 1 \"new\")");
            session.Feed("U");

            Assert.Equal("\"first\\\\Psecond\"", Ask(session, "(lin a 1)"));
        }

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void TheLines_AreThereAgainInASavedDrawing(string extension)
        {
            CadCommandSession session = WithAttribute();
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + extension);

            try
            {
                if (extension == ".dwg")
                {
                    GeometryHelper.Dwg.DwgWriter.Write(session.Document.Database, path);
                }
                else
                {
                    session.Document.Database.Save(path);
                }

                var again = new CadCommandSession(CadDocument.From(CadDrawingFile.Open(path), path));
                again.Feed("(setq a (entnext (ssname (ssget \"_X\" '((0 . \"INSERT\"))) 0)))");

                Assert.Equal(
                    "\"first\\\\Psecond\"",
                    Ask(again, "(cdr (assoc 1 (member (assoc 101 (entget a)) (entget a))))")
                );
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
