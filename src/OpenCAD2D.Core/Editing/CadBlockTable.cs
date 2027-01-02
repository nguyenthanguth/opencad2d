using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>A column of the Block Properties Table: a property of a parameter of the block, or an attribute, that a row sets.</summary>
    public sealed class CadBlockTableColumn
    {
        internal CadBlockTableColumn(DxfBlockPropertiesTableColumn column, string type, string value)
        {
            Column = column;
            Type = type;
            Value = value;
        }

        /// <summary>The property's name, which heads the column: Distance1, or the tag of an attribute definition.</summary>
        public string Name => Column.Name;

        /// <summary>
        /// The kind of what the column sets, in words: "Linear", "Rotation", "Visibility", "Attribute", "User",
        /// "Dimensional constraint"; a constraint parameter's column is named by its kind, "Aligned" or "Radial".
        /// </summary>
        public string Type { get; }

        /// <summary>The value the block itself shows, as Add Parameter Properties lists it: 900 for a width of 900.</summary>
        public string Value { get; }

        /// <summary>
        /// Whether the cells of the rows the table has are not typed over: a column of a property that is no parameter the
        /// block holds, which is read and written back as it is.
        /// </summary>
        public bool IsReadOnly => Column.Kind == DxfBlockPropertiesTableColumnKind.Other && !IsConstraint;

        // The column of a constraint parameter the block holds, which the library writes.
        internal bool IsConstraint { get; set; }

        /// <summary>What the column takes where no row matches, as text; empty for "Last Value", the value it had.</summary>
        public string DefaultValue { get; set; } = string.Empty;

        /// <summary>What a cell is chosen from, the states of the visibility parameter; null for a cell typed.</summary>
        public IReadOnlyList<string> Choices => Column.States;

        internal DxfBlockPropertiesTableColumn Column { get; }

        internal bool IsText =>
            Column.Kind == DxfBlockPropertiesTableColumnKind.Attribute
            || Column.Kind == DxfBlockPropertiesTableColumnKind.Visibility
            || (Column.Kind == DxfBlockPropertiesTableColumnKind.UserParameter && Column.IsText);

        internal bool Same(DxfBlockPropertiesTableColumn other) =>
            string.Equals(Column.Handle, other.Handle, StringComparison.OrdinalIgnoreCase)
            && Column.Connection == other.Connection;
    }

    /// <summary>A fault the Audit of the Block Properties Table finds, at a cell, a row, a column or the whole table.</summary>
    public sealed class CadBlockTableFault
    {
        internal CadBlockTableFault(int row, int column, string message)
        {
            Row = row;
            Column = column;
            Message = message;
        }

        /// <summary>The row of the fault, from nought; -1 for a fault of a column or of the table.</summary>
        public int Row { get; }

        /// <summary>The column of the fault, from nought; -1 for a fault of a row or of the table.</summary>
        public int Column { get; }

        /// <summary>The line the window shows: "Row 3, d2: a cell value is blank or invalid."</summary>
        public string Message { get; }
    }

    /// <summary>
    /// The Block Properties Table of the block open, as BTABLE shows it: its columns, its rows as text, whether the block's
    /// properties must match a row, and the properties that can still be added. A window changes it and sets
    /// <see cref="Action"/> to <see cref="CadDialogAction.Ok"/>.
    /// </summary>
    /// <remarks>
    /// A cell not typed over is written back as the drawing holds it, to the last digit. Distances are in the drawing's units,
    /// angles in the units of the drawing. A cell takes a value, not an expression such as d1*0.5.
    /// </remarks>
    public sealed class CadBlockTableRequest
    {
        // What a row read from the drawing held, by the row's own list, which sorting and moving carry with it.
        private readonly Dictionary<List<string>, Origin> _origins = new Dictionary<List<string>, Origin>();
        private readonly DxfBlockTableRecord _source;
        private string _description = string.Empty;
        private bool _givenWhole;

        private CadBlockTableRequest(DxfBlockTableRecord source, string blockName, GeoPoint3 location, int aunits)
        {
            _source = source;
            Location = location;
            Block = blockName;
            Aunits = aunits;
        }

        /// <summary>The block open in the Block Editor.</summary>
        public string Block { get; }

        /// <summary>The name of the property a block reference shows the table by: Block Table1.</summary>
        public string Name { get; internal set; } = "Block Table1"; // not translated: a name written into the drawing

        /// <summary>Whether the block's properties must match a row of the table.</summary>
        public bool MustMatch { get; set; }

        /// <summary>The columns, in their order.</summary>
        public IReadOnlyList<CadBlockTableColumn> Columns => ColumnList;

        /// <summary>The rows, a cell of text for each column; a window edits them in place.</summary>
        public IList<List<string>> Rows { get; } = new List<List<string>>();

        /// <summary>The properties of the block's parameters and its attribute definitions that are not in the table.</summary>
        public IReadOnlyList<CadBlockTableColumn> Available => AvailableList;

        /// <summary>What the window chose.</summary>
        public CadDialogAction Action { get; set; }

        /// <summary>Where the grip of the table stands, in the block; where a new one is to stand.</summary>
        internal GeoPoint3 Location { get; private set; }

        /// <summary>Whether the block has no table yet.</summary>
        internal bool IsNew { get; private set; } = true;

        internal List<CadBlockTableColumn> ColumnList { get; } = new List<CadBlockTableColumn>();

        internal List<CadBlockTableColumn> AvailableList { get; } = new List<CadBlockTableColumn>();

        internal int Aunits { get; }

        // Makes a user parameter in the block, set by the command that shows the table: name, type, value and whether it is
        // shown in the Properties palette.
        internal Func<string, DxfUserParameterType, string, bool, DxfBlockUserParameter> MakeParameter { get; set; }

        /// <summary>
        /// New Parameter (fx): makes a user parameter in the block and puts its column after the columns. The parameter is made
        /// at once, in the undo step of BTABLE, and stays where the table is not saved. A table takes no column of an angle or of
        /// a parameter worked out from an expression: Gap = "Width/10" is made and listed by the Parameters Manager alone.
        /// </summary>
        /// <param name="name">The name: a letter, then letters, digits or underscores.</param>
        /// <param name="value">A number, an expression of the block's parameters (Width/10), or a text for a string.</param>
        /// <param name="type">Real, distance, area, volume, angle (in degrees) or text.</param>
        /// <param name="showProperties">Whether a block reference shows it in the Properties palette.</param>
        /// <returns>Null where a column was made, else why the parameter has none.</returns>
        /// <exception cref="ArgumentException">Thrown with AutoCAD's words where the name or the value is refused.</exception>
        public string NewParameter(string name, string value, DxfUserParameterType type, bool showProperties)
        {
            name = (name ?? string.Empty).Trim();
            value = (value ?? string.Empty).Trim();

            if (name.Length == 0 || !char.IsLetter(name[0]) || !name.All(c => char.IsLetterOrDigit(c) || c == '_'))
            {
                throw new ArgumentException("Only alphanumeric names, starting with alpha characters, are allowed.");
            }

            if (value.Length == 0 && type != DxfUserParameterType.Text)
            {
                throw new ArgumentException(BadValueSaid);
            }

            if (MakeParameter == null)
            {
                throw new InvalidOperationException(CadTexts.Get("cmd.block-table.a-new-parameter-is-made-while"));
            }

            DxfBlockUserParameter made = MakeParameter(name, type, value, showProperties);

            if (!TakesColumn(made))
            {
                return made.Type == DxfUserParameterType.Angle
                    ? CadTexts.Format("cmd.block-table.is-made-a-table-takes-no", made.Name)
                    : CadTexts.Format("cmd.block-table.is-made-a-table-takes-no-2", made.Name);
            }

            var column = new CadBlockTableColumn(
                DxfBlockPropertiesTableColumn.UserParameter(made),
                "User",
                ShownOf(made)
            );
            AvailableList.Add(column);
            AddColumn(column);
            return null;
        }

        // A constant, as tests name it in their cases; BadValueSaid is what the command says, with its key.
        internal const string BadValue =
            "The syntax is incorrect or a variable is not defined. Reenter the expression or value."; // not translated: see above

        internal static string BadValueSaid => CadTexts.Get("cmd.block-table.the-syntax-is-incorrect-or-a");

        private static string ShownOf(DxfBlockUserParameter parameter) =>
            parameter.Value as string
            ?? CadBlockAuthoring.Plain(Convert.ToDouble(parameter.Value, CultureInfo.InvariantCulture));

        private static bool TakesColumn(DxfBlockUserParameter parameter) =>
            parameter.NodeHandle != null
            && parameter.Type != DxfUserParameterType.Angle
            && (
                parameter.Type == DxfUserParameterType.Text
                || parameter.Expression.Length == 0
                || double.TryParse(parameter.Expression, NumberStyles.Float, CultureInfo.InvariantCulture, out double _)
            );

        /// <summary>
        /// Puts an available property after the columns, with an empty cell in each row; a constraint parameter's column taken
        /// out before gets the cells of the drawing's rows back, which are not typed over.
        /// </summary>
        /// <param name="column">One of <see cref="Available"/>.</param>
        /// <exception cref="ArgumentException">Thrown when the column is not available.</exception>
        public void AddColumn(CadBlockTableColumn column)
        {
            Guard.Argument(AvailableList.Remove(column), nameof(column), "The property is not available.");
            ColumnList.Add(column);

            foreach (List<string> row in Rows)
            {
                row.Add(
                    column.IsReadOnly
                    && _origins.TryGetValue(row, out Origin origin)
                    && origin.Values.TryGetValue(column, out object held)
                        ? Show(column, held)
                        : string.Empty
                );
            }
        }

        /// <summary>
        /// The key of a column's default in <c>unmatched</c>: its name, and for a column whose name an earlier one has too,
        /// the name with a count, <c>Width (2)</c>. A column named so itself keeps its name, and the second Width beside it is
        /// <c>Width (3)</c>.
        /// </summary>
        internal static string KeyOf(IReadOnlyList<CadBlockTableColumn> columns, int column)
        {
            var taken = new HashSet<string>(columns.Select(c => c.Name));
            var seen = new HashSet<string>();
            string key = null;

            for (int i = 0; i <= column; i++)
            {
                key = columns[i].Name;

                if (!seen.Add(key))
                {
                    int count = 2;

                    while (
                        !taken.Add(key = columns[i].Name + " (" + count.ToString(CultureInfo.InvariantCulture) + ")")
                    )
                    {
                        count++;
                    }
                }
            }

            return key;
        }

        /// <summary>The column of a name: the one spelt so, else one that differs in case alone; null for none.</summary>
        internal static CadBlockTableColumn Named(IEnumerable<CadBlockTableColumn> columns, string name) =>
            columns.FirstOrDefault(c => c.Name == name)
            ?? columns.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>Takes a property out of the table with its cells.</summary>
        /// <param name="column">One of <see cref="Columns"/>.</param>
        /// <exception cref="ArgumentException">Thrown when the column is not in the table.</exception>
        public void RemoveColumn(CadBlockTableColumn column)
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

        /// <summary>Moves a column with its cells to another place; a place outside the columns does nothing.</summary>
        /// <param name="from">The column's place.</param>
        /// <param name="to">The place it goes to.</param>
        public void MoveColumn(int from, int to)
        {
            if (from < 0 || from >= ColumnList.Count || to < 0 || to >= ColumnList.Count || from == to)
            {
                return;
            }

            Move(ColumnList, from, to);

            foreach (List<string> row in Rows)
            {
                Move(row, from, to);
            }
        }

        /// <summary>
        /// Puts other columns and rows in the place of the table's, for one who gives the whole table. A row given as the
        /// table has it keeps its number and its values to the last digit; the rest take the numbers of the rows left, in order,
        /// each of one with the same cells of constraint parameters, else it is a new row. Refused in words where the cell of a
        /// constraint parameter alone is given another value in a row the drawing holds. An empty row is not passed over.
        /// </summary>
        internal void Replace(IReadOnlyList<CadBlockTableColumn> columns, IReadOnlyList<IReadOnlyList<string>> rows)
        {
            List<CadBlockTableColumn> before = ColumnList.ToList();
            List<CadBlockTableColumn> all = before.Concat(AvailableList).ToList();
            var left = Rows.ToList();
            var taken = new List<string>[rows.Count];

            _givenWhole = true;

            // Whether a row there has the cells given, those of constraint parameters alone or the others alone where asked.
            bool SameCells(List<string> old, IReadOnlyList<string> given, bool? readOnly = null) =>
                columns
                    .Select((column, c) => (Column: column, At: before.IndexOf(column), New: given[c]))
                    .Where(cell => readOnly == null || cell.Column.IsReadOnly == readOnly)
                    .All(cell => cell.At < 0 || old[cell.At] == cell.New);

            for (int r = 0; r < rows.Count; r++)
            {
                taken[r] = left.Find(old => SameCells(old, rows[r]));
                left.Remove(taken[r]);
            }

            for (int r = 0; r < rows.Count; r++)
            {
                if (taken[r] == null)
                {
                    taken[r] = left.Find(old => SameCells(old, rows[r], true));
                    left.Remove(taken[r]);
                }
            }

            for (int r = 0; r < rows.Count; r++)
            {
                if (taken[r] == null)
                {
                    taken[r] = left.Find(old => SameCells(old, rows[r], false));
                    left.Remove(taken[r]);
                }
            }

            var made = new List<List<string>>();

            for (int r = 0; r < rows.Count; r++)
            {
                List<string> old = taken[r];

                for (int c = 0; old != null && c < columns.Count; c++)
                {
                    int at = before.IndexOf(columns[c]);

                    if (
                        at >= 0
                        && columns[c].IsReadOnly
                        && old[at] != rows[r][c]
                        && _origins.TryGetValue(old, out Origin held)
                        && held.Values.ContainsKey(columns[c])
                    )
                    {
                        throw new ArgumentException(
                            "Row "
                                + (r + 1).ToString(CultureInfo.InvariantCulture)
                                + ", "
                                + columns[c].Name
                                + ": the cell of a constraint parameter is kept as it is, "
                                + old[at]
                                + "."
                        );
                    }
                }

                // The list a row was read into carries where it came from.
                List<string> row = old ?? new List<string>();
                row.Clear();
                row.AddRange(rows[r]);
                made.Add(row);
            }

            ColumnList.Clear();
            ColumnList.AddRange(columns);
            AvailableList.Clear();
            AvailableList.AddRange(all.Where(c => !columns.Contains(c)));
            Rows.Clear();

            foreach (List<string> row in made)
            {
                Rows.Add(row);
            }
        }

        /// <summary>Whether a cell is typed over: not one of a constraint parameter's column in a row read from the drawing.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <returns>Whether it takes what is typed.</returns>
        public bool CanEdit(int row, int column) =>
            !ColumnList[column].IsReadOnly
            || !_origins.TryGetValue(Rows[row], out Origin origin)
            || !origin.Values.ContainsKey(ColumnList[column]);

        /// <summary>
        /// The Audit button: every fault of the cells, the default values, the rows and must match, in AutoCAD's words, rows
        /// with every cell empty passed over; empty for a table that can be saved.
        /// </summary>
        /// <returns>The faults, those of the default values first, then row by row.</returns>
        public IReadOnlyList<CadBlockTableFault> Audit()
        {
            var faults = new List<CadBlockTableFault>();
            List<int> places = Places();

            if (ColumnList.Count == 0 || places.Count == 0)
            {
                faults.Add(new CadBlockTableFault(-1, -1, CadTexts.Get("cmd.block-table.table-is-empty")));
                return faults;
            }

            var columns = new List<DxfBlockPropertiesTableColumn>();

            for (int c = 0; c < ColumnList.Count; c++)
            {
                if (!TryUnmatched(ColumnList[c], out object unmatched))
                {
                    faults.Add(Fault(-1, c, CadTexts.Get("cmd.block-table.unmatched-value-is-not-valid-for")));
                }

                columns.Add(ColumnList[c].Column.WithUnmatchedValue(unmatched));
            }

            var rows = new List<DxfBlockPropertiesTableRow>();
            var unread = new HashSet<int>();

            foreach (int r in places)
            {
                var values = new object[ColumnList.Count];

                for (int c = 0; c < ColumnList.Count; c++)
                {
                    if (!TryValue(ColumnList[c], r, c, out values[c]))
                    {
                        string cell = Rows[r][c].Trim();
                        faults.Add(
                            Fault(
                                r,
                                c,
                                IsExpression(cell)
                                    ? CadTexts.Get("cmd.block-table.an-expression-is-not-taken-in")
                                    : CadTexts.Get("cmd.block-table.a-cell-value-is-blank-or")
                            )
                        );
                        unread.Add(r * ColumnList.Count + c);
                    }
                }

                rows.Add(new DxfBlockPropertiesTableRow(values));
            }

            foreach (DxfBlockPropertiesTableFault found in _source.AuditBlockPropertiesTable(columns, rows, MustMatch))
            {
                int r = found.Row < 0 ? -1 : places[found.Row];

                // A cell that could not be read is said once, and a row holding one is not held against the rest.
                if (r >= 0 && found.Column >= 0 && unread.Contains(r * ColumnList.Count + found.Column))
                {
                    continue;
                }

                if (
                    found.Kind == DxfBlockPropertiesTableFaultKind.DuplicateRow
                    && unread.Any(u => u / ColumnList.Count == r)
                )
                {
                    continue;
                }

                faults.Add(Fault(r, found.Column, Words(found.Kind)));
            }

            return faults;
        }

        internal static bool IsBlank(IReadOnlyList<string> row) => row.All(c => string.IsNullOrWhiteSpace(c));

        /// <summary>
        /// The table of the block open: the one it has, else an empty one whose grip is to stand at a point of the block.
        /// Null where the block has a table the library cannot read whole.
        /// </summary>
        internal static CadBlockTableRequest Of(
            DxfBlockTableRecord block,
            string blockName,
            GeoPoint3 location,
            int aunits
        )
        {
            var request = new CadBlockTableRequest(block, blockName, location, aunits);
            List<CadBlockTableColumn> candidates = Candidates(block, aunits);
            DxfBlockPropertiesTable table = block.BlockPropertiesTable;

            if (table == null)
            {
                if (HasTable(block))
                {
                    return null;
                }

                request.AvailableList.AddRange(candidates);
                return request;
            }

            request.Location = DxfBlockAuthoring
                .Elements(block)
                .First(e => e.Kind == DxfBlockElementKind.BlockTable)
                .Base
                ?? location;
            request.IsNew = false;
            request.Name = table.Name;
            request._description = table.Description;
            request.MustMatch = table.MustMatch;

            foreach (DxfBlockPropertiesTableColumn read in table.Columns)
            {
                CadBlockTableColumn known = candidates.Find(c => c.Same(read));
                var column = new CadBlockTableColumn(read, known?.Type ?? TypeOf(read), known?.Value ?? string.Empty)
                {
                    IsConstraint = known?.IsConstraint ?? false,
                };
                column.DefaultValue = request.Show(column, read.UnmatchedValue);
                request.ColumnList.Add(column);
            }

            request.AvailableList.AddRange(candidates.Where(c => !request.ColumnList.Exists(o => o.Same(c.Column))));

            foreach (DxfBlockPropertiesTableRow read in table.Rows)
            {
                var cells = new List<string>(read.Values.Count);
                var origin = new Origin(read.Id);

                for (int c = 0; c < request.ColumnList.Count; c++)
                {
                    cells.Add(request.Show(request.ColumnList[c], read.Values[c]));
                    origin.Values[request.ColumnList[c]] = read.Values[c];
                }

                origin.Blank = IsBlank(cells);
                request.Rows.Add(cells);
                request._origins[cells] = origin;
            }

            return request;
        }

        /// <summary>Whether a block has a block properties table, readable or not.</summary>
        internal static bool HasTable(DxfBlockTableRecord block) =>
            DxfBlockAuthoring.Elements(block).Exists(e => e.Kind == DxfBlockElementKind.BlockTable);

        /// <summary>
        /// Writes the table into a block: the block's table changed, or a new one made with its grip. Call it where
        /// <see cref="Audit"/> finds nothing.
        /// </summary>
        internal void Write(DxfBlockTableRecord target)
        {
            DxfBlockPropertiesTable now = target.BlockPropertiesTable;
            List<CadBlockTableColumn> candidates = Candidates(target, Aunits);
            var columns = new List<DxfBlockPropertiesTableColumn>();

            foreach (CadBlockTableColumn column in ColumnList)
            {
                DxfBlockPropertiesTableColumn there = now?.Columns.FirstOrDefault(column.Same)
                    ?? candidates.Find(c => c.Same(column.Column))?.Column;

                if (there == null)
                {
                    throw new ArgumentException("The block no longer has the property " + column.Name + ".");
                }

                TryUnmatched(column, out object unmatched);
                columns.Add(there.WithUnmatchedValue(unmatched));
            }

            var rows = new List<DxfBlockPropertiesTableRow>();

            foreach (int r in Places())
            {
                var values = new object[ColumnList.Count];

                for (int c = 0; c < ColumnList.Count; c++)
                {
                    TryValue(ColumnList[c], r, c, out values[c]);
                }

                rows.Add(
                    _origins.TryGetValue(Rows[r], out Origin origin) && origin.Id >= 0
                        ? DxfBlockPropertiesTableRow.Read(values, origin.Id)
                        : new DxfBlockPropertiesTableRow(values)
                );
            }

            if (now != null)
            {
                target.SetBlockPropertiesTable(Name, _description, MustMatch, columns, rows);
                return;
            }

            target.AddBlockPropertiesTable(Location, columns, rows);

            DxfBlockPropertiesTable made = target.BlockPropertiesTable;

            if (MustMatch || made.Name != Name)
            {
                target.SetBlockPropertiesTable(Name, made.Description, MustMatch, made.Columns, made.Rows);
            }
        }

        /// <summary>A value of the file as the table shows it.</summary>
        internal string Show(CadBlockTableColumn column, object value)
        {
            if (!(value is double number))
            {
                return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
            }

            return CadLookupTableRequest.Show(
                column.Column.IsAngle ? "UpdatedAngle" : "UpdatedDistance",
                number.ToString("R", CultureInfo.InvariantCulture),
                Aunits
            );
        }

        // The places of the rows that are written: all but those with every cell empty, unless the drawing held one so or the
        // table was given whole.
        private List<int> Places() =>
            Enumerable
                .Range(0, Rows.Count)
                .Where(r =>
                    _givenWhole
                    || !IsBlank(Rows[r])
                    || (_origins.TryGetValue(Rows[r], out Origin origin) && origin.Blank)
                )
                .ToList();

        // A cell as the file is to hold it; false where the column does not take what is typed.
        private bool TryValue(CadBlockTableColumn column, int row, int c, out object value)
        {
            string cell = Rows[row][c] ?? string.Empty;

            if (
                _origins.TryGetValue(Rows[row], out Origin origin)
                && origin.Values.TryGetValue(column, out object held)
                && cell == Show(column, held)
            )
            {
                value = held;
                return true;
            }

            return TryParse(column, cell, out value);
        }

        private bool TryUnmatched(CadBlockTableColumn column, out object value)
        {
            string text = column.DefaultValue ?? string.Empty;
            object held = column.Column.UnmatchedValue;

            if (text == Show(column, held))
            {
                value = held;
                return true;
            }

            value = null;
            return text.Trim().Length == 0 || TryParse(column, text, out value);
        }

        // Null for an empty cell, which the library's audit refuses where the column needs a value.
        private bool TryParse(CadBlockTableColumn column, string cell, out object value)
        {
            value = null;

            if (cell.Trim().Length == 0)
            {
                return true;
            }

            if (column.IsText)
            {
                value = cell;
                return cell.IndexOfAny(new[] { '\r', '\n' }) < 0;
            }

            double number;
            bool read = column.Column.IsAngle
                ? CadUnits.TryAngle(cell.Trim(), Aunits, out number)
                : double.TryParse(cell.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out number);

            if (!read || double.IsNaN(number) || double.IsInfinity(number))
            {
                return false;
            }

            value = number;
            return true;
        }

        // An operator, or the name of a property: d1*0.5, Width, 2*(3+1).
        private bool IsExpression(string cell) =>
            cell.IndexOfAny(new[] { '*', '/', '(', ')', '^' }) >= 0
            || cell.IndexOf('+', Math.Min(1, cell.Length)) > 0
            || ColumnList
                .Concat(AvailableList)
                .Any(c => string.Equals(c.Name, cell, StringComparison.OrdinalIgnoreCase));

        private CadBlockTableFault Fault(int row, int column, string what)
        {
            string at =
                row >= 0 ? CadTexts.Format("cmd.block-table.row", (row + 1).ToString(CultureInfo.InvariantCulture))
                : column >= 0 ? CadTexts.Get("cmd.block-table.default-value")
                : string.Empty;

            if (column >= 0)
            {
                at += (at.Length > 0 ? ", " : string.Empty) + ColumnList[column].Name;
            }

            return new CadBlockTableFault(
                row,
                column,
                at.Length == 0 ? what + "." : at + ": " + char.ToLowerInvariant(what[0]) + what.Substring(1) + "."
            );
        }

        // The sentences of AutoCAD 2021's own table of strings.
        private static string Words(DxfBlockPropertiesTableFaultKind kind)
        {
            switch (kind)
            {
                case DxfBlockPropertiesTableFaultKind.NotInValueSet:
                    return CadTexts.Get("cmd.block-table.a-cell-value-is-not-valid");
                case DxfBlockPropertiesTableFaultKind.DuplicateRow:
                    return CadTexts.Get("cmd.block-table.table-contains-duplicate-rows");
                case DxfBlockPropertiesTableFaultKind.InvalidUnmatchedValue:
                    return CadTexts.Get("cmd.block-table.unmatched-value-is-not-valid-for");
                case DxfBlockPropertiesTableFaultKind.NoMatchingRow:
                    return CadTexts.Get("cmd.block-table.block-definition-does-not-match-a");
                default:
                    return CadTexts.Get("cmd.block-table.a-cell-value-is-blank-or");
            }
        }

        private static string TypeOf(DxfBlockPropertiesTableColumn column)
        {
            switch (column.Kind)
            {
                case DxfBlockPropertiesTableColumnKind.UserParameter:
                    return "User";
                case DxfBlockPropertiesTableColumnKind.Other:
                    return CadTexts.Get("cmd.block-table.dimensional-constraint");
                default:
                    return column.Kind.ToString();
            }
        }

        // The columns that can be made of the block: each property of its parameters, then its attribute definitions.
        private static List<CadBlockTableColumn> Candidates(DxfBlockTableRecord block, int aunits)
        {
            var found = new List<CadBlockTableColumn>();

            string Length(double value) => value.ToString("0.########", CultureInfo.InvariantCulture);
            string Angle(double value) =>
                CadLookupTableRequest.Show("UpdatedAngle", value.ToString("R", CultureInfo.InvariantCulture), aunits);

            void Add(DxfBlockPropertiesTableColumn column, string type, string value) =>
                found.Add(new CadBlockTableColumn(column, type, value));

            foreach (DxfBlockElement element in DxfBlockAuthoring.Elements(block))
            {
                GeoVector3 along =
                    element.Base.HasValue && element.End.HasValue
                        ? element.Base.Value.GetVectorTo(element.End.Value)
                        : default(GeoVector3);

                switch (element.Parameter)
                {
                    case DxfBlockLinearParameter linear:
                        Add(DxfBlockPropertiesTableColumn.Distance(linear), "Linear", Length(along.Length));
                        break;
                    case DxfBlockPolarParameter polar:
                        Add(DxfBlockPropertiesTableColumn.Distance(polar), "Polar", Length(along.Length));
                        double direction = Math.Atan2(along.Y, along.X);
                        direction = direction < 0.0 ? direction + 2.0 * Math.PI : direction;
                        Add(DxfBlockPropertiesTableColumn.Angle(polar), "Polar", Angle(direction));
                        break;
                    case DxfBlockXYParameter xy:
                        Add(DxfBlockPropertiesTableColumn.X(xy), "XY", Length(Math.Abs(along.X)));
                        Add(DxfBlockPropertiesTableColumn.Y(xy), "XY", Length(Math.Abs(along.Y)));
                        break;
                    case DxfBlockPointParameter point:
                        GeoPoint3 at = element.Base ?? block.Origin;
                        Add(DxfBlockPropertiesTableColumn.X(point), "Point", Length(at.X - block.Origin.X));
                        Add(DxfBlockPropertiesTableColumn.Y(point), "Point", Length(at.Y - block.Origin.Y));
                        break;
                    case DxfBlockRotationParameter rotation:
                        Add(DxfBlockPropertiesTableColumn.Angle(rotation), "Rotation", Angle(0.0));
                        break;
                    default:
                        if (element.Kind == DxfBlockElementKind.Visibility)
                        {
                            Add(
                                DxfBlockPropertiesTableColumn.Visibility(block),
                                "Visibility",
                                block.GetVisibilityStates().Select(s => s.Name).FirstOrDefault() ?? string.Empty
                            );
                        }

                        break;
                }
            }

            foreach (DxfBlockConstraintParameter parameter in block.ConstraintParameters)
            {
                bool angle = parameter.Type == DxfConstraintParameterType.Angular;
                Add(
                    DxfBlockPropertiesTableColumn.Distance(parameter),
                    parameter.Type == DxfConstraintParameterType.Diametric ? "Diameter" : parameter.Type.ToString(),
                    angle ? Angle(parameter.Distance) : Length(parameter.Distance)
                );
                found[found.Count - 1].IsConstraint = true;
            }

            foreach (DxfBlockUserParameter parameter in block.UserParameters.Where(TakesColumn))
            {
                Add(DxfBlockPropertiesTableColumn.UserParameter(parameter), "User", ShownOf(parameter));
            }

            foreach (DxfAttributeDefinition definition in block.OfType<DxfAttributeDefinition>())
            {
                if (!definition.IsErased && !definition.Constant)
                {
                    Add(
                        DxfBlockPropertiesTableColumn.Attribute(definition),
                        "Attribute",
                        definition.TextString ?? string.Empty
                    );
                }
            }

            return found;
        }

        private static void Move<T>(List<T> list, int from, int to)
        {
            T moved = list[from];
            list.RemoveAt(from);
            list.Insert(to, moved);
        }

        private sealed class Origin
        {
            internal Origin(int id)
            {
                Id = id;
            }

            internal int Id { get; }

            internal bool Blank { get; set; }

            internal Dictionary<CadBlockTableColumn, object> Values { get; } =
                new Dictionary<CadBlockTableColumn, object>();
        }
    }
}
