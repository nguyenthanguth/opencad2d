using System;
using System.Runtime.CompilerServices;

namespace OpenCAD2D.Geometry
{
    /// <summary>A direction and length in a plane, as AutoCAD's <c>Vector2d</c>.</summary>
    /// <remarks>
    /// <c>==</c> and <see cref="Equals(object)"/> compare the length of the difference with
    /// <see cref="Tolerance.Global"/>. Directions are compared after both are made of length 1.
    /// </remarks>
    public partial struct Vector2d : IFormattable
    {
        // An X this near nought has the angle of the Y axis: AutoCAD 2021 has 1e-10 here whatever the tolerance is.
        private const double Upright = 1e-10;

        /// <summary>Makes a vector.</summary>
        /// <param name="x">Its X.</param>
        /// <param name="y">Its Y.</param>
        public Vector2d(double x, double y)
        {
            X = x;
            Y = y;
        }

        /// <summary>Makes a vector of two numbers, X and Y; more are not read.</summary>
        /// <param name="A_0">The numbers.</param>
        public Vector2d(double[] A_0)
            : this(A_0[0], A_0[1]) { }

        /// <summary>Gets the vector 1, 0.</summary>
        public static Vector2d XAxis => new(1.0, 0.0);

        /// <summary>Gets the vector 0, 1.</summary>
        public static Vector2d YAxis => new(0.0, 1.0);

        /// <summary>Gets the X.</summary>
        public double X { get; }

        /// <summary>Gets the Y.</summary>
        public double Y { get; }

        /// <summary>Gets the length squared.</summary>
        public double LengthSqrd => (X * X) + (Y * Y);

        /// <summary>Gets the length.</summary>
        public double Length => Math.Sqrt((X * X) + (Y * Y));

        /// <summary>
        /// Gets the angle from the X axis, counterclockwise, from 0 up to 2π. A vector whose X is within 1e-10 of nought
        /// has π/2 where Y is positive and 3π/2 otherwise, the zero vector too.
        /// </summary>
        public double Angle
        {
            get
            {
                if (Math.Abs(X) <= Upright)
                {
                    return Y > 0.0 ? Math.PI / 2.0 : 3.0 * Math.PI / 2.0;
                }

                double angle = Math.Atan(Y / X) + (X < 0.0 ? Math.PI : 0.0);
                return angle < 0.0 ? angle + (2.0 * Math.PI) : angle;
            }
        }

        /// <summary>Gets X for 0 and Y for 1.</summary>
        /// <param name="A_0">Which of the two.</param>
        /// <exception cref="ArgumentOutOfRangeException">Where <paramref name="A_0"/> is neither.</exception>
        [IndexerName("Coordinate")]
        public double this[int A_0] =>
            A_0 switch
            {
                0 => X,
                1 => Y,
                _ => throw new ArgumentOutOfRangeException(nameof(A_0)),
            };

        /// <summary>The sum of two vectors.</summary>
        /// <param name="a">A vector.</param>
        /// <param name="b">Another.</param>
        public static Vector2d operator +(Vector2d a, Vector2d b) => new(a.X + b.X, a.Y + b.Y);

        /// <summary>The first vector less the second.</summary>
        /// <param name="a">A vector.</param>
        /// <param name="b">Another.</param>
        public static Vector2d operator -(Vector2d a, Vector2d b) => new(a.X - b.X, a.Y - b.Y);

        /// <summary>The vector the other way.</summary>
        /// <param name="a">The vector.</param>
        public static Vector2d operator -(Vector2d a) => new(-a.X, -a.Y);

        /// <summary>The vector times a factor.</summary>
        /// <param name="a">The vector.</param>
        /// <param name="factor">The factor.</param>
        public static Vector2d operator *(Vector2d a, double factor) => new(a.X * factor, a.Y * factor);

        /// <summary>The vector times a factor.</summary>
        /// <param name="factor">The factor.</param>
        /// <param name="a">The vector.</param>
        public static Vector2d operator *(double factor, Vector2d a) => new(a.X * factor, a.Y * factor);

        /// <summary>The vector divided; dividing by nought gives infinities, not an exception.</summary>
        /// <param name="a">The vector.</param>
        /// <param name="factor">The divisor.</param>
        public static Vector2d operator /(Vector2d a, double factor) => new(a.X / factor, a.Y / factor);

        /// <summary>A vector transformed: <see cref="TransformBy"/>.</summary>
        /// <param name="a">The matrix.</param>
        /// <param name="b">The vector.</param>
        public static Vector2d operator *(Matrix2d a, Vector2d b) => b.TransformBy(a);

        /// <summary>Whether two vectors are equal within <see cref="Tolerance.Global"/>.</summary>
        /// <param name="a">A vector.</param>
        /// <param name="b">Another.</param>
        public static bool operator ==(Vector2d a, Vector2d b) => a.IsEqualTo(b);

        /// <summary>Whether two vectors differ by more than <see cref="Tolerance.Global"/> allows.</summary>
        /// <param name="a">A vector.</param>
        /// <param name="b">Another.</param>
        public static bool operator !=(Vector2d a, Vector2d b) => !a.IsEqualTo(b);

        /// <summary>The sum of this vector and another.</summary>
        /// <param name="v">The other.</param>
        /// <returns>The sum.</returns>
        public Vector2d Add(Vector2d v) => this + v;

        /// <summary>This vector less another.</summary>
        /// <param name="v">The other.</param>
        /// <returns>The difference.</returns>
        public Vector2d Subtract(Vector2d v) => this - v;

        /// <summary>The vector times a factor.</summary>
        /// <param name="value">The factor.</param>
        /// <returns>The new vector.</returns>
        public Vector2d MultiplyBy(double value) => this * value;

        /// <summary>The vector divided.</summary>
        /// <param name="value">The divisor.</param>
        /// <returns>The new vector.</returns>
        public Vector2d DivideBy(double value) => this / value;

        /// <summary>The vector the other way.</summary>
        /// <returns>The new vector.</returns>
        public Vector2d Negate() => -this;

        /// <summary>The dot product.</summary>
        /// <param name="v">The other vector.</param>
        /// <returns>The product.</returns>
        public double DotProduct(Vector2d v) => (X * v.X) + (Y * v.Y);

        /// <summary>The vector a quarter turn counterclockwise, of the same length: (1, 2) gives (-2, 1).</summary>
        /// <returns>The new vector.</returns>
        public Vector2d GetPerpendicularVector() => new(-Y, X);

        /// <summary>The vector of length 1 the same way, by <see cref="Tolerance.Global"/>.</summary>
        /// <returns>The new vector; a vector of no length as it is.</returns>
        public Vector2d GetNormal() => GetNormal(Tolerance.Global);

        /// <summary>The vector of length 1 the same way.</summary>
        /// <param name="tolerance">A vector no longer than its <see cref="Tolerance.EqualVector"/> has no direction.</param>
        /// <returns>The new vector; a vector of no length as it is.</returns>
        public Vector2d GetNormal(Tolerance tolerance)
        {
            double length = Length;
            return length <= tolerance.EqualVector ? this : this * (1.0 / length);
        }

        /// <summary>The vector turned.</summary>
        /// <param name="angle">Radians, counterclockwise.</param>
        /// <returns>The new vector.</returns>
        public Vector2d RotateBy(double angle)
        {
            double cos = Math.Cos(angle);
            double sin = Math.Sin(angle);
            return new Vector2d((cos * X) - (sin * Y), (sin * X) + (cos * Y));
        }

        /// <summary>
        /// The vector reflected in the line along another, then as many times longer as that one's length squared, as
        /// AutoCAD's is: give a line of length 1 for a plain reflection.
        /// </summary>
        /// <param name="line">The direction of the line.</param>
        /// <returns>The new vector.</returns>
        public Vector2d Mirror(Vector2d line)
        {
            Vector2d across = line.GetPerpendicularVector();
            return (line * DotProduct(line)) - (across * DotProduct(across));
        }

        /// <summary>The vector transformed; a matrix moves no vector.</summary>
        /// <param name="leftSide">The matrix.</param>
        /// <returns>The new vector.</returns>
        public Vector2d TransformBy(Matrix2d leftSide) => leftSide.Apply(this);

        /// <summary>The angle between the two vectors, from 0 to π.</summary>
        /// <param name="vector">The other vector.</param>
        /// <returns>Radians; 0 where either has no length.</returns>
        public double GetAngleTo(Vector2d vector) =>
            Math.Atan2(Math.Abs((X * vector.Y) - (Y * vector.X)), DotProduct(vector));

        /// <summary>Whether the vector is no longer than <see cref="Tolerance.Global"/> allows.</summary>
        /// <returns>True where it is.</returns>
        public bool IsZeroLength() => IsZeroLength(Tolerance.Global);

        /// <summary>Whether the vector is no longer than a tolerance's <see cref="Tolerance.EqualVector"/>.</summary>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it is.</returns>
        public bool IsZeroLength(Tolerance tolerance) => LengthSqrd <= tolerance.EqualVector * tolerance.EqualVector;

        /// <summary>Whether the length is 1, by <see cref="Tolerance.Global"/>.</summary>
        /// <returns>True where it is.</returns>
        public bool IsUnitLength() => IsUnitLength(Tolerance.Global);

        /// <summary>
        /// Whether the length is 1. A vector no longer than a half never is, whatever the tolerance: with a tolerance of 2
        /// one of length 3 is and one of length 0.5 is not, as AutoCAD 2021 answers.
        /// </summary>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it is.</returns>
        public bool IsUnitLength(Tolerance tolerance)
        {
            double length = Length;
            return length > 0.5 && Math.Abs(length - 1.0) <= Math.Abs(tolerance.EqualVector);
        }

        /// <summary>Whether two vectors are equal within <see cref="Tolerance.Global"/>.</summary>
        /// <param name="vector">The other vector.</param>
        /// <returns>True where they are.</returns>
        public bool IsEqualTo(Vector2d vector) => IsEqualTo(vector, Tolerance.Global);

        /// <summary>Whether the difference of two vectors is no longer than the tolerance's vector value.</summary>
        /// <param name="vector">The other vector.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it is.</returns>
        public bool IsEqualTo(Vector2d vector, Tolerance tolerance) =>
            (this - vector).LengthSqrd <= tolerance.EqualVector * tolerance.EqualVector;

        /// <summary>Whether two vectors run one way or opposite ways, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="vector">The other vector.</param>
        /// <returns>True where they do.</returns>
        public bool IsParallelTo(Vector2d vector) => IsParallelTo(vector, Tolerance.Global);

        /// <summary>
        /// Whether two vectors run one way or opposite ways: each made of length 1 by <see cref="Tolerance.Global"/>, then
        /// compared by the tolerance given.
        /// </summary>
        /// <param name="vector">The other vector.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they do.</returns>
        public bool IsParallelTo(Vector2d vector, Tolerance tolerance)
        {
            Vector2d mine = GetNormal();
            Vector2d other = vector.GetNormal();
            return Near(mine, other, tolerance) || Near(mine, -other, tolerance);
        }

        /// <summary>Whether two vectors run one way, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="vector">The other vector.</param>
        /// <returns>True where they do.</returns>
        public bool IsCodirectionalTo(Vector2d vector) => IsCodirectionalTo(vector, Tolerance.Global);

        /// <summary>Whether two vectors run one way.</summary>
        /// <param name="vector">The other vector.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they do.</returns>
        public bool IsCodirectionalTo(Vector2d vector, Tolerance tolerance) =>
            Near(GetNormal(), vector.GetNormal(), tolerance);

        /// <summary>Whether two vectors stand square, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="vector">The other vector.</param>
        /// <returns>True where they do.</returns>
        public bool IsPerpendicularTo(Vector2d vector) => IsPerpendicularTo(vector, Tolerance.Global);

        /// <summary>Whether two vectors stand square. A vector of no length is square to every vector.</summary>
        /// <param name="vector">The other vector.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they do.</returns>
        public bool IsPerpendicularTo(Vector2d vector, Tolerance tolerance) =>
            Math.Abs(GetNormal().DotProduct(vector.GetNormal())) <= tolerance.EqualVector;

        /// <summary>The two numbers in an array.</summary>
        /// <returns>X and Y.</returns>
        public double[] ToArray() => new[] { X, Y };

        // Directions, unlike IsEqualTo, are compared by the length itself: a tolerance below nought finds none, as in
        // AutoCAD 2021.
        private static bool Near(Vector2d a, Vector2d b, Tolerance tolerance) =>
            (a - b).Length <= tolerance.EqualVector;

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is Vector2d other && IsEqualTo(other);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(X, Y);

        /// <summary>Writes the vector as "(1.5,2)", with the digits of the current culture.</summary>
        /// <returns>The text.</returns>
        public override string ToString() => ToString(null, null);

        /// <summary>Writes the vector with a culture.</summary>
        /// <param name="provider">The culture; null for the current one.</param>
        /// <returns>The text.</returns>
        public string ToString(IFormatProvider provider) => ToString(null, provider);

        /// <summary>Writes the vector with a number format and a culture.</summary>
        /// <param name="format">The format of each number; null for 15 digits.</param>
        /// <param name="provider">The culture; null for the current one.</param>
        /// <returns>The text.</returns>
        public string ToString(string format, IFormatProvider provider) => NumberText.Pair(X, Y, format, provider);
    }
}
