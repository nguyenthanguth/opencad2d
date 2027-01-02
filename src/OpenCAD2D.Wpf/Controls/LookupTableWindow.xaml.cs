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
        private const double RowHeight = 24.0;

        // The rows below the last one in view whose cells are made too, so that Tab and Enter find the next one.
        private const int RowsAhead = 20;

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
                MessageBox.Show(
                    dialog,
                    CadUiLanguage.Show(text),
                    CadUiLanguage.Show(model.Title),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning
                ) == MessageBoxResult.Yes;
            dialog.ShowDialog();
        }

        // The columns built and the cells of each row, kept so that a row added builds its own cells alone.
        private readonly List<CadLookupColumn> _built = new List<CadLookupColumn>();
        private readonly TableCells _cells = new TableCells();
        private readonly List<Control[]> _footers = new List<Control[]>();
        private bool _filling;

        // The rows whose cells are made: those down to the lowest one scrolled to, and some beyond. A row of two cells takes
        // over a millisecond to make and lay out, so a table of 1000 rows made whole took 1.5 s to open, 0.1 s as it is.
        private int _reach = RowsAhead;

        private void Build()
        {
            (int Row, int Column)? had = (Keyboard.FocusedElement as Control)?.Tag as ValueTuple<int, int>?;
            bool anew = _built.Count == 0 || !_built.SequenceEqual(Model.Columns);

            if (anew)
            {
                Head();
            }

            if (anew && had.HasValue)
            {
                _reach = Math.Max(_reach, had.Value.Row + RowsAhead);
            }

            int rows = Model.Rows.Count;
            Sync((cell, r, c, text) => Fill(cell, c, text));

            foreach (Grid grid in new[] { Inputs, Lookups })
            {
                while (grid.RowDefinitions.Count > rows + 3)
                {
                    grid.RowDefinitions.RemoveAt(grid.RowDefinitions.Count - 1);
                }

                while (grid.RowDefinitions.Count < rows + 3)
                {
                    grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(RowHeight) });
                }
            }

            foreach (Control[] footer in _footers)
            {
                Grid.SetRow(footer[0], rows + 1);
                Grid.SetRow(footer[1], rows + 2);
            }

            if (anew && had.HasValue)
            {
                _cells.Focus(had.Value.Row, had.Value.Column);
            }
        }

        // Brings the cells in step with the rows as far down as they are made.
        private void Sync(Action<Control, int, int, string> fill)
        {
            _filling = true;
            _cells.Sync(
                Model.Rows.Take(_reach).ToList(),
                _built.Count,
                (r, c, text) => Cell(r, c, _built[c], text),
                fill,
                (cell, r, c) => TableCells.Place(_built[c].IsLookup ? Lookups : Inputs, cell, r + 1, ColumnOf(c))
            );
            _filling = false;
        }

        // Makes the cells down to a row and some beyond. Those there are left as they are: one may hold what is being typed.
        private void Reach(int row)
        {
            if (row + RowsAhead > _reach)
            {
                _reach = row + RowsAhead;
                Sync((cell, r, c, text) => { });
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
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(RowHeight) });
            }

            _built.AddRange(Model.Columns);

            for (int c = 0; c < _built.Count; c++)
            {
                CadLookupColumn column = _built[c];
                Grid grid = column.IsLookup ? Lookups : Inputs;
                double width = column.IsLookup ? LookupWidth : CellWidth;
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
                TableCells.Place(grid, Heading(c, column), 0, ColumnOf(c));

                if (column.IsLookup)
                {
                    var footer = new Control[] { Unmatched(column), Reverse(column) };
                    TableCells.Place(grid, footer[0], 1, ColumnOf(c));
                    TableCells.Place(grid, footer[1], 2, ColumnOf(c));
                    _footers.Add(footer);
                }
            }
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
            TableCells.Item(menu, CadTexts.Get("ui.lookup-table.sort"), () => Model.Sort(c));
            menu.Items.Add(new Separator());
            TableCells.Item(menu, CadTexts.Get("ui.lookup-table.delete-property-column"), () => Model.DeleteColumn(c));
            TableCells.Item(menu, CadTexts.Get("ui.lookup-table.clear-contents"), () => Model.ClearColumn(c));
            heading.ContextMenu = menu;
            return heading;
        }

        // A cell typed, or for a flip and a visibility state one chosen from a list.
        private Control Cell(int r, int c, CadLookupColumn column, string text)
        {
            Control cell;

            if (column.Choices == null)
            {
                TextBox box = TableCells.Box(this, text);
                box.LostKeyboardFocus += (sender, e) => Commit(box);
                box.PreviewKeyDown += (sender, e) =>
                {
                    if (e.Key == Key.Enter)
                    {
                        Commit(box);
                        _cells.Focus(Math.Min(r + 1, Model.Rows.Count - 1), c);
                        e.Handled = true;
                    }
                };
                cell = box;
            }
            else
            {
                var list = new ComboBox { Style = (Style)FindResource("GhComboBox") };
                TableCells.Fill(list, text, column.Choices);
                list.SelectionChanged += (sender, e) =>
                {
                    if (!_filling && list.SelectedItem is string chosen)
                    {
                        Model.SetCell(r, c, chosen);
                    }
                };
                cell = list;
            }

            System.Windows.Automation.AutomationProperties.SetName(cell, column.Name + " " + (r + 1));
            cell.ContextMenu = _cells.RowMenu(Model);
            return cell;
        }

        private void Fill(Control cell, int column, string text)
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
                TableCells.Fill((ComboBox)cell, text, _built[column].Choices);
            }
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

        private TextBox Unmatched(CadLookupColumn column)
        {
            TextBox box = TableCells.Box(this, column.Unmatched);
            box.Foreground = Theme("GhTextMuted");
            box.ToolTip = CadUiLanguage.Show(CadTexts.Get("ui.lookup-table.tip.what-the-property-reads-when-no"));
            box.TextChanged += (sender, e) => column.Unmatched = box.Text;
            return box;
        }

        private ComboBox Reverse(CadLookupColumn column)
        {
            var box = new ComboBox { Style = (Style)FindResource("GhComboBox") };
            box.Items.Add(CadTexts.Get("ui.lookup-table.allow-reverse-lookup"));
            box.Items.Add(CadTexts.Get("ui.lookup-table.read-only"));
            box.SelectedIndex = column.ReverseLookup ? 0 : 1;
            box.SelectionChanged += (sender, e) => column.ReverseLookup = box.SelectedIndex == 0;
            return box;
        }

        // The two sides scroll their rows together, and the rows scrolled to get their cells.
        private void OnScroll(object sender, ScrollChangedEventArgs e)
        {
            Reach((int)Math.Ceiling((e.VerticalOffset + e.ViewportHeight) / RowHeight));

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
                Reach(row);
                UpdateLayout();
                _cells.Focus(row, column);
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
