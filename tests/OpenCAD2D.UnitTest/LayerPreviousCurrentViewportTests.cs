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

        private static bool Coloured(CadCommandSession session, string viewport) =>
            session
                .Document.Database.LayerTable["L1"]
                .GetViewportOverrides((DxfViewport)session.Document.FindEntity(viewport))
                .IsColorOverridden;

        [Theory]
        // VPLAYER Color from paper space, of the first viewport selected or of all, and from the first one's model space, of
        // itself, the other selected, all and all but itself: which of the two viewports LAYERP leaves coloured.
        [InlineData(false, "S0", false, false)]
        [InlineData(false, "All", false, false)]
        [InlineData(true, "S0", false, false)]
        [InlineData(true, "S1", false, true)]
        [InlineData(true, "All", false, true)]
        [InlineData(true, "X", false, true)]
        public void AColourOverride_GoesBackWhereAutoCADTakesItBack(bool inside, string where, bool first, bool second)
        {
            (CadCommandSession session, string[] v) = Sheet();

            if (inside)
            {
                Run(session, "MSPACE");
            }

            string current = session.Document.ActiveViewport?.Handle ?? v[0];
            string other = v.Single(h => h != current);
            var input = new System.Collections.Generic.List<object> { "VPLAYER", "C", "5", "L1" };

            if (where[0] == 'S')
            {
                input.AddRange(new object[] { "S", new[] { where == "S0" ? current : other }, Enter, Enter });
            }
            else
            {
                input.AddRange(new object[] { where == "All" ? "A" : "X", Enter });
            }

            Run(session, input.ToArray());
            Assert.True(Coloured(session, current) || Coloured(session, other));

            Run(session, "LAYERP");

            Assert.Equal(first, Coloured(session, current));
            Assert.Equal(second, Coloured(session, other));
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
