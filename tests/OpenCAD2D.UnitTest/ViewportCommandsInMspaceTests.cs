using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// MVIEW, VPORTS and -VPORTS worked through a viewport of a layout (MSPACE): AutoCAD 2021 says "Switching to Paper space.",
    /// asks MVIEW's prompt on the paper, and says "Switching to Model space." where it ends, into the same viewport (finding
    /// CMD-08, accoreconsole probe v2_vp). VPCLIP does not clip a viewport on a locked layer: it says "The object is on a locked
    /// layer." and asks again (finding CMD-17, the same probe).
    /// </summary>
    public class ViewportCommandsInMspaceTests
    {
        private const string MviewPrompt =
            "Specify corner of viewport or [ON/OFF/Fit/Shadeplot/Lock/NEw/NAmed/Object/Polygonal/Restore/LAyer/2/3/4] <Fit>:";

        /// <summary>A layout with a viewport 200 by 100 worked through, as MSPACE leaves it.</summary>
        private static CadDocument InsideAViewport(out CadCommandSession session, out string handle)
        {
            CadDocument document = Blank();
            session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            handle = All<DxfViewport>(document.CurrentSpace).Last().Handle;
            Assert.True(document.EnterViewport(handle));
            return document;
        }

        [Theory]
        [InlineData("MVIEW")]
        [InlineData("VPORTS")]
        [InlineData("-VPORTS")]
        public void InMspace_TheCommandWorksOnThePaper_AndGoesBackIntoTheViewport(string command)
        {
            CadDocument document = InsideAViewport(out CadCommandSession session, out string handle);
            int before = All<DxfViewport>(document.CurrentSpace).Count;

            Run(session, command);

            Assert.Contains("Switching to Paper space.", session.History);
            Assert.Equal(MviewPrompt, session.PromptText);
            Assert.Null(document.ActiveViewport);

            Run(session, P(10, 120), P(110, 190));

            Assert.False(session.IsRunning);
            Assert.Equal("Switching to Model space.", session.History.Last());
            Assert.Equal(before + 1, All<DxfViewport>(document.CurrentSpace).Count);
            Assert.Equal(handle, document.ActiveViewport.Handle);
        }

        [Theory]
        [InlineData("MVIEW")]
        [InlineData("VPORTS")]
        [InlineData("-VPORTS")]
        public void InMspace_EscAtTheirPrompt_StillGoesBackIntoTheViewport(string command)
        {
            CadDocument document = InsideAViewport(out CadCommandSession session, out string handle);

            Run(session, command, Esc);

            Assert.False(session.IsRunning);
            Assert.Equal("Switching to Model space.", session.History.Last());
            Assert.Equal(handle, document.ActiveViewport.Handle);
        }

        [Fact]
        public void OnTheModelTab_VportsStillAsksTheTiledViewportOptions_AndMviewIsRefused()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "-VPORTS");
            Assert.StartsWith("Enter an option", session.PromptText);
            Run(session, Esc, "MVIEW");

            Assert.Equal("** Command not allowed in Model Tab **", session.History.Last());
        }

        /// <summary>The viewport the layout holds, moved to a layer locked after it was made.</summary>
        private static CadDocument ALockedViewport(out CadCommandSession session, out string handle)
        {
            CadDocument document = Blank();
            session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            handle = All<DxfViewport>(document.CurrentSpace).Last().Handle;
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "VP_LOCK", IsLocked = true });
            Entity<DxfViewport>(document, handle).Layer = "VP_LOCK";
            return document;
        }

        [Fact]
        public void Vpclip_OfAViewportOnALockedLayer_SaysSo_AndAsksTheViewportAgain()
        {
            CadDocument document = ALockedViewport(out CadCommandSession session, out string handle);
            string before = document.Database.ToText();

            Run(session, "VPCLIP", new[] { handle });

            Assert.Contains("The object is on a locked layer.", session.History);
            Assert.Contains("No object found.", session.History);
            Assert.True(session.IsRunning);
            Assert.Equal("Select viewport to clip:", session.PromptText);

            Run(session, Esc);
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void Vpclip_OfAClippedViewportOnALockedLayer_DoesNotDeleteTheClip()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            string handle = All<DxfViewport>(document.CurrentSpace).Last().Handle;
            Run(session, "VPCLIP", new[] { handle }, Enter, P(30, 30), P(190, 30), P(110, 90), Enter);
            Assert.True(Entity<DxfViewport>(document, handle).NonRectClipOn);
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "VP_LOCK", IsLocked = true });
            Entity<DxfViewport>(document, handle).Layer = "VP_LOCK";

            Run(session, "VPCLIP", new[] { handle });
            Assert.Equal("Select viewport to clip:", session.PromptText);
            Run(session, Esc);

            Assert.True(Entity<DxfViewport>(document, handle).NonRectClipOn);
        }
    }
}
