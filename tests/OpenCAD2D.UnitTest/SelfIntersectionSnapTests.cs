using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// INT and APP typed where a polyline crosses itself, as AutoCAD 2021 takes them by accoreconsole: the bowtie (0, 0),
    /// (10, 10), (10, 0), (0, 10) gives (5, 5) at once.
    /// </summary>
    public class SelfIntersectionSnapTests
    {
        [Theory]
        [InlineData(CadSnapModes.Intersection)]
        [InlineData(CadSnapModes.ApparentIntersection)]
        public void TypedAtTheCrossingOfOnePolyline_TakesIt(CadSnapModes mode)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "PLINE", "0,0", "10,10", "10,0", "0,10", Enter);
            session.SnapAperture = 1.0;
            Run(session, "LINE");
            session.SnapOverride = mode;

            Run(session, "5.2,5.1", "20,20", Enter);

            DxfLine line = All<DxfLine>(session.Document.ModelSpace).Single();
            Assert.Equal(5, line.StartPoint.X, 9);
            Assert.Equal(5, line.StartPoint.Y, 9);
        }

        [Theory]
        // A vertex between two sides is an intersection of them, as AutoCAD 2021 takes it; an end and a point of one side are not.
        [InlineData("10,10", true)]
        [InlineData("0,0", false)]
        [InlineData("2.5,2.5", false)]
        public void TypedOnOnePolyline_TakesAVertexBetweenTwoSides_AndAsksForASecondObjectElsewhere(
            string at,
            bool taken
        )
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "PLINE", "0,0", "10,10", "10,0", "0,10", Enter);
            session.SnapAperture = 1.0;
            Run(session, "LINE");
            session.SnapOverride = CadSnapModes.Intersection;

            Run(session, at);

            Assert.Equal(taken ? "Specify next point or [Undo]:" : " and", session.PromptText);
        }
    }
}
