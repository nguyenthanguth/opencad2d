using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Colors;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    // The cells: what each looks like where it says nothing of its own, what it holds, and AutoCAD's older methods by row
    // and column, which say what the Cell of the same row and column says.
    public partial class Table
    {
        // ---- What a cell looks like: its own, else its table style's for the kind of its row ----

        internal CellAlignment AlignmentOf(DxfTable t, int row, int column) =>
            (CellAlignment)
                (int)(t.Alignment(row, column) ?? Style?.Alignment(t.RowType(row)) ?? DxfCellAlignment.TopCenter);

        internal double HeightOf(DxfTable t, int row, int column) =>
            t.TextHeight(row, column) ?? Style?.TextHeight(t.RowType(row)) ?? 0.18;

        internal ObjectId TextStyleOf(DxfTable t, int row, int column)
        {
            if (Home == null)
            {
                return ObjectId.Null;
            }

            DxfTextStyleTableRecord record = t.TextStyle(row, column);

            if (record == null && Style?.TextStyleName(t.RowType(row)) is { Length: > 0 } name)
            {
                record = Home.Drawing.TextStyleTable.Has(name) ? Home.Drawing.TextStyleTable[name] : null;
            }

            return record == null ? ObjectId.Null : Home.IdOf(record);
        }

        internal DxfTextStyleTableRecord TextStyleRecord(ObjectId id) =>
            Wrapping.Record<DxfTextStyleTableRecord>(id, Home) ?? throw new Exception(ErrorStatus.NullObjectId);

        internal Color ContentColorOf(DxfTable t, int row, int column) =>
            (t.ContentColor(row, column) ?? Style?.Color(t.RowType(row))) is DxfColor colour
                ? Color.Of(colour)
                : Color.FromColorIndex(ColorMethod.ByBlock, 0);

        internal bool NoBackground(DxfTable t, int row, int column) =>
            t.IsBackgroundColorNone(row, column) ?? Style?.IsBackgroundColorNone(t.RowType(row)) ?? true;

        internal Color BackgroundOf(DxfTable t, int row, int column) =>
            !NoBackground(t, row, column)
            && (t.BackgroundColor(row, column) ?? Style?.BackgroundColor(t.RowType(row))) is DxfColor colour
                ? Color.Of(colour)
                : Color.FromEntityColor(new EntityColor(ColorMethod.None));

        // The line of the table style an edge of a cell is: the rows of a kind are one block, and an edge between two of its
        // cells is a line inside it.
        private static DxfGridLineType StyleLine(DxfTable t, int row, int column, DxfGridLineType line)
        {
            bool Same(int other) => other >= 0 && other < t.NumRows && t.RowType(other) == t.RowType(row);
            return line switch
            {
                DxfGridLineType.HorizontalTop when Same(row - 1) => DxfGridLineType.HorizontalInside,
                DxfGridLineType.HorizontalBottom when Same(row + 1) => DxfGridLineType.HorizontalInside,
                DxfGridLineType.VerticalLeft when column > 0 => DxfGridLineType.VerticalInside,
                DxfGridLineType.VerticalRight when column < t.NumColumns - 1 => DxfGridLineType.VerticalInside,
                _ => line,
            };
        }

        internal Color GridColorOf(DxfTable t, int row, int column, GridLineType line)
        {
            var type = (DxfGridLineType)(int)line;
            return
                (t.GetGridColor(row, column, type) ?? Style?.GridColor(StyleLine(t, row, column, type), t.RowType(row)))
                    is DxfColor colour
                ? Color.Of(colour)
                : Color.FromColorIndex(ColorMethod.ByBlock, 0);
        }

        internal LineWeight GridWeightOf(DxfTable t, int row, int column, GridLineType line)
        {
            var type = (DxfGridLineType)(int)line;
            return
                (
                    t.GetGridLineWeight(row, column, type)
                    ?? Style?.GridLineWeight(StyleLine(t, row, column, type), t.RowType(row))
                )
                    is DxfLineWeight weight
                ? (LineWeight)(int)weight
                : OpenCAD2D.DatabaseServices.LineWeight.ByBlock;
        }

        internal bool GridShows(DxfTable t, int row, int column, GridLineType line)
        {
            var type = (DxfGridLineType)(int)line;
            return t.GetGridVisibility(row, column, type)
                ?? Style?.GridVisibility(StyleLine(t, row, column, type), t.RowType(row))
                ?? true;
        }

        // Whether a cell is one that shows: not hidden under a merged block, and whether it heads one.
        internal bool Shows(DxfTable t, int row, int column, out bool merged)
        {
            DxfCellRange block = t.GetMergeRange(row, column);
            bool heads = block.TopRow == row && block.LeftColumn == column;
            merged = heads && (block.BottomRow > row || block.RightColumn > column);
            return heads;
        }

        // ---- What a cell holds ----

        internal string WordsOf(int row, int column) =>
            In(row, column) && Kept(row, column) == null ? Data.TextString(row, column) ?? string.Empty : string.Empty;

        internal string WordsOf(int row, int column, FormatOption option)
        {
            if (option != FormatOption.FormatOptionNone && option != FormatOption.ForEditing)
            {
                throw new Exception(ErrorStatus.NotImplementedYet, "The words are read as shown or as edited.");
            }

            if (option == FormatOption.FormatOptionNone || !In(row, column))
            {
                return WordsOf(row, column);
            }

            return Data.TextStringForEditing(row, column) ?? string.Empty;
        }

        // Whether a cell of the table may be locked; null until a write asks.
        private bool? _locks;

        internal void StatesWritten() => _locks = true;

        // A write of a cell's content: the cell is not locked. A cell that is not there the library refuses; asking for the
        // table's size here would read the whole table anew after every write.
        private void PutContent(int row, int column, Action<DxfTable> write)
        {
            RequireWrite();

            // The library reads the whole of a table's states for one cell's, so a cell is asked only where some may be
            // locked: once a wrapper has written a state, always.
            DxfTable table = Data;
            _locks ??= table.TryFindCellState(
                new DxfCellRange(0, 0, table.NumRows - 1, table.NumColumns - 1),
                DxfCellState.ContentLocked,
                out _,
                out _
            );

            if (_locks.Value && In(row, column) && (table.GetCellState(row, column) & DxfCellState.ContentLocked) != 0)
            {
                throw new Exception(ErrorStatus.IsWriteProtected);
            }

            Edit(write);
        }

        // Words and values put over a block make the cell a text cell, as AutoCAD 2021; the library refuses them there. The
        // write is tried first: asking what the cell is after a write would read the whole table anew for every cell.
        private static void OverBlock(DxfTable t, int row, int column, Action write)
        {
            try
            {
                write();
            }
            catch (InvalidOperationException) when (t.CellType(row, column) == DxfTableCellType.BlockCell)
            {
                t.ResetValue(row, column);
                write();
            }
        }

        internal void PutWords(int row, int column, string words)
        {
            if (IsFormula(words))
            {
                PutFormula(row, column, words);
                return;
            }

            PutContent(row, column, t =>
                OverBlock(t, row, column, () => t.SetTextString(row, column, words ?? string.Empty))
            );
            ForgetKept(row, column, row, column);
        }

        internal object ValueOf(int row, int column)
        {
            object value =
                In(row, column)
                && !Data.IsEmpty(row, column)
                && Data.CellType(row, column) != DxfTableCellType.BlockCell
                    ? Data.Value(row, column)
                    : null;
            return value switch
            {
                GeoPoint3 point => Wrapping.From(point),
                GeoPoint2 point => Wrapping.From(point),
                _ => value,
            };
        }

        internal void PutValue(int row, int column, object value)
        {
            ArgumentNullException.ThrowIfNull(value);
            object kept = value switch
            {
                Point3d point => Wrapping.To(point),
                Point2d point => Wrapping.To(point),
                _ => value,
            };
            PutContent(row, column, t => OverBlock(t, row, column, () => t.SetValue(row, column, kept)));
            ForgetKept(row, column, row, column);
        }

        internal ObjectId BlockOf(int row, int column)
        {
            if (Kept(row, column) is { } waiting)
            {
                return waiting.Block;
            }

            DxfBlockTableRecord block = In(row, column) ? Data.GetBlockTableRecord(row, column) : null;
            return block == null || Home == null ? ObjectId.Null : Home.IdOf(block);
        }

        internal TableCellType CellTypeOf(int row, int column) =>
            Kept(row, column) != null ? TableCellType.BlockCell : (TableCellType)(int)Data.CellType(row, column);

        internal void PutBlock(int row, int column, ObjectId blockId, bool autoFit)
        {
            if (Home == null)
            {
                RequireWrite();

                if (
                    !In(row, column)
                    || blockId.IsNull
                    || blockId.Database.Find(blockId.Number) is not DxfBlockTableRecord
                )
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                PutContent(row, column, t => t.ResetValue(row, column));
                _blocks[(row, column)] = new KeptBlock { Block = blockId, AutoFit = autoFit };
                return;
            }

            // No id takes no block away: AutoCAD 2021 refuses it.
            DxfBlockTableRecord block = Wrapping.Record<DxfBlockTableRecord>(blockId, Home)
                ?? throw new Exception(ErrorStatus.InvalidInput);
            PutContent(row, column, t => t.SetBlockTableRecord(row, column, block, autoFit));
        }

        private DxfAttributeDefinition Definition(ObjectId id) =>
            Wrapping.Record<DxfAttributeDefinition>(id, Home) ?? throw new Exception(ErrorStatus.NullObjectId);

        // The block kept for a cell and a definition of it; refused where the block has no such definition.
        private DxfAttributeDefinition KeptDefinition(KeptBlock kept, ObjectId id) =>
            !id.IsNull
            && kept.Block.Database.Find(kept.Block.Number) is DxfBlockTableRecord block
            && id.Database.Find(id.Number) is DxfAttributeDefinition definition
            && block.Any(e => ReferenceEquals(e, definition))
                ? definition
                : throw new Exception(ErrorStatus.InvalidInput);

        internal string AttributeOf(int row, int column, ObjectId definitionId)
        {
            if (Kept(row, column) is { } kept)
            {
                DxfAttributeDefinition of = KeptDefinition(kept, definitionId);
                int at = kept.Attributes.FindLastIndex(a => a.Definition == definitionId);
                return at < 0 ? DefaultOf(of) : kept.Attributes[at].Value;
            }

            DxfAttributeDefinition definition = Definition(definitionId);
            return Wrapping.Made(() => Data.GetBlockAttributeValue(row, column, definition)) ?? string.Empty;
        }

        internal void PutAttribute(int row, int column, ObjectId definitionId, string value)
        {
            if (Kept(row, column) is { } kept)
            {
                RequireWrite();
                KeptDefinition(kept, definitionId);
                kept.Attributes.Add((definitionId, value ?? string.Empty));
                return;
            }

            DxfAttributeDefinition definition = Definition(definitionId);
            PutContent(row, column, t => t.SetBlockAttributeValue(row, column, definition, value ?? string.Empty));
        }

        internal void PutRowHeight(int row, double height) => Edit(t => t.SetRowHeight(row, height));

        internal void PutColumnWidth(int column, double width) => Edit(t => t.SetColumnWidth(column, width));

        private Cell At(int row, int column) => new Cell(this, row, column);

        // What the rows of a kind answer: the value most of their cells have, the first of them in a tie, so that one cell
        // set otherwise does not speak for its kind.
        private TValue OfKind<TValue>(RowType type, Func<Cell, TValue> read)
        {
            DxfTable t = Data;
            var found = new List<(TValue Value, int Count)>();

            for (int r = 0, rows = t.NumRows; r < rows; r++)
            {
                if ((int)t.RowType(r) != (int)type)
                {
                    continue;
                }

                for (int c = 0, columns = t.NumColumns; c < columns; c++)
                {
                    if (!Shows(t, r, c, out _))
                    {
                        continue;
                    }

                    TValue value = read(At(r, c));
                    int at = found.FindIndex(f => Equals(f.Value, value));

                    if (at < 0)
                    {
                        found.Add((value, 1));
                    }
                    else
                    {
                        found[at] = (value, found[at].Count + 1);
                    }
                }
            }

            if (found.Count == 0)
            {
                throw new Exception(ErrorStatus.InvalidInput, "The table has no row of the kind.");
            }

            (TValue Value, int Count) most = found[0];

            foreach ((TValue Value, int Count) other in found)
            {
                most = other.Count > most.Count ? other : most;
            }

            return most.Value;
        }

        // A cell of the library holds one content.
        private static void First(int contentIndex)
        {
            if (contentIndex != 0)
            {
                throw new Exception(ErrorStatus.InvalidInput, "A cell of OpenCAD2D holds one content.");
            }
        }

        // ---- Kinds of rows and cells ----

        /// <summary>Gets what kind a row is: title, header or data.</summary>
        /// <param name="row">The row.</param>
        /// <returns>The kind.</returns>
        [Obsolete("Use Rows[row].")]
        public virtual RowType RowType(int row) => Wrapping.Made(() => (RowType)(int)Data.RowType(row));

        /// <summary>Gets what kind a cell is.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <returns>The kind.</returns>
        public virtual TableCellType CellType(int row, int col) => Wrapping.Made(() => At(row, col).CellType);

        /// <summary>Whether a cell holds nothing.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <returns>True where it holds nothing.</returns>
        [Obsolete("Use Cells[row, column].IsEmpty.")]
        public virtual bool IsEmpty(int row, int column) => Wrapping.Made(() => Data.IsEmpty(row, column));

        /// <summary>Whether the content of a cell may be written.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <returns>True where it may.</returns>
        [Obsolete("Use Cells[row, column].IsContentEditable.")]
        public virtual bool IsContentEditable(int row, int column) => At(row, column).IsContentEditable ?? false;

        /// <summary>Whether the format of a cell may be written.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <returns>True where it may.</returns>
        [Obsolete("Use Cells[row, column].IsFormatEditable.")]
        public virtual bool IsFormatEditable(int row, int column) => At(row, column).IsFormatEditable ?? false;

        /// <summary>Whether a cell is of a data link.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <returns>True where it is.</returns>
        [Obsolete("Use Cells[row, column].IsLinked.")]
        public virtual bool IsLinked(int row, int column) => At(row, column).IsLinked ?? false;

        /// <summary>Gets the block of merged cells a cell is of, or the cell alone.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <returns>The range.</returns>
        [Obsolete("Use Cells[row, column].GetMergeRange.")]
        public virtual CellRange GetMergeRange(int row, int column) =>
            In(row, column) ? At(row, column).GetMergeRange() : null;

        // ---- Words and values ----

        /// <summary>Gets the words of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <returns>The words.</returns>
        [Obsolete("Use Cells[row, col].TextString.")]
        public virtual string TextString(int row, int col) => WordsOf(row, col);

        /// <summary>Gets the words of a cell as they are asked for.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <param name="nOption">ForEditing or FormatOptionNone.</param>
        /// <returns>The words.</returns>
        [Obsolete("Use Cells[row, col].GetTextString.")]
        public virtual string TextString(int row, int col, FormatOption nOption) => WordsOf(row, col, nOption);

        /// <summary>Gets the words of a cell; a cell holds one content here, number 0.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <returns>The words.</returns>
        [Obsolete("Use Cells[row, column].TextString.")]
        public virtual string GetTextString(int row, int column, int contentIndex)
        {
            First(contentIndex);
            return WordsOf(row, column);
        }

        /// <summary>Gets the words of a cell as they are asked for.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <param name="formatOption">ForEditing or FormatOptionNone.</param>
        /// <returns>The words.</returns>
        [Obsolete("Use Cells[row, column].GetTextString.")]
        public virtual string GetTextString(int row, int column, int contentIndex, FormatOption formatOption)
        {
            First(contentIndex);
            return WordsOf(row, column, formatOption);
        }

        /// <summary>Sets the words of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <param name="value">The words.</param>
        [Obsolete("Use Cells[row, col].TextString.")]
        public virtual void SetTextString(int row, int col, string value) => PutWords(row, col, value);

        /// <summary>Sets the words of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <param name="text">The words.</param>
        [Obsolete("Use Cells[row, column].TextString.")]
        public virtual void SetTextString(int row, int column, int contentIndex, string text)
        {
            First(contentIndex);
            PutWords(row, column, text);
        }

        /// <summary>Gets the value of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <returns>The value, or null.</returns>
        [Obsolete("Use Cells[row, col].Value.")]
        public virtual object Value(int row, int col) => ValueOf(row, col);

        /// <summary>Sets the value of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <param name="pValue">The value.</param>
        [Obsolete("Use Cells[row, col].Value.")]
        public virtual void SetValue(int row, int col, object pValue) => PutValue(row, col, pValue);

        /// <summary>Takes the value out of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        [Obsolete("Use Cells[row, col].ResetValue.")]
        public virtual void ResetValue(int row, int col) => At(row, col).ResetValue();

        // ---- Alignment ----

        /// <summary>Gets where the content of a cell stands in it.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <returns>The place.</returns>
        [Obsolete("Use Cells[row, col].Alignment.")]
        public virtual CellAlignment Alignment(int row, int col) => Wrapping.Made(() => AlignmentOf(Data, row, col));

        /// <summary>Gets the alignment of the rows of a kind.</summary>
        /// <param name="type">The kind.</param>
        /// <returns>The place.</returns>
        [Obsolete("Use Cells[row, col].Alignment.")]
        public virtual CellAlignment Alignment(RowType type) => OfKind(type, c => c.Alignment).GetValueOrDefault();

        /// <summary>Sets where the content of a cell stands in it.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <param name="align">The place.</param>
        [Obsolete("Use Cells[row, col].Alignment.")]
        public virtual void SetAlignment(int row, int col, CellAlignment align) => At(row, col).Alignment = align;

        /// <summary>Sets the alignment of the cells of rows of the kinds given.</summary>
        /// <param name="align">The place.</param>
        /// <param name="rowTypes">The kinds, as <see cref="DatabaseServices.RowType"/> taken together.</param>
        [Obsolete("Use CellRange.Alignment.")]
        public virtual void SetAlignment(CellAlignment align, int rowTypes)
        {
            // One kind at a time: AutoCAD 2021 refuses kinds taken together here, and takes them for the text height.
            if (rowTypes is not (1 or 2 or 4))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            EditKinds(rowTypes, (t, r, c) => t.SetAlignment(r, c, (DxfCellAlignment)align));
        }

        // ---- Text height and style ----

        /// <summary>Gets the height of the words of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <returns>The height.</returns>
        [Obsolete("Use Cells[row, col].TextHeight.")]
        public virtual double TextHeight(int row, int col) => Wrapping.Made(() => HeightOf(Data, row, col));

        /// <summary>Gets the text height of the rows of a kind.</summary>
        /// <param name="type">The kind.</param>
        /// <returns>The height.</returns>
        [Obsolete("Use Cells[row, col].TextHeight.")]
        public virtual double TextHeight(RowType type) => OfKind(type, c => c.TextHeight).GetValueOrDefault();

        /// <summary>Sets the height of the words of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <param name="height">The height, above 0.</param>
        [Obsolete("Use Cells[row, col].TextHeight.")]
        public virtual void SetTextHeight(int row, int col, double height) => At(row, col).TextHeight = height;

        /// <summary>Sets the height of the words of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <param name="height">The height, above 0.</param>
        [Obsolete("Use Cells[row, column].TextHeight.")]
        public virtual void SetTextHeight(int row, int column, int contentIndex, double height)
        {
            First(contentIndex);
            At(row, column).TextHeight = height;
        }

        /// <summary>Sets the text height of the cells of rows of the kinds given.</summary>
        /// <param name="height">The height, above 0.</param>
        /// <param name="rowTypes">The kinds.</param>
        [Obsolete("Use CellRange.TextHeight.")]
        public virtual void SetTextHeight(double height, int rowTypes) =>
            EditKinds(rowTypes, (t, r, c) => t.SetTextHeight(r, c, height));

        /// <summary>Gets the text style of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <returns>The style.</returns>
        [Obsolete("Use Cells[row, col].TextStyleId.")]
        public virtual ObjectId TextStyle(int row, int col) => Wrapping.Made(() => TextStyleOf(Data, row, col));

        /// <summary>Gets the text style of the rows of a kind.</summary>
        /// <param name="type">The kind.</param>
        /// <returns>The style.</returns>
        [Obsolete("Use Cells[row, col].TextStyleId.")]
        public virtual ObjectId TextStyle(RowType type) => OfKind(type, c => c.TextStyleId).GetValueOrDefault();

        /// <summary>Sets the text style of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <param name="id">The style.</param>
        [Obsolete("Use Cells[row, col].TextStyleId.")]
        public virtual void SetTextStyle(int row, int col, ObjectId id) => At(row, col).TextStyleId = id;

        /// <summary>Sets the text style of the cells of rows of the kinds given.</summary>
        /// <param name="id">The style.</param>
        /// <param name="rowTypes">The kinds.</param>
        [Obsolete("Use CellRange.TextStyleId.")]
        public virtual void SetTextStyle(ObjectId id, int rowTypes)
        {
            DxfTextStyleTableRecord style = TextStyleRecord(id);
            EditKinds(rowTypes, (t, r, c) => t.SetTextStyle(r, c, style));
        }

        // ---- Colours ----

        /// <summary>Gets the colour of the content of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <returns>The colour.</returns>
        [Obsolete("Use Cells[row, col].ContentColor.")]
        public virtual Color ContentColor(int row, int col) => Wrapping.Made(() => ContentColorOf(Data, row, col));

        /// <summary>Gets the content colour of the rows of a kind.</summary>
        /// <param name="type">The kind.</param>
        /// <returns>The colour.</returns>
        [Obsolete("Use Cells[row, col].ContentColor.")]
        public virtual Color ContentColor(RowType type) => OfKind(type, c => c.ContentColor);

        /// <summary>Sets the colour of the content of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <param name="color">The colour.</param>
        [Obsolete("Use Cells[row, col].ContentColor.")]
        public virtual void SetContentColor(int row, int col, Color color) => At(row, col).ContentColor = color;

        /// <summary>Sets the content colour of the cells of rows of the kinds given.</summary>
        /// <param name="color">The colour.</param>
        /// <param name="rowType">The kinds.</param>
        [Obsolete("Use CellRange.ContentColor.")]
        public virtual void SetContentColor(Color color, int rowType)
        {
            ArgumentNullException.ThrowIfNull(color);
            DxfColor colour = color.ToDxf();
            EditKinds(rowType, (t, r, c) => t.SetContentColor(r, c, colour));
        }

        /// <summary>Gets the colour behind a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <returns>The colour.</returns>
        [Obsolete("Use Cells[row, col].BackgroundColor.")]
        public virtual Color BackgroundColor(int row, int col) => Wrapping.Made(() => BackgroundOf(Data, row, col));

        /// <summary>Gets the background colour of the rows of a kind.</summary>
        /// <param name="type">The kind.</param>
        /// <returns>The colour.</returns>
        [Obsolete("Use Cells[row, col].BackgroundColor.")]
        public virtual Color BackgroundColor(RowType type) => OfKind(type, c => c.BackgroundColor);

        /// <summary>Sets the colour behind a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <param name="color">The colour.</param>
        [Obsolete("Use Cells[row, col].BackgroundColor.")]
        public virtual void SetBackgroundColor(int row, int col, Color color) => At(row, col).BackgroundColor = color;

        /// <summary>Sets the background colour of the cells of rows of the kinds given.</summary>
        /// <param name="color">The colour.</param>
        /// <param name="rowTypes">The kinds.</param>
        [Obsolete("Use CellRange.BackgroundColor.")]
        public virtual void SetBackgroundColor(Color color, int rowTypes)
        {
            ArgumentNullException.ThrowIfNull(color);
            DxfColor colour = color.ToDxf();
            EditKinds(rowTypes, (t, r, c) =>
            {
                t.SetBackgroundColor(r, c, colour);
                t.SetBackgroundColorNone(r, c, false);
            });
        }

        /// <summary>Whether a cell has no colour behind it.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <returns>True where it has none.</returns>
        [Obsolete("Use Cells[row, col].IsBackgroundColorNone.")]
        public virtual bool IsBackgroundColorNone(int row, int col) =>
            Wrapping.Made(() => NoBackground(Data, row, col));

        /// <summary>Whether the rows of a kind have no background colour.</summary>
        /// <param name="type">The kind.</param>
        /// <returns>True where they have none.</returns>
        [Obsolete("Use Cells[row, col].IsBackgroundColorNone.")]
        public virtual bool IsBackgroundColorNone(RowType type) =>
            OfKind(type, c => c.IsBackgroundColorNone).GetValueOrDefault();

        /// <summary>Takes the colour behind a cell away, or gives it back.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <param name="value">True for none.</param>
        [Obsolete("Use Cells[row, col].IsBackgroundColorNone.")]
        public virtual void SetBackgroundColorNone(int row, int col, bool value) =>
            At(row, col).IsBackgroundColorNone = value;

        /// <summary>Takes the background colour of the cells of rows of the kinds given away, or gives it back.</summary>
        /// <param name="value">True for none.</param>
        /// <param name="rowTypes">The kinds.</param>
        [Obsolete("Use CellRange.IsBackgroundColorNone.")]
        public virtual void SetBackgroundColorNone(bool value, int rowTypes) =>
            EditKinds(rowTypes, (t, r, c) => t.SetBackgroundColorNone(r, c, value));

        // ---- Formats and data types ----

        /// <summary>Gets the format of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <returns>The format.</returns>
        [Obsolete("Use Cells[row, column].DataFormat.")]
        public virtual string GetDataFormat(int row, int column) => At(row, column).DataFormat;

        /// <summary>Sets the format of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="format">The format.</param>
        [Obsolete("Use Cells[row, column].DataFormat.")]
        public virtual void SetDataFormat(int row, int column, string format) => At(row, column).DataFormat = format;

        /// <summary>Gets the format of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <returns>The format.</returns>
        [Obsolete("Use Cells[row, col].DataFormat.")]
        public virtual string Format(int row, int col) => At(row, col).DataFormat;

        /// <summary>Sets the format of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <param name="pFormat">The format.</param>
        [Obsolete("Use Cells[row, col].DataFormat.")]
        public virtual void SetFormat(int row, int col, string pFormat) => At(row, col).DataFormat = pFormat;

        /// <summary>Sets the type of the data of a cell and its unit.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <param name="nDataType">The type.</param>
        /// <param name="nUnitType">The unit.</param>
        [Obsolete("Use Cells[row, col].DataType.")]
        public virtual void SetDataType(int row, int col, DataType nDataType, UnitType nUnitType) =>
            At(row, col).DataType = new DataTypeParameter(nDataType, nUnitType);

        /// <summary>Gets the type of the data of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <returns>The type.</returns>
        [Obsolete("Use Cells[row, col].DataType.")]
        public virtual DataType DataType(int row, int col) => At(row, col).DataType.GetValueOrDefault().DataType;

        /// <summary>Gets the unit of the data of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <returns>The unit.</returns>
        [Obsolete("Use Cells[row, col].DataType.")]
        public virtual UnitType UnitType(int row, int col) => At(row, col).DataType.GetValueOrDefault().UnitType;

        // ---- Blocks ----

        /// <summary>Gets the block shown in a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <returns>The block, or the null id.</returns>
        [Obsolete("Use Cells[row, col].BlockTableRecordId.")]
        public virtual ObjectId BlockTableRecordId(int row, int col) => BlockOf(row, col);

        /// <summary>Shows a block in a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <param name="blockId">The block.</param>
        /// <param name="autoFit">Whether it is sized to fit the cell.</param>
        [Obsolete("Use Cells[row, col].BlockTableRecordId.")]
        public virtual void SetBlockTableRecordId(int row, int col, ObjectId blockId, bool autoFit) =>
            PutBlock(row, col, blockId, autoFit);

        /// <summary>Gets the scale of the block of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <returns>The scale.</returns>
        [Obsolete("Use Cells[row, col].Contents[0].Scale.")]
        public virtual double BlockScale(int row, int col) => Wrapping.Made(() => Data.BlockScale(row, col));

        /// <summary>Sets the scale of the block of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <param name="scale">The scale.</param>
        [Obsolete("Use Cells[row, col].Contents[0].Scale.")]
        public virtual void SetBlockScale(int row, int col, double scale) =>
            PutContent(row, col, t => t.SetBlockScale(row, col, scale));

        /// <summary>Gets the turn of the block of a cell, in radians.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <returns>The turn.</returns>
        [Obsolete("Use Cells[row, col].Contents[0].Rotation.")]
        public virtual double BlockRotation(int row, int col) => Wrapping.Made(() => Data.BlockRotation(row, col));

        /// <summary>Turns the block of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <param name="rotationalAngle">The turn, in radians.</param>
        [Obsolete("Use Cells[row, col].Contents[0].Rotation.")]
        public virtual void SetBlockRotation(int row, int col, double rotationalAngle) =>
            PutContent(row, col, t => t.SetBlockRotation(row, col, rotationalAngle));

        /// <summary>Whether the block of a cell is sized to fit it.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <returns>True where it is.</returns>
        [Obsolete("Use Cells[row, col].Contents[0].IsAutoScale.")]
        public virtual bool IsAutoScale(int row, int col) => Wrapping.Made(() => Data.IsAutoScale(row, col));

        /// <summary>Sizes the block of a cell to fit it, or not.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <param name="autoFit">True to fit.</param>
        [Obsolete("Use Cells[row, col].Contents[0].IsAutoScale.")]
        public virtual void SetAutoScale(int row, int col, bool autoFit) =>
            PutContent(row, col, t => t.SetAutoScale(row, col, autoFit));

        /// <summary>Gets the words a block cell gives an attribute.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <param name="attributeDefinitionId">The attribute definition.</param>
        /// <returns>The words.</returns>
        [Obsolete("Use Cells[row, col].GetBlockAttributeValue.")]
        public virtual string GetBlockAttributeValue(int row, int col, ObjectId attributeDefinitionId) =>
            AttributeOf(row, col, attributeDefinitionId);

        /// <summary>Gives an attribute of a block cell its words.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <param name="attributeDefinitionId">The attribute definition.</param>
        /// <param name="value">The words.</param>
        [Obsolete("Use Cells[row, col].SetBlockAttributeValue.")]
        public virtual void SetBlockAttributeValue(int row, int col, ObjectId attributeDefinitionId, string value) =>
            PutAttribute(row, col, attributeDefinitionId, value);

        // ---- The older methods that name a content; a cell of the library holds one, number 0 ----

        private Cell Content(int row, int column, int contentIndex)
        {
            First(contentIndex);
            return At(row, column);
        }

        /// <summary>Gets how many contents a cell holds: 1, or 0 for an empty one.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <returns>The number.</returns>
        [Obsolete("Use Cells[row, column].")]
        public virtual int GetNumberOfContents(int row, int column) =>
            Wrapping.Made(() => Data.GetNumberOfContents(row, column));

        /// <summary>Gets what a cell holds.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <returns>A block or a value.</returns>
        [Obsolete("Use Cells[row, column].ContentTypes.")]
        public virtual CellContentTypes GetContentTypes(int row, int column) => At(row, column).ContentTypes;

        /// <summary>Gets what a content of a cell is.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <returns>A block or a value.</returns>
        [Obsolete("Use Cells[row, column].ContentTypes.")]
        public virtual CellContentTypes GetContentTypes(int row, int column, int contentIndex) =>
            Content(row, column, contentIndex).ContentTypes;

        /// <summary>Gets the value of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <returns>The value, or null.</returns>
        [Obsolete("Use Cells[row, column].Value.")]
        public virtual object GetValue(int row, int column, int contentIndex) =>
            Content(row, column, contentIndex).Value;

        /// <summary>Sets the value of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <param name="value">The value.</param>
        [Obsolete("Use Cells[row, column].Value.")]
        public virtual void SetValue(int row, int column, int contentIndex, object value) =>
            Content(row, column, contentIndex).Value = value;

        /// <summary>Sets the value of a cell as it is.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <param name="value">The value.</param>
        /// <param name="parseOption">ParseOptionNone.</param>
        [Obsolete("Use Cells[row, column].SetValue.")]
        public virtual void SetValue(int row, int column, int contentIndex, object value, ParseOption parseOption) =>
            Content(row, column, contentIndex).SetValue(value, parseOption);

        /// <summary>Sets the words of a cell as they are.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <param name="value">The words.</param>
        /// <param name="parseOption">ParseOptionNone.</param>
        [Obsolete("Use Cells[row, column].SetValue.")]
        public virtual void SetValue(int row, int column, int contentIndex, string value, ParseOption parseOption) =>
            Content(row, column, contentIndex).SetValue(value, parseOption);

        /// <summary>Sets the words of a cell as they are.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <param name="pText">The words.</param>
        /// <param name="nOption">ParseOptionNone.</param>
        [Obsolete("Use Cells[row, col].SetValue.")]
        public virtual void SetValue(int row, int col, string pText, ParseOption nOption) =>
            At(row, col).SetValue(pText, nOption);

        /// <summary>Gets the words of a cell without the codes of a field: those it shows.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <returns>The words.</returns>
        [Obsolete("Use Cells[row, col].TextString.")]
        public virtual string TextStringConst(int row, int col) => WordsOf(row, col);

        /// <summary>Gets the height of the words of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <returns>The height.</returns>
        [Obsolete("Use Cells[row, column].TextHeight.")]
        public virtual double GetTextHeight(int row, int column, int contentIndex)
        {
            First(contentIndex);
            return TextHeight(row, column);
        }

        /// <summary>Gets the text style of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <returns>The style.</returns>
        [Obsolete("Use Cells[row, column].TextStyleId.")]
        public virtual ObjectId GetTextStyleId(int row, int column, int contentIndex)
        {
            First(contentIndex);
            return TextStyle(row, column);
        }

        /// <summary>Sets the text style of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <param name="id">The style.</param>
        [Obsolete("Use Cells[row, column].TextStyleId.")]
        public virtual void SetTextStyleId(int row, int column, int contentIndex, ObjectId id) =>
            Content(row, column, contentIndex).TextStyleId = id;

        /// <summary>Gets the colour of the content of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <returns>The colour.</returns>
        [Obsolete("Use Cells[row, column].ContentColor.")]
        public virtual Color GetContentColor(int row, int column, int contentIndex)
        {
            First(contentIndex);
            return ContentColor(row, column);
        }

        /// <summary>Sets the colour of the content of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <param name="color">The colour.</param>
        [Obsolete("Use Cells[row, column].ContentColor.")]
        public virtual void SetContentColor(int row, int column, int contentIndex, Color color) =>
            Content(row, column, contentIndex).ContentColor = color;

        /// <summary>Gets the format of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <returns>The format.</returns>
        [Obsolete("Use Cells[row, column].DataFormat.")]
        public virtual string GetDataFormat(int row, int column, int contentIndex) =>
            Content(row, column, contentIndex).DataFormat;

        /// <summary>Sets the format of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <param name="format">The format.</param>
        [Obsolete("Use Cells[row, column].DataFormat.")]
        public virtual void SetDataFormat(int row, int column, int contentIndex, string format) =>
            Content(row, column, contentIndex).DataFormat = format;

        /// <summary>Gets the type of the data of a cell and its unit.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <returns>The type and unit.</returns>
        [Obsolete("Use Cells[row, column].DataType.")]
        public virtual DataTypeParameter GetDataType(int row, int column, int contentIndex) =>
            Content(row, column, contentIndex).DataType.GetValueOrDefault();

        /// <summary>Sets the type of the data of a cell and its unit.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <param name="dataType">The type and unit.</param>
        [Obsolete("Use Cells[row, column].DataType.")]
        public virtual void SetDataType(int row, int column, int contentIndex, DataTypeParameter dataType) =>
            Content(row, column, contentIndex).DataType = dataType;

        /// <summary>Gets the type of the data of the rows of a kind.</summary>
        /// <param name="type">The kind.</param>
        /// <returns>The type.</returns>
        [Obsolete("Use Cells[row, col].DataType.")]
        public virtual DataType DataType(RowType type) => OfKind(type, c => c.DataType).GetValueOrDefault().DataType;

        /// <summary>Gets the unit of the data of the rows of a kind.</summary>
        /// <param name="type">The kind.</param>
        /// <returns>The unit.</returns>
        [Obsolete("Use Cells[row, col].DataType.")]
        public virtual UnitType UnitType(RowType type) => OfKind(type, c => c.DataType).GetValueOrDefault().UnitType;

        /// <summary>Gets the format of the rows of a kind.</summary>
        /// <param name="type">The kind.</param>
        /// <returns>The format.</returns>
        [Obsolete("Use Cells[row, col].DataFormat.")]
        public virtual string Format(RowType type) => OfKind(type, c => c.DataFormat);

        /// <summary>Sets the type of the data of the cells of rows of the kinds given, and its unit.</summary>
        /// <param name="nDataType">The type.</param>
        /// <param name="nUnitType">The unit.</param>
        /// <param name="rowTypes">The kinds.</param>
        [Obsolete("Use CellRange.DataType.")]
        public virtual void SetDataType(DataType nDataType, UnitType nUnitType, int rowTypes) =>
            EditKinds(rowTypes, (t, r, c) =>
                t.SetDataType(r, c, (DxfDataType)(int)nDataType, (DxfUnitType)(int)nUnitType)
            );

        /// <summary>Sets the format of the cells of rows of the kinds given.</summary>
        /// <param name="pFormat">The format.</param>
        /// <param name="rowTypes">The kinds.</param>
        [Obsolete("Use CellRange.DataFormat.")]
        public virtual void SetFormat(string pFormat, int rowTypes) =>
            EditKinds(rowTypes, (t, r, c) => t.SetFormat(r, c, pFormat ?? string.Empty));

        /// <summary>Gets what is locked or read only in a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <returns>The state.</returns>
        [Obsolete("Use Cells[row, column].State.")]
        public virtual CellStates GetCellState(int row, int column) => At(row, column).State.GetValueOrDefault();

        /// <summary>Locks a cell, or frees it.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="cellState">The state.</param>
        [Obsolete("Use Cells[row, column].State.")]
        public virtual void SetCellState(int row, int column, CellStates cellState) =>
            At(row, column).State = cellState;

        /// <summary>Takes away what a cell sets of its own over the table style.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        [Obsolete("Use Cells[row, column].ClearStyleOverrides.")]
        public virtual void RemoveAllOverrides(int row, int column) => At(row, column).ClearStyleOverrides();

        // ---- Blocks, by content ----

        /// <summary>Gets the block shown in a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <returns>The block, or the null id.</returns>
        [Obsolete("Use Cells[row, column].BlockTableRecordId.")]
        public virtual ObjectId GetBlockTableRecordId(int row, int column, int contentIndex) =>
            Content(row, column, contentIndex).BlockTableRecordId;

        /// <summary>Shows a block in a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <param name="blockId">The block.</param>
        /// <param name="autoFit">Whether it is sized to fit the cell.</param>
        [Obsolete("Use Cells[row, column].BlockTableRecordId.")]
        public virtual void SetBlockTableRecordId(int row, int column, int contentIndex, ObjectId blockId, bool autoFit)
        {
            First(contentIndex);
            PutBlock(row, column, blockId, autoFit);
        }

        /// <summary>Gets the words a block cell gives an attribute.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <param name="attDefId">The attribute definition.</param>
        /// <returns>The words.</returns>
        [Obsolete("Use Cells[row, column].GetBlockAttributeValue.")]
        public virtual string GetBlockAttributeValue(int row, int column, int contentIndex, ObjectId attDefId)
        {
            First(contentIndex);
            return AttributeOf(row, column, attDefId);
        }

        /// <summary>Gives an attribute of a block cell its words.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <param name="attDefId">The attribute definition.</param>
        /// <param name="value">The words.</param>
        [Obsolete("Use Cells[row, column].SetBlockAttributeValue.")]
        public virtual void SetBlockAttributeValue(
            int row,
            int column,
            int contentIndex,
            ObjectId attDefId,
            string value
        )
        {
            First(contentIndex);
            PutAttribute(row, column, attDefId, value);
        }

        /// <summary>Gets the scale of the block of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <returns>The scale.</returns>
        [Obsolete("Use Cells[row, column].Contents[0].Scale.")]
        public virtual double GetScale(int row, int column, int contentIndex)
        {
            First(contentIndex);
            return BlockScale(row, column);
        }

        /// <summary>Sets the scale of the block of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <param name="scale">The scale.</param>
        [Obsolete("Use Cells[row, column].Contents[0].Scale.")]
        public virtual void SetScale(int row, int column, int contentIndex, double scale)
        {
            First(contentIndex);
            SetBlockScale(row, column, scale);
        }

        /// <summary>Gets the turn of the content of a cell, in radians.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <returns>The turn.</returns>
        [Obsolete("Use Cells[row, column].Contents[0].Rotation.")]
        public virtual double GetRotation(int row, int column, int contentIndex)
        {
            First(contentIndex);
            return Wrapping.Made(() => Data.GetRotation(row, column, 0));
        }

        /// <summary>Turns the content of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <param name="angle">The turn, in radians.</param>
        [Obsolete("Use Cells[row, column].Contents[0].Rotation.")]
        public virtual void SetRotation(int row, int column, int contentIndex, double angle)
        {
            First(contentIndex);
            PutContent(row, column, t => t.SetRotation(row, column, 0, angle));
        }

        /// <summary>Gets the turn of the words of a cell, in quarters of a turn.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <returns>The turn.</returns>
        [Obsolete("Use Cells[row, col].Contents[0].Rotation.")]
        public virtual RotationAngle TextRotation(int row, int col) =>
            Wrapping.Made(() => (RotationAngle)(int)Data.TextRotation(row, col));

        /// <summary>Turns the words of a cell by quarters of a turn.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <param name="rot">The turn.</param>
        [Obsolete("Use Cells[row, col].Contents[0].Rotation.")]
        public virtual void SetTextRotation(int row, int col, RotationAngle rot) =>
            PutContent(row, col, t => t.SetTextRotation(row, col, (DxfRotationAngle)(int)rot));

        /// <summary>Whether the block of a cell is sized to fit it.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <returns>True where it is.</returns>
        [Obsolete("Use Cells[row, column].Contents[0].IsAutoScale.")]
        public virtual bool GetIsAutoScale(int row, int column, int contentIndex)
        {
            First(contentIndex);
            return IsAutoScale(row, column);
        }

        /// <summary>Sizes the block of a cell to fit it, or not.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0.</param>
        /// <param name="autoFit">True to fit.</param>
        [Obsolete("Use Cells[row, column].Contents[0].IsAutoScale.")]
        public virtual void SetIsAutoScale(int row, int column, int contentIndex, bool autoFit)
        {
            First(contentIndex);
            SetAutoScale(row, column, autoFit);
        }

        // ---- Lines ----

        /// <summary>Gets the colour of a line of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="gridLineType">The line.</param>
        /// <returns>The colour.</returns>
        [Obsolete("Use Cells[row, column].Borders.")]
        public virtual Color GetGridColor(int row, int column, GridLineType gridLineType) =>
            Wrapping.Made(() => GridColorOf(Data, row, column, gridLineType));

        /// <summary>Gets the weight of a line of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="gridLineType">The line.</param>
        /// <returns>The weight.</returns>
        [Obsolete("Use Cells[row, column].Borders.")]
        public virtual LineWeight GetGridLineWeight(int row, int column, GridLineType gridLineType) =>
            Wrapping.Made(() => GridWeightOf(Data, row, column, gridLineType));

        /// <summary>Gets whether a line of a cell shows.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="gridLineType">The line.</param>
        /// <returns>Visible or invisible.</returns>
        [Obsolete("Use Cells[row, column].Borders.")]
        public virtual Visibility GetGridVisibility(int row, int column, GridLineType gridLineType) =>
            Wrapping.Made(() => GridShows(Data, row, column, gridLineType)) ? Visibility.Visible : Visibility.Invisible;

        /// <summary>Sets the colour of lines of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="gridLineType">The lines.</param>
        /// <param name="color">The colour.</param>
        [Obsolete("Use Cells[row, column].Borders.")]
        public virtual void SetGridColor(int row, int column, GridLineType gridLineType, Color color)
        {
            ArgumentNullException.ThrowIfNull(color);
            DxfColor colour = color.ToDxf();
            EditLines(row, column, gridLineType, (t, lines) => t.SetGridColor(row, column, lines, colour));
        }

        /// <summary>Sets the weight of lines of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="gridLineType">The lines.</param>
        /// <param name="lineWeight">The weight.</param>
        [Obsolete("Use Cells[row, column].Borders.")]
        public virtual void SetGridLineWeight(int row, int column, GridLineType gridLineType, LineWeight lineWeight) =>
            EditLines(row, column, gridLineType, (t, lines) =>
                t.SetGridLineWeight(row, column, lines, (DxfLineWeight)(int)lineWeight)
            );

        /// <summary>Shows or hides lines of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="gridLineType">The lines.</param>
        /// <param name="visibility">Visible or invisible.</param>
        [Obsolete("Use Cells[row, column].Borders.")]
        public virtual void SetGridVisibility(int row, int column, GridLineType gridLineType, Visibility visibility) =>
            EditLines(row, column, gridLineType, (t, lines) =>
                t.SetGridVisibility(row, column, lines, visibility == Visibility.Visible)
            );

        // Whether the lines named are inside ones only, which one cell has none of.
        internal static bool IsInside(GridLineType lines) =>
            lines != 0 && (lines & ~(GridLineType.HorizontalInside | GridLineType.VerticalInside)) == 0;

        // Writes the lines of one cell among those named; its four alone are its own.
        private void EditLines(int row, int column, GridLineType line, Action<DxfTable, DxfGridLineType> write)
        {
            GridLineType own = line & ~(GridLineType.HorizontalInside | GridLineType.VerticalInside);
            RequireWrite();

            if (!IsInside(line))
            {
                Edit(t => write(t, (DxfGridLineType)(int)own));
            }
        }
    }
}
