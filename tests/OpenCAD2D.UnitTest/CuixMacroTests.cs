using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>What a macro of a customization file needs beyond a plugin button's (M32): DIESEL after $M= and "~".</summary>
    public sealed class CuixMacroTests
    {
        [Theory]
        [InlineData(1, "^C^C_LINE")]
        [InlineData(0, "^C^C_CIRCLE")]
        public void DieselAfterM_IsWorkedOutWithTheSessionsVariables(int ortho, string expected)
        {
            CadCommandSession session = Session(Blank());
            session.Feed("ORTHOMODE");
            session.Feed(ortho.ToString());

            string macro = session.ExpandMacroConditions("^C^C$M=$(if,$(getvar,orthomode),_LINE,_CIRCLE)");

            Assert.Equal(expected, macro);
        }

        [Fact]
        public void AMacroWithoutM_IsLeftAsItIs() =>
            Assert.Equal("^C^C_LINE;$(a)", Session(Blank()).ExpandMacroConditions("^C^C_LINE;$(a)"));

        [Fact]
        public void ATilde_IsPassedOver_WhereNoCommandWaits()
        {
            CadCommandSession session = Session(Blank());
            int from = session.History.Count;

            session.RunMacro("^C^CREGEN;~;LINE", "Probe", session.Feed);

            Assert.Equal("LINE", session.Current.Name);
            Assert.DoesNotContain(session.History.Skip(from), l => l.Contains("Unknown command"));
        }
    }
}
