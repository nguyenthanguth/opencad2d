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

        [Fact]
        public void Row9_Vpmax_WithZeroViewportsPrintsMessageAndEnds_AndWithOneViewportMaximizesDirectly()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "REC", P(0, 0), P(2000, 1000));
            document.CurrentSpace = document.Spaces[1];
            var view = new CadView(1000, 600);
            view.ZoomTo(new DisplayBox(0, 0, 400, 240), 0.0);
            session.View = view;

            // 0 viewports: AutoCAD 2021 prints "No viewports available to maximize." and exits immediately.
            Run(session, "VPMAX");
            Assert.False(session.IsRunning);
            Assert.Equal("No viewports available to maximize.", session.History.Last());
            Assert.False(document.IsViewportMaximized);

            // 1 viewport (ON): AutoCAD 2021 maximizes it directly without prompting.
            Run(session, "MVIEW", P(10, 10), P(210, 110));
            string only = All<DxfViewport>(document.CurrentSpace).Last(v => v.Number != 1).Handle;

            Run(session, "VPMAX");
            Assert.False(session.IsRunning);
            Assert.True(document.IsViewportMaximized);
            Assert.Equal(only, document.MaximizedViewportHandle);
            Assert.Equal(only, document.ActiveViewport?.Handle);

            // Restore, add a second viewport (with one OFF and one ON): AutoCAD 2021 prompts to select a viewport.
            Run(session, "VPMIN");
            Entity<DxfViewport>(document, only).On = false;
            Run(session, "MVIEW", P(230, 10), P(330, 110));
            string second = All<DxfViewport>(document.CurrentSpace).Last(v => v.Number != 1).Handle;

            Run(session, "VPMAX");
            Assert.True(session.IsRunning);
            Assert.Equal("Select a viewport to maximize:", session.PromptText);
            Run(session, (object)new[] { second });
            Assert.False(session.IsRunning);
            Assert.Equal(second, document.MaximizedViewportHandle);
        }

        [Fact]
        public void Row10_ZoomNxp_WorksInModelSpacePaperSpaceAndLockedViewportWithSpaceMessages()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "REC", P(0, 0), P(2000, 1000));

            // 1) Model space: ZOOM 2XP and ZOOM S 0.5XP scale the current view like nX.
            var modelView = new CadView(1000, 500);
            modelView.ZoomToHeight(1000, 500, 1000);
            session.View = modelView;
            double startModelPpu = modelView.PixelsPerUnit;

            Run(session, "ZOOM", "2XP");
            Assert.False(session.IsRunning);
            Assert.Equal(2.0 * startModelPpu, modelView.PixelsPerUnit, 9);

            Run(session, "ZOOM", "S", "0.5XP");
            Assert.False(session.IsRunning);
            Assert.Equal(startModelPpu, modelView.PixelsPerUnit, 9);

            // 2) Paper space: ZOOM 2XP and ZOOM S 0.5XP scale the paper view like nX.
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MVIEW", P(10, 10), P(210, 110));
            string vp = All<DxfViewport>(document.CurrentSpace).Last(v => v.Number != 1).Handle;
            var paperView = new CadView(800, 600);
            paperView.ZoomTo(new DisplayBox(0, 0, 420, 297));
            session.View = paperView;
            double startPaperPpu = paperView.PixelsPerUnit;

            Run(session, "ZOOM", "2XP");
            Assert.False(session.IsRunning);
            Assert.Equal(2.0 * startPaperPpu, paperView.PixelsPerUnit, 9);

            Run(session, "ZOOM", "S", "0.5XP");
            Assert.False(session.IsRunning);
            Assert.Equal(startPaperPpu, paperView.PixelsPerUnit, 9);

            // 3) Locked viewport in MSPACE: prints AutoCAD's space-switch messages, keeps viewport ViewHeight, scales paper.
            Entity<DxfViewport>(document, vp).Locked = true;
            double vpHeightBefore = Entity<DxfViewport>(document, vp).ViewHeight;
            Assert.True(document.EnterViewport(vp));

            int historyBefore = session.History.Count;
            Run(session, "ZOOM", "2XP");
            Assert.False(session.IsRunning);
            Assert.Equal(vpHeightBefore, Entity<DxfViewport>(document, vp).ViewHeight, 9);
            Assert.Equal(2.0 * startPaperPpu, paperView.PixelsPerUnit, 9);
            Assert.Equal(vp, document.ActiveViewport?.Handle);
            string[] added = session.History.Skip(historyBefore).ToArray();
            Assert.Contains("Viewport is view-locked. Switching to Paper space.", added);
            Assert.Equal("Switching back to Model space.", added.Last());

            // ZOOM S 0.5XP in a locked viewport also switches to paper space and back.
            historyBefore = session.History.Count;
            Run(session, "ZOOM", "S", "0.5XP");
            Assert.False(session.IsRunning);
            Assert.Equal(vpHeightBefore, Entity<DxfViewport>(document, vp).ViewHeight, 9);
            Assert.Equal(startPaperPpu, paperView.PixelsPerUnit, 9);
            Assert.Equal(vp, document.ActiveViewport?.Handle);
            added = session.History.Skip(historyBefore).ToArray();
            Assert.Contains("Viewport is view-locked. Switching to Paper space.", added);
            Assert.Equal("Switching back to Model space.", added.Last());
        }
    }
}
