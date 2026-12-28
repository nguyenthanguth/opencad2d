using System;
using System.Runtime.CompilerServices;

namespace OpenCAD2D.Geometry
{
    /// <summary>
    /// A transformation of space, four rows of four numbers, as AutoCAD's <c>Matrix3d</c>: a point is the column it
    /// multiplies, so the translation stands in the last column and <c>a * b</c> does b first.
    /// </summary>
    /// <remarks>
    /// <c>new Matrix3d()</c> is all noughts, not <see cref="Identity"/>. <c>==</c>, <see cref="Equals(object)"/> and
    /// <see cref="IsEqualTo(Matrix3d)"/> compare the three axes and the origin as vectors, by the tolerance's vector value,
    /// and do not read the last row.
    /// </remarks>
    public partial struct Matrix3d : IFormattable
    {
        // AutoCAD 2021 gives the identity where the determinant is nearer nought than this.
        private const double NoInverse = 1e-30;

        private const double NearEnd = 1e-10;

        private readonly double _m00,
            _m01,
            _m02,
            _m03,
            _m10,
            _m11,
            _m12,
            _m13,
            _m20,
            _m21,
            _m22,
            _m23,
            _m30,
            _m31,
            _m32,
            _m33;

        /// <summary>
        /// Makes a matrix of 16 numbers, row by row. Fewer throw; of more the first 16 are taken.
        /// </summary>
        /// <param name="data">The numbers.</param>
        public Matrix3d(double[] data)
        {
            _m00 = data[0];
            _m01 = data[1];
            _m02 = data[2];
            _m03 = data[3];
            _m10 = data[4];
            _m11 = data[5];
            _m12 = data[6];
            _m13 = data[7];
            _m20 = data[8];
            _m21 = data[9];
            _m22 = data[10];
            _m23 = data[11];
            _m30 = data[12];
            _m31 = data[13];
            _m32 = data[14];
            _m33 = data[15];
        }

        // The three axes and the origin of an affine matrix, its columns.
        private Matrix3d(Vector3d x, Vector3d y, Vector3d z, Vector3d origin)
        {
            _m00 = x.X;
            _m10 = x.Y;
            _m20 = x.Z;
            _m30 = 0.0;
            _m01 = y.X;
            _m11 = y.Y;
            _m21 = y.Z;
            _m31 = 0.0;
            _m02 = z.X;
            _m12 = z.Y;
            _m22 = z.Z;
            _m32 = 0.0;
            _m03 = origin.X;
            _m13 = origin.Y;
            _m23 = origin.Z;
            _m33 = 1.0;
        }

        // The product written out, without an array between: tools multiply in loops.
        private Matrix3d(in Matrix3d a, in Matrix3d b)
        {
            _m00 = (a._m00 * b._m00) + (a._m01 * b._m10) + (a._m02 * b._m20) + (a._m03 * b._m30);
            _m01 = (a._m00 * b._m01) + (a._m01 * b._m11) + (a._m02 * b._m21) + (a._m03 * b._m31);
            _m02 = (a._m00 * b._m02) + (a._m01 * b._m12) + (a._m02 * b._m22) + (a._m03 * b._m32);
            _m03 = (a._m00 * b._m03) + (a._m01 * b._m13) + (a._m02 * b._m23) + (a._m03 * b._m33);
            _m10 = (a._m10 * b._m00) + (a._m11 * b._m10) + (a._m12 * b._m20) + (a._m13 * b._m30);
            _m11 = (a._m10 * b._m01) + (a._m11 * b._m11) + (a._m12 * b._m21) + (a._m13 * b._m31);
            _m12 = (a._m10 * b._m02) + (a._m11 * b._m12) + (a._m12 * b._m22) + (a._m13 * b._m32);
            _m13 = (a._m10 * b._m03) + (a._m11 * b._m13) + (a._m12 * b._m23) + (a._m13 * b._m33);
            _m20 = (a._m20 * b._m00) + (a._m21 * b._m10) + (a._m22 * b._m20) + (a._m23 * b._m30);
            _m21 = (a._m20 * b._m01) + (a._m21 * b._m11) + (a._m22 * b._m21) + (a._m23 * b._m31);
            _m22 = (a._m20 * b._m02) + (a._m21 * b._m12) + (a._m22 * b._m22) + (a._m23 * b._m32);
            _m23 = (a._m20 * b._m03) + (a._m21 * b._m13) + (a._m22 * b._m23) + (a._m23 * b._m33);
            _m30 = (a._m30 * b._m00) + (a._m31 * b._m10) + (a._m32 * b._m20) + (a._m33 * b._m30);
            _m31 = (a._m30 * b._m01) + (a._m31 * b._m11) + (a._m32 * b._m21) + (a._m33 * b._m31);
            _m32 = (a._m30 * b._m02) + (a._m31 * b._m12) + (a._m32 * b._m22) + (a._m33 * b._m32);
            _m33 = (a._m30 * b._m03) + (a._m31 * b._m13) + (a._m32 * b._m23) + (a._m33 * b._m33);
        }

        /// <summary>Gets the matrix that changes nothing.</summary>
        public static Matrix3d Identity => new(Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis, default);

        /// <summary>Gets one number.</summary>
        /// <param name="row">The row, 0 to 3.</param>
        /// <param name="column">The column, 0 to 3.</param>
        /// <exception cref="ArgumentOutOfRangeException">Outside the four rows or columns.</exception>
        [IndexerName("ElementAt")]
        public double this[int row, int column]
        {
            get
            {
                if ((uint)row > 3)
                {
                    throw new ArgumentOutOfRangeException(nameof(row));
                }

                if ((uint)column > 3)
                {
                    throw new ArgumentOutOfRangeException(nameof(column));
                }

                return Unsafe.Add(ref Unsafe.AsRef(in _m00), (row * 4) + column);
            }
        }

        /// <summary>Gets the move of the matrix: the first three numbers of the last column.</summary>
        public Vector3d Translation => new(_m03, _m13, _m23);

        /// <summary>
        /// Gets the largest of the nine numbers that turn and scale, without its sign: 3 for any turn about Z of a scaling
        /// by 3.
        /// </summary>
        public double Normal
        {
            get
            {
                double first = Math.Max(Math.Max(Math.Abs(_m00), Math.Abs(_m01)), Math.Abs(_m02));
                double second = Math.Max(Math.Max(Math.Abs(_m10), Math.Abs(_m11)), Math.Abs(_m12));
                double third = Math.Max(Math.Max(Math.Abs(_m20), Math.Abs(_m21)), Math.Abs(_m22));
                return Math.Max(Math.Max(first, second), third);
            }
        }

        /// <summary>Gets the coordinate system the matrix brings the world's to: its origin and its three axes.</summary>
        public CoordinateSystem3d CoordinateSystem3d => new(Translation.AsPoint(), X, Y, Z);

        private Vector3d X => new(_m00, _m10, _m20);

        private Vector3d Y => new(_m01, _m11, _m21);

        private Vector3d Z => new(_m02, _m12, _m22);

        // AutoCAD 2021 inverts a matrix whose last row is this near 0, 0, 0, 1 as if it were that, whatever the tolerance is.
        private bool Affine =>
            Math.Abs(_m30) <= NearEnd
            && Math.Abs(_m31) <= NearEnd
            && Math.Abs(_m32) <= NearEnd
            && Math.Abs(_m33 - 1.0) <= NearEnd;

        /// <summary>A matrix that moves by a vector.</summary>
        /// <param name="vector">The way.</param>
        /// <returns>The matrix.</returns>
        public static Matrix3d Displacement(Vector3d vector) =>
            new(Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis, vector);

        /// <summary>
        /// A matrix that turns about an axis. An axis no longer than <see cref="Tolerance.Global"/> allows is taken as it
        /// is, so it turns by about its own length times the angle's sine, and one of no length gives the identity.
        /// </summary>
        /// <param name="angle">Radians, counterclockwise seen from where the axis points.</param>
        /// <param name="axis">The axis' direction, of any length.</param>
        /// <param name="center">A point of the axis.</param>
        /// <returns>The matrix.</returns>
        public static Matrix3d Rotation(double angle, Vector3d axis, Point3d center)
        {
            // By the quaternion of half the angle: a quarter turn has -2.2e-16 where the cosine stands, as AutoCAD's.
            Vector3d unit = axis.GetNormal();
            double sin = Math.Sin(angle / 2.0);
            double w = Math.Cos(angle / 2.0);
            double x = unit.X * sin;
            double y = unit.Y * sin;
            double z = unit.Z * sin;
            return About(
                new Vector3d(1.0 - (2.0 * ((y * y) + (z * z))), 2.0 * ((x * y) + (w * z)), 2.0 * ((x * z) - (w * y))),
                new Vector3d(2.0 * ((x * y) - (w * z)), 1.0 - (2.0 * ((x * x) + (z * z))), 2.0 * ((y * z) + (w * x))),
                new Vector3d(2.0 * ((x * z) + (w * y)), 2.0 * ((y * z) - (w * x)), 1.0 - (2.0 * ((x * x) + (y * y)))),
                center
            );
        }

        /// <summary>A matrix that scales evenly from a point.</summary>
        /// <param name="scaleAll">The factor; a negative one turns through the point.</param>
        /// <param name="center">The point that stays.</param>
        /// <returns>The matrix.</returns>
        public static Matrix3d Scaling(double scaleAll, Point3d center) =>
            About(
                new Vector3d(scaleAll, 0.0, 0.0),
                new Vector3d(0.0, scaleAll, 0.0),
                new Vector3d(0.0, 0.0, scaleAll),
                center
            );

        /// <summary>A matrix that reflects through a point.</summary>
        /// <param name="pointValue">The point.</param>
        /// <returns>The matrix.</returns>
        public static Matrix3d Mirroring(Point3d pointValue) => Scaling(-1.0, pointValue);

        /// <summary>A matrix that reflects in a plane.</summary>
        /// <param name="plane">The plane.</param>
        /// <returns>The matrix.</returns>
        public static Matrix3d Mirroring(Plane plane)
        {
            Vector3d normal = plane.Normal;
            Vector3d x = Vector3d.XAxis.Mirror(normal);
            Vector3d y = Vector3d.YAxis.Mirror(normal);
            Vector3d z = Vector3d.ZAxis.Mirror(normal);
            return About(x, y, z, plane.PointOnPlane);
        }

        /// <summary>A matrix that reflects in a line: a half turn about it.</summary>
        /// <param name="line">The line.</param>
        /// <returns>The matrix.</returns>
        public static Matrix3d Mirroring(Line3d line) => Rotation(Math.PI, line.Direction, line.PointOnLine);

        /// <summary>A matrix that brings points into a plane along a direction.</summary>
        /// <param name="projectionPlane">The plane.</param>
        /// <param name="projectDir">The direction; along the plane it gives infinities and NaN, as AutoCAD's.</param>
        /// <returns>The matrix.</returns>
        public static Matrix3d Projection(Plane projectionPlane, Vector3d projectDir)
        {
            Vector3d normal = projectionPlane.Normal;
            Vector3d x = Vector3d.XAxis.ProjectTo(normal, projectDir);
            Vector3d y = Vector3d.YAxis.ProjectTo(normal, projectDir);
            Vector3d z = Vector3d.ZAxis.ProjectTo(normal, projectDir);
            Vector3d at = projectionPlane.PointOnPlane.GetAsVector();
            return new Matrix3d(x, y, z, projectDir * (at.DotProduct(normal) / projectDir.DotProduct(normal)));
        }

        /// <summary>
        /// The matrix from a plane's own coordinates to the world's: from <see cref="PlanarEntity.PointOnPlane"/>, with the
        /// axes <see cref="PlaneToWorld(Vector3d)"/> takes for its normal, not the plane's own two directions.
        /// </summary>
        /// <param name="plane">The plane.</param>
        /// <returns>The matrix.</returns>
        public static Matrix3d PlaneToWorld(Plane plane) =>
            Displacement(plane.PointOnPlane.GetAsVector()) * PlaneToWorld(plane.Normal);

        /// <summary>
        /// The matrix from the object coordinates of a normal to the world's, by the arbitrary axis of the DWG format. A
        /// normal whose direction is the world's Z within <see cref="Tolerance.Global"/> gives the identity.
        /// </summary>
        /// <param name="normal">The normal, of any length.</param>
        /// <returns>The matrix.</returns>
        public static Matrix3d PlaneToWorld(Vector3d normal)
        {
            Vector3d z = normal.GetNormal();
            if (z.IsEqualTo(Vector3d.ZAxis))
            {
                return Identity;
            }

            Vector3d x = z.GetPerpendicularVector().GetNormal();
            return new Matrix3d(x, z.CrossProduct(x), z, default);
        }

        /// <summary>The matrix from the world's coordinates to a plane's own.</summary>
        /// <param name="plane">The plane.</param>
        /// <returns>The matrix.</returns>
        public static Matrix3d WorldToPlane(Plane plane) => PlaneToWorld(plane).Back();

        /// <summary>The matrix from the world's coordinates to the object coordinates of a normal.</summary>
        /// <param name="normal">The normal, of any length.</param>
        /// <returns>The matrix.</returns>
        public static Matrix3d WorldToPlane(Vector3d normal) => PlaneToWorld(normal).Back();

        /// <summary>The matrix that brings one coordinate system onto another.</summary>
        /// <param name="fromOrigin">The origin of the first.</param>
        /// <param name="fromXAxis">Its X axis.</param>
        /// <param name="fromYAxis">Its Y axis.</param>
        /// <param name="fromZAxis">Its Z axis.</param>
        /// <param name="toOrigin">The origin of the second.</param>
        /// <param name="toXAxis">Its X axis.</param>
        /// <param name="toYAxis">Its Y axis.</param>
        /// <param name="toZAxis">Its Z axis.</param>
        /// <returns>The matrix; the second system's alone where the first has no inverse.</returns>
        public static Matrix3d AlignCoordinateSystem(
            Point3d fromOrigin,
            Vector3d fromXAxis,
            Vector3d fromYAxis,
            Vector3d fromZAxis,
            Point3d toOrigin,
            Vector3d toXAxis,
            Vector3d toYAxis,
            Vector3d toZAxis
        )
        {
            var from = new Matrix3d(fromXAxis, fromYAxis, fromZAxis, fromOrigin.GetAsVector());
            var to = new Matrix3d(toXAxis, toYAxis, toZAxis, toOrigin.GetAsVector());
            return to * from.Inverse();
        }

        /// <summary>The product: what b does, then what a does.</summary>
        /// <param name="a">The second transformation.</param>
        /// <param name="b">The first.</param>
        public static Matrix3d operator *(Matrix3d a, Matrix3d b) => new(in a, in b);

        /// <summary>Whether two matrices are equal within <see cref="Tolerance.Global"/>.</summary>
        /// <param name="a">A matrix.</param>
        /// <param name="b">Another.</param>
        public static bool operator ==(Matrix3d a, Matrix3d b) => a.IsEqualTo(b);

        /// <summary>Whether two matrices differ by more than <see cref="Tolerance.Global"/> allows.</summary>
        /// <param name="a">A matrix.</param>
        /// <param name="b">Another.</param>
        public static bool operator !=(Matrix3d a, Matrix3d b) => !a.IsEqualTo(b);

        /// <summary>The product with a matrix that works first: this * right.</summary>
        /// <param name="rightSide">The other matrix.</param>
        /// <returns>The product.</returns>
        public Matrix3d PostMultiplyBy(Matrix3d rightSide) => this * rightSide;

        /// <summary>The product with a matrix that works after this one: left * this.</summary>
        /// <param name="leftSide">The other matrix.</param>
        /// <returns>The product.</returns>
        public Matrix3d PreMultiplyBy(Matrix3d leftSide) => leftSide * this;

        /// <summary>The rows made columns.</summary>
        /// <returns>The new matrix.</returns>
        public Matrix3d Transpose()
        {
            var made = new double[16];
            for (int row = 0; row < 4; row++)
            {
                for (int column = 0; column < 4; column++)
                {
                    made[(row * 4) + column] = this[column, row];
                }
            }

            return new Matrix3d(made);
        }

        /// <summary>
        /// The determinant of the three rows and columns that turn and scale, as AutoCAD's: the last row and column are not
        /// read.
        /// </summary>
        /// <returns>The determinant.</returns>
        public double GetDeterminant() => X.DotProduct(Y.CrossProduct(Z));

        /// <summary>
        /// The matrix that undoes this one. Where there is none, the determinant nearer nought than 1e-30, AutoCAD gives the
        /// identity and no error, and so does this.
        /// </summary>
        /// <returns>The inverse.</returns>
        public Matrix3d Inverse()
        {
            // Beside a last row that does more, a hair in it counts as nought, for the determinant too.
            if (!Affine && (IsHair(_m30) || IsHair(_m31) || IsHair(_m32)))
            {
                return WithoutHairs().Inverse();
            }

            // The last row counts here, as it does not for GetDeterminant.
            double determinant = Affine
                ? GetDeterminant()
                : (_m00 * Minor(0, 0)) - (_m01 * Minor(0, 1)) + (_m02 * Minor(0, 2)) - (_m03 * Minor(0, 3));
            if (Math.Abs(determinant) < NoInverse)
            {
                return Identity;
            }

            if (!Affine)
            {
                return Eliminated();
            }

            // The rows of the inverse are the cross products of the columns over the determinant.
            double by = 1.0 / determinant;
            Vector3d first = Y.CrossProduct(Z) * by;
            Vector3d second = Z.CrossProduct(X) * by;
            Vector3d third = X.CrossProduct(Y) * by;
            Vector3d move = Translation;
            return new Matrix3d(
                new Vector3d(first.X, second.X, third.X),
                new Vector3d(first.Y, second.Y, third.Y),
                new Vector3d(first.Z, second.Z, third.Z),
                new Vector3d(-first.DotProduct(move), -second.DotProduct(move), -third.DotProduct(move))
            );
        }

        /// <summary>
        /// Whether the matrix flattens: one of its three axes has no length, or two of them run one way or opposite ways.
        /// Three axes that lie in one plane without that are not told, as AutoCAD does not tell them.
        /// </summary>
        /// <returns>True where it does, by <see cref="Tolerance.Global"/>.</returns>
        public bool IsSingular() => IsSingular(Tolerance.Global);

        /// <summary>Whether the matrix flattens: <see cref="IsSingular()"/> by a tolerance.</summary>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it does.</returns>
        public bool IsSingular(Tolerance tolerance)
        {
            Vector3d x = X;
            Vector3d y = Y;
            Vector3d z = Z;
            return x.IsZeroLength(tolerance)
                || y.IsZeroLength(tolerance)
                || z.IsZeroLength(tolerance)
                || x.IsParallelTo(y, tolerance)
                || y.IsParallelTo(z, tolerance)
                || z.IsParallelTo(x, tolerance);
        }

        /// <summary>Whether the three axes stand square to each other, by <see cref="Tolerance.Global"/>.</summary>
        /// <returns>True where they do.</returns>
        public bool IsScaledOrtho() => IsScaledOrtho(Tolerance.Global);

        /// <summary>Whether the three axes stand square to each other; one of no length stands square to all.</summary>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they do.</returns>
        public bool IsScaledOrtho(Tolerance tolerance) =>
            X.IsPerpendicularTo(Y, tolerance) && Y.IsPerpendicularTo(Z, tolerance) && Z.IsPerpendicularTo(X, tolerance);

        /// <summary>Whether the axes stand square and are of one length, by <see cref="Tolerance.Global"/>.</summary>
        /// <returns>True where they do.</returns>
        public bool IsUniscaledOrtho() => IsUniscaledOrtho(Tolerance.Global);

        /// <summary>Whether the axes stand square and are of one length.</summary>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they do.</returns>
        public bool IsUniscaledOrtho(Tolerance tolerance)
        {
            double x = X.Length;
            return IsScaledOrtho(tolerance)
                && Math.Abs(Y.Length - x) <= tolerance.EqualVector
                && Math.Abs(Z.Length - x) <= tolerance.EqualVector;
        }

        /// <summary>The length of the longest of the three axes: the factor of an even scaling.</summary>
        /// <returns>The length.</returns>
        public double GetScale() => Math.Max(Math.Max(X.Length, Y.Length), Z.Length);

        /// <summary>Whether two matrices are equal within <see cref="Tolerance.Global"/>.</summary>
        /// <param name="mat">The other matrix.</param>
        /// <returns>True where they are.</returns>
        public bool IsEqualTo(Matrix3d mat) => IsEqualTo(mat, Tolerance.Global);

        /// <summary>Whether the three axes and the origin of two matrices are equal as vectors.</summary>
        /// <param name="mat">The other matrix.</param>
        /// <param name="tolerance">Its <see cref="Tolerance.EqualVector"/> is taken for all four.</param>
        /// <returns>True where they are.</returns>
        public bool IsEqualTo(Matrix3d mat, Tolerance tolerance) =>
            X.IsEqualTo(mat.X, tolerance)
            && Y.IsEqualTo(mat.Y, tolerance)
            && Z.IsEqualTo(mat.Z, tolerance)
            && Translation.IsEqualTo(mat.Translation, tolerance);

        /// <summary>The 16 numbers row by row.</summary>
        /// <returns>The numbers.</returns>
        public double[] ToArray()
        {
            var numbers = new double[16];
            for (int i = 0; i < 16; i++)
            {
                numbers[i] = this[i / 4, i % 4];
            }

            return numbers;
        }

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is Matrix3d other && IsEqualTo(other);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(X, Y, Z, Translation);

        /// <summary>Writes the matrix row by row: "((1,0,0,0),(0,1,0,0),(0,0,1,0),(0,0,0,1))".</summary>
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
        public string ToString(string format, IFormatProvider provider)
        {
            var rows = new string[4];
            for (int row = 0; row < 4; row++)
            {
                rows[row] =
                    "("
                    + NumberText.Of(this[row, 0], format, provider)
                    + ","
                    + NumberText.Of(this[row, 1], format, provider)
                    + ","
                    + NumberText.Of(this[row, 2], format, provider)
                    + ","
                    + NumberText.Of(this[row, 3], format, provider)
                    + ")";
            }

            return "(" + string.Join(",", rows) + ")";
        }

        internal Point3d Apply(Point3d point)
        {
            double x = (_m00 * point.X) + (_m01 * point.Y) + (_m02 * point.Z) + _m03;
            double y = (_m10 * point.X) + (_m11 * point.Y) + (_m12 * point.Z) + _m13;
            double z = (_m20 * point.X) + (_m21 * point.Y) + (_m22 * point.Z) + _m23;
            double w = (_m30 * point.X) + (_m31 * point.Y) + (_m32 * point.Z) + _m33;
            if (w == 1.0)
            {
                return new Point3d(x, y, z);
            }

            double by = 1.0 / w;
            return new Point3d(x * by, y * by, z * by);
        }

        internal Vector3d Apply(Vector3d vector) =>
            new(
                (_m00 * vector.X) + (_m01 * vector.Y) + (_m02 * vector.Z),
                (_m10 * vector.X) + (_m11 * vector.Y) + (_m12 * vector.Z),
                (_m20 * vector.X) + (_m21 * vector.Y) + (_m22 * vector.Z)
            );

        private static bool IsHair(double value) => Math.Abs(value) is > 0.0 and <= NearEnd;

        private Matrix3d WithoutHairs()
        {
            double[] numbers = ToArray();
            for (int i = 12; i < 15; i++)
            {
                if (IsHair(numbers[i]))
                {
                    numbers[i] = 0.0;
                }
            }

            return new Matrix3d(numbers);
        }

        // A matrix of three axes that keeps one point where it is.
        private static Matrix3d About(Vector3d x, Vector3d y, Vector3d z, Point3d center)
        {
            Vector3d at = center.GetAsVector();
            Vector3d moved = (x * at.X) + (y * at.Y) + (z * at.Z);
            return new Matrix3d(x, y, z, at - moved);
        }

        // The inverse of axes of length 1 square to each other: the rows are the columns.
        private Matrix3d Back()
        {
            Vector3d x = X;
            Vector3d y = Y;
            Vector3d z = Z;
            Vector3d move = Translation;
            return new Matrix3d(
                new Vector3d(x.X, y.X, z.X),
                new Vector3d(x.Y, y.Y, z.Y),
                new Vector3d(x.Z, y.Z, z.Z),
                new Vector3d(-x.DotProduct(move), -y.DotProduct(move), -z.DotProduct(move))
            );
        }

        // The inverse of a matrix whose last row does more than end it: by Gauss and Jordan, the largest number of a column
        // taken as its pivot, which gives AutoCAD's numbers to the last bit.
        private Matrix3d Eliminated()
        {
            Span<double> left = stackalloc double[16];
            var right = new double[16];
            for (int i = 0; i < 16; i++)
            {
                left[i] = this[i / 4, i % 4];
                right[i] = i % 5 == 0 ? 1.0 : 0.0;
            }

            for (int column = 0; column < 4; column++)
            {
                int pivot = column;
                for (int row = column + 1; row < 4; row++)
                {
                    if (Math.Abs(left[(row * 4) + column]) > Math.Abs(left[(pivot * 4) + column]))
                    {
                        pivot = row;
                    }
                }

                for (int k = 0; pivot != column && k < 4; k++)
                {
                    int a = (pivot * 4) + k;
                    int b = (column * 4) + k;
                    (left[a], left[b]) = (left[b], left[a]);
                    (right[a], right[b]) = (right[b], right[a]);
                }

                double by = 1.0 / left[(column * 4) + column];
                for (int k = 0; k < 4; k++)
                {
                    left[(column * 4) + k] *= by;
                    right[(column * 4) + k] *= by;
                }

                for (int row = 0; row < 4; row++)
                {
                    double factor = left[(row * 4) + column];
                    for (int k = 0; row != column && k < 4; k++)
                    {
                        left[(row * 4) + k] -= factor * left[(column * 4) + k];
                        right[(row * 4) + k] -= factor * right[(column * 4) + k];
                    }
                }
            }

            return new Matrix3d(right);
        }

        // The determinant of what is left without one row and one column.
        private double Minor(int row, int column)
        {
            Span<double> left = stackalloc double[9];
            int at = 0;
            for (int r = 0; r < 4; r++)
            {
                for (int c = 0; c < 4; c++)
                {
                    if (r != row && c != column)
                    {
                        left[at++] = this[r, c];
                    }
                }
            }

            return (left[0] * ((left[4] * left[8]) - (left[5] * left[7])))
                - (left[1] * ((left[3] * left[8]) - (left[5] * left[6])))
                + (left[2] * ((left[3] * left[7]) - (left[4] * left[6])));
        }
    }
}
