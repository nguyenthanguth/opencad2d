using System;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>COPYHIST: the command history on the Clipboard.</summary>
    public sealed class CopyHistoryTests
    {
        private static CadCommandSession OnTheModelTab() => Session(Blank());

        [Fact]
        public void CopyHist_PutsTheHistoryOnTheClipboardAsText()
        {
            CadCommandSession session = OnTheModelTab();
            session.Clipboard = new CadMemoryClipboard();
            Run(session, "_.ID", "1,2");

            Run(session, "COPYHIST");

            string text = session.Clipboard.GetData().Text;
            Assert.Contains("ID", text);
            Assert.Equal(string.Join("\r\n", session.History), text);
        }

        [Fact]
        public void CopyHist_RunsFromARoutine()
        {
            CadCommandSession session = OnTheModelTab();
            session.Clipboard = new CadMemoryClipboard();

            Run(session, "(command \"_.COPYHIST\")");

            Assert.Contains("COPYHIST", session.Clipboard.GetData().Text);
        }
    }
}
