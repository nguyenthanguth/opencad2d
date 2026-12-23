using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// AutoCAD's Property Lookup Table, which BLOOKUPTABLE and BACTION Lookup show: the input properties on the left, the
    /// lookup properties on the right, a row of cells for each lookup, Add Properties, Audit, OK and Cancel. Under a lookup
    /// column stand what it shows when no row fits, and whether it can be chosen from. Tab and Enter go to the next cell; a
    /// right click on a row or a heading gives its menu. Its logic is <see cref="LookupTableViewModel"/>.
    /// </summary>
    public partial class LookupTableWindow : Window
    {
        private const double CellWidth = 110.0;
        private const double LookupWidth = 168.0;

        /// <summary>Makes the dialog over its view model.</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public LookupTableWindow(LookupTableViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
            model.Changed += (sender, e) => Build();
            Build();
        }

        /// <summary>Gets the view model.</summary>
        public LookupTableViewModel Model { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the dialog over a window.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="model">The view model.</param>
        public static void Show(Window owner, LookupTableViewModel model)
        {
            var dialog = new LookupTableWindow(model);

            if (owner != null && owner.IsVisible)
            {
                dialog.Owner = owner;
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            model.ConfirmClose = text =>
                MessageBox.Show(dialog, text, model.Title, MessageBoxButton.YesNo, MessageBoxImage.Warning)
                == MessageBoxResult.Yes;
            dialog.ShowDialog();
        }

        // The columns built and the cells of each row, kept so that a row added builds its own cells alone.
        private readonly List<CadLookupColumn> _built = new List<CadLookupColumn>();
        private readonly List<Control[]> _cells = new List<Control[]>();
        private readonly List<Control[]> _footers = new List<Control[]>();
        private bool _filling;

        private void Build()
        {
            (int Row, int Column)? had = (Keyboard.FocusedElement as Control)?.Tag as ValueTuple<int, int>?;
            bool anew = _built.Count == 0 || !_built.SequenceEqual(Model.Columns);

            if (anew)
            {
                Head();
            }

            IReadOnlyList<IReadOnlyList<string>> values = Model.Rows;
            int rows = values.Count;
            _filling = true;

            while (_cells.Count > rows)
            {
                foreach (Control cell in _cells[_cells.Count - 1])
                {
                    ((Grid)cell.Parent).Children.Remove(cell);
                }

                _cells.RemoveAt(_cells.Count - 1);
            }

            for (int r = 0; r < _cells.Count; r++)
            {
                for (int c = 0; c < _built.Count; c++)
                {
                    Fill(_cells[r][c], values[r][c]);
                }
            }

            while (_cells.Count < rows)
            {
                var row = new Control[_built.Count];
                int r = _cells.Count;

                for (int c = 0; c < _built.Count; c++)
                {
                    CadLookupColumn column = _built[c];
                    row[c] = Cell(r, c, column, values[r][c]);

                    // Tab goes across the row and on to the next, not down the column the cells were made in.
                    row[c].TabIndex = r * _built.Count + c;
                    Place(column.IsLookup ? Lookups : Inputs, row[c], r + 1, ColumnOf(c));
                }

                _cells.Add(row);
            }

            _filling = false;

            foreach (Grid grid in new[] { Inputs, Lookups })
            {
                while (grid.RowDefinitions.Count > rows + 3)
                {
                    grid.RowDefinitions.RemoveAt(grid.RowDefinitions.Count - 1);
                }

                while (grid.RowDefinitions.Count < rows + 3)
                {
                    grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
                }
            }

            foreach (Control[] footer in _footers)
            {
                Grid.SetRow(footer[0], rows + 1);
                Grid.SetRow(footer[1], rows + 2);
            }

            if (anew && had.HasValue)
            {
                Focus(had.Value.Row, had.Value.Column);
            }
        }

        // The column of a property within its side's grid.
        private int ColumnOf(int c) => _built.Take(c).Count(other => other.IsLookup == _built[c].IsLookup);

        // The headings, and what stands under each lookup column, over no rows.
        private void Head()
        {
            _built.Clear();
            _cells.Clear();
            _footers.Clear();

            foreach (Grid grid in new[] { Inputs, Lookups })
            {
                grid.Children.Clear();
                grid.RowDefinitions.Clear();
                grid.ColumnDefinitions.Clear();
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
            }

            _built.AddRange(Model.Columns);

            for (int c = 0; c < _built.Count; c++)
            {
                CadLookupColumn column = _built[c];
                Grid grid = column.IsLookup ? Lookups : Inputs;
                double width = column.IsLookup ? LookupWidth : CellWidth;
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
                Place(grid, Heading(c, column), 0, ColumnOf(c));

                if (column.IsLookup)
                {
                    var footer = new Control[] { Unmatched(column), Reverse(column) };
                    Place(grid, footer[0], 1, ColumnOf(c));
                    Place(grid, footer[1], 2, ColumnOf(c));
                    _footers.Add(footer);
                }
            }
        }

        private static void Place(Grid grid, UIElement element, int row, int column)
        {
            Grid.SetRow(element, row);
            Grid.SetColumn(element, column);
            grid.Children.Add(element);
        }

        private Brush Theme(string key) => (Brush)FindResource(key);

        private FrameworkElement Heading(int c, CadLookupColumn column)
        {
            var heading = new Border
            {
                Background = Theme("GhHeader"),
                BorderBrush = Theme("GhBorder"),
                BorderThickness = new Thickness(0, 0, 1, 1),
                Child = new TextBlock
                {
                    Text = column.Name,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(6, 3, 6, 3),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                },
                ToolTip = column.Parameter + " (" + column.Type + ")",
            };
            var menu = new ContextMenu();
            Item(menu, "Sort", () => Model.Sort(c));
            menu.Items.Add(new Separator());
            Item(menu, "Delete property column", () => Model.DeleteColumn(c));
            Item(menu, "Clear contents", () => Model.ClearColumn(c));
            heading.ContextMenu = menu;
            return heading;
        }

        private TextBox Box(string text) =>
            new TextBox
            {
                Text = text,
                Background = Theme("GhInput"),
                Foreground = Theme("GhText"),
                CaretBrush = Theme("GhText"),
                BorderBrush = Theme("GhBorder"),
                BorderThickness = new Thickness(0, 0, 1, 1),
                Padding = new Thickness(4, 2, 4, 2),
                VerticalContentAlignment = VerticalAlignment.Center,
            };

        // A cell typed, or for a flip and a visibility state one chosen from a list.
        private Control Cell(int r, int c, CadLookupColumn column, string text)
        {
            Control cell;

            if (column.Choices == null)
            {
                TextBox box = Box(text);
                box.LostKeyboardFocus += (sender, e) => Commit(box);
                box.PreviewKeyDown += (sender, e) =>
                {
                    if (e.Key == Key.Enter)
                    {
                        Commit(box);
                        Focus(Math.Min(r + 1, Model.Rows.Count - 1), c);
                        e.Handled = true;
                    }
                };
                cell = box;
            }
            else
            {
                var list = new ComboBox { Style = (Style)FindResource("GhComboBox") };
                Fill(list, text, column);
                list.SelectionChanged += (sender, e) =>
                {
                    if (!_filling && list.SelectedItem is string chosen)
                    {
                        Model.SetCell(r, c, chosen);
                    }
                };
                cell = list;
            }

            cell.Tag = (r, c);
            System.Windows.Automation.AutomationProperties.SetName(cell, column.Name + " " + (r + 1));
            var menu = new ContextMenu();
            Item(menu, "Insert row", () => Model.InsertRow(r));
            Item(menu, "Delete row", () => Model.DeleteRow(r));
            Item(menu, "Clear contents", () => Model.ClearRow(r));
            menu.Items.Add(new Separator());
            Item(menu, "Move up", () => Model.MoveRow(r, -1));
            Item(menu, "Move down", () => Model.MoveRow(r, 1));
            cell.ContextMenu = menu;
            return cell;
        }

        private void Fill(Control cell, string text)
        {
            if (cell is TextBox box)
            {
                if (box.Text != text)
                {
                    box.Text = text;
                }
            }
            else
            {
                Fill((ComboBox)cell, text, _built[(((int, int))cell.Tag).Item2]);
            }
        }

        // The choices, and what the cell holds where it is none of them, so that it is seen until another is chosen.
        private static void Fill(ComboBox list, string text, CadLookupColumn column)
        {
            string[] items =
                column.Choices.Contains(text) || text.Length == 0
                    ? column.Choices.ToArray()
                    : column.Choices.Concat(new[] { text }).ToArray();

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

        private void Commit(TextBox box)
        {
            var (row, column) = ((int, int))box.Tag;

            // A box of a row or a column already taken out has nothing to say.
            if (row < Model.Rows.Count && column < Model.Columns.Count && box.Parent != null)
            {
                Model.SetCell(row, column, box.Text);
            }
        }

        private void Focus(int row, int column)
        {
            if (row >= 0 && row < _cells.Count && column >= 0 && column < _cells[row].Length)
            {
                _cells[row][column].Focus();
            }
        }

        private TextBox Unmatched(CadLookupColumn column)
        {
            TextBox box = Box(column.Unmatched);
            box.Foreground = Theme("GhTextMuted");
            box.ToolTip = "What the property reads when no row fits";
            box.TextChanged += (sender, e) => column.Unmatched = box.Text;
            return box;
        }

        private ComboBox Reverse(CadLookupColumn column)
        {
            var box = new ComboBox { Style = (Style)FindResource("GhComboBox") };
            box.Items.Add("Allow reverse lookup");
            box.Items.Add("Read only");
            box.SelectedIndex = column.ReverseLookup ? 0 : 1;
            box.SelectionChanged += (sender, e) => column.ReverseLookup = box.SelectedIndex == 0;
            return box;
        }

        private static void Item(ContextMenu menu, string header, Action run)
        {
            var item = new MenuItem { Header = header };
            item.Click += (sender, e) => run();
            menu.Items.Add(item);
        }

        // The two sides scroll their rows together.
        private void OnScroll(object sender, ScrollChangedEventArgs e)
        {
            if (e.VerticalChange != 0.0)
            {
                (ReferenceEquals(sender, InputScroll) ? LookupScroll : InputScroll).ScrollToVerticalOffset(
                    e.VerticalOffset
                );
            }
        }

        private void OnAudit(object sender, RoutedEventArgs e)
        {
            Model.Audit(out int row, out int column);

            if (row >= 0)
            {
                Focus(row, column);
            }
        }

        private void OnAddProperties(object sender, RoutedEventArgs e) =>
            new AddPropertiesWindow(Model) { Owner = this }.ShowDialog();

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            // A cell still being typed is taken first.
            if (Keyboard.FocusedElement is TextBox box && box.Tag != null)
            {
                Commit(box);
            }

            if (Model.Ok())
            {
                Close();
            }
        }

        private void OnClose(object sender, RoutedEventArgs e) => Close();
    }
}
