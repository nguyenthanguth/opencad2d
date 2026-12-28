using System;
using System.Runtime.CompilerServices;

namespace OpenCAD2D.Geometry
{
    /// <summary>A direction and length in space, as AutoCAD's <c>Vector3d</c>.</summary>
    /// <remarks>
    /// <c>==</c> and <see cref="Equals(object)"/> compare the length of the difference with
    /// <see cref="Tolerance.Global"/>. Directions are compared after both are made of length 1.
    /// </remarks>
    public partial struct Vector3d : IFormattable
    {
        // The limit of the DWG format's arbitrary axis: a vector this near the Z axis takes its side from the Y axis.
        private const double NearZ = 1.0 / 64.0;

        /// <summary>Makes a vector.</summary>
        /// <param name="x">Its X.</param>
        /// <param name="y">Its Y.</param>
        /// <param name="z">Its Z.</param>
        public Vector3d(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        /// <summary>Makes a vector of three numbers, X, Y and Z; more are not read.</summary>
        /// <param name="xyz">The numbers.</param>
        public Vector3d(double[] xyz)
            : this(xyz[0], xyz[1], xyz[2]) { }

        /// <summary>Makes the vector a plane has at two of its own coordinates.</summary>
        /// <param name="plane">The plane.</param>
        /// <param name="vector2d">The coordinates in it.</param>
        public Vector3d(PlanarEntity plane, Vector2d vector2d)
        {
            Vector3d along = plane.Along(vector2d.X, vector2d.Y);
            X = along.X;
            Y = along.Y;
            Z = along.Z;
        }

        /// <summary>Gets the vector 1, 0, 0.</summary>
        public static Vector3d XAxis => new(1.0, 0.0, 0.0);

        /// <summary>Gets the vector 0, 1, 0.</summary>
        public static Vector3d YAxis => new(0.0, 1.0, 0.0);

        /// <summary>Gets the vector 0, 0, 1.</summary>
        public static Vector3d ZAxis => new(0.0, 0.0, 1.0);

        /// <summary>Gets the X.</summary>
        public double X { get; }

        /// <summary>Gets the Y.</summary>
        public double Y { get; }

        /// <summary>Gets the Z.</summary>
        public double Z { get; }

        /// <summary>Gets the length squared.</summary>
        public double LengthSqrd => (X * X) + (Y * Y) + (Z * Z);

        /// <summary>Gets the length.</summary>
        public double Length => Math.Sqrt((X * X) + (Y * Y) + (Z * Z));

        /// <summary>Gets which of X (0), Y (1) and Z (2) is the largest either way; the first of equals.</summary>
        public int LargestElement
        {
            get
            {
                double x = Math.Abs(X);
                double y = Math.Abs(Y);
                double z = Math.Abs(Z);
                return x >= y && x >= z ? 0
                    : y >= z ? 1
                    : 2;
            }
        }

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

        /// <summary>The sum of two vectors.</summary>
        /// <param name="a">A vector.</param>
        /// <param name="b">Another.</param>
        public static Vector3d operator +(Vector3d a, Vector3d b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

        /// <summary>The first vector less the second.</summary>
        /// <param name="a">A vector.</param>
        /// <param name="b">Another.</param>
        public static Vector3d operator -(Vector3d a, Vector3d b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

        /// <summary>The vector the other way.</summary>
        /// <param name="a">The vector.</param>
        public static Vector3d operator -(Vector3d a) => new(-a.X, -a.Y, -a.Z);

        /// <summary>The vector times a factor.</summary>
        /// <param name="a">The vector.</param>
        /// <param name="factor">The factor.</param>
        public static Vector3d operator *(Vector3d a, double factor) => new(a.X * factor, a.Y * factor, a.Z * factor);

        /// <summary>The vector times a factor.</summary>
        /// <param name="factor">The factor.</param>
        /// <param name="a">The vector.</param>
        public static Vector3d operator *(double factor, Vector3d a) => new(a.X * factor, a.Y * factor, a.Z * factor);

        /// <summary>The vector divided; dividing by nought gives infinities, not an exception.</summary>
        /// <param name="a">The vector.</param>
        /// <param name="factor">The divisor.</param>
        public static Vector3d operator /(Vector3d a, double factor) => new(a.X / factor, a.Y / factor, a.Z / factor);

        /// <summary>A vector transformed: <see cref="TransformBy"/>.</summary>
        /// <param name="a">The matrix.</param>
        /// <param name="b">The vector.</param>
        public static Vector3d operator *(Matrix3d a, Vector3d b) => a.Apply(b);

        /// <summary>Whether two vectors are equal within <see cref="Tolerance.Global"/>.</summary>
        /// <param name="a">A vector.</param>
        /// <param name="b">Another.</param>
        public static bool operator ==(Vector3d a, Vector3d b) => a.IsEqualTo(b);

        /// <summary>Whether two vectors differ by more than <see cref="Tolerance.Global"/> allows.</summary>
        /// <param name="a">A vector.</param>
        /// <param name="b">Another.</param>
        public static bool operator !=(Vector3d a, Vector3d b) => !a.IsEqualTo(b);

        /// <summary>The sum of this vector and another.</summary>
        /// <param name="v">The other.</param>
        /// <returns>The sum.</returns>
        public Vector3d Add(Vector3d v) => this + v;

        /// <summary>This vector less another.</summary>
        /// <param name="v">The other.</param>
        /// <returns>The difference.</returns>
        public Vector3d Subtract(Vector3d v) => this - v;

        /// <summary>The vector times a factor.</summary>
        /// <param name="value">The factor.</param>
        /// <returns>The new vector.</returns>
        public Vector3d MultiplyBy(double value) => this * value;

        /// <summary>The vector divided.</summary>
        /// <param name="value">The divisor.</param>
        /// <returns>The new vector.</returns>
        public Vector3d DivideBy(double value) => this / value;

        /// <summary>The vector the other way.</summary>
        /// <returns>The new vector.</returns>
        public Vector3d Negate() => -this;

        /// <summary>The dot product.</summary>
        /// <param name="v">The other vector.</param>
        /// <returns>The product.</returns>
        public double DotProduct(Vector3d v) => (X * v.X) + (Y * v.Y) + (Z * v.Z);

        /// <summary>The cross product: X cross Y is Z.</summary>
        /// <param name="vector">The other vector.</param>
        /// <returns>The product.</returns>
        public Vector3d CrossProduct(Vector3d vector) =>
            new((Y * vector.Z) - (Z * vector.Y), (Z * vector.X) - (X * vector.Z), (X * vector.Y) - (Y * vector.X));

        /// <summary>
        /// A vector of length 1 square to this one, the one AutoCAD takes: the Z axis cross this vector, or the Y axis cross
        /// it where X and Y are both less than 1/64 as they are, not made of length 1 first, and the vector does not run along
        /// the Y axis. So (0, 0, 1) gives (1, 0, 0), (1, 1, 100) gives (-0.707, 0.707, 0) and (0, 0.001, 0) gives (-1, 0, 0).
        /// </summary>
        /// <returns>The new vector; the zero vector for itself.</returns>
        public Vector3d GetPerpendicularVector()
        {
            if (Math.Abs(X) < NearZ && Math.Abs(Y) < NearZ)
            {
                Vector3d fromY = YAxis.CrossProduct(this);
                if (!fromY.IsZeroLength())
                {
                    return fromY.GetNormal();
                }
            }

            return ZAxis.CrossProduct(this).GetNormal();
        }

        /// <summary>The vector of length 1 the same way, by <see cref="Tolerance.Global"/>.</summary>
        /// <returns>The new vector; a vector of no length as it is.</returns>
        public Vector3d GetNormal() => GetNormal(Tolerance.Global);

        /// <summary>The vector of length 1 the same way.</summary>
        /// <param name="tolerance">A vector no longer than its <see cref="Tolerance.EqualVector"/> has no direction.</param>
        /// <returns>The new vector; a vector of no length as it is.</returns>
        public Vector3d GetNormal(Tolerance tolerance)
        {
            double length = Length;
            return length <= tolerance.EqualVector ? this : this * (1.0 / length);
        }

        /// <summary>The vector turned about an axis.</summary>
        /// <param name="angle">Radians, counterclockwise seen from where the axis points.</param>
        /// <param name="axis">The axis' direction, of any length.</param>
        /// <returns>The new vector.</returns>
        public Vector3d RotateBy(double angle, Vector3d axis)
        {
            Vector3d unit = axis.GetNormal();
            double cos = Math.Cos(angle);
            double sin = Math.Sin(angle);
            // The part along the axis stays; what stands square to it turns in its plane. Added in AutoCAD's order.
            Vector3d along = unit * DotProduct(unit);
            Vector3d square = this - along;
            return along + ((square * cos) + (unit.CrossProduct(square) * sin));
        }

        /// <summary>
        /// The vector reflected in the plane a normal stands on, the normal as it is: give one of length 1 for a plain
        /// reflection.
        /// </summary>
        /// <param name="normalToPlane">The plane's normal.</param>
        /// <returns>The new vector.</returns>
        public Vector3d Mirror(Vector3d normalToPlane) => this - (normalToPlane * (2.0 * DotProduct(normalToPlane)));

        /// <summary>The vector's part that lies in the plane a normal stands on.</summary>
        /// <param name="planeNormal">The plane's normal, of any length; the zero vector gives NaN.</param>
        /// <returns>The new vector.</returns>
        public Vector3d OrthoProjectTo(Vector3d planeNormal) => ProjectTo(planeNormal, planeNormal);

        /// <summary>The vector brought into a plane along a direction; along the plane itself it gives infinities.</summary>
        /// <param name="planeNormal">The plane's normal.</param>
        /// <param name="projectDirection">The direction.</param>
        /// <returns>The new vector.</returns>
        public Vector3d ProjectTo(Vector3d planeNormal, Vector3d projectDirection) =>
            this - (projectDirection * (DotProduct(planeNormal) / projectDirection.DotProduct(planeNormal)));

        /// <summary>The vector transformed; a matrix moves no vector.</summary>
        /// <param name="leftSide">The matrix.</param>
        /// <returns>The new vector.</returns>
        public Vector3d TransformBy(Matrix3d leftSide) => leftSide.Apply(this);

        /// <summary>The angle between the two vectors, from 0 to π.</summary>
        /// <param name="vector">The other vector.</param>
        /// <returns>Radians; 0 where either has no length.</returns>
        public double GetAngleTo(Vector3d vector) => Math.Atan2(CrossProduct(vector).Length, DotProduct(vector));

        /// <summary>
        /// The angle from this vector to another, from 0 up to 2π, counterclockwise seen from where the reference points.
        /// </summary>
        /// <param name="vector">The other vector.</param>
        /// <param name="referenceVector">Says from which side; along the plane of the two it gives the angle up to π.</param>
        /// <returns>Radians.</returns>
        public double GetAngleTo(Vector3d vector, Vector3d referenceVector)
        {
            double angle = GetAngleTo(vector);
            return CrossProduct(vector).DotProduct(referenceVector) < 0.0 ? (2.0 * Math.PI) - angle : angle;
        }

        /// <summary>
        /// The angle in a plane from its X axis to the vector's part in it, from 0 up to 2π, as
        /// <see cref="Vector2d.Angle"/> takes it.
        /// </summary>
        /// <param name="plane">The plane.</param>
        /// <returns>Radians.</returns>
        public double AngleOnPlane(PlanarEntity plane)
        {
            CoordinateSystem3d system = plane.GetCoordinateSystem();
            return new Vector2d(DotProduct(system.Xaxis), DotProduct(system.Yaxis)).Angle;
        }

        /// <summary>The vector in a plane's own coordinates: so much of each of the plane's two directions.</summary>
        /// <param name="plane">The plane.</param>
        /// <returns>The coordinates.</returns>
        public Vector2d Convert2d(PlanarEntity plane) => plane.Within(this);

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
        public bool IsEqualTo(Vector3d vector) => IsEqualTo(vector, Tolerance.Global);

        /// <summary>Whether the difference of two vectors is no longer than the tolerance's vector value.</summary>
        /// <param name="vector">The other vector.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where it is.</returns>
        public bool IsEqualTo(Vector3d vector, Tolerance tolerance) =>
            (this - vector).LengthSqrd <= tolerance.EqualVector * tolerance.EqualVector;

        /// <summary>Whether two vectors run one way or opposite ways, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="vector">The other vector.</param>
        /// <returns>True where they do.</returns>
        public bool IsParallelTo(Vector3d vector) => IsParallelTo(vector, Tolerance.Global);

        /// <summary>
        /// Whether two vectors run one way or opposite ways: each made of length 1 by <see cref="Tolerance.Global"/>, then
        /// compared by the tolerance given.
        /// </summary>
        /// <param name="vector">The other vector.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they do.</returns>
        public bool IsParallelTo(Vector3d vector, Tolerance tolerance)
        {
            Vector3d mine = GetNormal();
            Vector3d other = vector.GetNormal();
            return Near(mine, other, tolerance) || Near(mine, -other, tolerance);
        }

        /// <summary>Whether two vectors run one way, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="vector">The other vector.</param>
        /// <returns>True where they do.</returns>
        public bool IsCodirectionalTo(Vector3d vector) => IsCodirectionalTo(vector, Tolerance.Global);

        /// <summary>Whether two vectors run one way.</summary>
        /// <param name="vector">The other vector.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they do.</returns>
        public bool IsCodirectionalTo(Vector3d vector, Tolerance tolerance) =>
            Near(GetNormal(), vector.GetNormal(), tolerance);

        /// <summary>Whether two vectors stand square, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="vector">The other vector.</param>
        /// <returns>True where they do.</returns>
        public bool IsPerpendicularTo(Vector3d vector) => IsPerpendicularTo(vector, Tolerance.Global);

        /// <summary>Whether two vectors stand square. A vector of no length is square to every vector.</summary>
        /// <param name="vector">The other vector.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they do.</returns>
        public bool IsPerpendicularTo(Vector3d vector, Tolerance tolerance) =>
            Math.Abs(GetNormal().DotProduct(vector.GetNormal())) <= tolerance.EqualVector;

        /// <summary>The three numbers in an array.</summary>
        /// <returns>X, Y and Z.</returns>
        public double[] ToArray() => new[] { X, Y, Z };

        // Directions, unlike IsEqualTo, are compared by the length itself: a tolerance below nought finds none, as in
        // AutoCAD 2021.
        private static bool Near(Vector3d a, Vector3d b, Tolerance tolerance) =>
            (a - b).Length <= tolerance.EqualVector;

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is Vector3d other && IsEqualTo(other);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(X, Y, Z);

        /// <summary>Writes the vector as "(1.5,2,0)", with the digits of the current culture.</summary>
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
        public string ToString(string format, IFormatProvider provider) => NumberText.Triple(X, Y, Z, format, provider);
    }
}
