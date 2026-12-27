using GeometryHelper.Geometry;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// One piece of a table as its bands of column letters and row numbers are drawn round it: a table of 8 rows broken into
    /// three has three of them, the second numbered from 4 where the first ends at 3.
    /// </summary>
    public sealed class TableBandPiece
    {
        internal TableBandPiece(
            GeoPoint2[] corners,
            GeoPoint2[] columns,
            GeoPoint2[] rows,
            int[] numbers,
            GeoPoint2[] range,
            int firstRow,
            int lastRow
        )
        {
            Corners = corners;
            Columns = columns;
            Rows = rows;
            Numbers = numbers;
            Range = range;
            FirstRow = firstRow;
            LastRow = lastRow;
        }

        /// <summary>Gets the piece's corners in the drawing, the top left first, then about it.</summary>
        internal GeoPoint2[] Corners { get; }

        /// <summary>Gets where the lines between columns meet the piece's top edge, its two corners first and last.</summary>
        internal GeoPoint2[] Columns { get; }

        /// <summary>Gets where the lines between rows meet the piece's left edge, its two corners first and last.</summary>
        internal GeoPoint2[] Rows { get; }

        /// <summary>Gets the number beside each row, counted from 1; nought beside a label repeated above the piece.</summary>
        internal int[] Numbers { get; }

        /// <summary>Gets the corners of the part of the cells selected that the piece holds; none where it holds none.</summary>
        internal GeoPoint2[] Range { get; }

        /// <summary>Gets the first of the piece's own rows, counted from nought.</summary>
        internal int FirstRow { get; }

        /// <summary>Gets the last of the piece's rows.</summary>
        internal int LastRow { get; }
    }
}
