using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>FASTSEL and FSMODE, the Express Tools commands: the objects touching the one picked selected.</summary>
    public partial class ExpressToolsTests
    {
        private static DxfLine[] Chain(CadDocument document) =>
            new[]
            {
                Add(document, Line(0, 0, 100, 0)),
                Add(document, Line(100, 0, 100, 100)),
                Add(document, Line(100, 100, 200, 100)),
                Add(document, Line(0, 50, 50, 50)),
            };

        [Fact]
        public void FastSel_TakesWhatTouches_AndWithFsModeOnTheChain()
        {
            CadDocument document = Blank();
            DxfLine[] lines = Chain(document);
            CadCommandSession session = Session(document);

            Run(session, "FS");
            Assert.Contains("FSMODE = OFF", session.History);
            Assert.Equal("Select touching object:", session.PromptText);
            Run(session, P(10, 0));

            Assert.False(session.IsRunning);
            Assert.Contains("2 object(s) found.", session.History);
            Assert.Equal(
                new[] { lines[0].Handle, lines[1].Handle }.OrderBy(h => h),
                document.Selection.Handles.OrderBy(h => h)
            );

            document.Selection.Clear();
            Run(session, "FSMODE");
            Assert.Equal("FASTSEL chain selection [OFf/ON] <OFF>:", session.PromptText);
            Run(session, "ON", "FASTSEL", P(10, 0));
            Assert.Contains("3 object(s) found.", session.History);
            Assert.Equal(3, document.Selection.Handles.Count);
        }

        [Fact]
        public void FastSel_ReachesAcrossAGapUnderThePixel_AndEsc()
        {
            CadDocument document = Blank();
            DxfLine first = Add(document, Line(0, 0, 10, 0));
            Add(document, Line(10.2, 0, 20, 0));
            Add(document, Line(20.5, 0, 30, 0));
            Add(document, Line(0, 30, 10, 30));
            CadCommandSession session = Session(document);

            Run(session, "FASTSEL", P(5, 0));
            Assert.Contains("2 object(s) found.", session.History);
            Run(session, "FASTSEL", Esc);
            Assert.False(session.IsRunning);
        }
    }
}
