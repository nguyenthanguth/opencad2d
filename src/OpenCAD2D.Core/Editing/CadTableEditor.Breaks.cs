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
        internal static readonly string NoBreaksBefore2007 = CadTexts.Get(
            "cmd.table-editor.a-table-of-a-drawing-before"
        );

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
                    "Table Breaks", // not translated: the name of an edit, read by programs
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

        /// <summary>
        /// One piece of a table with the lines its bands of letters and numbers are drawn along, and the part of a range of
        /// cells it holds.
        /// </summary>
        internal sealed class PieceLines
        {
            /// <summary>The corners: where the first row and column start, then about the piece.</summary>
            internal GeoPoint2[] Corners;

            /// <summary>Where the lines between columns meet the edge before the first row, the two corners first and last.</summary>
            internal GeoPoint2[] Columns;

            /// <summary>Where the lines between rows meet the edge before the first column, the two corners first and last.</summary>
            internal GeoPoint2[] Rows;

            /// <summary>The number beside each row, from 1; nought beside a label repeated above a later piece.</summary>
            internal int[] Numbers;

            /// <summary>The corners of the range's part in the piece; none where it holds none of the range.</summary>
            internal GeoPoint2[] Part;

            /// <summary>The first of its own rows.</summary>
            internal int First;

            internal int Last;
        }

        /// <summary>
        /// The lines of every piece of a table and of a range of its cells, from one layout of the table: the library lays a
        /// broken table out again for every cell it is asked of, which of 1 000 rows takes some milliseconds each. The points
        /// are those <see cref="Corners"/> gives, the range grown to its merged cells.
        /// </summary>
        internal static List<PieceLines> Lines(DxfTable table, DxfCellRange range)
        {
            List<DxfTable.BreakPiece> broken = table.BreakPieces();
            int columns = table.NumColumns,
                labels = broken[0].First;
            var wide = new double[columns + 1];

            for (int c = 0; c < columns; c++)
            {
                wide[c + 1] = wide[c] + table.ColumnWidth(c);
            }

            GeoVector3 along = table.Direction.Normalize();
            GeoVector3 down = table
                .Normal.CrossProduct(along)
                .Multiply(table.FlowDirection == DxfFlowDirection.BottomToTop ? 1.0 : -1.0);
            GeoPoint3 position = table.Position;
            var lines = new List<PieceLines>(broken.Count);

            for (int k = 0; k < broken.Count; k++)
            {
                DxfTable.BreakPiece piece = broken[k];
                GeoPoint3 start = k == 0 ? position : position.Add(piece.Offset);

                GeoPoint2 At(int column, double depth)
                {
                    GeoPoint3 at = start.Add(along.Multiply(wide[column])).Add(down.Multiply(depth));
                    return new GeoPoint2(at.X, at.Y);
                }

                // The labels repeated above a later piece's own rows, then those rows; the first piece's rows hold them.
                int own = k == 0 ? 0 : piece.First,
                    over = k == 0 ? 0 : labels;
                var depths = new List<double> { 0.0 };
                var numbers = new List<int>();

                for (int r = 0; r < over; r++)
                {
                    depths.Add(depths[depths.Count - 1] + table.RowHeight(r));
                    numbers.Add(0);
                }

                for (int r = own; r <= piece.Last; r++)
                {
                    depths.Add(depths[depths.Count - 1] + table.RowHeight(r));
                    numbers.Add(r + 1);
                }

                double end = depths[depths.Count - 1];
                var across = new GeoPoint2[columns + 1];

                for (int c = 0; c <= columns; c++)
                {
                    across[c] = At(c, 0.0);
                }

                int top = Math.Max(range.TopRow, own),
                    bottom = Math.Min(range.BottomRow, piece.Last);
                double from = top <= bottom ? depths[top - own + over] : 0.0,
                    to = top <= bottom ? depths[bottom - own + over + 1] : 0.0;
                lines.Add(
                    new PieceLines
                    {
                        Corners = new[] { At(0, 0.0), At(columns, 0.0), At(columns, end), At(0, end) },
                        Columns = across,
                        Rows = depths.Select(d => At(0, d)).ToArray(),
                        Numbers = numbers.ToArray(),
                        Part =
                            top <= bottom
                                ? new[]
                                {
                                    At(range.LeftColumn, from),
                                    At(range.RightColumn + 1, from),
                                    At(range.RightColumn + 1, to),
                                    At(range.LeftColumn, to),
                                }
                                : new GeoPoint2[0],
                        First = own,
                        Last = piece.Last,
                    }
                );
            }

            return lines;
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
                return Edit(document, handle, "Table Piece", "Position", Point(pieces[piece].TopLeft), Point(to), t => // not translated: the name of an edit, read by programs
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
                return CadEditResult.Refuse(CadTexts.Get("cmd.common.value-positive-nonzero"));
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
                "Table Break Height", // not translated: the name of an edit, read by programs
                "Table break height", // not translated: the name of an edit, read by programs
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
