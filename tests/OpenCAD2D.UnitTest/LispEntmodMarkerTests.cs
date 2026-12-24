using System;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The lists <c>entmod</c> refuses for their subclass markers (the group 100), as AutoCAD 2021's console refuses them
    /// (2026-12-25): a whole list cut of its markers, the marker AcDbEntity alone, and any list of a viewport.
    /// </summary>
    public sealed class LispEntmodMarkerTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession NewSession()
        {
            var session = new CadCommandSession(CadDocument.From(CadTemplate.CreateMetric(), "em2f.dxf"));

            // The list without any marker, with the marker AcDbEntity alone, and whole, each with the layer changed to X.
            session.Feed("(command \"_.-LAYER\" \"_N\" \"X\" \"\")");
            session.Feed("(defun onx (l) (subst '(8 . \"X\") (assoc 8 l) l))");
            session.Feed("(defun bare (e) (vl-remove-if '(lambda (g) (= (car g) 100)) (onx (entget e))))");
            session.Feed(
                "(defun first (e) (vl-remove-if '(lambda (g) (and (= (car g) 100) (/= (cdr g) \"AcDbEntity\"))) "
                    + "(onx (entget e))))"
            );
            session.Feed("(defun said (l) (if (entmod l) \"list\" \"nil\"))");
            return session;
        }

        private static string Ask(CadCommandSession session, string form)
        {
            session.Feed(form);
            return session.History[session.History.Count - 1];
        }

        private static string Three(CadCommandSession session) =>
            Ask(
                session,
                "(progn (setq e (entlast)) (list (said (bare e)) (said (first e)) "
                    + "(said (list (cons -1 e) '(100 . \"AcDbEntity\") '(62 . 2))) (cdr (assoc 8 (entget e)))))"
            );

        private const string Refused = "(\"nil\" \"nil\" \"nil\" \"0\")";

        [Theory]
        [InlineData("(command \"_.MLINE\" \"0,0\" \"10,0\" \"10,10\" \"\")")]
        [InlineData(
            "(progn (command \"_.CIRCLE\" \"0,0\" \"5\") (command \"_.-HATCH\" \"_P\" \"SOLID\" \"_S\" (entlast) \"\" \"\"))"
        )]
        [InlineData("(progn (command \"_.CIRCLE\" \"0,0\" \"5\") (command \"_.REGION\" (entlast) \"\"))")]
        [InlineData("(command \"_.-TABLE\" \"3\" \"2\" \"20,20\")")]
        public void ABodyOfItsOwnKind_TakesNoListWithoutItsMarkers(string make)
        {
            CadCommandSession session = NewSession();
            session.Feed(make);

            Assert.Equal(Refused, Three(session));
        }

        [Fact]
        public void ALine_TakesThemAll()
        {
            CadCommandSession session = NewSession();
            session.Feed("(command \"_.LINE\" \"0,0\" \"1,1\" \"\")");

            Assert.Equal("(\"list\" \"list\" \"list\" \"X\")", Three(session));
        }

        [Fact]
        public void ADimension_TakesNoWholeListWithoutItsMarkers_ButTheMarkerAloneAndAPoint()
        {
            CadCommandSession session = NewSession();
            session.Feed("(command \"_.DIMLINEAR\" \"0,0\" \"10,0\" \"5,5\")");
            session.Feed("(setq e (entlast))");

            Assert.Equal("\"nil\"", Ask(session, "(said (bare e))"));
            Assert.Equal("\"nil\"", Ask(session, "(said (list (cons -1 e) '(71 . 2)))"));
            Assert.Equal("\"list\"", Ask(session, "(said (list (cons -1 e) '(13 1.0 1.0 0.0)))"));
            Assert.Equal("\"list\"", Ask(session, "(said (first e))"));
        }

        [Fact]
        public void AViewport_IsChangedByNoList()
        {
            CadCommandSession session = NewSession();
            session.Feed("(setvar \"TILEMODE\" 0)");
            session.Feed("(command \"_.MVIEW\" \"0,0\" \"100,100\")");
            session.Feed("(setq e (entlast))");

            Assert.Equal("\"VIEWPORT\"", Ask(session, "(cdr (assoc 0 (entget e)))"));
            Assert.Equal("\"nil\"", Ask(session, "(said (entget e))"));
            Assert.Equal("\"nil\"", Ask(session, "(said (onx (entget e)))"));
            Assert.Equal("\"nil\"", Ask(session, "(said (list (cons -1 e) '(62 . 2)))"));
        }

        [Fact]
        public void AnAttributeDefinition_KeepsAnAngleOfNinetyOfAWholeList_AndTurnsThatOfAShortOne()
        {
            CadCommandSession session = NewSession();
            session.Feed("(command \"_.-ATTDEF\" \"\" \"T\" \"p\" \"d\" \"0,0\" \"1\" \"0\")");
            session.Feed("(setq e (entlast))");
            session.Feed("(defun turn () (rtos (cdr (assoc 50 (entget e))) 2 4))");

            session.Feed("(entmod (subst '(50 . 90.0) (assoc 50 (entget e)) (entget e)))");
            Assert.Equal("\"90\"", Ask(session, "(turn)"));

            session.Feed("(entmod (list (cons -1 e) '(50 . 90.0)))");
            Assert.Equal("\"2.0354\"", Ask(session, "(turn)"));
            Assert.Equal("\"nil\"", Ask(session, "(said (first e))"));
        }
    }
}
