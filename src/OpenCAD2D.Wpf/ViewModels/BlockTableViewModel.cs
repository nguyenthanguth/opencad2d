using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The logic of the Block Properties Table of BTABLE, as AutoCAD 2021's: the columns, the rows, the default value of a
    /// column, whether the block's properties must match a row, Add Properties, Audit, then OK. The block is changed by OK
    /// alone, one undo step.
    /// </summary>
    public sealed class BlockTableViewModel : CellTableViewModel
    {
        /// <summary>What the default value of a column reads where it keeps the value it had.</summary>
        // not translated: compared by value; what is listed is the text of the language files.
        public const string LastValue = "Last Value";

        private static readonly string LastValueText = CadTexts.Get("ui.block-table.last-value");

        // The word as the screen asks for it in its language.
        internal string LastValueShown => LastValueText;

        private const int Listed = 6;

        private readonly CadBlockTableRequest _request;
        private IReadOnlyList<CadBlockTableFault> _faults = Array.Empty<CadBlockTableFault>();

        /// <summary>Makes the dialog's logic over the request of BTABLE; a table with faults lists them at once.</summary>
        /// <param name="request">The request.</param>
        /// <exception cref="ArgumentNullException">Thrown when the request is null.</exception>
        public BlockTableViewModel(CadBlockTableRequest request)
        {
            _request = request ?? throw new ArgumentNullException(nameof(request));
            KeepBlankRow();

            if (_request.Columns.Count > 0 && _request.Rows.Count > 1)
            {
                Audit();
            }
        }

        /// <summary>Gets the title of the dialog.</summary>
        public string Title => CadTexts.Get("ui.block-table.title.block-properties-table");

        /// <summary>Gets the name of the property a block reference shows the table by.</summary>
        public string TableName => _request.Name;

        /// <summary>Gets the columns, in their order.</summary>
        public IReadOnlyList<CadBlockTableColumn> Columns => _request.Columns;

        /// <summary>Gets the properties that Add Properties offers.</summary>
        public IReadOnlyList<CadBlockTableColumn> Available => _request.Available;

        /// <summary>Gets the faults the last Audit found, whose cells the window frames.</summary>
        public IReadOnlyList<CadBlockTableFault> Faults => _faults;

        /// <summary>Gets or sets "Block properties must match a row in the table".</summary>
        public bool MustMatch
        {
            get => _request.MustMatch;
            set
            {
                if (_request.MustMatch != value)
                {
                    _request.MustMatch = value;
                    Raise(nameof(MustMatch));
                }
            }
        }

        private protected override IList<List<string>> Cells => _request.Rows;

        private protected override int Width => _request.Columns.Count;

        /// <summary>Whether a cell is typed over (<see cref="CadBlockTableRequest.CanEdit"/>).</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <returns>Whether it takes what is typed.</returns>
        public bool CanEdit(int row, int column) => _request.CanEdit(row, column);

        /// <summary>The values the default value of a column is chosen from: Last Value, then the values its cells hold.</summary>
        /// <param name="column">The column.</param>
        /// <returns>The choices.</returns>
        public IReadOnlyList<string> DefaultChoices(int column)
        {
            IEnumerable<string> values = _request.Columns[column].Choices
                ?? (IEnumerable<string>)_request.Rows.Select(r => r[column]).Where(c => !string.IsNullOrWhiteSpace(c));
            return new[] { LastValueText }.Concat(values.Distinct(StringComparer.Ordinal)).ToList();
        }

        /// <summary>The default value of a column as the window shows it.</summary>
        /// <param name="column">The column.</param>
        /// <returns>The value, or Last Value.</returns>
        public string DefaultOf(int column) =>
            _request.Columns[column].DefaultValue.Length == 0 ? LastValueText : _request.Columns[column].DefaultValue;

        /// <summary>Sets what a column takes where no row matches.</summary>
        /// <param name="column">The column.</param>
        /// <param name="text">The value; empty or Last Value to keep the value it had.</param>
        public void SetDefault(int column, string text) =>
            _request.Columns[column].DefaultValue =
                text == null || text == LastValue || text == CadUiLanguage.Show(LastValueText) ? string.Empty : text;

        /// <summary>Audit: every fault listed under the table.</summary>
        public void Audit()
        {
            _faults = _request.Audit();
            var lines = _faults.Take(Listed).Select(f => f.Message).ToList();

            if (_faults.Count > Listed)
            {
                lines.Add(CadTexts.Format("ui.block-table.and-more", (_faults.Count - Listed)));
            }

            Status =
                _faults.Count == 0
                    ? CadTexts.Get("ui.block-table.no-errors-found")
                    : lines.Aggregate((said, next) => CadTexts.Join(said, "\n", next));
            OnRows();
        }

        /// <summary>OK: true when the dialog may close; a table with errors is not saved.</summary>
        /// <returns>Whether to close.</returns>
        public bool Ok()
        {
            Audit();

            if (_faults.Count == 0)
            {
                _request.Action = CadDialogAction.Ok;
                return true;
            }

            return ConfirmClose != null
                && ConfirmClose(CadTexts.Format("ui.block-table.the-table-is-not-saved-close", Status));
        }

        /// <summary>Puts properties into the table.</summary>
        /// <param name="columns">Some of <see cref="Available"/>.</param>
        public void Add(IEnumerable<CadBlockTableColumn> columns)
        {
            foreach (CadBlockTableColumn column in columns.ToList())
            {
                _request.AddColumn(column);
            }

            KeepBlankRow();
            Reshaped();
        }

        /// <summary>
        /// New Parameter (fx): makes a user parameter and its column (<see cref="CadBlockTableRequest.NewParameter"/>); why it
        /// has no column is said under the table.
        /// </summary>
        /// <param name="name">The name.</param>
        /// <param name="value">The value or expression.</param>
        /// <param name="type">The type.</param>
        /// <param name="showProperties">Display in Properties palette.</param>
        /// <returns>Null where the parameter was made, else the words of the refusal.</returns>
        public string NewParameter(
            string name,
            string value,
            GeometryHelper.Dxf.DxfUserParameterType type,
            bool showProperties
        )
        {
            string note;

            try
            {
                note = _request.NewParameter(name, value, type, showProperties);
            }
            catch (ArgumentException e)
            {
                return e.Message;
            }

            KeepBlankRow();
            Reshaped();
            Status = note ?? string.Empty;
            return null;
        }

        /// <summary>Delete property column.</summary>
        /// <param name="column">The column.</param>
        public void DeleteColumn(int column)
        {
            _request.RemoveColumn(_request.Columns[column]);
            Reshaped();
        }

        /// <summary>Moves a column one place.</summary>
        /// <param name="column">The column.</param>
        /// <param name="by">-1 left, 1 right.</param>
        public void MoveColumn(int column, int by)
        {
            _request.MoveColumn(column, column + by);
            Reshaped();
        }

        /// <summary>
        /// Pastes text of rows parted by line ends and cells by tabs, as a spreadsheet copies them, from a cell on: rows are
        /// added as they are needed, what reaches past the last column or falls on a cell not typed over is left out.
        /// </summary>
        /// <param name="row">The row of the first cell.</param>
        /// <param name="column">The column of the first cell.</param>
        /// <param name="text">The text.</param>
        /// <exception cref="ArgumentNullException">Thrown when the text is null.</exception>
        public void Paste(int row, int column, string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            List<string> lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').ToList();

            if (lines.Count > 1 && lines[lines.Count - 1].Length == 0)
            {
                lines.RemoveAt(lines.Count - 1);
            }

            for (int i = 0; i < lines.Count; i++)
            {
                while (_request.Rows.Count <= row + i)
                {
                    _request.Rows.Add(Blank());
                }

                string[] cells = lines[i].Split('\t');

                for (int j = 0; j < cells.Length && column + j < Width; j++)
                {
                    if (CanEdit(row + i, column + j))
                    {
                        _request.Rows[row + i][column + j] = cells[j];
                    }
                }
            }

            KeepBlankRow();
            Reshaped();
        }

        private protected override string Said(int row, int column, string text)
        {
            _faults = Array.Empty<CadBlockTableFault>();
            return text.Trim().Length == 0
                ? string.Empty
                : _request.Audit().FirstOrDefault(f => f.Row == row && f.Column == column)?.Message ?? string.Empty;
        }

        private void Reshaped()
        {
            _faults = Array.Empty<CadBlockTableFault>();
            OnChanged();
        }
    }
}
