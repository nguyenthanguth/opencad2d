using System;
using System.Collections;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Colors;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>The row and column of a cell of a table, as AutoCAD's <c>CellReference</c>.</summary>
    public struct CellReference
    {
        /// <summary>Gets or sets the row, from 0.</summary>
        public int Row { get; set; }

        /// <summary>Gets or sets the column, from 0.</summary>
        public int Column { get; set; }
    }

    /// <summary>The cell a point is seen on, as AutoCAD's <c>TableHitTestInfo</c>.</summary>
    public struct TableHitTestInfo
    {
        internal TableHitTestInfo(TableHitTestType type, int row, int column)
        {
            Type = type;
            Row = row;
            Column = column;
        }

        /// <summary>Gets what was hit.</summary>
        public TableHitTestType Type { get; }

        /// <summary>Gets the row.</summary>
        public int Row { get; }

        /// <summary>Gets the column.</summary>
        public int Column { get; }

        /// <summary>Gives the kind, the row and the column.</summary>
        /// <returns>The words.</returns>
        public override string ToString() => ToString(null);

        /// <summary>Gives the kind, the row and the column.</summary>
        /// <param name="provider">How the numbers are written.</param>
        /// <returns>The words.</returns>
        public string ToString(IFormatProvider provider) => string.Format(provider, "({0},{1},{2})", Type, Row, Column);
    }

    /// <summary>A type of data and its unit, as AutoCAD's <c>DataTypeParameter</c>.</summary>
    public struct DataTypeParameter
    {
        /// <summary>Makes the pair.</summary>
        /// <param name="dataType">The type of data.</param>
        /// <param name="unitType">The unit.</param>
        public DataTypeParameter(DataType dataType, UnitType unitType)
        {
            DataType = dataType;
            UnitType = unitType;
        }

        /// <summary>Gets or sets the type of data.</summary>
        public DataType DataType { get; set; }

        /// <summary>Gets or sets the unit.</summary>
        public UnitType UnitType { get; set; }

        /// <summary>Gets whether another is the same pair.</summary>
        /// <param name="other">The other.</param>
        /// <returns>True where it is.</returns>
        public override bool Equals(object other) =>
            other is DataTypeParameter pair && pair.DataType == DataType && pair.UnitType == UnitType;

        /// <inheritdoc/>
        public override int GetHashCode() => ((int)DataType * 397) ^ (int)UnitType;

        /// <summary>Gets whether two pairs are the same.</summary>
        /// <param name="t1">One.</param>
        /// <param name="t2">The other.</param>
        /// <returns>True where they are.</returns>
        public static bool operator ==(DataTypeParameter t1, DataTypeParameter t2) => t1.Equals(t2);

        /// <summary>Gets whether two pairs differ.</summary>
        /// <param name="t1">One.</param>
        /// <param name="t2">The other.</param>
        /// <returns>True where they do.</returns>
        public static bool operator !=(DataTypeParameter t1, DataTypeParameter t2) => !t1.Equals(t2);
    }

    /// <summary>
    /// A block of cells of a <see cref="Table"/>, as AutoCAD's <c>CellRange</c>. What is set is set on every cell of it;
    /// what is read is null where the cells differ: the text height of a range with cells 0.18 and 0.9 high is null.
    /// </summary>
    public class CellRange : IEnumerable<CellReference>
    {
        /// <summary>Makes a range of a table's cells.</summary>
        /// <param name="table">The table.</param>
        /// <param name="topRow">The first row.</param>
        /// <param name="leftColumn">The first column.</param>
        /// <param name="bottomRow">The last row.</param>
        /// <param name="rightColumn">The last column.</param>
        protected CellRange(Table table, int topRow, int leftColumn, int bottomRow, int rightColumn)
        {
            ParentTable = table;
            TopRow = topRow;
            LeftColumn = leftColumn;
            _bottomRow = bottomRow;
            _rightColumn = rightColumn;
        }

        /// <summary>Makes a range of a table's cells.</summary>
        /// <param name="table">The table.</param>
        /// <param name="topRow">The first row.</param>
        /// <param name="leftColumn">The first column.</param>
        /// <param name="bottomRow">The last row.</param>
        /// <param name="rightColumn">The last column.</param>
        /// <returns>The range.</returns>
        public static CellRange Create(Table table, int topRow, int leftColumn, int bottomRow, int rightColumn) =>
            new CellRange(table, topRow, leftColumn, bottomRow, rightColumn);

        /// <summary>Gets the table.</summary>
        public Table ParentTable { get; }

        /// <summary>Gets the first row.</summary>
        public int TopRow { get; }

        /// <summary>Gets the first column.</summary>
        public int LeftColumn { get; }

        private readonly int _bottomRow;
        private readonly int _rightColumn;

        // All the cells of a table: its last row and column are asked when they are read, since asking a table its size
        // after a write reads the whole of it anew.
        internal CellRange(Table table)
            : this(table, 0, 0, Last, Last) { }

        // Stands for the table's last row or column.
        private protected const int Last = int.MinValue;

        /// <summary>Gets the last row.</summary>
        public int BottomRow => _bottomRow == Last ? ParentTable.Data.NumRows - 1 : _bottomRow;

        /// <summary>Gets the last column.</summary>
        public int RightColumn => _rightColumn == Last ? ParentTable.Data.NumColumns - 1 : _rightColumn;

        /// <summary>Gets whether there is no table or no cell.</summary>
        public bool IsNull => ParentTable == null || TopRow < 0 || LeftColumn < 0;

        /// <summary>Gets whether the range is one cell.</summary>
        public bool IsSingleCell => TopRow == BottomRow && LeftColumn == RightColumn;

        /// <summary>Gets a cell of the table.</summary>
        /// <param name="row">The row of the table.</param>
        /// <param name="column">The column of the table.</param>
        /// <returns>The cell.</returns>
        public Cell this[int row, int column] => new Cell(ParentTable, row, column);

        /// <summary>Gets the first cell.</summary>
        public Cell TopLeft => this[TopRow, LeftColumn];

        /// <summary>Gets the last cell.</summary>
        public Cell BottomRight => this[BottomRow, RightColumn];

        /// <summary>Gets the cell a row and a column past the last.</summary>
        public Cell BottomRightPlusOne => this[BottomRow + 1, RightColumn + 1];

        internal DxfCellRange ToDxf() =>
            IsNull || BottomRow < TopRow || RightColumn < LeftColumn
                ? throw new Exception(ErrorStatus.InvalidInput)
                : new DxfCellRange(TopRow, LeftColumn, BottomRow, RightColumn);

        // ---- Reading and writing every cell ----

        // What every cell of the range answers; the default where one differs, or a cell is not there.
        private protected TValue Same<TValue>(Func<DxfTable, int, int, TValue> read)
        {
            DxfTable table = ParentTable.Data;

            if (IsNull || BottomRow >= table.NumRows || RightColumn >= table.NumColumns)
            {
                return default;
            }

            TValue first = default;
            bool any = false;

            // A cell a merged block hides says nothing, as AutoCAD 2021.
            foreach ((int r, int c) in Shown())
            {
                TValue value = read(table, r, c);

                if (any && !Equals(first, value))
                {
                    return default;
                }

                first = value;
                any = true;
            }

            return first;
        }

        private bool IsHidden =>
            IsSingleCell
            && ParentTable.In(TopRow, LeftColumn)
            && !ParentTable.Shows(ParentTable.Data, TopRow, LeftColumn, out _);

        private protected void Write(Action<DxfTable, int, int> write) =>
            ParentTable.EditCells(TopRow, LeftColumn, BottomRow, RightColumn, write);

        // ---- What the cells look like ----

        /// <summary>Gets or sets where the content stands in its cell; the table style's where the cell has none of its own.</summary>
        public CellAlignment? Alignment
        {
            get => Same<CellAlignment?>((t, r, c) => ParentTable.AlignmentOf(t, r, c));
            set
            {
                var wanted = (DxfCellAlignment)Required(value);
                Write((t, r, c) => t.SetAlignment(r, c, wanted));
            }
        }

        /// <summary>Gets or sets the height of the words.</summary>
        public double? TextHeight
        {
            get => IsHidden ? -1.0 : Same<double?>((t, r, c) => ParentTable.HeightOf(t, r, c));
            set
            {
                double wanted = Required(value);
                Write((t, r, c) => t.SetTextHeight(r, c, wanted));
            }
        }

        /// <summary>Gets or sets the text style of the words.</summary>
        public ObjectId? TextStyleId
        {
            get => Same<ObjectId?>((t, r, c) => ParentTable.TextStyleOf(t, r, c));
            set
            {
                DxfTextStyleTableRecord style = ParentTable.TextStyleRecord(Required(value));
                Write((t, r, c) => t.SetTextStyle(r, c, style));
            }
        }

        /// <summary>Gets or sets the colour of the content.</summary>
        public Color ContentColor
        {
            get => Same((t, r, c) => ParentTable.ContentColorOf(t, r, c));
            set
            {
                ArgumentNullException.ThrowIfNull(value);
                DxfColor colour = value.ToDxf();
                Write((t, r, c) => t.SetContentColor(r, c, colour));
            }
        }

        /// <summary>Gets or sets the colour behind the content; of the method None where there is none.</summary>
        public Color BackgroundColor
        {
            get => Same((t, r, c) => ParentTable.BackgroundOf(t, r, c));
            set
            {
                ArgumentNullException.ThrowIfNull(value);

                if (value.ColorMethod == ColorMethod.None)
                {
                    Write((t, r, c) => t.SetBackgroundColorNone(r, c, true));
                    return;
                }

                DxfColor colour = value.ToDxf();
                Write(
                    (t, r, c) =>
                    {
                        t.SetBackgroundColor(r, c, colour);
                        t.SetBackgroundColorNone(r, c, false);
                    }
                );
            }
        }

        /// <summary>Gets or sets whether there is no colour behind the content.</summary>
        public bool? IsBackgroundColorNone
        {
            get => IsHidden ? false : Same<bool?>((t, r, c) => ParentTable.NoBackground(t, r, c));
            set
            {
                bool wanted = Required(value);
                Write((t, r, c) => t.SetBackgroundColorNone(r, c, wanted));
            }
        }

        /// <summary>Gets or sets the format a value is written with, <c>%lu2%pr3</c> say; empty where there is none.</summary>
        public string DataFormat
        {
            get => IsHidden ? null : Same((t, r, c) => t.Format(r, c) ?? string.Empty) ?? string.Empty;
            set => Write((t, r, c) => t.SetFormat(r, c, value ?? string.Empty));
        }

        /// <summary>Gets or sets the type of the data and its unit.</summary>
        public DataTypeParameter? DataType
        {
            get =>
                Same<DataTypeParameter?>(
                    (t, r, c) =>
                        new DataTypeParameter(
                            t.IsEmpty(r, c) && t.DataType(r, c) == DxfDataType.Unknown
                                ? DatabaseServices.DataType.General
                                : (DataType)(int)t.DataType(r, c),
                            (UnitType)(int)t.UnitType(r, c)
                        )
                );
            set
            {
                DataTypeParameter wanted = Required(value);
                Write(
                    (t, r, c) =>
                        t.SetDataType(r, c, (DxfDataType)(int)wanted.DataType, (DxfUnitType)(int)wanted.UnitType)
                );
            }
        }

        /// <summary>Gets or sets what is locked or read only.</summary>
        public CellStates? State
        {
            get => Same<CellStates?>((t, r, c) => (CellStates)(int)t.GetCellState(r, c));
            set
            {
                var wanted = (DxfCellState)(int)Required(value);
                ParentTable.StatesWritten();
                Write((t, r, c) => t.SetCellState(r, c, wanted));
            }
        }

        /// <summary>
        /// Gets or sets the name of the cell style: <c>_TITLE</c>, <c>_HEADER</c>, <c>_DATA</c> or a style of the table style's
        /// own. A cell given none reads empty and takes its row's look; a row with no cell given one reads the style of its
        /// kind; null where the cells differ. Empty takes the style away.
        /// </summary>
        /// <exception cref="Runtime.Exception">
        /// eKeyNotFound for a name the table style has not, eIsWriteProtected writing a cell that is not there.
        /// </exception>
        public string Style
        {
            get => ParentTable.CellStyleNameOf(this);
            set => ParentTable.PutCellStyle(this, value);
        }

        /// <summary>Gets what the first cell of the range sets of its own over the table style.</summary>
        /// <returns>The overrides; null where there is none.</returns>
        public TableStyleOverride[] GetStyleOverrides() => ParentTable.OverridesOf(TopRow, LeftColumn);

        /// <summary>Gets an item of the custom data of a cell; null for a range of several, as AutoCAD 2021.</summary>
        /// <param name="key">The key, told by its case.</param>
        /// <returns>An int, a double or a string.</returns>
        /// <exception cref="Runtime.Exception">
        /// eKeyNotFound where there is none, eNotImplementedYet for a row or a column, whose own data is not kept.
        /// </exception>
        public object GetCustomData(string key)
        {
            NoLineData();
            return TopRow == BottomRow && LeftColumn == RightColumn
                ? ParentTable.CustomDataOf(TopRow, LeftColumn, key)
                : null;
        }

        /// <summary>Sets an item of the custom data of every cell of the range.</summary>
        /// <param name="key">The key.</param>
        /// <param name="value">An int, a double or a string of one line.</param>
        /// <exception cref="Runtime.Exception">
        /// eInvalidInput for another value or an empty key, eNotImplementedYet for a row or a column.
        /// </exception>
        public void SetCustomData(string key, object value)
        {
            NoLineData();

            for (int r = TopRow; r <= BottomRow; r++)
            {
                for (int c = LeftColumn; c <= RightColumn; c++)
                {
                    ParentTable.PutCustomData(r, c, key, value);
                }
            }
        }

        // AutoCAD keeps data on a row and a column of their own, which the library has no member for.
        private void NoLineData()
        {
            if (this is Row || this is Column)
            {
                throw new Exception(
                    ErrorStatus.NotImplementedYet,
                    "The custom data of a row or a column is not kept: give it to its cells."
                );
            }
        }

        /// <summary>Takes away what the cells set of their own over the table style.</summary>
        public void ClearStyleOverrides() => Write((t, r, c) => t.RemoveAllOverrides(r, c));

        // ---- What the cells hold ----

        /// <summary>Gets whether the cells hold nothing; null where some do and some do not.</summary>
        public bool? IsEmpty => IsHidden ? false : Same<bool?>((t, r, c) => t.IsEmpty(r, c));

        /// <summary>Gets whether the cell shows a merged block; false for a cell a block hides, as AutoCAD 2021.</summary>
        public bool? IsMerged =>
            IsHidden ? false : Same<bool?>((t, r, c) => ParentTable.Shows(t, r, c, out bool merged) && merged);

        /// <summary>Gets whether the content may be written.</summary>
        public bool? IsContentEditable => Free(DxfCellState.ContentLocked | DxfCellState.ContentReadOnly);

        /// <summary>Gets whether the format may be written.</summary>
        public bool? IsFormatEditable => Free(DxfCellState.FormatLocked | DxfCellState.FormatReadOnly);

        private bool? Free(DxfCellState locks) => Same<bool?>((t, r, c) => (t.GetCellState(r, c) & locks) == 0);

        /// <summary>Gets whether the cells are of a data link.</summary>
        public bool? IsLinked => Same<bool?>((t, r, c) => t.IsLinked(r, c));

        /// <summary>Gets whether rows may be put in before the range.</summary>
        public bool CanInsertRow => ParentTable.Data.CanInsertRow(TopRow);

        /// <summary>Gets whether columns may be put in before the range.</summary>
        public bool CanInsertColumn => ParentTable.Data.CanInsertColumn(LeftColumn);

        /// <summary>Gets whether the rows of the range may be taken out.</summary>
        public bool CanDeleteRows => ParentTable.Data.CanDeleteRows(TopRow, BottomRow - TopRow + 1);

        /// <summary>Gets whether the columns of the range may be taken out.</summary>
        public bool CanDeleteColumns => ParentTable.Data.CanDeleteColumns(LeftColumn, RightColumn - LeftColumn + 1);

        /// <summary>Gets the data links of the cells.</summary>
        /// <returns>The links.</returns>
        public ObjectIdCollection GetDataLink() => ParentTable.LinksOf(this);

        /// <summary>Puts a data link on the cells.</summary>
        /// <param name="dataLinkId">The link.</param>
        /// <param name="bUpdate">True to fill the cells from the source.</param>
        public void SetDataLink(ObjectId dataLinkId, bool bUpdate) =>
            ParentTable.PutLink(TopRow, LeftColumn, BottomRow, RightColumn, dataLinkId, bUpdate);

        /// <summary>Gets the lines about the cells.</summary>
        public CellBorders Borders => new CellBorders(this);

        // ---- One range and another ----

        /// <summary>Gets whether another range is of the same cells of the same table.</summary>
        /// <param name="pRange">The other.</param>
        /// <returns>True where it is.</returns>
        public override bool Equals(object pRange) =>
            pRange is CellRange other
            && ReferenceEquals(ParentTable, other.ParentTable)
            && TopRow == other.TopRow
            && LeftColumn == other.LeftColumn
            && BottomRow == other.BottomRow
            && RightColumn == other.RightColumn;

        /// <inheritdoc/>
        public override int GetHashCode() => (TopRow, LeftColumn, BottomRow, RightColumn).GetHashCode();

        /// <summary>Gets whether two ranges are of the same cells.</summary>
        /// <param name="t1">One.</param>
        /// <param name="t2">The other.</param>
        /// <returns>True where they are.</returns>
        public static bool operator ==(CellRange t1, CellRange t2) => t1 is null ? t2 is null : t1.Equals(t2);

        /// <summary>Gets whether two ranges are not of the same cells.</summary>
        /// <param name="t1">One.</param>
        /// <param name="t2">The other.</param>
        /// <returns>True where they are not.</returns>
        public static bool operator !=(CellRange t1, CellRange t2) => !(t1 == t2);

        // The cells shown, row by row: a merged block once, at its first cell.
        internal IEnumerable<(int Row, int Column)> Shown()
        {
            for (int r = TopRow; r <= BottomRow; r++)
            {
                for (int c = LeftColumn; c <= RightColumn; c++)
                {
                    if (ParentTable.Shows(ParentTable.Data, r, c, out _))
                    {
                        yield return (r, c);
                    }
                }
            }
        }

        /// <summary>Walks the cells shown, row by row; a merged block is one.</summary>
        /// <returns>The walker.</returns>
        public virtual IEnumerator<CellReference> GetEnumerator()
        {
            foreach ((int row, int column) in Shown())
            {
                yield return new CellReference { Row = row, Column = column };
            }
        }

        /// <summary>Walks the cells shown.</summary>
        /// <returns>The walker.</returns>
        public IEnumerator IEnumerableGetEnumerator() => GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        private protected static TValue Required<TValue>(TValue? value)
            where TValue : struct => value ?? throw new Exception(ErrorStatus.InvalidInput);
    }

    /// <summary>One cell of a table, as AutoCAD's <c>Cell</c>: <c>table.Cells[1, 0].TextString = "Ten"</c>.</summary>
    public sealed class Cell : CellRange
    {
        /// <summary>Makes the cell of a row and a column.</summary>
        /// <param name="table">The table.</param>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        public Cell(Table table, int row, int column)
            : base(table, row, column, row, column) { }

        /// <summary>Gets the row.</summary>
        public int Row => TopRow;

        /// <summary>Gets the column.</summary>
        public int Column => LeftColumn;

        /// <summary>Gets or sets the words of the cell; empty for a cell that is not there.</summary>
        /// <exception cref="Runtime.Exception">eInvalidInput writing a cell not there, eIsWriteProtected a locked one.</exception>
        public string TextString
        {
            get => ParentTable.WordsOf(Row, Column);
            set => ParentTable.PutWords(Row, Column, value);
        }

        /// <summary>Gets the words as they are asked for: shown, or as they are edited.</summary>
        /// <param name="formatOption">ForEditing for the words as edited; FormatOptionNone for those shown.</param>
        /// <returns>The words.</returns>
        public string GetTextString(FormatOption formatOption) => ParentTable.WordsOf(Row, Column, formatOption);

        /// <summary>Gets the value: a number, words, a point or a date.</summary>
        /// <param name="formatOption">FormatOptionNone; another answers null, as AutoCAD 2021.</param>
        /// <returns>The value; null for an empty cell.</returns>
        public object GetValue(FormatOption formatOption) =>
            formatOption == FormatOption.FormatOptionNone ? Value : null;

        /// <summary>Gets or sets the words shown when the pointer rests on the cell; empty where there are none.</summary>
        /// <exception cref="Runtime.Exception">eInvalidInput writing a cell not there, or a drawing before R2007.</exception>
        public string ToolTip
        {
            get => ParentTable.ToolTipOf(Row, Column);
            set => ParentTable.PutToolTip(Row, Column, value);
        }

        /// <summary>Gets or sets the value: a number, words, a point or a date; null for an empty cell.</summary>
        public object Value
        {
            get => ParentTable.ValueOf(Row, Column);
            set => ParentTable.PutValue(Row, Column, value);
        }

        /// <summary>Sets the value without reading it as anything else: "3.25" stays words.</summary>
        /// <param name="value">The value.</param>
        /// <param name="parseOption">ParseOptionNone.</param>
        /// <exception cref="Runtime.Exception">eNotImplementedYet for another option.</exception>
        public void SetValue(object value, ParseOption parseOption)
        {
            if (parseOption != ParseOption.ParseOptionNone)
            {
                throw new Exception(ErrorStatus.NotImplementedYet, "Only ParseOptionNone is read.");
            }

            ParentTable.PutValue(Row, Column, value);
        }

        /// <summary>Gets or sets the data link of the cell; set, the cells are filled from its source.</summary>
        public ObjectId DataLink
        {
            get => ParentTable.LinkOf(Row, Column);
            set => ParentTable.PutLink(Row, Column, Row, Column, value, true);
        }

        /// <summary>Gets the cells the link of the cell fills; a range of -1 where it has none.</summary>
        /// <returns>The range.</returns>
        public CellRange GetDataLinkRange() => ParentTable.LinkRangeOf(Row, Column);

        /// <summary>Takes the data link off the cells it fills.</summary>
        /// <exception cref="Runtime.Exception">eInvalidInput where the cell has no link.</exception>
        public void RemoveDataLink() => ParentTable.DropLink(Row, Column);

        /// <summary>Reads the source of the cell's link again into its tables.</summary>
        /// <param name="dir">SourceToData.</param>
        /// <param name="option">Not read.</param>
        public void UpdateDataLink(UpdateDirection dir, UpdateOption option) => ParentTable.Download(Row, Column, dir);

        /// <summary>Takes the value out of the cell.</summary>
        public void ResetValue()
        {
            Write((t, r, c) => t.ResetValue(r, c));
            ParentTable.ForgetKept(TopRow, LeftColumn, BottomRow, RightColumn);
        }

        /// <summary>Gets what kind of cell it is.</summary>
        public TableCellType CellType => ParentTable.CellTypeOf(Row, Column);

        /// <summary>Gets what the cell holds: a block, or a value.</summary>
        public CellContentTypes ContentTypes =>
            CellType == TableCellType.BlockCell ? CellContentTypes.Block : CellContentTypes.Value;

        /// <summary>Gets or sets the block shown in the cell, sized to fit it; the null id for none.</summary>
        public ObjectId BlockTableRecordId
        {
            get => ParentTable.BlockOf(Row, Column);
            set => ParentTable.PutBlock(Row, Column, value, true);
        }

        /// <summary>Gets the words a block cell gives an attribute.</summary>
        /// <param name="attDefId">The attribute definition of the block.</param>
        /// <returns>The words.</returns>
        public string GetBlockAttributeValue(ObjectId attDefId) => ParentTable.AttributeOf(Row, Column, attDefId);

        /// <summary>Gives an attribute of a block cell its words.</summary>
        /// <param name="attDefId">The attribute definition of the block.</param>
        /// <param name="value">The words.</param>
        public void SetBlockAttributeValue(ObjectId attDefId, string value) =>
            ParentTable.PutAttribute(Row, Column, attDefId, value);

        /// <summary>Gets the block of merged cells the cell is of, or the cell alone.</summary>
        /// <returns>The range.</returns>
        public CellRange GetMergeRange() =>
            ParentTable.MergeRange(Row, Column) is { IsSingleCell: false } range ? range : null;

        /// <summary>
        /// Gets where the content stands, in world coordinates: the place inside the margins its alignment says; the table's
        /// position for an empty cell or a hidden one, as AutoCAD 2021.
        /// </summary>
        public Point3d AttachmentPoint => ParentTable.ContentPoint(Row, Column);

        /// <summary>Gets the corners of what is inside the margins: top left, top right, bottom left, bottom right.</summary>
        /// <returns>The corners, in world coordinates.</returns>
        public Point3dCollection GetExtents()
        {
            var points = new Point3dCollection();

            foreach (GeoPoint3 corner in ParentTable.CornersOf(Row, Column, false))
            {
                points.Add(Wrapping.From(corner));
            }

            return points;
        }
    }

    /// <summary>A row of a table, as AutoCAD's <c>Row</c>: the range of its cells, and its height.</summary>
    public sealed class Row : CellRange
    {
        internal Row(Table table, int row)
            : base(table, row, 0, row, Last) { }

        /// <summary>Gets or sets the height.</summary>
        /// <exception cref="Runtime.Exception">eInvalidInput for 0 or below.</exception>
        public double Height
        {
            get => ParentTable.RowHeightOf(TopRow);
            set => ParentTable.PutRowHeight(TopRow, value);
        }

        /// <summary>Gets the least height for what the row holds.</summary>
        public double MinimumHeight => ParentTable.LeastRow(TopRow);
    }

    /// <summary>A column of a table, as AutoCAD's <c>Column</c>: the range of its cells, and its width.</summary>
    public sealed class Column : CellRange
    {
        internal Column(Table table, int column)
            : base(table, 0, column, Last, column) { }

        /// <summary>Gets or sets the width.</summary>
        /// <exception cref="Runtime.Exception">eInvalidInput for 0 or below.</exception>
        public double Width
        {
            get => Wrapping.Made(() => ParentTable.Data.ColumnWidth(LeftColumn));
            set => ParentTable.PutColumnWidth(LeftColumn, value);
        }

        /// <summary>Gets the least width for what the column holds.</summary>
        public double MinimumWidth => ParentTable.LeastColumn(LeftColumn);
    }

    /// <summary>The rows of a table.</summary>
    public sealed class RowsCollection : IEnumerable<Row>
    {
        private readonly Table _table;

        internal RowsCollection(Table table) => _table = table;

        /// <summary>Gets how many rows there are.</summary>
        public int Count => _table.Data.NumRows;

        /// <summary>Gets a row.</summary>
        /// <param name="i">The row, from 0.</param>
        /// <returns>The row.</returns>
        public Row this[int i] =>
            i < 0 || i >= Count ? throw new ArgumentOutOfRangeException(nameof(i)) : new Row(_table, i);

        /// <summary>Walks the rows.</summary>
        /// <returns>The walker.</returns>
        public IEnumerator<Row> GetEnumerator()
        {
            for (int i = 0; i < Count; i++)
            {
                yield return this[i];
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>The columns of a table.</summary>
    public sealed class ColumnsCollection : IEnumerable<Column>
    {
        private readonly Table _table;

        internal ColumnsCollection(Table table) => _table = table;

        /// <summary>Gets how many columns there are.</summary>
        public int Count => _table.Data.NumColumns;

        /// <summary>Gets a column.</summary>
        /// <param name="i">The column, from 0.</param>
        /// <returns>The column.</returns>
        public Column this[int i] =>
            i < 0 || i >= Count ? throw new ArgumentOutOfRangeException(nameof(i)) : new Column(_table, i);

        /// <summary>Walks the columns.</summary>
        /// <returns>The walker.</returns>
        public IEnumerator<Column> GetEnumerator()
        {
            for (int i = 0; i < Count; i++)
            {
                yield return this[i];
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>A walker of the cells of a range, a merged block once, as AutoCAD's <c>TableEnumerator</c>.</summary>
    public sealed class TableEnumerator : DisposableWrapper, IEnumerator
    {
        private readonly CellRange _range;
        private IEnumerator<(int Row, int Column)> _walk;
        private Cell _current;

        internal TableEnumerator(CellRange range)
        {
            _range = range;
            _walk = range.Shown().GetEnumerator();
        }

        /// <summary>Gets the cell the walker is on.</summary>
        public Cell Current => _current ?? throw new InvalidOperationException("The walker is on no cell.");

        object IEnumerator.Current => Current;

        /// <summary>Goes to the next cell.</summary>
        /// <returns>False past the last.</returns>
        public bool MoveNext()
        {
            bool more = _walk.MoveNext();
            _current = more ? new Cell(_range.ParentTable, _walk.Current.Row, _walk.Current.Column) : null;
            return more;
        }

        /// <summary>Goes back before the first cell.</summary>
        public void Reset()
        {
            _walk = _range.Shown().GetEnumerator();
            _current = null;
        }
    }

    /// <summary>The lines about the cells of a range, as AutoCAD's <c>CellBorders</c>.</summary>
    public sealed class CellBorders
    {
        private readonly CellRange _range;

        internal CellBorders(CellRange range) => _range = range;

        /// <summary>Gets the line above the range.</summary>
        public CellBorder Top => new CellBorder(_range, GridLineType.HorizontalTop, false);

        /// <summary>Gets the line below the range.</summary>
        public CellBorder Bottom => new CellBorder(_range, GridLineType.HorizontalBottom, false);

        /// <summary>Gets the line left of the range.</summary>
        public CellBorder Left => new CellBorder(_range, GridLineType.VerticalLeft, false);

        /// <summary>Gets the line right of the range.</summary>
        public CellBorder Right => new CellBorder(_range, GridLineType.VerticalRight, false);

        /// <summary>Gets the lines between the rows of the range.</summary>
        public CellBorder Horizontal => new CellBorder(_range, GridLineType.HorizontalTop, true);

        /// <summary>Gets the lines between the columns of the range.</summary>
        public CellBorder Vertical => new CellBorder(_range, GridLineType.VerticalLeft, true);
    }

    /// <summary>A line of the cells of a range, as AutoCAD's <c>CellBorder</c>: its colour, weight and whether it shows.</summary>
    public sealed class CellBorder
    {
        private readonly CellRange _range;
        private readonly GridLineType _line;
        private readonly bool _between;

        internal CellBorder(CellRange range, GridLineType line, bool between)
        {
            _range = range;
            _line = line;
            _between = between;
        }

        /// <summary>Gets or sets the colour; null where the cells differ.</summary>
        public Color Color
        {
            get =>
                Read(
                    (t, r, c) => _range.ParentTable.GridColorOf(t, r, c, _line),
                    Colors.Color.FromColorIndex(ColorMethod.ByBlock, 0)
                );
            set
            {
                ArgumentNullException.ThrowIfNull(value);
                DxfColor colour = value.ToDxf();
                Put((t, r, c) => t.SetGridColor(r, c, (DxfGridLineType)(int)_line, colour));
            }
        }

        /// <summary>Gets or sets the weight.</summary>
        public LineWeight? LineWeight
        {
            get =>
                Read<LineWeight?>(
                    (t, r, c) => _range.ParentTable.GridWeightOf(t, r, c, _line),
                    DatabaseServices.LineWeight.ByBlock
                );
            set
            {
                var weight = (DxfLineWeight)(int)(value ?? throw new Exception(ErrorStatus.InvalidInput));
                Put((t, r, c) => t.SetGridLineWeight(r, c, (DxfGridLineType)(int)_line, weight));
            }
        }

        /// <summary>Gets or sets whether the line shows.</summary>
        public bool? IsVisible
        {
            get => Read<bool?>((t, r, c) => _range.ParentTable.GridShows(t, r, c, _line), true);
            set
            {
                bool shows = value ?? throw new Exception(ErrorStatus.InvalidInput);
                Put((t, r, c) => t.SetGridVisibility(r, c, (DxfGridLineType)(int)_line, shows));
            }
        }

        // The lines between are never written, so they answer what a line with nothing of its own does.
        private TValue Read<TValue>(Func<DxfTable, int, int, TValue> read, TValue between)
        {
            if (_between)
            {
                return between;
            }

            DxfTable table = _range.ParentTable.Data;
            (int top, int left, int bottom, int right) = (
                _range.TopRow,
                _range.LeftColumn,
                _range.BottomRow,
                _range.RightColumn
            );
            TValue first = read(table, top, left);

            for (int r = top; r <= bottom; r++)
            {
                for (int c = left; c <= right; c++)
                {
                    if (!Equals(first, read(table, r, c)))
                    {
                        return default;
                    }
                }
            }

            return first;
        }

        // A side is written on that side of every cell of the range. A write of the lines between changes nothing, as
        // AutoCAD 2021.
        private void Put(Action<DxfTable, int, int> write)
        {
            if (_between)
            {
                _range.ParentTable.Writes();
                return;
            }

            _range.ParentTable.EditCells(_range.TopRow, _range.LeftColumn, _range.BottomRow, _range.RightColumn, write);
        }
    }
}
