using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// UNDO Mark and Back, and BEgin and End, among what AutoLISP changes: nothing made before a mark is taken back with what
    /// was made after it, as the console of AutoCAD 2021 does (2026-12-25). Each line drawn is told by the x of its start.
    /// </summary>
    public sealed class LispUndoMarkTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private const string Mark = "(command \"_.UNDO\" \"_M\")";
        private const string Back = "(command \"_.UNDO\" \"_B\")";
        private const string Begin = "(command \"_.UNDO\" \"_BE\")";
        private const string End = "(command \"_.UNDO\" \"_E\")";

        private static CadCommandSession NewSession()
        {
            CadCommandSession session = Session(CadDocument.From(new DxfDatabase("AC1027"), "blank.dxf"));
            session.Feed("(defun ln (x) (entmake (list '(0 . \"LINE\") (list 10 x 0.0 0.0) (list 11 x 1.0 0.0))))");
            session.Feed("(defun ll (x) (command \"_.LINE\" (list x 0.0) (list x 1.0) \"\"))");
            session.Feed("(defun m () " + Mark + ")");
            session.Feed("(defun b () " + Back + ")");

            // The forms typed next are no part of the step of the ones above.
            session.Feed("REGEN");
            return session;
        }

        private static string Lines(CadCommandSession session) =>
            string.Join(
                " ",
                session.Document.Database.ModelSpace.OfType<DxfLine>().Select(l => (int)Math.Round(l.StartPoint.X))
            );

        // A routine run as c:t, what it leaves, and what one U after it leaves.
        [Theory]
        [InlineData("(ln 1) (m) (ln 2) (b)", "1", "")]
        [InlineData("(ll 1) (ln 2) (m) (ln 3) (b)", "1 2", "")]
        [InlineData("(ln 1) (m) (ll 2) (ln 3) (b)", "1", "")]
        [InlineData("(ln 1) (m) (ln 2) (command \"_undo\" 1)", "1", "")]
        [InlineData("(ln 1) " + Begin + " (ln 2) (m) (ln 3) (b) (ln 4) " + End, "1 2 4", "1")]
        [InlineData("(ln 1) (m) (ln 2) " + Begin + " (ln 3) " + End + " (ln 4) (b)", "1", "")]
        [InlineData("(ln 1) (m) (ln 2) (command \"_.CIRCLE\" (list 60.0 5.0)) (command) (ln 3) (b)", "1", "")]
        [InlineData("(ln 1) (m) (ln 2) (m) (ln 3) (b) (ln 4) (b)", "1", "")]
        [InlineData("(ln 1) " + Begin + " (ln 2) " + End + " (ln 3)", "1 2 3", "1")]
        [InlineData("(ln 1) " + Begin + " " + End + " (ln 3)", "1 3", "1")]
        public void ARoutineKeepsWhatItMadeBeforeItsMark(string body, string left, string afterU)
        {
            CadCommandSession session = NewSession();
            session.Feed("(defun c:t () " + body + " (princ))");
            session.Feed("T");
            Assert.Equal(left, Lines(session));
            session.Feed("U");
            Assert.Equal(afterU, Lines(session));
        }

        [Fact]
        public void AnErrorHandlerGoesBackToTheMark()
        {
            CadCommandSession session = NewSession();
            session.Feed(
                "(defun c:t ( / *error*) (defun *error* (s) (command-s \"_.UNDO\" \"_B\")) (ln 1) (m) (ln 2) (/ 1 0))"
            );
            session.Feed("T");
            Assert.Equal("1", Lines(session));
        }

        [Fact]
        public void ASettingChangedBeforeTheMarkStays()
        {
            CadCommandSession session = NewSession();
            session.Feed("(progn (setvar \"PDMODE\" 3) (ln 1) (m) (setvar \"PDMODE\" 34) (ln 2) (b))");
            Assert.Equal("1", Lines(session));
            session.Feed("!(getvar \"PDMODE\")");
            Assert.Equal("3", session.History[session.History.Count - 1]);
        }

        [Fact]
        public void TypedFormsKeepWhatWasMadeBeforeTheMark()
        {
            CadCommandSession session = NewSession();
            session.Feed("(ln 1)");
            session.Feed("(m)");
            session.Feed("(ln 2)");
            session.Feed("(b)");
            Assert.Equal("1", Lines(session));
        }

        // AutoCAD writes "Mark encountered" and takes the form after the mark with it; REDO brings back the mark alone.
        [Fact]
        public void OneUTakesTheMarkWithTheFormAfterIt()
        {
            CadCommandSession session = NewSession();
            session.Feed("(ln 1)");
            session.Feed("(m)");
            session.Feed("(ln 2)");
            int before = session.History.Count;
            session.Feed("U");
            Assert.Contains("Mark encountered", session.History.Skip(before));
            Assert.Equal("1", Lines(session));
            session.Feed("REDO");
            Assert.Equal("1", Lines(session));
            session.Feed("U");
            session.Feed("MREDO");
            session.Feed("All");
            Assert.Equal("1 2", Lines(session));
            session.Feed("U");
            session.Feed("U");
            Assert.Equal(string.Empty, Lines(session));
        }

        // A command after the mark is taken back by itself, and the next U meets the mark and takes nothing.
        [Fact]
        public void UTakesACommandAfterTheMarkAlone()
        {
            CadCommandSession session = NewSession();
            session.Feed("(ln 1)");
            session.Feed("(m)");
            session.Feed("(ll 2)");
            session.Feed("U");
            Assert.Equal("1", Lines(session));
            session.Feed("U");
            Assert.Equal("1", Lines(session));
            session.Feed("U");
            Assert.Equal(string.Empty, Lines(session));
        }

        [Fact]
        public void StartUndoMarkPartsWhatFollowsFromWhatCameBefore()
        {
            CadCommandSession session = NewSession();
            session.Feed("(vl-load-com)");
            session.Feed("(setq doc (vla-get-ActiveDocument (vlax-get-acad-object)))");
            session.Feed("REGEN");
            session.Feed("(ln 1)");
            session.Feed("(vla-StartUndoMark doc)");
            session.Feed("(ln 2)");
            session.Feed("(vla-EndUndoMark doc)");
            session.Feed("U");
            Assert.Equal("1", Lines(session));
        }
    }
}
