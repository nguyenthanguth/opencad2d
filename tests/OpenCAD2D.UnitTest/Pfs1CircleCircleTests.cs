using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Two circles that touch give one snap point, where they touch; two circles that nearly share a centre, one inside the
    /// other within the point tolerance, touch nowhere and give none.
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

        [Theory]
        [InlineData(CadSnapModes.Intersection, CadSnapKind.Intersection)]
        [InlineData(CadSnapModes.ApparentIntersection, CadSnapKind.ApparentIntersection)]
        public void ACircleInsideAnotherThatNearlyShareItsCentreGivesNoPointFarFromBoth(
            CadSnapModes modes,
            CadSnapKind kind
        )
        {
            // A circle of radius 100 at (0, 0) and one of 99.997 at (0.0021, 0), with a point tolerance of 0.001: they do not
            // touch, and the point 142.856 along the way between the centres is 42.9 off each.
            Circles(0.0, 100.0, 0.0021, 99.997, out PickIndex pick);

            CadSnapResult result = SnapAt(pick, modes, 1e-3, new GeoPoint2(100.5, 0.0), 60.0);

            Assert.NotEqual(kind, result.Kind);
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

            Circles(0.0, 10.0, 5.9995, 4.0, out PickIndex inside);
            CadSnapResult inner = SnapAt(inside, modes, 1e-3, new GeoPoint2(9.8, 0.1), 2.0);
            Assert.Equal(kind, inner.Kind);
            Assert.True(inner.Point.IsEqualTo(new GeoPoint2(10.0, 0.0), new Tolerance(1e-3, 1e-3)));
        }
    }
}
