using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The floating host of the modeless Layer Properties Manager palette: a borderless resizable window with an upright
    /// 22-wide title bar at the left (close cross, menu button, vertical title), hosting <see cref="LayerManagerPanel"/>.
    /// Shown with <see cref="Window.Show"/> (never <see cref="Window.ShowDialog"/>), clamped to the owner's monitor work area
    /// through <see cref="CadWindowPlacer.MonitorWorkArea(Window)"/>.
    /// </summary>
    public partial class LayerManagerWindow : Window
    {
        /// <summary>The default width of the floating palette, in DIP.</summary>
        internal const double DefaultWidth = 860.0;

        /// <summary>The default height of the floating palette, in DIP.</summary>
        internal const double DefaultHeight = 480.0;

        /// <summary>The minimum width of the floating palette, in DIP.</summary>
        internal const double MinPaletteWidth = 520.0;

        /// <summary>The minimum height of the floating palette, in DIP.</summary>
        internal const double MinPaletteHeight = 300.0;

        /// <summary>The layers dragged from the list onto a group filter: the names, as a string array.</summary>
        internal const string LayerNamesFormat = LayerManagerPanel.LayerNamesFormat;

        private const int WmSysCommand = 0x0112;
        private const int WmEnterSizeMove = 0x0231;
        private const int WmExitSizeMove = 0x0232;
        internal const int ScMove = 0xF010;
        internal const int ScSize = 0xF000;

        private readonly DispatcherTimer _boundsSaveTimer;
        private HwndSource _hwndSource;
        private bool _ownedByWorkspace;
        private bool _closingProgrammatically;
        private bool _readyToSaveBounds;
        private bool _inSizeMove;
        private bool _dragging;
        private Point _dragOffset;
        private bool _allowDocking = true;
        private bool _rememberPosition = true;
        private CadWindowPlacement _pendingBounds;
        private CadWindowPlacement _lastSavedBounds;

        /// <summary>Makes the floating Layer Properties Manager palette over its view model.</summary>
        /// <param name="model">The view model; disposed on close when not owned by a workspace.</param>
        public LayerManagerWindow(LayerManagerViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            Width = DefaultWidth;
            Height = DefaultHeight;
            MinWidth = MinPaletteWidth;
            MinHeight = MinPaletteHeight;
            DataContext = model;
            Panel.WireDialogs(model);
            Panel.EscapeRequested += (s, e) => EscapeRequested?.Invoke(this, EventArgs.Empty);
            _boundsSaveTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(250),
            };
            _boundsSaveTimer.Tick += (s, e) => FlushBounds();
            CaptureBounds = () => CadWindowPlacer.Capture(this);
            Loaded += (s, e) => _readyToSaveBounds = true;
            Closing += OnWindowClosing;
            Closed += OnWindowClosed;
            SizeChanged += OnBoundsChanged;
            LocationChanged += OnBoundsChanged;
        }

        /// <summary>Gets the current view model.</summary>
        public LayerManagerViewModel Model { get; private set; }

        /// <summary>Gets the palette's content, so that a screenshot (<c>--layers</c>) can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Raised when Esc is pressed in the palette outside an inline rename, so focus returns to the canvas.</summary>
        internal event EventHandler EscapeRequested;

        /// <summary>Raised when the user closes the floating palette (cross, Alt+F4 or menu Close).</summary>
        internal event EventHandler UserClosed;

        /// <summary>Called when the floating palette finishes moving or resizing, closes, or docks, to persist its bounds once.</summary>
        internal Action<CadWindowPlacement> BoundsSaved { get; set; }

        /// <summary>Reads the floating palette's current rectangle; defaults to <see cref="CadWindowPlacer.Capture"/>.</summary>
        internal Func<CadWindowPlacement> CaptureBounds { get; set; }

        /// <summary>Delay before a burst of SizeChanged/LocationChanged events flushes once to <see cref="BoundsSaved"/>.</summary>
        internal TimeSpan BoundsSaveDelay
        {
            get => _boundsSaveTimer.Interval;
            set => _boundsSaveTimer.Interval = value;
        }

        /// <summary>Enables bounds-change tracking before <see cref="FrameworkElement.Loaded"/> (for window-free tests).</summary>
        internal void EnableBoundsTracking() => _readyToSaveBounds = true;

        /// <summary>Raises WPF's <see cref="FrameworkElement.SizeChanged"/> event without showing a window (for tests).</summary>
        internal void NotifyRenderSizeChanged(Size previousSize) =>
            OnRenderSizeChanged(new SizeChangedInfo(this, previousSize, widthChanged: true, heightChanged: false));

        /// <summary>Called while dragging the upright title bar with screen coordinates (DIP), so the workspace can show a dock hint.</summary>
        internal Action<Point> DragDockPreview { get; set; }

        /// <summary>Called when the title bar drag ends at screen coordinates (DIP); returns true if the palette docked.</summary>
        internal Func<Point, bool> DragDockDrop { get; set; }

        /// <summary>Called when the user picks Dock Left or Dock Right from the title-bar menu.</summary>
        internal Action<string> DockRequested { get; set; }

        /// <summary>Called when the user toggles Allow Docking in the title-bar menu.</summary>
        internal Action<bool> AllowDockingChanged { get; set; }

        /// <summary>Called when the user toggles Remember position in the title-bar menu.</summary>
        internal Action<bool> RememberPositionChanged { get; set; }

        /// <summary>Marks this window as owned by <see cref="CadWorkspace"/> so switching dock modes does not dispose the model.</summary>
        internal void AttachWorkspace(bool allowDocking, bool rememberPosition)
        {
            _ownedByWorkspace = true;
            _allowDocking = allowDocking;
            _rememberPosition = rememberPosition;
        }

        /// <summary>Updates the menu check states from the model.</summary>
        internal void SyncMenuFlags(bool allowDocking, bool rememberPosition)
        {
            _allowDocking = allowDocking;
            _rememberPosition = rememberPosition;
        }

        /// <summary>Swaps the palette's view model when another drawing becomes current.</summary>
        /// <param name="model">The new drawing's view model.</param>
        internal void SetModel(LayerManagerViewModel model)
        {
            LayerManagerViewModel next = model ?? throw new ArgumentNullException(nameof(model));

            if (!ReferenceEquals(Model, next))
            {
                Panel.UnwireDialogs(Model);
            }

            Model = next;
            DataContext = next;
            Panel.WireDialogs(next);
        }

        /// <summary>Closes the floating window without notifying <see cref="UserClosed"/> or disposing <see cref="Model"/>.</summary>
        internal void CloseWithoutNotify()
        {
            _closingProgrammatically = true;
            SaveBoundsIfNeeded();
            Close();
        }

        /// <summary>
        /// Places the floating palette from saved bounds (when valid on the current monitors) or at 40 DIP inside
        /// <paramref name="canvasTopLeft"/> at 860 by 480 DIP, clamped to the owner's monitor work area.
        /// </summary>
        internal void Place(CadWindowPlacement saved, Point? canvasTopLeft, Func<Window, Rect> workAreaOf = null)
        {
            Rect workArea = (workAreaOf ?? CadWindowPlacer.MonitorWorkArea)(Owner ?? this);

            if (CadWindowPlacer.Restore(this, saved))
            {
                WindowState = WindowState.Normal;
                FitToWorkArea(workArea);
                return;
            }

            WindowStartupLocation = WindowStartupLocation.Manual;
            Width = DefaultWidth;
            Height = DefaultHeight;
            Left = canvasTopLeft.HasValue ? canvasTopLeft.Value.X + 40.0 : workArea.Left + 40.0;
            Top = canvasTopLeft.HasValue ? canvasTopLeft.Value.Y + 40.0 : workArea.Top + 40.0;
            FitToWorkArea(workArea);
        }

        /// <inheritdoc/>
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            FitToOwnerMonitor();
            _hwndSource = PresentationSource.FromVisual(this) as HwndSource;
            _hwndSource?.AddHook(WndProc);
        }

        /// <summary>
        /// Clamps the palette's size and position to the work area of its owner's monitor (or its own / primary monitor
        /// when it has no owner), reusing <see cref="CadWindowPlacer.MonitorWorkArea(Window)"/>.
        /// </summary>
        internal void FitToOwnerMonitor(Func<Window, Rect> workAreaOf = null)
        {
            Rect workArea = (workAreaOf ?? CadWindowPlacer.MonitorWorkArea)(Owner ?? this);
            FitToWorkArea(workArea);
        }

        /// <summary>
        /// Clamps the palette's width, height, left and top to fit inside <paramref name="workArea"/> (with a 16-DIP margin
        /// and floors of 520 by 300 DIPs).
        /// </summary>
        internal void FitToWorkArea(Rect workArea)
        {
            double maxWidth = Math.Max(MinPaletteWidth, workArea.Width - 16.0);
            double maxHeight = Math.Max(MinPaletteHeight, workArea.Height - 16.0);
            double currentWidth = double.IsNaN(Width) || Width <= 0.0 ? DefaultWidth : Width;
            double currentHeight = double.IsNaN(Height) || Height <= 0.0 ? DefaultHeight : Height;
            double width = Math.Max(MinPaletteWidth, Math.Min(currentWidth, maxWidth));
            double height = Math.Max(MinPaletteHeight, Math.Min(currentHeight, maxHeight));
            Width = width;
            Height = height;

            double maxLeft = Math.Max(workArea.Left, workArea.Right - width);
            double maxTop = Math.Max(workArea.Top, workArea.Bottom - height);

            if (double.IsNaN(Left) || double.IsNaN(Top))
            {
                Left = Math.Max(workArea.Left, Math.Min(workArea.Left + 40.0, maxLeft));
                Top = Math.Max(workArea.Top, Math.Min(workArea.Top + 40.0, maxTop));
            }
            else
            {
                Left = Math.Max(workArea.Left, Math.Min(Left, maxLeft));
                Top = Math.Max(workArea.Top, Math.Min(Top, maxTop));
            }
        }

        /// <summary>
        /// Builds the palette title-bar menu shared by the floating window and the docked slot:
        /// Move, Size, Close, Allow Docking, Dock Left, Dock Right, Remember position.
        /// </summary>
        internal static ContextMenu BuildPaletteMenu(
            FrameworkElement host,
            bool isDocked,
            string currentDock,
            bool allowDocking,
            bool rememberPosition,
            Action onMove,
            Action onSize,
            Action onClose,
            Action<bool> onAllowDocking,
            Action<string> onDock,
            Action<bool> onRememberPosition
        )
        {
            var menu = new ContextMenu { Style = host.TryFindResource("GhContextMenu") as Style };
            Style itemStyle = host.TryFindResource("GhMenuItem") as Style;
            Style sepStyle = host.TryFindResource("GhMenuSeparator") as Style;

            MenuItem Item(
                string header,
                Action click,
                bool enabled = true,
                bool checkable = false,
                bool isChecked = false
            ) => PaletteMenuItem(itemStyle, header, click, enabled, checkable, isChecked);

            menu.Items.Add(Item(CadTexts.Get("ui.layer-manager.move"), onMove, enabled: !isDocked && onMove != null));
            menu.Items.Add(Item(CadTexts.Get("ui.layer-manager.size"), onSize, enabled: !isDocked && onSize != null));
            menu.Items.Add(Item(CadTexts.Get("ui.layer-manager.close"), onClose));
            menu.Items.Add(new Separator { Style = sepStyle });
            menu.Items.Add(
                Item(
                    CadTexts.Get("ui.layer-manager.allow-docking"),
                    () => onAllowDocking?.Invoke(!allowDocking),
                    checkable: true,
                    isChecked: allowDocking
                )
            );
            menu.Items.Add(
                Item(
                    CadTexts.Get("ui.layer-manager.dock-left"),
                    () => onDock?.Invoke(CadTexts.Get("ui.layer-manager.left")),
                    enabled: allowDocking && !string.Equals(currentDock, "Left", StringComparison.OrdinalIgnoreCase)
                )
            );
            menu.Items.Add(
                Item(
                    CadTexts.Get("ui.layer-manager.dock-right"),
                    () => onDock?.Invoke(CadTexts.Get("ui.layer-manager.right")),
                    enabled: allowDocking && !string.Equals(currentDock, "Right", StringComparison.OrdinalIgnoreCase)
                )
            );

            if (isDocked)
            {
                menu.Items.Add(
                    Item(CadTexts.Get("ui.layer-manager.float"), () =>
                        onDock?.Invoke(CadTexts.Get("ui.layer-manager.float"))
                    )
                );
            }

            menu.Items.Add(new Separator { Style = sepStyle });
            menu.Items.Add(
                Item(
                    CadTexts.Get("ui.layer-manager.remember-position"),
                    () => onRememberPosition?.Invoke(!rememberPosition),
                    checkable: true,
                    isChecked: rememberPosition
                )
            );
            return menu;
        }

        /// <summary>An item of a palette's title-bar menu.</summary>
        internal static MenuItem PaletteMenuItem(
            Style style,
            string header,
            Action click,
            bool enabled,
            bool checkable,
            bool isChecked
        )
        {
            var item = new MenuItem
            {
                Header = header,
                Style = style,
                IsEnabled = enabled,
                IsCheckable = checkable,
                IsChecked = isChecked,
            };
            item.Click += (s, e) => click?.Invoke();
            return item;
        }

        private void OnClose(object sender, RoutedEventArgs e) => Close();

        private void OnWindowClosing(object sender, CancelEventArgs e)
        {
            if (!e.Cancel)
            {
                SaveBoundsIfNeeded();
            }
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            _boundsSaveTimer.Stop();

            if (_hwndSource != null)
            {
                _hwndSource.RemoveHook(WndProc);
                _hwndSource = null;
            }

            Panel.UnwireDialogs(Model);

            if (!_ownedByWorkspace)
            {
                Model?.Dispose();
            }
            else if (!_closingProgrammatically && !Dispatcher.HasShutdownStarted)
            {
                UserClosed?.Invoke(this, EventArgs.Empty);
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WmEnterSizeMove)
            {
                _inSizeMove = true;
                _boundsSaveTimer.Stop();
            }
            else if (msg == WmExitSizeMove)
            {
                _inSizeMove = false;
                SaveBoundsIfNeeded();
            }

            return IntPtr.Zero;
        }

        private void OnBoundsChanged(object sender, EventArgs e)
        {
            if (_readyToSaveBounds)
            {
                NoteBoundsChanged();
            }
        }

        internal void NoteBoundsChanged()
        {
            if (!_rememberPosition || _closingProgrammatically || _dragging)
            {
                return;
            }

            CadWindowPlacement captured = CaptureBounds?.Invoke();

            if (captured == null)
            {
                return;
            }

            _pendingBounds = captured;

            if (_inSizeMove)
            {
                return;
            }

            _boundsSaveTimer.Stop();
            _boundsSaveTimer.Start();
        }

        private void SaveBoundsIfNeeded()
        {
            if (!_rememberPosition)
            {
                _boundsSaveTimer.Stop();
                _pendingBounds = null;
                return;
            }

            if (_pendingBounds == null && _readyToSaveBounds)
            {
                _pendingBounds = CaptureBounds?.Invoke();
            }

            FlushBounds();
        }

        internal void FlushBounds()
        {
            _boundsSaveTimer.Stop();
            CadWindowPlacement toSave = _pendingBounds;
            _pendingBounds = null;

            if (toSave != null && _rememberPosition && !SameBounds(toSave, _lastSavedBounds))
            {
                _lastSavedBounds = toSave;
                BoundsSaved?.Invoke(toSave);
            }
        }

        private static bool SameBounds(CadWindowPlacement a, CadWindowPlacement b) =>
            a != null
            && b != null
            && a.Left == b.Left
            && a.Top == b.Top
            && a.Width == b.Width
            && a.Height == b.Height
            && a.IsMaximized == b.IsMaximized
            && Math.Abs(a.DpiScale - b.DpiScale) < 1e-6;

        private void OnTitleBarDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject source && IsInsideButton(source))
            {
                return;
            }

            if (e.ButtonState == MouseButtonState.Pressed && TitleBar.CaptureMouse())
            {
                _dragging = true;
                _dragOffset = e.GetPosition(this);
                e.Handled = true;
            }
        }

        private void OnTitleBarMove(object sender, MouseEventArgs e)
        {
            if (!_dragging || e.LeftButton != MouseButtonState.Pressed)
            {
                return;
            }

            Point screen = CadWindowPlacer.PointToScreenDip(this, e.GetPosition(this));
            Left = screen.X - _dragOffset.X;
            Top = screen.Y - _dragOffset.Y;

            if (_allowDocking)
            {
                DragDockPreview?.Invoke(screen);
            }
        }

        private void OnTitleBarUp(object sender, MouseButtonEventArgs e)
        {
            if (!_dragging)
            {
                return;
            }

            Point screen = CadWindowPlacer.PointToScreenDip(this, e.GetPosition(this));
            _dragging = false;
            TitleBar.ReleaseMouseCapture();
            e.Handled = true;

            if (_allowDocking && DragDockDrop != null && DragDockDrop(screen))
            {
                return;
            }

            if (_rememberPosition)
            {
                _pendingBounds = CaptureBounds?.Invoke();
                FlushBounds();
            }
        }

        private void OnTitleBarLost(object sender, MouseEventArgs e)
        {
            if (_dragging)
            {
                _dragging = false;
                DragDockPreview?.Invoke(new Point(double.NaN, double.NaN));
            }
        }

        private void OnTitleBarRightUp(object sender, MouseButtonEventArgs e)
        {
            OpenPaletteMenu(TitleBar);
            e.Handled = true;
        }

        private void OnMenuButtonClick(object sender, RoutedEventArgs e)
        {
            OpenPaletteMenu(MenuButton);
            e.Handled = true;
        }

        private void OpenPaletteMenu(FrameworkElement target)
        {
            ContextMenu menu = BuildPaletteMenu(
                this,
                isDocked: false,
                currentDock: CadTexts.Get("ui.layer-manager.float"),
                allowDocking: _allowDocking,
                rememberPosition: _rememberPosition,
                onMove: () => SendSysCommand(this, ScMove),
                onSize: () => SendSysCommand(this, ScSize),
                onClose: Close,
                onAllowDocking: allow =>
                {
                    _allowDocking = allow;
                    AllowDockingChanged?.Invoke(allow);
                },
                onDock: side =>
                {
                    SaveBoundsIfNeeded();
                    DockRequested?.Invoke(side);
                },
                onRememberPosition: remember =>
                {
                    _rememberPosition = remember;
                    RememberPositionChanged?.Invoke(remember);
                }
            );
            menu.PlacementTarget = target;
            menu.IsOpen = true;
        }

        /// <summary>Starts the system's Move or Size of a borderless palette window.</summary>
        internal static void SendSysCommand(Window window, int command)
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;

            if (handle != IntPtr.Zero)
            {
                PostMessage(handle, WmSysCommand, (IntPtr)command, IntPtr.Zero);
            }
        }

        /// <summary>Returns whether <paramref name="element"/> lies inside a <see cref="Button"/> in the visual tree.</summary>
        internal static bool IsInsideButton(DependencyObject element)
        {
            for (DependencyObject at = element; at != null; at = VisualTreeHelper.GetParent(at))
            {
                if (at is Button)
                {
                    return true;
                }
            }

            return false;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    }
}
