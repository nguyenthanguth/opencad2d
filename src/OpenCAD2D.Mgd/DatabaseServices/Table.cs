using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A table, as AutoCAD's <c>Table</c>: rows and columns of cells that hold words, values or blocks. A new one is 1 by 1,
    /// its row of no height and its column 1 wide, as AutoCAD 2021 makes it; give it a <see cref="TableStyle"/>, its size
    /// (<see cref="SetSize"/>), its row heights and column widths, and append it. A row grows to hold its words where the
    /// table is drawn: as its transaction is committed, at <see cref="GenerateLayout"/> and at
    /// <see cref="RecomputeTableBlock"/>. A table of rows 10, 10, 15 and 10 high and columns 30, 45 and 30 wide is 105 by 45.
    /// </summary>
    public partial class Table : BlockReference, IEnumerable
    {
        // The height of a row nothing has sized: the library takes no height of nought, and a tool reads it as nought.
        private const double Unsized = 1e-12;

        // The style of a table in no drawing, which the library sets only on a table of a drawing.
        private ObjectId _style;

        // The cells were written since the picture was drawn, and a tool asked for no drawing anew (SuppressRegenerateTable).
        private bool _stale;
        private bool _suppressed;

        /// <summary>Makes a table of one cell, in no drawing.</summary>
        public Table()
            : base(Wrapping.Made(() => new DxfTable(new GeoPoint3(0.0, 0.0, 0.0), 1, 1, Unsized, 1.0)), null) { }

        internal Table(Database database, ulong handle)
            : base(database, handle) { }

        internal DxfTable Data => (DxfTable)Dxf;

        // A call that writes nothing still asks for the table open for write.
        internal void Writes() => RequireWrite();

        // Writes into the table: the picture is drawn anew when it is closed.
        private void Edit(Action<DxfTable> write)
        {
            Change<DxfTable>(write);
            _stale = true;
        }

        // Writes into the cells of a range, those hidden by a merge among them.
        internal void EditCells(int top, int left, int bottom, int right, Action<DxfTable, int, int> write) =>
            Edit(t =>
            {
                for (int r = top; r <= bottom; r++)
                {
                    for (int c = left; c <= right; c++)
                    {
                        write(t, r, c);
                    }
                }
            });

        // Every cell of rows of the kinds given (1 data, 2 title, 4 header), as the looks set by row type are kept here.
        private void EditKinds(int rowTypes, Action<DxfTable, int, int> write) =>
            Edit(t =>
            {
                // Read before the first write: asking after one reads the whole table anew.
                int columns = t.NumColumns;
                List<int> rows = Enumerable
                    .Range(0, t.NumRows)
                    .Where(r => ((int)t.RowType(r) & rowTypes) != 0)
                    .ToList();

                foreach (int r in rows)
                {
                    for (int c = 0; c < columns; c++)
                    {
                        write(t, r, c);
                    }
                }
            });

        internal bool In(int row, int column)
        {
            DxfTable t = Data;
            return row >= 0 && column >= 0 && row < t.NumRows && column < t.NumColumns;
        }

        // ---- The block reference a table is ----

        private protected override DxfBlockTableRecord PlacedBlock => Data.BlockTableRecord;

        private protected override void SetPlacedBlock(DxfBlockTableRecord record) =>
            throw new Exception(ErrorStatus.NotImplementedYet, "A table is not given another block.");

        private protected override Point3d PlacedAt
        {
            get => Wrapping.From(Data.Position);
            set
            {
                Vector3d by = value - PlacedAt;
                Change<DxfTable>(t => t.TransformBy(GeoTransform3.Translation(Wrapping.To(by))));
            }
        }

        private protected override double PlacedRotation
        {
            get => 0.0;
            set
            {
                if (value != 0.0)
                {
                    throw new Exception(ErrorStatus.NotImplementedYet, "A table is turned by its Direction.");
                }

                RequireWrite();
            }
        }

        private protected override Scale3d PlacedScale
        {
            get => new Scale3d(1.0);
            set => throw new Exception(ErrorStatus.NotImplementedYet, "A table is sized by its rows and columns.");
        }

        private protected override Vector3d PlacedNormal
        {
            get => Wrapping.From(Data.Normal);
            set
            {
                Wrapping.Direction(value);

                if (!value.GetNormal().IsEqualTo(PlacedNormal.GetNormal()))
                {
                    throw new Exception(ErrorStatus.NotImplementedYet, "A table is not tilted by its normal.");
                }

                RequireWrite();
            }
        }

        private protected override Matrix3d PlacedTransform
        {
            get
            {
                Vector3d across = Direction.GetNormal();
                Vector3d normal = PlacedNormal.GetNormal();
                return Matrix3d.AlignCoordinateSystem(
                    Point3d.Origin,
                    Vector3d.XAxis,
                    Vector3d.YAxis,
                    Vector3d.ZAxis,
                    PlacedAt,
                    across,
                    normal.CrossProduct(across),
                    normal
                );
            }
            set => throw new Exception(ErrorStatus.NotImplementedYet, "A table is moved by TransformBy.");
        }

        // A move carries the picture along; nothing is to be drawn anew for it.
        private protected override void Transformed(Matrix3d by) => RequireWrite();

        /// <summary>Gets or sets which way the rows run, in the world's coordinates: (1, 0, 0) for a table not turned.</summary>
        public virtual Vector3d Direction
        {
            get => Wrapping.From(Data.Direction).GetNormal();
            set
            {
                Wrapping.Direction(value);
                Vector3d normal = PlacedNormal.GetNormal();

                if (Math.Abs(value.GetNormal().DotProduct(normal)) > 1e-8)
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                double turn = Direction.GetAngleTo(value, normal);
                Change<DxfTable>(t => t.TransformBy(GeoTransform3.RotationAxis(t.Position, Wrapping.To(normal), turn)));
            }
        }

        // ---- Table style ----

        private DxfTableStyle Style
        {
            get
            {
                if (Data.TableStyle is DxfTableStyle own)
                {
                    return own;
                }

                return _style.IsNull ? null : _style.Database.Find(_style.Number) as DxfTableStyle;
            }
        }

        /// <summary>
        /// Gets or sets the table style. A table appended with none takes the drawing's current one
        /// (<see cref="Database.Tablestyle"/>), as AutoCAD.
        /// </summary>
        /// <exception cref="Runtime.Exception">eNullObjectId for no id, eNotThatKindOfClass for an id of no table style.</exception>
        public virtual ObjectId TableStyle
        {
            get => Home != null && Data.TableStyle is DxfTableStyle own ? Home.IdOf(own) : _style;
            set
            {
                if (value.IsNull)
                {
                    throw new Exception(ErrorStatus.NullObjectId);
                }

                DxfTableStyle style =
                    value.Database.Find(value.Number) as DxfTableStyle
                    ?? throw new Exception(ErrorStatus.NotThatKindOfClass);

                if (Home == null)
                {
                    RequireWrite();
                    _style = value;
                    return;
                }

                if (!ReferenceEquals(value.Database, Home))
                {
                    throw new Exception(ErrorStatus.WrongDatabase);
                }

                Edit(t => t.TableStyle = style);
                _style = ObjectId.Null;
            }
        }

        /// <summary>Gets the name of the table style.</summary>
        /// <exception cref="Runtime.Exception">eNullObjectId where the table has none yet.</exception>
        public string TableStyleName => Style?.Name ?? throw new Exception(ErrorStatus.NullObjectId);

        // Appended to a drawing: the table takes the style it was given, or else the drawing's current one.
        internal override void Appended()
        {
            base.Appended();
            ObjectId wanted =
                !_style.IsNull ? _style
                : Data.TableStyle == null ? Home.Tablestyle
                : ObjectId.Null;

            if (!wanted.IsNull && Home.Find(wanted.Number) is DxfTableStyle style)
            {
                DxfTable table = Data;
                // Margins of the table's own are set again: the style's would take the place of one that was what a table
                // of no drawing starts with, 1.5.
                Home.OnOwner(() =>
                    Refusals.Run(() =>
                    {
                        table.TableStyle = style;
                        table.HorizontalCellMargin = _ownHorizontal ?? table.HorizontalCellMargin;
                        table.VerticalCellMargin = _ownVertical ?? table.VerticalCellMargin;
                    })
                );
                _style = ObjectId.Null;
            }

            PutKeptCells();
            PutKeptFormulas();
            _stale = true;
        }

        // ---- Drawing the table ----

        // Before the object is closed by a commit or Close: the picture of what was written is drawn.
        private protected override void Closing()
        {
            if (_stale && !_suppressed && Home != null && !IsErased)
            {
                Draw();
            }
        }

        // Draws a table in its block, its rows grown to hold their words, none below one line of its first cell.
        internal static void Draw(Database home, DxfTable table)
        {
            home.OnOwner(() =>
            {
                home.Changing(table);
                Refusals.Run(() =>
                {
                    // Every row is asked before the first is written: the library reads the table anew after a write.
                    var heights = new double[table.NumRows];
                    int grown = 0;

                    // The style and the margin once, and the kind of the first three rows: all after them are data. The
                    // library scans the table for each of these.
                    var style = table.TableStyle as DxfTableStyle;
                    double margin = table.VerticalCellMargin;
                    DxfRowType kind = DxfRowType.DataRow;

                    for (int r = 0; r < heights.Length; r++)
                    {
                        kind = r < 3 ? table.RowType(r) : kind;
                        double line = OneLine(table, r, style, kind, margin);
                        double height = table.RowHeight(r);
                        heights[r] = Math.Max(height, line);
                        grown += height < line ? 1 : 0;
                    }

                    SetHeights(table, heights, grown);

                    if (home.Document != null)
                    {
                        CadTableEditor.Redraw(table, home.Document);
                        return;
                    }

                    // A drawing opened in the background looks for no fonts of its own; the machine's measure its words.
                    DxfDatabase drawing = home.Drawing;
                    string path = drawing.FontSearchPath;

                    if (string.IsNullOrEmpty(path))
                    {
                        drawing.FontSearchPath = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
                    }

                    try
                    {
                        table.RecomputeTableBlock();
                    }
                    finally
                    {
                        drawing.FontSearchPath = path;
                    }
                });
            });
        }

        // Gives the rows their heights, of which so many differ from what they are. One write for all rows and one for each
        // row that is otherwise, where that is fewer writes: each write of a row costs a read of the whole table.
        private static void SetHeights(DxfTable table, double[] heights, int changed)
        {
            if (changed == 0)
            {
                return;
            }

            double most = heights.GroupBy(h => h).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().Key;
            int others = heights.Count(h => h != most);

            if (others + 1 < changed)
            {
                table.SetRowHeight(most);

                for (int r = 0; r < heights.Length; r++)
                {
                    if (heights[r] != most)
                    {
                        table.SetRowHeight(r, heights[r]);
                    }
                }

                return;
            }

            for (int r = 0; r < heights.Length; r++)
            {
                if (table.RowHeight(r) != heights[r])
                {
                    table.SetRowHeight(r, heights[r]);
                }
            }
        }

        private void Draw()
        {
            Draw(Home, Data);
            _stale = false;
        }

        // A row is never lower than one line of its first cell: four thirds of the text height and the margins.
        private static double OneLine(DxfTable table, int row) =>
            OneLine(table, row, table.TableStyle as DxfTableStyle, table.RowType(row), table.VerticalCellMargin);

        private static double OneLine(DxfTable table, int row, DxfTableStyle style, DxfRowType kind, double margin) =>
            4.0 / 3.0 * (table.TextHeight(row, 0) ?? style?.TextHeight(kind) ?? 0.18) + 2.0 * margin;

        /// <summary>Grows the rows to hold what their cells hold, as AutoCAD's <c>GenerateLayout</c>.</summary>
        public virtual void GenerateLayout()
        {
            RequireWrite();
            _stale = true;

            if (Home != null)
            {
                Draw();
            }
        }

        /// <summary>Draws the table's picture anew.</summary>
        /// <param name="forceUpdate">Not read: the picture is always drawn.</param>
        public virtual void RecomputeTableBlock(bool forceUpdate) => GenerateLayout();

        /// <summary>Stops, or lets again, the drawing of the picture as the table is closed.</summary>
        /// <param name="suppress">True to keep the picture as it is.</param>
        public virtual void SuppressRegenerateTable(bool suppress)
        {
            RequireWrite();
            _suppressed = suppress;
        }

        // ---- Size ----

        /// <summary>Gets or sets the number of rows.</summary>
        [Obsolete("Use Rows.Count.")]
        public virtual int NumRows
        {
            get => Data.NumRows;
            set => SetSize(value, Data.NumColumns);
        }

        /// <summary>Gets or sets the number of columns.</summary>
        [Obsolete("Use Columns.Count.")]
        public virtual int NumColumns
        {
            get => Data.NumColumns;
            set => SetSize(Data.NumRows, value);
        }

        private int RowCount => Data.NumRows;

        private int ColumnCount => Data.NumColumns;

        /// <summary>
        /// Makes the table of so many rows and columns. A table of one cell given more columns has its title merged across
        /// them. A count below one leaves that way as it is, as AutoCAD 2021.
        /// </summary>
        /// <param name="numRows">The rows.</param>
        /// <param name="numCols">The columns.</param>
        public virtual void SetSize(int numRows, int numCols)
        {
            int rows = numRows < 1 ? RowCount : numRows;
            int columns = numCols < 1 ? ColumnCount : numCols;

            if (rows == RowCount && columns == ColumnCount)
            {
                RequireWrite();
                return;
            }

            bool one = RowCount == 1 && ColumnCount == 1;
            int hadRows = RowCount;
            int hadColumns = ColumnCount;
            Edit(t =>
            {
                t.SetSize(rows, columns);

                // What is new is as AutoCAD 2021 makes it: a column 1 wide, a row of no height until it is drawn.
                if (rows > hadRows)
                {
                    var heights = new double[rows];
                    Array.Fill(heights, Unsized);

                    for (int r = 0; r < hadRows; r++)
                    {
                        heights[r] = t.RowHeight(r);
                    }

                    SetHeights(t, heights, rows - hadRows);
                }

                for (int c = hadColumns; c < columns; c++)
                {
                    t.SetColumnWidth(c, 1.0);
                }

                if (one && columns > 1 && !t.IsTitleSuppressed)
                {
                    t.MergeCells(new DxfCellRange(0, 0, 0, columns - 1));
                }
            });
        }

        internal double RowHeightOf(int row)
        {
            double height = Data.RowHeight(row);
            return height <= Unsized ? 0.0 : height;
        }

        /// <summary>Gets the height of a row.</summary>
        /// <param name="row">The row, from 0.</param>
        /// <returns>The height.</returns>
        [Obsolete("Use Rows[row].Height.")]
        public virtual double RowHeight(int row) => Wrapping.Made(() => RowHeightOf(row));

        /// <summary>Gets the width of a column.</summary>
        /// <param name="col">The column, from 0.</param>
        /// <returns>The width.</returns>
        [Obsolete("Use Columns[col].Width.")]
        public virtual double ColumnWidth(int col) => Wrapping.Made(() => Data.ColumnWidth(col));

        /// <summary>Sets the height of a row.</summary>
        /// <param name="row">The row, from 0.</param>
        /// <param name="height">The height, above 0.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput for no such row or a height of 0 or below.</exception>
        [Obsolete("Use Rows[row].Height.")]
        public virtual void SetRowHeight(int row, double height) => Edit(t => t.SetRowHeight(row, height));

        /// <summary>Sets the height of every row.</summary>
        /// <param name="height">The height, above 0.</param>
        public virtual void SetRowHeight(double height) => Edit(t => t.SetRowHeight(height));

        /// <summary>Sets the width of a column.</summary>
        /// <param name="col">The column, from 0.</param>
        /// <param name="width">The width, above 0.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput for no such column or a width of 0 or below.</exception>
        [Obsolete("Use Columns[col].Width.")]
        public virtual void SetColumnWidth(int col, double width) => Edit(t => t.SetColumnWidth(col, width));

        /// <summary>Sets the width of every column.</summary>
        /// <param name="width">The width, above 0.</param>
        public virtual void SetColumnWidth(double width) => Edit(t => t.SetColumnWidth(width));

        /// <summary>Gets or sets the width of the table; set, every column is scaled alike.</summary>
        public virtual double Width
        {
            get => Data.Width;
            set
            {
                double factor = value / Data.Width;
                Edit(t =>
                {
                    for (int c = 0, columns = t.NumColumns; c < columns; c++)
                    {
                        t.SetColumnWidth(c, t.ColumnWidth(c) * factor);
                    }
                });
            }
        }

        /// <summary>Gets or sets the height of the table; set, every row is scaled alike.</summary>
        public virtual double Height
        {
            get
            {
                double sum = 0.0;

                for (int r = 0; r < RowCount; r++)
                {
                    sum += RowHeightOf(r);
                }

                return sum;
            }
            set
            {
                double factor = value / Data.Height;
                Edit(t =>
                {
                    for (int r = 0, rows = t.NumRows; r < rows; r++)
                    {
                        t.SetRowHeight(r, t.RowHeight(r) * factor);
                    }
                });
            }
        }

        // The least height of a row and width of a column that what they hold asks, as the table editor of the app works it.
        internal double LeastRow(int row) =>
            Wrapping.Made(() =>
                Home?.Document is { } document
                    ? Math.Max(CadTableEditor.RowNeeds(document, Data)[row], OneLine(Data, row))
                    : OneLine(Data, row)
            );

        internal double LeastColumn(int column) => Wrapping.Made(() => CadTableEditor.MinimumColumnWidth(Data, column));

        /// <summary>Gets the least height a row may have for what it holds.</summary>
        /// <param name="row">The row.</param>
        /// <returns>The height.</returns>
        [Obsolete("Use Rows[row].MinimumHeight.")]
        public virtual double MinimumRowHeight(int row) => LeastRow(row);

        /// <summary>Gets the least width a column may have for what it holds.</summary>
        /// <param name="col">The column.</param>
        /// <returns>The width.</returns>
        [Obsolete("Use Columns[col].MinimumWidth.")]
        public virtual double MinimumColumnWidth(int col) => LeastColumn(col);

        /// <summary>Gets the sum of the least heights of the rows.</summary>
        public virtual double MinimumTableHeight
        {
            get
            {
                double sum = 0.0;

                for (int r = 0; r < RowCount; r++)
                {
                    sum += LeastRow(r);
                }

                return sum;
            }
        }

        /// <summary>Gets the sum of the least widths of the columns.</summary>
        public virtual double MinimumTableWidth
        {
            get
            {
                double sum = 0.0;

                for (int c = 0; c < ColumnCount; c++)
                {
                    sum += LeastColumn(c);
                }

                return sum;
            }
        }

        // ---- Rows and columns in and out ----

        /// <summary>Puts rows in before a row; past the last row nothing is done, as AutoCAD 2021.</summary>
        /// <param name="row">The row, or <c>NumRows</c> to add at the end.</param>
        /// <param name="height">Their height.</param>
        /// <param name="rows">How many, one or more.</param>
        public virtual void InsertRows(int row, double height, int rows)
        {
            if (row > RowCount)
            {
                RequireWrite();
                return;
            }

            Shift(t => t.InsertRows(row, height, rows), true, row, rows);
        }

        /// <summary>Puts rows in before a row, looking as another.</summary>
        /// <param name="index">The row they go before.</param>
        /// <param name="inheritFrom">The row whose look they take.</param>
        /// <param name="numRows">How many.</param>
        public virtual void InsertRowsAndInherit(int index, int inheritFrom, int numRows) =>
            Shift(t => t.InsertRowsAndInherit(index, inheritFrom, numRows), true, index, numRows);

        /// <summary>Takes rows out; those past the end are none, and all of them are not taken.</summary>
        /// <param name="row">The first.</param>
        /// <param name="rows">How many.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput for no such row, no count, or every row.</exception>
        public virtual void DeleteRows(int row, int rows)
        {
            int taken = row >= 0 && row < RowCount ? Math.Min(rows, RowCount - row) : rows;
            Shift(t => t.DeleteRows(row, taken), true, row, -taken);
        }

        /// <summary>Puts columns in before a column; past the last column nothing is done.</summary>
        /// <param name="col">The column, or <c>NumColumns</c> to add at the end.</param>
        /// <param name="width">Their width.</param>
        /// <param name="columns">How many, one or more.</param>
        public virtual void InsertColumns(int col, double width, int columns)
        {
            if (col > ColumnCount)
            {
                RequireWrite();
                return;
            }

            Shift(t => t.InsertColumns(col, width, columns), false, col, columns);
        }

        /// <summary>Puts columns in before a column, looking as another.</summary>
        /// <param name="col">The column they go before.</param>
        /// <param name="inheritFrom">The column whose look and width they take.</param>
        /// <param name="numCols">How many.</param>
        public virtual void InsertColumnsAndInherit(int col, int inheritFrom, int numCols) =>
            Shift(t => t.InsertColumnsAndInherit(col, inheritFrom, numCols), false, col, numCols);

        /// <summary>Takes columns out; those past the end are none, and all of them are not taken.</summary>
        /// <param name="col">The first.</param>
        /// <param name="columns">How many.</param>
        public virtual void DeleteColumns(int col, int columns)
        {
            int taken = col >= 0 && col < ColumnCount ? Math.Min(columns, ColumnCount - col) : columns;
            Shift(t => t.DeleteColumns(col, taken), false, col, -taken);
        }

        /// <summary>Whether rows may be put in before a row.</summary>
        /// <param name="index">The row.</param>
        /// <returns>True where they may.</returns>
        [Obsolete("Use CellRange.CanInsertRow.")]
        public virtual bool CanInsertRow(int index) => Data.CanInsertRow(index);

        /// <summary>Whether columns may be put in before a column.</summary>
        /// <param name="index">The column.</param>
        /// <returns>True where they may.</returns>
        [Obsolete("Use CellRange.CanInsertColumn.")]
        public virtual bool CanInsertColumn(int index) => Data.CanInsertColumn(index);

        /// <summary>Whether rows may be taken out.</summary>
        /// <param name="index">The first.</param>
        /// <param name="nCount">How many.</param>
        /// <returns>True where they may.</returns>
        [Obsolete("Use CellRange.CanDeleteRows.")]
        public virtual bool CanDeleteRows(int index, int nCount) => Data.CanDeleteRows(index, nCount);

        /// <summary>Whether columns may be taken out.</summary>
        /// <param name="index">The first.</param>
        /// <param name="nCount">How many.</param>
        /// <returns>True where they may.</returns>
        [Obsolete("Use CellRange.CanDeleteColumns.")]
        public virtual bool CanDeleteColumns(int index, int nCount) => Data.CanDeleteColumns(index, nCount);

        // ---- Merging ----

        /// <summary>Merges the cells of a range into one; a range of one cell is left as it is.</summary>
        /// <param name="range">The range.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput for a range that is not of the table.</exception>
        public virtual void MergeCells(CellRange range)
        {
            ArgumentNullException.ThrowIfNull(range);

            if (range.IsSingleCell && In(range.TopRow, range.LeftColumn))
            {
                RequireWrite();
                return;
            }

            DxfCellRange cells = range.ToDxf();
            Edit(t => t.MergeCells(cells));
        }

        /// <summary>Takes apart the merged cells a range meets.</summary>
        /// <param name="range">The range.</param>
        public virtual void UnmergeCells(CellRange range)
        {
            ArgumentNullException.ThrowIfNull(range);
            DxfCellRange cells = range.ToDxf();
            Edit(t => t.UnmergeCells(cells));
        }

        /// <summary>Whether a cell is one of a merged block, and the block.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <param name="range">The block, or the cell alone.</param>
        /// <returns>True where it is merged.</returns>
        [Obsolete("Use Cells[row, col].IsMerged and GetMergeRange.")]
        public bool IsMergedCell(int row, int col, out CellRange range)
        {
            range = MergeRange(row, col);
            return range != null && !range.IsSingleCell;
        }

        internal CellRange MergeRange(int row, int column)
        {
            if (!In(row, column))
            {
                return null;
            }

            DxfCellRange found = Data.GetMergeRange(row, column);
            return CellRange.Create(this, found.TopRow, found.LeftColumn, found.BottomRow, found.RightColumn);
        }

        // ---- Hit test and places ----

        /// <summary>Finds the cell a point is seen on, looking along a vector.</summary>
        /// <param name="point">The point, in world coordinates.</param>
        /// <param name="viewVector">The way of looking.</param>
        /// <returns>The cell.</returns>
        /// <exception cref="InvalidOperationException">No cell is there, as AutoCAD 2021.</exception>
        public virtual TableHitTestInfo HitTest(Point3d point, Vector3d viewVector)
        {
            DxfTableHitTestInfo found = Data.HitTest(Wrapping.To(point), Wrapping.To(viewVector));
            return found.Type == DxfTableHitTestType.None
                ? throw new InvalidOperationException("No cell of the table is there.")
                : new TableHitTestInfo((TableHitTestType)(int)found.Type, found.Row, found.Column);
        }

        // The corners of a cell, or of the merged block it heads, as AutoCAD orders them: top left, top right, bottom left,
        // bottom right; the content's are those inside the margins.
        internal GeoPoint3[] CornersOf(int row, int column, bool outer) =>
            Wrapping.Made(() =>
            {
                DxfTable t = Data;
                IReadOnlyList<GeoPoint3> found = t.GetCellExtents(row, column, Shows(t, row, column, out _));
                var corners = new[] { found[0], found[1], found[3], found[2] };

                if (!outer)
                {
                    GeoVector3 across = (found[1] - found[0]).Normalize().Multiply(t.HorizontalCellMargin);
                    GeoVector3 down = (found[3] - found[0]).Normalize().Multiply(t.VerticalCellMargin);
                    corners[0] = corners[0].Add(across).Add(down);
                    corners[1] = corners[1].Add(across.Multiply(-1.0)).Add(down);
                    corners[2] = corners[2].Add(across).Add(down.Multiply(-1.0));
                    corners[3] = corners[3].Add(across.Multiply(-1.0)).Add(down.Multiply(-1.0));
                }

                return corners;
            });

        /// <summary>Gets the box of the table's cells.</summary>
        public override Extents3d GeometricExtents => Asked(FilledBox);

        private Extents3d FilledBox()
        {
            var box = new Extents3d();

            foreach (int row in new[] { 0, RowCount - 1 })
            {
                foreach (int column in new[] { 0, ColumnCount - 1 })
                {
                    foreach (GeoPoint3 corner in Wrapping.Made(() => Data.GetCellExtents(row, column, true)))
                    {
                        box.AddPoint(Wrapping.From(corner));
                    }
                }
            }

            return box;
        }

        /// <summary>Adds the corners of a cell: top left, top right, bottom left, bottom right.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <param name="isOuterCell">True for the cell, false for what is inside its margins.</param>
        /// <param name="pts">Where they are added.</param>
        [Obsolete("Use Cells[row, col].GetExtents.")]
        public virtual void GetCellExtents(int row, int col, bool isOuterCell, Point3dCollection pts)
        {
            ArgumentNullException.ThrowIfNull(pts);

            foreach (GeoPoint3 corner in CornersOf(row, col, isOuterCell))
            {
                pts.Add(Wrapping.From(corner));
            }
        }

        /// <summary>Gets where the content of a cell stands.</summary>
        /// <param name="row">The row.</param>
        /// <param name="col">The column.</param>
        /// <returns>The point, in world coordinates; the table's position for an empty cell or a hidden one.</returns>
        [Obsolete("Use Cells[row, col].AttachmentPoint.")]
        public virtual Point3d AttachmentPoint(int row, int col) => In(row, col) ? ContentPoint(row, col) : PlacedAt;

        // Where the content of a cell stands: by its alignment, inside the margins of the cell or the block it heads.
        internal Point3d ContentPoint(int row, int column)
        {
            DxfTable t = Data;

            if (!Shows(t, row, column, out _) || t.IsEmpty(row, column))
            {
                return PlacedAt;
            }

            GeoPoint3[] corners = CornersOf(row, column, false);
            int place = (int)AlignmentOf(t, row, column) - 1;
            GeoPoint3 across = corners[0].Add((corners[1] - corners[0]).Multiply(place % 3 / 2.0));
            return Wrapping.From(across.Add((corners[2] - corners[0]).Multiply(place / 3 / 2.0)));
        }

        // ---- The collections ----

        /// <summary>Gets all the cells.</summary>
        public CellRange Cells => new CellRange(this);

        /// <summary>Gets the rows.</summary>
        public RowsCollection Rows => new RowsCollection(this);

        /// <summary>Gets the columns.</summary>
        public ColumnsCollection Columns => new ColumnsCollection(this);

        /// <summary>Gets a walker of the cells, a merged block once.</summary>
        /// <returns>The walker.</returns>
        [Obsolete("Walk Cells.")]
        public virtual TableEnumerator GetEnumerator() => new TableEnumerator(Cells);

        IEnumerator IEnumerable.GetEnumerator() => new TableEnumerator(Cells);
    }
}
