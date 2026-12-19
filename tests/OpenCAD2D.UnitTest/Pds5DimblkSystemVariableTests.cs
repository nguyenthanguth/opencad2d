using System;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Setting DIMBLK, DIMBLK1, DIMBLK2 or DIMLDRBLK to an arrowhead the drawing has no block for makes the block, as
    /// DIMSTYLE Modify and New do (<see cref="Pds1DimStyleDisplayTests"/>, <see cref="Pds4DimStyleAddDeleteTests"/>): an INSERT that
    /// already names the block drew nothing, and draws it now, as a regeneration does; where no INSERT names it no list is dropped.
    /// </summary>
    public sealed class Pds5DimblkSystemVariableTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        [Theory]
        [InlineData("DIMBLK")]
        [InlineData("DIMBLK1")]
        [InlineData("DIMBLK2")]
        [InlineData("DIMLDRBLK")]
        public void CommandLine_ThatMakesAnArrowheadBlockAnInsertAlreadyNamed_DrawsItAgain_AsARegenDoes(string variable)
        {
            Pds4DimStyleAddDeleteTests.Check(
                variable + " Dot",
                null,
                d =>
                {
                    Assert.False(d.Database.BlockTable.Has("_Dot"));
                    Run(Session(d), variable, "Dot");
                    Assert.True(d.Database.BlockTable.Has("_Dot"));
                },
                false,
                true,
                Pds1DimStyleDisplayTests.WithAnInsertOfAMissingBlock
            );
        }

        [Fact]
        public void Lisp_SetvarThatMakesAnArrowheadBlockAnInsertAlreadyNamed_DrawsItAgain_AsARegenDoes()
        {
            Pds4DimStyleAddDeleteTests.Check(
                "setvar DIMBLK Dot",
                null,
                d =>
                {
                    CadCommandSession session = Session(d);
                    Assert.Equal("\"Dot\"", LispEntityTests.Value(session, "(setvar \"DIMBLK\" \"Dot\")"));
                    Assert.True(d.Database.BlockTable.Has("_Dot"));
                },
                false,
                true,
                Pds1DimStyleDisplayTests.WithAnInsertOfAMissingBlock
            );
        }

        [Theory]
        [InlineData("DIMBLK")]
        [InlineData("DIMBLK1")]
        [InlineData("DIMBLK2")]
        [InlineData("DIMLDRBLK")]
        public void CommandLine_ThatMakesAnArrowheadBlockNoInsertNames_DropsNoList(string variable)
        {
            Pds4DimStyleAddDeleteTests.Check(
                variable + " Dot, no insert",
                null,
                d =>
                {
                    Run(Session(d), variable, "Dot");
                    Assert.True(d.Database.BlockTable.Has("_Dot"));
                },
                true
            );
        }
    }
}
