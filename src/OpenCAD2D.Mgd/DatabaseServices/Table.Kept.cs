using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    // The margins and what is left of a table of its own, and what a table in no drawing keeps until it is appended: the
    // blocks and the margins of its cells, which the library writes only into a table of a drawing.
    public partial class Table
    {
        private sealed class KeptBlock
        {
            public ObjectId Block;
            public bool AutoFit;
            public readonly List<(ObjectId Definition, string Value)> Attributes = new List<(ObjectId, string)>();
        }

        private readonly Dictionary<(int Row, int Column), KeptBlock> _blocks =
            new Dictionary<(int Row, int Column), KeptBlock>();

        // In the order they were set: a later one of a side speaks over an earlier one.
        private readonly List<(int Row, int Column, CellMargins Sides, double Value)> _margins =
            new List<(int, int, CellMargins, double)>();

        // The margins of the table's own as they were set: until then a table in no drawing reads its style's.
        private double? _ownHorizontal;
        private double? _ownVertical;

        /// <summary>Gets or sets whether the table has no title row.</summary>
        [Obsolete("Use Rows[row].Style.")]
        public virtual bool IsTitleSuppressed
        {
            get => Data.IsTitleSuppressed;
            set => Edit(t => t.IsTitleSuppressed = value);
        }

        /// <summary>Gets or sets whether the table has no header row.</summary>
        [Obsolete("Use Rows[row].Style.")]
        public virtual bool IsHeaderSuppressed
        {
            get => Data.IsHeaderSuppressed;
            set => Edit(t => t.IsHeaderSuppressed = value);
        }

        /// <summary>Gets or sets the space between a cell's left and right lines and its content, in the whole table.</summary>
        /// <exception cref="Runtime.Exception">eInvalidInput for a margin below 0.</exception>
        [Obsolete("Use Cells.Borders.")]
        public virtual double HorizontalCellMargin
        {
            get =>
                Home == null && _ownHorizontal == null && Style is { } style
                    ? style.HorizontalCellMargin
                    : Data.HorizontalCellMargin;
            set
            {
                Edit(t => t.HorizontalCellMargin = value);
                _ownHorizontal = value;
            }
        }

        /// <summary>Gets or sets the space between a cell's top and bottom lines and its content, in the whole table.</summary>
        /// <exception cref="Runtime.Exception">eInvalidInput for a margin below 0.</exception>
        [Obsolete("Use Cells.Borders.")]
        public virtual double VerticalCellMargin
        {
            get =>
                Home == null && _ownVertical == null && Style is { } style
                    ? style.VerticalCellMargin
                    : Data.VerticalCellMargin;
            set
            {
                Edit(t => t.VerticalCellMargin = value);
                _ownVertical = value;
            }
        }

        /// <summary>
        /// Gets a margin of a cell: its own, else the table's, else its style's. Of several sides asked together one is
        /// read; a cell that is not there answers the table's, as AutoCAD 2021.
        /// </summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="margin">The side.</param>
        /// <returns>The margin.</returns>
        [Obsolete("Use Cells[row, column].Borders.")]
        public virtual double GetMargin(int row, int column, CellMargins margin)
        {
            var side = (CellMargins)((int)margin & -(int)margin);

            if (side != 0 && In(row, column))
            {
                if (Home != null)
                {
                    return Wrapping.Made(() => Data.GetMargin(row, column, (DxfCellMargins)(int)side));
                }

                for (int i = _margins.Count - 1; i >= 0; i--)
                {
                    if (_margins[i].Row == row && _margins[i].Column == column && (_margins[i].Sides & side) != 0)
                    {
                        return _margins[i].Value;
                    }
                }
            }

#pragma warning disable CS0618 // The table's own margins, as AutoCAD reads them here.
            return side is CellMargins.Left or CellMargins.Right ? HorizontalCellMargin : VerticalCellMargin;
#pragma warning restore CS0618
        }

        /// <summary>Gives sides of a cell a margin of their own.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="margin">The sides.</param>
        /// <param name="value">The margin, 0 or more.</param>
        /// <exception cref="Runtime.Exception">
        /// eIsWriteProtected for no such cell, eInvalidInput for a margin below 0.
        /// </exception>
        [Obsolete("Use Cells[row, column].Borders.")]
        public virtual void SetMargin(int row, int column, CellMargins margin, double value)
        {
            RequireWrite();

            if (!In(row, column))
            {
                throw new Exception(ErrorStatus.IsWriteProtected);
            }

            if (!(value >= 0.0) || double.IsInfinity(value))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            if (margin == 0)
            {
                return;
            }

            if (Home == null)
            {
                _margins.Add((row, column, margin, value));
                return;
            }

            Edit(t => t.SetMargin(row, column, (DxfCellMargins)(int)margin, value));
        }

        private KeptBlock Kept(int row, int column) =>
            Home == null && _blocks.TryGetValue((row, column), out KeptBlock kept) ? kept : null;

        // Words, a value or a reset over a block that was kept take the block with them.
        internal void ForgetKept(int top, int left, int bottom, int right)
        {
            foreach (
                (int Row, int Column) cell in _blocks
                    .Keys.Where(c => c.Row >= top && c.Row <= bottom && c.Column >= left && c.Column <= right)
                    .ToList()
            )
            {
                _blocks.Remove(cell);
            }
        }

        private static string DefaultOf(DxfAttributeDefinition definition) => definition.TextString ?? string.Empty;

        // Rows or columns put in or taken out of a table in no drawing: what its cells keep goes with them.
        private void MoveKeptCells(bool rows, int at, int count)
        {
            // The place of a row or column afterwards; below nought for one taken out.
            int Moved(int place) =>
                place < at ? place
                : count < 0 && place < at - count ? -1
                : place + count;

            var blocks = _blocks.OrderBy(b => b.Key.Row).ThenBy(b => b.Key.Column).ToList();
            _blocks.Clear();

            foreach (var (cell, kept) in blocks)
            {
                int place = Moved(rows ? cell.Row : cell.Column);

                if (place >= 0)
                {
                    _blocks[rows ? (place, cell.Column) : (cell.Row, place)] = kept;
                }
            }

            var margins = _margins.ToList();
            _margins.Clear();

            foreach ((int row, int column, CellMargins sides, double value) in margins)
            {
                int place = Moved(rows ? row : column);

                if (place >= 0)
                {
                    _margins.Add(rows ? (place, column, sides, value) : (row, place, sides, value));
                }
            }
        }

        // Appended: the blocks and margins the cells were given while the table was in no drawing.
        private void PutKeptCells()
        {
            if (_blocks.Count == 0 && _margins.Count == 0)
            {
                return;
            }

            DxfTable table = Data;
            var blocks = _blocks.OrderBy(b => b.Key.Row).ThenBy(b => b.Key.Column).ToList();
            var margins = _margins.ToList();
            _blocks.Clear();
            _margins.Clear();
            Home.OnOwner(() =>
            {
                Home.Changing(table);
                Refusals.Run(() =>
                {
                    foreach (var (cell, kept) in blocks)
                    {
                        // A block of another drawing is not this table's to show.
                        if (
                            !ReferenceEquals(kept.Block.Database, Home)
                            || Home.Find(kept.Block.Number) is not DxfBlockTableRecord record
                        )
                        {
                            continue;
                        }

                        table.SetBlockTableRecord(cell.Row, cell.Column, record, kept.AutoFit);

                        foreach ((ObjectId id, string value) in kept.Attributes)
                        {
                            if (Home.Find(id.Number) is DxfAttributeDefinition definition)
                            {
                                table.SetBlockAttributeValue(cell.Row, cell.Column, definition, value);
                            }
                        }
                    }

                    foreach ((int row, int column, CellMargins sides, double value) in margins)
                    {
                        table.SetMargin(row, column, (DxfCellMargins)(int)sides, value);
                    }
                });
            });
        }
    }
}
