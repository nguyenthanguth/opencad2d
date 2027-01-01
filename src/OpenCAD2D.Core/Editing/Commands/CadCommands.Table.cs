using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The Insert Table dialog of TABLE, as data its command and the window share: the window fills it and says what was
    /// pressed in <see cref="Action"/>; the command asks the insertion point (or the window) and makes the table. A test fills
    /// it with no window.
    /// </summary>
    public sealed class CadInsertTableRequest
    {
        /// <summary>Makes the request of a document, as TABLE opens its dialog: the current table style, and the columns and rows used last.</summary>
        /// <param name="document">The document.</param>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public CadInsertTableRequest(CadDocument document)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            TableStyle = CadTableStyleEditor.Current(document.Database);
        }

        /// <summary>Gets the document the table is made in.</summary>
        public CadDocument Document { get; }

        /// <summary>Gets or sets the table style the table is written in; Standard is made where the drawing has none.</summary>
        public string TableStyle { get; set; }

        /// <summary>Gets or sets whether the table is placed by a window (Specify window) rather than by its insertion point.</summary>
        public bool ByWindow { get; set; }

        /// <summary>Gets or sets the number of columns, 1 or more; 5 as AutoCAD's dialog opens.</summary>
        public int Columns { get; set; } = 5;

        /// <summary>Gets or sets the width of each column; 63.5 as AutoCAD's dialog opens.</summary>
        public double ColumnWidth { get; set; } = 63.5;

        /// <summary>Gets or sets the number of data rows, 1 or more, under the title and the header; 4 as the design opens it.</summary>
        public int DataRows { get; set; } = 4;

        /// <summary>Gets or sets the height of the title, header and data rows in lines of each row's text, 1 or more.</summary>
        public int RowHeightLines { get; set; } = 1;

        /// <summary>
        /// Gets or sets the name of the data link the table is made from ("From a data link"); empty for a table started from
        /// nothing. The table then has the rows and columns of the link's data, and <see cref="Columns"/> and <see cref="DataRows"/> are not read.
        /// </summary>
        public string DataLink { get; set; } = string.Empty;

        /// <summary>Gets or sets whether the table is made from the data of the drawing's objects ("From object data in the drawing (Data Extraction)"): the Data Extraction wizard follows.</summary>
        public bool FromDataExtraction { get; set; }

        /// <summary>Gets or sets what was pressed: OK, or Cancel.</summary>
        public CadDialogAction Action { get; set; }
    }

    /// <summary>
    /// TABLE (TB) and -TABLE, TABLESTYLE (TS) and TABLEDIT, as AutoCAD 2021's: a table made from the Insert Table dialog or the
    /// command line, then its first cell opened for typing; a cell of a table picked and typed in, Tab, Shift+Tab and Enter
    /// moving on to the next, the one before and the one below. Each table made and each cell written is one undo step.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>AutoCAD 2021's upper limit on columns and data rows in TABLE / -TABLE.</summary>
        internal const int MaxTableCount = 32767;

        private static void AddTablesTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("TABLE", Table));
            registry.Add(new CadCommand("-TABLE", TableTyped));
            registry.Add(new CadCommand("TABLESTYLE", TableStyleDialog));
            registry.Add(new CadCommand("TABLEDIT", TableEdit));
        }

        /// <summary>
        /// Whether the drawing cannot hold a table, a drawing of R12 having no dictionary for its table style, said at once instead
        /// of after the columns, the rows and the point. AutoCAD 2021 opens such a drawing as a current one and makes the table;
        /// a drawing here stays of its version, which has no place for one.
        /// </summary>
        private static bool TableRefused(CadCommandContext c)
        {
            string version = c.Database.Version;

            if (version == null || string.CompareOrdinal(version, "AC1012") >= 0)
            {
                return false;
            }

            c.Write(CadTexts.Get("cmd.table.a-drawing-of-r12-holds-no"));
            return true;
        }

        private static IEnumerable<CadPrompt> Table(CadCommandContext c)
        {
            if (TableRefused(c))
            {
                yield break;
            }

            var request = new CadInsertTableRequest(c.Document)
            {
                Columns = (int)c.Remembered("table.columns", 5),
                ColumnWidth = c.Remembered("table.width", 63.5),
                DataRows = (int)c.Remembered("table.rows", 4),
                RowHeightLines = (int)c.Remembered("table.lines", 1),
                Action = CadDialogAction.Cancel,
            };

            if (!c.Session.Request("TABLE", c.Document, request))
            {
                foreach (CadPrompt prompt in TableTyped(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            if (request.Action != CadDialogAction.Ok)
            {
                yield break;
            }

            if (request.FromDataExtraction)
            {
                foreach (CadPrompt prompt in DataExtraction(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            if (!string.IsNullOrEmpty(request.DataLink))
            {
                foreach (CadPrompt prompt in TableFromDataLink(c, request.TableStyle, request.DataLink))
                {
                    yield return prompt;
                }

                yield break;
            }

            if (
                request.Columns < 1
                || request.DataRows < 1
                || request.RowHeightLines < 1
                || !(request.ColumnWidth > 0.0)
                || double.IsInfinity(request.ColumnWidth)
            )
            {
                c.Write(CadTexts.Get("cmd.table.a-table-needs-a-column-and"));
                yield break;
            }

            if (request.Columns > MaxTableCount || request.DataRows > MaxTableCount)
            {
                c.Write(CadTexts.Get("cmd.table.requires-an-integer-between-1-and"));
                yield break;
            }

            c.Remember("table.columns", request.Columns);
            c.Remember("table.width", request.ColumnWidth);
            c.Remember("table.rows", request.DataRows);
            c.Remember("table.lines", request.RowHeightLines);
            GeoPoint2 corner;
            GeoPoint2? opposite = null;
            double elevation;

            if (request.ByWindow)
            {
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-first-corner"));

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                corner = c.Input.Point;
                elevation = PointElevation(c);
                GeoPoint2 first = corner;
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.table.specify-second-corner"), corner)
                    .Previewing(
                        CadPreview.MakingOne(c, input =>
                            TableOutline(
                                c,
                                request.TableStyle,
                                first,
                                input.Point,
                                request.Columns,
                                request.ColumnWidth,
                                request.DataRows,
                                request.RowHeightLines
                            )
                        )
                    );

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                opposite = c.Input.Point;
            }
            else
            {
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.common.specify-insertion-point"))
                    .Previewing(
                        CadPreview.MakingOne(c, input =>
                            TableOutline(
                                c,
                                request.TableStyle,
                                input.Point,
                                null,
                                request.Columns,
                                request.ColumnWidth,
                                request.DataRows,
                                request.RowHeightLines
                            )
                        )
                    );

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                corner = c.Input.Point;
                elevation = PointElevation(c);
            }

            string handle = MakeTable(
                c,
                request.TableStyle,
                corner,
                opposite,
                request.Columns,
                request.ColumnWidth,
                request.DataRows,
                request.RowHeightLines,
                elevation,
                makeStyleCurrent: true
            );

            if (handle == null)
            {
                yield break;
            }

            // The first cell is opened for typing, as AutoCAD's TABLE opens the title.
            foreach (CadPrompt prompt in EditCells(c, handle, 0, 0))
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// -TABLE: the columns and the data rows, then the insertion point, its Style, Width and Height changed first where asked,
        /// as AutoCAD's command line asks them.
        /// </summary>
        private static IEnumerable<CadPrompt> TableTyped(CadCommandContext c)
        {
            if (TableRefused(c))
            {
                yield break;
            }

            string style = CadTableStyleEditor.Current(c.Database);
            double width = c.Remembered("table.width", 63.5);
            int lines = (int)c.Remembered("table.lines", 1);
            c.Write(CadTexts.Plural("cmd.table.current-table-style-cell-width-cell", lines, style, Length(c, width)));
            int columns = (int)c.Remembered("table.columns", 5);
            bool autoColumns = false;

            while (true)
            {
                yield return CadPrompt
                    .ForInteger(
                        CadTexts.Get("cmd.table.enter-number-of-columns"),
                        new[] { "Auto", "from Style", "data Link" },
                        columns.ToString(CultureInfo.InvariantCulture)
                    )
                    .Refusing(CadTexts.Get("error.table.requires-a-positive-nonzero-integer-or"));

                if (c.Input.Is("Auto"))
                {
                    autoColumns = true;
                    break;
                }

                if (c.Input.Is("from Style"))
                {
                    c.Write(CadTexts.Get("cmd.table.there-are-no-table-styles-containing"));
                    yield break;
                }

                if (c.Input.Is("data Link"))
                {
                    if (CadDataLinks.List(c.Document).Count == 0)
                    {
                        c.Write(CadTexts.Get("cmd.table.no-data-links-exist-in-the"));
                        c.Write(CadTexts.Get("cmd.table.to-create-a-data-link-use"));
                        yield break;
                    }

                    while (true)
                    {
                        yield return CadPrompt.ForKeywordOrText(
                            CadTexts.Get("cmd.table.enter-the-name-of-a-data"),
                            new[] { "?" },
                            null
                        );

                        if (c.Input.Is("?"))
                        {
                            c.Write(CadTexts.Get("cmd.table.data-link-name"));
                            c.Write("---------------");

                            foreach (CadDataLinkInfo info in CadDataLinks.List(c.Document))
                            {
                                c.Write(info.Name);
                            }

                            continue;
                        }

                        string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

                        if (typed.Length == 0)
                        {
                            yield break;
                        }

                        if (CadDataLinks.Find(c.Document, typed) == null)
                        {
                            c.Write(CadTexts.Get("cmd.table.data-link-not-found"));
                            continue;
                        }

                        foreach (CadPrompt prompt in TableFromDataLink(c, style, typed))
                        {
                            yield return prompt;
                        }

                        yield break;
                    }
                }

                if (c.Input.Kind == CadInputKind.Number)
                {
                    int picked = (int)c.Input.Number;

                    if (picked < 1)
                    {
                        c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                        continue;
                    }

                    if (picked > MaxTableCount)
                    {
                        c.Write(CadTexts.Get("cmd.table.requires-an-integer-between-1-and-2"));
                        continue;
                    }

                    columns = picked;
                    break;
                }

                if (c.Input.IsNone)
                {
                    break;
                }

                yield break;
            }

            int rows = (int)c.Remembered("table.rows", 1);
            bool autoRows = false;

            while (true)
            {
                yield return CadPrompt
                    .ForInteger(
                        CadTexts.Get("cmd.table.enter-number-of-rows"),
                        new[] { "Auto" },
                        rows.ToString(CultureInfo.InvariantCulture)
                    )
                    .Refusing(CadTexts.Get("error.table.requires-a-positive-nonzero-integer-or"));

                if (c.Input.Is("Auto"))
                {
                    autoRows = true;
                    break;
                }

                if (c.Input.Kind == CadInputKind.Number)
                {
                    int picked = (int)c.Input.Number;

                    if (picked < 1)
                    {
                        c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                        continue;
                    }

                    if (picked > MaxTableCount)
                    {
                        c.Write(CadTexts.Get("cmd.table.requires-an-integer-between-1-and-2"));
                        continue;
                    }

                    rows = picked;
                    break;
                }

                if (c.Input.IsNone)
                {
                    break;
                }

                yield break;
            }

            bool windowPick = autoColumns || autoRows;
            string pointMessage = windowPick
                ? CadTexts.Get("cmd.common.specify-first-corner")
                : CadTexts.Get("cmd.common.specify-insertion-point");
            string[] pointKeywords =
                autoColumns && autoRows ? null
                : autoColumns ? new[] { "Style", "Width" }
                : autoRows ? new[] { "Style", "Height" }
                : new[] { "Style", "Width", "Height" };

            while (true)
            {
                CadPrompt pointPrompt = CadPrompt.ForPoint(pointMessage, null, pointKeywords).RefusingEmpty();

                if (!windowPick)
                {
                    pointPrompt = pointPrompt.Previewing(
                        CadPreview.MakingOne(c, input =>
                            TableOutline(c, style, input.Point, null, columns, width, rows, lines)
                        )
                    );
                }

                yield return pointPrompt;

                if (c.Input.Is("Style"))
                {
                    yield return CadPrompt.ForString(CadTexts.Get("cmd.table.enter-table-style-name"), style);
                    string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

                    if (typed.Length > 0)
                    {
                        DxfTableStyle found = CadTableStyleEditor.Find(c.Database, typed);

                        if (found == null)
                        {
                            c.Write(CadTexts.Get("cmd.table.invalid-table-style-name"));
                        }
                        else
                        {
                            style = found.Name;
                        }
                    }

                    continue;
                }

                if (c.Input.Is("Width"))
                {
                    do
                    {
                        yield return CadPrompt
                            .ForDistance(CadTexts.Get("cmd.table.enter-cell-width"), null, null, Length(c, width))
                            .Refusing(CadTexts.Get("cmd.common.requires-distance-or-two-points"));
                    } while (NotPositive(c));

                    if (c.Input.Kind == CadInputKind.Number)
                    {
                        width = c.Input.Number;
                    }

                    continue;
                }

                if (c.Input.Is("Height"))
                {
                    while (true)
                    {
                        yield return CadPrompt
                            .ForInteger(
                                CadTexts.Get("cmd.table.enter-minimum-cell-height"),
                                null,
                                lines == 1 ? "1 line" : lines.ToString(CultureInfo.InvariantCulture) + " lines"
                            )
                            .Refusing(CadTexts.Get("error.table.requires-a-positive-nonzero-integer"));

                        if (c.Input.Kind == CadInputKind.Number)
                        {
                            if (c.Input.Number < 1.0)
                            {
                                c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                                continue;
                            }

                            lines = (int)c.Input.Number;
                        }

                        break;
                    }

                    continue;
                }

                break;
            }

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 firstCorner = c.Input.Point;

            if (windowPick)
            {
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.table.specify-second-corner"), firstCorner);

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 secondCorner = c.Input.Point;
                double winW = Math.Abs(secondCorner.X - firstCorner.X);
                double winH = Math.Abs(secondCorner.Y - firstCorner.Y);
                var topLeft = new GeoPoint2(
                    Math.Min(firstCorner.X, secondCorner.X),
                    Math.Max(firstCorner.Y, secondCorner.Y)
                );
                DxfTableStyle styleRecord = TableStyleFor(c, style);
                int madeColumns = autoColumns
                    ? Math.Max(1, Math.Min(MaxTableCount, (int)Math.Floor(winW / width)))
                    : columns;
                double cellWidth = autoColumns
                    ? width
                    : Math.Max(winW / madeColumns, MinTableColumnWidth(styleRecord, madeColumns));

                if (!autoColumns)
                {
                    c.Remember("table.columns", columns);
                }

                c.Remember("table.width", width);

                if (!autoRows)
                {
                    c.Remember("table.rows", rows);
                }

                c.Remember("table.lines", lines);

                if (autoRows)
                {
                    double titleH = TableRowHeight(styleRecord, DxfRowType.TitleRow, lines);
                    double headerH = TableRowHeight(styleRecord, DxfRowType.HeaderRow, lines);
                    double dataH = TableRowHeight(styleRecord, DxfRowType.DataRow, lines);
                    double remaining = winH - titleH - headerH;
                    int madeRows =
                        dataH > 1E-9 && remaining > 0.0
                            ? Math.Max(1, Math.Min(MaxTableCount, (int)Math.Floor(remaining / dataH)))
                            : 1;
                    MakeTable(c, style, topLeft, null, madeColumns, cellWidth, madeRows, lines, PointElevation(c));
                }
                else
                {
                    var fitted = new GeoPoint2(topLeft.X + madeColumns * cellWidth, topLeft.Y - winH);
                    MakeTable(c, style, topLeft, fitted, madeColumns, cellWidth, rows, 1, PointElevation(c));
                }

                yield break;
            }

            c.Remember("table.columns", columns);
            c.Remember("table.width", width);
            c.Remember("table.rows", rows);
            c.Remember("table.lines", lines);
            MakeTable(c, style, firstCorner, null, columns, width, rows, lines, PointElevation(c));
        }

        private static IEnumerable<CadPrompt> TableStyleDialog(CadCommandContext c)
        {
            if (!c.Session.Request("TABLESTYLE", c.Document))
            {
                c.Write(
                    CadTexts.Format(
                        "cmd.table.current-table-style-the-table-style",
                        CadTableStyleEditor.Current(c.Database)
                    )
                );
            }

            yield break;
        }

        /// <summary>TABLEDIT: a cell picked, then typed in as <see cref="EditCells"/> does.</summary>
        private static IEnumerable<CadPrompt> TableEdit(CadCommandContext c)
        {
            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.table.pick-a-table-cell"));

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            if (!CadTableEditor.TryCellAt(c.Space, c.Input.Point, out string handle, out int row, out int column))
            {
                yield break;
            }

            // AutoCAD 2021 returns silently to Command: when TABLEDIT picks a table on a locked layer.
            if (c.Document.FindEntity(handle) is DxfTable picked && CadLayerEditor.IsLocked(c.Database, picked.Layer))
            {
                yield break;
            }

            foreach (CadPrompt prompt in EditCells(c, handle, row, column))
            {
                yield return prompt;
            }
        }

        private static DxfTableStyle TableStyleFor(CadCommandContext c, string styleName) =>
            CadTableStyleEditor.Find(c.Database, styleName)
            ?? CadTableStyleEditor.Find(c.Database, "Standard")
            ?? CadTableStyleEditor.StandardApart(c.Database);

        private static double TableRowHeight(DxfTableStyle style, DxfRowType kind, int lines) =>
            lines * style.TextHeight(kind) * 4.0 / 3.0 + 2.0 * style.VerticalCellMargin;

        /// <summary>
        /// AutoCAD 2021's minimum column width in a window-fitted table: for one column (unmerged title), the title text
        /// height plus both horizontal margins; for two or more columns, the header text height plus both horizontal margins.
        /// </summary>
        private static double MinTableColumnWidth(DxfTableStyle style, int columns) =>
            style.TextHeight(columns == 1 ? DxfRowType.TitleRow : DxfRowType.HeaderRow)
            + 2.0 * style.HorizontalCellMargin;

        /// <summary>
        /// Lays out a new table as <see cref="MakeTable"/> makes it: its top left corner, the width of its columns and the height
        /// of each row, a title, a header and the data rows; filling a window, the columns share its width (clamped to
        /// <see cref="MinTableColumnWidth"/>) and any spare height above the minimum is added equally to every row, while windows
        /// at or below the minimum height (including zero height) keep each row at its minimum height.
        /// False where it has no positive width or row height.
        /// </summary>
        private static bool TableLayout(
            DxfTableStyle style,
            GeoPoint2 corner,
            GeoPoint2? opposite,
            int columns,
            double columnWidth,
            int dataRows,
            int lines,
            out GeoPoint2 top,
            out double width,
            out double[] heights
        )
        {
            if (columns < 1 || columns > MaxTableCount || dataRows < 1 || dataRows > MaxTableCount)
            {
                top = corner;
                width = 0.0;
                heights = Array.Empty<double>();
                return false;
            }

            int rows = dataRows + 2;
            heights = new double[rows];
            heights[0] = TableRowHeight(style, DxfRowType.TitleRow, lines);
            heights[1] = TableRowHeight(style, DxfRowType.HeaderRow, lines);

            for (int r = 2; r < rows; r++)
            {
                heights[r] = TableRowHeight(style, DxfRowType.DataRow, lines);
            }

            width = columnWidth;
            top = corner;

            if (opposite.HasValue)
            {
                GeoPoint2 far = opposite.Value;
                width = Math.Max(Math.Abs(far.X - corner.X) / columns, MinTableColumnWidth(style, columns));
                double total = 0.0;

                foreach (double h in heights)
                {
                    total += h;
                }

                double windowHeight = Math.Abs(far.Y - corner.Y);

                if (windowHeight > total)
                {
                    // AutoCAD 2021 shares spare window height equally across all rows; windows at or below
                    // the minimum height (including zero height) keep each row at its minimum height.
                    double extra = (windowHeight - total) / rows;

                    for (int r = 0; r < rows; r++)
                    {
                        heights[r] += extra;
                    }
                }

                top = new GeoPoint2(Math.Min(corner.X, far.X), Math.Max(corner.Y, far.Y));
            }

            return width > 0.0 && !Array.Exists(heights, h => !(h > 0.0));
        }

        /// <summary>
        /// The outline TABLE previews at the cursor, as AutoCAD 2021 drags the table: the closed polyline round the table laid
        /// out as <see cref="MakeTable"/> lays it out, in the style given or Standard (as Standard would be made, where the
        /// drawing has none yet). Five columns 63.5 wide make it 317.5 wide.
        /// Null where the table has no size.
        /// </summary>
        private static DxfPolyline TableOutline(
            CadCommandContext c,
            string styleName,
            GeoPoint2 corner,
            GeoPoint2? opposite,
            int columns,
            double columnWidth,
            int dataRows,
            int lines
        )
        {
            DxfTableStyle style = TableStyleFor(c, styleName);

            if (
                !TableLayout(
                    style,
                    corner,
                    opposite,
                    columns,
                    columnWidth,
                    dataRows,
                    lines,
                    out GeoPoint2 top,
                    out double width,
                    out double[] heights
                )
            )
            {
                return null;
            }

            double right = top.X + width * columns;
            double bottom = top.Y - heights.Sum();
            var outline = new DxfPolyline();
            GeoPoint2[] corners =
            {
                top,
                new GeoPoint2(right, top.Y),
                new GeoPoint2(right, bottom),
                new GeoPoint2(top.X, bottom),
            };

            for (int i = 0; i < corners.Length; i++)
            {
                outline.AddVertexAt(i, corners[i], 0.0, 0.0, 0.0);
            }

            outline.Closed = true;
            return Current(c, outline);
        }

        /// <summary>
        /// Builds and appends a table in <paramref name="space"/> using <see cref="TableLayout"/>, ensuring the drawing has a
        /// Standard table style, setting the title and header row heights and redrawing the table block. Used by both
        /// <c>TABLE</c>/<c>-TABLE</c> (<see cref="MakeTable"/>) and <see cref="CadMake"/> <c>add_table</c>.
        /// </summary>
        internal static DxfTable BuildTable(
            CadEditScope scope,
            CadSpace space,
            string styleName,
            GeoPoint2 corner,
            GeoPoint2? opposite,
            int columns,
            double columnWidth,
            int dataRows,
            int lines,
            double elevation = 0.0
        )
        {
            CadTableStyleEditor.EnsureStandard(scope.Database);
            DxfTableStyle style = CadTableStyleEditor.Find(scope.Database, styleName)
                ?? CadTableStyleEditor.Find(scope.Database, "Standard");

            if (
                !TableLayout(
                    style,
                    corner,
                    opposite,
                    columns,
                    columnWidth,
                    dataRows,
                    lines,
                    out GeoPoint2 top,
                    out double width,
                    out double[] heights
                )
            )
            {
                throw new InvalidOperationException(CadTexts.Get("cmd.table.the-window-has-no-width-or"));
            }

            int rows = dataRows + 2;

            var table = new DxfTable(P3(top, elevation), rows, columns, heights[2], width);
            CurrentIn(scope.Database, table);
            scope.Append(space, table);
            table.TableStyle = style;

            for (int r = 0; r < 2; r++)
            {
                table.SetRowHeight(r, heights[r]);
            }

            CadTableEditor.Redraw(table, scope.Document);
            return table;
        }

        /// <summary>
        /// Makes a table at a corner, or filling a window, of the style given: a title, a header and the data rows, each
        /// taking the lines given (each line 4/3 of its row's text height and the margins above and below, as AutoCAD 2021
        /// lays out a new table); one undo step. When <paramref name="makeStyleCurrent"/> is true (used by the <c>TABLE</c>
        /// dialog), makes the chosen style current (<c>CTABLESTYLE</c>) in the same undo step where the drawing can hold it;
        /// <c>-TABLE</c> leaves <c>CTABLESTYLE</c> unchanged. Gives the table's handle, or null where it was not made.
        /// </summary>
        private static string MakeTable(
            CadCommandContext c,
            string styleName,
            GeoPoint2 corner,
            GeoPoint2? opposite,
            int columns,
            double columnWidth,
            int dataRows,
            int lines,
            double elevation,
            bool makeStyleCurrent = false
        )
        {
            c.Document.EnsureNamedObjectsDictionary();
            c.OpenUndoStep();
            string handle = null;
            CadEditResult result = c.Apply(null, s =>
            {
                DxfTable table = BuildTable(
                    s,
                    c.Space,
                    styleName,
                    corner,
                    opposite,
                    columns,
                    columnWidth,
                    dataRows,
                    lines,
                    elevation
                );
                handle = table.Handle;

                // A table stands along the X axis of the UCS, as AutoCAD 2021's.
                if (IsTurned(c.Session.Ucs))
                {
                    table.TransformBy(
                        GeoTransform3.RotationAxis(table.Position, GeoVector3.ZAxis, c.Session.Ucs.Angle)
                    );
                    CadTableEditor.Redraw(table, s.Document);
                }

                if (makeStyleCurrent)
                {
                    string previousStyle = CadTableStyleEditor.Current(s.Database);

                    if (!string.Equals(previousStyle, styleName, StringComparison.OrdinalIgnoreCase))
                    {
                        // Make the chosen style current inside the same undo step where the drawing can hold CTABLESTYLE,
                        // recording the setting change so listeners see it; a drawing with no DICTIONARYVAR keeps its own
                        // style without rolling back the new table.
                        DxfTableStyle chosen = CadTableStyleEditor.Find(s.Database, styleName);

                        if (chosen != null)
                        {
                            try
                            {
                                s.Database.Tablestyle = chosen.Name;
                                s.Record(
                                    new CadEditRecord(
                                        CadEditRecordKind.SettingChanged,
                                        null,
                                        "CTABLESTYLE",
                                        previousStyle,
                                        chosen.Name
                                    )
                                );
                            }
                            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
                            {
                                // Drawing cannot store CTABLESTYLE; keep the table.
                            }
                        }
                    }
                }
            });

            c.CloseUndoStep();
            return result.Succeeded ? handle : null;
        }

        /// <summary>
        /// Opens cells of a table for typing one after another, as AutoCAD's editor of a cell does: each in the MTEXT editor over
        /// its cell, its words written as one undo step, then the next cell along (Tab), the one before (Shift+Tab) or the one
        /// below (Enter), a block of merged cells as its top left cell; Tab in the last cell adds a row under it, of the cell
        /// styles and height of the last row, and goes to its first cell. The editing ends at Esc, a click away, or Enter or
        /// Shift+Tab past the table's end. The prompt carries a preview of the table's rows for the words typed
        /// (<see cref="CadInPlaceEdit.TableLive"/>), which grows and shrinks the cell's row as the lines come and go; the
        /// words are written once, when the editor closes.
        /// </summary>
        internal static IEnumerable<CadPrompt> EditCells(CadCommandContext c, string handle, int row, int column)
        {
            while (true)
            {
                if (
                    !(c.Document.FindEntity(handle) is DxfTable table)
                    || row < 0
                    || column < 0
                    || row >= table.NumRows
                    || column >= table.NumColumns
                )
                {
                    yield break;
                }

                DxfCellRange block = table.GetMergeRange(row, column);
                row = block.TopRow;
                column = block.LeftColumn;

                // A cell locked in its content is not opened for typing (on pick or after Tab / Shift+Tab / Enter).
                if (
                    CadTableEditor.LockedIn(table, new DxfCellRange(row, column, row, column), true, false)
                    is CadEditResult lockedResult
                )
                {
                    c.Write(lockedResult.Message);
                    yield break;
                }

                CadInPlaceEdit edit = CellEdit(table, row, column);
                edit.TableLive = new CadTableLive(c.Document, handle, row, column);
                yield return CadPrompt.ForInPlaceEdit(
                    CadTexts.Format("cmd.table.edit-table-cell", CadTableEditor.CellName(row, column)),
                    edit
                );

                // The words of a cell taken out, and the editor closed, empty the cell: only Esc leaves it as it was.
                bool emptied = c.Input.IsNone && edit.Cleared && edit.Value.Length > 0;

                if (c.Input.Kind == CadInputKind.Text || emptied)
                {
                    c.OpenUndoStep();
                    CadEditResult result = CadTableEditor.SetText(
                        c.Document,
                        handle,
                        row,
                        column,
                        emptied ? string.Empty : c.Input.Text
                    );
                    c.CloseUndoStep();

                    if (!result.Succeeded)
                    {
                        c.Write(result.Message);
                        yield break;
                    }
                }
                else if (!c.Input.IsNone)
                {
                    yield break;
                }

                if (edit.Move == CadTableCellMove.None || !(c.Document.FindEntity(handle) is DxfTable moved))
                {
                    yield break;
                }

                if (!NextCell(moved, edit.Move, ref row, ref column))
                {
                    if (edit.Move != CadTableCellMove.Next)
                    {
                        yield break;
                    }

                    // Tab in the last cell adds a row under the last, of its cell styles and height, and goes to its first
                    // cell, as AutoCAD's table editor does.
                    int last = moved.NumRows - 1;
                    c.OpenUndoStep();
                    CadEditResult added = CadTableEditor.InsertRow(c.Document, handle, last, true);
                    c.CloseUndoStep();

                    if (!added.Succeeded)
                    {
                        c.Write(added.Message);
                        yield break;
                    }

                    row = last + 1;
                    column = 0;
                }
            }
        }

        /// <summary>The cell a move goes to from a cell, past the cells a block of merged cells hides; false past the table's end.</summary>
        private static bool NextCell(DxfTable table, CadTableCellMove move, ref int row, ref int column)
        {
            DxfCellRange from = table.GetMergeRange(row, column);
            int r = row,
                c = column;

            while (true)
            {
                switch (move)
                {
                    case CadTableCellMove.Next:
                        c++;

                        if (c >= table.NumColumns)
                        {
                            c = 0;
                            r++;
                        }

                        break;
                    case CadTableCellMove.Previous:
                        c--;

                        if (c < 0)
                        {
                            c = table.NumColumns - 1;
                            r--;
                        }

                        break;
                    default:
                        r = Math.Max(r, from.BottomRow) + 1;
                        break;
                }

                if (r < 0 || r >= table.NumRows)
                {
                    return false;
                }

                DxfCellRange block = table.GetMergeRange(r, c);

                if (block.TopRow == from.TopRow && block.LeftColumn == from.LeftColumn)
                {
                    continue;
                }

                // A cell a block hides is passed over to the block's top left, where Tab reaches it.
                if (move != CadTableCellMove.Down && (block.TopRow != r || block.LeftColumn != c))
                {
                    continue;
                }

                row = block.TopRow;
                column = block.LeftColumn;
                return true;
            }
        }

        /// <summary>
        /// The text of a cell as the MTEXT editor opens it: at its attachment point, as wide as the cell less its margins, in the
        /// height, style and alignment the cell shows, its own else its table style's.
        /// </summary>
        internal static CadInPlaceEdit CellEdit(DxfTable table, int row, int column)
        {
            DxfRowType kind = table.RowType(row);
            var style = table.TableStyle as DxfTableStyle;
            double height = table.TextHeight(row, column)
                ?? (
                    style != null ? style.TextHeight(kind)
                    : kind == DxfRowType.TitleRow ? 6.0
                    : 4.5
                );
            DxfCellAlignment alignment = table.Alignment(row, column)
                ?? (
                    style != null ? style.Alignment(kind)
                    : kind == DxfRowType.DataRow ? DxfCellAlignment.TopCenter
                    : DxfCellAlignment.MiddleCenter
                );
            string styleName = table.TextStyle(row, column)?.Name ?? style?.TextStyleName(kind) ?? "Standard";
            IReadOnlyList<GeoPoint3> corners = table.GetCellExtents(row, column, true);
            double width = corners[0].DistanceTo(corners[1]);
            double tall = corners[0].DistanceTo(corners[3]);
            GeoVector3 dir = table.Direction;
            double dirLen = Math.Sqrt(dir.X * dir.X + dir.Y * dir.Y);
            GeoVector3 fallbackAlong =
                dirLen > 1E-12 ? new GeoVector3(dir.X / dirLen, dir.Y / dirLen, 0.0) : new GeoVector3(1.0, 0.0, 0.0);
            GeoVector3 along = width > 1E-12 ? corners[0].GetVectorTo(corners[1]).Divide(width) : fallbackAlong;
            GeoVector3 down =
                tall > 1E-12 ? corners[0].GetVectorTo(corners[3]).Divide(tall) : new GeoVector3(along.Y, -along.X, 0.0);
            table.CellMargins(row, column, out double h, out double v);
            int across = ((int)alignment - 1) % 3;
            int upDown = ((int)alignment - 1) / 3;
            double x =
                across == 0 ? h
                : across == 1 ? width / 2.0
                : width - h;
            double y =
                upDown == 0 ? v
                : upDown == 1 ? tall / 2.0
                : tall - v;
            GeoPoint3 at = corners[0].Add(along.Multiply(x)).Add(down.Multiply(y));
            return new CadInPlaceEdit(
                CadInPlaceKind.MText,
                table.Handle,
                table.TextStringForEditing(row, column),
                new GeoPoint2(at.X, at.Y),
                height,
                Math.Atan2(along.Y, along.X),
                Math.Max(0.0, width - 2.0 * h),
                styleName,
                (int)alignment
            )
            {
                TableRow = row,
                TableColumn = column,
            };
        }
    }
}
