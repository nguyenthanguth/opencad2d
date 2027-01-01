using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The cells of the tables of the Block Editor's dialogs, the Property Lookup Table and the Block Properties Table: their
    /// boxes and lists, and the rows of them kept in step with the rows of text, so that a row added makes its own cells alone.
    /// </summary>
    internal sealed class TableCells
    {
        private readonly List<Control[]> _rows = new List<Control[]>();

        private ContextMenu _rowMenu;

        /// <summary>
        /// The menu of the rows, one for every cell and its row read off the cell it is opened on: a menu of its own for each
        /// of the 400 cells of a table of 200 rows took 0.3 s of the dialog's opening.
        /// </summary>
        internal ContextMenu RowMenu(CellTableViewModel model)
        {
            if (_rowMenu != null)
            {
                return _rowMenu;
            }

            var menu = new ContextMenu();
            int Row() => (((int Row, int Column))((Control)menu.PlacementTarget).Tag).Row;
            Item(menu, CadTexts.Get("ui.table-cells.insert-row"), () => model.InsertRow(Row()));
            Item(menu, CadTexts.Get("ui.table-cells.delete-row"), () => model.DeleteRow(Row()));
            Item(menu, CadTexts.Get("ui.table-cells.clear-contents"), () => model.ClearRow(Row()));
            menu.Items.Add(new Separator());
            Item(menu, CadTexts.Get("ui.table-cells.move-up"), () => model.MoveRow(Row(), -1));
            Item(menu, CadTexts.Get("ui.table-cells.move-down"), () => model.MoveRow(Row(), 1));
            _rowMenu = menu;
            return menu;
        }

        /// <summary>The number of rows of cells made.</summary>
        internal int Count => _rows.Count;

        /// <summary>The cells of a row.</summary>
        internal Control[] Row(int row) => _rows[row];

        /// <summary>Forgets the cells, their grid cleared by the caller.</summary>
        internal void Clear() => _rows.Clear();

        /// <summary>
        /// Brings the cells in step with the rows: the rows gone taken out, those there filled anew, the new ones made. A cell's
        /// Tag is its (row, column), and Tab goes across a row and on to the next.
        /// </summary>
        internal void Sync(
            IReadOnlyList<IReadOnlyList<string>> values,
            int columns,
            Func<int, int, string, Control> make,
            Action<Control, int, int, string> fill,
            Action<Control, int, int> place
        )
        {
            while (_rows.Count > values.Count)
            {
                foreach (Control cell in _rows[_rows.Count - 1])
                {
                    ((Panel)cell.Parent).Children.Remove(cell);
                }

                _rows.RemoveAt(_rows.Count - 1);
            }

            for (int r = 0; r < _rows.Count; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    fill(_rows[r][c], r, c, values[r][c]);
                }
            }

            while (_rows.Count < values.Count)
            {
                var row = new Control[columns];
                int r = _rows.Count;

                for (int c = 0; c < columns; c++)
                {
                    row[c] = make(r, c, values[r][c]);
                    row[c].Tag = (r, c);

                    // Tab goes across the row and on to the next, not down the column the cells were made in.
                    row[c].TabIndex = r * columns + c;
                    place(row[c], r, c);
                }

                _rows.Add(row);
            }
        }

        /// <summary>Gives a cell the keyboard, where there is one there.</summary>
        internal void Focus(int row, int column)
        {
            if (row >= 0 && row < _rows.Count && column >= 0 && column < _rows[row].Length)
            {
                _rows[row][column].Focus();
            }
        }

        internal static void Place(Grid grid, UIElement element, int row, int column)
        {
            Grid.SetRow(element, row);
            Grid.SetColumn(element, column);
            grid.Children.Add(element);
        }

        internal static TextBox Box(FrameworkElement theme, string text) =>
            new TextBox
            {
                Text = text,
                Background = (Brush)theme.FindResource("GhInput"),
                Foreground = (Brush)theme.FindResource("GhText"),
                CaretBrush = (Brush)theme.FindResource("GhText"),
                BorderBrush = (Brush)theme.FindResource("GhBorder"),
                BorderThickness = new Thickness(0, 0, 1, 1),
                Padding = new Thickness(4, 2, 4, 2),
                VerticalContentAlignment = VerticalAlignment.Center,
            };

        internal static void Item(ContextMenu menu, string header, Action run)
        {
            var item = new MenuItem { Header = header };
            item.Click += (sender, e) => run();
            menu.Items.Add(item);
        }

        // The choices, and what the cell holds where it is none of them, so that it is seen until another is chosen.
        internal static void Fill(ComboBox list, string text, IReadOnlyList<string> choices)
        {
            string[] items =
                choices.Contains(text) || text.Length == 0
                    ? choices.ToArray()
                    : choices.Concat(new[] { text }).ToArray();

            if (!list.Items.Cast<string>().SequenceEqual(items))
            {
                list.Items.Clear();

                foreach (string item in items)
                {
                    list.Items.Add(item);
                }
            }

            list.SelectedItem = text.Length == 0 ? null : text;
        }
    }
}
