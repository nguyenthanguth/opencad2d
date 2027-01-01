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
    /// AutoCAD's Block Properties Table, which BTABLE shows: Add Properties, New Parameter (fx) and Audit, a row of cells for each row of the
    /// table, "Block properties must match a row in the table", the default value of the column the keyboard was last in, OK
    /// and Cancel. Tab and Enter go to the next cell, Alt+Up and Alt+Down move a row, rows of text paste from a spreadsheet, a
    /// right click on a row or a heading gives its menu. Its logic is <see cref="BlockTableViewModel"/>.
    /// </summary>
    public partial class BlockTableWindow : Window
    {
        private const double FirstWidth = 110.0;
        private const double CellWidth = 90.0;

        private readonly List<CadBlockTableColumn> _built = new List<CadBlockTableColumn>();
        private readonly TableCells _cells = new TableCells();
        private int _column;
        private int _row = -1;
        private bool _filling;

        /// <summary>Makes the dialog over its view model.</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public BlockTableWindow(BlockTableViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
            model.Changed += (sender, e) => Build();
            DefaultBox.LostKeyboardFocus += (sender, e) => CommitDefault();
            Build();
        }

        /// <summary>Gets the view model.</summary>
        public BlockTableViewModel Model { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the dialog over a window.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="model">The view model.</param>
        public static void Show(Window owner, BlockTableViewModel model)
        {
            var dialog = new BlockTableWindow(model);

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

        private void Build()
        {
            (int Row, int Column)? had = (Keyboard.FocusedElement as Control)?.Tag as ValueTuple<int, int>?;
            bool anew = _built.Count == 0 || !_built.SequenceEqual(Model.Columns);

            if (anew)
            {
                Head();
            }

            IReadOnlyList<IReadOnlyList<string>> values = Model.Rows;
            _filling = true;
            _cells.Sync(values, _built.Count, Cell, Fill, (cell, r, c) => TableCells.Place(Table, cell, r + 1, c));
            _filling = false;

            // A table with no column yet has no cell to type in.
            int rows = _built.Count == 0 ? 0 : values.Count;

            while (Table.RowDefinitions.Count > rows + 1)
            {
                Table.RowDefinitions.RemoveAt(Table.RowDefinitions.Count - 1);
            }

            while (Table.RowDefinitions.Count < rows + 1)
            {
                Table.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
            }

            Frame();
            ShowDefault();

            if (anew && had.HasValue)
            {
                _cells.Focus(had.Value.Row, had.Value.Column);
            }
        }

        private void Head()
        {
            _built.Clear();
            _cells.Clear();
            Table.Children.Clear();
            Table.RowDefinitions.Clear();
            Table.ColumnDefinitions.Clear();
            Table.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
            _built.AddRange(Model.Columns);
            _column = Math.Max(0, Math.Min(_column, _built.Count - 1));

            for (int c = 0; c < _built.Count; c++)
            {
                Table.ColumnDefinitions.Add(
                    new ColumnDefinition { Width = new GridLength(c == 0 ? FirstWidth : CellWidth) }
                );
                TableCells.Place(Table, Heading(c, _built[c]), 0, c);
            }
        }

        private FrameworkElement Heading(int c, CadBlockTableColumn column)
        {
            var heading = new Border
            {
                Background = (Brush)FindResource("GhHeader"),
                BorderBrush = (Brush)FindResource("GhBorder"),
                BorderThickness = new Thickness(0, 0, 1, 1),
                Child = new TextBlock
                {
                    Text = column.Name,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(7, 3, 7, 3),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                },
                ToolTip = column.Name + " (" + column.Type + ")",
            };
            heading.MouseDown += (sender, e) => Choose(c);
            var menu = new ContextMenu();
            menu.Opened += (sender, e) => Choose(c);
            TableCells.Item(menu, CadUiLanguage.Show(CadTexts.Get("ui.block-table.sort")), () => Model.Sort(c));
            TableCells.Item(menu, CadUiLanguage.Show(CadTexts.Get("ui.block-table.move-left")), () =>
                Model.MoveColumn(c, -1)
            );
            TableCells.Item(menu, CadUiLanguage.Show(CadTexts.Get("ui.block-table.move-right")), () =>
                Model.MoveColumn(c, 1)
            );
            menu.Items.Add(new Separator());
            TableCells.Item(menu, CadUiLanguage.Show(CadTexts.Get("ui.block-table.delete-property-column")), () =>
                Model.DeleteColumn(c)
            );

            if (!column.IsReadOnly)
            {
                TableCells.Item(menu, CadUiLanguage.Show(CadTexts.Get("ui.block-table.clear-contents")), () =>
                    Model.ClearColumn(c)
                );
            }

            heading.ContextMenu = menu;
            return heading;
        }

        // A cell typed, or for a visibility state one chosen from its states.
        private Control Cell(int r, int c, string text)
        {
            CadBlockTableColumn column = _built[c];
            Control cell;

            if (column.Choices == null)
            {
                TextBox box = TableCells.Box(this, text);
                box.LostKeyboardFocus += (sender, e) => Commit(box);
                DataObject.AddPastingHandler(box, (sender, e) => OnPaste(box, e));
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
                        var (row, at) = ((int, int))list.Tag;
                        Model.SetCell(row, at, chosen);
                    }
                };
                cell = list;
            }

            cell.PreviewKeyDown += OnCellKey;
            cell.GotKeyboardFocus += (sender, e) =>
            {
                Choose(c);
                _row = (((int Row, int Column))cell.Tag).Row;
                Frame();
            };
            System.Windows.Automation.AutomationProperties.SetName(cell, column.Name + " " + (r + 1));
            cell.ContextMenu = _cells.RowMenu(Model);
            SetEditable(cell, r, c);
            return cell;
        }

        private void Fill(Control cell, int row, int column, string text)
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

            SetEditable(cell, row, column);
        }

        // A cell of a constraint parameter the drawing holds is shown greyed and not typed over.
        private void SetEditable(Control cell, int row, int column)
        {
            bool editable = Model.CanEdit(row, column);

            if (cell is TextBox box)
            {
                box.IsReadOnly = !editable;
                box.Foreground = (Brush)FindResource(editable ? "GhText" : "GhTextMuted");
            }
            else
            {
                cell.IsEnabled = editable;
            }
        }

        // The cells the last Audit faulted are framed, those of the row the keyboard is in filled.
        private void Frame()
        {
            for (int r = 0; r < _cells.Count; r++)
            {
                for (int c = 0; c < _built.Count; c++)
                {
                    bool faulty = Model.Faults.Any(f => f.Row == r && (f.Column == c || f.Column < 0));
                    Control cell = _cells.Row(r)[c];
                    cell.BorderBrush = (Brush)FindResource(faulty ? "GhProblem" : "GhBorder");
                    cell.BorderThickness = faulty ? new Thickness(1) : new Thickness(0, 0, 1, 1);

                    if (cell is TextBox)
                    {
                        cell.Background = (Brush)FindResource(r == _row ? "GhSelected" : "GhInput");
                    }
                }
            }
        }

        private void Choose(int column)
        {
            if (_column != column)
            {
                CommitDefault();
                _column = column;
                ShowDefault();
            }
        }

        private void ShowDefault()
        {
            bool any = _column >= 0 && _column < _built.Count;
            DefaultBox.IsEnabled = any;
            DefaultList.IsEnabled = any;
            // "Last Value" is shown in the language; SetDefault takes the word back as it was shown.
            DefaultBox.Text = CadUiLanguage.Show(any ? Model.DefaultOf(_column) : Model.LastValueShown);
            DefaultBox.ToolTip = any
                ? CadUiLanguage.Show(CadTexts.Format("ui.block-table.tip.of-the-column", _built[_column].Name))
                : null;
        }

        private void CommitDefault()
        {
            if (_column >= 0 && _column < Model.Columns.Count && DefaultBox.IsEnabled)
            {
                Model.SetDefault(_column, DefaultBox.Text);
            }
        }

        private void OnDefaultList(object sender, RoutedEventArgs e)
        {
            var menu = new ContextMenu { PlacementTarget = DefaultList };

            foreach (string choice in Model.DefaultChoices(_column))
            {
                string shown = CadUiLanguage.Show(choice);
                TableCells.Item(menu, shown.Replace("_", "__"), () =>
                {
                    DefaultBox.Text = shown;
                    CommitDefault();
                });
            }

            menu.IsOpen = true;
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

        private void OnCellKey(object sender, KeyEventArgs e)
        {
            var cell = (Control)sender;
            var (row, column) = ((int, int))cell.Tag;
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;

            if (key == Key.Enter)
            {
                if (cell is TextBox box)
                {
                    Commit(box);
                }

                _cells.Focus(Math.Min(row + 1, _cells.Count - 1), column);
                e.Handled = true;
            }
            else if ((key == Key.Up || key == Key.Down) && (e.KeyboardDevice.Modifiers & ModifierKeys.Alt) != 0)
            {
                if (cell is TextBox box)
                {
                    Commit(box);
                }

                int by = key == Key.Up ? -1 : 1;
                Model.MoveRow(row, by);
                _cells.Focus(row + by, column);
                e.Handled = true;
            }
        }

        // Rows of text, as a spreadsheet copies them, go into the cells from this one on; one value is typed as usual.
        private void OnPaste(TextBox box, DataObjectPastingEventArgs e)
        {
            if (
                e.DataObject.GetData(DataFormats.UnicodeText) is string text
                && text.IndexOfAny(new[] { '\t', '\n' }) >= 0
            )
            {
                var (row, column) = ((int, int))box.Tag;
                e.CancelCommand();
                Model.Paste(row, column, text);
            }
        }

        private void OnAudit(object sender, RoutedEventArgs e)
        {
            CommitTyped();
            Model.Audit();
            CadBlockTableFault first = Model.Faults.FirstOrDefault(f => f.Row >= 0);

            if (first != null)
            {
                _cells.Focus(first.Row, Math.Max(first.Column, 0));
            }
        }

        private void OnAddProperties(object sender, RoutedEventArgs e) =>
            new AddPropertiesWindow(Model) { Owner = this }.ShowDialog();

        private void OnNewParameter(object sender, RoutedEventArgs e)
        {
            CommitTyped();
            new NewParameterWindow(Model) { Owner = this }.ShowDialog();
        }

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        // A cell or a default value still being typed is taken first.
        private void CommitTyped()
        {
            if (Keyboard.FocusedElement is TextBox box && box.Tag != null)
            {
                Commit(box);
            }

            CommitDefault();
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            CommitTyped();

            if (Model.Ok())
            {
                Close();
            }
        }

        private void OnClose(object sender, RoutedEventArgs e) => Close();
    }
}
