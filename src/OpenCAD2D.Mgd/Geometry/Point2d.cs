using System;
using System.Runtime.CompilerServices;

namespace OpenCAD2D.Geometry
{
    /// <summary>A point of a plane, in drawing units, as AutoCAD's <c>Point2d</c>.</summary>
    /// <remarks>
    /// <c>==</c> and <see cref="Equals(object)"/> compare the distance with <see cref="Tolerance.Global"/>, so two points
    /// 1e-10 apart are equal; their hash codes are of the numbers and may differ, as AutoCAD's do.
    /// </remarks>
    public partial struct Point2d : IFormattable
    {
        /// <summary>Makes a point.</summary>
        /// <param name="x">Its X.</param>
        /// <param name="y">Its Y.</param>
        public Point2d(double x, double y)
        {
            X = x;
            Y = y;
        }

        /// <summary>Makes a point of two numbers, X and Y; more are not read.</summary>
        /// <param name="xy">The numbers.</param>
        public Point2d(double[] xy)
            : this(xy[0], xy[1]) { }

        /// <summary>Gets the point 0, 0.</summary>
        public static Point2d Origin => default;

        /// <summary>Gets the X.</summary>
        public double X { get; }

        /// <summary>Gets the Y.</summary>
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

        /// <summary>A point moved by a vector.</summary>
        /// <param name="a">The point.</param>
        /// <param name="vector">The way.</param>
        public static Point2d operator +(Point2d a, Vector2d vector) => new(a.X + vector.X, a.Y + vector.Y);

        /// <summary>A point moved back by a vector.</summary>
        /// <param name="a">The point.</param>
        /// <param name="b">The way.</param>
        public static Point2d operator -(Point2d a, Vector2d b) => new(a.X - b.X, a.Y - b.Y);

        /// <summary>The vector from the second point to the first.</summary>
        /// <param name="a">Where it ends.</param>
        /// <param name="b">Where it starts.</param>
        public static Vector2d operator -(Point2d a, Point2d b) => new(a.X - b.X, a.Y - b.Y);

        /// <summary>Both numbers times a factor.</summary>
        /// <param name="a">The point.</param>
        /// <param name="value">The factor.</param>
        public static Point2d operator *(Point2d a, double value) => new(a.X * value, a.Y * value);

        /// <summary>Both numbers times a factor.</summary>
        /// <param name="value">The factor.</param>
        /// <param name="a">The point.</param>
        public static Point2d operator *(double value, Point2d a) => new(a.X * value, a.Y * value);

        /// <summary>Both numbers divided; dividing by nought gives infinities, not an exception.</summary>
        /// <param name="a">The point.</param>
        /// <param name="value">The divisor.</param>
        public static Point2d operator /(Point2d a, double value) => new(a.X / value, a.Y / value);

        /// <summary>A point transformed: <see cref="TransformBy"/>.</summary>
        /// <param name="mat">The matrix.</param>
        /// <param name="a">The point.</param>
        public static Point2d operator *(Matrix2d mat, Point2d a) => a.TransformBy(mat);

        /// <summary>Whether two points are within <see cref="Tolerance.Global"/> of each other.</summary>
        /// <param name="a">A point.</param>
        /// <param name="b">Another.</param>
        public static bool operator ==(Point2d a, Point2d b) => a.IsEqualTo(b);

        /// <summary>Whether two points are farther apart than <see cref="Tolerance.Global"/> allows.</summary>
        /// <param name="a">A point.</param>
        /// <param name="b">Another.</param>
        public static bool operator !=(Point2d a, Point2d b) => !a.IsEqualTo(b);

        /// <summary>The point moved by a vector.</summary>
        /// <param name="value">The way.</param>
        /// <returns>The new point.</returns>
        public Point2d Add(Vector2d value) => this + value;

        /// <summary>The point moved back by a vector.</summary>
        /// <param name="value">The way.</param>
        /// <returns>The new point.</returns>
        public Point2d Subtract(Vector2d value) => this - value;

        /// <summary>Both numbers times a factor.</summary>
        /// <param name="value">The factor.</param>
        /// <returns>The new point.</returns>
        public Point2d MultiplyBy(double value) => this * value;

        /// <summary>Both numbers divided.</summary>
        /// <param name="value">The divisor.</param>
        /// <returns>The new point.</returns>
        public Point2d DivideBy(double value) => this / value;

        /// <summary>The vector from the origin to the point.</summary>
        /// <returns>The vector.</returns>
        public Vector2d GetAsVector() => new(X, Y);

        /// <summary>The vector from this point to another.</summary>
        /// <param name="point">Where it ends.</param>
        /// <returns>The vector.</returns>
        public Vector2d GetVectorTo(Point2d point) => point - this;

        /// <summary>The distance to another point, in drawing units.</summary>
        /// <param name="point">The other point.</param>
        /// <returns>The distance.</returns>
        public double GetDistanceTo(Point2d point) => (point - this).Length;

        /// <summary>The point turned about another.</summary>
        /// <param name="angle">Radians, counterclockwise.</param>
        /// <param name="origin">The point it turns about.</param>
        /// <returns>The new point.</returns>
        public Point2d RotateBy(double angle, Point2d origin) => origin + (this - origin).RotateBy(angle);

        /// <summary>The point moved away from another, or towards it.</summary>
        /// <param name="scaleFactor">How many times as far.</param>
        /// <param name="origin">The point that stays.</param>
        /// <returns>The new point.</returns>
        public Point2d ScaleBy(double scaleFactor, Point2d origin) => origin + ((this - origin) * scaleFactor);

        /// <summary>The point reflected in a line.</summary>
        /// <param name="line">The line.</param>
        /// <returns>The reflected point.</returns>
        public Point2d Mirror(Line2d line) => TransformBy(Matrix2d.Mirroring(line));

        /// <summary>The point transformed. A matrix with a last row other than 0, 0, 1 divides by what it gives.</summary>
        /// <param name="leftSide">The matrix.</param>
        /// <returns>The new point.</returns>
        public Point2d TransformBy(Matrix2d leftSide) => leftSide.Apply(this);

        /// <summary>Whether another point is within <see cref="Tolerance.Global"/> of this one.</summary>
        /// <param name="a">The other point.</param>
        /// <returns>True where it is.</returns>
        public bool IsEqualTo(Point2d a) => IsEqualTo(a, Tolerance.Global);

        /// <summary>Whether another point is within a tolerance's <see cref="Tolerance.EqualPoint"/> of this one.</summary>
        /// <param name="a">The other point.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it is.</returns>
        public bool IsEqualTo(Point2d a, Tolerance tolerance) =>
            (a - this).LengthSqrd <= tolerance.EqualPoint * tolerance.EqualPoint;

        /// <summary>The two numbers in an array.</summary>
        /// <returns>X and Y.</returns>
        public double[] ToArray() => new[] { X, Y };

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is Point2d other && IsEqualTo(other);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(X, Y);

        /// <summary>Writes the point as "(1.5,2)", with the digits of the current culture.</summary>
        /// <returns>The text.</returns>
        public override string ToString() => ToString(null, null);

        /// <summary>Writes the point with a culture.</summary>
        /// <param name="provider">The culture; null for the current one.</param>
        /// <returns>The text.</returns>
        public string ToString(IFormatProvider provider) => ToString(null, provider);

        /// <summary>Writes the point with a number format and a culture.</summary>
        /// <param name="format">The format of each number; null for 15 digits.</param>
        /// <param name="provider">The culture; null for the current one.</param>
        /// <returns>The text.</returns>
        public string ToString(string format, IFormatProvider provider) => NumberText.Pair(X, Y, format, provider);
    }
}
