using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// What the Property Lookup Table and the Block Properties Table share: rows of cells of text with a blank row last to be
    /// typed in, rows inserted, deleted, cleared, moved and sorted, a column cleared, and the line under the table.
    /// </summary>
    public abstract class CellTableViewModel : ObservableObject
    {
        private string _status = string.Empty;

        internal CellTableViewModel() { }

        /// <summary>Raised when the rows or the columns have changed otherwise than by typing in a cell.</summary>
        public event EventHandler Changed;

        /// <summary>Gets the rows; the last is blank, to be typed in.</summary>
        public IReadOnlyList<IReadOnlyList<string>> Rows => Cells.ToList();

        /// <summary>Gets the line under the table: what Audit or a value typed found.</summary>
        public string Status
        {
            get => _status;
            private protected set => Set(ref _status, value);
        }

        /// <summary>Gets or sets how OK asks "Close dialog anyway?" of a table with errors; unset answers no.</summary>
        public Func<string, bool> ConfirmClose { get; set; }

        /// <summary>The rows of the request the table is over, edited in place.</summary>
        private protected abstract IList<List<string>> Cells { get; }

        /// <summary>The number of columns of the table.</summary>
        private protected abstract int Width { get; }

        /// <summary>Types a value into a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="text">The text.</param>
        public void SetCell(int row, int column, string text)
        {
            if (Cells[row][column] == text)
            {
                return;
            }

            Cells[row][column] = text;
            Status = Said(row, column, text);

            if (KeepBlankRow())
            {
                OnRows();
            }
        }

        /// <summary>Clear contents of a column.</summary>
        /// <param name="column">The column.</param>
        public void ClearColumn(int column)
        {
            foreach (List<string> row in Cells)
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
            Cells.Insert(row, Blank());
            OnChanged();
        }

        /// <summary>Delete row.</summary>
        /// <param name="row">The row.</param>
        public void DeleteRow(int row)
        {
            Cells.RemoveAt(row);
            KeepBlankRow();
            OnChanged();
        }

        /// <summary>Clear contents of a row.</summary>
        /// <param name="row">The row.</param>
        public void ClearRow(int row)
        {
            Cells[row] = Blank();
            KeepBlankRow();
            OnChanged();
        }

        /// <summary>Move up or down: a row one place, the blank last row left where it is.</summary>
        /// <param name="row">The row.</param>
        /// <param name="by">-1 up, 1 down.</param>
        public void MoveRow(int row, int by)
        {
            int to = row + by;

            if (to < 0 || to >= Cells.Count - 1 || row >= Cells.Count - 1)
            {
                return;
            }

            List<string> moved = Cells[row];
            Cells.RemoveAt(row);
            Cells.Insert(to, moved);
            OnChanged();
        }

        /// <summary>Sort: the rows by a column, numbers by size, the blank row left last.</summary>
        /// <param name="column">The column.</param>
        public void Sort(int column)
        {
            // OrderBy is stable: rows that are equal keep their order.
            List<List<string>> sorted = Cells
                .Take(Cells.Count - 1)
                .OrderBy(cells => Number(cells[column]))
                .ThenBy(cells => cells[column], StringComparer.OrdinalIgnoreCase)
                .ToList();

            for (int i = 0; i < sorted.Count; i++)
            {
                Cells[i] = sorted[i];
            }

            OnChanged();
        }

        /// <summary>The line said of a value just typed into a cell; empty for nothing to say.</summary>
        private protected abstract string Said(int row, int column, string text);

        /// <summary>A blank row stands last, to be typed in; true where one was added.</summary>
        private protected bool KeepBlankRow()
        {
            if (Cells.Count > 0 && Cells[Cells.Count - 1].All(string.IsNullOrWhiteSpace))
            {
                return false;
            }

            Cells.Add(Blank());
            return true;
        }

        private protected void OnChanged()
        {
            Status = string.Empty;
            OnRows();
        }

        private protected void OnRows() => Changed?.Invoke(this, EventArgs.Empty);

        private static double Number(string cell) =>
            double.TryParse(cell.Split(',')[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                ? value
                : double.MaxValue;

        /// <summary>A row of empty cells.</summary>
        private protected List<string> Blank() => Enumerable.Repeat(string.Empty, Width).ToList();
    }
}
