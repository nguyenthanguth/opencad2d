using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The macros of a customization file that AutoCAD repeats ("*^C^C") or that hold a second $M= (M32).
    /// </summary>
    public sealed class CuixRepeatTests
    {
        [Fact]
        public void ASecondM_InTheMacro_IsWorkedOutWithTheFirst()
        {
            CadCommandSession session = Session(Blank());

            string macro = session.ExpandMacroConditions("^C^C$M=$(if,1,_LINE);0,0;$M=$(+,1,2),0;;");

            Assert.Equal("^C^C_LINE;0,0;3,0;;", macro);
        }

        private static int Circles(CadCommandSession session) =>
            session.Document.Database.ModelSpace.OfType<DxfCircle>().Count();

        [Fact]
        public void AMacroThatStartsWithAStar_RunsAgainWhenItsCommandEnds_UntilEsc()
        {
            CadCommandSession session = Session(Blank());
            session.RunMacro("*^C^C_CIRCLE;\\5;", "Probe", session.FeedTyped, mayRepeat: true);

            for (int i = 1; i <= 3; i++)
            {
                Assert.Equal("CIRCLE", session.Current.Name);
                session.Feed("0,0");
                Assert.Equal(i, Circles(session));
            }

            Assert.Equal("CIRCLE", session.Current.Name);
            session.Escape();
            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History, l => l.Contains("does not run"));
        }

        [Fact]
        public void AStarMacroWithNoBackslash_RunsAgainAfterEachAnswer()
        {
            CadCommandSession session = Session(Blank());
            session.RunMacro("*^C^C_CIRCLE", "Probe", session.FeedTyped, mayRepeat: true);
            session.Feed("0,0");
            session.Feed("5");

            Assert.Equal(1, Circles(session));
            Assert.Equal("CIRCLE", session.Current.Name);
            session.Escape();
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void AStarMacro_EndsWhereAnotherMacroAnswersItsCommand()
        {
            CadCommandSession session = Session(Blank());
            session.RunMacro("*^C^C_CIRCLE", "Probe", session.FeedTyped, mayRepeat: true);

            session.RunMacro("0,0;5", "Probe", session.FeedTyped, mayRepeat: true);

            Assert.Equal(1, Circles(session));
            Assert.False(session.IsRunning);

            // Nor after a later command of the user's.
            session.Feed("REGEN");
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void AStarMacro_ThatAsksNothing_RunsOnce()
        {
            CadCommandSession session = Session(Blank());

            session.RunMacro("*^C^C_CIRCLE;0,0;5", "Probe", session.FeedTyped, mayRepeat: true);

            Assert.Equal(1, Circles(session));
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void AStarMacro_EndsWhereAnotherMacroOrCommandTakesOver()
        {
            CadCommandSession session = Session(Blank());
            session.RunMacro("*^C^C_CIRCLE", "Probe", session.FeedTyped, mayRepeat: true);
            session.RunMacro("^C^C_LINE", "Probe", session.FeedTyped, mayRepeat: true);
            session.Feed("0,0");
            session.Feed("1,0");
            session.Feed("");

            Assert.False(session.IsRunning);
        }
    }
}
