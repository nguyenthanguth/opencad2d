using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The pickfirst set after U and MREDO Last after a U of typed changes alone, as AutoCAD 2021's console answers them.
    /// </summary>
    public sealed class LispUndoAfterEraseTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        // A drawing as AutoCAD's console opens one in the probes, no step made yet.
        private static CadCommandSession Start() => Session(CadDocument.From(new DxfDatabase("AC1027"), "blank.dxf"));

        // Feeds a line and gives what it wrote after its echo.
        private static string Feed(CadCommandSession session, string line)
        {
            int before = session.History.Count;
            session.Feed(line);
            return string.Join(
                "\n",
                session.History.Skip(before + 1).Select(l => l.TrimEnd()).Where(l => l.Length > 0)
            );
        }

        private static void Line(CadCommandSession session, int x)
        {
            Feed(session, "LINE");
            Feed(session, x + ",0");
            Feed(session, x + ",5");
            Feed(session, string.Empty);
        }

        private static void Make(CadCommandSession session) =>
            Feed(session, "(progn (entmake '((0 . \"LINE\") (10 9.0 0.0 0.0) (11 9.0 5.0 0.0))) (princ))");

        private static int Lines(CadCommandSession session) =>
            session.Document.ModelSpace.Block.OfType<DxfLine>().Count(l => !l.IsErased);

        [Theory]
        [InlineData("U")]
        [InlineData("UNDO|1")]
        [InlineData("UNDO|M")]
        [InlineData("UNDO|BE")]
        [InlineData("REDO")]
        [InlineData("MREDO|L")]
        public void UUndoRedoAndMredoLetGoOfThePickfirstSet(string command)
        {
            CadCommandSession session = Start();
            Line(session, 1);
            Line(session, 2);

            if (command == "REDO")
            {
                Feed(session, "U");
            }

            Feed(session, "(progn (sssetfirst nil (ssadd (entnext))) (princ))");
            Assert.NotEqual("nil", Feed(session, "(ssget \"_I\")"));

            foreach (string word in command.Split('|'))
            {
                Feed(session, word);
            }

            Assert.Equal("nil", Feed(session, "(ssget \"_I\")"));
        }

        [Fact]
        public void EntdelBringsBackWhatEraseTookUnderItsHandle_AndOopsTheRest()
        {
            CadCommandSession session = Start();
            Line(session, 1);
            Line(session, 2);
            Line(session, 3);
            Feed(session, "(setq a (entnext) b (entnext a))");
            string handle = Feed(session, "(cdr (assoc 5 (entget b)))");
            Feed(session, "ERASE");
            Feed(session, "ALL");
            Feed(session, string.Empty);

            Feed(session, "(entdel b)");

            Assert.Equal(1, Lines(session));
            Assert.Equal(handle, Feed(session, "(cdr (assoc 5 (entget b)))"));
            Feed(session, "OOPS");
            Assert.Equal(3, Lines(session));
            Assert.Equal("2.0", Feed(session, "(cadr (assoc 10 (entget (entnext a))))"));
            Feed(session, "U");
            Assert.Equal(1, Lines(session));
            Feed(session, "U");
            Assert.Equal(3, Lines(session));
        }

        [Theory]
        [InlineData("ERASE|L|")]
        [InlineData("(progn (entdel (entlast)) (princ))")]
        public void EntdelLeavesAnErasedObjectOfALockedLayer(string erase)
        {
            CadCommandSession session = Start();
            Line(session, 1);
            Feed(session, "(setq a (entlast))");

            foreach (string word in erase.Split('|'))
            {
                Feed(session, word);
            }

            Feed(session, "-LAYER");
            Feed(session, "LO");
            Feed(session, "0");
            Feed(session, string.Empty);

            Assert.Equal("nil", Feed(session, "(entdel a)"));
            Assert.Equal(0, Lines(session));
        }

        [Fact]
        public void EraseAfterUOfSelectAsksForObjects()
        {
            CadCommandSession session = Start();
            Line(session, 1);
            Line(session, 2);
            Feed(session, "SELECT");
            Feed(session, "L");
            Feed(session, string.Empty);
            Feed(session, "U");

            Feed(session, "ERASE");

            Assert.Equal("Select objects:", session.Prompt.Text);
            Assert.Equal(2, Lines(session));
        }

        [Fact]
        public void MredoLastAfterAUOfTypedChangesAloneSaysNothingOnce()
        {
            CadCommandSession session = Start();
            Make(session);
            Assert.Equal("Everything has been undone", Feed(session, "U"));

            Feed(session, "MREDO");
            Assert.Equal(string.Empty, Feed(session, "L"));
            Feed(session, "MREDO");
            Assert.Equal("The last UNDO operation has been already redone.", Feed(session, "L"));
            Assert.Equal(0, Lines(session));
        }

        [Fact]
        public void MredoLastAfterTheSecondUTookTypedChangesAloneRedoesNothing()
        {
            CadCommandSession session = Start();
            Make(session);
            Line(session, 1);
            Feed(session, "U");
            Feed(session, "U");

            Feed(session, "MREDO");
            Assert.Equal(string.Empty, Feed(session, "L"));

            Assert.Equal(0, Lines(session));
        }
    }
}
