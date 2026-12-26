using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The command a routine starts after <c>(initdia)</c> has its dialogs, as one typed at the prompt does: BHATCH and MTEXT
    /// are among those AutoCAD's help lists for it.
    /// </summary>
    public sealed class LispInitDialogsTests
    {
        [Theory]
        [InlineData("(command \"_.HATCH\")", "Enter a pattern name")]
        [InlineData("(progn (initdia) (command \"_.HATCH\"))", "Pick internal point")]
        public void Hatch_IsTheTypedCommandAfterInitdia(string form, string asked)
        {
            CadCommandSession session = Session(Blank());

            Run(session, form);

            Assert.Contains(asked, session.Prompt.Message);
        }

        [Fact]
        public void MText_AsksForItsEditorAfterInitdia()
        {
            CadCommandSession session = Session(Blank());

            Run(session, "(progn (initdia) (command \"_.MTEXT\"))");
            Run(session, P(0, 0), P(100, 50));

            Assert.True(session.Prompt?.InPlace != null, session.Prompt?.Message ?? "no command");
        }
    }
}
