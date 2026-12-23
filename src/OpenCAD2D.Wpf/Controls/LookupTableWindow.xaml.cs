using System;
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

        private void Build()
        {
            (int Row, int Column)? had = (Keyboard.FocusedElement as TextBox)?.Tag as ValueTuple<int, int>?;
            Inputs.Children.Clear();
            Inputs.RowDefinitions.Clear();
            Inputs.ColumnDefinitions.Clear();
            Lookups.Children.Clear();
            Lookups.RowDefinitions.Clear();
            Lookups.ColumnDefinitions.Clear();
            int rows = Model.Rows.Count;

            for (int r = 0; r <= rows + 2; r++)
            {
                Inputs.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
                Lookups.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
            }

            for (int c = 0; c < Model.Columns.Count; c++)
            {
                CadLookupColumn column = Model.Columns[c];
                Grid grid = column.IsLookup ? Lookups : Inputs;
                double width = column.IsLookup ? LookupWidth : CellWidth;
                int at = grid.ColumnDefinitions.Count;
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
                Place(grid, Heading(c, column), 0, at);

                for (int r = 0; r < rows; r++)
                {
                    Place(grid, Cell(r, c, column), r + 1, at);
                }

                if (column.IsLookup)
                {
                    Place(grid, Unmatched(column), rows + 1, at);
                    Place(grid, Reverse(column), rows + 2, at);
                }
            }

            if (had.HasValue)
            {
                Focus(had.Value.Row, had.Value.Column);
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

        private TextBox Cell(int r, int c, CadLookupColumn column)
        {
            TextBox box = Box(Model.Rows[r][c]);
            box.Tag = (r, c);
            System.Windows.Automation.AutomationProperties.SetName(box, column.Name + " " + (r + 1));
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
            var menu = new ContextMenu();
            Item(menu, "Insert row", () => Model.InsertRow(r));
            Item(menu, "Delete row", () => Model.DeleteRow(r));
            Item(menu, "Clear contents", () => Model.ClearRow(r));
            menu.Items.Add(new Separator());
            Item(menu, "Move up", () => Model.MoveRow(r, -1));
            Item(menu, "Move down", () => Model.MoveRow(r, 1));
            box.ContextMenu = menu;
            return box;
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
            TextBox next = Inputs
                .Children.OfType<TextBox>()
                .Concat(Lookups.Children.OfType<TextBox>())
                .FirstOrDefault(b => b.Tag is ValueTuple<int, int> at && at.Item1 == row && at.Item2 == column);
            next?.Focus();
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
