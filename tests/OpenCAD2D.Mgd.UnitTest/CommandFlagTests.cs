using System.Linq;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The flags and the groups of a tool's commands, held to what AutoCAD 2021 answered.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class CommandFlagTests
    {
        [Theory]
        [InlineData("M19MODAL", "modal Write False")]
        [InlineData("M19SESSION", "session NotLocked True")]
        [InlineData("M19XLOCK", "exclusive ExclusiveWrite False")]
        [InlineData("M19RLOCK", "read NotLocked False")]
        public void TheFlagsOfLocks_SayHowTheDrawingIsLocked(string command, string said)
        {
            Assert.Contains(said, Tool.Type(Tool.Session(), command));
        }

        [Fact]
        public void TheSpacesACommandIsKeptFrom_SayAutoCadsWords()
        {
            CadCommandSession session = Tool.Session();

            Assert.Contains("** Command not allowed in Model Tab **", Tool.Type(session, "M19TILE"));
            Assert.Contains("nopaper ran", Tool.Type(session, "M19NOPAPER"));
            Tool.Type(session, "TILEMODE", "0");
            Assert.Contains("tile ran", Tool.Type(session, "M19TILE"));
            Assert.Contains("** Command only valid in Model space **", Tool.Type(session, "M19NOPAPER"));
            Tool.AssertEnded(session);
        }

        [Fact]
        public void NoMultiple_RunsOnce_AndNoHistory_LeavesEnterTheCommandBefore()
        {
            CadCommandSession session = Tool.Session();

            string said = Tool.Type(session, "MULTIPLE", "M19ONCE", "a");
            Assert.Contains("once ran a", said);
            Assert.False(session.IsRunning, said);

            Tool.Type(session, "M19MODAL", "M19QUIET");
            Assert.Contains("modal Write", Tool.Type(session, ""));
            Tool.AssertEnded(session);
        }

        [Fact]
        public void Undefined_RunsByItsDotName_UntilRedefine()
        {
            CadCommandSession session = Tool.Session();

            Assert.Contains("Unknown command \"M19OFF\"", Tool.Type(session, "M19OFF"));
            Assert.Contains("off ran", Tool.Type(session, ".M19OFF"));
            Tool.Type(session, "REDEFINE", "M19OFF");
            Assert.Contains("off ran", Tool.Type(session, "M19OFF"));
            Tool.AssertEnded(session);
        }

        [Fact]
        public void NoUndoMarker_IsTakenBackWithTheCommandBefore()
        {
            CadCommandSession session = Tool.Session();
            Tool.Type(session, "LINE", "0,0", "1,1", "");
            Tool.Type(session, "LINE", "0,0", "2,1", "");

            Tool.Type(session, "M19NOMARK");
            Assert.Equal(3, session.Document.Database.ModelSpace.Count());
            Tool.Type(session, "U");
            Assert.Single(session.Document.Database.ModelSpace);
            Tool.Type(session, "REDO");
            Assert.Equal(3, session.Document.Database.ModelSpace.Count());
            Tool.AssertEnded(session);
        }

        [Fact]
        public void Redraw_KeepsWhatWasSelected()
        {
            CadCommandSession session = Tool.Session();
            Tool.Type(session, "LINE", "0,0", "1,1", "");
            string handle = session.Document.Database.ModelSpace.First().Handle;

            foreach ((string command, string said) in new[] { ("M19KEEP", "keep 1"), ("M19SHOWN", "shown 1") })
            {
                session.Document.Selection.Clear();
                session.Document.Selection.Add(new[] { handle });
                Assert.Contains(said, Tool.Type(session, command));
                Assert.Equal(1, session.Document.Selection.Count);
            }
        }

        [Fact]
        public void GroupDotName_ReachesEach_AndBareTheLater()
        {
            CadCommandSession session = Tool.Session();

            foreach (string typed in new[] { "M19GA.M19SAME", "_.m19ga.m19same", "._M19GA.M19SAME" })
            {
                Assert.Contains("first ran", Tool.Type(session, typed));
            }

            Assert.Contains("second ran", Tool.Type(session, "M19SAME"));
            Assert.Contains("second ran", Tool.Type(session, "M19GB.M19SAME"));
            Assert.Contains("second ran", Tool.Type(session, "(command \"M19GB.M19SAME\")"));
            Assert.Contains("Unknown command \"NOTHING\"", Tool.Type(session, "M19GA.NOTHING"));
            Assert.Contains("Unknown command \"M19SAME\"", Tool.Type(session, "NOGROUP.M19SAME"));
            Tool.AssertEnded(session);
        }

        [Fact]
        public void ANameOfTheApp_IsTheAppsUntilUndefine()
        {
            CadCommandSession session = Tool.Session();

            Assert.Contains("the tool's ellipse", Tool.Type(session, "M19GRP.ELLIPSE"));
            Assert.DoesNotContain("the tool's", Tool.Type(session, "ELLIPSE", Tool.Esc));
            Tool.Type(session, "UNDEFINE", "ELLIPSE");
            Assert.Contains("the tool's ellipse", Tool.Type(session, "ELLIPSE"));
            Assert.Contains("the tool's ellipse", Tool.Type(session, ""));
            Assert.DoesNotContain("the tool's", Tool.Type(session, ".ELLIPSE", Tool.Esc));
            Tool.Type(session, "REDEFINE", "ELLIPSE");
            Assert.DoesNotContain("the tool's", Tool.Type(session, "ELLIPSE", Tool.Esc));
            Tool.AssertEnded(session);
        }

        [Fact]
        public void UndefineOfAGroupedName_UndefinesTheName()
        {
            CadCommandSession session = Tool.Session();

            Tool.Type(session, "UNDEFINE", "M19GB.M19SAME");

            Assert.Contains("Unknown command \"M19SAME\"", Tool.Type(session, "M19SAME"));
            Assert.Contains("Unknown command \"M19SAME\"", Tool.Type(session, "M19GB.M19SAME"));
            Tool.Type(session, "REDEFINE", "M19SAME");
            Assert.Contains("second ran", Tool.Type(session, "M19SAME"));
        }
    }
}
