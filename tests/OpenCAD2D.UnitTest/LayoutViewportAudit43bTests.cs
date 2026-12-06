using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Layout and viewport parity with AutoCAD 2021 (audit43 package lay43b): PSLTSCALE, VPLAYER, MAXACTVP,
    /// LAYOUTREGENCTL, CVPORT, -PAGESETUP/-PLOT, TILEMODE, CHSPACE, and prompts/messages.
    /// </summary>
    public class LayoutViewportAudit43bTests
    {
        [Fact]
        public void Vplayer_Newfrz_SetsViewportVisibilityDefault_FreezesInFutureViewports_AndSurvivesReset()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(110, 90));
            string vp1 = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number != 1).Handle;

            Run(session, "VPLAYER", "N", "LNewFrz", Enter);

            DxfLayerTableRecord layer = document.Database.LayerTable["LNewFrz"];
            Assert.True(layer.ViewportVisibilityDefault);
            Assert.True(Entity<DxfViewport>(document, vp1).IsLayerFrozenInViewport(layer));

            Run(session, "MV", P(120, 10), P(220, 90));
            string vp2 = All<DxfViewport>(document.CurrentSpace)
                .Where(v => v.Number != 1 && v.Handle != vp1)
                .Single()
                .Handle;
            Assert.True(Entity<DxfViewport>(document, vp2).IsLayerFrozenInViewport(layer));

            Run(session, "VPLAYER", "R", "*", "A", Enter);
            Assert.True(Entity<DxfViewport>(document, vp1).IsLayerFrozenInViewport(layer));
            Assert.True(Entity<DxfViewport>(document, vp2).IsLayerFrozenInViewport(layer));
        }

        [Fact]
        public void Vplayer_AllAndExceptCurrent_AffectViewportsAcrossAllLayouts()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Assert.True(CadLayerEditor.Add(document, "L1").Succeeded);
            Assert.True(CadLayerEditor.Add(document, "L2").Succeeded);

            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(110, 90));
            Run(session, "MV", P(120, 10), P(220, 90));
            var l1Vps = All<DxfViewport>(document.CurrentSpace).Where(v => v.Number != 1).ToList();
            string vp1 = l1Vps[0].Handle;
            string vp2 = l1Vps[1].Handle;

            Run(session, "LAYOUT", "N", "Zeta");
            document.CurrentSpace = document.Spaces.Single(s => s.Name == "Zeta");
            Run(session, "MV", P(10, 10), P(110, 90));
            string zetaVp = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number != 1).Handle;

            document.CurrentSpace = document.Spaces[1];
            Assert.True(document.EnterViewport(vp1));

            // All freezes L1 in Layout1's viewports AND Zeta's viewport.
            Run(session, "VPLAYER", "F", "L1", "A", Enter);
            DxfLayerTableRecord l1 = document.Database.LayerTable["L1"];
            Assert.True(Entity<DxfViewport>(document, vp1).IsLayerFrozenInViewport(l1));
            Assert.True(Entity<DxfViewport>(document, vp2).IsLayerFrozenInViewport(l1));
            Assert.True(Entity<DxfViewport>(document, zetaVp).IsLayerFrozenInViewport(l1));

            // eXcept current freezes L2 in vp2 and Zeta's viewport, leaving current vp1 thawed.
            Run(session, "VPLAYER", "F", "L2", "X", Enter);
            DxfLayerTableRecord l2 = document.Database.LayerTable["L2"];
            Assert.False(Entity<DxfViewport>(document, vp1).IsLayerFrozenInViewport(l2));
            Assert.True(Entity<DxfViewport>(document, vp2).IsLayerFrozenInViewport(l2));
            Assert.True(Entity<DxfViewport>(document, zetaVp).IsLayerFrozenInViewport(l2));
        }

        [Fact]
        public void Vplayer_SelectAndQueryInMspace_TemporarilySwitchToPaperSpaceAndBack()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Assert.True(CadLayerEditor.Add(document, "L1").Succeeded);

            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(110, 90));
            string vp1 = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number != 1).Handle;
            Assert.True(document.EnterViewport(vp1));

            // Select in MSPACE switches to Paper space so picking the viewport frame on paper works.
            Run(session, "VPLAYER", "F", "L1", "S");
            Assert.Null(document.ActiveViewport);
            Assert.Contains("Switching to Paper space.", session.History);
            Run(session, P(10, 10), Enter);
            Assert.Equal(vp1, document.ActiveViewport?.Handle);
            Assert.Contains("Switching to Model space.", session.History);
            Assert.True(Entity<DxfViewport>(document, vp1).IsLayerFrozenInViewport(document.Database.LayerTable["L1"]));

            // ? in MSPACE switches to Paper space, prompts Select a viewport:, and switches back.
            int mark = session.History.Count;
            Run(session, "?");
            Assert.Null(document.ActiveViewport);
            Assert.Equal("Select a viewport:", session.PromptText);
            Assert.Contains("Switching to Paper space.", session.History.Skip(mark));
            Run(session, P(10, 10), Enter);
            Assert.Equal(vp1, document.ActiveViewport?.Handle);
            Assert.Contains("Switching to Model space.", session.History.Skip(mark));
            Assert.Contains(
                "Layers currently frozen in viewport " + Entity<DxfViewport>(document, vp1).Number + ":",
                session.History.Skip(mark)
            );
        }
    }
}
