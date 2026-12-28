using System;
using OpenCAD2D.Geometry;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A rectangle of a plane by its two corners, as AutoCAD's <c>Extents2d</c>. The corners are kept as they are given:
    /// nothing asks the first to be the lower one.
    /// </summary>
    public struct Extents2d : IFormattable
    {
        /// <summary>Makes it of two corners.</summary>
        /// <param name="minimum">The lower left corner.</param>
        /// <param name="maximum">The upper right corner.</param>
        public Extents2d(Point2d minimum, Point2d maximum)
        {
            MinPoint = minimum;
            MaxPoint = maximum;
        }

        /// <summary>Makes it of the numbers of two corners.</summary>
        /// <param name="minX">The left.</param>
        /// <param name="minY">The bottom.</param>
        /// <param name="maxX">The right.</param>
        /// <param name="maxY">The top.</param>
        public Extents2d(double minX, double minY, double maxX, double maxY)
            : this(new Point2d(minX, minY), new Point2d(maxX, maxY)) { }

        /// <summary>Gets the first corner.</summary>
        public Point2d MinPoint { get; }

        /// <summary>Gets the second corner.</summary>
        public Point2d MaxPoint { get; }

        /// <summary>Whether two have the corners of each other, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator ==(Extents2d a, Extents2d b) => a.IsEqualTo(b);

        /// <summary>Whether two differ in a corner.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator !=(Extents2d a, Extents2d b) => !a.IsEqualTo(b);

        /// <summary>Whether another has the same corners, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="a">The other.</param>
        /// <returns>True where it does.</returns>
        public bool IsEqualTo(Extents2d a) => IsEqualTo(a, Tolerance.Global);

        /// <summary>Whether another has the same corners.</summary>
        /// <param name="a">The other.</param>
        /// <param name="tolerance">Its <see cref="Tolerance.EqualPoint"/> is taken.</param>
        /// <returns>True where it does.</returns>
        public bool IsEqualTo(Extents2d a, Tolerance tolerance) =>
            MinPoint.IsEqualTo(a.MinPoint, tolerance) && MaxPoint.IsEqualTo(a.MaxPoint, tolerance);

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is Extents2d other && IsEqualTo(other);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(MinPoint, MaxPoint);

        /// <summary>Writes "((1,2),(4,5))".</summary>
        /// <returns>The text.</returns>
        public override string ToString() => ToString(null, null);

        /// <summary>Writes it with a culture.</summary>
        /// <param name="provider">The culture; null for the current one.</param>
        /// <returns>The text.</returns>
        public string ToString(IFormatProvider provider) => ToString(null, provider);

        /// <summary>Writes it with a number format and a culture.</summary>
        /// <param name="format">The format of each number; null for 15 digits.</param>
        /// <param name="provider">The culture; null for the current one.</param>
        /// <returns>The text.</returns>
        public string ToString(string format, IFormatProvider provider) =>
            "(" + MinPoint.ToString(format, provider) + "," + MaxPoint.ToString(format, provider) + ")";
    }
}
