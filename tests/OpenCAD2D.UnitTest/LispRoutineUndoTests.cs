using System;
using System.Linq;
using GeometryHelper;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What one U takes of a routine of AutoLISP and of the commands it runs with <c>(command)</c>. The expected values are those of
    /// AutoCAD 2021's accoreconsole, each row one run on a drawing with a line at y 1 made by LINE: the words U writes and the y of
    /// the lines left after it.
    /// </summary>
    public sealed class LispRoutineUndoTests : IDisposable
    {
        // Ends a routine a test left waiting, so no worker thread outlives its test.
        public void Dispose() => WaitingRoutines.EndAll();

        private const string Dist = "(command \"_.DIST\" \"0,0\" \"1,1\")";

        // (ln y) makes a line at height y with entmake, (cl y) with the LINE command; the drawing has one line at y 1.
        private static CadCommandSession Start(string routine)
        {
            CadCommandSession session = Session(Blank());
            session.Tolerance = Tolerance.Default;
            session.Feed("(defun ln (y) (entmake (list '(0 . \"LINE\") (list 10 0.0 y 0.0) (list 11 10.0 y 0.0))))");
            session.Feed("(defun cl (y) (command \"_.LINE\" (list 0.0 y) (list 10.0 y) \"\"))");
            session.Feed("(defun c:r () " + routine + " (princ))");
            Run(session, "_.LINE", "0,1", "10,1", Enter);
            return session;
        }

        // The y of the lines of the drawing, the lowest first.
        private static string Lines(CadCommandSession session)
        {
            int before = session.History.Count;
            session.Feed(
                "(progn (setq s (ssget \"_X\") r \"\" i 0) (if s (repeat (sslength s) (setq r (strcat r (itoa (fix (caddr (assoc 10"
                    + " (entget (ssname s i)))))) \" \") i (1+ i)))) r)"
            );
            string written = session.History[before + 1].Trim().Trim('"');
            return string.Join(" ", written.Split(' ').Where(w => w.Length > 0).OrderBy(int.Parse));
        }

        private static string Undo(CadCommandSession session)
        {
            Run(session, "U");
            return session.History[session.History.Count - 1].TrimEnd() + " | " + Lines(session);
        }

        private static void Check(CadCommandSession session, string[] undone)
        {
            foreach (string expected in undone)
            {
                Assert.Equal(expected, Undo(session));
            }
        }

        [Theory]
        // Changes before the first command go with the line before the routine; those after a command go with that command.
        [InlineData(
            "(ln 2) (cl 3) (ln 4) (cl 5) (ln 6)",
            "(Lisp Expression) GROUP | 1 2 3 4",
            "R GROUP | 1 2",
            "LINE | "
        )]
        [InlineData("(ln 2) (ln 3) (cl 4) (cl 5)", "(Lisp Expression) GROUP | 1 2 3 4", "R GROUP | 1 2 3", "LINE | ")]
        // Only changes, no command: one U takes all with the line.
        [InlineData("(ln 2) (ln 3)", "LINE | ")]
        // After a command that changed nothing they are a step of their own, under its word, and the command's is "GROUP".
        [InlineData(Dist + " (ln 2)", "R | 1", "GROUP | 1", "LINE | ")]
        [InlineData("(ln 2) (command \"_.REGEN\") (ln 3)", "R | 1 2", "GROUP | 1 2", "LINE | ")]
        [InlineData(
            "(cl 2) (command \"_.ID\" \"1,1\") (ln 3)",
            "(Lisp Expression) | 1 2",
            "GROUP | 1 2",
            "R GROUP | 1"
        )]
        // A command cancelled changed nothing; an unknown one is none.
        [InlineData(
            "(cl 2) (command \"_.LINE\") (command) (ln 3)",
            "(Lisp Expression) | 1 2",
            "GROUP | 1 2",
            "R GROUP | 1"
        )]
        [InlineData("(cl 2) (command \"_.NOSUCH\") (ln 3)", "R GROUP | 1")]
        // ZOOM changes the view: what follows it goes with it.
        [InlineData("(cl 2) (command \"_.ZOOM\" \"_W\" \"0,0\" \"20,20\") (ln 3)", "(Lisp Expression) GROUP | 1 2")]
        // UNDO BEgin and End: the changes after End go with the group, which has no word for them.
        [InlineData(
            "(ln 2) (command \"_.UNDO\" \"_BE\") (ln 3) (cl 4) (ln 5) (cl 6) (command \"_.UNDO\" \"_E\") (ln 7)",
            "GROUP (Lisp Expression) (Lisp Expression) | 1 2",
            "LINE | "
        )]
        // An UNDO Mark in the routine keeps what follows it from what came before.
        [InlineData(
            "(ln 2) (command \"_.UNDO\" \"_M\") (ln 3) (cl 4) (ln 5)",
            "(Lisp Expression) GROUP | 1 2 3",
            "Mark encountered | 1 2",
            "LINE | "
        )]
        // An error keeps what was made, and U takes it as any other.
        [InlineData("(ln 2) (cl 3) (ln 4) (/ 1 0) (ln 5)", "R GROUP | 1 2", "LINE | ")]
        public void URoutine_TakesWhatAutoCadTakes(string routine, params string[] undone)
        {
            CadCommandSession session = Start(routine);
            Run(session, "R");

            Check(session, undone);
        }

        [Fact]
        public void TheCommandUInARoutine_LeavesTheChangesAfterItToTheStepThatIsLast()
        {
            CadCommandSession session = Start("(cl 2) (cl 3) (command \"_.U\") (ln 4)");
            Run(session, "R");

            Check(session, new[] { "R GROUP | 1" });
        }

        [Fact]
        public void TypedChangesAndASecondRoutine_GoWithTheCommandOfTheFirst()
        {
            CadCommandSession session = Start("(cl 3) (ln 4)");
            session.Feed("(defun c:q () (ln 6) (princ))");
            Run(session, "R");
            session.Feed("(ln 5)");
            Run(session, "Q");
            session.Feed("(ln 7)");

            Check(session, new[] { "R GROUP | 1", "LINE | " });
        }

        [Fact]
        public void TypedChangesAfterACommandAutoLispRanThatChangedNothing_AreOneStepOfTheirOwn()
        {
            CadCommandSession session = Start("(cl 2) " + Dist);
            Run(session, "R");
            session.Feed("(ln 3)");
            session.Feed("(ln 4)");

            Check(session, new[] { "(Lisp Expression) | 1 2", "GROUP | 1 2", "R GROUP | 1", "LINE | " });
        }

        [Fact]
        public void TypedChangesAfterACommandTheUserTypedThatChangedNothing_GoWithIt()
        {
            CadCommandSession session = Start(string.Empty);
            Run(session, "REGEN");
            session.Feed("(ln 2)");

            // AutoCAD 2021 (feed undo A, G): a REGEN typed by the user takes the entmake after it with it.
            Check(session, new[] { "REGEN | 1" });
        }

        [Fact]
        public void RedoPutsAgainAllOneUTook()
        {
            CadCommandSession session = Start("(ln 2) (cl 3) (ln 4)");
            Run(session, "R");
            Run(session, "U");
            Run(session, "U");
            Assert.Equal(string.Empty, Lines(session));

            Run(session, "REDO");

            Assert.Equal("1 2", Lines(session));
        }
    }
}
