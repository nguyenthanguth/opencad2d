using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Colors;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// What a line of a table's cell is like, as AutoCAD's <c>GridPropertyParameter</c>: its colour, lineweight and showing,
    /// those <see cref="PropertyMask"/> names. The line style, linetype and spacing of a double line are not kept.
    /// </summary>
    public struct GridPropertyParameter
    {
        /// <summary>Which of the properties count.</summary>
        public GridProperties PropertyMask;

        /// <summary>The colour.</summary>
        public Color Color;

        /// <summary>The lineweight.</summary>
        public LineWeight LineWeight;

        /// <summary>Whether the line shows.</summary>
        public Visibility Visibility;

        /// <summary>Single; a double line is not kept.</summary>
        public GridLineStyle LineStyle;

        /// <summary>No id; the linetype of a table's line is not kept.</summary>
        public ObjectId Linetype;

        /// <summary>Nought; a double line is not kept.</summary>
        public double DoubleLineSpacing;
    }

    // What a table and its cells hold of their own over the table style: cell styles, overrides, the
    // lines, the kind of a cell, tooltips and custom data. AutoCAD's older methods by row and column.
    public partial class Table
    {
        // ---- One cell ----

        // A write to one cell: the table open for write and the cell there, as AutoCAD 2021 answers one that is not.
        private void Cell(int row, int column)
        {
            RequireWrite();

            if (!In(row, column))
            {
                throw new Exception(ErrorStatus.IsWriteProtected);
            }
        }

        // ---- Cell styles ----

        private static string KindName(DxfRowType kind) =>
            kind == DxfRowType.TitleRow ? "_TITLE"
            : kind == DxfRowType.HeaderRow ? "_HEADER"
            : "_DATA";

        // The cell style a cell was given; empty where it takes its row's.
        private string GivenStyle(DxfTable t, int row, int column)
        {
            int id = t.GetCellStyleId(row, column);
            string name = id == 0 ? null : (t.TableStyle as DxfTableStyle)?.GetCellStyleName(id);
            return name == null ? string.Empty : DatabaseServices.TableStyle.AsAutoCadName(name);
        }

        internal string CellStyleNameOf(CellRange range)
        {
            DxfTable t = Data;

            if (!In(range.TopRow, range.LeftColumn) || !In(range.BottomRow, range.RightColumn))
            {
                return string.Empty;
            }

            string first = null;
            bool same = true;

            foreach ((int r, int c) in range.Shown())
            {
                string name = Wrapping.Made(() => GivenStyle(t, r, c));
                same &= first == null || first == name;
                first ??= name;
            }

            // A row has a style of its own, its kind's, where its cells were not all given another.
            if (range is Row && (!same || first == null || first.Length == 0))
            {
                return KindName(t.RowType(range.TopRow));
            }

            if (range is Column && !same)
            {
                return string.Empty;
            }

            return same ? first ?? string.Empty : null;
        }

        internal void PutCellStyle(CellRange range, string name)
        {
            ArgumentNullException.ThrowIfNull(name);
            Cell(range.TopRow, range.LeftColumn);
            Cell(range.BottomRow, range.RightColumn);
            var style = Data.TableStyle as DxfTableStyle;
            string own =
                name.Length == 0
                    ? null
                    : style
                        ?.GetCellStyleNames()
                        .FirstOrDefault(n =>
                            string.Equals(
                                DatabaseServices.TableStyle.AsAutoCadName(n),
                                name,
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                        ?? throw new Exception(ErrorStatus.KeyNotFound);
            int id = own == null ? 0 : style.GetCellStyleId(own);
            DxfCellStyleLook look = own == null ? null : style.GetCellStyleLook(own);
            bool holds = string.CompareOrdinal(Home.Drawing.Version, "AC1021") >= 0;

            EditCells(range.TopRow, range.LeftColumn, range.BottomRow, range.RightColumn, (t, r, c) => Refusals.Run(
                    () =>
                    {
                        // The look is what the cell shows: written as the Cell Styles box of the app writes it, and taken away
                        // with the style.
                        if (look != null)
                        {
                            t.RemoveAllOverrides(r, c);
                            CadTableEditor.ApplyLook(t, r, c, look);
                        }
                        else if (t.GetCellStyleId(r, c) != 0)
                        {
                            t.RemoveAllOverrides(r, c);
                        }

                        if (holds)
                        {
                            t.SetCellStyleId(r, c, id);
                        }
                    }
                ));
        }

        /// <summary>Gets the name of the cell style a cell was given; empty where it takes its row's.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <returns>The name.</returns>
        [Obsolete("Use Cells[row, column].Style.")]
        public virtual string GetCellStyle(int row, int column) => CellStyleNameOf(At(row, column));

        /// <summary>Gives a cell a cell style; empty takes it away.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="styleName">The name.</param>
        /// <exception cref="Runtime.Exception">eKeyNotFound, eIsWriteProtected.</exception>
        [Obsolete("Use Cells[row, column].Style.")]
        public virtual void SetCellStyle(int row, int column, string styleName) =>
            PutCellStyle(At(row, column), styleName);

        // ---- Overrides ----

        internal TableStyleOverride[] OverridesOf(int row, int column)
        {
            if (!In(row, column))
            {
                return null;
            }

            DxfTableStyleOverride[] held = Wrapping.Made(() => Data.CellStyleOverrides(row, column));
            return held.Length == 0 ? null : held.Select(o => (TableStyleOverride)(int)o).ToArray();
        }

        /// <summary>Gets what a cell sets of its own over the table style.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <returns>The overrides; null where there is none.</returns>
        [Obsolete("Use Cells[row, col].GetStyleOverrides().")]
        public virtual TableStyleOverride[] CellStyleOverrides(int row, int col) => OverridesOf(row, col);

        /// <summary>Gets what the table sets of its own over its table style.</summary>
        /// <returns>The overrides; null where there is none.</returns>
        [Obsolete("The table's overrides are read by its properties.")]
        public virtual TableStyleOverride[] TableStyleOverrides()
        {
            DxfTableStyleOverride[] held = Wrapping.Made(() => Data.TableStyleOverrides());
            return held.Length == 0 ? null : held.Select(o => (TableStyleOverride)(int)o).ToArray();
        }

        /// <summary>Takes away what the table and its cells set over the table style.</summary>
        /// <param name="options">0 for both, 1 for the table's own, 2 for its cells'; another does nothing, as AutoCAD 2021.</param>
        [Obsolete("The table's overrides are cleared by its properties.")]
        public virtual void ClearTableStyleOverrides(int options)
        {
            RequireWrite();

            if (options is >= 0 and <= 2)
            {
                Edit(t => t.ClearTableStyleOverrides(options));
            }
        }

        /// <summary>Gets what a content of a cell sets of its own.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0 for the content, -1 for the cell's alignment and background.</param>
        /// <returns>The properties; Invalid for none.</returns>
        [Obsolete("Use Cells[row, column].Overrides.")]
        public virtual CellProperties GetOverrides(int row, int column, int contentIndex)
        {
            if (!In(row, column) || contentIndex < -1 || contentIndex > 0)
            {
                return CellProperties.Invalid;
            }

            var held = (CellProperties)(int)Wrapping.Made(() => Data.GetOverrides(row, column, 0));
            const CellProperties cell = CellProperties.Alignment | CellProperties.BackgroundColor;
            return contentIndex < 0 ? held & cell : held & ~cell;
        }

        /// <summary>
        /// Gets what a line of a cell sets of its own, as the bits of <see cref="GridProperties"/>, which AutoCAD 2021 answers
        /// as these.
        /// </summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="gridLineType">The line.</param>
        /// <returns>The bits; Invalid for none.</returns>
        [Obsolete("Use Cells[row, column].Borders.")]
        public virtual CellProperties GetOverrides(int row, int column, GridLineType gridLineType) =>
            In(row, column) && !IsInside(gridLineType)
                ? (CellProperties)
                    (int)
                        Wrapping.Made(() =>
                            Data.GetGridProperty(row, column, (DxfGridLineType)(int)gridLineType).PropertyMask
                        )
                : CellProperties.Invalid;

        /// <summary>
        /// Makes the content of a cell set of its own what is named and no more; the alignment and background it has are
        /// kept, as AutoCAD 2021 keeps them.
        /// </summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">
        /// 0; -1 adds the alignment and background to what the cell has; 1 or more is taken for 0, as AutoCAD 2021 takes it
        /// on a cell of one content.
        /// </param>
        /// <param name="override">The properties; Invalid takes the colour, text style, height and data type away.</param>
        /// <exception cref="Runtime.Exception">
        /// eInvalidInput for the alignment or background of a content past the first, and for anything else of -1.
        /// </exception>
        [Obsolete("Use Cells[row, column].Overrides.")]
        public virtual void SetOverrides(int row, int column, int contentIndex, CellProperties @override)
        {
            const CellProperties cell = CellProperties.Alignment | CellProperties.BackgroundColor;

            if (
                contentIndex < -1
                || (contentIndex > 0 && (@override & cell) != 0)
                || (contentIndex < 0 && (@override & ~cell) != 0)
            )
            {
                throw new Exception(ErrorStatus.InvalidInput, "A cell of OpenCAD2D holds one content.");
            }

            Cell(row, column);
            var named = (DxfCellProperties)(int)@override;
            Edit(t =>
                t.SetOverrides(row, column, 0, contentIndex < 0 ? t.GetOverrides(row, column, 0) | named : named)
            );
        }

        /// <summary>Not taken: a line's properties are set by <see cref="SetGridProperty(int,int,GridLineType,GridPropertyParameter)"/>.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="gridLineType">The line.</param>
        /// <param name="override">The properties.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput for Invalid, as AutoCAD 2021; else eNotImplementedYet.</exception>
        [Obsolete("Use Cells[row, column].Borders.")]
        public virtual void SetOverrides(int row, int column, GridLineType gridLineType, CellProperties @override)
        {
            RequireWrite();
            throw new Exception(
                @override == CellProperties.Invalid ? ErrorStatus.InvalidInput : ErrorStatus.NotImplementedYet,
                "A line's overrides are set by SetGridProperty."
            );
        }

        // ---- Lines ----

        /// <summary>Gets what a line of a cell looks like; the mask names what the cell sets of its own.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="gridLineType">The line.</param>
        /// <returns>The colour, lineweight and showing.</returns>
        public virtual GridPropertyParameter GetGridProperty(int row, int column, GridLineType gridLineType) =>
            IsInside(gridLineType)
                ? new GridPropertyParameter
                {
                    Color = Color.FromColorIndex(ColorMethod.ByBlock, 0),
                    LineWeight = OpenCAD2D.DatabaseServices.LineWeight.ByBlock,
                }
                : Wrapping.Made(() =>
                    new GridPropertyParameter
                    {
                        PropertyMask = (GridProperties)
                            (int)Data.GetGridProperty(row, column, (DxfGridLineType)(int)gridLineType).PropertyMask,
                        Color = GridColorOf(Data, row, column, gridLineType),
                        LineWeight = GridWeightOf(Data, row, column, gridLineType),
                        Visibility = GridShows(Data, row, column, gridLineType)
                            ? Visibility.Visible
                            : Visibility.Invisible,
                        LineStyle = GridLineStyle.Single,
                    }
                );

        /// <summary>Sets what the mask names on lines of a cell: colour, lineweight and showing.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="gridLineType">The lines, one or several.</param>
        /// <param name="gridProperty">The properties.</param>
        /// <exception cref="Runtime.Exception">
        /// eIsWriteProtected for a cell that is not there, eInvalidInput for an empty mask, eNotImplementedYet for a line
        /// style, linetype or spacing.
        /// </exception>
        public virtual void SetGridProperty(
            int row,
            int column,
            GridLineType gridLineType,
            GridPropertyParameter gridProperty
        )
        {
            Cell(row, column);
            // The inside lines are none of one cell's, and are passed over.
            var own = gridLineType & ~(GridLineType.HorizontalInside | GridLineType.VerticalInside);
            PutGrid(row, column, row, column, (_, _) => (DxfGridLineType)(int)own, gridProperty);
        }

        /// <summary>
        /// Sets what the mask names on lines of a range: the outer ones those round it, the inside ones those between its cells.
        /// </summary>
        /// <param name="rangeIn">The cells.</param>
        /// <param name="gridLineTypes">The lines.</param>
        /// <param name="gridProp">The properties.</param>
        /// <exception cref="Runtime.Exception">As for one cell.</exception>
        public virtual void SetGridProperty(
            CellRange rangeIn,
            GridLineType gridLineTypes,
            GridPropertyParameter gridProp
        )
        {
            ArgumentNullException.ThrowIfNull(rangeIn);
            Cell(rangeIn.TopRow, rangeIn.LeftColumn);
            Cell(rangeIn.BottomRow, rangeIn.RightColumn);
            int top = rangeIn.TopRow,
                left = rangeIn.LeftColumn,
                bottom = rangeIn.BottomRow,
                right = rangeIn.RightColumn;
            var wanted = (DxfGridLineType)(int)gridLineTypes;
            bool several = bottom > top || right > left;

            if (
                several
                && (
                    (gridLineTypes == GridLineType.HorizontalInside && bottom == top)
                    || (gridLineTypes == GridLineType.VerticalInside && right == left)
                )
            )
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            // The edges of a cell of the range that are among the lines asked for.
            DxfGridLineType Edges(int r, int c)
            {
                DxfGridLineType edges = 0;

                void Edge(DxfGridLineType edge, bool outer, DxfGridLineType round, DxfGridLineType between)
                {
                    if ((wanted & (outer ? round : between)) != 0)
                    {
                        edges |= edge;
                    }
                }

                Edge(
                    DxfGridLineType.HorizontalTop,
                    r == top,
                    DxfGridLineType.HorizontalTop,
                    DxfGridLineType.HorizontalInside
                );
                Edge(
                    DxfGridLineType.HorizontalBottom,
                    r == bottom,
                    DxfGridLineType.HorizontalBottom,
                    DxfGridLineType.HorizontalInside
                );
                Edge(
                    DxfGridLineType.VerticalLeft,
                    c == left,
                    DxfGridLineType.VerticalLeft,
                    DxfGridLineType.VerticalInside
                );
                Edge(
                    DxfGridLineType.VerticalRight,
                    c == right,
                    DxfGridLineType.VerticalRight,
                    DxfGridLineType.VerticalInside
                );
                return edges;
            }

            PutGrid(top, left, bottom, right, Edges, gridProp);
        }

        private void PutGrid(
            int top,
            int left,
            int bottom,
            int right,
            Func<int, int, DxfGridLineType> lines,
            GridPropertyParameter prop
        )
        {
            const GridProperties kept = GridProperties.Color | GridProperties.LineWeight | GridProperties.Visibility;
            GridProperties mask = prop.PropertyMask;

            // A mask that names nothing writes nothing, as AutoCAD 2021; it stops at one with no colour either.
            if (mask == GridProperties.Invalid)
            {
                if (prop.Color is null)
                {
                    throw new Exception(ErrorStatus.InvalidInput, "The mask of the properties names none.");
                }

                return;
            }

            if ((mask & ~kept) != 0)
            {
                throw new Exception(
                    ErrorStatus.NotImplementedYet,
                    "A table's line keeps its colour, lineweight and visibility only."
                );
            }

            DxfColor colour =
                (mask & GridProperties.Color) == 0
                    ? default
                    : prop.Color?.ToDxf() ?? throw new Exception(ErrorStatus.InvalidInput);

            EditCells(top, left, bottom, right, (t, r, c) =>
            {
                DxfGridLineType edges = lines(r, c);

                if (edges == 0)
                {
                    return;
                }

                Refusals.Run(() =>
                {
                    if ((mask & GridProperties.Color) != 0)
                    {
                        t.SetGridColor(r, c, edges, colour);
                    }

                    if ((mask & GridProperties.LineWeight) != 0)
                    {
                        t.SetGridLineWeight(r, c, edges, (DxfLineWeight)(int)prop.LineWeight);
                    }

                    if ((mask & GridProperties.Visibility) != 0)
                    {
                        t.SetGridVisibility(r, c, edges, prop.Visibility == Visibility.Visible);
                    }
                });
            });
        }

        // ---- The kind of a cell ----

        /// <summary>
        /// Makes a cell one of words or of a block, as AutoCAD 2021 does: a block cell made one of words is emptied of its
        /// block; a cell of words made one of a block is emptied and stays one of words until it is given its block.
        /// </summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <param name="type">TextCell or BlockCell.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput for another kind.</exception>
        [Obsolete("Use Cells[row, column].Contents[0].")]
        public virtual void SetCellType(int row, int col, TableCellType type)
        {
            if (type is not (TableCellType.TextCell or TableCellType.BlockCell))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            Cell(row, col);
            bool block = Data.CellType(row, col) == DxfTableCellType.BlockCell;

            if (block && type == TableCellType.TextCell)
            {
                Edit(t => t.SetCellType(row, col, DxfTableCellType.TextCell));
            }
            else if (!block && type == TableCellType.BlockCell)
            {
                PutContent(row, col, t => t.ResetValue(row, col));
                ForgetKept(row, col, row, col);
            }
        }

        // ---- Values, tooltips and custom data ----

        /// <summary>Gets the value of a cell as it is asked for.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="contentIndex">0; another content answers null.</param>
        /// <param name="formatOption">IgnoreMtextFormat for words without their codes.</param>
        /// <returns>The value, or null.</returns>
        [Obsolete("Use Cells[row, column].GetValue.")]
        public virtual object GetValue(int row, int column, int contentIndex, FormatOption formatOption)
        {
            object value = contentIndex == 0 && In(row, column) ? ValueOf(row, column) : null;

            return formatOption == FormatOption.IgnoreMtextFormat && value is string words
                ? CadMTextContent.Parse(words, 1.0).PlainText.ReplaceLineEndings("\r\n")
                : value;
        }

        internal string ToolTipOf(int row, int column) =>
            In(row, column) ? Wrapping.Made(() => Data.GetToolTip(row, column)) ?? string.Empty : string.Empty;

        internal void PutToolTip(int row, int column, string words)
        {
            RequireWrite();
            Edit(t => t.SetToolTip(row, column, words ?? string.Empty));
        }

        /// <summary>Gets the words shown when the pointer rests on a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <returns>The words; empty for none.</returns>
        [Obsolete("Use Cells[row, column].ToolTip.")]
        public virtual string GetToolTip(int row, int column) => ToolTipOf(row, column);

        /// <summary>Sets the words shown when the pointer rests on a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="toolTip">The words; empty or null takes them away.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput for a cell not there, or a drawing before R2007.</exception>
        [Obsolete("Use Cells[row, column].ToolTip.")]
        public virtual void SetToolTip(int row, int column, string toolTip) => PutToolTip(row, column, toolTip);

        /// <summary>Gets the number of a cell's custom data.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <returns>The number; nought where none was set.</returns>
        [Obsolete("Use Cells[row, column].GetCustomData.")]
        public virtual int GetCustomData(int row, int column) =>
            In(row, column) ? Wrapping.Made(() => Data.GetCustomData(row, column)) : 0;

        /// <summary>Gets an item of a cell's custom data.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="key">The key, told by its case.</param>
        /// <returns>An int, a double or a string.</returns>
        /// <exception cref="Runtime.Exception">eKeyNotFound where there is none.</exception>
        [Obsolete("Use Cells[row, column].GetCustomData.")]
        public virtual object GetCustomData(int row, int column, string key) => CustomDataOf(row, column, key);

        internal object CustomDataOf(int row, int column, string key)
        {
            try
            {
                return Wrapping.Made(() => Data.GetCustomData(row, column, key));
            }
            catch (KeyNotFoundException missing)
            {
                throw new Exception(ErrorStatus.KeyNotFound, missing.Message);
            }
        }

        /// <summary>Sets the number of a cell's custom data.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="data">The number.</param>
        [Obsolete("Use Cells[row, column].SetCustomData.")]
        public virtual void SetCustomData(int row, int column, int data)
        {
            RequireWrite();
            Edit(t => t.SetCustomData(row, column, data));
        }

        /// <summary>Sets an item of a cell's custom data.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="key">The key.</param>
        /// <param name="value">An int, a double or a string of one line.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput for another value or an empty key.</exception>
        [Obsolete("Use Cells[row, column].SetCustomData.")]
        public virtual void SetCustomData(int row, int column, string key, object value) =>
            PutCustomData(row, column, key, value);

        internal void PutCustomData(int row, int column, string key, object value)
        {
            ArgumentNullException.ThrowIfNull(value);
            RequireWrite();
            object kept = value is short small ? (int)small : value;
            Edit(t => t.SetCustomData(row, column, key, kept));
        }
    }
}
