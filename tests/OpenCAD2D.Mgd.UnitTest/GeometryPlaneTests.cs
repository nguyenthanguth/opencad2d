using System;
using OpenCAD2D.Geometry;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Planes and ranges as AutoCAD 2021 answers for them.</summary>
    public sealed class GeometryPlaneTests
    {
        private static Plane Skew() => new(new Point3d(1, 2, 3), new Vector3d(2, 0, 0), new Vector3d(1, 1, 0));

        [Fact]
        public void APlane_CountsInItsTwoDirectionsAsTheyAreGiven()
        {
            var point = new Point3d(10, 20, 30);

            Assert.Equal(new Point2d(-4.5, 18), point.Convert2d(Skew()));
            Assert.Equal(new Point3d(41, 22, 3), new Point3d(Skew(), new Point2d(10, 20)));
            Assert.Equal(new Vector3d(40, 20, 0), new Vector3d(Skew(), new Vector2d(10, 20)));
            Assert.Equal(new Vector2d(-5, 20), new Vector3d(10, 20, 30).Convert2d(Skew()));
        }

        [Fact]
        public void ItsCoordinateSystem_IsOfLengthOneAndItsZAxisNought()
        {
            CoordinateSystem3d system = Skew().GetCoordinateSystem();

            Assert.Equal(Vector3d.XAxis, system.Xaxis);
            Assert.Equal(Vector3d.YAxis, system.Yaxis);
            Assert.Equal(default, system.Zaxis);
        }

        [Fact]
        public void APlaneOfANormalOrOfItsEquation_HasThatNormalAtLengthOne()
        {
            var equation = new Plane(1, 2, 2, 9);
            var up = new Plane(new Point3d(1, 2, 3), new Vector3d(0, 0, 1e-11));

            Assert.Equal(new Point3d(-1, -2, -2), equation.PointOnPlane);
            Assert.Equal(3.0, equation.Coefficients.D, 12);
            Assert.Equal(Vector3d.ZAxis, up.Normal);
            Assert.Equal(-3.0, up.Coefficients.D, 12);
            Assert.Equal(7.0, up.GetSignedDistanceTo(new Point3d(5, 5, 10)), 12);
        }

        [Fact]
        public void APoint_IsProjectedAndMirroredInAPlane()
        {
            var floor = new Plane(new Point3d(0, 0, 3), Vector3d.ZAxis);
            var point = new Point3d(10, 20, 30);

            Assert.Equal(new Point3d(10, 20, 3), point.OrthoProject(floor));
            Assert.Equal(new Point3d(10, 20, -24), point.Mirror(floor));
            Assert.Equal(new Point3d(-17, 20, 3), point.Project(floor, new Vector3d(1, 0, 1)));
            Assert.True(Matrix3d.Mirroring(floor) * point == point.Mirror(floor));
        }

        [Fact]
        public void ParallelPerpendicularAndCoplanar_GoByTheNormalsAndThePointTolerance()
        {
            var floor = new Plane(new Point3d(0, 0, 3), Vector3d.ZAxis);
            var under = new Plane(new Point3d(7, 8, 3), Vector3d.ZAxis.Negate());
            var wall = new Plane(new Point3d(2, -4, 9), Vector3d.XAxis);
            var none = new Plane(Point3d.Origin, Vector3d.XAxis, Vector3d.XAxis);

            Assert.True(floor.IsParallelTo(under) && floor.IsCoplanarTo(under));
            Assert.True(floor.IsPerpendicularTo(wall));
            Assert.False(floor.IsCoplanarTo(new Plane(new Point3d(0, 0, 4), Vector3d.ZAxis)));
            Assert.True(floor.IsCoplanarTo(new Plane(new Point3d(0, 0, 3 + 1e-11), Vector3d.ZAxis)));
            Assert.False(none.IsCoplanarTo(none));
        }

        [Fact]
        public void TheNearestPoints_AreOnTheLineNearestThisPlanesPoint()
        {
            var floor = new Plane(new Point3d(5, 7, 3), Vector3d.ZAxis);
            var wall = new Plane(new Point3d(2, -4, 9), Vector3d.XAxis);
            var higher = new Plane(new Point3d(-6, 1, 4), Vector3d.ZAxis);
            var none = new Plane(Point3d.Origin, Vector3d.XAxis, Vector3d.XAxis);

            Assert.Equal(new[] { new Point3d(2, 7, 3), new Point3d(2, 7, 3) }, floor.ClosestPointToPlanarEntity(wall));
            Assert.Equal(
                new[] { new Point3d(-6, 1, 3), new Point3d(-6, 1, 4) },
                floor.ClosestPointToPlanarEntity(higher)
            );
            Assert.Equal(new Point3d[2], floor.ClosestPointToPlanarEntity(none));
        }

        [Fact]
        public void APlaneDisposedOf_Throws_AndACloneStands()
        {
            var plane = new BoundedPlane(new Point3d(1, 2, 3), Vector3d.XAxis, Vector3d.YAxis);
            var copy = (BoundedPlane)plane.Clone();
            plane.Dispose();

            Assert.Throws<ObjectDisposedException>(() => plane.Normal);
            Assert.Equal(new Point3d(1, 2, 3), copy.PointOnPlane);
        }

        [Fact]
        public void ARange_ContainsWithinItsTolerance()
        {
            var range = new Interval(1, 4, 0.25);

            Assert.True(range.Contains(0.8) && range.Contains(4.2));
            Assert.False(range.Contains(4.3));
            Assert.Equal(3.0, range.Length);
            Assert.Equal(4.0, range.Element);
            Assert.Equal(-1.0, Interval.Unbounded.Length);
            Assert.Equal(1e-12, Interval.Unbounded.Tolerance);
            Assert.Equal(0.0, new Interval(2, 2.1, 0.25).Length);
            Assert.Equal(new[] { 0.0, 4.0 }, new Interval(false, 4, 0.25).GetBounds());
        }

        [Fact]
        public void TwoRanges_MergeIntersectAndOverlap()
        {
            var range = new Interval(1, 4, 0.25);
            var from2 = new Interval(true, 2, 0.25);
            var overlap = new Interval(-5, -4, 0.125);

            Interval hull = range.GetMerge(from2);
            Interval common = range.IntersectWith(from2);

            Assert.True(hull.IsBoundedBelow && !hull.IsBoundedAbove);
            Assert.Equal(new[] { 2.0, 4.0 }, common.GetBounds());
            Assert.Equal(1e-12, common.Tolerance);
            Assert.Null(range.IntersectWith(new Interval(5, 6, 0.25)));
            Assert.True(range.IsOverlapAtUpper(from2, overlap));
            Assert.Equal(new[] { 2.0, 4.0 }, overlap.GetBounds());
            Assert.Equal(0.125, overlap.Tolerance);
            Assert.True(range.IsContinuousAtUpper(new Interval(4.2, 6, 0.25)));
            Assert.True(range.Contains(new Interval(2, 4.2, 0)));
            Assert.True(range.IsDisjoint(new Interval(4.2, 9, 0)));
        }

        [Fact]
        public void APeriod_IsCountedFromNought()
        {
            var range = new Interval(1, 4, 0.25);

            Assert.True(range.IsPeriodicallyOn(3.6, out double found));
            Assert.Equal(3.6, found);
            Assert.False(range.IsPeriodicallyOn(10, out double missed));
            Assert.Equal(0.0, missed);
            Assert.False(range.IsPeriodicallyOn(0, out _));
        }
    }
}
