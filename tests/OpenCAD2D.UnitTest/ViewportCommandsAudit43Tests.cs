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
    }
}
