using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// TAN and PER typed on an ellipse, which AutoCAD 2021 never defers: the point is measured from the last point at once,
    /// also where the other end is deferred on a circle or a line. A circle of 10 about (0, 0), ellipses about (60, 0) (20
    /// by 10) and about (60, 60), and a line along y = -40 from -30 to 100; the last point is (200, 200). The numbers are
    /// AutoCAD 2021's, by accoreconsole.
    /// </summary>
    public class DeferredCurveSnapTests
    {
        private static CadCommandSession Scene(params object[] inputs)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "CIRCLE", "0,0", "10");
            Run(session, "ELLIPSE", "C", "60,0", "80,0", "10");
            Run(session, "ELLIPSE", "C", "60,60", "75,75", "8");
            Run(session, "LINE", "-30,-40", "100,-40", Enter);
            session.LastPoint = new GeoPoint2(200, 200);
            session.SnapAperture = 1.0;
            Run(session, inputs);
            return session;
        }

        private static void Snap(CadCommandSession session, CadSnapModes mode, string point)
        {
            session.SnapOverride = mode;
            Run(session, point);
        }

        private static CadSnapModes Mode(string name) =>
            name == "tan" ? CadSnapModes.Tangent : CadSnapModes.Perpendicular;

        private static void Point(CadCommandSession session, string point)
        {
            if (point.Length > 3 && (point.StartsWith("tan ") || point.StartsWith("per ")))
            {
                Snap(session, Mode(point.Substring(0, 3)), point.Substring(4));
            }
            else
            {
                Run(session, point);
            }
        }

        [Theory]
        // The ellipse first: its point from the last point, the circle solved against it.
        [InlineData("tan 60,10", "20,40", 41.455669943, 3.745257760, 20, 40)]
        [InlineData("per 60,10", "20,40", 75.768577277, 6.151259437, 20, 40)]
        [InlineData("tan 60,10", "tan 45,45", 41.455669943, 3.745257760, 43.980967550, 48.382837639)]
        [InlineData("tan 60,10", "per 20,-40", 41.455669943, 3.745257760, 41.455669943, -40)]
        [InlineData("per 60,10", "tan 0,10", 75.768577277, 6.151259437, 0.509012394, 9.987036917)]
        [InlineData("per 60,10", "per 0,10", 75.768577277, 6.151259437, 9.967207127, 0.809186065)]
        // The circle or the line first: the ellipse's point is still from the last point, the deferred one solved to it.
        [InlineData("tan 0,10", "tan 60,-10", 1.618929996, 9.868083181, 79.167938074, -2.854389163)]
        [InlineData("per 0,10", "per 60,10", 9.967207127, 0.809186065, 75.768577277, 6.151259437)]
        [InlineData("per 20,-40", "per 60,-10", 43.273636612, -40, 43.273636612, -5.482443976)]
        public void Line_WithAnEllipse_EndsAsAutoCadDoes(
            string first,
            string second,
            double x0,
            double y0,
            double x1,
            double y1
        )
        {
            CadCommandSession session = Scene("LINE");
            Point(session, first);
            Point(session, second);
            Run(session, Enter);

            DxfLine line = All<DxfLine>(session.Document.ModelSpace).Last();
            Assert.Equal(x0, line.StartPoint.X, 6);
            Assert.Equal(y0, line.StartPoint.Y, 6);
            Assert.Equal(x1, line.EndPoint.X, 6);
            Assert.Equal(y1, line.EndPoint.Y, 6);
        }

        [Theory]
        [InlineData("tan 10,0", "tan 40,0", 25.707554086, 2.322515028, 15.812253159)]
        [InlineData("tan 40,0", "tan 10,0", 25.707554086, 2.322515028, 15.812253159)]
        [InlineData("tan 40,0", "20,0", 30.727834972, 1.872628880, 10.890049683)]
        [InlineData("20,0", "tan 40,0", 35, 4.330127019, 15.612494996)]
        [InlineData("tan 60,10", "tan 45,45", 42.718318747, 26.064047700, 22.354477546)]
        [InlineData("tan 60,-10", "tan 60,-40", 79.167938074, -21.427194582, 18.572805418)]
        public void CircleTwoPoints_WithAnEllipse_IsAutoCads(
            string first,
            string second,
            double x,
            double y,
            double radius
        )
        {
            CadCommandSession session = Scene("CIRCLE", "2P");
            Point(session, first);
            Point(session, second);

            DxfCircle circle = All<DxfCircle>(session.Document.ModelSpace).Last();
            Assert.Equal(x, circle.Center.X, 6);
            Assert.Equal(y, circle.Center.Y, 6);
            Assert.Equal(radius, circle.Radius, 6);
        }

        [Theory]
        [InlineData("tan 10,0", "tan 40,0", "tan 20,-40", 29.272915344, -16.430964272, 23.569035728)]
        [InlineData("tan 40,0", "20,0", "30,-20", 32.174144731, -6.412927635, 13.759921540)]
        [InlineData("20,0", "tan 40,0", "30,-20", 37.353654857, -3.823172572, 17.769805441)]
        public void CircleThreePoints_WithAnEllipse_IsAutoCads(
            string first,
            string second,
            string third,
            double x,
            double y,
            double radius
        )
        {
            CadCommandSession session = Scene("CIRCLE", "3P");
            Point(session, first);
            Point(session, second);
            Point(session, third);

            DxfCircle circle = All<DxfCircle>(session.Document.ModelSpace).Last();
            Assert.Equal(x, circle.Center.X, 6);
            Assert.Equal(y, circle.Center.Y, 6);
            Assert.Equal(radius, circle.Radius, 6);
        }

        [Fact]
        public void CircleThreePoints_WithTheKeywordTanOnAnEllipse_TakesThePointFromTheLastPoint()
        {
            CadCommandSession session = Scene("CIRCLE", "3P");
            Run(session, "_tan", "40,0", "20,0", "30,-20");

            DxfCircle circle = All<DxfCircle>(session.Document.ModelSpace).Last();
            Assert.Equal(32.174144731, circle.Center.X, 6);
            Assert.Equal(13.759921540, circle.Radius, 6);
        }

        [Fact]
        public void TanClickedOnAnEllipseAtTheFirstPoint_IsThePointFromTheLastPoint()
        {
            CadCommandSession session = Scene("LINE");

            CadSnapResult clicked = session.DeferredSnapAt(null, CadSnapModes.Tangent, new GeoPoint2(60, 10), 1.0);

            Assert.Null(clicked.DeferredSnap);
            Assert.Equal(41.455669943, clicked.Point.X, 6);
            Assert.Equal(3.745257760, clicked.Point.Y, 6);
        }

        [Fact]
        public void APointDeferredDoesNotMoveThePointTanIsMeasuredFrom_AndAPointGivenDoes()
        {
            CadCommandSession session = Scene("LINE");
            Point(session, "tan 0,10");
            Assert.Equal(new GeoPoint2(200, 200).X, session.CurveFrom.X, 6);

            Run(session, "20,40", Enter);

            Assert.Equal(20, session.CurveFrom.X, 6);
        }
    }
}
