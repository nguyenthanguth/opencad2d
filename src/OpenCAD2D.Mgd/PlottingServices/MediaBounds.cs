using System;
using System.Globalization;
using OpenCAD2D.Geometry;

namespace OpenCAD2D.PlottingServices
{
    /// <summary>
    /// A sheet and what can be printed of it, mm, as AutoCAD's <c>MediaBounds</c>: ISO A4 of the PDF plotter is a page of
    /// 210 by 297, printable from (5, 17) to (205, 280).
    /// </summary>
    public struct MediaBounds
    {
        /// <summary>Makes the bounds of a sheet.</summary>
        /// <param name="pageSize">The sheet's width and height.</param>
        /// <param name="lowerLeftPrintableArea">The lower left corner of what can be printed.</param>
        /// <param name="upperRightPrintableArea">The upper right corner of what can be printed.</param>
        public MediaBounds(Point2d pageSize, Point2d lowerLeftPrintableArea, Point2d upperRightPrintableArea)
        {
            PageSize = pageSize;
            LowerLeftPrintableArea = lowerLeftPrintableArea;
            UpperRightPrintableArea = upperRightPrintableArea;
        }

        /// <summary>Gets or sets the sheet's width and height.</summary>
        public Point2d PageSize { get; set; }

        /// <summary>Gets or sets the lower left corner of what can be printed.</summary>
        public Point2d LowerLeftPrintableArea { get; set; }

        /// <summary>Gets or sets the upper right corner of what can be printed.</summary>
        public Point2d UpperRightPrintableArea { get; set; }

        /// <summary>Gets whether another has the same three points within the usual tolerance.</summary>
        /// <param name="a">The other.</param>
        /// <returns>Whether it has.</returns>
        public bool IsEqualTo(MediaBounds a) => IsEqualTo(a, Tolerance.Global);

        /// <summary>Gets whether another has the same three points within a tolerance.</summary>
        /// <param name="a">The other.</param>
        /// <param name="tolerance">How close is equal.</param>
        /// <returns>Whether it has.</returns>
        public bool IsEqualTo(MediaBounds a, Tolerance tolerance) =>
            PageSize.IsEqualTo(a.PageSize, tolerance)
            && LowerLeftPrintableArea.IsEqualTo(a.LowerLeftPrintableArea, tolerance)
            && UpperRightPrintableArea.IsEqualTo(a.UpperRightPrintableArea, tolerance);

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is MediaBounds other && this == other;

        /// <inheritdoc/>
        public override int GetHashCode() =>
            HashCode.Combine(PageSize, LowerLeftPrintableArea, UpperRightPrintableArea);

        /// <inheritdoc/>
        public override string ToString() => ToString(CultureInfo.CurrentCulture);

        /// <summary>Gets the three points in words.</summary>
        /// <param name="provider">How numbers are written.</param>
        /// <returns>As <c>((210,297),(5,17),(205,280))</c>.</returns>
        public string ToString(IFormatProvider provider) =>
            "("
            + PageSize.ToString(provider)
            + ","
            + LowerLeftPrintableArea.ToString(provider)
            + ","
            + UpperRightPrintableArea.ToString(provider)
            + ")";

        /// <summary>Gets whether the numbers of two are the same.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        /// <returns>Whether they are.</returns>
        public static bool operator ==(MediaBounds a, MediaBounds b) =>
            a.PageSize == b.PageSize
            && a.LowerLeftPrintableArea == b.LowerLeftPrintableArea
            && a.UpperRightPrintableArea == b.UpperRightPrintableArea;

        /// <summary>Gets whether the numbers of two differ.</summary>
        /// <param name="a">One.</param>
        /// <param name="b">The other.</param>
        /// <returns>Whether they do.</returns>
        public static bool operator !=(MediaBounds a, MediaBounds b) => !(a == b);
    }
}
