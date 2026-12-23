using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The logic of the Property Lookup Table of BLOOKUPTABLE, as AutoCAD 2021's: the input and lookup properties, the rows,
    /// Add Properties, Audit, then OK. The block is changed by OK alone, one undo step.
    /// </summary>
    public sealed class LookupTableViewModel : ObservableObject
    {
        private readonly CadLookupTableRequest _request;
        private string _status = string.Empty;

        /// <summary>Makes the dialog's logic over the request of BLOOKUPTABLE.</summary>
        /// <param name="request">The request.</param>
        /// <exception cref="ArgumentNullException">Thrown when the request is null.</exception>
        public LookupTableViewModel(CadLookupTableRequest request)
        {
            _request = request ?? throw new ArgumentNullException(nameof(request));
            KeepBlankRow();
        }

        /// <summary>Raised when the rows or the columns have changed otherwise than by typing in a cell.</summary>
        public event EventHandler Changed;

        /// <summary>Gets the title of the dialog.</summary>
        public string Title => "Property Lookup Table";

        /// <summary>Gets the name of the lookup action.</summary>
        public string ActionName => _request.ActionName;

        /// <summary>Gets the columns, the input properties first.</summary>
        public IReadOnlyList<CadLookupColumn> Columns => _request.Columns;

        /// <summary>Gets the rows; the last is blank, to be typed in.</summary>
        public IReadOnlyList<IReadOnlyList<string>> Rows => _request.Rows.ToList();

        /// <summary>Gets the properties that Add Properties offers.</summary>
        public IReadOnlyList<CadLookupColumn> Available => _request.Available;

        /// <summary>Gets the line under the table: what Audit or a value typed found.</summary>
        public string Status
        {
            get => _status;
            private set => Set(ref _status, value);
        }

        /// <summary>Gets or sets how OK asks "Close dialog anyway?" of a table with errors; unset answers no.</summary>
        public Func<string, bool> ConfirmClose { get; set; }

        /// <summary>Types a value into a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="text">The text.</param>
        public void SetCell(int row, int column, string text)
        {
            if (_request.Rows[row][column] == text)
            {
                return;
            }

            _request.Rows[row][column] = text;
            string audit = _request.Audit(out int at, out int of);
            Status = at == row && of == column && text.Trim().Length > 0 ? audit : string.Empty;

            if (KeepBlankRow())
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>Audit: the line under the table, and the cell at fault.</summary>
        /// <param name="row">The row of the cell at fault, -1 for none.</param>
        /// <param name="column">The column of the cell at fault, -1 for none.</param>
        public void Audit(out int row, out int column) => Status = _request.Audit(out row, out column);

        /// <summary>OK: true when the dialog may close; a table with errors is not saved.</summary>
        /// <returns>Whether to close.</returns>
        public bool Ok()
        {
            Audit(out int row, out _);

            if (row < 0)
            {
                _request.Action = CadDialogAction.Ok;
                return true;
            }

            return ConfirmClose != null && ConfirmClose(Status + "\nThe table is not saved. Close dialog anyway?");
        }

        /// <summary>Puts properties into the table.</summary>
        /// <param name="columns">Some of <see cref="Available"/>.</param>
        public void Add(IEnumerable<CadLookupColumn> columns)
        {
            foreach (CadLookupColumn column in columns.ToList())
            {
                _request.AddColumn(column);
            }

            KeepBlankRow();
            OnChanged();
        }

        /// <summary>Delete property column.</summary>
        /// <param name="column">The column.</param>
        public void DeleteColumn(int column)
        {
            _request.RemoveColumn(_request.Columns[column]);
            OnChanged();
        }

        /// <summary>Clear contents of a column.</summary>
        /// <param name="column">The column.</param>
        public void ClearColumn(int column)
        {
            foreach (List<string> row in _request.Rows)
            {
                row[column] = string.Empty;
            }

            KeepBlankRow();
            OnChanged();
        }

        /// <summary>Insert row: a blank row above one.</summary>
        /// <param name="row">The row.</param>
        public void InsertRow(int row)
        {
            _request.Rows.Insert(row, Blank());
            OnChanged();
        }

        /// <summary>Delete row.</summary>
        /// <param name="row">The row.</param>
        public void DeleteRow(int row)
        {
            _request.Rows.RemoveAt(row);
            KeepBlankRow();
            OnChanged();
        }

        /// <summary>Clear contents of a row.</summary>
        /// <param name="row">The row.</param>
        public void ClearRow(int row)
        {
            _request.Rows[row] = Blank();
            KeepBlankRow();
            OnChanged();
        }

        /// <summary>Move up or down: a row one place, the blank last row left where it is.</summary>
        /// <param name="row">The row.</param>
        /// <param name="by">-1 up, 1 down.</param>
        public void MoveRow(int row, int by)
        {
            int to = row + by;

            if (to < 0 || to >= _request.Rows.Count - 1 || row >= _request.Rows.Count - 1)
            {
                return;
            }

            List<string> moved = _request.Rows[row];
            _request.Rows.RemoveAt(row);
            _request.Rows.Insert(to, moved);
            OnChanged();
        }

        /// <summary>Sort: the rows by a column, numbers by size, the blank row left last.</summary>
        /// <param name="column">The column.</param>
        public void Sort(int column)
        {
            // OrderBy is stable: rows that are equal keep their order.
            List<List<string>> sorted = _request
                .Rows.Take(_request.Rows.Count - 1)
                .OrderBy(cells => Number(cells[column]))
                .ThenBy(cells => cells[column], StringComparer.OrdinalIgnoreCase)
                .ToList();

            for (int i = 0; i < sorted.Count; i++)
            {
                _request.Rows[i] = sorted[i];
            }

            OnChanged();
        }

        private static double Number(string cell) =>
            double.TryParse(cell.Split(',')[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                ? value
                : double.MaxValue;

        private List<string> Blank() => _request.Columns.Select(_ => string.Empty).ToList();

        // A blank row stands last, to be typed in; true where one was added.
        private bool KeepBlankRow()
        {
            if (_request.Rows.Count > 0 && _request.Rows[_request.Rows.Count - 1].All(string.IsNullOrWhiteSpace))
            {
                return false;
            }

            _request.Rows.Add(Blank());
            return true;
        }

        private void OnChanged()
        {
            Status = string.Empty;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// The logic of the Insertion Cycling Order dialog of BCYCLEORDER: the grips in order, whether each is cycled through,
    /// Move Up and Move Down, then OK.
    /// </summary>
    public sealed class CycleOrderViewModel : ObservableObject
    {
        private readonly CadCycleOrderRequest _request;
        private IReadOnlyList<CadCycleOrderRow> _rows;
        private CadCycleOrderRow _selected;

        /// <summary>Makes the dialog's logic over the request of BCYCLEORDER.</summary>
        /// <param name="request">The request.</param>
        /// <exception cref="ArgumentNullException">Thrown when the request is null.</exception>
        public CycleOrderViewModel(CadCycleOrderRequest request)
        {
            _request = request ?? throw new ArgumentNullException(nameof(request));
            _rows = request.Rows.ToList();
            _selected = _rows.FirstOrDefault();
            MoveUpCommand = new DelegateCommand(_ => Move(-1), _ => Index > 0);
            MoveDownCommand = new DelegateCommand(_ => Move(1), _ => Index >= 0 && Index < _rows.Count - 1);
        }

        /// <summary>Gets the title of the dialog.</summary>
        public string Title => "Insertion Cycling Order";

        /// <summary>Gets the grips, in the order Ctrl goes through them.</summary>
        public IReadOnlyList<CadCycleOrderRow> Rows => _rows;

        /// <summary>Gets or sets the grip chosen.</summary>
        public CadCycleOrderRow Selected
        {
            get => _selected;
            set
            {
                if (Set(ref _selected, value))
                {
                    RaiseCommands();
                }
            }
        }

        /// <summary>Gets Move Up: the chosen grip one place earlier.</summary>
        public ICommand MoveUpCommand { get; }

        /// <summary>Gets Move Down: the chosen grip one place later.</summary>
        public ICommand MoveDownCommand { get; }

        private int Index => _selected == null ? -1 : _rows.ToList().IndexOf(_selected);

        /// <summary>OK: the block takes the order shown, when the command has its answer.</summary>
        public void Ok() => _request.Action = CadDialogAction.Ok;

        private void Move(int by)
        {
            int from = Index;
            int to = from + by;

            if (from < 0 || to < 0 || to >= _rows.Count)
            {
                return;
            }

            CadCycleOrderRow moved = _selected;
            _request.Rows.RemoveAt(from);
            _request.Rows.Insert(to, moved);
            _rows = _request.Rows.ToList();
            Raise(nameof(Rows));

            // The list lets its choice go when its rows are replaced.
            _selected = moved;
            Raise(nameof(Selected));
            RaiseCommands();
        }

        private void RaiseCommands()
        {
            (MoveUpCommand as DelegateCommand)?.RaiseCanExecuteChanged();
            (MoveDownCommand as DelegateCommand)?.RaiseCanExecuteChanged();
        }
    }
}
