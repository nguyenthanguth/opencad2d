using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The grips of a whole table selected, as AutoCAD 2021 gives them.</summary>
    public static partial class CadGrips
    {
        /// <summary>
        /// A table's grips: the move grip at its top left corner, a column grip on its top edge at each line between two
        /// columns, the stretch grips at its top right (width), bottom left (height) and bottom right (both) corners, and the
        /// table breaking grip at the middle of its bottom edge. A table of five columns has nine. A table broken into pieces
        /// has these on its first piece, then a grip at the top left of each later piece, and with Manual heights one at the
        /// middle of that piece's bottom: three pieces of five columns have eleven, or thirteen.
        /// </summary>
        private static void TableGrips(DxfTable table, Action<CadGripKind, GeoPoint2, GeoVector2> add)
        {
            if (table.NumRows < 1 || table.NumColumns < 1)
            {
                return;
            }

            var broken = table.GetBreakPieces();
            GeoPoint2[] corners = CadTableEditor.Corners(
                table,
                new DxfCellRange(0, 0, broken[0].LastRow, table.NumColumns - 1)
            );
            GeoVector2 across = Unit(corners[1] - corners[0], new GeoVector2(1.0, 0.0));
            GeoVector2 down = Unit(corners[3] - corners[0], new GeoVector2(0.0, -1.0));
            add(CadGripKind.Insertion, corners[0], default);
            double x = 0.0;

            for (int c = 0; c < table.NumColumns - 1; c++)
            {
                x += table.ColumnWidth(c);
                add(CadGripKind.TableColumn, corners[0] + across * x, default);
            }

            add(CadGripKind.TableWidth, corners[1], across);
            add(CadGripKind.TableHeight, corners[3], down);
            add(CadGripKind.TableSize, corners[2], across + down);
            add(
                CadGripKind.TableBreak,
                new GeoPoint2((corners[2].X + corners[3].X) / 2.0, (corners[2].Y + corners[3].Y) / 2.0),
                down
            );

            if (broken.Count == 1)
            {
                return;
            }

            List<CadTableEditor.TablePiece> pieces = CadTableEditor.Pieces(table, broken);

            for (int k = 1; k < pieces.Count; k++)
            {
                add(CadGripKind.TablePiece, pieces[k].TopLeft, default);

                if (table.AllowManualHeights)
                {
                    GeoVector2 way = across * (table.Width / 2.0) + down * pieces[k].Height;
                    add(CadGripKind.TablePieceHeight, pieces[k].TopLeft + way, down);
                }
            }
        }

        /// <summary>A vector of length one along a way, or the normalized fallback where the way has none.</summary>
        internal static GeoVector2 Unit(GeoVector2 way, GeoVector2 fallback)
        {
            double length = way.Length;

            if (length > 1E-12)
            {
                return way / length;
            }

            double other = fallback.Length;
            return other > 1E-12 ? fallback / other : new GeoVector2(1.0, 0.0);
        }
    }
}
