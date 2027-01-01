using System;
using System.Collections.Specialized;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The history above the command line, made like AutoCAD 2021's: a read-only text box that holds every line the command
    /// line wrote, as tall as a whole number of lines. The top edge of the command line is dragged to make it taller or
    /// shorter (0 lines leaves the input alone); the number is kept in the settings. The wheel and a thin bar scroll it, a
    /// drag selects lines, Ctrl+C or the menu copies them, and a key typed there goes back to the input.
    /// </summary>
    public partial class CadWorkspace
    {
        private bool _historyShowsWelcome;
        private int _historyShownLines = -1;
        private int _promptExtraLines;
        private double _historyLineHeight;
        private double _gripFrom;
        private double _gripStartHeight;
        private bool _gripChanged;

        /// <summary>Makes the history follow the size of the drawing area: the lines that fit are counted again when the window is resized.</summary>
        private void StartHistory()
        {
            DrawingArea.SizeChanged += (s, e) => ApplyHistoryLines();
            HistoryBox.Loaded += (s, e) => ApplyHistoryLines();
            HistoryBox.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnHistoryScrolled));
        }

        /// <summary>
        /// The box grew, or its view changed height: it scrolls to the end where it was at its end before, so that a new line is
        /// followed, and stays where it is where the reader had scrolled up. Scrolling back to the end follows again.
        /// </summary>
        private void OnHistoryScrolled(object sender, ScrollChangedEventArgs e)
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
                HistoryBox.ScrollToEnd();
            }
        }

        /// <summary>Gets the lines of the history box now shown, 0 when the input is alone.</summary>
        internal int HistoryLinesShown => _historyShownLines;

        /// <summary>Gets the box that holds the history, so that a test can read what it shows.</summary>
        internal TextBox HistoryText => HistoryBox;

        // The history is written again in the language chosen, each line from what made it.
        private void OnLanguageChanged(object sender, EventArgs e)
        {
            if (_model == null)
            {
                return;
            }

            FillHistory();

            if (CommandLines.Visibility == Visibility.Visible)
            {
                FillPromptLines();
            }
        }

        /// <summary>The model's history followed from now: the box filled with it, and each new line added to the end.</summary>
        private void FollowHistory()
        {
            CadUiLanguage.LanguageChanged += OnLanguageChanged;
            _model.History.CollectionChanged += OnHistoryChanged;
            _model.History.CollectionChanged += OnPromptLinesChanged;
            FillHistory();
            ApplyHistoryLines();
        }

        private void ForgetHistory()
        {
            CadUiLanguage.LanguageChanged -= OnLanguageChanged;
            _model.History.CollectionChanged -= OnHistoryChanged;
            _model.History.CollectionChanged -= OnPromptLinesChanged;
            HidePromptLines();
        }

        /// <summary>The whole history put in the box, scrolled to its end: at the start, and after a Reset; with no line yet, the welcome line.</summary>
        private void FillHistory()
        {
            CadReadOnlyText.Cancel(HistoryBox);
            _historyShowsWelcome = _model.History.Count == 0;
            HistoryBox.Text = _historyShowsWelcome
                ? CadUiLanguage.Show(_model.RecentHistory.FirstOrDefault())
                : string.Join(Environment.NewLine, CadShownLines.Of(_model.History));
            HistoryBox.CaretIndex = HistoryBox.Text.Length;
            HistoryBox.ScrollToEnd();

            // Once the box is laid out again: setting the text leaves the view at the top until it is, and the scroll above came first.
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(HistoryBox.ScrollToEnd));
        }

        /// <summary>
        /// A line written: put at the end of the box, which is added to rather than set again, since a new text would lose the
        /// selection and the place the reader scrolled to. The box scrolls to the new line only where it was at its end
        /// (<see cref="OnHistoryScrolled"/>, once it is laid out again).
        /// </summary>
        private void OnHistoryChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (_model == null)
            {
                return;
            }

            // A line made longer after it was shown (what the answer to a LISP get-function does to the line left open): swapped in
            // the text, so that the selection and the place the reader scrolled to stay.
            if (
                e.Action == NotifyCollectionChangedAction.Replace
                && !_historyShowsWelcome
                && e.NewItems.Count == 1
                && e.OldItems.Count == 1
                && CadReadOnlyText.TryReplaceLine(
                    HistoryBox,
                    CadShownLines.Of(_model.History),
                    e.NewStartingIndex,
                    CadUiLanguage.Show((string)e.OldItems[0])
                )
            )
            {
                return;
            }

            // The oldest lines taken off when the history is past its cap: off the top of the text, in place.
            if (
                e.Action == NotifyCollectionChangedAction.Remove
                && !_historyShowsWelcome
                && e.OldStartingIndex == 0
                && CadReadOnlyText.TryRemoveHead(HistoryBox, CadShownLines.Removed(e.OldItems))
            )
            {
                return;
            }

            // The newest lines taken off, as the session takes back what CMDECHO 0 hides: off the end of the text, in place.
            if (
                e.Action == NotifyCollectionChangedAction.Remove
                && !_historyShowsWelcome
                && e.OldStartingIndex == _model.History.Count
                && CadReadOnlyText.TryRemoveTail(
                    HistoryBox,
                    CadShownLines.Of(_model.History),
                    CadShownLines.Removed(e.OldItems)
                )
            )
            {
                return;
            }

            if (e.Action != NotifyCollectionChangedAction.Add || e.NewItems == null)
            {
                FillHistory();
                return;
            }

            string lines = string.Join(Environment.NewLine, CadShownLines.Removed(e.NewItems));

            if (_historyShowsWelcome)
            {
                _historyShowsWelcome = false;
                HistoryBox.Text = lines;
            }
            else
            {
                HistoryBox.AppendText(Environment.NewLine + lines);
            }
        }

        /// <summary>The welcome line, which stands for an empty history, shown again after an extension changed it.</summary>
        private void ShowWelcome()
        {
            if (_model != null && _historyShowsWelcome)
            {
                HistoryBox.Text = CadUiLanguage.Show(_model.RecentHistory.FirstOrDefault());
            }
        }

        /// <summary>The height of one line of the history: measured from the box once it has text laid out, else from the font.</summary>
        private double HistoryLineHeight()
        {
            if (_historyLineHeight <= 0.0 && HistoryBox.IsMeasureValid && HistoryBox.LineCount > 0)
            {
                Rect first = HistoryBox.GetRectFromCharacterIndex(0);

                if (!first.IsEmpty && first.Height > 0.0)
                {
                    _historyLineHeight = first.Height;
                }
            }

            return _historyLineHeight > 0.0
                ? _historyLineHeight
                : HistoryBox.FontFamily.LineSpacing * HistoryBox.FontSize;
        }

        /// <summary>
        /// Gives the history the lines the settings keep, or as many as fit where the window is too small: at most half the
        /// drawing area. The number kept is not changed here. With none the history row goes and the cross of the command
        /// line stands before the prompt mark. Floating, the history opened shows its lines up to half of the drawing area.
        /// </summary>
        private void ApplyHistoryLines()
        {
            if (_model == null)
            {
                return;
            }

            double line = HistoryLineHeight();

            if (IsCommandLineFloating)
            {
                // The panel's own 24 px are taken off the half.
                int room = CommandHistoryRules.MostLines(DrawingArea.ActualHeight - 24.0, line);

                // And no more than the side of the bar with more room holds.
                double bottom = Canvas.GetBottom(CommandFloatSlot);

                if (!double.IsNaN(bottom))
                {
                    double side = Math.Max(bottom, DrawingArea.ActualHeight - bottom - CommandBar.ActualHeight);
                    room = Math.Min(room, Math.Max(0, (int)Math.Floor((side - HistoryChrome) / line)));
                }

                ShowHistoryLines(_floatHistoryOpen ? Math.Min(Math.Max(1, _model.History.Count), room) : 0);
                return;
            }

            int kept = _model.Settings.CommandLineHistoryLines;
            int most =
                DrawingArea.ActualHeight > 0.0 ? CommandHistoryRules.MostLines(DrawingArea.ActualHeight, line) : kept;
            int shown = Math.Max(0, CommandHistoryRules.Shown(kept, most) - _promptExtraLines);
            ShowHistoryLines(shown);
        }

        /// <summary>Keeps at least 80 DIP for the command input while allowing a long prompt to wrap up to 3 lines (D-D4).</summary>
        private void OnPromptAreaSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (PromptAndInputPanel == null || PromptItems == null)
            {
                return;
            }

            // Leave 80 DIP for CommandBox and 8 DIP for the right margin between prompt and input.
            double maxPrompt = Math.Max(0.0, PromptAndInputPanel.ActualWidth - 88.0);
            PromptItems.MaxWidth = maxPrompt;
        }

        /// <summary>Adjusts the history box height when a wrapped prompt takes 2 or 3 lines so the bar height stays unchanged (D-D4).</summary>
        private void OnPromptItemsSizeChanged(object sender, SizeChangedEventArgs e) => UpdatePromptExtraLines();

        private void UpdatePromptExtraLines()
        {
            int promptLines =
                _model == null || _model.PromptRuns.Count == 0 || PromptItems == null || PromptItems.ActualHeight <= 0.0
                    ? 1
                    : Math.Max(1, Math.Min(3, (int)Math.Ceiling((PromptItems.ActualHeight - 2.0) / 20.0)));
            int extra = promptLines - 1;

            if (extra != _promptExtraLines)
            {
                _promptExtraLines = extra;
                ApplyHistoryLines();
            }
        }

        private void ShowHistoryLines(int lines)
        {
            // The height is set again where the line was measured since: the font's guess gives way to the box's own.
            double height = lines * HistoryLineHeight();

            if (lines == _historyShownLines && Math.Abs(HistoryBox.Height - height) < 0.01)
            {
                return;
            }

            _historyShownLines = lines;
            HistoryRow.Visibility = lines > 0 ? Visibility.Visible : Visibility.Collapsed;
            InputClose.Visibility = lines > 0 || _commandBarShown ? Visibility.Collapsed : Visibility.Visible;
            HistoryBox.Height = height;
        }

        // ---- The top edge, dragged

        private void OnHistoryGripStarted(object sender, DragStartedEventArgs e) =>
            BeginHistoryDrag(Mouse.GetPosition(DrawingArea).Y);

        private void OnHistoryGripDelta(object sender, DragDeltaEventArgs e) =>
            DragHistoryTo(Mouse.GetPosition(DrawingArea).Y);

        private void OnHistoryGripCompleted(object sender, DragCompletedEventArgs e) => EndHistoryDrag();

        /// <summary>The top edge pressed: where the pointer is, and how tall the history is, are what the drag counts from.</summary>
        /// <param name="pointerY">The pointer's y in the drawing area, which the drag does not move (the thumb it holds does).</param>
        internal void BeginHistoryDrag(double pointerY)
        {
            _gripFrom = pointerY;
            _gripStartHeight = Math.Max(0, _historyShownLines) * HistoryLineHeight();
            _gripChanged = false;
        }

        /// <summary>The pointer moved: the history is given the whole lines that its height at the start less the way the pointer went down comes to, and the count is told beside the pointer.</summary>
        /// <param name="pointerY">The pointer's y in the drawing area.</param>
        internal void DragHistoryTo(double pointerY)
        {
            double line = HistoryLineHeight();
            int most = CommandHistoryRules.MostLines(DrawingArea.ActualHeight, line);
            // Docked at the top the edge is under the history, so going down makes it taller.
            double down = pointerY - _gripFrom;
            bool top = _model.CommandLinePlace?.Dock == CadCommandLinePlace.Top;
            int lines = CommandHistoryRules.LinesForDrag(_gripStartHeight, top ? -down : down, line, most);

            if (lines != _historyShownLines)
            {
                _gripChanged = true;
                ShowHistoryLines(lines);
            }

            HistoryTipText.Text = CadUiLanguage.Show(CadTexts.Plural("ui.workspace.lines", lines));
            HistoryTip.HorizontalOffset = Mouse.GetPosition(DrawingArea).X + 16.0;
            HistoryTip.VerticalOffset = pointerY - 32.0;
            HistoryTip.IsOpen = true;
        }

        /// <summary>The edge let go: the tip goes, and the lines are kept in the settings once, if the drag changed them.</summary>
        internal void EndHistoryDrag()
        {
            HistoryTip.IsOpen = false;

            if (_gripChanged && _model != null)
            {
                _model.KeepHistoryLines(_historyShownLines);
            }

            _gripChanged = false;
        }

        // ---- Keys, the menu

        /// <summary>
        /// The history holds the keyboard and a key is pressed: if it is the input's (Enter, Space, Esc with nothing selected,
        /// Tab, Back, Delete, the F keys, a shortcut), the input takes the keyboard before the window reads the key.
        /// </summary>
        /// <returns>Whether the key is the input's and the input now holds the keyboard.</returns>
        private bool TakeHistoryKey(KeyEventArgs e)
        {
            if (Keyboard.FocusedElement != HistoryBox)
            {
                return false;
            }

            Key key = e.Key == Key.System ? e.SystemKey : e.Key;

            if (
                CommandHistoryRules.Classify(key, Keyboard.Modifiers, HistoryBox.SelectionLength > 0)
                != CommandHistoryKey.ToInput
            )
            {
                return false;
            }

            FocusInput();
            return true;
        }

        private void FocusInput()
        {
            CommandBox.Focus();
            CommandBox.CaretIndex = CommandBox.Text.Length;
        }

        /// <summary>A key kept by the history: Ctrl+C copies the selection through the model's clipboard, and Esc lets the selection go.</summary>
        private void OnHistoryKeyDown(object sender, KeyEventArgs e)
        {
            if (_model == null || Keyboard.FocusedElement != HistoryBox)
            {
                return;
            }

            Key key = e.Key == Key.System ? e.SystemKey : e.Key;

            if (key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
            {
                _model.CopyHistorySelection(HistoryBox.SelectedText);
                e.Handled = true;
            }
            else if (key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None && HistoryBox.SelectionLength > 0)
            {
                HistoryBox.Select(HistoryBox.SelectionStart + HistoryBox.SelectionLength, 0);
                e.Handled = true;
            }
        }

        /// <summary>A character typed with the history holding the keyboard: put at the end of the input, which takes the keyboard.</summary>
        private void OnHistoryTextInput(object sender, TextCompositionEventArgs e)
        {
            if (_model == null || string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0]))
            {
                return;
            }

            _model.AddTyped(e.Text);
            FocusInput();
            e.Handled = true;
        }

        /// <summary>A right click on the history: the menu of a right click on the input, its Copy taking the lines selected here.</summary>
        private void OnHistoryRightUp(object sender, MouseButtonEventArgs e)
        {
            if (_model != null)
            {
                ShowMenu(_model.CommandLineMenu(HistoryBox.SelectedText), HistoryBox);
                e.Handled = true;
            }
        }

        /// <summary>A click on the command line's close cross (in the history row or input row when history is 0 lines).</summary>
        private void OnCommandLineCloseClick(object sender, RoutedEventArgs e) => _model?.CloseCommandLineFromButton();

        /// <summary>Builds the Recent Commands menu opened from the prompt mark, newest at the bottom nearest the input.</summary>
        internal ContextMenu BuildRecentCommandsMenu()
        {
            if (_model == null)
            {
                return null;
            }

            var items = new System.Collections.Generic.List<CadMenuItemViewModel>
            {
                new CadMenuItemViewModel(CadTexts.Get("ui.workspace.recent-commands"), () => { }, isEnabled: false),
            };

            System.Collections.Generic.IReadOnlyList<string> recent = _model.RecentCommands;

            if (recent.Count == 0)
            {
                items.Add(
                    new CadMenuItemViewModel(
                        CadTexts.Get("ui.workspace.no-recent-commands"),
                        () => { },
                        isEnabled: false
                    )
                );
            }
            else
            {
                for (int i = recent.Count - 1; i >= 0; i--)
                {
                    string name = recent[i];
                    items.Add(new CadMenuItemViewModel(name, () => _model.RunRecentCommand(name)));
                }
            }

            ContextMenu menu = CadMenus.Make(items);
            menu.MinWidth = 190;
            menu.PlacementTarget = PromptMarkButton;
            menu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            menu.Placement = OpensDownwards(menu.DesiredSize.Height) ? PlacementMode.Bottom : PlacementMode.Top;
            menu.Opened += (s, args) => PromptMarkButton.Tag = "Open";
            menu.Closed += (s, args) => PromptMarkButton.Tag = null;
            return menu;
        }

        /// <summary>A click on the command line's prompt mark: opens the Recent Commands list, upwards where there is room.</summary>
        private void OnPromptMarkClick(object sender, RoutedEventArgs e)
        {
            ContextMenu menu = BuildRecentCommandsMenu();

            if (menu != null)
            {
                menu.IsOpen = true;
            }
        }
    }
}
