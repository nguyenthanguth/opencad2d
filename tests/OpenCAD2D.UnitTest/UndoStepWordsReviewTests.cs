using System;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The review of c41: the words U writes of a view command typed with an apostrophe at the Command prompt (AutoCAD 2021's console:
    /// "'.-PAN", "'.REDRAWALL"), and of the steps after a routine cancelled.
    /// </summary>
    public sealed class UndoStepWordsReviewTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Start()
        {
            CadCommandSession session = Session(CadDocument.From(CadTemplate.CreateMetric(), "words.dxf"));
            Run(session, "LINE", P(1, 0), P(1, 5), Enter);
            return session;
        }

        // What U writes: the line after its echo.
        private static string Undone(CadCommandSession session)
        {
            int before = session.History.Count;
            session.Feed("U");
            return session.History.Skip(before + 1).First().Trim();
        }

        [Theory]
        [InlineData("'_.REDRAWALL", "'.REDRAWALL")]
        [InlineData("_.REDRAWALL", "REDRAWALL")]
        public void RedrawAll(string typed, string words)
        {
            CadCommandSession session = Start();
            session.Feed(typed);
            Assert.Equal(words, Undone(session));
        }

        [Fact]
        public void PanOnTheCommandLine()
        {
            CadCommandSession session = Start();
            Run(session, "'_.-PAN", P(0, 0), P(1, 1));
            Assert.Equal("'.-PAN", Undone(session));
        }

        // AutoCAD 2021, after a routine that waited for a point was cancelled: what U writes, twice.
        [Theory]
        [InlineData("(defun c:my () (getpoint \"P: \"))", "MY", "LINE")]
        [InlineData("(defun c:my () (command \"DIST\" \"0,0\" \"1,1\") (getpoint \"P: \"))", "LINE", "GROUP MY")]
        public void ARoutineCancelled(string routine, string first, string second)
        {
            CadCommandSession session = Start();
            session.Feed(routine);
            session.Feed("MY");
            session.Escape();
            Run(session, "LINE", P(3, 0), P(3, 5), Enter);
            Assert.Equal(first, Undone(session));
            Assert.Equal(second, Undone(session));
        }
    }
}
