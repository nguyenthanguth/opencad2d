using System;
using System.Runtime.CompilerServices;

namespace OpenCAD2D.Geometry
{
    /// <summary>A point in space, in drawing units, as AutoCAD's <c>Point3d</c>.</summary>
    /// <remarks>
    /// <c>==</c> and <see cref="Equals(object)"/> compare the distance with <see cref="Tolerance.Global"/>, so two points
    /// 1e-10 apart are equal; their hash codes are of the numbers and may differ, as AutoCAD's do.
    /// </remarks>
    public partial struct Point3d : IFormattable
    {
        /// <summary>Makes a point.</summary>
        /// <param name="x">Its X.</param>
        /// <param name="y">Its Y.</param>
        /// <param name="z">Its Z.</param>
        public Point3d(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        /// <summary>Makes a point of three numbers, X, Y and Z; more are not read.</summary>
        /// <param name="xyz">The numbers.</param>
        public Point3d(double[] xyz)
            : this(xyz[0], xyz[1], xyz[2]) { }

        /// <summary>
        /// Makes the point a plane has at two of its own coordinates: <see cref="PlanarEntity.PointOnPlane"/> and so many
        /// times each of the plane's two directions.
        /// </summary>
        /// <param name="plane">The plane.</param>
        /// <param name="point">The coordinates in it.</param>
        public Point3d(PlanarEntity plane, Point2d point)
        {
            // The point of the plane first, then each direction, which gives AutoCAD's numbers to the last bit.
            var from = new Vector3d(plane, new Vector2d(1.0, 0.0));
            var up = new Vector3d(plane, new Vector2d(0.0, 1.0));
            Point3d at = plane.PointOnPlane + (from * point.X) + (up * point.Y);
            X = at.X;
            Y = at.Y;
            Z = at.Z;
        }

        /// <summary>Gets the point 0, 0, 0.</summary>
        public static Point3d Origin => default;

        /// <summary>Gets the X.</summary>
        public double X { get; }

        /// <summary>Gets the Y.</summary>
        public double Y { get; }

        /// <summary>Gets the Z.</summary>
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

        /// <summary>A point moved by a vector.</summary>
        /// <param name="a">The point.</param>
        /// <param name="vector">The way.</param>
        public static Point3d operator +(Point3d a, Vector3d vector) =>
            new(a.X + vector.X, a.Y + vector.Y, a.Z + vector.Z);

        /// <summary>A point moved back by a vector.</summary>
        /// <param name="a">The point.</param>
        /// <param name="b">The way.</param>
        public static Point3d operator -(Point3d a, Vector3d b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

        /// <summary>The vector from the second point to the first.</summary>
        /// <param name="a">Where it ends.</param>
        /// <param name="b">Where it starts.</param>
        public static Vector3d operator -(Point3d a, Point3d b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

        /// <summary>The three numbers times a factor.</summary>
        /// <param name="a">The point.</param>
        /// <param name="value">The factor.</param>
        public static Point3d operator *(Point3d a, double value) => new(a.X * value, a.Y * value, a.Z * value);

        /// <summary>The three numbers times a factor.</summary>
        /// <param name="value">The factor.</param>
        /// <param name="a">The point.</param>
        public static Point3d operator *(double value, Point3d a) => new(a.X * value, a.Y * value, a.Z * value);

        /// <summary>The three numbers divided; dividing by nought gives infinities, not an exception.</summary>
        /// <param name="a">The point.</param>
        /// <param name="value">The divisor.</param>
        public static Point3d operator /(Point3d a, double value) => new(a.X / value, a.Y / value, a.Z / value);

        /// <summary>A point transformed: <see cref="TransformBy"/>.</summary>
        /// <param name="mat">The matrix.</param>
        /// <param name="a">The point.</param>
        public static Point3d operator *(Matrix3d mat, Point3d a) => mat.Apply(a);

        /// <summary>Whether two points are within <see cref="Tolerance.Global"/> of each other.</summary>
        /// <param name="a">A point.</param>
        /// <param name="b">Another.</param>
        public static bool operator ==(Point3d a, Point3d b) => a.IsEqualTo(b);

        /// <summary>Whether two points are farther apart than <see cref="Tolerance.Global"/> allows.</summary>
        /// <param name="a">A point.</param>
        /// <param name="b">Another.</param>
        public static bool operator !=(Point3d a, Point3d b) => !a.IsEqualTo(b);

        /// <summary>The point moved by a vector.</summary>
        /// <param name="value">The way.</param>
        /// <returns>The new point.</returns>
        public Point3d Add(Vector3d value) => this + value;

        /// <summary>The point moved back by a vector.</summary>
        /// <param name="value">The way.</param>
        /// <returns>The new point.</returns>
        public Point3d Subtract(Vector3d value) => this - value;

        /// <summary>The three numbers times a factor.</summary>
        /// <param name="value">The factor.</param>
        /// <returns>The new point.</returns>
        public Point3d MultiplyBy(double value) => this * value;

        /// <summary>The three numbers divided.</summary>
        /// <param name="value">The divisor.</param>
        /// <returns>The new point.</returns>
        public Point3d DivideBy(double value) => this / value;

        /// <summary>The vector from the origin to the point.</summary>
        /// <returns>The vector.</returns>
        public Vector3d GetAsVector() => new(X, Y, Z);

        /// <summary>The vector from this point to another.</summary>
        /// <param name="point">Where it ends.</param>
        /// <returns>The vector.</returns>
        public Vector3d GetVectorTo(Point3d point) => point - this;

        /// <summary>The distance to another point, in drawing units.</summary>
        /// <param name="point">The other point.</param>
        /// <returns>The distance.</returns>
        public double DistanceTo(Point3d point) => (point - this).Length;

        /// <summary>The point turned about an axis through another.</summary>
        /// <param name="angle">Radians, counterclockwise seen from where the axis points.</param>
        /// <param name="vector">The axis' direction, of any length.</param>
        /// <param name="centerPoint">A point of the axis.</param>
        /// <returns>The new point.</returns>
        public Point3d RotateBy(double angle, Vector3d vector, Point3d centerPoint) =>
            centerPoint + (this - centerPoint).RotateBy(angle, vector);

        /// <summary>The point moved away from another, or towards it.</summary>
        /// <param name="scaleFactor">How many times as far.</param>
        /// <param name="centerPoint">The point that stays.</param>
        /// <returns>The new point.</returns>
        public Point3d ScaleBy(double scaleFactor, Point3d centerPoint) =>
            centerPoint + ((this - centerPoint) * scaleFactor);

        /// <summary>
        /// The point transformed. A matrix with a last row other than 0, 0, 0, 1 divides by what it gives.
        /// </summary>
        /// <param name="leftSide">The matrix.</param>
        /// <returns>The new point.</returns>
        public Point3d TransformBy(Matrix3d leftSide) => leftSide.Apply(this);

        /// <summary>The point reflected in a plane.</summary>
        /// <param name="plane">The plane.</param>
        /// <returns>The new point.</returns>
        public Point3d Mirror(Plane plane) => plane.PointOnPlane + (this - plane.PointOnPlane).Mirror(plane.Normal);

        /// <summary>The point of a plane nearest to this one.</summary>
        /// <param name="plane">The plane.</param>
        /// <returns>The new point.</returns>
        public Point3d OrthoProject(Plane plane) => Project(plane, plane.Normal);

        /// <summary>
        /// Where the line through this point along a vector meets a plane. A vector that runs along the plane gives
        /// infinities, as AutoCAD's does.
        /// </summary>
        /// <param name="plane">The plane.</param>
        /// <param name="vector">The direction, of any length.</param>
        /// <returns>The new point.</returns>
        public Point3d Project(Plane plane, Vector3d vector)
        {
            Vector3d normal = plane.Normal;
            double along = (this - plane.PointOnPlane).DotProduct(normal) / vector.DotProduct(normal);
            return this - (vector * along);
        }

        /// <summary>
        /// The point in a plane's own coordinates: how many times each of the plane's two directions from
        /// <see cref="PlanarEntity.PointOnPlane"/>. What is off the plane is left out.
        /// </summary>
        /// <param name="plane">The plane.</param>
        /// <returns>The coordinates.</returns>
        public Point2d Convert2d(PlanarEntity plane)
        {
            Vector2d at = plane.Within(this - plane.PointOnPlane);
            return new Point2d(at.X, at.Y);
        }

        /// <summary>Whether another point is within <see cref="Tolerance.Global"/> of this one.</summary>
        /// <param name="point">The other point.</param>
        /// <returns>True where it is.</returns>
        public bool IsEqualTo(Point3d point) => IsEqualTo(point, Tolerance.Global);

        /// <summary>Whether another point is within a tolerance's <see cref="Tolerance.EqualPoint"/> of this one.</summary>
        /// <param name="point">The other point.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it is.</returns>
        public bool IsEqualTo(Point3d point, Tolerance tolerance) =>
            (point - this).LengthSqrd <= tolerance.EqualPoint * tolerance.EqualPoint;

        /// <summary>The three numbers in an array.</summary>
        /// <returns>X, Y and Z.</returns>
        public double[] ToArray() => new[] { X, Y, Z };

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is Point3d other && IsEqualTo(other);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(X, Y, Z);

        /// <summary>Writes the point as "(1.5,2,0)", with the digits of the current culture.</summary>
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
        public string ToString(string format, IFormatProvider provider) => NumberText.Triple(X, Y, Z, format, provider);
    }
}
