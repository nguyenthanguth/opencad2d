using System;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>entmod</c> and <c>entmake</c> of what is not quite the list <c>entget</c> gives, as AutoCAD 2021's console takes it
    /// (2026-12-25): a list cut to a property or two, an angle past a turn, the flags of an LWPOLYLINE.
    /// </summary>
    public sealed class LispEntmodShortListTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession NewSession()
        {
            var session = new CadCommandSession(CadDocument.From(new DxfDatabase("AC1032"), "em2d.dxf"));
            session.Feed("(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 1.0 0.0 0.0)))");
            session.Feed("(command \"_.-BLOCK\" \"BB\" \"0,0\" (entlast) \"\")");
            return session;
        }

        private static string Ask(CadCommandSession session, string form)
        {
            session.Feed("!" + form);
            return session.History[session.History.Count - 1];
        }

        private const string Line = "(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 1.0 0.0 0.0)))";

        private const string Polyline =
            "(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 2) (70 . 0) (10 0.0 0.0) (10 1.0 1.0)))";

        private const string Words =
            "(entmake '((0 . \"MTEXT\") (100 . \"AcDbEntity\") (100 . \"AcDbMText\") (10 1.0 1.0 0.0) (40 . 2.5) (1 . \"abc\")))";

        private const string Tolerance =
            "(entmake '((0 . \"TOLERANCE\") (100 . \"AcDbEntity\") (100 . \"AcDbFcf\") (3 . \"Standard\") (10 1.0 1.0 0.0) (1 . \"A\") (11 1.0 0.0 0.0)))";

        [Theory]
        [InlineData(Line, "", "(62 . 2)")]
        [InlineData("(entmake '((0 . \"CIRCLE\") (10 0.0 0.0 0.0) (40 . 1.0)))", "", "(62 . 2)")]
        [InlineData("(command \"_.-INSERT\" \"BB\" \"3,3\" \"1\" \"1\" \"0\")", "", "(62 . 2)")]
        [InlineData(Polyline, "", "nil")]
        [InlineData(Words, "", "nil")]
        [InlineData("(command \"_.XLINE\" \"0,0\" \"1,1\" \"\")", "", "nil")]
        [InlineData("(command \"_.MLEADER\" \"0,0\" \"5,5\" \"abc\" \"\")", "", "nil")]
        [InlineData("(command \"_.-TABLE\" \"3\" \"2\" \"20,20\")", "", "nil")]
        [InlineData(Tolerance, "", "nil")]
        [InlineData(Polyline, "'(100 . \"AcDbEntity\")", "(62 . 2)")]
        [InlineData(Words, "'(100 . \"AcDbEntity\")", "(62 . 2)")]
        public void AColourAlone(string make, string marker, string listed)
        {
            CadCommandSession session = NewSession();
            session.Feed(make);
            session.Feed("(setq e (entlast))");

            // entmod answers with the list whether it changed anything or not.
            Assert.NotEqual("nil", Ask(session, "(entmod (list (cons -1 e) " + marker + " '(62 . 2)))"));
            Assert.Equal(listed, Ask(session, "(assoc 62 (entget e))"));
        }

        [Theory]
        [InlineData("90.0", "2.0354")]
        [InlineData("-1.0", "5.2832")]
        public void ARotationIsListedWithinOneTurn_ButOfAnAttributeDefinitionsWholeList(string given, string listed)
        {
            string[] makes =
            {
                "(list '(0 . \"TEXT\") '(10 1.0 1.0 0.0) '(40 . 2.5) '(1 . \"abc\") (cons 50 a))",
                "(list '(0 . \"INSERT\") '(2 . \"BB\") '(10 3.0 3.0 0.0) (cons 50 a))",
                "(list '(0 . \"ATTDEF\") '(10 1.0 1.0 0.0) '(40 . 2.5) '(1 . \"abc\") '(3 . \"p\") '(2 . \"T\") '(70 . 0) (cons 50 a))",
                "(list '(0 . \"POINT\") '(10 1.0 1.0 0.0) (cons 50 a))",
            };
            CadCommandSession session = NewSession();
            session.Feed("(setq a " + given + ")");

            foreach (string make in makes)
            {
                session.Feed("(entmake " + make + ")");
                Assert.Equal("\"" + listed + "\"", Ask(session, "(rtos (cdr (assoc 50 (entget (entlast)))) 2 4)"));

                session.Feed("(setq l (entget (entlast)))");
                session.Feed("(entmod (subst (cons 50 a) (assoc 50 l) l))");

                // A whole list of an attribute definition keeps the angle given (console, 2026-12-25: 90.0 and -1.0 both).
                Assert.Equal(
                    make.Contains("ATTDEF") ? "(T T)" : "(nil T)",
                    Ask(
                        session,
                        "(list (equal (cdr (assoc 50 (entget (entlast)))) a 1e-6) "
                            + "(if (assoc 50 (entget (entlast))) T))"
                    )
                );
            }
        }

        [Theory]
        [InlineData(3, 1)]
        [InlineData(128, 128)]
        [InlineData(130, 128)]
        [InlineData(255, 129)]
        [InlineData(40000, 0)]
        [InlineData(-1, 129)]
        public void AnLwpolylineKeepsItsTwoFlags(int given, int listed)
        {
            CadCommandSession session = NewSession();
            session.Feed(Polyline.Replace("(70 . 0)", "(70 . " + given + ")"));
            Assert.Equal("(70 . " + listed + ")", Ask(session, "(assoc 70 (entget (entlast)))"));
        }
    }
}
