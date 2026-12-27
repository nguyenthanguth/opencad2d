using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    public static partial class CadTableEditor
    {
        /// <summary>Said where the breaks of a table are asked of a drawing that cannot hold them.</summary>
        internal const string NoBreaksBefore2007 = "A table of a drawing before R2007 cannot be broken.";

        /// <summary>AutoCAD's number of a direction of breaks: 1 right, 2 down, 4 left.</summary>
        internal static int FlowNumber(DxfTableBreakFlowDirection way) =>
            way == DxfTableBreakFlowDirection.Right ? 1
            : way == DxfTableBreakFlowDirection.Down ? 2
            : 4;

        /// <summary>The direction of AutoCAD's number; null for another number.</summary>
        internal static DxfTableBreakFlowDirection? FlowOf(int number) =>
            number == 1 ? DxfTableBreakFlowDirection.Right
            : number == 2 ? DxfTableBreakFlowDirection.Down
            : number == 4 ? DxfTableBreakFlowDirection.Left
            : (DxfTableBreakFlowDirection?)null;

        /// <summary>One change of a table's breaks, an undo step; refused in a drawing before R2007.</summary>
        internal static CadEditResult SetBreaks(
            CadDocument document,
            string handle,
            string property,
            object value,
            Action<DxfTable> change
        )
        {
            if (Find(document, handle, out CadEditResult refused) == null)
            {
                return refused;
            }

            return document.Database.File.Supports(1021)
                ? Edit(
                    document,
                    handle,
                    "Table Breaks",
                    property,
                    null,
                    Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture),
                    change
                )
                : CadEditResult.Refuse(NoBreaksBefore2007);
        }

        /// <summary>One piece of a table as it stands in plan: its top left corner, its height and its rows.</summary>
        internal readonly struct TablePiece
        {
            internal TablePiece(GeoPoint2 topLeft, double height, int first, int last)
            {
                TopLeft = topLeft;
                Height = height;
                First = first;
                Last = last;
            }

            internal GeoPoint2 TopLeft { get; }

            /// <summary>The height, the labels repeated above the rows counted.</summary>
            internal double Height { get; }

            /// <summary>The first of its own rows: a later piece's repeated labels are not among them.</summary>
            internal int First { get; }

            internal int Last { get; }
        }

        /// <summary>The pieces of a table, one of every row where it is not broken.</summary>
        internal static List<TablePiece> Pieces(DxfTable table) => Pieces(table, table.GetBreakPieces());

        // As the other, of pieces the library has laid out already.
        internal static List<TablePiece> Pieces(DxfTable table, IReadOnlyList<DxfTableBreakPiece> broken)
        {
            GeoPoint2 origin = Corners(table, new DxfCellRange(0, 0, 0, 0))[0];
            double labelled = Height(table, 0, broken[0].FirstRow);
            return broken
                .Select(p => new TablePiece(
                    origin + new GeoVector2(p.Offset.X, p.Offset.Y),
                    labelled + Height(table, p.FirstRow, p.LastRow + 1),
                    p.FirstRow,
                    p.LastRow
                ))
                .ToList();
        }

        /// <summary>A range of cells as it stands in plan: the corners of its part in each piece that holds some of its rows.</summary>
        internal static List<GeoPoint2[]> Parts(DxfTable table, DxfCellRange range)
        {
            var broken = table.GetBreakPieces();
            var parts = new List<GeoPoint2[]>(1);

            for (int k = 0; k < broken.Count && broken.Count > 1; k++)
            {
                // The first piece holds the labels too; those a later piece repeats are the first's.
                int top = Math.Max(range.TopRow, k == 0 ? 0 : broken[k].FirstRow);
                int bottom = Math.Min(range.BottomRow, broken[k].LastRow);

                if (top <= bottom)
                {
                    parts.Add(Corners(table, new DxfCellRange(top, range.LeftColumn, bottom, range.RightColumn)));
                }
            }

            if (parts.Count == 0)
            {
                parts.Add(Corners(table, range));
            }

            return parts;
        }

        // The rows from one up to, not with, another.
        private static double Height(DxfTable table, int from, int to)
        {
            double sum = 0.0;

            for (int r = from; r < to; r++)
            {
                sum += table.RowHeight(r);
            }

            return sum;
        }

        /// <summary>
        /// A drag of one of the grips a broken table has beside those of any table, as AutoCAD 2021 drags them. The break
        /// grip sets the break height, at most the table's own, and enables breaking where it was not; dragged to the table's
        /// top or above it, it leaves the height as it was. The grip at the bottom of a later piece sets that piece's height;
        /// the grip of a later piece moves the whole table, or with Manual positions that piece: those after it stay where
        /// they stand, those before it go on following the break height.
        /// </summary>
        internal static CadEditResult DragBreak(
            CadDocument document,
            string handle,
            CadGripKind kind,
            int piece,
            GeoPoint2 to
        )
        {
            DxfTable table = Find(document, handle, out CadEditResult refused);

            if (table == null)
            {
                return refused;
            }

            List<TablePiece> pieces = Pieces(table);

            if (kind == CadGripKind.TablePiece)
            {
                GeoVector2 moved = to - pieces[piece].TopLeft;

                if (!(moved.Length > 0.0))
                {
                    return CadEditResult.Done(Array.Empty<CadEditRecord>());
                }

                var by = new GeoVector3(moved.X, moved.Y, 0.0);
                bool alone = table.AllowManualPositions;
                List<GeoVector3> offsets = alone
                    ? Enumerable.Range(0, pieces.Count).Select(table.GetBreakOffset).ToList()
                    : null;
                return Edit(document, handle, "Table Piece", "Position", Point(pieces[piece].TopLeft), Point(to), t =>
                {
                    if (!alone)
                    {
                        t.TransformBy(GeoTransform3.Translation(by));
                        return;
                    }

                    // AutoCAD 2021 pins the pieces after the one moved, not those before it.
                    for (int i = piece; i < offsets.Count; i++)
                    {
                        t.SetBreakOffset(i, i == piece ? offsets[i].Add(by) : offsets[i]);
                    }
                });
            }

            if (!document.Database.File.Supports(1021))
            {
                return CadEditResult.Refuse(NoBreaksBefore2007);
            }

            GeoPoint2[] first = Corners(table, new DxfCellRange(0, 0, 0, 0));
            GeoVector2 down = CadGrips.Unit(first[3] - first[0], new GeoVector2(0.0, -1.0));
            double height = (to - pieces[piece].TopLeft).DotProduct(down);

            // AutoCAD 2021 on a table 72 high: dragged 13 below the bottom or sideways it holds 72; dragged above the top it keeps
            // the height it had, 72 on a table never broken.
            bool above = !(height > Tolerance.Default.EqualPoint);

            if (above && piece > 0)
            {
                return CadEditResult.Refuse("Value must be positive and nonzero.");
            }

            if (above && table.BreakEnabled)
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            // Nought: breaking is enabled and the height left as it is.
            height =
                above ? 0.0
                : piece == 0 ? Math.Min(height, table.Height)
                : height;

            return Edit(
                document,
                handle,
                "Table Break Height",
                "Table break height",
                Number(table.GetBreakHeight(piece)),
                Number(above ? table.GetBreakHeight(piece) : height),
                t =>
                {
                    t.BreakEnabled = true;

                    if (height > 0.0)
                    {
                        t.SetBreakHeight(piece, height);
                    }
                }
            );

            string Point(GeoPoint2 p) => Number(p.X) + "," + Number(p.Y);
            string Number(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
