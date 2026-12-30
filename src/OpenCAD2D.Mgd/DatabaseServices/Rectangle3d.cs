using System;
using OpenCAD2D.Geometry;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>A rectangle of the world by its four corners, as AutoCAD's <c>Rectangle3d</c>.</summary>
    public struct Rectangle3d
    {
        /// <summary>Makes a rectangle of its corners.</summary>
        /// <param name="upperLeft">The upper left.</param>
        /// <param name="upperRight">The upper right.</param>
        /// <param name="lowerLeft">The lower left.</param>
        /// <param name="lowerRight">The lower right.</param>
        public Rectangle3d(Point3d upperLeft, Point3d upperRight, Point3d lowerLeft, Point3d lowerRight)
        {
            UpperLeft = upperLeft;
            UpperRight = upperRight;
            LowerLeft = lowerLeft;
            LowerRight = lowerRight;
        }

        /// <summary>Gets the upper left corner.</summary>
        public readonly Point3d UpperLeft { get; }

        /// <summary>Gets the upper right corner.</summary>
        public readonly Point3d UpperRight { get; }

        /// <summary>Gets the lower left corner.</summary>
        public readonly Point3d LowerLeft { get; }

        /// <summary>Gets the lower right corner.</summary>
        public readonly Point3d LowerRight { get; }

        /// <summary>Writes the four corners.</summary>
        /// <returns>The words.</returns>
        public override readonly string ToString() => ToString(null);

        /// <summary>Writes the four corners in a culture's numbers.</summary>
        /// <param name="provider">The culture; null for the current one.</param>
        /// <returns>The words.</returns>
        public readonly string ToString(IFormatProvider provider) =>
            "("
            + UpperLeft.ToString(provider)
            + ","
            + UpperRight.ToString(provider)
            + ","
            + LowerLeft.ToString(provider)
            + ","
            + LowerRight.ToString(provider)
            + ")";
    }
}
