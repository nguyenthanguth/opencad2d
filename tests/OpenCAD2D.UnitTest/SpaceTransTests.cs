using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>SPACETRANS, measured in AutoCAD 2021's accoreconsole.</summary>
    public sealed class SpaceTransTests
    {
        private static CadCommandSession OnTheModelTab() => Session(Blank());

        // A layout with one viewport of 100 by 100 at scale 10.
        private static CadCommandSession OnThePaper()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "_.LAYOUT", "_S", "Layout1");
            Run(session, "_.ERASE", "_ALL", Enter);
            Run(session, "_.MVIEW", "10,10", "110,110");
            Run(session, "_.MSPACE");
            Run(session, "_.ZOOM", "_S", "10XP");
            Run(session, "_.PSPACE");
            return session;
        }

        private static string Last(CadCommandSession session) => session.History[session.History.Count - 1];

        [Fact]
        public void SpaceTrans_OnTheModelTab_IsRefused()
        {
            CadCommandSession session = OnTheModelTab();

            Run(session, "SPACETRANS");

            Assert.Equal("** Command not allowed in Model Tab **", Last(session));
        }

        [Theory]
        [InlineData("10", "100.0000000000000")]
        [InlineData("0", "0.000000000000000")]
        [InlineData("-5", "-50.00000000000000")]
        [InlineData("0.001", "0.010000000000000")]
        [InlineData("123456.789", "1234567.890000000")]
        [InlineData("0.0333", "0.333000000000000")]
        [InlineData("1234567890123456", "1.234567890123456E+16")]
        public void SpaceTrans_OnThePaper_MultipliesByTheScale_AndWritesSixteenDigits(string typed, string written)
        {
            CadCommandSession session = OnThePaper();

            Run(session, "SPACETRANS", typed);

            Assert.Equal(written, Last(session));
        }

        [Fact]
        public void SpaceTrans_OffersTheDistanceTypedLast()
        {
            CadCommandSession session = OnThePaper();
            Run(session, "SPACETRANS", "10");

            Run(session, "SPACETRANS");

            Assert.Equal("Specify model space distance <10.0000>:", session.PromptText.TrimEnd());
        }

        [Fact]
        public void SpaceTrans_TakesTwoPoints_AndArchitecturalUnits_AndWritesDecimals()
        {
            CadCommandSession session = OnThePaper();

            Run(session, "SPACETRANS", "0,0", "30,40");

            Assert.Equal("500.0000000000000", Last(session));
            Run(session, "_.SETVAR", "LUNITS", "4");
            Run(session, "SPACETRANS", "1'6\"");
            Assert.Equal("180.0000000000000", Last(session));
        }

        [Fact]
        public void SpaceTrans_ThroughAViewport_DividesByTheScale()
        {
            CadCommandSession session = OnThePaper();
            Run(session, "_.MSPACE");

            Run(session, "SPACETRANS", "10");

            Assert.Equal("1.000000000000000", Last(session));
        }

        [Fact]
        public void SpaceTrans_WithTwoViewports_AsksWhich()
        {
            CadCommandSession session = OnThePaper();
            Run(session, "_.MVIEW", "120,10", "220,110");

            Run(session, "SPACETRANS");

            Assert.StartsWith("Select a viewport", session.PromptText);
            Run(session, "10,60", "2");
            Assert.Equal("20.00000000000000", Last(session));
        }

        [Fact]
        public void SpaceTrans_Transparent_AnswersThePromptItWasTypedAt()
        {
            CadCommandSession session = OnThePaper();

            Run(session, "_.LINE", "0,0", "'SPACETRANS", "1", "", "");

            Assert.Contains("Resuming LINE command.", session.History);
            Assert.Contains("Specify next point or [Undo]: 10", string.Join("\n", session.History));
        }

        [Fact]
        public void SpaceTrans_TypedAtAPointPrompt_TakesADistanceAboveNoughtOnly()
        {
            CadCommandSession session = OnThePaper();

            Run(session, "_.LINE", "0,0", "'SPACETRANS", "-10", "0", "2", "");

            Assert.Equal(2, session.History.Count(line => line == "Value must be positive and nonzero."));
            Assert.Contains("Specify next point or [Undo]: 20", string.Join("\n", session.History));
        }

        [Fact]
        public void SpaceTrans_TypedAtADistancePrompt_HandsItWhatItIsGiven()
        {
            CadCommandSession session = OnThePaper();

            Run(session, "_.CIRCLE", "0,0", "'SPACETRANS", "-2");

            Assert.Contains("Value must be positive and nonzero.", session.History);
            Assert.Contains("Resuming CIRCLE command.", session.History);
            Assert.StartsWith("Specify radius", session.PromptText);
        }

        [Fact]
        public void SpaceTrans_InsideItself_AnswersTheOuterOne()
        {
            CadCommandSession session = OnThePaper();

            Run(session, "SPACETRANS", "'SPACETRANS", "2");

            Assert.Equal("200.0000000000000", Last(session));
        }
    }
}
