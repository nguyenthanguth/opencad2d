using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Two circles that touch give one snap point, where they touch; two circles that nearly share a centre, one inside the
    /// other within the point tolerance, give the point where they come closest, which lies within the tolerance of both.
    /// </summary>
    public sealed class Pfs1CircleCircleTests
    {
        private static CadDocument Circles(double x1, double r1, double x2, double r2, out PickIndex pick)
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(x1, 0, 0), GeoVector3.ZAxis, r1));
            db.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(x2, 0, 0), GeoVector3.ZAxis, r2));
            CadDocument doc = CadDocument.From(db, "pfs1-circles.dxf");
            pick = doc.GetPickIndex(doc.ModelSpace);
            return doc;
        }

        private static CadSnapResult SnapAt(
            PickIndex pick,
            CadSnapModes modes,
            double equalPoint,
            GeoPoint2 cursor,
            double aperture
        ) =>
            new ObjectSnap(new Tolerance(equalPoint, equalPoint)) { IsOn = true, Modes = modes }.Snap(
                pick,
                cursor,
                aperture
            );

        private static double OffCircle(GeoPoint2 point, double centreX, double radius) =>
            System.Math.Abs(System.Math.Sqrt((point.X - centreX) * (point.X - centreX) + point.Y * point.Y) - radius);

        [Theory]
        [InlineData(CadSnapModes.Intersection, CadSnapKind.Intersection)]
        [InlineData(CadSnapModes.ApparentIntersection, CadSnapKind.ApparentIntersection)]
        public void ACircleInsideAnotherThatNearlyShareItsCentreGivesItsClosestApproachNotAPointFarFromBoth(
            CadSnapModes modes,
            CadSnapKind kind
        )
        {
            // A circle of radius 100 at (0, 0) and one of 99.997 at (0.0021, 0), with a point tolerance of 0.001: the circles
            // come within 0.0009 of each other at (100, 0), and that is the point; the point 142.856 along the way between the
            // centres, 42.9 off each, is not.
            Circles(0.0, 100.0, 0.0021, 99.997, out PickIndex pick);

            CadSnapResult result = SnapAt(pick, modes, 1e-3, new GeoPoint2(100.5, 0.0), 60.0);

            Assert.Equal(kind, result.Kind);
            Assert.True(OffCircle(result.Point, 0.0, 100.0) <= 1e-3 + 1e-9);
            Assert.True(OffCircle(result.Point, 0.0021, 99.997) <= 1e-3 + 1e-9);
            Assert.True(result.Point.IsEqualTo(new GeoPoint2(100.0, 0.0), new Tolerance(2e-3, 2e-3)));
        }

        [Theory]
        [InlineData(CadSnapModes.Intersection, CadSnapKind.Intersection, 5.0, 1.9995, 3.0)]
        [InlineData(CadSnapModes.ApparentIntersection, CadSnapKind.ApparentIntersection, 5.0, 1.9995, 3.0)]
        [InlineData(CadSnapModes.Intersection, CadSnapKind.Intersection, 100.0, 39.9995, 60.0)]
        [InlineData(CadSnapModes.ApparentIntersection, CadSnapKind.ApparentIntersection, 100.0, 39.9995, 60.0)]
        [InlineData(CadSnapModes.Intersection, CadSnapKind.Intersection, 100.0, 9.99975, 90.0)]
        [InlineData(CadSnapModes.ApparentIntersection, CadSnapKind.ApparentIntersection, 100.0, 9.99975, 90.0)]
        public void ACircleInsideAnotherAHalfToleranceShortOfTouchingStillTouchesIt(
            CadSnapModes modes,
            CadSnapKind kind,
            double r1,
            double x2,
            double r2
        )
        {
            // The small circle's edge is 0.0005 (0.00025 for 100 and 90) inside the big one's, where they would touch at (r1, 0).
            Circles(0.0, r1, x2, r2, out PickIndex pick);

            CadSnapResult result = SnapAt(pick, modes, 1e-3, new GeoPoint2(r1 - 0.1, 0.0), 2.0);

            Assert.Equal(kind, result.Kind);
            Assert.True(OffCircle(result.Point, 0.0, r1) <= 1e-3 + 1e-9);
            Assert.True(OffCircle(result.Point, x2, r2) <= 1e-3 + 1e-9);
            Assert.True(result.Point.IsEqualTo(new GeoPoint2(r1, 0.0), new Tolerance(2e-3, 2e-3)));
        }

        [Theory]
        [InlineData(CadSnapModes.Intersection, CadSnapKind.Intersection, 3.0, 1.9995, 5.0, -3.0)]
        [InlineData(CadSnapModes.ApparentIntersection, CadSnapKind.ApparentIntersection, 3.0, 1.9995, 5.0, -3.0)]
        [InlineData(CadSnapModes.Intersection, CadSnapKind.Intersection, 5.0, -1.9995, 3.0, -5.0)]
        [InlineData(CadSnapModes.ApparentIntersection, CadSnapKind.ApparentIntersection, 5.0, -1.9995, 3.0, -5.0)]
        public void ACircleInsideAnotherAHalfToleranceShortTouchesItOnTheOtherSideToo(
            CadSnapModes modes,
            CadSnapKind kind,
            double r1,
            double x2,
            double r2,
            double touchX
        )
        {
            // The first circle inside the second, or the second's centre on -x: they would touch at (touchX, 0).
            Circles(0.0, r1, x2, r2, out PickIndex pick);

            CadSnapResult result = SnapAt(pick, modes, 1e-3, new GeoPoint2(touchX + 0.1, 0.0), 2.0);

            Assert.Equal(kind, result.Kind);
            Assert.True(OffCircle(result.Point, 0.0, r1) <= 1e-3 + 1e-9);
            Assert.True(OffCircle(result.Point, x2, r2) <= 1e-3 + 1e-9);
            Assert.True(result.Point.IsEqualTo(new GeoPoint2(touchX, 0.0), new Tolerance(2e-3, 2e-3)));
        }

        [Theory]
        [InlineData(CadSnapModes.Intersection, CadSnapKind.Intersection)]
        [InlineData(CadSnapModes.ApparentIntersection, CadSnapKind.ApparentIntersection)]
        public void CirclesThatTouchOutsideGiveThePointWhereTheyTouch(CadSnapModes modes, CadSnapKind kind)
        {
            Circles(0.0, 10.0, 15.0, 5.0, out PickIndex pick);

            CadSnapResult result = SnapAt(pick, modes, 1e-3, new GeoPoint2(10.2, 0.1), 2.0);

            Assert.Equal(kind, result.Kind);
            Assert.True(result.Point.IsEqualTo(new GeoPoint2(10.0, 0.0), new Tolerance(1e-6, 1e-6)));
        }

        [Theory]
        [InlineData(CadSnapModes.Intersection, CadSnapKind.Intersection)]
        [InlineData(CadSnapModes.ApparentIntersection, CadSnapKind.ApparentIntersection)]
        public void CirclesThatTouchInsideGiveThePointWhereTheyTouch(CadSnapModes modes, CadSnapKind kind)
        {
            Circles(0.0, 10.0, 6.0, 4.0, out PickIndex pick);

            CadSnapResult result = SnapAt(pick, modes, 1e-3, new GeoPoint2(9.8, 0.1), 2.0);

            Assert.Equal(kind, result.Kind);
            Assert.True(result.Point.IsEqualTo(new GeoPoint2(10.0, 0.0), new Tolerance(1e-6, 1e-6)));
        }

        [Theory]
        [InlineData(CadSnapModes.Intersection, CadSnapKind.Intersection)]
        [InlineData(CadSnapModes.ApparentIntersection, CadSnapKind.ApparentIntersection)]
        public void CirclesAHalfTolerancePartStillTouchOutsideAndInside(CadSnapModes modes, CadSnapKind kind)
        {
            // Outside: 0.0005 apart where they would touch; inside: the small circle 0.0005 short of the big one's edge.
            Circles(0.0, 10.0, 15.0005, 5.0, out PickIndex outside);
            CadSnapResult outer = SnapAt(outside, modes, 1e-3, new GeoPoint2(10.2, 0.1), 2.0);
            Assert.Equal(kind, outer.Kind);
            Assert.True(outer.Point.IsEqualTo(new GeoPoint2(10.0, 0.0), new Tolerance(1e-3, 1e-3)));

            // Outside, 0.00095 apart, up to the point tolerance: the circles still touch.
            Circles(0.0, 10.0, 15.00095, 5.0, out PickIndex nearly);
            CadSnapResult last = SnapAt(nearly, modes, 1e-3, new GeoPoint2(10.2, 0.1), 2.0);
            Assert.Equal(kind, last.Kind);
            Assert.True(last.Point.IsEqualTo(new GeoPoint2(10.0, 0.0), new Tolerance(1e-3, 1e-3)));

            Circles(0.0, 10.0, 5.9995, 4.0, out PickIndex inside);
            CadSnapResult inner = SnapAt(inside, modes, 1e-3, new GeoPoint2(9.8, 0.1), 2.0);
            Assert.Equal(kind, inner.Kind);
            Assert.True(inner.Point.IsEqualTo(new GeoPoint2(10.0, 0.0), new Tolerance(1e-3, 1e-3)));
        }
    }
}
