using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// TAN and PER taken on an object before the point they are measured from is known, as AutoCAD 2021's console takes them,
    /// over circles of 10 about (0, 0) and of 20 about (50, 0) and a line along y = -40 from -30 to 80: LINE and CIRCLE 2P
    /// and 3P defer them, PLINE's first point is measured from the last point.
    /// </summary>
    public class DeferredSnapTests
    {
        private static CadCommandSession Scene(params object[] inputs)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "CIRCLE", "0,0", "10");
            Run(session, "CIRCLE", "50,0", "20");
            Run(session, "LINE", "-30,-40", "80,-40", Enter);
            session.SnapAperture = 1.0;
            Run(session, inputs);
            return session;
        }

        private static void Snap(CadCommandSession session, CadSnapModes mode, string point)
        {
            session.SnapOverride = mode;
            Run(session, point);
        }

        private static DxfCircle LastCircle(CadCommandSession session) =>
            All<DxfCircle>(session.Document.ModelSpace).Last();

        private static void Is(CadCommandSession session, double x, double y, double radius)
        {
            DxfCircle circle = LastCircle(session);
            Assert.Equal(x, circle.Center.X, 3);
            Assert.Equal(y, circle.Center.Y, 3);
            Assert.Equal(radius, circle.Radius, 3);
        }

        [Theory]
        [InlineData("10,0", "30,0", 20, 0, 10)]
        [InlineData("-10,0", "70,0", 30, 0, 40)]
        [InlineData("20,-40", "10,0", 0, -15, 25)]
        public void CircleTwoPoints_WithTanAtBoth_TakesTheShortestDiameterBetweenTheObjects(
            string first,
            string second,
            double x,
            double y,
            double radius
        )
        {
            CadCommandSession session = Scene("CIRCLE", "2P");
            Snap(session, CadSnapModes.Tangent, first);
            Snap(session, CadSnapModes.Tangent, second);

            Is(session, x, y, radius);
        }

        [Theory]
        [InlineData("10,0", 12.2361, 24.4721, 17.3607)]
        [InlineData("-10,0", 7.7639, 15.5279, 27.3607)]
        public void CircleTwoPoints_WithTanAtOne_EndsTheDiameterAtTheFootOfThePointOnTheObject(
            string pick,
            double x,
            double y,
            double radius
        )
        {
            CadCommandSession first = Scene("CIRCLE", "2P");
            Snap(first, CadSnapModes.Tangent, pick);
            Run(first, "20,40");
            Is(first, x, y, radius);

            // The same the other way round, the object second.
            CadCommandSession second = Scene("CIRCLE", "2P", "20,40");
            Snap(second, CadSnapModes.Tangent, pick);
            Is(second, x, y, radius);
        }

        [Fact]
        public void CircleTwoPoints_WithPerOnALine_EndsTheDiameterAtTheFootOfThePoint()
        {
            CadCommandSession session = Scene("CIRCLE", "2P");
            Snap(session, CadSnapModes.Perpendicular, "20,-40");
            Run(session, "20,40");

            Is(session, 20, 0, 40);
        }

        [Fact]
        public void CircleThreePoints_WithAnOverrideTan_TouchesTheObject()
        {
            CadCommandSession session = Scene("CIRCLE", "3P");
            Snap(session, CadSnapModes.Tangent, "10,0");
            Run(session, "20,10", "30,-10");

            Is(session, 21.7082, -1.6459, 11.77051);
        }

        [Fact]
        public void CircleThreePoints_WithPerOnALine_HasItsCenterOnTheLine()
        {
            CadCommandSession session = Scene("CIRCLE", "3P");
            Snap(session, CadSnapModes.Perpendicular, "20,-40");
            Run(session, "20,0", "30,-10");

            Is(session, -10, -40, 50);
        }

        [Fact]
        public void Line_WithPerAtACircleAndPerAtALine_JoinsTheCommonPerpendicular()
        {
            CadCommandSession session = Scene("LINE");
            Snap(session, CadSnapModes.Perpendicular, "0,10");
            Snap(session, CadSnapModes.Perpendicular, "20,-40");

            DxfLine line = All<DxfLine>(session.Document.ModelSpace).Last();
            Near(new GeoPoint2(0, 10), new GeoPoint2(line.StartPoint.X, line.StartPoint.Y), 1E-6);
            Near(new GeoPoint2(0, -40), new GeoPoint2(line.EndPoint.X, line.EndPoint.Y), 1E-6);
        }

        [Theory]
        [InlineData(CadSnapModes.Tangent, "0,10", -60, -60, -7.85512, 6.18846)]
        [InlineData(CadSnapModes.Perpendicular, "20,-40", -60, -60, -60, -40)]
        public void Polyline_TanOrPerAtItsStart_IsMeasuredFromTheLastPoint(
            CadSnapModes mode,
            string pick,
            double lastX,
            double lastY,
            double x,
            double y
        )
        {
            CadCommandSession session = Scene();
            session.LastPoint = new GeoPoint2(lastX, lastY);
            Run(session, "PLINE");
            Snap(session, mode, pick);
            Run(session, "20,40", Enter);

            GeoPoint2 start = All<DxfPolyline>(session.Document.ModelSpace).Last().GetPoint2dAt(0);
            Assert.Equal(x, start.X, 4);
            Assert.Equal(y, start.Y, 4);
        }

        [Fact]
        public void Line_WithRunningTanInAScript_DefersTheFirstPoint()
        {
            CadCommandSession session = Scene();
            Run(session, "OSMODE", "256", "OSNAPCOORD", "0");
            session.LastPoint = new GeoPoint2(-60, -60);
            Run(session, "LINE", "0,10", "20,40", Enter);

            DxfLine line = All<DxfLine>(session.Document.ModelSpace).Last();
            Near(new GeoPoint2(-7.7178, 6.3589), new GeoPoint2(line.StartPoint.X, line.StartPoint.Y), 1E-4);
        }
    }
}
