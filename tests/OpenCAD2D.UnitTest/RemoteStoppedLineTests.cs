using System;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A line a program types whose work Esc stops: the words after it go with it.</summary>
    public sealed class RemoteStoppedLineTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Stopping(CadDocument document)
        {
            CadCommandSession session = Session(document);
            int now = 0;
            int asked = 0;
            session.Progress.Clock = () => now += 100;
            session.Progress.CancelPoll = () => ++asked == 1;
            return session;
        }

        [Fact]
        public void TheWordsAfterAStoppedCommandAreNotTyped()
        {
            CadDocument document = Blank();
            CadCommandSession session = Stopping(document);
            session.Progress.CancelPoll = null;
            for (int i = 0; i < 200; i++)
            {
                Run(session, "LINE", P(0, i), P(10, i), Enter);
            }

            session.Progress.CancelPoll = () => true;
            int lines = session.History.Count;

            session.FeedLine("AUDIT Y LINE 0,0 1,1 ");

            Assert.Single(session.History.Skip(lines), l => l.EndsWith("*Cancel*", StringComparison.Ordinal));
            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History.Skip(lines), l =>
                l.StartsWith("Command: LINE", StringComparison.Ordinal)
            );
        }
    }
}
