using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The logic of the Property Lookup Table of BLOOKUPTABLE, as AutoCAD 2021's: the input and lookup properties, the rows,
    /// Add Properties, Audit, then OK. The block is changed by OK alone, one undo step.
    /// </summary>
    public sealed class LookupTableViewModel : CellTableViewModel
    {
        private readonly CadLookupTableRequest _request;

        /// <summary>Makes the dialog's logic over the request of BLOOKUPTABLE.</summary>
        /// <param name="request">The request.</param>
        /// <exception cref="ArgumentNullException">Thrown when the request is null.</exception>
        public LookupTableViewModel(CadLookupTableRequest request)
        {
            _request = request ?? throw new ArgumentNullException(nameof(request));
            KeepBlankRow();
        }

        /// <summary>Gets the title of the dialog.</summary>
        public string Title => CadTexts.Get("ui.lookup-table.title.property-lookup-table");

        /// <summary>Gets the name of the lookup action.</summary>
        public string ActionName => _request.ActionName;

        /// <summary>Gets the columns, the input properties first.</summary>
        public IReadOnlyList<CadLookupColumn> Columns => _request.Columns;

        /// <summary>Gets the properties that Add Properties offers.</summary>
        public IReadOnlyList<CadLookupColumn> Available => _request.Available;

        private protected override IList<List<string>> Cells => _request.Rows;

        private protected override int Width => _request.Columns.Count;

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

            return ConfirmClose != null
                && ConfirmClose(CadTexts.Format("ui.lookup-table.the-table-is-not-saved-close", Status));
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

        private protected override string Said(int row, int column, string text)
        {
            string audit = _request.Audit(out int at, out int of);
            return at == row && of == column && text.Trim().Length > 0 ? audit : string.Empty;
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
        public string Title => CadTexts.Get("ui.lookup-table.title.insertion-cycling-order");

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
