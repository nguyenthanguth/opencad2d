using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>BREAKLINE, the Express Tools command: a line with a break symbol in it.</summary>
    public partial class ExpressToolsTests
    {
        [Fact]
        public void BreakLine_DrawsOnePolylineWithTheSymbolAtTheMiddle()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "BREAKLINE", "Size", "10", "Extension", "2");
            Assert.Equal("Specify first point for breakline or [Block/Size/Extension]:", session.PromptText);
            Run(session, "0,0");
            Assert.Equal("Specify second point for breakline:", session.PromptText);
            Run(session, "5,0");
            Assert.Contains("*Invalid* Points are too close together to insert break symbol.", session.History);
            Run(session, "100,0");
            Assert.Equal("Specify location for break symbol <Midpoint>:", session.PromptText);
            Run(session, Enter);

            Assert.False(session.IsRunning);
            DxfPolyline line = All<DxfPolyline>(document.ModelSpace).Single();
            double scale = document.Database.Dimscale > 0 ? document.Database.Dimscale : 1;
            Assert.Equal(1.0, scale);
            double[] xs = Enumerable.Range(0, line.NumberOfVertices).Select(i => line.GetPoint2dAt(i).X).ToArray();
            Assert.Equal(new[] { -2.0, 45.0, 48.0, 52.0, 55.0, 102.0 }, xs.Select(x => System.Math.Round(x, 9)));
            Assert.Equal(7.5, line.GetPoint2dAt(2).Y, 9);
            Assert.Equal("Continuous", line.Linetype);
            Assert.Equal("BREAKLINE", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Empty(All<DxfPolyline>(document.ModelSpace));
        }

        [Fact]
        public void BreakLine_PutsTheSymbolAtThePickProjected_AndRefusesOneOffTheSegment()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "BREAKLINE", "S", "10", "E", "0", "0,0", "0,100", "5,200");
            Assert.Contains("*Invalid* Point is not on the segment formed by points one and two.", session.History);
            Run(session, "7,30");

            DxfPolyline line = All<DxfPolyline>(document.ModelSpace).Single();
            Near(new GeoPoint3(0, 25, 0), new GeoPoint3(line.GetPoint2dAt(1).X, line.GetPoint2dAt(1).Y, 0));
            Run(session, "(command \"BREAKLINE\" \"0,0\" \"50,0\" \"\")");
            Assert.Equal(2, All<DxfPolyline>(document.ModelSpace).Count);
            Run(session, "BREAKLINE", "0,0", Esc);
            Assert.False(session.IsRunning);
            AssertReopens(document);
        }
    }
}
