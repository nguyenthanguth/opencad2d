using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The System Variables window (SYSVDLG), as the design draws it: 900 by 560, a search box and chips over the list of every
    /// variable of the drawing shown (Name, Value, Kind, Kept in), and a pane for the one picked with its value box and Set. It
    /// is modeless, one at a time, owned by the main window: SYSVDLG again brings the one open to the front. Its logic is
    /// <see cref="SystemVariablesViewModel"/>, disposed when the window closes. Ctrl+F is the search, the arrow and page keys
    /// move in the list also from the search box, Enter or a double click goes to the value box, Esc puts back the value, then
    /// clears the search, then closes, and Ctrl+C on a row copies "NAME = value".
    /// </summary>
    internal partial class SystemVariablesWindow : Window
    {
        private static SystemVariablesWindow _open;
        private readonly DispatcherTimer _flash;

        /// <summary>Makes the window over its view model.</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public SystemVariablesWindow(SystemVariablesViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
            SetBinding(TitleProperty, new Binding(nameof(SystemVariablesViewModel.Title)));
            _flash = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
            _flash.Tick += OnFlashTick;
            model.PostRefresh = read => Dispatcher.BeginInvoke(read, DispatcherPriority.Background);
            model.EditRequested += OnEditRequested;
            model.Flashed += OnFlashed;
            model.PropertyChanged += OnModelChanged;
            Activated += (s, e) => Model.Refresh();
            PreviewKeyDown += OnWindowKeyDown;
            Closing += KeepPlace;
            Closed += (s, e) =>
            {
                _flash.Stop();
                Model.EditRequested -= OnEditRequested;
                Model.Flashed -= OnFlashed;
                Model.PropertyChanged -= OnModelChanged;
                Model.PostRefresh = null;
                Model.Dispose();
            };
        }

        private void KeepPlace(object sender, CancelEventArgs e)
        {
            CadWindowPlacement placement = e.Cancel ? null : CadWindowPlacer.Capture(this);

            if (placement != null)
            {
                Model.KeepPlacement(placement);
            }
        }

        /// <summary>Gets the view model.</summary>
        public SystemVariablesViewModel Model { get; }

        /// <summary>
        /// Gets or sets how Ctrl+C puts "NAME = value" on the clipboard: the Windows clipboard until set; a test sets its own.
        /// It throws a COMException where another program holds the clipboard, and <see cref="CopySelected"/> tries again, then says so.
        /// </summary>
        internal Action<string> WriteClipboardText { get; set; } = CadWindowsClipboard.SetText;

        /// <summary>Gets the window's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Gets whether the window is open.</summary>
        public static bool IsOpen => _open != null;

        /// <summary>
        /// Shows the window over a window, not waiting for it to close: the one open already is brought to the front and the view
        /// model given is let go, as AutoCAD shows one System Variable Editor.
        /// </summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="model">The view model.</param>
        public static void Show(Window owner, SystemVariablesViewModel model) => Open(owner, model, w => w.Show());

        /// <summary>The window of <see cref="Show"/>, with the showing of a new window left to <paramref name="show"/>.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="model">The view model.</param>
        /// <param name="show">Shows a window made here; not called for the window open already.</param>
        /// <returns>The window that holds the model, or the one open already.</returns>
        internal static SystemVariablesWindow Open(
            Window owner,
            SystemVariablesViewModel model,
            Action<SystemVariablesWindow> show
        )
        {
            if (_open != null)
            {
                (model ?? throw new ArgumentNullException(nameof(model))).Dispose();
                _open.Activate();
                return _open;
            }

            var window = new SystemVariablesWindow(model) { Owner = owner };
            CadWindowPlacer.Restore(window, model.SavedPlacement);
            _open = window;
            window.Closed += (s, e) => _open = null;

            // A window owned by another gets no Closing when that one closes, as at a quit: the place is kept from the owner's.
            if (owner != null)
            {
                owner.Closing += window.KeepPlace;
                window.Closed += (s, e) => owner.Closing -= window.KeepPlace;
            }

            show(window);
            return window;
        }

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnClose(object sender, RoutedEventArgs e) => Close();

        private void OnChip(object sender, RoutedEventArgs e)
        {
            if (sender is RadioButton chip && chip.Tag is string name)
            {
                Model.ChooseChip(name);
            }
        }

        private void OnSet(object sender, RoutedEventArgs e) => Model.Set();

        /// <summary>A row picked in the list is the one the pane shows; the list dropping its pick as its rows are replaced is not a choice.</summary>
        private void OnRowSelected(object sender, SelectionChangedEventArgs e)
        {
            if (RowList.SelectedItem is SystemVariableRow row)
            {
                Model.Selected = row;
            }
        }

        /// <summary>Ctrl+F is the search, and Esc puts back the value, then clears the search, then closes.</summary>
        private void OnWindowKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                SearchBox.Focus();
                SearchBox.SelectAll();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                bool inBox = ValueBox.IsKeyboardFocused;

                if (Model.Escape())
                {
                    if (inBox)
                    {
                        Dispatcher.BeginInvoke(new Action(() => ValueBox.SelectAll()), DispatcherPriority.Input);
                    }
                }
                else
                {
                    Close();
                }

                e.Handled = true;
            }
        }

        /// <summary>The arrow and page keys, Home and End move in the list from the search box; Enter goes to the value box.</summary>
        private void OnSearchKeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.None)
            {
                return;
            }

            switch (e.Key)
            {
                case Key.Up:
                    Model.Move(-1);
                    break;
                case Key.Down:
                    Model.Move(1);
                    break;
                case Key.PageUp:
                    Model.Move(-Page());
                    break;
                case Key.PageDown:
                    Model.Move(Page());
                    break;
                case Key.Home:
                    Model.Move(-int.MaxValue);
                    break;
                case Key.End:
                    Model.Move(int.MaxValue);
                    break;
                case Key.Enter:
                    Model.BeginEdit();
                    break;
                default:
                    return;
            }

            e.Handled = true;
        }

        /// <summary>Enter on a row goes to the value box, Ctrl+C copies "NAME = value".</summary>
        private void OnListKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None)
            {
                Model.BeginEdit();
                e.Handled = true;
            }
            else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control && Model.CopyText != null)
            {
                CopySelected();
                e.Handled = true;
            }
        }

        /// <summary>Copies the picked row ("NAME = value") through <see cref="WriteClipboardText"/>, telling the window's status line where another program keeps the clipboard.</summary>
        /// <returns>Whether the text was copied.</returns>
        internal bool CopySelected()
        {
            if (Model.CopyText == null || WriteClipboardText == null)
            {
                return false;
            }

            if (CadWindowsClipboard.Write(WriteClipboardText, Model.CopyText, Model.SetClipboardMessage))
            {
                Model.SetClipboardMessage(null);
                return true;
            }

            return false;
        }

        /// <summary>A letter typed in the list goes to the search box.</summary>
        private void OnListTextInput(object sender, TextCompositionEventArgs e)
        {
            if (
                e.Text.Length == 1
                && char.IsLetterOrDigit(e.Text[0])
                && Keyboard.Modifiers != ModifierKeys.Control
                && SearchBox.IsEnabled
            )
            {
                Model.SearchText += e.Text;
                SearchBox.Focus();
                SearchBox.CaretIndex = SearchBox.Text.Length;
                e.Handled = true;
            }
        }

        private void OnRowDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (
                e.OriginalSource is DependencyObject source
                && ItemsControl.ContainerFromElement(RowList, source) is ListBoxItem
            )
            {
                Model.BeginEdit();
                e.Handled = true;
            }
        }

        /// <summary>Enter in the value box sets the value.</summary>
        private void OnValueKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None)
            {
                Model.Set();
                e.Handled = true;
            }
        }

        private void OnEditRequested(object sender, EventArgs e) =>
            Dispatcher.BeginInvoke(
                new Action(() =>
                {
                    ValueBox.Focus();
                    ValueBox.SelectAll();
                }),
                DispatcherPriority.Input
            );

        private void OnFlashed(object sender, EventArgs e)
        {
            if (!_flash.IsEnabled)
            {
                _flash.Start();
            }
        }

        private void OnFlashTick(object sender, EventArgs e)
        {
            Model.ExpireFlashes(DateTime.UtcNow);

            if (!Model.HasFlashing)
            {
                _flash.Stop();
            }
        }

        private void OnModelChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SystemVariablesViewModel.Selected) && Model.Selected != null)
            {
                RowList.ScrollIntoView(Model.Selected);
            }
        }

        /// <summary>How many rows a page key moves: the rows that show, less one.</summary>
        private int Page() => Math.Max(1, (int)(RowList.ActualHeight / 24.0) - 1);
    }
}
