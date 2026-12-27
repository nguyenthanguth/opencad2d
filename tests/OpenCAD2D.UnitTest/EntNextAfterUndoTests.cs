using System;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>entnext</c> of an erased object after U, REDO and another erase, and the walk after OOPS, as AutoCAD 2021 gave
    /// them (accoreconsole): lines at x = 1, 2, 3 and 4, each named here by its x.
    /// </summary>
    public sealed class EntNextAfterUndoTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form);
            return string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
        }

        private static CadCommandSession Lines()
        {
            CadCommandSession session = Session(Blank());
            Value(
                session,
                "(defun ln (x) (entmake (list '(0 . \"LINE\") (list 10 x 0.0) (list 11 x 10.0))) (entlast))"
            );
            Value(session, "(defun x (e) (if e (fix (cadr (assoc 10 (entget e)))) 0))");
            Value(
                session,
                "(defun walk (/ e s) (setq e (entnext)) (while e (setq s (cons (x e) s) e (entnext e))) (reverse s))"
            );
            Value(session, "(progn (setq a (ln 1.0) b (ln 2.0) c (ln 3.0) d (ln 4.0)) (princ))");
            return session;
        }

        [Fact]
        public void AnErasedObjectIsWalkedOnFromAfterUndoRedoAndAnotherErase()
        {
            CadCommandSession session = Lines();
            Value(session, "(command \"_.ERASE\" a \"\")");
            Value(session, "(command \"_.U\")");
            Value(session, "(command \"_.REDO\")");
            Value(session, "(command \"_.ERASE\" b \"\")");

            Assert.Equal("(3 4)", Value(session, "(walk)"));
            Assert.Equal("3", Value(session, "(x (entnext a))"));
            Assert.Equal("3", Value(session, "(x (entnext b))"));

            Value(session, "(command \"_.U\")");
            Assert.Equal("(2 3 4)", Value(session, "(walk)"));
            Assert.Equal("2", Value(session, "(x (entnext a))"));
            Assert.Equal("3", Value(session, "(x (entnext b))"));

            Value(session, "(command \"_.U\")");
            Assert.Equal("(1 2 3 4)", Value(session, "(walk)"));
            Assert.Equal("2", Value(session, "(x (entnext a))"));
        }

        [Fact]
        public void OopsGivesAnObjectItsPlaceInTheWalkBack()
        {
            CadCommandSession session = Lines();
            Value(session, "(command \"_.ERASE\" b \"\")");
            Value(session, "(command \"_.OOPS\")");

            Assert.Equal("(1 2 3 4)", Value(session, "(walk)"));
            Assert.Equal("2", Value(session, "(x (entnext a))"));
            Assert.Equal("3", Value(session, "(x (entnext b))"));
            Assert.Equal("4", Value(session, "(x (entlast))"));

            Value(session, "(command \"_.ERASE\" a b \"\")");
            Value(session, "(setq e (ln 9.0))");
            Value(session, "(command \"_.OOPS\")");

            Assert.Equal("(1 2 3 4 9)", Value(session, "(walk)"));
            Assert.Equal("9", Value(session, "(x (entlast))"));
        }

        /// <summary>
        /// A DXF of another program may hold its objects with handles in no order. The walk goes in the order of the file,
        /// before an UNDO and after it, not in that of the handles (AutoCAD 2021, lines at x = 1 to 6 of handles A0, 50,
        /// 70, 60, B0 and 40).
        /// </summary>
        [Fact]
        public void TheWalkAfterUndoKeepsTheOrderOfAFileWhoseHandlesAreInNone()
        {
            string[] handles = { "A0", "50", "70", "60", "B0", "40" };
            string[] lines = handles
                .Select(
                    (h, i) =>
                        TestDrawings.Entity(
                            "LINE",
                            "0",
                            256,
                            h,
                            "100",
                            "AcDbLine",
                            "10",
                            i + 1.0,
                            "20",
                            0.0,
                            "11",
                            i + 1.0,
                            "21",
                            1.0
                        )
                )
                .ToArray();
            CadCommandSession session = Session(CadDocument.From(TestDrawings.Drawing(null, null, lines), "d.dxf"));
            Value(session, "(defun x (e) (if e (fix (cadr (assoc 10 (entget e)))) 0))");
            Value(session, "(progn (setq a (handent \"A0\") b (handent \"70\") c (handent \"40\")) (princ))");

            Value(session, "(command \"_.ERASE\" a \"\")");
            Value(session, "(command \"_.ERASE\" b \"\")");
            Value(session, "(command \"_.U\")");

            Assert.Equal("2", Value(session, "(x (entnext a))"));
            Assert.Equal("4", Value(session, "(x (entnext b))"));
            Assert.Equal("0", Value(session, "(x (entnext c))"));

            // One made since the drawing was read again follows the last of those that were there.
            Value(session, "(entmake '((0 . \"LINE\") (10 7.0 0.0) (11 7.0 1.0)))");
            Assert.Equal("7", Value(session, "(x (entnext c))"));
            Assert.Equal("2", Value(session, "(x (entnext a))"));

            Value(session, "(command \"_.U\")");
            Value(session, "(command \"_.U\")");
            Assert.Equal("2", Value(session, "(x (entnext a))"));
        }
    }
}
