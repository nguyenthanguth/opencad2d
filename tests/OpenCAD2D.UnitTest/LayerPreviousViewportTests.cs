using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// LAYERP takes back what was done to the layers in a viewport too, as AutoCAD 2021 does: freezes and thaws of VPLAYER
    /// and of the layer manager's call, and overrides, one set at a time.
    /// </summary>
    public sealed class LayerPreviousViewportTests
    {
        private static (CadCommandSession Session, DxfViewport Viewport) Sheet()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-LAYER", "M", "L1", "M", "L2", "S", "0", Enter);
            Run(session, "TILEMODE", "0");
            Run(session, "MVIEW", P(0, 0), P(100, 100));
            DxfViewport viewport = CadViewportLayerEditor.LayoutViewports(document).Single();
            return (session, viewport);
        }

        private static string Frozen(DxfViewport viewport) =>
            string.Join(",", viewport.GetFrozenLayers().Select(l => l.Name).OrderBy(n => n));

        [Fact]
        public void VpFreezes_GoBackOneSetAtATime()
        {
            (CadCommandSession session, DxfViewport viewport) = Sheet();
            string[] on = { viewport.Handle };
            Assert.True(CadViewportLayerEditor.SetFrozen(session.Document, on, new[] { "L1" }, true).Succeeded);
            Assert.True(CadViewportLayerEditor.SetFrozen(session.Document, on, new[] { "L2" }, true).Succeeded);

            Run(session, "LAYERP");
            Assert.Equal("L1", Frozen(viewport));
            Run(session, "LAYERP");
            Assert.Equal("", Frozen(viewport));

            // Undo puts objects back anew: read the viewport again.
            Run(session, "U");
            Assert.Equal("L1", Frozen(CadViewportLayerEditor.LayoutViewports(session.Document).Single()));
            Run(session, "REDO");
            Assert.Equal("", Frozen(CadViewportLayerEditor.LayoutViewports(session.Document).Single()));
        }

        [Fact]
        public void VpFreezeOfVplayer_GoesBackFromTheModelTab()
        {
            (CadCommandSession session, DxfViewport viewport) = Sheet();
            Run(session, "MSPACE");
            Run(session, "VPLAYER", "F", "L1", "C", Enter);
            Assert.Equal("L1", Frozen(viewport));
            Run(session, "PSPACE");
            Run(session, "TILEMODE", "1");

            Run(session, "LAYERP");

            Assert.Equal("", Frozen(viewport));
        }

        [Fact]
        public void AnOverride_GoesBack_AndUndoBringsItAgain()
        {
            (CadCommandSession session, DxfViewport viewport) = Sheet();
            DxfLayerTableRecord layer = session.Document.Database.LayerTable["L1"];
            Assert.True(
                CadViewportLayerEditor
                    .SetColor(session.Document, viewport.Handle, "L1", DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1))
                    .Succeeded
            );

            Run(session, "LAYERP");
            Assert.False(layer.GetViewportOverrides(viewport).IsColorOverridden);
            Run(session, "U");
            Assert.True(
                session
                    .Document.Database.LayerTable["L1"]
                    .GetViewportOverrides(CadViewportLayerEditor.LayoutViewports(session.Document).Single())
                    .IsColorOverridden
            );
            Run(session, "REDO");
            Assert.False(
                session
                    .Document.Database.LayerTable["L1"]
                    .GetViewportOverrides(CadViewportLayerEditor.LayoutViewports(session.Document).Single())
                    .IsColorOverridden
            );
        }
    }
}
