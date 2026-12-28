using System;
using OpenCAD2D.Geometry;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Matrices, scales and coordinate systems as AutoCAD 2021 answers for them, to the last bit where given.</summary>
    public sealed class GeometryMatrixTests
    {
        private static Matrix3d Three(double a, double b, double c, double d, double e, double f) =>
            new(new[] { a, b, c, 0, d, e, f, 0, 0, 0, 1, 0, 0, 0, 0, 1 });

        [Fact]
        public void ANewMatrix_IsAllNoughts_AndTooManyNumbersGiveThatToo()
        {
            Assert.Equal(new double[16], new Matrix3d().ToArray());
            Assert.Equal(new double[16], new Matrix3d(new double[17]).ToArray());
            Assert.Equal(new double[9], new Matrix2d(new double[10]).ToArray());
            Assert.Throws<IndexOutOfRangeException>(() => new Matrix3d(new double[15]));
            Assert.Throws<ArgumentOutOfRangeException>(() => Matrix3d.Identity[0, 4]);
            Assert.Equal(1.0, Matrix3d.Identity[3, 3]);
        }

        [Fact]
        public void AQuarterTurn_IsMadeByTheQuaternionOfHalfTheAngle()
        {
            Matrix3d turn = Matrix3d.Rotation(Math.PI / 2, Vector3d.ZAxis, new Point3d(1, 2, 3));

            Assert.Equal(-2.2204460492503131E-16, turn[0, 0]);
            Assert.Equal(-1.0000000000000002, turn[0, 1]);
            Assert.Equal(3.0000000000000009, turn[0, 3]);
            Assert.Equal(1.0000000000000002, turn[1, 3]);
            Assert.True(Matrix3d.Rotation(1, default, new Point3d(1, 2, 3)) == Matrix3d.Identity);
        }

        [Fact]
        public void TheProducts_WorkTheRightOneFirst_AndMatrix2dMultiplyTheOtherWayRound()
        {
            Matrix2d move = Matrix2d.Displacement(new Vector2d(1, 2));
            Matrix2d turn = Matrix2d.Rotation(Math.PI / 2, Point2d.Origin);

            Assert.True(((move * turn) * new Point2d(1, 0)).IsEqualTo(new Point2d(1, 3)));
            Assert.True((move.Multiply(turn) * new Point2d(1, 0)).IsEqualTo(new Point2d(-2, 2)));
            Assert.True(move.PostMultiplyBy(turn) == move * turn);
            Assert.True(move.PreMultiplyBy(turn) == turn * move);
        }

        [Fact]
        public void TheInverseOfWhatHasNone_IsTheIdentityInSpace_AndNotANumberInThePlane()
        {
            Assert.True(new Matrix3d().Inverse() == Matrix3d.Identity);
            Assert.True(Matrix3d.Scaling(3e-11, Point3d.Origin).Inverse() == Matrix3d.Identity);
            Assert.Equal(1e10, Matrix3d.Scaling(1e-10, Point3d.Origin).Inverse()[0, 0]);
            Assert.True(double.IsNaN(new Matrix2d().Inverse()[0, 0]));
        }

        [Fact]
        public void AMatrixWithALastRow_IsInvertedByEliminationAndDividesAPoint()
        {
            var matrix = new Matrix3d(new double[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 1, 0, 0, 1 });
            Point3d divided = new Point3d(10, 20, 30).TransformBy(matrix);

            Assert.Equal(0.90909090909090917, divided.X);
            Assert.True((matrix * matrix.Inverse()).IsEqualTo(Matrix3d.Identity));
            Assert.Equal(-1.0, (matrix.Inverse())[3, 0]);
            Assert.Equal(new Vector3d(10, 20, 30), new Vector3d(10, 20, 30).TransformBy(matrix));
        }

        [Fact]
        public void TheDeterminant_DoesNotReadTheLastRow()
        {
            var matrix = new Matrix3d(new double[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 12, 13, 14, 15, 17, 19 });

            Assert.Equal(-4.0, matrix.GetDeterminant());
        }

        [Fact]
        public void Singular_IsAnAxisOfNoLengthOrTwoThatRunAsOne()
        {
            var flat = new Matrix3d(new double[] { 1, 0, 1, 0, 0, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 1 });

            Assert.False(flat.IsSingular());
            Assert.True(Three(1, -1, 0, 1, -1, 0).IsSingular());
            Assert.True(new Matrix3d().IsSingular());
            Assert.False(Matrix3d.Scaling(1e-5, Point3d.Origin).IsSingular());
        }

        [Fact]
        public void OrthoAndScale_AreOfTheColumns_AndThePlanesScaleOfTheFirstRow()
        {
            Matrix3d rows = Three(1, 2, 0, -1, 0.5, 0);

            Assert.False(rows.IsScaledOrtho());
            Assert.Equal(2.0615528128088303, rows.GetScale());
            Assert.Equal(2.2360679774997898, new Matrix2d(new double[] { 1, 2, 0, -1, 0.5, 0, 0, 0, 1 }).GetScale());
            Assert.True(Matrix3d.Scaling(3, Point3d.Origin).IsUniscaledOrtho());
            Assert.Equal(3.0, Matrix3d.Scaling(-3, Point3d.Origin).Normal);
            Assert.True(Matrix2d.Rotation(0.3, Point2d.Origin).IsConformal(default));
            Assert.False(new Matrix2d(new double[] { 1, 1e-6, 0, 0, 1, 0, 0, 0, 1 }).IsConformal(default));
        }

        [Fact]
        public void Equality_IsOfTheAxesAndTheOrigin_NotOfTheLastRow()
        {
            var last = new Matrix3d(new double[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 100, 0, 0, 1 });

            Assert.True(Matrix3d.Identity == last);
            Assert.False(Matrix3d.Identity == Matrix3d.Displacement(new Vector3d(2e-12, 0, 0)));
            Assert.True(
                Matrix3d.Identity.IsEqualTo(Matrix3d.Displacement(new Vector3d(1.5, 0, 0)), new Tolerance(2, 1))
            );
        }

        [Fact]
        public void TheObjectCoordinates_OfANormalAreTheArbitraryAxis_AndAPlaneTakesThem()
        {
            var plane = new Plane(new Point3d(1, 2, 3), new Vector3d(2, 0, 0), new Vector3d(1, 1, 0));

            Assert.True(Matrix3d.PlaneToWorld(plane) == Matrix3d.Displacement(new Vector3d(1, 2, 3)));
            Assert.Equal(-1.0, Matrix3d.PlaneToWorld(Vector3d.ZAxis.Negate())[0, 0]);
            Assert.True(
                (Matrix3d.WorldToPlane(new Vector3d(1, 1, 1)) * Matrix3d.PlaneToWorld(new Vector3d(1, 1, 1))).IsEqualTo(
                    Matrix3d.Identity,
                    new Tolerance(1e-12, 1e-12)
                )
            );
        }

        [Fact]
        public void Aligning_BringsOneSystemOntoAnother_AndASingularFirstOneIsLeftOut()
        {
            Matrix3d turned = Matrix3d.AlignCoordinateSystem(
                new Point3d(1, 0, 0),
                Vector3d.XAxis,
                Vector3d.YAxis,
                Vector3d.ZAxis,
                new Point3d(0, 2, 0),
                Vector3d.YAxis * 2,
                Vector3d.XAxis * -2,
                Vector3d.ZAxis * 2
            );

            Assert.Equal(new Point3d(0, 4, 0), new Point3d(2, 0, 0).TransformBy(turned));
        }

        [Fact]
        public void TheFactorsOfAMatrix_AreItsColumnsLengths_AndGetMatrixEndsInNought()
        {
            Scale3d plain = Scale3d.ExtractScale(new Scale3d(-2, 3, 4).GetMatrix());

            Assert.Equal(new Scale3d(2, 3, -4), plain);
            Assert.Equal(new Scale2d(-1, 1), Scale2d.ExtractScale(new Scale2d(1, -1).GetMatrix()));
            Assert.Equal(0.0, new Scale3d(2).GetMatrix()[3, 3]);
            Assert.True(new Scale3d(-2, 2, 2).IsProportional());
            Assert.False(new Scale3d(1, 1.8, 2.6).IsProportional(new Tolerance(1, 0)));
        }

        [Fact]
        public void ABuilder_ChangesOneNumber()
        {
            var builder = new Matrix3dBuilder(Matrix3d.Identity) { [0, 3] = 9 };

            Assert.Equal(new Vector3d(9, 0, 0), builder.ToMatrix3d().Translation);
            Assert.Throws<ArgumentOutOfRangeException>(() => builder[4, 0]);
            Assert.Equal(new double[9], new Matrix2dBuilder().ToMatrix2d().ToArray());
        }

        [Fact]
        public void ACoordinateSystem_KeepsItsAxes_AndItsZIsTheirCross()
        {
            var system = new CoordinateSystem3d(Point3d.Origin, new Vector3d(2, 0, 0), new Vector3d(1, 3, 0));

            Assert.Equal(new Vector3d(1, 3, 0), system.Yaxis);
            Assert.Equal(new Vector3d(0, 0, 6), system.Zaxis);
        }
    }
}
