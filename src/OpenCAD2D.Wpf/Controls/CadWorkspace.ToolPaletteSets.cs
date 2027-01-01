using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    // The sets of palettes of the tools of OpenCAD2D.Mgd (PaletteSet). Each is one more palette of the app's own: a slot
    // beside Properties and the others, with its own window while it floats, so that docking, dragging, the menu, Clean
    // Screen and HIDEPALETTES are theirs too.
    public partial class CadWorkspace : ICadToolPaletteWindow
    {
        private const double ToolSetWidth = 334.0;
        private const double ToolSetHeight = 600.0;
        private const double ToolSetMinWidth = 220.0;
        private const double ToolSetMinHeight = 160.0;

        private sealed class ToolSet
        {
            public CadToolPaletteSet Set;
            public PaletteSlot Slot;
            public Window Window;
            public CadToolSetView View;
        }

        // In the order they were opened, which is the order they stand in where nothing else tells them apart.
        private readonly List<ToolSet> _toolSets = new List<ToolSet>();
        private bool _toolCommandsRun;
        private int _giveBackQueued;
        private bool _giveBackForQuestion;
        private Window _hostFollowed;

        /// <summary>Gets or sets whether the control of a tool that holds the keyboard is a button; a test says so.</summary>
        internal Func<bool> IsToolButtonFocused { get; set; } = NativeFocusIsButton;

        /// <summary>Makes this workspace the one the tools' sets of palettes are shown in.</summary>
        internal void AttachToolPalettes()
        {
            CadCodeHost.Palettes = this;
            OpenToolPalettes();
        }

        /// <summary>Gets the window of a tool's set, floating or docked; null while it is not open.</summary>
        internal Window ToolSetWindow(string key) => Find(key)?.Window;

        /// <summary>Gets what a tool's set shows; null while it is not open.</summary>
        internal CadToolSetView ToolSetViewOf(string key) => Find(key)?.View;

        private ToolSet Find(string key) => _toolSets.FirstOrDefault(t => t.Set.Key == key);

        private IEnumerable<string> AllPaletteNames() =>
            GlobalSettings.PaletteNames.Concat(_toolSets.Select(t => t.Set.Key));

        // A window that can own and show one: shown itself, or a test's.
        private bool ShowsPalettes =>
            ShowPaletteWindow != null || (IsLoaded && Window.GetWindow(this)?.IsVisible == true);

        /// <summary>
        /// Shows the sets the tools have open and this window has not, and once, at the start, runs the command of each set
        /// that was left open and whose tool is loaded.
        /// </summary>
        internal void OpenToolPalettes()
        {
            if (_model == null || !ReferenceEquals(CadCodeHost.Palettes, this) || !ShowsPalettes)
            {
                return;
            }

            FollowHost();

            foreach (CadToolPaletteSet set in ToolPaletteSets())
            {
                if (set.Open && Find(set.Key) == null)
                {
                    Open(set);
                }
            }

            // What is sent while a command asks answers it (a kept command typed into LINE is an "Invalid point"), so the
            // commands wait until the command line is free; the end of a command looks again.
            CadCommandSession session = _model.Session;

            if (
                !_toolCommandsRun
                && _model.HasDocument
                && session != null
                && !session.IsRunning
                && !session.IsLispWaiting
                && !session.IsScriptRunning
            )
            {
                _toolCommandsRun = true;
                RunToolPaletteCommands();
            }
        }

        // A command ended: the kept commands that waited for it are looked at again, once what ran it has returned.
        private void FollowToolPaletteCommands()
        {
            if (!_toolCommandsRun && !_model.IsCommandRunning && ReferenceEquals(CadCodeHost.Palettes, this))
            {
                Dispatcher.BeginInvoke(new Action(OpenToolPalettes), DispatcherPriority.Background);
            }
        }

        private static IReadOnlyList<CadToolPaletteSet> ToolPaletteSets() =>
            CadCodeHost.PaletteSets?.Invoke() ?? Array.Empty<CadToolPaletteSet>();

        // As AutoCAD: a set left open is shown by its command. A command is there only where its tool is loaded, so that a
        // tool that is not trusted runs nothing.
        private void RunToolPaletteCommands()
        {
            CadCommandSession session = _model.Session;
            bool sent = false;
            IReadOnlyList<CadToolPaletteSet> sets = ToolPaletteSets();

            foreach (string key in _model.Settings.ToolPaletteKeys)
            {
                CadToolPaletteKept kept = _model.Settings.ToolPalette(key);

                if (
                    kept.Open
                    && kept.Command.Length > 0
                    && !sets.Any(s => s.Key == key && s.Open)
                    && session.Registry.Find(kept.Command) != null
                )
                {
                    session.QueueSentCommand(kept.Command + "\n", echo: false);
                    sent = true;
                }
            }

            if (sent)
            {
                session.TypeSentNow();
            }
        }

        // A workspace switched to opens and closes the sets it keeps.
        private void FollowToolPalettesSwitch()
        {
            IReadOnlyList<CadToolPaletteSet> sets = ToolPaletteSets();

            foreach (string key in _model.Settings.ToolPaletteKeys)
            {
                bool open = _model.Settings.ToolPalette(key).Open;
                CadToolPaletteSet set = sets.FirstOrDefault(s => s.Key == key);

                if (set != null && set.Open != open)
                {
                    set.Owner?.Show(open);
                }
            }

            // Those open already are arranged by the switch itself, once, with the app's own.
            _toolCommandsRun = false;
            OpenToolPalettes();
        }

        private void OnToolThread()
        {
            if (!Dispatcher.CheckAccess())
            {
                throw new InvalidOperationException(
                    // not translated: for programmers (D9)
                    "A tool's palette is used on the thread of OpenCAD2D's window, not on another."
                );
            }
        }

        void ICadToolPaletteWindow.Open(CadToolPaletteSet set)
        {
            OnToolThread();

            // Before the window is shown, the set waits: OpenToolPalettes shows it then.
            if (_model != null && ShowsPalettes)
            {
                Open(set);
            }
        }

        private void Open(CadToolPaletteSet set)
        {
            FollowHost();
            ToolSet open = Find(set.Key);

            if (open != null)
            {
                Unhide(open.Slot);
                ArrangePalettes();
                TellToolPalettes();
                return;
            }

            string key = set.Key;
            CadToolPaletteKept kept = _model.Settings.ToolPalette(key);
            var view = new CadToolSetView(set);
            Window window = NewToolSetWindow(set);
            window.Content = view;
            var slot = new PaletteSlot
            {
                Name = key,
                Title = set.Name,
                AskedSide = set.TitleSide,
            };
            var made = new ToolSet
            {
                Set = set,
                Slot = slot,
                Window = window,
                View = view,
            };

            // Never shown before: as the tool asks. Else as the user left it.
            if (kept == null)
            {
                CadPaletteState asked = _model.Settings.PaletteState(key);
                string dock = set.Dock ?? CadPaletteState.Float;
                _model.KeepPaletteState(
                    key,
                    new CadPaletteState(
                        dock,
                        dock == CadPaletteState.Left ? CadPaletteState.Left : asked.Side,
                        NextOrder(key, dock),
                        1.0,
                        set.DocksLeft || set.DocksRight
                    )
                );
            }

            _slots.Add(key, slot);
            _toolSets.Add(made);
            KeepToolSet(set, open: true, window: null);

            // Where it floats: kept, brought inside the monitors there are now; else as the tool asks, else beside the drawing.
            CadWindowPlacer.Remember(
                window,
                _model,
                s => s.ToolPalette(key)?.Window,
                (s, place) =>
                    s.KeepToolPalette(
                        key,
                        (s.ToolPalette(key) ?? new CadToolPaletteKept(true, set.Command, null)).WithWindow(place)
                    )
            );
            PresentPalette(key, window);
            WatchToolSet(made);
            TellToolPalettes();
        }

        private Window NewToolSetWindow(CadToolPaletteSet set)
        {
            var window = new Window
            {
                Title = set.Name,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.CanResize,
                ShowInTaskbar = false,
                ShowActivated = false,
                MinWidth = Math.Max(ToolSetMinWidth, set.MinWidth),
                MinHeight = Math.Max(ToolSetMinHeight, set.MinHeight),
                WindowStartupLocation = WindowStartupLocation.Manual,
            };
            window.Width = Math.Max(window.MinWidth, set.Width ?? ToolSetWidth);
            window.Height = Math.Max(window.MinHeight, set.Height ?? ToolSetHeight);
            window.SetResourceReference(BackgroundProperty, "GhPanel");
            window.Resources.MergedDictionaries.Add(Resources);
            WindowChrome.SetWindowChrome(
                window,
                new WindowChrome
                {
                    CaptionHeight = 0,
                    ResizeBorderThickness = new Thickness(6),
                    GlassFrameThickness = new Thickness(0),
                    CornerRadius = new CornerRadius(0),
                    UseAeroCaptionButtons = false,
                }
            );
            Window owner = Window.GetWindow(this);

            if (owner != null && owner.IsVisible)
            {
                window.Owner = owner;
            }

            Point? canvas = CanvasTopLeftOnScreen();
            window.Left = set.Left ?? (canvas?.X ?? 0.0) + 40.0;
            window.Top = set.Top ?? (canvas?.Y ?? 0.0) + 40.0;
            return window;
        }

        // After PresentPalette, whose own handler of Closed has taken the frame out.
        private void WatchToolSet(ToolSet tool)
        {
            tool.Window.Closed += (s, e) =>
            {
                if (!_toolSets.Contains(tool))
                {
                    return;
                }

                bool byUser = !_detaching && !((ICadWorkspaceHost)this).IsClosing;
                Forget(tool);

                if (byUser)
                {
                    KeepToolSet(tool.Set, open: false, window: null);
                    tool.Set.Owner?.Closed();
                    _model?.NoteArrangementChanged();
                }
            };
            tool.Window.LocationChanged += (s, e) => tool.Set.Owner?.Changed();
            tool.Window.SizeChanged += (s, e) => tool.Set.Owner?.Changed();
            CadPaletteFrame frame = tool.Slot.Frame;
            frame.SizeChanged += (s, e) => tool.Set.Owner?.Changed();
            frame.IsKeyboardFocusWithinChanged += (s, e) =>
            {
                if ((bool)e.NewValue)
                {
                    tool.Set.Owner?.Focused();
                }
            };
            frame.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.F1 && tool.Set.Owner?.Help() == true)
                {
                    e.Handled = true;
                }
            };
        }

        private void Forget(ToolSet tool)
        {
            _toolSets.Remove(tool);
            _slots.Remove(tool.Set.Key);

            if (ReferenceEquals(_dragged, tool.Slot))
            {
                EndPaletteDrag();
            }

            tool.View.Release();
        }

        private void KeepToolSet(CadToolPaletteSet set, bool open, CadWindowPlacement window)
        {
            CadToolPaletteKept kept = _model?.Settings.ToolPalette(set.Key);

            if (_model == null || (kept != null && kept.Open == open && window == null && kept.Command == set.Command))
            {
                return;
            }

            _model.ChangeSettings(
                s =>
                    s.KeepToolPalette(
                        set.Key,
                        new CadToolPaletteKept(open, set.Command, window ?? s.ToolPalette(set.Key)?.Window)
                    ),
                "a tool's palette was opened or closed" // not translated: the reason a log of the settings gives
            );
        }

        void ICadToolPaletteWindow.Close(CadToolPaletteSet set, bool stays)
        {
            OnToolThread();
            ToolSet tool = Find(set.Key);

            if (!stays)
            {
                KeepToolSet(set, open: false, window: null);
            }

            if (tool == null || !ReferenceEquals(tool.Set, set))
            {
                return;
            }

            // Out of the list before the window closes: its closing is not the user's.
            Window window = tool.Window;
            CadPaletteFrame frame = tool.Slot.Frame;
            Forget(tool);
            window.Close();
            (frame?.Parent as Panel)?.Children.Remove(frame);
            ArrangePalettes();
            _model?.NoteArrangementChanged();
        }

        void ICadToolPaletteWindow.Refresh(CadToolPaletteSet set)
        {
            OnToolThread();
            ToolSet tool = Find(set.Key);

            if (tool == null)
            {
                return;
            }

            tool.Slot.Title = set.Name;
            tool.Window.Title = set.Name;

            if (tool.Slot.Frame != null)
            {
                tool.Slot.Frame.Title = set.Name;
            }

            tool.Window.MinWidth = Math.Max(ToolSetMinWidth, set.MinWidth);
            tool.Window.MinHeight = Math.Max(ToolSetMinHeight, set.MinHeight);
            tool.Window.Width = Math.Max(tool.Window.Width, tool.Window.MinWidth);
            tool.Window.Height = Math.Max(tool.Window.Height, tool.Window.MinHeight);
            tool.Slot.AskedSide = set.TitleSide;
            tool.View.Update();

            if (tool.Slot.Frame?.IsStrip == true)
            {
                ShowStrip(tool.Slot);
            }
        }

        void ICadToolPaletteWindow.Place(CadToolPaletteSet set, bool dock, bool move, bool size)
        {
            OnToolThread();
            ToolSet tool = Find(set.Key);

            if (tool == null || _model == null)
            {
                return;
            }

            if (move)
            {
                tool.Slot.DroppedSide = null;
                tool.Window.Left = set.Left ?? tool.Window.Left;
                tool.Window.Top = set.Top ?? tool.Window.Top;
            }

            if (size)
            {
                tool.Window.Width = Math.Max(tool.Window.MinWidth, set.Width ?? tool.Window.Width);
                tool.Window.Height = Math.Max(tool.Window.MinHeight, set.Height ?? tool.Window.Height);
            }

            if (dock && set.Dock != null)
            {
                // The tool docks it, whether or not the user may drag it there.
                CadPaletteState state = _model.Settings.PaletteState(set.Key);

                if (state.Dock != set.Dock)
                {
                    _model.KeepPaletteState(set.Key, state.WithDock(set.Dock, NextOrder(set.Key, set.Dock)));
                }

                ArrangePalettes();
                _model.NoteArrangementChanged();
            }

            TellToolPalettes();
        }

        CadToolPalettePlace ICadToolPaletteWindow.Read(CadToolPaletteSet set)
        {
            OnToolThread();
            ToolSet tool = Find(set.Key);
            return tool == null || !ReferenceEquals(tool.Set, set) ? null : Read(tool);
        }

        private CadToolPalettePlace Read(ToolSet tool)
        {
            PaletteSlot slot = tool.Slot;
            CadPaletteFrame frame = slot.Frame;
            var place = new CadToolPalettePlace
            {
                Shown = !slot.Hidden && slot.Window != null,
                Where = PaletteWhere(slot.Name) ?? _model.Settings.PaletteState(slot.Name).Dock,
                TitleSide = frame?.StripSide ?? CadPaletteState.Left,
            };

            if (place.Where == CadPaletteState.Float)
            {
                place.Left = tool.Window.Left;
                place.Top = tool.Window.Top;
                place.Width = tool.Window.Width;
                place.Height = tool.Window.Height;
                place.Handle = new WindowInteropHelper(tool.Window).Handle;
            }
            else
            {
                CadPaletteColumn column = place.Where == CadPaletteState.Left ? LeftPalettes : RightPalettes;
                place.Width = frame?.ActualWidth > 0 ? frame.ActualWidth : column.Panel.Width;
                place.Height = frame?.ActualHeight > 0 ? frame.ActualHeight : tool.Window.Height;

                if (frame != null && PresentationSource.FromVisual(frame) != null)
                {
                    Point at = CadWindowPlacer.PointToScreenDip(frame, new Point(0, 0));
                    place.Left = at.X;
                    place.Top = at.Y;
                }

                place.Handle = CadCodeHost.MainWindow;
            }

            FrameworkElement content = tool.View.ContentArea;
            place.ContentWidth = content.ActualWidth > 0 ? content.ActualWidth : place.Width;
            place.ContentHeight = content.ActualHeight > 0 ? content.ActualHeight : place.Height;
            return place;
        }

        void ICadToolPaletteWindow.Arrange()
        {
            OnToolThread();
            ArrangePalettes();
        }

        // The sets' tools are told that something of the palettes may have changed; each says what did.
        private void TellToolPalettes()
        {
            foreach (ToolSet tool in _toolSets.ToList())
            {
                tool.Set.Owner?.Changed();
            }
        }

        // The app's window moved.
        private void FollowHost()
        {
            Window host = Window.GetWindow(this);

            if (host != null && !ReferenceEquals(host, _hostFollowed))
            {
                _hostFollowed = host;
                host.LocationChanged += (s, e) =>
                {
                    foreach (ToolSet tool in _toolSets.ToList())
                    {
                        tool.Set.Owner?.HostMoved();
                    }
                };
            }
        }

        private int NextOrder(string name, string dock) =>
            AllPaletteNames()
                .Where(n => n != name)
                .Select(n => _model.Settings.PaletteState(n))
                .Where(s => s.Dock == dock)
                .Select(s => s.Order + 1)
                .DefaultIfEmpty(0)
                .Max();

        // Whether a tool lets the user dock its set at a side; a palette of the app's docks at both.
        private bool MayDockAt(string name, string side)
        {
            CadToolPaletteSet set = Find(name)?.Set;
            return set == null || (side == CadPaletteState.Left ? set.DocksLeft : set.DocksRight);
        }

        // The items a tool adds to its set's menu.
        private void AddToolItems(ContextMenu menu, string name)
        {
            IReadOnlyList<CadToolMenuItem> items = Find(name)?.Set.Owner?.MenuItems();

            if (items == null || items.Count == 0)
            {
                return;
            }

            menu.Items.Add(new Separator { Style = TryFindResource("GhMenuSeparator") as Style });
            var style = TryFindResource("GhMenuItem") as Style;

            MenuItem Made(CadToolMenuItem item)
            {
                MenuItem made = LayerManagerWindow.PaletteMenuItem(
                    style,
                    item.Text,
                    () => item.Run?.Invoke(),
                    item.IsEnabled,
                    item.IsChecked,
                    item.IsChecked
                );

                foreach (CadToolMenuItem under in item.Items)
                {
                    made.Items.Add(under.IsSeparator ? new Separator() : (object)Made(under));
                }

                return made;
            }

            foreach (CadToolMenuItem item in items)
            {
                menu.Items.Add(item.IsSeparator ? new Separator() : (object)Made(item));
            }
        }

        void ICadToolPaletteWindow.GiveKeyboardBack(bool question)
        {
            // With no set of a tool open nothing of a tool's holds the keyboard.
            if (_toolSets.Count == 0)
            {
                return;
            }

            // Code asks from the thread it runs on; a lock in a loop asks over and over, and one look answers all of them.
            if (question)
            {
                System.Threading.Volatile.Write(ref _giveBackForQuestion, true);
            }

            if (System.Threading.Interlocked.Exchange(ref _giveBackQueued, 1) == 0)
            {
                // Once what runs now has returned: a button's click still holds the keyboard while its code runs.
                Dispatcher.BeginInvoke(
                    new Action(() =>
                    {
                        System.Threading.Volatile.Write(ref _giveBackQueued, 0);
                        bool asked = _giveBackForQuestion;
                        _giveBackForQuestion = false;
                        GiveBack(asked);
                    }),
                    DispatcherPriority.Background
                );
            }
        }

        /// <summary>
        /// Gets whether a control of a tool's palette that keeps its keys, as a box does, has the keyboard: one of Windows
        /// Forms (a window of its own inside the app's, while which WPF has no focused element), or a password box or a cell
        /// of a grid of WPF, where typing begins the edit.
        /// </summary>
        private bool IsKeyboardInToolControl =>
            _toolSets.Count > 0
            && (Keyboard.FocusedElement is HwndHost || ToolSetOfNativeFocus() != null || IsInToolBox());

        private bool IsInToolBox() =>
            Keyboard.FocusedElement is Control focused
            && (focused is PasswordBox || focused is DataGridCell)
            && CadPaletteFrame.Of(focused) is CadPaletteFrame frame
            && _toolSets.Any(t => ReferenceEquals(t.Slot.Frame, frame));

        private ToolSet ToolSetOfNativeFocus()
        {
            IntPtr focus = GetFocus();

            // The keyboard in a window of WPF is in none of a tool's controls.
            return focus == IntPtr.Zero || HwndSource.FromHwnd(focus) != null
                ? null
                : _toolSets.FirstOrDefault(t => HoldsNativeFocus(t.View));
        }

        private static bool HoldsNativeFocus(DependencyObject element)
        {
            if (element is HwndHost host)
            {
                return ((IKeyboardInputSink)host).HasFocusWithin();
            }

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
            {
                if (HoldsNativeFocus(VisualTreeHelper.GetChild(element, i)))
                {
                    return true;
                }
            }

            return false;
        }

        private void GiveBack(bool question)
        {
            var focused = Keyboard.FocusedElement as DependencyObject;
            CadPaletteFrame frame = focused == null ? null : CadPaletteFrame.Of(focused);
            ToolSet tool =
                frame == null
                    ? ToolSetOfNativeFocus()
                    : _toolSets.FirstOrDefault(t => ReferenceEquals(t.Slot.Frame, frame));

            if (tool == null)
            {
                return;
            }

            // Code that draws as a value is typed leaves the box the keyboard: only a button gives it away.
            if (
                !question
                && (
                    tool.Set.KeepFocus
                    || !(focused is ButtonBase || ((focused == null || focused is HwndHost) && IsToolButtonFocused()))
                )
            )
            {
                return;
            }

            Window.GetWindow(this)?.Activate();
            CanvasView.Focus();
            Keyboard.Focus(CanvasView);
        }

        // What a tool drags (Application.DoDragDrop) is told to its target over the drawing, and nowhere else.
        private bool TakeToolDrag(DragEventArgs e, bool drop)
        {
            ICadToolDrag drag = CadCodeHost.Drag;

            if (drag == null || !e.Data.GetDataPresent(CadCodeHost.ToolDragFormat))
            {
                return false;
            }

            Point at = e.GetPosition(CanvasView);
            e.Effects = DragDropEffects.None;
            e.Handled = true;

            if (
                IsOverPalette(e.OriginalSource)
                || !new Rect(0, 0, CanvasView.ActualWidth, CanvasView.ActualHeight).Contains(at)
                || PresentationSource.FromVisual(CanvasView) == null
            )
            {
                drag.Leave();
                return true;
            }

            Point screen = CanvasView.PointToScreen(at);
            int keys = (int)e.KeyStates;
            int x = (int)Math.Round(screen.X);
            int y = (int)Math.Round(screen.Y);
            e.Effects = (DragDropEffects)(drop ? drag.Drop(keys, x, y) : drag.Over(keys, x, y));
            return true;
        }

        private static bool NativeFocusIsButton()
        {
            IntPtr focus = GetFocus();

            if (focus == IntPtr.Zero)
            {
                return false;
            }

            var name = new StringBuilder(128);
            return GetClassName(focus, name, name.Capacity) > 0
                && name.ToString().IndexOf("BUTTON", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetFocus();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder name, int count);
    }
}
