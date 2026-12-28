using System;
using System.Globalization;

namespace OpenCAD2D.Geometry
{
    /// <summary>A point in space, in drawing units.</summary>
    public readonly partial struct Point3d : IFormattable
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

        /// <summary>Makes a point of three numbers, X, Y and Z.</summary>
        /// <param name="xyz">The numbers.</param>
        public Point3d(double[] xyz)
            : this(xyz[0], xyz[1], xyz[2]) { }

        /// <summary>Gets the point 0, 0, 0.</summary>
        public static Point3d Origin => default;

        /// <summary>Gets the X.</summary>
        public double X { get; }

        /// <summary>Gets the Y.</summary>
        public double Y { get; }

        /// <summary>Gets the Z.</summary>
        public double Z { get; }

        /// <summary>Compares the numbers exactly.</summary>
        public static bool operator ==(Point3d a, Point3d b) => a.Equals(b);

        /// <summary>Compares the numbers exactly.</summary>
        public static bool operator !=(Point3d a, Point3d b) => !a.Equals(b);

        /// <inheritdoc/>
        public override bool Equals(object obj) =>
            obj is Point3d other && X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(X, Y, Z);

        /// <summary>Writes the point as "(1,2,3)".</summary>
        public override string ToString() => ToString(null, null);

        /// <summary>Writes the point as "(1,2,3)" with a number format of the caller's.</summary>
        /// <param name="format">The format of each number.</param>
        /// <param name="provider">The culture.</param>
        /// <returns>The text.</returns>
        public string ToString(string format, IFormatProvider provider) =>
            "("
            + X.ToString(format, provider)
            + ","
            + Y.ToString(format, provider)
            + ","
            + Z.ToString(format, provider)
            + ")";

        /// <summary>Writes the point with a culture.</summary>
        /// <param name="provider">The culture.</param>
        /// <returns>The text.</returns>
        public string ToString(IFormatProvider provider) => ToString(null, provider);
    }
}
