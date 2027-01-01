using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The command line floating over the drawing, or docked at the top or the bottom, as AutoCAD 2021's. Docked at the
    /// bottom and never moved it is as it has always been. Floating, a bar stands inside the drawing area with the last
    /// CLIPROMPTLINES lines above it, and F2 opens the history; docked at the top it is the history with the bar under it.
    /// The input box and the history are one control each, moved between the two.
    /// </summary>
    public partial class CadWorkspace
    {
        /// <summary>The width of a command line floated for the first time, in pixels.</summary>
        private const double FirstFloatWidth = 500.0;

        /// <summary>The height of the floating bar before it was ever laid out, in pixels.</summary>
        private const double BarHeight = 28.0;

        /// <summary>What the history takes above and below its lines when it floats: its margins and the panel's edges.</summary>
        private const double HistoryChrome = 12.0;

        private DispatcherTimer _promptLinesTimer;
        private bool _floatHistoryOpen;
        private bool _promptLinesQueued;
        private bool _promptLinesWritten;
        private bool _commandBarShown;
        private bool _lineDragging;
        private bool _lineDragMoved;
        private Point _lineDragFrom;
        private double _lineStartLeft;
        private double _lineStartBottom;
        private bool _edgeDragging;
        private double _edgeFrom;
        private double _edgeStartWidth;

        /// <summary>Gets whether the command line floats over the drawing.</summary>
        internal bool IsCommandLineFloating => _model?.CommandLinePlace?.IsFloating == true;

        /// <summary>Gets whether the history of the floating command line is open.</summary>
        internal bool IsCommandHistoryOpen => _floatHistoryOpen;

        /// <summary>Gets or sets how long the last lines stand above the floating bar after the last one: 3 s.</summary>
        internal TimeSpan PromptLinesTime
        {
            get => _promptLinesTimer.Interval;
            set => _promptLinesTimer.Interval = value;
        }

        private void StartCommandLine()
        {
            _promptLinesTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.0) };
            _promptLinesTimer.Tick += (s, e) => HidePromptLines();
            DrawingArea.SizeChanged += (s, e) => PlaceCommandBar();
            CommandBar.SizeChanged += (s, e) => PlaceCommandBar();
            CommandBar.MouseEnter += (s, e) => FadeCommandBar();
            CommandBar.MouseLeave += (s, e) => FadeCommandBar();
            CommandBar.IsKeyboardFocusWithinChanged += (s, e) => FadeCommandBar();
            SuggestionList.SizeChanged += (s, e) => PlaceSuggestionList();
            CanvasView.PreviewMouseDown += (s, e) => HidePromptLines();
            TilesView.PreviewMouseDown += (s, e) => HidePromptLines();
        }

        /// <summary>Puts the command line where the settings say, shown or hidden as the view model says.</summary>
        private void ArrangeCommandLine()
        {
            if (_model == null)
            {
                return;
            }

            CadCommandLinePlace place = _model.CommandLinePlace;
            bool floating = IsCommandLineFloating;
            bool top = place?.Dock == CadCommandLinePlace.Top;
            bool bar = floating || top;
            bool typing = CommandBox.IsKeyboardFocused;
            int selectionStart = CommandBox.SelectionStart;
            int selectionLength = CommandBox.SelectionLength;
            bool moved = MoveCommandParts(floating, top);

            DrawingArea.RowDefinitions[0].Height = top ? GridLength.Auto : new GridLength(1.0, GridUnitType.Star);
            DrawingArea.RowDefinitions[1].Height = top ? new GridLength(1.0, GridUnitType.Star) : GridLength.Auto;
            Grid.SetRow(TilesView, top ? 1 : 0);
            Grid.SetRow(ActiveTile, top ? 1 : 0);
            Grid.SetRow(CommandPanel, top ? 0 : 2);
            CommandPanel.BorderThickness =
                floating ? new Thickness(0)
                : top ? new Thickness(0, 0, 0, 1)
                : new Thickness(0, 1, 0, 0);

            // The edge between the history and the drawing: under the command line at the top, over it at the bottom.
            Grid.SetRow(HistoryGrip, top ? 0 : 2);
            HistoryGrip.VerticalAlignment = top ? VerticalAlignment.Bottom : VerticalAlignment.Top;
            HistoryGrip.Margin = top ? new Thickness(0, 0, 0, -3) : new Thickness(0, -3, 0, 0);
            HistoryGrip.Height = floating ? 0.0 : 6.0;
            CommandLineGrip.Width = bar ? 0.0 : 8.0;

            HistoryCloseButton.Visibility = bar ? Visibility.Collapsed : Visibility.Visible;
            CommandBarShadow.Visibility = floating ? Visibility.Visible : Visibility.Collapsed;
            CommandBarEdge.Visibility = floating ? Visibility.Visible : Visibility.Collapsed;
            CommandFloatLayer.Visibility =
                floating && _model.IsCommandLineShown ? Visibility.Visible : Visibility.Collapsed;

            if (!floating || !_model.IsCommandLineShown)
            {
                _floatHistoryOpen = false;
                HidePromptLines();
            }

            if (!floating)
            {
                CommandBar.Width = double.NaN;
                ActiveTile.ClipToBounds = true;
            }

            _commandBarShown = bar;
            _historyShownLines = -1;
            ApplyHistoryLines();
            CommandHistoryPanel.Visibility = _floatHistoryOpen ? Visibility.Visible : Visibility.Collapsed;
            FadeCommandBar();
            PlaceCommandBar();
            PlaceSuggestionList();

            // The box moved with the keyboard in it keeps it.
            if (moved && typing && _model.IsCommandLineShown)
            {
                UpdateLayout();
                FocusInput();
            }

            if (moved)
            {
                CommandBox.Select(selectionStart, selectionLength);
            }
        }

        /// <summary>Moves the input box, the history and the bar to where the place wants them; whether anything moved.</summary>
        private bool MoveCommandParts(bool floating, bool top)
        {
            bool moved = false;

            if (floating || top)
            {
                moved |= MoveTo(CommandInput, CommandBarSlot);
                CommandInput.Margin = new Thickness(0);
                CommandInput.Padding = new Thickness(6, 0, 6, 0);
                CommandInput.BorderThickness = new Thickness(0);
            }
            else
            {
                moved |= MoveTo(CommandInput, CommandStack, int.MaxValue);
                CommandInput.Margin = new Thickness(8, 0, 8, 8);
                CommandInput.Padding = new Thickness(8, 4, 8, 4);
                CommandInput.BorderThickness = new Thickness(1);
            }

            moved |= floating ? MoveTo(HistoryRow, CommandHistoryPanel) : MoveTo(HistoryRow, CommandStack, 0);
            moved |= top ? MoveTo(CommandBar, CommandStack, int.MaxValue) : MoveTo(CommandBar, CommandFloatSlot, 0);
            return moved;
        }

        private static bool MoveTo(FrameworkElement element, Decorator target)
        {
            if (ReferenceEquals(element.Parent, target))
            {
                return false;
            }

            Take(element);
            target.Child = element;
            return true;
        }

        private static bool MoveTo(FrameworkElement element, Panel target, int index)
        {
            if (ReferenceEquals(element.Parent, target))
            {
                return false;
            }

            Take(element);
            target.Children.Insert(Math.Min(index, target.Children.Count), element);
            return true;
        }

        private static void Take(FrameworkElement element)
        {
            if (element.Parent is Panel panel)
            {
                panel.Children.Remove(element);
            }
            else if (element.Parent is Decorator decorator)
            {
                decorator.Child = null;
            }
        }

        /// <summary>
        /// Puts the floating bar at its place, moved in where the drawing area is too small for it and never narrower than 260, or
        /// than the drawing area where that is narrower, with the lines and the history above it, or under it where there is no room above. While the grip or the right edge is
        /// dragged the bar stays where the drag has it, and its kept place is taken up once it is let go.
        /// </summary>
        private void PlaceCommandBar()
        {
            double width = DrawingArea.ActualWidth;
            double height = DrawingArea.ActualHeight;

            if (!IsCommandLineFloating || !_model.IsCommandLineShown || width <= 0.0 || height <= 0.0)
            {
                return;
            }

            if (_lineDragging || _edgeDragging)
            {
                double dragged = Canvas.GetLeft(CommandFloatSlot);

                if (!double.IsNaN(dragged))
                {
                    SetCommandBarAt(
                        dragged,
                        Canvas.GetBottom(CommandFloatSlot),
                        CommandBar.Width,
                        CommandBar.ActualHeight
                    );
                }

                return;
            }

            CadCommandLinePlace place = _model.CommandLinePlace;
            Thickness tile = ActiveTile.Margin;

            // The layer covers the whole drawing area, the other tiles of model space too.
            CommandFloatLayer.Margin = new Thickness(-tile.Left, -tile.Top, -tile.Right, -tile.Bottom);
            ActiveTile.ClipToBounds = tile == default(Thickness);

            double barWidth = Math.Max(Math.Min(CadCommandLinePlace.MinWidth, width), Math.Min(place.Width, width));
            CommandBar.Width = barWidth;
            CommandBar.Measure(new Size(barWidth, double.PositiveInfinity));
            double barHeight = CommandBar.DesiredSize.Height;
            double left = Within(place.Left, width - barWidth);
            double bottom = Within(place.BottomGap, height - barHeight);
            SetCommandBarAt(left, bottom, barWidth, barHeight);
        }

        private static double Within(double value, double most) => Math.Max(0.0, Math.Min(value, most));

        private void SetCommandBarAt(double left, double bottom, double width, double barHeight)
        {
            Canvas.SetLeft(CommandFloatSlot, left);
            Canvas.SetBottom(CommandFloatSlot, bottom);

            // The open history takes as many lines as the room here gives.
            if (_floatHistoryOpen)
            {
                ApplyHistoryLines();
            }

            double roomAbove = Math.Max(0.0, DrawingArea.ActualHeight - bottom - barHeight);

            foreach (FrameworkElement beside in new FrameworkElement[] { CommandLines, CommandHistoryPanel })
            {
                beside.Width = width;
                beside.MaxHeight = double.PositiveInfinity;
                beside.InvalidateMeasure();
                beside.Measure(new Size(width, double.PositiveInfinity));
                Canvas.SetLeft(beside, left);

                // Above the bar where it fits there; else on the side with more room, no taller than that room.
                bool above = beside.DesiredSize.Height <= roomAbove || roomAbove >= bottom;
                beside.MaxHeight = above ? roomAbove : bottom;
                Canvas.SetBottom(beside, above ? bottom + barHeight : double.NaN);
                Canvas.SetTop(beside, above ? double.NaN : DrawingArea.ActualHeight - bottom);
            }
        }

        /// <summary>The bar at rest is as see-through as the settings say; whole under the pointer, with the caret, and docked.</summary>
        private void FadeCommandBar()
        {
            bool rest =
                IsCommandLineFloating && !CommandBar.IsMouseOver && !CommandBar.IsKeyboardFocusWithin && !_lineDragging;
            CommandBar.Opacity = rest ? 1.0 - _model.Settings.CommandLineTransparency / 100.0 : 1.0;
        }

        // ---- The last lines, and the history of the floating command line

        /// <summary>A line written: the history open grows with it, else the last lines stand above the floating bar.</summary>
        private void OnPromptLinesChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (!IsCommandLineFloating || !_model.IsCommandLineShown)
            {
                return;
            }

            _promptLinesWritten |=
                e.Action == NotifyCollectionChangedAction.Add || e.Action == NotifyCollectionChangedAction.Replace;

            // Once for all the lines written before the dispatcher runs: each fill measures the whole of what is shown.
            if (!_promptLinesQueued)
            {
                _promptLinesQueued = true;
                Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(UpdatePromptLines));
            }
        }

        private void UpdatePromptLines()
        {
            bool written = _promptLinesWritten;
            _promptLinesQueued = false;
            _promptLinesWritten = false;

            if (!IsCommandLineFloating || !_model.IsCommandLineShown)
            {
                return;
            }

            if (_floatHistoryOpen)
            {
                ApplyHistoryLines();
                PlaceCommandBar();
            }
            else if (written)
            {
                if (FillPromptLines())
                {
                    _promptLinesTimer.Stop();
                    _promptLinesTimer.Start();
                }
            }
            else if (CommandLines.Visibility == Visibility.Visible)
            {
                FillPromptLines();
            }
        }

        /// <summary>The last lines of the history, a message of several lines counted as that many.</summary>
        private IEnumerable<string> LastLines(int count)
        {
            var lines = new List<string>();

            for (int i = _model.History.Count - 1; i >= 0 && lines.Count < count; i--)
            {
                string[] parts = CadUiLanguage
                    .Show(_model.History[i])
                    .Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);

                for (int j = parts.Length - 1; j >= 0 && lines.Count < count; j--)
                {
                    lines.Add(parts[j]);
                }
            }

            lines.Reverse();
            return lines;
        }

        /// <summary>Writes the last CLIPROMPTLINES lines above the bar; whether there is one to show.</summary>
        private bool FillPromptLines()
        {
            int count = _model.Settings.CommandPromptLines;

            if (count <= 0 || _model.History.Count == 0)
            {
                HidePromptLines();
                return false;
            }

            CommandLinesText.Text = string.Join(Environment.NewLine, LastLines(count));
            CommandLines.Visibility = Visibility.Visible;
            PlaceCommandBar();
            return true;
        }

        /// <summary>The last lines go: 3 s after the last one, at a click in the drawing, and as the history opens.</summary>
        private void HidePromptLines()
        {
            _promptLinesTimer.Stop();
            _promptLinesWritten = false;
            CommandLines.Visibility = Visibility.Collapsed;
        }

        /// <summary>F2 or the arrow of the floating bar: the history opened, up to half of the drawing's height, or closed.</summary>
        internal void ToggleCommandHistory()
        {
            if (!IsCommandLineFloating || !_model.IsCommandLineShown)
            {
                return;
            }

            _floatHistoryOpen = !_floatHistoryOpen;
            HidePromptLines();
            ApplyHistoryLines();
            CommandHistoryPanel.Visibility = _floatHistoryOpen ? Visibility.Visible : Visibility.Collapsed;
            PlaceCommandBar();

            if (_floatHistoryOpen)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(HistoryBox.ScrollToEnd));
            }
        }

        private void OnCommandBarHistory(object sender, RoutedEventArgs e)
        {
            if (IsCommandLineFloating)
            {
                ToggleCommandHistory();
            }
            else
            {
                // Docked at the top, the arrow shows the text window, as F2 does there.
                _model?.ShowCommandHistoryWindow();
            }
        }

        private void OnCommandBarCustomize(object sender, RoutedEventArgs e)
        {
            if (_model != null)
            {
                ShowMenu(_model.CommandLineBarMenu(), CommandBarCustomize);
            }
        }

        /// <summary>
        /// The menu a right click on the bar gives: on the input box itself the command line's own (Recent Commands, Copy,
        /// Paste and the rest), elsewhere on the bar the one of the bar's place.
        /// </summary>
        internal IReadOnlyList<CadMenuItemViewModel> CommandRightClickMenu(DependencyObject source) =>
            IsOver(source, CommandInput)
                ? _model.CommandLineMenu(CommandBox.SelectedText)
                : _model.CommandLineBarMenu();

        private void OnCommandBarRightUp(object sender, MouseButtonEventArgs e)
        {
            // The input box's own handler opens its menu.
            if (_model != null && !IsOver(e.OriginalSource, CommandInput))
            {
                ShowMenu(CommandRightClickMenu((DependencyObject)e.OriginalSource), CommandBar);
                e.Handled = true;
            }
        }

        // ---- The lists that drop from the command line

        /// <summary>
        /// Whether a list of the command line, so many pixels high, opens downwards: docked at the top, and floating where the
        /// drawing area has less room above the bar than the list needs and more under it.
        /// </summary>
        private bool OpensDownwards(double needed)
        {
            if (!IsCommandLineFloating)
            {
                return _model?.CommandLinePlace?.Dock == CadCommandLinePlace.Top;
            }

            double bottom = Canvas.GetBottom(CommandFloatSlot);
            double above = DrawingArea.ActualHeight - bottom - CommandBar.ActualHeight;
            return above < needed && bottom > above;
        }

        private void PlaceSuggestionList()
        {
            if (_model?.IsSuggestionListAtCommandLine != true)
            {
                return;
            }

            if (!SuggestionList.IsVisible)
            {
                SuggestionList.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            }

            bool down = OpensDownwards(
                SuggestionList.IsVisible ? SuggestionList.ActualHeight : SuggestionList.DesiredSize.Height
            );
            SuggestionPopup.Placement = down ? PlacementMode.Bottom : PlacementMode.Top;
            SuggestionPopup.VerticalOffset = down ? 2.0 : -2.0;
        }

        // ---- The grip, dragged

        /// <summary>
        /// Gives Top or Bottom for a point of the drawing area within 40 of that edge, the palettes' rule turned on its side;
        /// null elsewhere and where Ctrl is held.
        /// </summary>
        private string CommandLineSideAt(Point at, bool ctrlHeld)
        {
            string side = CadPaletteLayout.SideAt(
                new Point(at.Y, at.X),
                new Size(DrawingArea.ActualHeight, DrawingArea.ActualWidth),
                allowDocking: true,
                ctrlHeld
            );
            return side == null ? null
                : side == CadPaletteState.Left ? CadCommandLinePlace.Top
                : CadCommandLinePlace.Bottom;
        }

        /// <summary>The grip pressed at a point of the drawing area.</summary>
        internal void BeginCommandLineDrag(Point pointer)
        {
            _lineDragging = true;
            _lineDragMoved = false;
            _lineDragFrom = pointer;

            if (IsCommandLineFloating)
            {
                _lineStartLeft = Canvas.GetLeft(CommandFloatSlot);
                _lineStartBottom = Canvas.GetBottom(CommandFloatSlot);
            }
        }

        /// <summary>
        /// The pointer moved, after 8 px: a floating bar goes with it, and within 40 of the top or the bottom the place it
        /// would take is shown. A docked one stays until it is let go.
        /// </summary>
        internal void DragCommandLineTo(Point pointer, bool ctrlHeld)
        {
            if (!_lineDragging || _model == null)
            {
                return;
            }

            Vector moved = pointer - _lineDragFrom;
            _lineDragMoved |= Math.Abs(moved.X) >= TitleDragDistance || Math.Abs(moved.Y) >= TitleDragDistance;

            if (!_lineDragMoved)
            {
                return;
            }

            if (IsCommandLineFloating)
            {
                double width = CommandBar.Width;
                double height = CommandBar.ActualHeight;
                SetCommandBarAt(
                    Within(_lineStartLeft + moved.X, DrawingArea.ActualWidth - width),
                    Within(_lineStartBottom - moved.Y, DrawingArea.ActualHeight - height),
                    width,
                    height
                );
            }

            string side = CommandLineSideAt(pointer, ctrlHeld);
            CommandDockHint.Visibility = side == null ? Visibility.Collapsed : Visibility.Visible;
            CommandDockHint.VerticalAlignment =
                side == CadCommandLinePlace.Top ? VerticalAlignment.Top : VerticalAlignment.Bottom;

            // The room the docked command line takes: its history and its input.
            double input = side == CadCommandLinePlace.Top ? BarHeight : 40.0;
            CommandDockHint.Height = _model.Settings.CommandLineHistoryLines * HistoryLineHeight() + input + 11.0;
        }

        /// <summary>
        /// The grip let go: within 40 of the top or the bottom the command line docks there; elsewhere, or with Ctrl held, it
        /// floats where it was let go. The place is kept in the settings.
        /// </summary>
        internal void EndCommandLineDrag(Point pointer, bool ctrlHeld, bool cancelled)
        {
            bool dragged = _lineDragging && _lineDragMoved;
            _lineDragging = false;
            CommandDockHint.Visibility = Visibility.Collapsed;

            if (!dragged || cancelled || _model == null)
            {
                PlaceCommandBar();
                return;
            }

            CadCommandLinePlace place = _model.CommandLinePlace;
            string side = CommandLineSideAt(pointer, ctrlHeld);
            double width = place?.Width ?? FirstFloatWidth;

            if (side != null)
            {
                if (side != (place?.Dock ?? CadCommandLinePlace.Bottom))
                {
                    _model.KeepCommandLinePlace(
                        new CadCommandLinePlace(side, place?.Left ?? 0.0, place?.BottomGap ?? 0.0, width)
                    );
                }

                return;
            }

            // A bar floating already stands where the drag left it; a docked one is put under the pointer, its grip there.
            bool floating = IsCommandLineFloating;
            _model.KeepCommandLinePlace(
                new CadCommandLinePlace(
                    CadCommandLinePlace.Float,
                    floating ? Canvas.GetLeft(CommandFloatSlot) : pointer.X - 5.0,
                    floating
                        ? Canvas.GetBottom(CommandFloatSlot)
                        : DrawingArea.ActualHeight - pointer.Y - BarHeight / 2.0,
                    width
                )
            );
        }

        private void OnCommandLineGripStarted(object sender, DragStartedEventArgs e) =>
            BeginCommandLineDrag(Mouse.GetPosition(DrawingArea));

        private void OnCommandLineGripDelta(object sender, DragDeltaEventArgs e) =>
            DragCommandLineTo(Mouse.GetPosition(DrawingArea), (Modifiers & ModifierKeys.Control) != 0);

        private void OnCommandLineGripCompleted(object sender, DragCompletedEventArgs e) =>
            EndCommandLineDrag(Mouse.GetPosition(DrawingArea), (Modifiers & ModifierKeys.Control) != 0, e.Canceled);

        // ---- The right edge, dragged

        /// <summary>The right edge of the floating bar pressed at a point of the drawing area.</summary>
        internal void BeginCommandBarEdge(double pointerX)
        {
            _edgeDragging = true;
            _edgeFrom = pointerX;
            _edgeStartWidth = CommandBar.Width;
        }

        /// <summary>The right edge dragged: the bar is as wide as that says, 260 at least where the drawing area is as wide, and no further than it.</summary>
        internal void DragCommandBarEdge(double pointerX)
        {
            if (!IsCommandLineFloating)
            {
                return;
            }

            double left = Canvas.GetLeft(CommandFloatSlot);
            double width = Math.Max(
                Math.Min(CadCommandLinePlace.MinWidth, DrawingArea.ActualWidth),
                Math.Min(_edgeStartWidth + pointerX - _edgeFrom, DrawingArea.ActualWidth - left)
            );
            CommandBar.Width = width;
            SetCommandBarAt(left, Canvas.GetBottom(CommandFloatSlot), width, CommandBar.ActualHeight);
        }

        /// <summary>
        /// The right edge let go: the width is kept in the settings. A drag cancelled, the pointer taken from it, puts the kept
        /// width back.
        /// </summary>
        internal void EndCommandBarEdge(bool cancelled)
        {
            _edgeDragging = false;

            if (cancelled || !IsCommandLineFloating || Math.Abs(CommandBar.Width - _edgeStartWidth) < 0.5)
            {
                PlaceCommandBar();
                return;
            }

            _model.KeepCommandLinePlace(
                new CadCommandLinePlace(
                    CadCommandLinePlace.Float,
                    Canvas.GetLeft(CommandFloatSlot),
                    Canvas.GetBottom(CommandFloatSlot),
                    CommandBar.Width
                )
            );
        }

        private void OnCommandBarEdgeStarted(object sender, DragStartedEventArgs e) =>
            BeginCommandBarEdge(Mouse.GetPosition(DrawingArea).X);

        private void OnCommandBarEdgeDelta(object sender, DragDeltaEventArgs e) =>
            DragCommandBarEdge(Mouse.GetPosition(DrawingArea).X);

        private void OnCommandBarEdgeCompleted(object sender, DragCompletedEventArgs e) =>
            EndCommandBarEdge(e.Canceled);
    }
}
