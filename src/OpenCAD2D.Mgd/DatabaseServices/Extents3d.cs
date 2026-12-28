using System;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>A box along the world's axes by its two corners, as AutoCAD's <c>Extents3d</c>.</summary>
    /// <remarks>
    /// <c>new Extents3d()</c> holds nothing: its lower corner is at 1e20 and its upper one at -1e20, and the first point
    /// added is both. <c>default(Extents3d)</c> is the point at the origin.
    /// </remarks>
    public struct Extents3d : IFormattable
    {
        private const double Nothing = 1e20;

        private Point3d _min;
        private Point3d _max;

        /// <summary>Makes a box that holds nothing.</summary>
        public Extents3d()
        {
            _min = new Point3d(Nothing, Nothing, Nothing);
            _max = new Point3d(-Nothing, -Nothing, -Nothing);
        }

        /// <summary>Makes it of two corners.</summary>
        /// <param name="min">The lower corner.</param>
        /// <param name="max">The upper one.</param>
        /// <exception cref="Exception">eInvalidInput where a number of the lower one is above the upper one's.</exception>
        public Extents3d(Point3d min, Point3d max)
            : this() => Set(min, max);

        /// <summary>Gets the lower corner.</summary>
        public readonly Point3d MinPoint => _min;

        /// <summary>Gets the upper corner.</summary>
        public readonly Point3d MaxPoint => _max;

        // Nothing has been added yet: what AutoCAD's leaves as it is when it is transformed.
        private readonly bool Empty => _min.X > _max.X || _min.Y > _max.Y || _min.Z > _max.Z;

        /// <summary>Whether two have the corners of each other, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator ==(Extents3d a, Extents3d b) => a.IsEqualTo(b);

        /// <summary>Whether two differ in a corner.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator !=(Extents3d a, Extents3d b) => !a.IsEqualTo(b);

        /// <summary>Makes it the box of two corners.</summary>
        /// <param name="min">The lower corner.</param>
        /// <param name="max">The upper one.</param>
        /// <exception cref="Exception">eInvalidInput where a number of the lower one is above the upper one's.</exception>
        public void Set(Point3d min, Point3d max)
        {
            if (!(min.X <= max.X && min.Y <= max.Y && min.Z <= max.Z))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            _min = min;
            _max = max;
        }

        /// <summary>Grows the box to hold a point.</summary>
        /// <param name="pt">The point.</param>
        public void AddPoint(Point3d pt)
        {
            _min = new Point3d(Lower(_min.X, pt.X), Lower(_min.Y, pt.Y), Lower(_min.Z, pt.Z));
            _max = new Point3d(Upper(_max.X, pt.X), Upper(_max.Y, pt.Y), Upper(_max.Z, pt.Z));
        }

        /// <summary>Grows the box to hold another; one that holds nothing adds nothing.</summary>
        /// <param name="source">The other box.</param>
        public void AddExtents(Extents3d source)
        {
            Point3d min = source._min;
            Point3d max = source._max;
            _min = new Point3d(Lower(_min.X, min.X), Lower(_min.Y, min.Y), Lower(_min.Z, min.Z));
            _max = new Point3d(Upper(_max.X, max.X), Upper(_max.Y, max.Y), Upper(_max.Z, max.Z));
        }

        /// <summary>
        /// Grows the box to hold its two corners moved by a vector. So a positive number of the vector raises the upper side
        /// and a negative one lowers the lower side.
        /// </summary>
        /// <param name="vector">The way.</param>
        public void ExpandBy(Vector3d vector)
        {
            Point3d first = _min + vector;
            Point3d second = _max + vector;
            AddPoint(first);
            AddPoint(second);
        }

        /// <summary>Makes it the box around its eight corners transformed; one that holds nothing stays.</summary>
        /// <param name="mat">The matrix.</param>
        public void TransformBy(Matrix3d mat)
        {
            if (Empty)
            {
                return;
            }

            Point3d min = _min;
            Point3d max = _max;
            var made = new Extents3d();
            for (int corner = 0; corner < 8; corner++)
            {
                made.AddPoint(
                    new Point3d(
                        (corner & 1) == 0 ? min.X : max.X,
                        (corner & 2) == 0 ? min.Y : max.Y,
                        (corner & 4) == 0 ? min.Z : max.Z
                    ).TransformBy(mat)
                );
            }

            this = made;
        }

        /// <summary>Whether another has the same corners, by <see cref="Tolerance.Global"/>.</summary>
        /// <param name="a">The other.</param>
        /// <returns>True where it does.</returns>
        public readonly bool IsEqualTo(Extents3d a) => IsEqualTo(a, Tolerance.Global);

        /// <summary>Whether another has the same corners.</summary>
        /// <param name="a">The other.</param>
        /// <param name="tolerance">Its <see cref="Tolerance.EqualPoint"/> is taken.</param>
        /// <returns>True where it does.</returns>
        public readonly bool IsEqualTo(Extents3d a, Tolerance tolerance) =>
            _min.IsEqualTo(a._min, tolerance) && _max.IsEqualTo(a._max, tolerance);

        /// <inheritdoc/>
        public override readonly bool Equals(object obj) => obj is Extents3d other && IsEqualTo(other);

        /// <inheritdoc/>
        public override readonly int GetHashCode() => HashCode.Combine(_min, _max);

        /// <summary>Writes "((1,2,3),(4,5,6))".</summary>
        /// <returns>The text.</returns>
        public override readonly string ToString() => ToString(null, null);

        /// <summary>Writes it with a culture.</summary>
        /// <param name="provider">The culture; null for the current one.</param>
        /// <returns>The text.</returns>
        public readonly string ToString(IFormatProvider provider) => ToString(null, provider);

        /// <summary>Writes it with a number format and a culture.</summary>
        /// <param name="format">The format of each number; null for 15 digits.</param>
        /// <param name="provider">The culture; null for the current one.</param>
        /// <returns>The text.</returns>
        public readonly string ToString(string format, IFormatProvider provider) =>
            "(" + _min.ToString(format, provider) + "," + _max.ToString(format, provider) + ")";

        // As AutoCAD 2021 compares: a number held that is no number gives way to the next one, which Math.Min would not.
        private static double Lower(double held, double given) => held < given ? held : given;

        private static double Upper(double held, double given) => held > given ? held : given;
    }
}
