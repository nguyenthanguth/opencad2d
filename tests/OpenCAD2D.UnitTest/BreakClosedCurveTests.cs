using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// BREAK of a closed object, each case measured in AutoCAD 2021 (accoreconsole, 2026-12-14): a closed polyline or spline
    /// loses the stretch between the two points taken in the order of the object's own parameter (the stretch that does not
    /// run through its start vertex), whichever point is picked first; a circle or an ellipse loses the arc counter-clockwise
    /// from the first point to the second.
    /// </summary>
    public sealed class BreakClosedCurveTests
    {
        private static readonly GeoVector3 Up = GeoVector3.ZAxis;

        private static CadDocument Drawing(params DxfEntity[] entities)
        {
            var database = new DxfDatabase("AC1027");

            foreach (DxfEntity entity in entities)
            {
                database.ModelSpace.AppendEntity(entity);
            }

            return CadDocument.From(database, "break-closed.dxf");
        }

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        // A rectangle 1000 by 500 from (0,0), counter-clockwise, vertex 0 at the origin.
        private static DxfPolyline Rectangle()
        {
            var poly = new DxfPolyline { Closed = true };
            poly.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            poly.AddVertexAt(1, new GeoPoint2(1000, 0), 0.0, 0.0, 0.0);
            poly.AddVertexAt(2, new GeoPoint2(1000, 500), 0.0, 0.0, 0.0);
            poly.AddVertexAt(3, new GeoPoint2(0, 500), 0.0, 0.0, 0.0);
            return poly;
        }

        // The same rectangle drawn clockwise.
        private static DxfPolyline ClockwiseRectangle()
        {
            var poly = new DxfPolyline { Closed = true };
            poly.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            poly.AddVertexAt(1, new GeoPoint2(0, 500), 0.0, 0.0, 0.0);
            poly.AddVertexAt(2, new GeoPoint2(1000, 500), 0.0, 0.0, 0.0);
            poly.AddVertexAt(3, new GeoPoint2(1000, 0), 0.0, 0.0, 0.0);
            return poly;
        }

        private static void Vertices(DxfPolyline poly, params double[] xy)
        {
            Assert.False(poly.Closed);
            Assert.Equal(xy.Length / 2, poly.NumberOfVertices);

            for (int i = 0; i < poly.NumberOfVertices; i++)
            {
                Near(P(xy[2 * i], xy[2 * i + 1]), poly.GetPoint2dAt(i));
            }
        }

        [Theory]
        [InlineData(800, 0, 200, 0)]
        [InlineData(200, 0, 800, 0)]
        public void BreakOfAClosedPolyline_TakesOutTheStretchBetweenThePoints_WhicheverIsPickedFirst(
            double x1,
            double y1,
            double x2,
            double y2
        )
        {
            // AutoCAD 2021: PLINE 0,0 1000,0 1000,500 0,500 C, BREAK 800,0 200,0 (and 200,0 800,0) leaves
            // 800,0 1000,0 1000,500 0,500 0,0 200,0: the three other sides, the stretch 200..800 taken out.
            CadDocument document = Drawing(Rectangle());

            Start(document, "BREAK", P(x1, y1), P(x2, y2));

            Vertices(
                Assert.Single(All<DxfPolyline>(document.ModelSpace)),
                800,
                0,
                1000,
                0,
                1000,
                500,
                0,
                500,
                0,
                0,
                200,
                0
            );
        }

        [Theory]
        [InlineData(800, 0, 1000, 300)]
        [InlineData(1000, 300, 800, 0)]
        public void BreakOfAClosedPolyline_AcrossACornerNotAtVertexZero_TakesOutTheCorner(
            double x1,
            double y1,
            double x2,
            double y2
        )
        {
            CadDocument document = Drawing(Rectangle());

            Start(document, "BREAK", P(x1, y1), P(x2, y2));

            Vertices(Assert.Single(All<DxfPolyline>(document.ModelSpace)), 1000, 300, 1000, 500, 0, 500, 0, 0, 800, 0);
        }

        [Theory]
        [InlineData(0, 300, 200, 0)]
        [InlineData(200, 0, 0, 300)]
        public void BreakOfAClosedPolyline_AroundTheOtherWayFromVertexZero_KeepsVertexZero(
            double x1,
            double y1,
            double x2,
            double y2
        )
        {
            // AutoCAD 2021: BREAK 0,300 200,0 (or the reverse) leaves 0,300 0,0 200,0: the corner at vertex 0 stays,
            // the long stretch (200,0) to (0,300) goes the other way round.
            CadDocument document = Drawing(Rectangle());

            Start(document, "BREAK", P(x1, y1), P(x2, y2));

            Vertices(Assert.Single(All<DxfPolyline>(document.ModelSpace)), 0, 300, 0, 0, 200, 0);
        }

        [Theory]
        [InlineData(500, 0, 500, 500)]
        [InlineData(500, 500, 500, 0)]
        public void BreakOfAClosedPolyline_OnOppositeSides_TakesOutTheStretchThatDoesNotCrossVertexZero(
            double x1,
            double y1,
            double x2,
            double y2
        )
        {
            CadDocument document = Drawing(Rectangle());

            Start(document, "BREAK", P(x1, y1), P(x2, y2));

            Vertices(Assert.Single(All<DxfPolyline>(document.ModelSpace)), 500, 500, 0, 500, 0, 0, 500, 0);
        }

        [Fact]
        public void BreakOfAClockwiseClosedPolyline_FollowsTheSameRule()
        {
            // AutoCAD 2021: 0,0 0,500 1000,500 1000,0 C, BREAK 800,0 200,0 leaves 200,0 0,0 0,500 1000,500 1000,0 800,0.
            CadDocument document = Drawing(ClockwiseRectangle());

            Start(document, "BREAK", P(800, 0), P(200, 0));

            Vertices(
                Assert.Single(All<DxfPolyline>(document.ModelSpace)),
                200,
                0,
                0,
                0,
                0,
                500,
                1000,
                500,
                1000,
                0,
                800,
                0
            );
        }

        [Fact]
        public void BreakOfAClosedPolyline_WithFirstPoint_TakesOutTheSameStretch()
        {
            // AutoCAD 2021: BREAK 500,500 F 800,0 200,0 leaves 800,0 1000,0 1000,500 0,500 0,0 200,0.
            CadDocument document = Drawing(Rectangle());

            Start(document, "BREAK", P(500, 500), "F", P(800, 0), P(200, 0));

            Vertices(
                Assert.Single(All<DxfPolyline>(document.ModelSpace)),
                800,
                0,
                1000,
                0,
                1000,
                500,
                0,
                500,
                0,
                0,
                200,
                0
            );
        }

        [Fact]
        public void BreakOfACircle_TakesOutTheArcCounterClockwiseFromTheFirstPoint_InBothOrders()
        {
            // AutoCAD 2021: CIRCLE 0,0 100, BREAK 100,0 0,100 leaves the arc 90..360; BREAK 0,100 100,0 leaves 0..90.
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), Up, 100);
            CadDocument document = Drawing(circle);
            Start(document, "BREAK", P(100, 0), P(0, 100));
            DxfArc arc = Assert.Single(All<DxfArc>(document.ModelSpace));
            Assert.Equal(Math.PI / 2, arc.StartAngle, 9);
            Assert.Equal(1.5 * Math.PI, arc.TotalAngle, 9);

            document = Drawing(new DxfCircle(new GeoPoint3(0, 0, 0), Up, 100));
            Start(document, "BREAK", P(0, 100), P(100, 0));
            arc = Assert.Single(All<DxfArc>(document.ModelSpace));
            Assert.Equal(0.0, arc.StartAngle, 9);
            Assert.Equal(Math.PI / 2, arc.TotalAngle, 9);
        }

        [Fact]
        public void BreakOfAnEllipse_TakesOutTheArcCounterClockwiseFromTheFirstPoint_InBothOrders()
        {
            // AutoCAD 2021: ELLIPSE C 0,0 100,0 50 (ratio 0.5), BREAK 100,0 0,50 leaves the parameters 90..360 degrees;
            // BREAK 0,50 100,0 leaves 0..90 degrees.
            DxfEllipse Ellipse() =>
                new DxfEllipse(new GeoPoint3(0, 0, 0), Up, new GeoVector3(100, 0, 0), 0.5, 0, 2 * Math.PI);

            CadDocument document = Drawing(Ellipse());
            Start(document, "BREAK", P(100, 0), P(0, 50));
            DxfEllipse arc = Assert.Single(All<DxfEllipse>(document.ModelSpace));
            Assert.Equal(Math.PI / 2, arc.StartParam, 6);
            Assert.Equal(2 * Math.PI, arc.EndParam, 6);

            document = Drawing(Ellipse());
            Start(document, "BREAK", P(0, 50), P(100, 0));
            arc = Assert.Single(All<DxfEllipse>(document.ModelSpace));
            Assert.Equal(0.0, arc.StartParam, 6);
            Assert.Equal(Math.PI / 2, arc.EndParam, 6);
        }

        [Theory]
        [InlineData(100, 100, 100, -100)]
        [InlineData(100, -100, 100, 100)]
        public void BreakOfAClosedSpline_TakesOutTheStretchBetweenThePointsInParameterOrder(
            double x1,
            double y1,
            double x2,
            double y2
        )
        {
            // AutoCAD 2021: SPLINE 0,0 100,100 200,0 100,-100 C, BREAK 100,100 100,-100 (and the reverse) leaves the spline
            // from 100,-100 through its start (0,0) to 100,100: the stretch through (200,0) goes.
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "SPLINE",
                P(0, 0),
                P(100, 100),
                P(200, 0),
                P(100, -100),
                "C",
                Enter
            );
            Assert.Single(All<DxfSpline>(document.ModelSpace));

            Run(session, "BREAK", P(x1, y1), P(x2, y2));

            DxfSpline kept = Assert.Single(All<DxfSpline>(document.ModelSpace));
            Assert.False(kept.Closed);
            Near(new GeoPoint3(100, -100, 0), kept.StartPoint, 1E-3);
            Near(new GeoPoint3(100, 100, 0), kept.EndPoint, 1E-3);
            Assert.True(
                kept.GetClosestPointTo(new GeoPoint3(0, 0, 0), false).DistanceTo(new GeoPoint3(0, 0, 0)) < 1E-3
            );
            Assert.True(
                kept.GetClosestPointTo(new GeoPoint3(200, 0, 0), false).DistanceTo(new GeoPoint3(200, 0, 0)) > 20
            );
        }
    }
}
