using System;
using System.Runtime.CompilerServices;

namespace OpenCAD2D.Geometry
{
    /// <summary>
    /// A transformation of a plane, three rows of three numbers, as AutoCAD's <c>Matrix2d</c>: the translation stands in the
    /// last column and <c>a * b</c> does b first.
    /// </summary>
    /// <remarks>
    /// <c>new Matrix2d()</c> is all noughts. <c>==</c> and <see cref="IsEqualTo(Matrix2d)"/> compare the two axes and the
    /// origin as vectors, by the tolerance's vector value, and do not read the last row.
    /// </remarks>
    public partial struct Matrix2d : IFormattable
    {
        // What AutoCAD 2021 allows a conformal matrix to be off by, whatever the tolerance is.
        private const double Conformal = 1e-7;

        private readonly double _m00,
            _m01,
            _m02,
            _m10,
            _m11,
            _m12,
            _m20,
            _m21,
            _m22;

        /// <summary>
        /// Makes a matrix of 9 numbers, row by row. Fewer throw; of more the first 9 are taken.
        /// </summary>
        /// <param name="data">The numbers.</param>
        public Matrix2d(double[] data)
        {
            _m00 = data[0];
            _m01 = data[1];
            _m02 = data[2];
            _m10 = data[3];
            _m11 = data[4];
            _m12 = data[5];
            _m20 = data[6];
            _m21 = data[7];
            _m22 = data[8];
        }

        // The two axes and the origin of an affine matrix, its columns.
        private Matrix2d(Vector2d x, Vector2d y, Vector2d origin)
        {
            _m00 = x.X;
            _m10 = x.Y;
            _m20 = 0.0;
            _m01 = y.X;
            _m11 = y.Y;
            _m21 = 0.0;
            _m02 = origin.X;
            _m12 = origin.Y;
            _m22 = 1.0;
        }

        // The product written out, without an array between: tools multiply in loops.
        private Matrix2d(in Matrix2d a, in Matrix2d b)
        {
            _m00 = (a._m00 * b._m00) + (a._m01 * b._m10) + (a._m02 * b._m20);
            _m01 = (a._m00 * b._m01) + (a._m01 * b._m11) + (a._m02 * b._m21);
            _m02 = (a._m00 * b._m02) + (a._m01 * b._m12) + (a._m02 * b._m22);
            _m10 = (a._m10 * b._m00) + (a._m11 * b._m10) + (a._m12 * b._m20);
            _m11 = (a._m10 * b._m01) + (a._m11 * b._m11) + (a._m12 * b._m21);
            _m12 = (a._m10 * b._m02) + (a._m11 * b._m12) + (a._m12 * b._m22);
            _m20 = (a._m20 * b._m00) + (a._m21 * b._m10) + (a._m22 * b._m20);
            _m21 = (a._m20 * b._m01) + (a._m21 * b._m11) + (a._m22 * b._m21);
            _m22 = (a._m20 * b._m02) + (a._m21 * b._m12) + (a._m22 * b._m22);
        }

        /// <summary>Gets one number.</summary>
        /// <param name="row">The row, 0 to 2.</param>
        /// <param name="column">The column, 0 to 2.</param>
        /// <exception cref="ArgumentOutOfRangeException">Outside the three rows or columns.</exception>
        [IndexerName("ElementAt")]
        public double this[int row, int column]
        {
            get
            {
                if ((uint)row > 2)
                {
                    throw new ArgumentOutOfRangeException(nameof(row));
                }

                if ((uint)column > 2)
                {
                    throw new ArgumentOutOfRangeException(nameof(column));
                }

                return Unsafe.Add(ref Unsafe.AsRef(in _m00), (row * 3) + column);
            }
        }

        /// <summary>Gets the move of the matrix: the first two numbers of the last column.</summary>
        public Vector2d Translation => new(_m02, _m12);

        /// <summary>Gets the coordinate system the matrix brings the world's to: its origin and its two axes.</summary>
        public CoordinateSystem2d CoordinateSystem2d => new(new Point2d(_m02, _m12), X, Y);

        private Vector2d X => new(_m00, _m10);

        private Vector2d Y => new(_m01, _m11);

        /// <summary>A matrix that moves by a vector.</summary>
        /// <param name="vector">The way.</param>
        /// <returns>The matrix.</returns>
        public static Matrix2d Displacement(Vector2d vector) => new(Vector2d.XAxis, Vector2d.YAxis, vector);

        /// <summary>A matrix that turns about a point.</summary>
        /// <param name="angle">Radians, counterclockwise.</param>
        /// <param name="center">The point that stays.</param>
        /// <returns>The matrix.</returns>
        public static Matrix2d Rotation(double angle, Point2d center)
        {
            double cos = Math.Cos(angle);
            double sin = Math.Sin(angle);
            return About(new Vector2d(cos, sin), new Vector2d(-sin, cos), center);
        }

        /// <summary>A matrix that scales evenly from a point.</summary>
        /// <param name="scaleAll">The factor.</param>
        /// <param name="center">The point that stays.</param>
        /// <returns>The matrix.</returns>
        public static Matrix2d Scaling(double scaleAll, Point2d center) =>
            About(new Vector2d(scaleAll, 0.0), new Vector2d(0.0, scaleAll), center);

        /// <summary>A matrix that reflects in a line.</summary>
        /// <param name="line">The line.</param>
        /// <returns>The matrix.</returns>
        public static Matrix2d Mirroring(Line2d line)
        {
            Matrix3d turn = Matrix3d.Mirroring(new Line3d(Curve2d.Up(line.PointOnLine), Curve2d.Up(line.Direction)));
            return new Matrix2d(
                new[] { turn[0, 0], turn[0, 1], turn[0, 3], turn[1, 0], turn[1, 1], turn[1, 3], 0.0, 0.0, 1.0 }
            );
        }

        /// <summary>A matrix that reflects through a point: half a turn about it.</summary>
        /// <param name="point">The point.</param>
        /// <returns>The matrix.</returns>
        public static Matrix2d Mirroring(Point2d point) => Rotation(Math.PI, point);

        /// <summary>The matrix that brings one coordinate system onto another.</summary>
        /// <param name="fromOrigin">The origin of the first.</param>
        /// <param name="fromE0">Its X axis.</param>
        /// <param name="fromE1">Its Y axis.</param>
        /// <param name="toOrigin">The origin of the second.</param>
        /// <param name="toE0">Its X axis.</param>
        /// <param name="toE1">Its Y axis.</param>
        /// <returns>The matrix; NaN where the first system has no inverse, as AutoCAD's.</returns>
        public static Matrix2d AlignCoordinateSystem(
            Point2d fromOrigin,
            Vector2d fromE0,
            Vector2d fromE1,
            Point2d toOrigin,
            Vector2d toE0,
            Vector2d toE1
        )
        {
            var from = new Matrix2d(fromE0, fromE1, fromOrigin.GetAsVector());
            var to = new Matrix2d(toE0, toE1, toOrigin.GetAsVector());
            return to * from.Inverse();
        }

        /// <summary>The product: what b does, then what a does.</summary>
        /// <param name="a">The second transformation.</param>
        /// <param name="b">The first.</param>
        public static Matrix2d operator *(Matrix2d a, Matrix2d b) => new(in a, in b);

        /// <summary>Whether two matrices are equal within <see cref="Tolerance.Global"/>.</summary>
        /// <param name="a">A matrix.</param>
        /// <param name="b">Another.</param>
        public static bool operator ==(Matrix2d a, Matrix2d b) => a.IsEqualTo(b);

        /// <summary>Whether two matrices differ by more than <see cref="Tolerance.Global"/> allows.</summary>
        /// <param name="a">A matrix.</param>
        /// <param name="b">Another.</param>
        public static bool operator !=(Matrix2d a, Matrix2d b) => !a.IsEqualTo(b);

        /// <summary>
        /// The product <c>matrix * this</c>, the given matrix working after this one, as AutoCAD's <c>Multiply</c> does.
        /// </summary>
        /// <param name="matrix">The other matrix.</param>
        /// <returns>The product.</returns>
        public Matrix2d Multiply(Matrix2d matrix) => matrix * this;

        /// <summary>The product with a matrix that works first: this * right.</summary>
        /// <param name="rightSide">The other matrix.</param>
        /// <returns>The product.</returns>
        public Matrix2d PostMultiplyBy(Matrix2d rightSide) => this * rightSide;

        /// <summary>The product with a matrix that works after this one: left * this.</summary>
        /// <param name="leftSide">The other matrix.</param>
        /// <returns>The product.</returns>
        public Matrix2d PreMultiplyBy(Matrix2d leftSide) => leftSide * this;

        /// <summary>The rows made columns.</summary>
        /// <returns>The new matrix.</returns>
        public Matrix2d Transpose() => new(new[] { _m00, _m10, _m20, _m01, _m11, _m21, _m02, _m12, _m22 });

        /// <summary>
        /// The determinant of the two rows and columns that turn and scale, as AutoCAD's: the third ones are not read.
        /// </summary>
        /// <returns>The determinant.</returns>
        public double GetDeterminant() => (_m00 * _m11) - (_m01 * _m10);

        /// <summary>
        /// The matrix that undoes this one. One that has none gives infinities and NaN and no error, as AutoCAD's.
        /// </summary>
        /// <returns>The inverse.</returns>
        public Matrix2d Inverse()
        {
            // All nine numbers here, as GetDeterminant does not take them.
            double by = 1.0 / ((_m00 * Cofactor(0, 0)) + (_m01 * Cofactor(0, 1)) + (_m02 * Cofactor(0, 2)));
            var made = new double[9];
            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++)
                {
                    made[(row * 3) + column] = Cofactor(column, row) * by;
                }
            }

            return new Matrix2d(made);
        }

        /// <summary>
        /// Whether the matrix only turns, moves, reflects and scales evenly, nearer than 1e-7, a limit of AutoCAD's own: its X
        /// axis is at least that long, and its Y axis is the X axis a quarter turn further or back, number by number after
        /// both are divided by the X axis' length, with no more than that of it along the X axis. The information given is
        /// not filled in, since it is passed by value in AutoCAD too.
        /// </summary>
        /// <param name="info">Not read and not written.</param>
        /// <returns>True where it is.</returns>
        public bool IsConformal(Matrix2dInfo info)
        {
            double length = X.Length;
            if (!(length >= Conformal))
            {
                return false;
            }

            double turn = GetDeterminant() < 0.0 ? -1.0 : 1.0;
            return Math.Abs((_m01 + (turn * _m10)) / length) < Conformal
                && Math.Abs((_m11 - (turn * _m00)) / length) < Conformal
                && Math.Abs(X.DotProduct(Y)) / length < Conformal;
        }

        /// <summary>Whether an axis has no length or the two run one way or opposite ways.</summary>
        /// <returns>True where so, by <see cref="Tolerance.Global"/>.</returns>
        public bool IsSingular() => IsSingular(Tolerance.Global);

        /// <summary>Whether an axis has no length or the two run one way or opposite ways.</summary>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where so.</returns>
        public bool IsSingular(Tolerance tolerance) =>
            X.IsZeroLength(tolerance) || Y.IsZeroLength(tolerance) || X.IsParallelTo(Y, tolerance);

        /// <summary>Whether the two axes stand square, by <see cref="Tolerance.Global"/>.</summary>
        /// <returns>True where they do.</returns>
        public bool IsScaledOrtho() => IsScaledOrtho(Tolerance.Global);

        /// <summary>Whether the two axes stand square; one of no length stands square to the other.</summary>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they do.</returns>
        public bool IsScaledOrtho(Tolerance tolerance) => X.IsPerpendicularTo(Y, tolerance);

        /// <summary>Whether the axes stand square and are of one length, by <see cref="Tolerance.Global"/>.</summary>
        /// <returns>True where they do.</returns>
        public bool IsUniscaledOrtho() => IsUniscaledOrtho(Tolerance.Global);

        /// <summary>Whether the axes stand square and are of one length.</summary>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they do.</returns>
        public bool IsUniscaledOrtho(Tolerance tolerance) =>
            IsScaledOrtho(tolerance) && Math.Abs(Y.Length - X.Length) <= tolerance.EqualVector;

        /// <summary>The length of the first row, as AutoCAD's: the factor of an even scaling.</summary>
        /// <returns>The length.</returns>
        public double GetScale() => Math.Sqrt((_m00 * _m00) + (_m01 * _m01));

        /// <summary>Whether two matrices are equal within <see cref="Tolerance.Global"/>.</summary>
        /// <param name="a">The other matrix.</param>
        /// <returns>True where they are.</returns>
        public bool IsEqualTo(Matrix2d a) => IsEqualTo(a, Tolerance.Global);

        /// <summary>Whether the two axes and the origin of two matrices are equal as vectors.</summary>
        /// <param name="a">The other matrix.</param>
        /// <param name="tolerance">Its <see cref="Tolerance.EqualVector"/> is taken for all three.</param>
        /// <returns>True where they are.</returns>
        public bool IsEqualTo(Matrix2d a, Tolerance tolerance) =>
            X.IsEqualTo(a.X, tolerance)
            && Y.IsEqualTo(a.Y, tolerance)
            && Translation.IsEqualTo(a.Translation, tolerance);

        /// <summary>The 9 numbers row by row.</summary>
        /// <returns>The numbers.</returns>
        public double[] ToArray() => new[] { _m00, _m01, _m02, _m10, _m11, _m12, _m20, _m21, _m22 };

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is Matrix2d other && IsEqualTo(other);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(X, Y, Translation);

        /// <summary>Writes the matrix row by row: "((1,0,0),(0,1,0),(0,0,1))".</summary>
        /// <returns>The text.</returns>
        public override string ToString() => ToString(null, null);

        /// <summary>Writes the matrix with a culture.</summary>
        /// <param name="provider">The culture; null for the current one.</param>
        /// <returns>The text.</returns>
        public string ToString(IFormatProvider provider) => ToString(null, provider);

        /// <summary>Writes the matrix with a number format and a culture.</summary>
        /// <param name="format">The format of each number; null for 15 digits.</param>
        /// <param name="provider">The culture; null for the current one.</param>
        /// <returns>The text.</returns>
        public string ToString(string format, IFormatProvider provider) =>
            "("
            + NumberText.Triple(_m00, _m01, _m02, format, provider)
            + ","
            + NumberText.Triple(_m10, _m11, _m12, format, provider)
            + ","
            + NumberText.Triple(_m20, _m21, _m22, format, provider)
            + ")";

        internal Point2d Apply(Point2d point)
        {
            double x = (_m00 * point.X) + (_m01 * point.Y) + _m02;
            double y = (_m10 * point.X) + (_m11 * point.Y) + _m12;
            double w = (_m20 * point.X) + (_m21 * point.Y) + _m22;
            if (w == 1.0)
            {
                return new Point2d(x, y);
            }

            double by = 1.0 / w;
            return new Point2d(x * by, y * by);
        }

        internal Vector2d Apply(Vector2d vector) =>
            new((_m00 * vector.X) + (_m01 * vector.Y), (_m10 * vector.X) + (_m11 * vector.Y));

        // A matrix of two axes that keeps one point where it is.
        private static Matrix2d About(Vector2d x, Vector2d y, Point2d center)
        {
            Vector2d at = center.GetAsVector();
            return new Matrix2d(x, y, at - ((x * at.X) + (y * at.Y)));
        }

        private double Cofactor(int row, int column)
        {
            int first = (row + 1) % 3;
            int second = (row + 2) % 3;
            int left = (column + 1) % 3;
            int right = (column + 2) % 3;
            return (this[first, left] * this[second, right]) - (this[first, right] * this[second, left]);
        }
    }
}
