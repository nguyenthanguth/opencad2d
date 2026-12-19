using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A value DIMJOGANG refuses, typed over a command at 'DIMJOGANG (fix3-fb3a, CMD-02): the refusal is written and nothing
    /// else happens, where it used to take back everything the open command had drawn. DIMJOGANG takes 5 to 90 degrees.
    /// </summary>
    public sealed class DimjogangTransparentTests
    {
        [Theory]
        [InlineData("2")]
        [InlineData("4.9")]
        [InlineData("91")]
        [InlineData("180")]
        public void ARefusedAngleTypedInTheMiddleOfLine_KeepsTheLinesDrawnAndTheCommandGoingOn(string typed)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            double before = document.Database.GetDimstyleData().Dimjogang;

            Run(session, "LINE", P(0, 0), P(10, 0), P(20, 0), "'DIMJOGANG", typed);

            Assert.Contains("Cannot set DIMJOGANG to that value.", session.History);
            Assert.DoesNotContain("The command was taken back after an edit of it failed.", session.History);
            Assert.True(session.IsRunning);
            Run(session, P(30, 0), Enter);
            Assert.Equal(3, All<DxfLine>(document.ModelSpace).Count);
            Assert.DoesNotContain("The command was taken back after an edit of it failed.", session.History);
            Assert.Equal(before, document.Database.GetDimstyleData().Dimjogang, 9);
        }

        [Fact]
        public void TheSetvarCommand_WritesTheRefusalAndChangesNothing()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            double before = document.Database.GetDimstyleData().Dimjogang;

            Run(session, "SETVAR", "DIMJOGANG", "2");

            Assert.Contains("Cannot set DIMJOGANG to that value.", session.History);
            Assert.False(session.IsRunning);
            Assert.Equal(before, document.Database.GetDimstyleData().Dimjogang, 9);
        }

        [Fact]
        public void AutoLispSetvar_RejectsTheValueWithAutoCadsErrorLine_AndTakesOneInRange()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            double before = document.Database.GetDimstyleData().Dimjogang;

            // 0.01 radian is 0.57 degrees, under the 5 degrees DIMJOGANG takes.
            int beforeBad = session.History.Count;
            Run(session, "(setvar \"DIMJOGANG\" 0.01)");
            Assert.Contains(
                "; error: AutoCAD variable setting rejected: \"DIMJOGANG\" 0.01",
                session.History.Skip(beforeBad)
            );
            Assert.Equal(before, document.Database.GetDimstyleData().Dimjogang, 9);

            Run(session, "(setvar \"DIMJOGANG\" 0.5)");
            Assert.Equal(0.5, document.Database.GetDimstyleData().Dimjogang, 9);
        }

        [Theory]
        [InlineData("5", 5.0)]
        [InlineData("90", 90.0)]
        [InlineData("30", 30.0)]
        public void AnAngleInRangeTypedInTheMiddleOfLine_IsTakenAndTheLinesStay(string typed, double degrees)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "LINE", P(0, 0), P(10, 0), P(20, 0), "'DIMJOGANG", typed, P(30, 0), Enter);

            Assert.Equal(3, All<DxfLine>(document.ModelSpace).Count);
            Assert.Equal(degrees * Math.PI / 180.0, document.Database.GetDimstyleData().Dimjogang, 9);
        }
    }
}
