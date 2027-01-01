using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>A column of the Property Lookup Table: a property of a parameter, read to look a row up or looked up itself.</summary>
    public sealed class CadLookupColumn
    {
        internal CadLookupColumn(int node, string connection, string name, string parameter, string type, bool isLookup)
        {
            Node = node;
            Connection = connection;
            Name = name;
            Parameter = parameter;
            Type = type;
            IsLookup = isLookup;
        }

        /// <summary>The property's label, which heads the column: Distance1.</summary>
        public string Name { get; }

        /// <summary>The name of the parameter the property is of: Linear.</summary>
        public string Parameter { get; }

        /// <summary>The kind of the parameter in words: "Linear", "Rotation".</summary>
        public string Type { get; }

        /// <summary>Whether the column is a lookup property, else an input property.</summary>
        public bool IsLookup { get; }

        /// <summary>Whether a lookup column can be chosen from on a block reference ("Allow reverse lookup"), else it is read only.</summary>
        public bool ReverseLookup { get; set; }

        /// <summary>What a lookup column shows when no row fits, "Custom" unless typed over.</summary>
        public string Unmatched { get; set; } = "Custom";

        internal int Node { get; }

        internal string Connection { get; }

        internal List<KeyValuePair<int, string>> Groups { get; set; }

        internal DxfBlockParameterValueSet ValueSet { get; set; }

        // What a cell is chosen from, for a flip and the visibility state; null for a cell typed.
        internal IReadOnlyList<string> Choices { get; set; }

        // The text each cell was shown with, and what the file holds for it: an unchanged cell is written back as it was.
        internal Dictionary<string, string> Read { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

        internal bool IsText => IsLookup || Connection == "VisibilityState";

        internal bool IsAngle => Connection == "UpdatedAngle";

        internal bool IsFlip => Connection == "UpdatedFlip";

        internal bool IsDistance => Connection.StartsWith("UpdatedDistance", StringComparison.Ordinal);
    }

    /// <summary>
    /// The Property Lookup Table of a lookup action, as BLOOKUPTABLE shows it: its input and lookup columns, its rows as text,
    /// and the properties that can still be added. A window changes it and sets <see cref="Action"/> to
    /// <see cref="CadDialogAction.Ok"/>.
    /// </summary>
    /// <remarks>
    /// A cell of an input holds a value, or several parted by commas ("150, 200"), each of which the row holds for. A range
    /// such as [600,900] is refused: AutoCAD 2021 does not read such a table back. Angles are in the units of the drawing.
    /// </remarks>
    public sealed class CadLookupTableRequest
    {
        internal static readonly string RangeRefusal = CadTexts.Get("cmd.lookup-table.a-range-such-as-600-900");

        internal CadLookupTableRequest(string block, string actionName, string actionHandle, int aunits)
        {
            Block = block;
            ActionName = actionName;
            ActionHandle = actionHandle;
            Aunits = aunits;
        }

        /// <summary>The block open in the Block Editor.</summary>
        public string Block { get; }

        /// <summary>The name of the lookup action: Lookup.</summary>
        public string ActionName { get; }

        /// <summary>The columns: the input properties first, then the lookup properties.</summary>
        public IReadOnlyList<CadLookupColumn> Columns => ColumnList;

        /// <summary>The rows, a cell of text for each column; a window edits them in place.</summary>
        public IList<List<string>> Rows { get; } = new List<List<string>>();

        /// <summary>The properties not in the table: inputs of the block's parameters, and lookup parameters of no other action.</summary>
        public IReadOnlyList<CadLookupColumn> Available => AvailableList;

        /// <summary>What the window chose.</summary>
        public CadDialogAction Action { get; set; }

        internal List<CadLookupColumn> ColumnList { get; } = new List<CadLookupColumn>();

        internal List<CadLookupColumn> AvailableList { get; } = new List<CadLookupColumn>();

        internal string ActionHandle { get; }

        internal int Aunits { get; }

        /// <summary>Puts an available property into the table, an input after the inputs, with an empty cell in each row.</summary>
        /// <param name="column">One of <see cref="Available"/>.</param>
        /// <exception cref="ArgumentException">Thrown when the column is not available.</exception>
        public void AddColumn(CadLookupColumn column)
        {
            Guard.Argument(AvailableList.Remove(column), nameof(column), "The property is not available.");
            int at = column.IsLookup ? ColumnList.Count : ColumnList.Count(c => !c.IsLookup);
            ColumnList.Insert(at, column);

            foreach (List<string> row in Rows)
            {
                row.Insert(at, string.Empty);
            }
        }

        /// <summary>Takes a property out of the table with its cells.</summary>
        /// <param name="column">One of <see cref="Columns"/>.</param>
        /// <exception cref="ArgumentException">Thrown when the column is not in the table.</exception>
        public void RemoveColumn(CadLookupColumn column)
        {
            int at = ColumnList.IndexOf(column);
            Guard.Argument(at >= 0, nameof(column), "The property is not in the table.");
            ColumnList.RemoveAt(at);
            AvailableList.Add(column);

            foreach (List<string> row in Rows)
            {
                row.RemoveAt(at);
            }
        }

        /// <summary>
        /// The Audit button: "No errors found.", "Empty cell found.", "Invalid data for cell.", "Duplicate row of input values
        /// found.", why a range is refused, a visibility state the block does not have, or that the table has no lookup property,
        /// and the cell at fault. Rows with every cell empty are passed over.
        /// </summary>
        /// <param name="row">The row of the cell at fault, -1 for none.</param>
        /// <param name="column">The column of the cell at fault, -1 for none; a fault of the whole table is at row 0, column -1.</param>
        /// <returns>The line the window shows.</returns>
        public string Audit(out int row, out int column)
        {
            if (!ColumnList.Any(c => c.IsLookup))
            {
                row = 0;
                column = -1;
                return CadTexts.Get("cmd.lookup-table.a-lookup-table-needs-a-lookup");
            }

            var inputs = new HashSet<string>(StringComparer.Ordinal);
            var labels = new List<HashSet<string>>();
            ColumnList.ForEach(c => labels.Add(new HashSet<string>(StringComparer.OrdinalIgnoreCase)));

            for (row = 0; row < Rows.Count; row++)
            {
                if (IsBlank(Rows[row]))
                {
                    continue;
                }

                var key = new List<string>();

                for (column = 0; column < ColumnList.Count; column++)
                {
                    CadLookupColumn of = ColumnList[column];
                    string cell = (Rows[row][column] ?? string.Empty).Trim();

                    if (cell.Length == 0)
                    {
                        return CadTexts.Get("cmd.lookup-table.empty-cell-found");
                    }

                    if (of.IsLookup)
                    {
                        if (of.ReverseLookup && !labels[column].Add(cell))
                        {
                            return CadTexts.Get("cmd.lookup-table.duplicate-row-of-lookup-values-found");
                        }

                        continue;
                    }

                    if (!of.IsText && !of.IsFlip && cell.IndexOfAny(new[] { '[', ']', '(', ')' }) >= 0)
                    {
                        return RangeRefusal;
                    }

                    // A state taken out of the block since, or typed wrong.
                    if (of.Connection == "VisibilityState" && !of.Choices.Contains(cell))
                    {
                        return CadTexts.Format("cmd.lookup-table.there-is-no-visibility-state", cell);
                    }

                    string raw = Raw(of, cell);

                    if (raw == null)
                    {
                        return CadTexts.Get("cmd.lookup-table.invalid-data-for-cell");
                    }

                    key.Add(raw);
                }

                column = 0;

                if (key.Count > 0 && !inputs.Add(string.Join("\n", key)))
                {
                    return CadTexts.Get("cmd.lookup-table.duplicate-row-of-input-values-found");
                }
            }

            row = -1;
            column = -1;
            return CadTexts.Get("cmd.lookup-table.no-errors-found");
        }

        internal static bool IsBlank(IReadOnlyList<string> row) => row.All(c => string.IsNullOrWhiteSpace(c));

        /// <summary>What the file holds for a cell of an input; null where the column does not take it.</summary>
        internal string Raw(CadLookupColumn column, string cell)
        {
            cell = cell.Trim();

            if (column.Read.TryGetValue(cell, out string kept))
            {
                return kept;
            }

            if (column.IsText)
            {
                return cell;
            }

            var values = new List<string>();

            foreach (string part in cell.Split(','))
            {
                string word = part.Trim();
                double value;

                if (column.IsFlip)
                {
                    // AutoCAD 2021 goes by the first of two states in one cell, so a cell holds one.
                    if (cell.IndexOf(',') >= 0)
                    {
                        return null;
                    }

                    if (word == "0" || word.Equals("Not flipped", StringComparison.OrdinalIgnoreCase))
                    {
                        value = 0.0;
                    }
                    else if (word == "1" || word.Equals("Flipped", StringComparison.OrdinalIgnoreCase))
                    {
                        value = 1.0;
                    }
                    else
                    {
                        return null;
                    }
                }
                else if (column.IsAngle)
                {
                    if (!CadUnits.TryAngle(word, Aunits, out value))
                    {
                        return null;
                    }
                }
                else if (!double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                {
                    return null;
                }

                if (
                    double.IsNaN(value)
                    || double.IsInfinity(value)
                    || (column.IsDistance && value <= Tolerance.Default.EqualPoint)
                    || (!column.IsFlip && column.ValueSet != null && !column.ValueSet.Holds(value))
                )
                {
                    return null;
                }

                values.Add(value.ToString("R", CultureInfo.InvariantCulture));
            }

            return string.Join(",", values);
        }

        /// <summary>A cell of the file as the table shows it.</summary>
        internal string Show(CadLookupColumn column, string raw) =>
            column.IsText ? raw : Show(column.Connection, raw, Aunits);

        /// <summary>A cell of numbers as the table shows it, by what its column reads; another cell as it is.</summary>
        internal static string Show(string connection, string raw, int aunits)
        {
            if (!DxfBlockLookupGridColumn.Numbers(raw, out List<double> values))
            {
                return raw;
            }

            bool angle = connection == "UpdatedAngle";

            return string.Join(
                ", ",
                values.Select(v =>
                    connection == "UpdatedFlip" ? (v == 0.0 ? "Not flipped" : "Flipped") // not translated: a value of the lookup table, written into the drawing
                    : angle && aunits != 0 ? CadUnits.Turned(v, aunits, 8)
                    : (angle ? v * 180.0 / Math.PI : v).ToString("0.########", CultureInfo.InvariantCulture)
                )
            );
        }

        /// <summary>The table of a lookup action of the block open.</summary>
        internal static CadLookupTableRequest Of(CadDocument document, DxfBlockElement action) =>
            Of(document.BlockEditor.Name, document.Database.Aunits, action);

        /// <summary>The table of a lookup action of a block, its angles shown in the units given.</summary>
        internal static CadLookupTableRequest Of(string blockName, int aunits, DxfBlockElement action)
        {
            DxfBlockTableRecord block = action.Block;
            DxfBlockLookupGrid grid = DxfDynamicBlockWriter.LookupGridOf(action);
            var request = new CadLookupTableRequest(blockName, action.Name, action.Handle, aunits);
            List<DxfBlockElement> elements = DxfBlockAuthoring.Elements(block);
            List<DxfBlockLookupInput> inputs = DxfDynamicBlockWriter.LookupInputs(block);

            CadLookupColumn Column(int node, string connection, string name, bool lookup)
            {
                DxfBlockElement element = elements.Find(e => e.Node == node);
                return new CadLookupColumn(
                    node,
                    connection,
                    name,
                    element?.Name ?? string.Empty,
                    element?.Kind.ToString() ?? string.Empty,
                    lookup
                )
                {
                    Choices =
                        connection == "UpdatedFlip" ? new[] { "Not flipped", "Flipped" } // not translated: a value of the lookup table, written into the drawing
                        : connection == "VisibilityState" ? block.GetVisibilityStates().Select(v => v.Name).ToArray()
                        : null,
                    ValueSet = inputs.Find(i => i.Node == node && i.Connection == connection)?.ValueSet,
                };
            }

            foreach (DxfBlockLookupGridColumn read in grid.Columns)
            {
                CadLookupColumn column = Column(read.Node, read.Connection, read.Name, read.LookedUp);
                column.ReverseLookup = read.ReverseLookup;
                column.Unmatched = read.Unmatched;
                column.Groups = read.Groups;
                request.ColumnList.Add(column);
            }

            foreach (string[] cells in grid.Rows)
            {
                var row = new List<string>(cells.Length);

                for (int c = 0; c < cells.Length; c++)
                {
                    CadLookupColumn column = request.ColumnList[c];
                    string shown = request.Show(column, cells[c]);

                    // A lookup's text is read trimmed: "440 lbs " goes back with its space.
                    column.Read[column.IsLookup ? shown.Trim() : shown] = cells[c];

                    row.Add(shown);
                }

                request.Rows.Add(row);
            }

            bool Has(int node, string connection) =>
                request.ColumnList.Any(c => c.Node == node && c.Connection == connection);

            foreach (DxfBlockLookupInput input in inputs)
            {
                if (!Has(input.Node, input.Connection))
                {
                    request.AvailableList.Add(Column(input.Node, input.Connection, input.Name, false));
                }
            }

            foreach (DxfBlockElement element in elements.Where(e => e.Kind == DxfBlockElementKind.Lookup))
            {
                bool taken = elements.Any(a =>
                    a.Kind == DxfBlockElementKind.LookupAction
                    && a.Node != action.Node
                    && DxfDynamicBlockWriter.LookupGridOf(a).Columns.Any(c => c.LookedUp && c.Node == element.Node)
                );

                if (!taken && !Has(element.Node, "lookupString"))
                {
                    CadLookupColumn column = Column(
                        element.Node,
                        "lookupString",
                        element.Labels.FirstOrDefault() ?? element.Name,
                        true
                    );
                    column.ReverseLookup = true;
                    request.AvailableList.Add(column);
                }
            }

            return request;
        }

        /// <summary>The table as the library writes it, rows with every cell empty left out.</summary>
        internal DxfBlockLookupGrid ToGrid()
        {
            var grid = new DxfBlockLookupGrid();

            foreach (CadLookupColumn column in ColumnList)
            {
                grid.Columns.Add(
                    new DxfBlockLookupGridColumn
                    {
                        Node = column.Node,
                        Connection = column.Connection,
                        Name = column.Name,
                        LookedUp = column.IsLookup,
                        ReverseLookup = column.IsLookup && column.ReverseLookup,
                        Unmatched = string.IsNullOrWhiteSpace(column.Unmatched) ? "Custom" : column.Unmatched,
                        Groups = column.Groups,
                    }
                );
            }

            foreach (List<string> row in Rows.Where(r => !IsBlank(r)))
            {
                grid.Rows.Add(
                    ColumnList
                        .Select(
                            (column, c) =>
                            {
                                string cell = (row[c] ?? string.Empty).Trim();
                                return Raw(column, cell) ?? cell;
                            }
                        )
                        .ToArray()
                );
            }

            return grid;
        }
    }
}
