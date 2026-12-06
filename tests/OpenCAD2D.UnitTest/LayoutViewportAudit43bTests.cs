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
    }
}
