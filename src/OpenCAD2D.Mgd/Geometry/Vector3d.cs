using System;
using System.Globalization;

namespace OpenCAD2D.Geometry
{
    /// <summary>A direction and length, as AutoCAD's <c>Vector3d</c>: a value of X, Y and Z.</summary>
    public readonly struct Vector3d : IEquatable<Vector3d>
    {
        /// <summary>Makes the vector (x, y, z).</summary>
        /// <param name="x">The x coordinate.</param>
        /// <param name="y">The y coordinate.</param>
        /// <param name="z">The z coordinate.</param>
        public Vector3d(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        /// <summary>The direction (0, 0, 1).</summary>
        public static Vector3d ZAxis => new Vector3d(0.0, 0.0, 1.0);

        /// <summary>The x coordinate.</summary>
        public double X { get; }

        /// <summary>The y coordinate.</summary>
        public double Y { get; }

        /// <summary>The z coordinate.</summary>
        public double Z { get; }

        /// <summary>Whether two vectors have the same three numbers.</summary>
        /// <param name="a">A vector.</param>
        /// <param name="b">Another.</param>
        /// <returns>True where they have.</returns>
        public static bool operator ==(Vector3d a, Vector3d b) => a.Equals(b);

        /// <summary>Whether two vectors differ in a number.</summary>
        /// <param name="a">A vector.</param>
        /// <param name="b">Another.</param>
        /// <returns>True where they differ.</returns>
        public static bool operator !=(Vector3d a, Vector3d b) => !a.Equals(b);

        /// <summary>Whether another vector has the same three numbers, bit for bit of no tolerance.</summary>
        /// <param name="other">The other vector.</param>
        /// <returns>True where it has.</returns>
        public bool Equals(Vector3d other) => X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);

        /// <summary>Whether an object is a vector of the same three numbers.</summary>
        /// <param name="obj">The object.</param>
        /// <returns>True where it is.</returns>
        public override bool Equals(object obj) => obj is Vector3d vector && Equals(vector);

        /// <summary>A hash of the three numbers.</summary>
        /// <returns>The hash.</returns>
        public override int GetHashCode() => HashCode.Combine(X, Y, Z);

        /// <summary>The vector as AutoCAD writes it: (1,2,3).</summary>
        /// <returns>The words.</returns>
        public override string ToString() => string.Create(CultureInfo.CurrentCulture, $"({X},{Y},{Z})");
    }
}
