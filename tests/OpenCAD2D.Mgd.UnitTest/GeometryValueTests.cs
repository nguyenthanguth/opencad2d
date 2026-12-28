using System;
using System.Globalization;
using OpenCAD2D.Geometry;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// Points and vectors as AutoCAD 2021 answers for them. The numbers were measured in accoreconsole; the tolerance is the
    /// default one everywhere, and none sets <see cref="Tolerance.Global"/>.
    /// </summary>
    public sealed class GeometryValueTests
    {
        private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

        [Fact]
        public void TheDefaultTolerance_Is1e10ForPointsAnd1e12ForVectors_AndANewOneIsNought()
        {
            Assert.Equal(1e-10, Tolerance.Global.EqualPoint);
            Assert.Equal(1e-12, Tolerance.Global.EqualVector);
            Assert.Equal(0.0, new Tolerance().EqualPoint);
            Assert.Equal(2.0, new Tolerance(2, 3).EqualVector);
            Assert.Equal(3.0, new Tolerance(2, 3).EqualPoint);
        }

        [Fact]
        public void EqualityOfPoints_IsByTheirDistance_AndOfVectorsByTheTighterTolerance()
        {
            Assert.True(Point3d.Origin == new Point3d(1e-10, 0, 0));
            Assert.True(Point3d.Origin.Equals(new Point3d(1e-10, 0, 0)));
            Assert.False(Point3d.Origin == new Point3d(1.1e-10, 0, 0));
            Assert.False(Point2d.Origin != new Point2d(1e-10, 0));
            Assert.True(Vector3d.XAxis == new Vector3d(1, 1e-12, 0));
            Assert.False(Vector3d.XAxis == new Vector3d(1, 1.1e-12, 0));

            var loose = new Tolerance(1, 1);
            Assert.True(Point3d.Origin.IsEqualTo(new Point3d(0.6, 0.8, 0), loose));
            Assert.False(Point3d.Origin.IsEqualTo(new Point3d(0.8, 0.8, 0), loose));
            Assert.False(
                new Point3d(double.PositiveInfinity, 0, 0).IsEqualTo(new Point3d(double.PositiveInfinity, 0, 0))
            );
        }

        [Fact]
        public void Text_HasCommasBetweenTheNumbersInEveryCulture_AndFifteenDigits()
        {
            var point = new Point3d(1.5, -1.0 / 3, 1e-20);

            Assert.Equal("(1,5,-0,333333333333333,1E-20)", point.ToString(German));
            Assert.Equal("(1.50,-0.33,0.00)", point.ToString("F2", CultureInfo.InvariantCulture));
            Assert.Equal(
                "(NaN,Infinity,-Infinity)",
                new Point3d(double.NaN, double.PositiveInfinity, double.NegativeInfinity).ToString(
                    CultureInfo.InvariantCulture
                )
            );
            Assert.Equal("(0,0)", new Vector2d(-0.0, -0.001).ToString("F0", CultureInfo.InvariantCulture));
            Assert.Equal("(1.5,2)", new Scale2d(1.5, 2).ToString(CultureInfo.InvariantCulture));
            Assert.Equal(
                "((1,2),(1,0),(0,1),)",
                new CoordinateSystem2d(new Point2d(1, 2), Vector2d.XAxis, Vector2d.YAxis).ToString(German)
            );
            Assert.Equal(
                "((1,0,0,1.5),(0,1,0,2),(0,0,1,3),(0,0,0,1))",
                Matrix3d.Displacement(new Vector3d(1.5, 2, 3)).ToString(CultureInfo.InvariantCulture)
            );
        }

        [Theory]
        [InlineData(0, 0, 1, 1, 0, 0)]
        [InlineData(1, 0, 0, 0, 1, 0)]
        [InlineData(1, 0, 63, 0, 1, 0)]
        [InlineData(0, 0.001, 0, -1, 0, 0)]
        [InlineData(1e-11, 0, 0, 0, 0, -1)]
        [InlineData(0, 0, 0, 0, 0, 0)]
        public void ThePerpendicularVector_IsAutoCadsOwnChoice(
            double x,
            double y,
            double z,
            double px,
            double py,
            double pz
        )
        {
            Vector3d square = new Vector3d(x, y, z).GetPerpendicularVector();

            Assert.True(square.IsEqualTo(new Vector3d(px, py, pz), new Tolerance(1e-9, 1e-9)), square.ToString(German));
        }

        [Fact]
        public void ThePerpendicularVector_LooksAtTheNumbersAsTheyAre_NotAtTheDirection()
        {
            // (1, 1, 100) points within 1/64 of Z, but its X is 1: the side comes from the Z axis.
            Vector3d square = new Vector3d(1, 1, 100).GetPerpendicularVector();

            Assert.Equal(0.0, square.Z);
            Assert.True(square.X < 0 && square.Y > 0);
        }

        [Fact]
        public void Lengths_AreMeasuredByTheVectorTolerance()
        {
            Assert.True(new Vector3d(1e-12, 0, 0).IsZeroLength());
            Assert.False(new Vector3d(1.1e-12, 0, 0).IsZeroLength());
            Assert.Equal(1e-13, new Vector3d(1e-13, 0, 0).GetNormal().X);
            Assert.False(new Vector3d(0.3, 0, 0).IsUnitLength(new Tolerance(0.9, 1)));
            Assert.True(new Vector3d(1.8, 0, 0).IsUnitLength(new Tolerance(1, 1)));
        }

        [Fact]
        public void Directions_AreMadeOfLengthOneByTheGlobalTolerance_ThenComparedByTheGiven()
        {
            var tolerance = new Tolerance(0.1, 1e-10);
            var tilted = new Vector3d(0.01 * Math.Cos(0.1), 0.01 * Math.Sin(0.1), 0);

            Assert.True(Vector3d.XAxis.IsParallelTo(tilted, tolerance));
            Assert.True(Vector3d.XAxis.IsCodirectionalTo(tilted, tolerance));
            Assert.False(Vector3d.XAxis.IsCodirectionalTo(-tilted, tolerance));
            Assert.True(Vector3d.XAxis.IsPerpendicularTo(default));
            Assert.False(Vector3d.XAxis.IsParallelTo(default));
            Assert.True(default(Vector3d).IsParallelTo(default));
            Assert.True(new Vector2d(1, 0).IsParallelTo(new Vector2d(-2, 0)));
        }

        [Fact]
        public void Angles_RunUpToPi_OrAroundWithAReference()
        {
            var tilted = new Vector3d(Math.Cos(-0.5), Math.Sin(-0.5), 0);

            Assert.Equal(0.5, Vector3d.XAxis.GetAngleTo(tilted), 12);
            Assert.Equal((2 * Math.PI) - 0.5, Vector3d.XAxis.GetAngleTo(tilted, Vector3d.ZAxis), 12);
            Assert.Equal(0.5, Vector3d.XAxis.GetAngleTo(tilted, Vector3d.XAxis), 12);
            Assert.Equal(0.0, Vector3d.XAxis.GetAngleTo(default));
        }

        [Theory]
        [InlineData(0, 0, 4.71238898038469)]
        [InlineData(1e-10, 5, 1.5707963267948966)]
        [InlineData(1e-11, -1e-11, 4.71238898038469)]
        [InlineData(-1, 0, 3.141592653589793)]
        [InlineData(1, -1, 5.497787143782138)]
        public void TheAngleOfAPlaneVector_IsUpright_WhereItsXIsWithin1e10(double x, double y, double angle) =>
            Assert.Equal(angle, new Vector2d(x, y).Angle);

        [Fact]
        public void Mirroring_TakesTheLineAndTheNormalAsTheyAre()
        {
            Assert.Equal(new Vector2d(-25, 50), new Vector2d(1, 2).Mirror(new Vector2d(0, 5)));
            Assert.Equal(new Vector3d(1, 2, -147), new Vector3d(1, 2, 3).Mirror(new Vector3d(0, 0, 5)));
            Assert.Equal(new Vector2d(-2, 1), new Vector2d(1, 2).GetPerpendicularVector());
        }

        [Fact]
        public void ProjectingAlongThePlane_GivesInfinitiesAndNoError()
        {
            var vector = new Vector3d(1, 2, 3);
            Vector3d along = vector.ProjectTo(Vector3d.ZAxis, Vector3d.XAxis);

            Assert.Equal(new Vector3d(-2, 2, 0), vector.ProjectTo(Vector3d.ZAxis, new Vector3d(1, 0, 1)));
            Assert.Equal(double.NegativeInfinity, along.X);
            Assert.True(double.IsNaN(vector.OrthoProjectTo(default).X));
            Assert.Equal(double.PositiveInfinity, (vector / 0).X);
        }

        [Fact]
        public void AQuarterTurnOfAPoint_IsAboutItsCentre()
        {
            Point2d turned = new Point2d(1, 2).RotateBy(Math.PI / 2, new Point2d(1, 0));
            Point3d solid = new Point3d(1, 2, 3).RotateBy(Math.PI / 2, new Vector3d(0, 0, 5), new Point3d(1, 0, 0));

            Assert.True(turned.IsEqualTo(new Point2d(-1, 0)));
            Assert.True(solid.IsEqualTo(new Point3d(-1, 0, 3)));
        }

        [Fact]
        public void Indexes_AndArrays_RefuseAsAutoCadDoes()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new Point3d(1, 2, 3)[3]);
            Assert.Throws<ArgumentOutOfRangeException>(() => new Vector2d(1, 2)[2]);
            Assert.Throws<IndexOutOfRangeException>(() => new Point3d(new double[] { 1, 2 }));
            Assert.Equal(new Point3d(1, 2, 3), new Point3d(new double[] { 1, 2, 3, 4 }));
        }
    }
}
