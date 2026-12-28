using System;
using System.Globalization;

namespace OpenCAD2D.Geometry
{
    /// <summary>A point of the drawing, as AutoCAD's <c>Point3d</c>: a value of X, Y and Z, in drawing units.</summary>
    public readonly struct Point3d : IEquatable<Point3d>
    {
        /// <summary>Makes the point (x, y, z).</summary>
        /// <param name="x">The x coordinate.</param>
        /// <param name="y">The y coordinate.</param>
        /// <param name="z">The z coordinate.</param>
        public Point3d(double x, double y, double z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        /// <summary>The point (0, 0, 0).</summary>
        public static Point3d Origin => default;

        /// <summary>The x coordinate.</summary>
        public double X { get; }

        /// <summary>The y coordinate.</summary>
        public double Y { get; }

        /// <summary>The z coordinate.</summary>
        public double Z { get; }

        /// <summary>Whether two points have the same three numbers.</summary>
        /// <param name="a">A point.</param>
        /// <param name="b">Another.</param>
        /// <returns>True where they have.</returns>
        public static bool operator ==(Point3d a, Point3d b) => a.Equals(b);

        /// <summary>Whether two points differ in a number.</summary>
        /// <param name="a">A point.</param>
        /// <param name="b">Another.</param>
        /// <returns>True where they differ.</returns>
        public static bool operator !=(Point3d a, Point3d b) => !a.Equals(b);

        /// <summary>Whether another point has the same three numbers, bit for bit of no tolerance.</summary>
        /// <param name="other">The other point.</param>
        /// <returns>True where it has.</returns>
        public bool Equals(Point3d other) => X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);

        /// <summary>Whether an object is a point of the same three numbers.</summary>
        /// <param name="obj">The object.</param>
        /// <returns>True where it is.</returns>
        public override bool Equals(object obj) => obj is Point3d point && Equals(point);

        /// <summary>A hash of the three numbers.</summary>
        /// <returns>The hash.</returns>
        public override int GetHashCode() => HashCode.Combine(X, Y, Z);

        /// <summary>The point as AutoCAD writes it: (1,2,3).</summary>
        /// <returns>The words.</returns>
        public override string ToString() => string.Create(CultureInfo.CurrentCulture, $"({X},{Y},{Z})");
    }
}
