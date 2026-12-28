using System;
using System.Collections;
using System.Globalization;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>What the review of the geometry values found, each number as AutoCAD 2021 gave it.</summary>
    public class GeometryReviewTests
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        [Fact]
        public void EqualityComparesTheSquares()
        {
            // The square root of 3, squared, is just under 3.
            var within = new Tolerance(Math.Sqrt(3), Math.Sqrt(3));
            Assert.False(new Point3d(1, 1, 1).IsEqualTo(Point3d.Origin, within));
            Assert.False(new Vector3d(1, 1, 1).IsEqualTo(default, within));
            Assert.False(new Vector3d(1, 1, 1).IsZeroLength(within));

            // A tolerance below nought counts as far as the one above it.
            var below = new Tolerance(-1, -1);
            Assert.True(new Point3d(0, 0, 0).IsEqualTo(new Point3d(0.5, 0, 0), below));
            Assert.True(new Point2d(0, 0).IsEqualTo(new Point2d(0.5, 0), below));
            Assert.True(new Vector3d(1, 0, 0).IsEqualTo(new Vector3d(1.5, 0, 0), below));
            Assert.True(new Vector2d(0.5, 0).IsZeroLength(below));
            Assert.True(new Scale3d(1).IsEqualTo(new Scale3d(2), below));
            Assert.True(new Scale2d(1).IsEqualTo(new Scale2d(2), below));

            // But a vector is made of length 1 by the number as it is.
            Assert.Equal(1.0, new Vector3d(0.5, 0, 0).GetNormal(below).X);
        }

        [Theory]
        [InlineData(0.5, 2.0, false)]
        [InlineData(0.5000000001, 2.0, true)]
        [InlineData(1.0, 1.0, true)]
        [InlineData(1.0, -0.1, true)]
        [InlineData(3.0, 2.0, true)]
        [InlineData(4.0, 2.0, false)]
        [InlineData(1.5, 0.4, false)]
        public void AUnitVectorIsLongerThanAHalf(double length, double tolerance, bool unit)
        {
            var within = new Tolerance(tolerance, 1);
            Assert.Equal(unit, new Vector3d(length, 0, 0).IsUnitLength(within));
            Assert.Equal(unit, new Vector2d(0, length).IsUnitLength(within));
        }

        [Fact]
        public void ATurnAboutHardlyAnyAxisTurnsByWhatItHas()
        {
            Matrix3d turn = Matrix3d.Rotation(1, new Vector3d(0, 0, 1e-12), new Point3d(1, 2, 3));
            Assert.Equal(-8.4147098480789648e-13, turn[0, 1]);
            Assert.Equal(1.6829870830292748e-12, turn[0, 3]);
            Assert.Equal(-8.4147098480789646e-21, Matrix3d.Rotation(1, new Vector3d(0, 0, 1e-20), default)[0, 1]);
            Assert.True(Matrix3d.Rotation(1, default, new Point3d(1, 2, 3)) == Matrix3d.Identity);
        }

        [Fact]
        public void TheAxesOfANormalAlongZAreTheWorlds()
        {
            // 49 made of length 1 is a hair under 1; 2e-11 off the axis is not along it.
            Assert.Equal(Matrix3d.Identity.ToArray(), Matrix3d.PlaneToWorld(new Vector3d(0, 0, 49)).ToArray());
            Assert.Equal(Matrix3d.Identity.ToArray(), Matrix3d.PlaneToWorld(new Vector3d(1e-11, 0, 49)).ToArray());
            Assert.Equal(Matrix3d.Identity.ToArray(), Matrix3d.WorldToPlane(new Vector3d(0, 0, 49)).ToArray());
            Assert.Equal(2.0408163265306123e-11, Matrix3d.PlaneToWorld(new Vector3d(0, 1e-9, 49))[1, 2]);
            Assert.Equal(-0.99999999999999989, Matrix3d.PlaneToWorld(new Vector3d(0, 0, -49))[2, 2]);
        }

        [Fact]
        public void TheDeterminantOfAPlanesMatrixIsOfItsTwoAxes()
        {
            var matrix = new Matrix2d(new double[] { 2, 3, 5, 7, 11, 13, 17, 19, 23 });
            Assert.Equal(1.0, matrix.GetDeterminant());

            // The inverse takes all nine numbers.
            Assert.True(Math.Abs((matrix * matrix.Inverse())[2, 2] - 1.0) < 1e-12);
        }

        [Theory]
        [InlineData(1e-7, 0, 0, true)]
        [InlineData(1e-8, 0, 0, false)]
        [InlineData(1, 0, 0.9e-7, true)]
        [InlineData(1, 0, 1.2e-7, false)]
        [InlineData(1, 2e-7, 0, false)]
        [InlineData(1e6, 0, 3e-8, true)]
        public void WhatIsConformal(double size, double longer, double shear, bool conformal)
        {
            var matrix = new Matrix2d(new[] { size, size * shear, 0, 0, size * (1 + longer), 0, 0, 0, 1.0 });
            bool expected = conformal && size * shear <= 1e-7;
            Assert.Equal(expected, matrix.IsConformal(default));
        }

        [Fact]
        public void AConformalMatrixIsJudgedNumberByNumber()
        {
            // At 45 degrees each of the two numbers is off by 0.7 of the difference of the lengths.
            double half = Math.Sqrt(0.5);
            double longer = half * (1 + 1.1e-7);
            var matrix = new Matrix2d(new[] { half, -longer, 0, half, longer, 0, 0, 0, 1.0 });
            Assert.True(matrix.IsConformal(default));
        }

        [Fact]
        public void ARangeAsWideAsItsToleranceIsNotOneNumber()
        {
            Assert.False(new Interval(1, 1.25, 0.25).IsSingleton);
            Assert.Equal(0.25, new Interval(1, 1.25, 0.25).Length);
            Assert.False(new Interval(1, 1, 0).IsSingleton);
            Assert.True(new Interval(1, 1.2, 0.25).IsSingleton);
        }

        [Fact]
        public void PostMultiplyingAPlanesScaleChangesItAndAnswersWhatItWas()
        {
            var scale = new Scale2d(2, 3);
            Scale2d answer = scale.PostMultiplyBy(new Scale2d(5, 7));
            Assert.Equal(new Scale2d(2, 3).ToArray(), answer.ToArray());
            Assert.Equal(new Scale2d(10, 21).ToArray(), scale.ToArray());
        }

        [Fact]
        public void ABoxTakesAPointPastOneThatIsNoNumber()
        {
            var box = new Extents3d();
            box.AddPoint(new Point3d(double.NaN, 1, 1));
            box.AddPoint(new Point3d(2, 2, 2));
            Assert.Equal(new[] { 2.0, 1, 1 }, box.MinPoint.ToArray());
            Assert.Equal(new[] { 2.0, 2, 2 }, box.MaxPoint.ToArray());

            var other = new Extents3d();
            other.AddPoint(new Point3d(double.NaN, 1, 1));
            other.AddExtents(new Extents3d(new Point3d(0, 0, 0), new Point3d(1, 1, 1)));
            Assert.Equal(new[] { 0.0, 0, 0 }, other.MinPoint.ToArray());
        }

        [Theory]
        [InlineData(2.675, "F2", "2.68")]
        [InlineData(1.005, "F2", "1.01")]
        [InlineData(0.125, "F2", "0.13")]
        [InlineData(2.5, "F0", "3")]
        [InlineData(2.675, "0.00", "2.68")]
        [InlineData(2.675, "N2", "2.68")]
        [InlineData(2.675, "G3", "2.68")]
        [InlineData(4503599627370495.5, "F3", "4503599627370500.000")]
        [InlineData(1234567.891, "F15", "1234567.891000000000000")]
        [InlineData(1.0 / 3, "R", "0.33333333333333331")]
        [InlineData(0.1, "R", "0.1")]
        [InlineData(1e15, "R", "1E+15")]
        [InlineData(9.9999999999999995e-21, "E15", "1.000000000000000E-020")]
        [InlineData(double.PositiveInfinity, "F2", "∞")]
        [InlineData(double.PositiveInfinity, null, "∞")]
        public void NumbersAreWrittenAsAutoCadsRuntimeWroteThem(double value, string format, string text)
        {
            var english = new CultureInfo("en-US", false);
            Assert.Equal(
                "(" + text + ",",
                new Point3d(value, 0, 0).ToString(format, english).Substring(0, text.Length + 2)
            );
        }

        [Fact]
        public void TheInvariantCultureWritesInfinityAsAWord() =>
            Assert.Equal(
                "(Infinity,-Infinity,NaN)",
                new Point3d(double.PositiveInfinity, double.NegativeInfinity, double.NaN).ToString(Invariant)
            );

        [Fact]
        public void AListOfNumbersTakesNothingAtItsEnd()
        {
            var numbers = new DoubleCollection();
            Assert.Throws<ArgumentOutOfRangeException>(() => numbers.Insert(0, 1));
            numbers.Add(1);
            Assert.Throws<ArgumentOutOfRangeException>(() => numbers.Insert(1, 2));
            numbers.Insert(0, 2);
            Assert.Equal(new[] { 2.0, 1 }, numbers.ToArray());

            // A list of points of space takes one there.
            var points = new Point3dCollection();
            points.Insert(0, Point3d.Origin);
            Assert.Single(points);
        }

        [Fact]
        public void AMatrixOfMoreNumbersTakesTheFirst()
        {
            var numbers = new double[20];
            for (int i = 0; i < numbers.Length; i++)
            {
                numbers[i] = i + 1;
            }

            Assert.Equal(16.0, new Matrix3d(numbers)[3, 3]);
            Assert.Equal(9.0, new Matrix2d(numbers)[2, 2]);
        }

        [Fact]
        public void ARangeTheWrongWayRoundAndRangesThatOnlyTouch()
        {
            var wrong = new Interval(4, 1, 0);
            Assert.False(wrong.Contains(wrong));
            Assert.True(new Interval(1, 4, 0).Contains(wrong));
            Assert.False(new Interval(1, 4, 0).IsContinuousAtUpper(new Interval(4, 9, 0.25)));
            Assert.True(new Interval(1, 4, 0.25).IsContinuousAtUpper(new Interval(4, 9, 0)));
            Assert.Null(new Interval(1, 4, 0).IntersectWith(new Interval(4.25, 9, 0.25)));
            Assert.Equal(4.25, new Interval(1, 4, 0.25).IntersectWith(new Interval(4.25, 9, 0.25)).LowerBound);
            Assert.Null(new Interval(1, 4, 0).IntersectWith(new Interval(3, 2, 0.25)));
        }

        [Fact]
        public void RoomOfNoughtIsNotTaken()
        {
            var numbers = new DoubleCollection(4) { };
            numbers.Capacity = 0;
            Assert.Equal(4, numbers.Capacity);
            numbers.TrimToSize();
            Assert.Equal(0, numbers.Capacity);
        }

        [Fact]
        public void ATurnedMatrixIsNotToldByItsDirectionsWithAToleranceBelowNought()
        {
            var below = new Tolerance(-0.1, -0.1);
            Assert.False(Vector3d.XAxis.IsParallelTo(Vector3d.XAxis, below));
            Assert.False(Vector2d.XAxis.IsCodirectionalTo(Vector2d.XAxis, below));
        }

        [Fact]
        public void PlanesAreToldByTheNumbersOfTheToleranceAsAutoCadTellsThem()
        {
            var plane = new Plane();
            var wall = new Plane(Point3d.Origin, Vector3d.XAxis);

            // A tolerance of 1 does not make a plane's normal of length 1 none.
            Assert.True(plane.IsCoplanarTo(plane, new Tolerance(1, 1)));

            // The line two planes meet in has to be longer than the tolerance to have a direction.
            Assert.Equal(Point3d.Origin, plane.ClosestPointToPlanarEntity(wall, new Tolerance(1, 1))[0]);
        }

        [Fact]
        public void TwoRangesThatTheOtherCallsApartMayStillHaveAPart()
        {
            var first = new Interval(-3, -3, 1);
            var second = new Interval(-2, 3, 0.25);
            Assert.True(first.IsDisjoint(second));
            Assert.Equal(-2.0, first.IntersectWith(second).LowerBound);
        }

        [Theory]
        [InlineData("F", "(1.50,2.00,3.00)")]
        [InlineData("N", "(1.50,2.00,3.00)")]
        [InlineData("r", "(1.5,2,3)")]
        public void AFormatWithoutPlacesHasTwo(string format, string text) =>
            Assert.Equal(text, new Point3d(1.5, 2, 3).ToString(format, new CultureInfo("en-US", false)));

        [Theory]
        [InlineData(12, 1e-10, true)]
        [InlineData(12, 2e-10, false)]
        [InlineData(14, -5e-11, true)]
        [InlineData(15, 1e-12, true)]
        [InlineData(15, 1e-10, false)]
        public void AMatrixWhoseLastRowIsAHairOffIsInvertedAsIfItWereNot(int at, double hair, bool without)
        {
            var numbers = new double[] { 0, -1, 0, 100, 1, 0, 0, 200, 0, 0, 1, 300, 0, 0, 0, 1 };
            numbers[at] += hair;
            Matrix3d inverse = new Matrix3d(numbers).Inverse();
            Assert.Equal(without, inverse[0, 3] == -200.0 && inverse[3, 3] == 1.0);
        }

        [Fact]
        public void AHairInTheLastRowCountsAsNoughtBesideWhatIsNone()
        {
            var numbers = new double[] { 0, -1, 0, 100, 1, 0, 0, 200, 0, 0, 1, 300, 0, 5e-11, 0, 2 };
            Matrix3d inverse = new Matrix3d(numbers).Inverse();
            Assert.Equal(-100.0, inverse[0, 3]);
            Assert.Equal(0.0, inverse[0, 0]);
        }
    }
}
