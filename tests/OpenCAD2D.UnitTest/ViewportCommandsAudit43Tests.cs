using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for fix3-audit43 viewport command findings (rows 1, 6, 9, 10, 13, 14, 16), verified against
    /// AutoCAD 2021's accoreconsole.
    /// </summary>
    public sealed class ViewportCommandsAudit43Tests
    {
        [Fact]
        public void Row14_FirstMspace_OnLayoutWithMultipleViewports_EntersTheNewestViewport()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(100, 80), Enter);
            document.CurrentSpace = document.Spaces[1];

            Run(session, "MVIEW", P(0, 0), P(40, 30));
            string first = All<DxfViewport>(document.CurrentSpace).Last(v => v.Number != 1).Handle;
            Run(session, "MVIEW", P(50, 0), P(90, 30));
            string second = All<DxfViewport>(document.CurrentSpace).Last(v => v.Number != 1).Handle;
            Assert.NotEqual(first, second);

            Run(session, "MSPACE");

            Assert.NotNull(document.ActiveViewport);
            Assert.Equal(second, document.ActiveViewport.Handle);

            // Turning the newest viewport off makes MSPACE fall back to the newest enterable one.
            Run(session, "PSPACE");
            Entity<DxfViewport>(document, second).On = false;
            Run(session, "MSPACE");
            Assert.NotNull(document.ActiveViewport);
            Assert.Equal(first, document.ActiveViewport.Handle);
        }

        [Fact]
        public void Row13_Vpclip_OffersDeleteInPromptOnlyWhenViewportIsClipped()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MVIEW", P(10, 10), P(210, 110));
            string vp = All<DxfViewport>(document.CurrentSpace).Last(v => v.Number != 1).Handle;

            // Unclipped viewport hides Delete from the prompt.
            Run(session, "VPCLIP", new[] { vp });
            Assert.Equal("Select clipping object or [Polygonal] <Polygonal>:", session.PromptText);
            Run(session, Enter, P(30, 30), P(190, 30), P(110, 90), Enter);
            Assert.True(Entity<DxfViewport>(document, vp).NonRectClipOn);

            // Clipped viewport shows Delete in the prompt.
            Run(session, "VPCLIP", new[] { vp });
            Assert.Equal("Select clipping object or [Polygonal/Delete] <Polygonal>:", session.PromptText);
            Run(session, "D");
            Assert.False(session.IsRunning);
            Assert.False(Entity<DxfViewport>(document, vp).NonRectClipOn);
        }

        [Fact]
        public void Row16_Vpscale_ReportsScaleAndEndsWithoutAskingForANewScale()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "REC", P(0, 0), P(2000, 1000));
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MVIEW", P(10, 10), P(210, 110));
            string vp = All<DxfViewport>(document.CurrentSpace).Last(v => v.Number != 1).Handle;

            Run(session, "VPSCALE", new[] { vp });

            Assert.False(session.IsRunning);
            Assert.Contains("PS:MS == 1:10", session.History);
            Assert.Contains("Viewport Scale Factor = 0.1000", session.History);
        }
    }
}
