using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The Insert group of the Table Cell tab (a block, a field, a formula) and Data Format, and the working out of the
    /// formulas and fields of a table's cells. The formulas are those of <see cref="CadTableFormula"/>, written as AutoCAD's
    /// <c>SetFormula</c> writes them (a field of the evaluator AcExpr) and worked out again after every edit of the table.
    /// </summary>
    public static partial class CadTableEditor
    {
        /// <summary>
        /// Puts a block into a cell, as the Insert a Block in a Table Cell dialog does: the cell a block cell of the block, fitted
        /// to the cell (AutoFit) or at the scale given, turned, and its content aligned as given, one undo step. A block cell
        /// given another block keeps its scale and turn unless the dialog asks again.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="handle">The table's handle.</param>
        /// <param name="row">The row, from nought.</param>
        /// <param name="column">The column, from nought.</param>
        /// <param name="blockName">The name of a block of the drawing.</param>
        /// <param name="scale">The scale, above nought; not used where the block is fitted.</param>
        /// <param name="autoFit">Whether the block is fitted to the cell.</param>
        /// <param name="rotation">The turn, in degrees.</param>
        /// <param name="alignment">Where the block stands in the cell; null to keep what the cell has.</param>
        /// <returns>What came of it; refused where the block is none of the drawing's, or a drawing before R2007 holds no block cell, or the cell is locked.</returns>
        public static CadEditResult InsertBlock(
            CadDocument document,
            string handle,
            int row,
            int column,
            string blockName,
            double scale,
            bool autoFit,
            double rotation,
            DxfCellAlignment? alignment
        )
        {
            if (blockName == null)
            {
                throw new ArgumentNullException(nameof(blockName));
            }

            DxfTable table = Find(document, handle, out CadEditResult refused);

            if (table == null)
            {
                return refused;
            }

            if (!InTable(table, row, column))
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.table-editor.the-table-has-no-cell", CellName(row, column))
                );
            }

            DxfDatabase database = document.Database;
            DxfBlockTableRecord block = database.BlockTable.Has(blockName) ? database.BlockTable[blockName] : null;

            if (block == null || block.IsLayout || block.IsAnonymous)
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.table-editor.the-drawing-has-no-block-to", blockName)
                );
            }

            if (!database.File.Supports(1021))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.table-editor.a-drawing-before-r2007-holds-no-2"));
            }

            if (!autoFit && !(scale > 0.0 && !double.IsInfinity(scale)))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.table-editor.a-block-is-put-in-a"));
            }

            if (!Guard.IsFinite(rotation))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.table-editor.a-blocks-rotation-must-be-a"));
            }

            var one = new DxfCellRange(row, column, row, column);
            refused = LockedIn(table, one, true, false);

            if (refused != null)
            {
                return refused;
            }

            return Edit(document, handle, "Insert block", CellName(row, column), blockName, t => // not translated: the name of an edit, read by programs
            {
                t.SetBlockTableRecord(row, column, block, autoFit);

                if (!autoFit)
                {
                    t.SetBlockScale(row, column, scale);
                }

                t.SetBlockRotation(row, column, rotation * (Math.PI / 180.0));

                if (alignment.HasValue)
                {
                    t.SetAlignment(row, column, alignment.Value);
                }
            });
        }

        /// <summary>
        /// Puts a field into a cell, as Insert Field does with the Field dialog's code: the cell shows the words the field comes
        /// to, and keeps the field to evaluate again, one undo step.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="handle">The table's handle.</param>
        /// <param name="row">The row, from nought.</param>
        /// <param name="column">The column, from nought.</param>
        /// <param name="fieldCode">The field in its markers, as the Field dialog gives it: <c>%&lt;\AcVar Login&gt;%</c>.</param>
        /// <returns>What came of it; refused where the code is no field, the cell is a block cell or locked, or the drawing is one before R2004.</returns>
        public static CadEditResult InsertField(
            CadDocument document,
            string handle,
            int row,
            int column,
            string fieldCode
        ) => InsertField(document, handle, row, column, fieldCode, null);

        /// <summary>
        /// <see cref="InsertField(CadDocument, string, int, int, string)"/> for a command's session: the new field reads a system
        /// variable through <paramref name="variable"/> (<c>CDATE</c> in <c>%&lt;\AcDiesel $(getvar,cdate)&gt;%</c>) as the session holds it.
        /// </summary>
        internal static CadEditResult InsertField(
            CadDocument document,
            string handle,
            int row,
            int column,
            string fieldCode,
            Func<string, string> variable
        )
        {
            if (fieldCode == null)
            {
                throw new ArgumentNullException(nameof(fieldCode));
            }

            DxfTable table = Find(document, handle, out CadEditResult refused);

            if (table == null)
            {
                return refused;
            }

            if (!InTable(table, row, column))
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.table-editor.the-table-has-no-cell", CellName(row, column))
                );
            }

            refused = FieldRefusal(document, table, row, column);

            if (refused != null)
            {
                return refused;
            }

            DxfFieldDraft draft = CadFields.Parse(fieldCode);

            if (draft == null || draft.Children.Count != 1)
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.table-editor.the-words-are-not-one-field", fieldCode)
                );
            }

            return Edit(
                document,
                handle,
                "TABLEDIT",
                "Insert field", // not translated: the name of an edit, read by programs
                CellName(row, column),
                fieldCode,
                t => t.SetFieldCode(row, column, 0, fieldCode.Trim()),
                variable
            );
        }

        /// <summary>
        /// Puts a formula into a cell, as Insert Formula does: <c>=Sum(A1:B3)</c>, <c>=Average(C2:C9)</c>, <c>=Count(A1:A5)</c>,
        /// a cell <c>=B2</c> or an equation <c>=A1*B1+2</c>; the cell shows what the formula comes to, and every formula of the
        /// table is worked out again after each edit, one undo step. A formula that cannot be worked out (a cell of words in
        /// it, a division by nought) shows <c>#####</c>.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="handle">The table's handle.</param>
        /// <param name="row">The row, from nought.</param>
        /// <param name="column">The column, from nought.</param>
        /// <param name="formula">The formula, from its <c>=</c>.</param>
        /// <returns>What came of it; refused where the formula is not one, the cell is a block cell or locked, or the drawing is one before R2004.</returns>
        public static CadEditResult InsertFormula(
            CadDocument document,
            string handle,
            int row,
            int column,
            string formula
        )
        {
            if (formula == null)
            {
                throw new ArgumentNullException(nameof(formula));
            }

            DxfTable table = Find(document, handle, out CadEditResult refused);

            if (table == null)
            {
                return refused;
            }

            if (!InTable(table, row, column))
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.table-editor.the-table-has-no-cell", CellName(row, column))
                );
            }

            refused = FieldRefusal(document, table, row, column);

            if (refused != null)
            {
                return refused;
            }

            string text = formula.Trim();

            if (
                !text.StartsWith("=", StringComparison.Ordinal)
                || text.Length < 2
                || text.IndexOfAny(new[] { '\r', '\n' }) >= 0
            )
            {
                return CadEditResult.Refuse(CadTexts.Get("error.table-editor.a-formula-is-written-from-its"));
            }

            return Edit(document, handle, "Insert formula", CellName(row, column), text, t => // not translated: the name of an edit, read by programs
                t.SetFormula(row, column, 0, text)
            );
        }

        private static CadEditResult FieldRefusal(CadDocument document, DxfTable table, int row, int column)
        {
            if (!document.Database.File.Supports(1018))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.table-editor.a-drawing-before-r2004-holds-no"));
            }

            if (table.CellType(row, column) == DxfTableCellType.BlockCell)
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.table-editor.the-cell-holds-a-block-empty", CellName(row, column))
                );
            }

            return LockedIn(table, new DxfCellRange(row, column, row, column), true, false);
        }

        /// <summary>
        /// Gives the cells of a range a kind of data and a format, as the Data Format dialog does: the kind (a number, a whole
        /// number, words) and its unit (a length, an angle, money, a percentage), then the format, as <c>%lu2%pr2%ps[$,]%th44</c>
        /// for money of two places with a dollar sign and commas; the values kept, shown anew. One undo step.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="handle">The table's handle.</param>
        /// <param name="range">The cells.</param>
        /// <param name="kind">The kind: <see cref="DxfDataType.Double"/>, <see cref="DxfDataType.Long"/>, <see cref="DxfDataType.String"/>; a date or a point keeps its kind and takes the format alone.</param>
        /// <param name="unit">The unit of the kind.</param>
        /// <param name="format">The format; empty for none.</param>
        /// <returns>What came of it; refused where a cell is locked in its format or holds a block.</returns>
        public static CadEditResult SetDataFormat(
            CadDocument document,
            string handle,
            DxfCellRange range,
            DxfDataType kind,
            DxfUnitType unit,
            string format
        )
        {
            if (format == null)
            {
                throw new ArgumentNullException(nameof(format));
            }

            DxfTable table = Find(document, handle, out CadEditResult refused);

            if (table == null || !InTable(table, range, out refused))
            {
                return refused;
            }

            refused = LockedIn(table, range, false, true);

            if (refused != null)
            {
                return refused;
            }

            return Edit(document, handle, "Data format", Name(range), format, t => Each(range, (r, c) => // not translated: the name of an edit, read by programs
                {
                    if (t.CellType(r, c) == DxfTableCellType.BlockCell)
                    {
                        return;
                    }

                    DxfDataType now = t.DataType(r, c);
                    bool settable =
                        kind == DxfDataType.Double || kind == DxfDataType.Long || kind == DxfDataType.String;

                    if (settable && (now != kind || t.UnitType(r, c) != unit))
                    {
                        t.SetDataType(r, c, kind, unit);
                    }

                    t.SetFormat(r, c, format);
                }));
        }

        /// <summary>
        /// Works out again the formulas and fields of the cells of a table: each formula from the cells it reads (in passes, until
        /// none changes, so one that reads another's result follows it), a field from the drawing, the words written into the cell
        /// and the formula or field kept. A formula that cannot be worked out shows <c>#####</c>, and so does one that reads its
        /// own cell, directly or through other formulas, as AutoCAD 2021 shows it (it does not go round again), so that it is the
        /// same at every regen, save and open. Nothing is written where a cell shows its result already.
        /// </summary>
        /// <param name="document">The document the fields are worked out against; null to work out formulas alone.</param>
        /// <param name="table">The table.</param>
        /// <param name="reason">One of <see cref="CadFieldContexts"/>: why the fields are worked out.</param>
        /// <param name="variable">What a system variable holds as text, for the command line's session; null for none.</param>
        /// <param name="undo">Optional list receiving callbacks to restore each cell changed by this call to its prior value and format.</param>
        /// <param name="tool">
        /// True for a formula a tool wrote, worked out as AutoCAD 2021 works one out: one over a cell that holds 20.0 is a real
        /// number, shown in the drawing's linear units (<c>21.0000</c>) where the cell has no format of its own.
        /// </param>
        /// <returns>How many cells were changed.</returns>
        internal static int UpdateFields(
            CadDocument document,
            DxfTable table,
            int reason = CadFieldContexts.Demand,
            Func<string, string> variable = null,
            IList<Action> undo = null,
            bool tool = false
        )
        {
            IReadOnlyList<DxfCellRange> cells = table.GetFieldCells();

            if (cells.Count == 0)
            {
                return 0;
            }

            var changed = new HashSet<int>();
            int columns = table.NumColumns;
            HashSet<int> circular = CircularFormulas(table);

            // Each pass works every cell out from the values the last left; the passes stop when none changes a cell, or after
            // as many as there are cells, which a cell reading itself through the others never settles in.
            for (int pass = 0; pass <= cells.Count; pass++)
            {
                bool again = false;

                foreach (DxfCellRange cell in cells)
                {
                    int key = cell.TopRow * columns + cell.LeftColumn;
                    object result = circular.Contains(key)
                        ? CadTableFormula.Error
                        : WorkOut(document, table, cell.TopRow, cell.LeftColumn, reason, variable, tool);

                    if (result == null)
                    {
                        continue;
                    }

                    object now = table.GetValue(cell.TopRow, cell.LeftColumn, 0);

                    // A tool's 21.0000 over 20.0 is not the 21 that an earlier source left.
                    if (!SameResult(now, result) || tool && result is double != now is double && result is not string)
                    {
                        DxfDataType kind = table.DataType(cell.TopRow, cell.LeftColumn);
                        DxfUnitType unit = table.UnitType(cell.TopRow, cell.LeftColumn);
                        string format = table.Format(cell.TopRow, cell.LeftColumn);

                        if (undo != null && !changed.Contains(key))
                        {
                            int r = cell.TopRow;
                            int c = cell.LeftColumn;
                            object priorValue = now;
                            DxfDataType priorKind = kind;
                            DxfUnitType priorUnit = unit;
                            string priorFormat = format;
                            undo.Add(() =>
                            {
                                table.SetFieldValue(r, c, priorValue);

                                if (priorValue is int || priorValue is double)
                                {
                                    ApplyCellFormat(table, r, c, priorKind, priorUnit, priorFormat);
                                }
                            });
                        }

                        object written =
                            kind == DxfDataType.Double && result is int whole ? (object)(double)whole : result;
                        table.SetFieldValue(cell.TopRow, cell.LeftColumn, written);

                        if (written is int || written is double)
                        {
                            ApplyCellFormat(table, cell.TopRow, cell.LeftColumn, kind, unit, format);
                        }

                        changed.Add(key);
                        again = true;
                    }

                    // A real number of a tool's formula with no format shows in the drawing's linear units, as AutoCAD 2021
                    // gives it (%lu6). Asked whether or not the value changed: opening a drawing in the background may
                    // have worked the formula out already.
                    if (tool && result is double && string.IsNullOrEmpty(table.Format(cell.TopRow, cell.LeftColumn)))
                    {
                        table.SetFormat(cell.TopRow, cell.LeftColumn, "%lu6");
                        changed.Add(key);
                    }
                }

                if (!again)
                {
                    break;
                }
            }

            return changed.Count;
        }

        /// <summary>
        /// Moves the references of every formula of a table after rows or columns were put in or taken out, as AutoCAD 2021
        /// does (see <see cref="CadTableFormula.Move"/>): the formula in B6 reading A3:A5, with a row put in above row 4, now in
        /// B7, reads A3:A6.
        /// </summary>
        internal static void MoveFormulas(DxfTable table, bool rows, int at, int count)
        {
            foreach (DxfCellRange cell in new List<DxfCellRange>(table.GetFieldCells()))
            {
                string formula = table.GetFormula(cell.TopRow, cell.LeftColumn, 0);

                if (formula == null)
                {
                    continue;
                }

                string moved = CadTableFormula.Move(formula, rows, at, count);

                if (!string.Equals(moved, formula, StringComparison.Ordinal))
                {
                    table.SetFormula(cell.TopRow, cell.LeftColumn, 0, moved);
                }
            }
        }

        /// <summary>
        /// The formula cells that read themselves, directly or through other formulas, as the row times the number of columns plus
        /// the column: the cells of a loop of the graph of which formula reads which, found with Tarjan's walk (no recursion, so a
        /// long chain of formulas cannot overflow the stack).
        /// </summary>
        private static HashSet<int> CircularFormulas(DxfTable table)
        {
            var found = new HashSet<int>();
            int columns = table.NumColumns;
            var rows = new List<int>();
            var texts = new List<string>();
            var at = new Dictionary<int, int>();

            foreach (DxfCellRange cell in table.GetFieldCells())
            {
                string formula = table.GetFormula(cell.TopRow, cell.LeftColumn, 0);

                if (formula != null && at.ContainsKey(cell.TopRow * columns + cell.LeftColumn) == false)
                {
                    at.Add(cell.TopRow * columns + cell.LeftColumn, texts.Count);
                    rows.Add(cell.TopRow * columns + cell.LeftColumn);
                    texts.Add(formula);
                }
            }

            int n = texts.Count;
            var edges = new List<int>[n];
            var itself = new bool[n];

            for (int i = 0; i < n; i++)
            {
                edges[i] = new List<int>();

                foreach (int[] block in CadTableFormula.Reads(texts[i]))
                {
                    int bottom = Math.Min(block[2], table.NumRows - 1);
                    int right = Math.Min(block[3], columns - 1);

                    for (int r = Math.Max(block[0], 0); r <= bottom; r++)
                    {
                        for (int c = Math.Max(block[1], 0); c <= right; c++)
                        {
                            if (at.TryGetValue(r * columns + c, out int j))
                            {
                                edges[i].Add(j);
                                itself[i] |= i == j;
                            }
                        }
                    }
                }
            }

            var order = new int[n];
            var low = new int[n];
            var next = new int[n];
            var onStack = new bool[n];
            var stack = new Stack<int>();
            var call = new Stack<int>();
            int counter = 0;

            for (int i = 0; i < n; i++)
            {
                order[i] = -1;
            }

            for (int start = 0; start < n; start++)
            {
                if (order[start] >= 0)
                {
                    continue;
                }

                order[start] = low[start] = counter++;
                stack.Push(start);
                onStack[start] = true;
                call.Push(start);

                while (call.Count > 0)
                {
                    int v = call.Peek();

                    if (next[v] < edges[v].Count)
                    {
                        int w = edges[v][next[v]++];

                        if (order[w] < 0)
                        {
                            order[w] = low[w] = counter++;
                            stack.Push(w);
                            onStack[w] = true;
                            call.Push(w);
                        }
                        else if (onStack[w])
                        {
                            low[v] = Math.Min(low[v], order[w]);
                        }

                        continue;
                    }

                    call.Pop();

                    if (low[v] == order[v])
                    {
                        var loop = new List<int>();
                        int w;

                        do
                        {
                            w = stack.Pop();
                            onStack[w] = false;
                            loop.Add(w);
                        } while (w != v);

                        if (loop.Count > 1 || itself[v])
                        {
                            foreach (int member in loop)
                            {
                                found.Add(rows[member]);
                            }
                        }
                    }

                    if (call.Count > 0)
                    {
                        int parent = call.Peek();
                        low[parent] = Math.Min(low[parent], low[v]);
                    }
                }
            }

            return found;
        }

        private static bool SameResult(object now, object result)
        {
            if (result is string text)
            {
                return now is string shown && string.Equals(shown, text, StringComparison.Ordinal);
            }

            double want = Convert.ToDouble(result, CultureInfo.InvariantCulture);
            return (now is double || now is int)
                && Math.Abs(Convert.ToDouble(now, CultureInfo.InvariantCulture) - want) < 1E-9;
        }

        /// <summary>What a cell's formula or field comes to: a number, the words of a field, the error text; null where it holds none to work out.</summary>
        private static object WorkOut(
            CadDocument document,
            DxfTable table,
            int row,
            int column,
            int reason,
            Func<string, string> variable,
            bool tool
        )
        {
            string formula = table.GetFormula(row, column, 0);

            if (!string.IsNullOrEmpty(formula))
            {
                string body = formula.StartsWith("=", StringComparison.Ordinal) ? formula.Substring(1) : formula;
                bool ok = CadTableFormula.TryEvaluate(
                    body,
                    (r, c) => NumberOf(table, r, c),
                    (r, c) => r >= 0 && c >= 0 && r < table.NumRows && c < table.NumColumns && !table.IsEmpty(r, c),
                    table.NumRows,
                    table.NumColumns,
                    out double value,
                    out bool whole,
                    tool ? (r, c) => IsRealNumber(table, r, c) : null
                );

                if (!ok)
                {
                    return CadTableFormula.Error;
                }

                return whole && Math.Abs(value) < int.MaxValue ? (object)(int)Math.Round(value) : value;
            }

            string code = table.GetFieldCode(row, column, 0);

            if (code == null || document == null)
            {
                return null;
            }

            DxfFieldDraft draft = CadFields.Parse("%<" + code + ">%");

            if (draft == null)
            {
                return null;
            }

            // An AcSm field whose set cannot be reached, and a DIESEL field that reads a variable none can give, keep the words the cell shows.
            if (
                (draft.Children[0].Evaluator == "AcSm" || draft.Children[0].Evaluator == "AcDiesel")
                && table.GetValue(row, column, 0) is string shown
            )
            {
                draft.Children[0].Shown = shown;
            }

            try
            {
                return CadFields.Evaluate(
                    draft,
                    new CadFieldContext(document, reason) { Entity = table, Variable = variable },
                    false
                );
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        // Whether a cell's number is a real one: a double, or words with a point or an exponent, such as "20.0".
        private static bool IsRealNumber(DxfTable table, int row, int column) =>
            table.GetValue(row, column, 0) switch
            {
                double => true,
                string text => text.IndexOfAny(new[] { '.', 'e', 'E' }) >= 0,
                _ => false,
            };

        /// <summary>The number a cell holds: its value as a number, or its words where they read as one; null for a cell of words or of none, or a cell outside the table.</summary>
        private static double? NumberOf(DxfTable table, int row, int column)
        {
            if (row < 0 || column < 0 || row >= table.NumRows || column >= table.NumColumns)
            {
                return null;
            }

            object value = table.GetValue(row, column, 0);

            if (value is int whole)
            {
                return whole;
            }

            if (value is double real)
            {
                return real;
            }

            return
                value is string text
                && double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
                ? parsed
                : (double?)null;
        }
    }
}
