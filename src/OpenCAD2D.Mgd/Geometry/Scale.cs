using System;
using System.Runtime.CompilerServices;

namespace OpenCAD2D.Geometry
{
    /// <summary>Two factors of scaling, one along each axis, as AutoCAD's <c>Scale2d</c>.</summary>
    public struct Scale2d
    {
        /// <summary>Makes the same factor along both axes.</summary>
        /// <param name="factor">The factor.</param>
        public Scale2d(double factor)
            : this(factor, factor) { }

        /// <summary>Makes a factor along each axis.</summary>
        /// <param name="x">Along X.</param>
        /// <param name="y">Along Y.</param>
        public Scale2d(double x, double y)
        {
            X = x;
            Y = y;
        }

        /// <summary>Makes the factors of two numbers; more are not read.</summary>
        /// <param name="xy">The numbers.</param>
        public Scale2d(double[] xy)
            : this(xy[0], xy[1]) { }

        /// <summary>Gets the factor along X.</summary>
        public double X { get; }

        /// <summary>Gets the factor along Y.</summary>
        public double Y { get; }

        /// <summary>Gets X for 0 and Y for 1.</summary>
        /// <param name="i">Which of the two.</param>
        /// <exception cref="ArgumentOutOfRangeException">Where <paramref name="i"/> is neither.</exception>
        [IndexerName("Coordinate")]
        public double this[int i] =>
            i switch
            {
                0 => X,
                1 => Y,
                _ => throw new ArgumentOutOfRangeException(nameof(i)),
            };

        /// <summary>
        /// The factors of a matrix: the lengths of its two axes, X negative where the matrix reflects. The same as
        /// <see cref="RemoveScale"/>: the matrix is passed by value, so AutoCAD's takes nothing out of the caller's.
        /// </summary>
        /// <param name="mat">The matrix.</param>
        /// <returns>The factors.</returns>
        public static Scale2d ExtractScale(Matrix2d mat)
        {
            double x = new Vector2d(mat[0, 0], mat[1, 0]).Length;
            double y = new Vector2d(mat[0, 1], mat[1, 1]).Length;
            bool reflects = (mat[0, 0] * mat[1, 1]) - (mat[0, 1] * mat[1, 0]) < 0.0;
            return new Scale2d(reflects ? -x : x, y);
        }

        /// <summary>As <see cref="ExtractScale"/>.</summary>
        /// <param name="mat">The matrix.</param>
        /// <returns>The factors.</returns>
        public static Scale2d RemoveScale(Matrix2d mat) => ExtractScale(mat);

        /// <summary>Factor by factor.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static Scale2d operator *(Scale2d a, Scale2d b) => new(a.X * b.X, a.Y * b.Y);

        /// <summary>Both factors times a number.</summary>
        /// <param name="a">The factors.</param>
        /// <param name="factor">The number.</param>
        public static Scale2d operator *(Scale2d a, double factor) => new(a.X * factor, a.Y * factor);

        /// <summary>Both factors times a number.</summary>
        /// <param name="factor">The number.</param>
        /// <param name="a">The factors.</param>
        public static Scale2d operator *(double factor, Scale2d a) => new(a.X * factor, a.Y * factor);

        /// <summary>Whether two are equal within <see cref="Tolerance.Global"/>.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator ==(Scale2d a, Scale2d b) => a.IsEqualTo(b);

        /// <summary>Whether two differ by more than <see cref="Tolerance.Global"/> allows.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator !=(Scale2d a, Scale2d b) => !a.IsEqualTo(b);

        /// <summary>The diagonal matrix of the factors, its last number nought, as AutoCAD 2021 makes it.</summary>
        /// <returns>The matrix.</returns>
        public Matrix2d GetMatrix() => new(new[] { X, 0.0, 0.0, 0.0, Y, 0.0, 0.0, 0.0, 0.0 });

        /// <summary>One over each factor.</summary>
        /// <returns>The new factors.</returns>
        public Scale2d Inverse() => new(1.0 / X, 1.0 / Y);

        /// <summary>Both factors times a number.</summary>
        /// <param name="factor">The number.</param>
        /// <returns>The new factors.</returns>
        public Scale2d MultiplyBy(double factor) => this * factor;

        /// <summary>Factor by factor.</summary>
        /// <param name="leftSide">The other.</param>
        /// <returns>The new factors.</returns>
        public Scale2d PreMultiplyBy(Scale2d leftSide) => leftSide * this;

        /// <summary>
        /// Multiplies these factors by others, and answers what they were before, as AutoCAD 2021's does: of (2, 3) by
        /// (5, 7) the answer is (2, 3) and the factors are (10, 21) afterwards.
        /// </summary>
        /// <param name="rightSide">The other.</param>
        /// <returns>The factors as they were.</returns>
        public Scale2d PostMultiplyBy(Scale2d rightSide)
        {
            Scale2d was = this;
            this = was * rightSide;
            return was;
        }

        /// <summary>Whether the factors are equal without their signs, by <see cref="Tolerance.Global"/>.</summary>
        /// <returns>True where they are.</returns>
        public bool IsProportional() => IsProportional(Tolerance.Global);

        /// <summary>Whether the factors are equal without their signs.</summary>
        /// <param name="tolerance">Its <see cref="Tolerance.EqualVector"/> is taken.</param>
        /// <returns>True where they are.</returns>
        public bool IsProportional(Tolerance tolerance) => Math.Abs(Math.Abs(X) - Math.Abs(Y)) <= tolerance.EqualVector;

        /// <summary>Whether two are equal within <see cref="Tolerance.Global"/>.</summary>
        /// <param name="a">The other.</param>
        /// <returns>True where they are.</returns>
        public bool IsEqualTo(Scale2d a) => IsEqualTo(a, Tolerance.Global);

        /// <summary>Whether each factor is equal to the other's.</summary>
        /// <param name="a">The other.</param>
        /// <param name="tolerance">Its <see cref="Tolerance.EqualVector"/> is taken.</param>
        /// <returns>True where they are.</returns>
        public bool IsEqualTo(Scale2d a, Tolerance tolerance) =>
            Math.Abs(X - a.X) <= Math.Abs(tolerance.EqualVector)
            && Math.Abs(Y - a.Y) <= Math.Abs(tolerance.EqualVector);

        /// <summary>The two factors in an array.</summary>
        /// <returns>X and Y.</returns>
        public double[] ToArray() => new[] { X, Y };

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is Scale2d other && IsEqualTo(other);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(X, Y);

        /// <summary>Writes "(1.5,2)".</summary>
        /// <returns>The text.</returns>
        public override string ToString() => ToString(null);

        /// <summary>Writes it with a culture.</summary>
        /// <param name="provider">The culture; null for the current one.</param>
        /// <returns>The text.</returns>
        public string ToString(IFormatProvider provider) => NumberText.Pair(X, Y, null, provider);
    }

    /// <summary>Three factors of scaling, one along each axis, as AutoCAD's <c>Scale3d</c>.</summary>
    public struct Scale3d
    {
        /// <summary>Makes the same factor along the three axes.</summary>
        /// <param name="factor">The factor.</param>
        public Scale3d(double factor)
            : this(factor, factor, factor) { }

        /// <summary>Makes a factor along each axis.</summary>
        /// <param name="x">Along X.</param>
        /// <param name="y">Along Y.</param>
        /// <param name="z">Along Z.</param>
        public Scale3d(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        /// <summary>Makes the factors of three numbers; more are not read.</summary>
        /// <param name="xyz">The numbers.</param>
        public Scale3d(double[] xyz)
            : this(xyz[0], xyz[1], xyz[2]) { }

        /// <summary>Gets the factor along X.</summary>
        public double X { get; }

        /// <summary>Gets the factor along Y.</summary>
        public double Y { get; }

        /// <summary>Gets the factor along Z.</summary>
        public double Z { get; }

        /// <summary>Gets X for 0, Y for 1 and Z for 2.</summary>
        /// <param name="i">Which of the three.</param>
        /// <exception cref="ArgumentOutOfRangeException">Where <paramref name="i"/> is none of them.</exception>
        [IndexerName("Coordinate")]
        public double this[int i] =>
            i switch
            {
                0 => X,
                1 => Y,
                2 => Z,
                _ => throw new ArgumentOutOfRangeException(nameof(i)),
            };

        /// <summary>
        /// The factors of a matrix: the lengths of its three axes, Z negative where the matrix reflects. The same as
        /// <see cref="RemoveScale"/>: the matrix is passed by value, so AutoCAD's takes nothing out of the caller's.
        /// </summary>
        /// <param name="mat">The matrix.</param>
        /// <returns>The factors.</returns>
        public static Scale3d ExtractScale(Matrix3d mat)
        {
            var x = new Vector3d(mat[0, 0], mat[1, 0], mat[2, 0]);
            var y = new Vector3d(mat[0, 1], mat[1, 1], mat[2, 1]);
            var z = new Vector3d(mat[0, 2], mat[1, 2], mat[2, 2]);
            bool reflects = x.DotProduct(y.CrossProduct(z)) < 0.0;
            return new Scale3d(x.Length, y.Length, reflects ? -z.Length : z.Length);
        }

        /// <summary>As <see cref="ExtractScale"/>.</summary>
        /// <param name="mat">The matrix.</param>
        /// <returns>The factors.</returns>
        public static Scale3d RemoveScale(Matrix3d mat) => ExtractScale(mat);

        /// <summary>Factor by factor.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static Scale3d operator *(Scale3d a, Scale3d b) => new(a.X * b.X, a.Y * b.Y, a.Z * b.Z);

        /// <summary>The three factors times a number.</summary>
        /// <param name="a">The factors.</param>
        /// <param name="factor">The number.</param>
        public static Scale3d operator *(Scale3d a, double factor) => new(a.X * factor, a.Y * factor, a.Z * factor);

        /// <summary>The three factors times a number.</summary>
        /// <param name="factor">The number.</param>
        /// <param name="a">The factors.</param>
        public static Scale3d operator *(double factor, Scale3d a) => new(a.X * factor, a.Y * factor, a.Z * factor);

        /// <summary>Whether two are equal within <see cref="Tolerance.Global"/>.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator ==(Scale3d a, Scale3d b) => a.IsEqualTo(b);

        /// <summary>Whether two differ by more than <see cref="Tolerance.Global"/> allows.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator !=(Scale3d a, Scale3d b) => !a.IsEqualTo(b);

        /// <summary>The diagonal matrix of the factors, its last number nought, as AutoCAD 2021 makes it.</summary>
        /// <returns>The matrix.</returns>
        public Matrix3d GetMatrix() =>
            new(new[] { X, 0.0, 0.0, 0.0, 0.0, Y, 0.0, 0.0, 0.0, 0.0, Z, 0.0, 0.0, 0.0, 0.0, 0.0 });

        /// <summary>One over each factor.</summary>
        /// <returns>The new factors.</returns>
        public Scale3d Inverse() => new(1.0 / X, 1.0 / Y, 1.0 / Z);

        /// <summary>The three factors times a number.</summary>
        /// <param name="s">The number.</param>
        /// <returns>The new factors.</returns>
        public Scale3d MultiplyBy(double s) => this * s;

        /// <summary>Factor by factor.</summary>
        /// <param name="leftSide">The other.</param>
        /// <returns>The new factors.</returns>
        public Scale3d PreMultiplyBy(Scale3d leftSide) => leftSide * this;

        /// <summary>Factor by factor.</summary>
        /// <param name="rightSide">The other.</param>
        /// <returns>The new factors.</returns>
        public Scale3d PostMultiplyBy(Scale3d rightSide) => this * rightSide;

        /// <summary>Whether the factors are equal without their signs, by <see cref="Tolerance.Global"/>.</summary>
        /// <returns>True where they are.</returns>
        public bool IsProportional() => IsProportional(Tolerance.Global);

        /// <summary>Whether every two of the factors are equal without their signs.</summary>
        /// <param name="tolerance">Its <see cref="Tolerance.EqualVector"/> is taken.</param>
        /// <returns>True where they are.</returns>
        public bool IsProportional(Tolerance tolerance)
        {
            double x = Math.Abs(X);
            double y = Math.Abs(Y);
            double z = Math.Abs(Z);
            return Math.Abs(x - y) <= tolerance.EqualVector
                && Math.Abs(y - z) <= tolerance.EqualVector
                && Math.Abs(z - x) <= tolerance.EqualVector;
        }

        /// <summary>Whether two are equal within <see cref="Tolerance.Global"/>.</summary>
        /// <param name="scaleVector">The other.</param>
        /// <returns>True where they are.</returns>
        public bool IsEqualTo(Scale3d scaleVector) => IsEqualTo(scaleVector, Tolerance.Global);

        /// <summary>Whether each factor is equal to the other's.</summary>
        /// <param name="scaleVector">The other.</param>
        /// <param name="tolerance">Its <see cref="Tolerance.EqualVector"/> is taken.</param>
        /// <returns>True where they are.</returns>
        public bool IsEqualTo(Scale3d scaleVector, Tolerance tolerance) =>
            Math.Abs(X - scaleVector.X) <= Math.Abs(tolerance.EqualVector)
            && Math.Abs(Y - scaleVector.Y) <= Math.Abs(tolerance.EqualVector)
            && Math.Abs(Z - scaleVector.Z) <= Math.Abs(tolerance.EqualVector);

        /// <summary>The three factors in an array.</summary>
        /// <returns>X, Y and Z.</returns>
        public double[] ToArray() => new[] { X, Y, Z };

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is Scale3d other && IsEqualTo(other);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(X, Y, Z);

        /// <summary>Writes "(1.5,2,3)".</summary>
        /// <returns>The text.</returns>
        public override string ToString() => ToString(null);

        /// <summary>Writes it with a culture.</summary>
        /// <param name="provider">The culture; null for the current one.</param>
        /// <returns>The text.</returns>
        public string ToString(IFormatProvider provider) => NumberText.Triple(X, Y, Z, null, provider);
    }
}
