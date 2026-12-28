using System;

namespace OpenCAD2D.Geometry
{
    /// <summary>An origin and two axes in a plane, kept as they are given, as AutoCAD's <c>CoordinateSystem2d</c>.</summary>
    public struct CoordinateSystem2d : IFormattable
    {
        /// <summary>Makes a coordinate system.</summary>
        /// <param name="o">The origin.</param>
        /// <param name="x">The X axis.</param>
        /// <param name="y">The Y axis.</param>
        public CoordinateSystem2d(Point2d o, Vector2d x, Vector2d y)
        {
            Origin = o;
            Xaxis = x;
            Yaxis = y;
        }

        /// <summary>Gets the origin.</summary>
        public Point2d Origin { get; }

        /// <summary>Gets the X axis.</summary>
        public Vector2d Xaxis { get; }

        /// <summary>Gets the Y axis.</summary>
        public Vector2d Yaxis { get; }

        /// <summary>Whether two are equal within <see cref="Tolerance.Global"/>.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator ==(CoordinateSystem2d a, CoordinateSystem2d b) => a.IsEqualTo(b);

        /// <summary>Whether two differ by more than <see cref="Tolerance.Global"/> allows.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator !=(CoordinateSystem2d a, CoordinateSystem2d b) => !a.IsEqualTo(b);

        /// <summary>Whether two are equal within <see cref="Tolerance.Global"/>.</summary>
        /// <param name="a">The other.</param>
        /// <returns>True where they are.</returns>
        public bool IsEqualTo(CoordinateSystem2d a) => IsEqualTo(a, Tolerance.Global);

        /// <summary>Whether the origins are one point and the axes equal vectors.</summary>
        /// <param name="a">The other.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they are.</returns>
        public bool IsEqualTo(CoordinateSystem2d a, Tolerance tolerance) =>
            Origin.IsEqualTo(a.Origin, tolerance)
            && Xaxis.IsEqualTo(a.Xaxis, tolerance)
            && Yaxis.IsEqualTo(a.Yaxis, tolerance);

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is CoordinateSystem2d other && IsEqualTo(other);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(Origin, Xaxis, Yaxis);

        /// <summary>Writes "((1,2),(1,0),(0,1),)", with AutoCAD's comma before the last bracket.</summary>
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
            "("
            + Origin.ToString(format, provider)
            + ","
            + Xaxis.ToString(format, provider)
            + ","
            + Yaxis.ToString(format, provider)
            + ",)";
    }

    /// <summary>An origin and three axes in space, as AutoCAD's <c>CoordinateSystem3d</c>.</summary>
    public struct CoordinateSystem3d : IFormattable
    {
        /// <summary>Makes a coordinate system; the Z axis is X cross Y, of whatever length that has.</summary>
        /// <param name="o">The origin.</param>
        /// <param name="x">The X axis.</param>
        /// <param name="y">The Y axis.</param>
        public CoordinateSystem3d(Point3d o, Vector3d x, Vector3d y)
            : this(o, x, y, x.CrossProduct(y)) { }

        internal CoordinateSystem3d(Point3d o, Vector3d x, Vector3d y, Vector3d z)
        {
            Origin = o;
            Xaxis = x;
            Yaxis = y;
            Zaxis = z;
        }

        /// <summary>Gets the origin.</summary>
        public Point3d Origin { get; }

        /// <summary>Gets the X axis.</summary>
        public Vector3d Xaxis { get; }

        /// <summary>Gets the Y axis.</summary>
        public Vector3d Yaxis { get; }

        /// <summary>Gets the Z axis.</summary>
        public Vector3d Zaxis { get; }

        /// <summary>Whether two are equal within <see cref="Tolerance.Global"/>.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator ==(CoordinateSystem3d a, CoordinateSystem3d b) => a.IsEqualTo(b);

        /// <summary>Whether two differ by more than <see cref="Tolerance.Global"/> allows.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        public static bool operator !=(CoordinateSystem3d a, CoordinateSystem3d b) => !a.IsEqualTo(b);

        /// <summary>Whether two are equal within <see cref="Tolerance.Global"/>.</summary>
        /// <param name="a">The other.</param>
        /// <returns>True where they are.</returns>
        public bool IsEqualTo(CoordinateSystem3d a) => IsEqualTo(a, Tolerance.Global);

        /// <summary>Whether the origins are one point and the axes equal vectors.</summary>
        /// <param name="a">The other.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>True where they are.</returns>
        public bool IsEqualTo(CoordinateSystem3d a, Tolerance tolerance) =>
            Origin.IsEqualTo(a.Origin, tolerance)
            && Xaxis.IsEqualTo(a.Xaxis, tolerance)
            && Yaxis.IsEqualTo(a.Yaxis, tolerance)
            && Zaxis.IsEqualTo(a.Zaxis, tolerance);

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is CoordinateSystem3d other && IsEqualTo(other);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(Origin, Xaxis, Yaxis, Zaxis);

        /// <summary>Writes "((0,0,0),(1,0,0),(0,1,0),(0,0,1))".</summary>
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
            "("
            + Origin.ToString(format, provider)
            + ","
            + Xaxis.ToString(format, provider)
            + ","
            + Yaxis.ToString(format, provider)
            + ","
            + Zaxis.ToString(format, provider)
            + ")";
    }
}
