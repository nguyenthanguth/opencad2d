using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Shell;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The palettes that float or dock: Properties, Tool Palettes, DesignCenter, External References, Sheet Set Manager and
    /// Blocks. Each is one <see cref="CadPaletteFrame"/> that is moved between a column beside the canvas and a floating
    /// window, by its menu, by dragging its title or by double-clicking it. The five that are windows of their own keep
    /// their window, which is shown while they float and hidden while they are docked.
    /// </summary>
    public partial class CadWorkspace : ICadWorkspaceHost
    {
        private const string Properties = "Properties";
        private const double DesignCenterWidth = 500.0;

        private sealed class PaletteSlot
        {
            public string Name;
            public string Title;
            public CadPaletteFrame Frame;
            public Window Window;
            public bool HiddenByCleanScreen;
            public bool HiddenByCommand;
            public Action Refresh;

            // The strip side a tool asked for its set; null to go by where the window is.
            public string AskedSide;

            // The strip side and left edge a drop gave the window, kept until the window moves.
            public string DroppedSide;
            public double DroppedLeft;

            public bool Hidden => HiddenByCleanScreen || HiddenByCommand;
        }

        private readonly Dictionary<string, PaletteSlot> _slots = new Dictionary<string, PaletteSlot>(
            StringComparer.Ordinal
        );
        private PaletteSlot _dragged;
        private Point _draggedFrom;
        private Point _dragOffset;
        private bool _paletteDragging;
        private CancelEventArgs _closing;
        private bool _switching;
        private bool _detaching;
        private QuickCalcWindow _hiddenQuickCalc;

        /// <summary>Whether the host window is closing and no handler has cancelled it.</summary>
        private bool HostClosing => _closing != null && !_closing.Cancel;

        /// <summary>Shows a floating palette's window; a test sets one that gives it a handle and shows nothing.</summary>
        internal Action<Window> ShowPaletteWindow { get; set; }

        /// <summary>Gets the floating window of Properties, or null while it is docked or closed.</summary>
        internal Window PropertiesWindow => _slots[Properties].Window;

        private void StartPalettes()
        {
            string[] titles =
            {
                CadTexts.Get("ui.workspace.palette.properties"),
                CadTexts.Get("ui.workspace.palette.tool-palettes"),
                CadTexts.Get("ui.workspace.palette.designcenter"),
                CadTexts.Get("ui.workspace.palette.external-references"),
                CadTexts.Get("ui.workspace.palette.sheet-set-manager"),
                CadTexts.Get("ui.workspace.palette.blocks"),
            };

            for (int i = 0; i < titles.Length; i++)
            {
                string name = GlobalSettings.PaletteNames[i];
                _slots.Add(name, new PaletteSlot { Name = name, Title = titles[i] });
            }

            PropertiesHolder.Child = null;
            PropertiesDock.Adopt(this, Resources);
            // Its own visibility says whether Properties is shown, wherever it is.
            PropertiesDock.SetBinding(
                VisibilityProperty,
                new System.Windows.Data.Binding("DataContext.IsPropertiesPanelVisible")
                {
                    Source = this,
                    Converter = (System.Windows.Data.IValueConverter)Resources["Shown"],
                }
            );
            PropertiesDock.SetValue(System.Windows.Documents.TextElement.FontSizeProperty, 12.0);
            System.Windows.Media.TextOptions.SetTextFormattingMode(
                PropertiesDock,
                System.Windows.Media.TextFormattingMode.Display
            );
            Wire(_slots[Properties], PropertiesDock);

            foreach (CadPaletteColumn column in new[] { LeftPalettes, RightPalettes })
            {
                CadPaletteColumn at = column;
                string side = at == LeftPalettes ? CadPaletteState.Left : CadPaletteState.Right;
                at.Edge.Tag = side;
                at.Edge.DragDelta += OnPanelEdgeDrag;
                at.Edge.DragCompleted += OnPanelEdgeDone;
                at.BarDragged += (bar, delta) => DragPaletteBar(side, bar, delta);
                at.BarDone += () => KeepPaletteShares(side);
            }

            DockArea.SizeChanged += (s, e) => ArrangePalettes();
            Loaded += (s, e) =>
            {
                _closing = null;
                ArrangePalettes();
                OpenParkedPalettes();
            };
        }

        private void Wire(PaletteSlot slot, CadPaletteFrame frame)
        {
            slot.Frame = frame;
            frame.Title = slot.Title;
            frame.CloseRequested += () => ClosePaletteByTitle(slot.Name);
            frame.MenuRequested += target =>
            {
                ContextMenu menu = BuildPaletteMenu(slot.Name);

                if (menu != null)
                {
                    menu.PlacementTarget = target;
                    menu.IsOpen = true;
                }
            };
            frame.ReturnKeyboard = () => CanvasView.Focus();
            frame.TitleArea.MouseLeftButtonDown += (s, e) => OnPaletteTitleDown(slot, e);
            frame.TitleArea.MouseMove += (s, e) => OnPaletteTitleMove(slot, e);
            frame.TitleArea.MouseLeftButtonUp += (s, e) => OnPaletteTitleUp(slot, e);
            frame.TitleArea.LostMouseCapture += (s, e) =>
            {
                if (ReferenceEquals(_dragged, slot))
                {
                    EndPaletteDrag();
                }
            };
        }

        /// <summary>
        /// Takes a palette's window as it opens: its content goes into a frame, which is docked or floating as the settings
        /// say. A palette already taken is only shown again where it was hidden.
        /// </summary>
        /// <param name="name">The palette, one of <see cref="GlobalSettings.PaletteNames"/>.</param>
        /// <param name="window">The palette's window, not yet shown.</param>
        /// <param name="refresh">What the palette reads again when the main window comes to the front.</param>
        internal void PresentPalette(string name, Window window, Action refresh = null)
        {
            PaletteSlot slot = _slots[name];
            bool opened = false;

            if (!ReferenceEquals(slot.Window, window))
            {
                var body = (FrameworkElement)window.Content;
                window.Content = null;

                // The palette's own title row: the frame's takes its place.
                if (window.FindName("Header") is UIElement header)
                {
                    header.Visibility = Visibility.Collapsed;
                }

                var frame = new CadPaletteFrame();
                frame.Adopt(window, window.Resources);
                frame.Body = body;
                Wire(slot, frame);
                slot.Window = window;
                slot.Refresh = refresh;
                window.ShowActivated = false;
                FollowFloating(slot, window);
                opened = true;
                window.Closed += (s, e) =>
                {
                    if (ReferenceEquals(slot.Window, window))
                    {
                        slot.Window = null;
                        slot.Frame = null;
                        slot.Refresh = null;

                        // Closed by the user, not with the app or a switch of workspace.
                        if (slot.Name == "DesignCenter" && !_switching && !((ICadWorkspaceHost)this).IsClosing)
                        {
                            _model?.RestoreDesignCenterWidth();
                        }

                        ArrangePalettes();
                        _model?.NoteArrangementChanged();
                    }
                };
            }

            if (_model?.IsOpeningParked == true)
            {
                // No command of the user asks for it: it is as hidden as the others are.
                slot.HiddenByCommand = _model.ArePalettesHidden;
                slot.HiddenByCleanScreen = _model.IsCleanScreen && !_model.Settings.PaletteState(name).IsFloating;
            }
            else
            {
                Unhide(slot);

                // Opened in the column it was docked in last: widened again.
                if (opened && name == "DesignCenter" && !_switching && _model != null)
                {
                    WidenForDesignCenter(_model.Settings.PaletteState(name).Dock);
                }
            }

            ArrangePalettes();
            _model?.NoteArrangementChanged();
        }

        private static void Unhide(PaletteSlot slot)
        {
            slot.HiddenByCleanScreen = false;
            slot.HiddenByCommand = false;
        }

        /// <summary>A floating palette's keys reach the command line, and its strip changes side as it crosses the drawing.</summary>
        private void FollowFloating(PaletteSlot slot, Window window)
        {
            window.PreviewTextInput += (s, e) =>
            {
                if (ReferenceEquals(slot.Window, window) && TakePaletteText(e.Text))
                {
                    e.Handled = true;
                }
            };
            window.KeyDown += (s, e) =>
            {
                if (ReferenceEquals(slot.Window, window))
                {
                    TakePaletteKey(e);
                }
            };
            // Its own focus scope: a box does not lose its focus as the drawing is clicked.
            window.Deactivated += (s, e) =>
            {
                if (ReferenceEquals(slot.Window, window))
                {
                    CommitTyped(window);
                }
            };
            window.LocationChanged += (s, e) =>
            {
                if (ReferenceEquals(slot.Window, window) && slot.Frame.IsStrip)
                {
                    ShowStrip(slot);
                }
            };
        }

        /// <summary>A value typed into a box of a window and not yet set is set.</summary>
        private static void CommitTyped(Window window)
        {
            if (
                FocusManager.GetFocusedElement(window) is TextBox box
                && box.GetBindingExpression(TextBox.TextProperty) is System.Windows.Data.BindingExpression typed
                && typed.IsDirty
            )
            {
                typed.UpdateSource();
            }
        }

        /// <summary>
        /// Text typed with a floating palette holding the keyboard goes to the command line, as it does from a docked one,
        /// except into a box or a list of choices of the palette.
        /// </summary>
        /// <returns>Whether the command line took it.</returns>
        internal bool TakePaletteText(string text)
        {
            if (
                _model == null
                || string.IsNullOrEmpty(text)
                || char.IsControl(text[0])
                || text == " "
                || Keyboard.FocusedElement is TextBoxBase
                || Keyboard.FocusedElement is ComboBox
                || Keyboard.FocusedElement is CadMTextEditBox
                || IsKeyboardInToolControl
            )
            {
                return false;
            }

            Window.GetWindow(this)?.Activate();
            TypeText(text);
            return true;
        }

        /// <summary>A key a floating palette did not take for itself is the window's.</summary>
        private void TakePaletteKey(KeyEventArgs e)
        {
            if (_model == null || e.Handled)
            {
                return;
            }

            KeyOfTheWindow(e);

            if (!e.Handled)
            {
                TakeUnhandledKey(e);
            }
        }

        /// <summary>Whether a key belongs to the list of the palette the keyboard is in, and not to the drawing.</summary>
        private bool IsPaletteListKey(Key key, ModifierKeys modifiers) =>
            CadPaletteLayout.IsListKey(key, modifiers)
            && Keyboard.FocusedElement is DependencyObject focused
            && !(focused is TextBoxBase)
            && CadPaletteFrame.Of(focused) is CadPaletteFrame frame
            && !ReferenceEquals(frame, PropertiesDock);

        /// <summary>Whether something dragged is over a palette other than Properties, where it is not placed in the drawing.</summary>
        private bool IsOverPalette(object source) =>
            CadPaletteFrame.Of(source as DependencyObject) is CadPaletteFrame frame
            && !ReferenceEquals(frame, PropertiesDock);

        private bool IsOpen(PaletteSlot slot) =>
            slot.Name == Properties ? _model.IsPropertiesPanelVisible : slot.Window != null;

        /// <summary>The palettes a side shows, from the top, before its height is looked at.</summary>
        private List<PaletteSlot> DockedAt(string side) =>
            AllPaletteNames()
                .Select((name, index) => new { Slot = _slots[name], Index = index })
                .Where(p => IsOpen(p.Slot) && !p.Slot.Hidden && _model.Settings.PaletteState(p.Slot.Name).Dock == side)
                .OrderBy(p => _model.Settings.PaletteState(p.Slot.Name).Order)
                .ThenBy(p => p.Index)
                .Select(p => p.Slot)
                .ToList();

        /// <summary>
        /// Gets where a palette is shown: Left, Right or Float; null while it is closed or hidden. One docked in the settings
        /// that its side has no room for floats.
        /// </summary>
        internal string PaletteWhere(string name)
        {
            PaletteSlot slot = _slots[name];

            if (_model == null || !IsOpen(slot))
            {
                return null;
            }

            if (LeftPalettes.Frames.Contains(slot.Frame))
            {
                return CadPaletteState.Left;
            }

            if (RightPalettes.Frames.Contains(slot.Frame))
            {
                return CadPaletteState.Right;
            }

            return ReferenceEquals(slot.Window?.Content, slot.Frame) ? CadPaletteState.Float : null;
        }

        /// <summary>Gets a palette's frame; null while a palette that is a window of its own is closed.</summary>
        internal CadPaletteFrame PaletteFrame(string name) => _slots[name].Frame;

        /// <summary>Gets how often the palettes were arranged: a switch arranges them once.</summary>
        internal int PaletteArrangements { get; private set; }

        /// <summary>Puts each palette where the settings, the room and the commands say.</summary>
        private void ArrangePalettes(Point? floatAt = null)
        {
            if (_model == null || HostClosing || _switching)
            {
                return;
            }

            PaletteArrangements++;
            GlobalSettings settings = _model.Settings;
            int capacity = CadPaletteLayout.Capacity(DockArea.ActualHeight);
            List<PaletteSlot> left = DockedAt(CadPaletteState.Left).Take(capacity).ToList();
            List<PaletteSlot> right = DockedAt(CadPaletteState.Right).Take(capacity).ToList();
            // Out of a floating window first: a frame is in one place at a time.
            foreach (PaletteSlot slot in left.Concat(right))
            {
                if (slot.Window != null && ReferenceEquals(slot.Window.Content, slot.Frame))
                {
                    slot.Window.Content = null;
                    PutAway(slot);
                }

                if (slot.Frame.IsStrip)
                {
                    slot.Frame.Show(floating: false, CadPaletteState.Left);
                }
            }

            // Out of one column before the other takes it.
            LeftPalettes.Keep(left.Select(p => p.Frame).ToList());
            RightPalettes.Keep(right.Select(p => p.Frame).ToList());
            LeftPalettes.Show(left.Select(p => p.Frame).ToList(), Shares(left));
            RightPalettes.Show(right.Select(p => p.Frame).ToList(), Shares(right));
            LeftPalettes.Panel.Width = settings.PropertiesOnLeft
                ? settings.PropertiesWidth
                : settings.PaletteColumnWidth;
            RightPalettes.Panel.Width = settings.PropertiesOnLeft
                ? settings.PaletteColumnWidth
                : settings.PropertiesWidth;
            Face(LeftPalettes.Panel, LeftPalettes.Edge, onLeft: true);
            Face(RightPalettes.Panel, RightPalettes.Edge, onLeft: false);

            foreach (string name in AllPaletteNames().ToList())
            {
                PaletteSlot slot = _slots[name];

                if (left.Contains(slot) || right.Contains(slot))
                {
                    continue;
                }

                if (IsOpen(slot) && !slot.Hidden)
                {
                    Float(slot, floatAt);
                }
                else if (slot.Window != null && ReferenceEquals(slot.Window.Content, slot.Frame))
                {
                    // Hidden, or Properties closed: the frame leaves, so that showing it again shows the window.
                    slot.Window.Content = null;
                    PutAway(slot);
                }
            }

            // What left a column may have held the keyboard.
            QueueCanvasFocus(false);
            TellToolPalettes();
        }

        private List<double> Shares(List<PaletteSlot> slots) =>
            slots.Select(p => _model.Settings.PaletteState(p.Name).Share).ToList();

        /// <summary>A window whose frame left it: a palette's own is hidden, the one made for Properties closed.</summary>
        private void PutAway(PaletteSlot slot)
        {
            Window window = slot.Window;

            if (slot.Name == Properties)
            {
                slot.Window = null;
                window.Close();
            }
            else
            {
                window.Hide();
            }
        }

        private void ShowFloating(Window window)
        {
            if (ShowPaletteWindow != null)
            {
                ShowPaletteWindow(window);
            }
            else
            {
                window.Show();
            }
        }

        private void Float(PaletteSlot slot, Point? at)
        {
            bool made = slot.Window == null;

            if (made)
            {
                // Only Properties has no window of its own.
                if (ShowPaletteWindow == null && !IsLoaded)
                {
                    return;
                }

                slot.Window = MakePropertiesWindow(slot);
            }

            Window window = slot.Window;
            bool moved = !ReferenceEquals(window.Content, slot.Frame);

            if (moved)
            {
                window.Content = slot.Frame;

                if (at.HasValue)
                {
                    PlaceUnder(slot, at.Value);
                }
            }

            ShowStrip(slot);

            if (!window.IsVisible && (moved || made))
            {
                ShowFloating(window);

                // As its handle is made a window says it moved while it has not yet its width.
                ShowStrip(slot);
            }
        }

        /// <summary>
        /// Puts a window floated by a drag under the pointer, its strip there to be dragged on: on the side of the drawing's
        /// middle the pointer is, at the window's right edge where that is right, else at its left. Near the middle the
        /// window's own middle is across it, so the side is kept until the window moves: a window of 334 dropped 60 right of
        /// the middle keeps its strip under the pointer instead of 312 away.
        /// </summary>
        private void PlaceUnder(PaletteSlot slot, Point pointer)
        {
            Window window = slot.Window;
            string side = StripSideAt(pointer.X);
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = side == CadPaletteState.Right ? pointer.X - window.Width + 11.0 : pointer.X - 11.0;
            window.Top = pointer.Y - 60.0;
            slot.DroppedSide = side;
            slot.DroppedLeft = window.Left;
        }

        /// <summary>The side of the strip of a window with its middle there; Left while the drawing is not on the screen.</summary>
        private string StripSideAt(double middle) =>
            DockArea.IsLoaded && PresentationSource.FromVisual(DockArea) != null
                ? CadPaletteLayout.StripSide(
                    middle,
                    CadWindowPlacer.PointToScreenDip(DockArea, new Point(DockArea.ActualWidth / 2.0, 0.0)).X
                )
                : CadPaletteState.Left;

        private void ShowStrip(PaletteSlot slot)
        {
            if (slot.DroppedSide != null && Math.Abs(slot.Window.Left - slot.DroppedLeft) >= 0.5)
            {
                slot.DroppedSide = null;
            }

            string side = slot.DroppedSide ?? slot.AskedSide ?? StripSideAt(slot.Window.Left + slot.Window.Width / 2.0);

            if (!slot.Frame.IsStrip || slot.Frame.StripSide != side)
            {
                slot.Frame.Show(floating: true, side);
            }
        }

        private Window MakePropertiesWindow(PaletteSlot slot)
        {
            var window = new Window
            {
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.CanResize,
                ShowInTaskbar = false,
                ShowActivated = false,
                MinWidth = 220.0,
                MinHeight = 200.0,
                // The docked default and the strip, not the width of a column made wider for another palette.
                Width = 312.0 + 22.0,
                Height = 600.0,
                WindowStartupLocation = WindowStartupLocation.Manual,
            };
            CadUiLanguage.Say(window, Window.TitleProperty, CadTexts.Get("ui.workspace.title.properties"));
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
            window.Left = (canvas?.X ?? 0.0) + 40.0;
            window.Top = (canvas?.Y ?? 0.0) + 40.0;
            CadWindowPlacer.Remember(
                window,
                _model,
                s => s.PropertiesPaletteWindow,
                (s, placement) => s.PropertiesPaletteWindow = placement
            );
            FollowFloating(slot, window);

            // Closed by the user (Alt+F4): PROPERTIESCLOSE. One put away by the workspace is no longer the slot's.
            window.Closed += (s, e) =>
            {
                if (ReferenceEquals(slot.Window, window))
                {
                    slot.Window = null;
                    window.Content = null;

                    if (_model != null && !Dispatcher.HasShutdownStarted)
                    {
                        _model.IsPropertiesPanelShown = false;
                    }
                }
            };
            return window;
        }

        /// <summary>The host window closes: the floating Properties goes with it and stays shown in the view model.</summary>
        private void CloseFloatingProperties()
        {
            PaletteSlot slot = _slots[Properties];

            if (slot.Window != null)
            {
                slot.Window.Content = null;
                PutAway(slot);
            }
        }

        /// <summary>The view model is let go: its docked palettes leave the columns.</summary>
        private void DetachPalettes()
        {
            // What closes here is not the user's: it is no change to keep.
            _detaching = true;
            CloseFloatingProperties();

            foreach (PaletteSlot slot in _slots.Values.Where(s => s.Name != Properties && s.Window != null).ToList())
            {
                if (!ReferenceEquals(slot.Window.Content, slot.Frame))
                {
                    slot.Window.Close();
                }
            }

            LeftPalettes.Show(Array.Empty<CadPaletteFrame>(), Array.Empty<double>());
            RightPalettes.Show(Array.Empty<CadPaletteFrame>(), Array.Empty<double>());
            _detaching = false;
        }

        bool ICadWorkspaceHost.IsClosing => HostClosing || _detaching || Dispatcher.HasShutdownStarted;

        bool ICadWorkspaceHost.IsPaletteOpen(string name) => name != Properties && _slots[name].Window != null;

        void ICadWorkspaceHost.CapturePlaces(GlobalSettings arrangement)
        {
            foreach (PaletteSlot slot in _slots.Values)
            {
                // A window put away, docked or hidden, keeps the place the palette floats at.
                if (slot.Window == null)
                {
                    continue;
                }

                CadWindowPlacement placement = CadWindowPlacer.Capture(slot.Window);

                if (placement != null)
                {
                    SetPlace(arrangement, slot.Name, placement);
                }
            }

            if (_layerManagerWindow != null && _model.LayerManagerRememberPosition)
            {
                arrangement.LayerManagerBounds = CadWindowPlacer.Capture(_layerManagerWindow)
                    ?? arrangement.LayerManagerBounds;
            }
        }

        void ICadWorkspaceHost.BeginSwitch(GlobalSettings target)
        {
            _switching = true;

            // A window closed writes where it stood: after the new settings are in, that would be over the new place.
            if (_model.ArePalettesHidden || !target.PropertiesShown || !target.PaletteState(Properties).IsFloating)
            {
                CloseFloatingProperties();
            }

            if (_model.ArePalettesHidden || target.LayerManagerDock != CadPaletteState.Float)
            {
                CloseFloatingLayerManager();
            }
        }

        void ICadWorkspaceHost.EndSwitch()
        {
            _switching = false;

            if (_model == null)
            {
                return;
            }

            GlobalSettings settings = _model.Settings;

            foreach (PaletteSlot slot in _slots.Values)
            {
                bool open = IsOpen(slot);
                slot.HiddenByCommand = _model.ArePalettesHidden && open;
                slot.HiddenByCleanScreen = _model.IsCleanScreen && open && !settings.PaletteState(slot.Name).IsFloating;

                // A window open already takes the place kept, brought inside the screens where it was outside them.
                if (slot.Window != null)
                {
                    CadWindowPlacer.Restore(slot.Window, PlaceOf(settings, slot.Name));
                }
            }

            FollowToolPalettesSwitch();

            if (settings.LayerManagerBounds != null)
            {
                _model.LayerManagerHiddenPlace = null;
                _layerManagerWindow?.Place(settings.LayerManagerBounds, CanvasTopLeftOnScreen());
            }

            ApplyPanelLayout();
            ArrangeCommandLine();
        }

        private static CadWindowPlacement PlaceOf(GlobalSettings settings, string name)
        {
            switch (name)
            {
                case Properties:
                    return settings.PropertiesPaletteWindow;
                case "ToolPalettes":
                    return settings.ToolPalettesWindow;
                case "DesignCenter":
                    return settings.DesignCenterWindow;
                case "ExternalReferences":
                    return settings.ExternalReferencesWindow;
                case "SheetSetManager":
                    return settings.SheetSetWindow;
                case "Blocks":
                    return settings.BlocksPaletteWindow;
                case string tool when CadToolPaletteSet.IsToolKey(tool):
                    return settings.ToolPalette(tool)?.Window;
                default:
                    throw new ArgumentOutOfRangeException(nameof(name), name, "No such palette.");
            }
        }

        private static void SetPlace(GlobalSettings settings, string name, CadWindowPlacement placement)
        {
            switch (name)
            {
                case Properties:
                    settings.PropertiesPaletteWindow = placement;
                    break;
                case "ToolPalettes":
                    settings.ToolPalettesWindow = placement;
                    break;
                case "DesignCenter":
                    settings.DesignCenterWindow = placement;
                    break;
                case "ExternalReferences":
                    settings.ExternalReferencesWindow = placement;
                    break;
                case "SheetSetManager":
                    settings.SheetSetWindow = placement;
                    break;
                case "Blocks":
                    settings.BlocksPaletteWindow = placement;
                    break;
                case string tool when CadToolPaletteSet.IsToolKey(tool):
                    CadToolPaletteKept kept = settings.ToolPalette(tool);
                    settings.KeepToolPalette(
                        tool,
                        kept?.WithWindow(placement) ?? new CadToolPaletteKept(true, string.Empty, placement)
                    );
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(name), name, "No such palette.");
            }
        }

        /// <summary>Opens the palettes kept open, once there is a drawing and a window that may own them.</summary>
        private void OpenParkedPalettes()
        {
            if (ShowPaletteWindow == null && !(IsLoaded && Window.GetWindow(this)?.IsVisible == true))
            {
                return;
            }

            Dispatcher.BeginInvoke(
                new Action(() =>
                {
                    _model?.OpenParkedPalettes();
                    OpenToolPalettes();
                }),
                System.Windows.Threading.DispatcherPriority.Loaded
            );
        }

        /// <summary>Follows PROPERTIES, Ctrl+1, Clean Screen and HIDEPALETTES.</summary>
        private void FollowPalettes(string property)
        {
            if (property == nameof(MainViewModel.IsCleanScreen) || property == nameof(MainViewModel.ArePalettesHidden))
            {
                bool hide =
                    property == nameof(MainViewModel.IsCleanScreen) ? _model.IsCleanScreen : _model.ArePalettesHidden;

                foreach (PaletteSlot slot in _slots.Values)
                {
                    if (property == nameof(MainViewModel.ArePalettesHidden))
                    {
                        // HIDEPALETTES: every palette shown, floating or docked.
                        slot.HiddenByCommand = hide && IsOpen(slot);
                    }
                    else
                    {
                        // Clean Screen: the docked ones, those floating for lack of room among them.
                        slot.HiddenByCleanScreen =
                            hide && IsOpen(slot) && !_model.Settings.PaletteState(slot.Name).IsFloating;
                    }
                }

                if (property == nameof(MainViewModel.ArePalettesHidden))
                {
                    FollowQuickCalc(hide);
                }

                ArrangePalettes();
            }
            else if (property == nameof(MainViewModel.IsPropertiesPanelVisible))
            {
                ArrangePalettes();
            }
        }

        /// <summary>QuickCalc, which only floats, is hidden and shown again with the others.</summary>
        private void FollowQuickCalc(bool hide)
        {
            QuickCalcWindow open = QuickCalcWindow.Current;

            if (hide && open != null)
            {
                open.Hide();
                _hiddenQuickCalc = open;
            }
            else if (!hide)
            {
                if (_hiddenQuickCalc != null && ReferenceEquals(_hiddenQuickCalc, open))
                {
                    open.ShowActivated = false;
                    ShowFloating(open);
                }

                _hiddenQuickCalc = null;
            }
        }

        bool ICadWorkspaceHost.ShowHiddenPalette(string name)
        {
            if (name == "QuickCalc")
            {
                if (_hiddenQuickCalc == null || !ReferenceEquals(_hiddenQuickCalc, QuickCalcWindow.Current))
                {
                    return false;
                }

                FollowQuickCalc(hide: false);
                return true;
            }

            PaletteSlot slot = _slots[name];

            // By HIDEPALETTES or by Clean Screen: hidden is hidden.
            if (slot.Window == null || !slot.Hidden)
            {
                return false;
            }

            Unhide(slot);
            ArrangePalettes();
            return true;
        }

        private void RefreshDockedPalettes()
        {
            foreach (PaletteSlot slot in _slots.Values)
            {
                if (slot.Refresh != null && !ReferenceEquals(slot.Window?.Content, slot.Frame))
                {
                    slot.Refresh();
                }
            }
        }

        /// <summary>
        /// Docks a palette left or right, under those already there, or floats it. Where Allow Docking is off it stays; where
        /// the side has no room left, each palette 120 high at least, it floats.
        /// </summary>
        internal void DockPalette(string name, string dock, Point? floatAt = null)
        {
            PaletteSlot slot = _slots[name];

            if (_model == null)
            {
                return;
            }

            CadPaletteState state = _model.Settings.PaletteState(name);
            string where = PaletteWhere(name);

            if (dock == CadPaletteState.Float)
            {
                _model.KeepPaletteState(name, state.WithDock(dock, state.Order));
            }
            else if (!state.AllowDocking || where == dock)
            {
                return;
            }
            else
            {
                List<PaletteSlot> there = DockedAt(dock).Where(p => p != slot).ToList();

                if (there.Count >= CadPaletteLayout.Capacity(DockArea.ActualHeight))
                {
                    if (where != CadPaletteState.Float)
                    {
                        _model.KeepPaletteState(name, state.WithDock(CadPaletteState.Float, state.Order));
                    }
                }
                else
                {
                    _model.KeepPaletteState(name, state.WithDock(dock, NextOrder(name, dock)));
                }
            }

            Unhide(slot);

            if (name == "DesignCenter")
            {
                if (_model.Settings.PaletteState(name).Dock != where)
                {
                    _model.RestoreDesignCenterWidth();
                }
            }
            ArrangePalettes(floatAt);

            // The room is measured with the palette where it now is: the column it left takes none of it.
            if (name == "DesignCenter")
            {
                UpdateLayout();
                WidenForDesignCenter(dock);
                ArrangePalettes();
            }
        }

        /// <summary>
        /// The column DesignCenter docks in is made 500 wide, or as near as leaves the drawing 400: in less its list of
        /// contents has no room.
        /// </summary>
        private void WidenForDesignCenter(string side)
        {
            PaletteSlot slot = _slots["DesignCenter"];

            if (
                _model.Settings.PaletteState(slot.Name).Dock != side
                || side == CadPaletteState.Float
                || _model.IsDesignCenterWidthSet(side == CadPaletteState.Right)
            )
            {
                return;
            }

            CadPaletteColumn column = side == CadPaletteState.Left ? LeftPalettes : RightPalettes;
            bool onPropertiesSide = (side == CadPaletteState.Left) == _model.Settings.PropertiesOnLeft;
            double width = onPropertiesSide ? _model.Settings.PropertiesWidth : _model.Settings.PaletteColumnWidth;
            double most = DockArea.ActualWidth - (DockedWidth() - Shown(column)) - CanvasMinWidth;
            double wider = Math.Min(DesignCenterWidth, most);

            if (wider > width)
            {
                _model.WidenColumnForDesignCenter(side == CadPaletteState.Right, wider);
            }
        }

        /// <summary>A double click on the title: a floating palette docks at the side it had last, a docked one floats.</summary>
        internal void TogglePaletteDock(string name)
        {
            if (_model != null)
            {
                DockPalette(
                    name,
                    PaletteWhere(name) == CadPaletteState.Float
                        ? _model.Settings.PaletteState(name).Side
                        : CadPaletteState.Float
                );
            }
        }

        /// <summary>The close cross of a palette's title, and Close of its menu.</summary>
        internal void ClosePaletteByTitle(string name)
        {
            if (name != Properties)
            {
                _slots[name].Window?.Close();
            }
            else if (_model != null)
            {
                _model.IsPropertiesPanelShown = false;
            }
        }

        private string PaletteSideAt(string name, Point at, bool ctrlHeld)
        {
            string side = CadPaletteLayout.SideAt(
                at,
                new Size(DockArea.ActualWidth, DockArea.ActualHeight),
                _model.Settings.PaletteState(name).AllowDocking,
                ctrlHeld
            );
            return side != null && MayDockAt(name, side) ? side : null;
        }

        /// <summary>A title dragged to a point of the dock area: the room the palette would take is shown.</summary>
        internal void DragPalette(string name, Point at, bool ctrlHeld)
        {
            string side = _model == null ? null : PaletteSideAt(name, at, ctrlHeld);
            ShowDockHint(
                side,
                side == null ? 0.0 : (side == CadPaletteState.Left ? LeftPalettes : RightPalettes).Panel.Width
            );
        }

        /// <summary>
        /// A title let go at a point of the dock area: within 40 of an edge the palette docks there; elsewhere, or with Ctrl
        /// held, it floats, at <paramref name="screen"/> where it was docked.
        /// </summary>
        internal void DropPalette(string name, Point at, bool ctrlHeld, Point? screen)
        {
            DockHint.Visibility = Visibility.Collapsed;

            if (_model == null)
            {
                return;
            }

            string side = PaletteSideAt(name, at, ctrlHeld);

            if (side != null)
            {
                DockPalette(name, side);
            }
            else if (PaletteWhere(name) != CadPaletteState.Float)
            {
                DockPalette(name, CadPaletteState.Float, screen);
            }
        }

        private void OnPaletteTitleDown(PaletteSlot slot, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject source && LayerManagerWindow.IsInsideButton(source))
            {
                return;
            }

            e.Handled = true;

            if (e.ClickCount == 2)
            {
                TogglePaletteDock(slot.Name);
                return;
            }

            CadPaletteFrame frame = slot.Frame;

            if (frame.TitleArea.CaptureMouse())
            {
                _dragged = slot;
                _paletteDragging = false;
                _draggedFrom = e.GetPosition(frame.TitleArea);
                _dragOffset = e.GetPosition(frame);
            }
        }

        private void OnPaletteTitleMove(PaletteSlot slot, MouseEventArgs e)
        {
            if (!ReferenceEquals(_dragged, slot) || !TryDraggedPoint(slot, e, out Point screen, out Point at))
            {
                return;
            }

            Vector moved = e.GetPosition(slot.Frame.TitleArea) - _draggedFrom;

            if (!_paletteDragging && Math.Abs(moved.X) < TitleDragDistance && Math.Abs(moved.Y) < TitleDragDistance)
            {
                return;
            }

            if (!_paletteDragging)
            {
                Find(slot.Name)?.Set.Owner?.Moving(true);
            }

            _paletteDragging = true;

            if (slot.Frame.IsStrip)
            {
                slot.Window.Left = screen.X - _dragOffset.X;
                slot.Window.Top = screen.Y - _dragOffset.Y;
            }

            DragPalette(slot.Name, at, (Modifiers & ModifierKeys.Control) != 0);
        }

        private void OnPaletteTitleUp(PaletteSlot slot, MouseButtonEventArgs e)
        {
            if (!ReferenceEquals(_dragged, slot))
            {
                return;
            }

            bool dragged = _paletteDragging;
            bool there = TryDraggedPoint(slot, e, out Point screen, out Point at);
            slot.Frame.TitleArea.ReleaseMouseCapture();
            EndPaletteDrag();
            e.Handled = true;

            if (dragged && there)
            {
                DropPalette(slot.Name, at, (Modifiers & ModifierKeys.Control) != 0, screen);
            }
        }

        private bool TryDraggedPoint(PaletteSlot slot, MouseEventArgs e, out Point screen, out Point at)
        {
            screen = default;
            at = default;

            if (PresentationSource.FromVisual(slot.Frame.TitleArea) == null)
            {
                return false;
            }

            screen = CadWindowPlacer.PointToScreenDip(slot.Frame.TitleArea, e.GetPosition(slot.Frame.TitleArea));
            return TryDockAreaPoint(screen, out at);
        }

        private void EndPaletteDrag()
        {
            if (_paletteDragging)
            {
                Find(_dragged?.Name)?.Set.Owner?.Moving(false);
            }

            _dragged = null;
            _paletteDragging = false;
            DockHint.Visibility = Visibility.Collapsed;
        }

        /// <summary>
        /// The menu of a palette: Move and Size while it floats, then Allow Docking, Dock Left, Dock Right, Float and Close.
        /// </summary>
        internal ContextMenu BuildPaletteMenu(string name)
        {
            if (_model == null)
            {
                return null;
            }

            PaletteSlot slot = _slots[name];
            CadPaletteState state = _model.Settings.PaletteState(name);
            string where = PaletteWhere(name);
            bool floating = where == CadPaletteState.Float;
            var menu = new ContextMenu { Style = TryFindResource("GhContextMenu") as Style };
            var itemStyle = TryFindResource("GhMenuItem") as Style;

            MenuItem Item(string header, Action click, bool enabled = true, bool check = false, bool isChecked = false)
            {
                MenuItem item = LayerManagerWindow.PaletteMenuItem(itemStyle, header, click, enabled, check, isChecked);
                menu.Items.Add(item);
                return item;
            }

            if (floating)
            {
                Item(CadTexts.Get("ui.workspace.move"), () =>
                    LayerManagerWindow.SendSysCommand(slot.Window, LayerManagerWindow.ScMove)
                );
                Item(CadTexts.Get("ui.workspace.size"), () =>
                    LayerManagerWindow.SendSysCommand(slot.Window, LayerManagerWindow.ScSize)
                );
                menu.Items.Add(new Separator { Style = TryFindResource("GhMenuSeparator") as Style });
            }

            Item(
                CadTexts.Get("ui.workspace.allow-docking"),
                () => _model.KeepPaletteState(name, state.WithAllowDocking(!state.AllowDocking)),
                check: true,
                isChecked: state.AllowDocking
            );
            Item(
                CadTexts.Get("ui.workspace.dock-left"),
                () => DockPalette(name, CadPaletteState.Left),
                state.AllowDocking && where != CadPaletteState.Left && MayDockAt(name, CadPaletteState.Left)
            );
            Item(
                CadTexts.Get("ui.workspace.dock-right"),
                () => DockPalette(name, CadPaletteState.Right),
                state.AllowDocking && where != CadPaletteState.Right && MayDockAt(name, CadPaletteState.Right)
            );
            Item(CadTexts.Get("ui.workspace.float"), () => DockPalette(name, CadPaletteState.Float), !floating);
            Item(CadTexts.Get("ui.workspace.close"), () => ClosePaletteByTitle(name));
            AddToolItems(menu, name);
            return menu;
        }

        /// <summary>The bar under a docked palette, counted from the top of its side, dragged down by some units.</summary>
        internal void DragPaletteBar(string side, int bar, double delta)
        {
            CadPaletteColumn column = side == CadPaletteState.Left ? LeftPalettes : RightPalettes;
            column.SetShares(CadPaletteLayout.DragBar(column.Frames.Select(f => f.ActualHeight).ToList(), bar, delta));
            column.UpdateLayout();
        }

        /// <summary>A bar let go: each palette's share of the height is kept, 1 being the average.</summary>
        internal void KeepPaletteShares(string side)
        {
            CadPaletteColumn column = side == CadPaletteState.Left ? LeftPalettes : RightPalettes;
            double sum = column.Frames.Sum(f => f.ActualHeight);

            if (_model == null || sum <= 0.0)
            {
                return;
            }

            _model.KeepPaletteStates(
                DockedAt(side)
                    .Where(s => column.Frames.Contains(s.Frame))
                    .Select(s =>
                        (
                            s.Name,
                            _model
                                .Settings.PaletteState(s.Name)
                                .WithShare(s.Frame.ActualHeight / sum * column.Frames.Count)
                        )
                    )
                    .ToList()
            );
        }
    }
}
