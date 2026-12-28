using System;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A modify or style command that changes nothing still makes one undo step, which U names, as AutoCAD 2021 (accoreconsole:
    /// MOVE by 0,0, SCALE 1, ROTATE 0, CHPROP to the colour held, -LAYER Set current): the change before it is taken back by the
    /// second U only. Typed as a form, the step is written "(Lisp Expression) GROUP" (c41, its console). MATCHPROP and TEXTEDIT,
    /// which the console cannot run, follow the same rule.
    /// </summary>
    public class UnchangedCommandUndoStepTests
    {
        [Theory]
        [InlineData("MOVE", "(command \"_.MOVE\" (handent \"A1\") \"\" \"0,0\" \"0,0\")")]
        [InlineData("SCALE", "(command \"_.SCALE\" (handent \"A1\") \"\" \"0,0\" \"1\")")]
        [InlineData("ROTATE", "(command \"_.ROTATE\" (handent \"A1\") \"\" \"0,0\" \"0\")")]
        [InlineData("CHPROP", "(command \"_.CHPROP\" (handent \"A1\") \"\" \"_C\" \"BYLAYER\" \"\")")]
        [InlineData("MATCHPROP", "(command \"_.MATCHPROP\" (handent \"A2\") (handent \"A3\") \"\")")]
        [InlineData("-LAYER", "(command \"_.-LAYER\" \"_S\" \"0\" \"\")")]
        public void U_NamesTheCommandThatChangedNothing(string name, string form)
        {
            CadCommandSession session = Session(Plan());
            Run(session, "LINE", P(0, 20), P(10, 20), Enter);
            int before = session.Document.ModelSpace.Block.Count();

            session.Feed(form);
            Assert.False(session.IsRunning, name + "\n" + string.Join("\n", session.History));
            session.Feed("U");

            Assert.EndsWith("(Lisp Expression) GROUP", session.History.Last().Trim(), StringComparison.Ordinal);
            Assert.Equal(before, session.Document.ModelSpace.Block.Count());
        }

        [Fact]
        public void TextEditWithTheWordsHeld_TypedAtTheCommandLine_MakesOneStep()
        {
            CadCommandSession session = Session(Plan());
            Run(session, "LINE", P(0, 20), P(10, 20), Enter);
            int before = session.Document.ModelSpace.Block.Count();

            Run(session, "TEXTEDIT", "A6", "NOTE", Enter);
            Assert.False(session.IsRunning, string.Join("\n", session.History));
            session.Feed("U");

            Assert.EndsWith("TEXTEDIT", session.History.Last().Trim(), StringComparison.Ordinal);
            Assert.Equal(before, session.Document.ModelSpace.Block.Count());
        }
    }
}
