using System;
using System.Collections.Specialized;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// AutoCAD's text window, which TEXTSCR and F2 show: the history of the command line as read-only text that follows it, open
    /// beside the drawing while commands run. Any run of characters is selected with the mouse or Shift and the arrow keys,
    /// Ctrl+A selects all of it and Ctrl+C or Copy copies it. The text stands at its end when the window opens and when F2 brings
    /// it forward, and a line written follows only while the reader is at the end. F2 or Esc inside it closes it. Its logic is
    /// <see cref="TextWindowViewModel"/>.
    /// </summary>
    public partial class TextWindow : Window
    {
        private static TextWindow _open;

        /// <summary>Makes the window over its view model.</summary>
        /// <param name="model">The view model.</param>
        public TextWindow(TextWindowViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
            Fill();
            History.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnScrolled));
            model.Lines.CollectionChanged += OnLinesChanged;
            model.CloseRequested += OnCloseRequested;
            CadUiLanguage.LanguageChanged += OnLanguageChanged;
            Closed += (s, e) =>
            {
                model.Lines.CollectionChanged -= OnLinesChanged;
                model.CloseRequested -= OnCloseRequested;
            };

            // The keyboard in the text, for Ctrl+A and Ctrl+C, and the text at its end.
            History.Loaded += (s, e) =>
            {
                History.Focus();
                ScrollToEnd();
            };
        }

        /// <summary>Gets the view model.</summary>
        public TextWindowViewModel Model { get; }

        /// <summary>Gets the window's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the window over a window, or brings the one open to the front.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="model">The view model.</param>
        public static void ShowText(Window owner, TextWindowViewModel model)
        {
            if (_open != null)
            {
                _open.Activate();
                _open.ScrollToEnd();
                return;
            }

            var window = new TextWindow(model) { Owner = owner };
            _open = window;
            window.Closed += (s, e) => _open = null;
            window.Show();
        }

        /// <summary>
        /// Copies the text selected to the clipboard, or all of it where nothing is selected; where another app keeps the
        /// clipboard in use the copy is tried again for under a quarter of a second, then given up with "The clipboard is in use
        /// by another program: try again." on the command line, never shown as an error.
        /// </summary>
        public void CopyLines() => Model.CopyToClipboard(TextForCopy());

        /// <summary>Gets what <see cref="CopyLines"/> puts on the clipboard: the characters selected, exactly, or every line.</summary>
        internal string TextForCopy() =>
            Model.TextToCopy(History.SelectionLength > 0 ? new[] { History.SelectedText } : null);

        /// <summary>
        /// Scrolls the text to its end. Asked before the window has been laid out (the box has no view yet) it does nothing, and
        /// the first layout scrolls there itself (<see cref="OnScrolled"/>).
        /// </summary>
        internal void ScrollToEnd() => History.ScrollToEnd();

        /// <summary>
        /// Puts every line in the box, joined by line breaks, and shows the end once the box is laid out again: at the start, and
        /// after lines were taken out or put in the middle. The caret goes to the end, where Shift+Up starts a selection from.
        /// </summary>
        private void Fill()
        {
            CadReadOnlyText.Cancel(History);
            History.Text = string.Join(Environment.NewLine, CadShownLines.Of(Model.Lines));
            History.CaretIndex = History.Text.Length;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(ScrollToEnd));
        }

        /// <summary>
        /// The text grew or its view changed height: it scrolls to the end where it was at its end before (so the first layout,
        /// from an empty box, and a new line are followed), and stays where it is where the reader had scrolled up.
        /// </summary>
        private void OnScrolled(object sender, ScrollChangedEventArgs e)
        {
            if (e.ExtentHeightChange == 0.0 && e.ViewportHeightChange == 0.0)
            {
                return;
            }

            double offsetBefore = e.VerticalOffset - e.VerticalChange;
            double viewportBefore = e.ViewportHeight - e.ViewportHeightChange;
            double extentBefore = e.ExtentHeight - e.ExtentHeightChange;

            if (offsetBefore + viewportBefore >= extentBefore - 1.0)
            {
                History.ScrollToEnd();
            }
        }

        private void OnLanguageChanged(object sender, EventArgs e) => Fill();

        private void OnCloseRequested(object sender, EventArgs e) => Close();

        /// <summary>A line written is added to the end of the text, which keeps the selection and the place the reader scrolled to; a line replaced is swapped in the text, the oldest lines taken off are taken off the top of it and the newest off its end; any other change fills the box again.</summary>
        private void OnLinesChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            int count = Model.Lines.Count;

            // The oldest lines taken off when the history is past its cap: off the top of the text, in place.
            if (
                e.Action == NotifyCollectionChangedAction.Remove
                && e.OldStartingIndex == 0
                && CadReadOnlyText.TryRemoveHead(History, CadShownLines.Removed(e.OldItems))
            )
            {
                return;
            }

            // The newest lines taken off, as the session takes back what CMDECHO 0 hides: off the end of the text, in place.
            if (
                e.Action == NotifyCollectionChangedAction.Remove
                && e.OldStartingIndex == count
                && CadReadOnlyText.TryRemoveTail(
                    History,
                    CadShownLines.Of(Model.Lines),
                    CadShownLines.Removed(e.OldItems)
                )
            )
            {
                return;
            }

            // A line made longer after it was shown (what the answer to a LISP get-function does to the line left open).
            if (
                e.Action == NotifyCollectionChangedAction.Replace
                && e.NewItems.Count == 1
                && e.OldItems.Count == 1
                && CadReadOnlyText.TryReplaceLine(
                    History,
                    CadShownLines.Of(Model.Lines),
                    e.NewStartingIndex,
                    CadUiLanguage.Show((string)e.OldItems[0])
                )
            )
            {
                return;
            }

            if (
                e.Action != NotifyCollectionChangedAction.Add
                || e.NewItems == null
                || e.NewStartingIndex != count - e.NewItems.Count
            )
            {
                Fill();
                return;
            }

            string added = string.Join(Environment.NewLine, CadShownLines.Removed(e.NewItems));

            if (count == e.NewItems.Count)
            {
                History.Text = added;
            }
            else
            {
                History.AppendText(Environment.NewLine + added);
            }
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F2 || e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
            else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
            {
                CopyLines();
                e.Handled = true;
            }
        }

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnCopy(object sender, RoutedEventArgs e) => CopyLines();

        private void OnClose(object sender, RoutedEventArgs e) => Close();
    }
}
