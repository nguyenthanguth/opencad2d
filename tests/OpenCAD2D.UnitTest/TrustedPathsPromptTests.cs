using System;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// TRUSTEDPATHS asked at SETVAR as AutoCAD 2021 asks it, "Enter new value for TRUSTEDPATHS, or . for none &lt;"..."&gt;:", so
    /// that a period clears the folders and is not kept as a folder called ".".
    /// </summary>
    public sealed class TrustedPathsPromptTests : IDisposable
    {
        // Ends the routine a test left waiting, so no worker thread outlives its test.
        public void Dispose() => WaitingRoutines.EndAll();

        [Fact]
        public void TheTrustedPathsPrompt_OffersAPeriodForNone_AsAutoCadDoes()
        {
            CadCommandSession session = Session(Blank());

            Run(session, "SETVAR", "TRUSTEDPATHS");

            Assert.Equal("Enter new value for TRUSTEDPATHS, or . for none <\"\">:", session.PromptText);
        }

        [Fact]
        public void APeriodAtTheTrustedPathsPrompt_ClearsTheFolders_AndIsNotKeptAsAFolder()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "SETVAR", "TRUSTEDPATHS", "D:\\x y;D:\\z");
            Assert.Equal("D:\\x y;D:\\z", session.LoadSecurity.TrustedPaths);

            Run(session, "SETVAR", "TRUSTEDPATHS", ".");

            Assert.Equal(string.Empty, session.LoadSecurity.TrustedPaths);
            Assert.Equal("\"\"", session.Registry.FindVariable("TRUSTEDPATHS").GetValue(session));
        }

        [Fact]
        public void TheTrustedPathsRule_SaysThePeriod()
        {
            CadCommandSession session = Session(Blank());

            Assert.Equal("A text; a period (.) for none.", session.Registry.FindVariable("TRUSTEDPATHS").Rule);
        }
    }
}
