using System;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What AutoCAD 2021's <c>setvar</c> makes of whole numbers SETVAR refuses typed (accoreconsole, 2026-12-27).
    /// </summary>
    public sealed class SetVarLooseValueTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Value(CadCommandSession session, string expression)
        {
            Run(session, expression);
            return session.History.Last();
        }

        [Theory]
        [InlineData("GRIDMODE", 2, "1")]
        [InlineData("GRIDMODE", -1, "1")]
        [InlineData("SNAPSTYL", 2, "1")]
        [InlineData("BLIPMODE", -32768, "1")]
        [InlineData("DIMTOL", 100, "1")]
        [InlineData("HPASSOC", 3, "1")]
        [InlineData("UCSFOLLOW", -1, "1")]
        [InlineData("SNAPMODE", 3, "3")]
        [InlineData("SNAPMODE", -1, "-1")]
        [InlineData("GRIPS", 100, "100")]
        [InlineData("ANNOAUTOSCALE", 100, "100")]
        [InlineData("LAYOUTREGENCTL", 3, "3")]
        [InlineData("DRAGMODE", 3, "2")]
        [InlineData("DELOBJ", 100, "3")]
        [InlineData("OLEFRAME", -1, "255")]
        [InlineData("OLEFRAME", 1000, "232")]
        [InlineData("HPOBJWARNING", -2, "2")]
        [InlineData("MATCHMODE", 524287, "524287")]
        public void SetvarTakesWhatAutoCadTakes(string name, int given, string kept)
        {
            CadCommandSession session = Session(Blank());

            Run(session, "(setvar \"" + name + "\" " + given + ")");

            Assert.Equal(kept, Value(session, "(getvar \"" + name + "\")"));
        }

        [Theory]
        [InlineData("GRIDMODE", 32768)]
        [InlineData("HPOBJWARNING", 0)]
        [InlineData("MATCHMODE", 100)]
        public void SetvarRefusesWhatAutoCadRefuses(string name, int given)
        {
            CadCommandSession session = Session(Blank());

            Assert.StartsWith(
                "; error: AutoCAD variable setting rejected",
                Value(session, "(setvar \"" + name + "\" " + given + ")")
            );
        }

        [Fact]
        public void TypedAtSetvarTheRangeStays()
        {
            CadCommandSession session = Session(Blank());

            Run(session, "SETVAR", "GRIDMODE", "2");

            Assert.Contains("Requires 0 or 1 only.", session.History);
        }

        [Fact]
        public void SnapModeSetAnyWayButNoughtIsSavedAsOnAndUndone()
        {
            CadCommandSession session = Session(Blank());

            Run(session, "(setvar \"SNAPMODE\" 3)");
            Run(session, "(setvar \"SNAPMODE\" 0)");
            Assert.Equal("0", Value(session, "(getvar \"SNAPMODE\")"));

            Run(session, "(setvar \"SNAPMODE\" -1)");
            AssertReopens(session.Document);
        }
    }
}
