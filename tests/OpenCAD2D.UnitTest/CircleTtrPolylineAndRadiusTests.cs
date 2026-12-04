using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// CIRCLE Ttr touches the sides of a polyline as it touches lines (a circle of radius 5 in the corner of a RECTANG 50 by
    /// 30 has its centre at 5, 5); the radius prompt has no base point, so a point there asks "Specify second point:" and the
    /// distance between the two is the radius; a radius of nought or less says "Value must be positive and nonzero." and asks
    /// again (finding CMD-20, accoreconsole probes v3_ttr and ttr0).
    /// </summary>
    public class CircleTtrPolylineAndRadiusTests
    {
        private static CadCommandSession TouchingTwoSidesOfARectangle(CadDocument document)
        {
            CadCommandSession session = Session(document);
            Run(session, "RECTANG", P(0, 0), P(50, 30));
            return Run(session, "CIRCLE", "T", P(25, 0), P(0, 15));
        }

        [Fact]
        public void Ttr_TouchesTwoSidesOfARectangle()
        {
            CadDocument document = Blank();
            CadCommandSession session = TouchingTwoSidesOfARectangle(document);
            Assert.StartsWith("Specify radius of circle", session.PromptText);

            Run(session, "5");

            DxfCircle circle = All<DxfCircle>(document.ModelSpace).Single();
            Near(new GeoPoint3(5, 5, 0), circle.Center, 1E-9);
            Assert.Equal(5.0, circle.Radius, 9);
        }

        [Fact]
        public void Ttr_TouchesAnArcSegmentOfAPolyline_AndALine()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // A half circle of radius 10 about the origin, over the top, and a line 20 above its top.
            Run(session, "PLINE", P(10, 0), "A", "CE", P(0, 0), P(-10, 0), Enter);
            Run(session, "LINE", P(-20, 20), P(30, 20), Enter);
            Run(session, "CIRCLE", "T", P(0, 10), P(0, 20), "5");

            DxfCircle circle = All<DxfCircle>(document.ModelSpace).Single();
            Near(new GeoPoint3(0, 15, 0), circle.Center, 1E-6);
            Assert.Equal(5.0, circle.Radius, 6);
        }

        [Fact]
        public void Ttr_APointAtTheRadiusPrompt_AsksTheSecondPoint_AndTheDistanceIsTheRadius()
        {
            CadDocument document = Blank();
            CadCommandSession session = TouchingTwoSidesOfARectangle(document);

            Run(session, P(10, 10));
            Assert.Equal(" Specify second point:", session.PromptText);
            Run(session, P(13, 14));

            // The two points are 5 apart, wherever the second tangent was picked.
            DxfCircle circle = All<DxfCircle>(document.ModelSpace).Single();
            Assert.Equal(5.0, circle.Radius, 9);
            Near(new GeoPoint3(5, 5, 0), circle.Center, 1E-9);
        }

        [Fact]
        public void Ttr_ARadiusOfNoughtOrLess_SaysSo_AndAsksTheRadiusAgain()
        {
            CadDocument document = Blank();
            CadCommandSession session = TouchingTwoSidesOfARectangle(document);

            Run(session, "0");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.True(session.IsRunning);
            Assert.StartsWith("Specify radius of circle", session.PromptText);

            Run(session, "-3");
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.True(session.IsRunning);

            Run(session, "5");
            Assert.Equal(5.0, All<DxfCircle>(document.ModelSpace).Single().Radius, 9);
        }

        [Fact]
        public void TanTanTan_TouchesThreeSidesOfARectangle()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "RECTANG", P(0, 0), P(50, 30));

            Run(session, "CIRCLE", "3P", "_tan", P(25, 0), "_tan", P(0, 15), "_tan", P(25, 30));

            DxfCircle circle = All<DxfCircle>(document.ModelSpace).Single();
            Near(new GeoPoint3(15, 15, 0), circle.Center, 1E-6);
            Assert.Equal(15.0, circle.Radius, 6);
        }

        [Fact]
        public void Ttr_TakesTheSideNearestThePick_WhereAnEarlierSegmentHasNoLength()
        {
            var database = new DxfDatabase("AC1027");

            // The first two vertices are one point, so the sides count from the second: (0, 0) to (50, 0) is segment 1, and the
            // corner at (50, 0) up to (50, 30) is segment 2.
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, P(0, 0), 0.0, 0.0, 0.0);
            polyline.AddVertexAt(1, P(0, 0), 0.0, 0.0, 0.0);
            polyline.AddVertexAt(2, P(50, 0), 0.0, 0.0, 0.0);
            polyline.AddVertexAt(3, P(50, 30), 0.0, 0.0, 0.0);
            database.ModelSpace.AppendEntity(polyline);
            CadDocument document = CadDocument.From(database, "gap.dxf");
            CadCommandSession session = Session(document);

            Run(session, "CIRCLE", "T", P(25, 0), P(50, 15), "5");

            DxfCircle circle = All<DxfCircle>(document.ModelSpace).Single();
            Near(new GeoPoint3(45, 5, 0), circle.Center, 1E-6);
            Assert.Equal(5.0, circle.Radius, 6);
        }

        private static CadDocument WithPolyline(params GeoPoint2[] vertices) => WithPolyline(false, vertices);

        private static CadDocument WithPolyline(bool closed, params GeoPoint2[] vertices)
        {
            var database = new DxfDatabase("AC1027");
            var polyline = new DxfPolyline();

            for (int i = 0; i < vertices.Length; i++)
            {
                polyline.AddVertexAt(i, vertices[i], 0.0, 0.0, 0.0);
            }

            polyline.Closed = closed;
            database.ModelSpace.AppendEntity(polyline);
            return CadDocument.From(database, "sides.dxf");
        }

        private static void AssertCircleInTheBottomRightCorner(CadDocument document)
        {
            DxfCircle circle = All<DxfCircle>(document.ModelSpace).Single();
            Near(new GeoPoint3(45, 5, 0), circle.Center, 1E-6);
            Assert.Equal(5.0, circle.Radius, 6);
        }

        [Theory]
        [InlineData(0.0, 0.0)]
        [InlineData(-0.3, 0.0)]
        public void Ttr_PickedAtAVertexGivenTwiceAtTheStart_TakesTheSideThatHasLength(double x, double y)
        {
            CadDocument document = WithPolyline(P(0, 0), P(0, 0), P(50, 0), P(50, 30));
            CadCommandSession session = Session(document);

            Run(session, "CIRCLE", "T", P(x, y), P(50, 15), "5");

            AssertCircleInTheBottomRightCorner(document);
        }

        [Theory]
        [InlineData(50.0, 0.0, 45.0)]
        [InlineData(50.4, -0.4, 55.0)]
        public void Ttr_PickedAtAVertexGivenTwiceInTheMiddle_TakesTheSideThatArrivesAtIt(
            double x,
            double y,
            double centreX
        )
        {
            CadDocument document = WithPolyline(P(0, 0), P(50, 0), P(50, 0), P(50, 30));
            CadCommandSession session = Session(document);

            // The bottom side and the right one, a circle of radius 5 between them: the one of the two nearest the pick.
            Run(session, "CIRCLE", "T", P(x, y), P(50, 15), "5");

            DxfCircle circle = All<DxfCircle>(document.ModelSpace).Single();
            Near(new GeoPoint3(centreX, 5, 0), circle.Center, 1E-6);
            Assert.Equal(5.0, circle.Radius, 6);
        }

        [Fact]
        public void Ttr_PickedAtACornerOfARectangle_TakesTheSideThatArrivesAtIt_AndAtTheFirstCornerTheOneThatLeaves()
        {
            // At (50, 0) the arriving side is the bottom one: with the left side it makes the circle about (5, 5).
            CadDocument document = WithPolyline(true, P(0, 0), P(50, 0), P(50, 30), P(0, 30));
            CadCommandSession session = Session(document);
            Run(session, "CIRCLE", "T", P(50, 0), P(0, 15), "5");
            Near(new GeoPoint3(5, 5, 0), All<DxfCircle>(document.ModelSpace).Single().Center, 1E-6);

            // At (0, 0) the leaving side is the bottom one, the first in order: with the right side the circle is about (45, 5).
            document = WithPolyline(true, P(0, 0), P(50, 0), P(50, 30), P(0, 30));
            session = Session(document);
            Run(session, "CIRCLE", "T", P(0, 0), P(50, 15), "5");
            AssertCircleInTheBottomRightCorner(document);
        }

        [Fact]
        public void Ttr_OnTwoLines_StillGivesTheCircleInTheirCorner()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(100, 0), Enter, "LINE", P(0, 0), P(0, 100), Enter);

            Run(session, "CIRCLE", "T", P(30, 0), P(0, 30), "15");

            DxfCircle circle = All<DxfCircle>(document.ModelSpace).Single();
            Near(new GeoPoint3(15, 15, 0), circle.Center, 1E-9);
        }
    }
}
