using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// -PURGE takes a circle of blocks and styles that nothing outside it uses, as AutoCAD 2021 (accoreconsole): the dimension
    /// style D1 with the arrow block A, whose definition holds an INSERT of B, which holds a dimension in D1.
    /// </summary>
    public partial class PurgeCircleTests
    {
        private const string Circle =
            "(progn (entmake '((0 . \"BLOCK\") (2 . \"A\") (70 . 0) (10 0.0 0.0 0.0)))"
            + " (entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 -1.0 0.0 0.0))) (entmake '((0 . \"ENDBLK\")))"
            + " (command \"_.-DIMSTYLE\" \"_S\" \"D1\") (command \"_.DIMLINEAR\" \"0,0\" \"10,0\" \"5,5\")"
            + " (command \"_.-BLOCK\" \"B\" \"0,0\" (entlast) \"\") (command \"_.-DIMSTYLE\" \"_R\" \"Standard\")"
            + " (command \"_.-INSERT\" \"B\" \"0,0\" \"1\" \"1\" \"0\")"
            + " (command \"_.-BLOCK\" \"A\" \"_Y\" \"0,0\" (entlast) \"\") (command \"_.-DIMSTYLE\" \"_R\" \"D1\")"
            + " (setvar \"DIMBLK\" \"A\") (command \"_.-DIMSTYLE\" \"_S\" \"D1\" \"Y\") (setvar \"DIMBLK\" \".\")"
            + " (command \"_.-DIMSTYLE\" \"_R\" \"Standard\"))";

        private const string Held =
            "(list (if (tblsearch \"BLOCK\" \"A\") 1 0) (if (tblsearch \"BLOCK\" \"B\") 1 0)"
            + " (if (tblsearch \"DIMSTYLE\" \"D1\") 1 0))";

        [Fact]
        public void TheWholeCircleGoes()
        {
            CadCommandSession session = Session(Blank());
            session.Feed(Circle);
            session.Feed(Held);
            Assert.Equal("(1 1 1)", session.History[session.History.Count - 1]);

            session.Feed("(command \"_.-PURGE\" \"_A\" \"*\" \"_N\")");
            session.Feed(Held);

            Assert.Equal("(0 0 0)", session.History[session.History.Count - 1]);
        }

        // AutoCAD 2021: -PURGE Blocks or Dimstyles alone, and -PURGE All that verifies each name, ask nothing of a circle.
        [Theory]
        [InlineData("(command \"_.-PURGE\" \"_B\" \"*\" \"_N\")")]
        [InlineData("(command \"_.-PURGE\" \"_D\" \"*\" \"_N\")")]
        [InlineData("(command \"_.-PURGE\" \"_A\" \"*\" \"_Y\")")]
        public void OneKindOrVerifyingKeepsTheCircle(string purge)
        {
            CadCommandSession session = Session(Blank());
            session.Feed(Circle);

            session.Feed(purge);

            // Verifying asks about the other things nothing uses, none of them of the circle: left there.
            session.Escape();
            session.Feed(Held);

            Assert.Equal("(1 1 1)", session.History[session.History.Count - 1]);
        }

        [Fact]
        public void OneUndoBringsTheCircleBack()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Feed(Circle);
            string before = document.Database.ToText();

            session.Feed("(command \"_.-PURGE\" \"_A\" \"*\" \"_N\")");
            string after = document.Database.ToText();
            session.Feed("(command \"_.U\")");

            Assert.Equal(before, document.Database.ToText());
            Assert.True(document.Redo());
            Assert.Equal(after, document.Database.ToText());
            AssertReopens(document);
        }

        [Fact]
        public void PurgeAllOfTheObjectModelTakesTheCircle()
        {
            CadCommandSession session = Session(Blank());
            session.Feed(Circle);

            session.Feed("(progn (vl-load-com) (vla-PurgeAll (vla-get-ActiveDocument (vlax-get-acad-object))))");
            session.Feed(Held);

            Assert.Equal("(0 0 0)", session.History[session.History.Count - 1]);
        }
    }
}
