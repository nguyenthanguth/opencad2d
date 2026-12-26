using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// VPLAYER's Current in paper space is the sheet's own viewport, as AutoCAD 2021 writes it (group 331 on viewport 1), and
    /// the paper's objects on a layer frozen there are not shown.
    /// </summary>
    public class PaperSpaceViewportLayerTests
    {
        [Fact]
        public void FreezeCurrentInPaperSpace_HidesThePapersObjects_UntilThawed()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-LAYER", "New", "A", Enter);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            Run(session, "CLAYER", "A");
            Run(session, "LINE", P(0, 0), P(100, 0), Enter);
            string line = All<DxfLine>(document.CurrentSpace).Single().Handle;
            bool Shown() => document.GetDisplay(document.CurrentSpace).Items.Any(i => i.Handle == line);
            Assert.True(Shown());

            Run(session, "VPLAYER", "Freeze", "A", "Current", Enter);

            DxfViewport sheet = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number == 1);
            Assert.Equal("A", Assert.Single(sheet.GetFrozenLayers()).Name);
            Assert.False(Shown());
            Assert.True(document.Undo());
            Assert.True(Shown());
            Assert.True(document.Redo());
            Assert.False(Shown());
            Run(session, "VPLAYER", "Thaw", "A", "Current", Enter);
            Assert.True(Shown());
        }
    }
}
