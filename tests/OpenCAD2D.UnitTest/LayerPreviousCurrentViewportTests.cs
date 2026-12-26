using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// LAYERP takes back the freezes and thaws of VPLAYER only in the viewport that was current when they were made, as
    /// AutoCAD 2021 does (probes lp2 and lp3 of C11's review): that of a viewport selected from paper space leaves no previous
    /// layer status, and of All viewports from a viewport's model space only that viewport goes back.
    /// </summary>
    public sealed class LayerPreviousCurrentViewportTests
    {
        private static (CadCommandSession Session, string[] Viewports) Sheet()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-LAYER", "M", "L1", "S", "0", Enter);
            Run(session, "TILEMODE", "0");
            Run(session, "MVIEW", P(0, 0), P(100, 100));
            Run(session, "MVIEW", P(120, 0), P(220, 100));
            string[] viewports = CadViewportLayerEditor.LayoutViewports(document).Select(v => v.Handle).ToArray();
            return (session, viewports);
        }

        private static bool Frozen(CadCommandSession session, string viewport) =>
            ((DxfViewport)session.Document.FindEntity(viewport)).GetFrozenLayers().Any(l => l.Name == "L1");

        [Fact]
        public void AFreezeInASelectedViewportFromPaperSpace_IsNoPreviousLayerStatus()
        {
            (CadCommandSession session, string[] v) = Sheet();
            Run(session, "VPLAYER", "F", "L1", "S", new[] { v[0] }, Enter, Enter);
            Assert.True(Frozen(session, v[0]));

            Run(session, "LAYERP");

            Assert.Equal("*No previous layer status*", session.History.Last());
            Assert.True(Frozen(session, v[0]));
        }

        [Fact]
        public void AFreezeInAllViewportsFromAViewport_GoesBackInThatViewportAlone()
        {
            (CadCommandSession session, string[] v) = Sheet();
            Run(session, "MSPACE");
            string current = session.Document.ActiveViewport.Handle;
            string other = v.Single(h => h != current);
            Run(session, "VPLAYER", "F", "L1", "A", Enter);
            Assert.True(Frozen(session, current));
            Assert.True(Frozen(session, other));

            Run(session, "LAYERP");

            Assert.False(Frozen(session, current));
            Assert.True(Frozen(session, other));
        }

        [Fact]
        public void AFreezeInTheViewportThen_GoesBackFromAnotherViewport()
        {
            (CadCommandSession session, string[] v) = Sheet();
            Run(session, "MSPACE");
            string first = session.Document.ActiveViewport.Handle;
            Run(session, "VPLAYER", "F", "L1", "C", Enter);
            Run(session, "PSPACE", "MSPACE");
            Run(
                session,
                "CVPORT",
                (session.Document.FindEntity(v.Single(h => h != first)) as DxfViewport).Number.ToString()
            );

            Run(session, "LAYERP");

            Assert.False(Frozen(session, first));
        }
    }
}
