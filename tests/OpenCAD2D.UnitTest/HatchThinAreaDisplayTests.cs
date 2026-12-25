using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A hatch over a long thin area is drawn by its lines: the count of them is judged by how far the area reaches across and
    /// along each line of the pattern, not by its diagonal both ways.
    /// </summary>
    public class HatchThinAreaDisplayTests
    {
        private static DisplaySegments2 Drawn(string width, string height, string scale)
        {
            CadCommandSession session = Session(Blank());
            Run(session, "RECTANG", "0,0", width + "," + height);
            string middle = "100,50";
            Run(session, "-HATCH", "P", "AR-CONC", scale, "0", middle, Enter);
            Assert.Single(session.Document.ModelSpace.Block.OfType<GeometryHelper.Dxf.DxfHatch>());
            DisplayList2 list = session.Document.GetDisplay(session.Document.ModelSpace);
            return list.Items.OfType<DisplaySegments2>().SingleOrDefault();
        }

        [Fact]
        public void ABandOfThirtyMetresByFifteenCentimetresIsDrawnByItsLines()
        {
            DisplaySegments2 lines = Drawn("30000", "150", "1");

            Assert.NotNull(lines);
            Assert.True(lines.Count > 50000, lines.Count.ToString());
        }

        [Fact]
        public void APatternPastTheLimitIsStillDrawnSolid() => Assert.Null(Drawn("30000", "30000", "0.1"));
    }
}
