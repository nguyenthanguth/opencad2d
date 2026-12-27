using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    public sealed partial class BlockAuthoringTests
    {
        [Fact]
        public void TheBaseOptionOfALinearParameter_MeasuresFromTheMidpoint()
        {
            CadDocument document = Panel(out string[] lines);
            CadCommandSession session = Start(document, "-BEDIT", "PANEL");

            Run(
                session,
                "BPARAMETER",
                "Linear",
                "Label",
                "Width",
                "Base",
                "Midpoint",
                P(0, 0),
                P(100, 0),
                P(50, -20),
                Enter
            );
            Run(session, "BACTION", "sTretch", P(50, 0), Enter, P(90, -10), P(110, 60), lines.Take(3).ToArray(), Enter);
            SaveAndClose(session);
            Property(document, "Width").Value = 140.0;

            Assert.Contains(session.History, l =>
                l.StartsWith("Enter base location [Startpoint/Midpoint] <Startpoint>")
            );
            var insert = All<DxfBlockReference>(document.ModelSpace).Single();
            var drawn = document.Database.BlockTable[insert.Name].OfType<DxfLine>();

            // 100 set to 140: the end moves 20 on, not 40.
            Assert.Equal(120.0, drawn.Max(l => System.Math.Max(l.StartPoint.X, l.EndPoint.X)), 6);
        }
    }
}
