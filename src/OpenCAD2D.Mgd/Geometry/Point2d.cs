using System;

namespace OpenCAD2D.Geometry
{
    /// <summary>A point of a plane, in drawing units.</summary>
    public readonly partial struct Point2d : IFormattable
    {
        /// <summary>Makes a point.</summary>
        /// <param name="x">Its X.</param>
        /// <param name="y">Its Y.</param>
        public Point2d(double x, double y)
        {
            X = x;
            Y = y;
        }

        /// <summary>Makes a point of two numbers, X and Y.</summary>
        /// <param name="xy">The numbers.</param>
        public Point2d(double[] xy)
            : this(xy[0], xy[1]) { }

        /// <summary>Gets the point 0, 0.</summary>
        public static Point2d Origin => default;

        /// <summary>Gets the X.</summary>
        public double X { get; }

        /// <summary>Gets the Y.</summary>
        public double Y { get; }

        /// <summary>Compares the numbers exactly.</summary>
        public static bool operator ==(Point2d a, Point2d b) => a.Equals(b);

        /// <summary>Compares the numbers exactly.</summary>
        public static bool operator !=(Point2d a, Point2d b) => !a.Equals(b);

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is Point2d other && X.Equals(other.X) && Y.Equals(other.Y);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(X, Y);

        /// <summary>Writes the point as "(1,2)".</summary>
        public override string ToString() => ToString(null, null);

        /// <summary>Writes the point as "(1,2)" with a number format of the caller's.</summary>
        /// <param name="format">The format of each number.</param>
        /// <param name="provider">The culture.</param>
        /// <returns>The text.</returns>
        public string ToString(string format, IFormatProvider provider) =>
            "(" + X.ToString(format, provider) + "," + Y.ToString(format, provider) + ")";

        /// <summary>Writes the point with a culture.</summary>
        /// <param name="provider">The culture.</param>
        /// <returns>The text.</returns>
        public string ToString(IFormatProvider provider) => ToString(null, provider);
    }
}
