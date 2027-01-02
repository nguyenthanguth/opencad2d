using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Microsoft.Win32;
using OpenCAD2D.Plugins;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The presenter's whole window content, laid out as AutoCAD's own (A20): the title bar, the ribbon, the DRAWINGS list on
    /// the left, the canvas with the command line under it, Properties on the right and the status bar. An extension's panel
    /// (<see cref="CadWorkspaceExtension.SidePanelContent"/>), if one is added, stands right of the DRAWINGS list, before the canvas, with an edge
    /// the user drags. Its data context is a
    /// <see cref="MainViewModel"/>; a window or a host such as a plugin of another program puts it in and lets it run.
    /// </summary>
    /// <remarks>
    /// Keys as AutoCAD's: Esc closes the AutoComplete list, then cancels the command, then clears the selection; Ctrl+O opens a
    /// DXF, Ctrl+W switches selection cycling, Ctrl+N runs the new document an extension offers
    /// (<see cref="MainViewModel.NewDocumentOffer"/>) or, with none, makes a new drawing from the default template (QNEW), Ctrl+Shift+N starts one from a template of the
    /// DrawingTemplates folder, Ctrl+S saves, Ctrl+Shift+S
    /// saves as, Ctrl+Z undoes and Ctrl+Y redoes, Delete erases the selection; F3 OSNAP, F7 GRID, F8 ORTHO, F9 SNAP, F10 POLAR,
    /// F11 OTRACK, F12 DYN (the prompt and what is typed shown beside the cursor, Tab moving between its fields at a point prompt), and
    /// Ctrl+9 shows or hides the command line. In the DRAWINGS list a click selects a row, a double click or Enter opens it,
    /// Delete does nothing and a right click shows Open and the Close items; OSNAP of the status bar has the menu of the object
    /// snaps on its arrow and its right click, and Shift+right-click on the canvas while a point is asked gives the snap menu.
    /// The arrows of Trim, Fillet, Array, Draw Order, Paste and the dimension splits on the ribbon drop their other commands
    /// (Extend, Chamfer, Polar Array, Send to Back, Paste as Block, Radius), the button then showing and running the one picked
    /// until another is, and the title of Modify the rest of the group, as AutoCAD 2021's panel slides out. As the window
    /// narrows, Home's panels shrink as AutoCAD's do (<see cref="RibbonStrip"/>): at 1 600 pixels View, Clipboard, Utilities
    /// and Groups are each one button that drops the panel below it.
    /// Letters typed with the focus on the canvas go to the command line, where Enter or Space runs the line (Space types a
    /// space at a prompt for text) and Up and Down recall what was typed before. Once no key has come for the delay of Input
    /// Settings, the AutoComplete list opens above the command line, or with DYN on under the box of dynamic input at the
    /// cursor; while it is open the arrows move its row chosen and Enter or Space runs that row. With DYN on, ↓ at a prompt
    /// with options opens their menu at the cursor, where the arrows move, Enter picks and Esc closes it alone. A right click on the command line gives its menu, and the G button the application
    /// menu. A value of Properties is committed by Enter
    /// or by leaving it, and Esc puts the old one back. DXF files dropped on it are opened.
    /// </remarks>
    public partial class CadWorkspace : UserControl
    {
        /// <summary>Identifies the <see cref="TitleBarContent"/> property.</summary>
        public static readonly DependencyProperty TitleBarContentProperty = DependencyProperty.Register(
            nameof(TitleBarContent),
            typeof(object),
            typeof(CadWorkspace),
            new PropertyMetadata(null)
        );

        /// <summary>Identifies the <see cref="AppName"/> property.</summary>
        public static readonly DependencyProperty AppNameProperty = DependencyProperty.Register(
            nameof(AppName),
            typeof(string),
            typeof(CadWorkspace),
            new PropertyMetadata("OpenCAD2D")
        );

        private readonly System.Windows.Threading.DispatcherTimer _autosave =
            new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        private readonly System.Windows.Threading.DispatcherTimer _suggest =
            new System.Windows.Threading.DispatcherTimer();
        private AppMenuViewModel _appMenu;
        private MainViewModel _model;
        private Window _deactivatedOn;
        private SpaceTabsPanel _spaceTabsPanel;
        private LayerManagerWindow _layerManagerWindow;

        /// <summary>The modifier keys held, which a test sets in place of the keyboard's; null reads the keyboard.</summary>
        internal Func<ModifierKeys> KeysHeld { get; set; }

        private ModifierKeys Modifiers => KeysHeld != null ? KeysHeld() : Keyboard.Modifiers;

        /// <summary>The window lost the focus: the AutoComplete list closes.</summary>
        private void OnWindowDeactivated(object sender, EventArgs e) => _model?.CloseSuggestions();

        /// <summary>The title bar's search box: Enter starts the first command found, Escape empties the box.</summary>
        private void OnTitleSearchKey(object sender, KeyEventArgs e)
        {
            if (_model == null)
            {
                return;
            }

            if (e.Key == Key.Enter && _model.RunTitleSearchResult())
            {
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                _model.TitleSearchText = string.Empty;
                e.Handled = true;
            }
        }

        /// <summary>The box lost the keyboard: the list closes, as AutoCAD's search does when a click lands elsewhere.</summary>
        private void OnTitleSearchLostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (_model != null)
            {
                _model.TitleSearchText = string.Empty;
            }
        }

        private void OnTitleResultClick(object sender, RoutedEventArgs e)
        {
            if (_model != null && ((FrameworkElement)sender).DataContext is CommandSuggestionViewModel row)
            {
                _model.RunTitleSearchResult(row);
            }
        }

        private Point _dynamicAt;
        private GeoPoint2 _bandAt;
        private bool _fieldsPlaced;
        private Rect _lengthOtherSide;
        private FrameworkElement _lengthBox;
        private DateTime _lastAutosave = DateTime.UtcNow;

        // The wheel over a contextual tab wider than the window scrolls it across; what scrolls by the wheel itself, as an
        // open list, has handled the wheel before.
        private void OnContextualRibbonWheel(object sender, MouseWheelEventArgs e)
        {
            if (((FrameworkElement)sender).Parent is ScrollViewer across && across.ScrollableWidth > 0)
            {
                across.ScrollToHorizontalOffset(across.HorizontalOffset - e.Delta);
                e.Handled = true;
            }
        }

        /// <summary>Makes the workspace.</summary>
        public CadWorkspace()
        {
            InitializeComponent();
            AllowDrop = true;
            RibbonBody.AddHandler(
                Keyboard.GotKeyboardFocusEvent,
                new KeyboardFocusChangedEventHandler(OnRibbonGotKeyboardFocus),
                true
            );
            RibbonArea.AddHandler(
                UIElement.PreviewMouseLeftButtonDownEvent,
                new MouseButtonEventHandler(OnRibbonMouseDown),
                true
            );
            DockedLayerManagerPanel.EscapeRequested += (s, e) => CanvasView.Focus();
            StartHistory();
            StartCommandLine();
            StartPalettes();
            DataContextChanged += OnDataContextChanged;
            CanvasView.CursorMoved += (s, e) =>
            {
                _bandAt = new GeoPoint2(e.BandX, e.BandY);
                _model?.SetCursor(e.X, e.Y, _bandAt);
                PlaceDynamicInput(e.X, e.Y);
            };
            CanvasView.HeldAt = (at, taken) =>
            {
                GeoPoint2? held = _model?.HoldDynamicInput(at);

                // A click that takes the point takes the number typed with it, and a text a field refused: left in the command
                // line, a refused "a" would be run as ARC by the next Space.
                if (taken && (held.HasValue || (_model?.IsTypedRefused ?? false)))
                {
                    _model.CommandText = string.Empty;
                }

                return held;
            };
            CanvasView.TakeTyped = () =>
            {
                string words = _model?.CommandText ?? string.Empty;

                if (_model != null)
                {
                    _model.CommandText = string.Empty;
                }

                return words;
            };
            CanvasView.ViewChanged += (s, e) => _model?.NotifyViewChangedByUser();
            CanvasView.MonitorScaleChanged += factor => _model?.RescaleKeptViews(factor);
            CanvasView.PixelSizeChanged += (s, e) =>
                _model?.SetCanvasSize(CanvasView.PixelWidth, CanvasView.PixelHeight);
            CanvasView.HistoryWritten += (s, e) => _model?.RefreshHistory();
            CanvasView.SelectionChanged += (s, e) => _model?.RefreshHistory();
            CanvasView.SnapMenuRequested += (s, e) => ShowMenu(_model?.SnapOverrideMenu(), CanvasView);
            CanvasView.EnterRequested += (s, e) => _model?.EnterByClick();

            // Dynamic blocks: a flip grip clicked flips, a visibility or lookup grip shows its list at the grip. A right-click shows
            // AutoCAD's Default, Edit, Command or Grips menu, the Edit menu offering Reset Block for a dynamic block; with no
            // command running and SHORTCUTMENU giving no menu, Enter.
            CanvasView.CustomGripClicked += (s, e) =>
                ShowMenu(_model?.ClickCustomGrip(e.Handle, e.GripIndex), CanvasView);
            CanvasView.ShortcutMenuRequested += (s, e) =>
            {
                System.Collections.Generic.IReadOnlyList<CadMenuItemViewModel> items = _model?.CanvasMenu();

                if (items == null)
                {
                    _model?.EnterByClick();
                }
                else
                {
                    ShowMenu(items, CanvasView);
                }
            };

            // Text edited in place: a double click on a text edits it; the editor follows the view; a click outside it ends it.
            CanvasView.ObjectDoubleClicked += (s, e) => _model?.DoubleClickEditAt(e.Handle, e.At, e.Aperture);
            CanvasView.HyperlinkClicked += (s, e) => _model?.FollowHyperlink(e.Handle);

            // Objects selected, dragged out of the canvas while the tool palettes are open, can be dropped on a palette as tools.
            CanvasView.ObjectDragWanted = () => _model != null && _model.IsToolPalettesShown;
            CanvasView.ObjectsDragged += (s, e) =>
            {
                var data = new DataObject();
                data.SetData(ObjectDrag.Format, ObjectDrag.Write(e.Handles));
                DragDrop.DoDragDrop(CanvasView, data, DragDropEffects.Copy);
            };
            CanvasView.HyperlinkTooltip = handle => _model?.HyperlinkTooltip(handle);

            // Table cells: a click in a cell selects it, a double click opens it for typing, and the cells selected are drawn.
            CanvasView.CellClicked = (point, shift) => _model != null && _model.SelectTableCellAt(point, shift);
            CanvasView.CellDoubleClicked = point => _model != null && _model.EditTableCellAt(point);
            CanvasView.CellOutline = () => _model?.TableCellOutline();
            CanvasView.CellBands = () => _model?.TableCellBands();
            CanvasView.CellBandClicked = (top, left, bottom, right, shift) =>
                _model != null && _model.SelectTableCells(top, left, bottom, right, shift);
            CanvasView.CellsLetGo = () => _model?.ClearTableCell();

            // A press in a cell dragged selects a range; the grips of the cells and of a whole table drag their lines, stretch
            // it or autofill, one undo step each; a right click while the autofill grip is dragged shows the ways to fill.
            CanvasView.CellRangeDragged = (anchor, cursor) => _model != null && _model.SelectTableRange(anchor, cursor);
            CanvasView.CellGripPressed = grip => _model?.StartTableCellDrag(grip);
            CanvasView.TableDragEnded = drag => _model?.EndTableDrag(drag);
            CanvasView.TableFillMenuRequested += (s, e) =>
                ShowMenu(_model?.TableFillMenu(CanvasView.TableDrag), CanvasView);
            CanvasView.ViewChanged += (s, e) => PlaceInPlace(false);
            CanvasView.PixelSizeChanged += (s, e) => PlaceInPlace(false);
            CanvasView.PreviewMouseDown += OnCanvasDownWhileEditing;
            MTextEditorBox.EscapePressed += (s, e) => _model?.EscapeTextEditor();
            MTextEditorBox.CloseRequested += (s, e) => _model?.CloseTextEditor(true);
            MTextEditorBox.SizeChanged += (s, e) => PlaceInPlace(false);

            // Autosave (Options › Open and Save): looked at every minute while the workspace is shown, and the
            // commands used since the last minute are written to the settings file.
            _autosave.Tick += (s, e) => AutosaveIfDue();
            _autosave.Tick += (s, e) => _model?.SaveCommandUse();
            Loaded += (s, e) => _autosave.Start();
            Unloaded += (s, e) =>
            {
                _autosave.Stop();
                _suggest.Stop();
                _closingWatch?.Stop();

                if (_deactivatedOn != null)
                {
                    _deactivatedOn.Deactivated -= OnWindowDeactivated;
                    _deactivatedOn.Activated -= OnWindowActivated;
                    _deactivatedOn.Closing -= OnHostWindowClosing;
                    _deactivatedOn.Closed -= OnHostWindowClosed;
                    _deactivatedOn = null;
                }
            };

            // AutoComplete: the list opens once no key has come for the delay of Input Settings (300 ms by default).
            _suggest.Tick += (s, e) =>
            {
                _suggest.Stop();
                _model?.ShowSuggestions();
            };
            Loaded += (s, e) =>
            {
                Window window = Window.GetWindow(this);

                // Loaded comes again each time the workspace is put in a window: the handler is on a window once.
                if (window != null && window != _deactivatedOn)
                {
                    if (_deactivatedOn != null)
                    {
                        _deactivatedOn.Deactivated -= OnWindowDeactivated;
                        _deactivatedOn.Activated -= OnWindowActivated;
                        _deactivatedOn.Closing -= OnHostWindowClosing;
                        _deactivatedOn.Closed -= OnHostWindowClosed;
                    }

                    window.Deactivated += OnWindowDeactivated;
                    window.Activated += OnWindowActivated;
                    window.Closing += OnHostWindowClosing;
                    window.Closed += OnHostWindowClosed;
                    _deactivatedOn = window;
                }
            };
        }

        /// <summary>Gets or sets what the far right of the title bar holds, as a window's minimise, maximise and close buttons.</summary>
        public object TitleBarContent
        {
            get => GetValue(TitleBarContentProperty);
            set => SetValue(TitleBarContentProperty, value);
        }

        /// <summary>
        /// Gets or sets the name of the app, shown at the left of the title in the title bar and as the heading of the start
        /// screen: "OpenCAD2D" unless a host gives its own.
        /// </summary>
        public string AppName
        {
            get => (string)GetValue(AppNameProperty);
            set => SetValue(AppNameProperty, value);
        }

        /// <summary>Gets the canvas, so that a host can draw it at once (<see cref="CadCanvas.RenderNow"/>) before a screenshot.</summary>
        public CadCanvas DrawingCanvas => CanvasView;

        /// <summary>Shows an AutoLISP alert owned by a host window (replaceable in window-free tests).</summary>
        internal Action<Window, string> ShowOwnedAlert { get; set; } =
            (owner, text) => MessageBox.Show(owner, text, "OpenCAD2D", MessageBoxButton.OK, MessageBoxImage.Warning);

        /// <summary>Shows an AutoLISP alert when the workspace is hosted without a WPF <see cref="Window"/> (replaceable in window-free tests).</summary>
        internal Action<string> ShowUnownedAlert { get; set; } =
            text => MessageBox.Show(text, "OpenCAD2D", MessageBoxButton.OK, MessageBoxImage.Warning);

        /// <summary>Shows the Select File dialog for drawings, DWG first as AutoCAD's, and opens each one chosen.</summary>
        public void ShowOpenDialog()
        {
            if (_model == null)
            {
                return;
            }

            OpenFileDialog dialog = BuildOpenDialog(_model.Document?.FileName);

            if (CadOpenDialog.Show(dialog, Window.GetWindow(this), out string[] files, out bool readOnly))
            {
                // Every file chosen opens, one after another, the last one shown.
                foreach (string file in files)
                {
                    _model.Open(file, readOnly);
                }
            }
        }

        /// <summary>
        /// Shows the Save Drawing As dialog of <see cref="MainViewModel.CreateSaveAsJob"/>, AutoCAD 2018 Drawing (*.dwg) and a DXF of
        /// each version, and saves the drawing to the file chosen, in the version of the type chosen.
        /// </summary>
        public void ShowSaveAsDialog()
        {
            CadExportJob job = _model?.Document == null ? null : _model.CreateSaveAsDialogJob();

            if (job == null)
            {
                return;
            }

            AskExportFile(job);

            if (job.FileName != null)
            {
                _model.SaveAs(job.FileName, job.FileType);
            }
        }

        /// <summary>Shows the modeless Layer Properties Manager palette for the drawing shown, or brings it to front if already open.</summary>
        public void ShowLayerManager()
        {
            if (_model == null || !_model.HasDocument)
            {
                CloseFloatingLayerManager();
                return;
            }

            if (_model.LayerManager == null)
            {
                _model.OpenLayerManager();
                return;
            }

            if (_model.IsLayerManagerHidden)
            {
                KeepLayerManagerPlace();
                CloseFloatingLayerManager();
                return;
            }

            if (_model.IsLayerManagerDocked)
            {
                CloseFloatingLayerManager();
                DockedLayerManagerPanel.WireDialogs(_model.LayerManager);
                ApplyPanelLayout();
                return;
            }

            if (!_model.IsLayerManagerFloating)
            {
                return;
            }

            if (_layerManagerWindow != null)
            {
                _layerManagerWindow.SetModel(_model.LayerManager);
                _layerManagerWindow.SyncMenuFlags(_model.LayerManagerAllowDocking, _model.LayerManagerRememberPosition);

                if (!_model.LayerManagerOpenedFromRibbon)
                {
                    if (!_layerManagerWindow.IsVisible)
                    {
                        _layerManagerWindow.Show();
                    }

                    _layerManagerWindow.Activate();
                }

                return;
            }

            bool fromRibbon = _model.LayerManagerOpenedFromRibbon;
            LayerManagerWindow palette = CreateFloatingLayerManager(Window.GetWindow(this), fromRibbon);
            palette.Place(
                _model.LayerManagerHiddenPlace ?? _model.Settings.LayerManagerBounds,
                CanvasTopLeftOnScreen()
            );
            _model.LayerManagerHiddenPlace = null;
            ShowFloating(palette);

            if (fromRibbon)
            {
                CanvasView.Focus();
            }
        }

        /// <summary>Notes where the floating Layer Properties Manager stands before it is put out of sight.</summary>
        private void KeepLayerManagerPlace()
        {
            if (_layerManagerWindow != null)
            {
                _model.LayerManagerHiddenPlace = CadWindowPlacer.Capture(_layerManagerWindow);
            }
        }

        /// <summary>
        /// Builds and attaches the floating <see cref="LayerManagerWindow"/> to this workspace without calling
        /// <see cref="Window.Show"/> (shared with window-free closing tests).
        /// </summary>
        internal LayerManagerWindow CreateFloatingLayerManager(Window owner, bool fromRibbon)
        {
            var palette = new LayerManagerWindow(_model.LayerManager) { Owner = owner, ShowActivated = !fromRibbon };
            palette.AttachWorkspace(_model.LayerManagerAllowDocking, _model.LayerManagerRememberPosition);
            palette.EscapeRequested += (s, e) =>
            {
                Window.GetWindow(this)?.Activate();
                CanvasView.Focus();
            };
            palette.UserClosed += (s, e) =>
            {
                _layerManagerWindow = null;
                _model?.CloseLayerManager();
            };
            palette.BoundsSaved = bounds => _model?.KeepLayerManagerBounds(bounds);
            palette.DragDockPreview = PreviewLayerManagerFloatingDock;
            palette.DragDockDrop = DropLayerManagerFloatingDock;
            palette.DockRequested = side => _model?.SetLayerManagerDock(side);
            palette.AllowDockingChanged = allow =>
            {
                if (_model != null)
                {
                    _model.LayerManagerAllowDocking = allow;
                }
            };
            palette.RememberPositionChanged = remember =>
            {
                if (_model != null)
                {
                    _model.LayerManagerRememberPosition = remember;
                }
            };
            _layerManagerWindow = palette;
            return palette;
        }

        private DispatcherTimer _closingWatch;

        private void OnHostWindowClosing(object sender, CancelEventArgs e) => OnHostWindowClosing(e);

        /// <summary>
        /// Host window is closing: when the close is not cancelled, closes the floating Layer Properties Manager without
        /// notifying <see cref="MainViewModel.CloseLayerManager"/> so <see cref="GlobalSettings.LayerManagerOpen"/> stays true.
        /// </summary>
        internal void OnHostWindowClosing(CancelEventArgs e)
        {
            if (e != null && e.Cancel)
            {
                return;
            }

            CancelEventArgs closing = e ?? new CancelEventArgs();
            _closing = closing;

            if (_model != null)
            {
                KeepLayerManagerPlace();
            }

            CloseFloatingLayerManager();
            CloseFloatingProperties();

            // A handler of the host run after this one may still cancel it: seen once they all have run.
            Dispatcher.BeginInvoke(new Action(() => ResumeAfterCancelledClosing(closing)));
        }

        /// <summary>
        /// Puts the palettes back where the window stays open after all. A host asking in a dialog runs this before it has
        /// answered, and nothing tells that a closing was given up: it is looked at again until the window has closed or
        /// the closing is cancelled.
        /// </summary>
        private void ResumeAfterCancelledClosing(CancelEventArgs closing)
        {
            _closingWatch?.Stop();

            if (!ReferenceEquals(_closing, closing))
            {
                return;
            }

            if (!closing.Cancel)
            {
                _closingWatch = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
                {
                    Interval = TimeSpan.FromMilliseconds(200),
                };
                _closingWatch.Tick += (s, e) => ResumeAfterCancelledClosing(closing);
                _closingWatch.Start();
                return;
            }

            _closing = null;
            ArrangePalettes();
            _model?.ReshowLayerManager();
        }

        private void OnHostWindowClosed(object sender, EventArgs e) => _closingWatch?.Stop();

        /// <summary>Closes the modeless Layer Properties Manager palette (floating or docked).</summary>
        public void CloseLayerManager()
        {
            CloseFloatingLayerManager();
            _model?.CloseLayerManager();
        }

        private void CloseFloatingLayerManager()
        {
            if (_layerManagerWindow != null)
            {
                LayerManagerWindow existing = _layerManagerWindow;
                _layerManagerWindow = null;
                existing.CloseWithoutNotify();
            }

            DockHint.Visibility = Visibility.Collapsed;
        }

        private Point? CanvasTopLeftOnScreen()
        {
            if (!CanvasView.IsLoaded || PresentationSource.FromVisual(CanvasView) == null)
            {
                return null;
            }

            return CadWindowPlacer.PointToScreenDip(CanvasView, new Point(0, 0));
        }

        /// <summary>Shows Options as a dialog over the window, on a tab or an old category name; null for the tab shown last.</summary>
        /// <param name="category">The category, as Shortcuts.</param>
        public void ShowGlobalSettings(string category = null)
        {
            if (_model == null)
            {
                return;
            }

            var dialog = new GlobalSettingsWindow(_model.CreateGlobalSettings(category))
            {
                Owner = Window.GetWindow(this),
            };
            dialog.ShowDialog();
        }

        /// <summary>Shows Drafting Settings as a dialog over the window, on a tab; null for Object Snap.</summary>
        /// <param name="tab">The tab, as "Snap and Grid".</param>
        public void ShowDraftingSettings(string tab = null)
        {
            if (_model == null)
            {
                return;
            }

            var dialog = new DraftingSettingsWindow(_model.CreateDraftingSettings(tab))
            {
                Owner = Window.GetWindow(this),
            };
            dialog.ShowDialog();
        }

        /// <inheritdoc/>
        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);

            if (_model == null)
            {
                return;
            }

            // Space while a lasso is drawn turns it to the next of Window, Crossing and Fence, and is no Enter.
            if (e.Key == Key.Space && Modifiers == ModifierKeys.None && CanvasView.CycleLasso())
            {
                e.Handled = true;
                return;
            }

            // A key of the input pressed with the history holding the keyboard goes to the input, which the window then treats as
            // it does any key of the input.
            bool toInput = TakeHistoryKey(e);
            KeyOfTheWindow(e);

            if (toInput && !e.Handled)
            {
                OnCommandKeyDown(CommandBox, e);
            }
        }

        private void KeyOfTheWindow(KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;

            if (key == Key.Escape && CancelSpaceTabDrag())
            {
                e.Handled = true;
                return;
            }

            if (key == Key.Escape && _model.IsPickingFieldObject)
            {
                _model.CancelFieldPick();
                e.Handled = true;
                return;
            }

            // Ctrl+Tab and Ctrl+Shift+Tab, Ctrl+F6: the next and previous drawing, the Start tab passed over.
            if ((key == Key.Tab || key == Key.F6) && (Modifiers & ~ModifierKeys.Shift) == ModifierKeys.Control)
            {
                _model.NextDrawing((Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1);
                e.Handled = true;
                return;
            }

            // Delete, Enter, the arrows and Ctrl+X, C and V of a palette's list are the list's.
            if (IsPaletteListKey(key, Modifiers))
            {
                return;
            }

            if (key == Key.LeftShift || key == Key.RightShift)
            {
                CanvasView.OnShiftChanged();
            }

            // A tap of Ctrl (down and up with no other key or mouse button between) takes a hot grip on to its next option; a
            // repeat of Ctrl does not begin one, and any other key ends it.
            if (key == Key.LeftCtrl || key == Key.RightCtrl)
            {
                if (!e.IsRepeat)
                {
                    CanvasView.OnControlDown();
                }
            }
            else
            {
                CanvasView.OnOtherInput();
            }

            ModifierKeys modifiers = Modifiers;
            bool inEditor =
                (Keyboard.FocusedElement is TextBoxBase box && box != CommandBox)
                || Keyboard.FocusedElement is CadMTextEditBox
                // A Windows Forms control of a tool's palette takes its keys as a box does.
                || IsKeyboardInToolControl
                || CommandBoxKeepsKey(
                    key,
                    modifiers,
                    ReferenceEquals(Keyboard.FocusedElement, CommandBox),
                    CommandBox.Text,
                    CommandBox.SelectionLength,
                    _model.IsCommandRunning,
                    _model.ClipboardText
                );

            if (!inEditor && GrReadKey(key, modifiers))
            {
                // grread reads the key itself: the command line shows nothing typed.
                e.Handled = true;
            }
            else if (!inEditor && CanvasView.TableDragKey(key))
            {
                // A drag of a table's line takes the width typed into its field, Enter and Esc.
                e.Handled = true;
            }
            else if (!inEditor && DynamicInputKey(key))
            {
                e.Handled = true;
            }
            else if (
                modifiers == ModifierKeys.None
                && FileList.IsKeyboardFocusWithin
                && (key == Key.Enter || key == Key.Delete)
            )
            {
                // In the DRAWINGS list Enter opens the row clicked, and Delete does nothing: it neither erases objects nor removes a file.
                e.Handled = _model.FileListKey(key == Key.Enter ? "Enter" : "Delete");
            }
            else if (
                !inEditor
                && _model.TableCell != null
                && _model.CommandText.Length == 0
                && (modifiers & ~ModifierKeys.Shift) == 0
                && TableCellKey(key) is string cellKey
                && _model.TableCellKey(cellKey, modifiers == ModifierKeys.Shift)
            )
            {
                // Cells of a table selected: the arrows move them, Delete empties them, F2 opens one for typing, Esc lets them go.
                e.Handled = true;
            }
            else if (
                !inEditor
                && !ReadsKeys
                && modifiers == ModifierKeys.None
                && (key == Key.Up || key == Key.Down)
                && Keyboard.FocusedElement == CanvasView
            )
            {
                RecallFromTheCanvas(key == Key.Up);
                e.Handled = true;
            }
            else if (
                !inEditor
                && _model.TableCell != null
                && _model.CommandText.Length == 0
                && modifiers == ModifierKeys.Control
                && (key == Key.X || key == Key.C || key == Key.V)
                && _model.TableCellKey(
                    key == Key.X ? "Cut"
                        : key == Key.C ? "Copy"
                        : "Paste",
                    false
                )
            )
            {
                // Cells of a table selected: Ctrl+X, Ctrl+C and Ctrl+V cut, copy and paste the cells, not objects.
                e.Handled = true;
            }
            else if (key == Key.Escape && !inEditor && _floatHistoryOpen)
            {
                ToggleCommandHistory();
                e.Handled = true;
            }
            else if (key == Key.Escape && (!inEditor || Keyboard.FocusedElement is RichTextBox))
            {
                // The implied window ends with its box at one Esc, as the canvas' own Esc ends both.
                bool window = CanvasView.IsWindowDrawn;

                if (!CanvasView.CancelGesture() || window)
                {
                    _model.Escape();
                }

                ReturnKeyboardFromRibbonCombo();
                e.Handled = true;
            }
            else if (
                !inEditor
                && modifiers == ModifierKeys.None
                && key == Key.F2
                && IsCommandLineFloating
                && _model.IsCommandLineShown
                && _model.IsTextWindowKey(Gesture(key, modifiers))
            )
            {
                // Floating, F2 opens and closes the history over the bar in place of the text window.
                ToggleCommandHistory();
                e.Handled = true;
            }
            else if (
                !inEditor
                && IsShortcutKey(key, modifiers)
                && _model.HasKeyShortcut(Gesture(key, modifiers))
                && _model.RunKey(Gesture(key, modifiers))
            )
            {
                // A user shortcut (Options › User Preferences › Command Aliases and Keys) wins over the built-in keys below; when it cannot run
                // (for example on the start screen), execution falls through to the built-in key.
                FocusCanvasIfCommandLineHidden();
                e.Handled = true;
            }
            else if (modifiers == ModifierKeys.Control && key == Key.O)
            {
                // The Open request ends the command running, then the window shows the dialog.
                _model.OpenCommand.Execute(null);
                e.Handled = true;
            }
            else if (modifiers == ModifierKeys.Control && key == Key.N)
            {
                // The new document an extension offers, else NEW, as in AutoCAD.
                _model.NewByShortcut();
                e.Handled = true;
            }
            else if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.N)
            {
                // NEW with Select Template opened in the DrawingTemplates folder, on the start screen and with a drawing open.
                _model.NewFromTemplateCommand.Execute(null);
                e.Handled = true;
            }
            else if (modifiers == ModifierKeys.Control && key == Key.S)
            {
                _model.Save();
                e.Handled = true;
            }
            else if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.S)
            {
                _model.RequestSaveAs();
                e.Handled = true;
            }
            else if (modifiers == ModifierKeys.Control && key == Key.Z && !inEditor)
            {
                CanvasView.CommitView();
                _model.Undo();
                e.Handled = true;
            }
            else if (modifiers == ModifierKeys.Control && key == Key.Y && !inEditor)
            {
                CanvasView.CommitView();
                _model.Redo();
                e.Handled = true;
            }
            else if (
                modifiers == ModifierKeys.None
                && key == Key.Delete
                && !(Keyboard.FocusedElement is TextBoxBase)
                && !inEditor
            )
            {
                _model.EraseSelection();
                e.Handled = true;
            }
            else if (
                modifiers == ModifierKeys.None
                && key == Key.Tab
                && (Keyboard.FocusedElement == CommandBox || Keyboard.FocusedElement == CanvasView)
                && !_model.IsCommandRunning
                && _model.TabSuggestions()
            )
            {
                // Tab shows the system variables listed apart, as AutoCAD 2021's Separate commands and system variables.
                _suggest.Stop();
                BringChosenIntoView();
                e.Handled = true;
            }
            else if (
                modifiers == ModifierKeys.None
                && key == Key.Tab
                && (Keyboard.FocusedElement == CommandBox || Keyboard.FocusedElement == CanvasView)
                && _model.TabDynamicInput()
            )
            {
                // Tab moves between the fields of dynamic input, locking a number typed, as in AutoCAD.
                e.Handled = true;
                HoldAgain();
            }
            else if (modifiers == ModifierKeys.None && !(Keyboard.FocusedElement is CadMTextEditBox) && Toggle(key))
            {
                e.Handled = true;
            }
            else if (
                !inEditor
                && (modifiers != ModifierKeys.None || (key >= Key.F1 && key <= Key.F24))
                && _model.RunKey(Gesture(key, modifiers))
            )
            {
                // A key the shortcuts give a command or a toggle (Options › User Preferences › Command Aliases and Keys), as Ctrl+1 gives PROPERTIES; Ctrl+9
                // hides the command line, and the canvas then takes the keys typed.
                FocusCanvasIfCommandLineHidden();
                e.Handled = true;
            }
        }

        /// <summary>
        /// Whether the command line's box keeps a Ctrl key as its own text key and the drawing's SELECTALL, COPYCLIP, CUTCLIP and
        /// PASTECLIP are not run, while the box has the keyboard: Ctrl+A when it holds text; Ctrl+C and Ctrl+X when some of it
        /// is selected (otherwise Ctrl+C and Ctrl+X stay the drawing's, which cancel a command and copy or cut the objects);
        /// Ctrl+V when it holds text, or a command waits at a prompt and the clipboard holds text (a point "1250,800" is pasted,
        /// the command not cancelled). How AutoCAD 2021's own command line takes these keys is unmeasured; this follows how its
        /// command line is a text box that has the focus.
        /// </summary>
        /// <param name="key">The key.</param>
        /// <param name="modifiers">The modifier keys held.</param>
        /// <param name="boxHasKeyboard">Whether the box has the keyboard.</param>
        /// <param name="boxText">What the box holds.</param>
        /// <param name="selectionLength">How many characters of it are selected.</param>
        /// <param name="commandRunning">Whether a command waits at a prompt.</param>
        /// <param name="clipboardText">Gives the clipboard's text, asked only for Ctrl+V while a command waits and the box is empty.</param>
        internal static bool CommandBoxKeepsKey(
            Key key,
            ModifierKeys modifiers,
            bool boxHasKeyboard,
            string boxText,
            int selectionLength,
            bool commandRunning,
            Func<string> clipboardText
        )
        {
            if (!boxHasKeyboard || modifiers != ModifierKeys.Control)
            {
                return false;
            }

            switch (key)
            {
                case Key.A:
                    return boxText.Length > 0;
                case Key.C:
                case Key.X:
                    return selectionLength > 0;
                case Key.V:
                    return boxText.Length > 0 || (commandRunning && !string.IsNullOrEmpty(clipboardText()));
                default:
                    return false;
            }
        }

        private bool IsShortcutKey(Key key, ModifierKeys modifiers) =>
            modifiers != ModifierKeys.None
            || (key >= Key.F1 && key <= Key.F24)
            || (key == Key.Delete && !(Keyboard.FocusedElement is TextBoxBase));

        private void FocusCanvasIfCommandLineHidden()
        {
            if (!_model.IsCommandLineShown && CommandBox.IsKeyboardFocusWithin)
            {
                CanvasView.Focus();
            }
        }

        /// <summary>Gets whether a routine waits in <c>grread</c>, which takes every key itself (<see cref="CadPrompt.ReadsInput"/>).</summary>
        private bool ReadsKeys => _model?.Session?.Prompt?.ReadsInput ?? false;

        /// <summary>
        /// Gives <c>grread</c> the keys that make no text: Enter 13, Space 32, Backspace 8, Tab 9 and F3 6 (AutoCAD 2021 gives its
        /// Ctrl-F code; the arrow keys, Home and Delete give nothing); the keys that make text come
        /// through <see cref="OnPreviewTextInput"/>. Esc, the keys with Ctrl or Alt and the other function keys keep their meaning in the
        /// window.
        /// </summary>
        /// <returns>Whether <c>grread</c> took the key.</returns>
        private bool GrReadKey(Key key, ModifierKeys modifiers)
        {
            if (!ReadsKeys || (modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0)
            {
                return false;
            }

            int code =
                key == Key.Enter ? 13
                : key == Key.Space ? 32
                : key == Key.Back ? 8
                : key == Key.Tab ? 9
                : key == Key.F3 ? 6
                : 0;
            return code != 0 && _model.Session.FeedKey(code);
        }

        /// <inheritdoc/>
        protected override void OnPreviewTextInput(TextCompositionEventArgs e)
        {
            base.OnPreviewTextInput(e);

            // grread reads what is typed, one character at a time, and the command line shows none of it.
            if (
                ReadsKeys
                && !string.IsNullOrEmpty(e.Text)
                && !(Keyboard.FocusedElement is TextBoxBase typing && typing != CommandBox)
                && !(Keyboard.FocusedElement is CadMTextEditBox)
            )
            {
                foreach (char c in e.Text)
                {
                    if (!char.IsControl(c))
                    {
                        _model.Session.FeedKey(c);
                    }
                }

                e.Handled = true;
                return;
            }

            // As in AutoCAD, typing with the focus on the canvas types into the command line; hidden (Ctrl+9), the text is kept
            // there all the same, and dynamic input shows it beside the cursor.
            if (
                !(Keyboard.FocusedElement is TextBoxBase)
                && !(Keyboard.FocusedElement is ComboBox)
                && !(Keyboard.FocusedElement is CadMTextEditBox)
                && !IsKeyboardInToolControl
                && !string.IsNullOrEmpty(e.Text)
                && !char.IsControl(e.Text[0])
                && e.Text != " "
                && _model != null
            )
            {
                TypeText(e.Text);
                e.Handled = true;
            }
        }

        /// <summary>
        /// Up or Down with the drawing holding the keyboard, as AutoCAD's: the line typed before, or after, goes into the
        /// command line, which then takes the keys as when text is typed; hidden, it keeps the text and the canvas the keys.
        /// </summary>
        private void RecallFromTheCanvas(bool back)
        {
            if (back)
            {
                _model.RecallPrevious();
            }
            else
            {
                _model.RecallNext();
            }

            if (_model.IsCommandLineShown && _model.CommandText.Length > 0)
            {
                CommandBox.Focus();
                CommandBox.CaretIndex = CommandBox.Text.Length;
            }
        }

        /// <summary>Puts text typed elsewhere in the window into the command line; <c>grread</c> takes it while it waits.</summary>
        private void TypeText(string text)
        {
            if (ReadsKeys)
            {
                foreach (char c in text.Where(c => !char.IsControl(c)))
                {
                    _model.Session.FeedKey(c);
                }

                return;
            }

            // A text a field refused is selected: what is typed takes its place.
            _model.AddTyped(text);

            if (_model.IsCommandLineShown)
            {
                CommandBox.Focus();
                CommandBox.CaretIndex = CommandBox.Text.Length;
            }
        }

        /// <inheritdoc/>
        protected override void OnPreviewKeyUp(KeyEventArgs e)
        {
            base.OnPreviewKeyUp(e);

            if (e.Key == Key.LeftShift || e.Key == Key.RightShift)
            {
                CanvasView.OnShiftChanged();
            }

            if (e.Key == Key.LeftCtrl || e.Key == Key.RightCtrl)
            {
                CanvasView.OnControlUp();
            }
        }

        /// <inheritdoc/>
        protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseDown(e);
            CanvasView.OnOtherInput();
            LeaveBoxFor(e.OriginalSource as DependencyObject);
        }

        /// <summary>
        /// A button takes no keyboard, so a press on one would leave a value of Properties or the name of a layout tab being
        /// typed as it was, neither set nor left: the drawing takes the keyboard from the box, which sets it, before the button
        /// acts.
        /// </summary>
        private void LeaveBoxFor(DependencyObject pressed)
        {
            if (
                !(Keyboard.FocusedElement is TextBox box)
                || !(box.Name == "Editor" || box.DataContext is SpaceTabViewModel)
            )
            {
                return;
            }

            for (DependencyObject at = pressed; at != null; at = VisualTreeHelper.GetParent(at))
            {
                // The pick-point button of the row being edited works on the box, which keeps the keyboard.
                if (ReferenceEquals(at, box) || (at is ButtonBase own && own.Name == "Pick"))
                {
                    return;
                }

                if (at is ButtonBase button && !button.Focusable)
                {
                    CanvasView.Focus();
                    return;
                }
            }
        }

        /// <inheritdoc/>
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            TakeUnhandledKey(e);
        }

        /// <summary>
        /// Shift+Space arms selection cycling, as AutoCAD's: each click at one place then takes the next object there, at the
        /// Command prompt and at "Select objects:". Elsewhere it is the Space it looks like.
        /// </summary>
        private bool ArmCyclingWith(KeyEventArgs e)
        {
            if (
                e.Key != Key.Space
                || Modifiers != ModifierKeys.Shift
                || _model.Document == null
                || _model.Document.SelectionCycling < 1
                || (_model.Session.IsRunning && _model.Session.Prompt?.Kind != CadPromptKind.Selection)
            )
            {
                return false;
            }

            CanvasView.ArmCycling();
            return true;
        }

        /// <summary>Backspace, Space and Enter that nothing took, from the window or from a floating palette.</summary>
        private void TakeUnhandledKey(KeyEventArgs e)
        {
            if (
                _model == null
                || Keyboard.FocusedElement is TextBoxBase
                || Keyboard.FocusedElement is ButtonBase
                || Keyboard.FocusedElement is CadMTextEditBox
                || IsKeyboardInToolControl
            )
            {
                return;
            }

            // Text typed with the command line hidden: Backspace takes a letter back, Enter or Space runs it (Space types a
            // space at a prompt for text).
            if (_model.CommandText.Length > 0 && e.Key == Key.Back)
            {
                _model.CommandText = _model.IsTypedRefused
                    ? string.Empty
                    : _model.CommandText.Substring(0, _model.CommandText.Length - 1);
                e.Handled = true;
            }
            else if (_model.CommandText.Length > 0 && e.Key == Key.Space && _model.PromptTakesSpaces)
            {
                _model.CommandText += " ";
                e.Handled = true;
            }
            else if (_model.CommandText.Length > 0 && (e.Key == Key.Space || e.Key == Key.Enter))
            {
                if (!_model.RunSuggestion())
                {
                    SubmitCommandBox();
                }

                e.Handled = true;
            }
            else if (ArmCyclingWith(e))
            {
                e.Handled = true;
            }
            else if (e.Key == Key.Space || e.Key == Key.Enter)
            {
                // Space or Enter with the focus on the canvas is Enter, as in AutoCAD: it ends a command or runs the last again.
                _model.Enter();
                e.Handled = true;
            }
        }

        /// <inheritdoc/>
        protected override void OnPreviewDragOver(DragEventArgs e)
        {
            base.OnPreviewDragOver(e);

            // Files are taken in the Preview events, so that the command line's box, the ribbon and the palettes do not
            // swallow them; the transcript of the Python console takes its .py files first, as it did.
            if (
                e.Data.GetDataPresent(DataFormats.FileDrop)
                && !e.Data.GetDataPresent(CadCodeHost.ToolDragFormat)
                && !IsOverPythonTranscript(e.OriginalSource)
            )
            {
                e.Effects = DragDropEffects.Copy;
                e.Handled = true;
            }
        }

        /// <inheritdoc/>
        protected override void OnPreviewDrop(DragEventArgs e)
        {
            base.OnPreviewDrop(e);

            // Explorer drops through OLE, which a work that draws the window lets in: nothing is opened or inserted into it.
            if (_model?.IsSaving == true)
            {
                e.Effects = DragDropEffects.None;
                e.Handled = true;
                return;
            }

            if (
                e.Data.GetDataPresent(DataFormats.FileDrop)
                && !e.Data.GetDataPresent(CadCodeHost.ToolDragFormat)
                && !IsOverPythonTranscript(e.OriginalSource)
            )
            {
                if (_model != null && e.Data.GetData(DataFormats.FileDrop) is string[] files)
                {
                    // A drawing opens when it lands on the DRAWINGS list or the title bar, and is inserted anywhere else.
                    _model.DropFiles(
                        files,
                        IsOver(e.OriginalSource, FileListDock) || IsOver(e.OriginalSource, TitleBar)
                    );
                }

                e.Handled = true;
            }
        }

        // Whether a drop's source lies inside the element: the DRAWINGS list or the title bar.
        private static bool IsOver(object source, DependencyObject element)
        {
            for (
                DependencyObject d = source as DependencyObject;
                d != null;
                d =
                        d is Visual || d is System.Windows.Media.Media3D.Visual3D
                            ? VisualTreeHelper.GetParent(d)
                            : LogicalTreeHelper.GetParent(d)
            )
            {
                if (ReferenceEquals(d, element))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsOverPythonTranscript(object source)
        {
            for (
                DependencyObject d = source as DependencyObject;
                d != null;
                d =
                        d is Visual || d is System.Windows.Media.Media3D.Visual3D
                            ? VisualTreeHelper.GetParent(d)
                            : LogicalTreeHelper.GetParent(d)
            )
            {
                if (d is RichTextBox box && box.Name == "Transcript")
                {
                    return true;
                }
            }

            return false;
        }

        /// <inheritdoc/>
        protected override void OnDragOver(DragEventArgs e)
        {
            base.OnDragOver(e);

            if (TakeToolDrag(e, drop: false))
            {
                return;
            }

            e.Effects =
                !IsOverPalette(e.OriginalSource)
                && (
                    e.Data.GetDataPresent(DesignCenterDrag.Format)
                    || e.Data.GetDataPresent(ToolPaletteDrag.Format)
                    || e.Data.GetDataPresent(SheetSetModelViewDrag.Format)
                )
                    ? DragDropEffects.Copy
                    : DragDropEffects.None;
            e.Handled = true;
        }

        /// <inheritdoc/>
        protected override void OnDrop(DragEventArgs e)
        {
            base.OnDrop(e);

            if (TakeToolDrag(e, drop: true))
            {
                return;
            }

            // A docked palette is in the window: what is let go over it is not placed in the drawing.
            if (IsOverPalette(e.OriginalSource))
            {
                return;
            }

            // A block, layer, style or drawing dragged out of DesignCenter is placed or copied in where it is dropped.
            if (_model != null && e.Data.GetData(DesignCenterDrag.Format) is string dragged)
            {
                _model.DropFromDesignCenter(dragged, CanvasView.DrawingPointAt(e.GetPosition(CanvasView)));
                e.Handled = true;
                return;
            }

            // A view or drawing dragged out of the Sheet Set Manager's Model Views tab is placed on the sheet current, where it is dropped.
            if (_model != null && e.Data.GetData(SheetSetModelViewDrag.Format) is string view)
            {
                _model.DropFromSheetSetManager(view, CanvasView.DrawingPointAt(e.GetPosition(CanvasView)));
                e.Handled = true;
                return;
            }

            // A block or hatch tool dragged out of a tool palette is placed, or fills the area, where it is dropped.
            if (_model != null && e.Data.GetData(ToolPaletteDrag.Format) is string tool)
            {
                _model.DropToolPaletteTool(tool, CanvasView.DrawingPointAt(e.GetPosition(CanvasView)));
                e.Handled = true;
            }
        }

        private bool Toggle(Key key)
        {
            string name;

            switch (key)
            {
                case Key.F3 when _model.Settings.F3TogglesSnaps:
                    name = "OSNAP";
                    break;
                case Key.F7:
                    name = "GRID";
                    break;
                case Key.F8:
                    name = "ORTHO";
                    break;
                case Key.F9:
                    name = "SNAP";
                    break;
                case Key.F10:
                    name = "POLAR";
                    break;
                case Key.F11:
                    name = "OTRACK";
                    break;
                default:
                    return false;
            }

            StatusToggleViewModel toggle = _model.Toggles.First(t => t.Name == name);
            toggle.IsOn = !toggle.IsOn;
            return true;
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_model != null)
            {
                _model.OpenRequested -= OnOpenRequested;
                _model.SaveAsRequested -= OnSaveAsRequested;
                _model.LayerManagerRequested -= OnLayerManagerRequested;
                _model.LayerManagerClosed -= OnLayerManagerClosed;
                CloseFloatingLayerManager();
                _model.PluginLoadRequested -= OnPluginLoadRequested;
                _model.PluginSnapAnswered -= OnPluginSnapAnswered;
                _model.SettingsRequested -= OnSettingsRequested;
                _model.SettingsApplied -= OnSettingsApplied;
                _model.CloseRequested -= OnCloseRequested;
                _model.RevertRequested -= OnRevertRequested;
                _model.QuitRequested -= OnQuitRequested;
                _model.DraftingSettingsRequested -= OnDraftingSettingsRequested;
                _model.StyleDialogRequested -= OnStyleDialogRequested;
                _model.InPlaceEditChanged -= OnInPlaceEditChanged;
                _model.TableLiveChanged -= OnTableLiveChanged;
                _model.TableCellChanged -= OnTableCellChanged;
                _model.PropertyChanged -= OnModelPropertyChanged;
                _model.SpaceTabs.CollectionChanged -= OnSpaceTabsChanged;
                DetachViewUtility(_model);
                DetachPalettes();
                _model.WorkspaceHost = null;
                ForgetHistory();
            }

            _model = e.NewValue as MainViewModel;

            if (_model != null)
            {
                FollowHistory();
                _model.OpenRequested += OnOpenRequested;
                _model.SaveAsRequested += OnSaveAsRequested;
                _model.LayerManagerRequested += OnLayerManagerRequested;
                _model.LayerManagerClosed += OnLayerManagerClosed;
                _model.PluginLoadRequested += OnPluginLoadRequested;
                _model.PluginSnapAnswered += OnPluginSnapAnswered;
                _model.SettingsRequested += OnSettingsRequested;
                _model.SettingsApplied += OnSettingsApplied;
                _model.CloseRequested += OnCloseRequested;
                _model.RevertRequested += OnRevertRequested;
                _model.QuitRequested += OnQuitRequested;
                _model.DraftingSettingsRequested += OnDraftingSettingsRequested;
                _model.StyleDialogRequested += OnStyleDialogRequested;
                _model.AskSaveChanges = document =>
                    CadQuestionWindow.AskSave(Window.GetWindow(this), new[] { document });
                _model.AskSaveAll = documents => CadQuestionWindow.AskSave(Window.GetWindow(this), documents);
                _model.AskOpenReadOnly = line => CadQuestionWindow.AskOpenReadOnly(Window.GetWindow(this), line);
                _model.AskRecover = line => CadQuestionWindow.AskRecover(Window.GetWindow(this), line);
                _model.AskPublishInProgress = publish =>
                    CadQuestionWindow.AskPublishInProgress(Window.GetWindow(this), publish);
                _model.PickColor = dialog => SelectColorWindow.Pick(Window.GetWindow(this), dialog);
                _model.ShowLinetypeManager = manager => LinetypeManagerWindow.Show(Window.GetWindow(this), manager);
                _model.ShowHatchSettings = settings => HatchSettingsWindow.Show(Window.GetWindow(this), settings);
                _model.ShowMissingShx = dialog => MissingShxWindow.Show(Window.GetWindow(this), dialog);
                _model.ConfirmHideCommandLine = () => CommandLineCloseWindow.Ask(Window.GetWindow(this));
                _model.AskCommandLineTransparency = percent =>
                    CommandLineTransparencyWindow.Ask(Window.GetWindow(this), percent);
                _model.ConfirmDeleteLayouts = names =>
                    CadQuestionWindow.ConfirmDeleteLayouts(Window.GetWindow(this), names);
                _model.ShowMoveCopyLayout = dialog => MoveCopyLayoutWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowPointStyle = dialog => PointStyleWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowBlockDefinition = dialog => BlockDefinitionWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowInsertTable = dialog =>
                    InsertTableWindow.Show(Window.GetWindow(this), dialog, over =>
                        StyleDialogs.ShowTableStyle(over, _model)
                    );
                _model.ShowCellBorders = dialog => CellBordersWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowDataFormat = dialog => DataFormatWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowInsertTableBlock = dialog => InsertTableBlockWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowCreateCellStyle = dialog => CreateCellStyleWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowManageCellStyles = dialog => ManageCellStylesWindow.Show(Window.GetWindow(this), dialog);
                _model.TableCellChanged += OnTableCellChanged;
                _model.CellGripDragRequested = grip => CanvasView.DragCellGrip(grip);
                _model.CommitPendingView = () => CanvasView.CommitView();
                MainViewModel inserter = _model;
                _model.ShowBlocksPalette = palette =>
                {
                    PresentPalette(
                        "Blocks",
                        BlocksPaletteWindow.Open(Window.GetWindow(this), inserter, palette, w => { })
                    );
                    return true;
                };
                _model.CloseBlocksPalette = BlocksPaletteWindow.ClosePalette;
                _model.ShowWriteBlock = dialog => WriteBlockWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowAttributeDefinition = dialog =>
                    AttributeDefinitionWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowEditAttributeDefinition = dialog =>
                    EditAttributeDefinitionWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowAttributeEditor = dialog => AttributeEditorWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowBlockAttributeManager = dialog =>
                    BlockAttributeManagerWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowEditAttributes = dialog => EditAttributesWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowPurge = dialog => PurgeWindow.Show(Window.GetWindow(this), dialog);
                _model.ConfirmPurgeItem = question =>
                    CadQuestionWindow.ConfirmPurgeItem(Window.GetWindow(this), question);
                _model.ShowGroupManager = dialog => GroupManagerWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowLayerStates = dialog => LayerStatesWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowScaleList = dialog => ScaleListEditWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowLeaderSettings = dialog => LeaderSettingsWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowGeometricTolerance = dialog => GeometricToleranceWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowField = dialog => FieldWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowInputSearchOptions = dialog => InputSearchOptionsWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowViewManager = dialog => ViewManagerWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowDrawingUnits = dialog => DrawingUnitsWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowDrawingProperties = dialog => DrawingPropertiesWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowHyperlink = dialog => HyperlinkWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowDimInspect = dialog => DimInspectWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowUcsManager = dialog => UcsManagerWindow.Show(Window.GetWindow(this), dialog);
                _model.OpenLink = OpenWithSystem;
                _model.Beep = System.Media.SystemSounds.Beep.Play;
                _model.AskRedefineBlock = name => CadQuestionWindow.AskRedefineBlock(Window.GetWindow(this), name);
                _model.ShowBlockEdit = dialog => BlockEditWindow.Show(Window.GetWindow(this), dialog);
                _model.AskSaveBlockChanges = name => BlockCloseWindow.Ask(Window.GetWindow(this), name);
                _model.ShowVisibilityStates = dialog => VisibilityStatesWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowAttributeOrder = dialog => AttributeOrderWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowLookupTable = dialog => LookupTableWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowBlockTable = dialog => BlockTableWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowCycleOrder = dialog => CycleOrderWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowAuthoringPalette = palette => AuthoringPaletteWindow.Toggle(Window.GetWindow(this), palette);
                _model.ShowPasteSpecial = dialog => PasteSpecialWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowMatchPropSettings = dialog => MatchPropSettingsWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowSelectSimilarSettings = dialog =>
                    SelectSimilarSettingsWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowTextWindow = dialog => TextWindow.ShowText(Window.GetWindow(this), dialog);
                _model.ShowCheckForUpdates = dialog =>
                    CheckForUpdatesWindow.ShowUpdates(Window.GetWindow(this), dialog);
                _model.ShowAbout = dialog => AboutWindow.ShowAbout(Window.GetWindow(this), dialog);
                _model.ShowLayoutWizard = dialog => LayoutWizardWindow.ShowWizard(Window.GetWindow(this), dialog);
                _model.ShowOverkill = dialog => OverkillWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowConstraintSettings = dialog => ConstraintSettingsWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowParameters = (palette, show) =>
                {
                    if (show)
                    {
                        ParametersPaletteWindow.ShowPalette(Window.GetWindow(this), palette);
                    }
                    else
                    {
                        ParametersPaletteWindow.ClosePalette();
                    }
                };
                AttachPlotStyles();
                _model.AskKeepMTextChanges = question =>
                    MTextUnsavedChangesWindow.Ask(Window.GetWindow(this), question);
                _model.AskTurnCurrentLayerOff = question => LayerCurrentOffWindow.Ask(Window.GetWindow(this), question);
                _model.ShowParagraph = dialog => ParagraphWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowColumnSettings = dialog => ColumnSettingsWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowBackgroundMask = dialog => MTextMaskWindow.Show(Window.GetWindow(this), dialog);
                _model.AskMTextSize = dialog => MTextSizeWindow.Ask(Window.GetWindow(this), dialog);
                _model.ShowMTextFindReplace = editor => MTextFindReplaceWindow.Open(Window.GetWindow(this), editor);
                _model.AskImportTextFile = AskImportTextFile;
                _model.ShowAppLoad = dialog => AppLoadWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowShareDownload = dialog => ShareDownloadWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowCustomizations = dialog => CustomizationsWindow.Show(Window.GetWindow(this), dialog);
                _model.AskLispFiles = (filter, folder) =>
                    AppLoadWindow.PickLisp(Window.GetWindow(this), filter, folder);
                _model.AskPythonFiles = (filter, folder) =>
                    AppLoadWindow.PickPython(Window.GetWindow(this), filter, folder);
                _model.ShowAlert = text =>
                {
                    Window owner = Window.GetWindow(this);

                    if (owner != null)
                    {
                        ShowOwnedAlert(owner, text);
                    }
                    else
                    {
                        ShowUnownedAlert(text);
                    }
                };
                _model.ShowDropMessage = (title, text) =>
                    CadQuestionWindow.ShowMessage(Window.GetWindow(this), title, text, string.Empty);
                _model.AskGetFile = request => CadGetFileDialog.Show(Window.GetWindow(this), request);
                _model.AskToolPick = (pick, document) =>
                    CadToolPickDialog.Show(Window.GetWindow(this), pick, document, _model.LineweightDialogFor);
                _model.DclHost = new DclWindowHost(() => Window.GetWindow(this), () => CanvasView.Focus());
                _model.LoadSecurity.Ask = AskLoadSecurity;
                _model.ShowCharacterMap = dialog => CharacterMapWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowDictionaries = dialog => SpellDictionariesWindow.Show(Window.GetWindow(this), dialog);
                _model.InPlaceEditChanged += OnInPlaceEditChanged;
                _model.TableLiveChanged += OnTableLiveChanged;
                _model.ShowPlot = dialog => PlotWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowPlotPreview = preview => PlotPreviewWindow.Show(Window.GetWindow(this), preview);
                _model.AskPlotFile = AskPlotFile;
                _model.AskImageFile = AskImageFile;
                _model.AskExportFile = AskExportFile;
                _model.WindowsPrinters = WindowsPlotPrinter.Installed;
                _model.ShowPageSetupManager = manager => PageSetupManagerWindow.Show(Window.GetWindow(this), manager);
                _model.ShowQuickSelect = dialog => QuickSelectWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowFindReplace = dialog => FindReplaceWindow.Show(Window.GetWindow(this), dialog);
                AttachViewUtility();
                AttachDialogsFive();
                AttachDataLinks();
                AttachNewSheetSet();
                MainViewModel shown = _model;
                _model.ShowExternalReferences = palette =>
                    PresentPalette(
                        "ExternalReferences",
                        ExternalReferencesWindow.Open(Window.GetWindow(this), shown, palette, w => { })
                    );
                _model.CloseExternalReferences = ExternalReferencesWindow.ClosePalette;
                _model.ShowAttachReference = dialog => AttachReferenceWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowImportPdf = dialog => ImportPdfWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowPdfImportSettings = chosen => PdfImportSettingsWindow.Show(Window.GetWindow(this), chosen);
                _model.ShowLayerWalk = dialog => LayerWalkWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowLayerTranslator = dialog => LayerTranslatorWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowConfigureStandards = dialog =>
                {
                    ConfigureStandardsWindow.Show(Window.GetWindow(this), dialog);
                    return true;
                };
                _model.ShowCheckStandards = dialog =>
                {
                    CheckStandardsWindow.Show(Window.GetWindow(this), dialog);
                    return true;
                };
                _model.ShowStandardsSettings = dialog => StandardsSettingsWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowStandardsAlert = dialog => StandardsAlertWindow.Show(Window.GetWindow(this), dialog);
                _model.ConfirmAssociateStandards = () =>
                    MessageBox.Show(
                        Window.GetWindow(this),
                        CadUiLanguage.Show(CadTexts.Get("ui.workspace.there-are-no-standards-files-associated")),
                        CadUiLanguage.Show(CadTexts.Get("ui.workspace.associate-standards")),
                        MessageBoxButton.OKCancel,
                        MessageBoxImage.Information
                    ) == MessageBoxResult.OK;
                _model.ShowDesignCenter = palette =>
                {
                    DesignCenterWindow window = DesignCenterWindow.Open(Window.GetWindow(this), shown, palette, w =>
                    { });
                    PresentPalette("DesignCenter", window, window.Model.RefreshOpenDrawings);
                };
                _model.CloseDesignCenter = DesignCenterWindow.ClosePalette;
                _model.ShowSheetSetManager = palette =>
                {
                    SheetSetPaletteDialogs.Attach(palette, () => Window.GetWindow(this));
                    SheetSetManagerWindow window = SheetSetManagerWindow.Open(
                        Window.GetWindow(this),
                        shown,
                        palette,
                        w => { }
                    );
                    PresentPalette("SheetSetManager", window, window.Model.Refresh);
                };
                _model.CloseSheetSetManager = SheetSetManagerWindow.ClosePalette;
                _model.ShowSheetListTable = dialog =>
                    SheetListTableWindow.Show(Window.GetWindow(this), dialog, over =>
                        StyleDialogs.ShowTableStyle(over, shown)
                    );
                _model.ShowPdfLayers = dialog => PdfLayersWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowToolPalettes = palettes =>
                    PresentPalette("ToolPalettes", ToolPalettesWindow.Open(Window.GetWindow(this), shown, palettes));
                _model.CloseToolPalettes = ToolPalettesWindow.ClosePalette;
                _model.ShowXrefBind = dialog => XrefBindWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowXrefBindRefused = box => XrefBindRefusedWindow.Show(Window.GetWindow(this), box);
                _model.WatchReferenceFiles = true;
                _model.ReadClipboardText = CadWindowsClipboard.TryGetText;
                _model.WriteClipboardText = CadWindowsClipboard.SetText;
                _model.ShowSaveWorkspace = dialog => SaveWorkspaceWindow.Show(Window.GetWindow(this), dialog);
                _model.ShowWorkspaceSettings = dialog => WorkspaceSettingsWindow.Show(Window.GetWindow(this), dialog);
                _model.PropertyChanged += OnModelPropertyChanged;
                _model.SpaceTabs.CollectionChanged += OnSpaceTabsChanged;
                _model.WorkspaceHost = this;
                OpenParkedPalettes();
                ApplyPanelLayout();
                SyncSpaceTabsPlacement();
                ArrangeCommandLine();

                if (CanvasView.PixelWidth > 0 && CanvasView.PixelHeight > 0)
                {
                    _model.SetCanvasSize(CanvasView.PixelWidth, CanvasView.PixelHeight);
                }
            }
        }

        /// <summary>Configures the Open dialog for drawing files without displaying it.</summary>
        internal static OpenFileDialog BuildOpenDialog(string documentFileName)
        {
            var dialog = new OpenFileDialog
            {
                // As AutoCAD's Open lists them: a standards file opens as a drawing.
                Filter = CadUiLanguage.Show(CadTexts.Get("ui.workspace.drawing-dwg-dwg-standards-dws-dws")),
                Title = CadUiLanguage.Show(CadTexts.Get("ui.workspace.title.select-file")),
                Multiselect = true,
            };

            string openFolder = CadGetFileDialog.SafeExistingDirectory(documentFileName);

            if (!string.IsNullOrEmpty(openFolder))
            {
                dialog.InitialDirectory = openFolder;
            }

            return dialog;
        }

        /// <summary>Configures the Browse for Plot File dialog without displaying it.</summary>
        internal static SaveFileDialog BuildPlotFileDialog(string folder, string name)
        {
            // Of the type of the name offered: a PDF, or for OpenCAD2D PNG and JPG an image.
            string extension = CadTrueTypeFonts.SafeExtension(name);
            string filter =
                extension == ".png" ? CadTexts.Get("ui.workspace.png-files-png-png")
                : extension == ".jpg" ? CadTexts.Get("ui.workspace.jpeg-files-jpg-jpg")
                : CadTexts.Get("ui.workspace.pdf-files-pdf-pdf");
            var dialog = new SaveFileDialog
            {
                Filter = CadUiLanguage.Show(filter),
                Title = CadUiLanguage.Show(CadTexts.Get("ui.workspace.title.browse-for-plot-file")),
                DefaultExt = extension.Length > 0 ? extension : ".pdf",
            };
            CadGetFileDialog.ApplyInitialPath(dialog, name);

            if (folder != null && CadShareProbe.Shared.Answers(folder) && Directory.Exists(folder))
            {
                dialog.InitialDirectory = folder;
            }

            return dialog;
        }

        /// <summary>Browse for Plot File: where a plot is written, a PDF, the folder and name offered; null where it is cancelled.</summary>
        private string AskPlotFile(string folder, string name)
        {
            SaveFileDialog dialog = BuildPlotFileDialog(folder, name);
            return dialog.ShowDialog(Window.GetWindow(this)) == true ? dialog.FileName : null;
        }

        /// <summary>Configures the Create Raster File dialog without displaying it.</summary>
        internal static SaveFileDialog BuildImageFileDialog(string folder, string name)
        {
            string extension = CadTrueTypeFonts.SafeExtension(name);
            string filter =
                extension == ".jpg" ? CadTexts.Get("ui.workspace.jpeg-files-jpg-jpg")
                : extension == ".bmp" ? CadTexts.Get("ui.workspace.bitmap-files-bmp-bmp")
                : CadTexts.Get("ui.workspace.png-files-png-png");
            var dialog = new SaveFileDialog
            {
                Filter = CadUiLanguage.Show(filter),
                Title = CadUiLanguage.Show(CadTexts.Get("ui.workspace.title.create-raster-file")),
                DefaultExt = extension,
            };
            CadGetFileDialog.ApplyInitialPath(dialog, name);

            if (folder != null && CadShareProbe.Shared.Answers(folder) && Directory.Exists(folder))
            {
                dialog.InitialDirectory = folder;
            }

            return dialog;
        }

        /// <summary>Create Raster File: where PNGOUT, JPGOUT or BMPOUT writes, of the type of the name offered; null where it is cancelled.</summary>
        private string AskImageFile(string folder, string name)
        {
            SaveFileDialog dialog = BuildImageFileDialog(folder, name);
            return dialog.ShowDialog(Window.GetWindow(this)) == true ? dialog.FileName : null;
        }

        /// <summary>Configures the Export/Import file dialog for <paramref name="job"/> without displaying it.</summary>
        internal static FileDialog BuildExportFileDialog(CadExportJob job)
        {
            string Filter(string type) =>
                type + "|" + string.Join(";", CadExportJob.ExtensionsOf(type).Select(e => "*" + e));
            FileDialog dialog = job.Opens
                ? new OpenFileDialog { CheckFileExists = true }
                : (FileDialog)new SaveFileDialog();
            dialog.Title = CadUiLanguage.Show(job.Title);
            dialog.Filter = string.Join("|", job.FileTypes.Select(Filter));
            dialog.FilterIndex = job.FileTypes.ToList().IndexOf(job.FileType) + 1;
            CadGetFileDialog.ApplyInitialPath(dialog, job.FileName, setDirectory: true);
            return dialog;
        }

        /// <summary>
        /// Export Data of EXPORT, Save As PDF of -EXPORT and EXPORTPDF, or Import File of IMPORT: the standard Save dialog of the
        /// job's types, its type chosen first, an Open dialog where the job <see cref="CadExportJob.Opens"/>; the file and the
        /// type chosen put into the job, the file null where it is cancelled.
        /// </summary>
        private void AskExportFile(CadExportJob job)
        {
            FileDialog dialog = BuildExportFileDialog(job);

            if (dialog.ShowDialog(Window.GetWindow(this)) == true)
            {
                job.FileName = dialog.FileName;
                job.FileType = job.FileTypes[Math.Max(0, Math.Min(job.FileTypes.Count - 1, dialog.FilterIndex - 1))];
            }
            else
            {
                job.FileName = null;
            }
        }

        private void OnOpenRequested(object sender, EventArgs e) => ShowOpenDialog();

        private void OnSaveAsRequested(object sender, EventArgs e) => ShowSaveAsDialog();

        private void OnLayerManagerRequested(object sender, EventArgs e) => ShowLayerManager();

        private void OnLayerManagerClosed(object sender, EventArgs e) => CloseFloatingLayerManager();

        private void OnPluginLoadRequested(object sender, EventArgs e) =>
            AppLoadWindow.PickPlugin(Window.GetWindow(this), path => _model.LoadPlugin(path));

        /// <summary>A Python tool's snap was answered for the drawing shown: the canvas follows the cursor again where it is.</summary>
        private void OnPluginSnapAnswered(object sender, EventArgs e) => CanvasView?.Retrack();

        private void OnSettingsRequested(object sender, string category) => ShowGlobalSettings(category);

        /// <summary>DSETTINGS, OSNAP and the menus' settings item: Drafting Settings on the tab asked for, after the menu or the command line is done with.</summary>
        private void OnDraftingSettingsRequested(object sender, EventArgs e)
        {
            string tab = (e as DraftingSettingsRequestedEventArgs)?.Tab;
            Dispatcher.BeginInvoke(new Action(() => ShowDraftingSettings(tab)));
        }

        /// <summary>STYLE, DIMSTYLE and the style boxes' last items: the Text Style dialog or the Dimension Style Manager, after the command or the box is done with.</summary>
        private void OnStyleDialogRequested(object sender, string name) =>
            Dispatcher.BeginInvoke(new Action(() => StyleDialogs.Show(Window.GetWindow(this), _model, name)));

        /// <summary>The name of a key the cells of a table take; null for any other.</summary>
        private static string TableCellKey(Key key)
        {
            switch (key)
            {
                case Key.Left:
                case Key.Right:
                case Key.Up:
                case Key.Down:
                case Key.Delete:
                case Key.F2:
                case Key.Escape:
                    return key.ToString();
                default:
                    return null;
            }
        }

        /// <summary>The cells of a table selected changed: the canvas draws them anew.</summary>
        private void OnTableCellChanged(object sender, EventArgs e) => CanvasView.InvalidateVisual();

        /// <summary>A click on a row of the DRAWINGS list selects it, Ctrl and Shift adding; a double click opens it.</summary>
        private void OnFileRowDown(object sender, MouseButtonEventArgs e)
        {
            if (_model == null || !(((FrameworkElement)sender).DataContext is FileRowViewModel row))
            {
                return;
            }

            FileList.Focus();

            if (e.ClickCount == 2)
            {
                _model.Activate(row);
            }
            else
            {
                ModifierKeys modifiers = Modifiers;
                _model.SelectFileRow(
                    row,
                    (modifiers & ModifierKeys.Control) != 0,
                    (modifiers & ModifierKeys.Shift) != 0
                );
            }

            e.Handled = true;
        }

        /// <summary>A right click on a row: the row selected alone unless it is selected already, then its menu.</summary>
        private void OnFileRowRightUp(object sender, MouseButtonEventArgs e)
        {
            if (_model == null || !(((FrameworkElement)sender).DataContext is FileRowViewModel row))
            {
                return;
            }

            if (!row.IsSelected)
            {
                _model.SelectFileRow(row);
            }

            ShowMenu(_model.FileRowMenu(row), (UIElement)sender);
            e.Handled = true;
        }

        /// <summary>A right click on the empty part of the DRAWINGS list: New..., Open..., Save All and Close All.</summary>
        private void OnFileListRightUp(object sender, MouseButtonEventArgs e)
        {
            if (_model == null)
            {
                return;
            }

            ShowMenu(_model.FileListMenu(), (UIElement)sender);
            e.Handled = true;
        }

        /// <summary>A right click on a status bar toggle opens its menu when it has one (ORTHO has none).</summary>
        private void OnStatusToggleRightUp(object sender, MouseButtonEventArgs e)
        {
            if (_model != null && ((FrameworkElement)sender).DataContext is StatusToggleViewModel toggle)
            {
                System.Collections.Generic.IReadOnlyList<CadMenuItemViewModel> items = _model.StatusToggleMenu(
                    toggle.Name
                );

                if (items != null && items.Count > 0)
                {
                    ShowMenu(items, (UIElement)sender);
                    e.Handled = true;
                }
            }
        }

        private void OnStatusToggleArrow(object sender, RoutedEventArgs e)
        {
            if (_model != null && ((FrameworkElement)sender).DataContext is StatusToggleViewModel toggle)
            {
                ShowMenu(_model.StatusToggleMenu(toggle.Name), (UIElement)sender);
            }
        }

        /// <summary>Builds the Isolate Objects menu opened upwards from the status bar's lightbulb button.</summary>
        internal ContextMenu BuildIsolateMenu()
        {
            if (_model == null)
            {
                return null;
            }

            ContextMenu menu = CadMenus.Make(_model.IsolateObjectsMenu());
            menu.PlacementTarget = IsolateButton;
            menu.Placement = PlacementMode.Top;
            return menu;
        }

        private void OnIsolateClick(object sender, RoutedEventArgs e)
        {
            ContextMenu menu = BuildIsolateMenu();

            if (menu != null)
            {
                menu.IsOpen = true;
            }
        }

        private void OnIsolateRightUp(object sender, MouseButtonEventArgs e)
        {
            ContextMenu menu = BuildIsolateMenu();

            if (menu != null)
            {
                menu.IsOpen = true;
                e.Handled = true;
            }
        }

        /// <summary>Builds the menu of the status bar's gear, opened upwards.</summary>
        internal ContextMenu BuildWorkspaceMenu()
        {
            if (_model == null)
            {
                return null;
            }

            ContextMenu menu = CadMenus.Make(_model.WorkspaceMenu());
            menu.PlacementTarget = WorkspaceButton;
            menu.Placement = PlacementMode.Top;
            return menu;
        }

        private void OnWorkspaceClick(object sender, RoutedEventArgs e)
        {
            ContextMenu menu = BuildWorkspaceMenu();

            if (menu != null)
            {
                menu.IsOpen = true;
                e.Handled = true;
            }
        }

        /// <summary>Builds the Customization (≡) menu opened upwards from the status bar, keeping it open across clicks (D-D11).</summary>
        internal ContextMenu BuildStatusCustomizationMenu()
        {
            if (_model == null)
            {
                return null;
            }

            ContextMenu menu = CadMenus.Make(_model.StatusBarCustomizationMenu());
            menu.PlacementTarget = CustomizationButton;
            menu.Placement = PlacementMode.Top;
            return menu;
        }

        private void OnCustomizationClick(object sender, RoutedEventArgs e)
        {
            ContextMenu menu = BuildStatusCustomizationMenu();

            if (menu != null)
            {
                menu.IsOpen = true;
            }
        }

        private readonly System.Collections.Generic.Dictionary<string, double> _statusHideWidths =
            new System.Collections.Generic.Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private bool _statusBarFitPending;

        /// <summary>Re-evaluates D-D13 narrow-bar hiding when the status bar changes width.</summary>
        private void OnStatusBarSizeChanged(object sender, SizeChangedEventArgs e) => UpdateStatusBarOverflowFit();

        /// <summary>Schedules D-D13 narrow-bar hiding to run once layout finishes measuring updated tabs or Customization changes.</summary>
        private void ScheduleStatusBarOverflowFit()
        {
            _statusBarFitPending = true;
            StatusBarGrid?.InvalidateMeasure();
        }

        private void OnSpaceTabsChanged(
            object sender,
            System.Collections.Specialized.NotifyCollectionChangedEventArgs e
        ) => ScheduleStatusBarOverflowFit();

        private void OnStatusBarLayoutUpdated(object sender, EventArgs e)
        {
            if (!_statusBarFitPending)
            {
                return;
            }

            _statusBarFitPending = false;
            UpdateStatusBarOverflowFit();
        }

        /// <summary>
        /// When the status bar is too narrow for UI-04's least tab set plus status controls, hides Clean Screen, AutoScale,
        /// Annotation Visibility, Isolate Objects and LineWeight in that order (D-D13), marking them "no room" in Customization.
        /// Never hides drafting toggles.
        /// </summary>
        internal void UpdateStatusBarOverflowFit()
        {
            _statusBarFitPending = false;

            if (_model == null || !_model.HasDocument || StatusBarGrid == null || StatusBarGrid.ActualWidth <= 0.0)
            {
                return;
            }

            CaptureStatusHideWidths();

            double barWidth = StatusBarGrid.ActualWidth;
            double leastTabs = LeastStatusTabsWidth();
            double col1Width = _model.IsProgressShown
                ? ProgressMeter.DesiredSize.Width
                : StatusMessages.DesiredSize.Width;
            double available = barWidth - leastTabs - col1Width;

            // Compute width needed if none of the D-D13 items were auto-hidden.
            double needed = StatusControls.DesiredSize.Width;

            foreach (string name in MainViewModel.StatusBarAutoHideOrder)
            {
                if (IsHideableStatusItemApplicable(name) && _model.IsStatusBarItemAutoHidden(name))
                {
                    needed += HideableStatusItemWidth(name);
                }
            }

            var nextHidden = new System.Collections.Generic.List<string>();

            foreach (string name in MainViewModel.StatusBarAutoHideOrder)
            {
                if (needed <= available + 0.5)
                {
                    break;
                }

                if (!IsHideableStatusItemApplicable(name))
                {
                    continue;
                }

                nextHidden.Add(name);
                needed -= HideableStatusItemWidth(name);
            }

            if (_model.SetAutoHiddenStatusItems(nextHidden))
            {
                StatusBarGrid.InvalidateMeasure();
            }
        }

        private void CaptureStatusHideWidths()
        {
            CaptureWidth(CadTexts.Get("ui.workspace.workspace-switching"), WorkspaceButton);
            CaptureWidth(CadTexts.Get("ui.workspace.clean-screen"), CleanScreenButton);
            CaptureWidth("AutoScale", AutoScaleButton);
            CaptureWidth(CadTexts.Get("ui.workspace.annotation-visibility"), AnnotationVisibilityButton);
            CaptureWidth(CadTexts.Get("ui.workspace.isolate-objects"), IsolateButton);
        }

        private void CaptureWidth(string name, FrameworkElement element)
        {
            if (element != null && element.Visibility == Visibility.Visible && element.DesiredSize.Width > 0.0)
            {
                _statusHideWidths[name] = element.DesiredSize.Width;
            }
        }

        private double HideableStatusItemWidth(string name)
        {
            if (_statusHideWidths.TryGetValue(name, out double w) && w > 0.0)
            {
                return w;
            }

            return string.Equals(name, "LineWeight", StringComparison.OrdinalIgnoreCase) || name == "Transparency"
                    ? 38.0
                : name == "Workspace Switching" ? 34.0
                : 22.0;
        }

        private bool IsHideableStatusItemApplicable(string name)
        {
            if (!_model.IsStatusBarItemUserShown(name))
            {
                return false;
            }

            if (
                string.Equals(name, "AutoScale", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "Annotation Visibility", StringComparison.OrdinalIgnoreCase)
            )
            {
                return _model.HasStatusScale;
            }

            return _model.HasDocument;
        }

        internal double LeastStatusTabsWidth()
        {
            if (_model.AreSpaceTabsShown && !_model.AreSpaceTabsInline)
            {
                return 0.0; // Docked above: the tabs and their "+" sit in the row above, not in the bar.
            }

            if (!_model.AreSpaceTabsShown || _model.SpaceTabs.Count == 0)
            {
                return _model.CanAddLayout ? 32.0 : 0.0;
            }

            double width = 8.0; // SpaceTabsHost right margin.

            if (_spaceTabsPanel != null && _spaceTabsPanel.Children.Count > 0)
            {
                width += _spaceTabsPanel.Children[0].DesiredSize.Width;
                int active = -1;

                for (int i = 1; i < _spaceTabsPanel.Children.Count; i++)
                {
                    if (SpaceTabsPanel.GetIsActiveTab(_spaceTabsPanel.Children[i]))
                    {
                        active = i;
                        break;
                    }
                }

                if (active > 0)
                {
                    width += _spaceTabsPanel.Children[active].DesiredSize.Width;
                }

                if (_spaceTabsPanel.Children.Count > 2)
                {
                    width += 26.0; // SpaceOverflowButton (24 + 2 margin).
                }
            }
            else
            {
                width += 60.0;
            }

            if (_model.CanAddLayout)
            {
                width += 24.0;
            }

            return width;
        }

        /// <summary>The scale of the status bar clicked: the scale list opened over it, as AutoCAD's.</summary>
        private void OnScaleMenu(object sender, RoutedEventArgs e) => ShowMenu(_model?.ScaleMenu(), (UIElement)sender);

        /// <summary>Captures the status bar's <see cref="SpaceTabsPanel"/> and binds the overflow button to its <see cref="SpaceTabsPanel.HasOverflow"/>.</summary>
        private void OnSpaceTabsPanelInitialized(object sender, EventArgs e)
        {
            _spaceTabsPanel = (SpaceTabsPanel)sender;
            SpaceOverflowButton.SetBinding(
                VisibilityProperty,
                new System.Windows.Data.Binding(nameof(SpaceTabsPanel.HasOverflow))
                {
                    Source = _spaceTabsPanel,
                    Converter = (System.Windows.Data.IValueConverter)Resources["Shown"],
                }
            );
        }

        /// <summary>Builds the status bar's layout overflow menu in tab order, ticking the current space and marking unshown tabs "hidden".</summary>
        internal ContextMenu BuildSpaceOverflowMenu()
        {
            if (_model == null || _model.SpaceTabs.Count == 0)
            {
                return null;
            }

            var items = new System.Collections.Generic.List<CadMenuItemViewModel>(_model.SpaceTabs.Count);

            for (int i = 0; i < _model.SpaceTabs.Count; i++)
            {
                SpaceTabViewModel tab = _model.SpaceTabs[i];
                bool isShown = _spaceTabsPanel != null && _spaceTabsPanel.IsIndexShown(i);
                items.Add(
                    new CadMenuItemViewModel(
                        tab.Name,
                        () => _model.SelectSpaceCommand.Execute(tab),
                        isChecked: tab.IsActive,
                        shortcut: isShown ? string.Empty : CadTexts.Get("ui.workspace.tip.hidden")
                    )
                );
            }

            ContextMenu menu = CadMenus.Make(items);
            menu.MinWidth = 200;
            menu.MaxHeight = 528;
            menu.PlacementTarget = SpaceOverflowButton;
            menu.Placement = PlacementMode.Top;
            menu.Opened += (s, args) => SpaceOverflowButton.Tag = "Open";
            menu.Closed += (s, args) => SpaceOverflowButton.Tag = null;
            return menu;
        }

        /// <summary>Opens the layout overflow menu upwards from the overflow button.</summary>
        private void OnSpaceOverflowClick(object sender, RoutedEventArgs e)
        {
            ContextMenu menu = BuildSpaceOverflowMenu();

            if (menu != null)
            {
                menu.IsOpen = true;
            }
        }

        /// <summary>The arrow of a split button of the ribbon, or the title of Modify: its menu dropped under it, as AutoCAD's ribbon drops one.</summary>
        private void OnRibbonMenu(object sender, RoutedEventArgs e)
        {
            var button = (Button)sender;
            ContextMenu menu = button.ContextMenu;

            if (menu != null)
            {
                menu.PlacementTarget = button;
                menu.Placement = PlacementMode.Bottom;
                menu.IsOpen = true;
            }
        }

        /// <summary>A right click on the tab of a customization file that CUILOAD brought: Unload.</summary>
        private void OnRibbonTabRightUp(object sender, MouseButtonEventArgs e)
        {
            if (
                !(((FrameworkElement)sender).DataContext is CadWorkspaceExtension tab)
                || !(_model?.UnloadableCustomizationOf(tab) is OpenCAD2D.Plugins.CadCustomization group)
            )
            {
                return;
            }

            ResourceDictionary theme = CadMenus.Theme;
            var menu = new ContextMenu { Style = (Style)theme["GhContextMenu"], PlacementTarget = (UIElement)sender };
            var unload = new MenuItem
            {
                Header = CadUiLanguage.Show(CadTexts.Get("ui.workspace.unload")),
                Style = (Style)theme["GhMenuItem"],
            };
            unload.Click += (s, a) => _model.UnloadCustomizationFromTab(group);
            menu.Items.Add(unload);
            menu.IsOpen = true;
            e.Handled = true;
        }

        /// <summary>
        /// The upper part of a list button of a tool: split, it runs the current item; not split, it drops the list as the
        /// arrow does.
        /// </summary>
        private void OnToolDropDown(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is ToolRibbonItemViewModel view && view.IsSplit)
            {
                view.RunCommand.Execute(null);
                return;
            }

            OnToolMenu(sender, e);
        }

        /// <summary>The arrow of a list button or gallery of a tool: its list, made as it drops.</summary>
        private void OnToolMenu(object sender, RoutedEventArgs e) => ToolMenus.Open((Button)sender);

        /// <summary>A button of the quick access toolbar a tool added: it drops its list, or runs.</summary>
        private void OnToolQuick(object sender, RoutedEventArgs e)
        {
            var view = (ToolRibbonItemViewModel)((FrameworkElement)sender).DataContext;

            if (view.Kind == CadToolItemKind.DropDown)
            {
                OnToolMenu(sender, e);
            }
            else
            {
                view.RunCommand.Execute(null);
            }
        }

        /// <summary>A tool's combo box drops its list as high and wide as the tool set.</summary>
        private void OnToolComboOpened(object sender, EventArgs e)
        {
            var box = (ComboBox)sender;

            if (
                box.DataContext is ToolRibbonItemViewModel view
                && box.Template.FindName("PART_Popup", box) is Popup { Child: FrameworkElement list }
            )
            {
                ToolMenus.Size(list, view.DropHeight, view.DropWidth);
            }
        }

        /// <summary>Enter takes the words typed into a tool's combo box, Esc puts the old ones back.</summary>
        private void OnToolComboKey(object sender, KeyEventArgs e)
        {
            var box = (ComboBox)sender;

            if (!box.IsEditable || box.IsDropDownOpen || (e.Key != Key.Enter && e.Key != Key.Escape))
            {
                return;
            }

            BindingExpression binding = box.GetBindingExpression(ComboBox.TextProperty);

            if (e.Key == Key.Enter)
            {
                binding?.UpdateSource();
            }
            else
            {
                binding?.UpdateTarget();
            }

            e.Handled = true;
            QueueRibbonFocusReturn();
        }

        /// <summary>View › Interface › Switch Windows: the open drawings dropped under the button, made anew each time.</summary>
        private void OnSwitchWindows(object sender, RoutedEventArgs e)
        {
            if (_model == null)
            {
                return;
            }

            SwitchWindowsMenu((Button)sender).IsOpen = true;
        }

        /// <summary>
        /// The Switch Windows menu under its button, not yet open. The button holds it while it is up, as the split arrows hold
        /// theirs, so that a collapsed panel's drop-down does not close under it.
        /// </summary>
        internal ContextMenu SwitchWindowsMenu(Button button)
        {
            ContextMenu menu = CadMenus.Make(_model.SwitchWindowsItems());
            menu.PlacementTarget = button;
            menu.Placement = PlacementMode.Bottom;
            menu.Closed += (s, args) => button.ContextMenu = null;
            button.ContextMenu = menu;
            return menu;
        }

        /// <summary>The Home › Clipboard › Paste menu opening: refreshes Paste to Original Coordinates against the clipboard.</summary>
        private void OnPasteMenuOpened(object sender, RoutedEventArgs e) => _model?.RefreshPasteMenu();

        /// <summary>
        /// An item of a split button's menu picked: the button beside the arrow takes its label, icon and command, as AutoCAD's
        /// split buttons show the one used last, until another is picked. Extend picked from Trim's arrow leaves the button
        /// reading Extend and running EXTEND; Radius picked from Linear's arrow leaves the big button's label reading Radius ▾.
        /// Kept until the app closes (<see cref="CadSplitButtons"/>).
        /// </summary>
        private void OnSplitChoice(object sender, RoutedEventArgs e) => CadSplitButtons.Choose((MenuItem)sender);

        /// <summary>Opens a menu of a view model's items at the mouse.</summary>
        private static void ShowMenu(
            System.Collections.Generic.IReadOnlyList<CadMenuItemViewModel> items,
            UIElement target
        )
        {
            if (items == null || items.Count == 0)
            {
                return;
            }

            ContextMenu menu = CadMenus.Make(items);
            menu.PlacementTarget = target;
            menu.Placement = PlacementMode.MousePoint;
            menu.IsOpen = true;
        }

        /// <summary>CLOSE typed: the drawing shown closed once the command has ended.</summary>
        private void OnCloseRequested(object sender, EventArgs e) =>
            Dispatcher.BeginInvoke(new Action(() => _model?.RunWhenNotSaving(() => _model.CloseDocument())));

        private void OnRevertRequested(object sender, EventArgs e) =>
            Dispatcher.BeginInvoke(new Action(() => _model?.RunWhenNotSaving(() => _model.RevertDocument())));

        /// <summary>QUIT or EXIT typed: the window closed once the command has ended, which asks about the drawings not saved as its x does.</summary>
        private void OnQuitRequested(object sender, EventArgs e) => CloseWindowOnceSaved();

        /// <summary>
        /// Closes the window once the work queued on its thread has run, and, while a drawing is being saved, once the save has
        /// ended: the window closed in the middle of a save would let go of the drawing being written.
        /// </summary>
        private void CloseWindowOnceSaved() =>
            Dispatcher.BeginInvoke(
                new Action(() =>
                {
                    Action close = () => Window.GetWindow(this)?.Close();

                    if (_model != null)
                    {
                        _model.RunWhenNotSaving(close);
                    }
                    else
                    {
                        close();
                    }
                })
            );

        /// <summary>Saves the copies of the drawings with changes once the minutes of Global settings have gone by since the last.</summary>
        private void AutosaveIfDue() => _model?.AutosaveIfDue(DateTime.UtcNow, ref _lastAutosave);

        /// <summary>Gives the canvas what Global settings say of it: colours, lineweights, font, wheel zoom, pickbox, aperture and whether a box may be dragged.</summary>
        private void OnSettingsApplied(object sender, EventArgs e)
        {
            GlobalSettings settings = _model.Settings;
            ApplyPanelLayout();
            ApplyHistoryLines();
            ArrangeCommandLine();
            CanvasView.Options.Background = settings.CanvasBackground;
            CanvasView.Options.Paper = settings.Paper;
            CanvasView.Options.BlockEditorBackground = settings.BlockEditorBackground;
            CanvasView.Options.WindowColors = settings.WindowColors;
            CanvasView.Options.ShowPaperBackground = settings.ShowPaperBackground;
            CanvasView.Options.ShowPaperShadow = settings.ShowPaperShadow;
            CanvasView.Options.ShowPrintableArea = settings.ShowPrintableArea;
            // XDWGFADECTL is 50 where none was kept (AutoCAD 2021's default); a negative value keeps the fade off.
            CanvasView.Options.XrefFade =
                !settings.SavedVariables.TryGetValue("XDWGFADECTL", out string xrefFade) ? 0.5
                : int.TryParse(
                    xrefFade,
                    System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out int fade
                )
                && fade > 0
                    ? Math.Min(90, fade) / 100.0
                : 0.0;
            CadToolTips.IsShown = settings.ShowToolTips;
            CanvasView.Options.SelectionColor = settings.Selection;
            CanvasView.Options.ShowLineWeights = _model.ShowLineWeights;
            CanvasView.Options.LineweightScale = settings.LineweightDisplayScale;
            CanvasView.Options.SmallTextAsBars = settings.SmallTextAsBars;
            CanvasView.Options.FontName = settings.DrawingFont;
            CanvasView.WheelZoomFactor = settings.WheelZoomFactor;
            CanvasView.WheelReversed = settings.WheelZoomReversed;
            CanvasView.PickboxPixels = settings.PickboxPixels;
            CanvasView.GripSize = settings.GripSize;
            TilesView.GripSize = settings.GripSize;
            CanvasView.GripMultifunctional = settings.GripMultifunctional;
            CanvasView.AperturePixels = settings.AperturePixels;
            CanvasView.SelectByDragging = settings.SelectByDragging;
            // PICKDRAG 0 is a box clicked at its two corners: a press and drag draws no lasso. So is PICKAUTO's 4 off.
            CanvasView.LassoSelection =
                settings.SavedWhole("PICKDRAG", 2) != 0 && (settings.SavedWhole("PICKAUTO", 5) & 4) != 0;
            CanvasView.DragEndsBox = settings.SavedWhole("PICKDRAG", 2) == 2;
            CanvasView.ImpliedWindow = (settings.SavedWhole("PICKAUTO", 5) & 1) != 0;
            CanvasView.DragOnObject = (settings.SavedWhole("PICKAUTO", 5) & 2) != 0;
            CanvasView.DoubleClickEdit = settings.SavedWhole("DBLCLKEDIT", 1) != 0;
            CanvasView.ShortcutMenuDuration = settings.ShortcutMenuDuration;
            CanvasView.ApertureBox = settings.SavedWhole("APBOX", 0) != 0;
            CanvasView.MarkerSize = Math.Max(1, Math.Min(20, settings.SavedWhole("AUTOSNAPSIZE", 5)));
            CanvasView.TrackPath = settings.SavedWhole("TRACKPATH", 0);
            CanvasView.SelectionPreview = settings.SelectionPreview;
            CanvasView.RolloverGlow = settings.SavedWhole("SELECTIONEFFECT", 1) != 0;
            CanvasView.PreviewFilter = settings.SavedWhole("PREVIEWFILTER", 3);
            CanvasView.Options.VisibleLineColor = settings.VisibleLines;
            CadDocument activeDocument = _model.Document;
            CanvasView.Options.GripColor = GripShapes.ColorOf(activeDocument?.GripColor ?? 150, 150, settings.Grip);
            CanvasView.Options.GripHotColor = GripShapes.ColorOf(
                activeDocument?.GripHot ?? 12,
                12,
                GripShapes.DefaultHotRgb
            );
            CanvasView.Options.GripHoverColor = GripShapes.ColorOf(
                activeDocument?.GripHover ?? 11,
                11,
                GripShapes.DefaultHoverRgb
            );
            CanvasView.Options.GripContourColor = GripShapes.ColorOf(
                activeDocument?.GripContour ?? 251,
                251,
                GripShapes.DefaultContourRgb
            );
            CanvasView.Options.CustomGripColor = DxfColor
                .FromColorIndex(DxfColorMethod.ByAci, (short)settings.GripDynamicColor)
                .ColorValue;
            CanvasView.TableIndicator = settings.TableIndicator;
            CanvasView.ShortcutMenu = settings.ShortcutMenu;
            CanvasView.TableIndicatorColor = settings.TableIndicatorColor;
            CanvasView.CrosshairPercent = settings.CrosshairPercent;
            CanvasView.SelectionCyclingQuadrant = settings.SelectionCyclingQuadrant;
            CanvasView.SelectionCyclingDistance = settings.SelectionCyclingDistance;
            CanvasView.SelectionCyclingStatic = settings.SelectionCyclingStatic;
            CanvasView.SelectionCyclingTitleBar = settings.SelectionCyclingTitleBar;

            if (CanvasView.PixelWidth > 0 && CanvasView.PixelHeight > 0)
            {
                CanvasView.RenderNow();
            }

            CanvasView.RefreshGrips();
            TilesView.InvalidateVisual();
        }

        /// <summary>
        /// Puts the box of dynamic input 18 px right of the cursor and 14 px below it, as AutoCAD's tooltip, or on the other side
        /// of it where it would leave the canvas, and places the dimensional input, the box kept off its fields. While the AutoComplete list
        /// or the options menu is open under the box, the box stays where it is, so that the pointer can reach a row.
        /// </summary>
        private void PlaceDynamicInput(double x, double y)
        {
            _dynamicAt = new Point(x, y);
            CadView view = CanvasView.View;

            if (view == null || _model == null || CanvasView.ActualWidth <= 0.0 || CanvasView.PixelWidth <= 0)
            {
                return;
            }

            double scale = CanvasView.PixelWidth / CanvasView.ActualWidth;
            view.DrawingToPixel(x, y, out double px, out double py);
            px /= scale;
            py /= scale;
            // The dimensions run to the point a field holds, else to where the rubber band ends, snapped; the box stays at the cursor.
            GeoPoint2 held = _model.HoldDynamicInput(_bandAt) ?? _bandAt;
            view.DrawingToPixel(held.X, held.Y, out double hx, out double hy);
            PlaceDimensionalInput(view, scale, new Point(hx / scale, hy / scale));

            if (_model.IsSuggestionListAtCursor || _model.IsDynamicInputMenuOpen)
            {
                return;
            }

            const double Right = 18.0;
            const double Below = 14.0;
            double left = px + Right;
            double top = py + Below;

            if (left + DynamicInputBox.ActualWidth > CanvasView.ActualWidth)
            {
                left = Math.Max(0.0, px - Right - DynamicInputBox.ActualWidth);
            }

            if (top + DynamicInputBox.ActualHeight > CanvasView.ActualHeight)
            {
                top = Math.Max(0.0, py - Below - DynamicInputBox.ActualHeight);
            }

            Canvas.SetLeft(DynamicInputBox, left);
            Canvas.SetTop(DynamicInputBox, top);
            KeepFieldsClear(left, top);
        }

        /// <summary>
        /// The dimensional input of a point, a distance or an angle asked from a base point, the fields alone with nothing drawn
        /// under them: the length by the middle of the rubber band, 8 px off it to its left as it runs from the base point, and
        /// the angle 50 px along the band from the base point, 8 px off it to its right, so that neither covers the band. The
        /// view shows the length's field, the angle's or both, as the prompt asks.
        /// </summary>
        private void PlaceDimensionalInput(CadView view, double scale, Point cursor)
        {
            CadPrompt prompt = _model.Session?.Prompt;
            _fieldsPlaced = false;
            GripDimensionList.Visibility = Visibility.Collapsed;

            if (!_model.IsDynamicInputDimensional || prompt?.BasePoint == null)
            {
                return;
            }

            GeoPoint2 from = prompt.BasePoint.Value;
            view.DrawingToPixel(from.X, from.Y, out double bx, out double by);
            var origin = new Point(bx / scale, by / scale);
            Vector band = cursor - origin;

            if (band.Length < 1.0)
            {
                DimensionalInput.Visibility = Visibility.Hidden;
                return;
            }

            DimensionalInput.ClearValue(VisibilityProperty);
            GripDimensionList.Visibility = _model.IsGripDimensionInput ? Visibility.Visible : Visibility.Collapsed;
            Vector along = band / band.Length;
            var normal = new Vector(along.Y, -along.X);
            const double Gap = 8.0;
            const double Near = 50.0;
            // A grip stretched shows its dimensions in the one list where the length would stand, and no angle field.
            _lengthBox = _model.IsGripDimensionInput ? (FrameworkElement)GripDimensionList : LengthField;
            Put(_lengthBox, Beside(_lengthBox, origin + band / 2.0, normal, Gap));

            if (!_model.IsGripDimensionInput)
            {
                Put(AngleField, Beside(AngleField, origin + along * Near, -normal, Gap));
            }

            _lengthOtherSide = Beside(_lengthBox, origin + band / 2.0, -normal, Gap);
            _fieldsPlaced = true;
        }

        /// <summary>
        /// The box of the prompt kept off the fields of dimensional input, which it would hide: of the length moved to the band's
        /// other side and the box moved up or down clear of the fields, inside the canvas, the one that moves a box the least.
        /// </summary>
        private void KeepFieldsClear(double left, double top)
        {
            if (!_fieldsPlaced)
            {
                return;
            }

            Rect length = _model.IsDynamicInputLength || _model.IsGripDimensionInput ? Placed(_lengthBox) : Rect.Empty;
            Rect angle = _model.IsDynamicInputAngle ? Placed(AngleField) : Rect.Empty;
            double width = DynamicInputBox.ActualWidth;
            double height = DynamicInputBox.ActualHeight;
            const double Clear = 2.0;
            bool Hides(Rect box, Rect field) =>
                !field.IsEmpty
                && new Rect(
                    box.X - Clear,
                    box.Y - Clear,
                    box.Width + 2.0 * Clear,
                    box.Height + 2.0 * Clear
                ).IntersectsWith(field);
            var at = new Rect(left, top, width, height);

            if (!Hides(at, length) && !Hides(at, angle))
            {
                return;
            }

            double least = double.MaxValue;
            double bestTop = top;
            bool flip = false;

            if (
                !length.IsEmpty
                && !Hides(at, angle)
                && !Hides(at, _lengthOtherSide)
                && !_lengthOtherSide.IntersectsWith(angle)
            )
            {
                least = (_lengthOtherSide.TopLeft - length.TopLeft).Length;
                flip = true;
            }

            foreach (Rect field in new[] { length, angle })
            {
                if (field.IsEmpty)
                {
                    continue;
                }

                foreach (double y in new[] { field.Top - Clear - height, field.Bottom + Clear })
                {
                    var moved = new Rect(left, y, width, height);

                    if (
                        y >= 0.0
                        && y + height <= CanvasView.ActualHeight
                        && !Hides(moved, length)
                        && !Hides(moved, angle)
                        && Math.Abs(y - top) < least
                    )
                    {
                        least = Math.Abs(y - top);
                        bestTop = y;
                        flip = false;
                    }
                }
            }

            if (flip)
            {
                Put(_lengthBox, _lengthOtherSide);
            }
            else
            {
                Canvas.SetTop(DynamicInputBox, bestTop);
            }
        }

        private static Rect Placed(FrameworkElement field) =>
            new Rect(Canvas.GetLeft(field), Canvas.GetTop(field), field.ActualWidth, field.ActualHeight);

        /// <summary>A number typed into a field of dynamic input, or locked by Tab: the dimensions and the preview are drawn again at the point it holds.</summary>
        private void HoldAgain()
        {
            if (_model != null && _model.IsDynamicInputShown && _model.IsCommandRunning)
            {
                PlaceDynamicInput(_dynamicAt.X, _dynamicAt.Y);
                CanvasView.InvalidateVisual();
            }
        }

        /// <summary>The box held still with its list or menu open: moved back inside the canvas where the list or the menu would leave it.</summary>
        private void KeepOnCanvas()
        {
            double left = Canvas.GetLeft(DynamicInputBox);
            double top = Canvas.GetTop(DynamicInputBox);
            Canvas.SetLeft(
                DynamicInputBox,
                Math.Max(0.0, Math.Min(left, CanvasView.ActualWidth - DynamicInputBox.ActualWidth))
            );
            Canvas.SetTop(
                DynamicInputBox,
                Math.Max(0.0, Math.Min(top, CanvasView.ActualHeight - DynamicInputBox.ActualHeight))
            );
        }

        /// <summary>Where a field goes off a point of the rubber band towards one side, its nearest edge the gap from the point.</summary>
        private static Rect Beside(FrameworkElement field, Point at, Vector side, double gap)
        {
            field.UpdateLayout();
            double reach = (Math.Abs(side.X) * field.ActualWidth + Math.Abs(side.Y) * field.ActualHeight) / 2.0;
            Point centre = at + side * (gap + reach);
            return new Rect(
                centre.X - field.ActualWidth / 2.0,
                centre.Y - field.ActualHeight / 2.0,
                field.ActualWidth,
                field.ActualHeight
            );
        }

        private static void Put(FrameworkElement field, Rect at)
        {
            Canvas.SetLeft(field, at.X);
            Canvas.SetTop(field, at.Y);
        }

        /// <summary>A row of the options menu of dynamic input clicked: the prompt takes its keyword.</summary>
        private void OnDynamicOptionClick(object sender, MouseButtonEventArgs e)
        {
            if (_model != null && ((FrameworkElement)sender).DataContext is DynamicInputOptionViewModel row)
            {
                _model.PickDynamicInputOption(row);
                e.Handled = true;
            }
        }

        /// <summary>
        /// The keys of dynamic input before the window's: with the options menu open the arrows move its row and Enter or Space
        /// picks it; ↓ opens the menu of a prompt with options; with the AutoComplete list at the cursor and the canvas holding
        /// the keyboard, the arrows move its row.
        /// </summary>
        /// <returns>Whether dynamic input took the key.</returns>
        private bool DynamicInputKey(Key key)
        {
            if (
                Modifiers != ModifierKeys.None
                || !(Keyboard.FocusedElement == CommandBox || Keyboard.FocusedElement == CanvasView)
            )
            {
                return false;
            }

            if (_model.IsDynamicInputMenuOpen)
            {
                switch (key)
                {
                    case Key.Up:
                    case Key.Down:
                        _model.MoveDynamicInputOption(key == Key.Down ? 1 : -1);
                        return true;
                    case Key.Enter:
                    case Key.Space:
                        _model.PickDynamicInputOption();
                        return true;
                    case Key.Tab:
                        return true;
                }

                return false;
            }

            if (key == Key.Down && !_model.IsSuggestionListOpen && _model.OpenDynamicInputMenu())
            {
                return true;
            }

            if (
                (key == Key.Up || key == Key.Down)
                && _model.IsSuggestionListAtCursor
                && Keyboard.FocusedElement == CanvasView
            )
            {
                _model.MoveSuggestion(key == Key.Down ? 1 : -1);
                return true;
            }

            return false;
        }

        /// <summary>The key pressed as the shortcuts write it: Ctrl+1, Ctrl+Shift+P, F3.</summary>
        internal static string Gesture(Key key, ModifierKeys modifiers)
        {
            string name =
                key >= Key.D0 && key <= Key.D9
                    ? ((int)(key - Key.D0)).ToString(System.Globalization.CultureInfo.InvariantCulture)
                : key >= Key.NumPad0 && key <= Key.NumPad9
                    ? ((int)(key - Key.NumPad0)).ToString(System.Globalization.CultureInfo.InvariantCulture)
                : key.ToString();
            return ((modifiers & ModifierKeys.Control) != 0 ? "Ctrl+" : string.Empty)
                + ((modifiers & ModifierKeys.Alt) != 0 ? "Alt+" : string.Empty)
                + ((modifiers & ModifierKeys.Shift) != 0 ? "Shift+" : string.Empty)
                + name;
        }

        /// <summary>Runs what is typed; text a refused answer left in the box (a grip's dimension that names no point) gets the caret at its end, for the number to be corrected.</summary>
        private void SubmitCommandBox()
        {
            _model.SubmitCommand();

            if (_model.IsTypedRefused)
            {
                CommandBox.SelectAll();
            }
            else if (_model.CommandText.Length > 0)
            {
                CommandBox.CaretIndex = CommandBox.Text.Length;
            }
        }

        /// <summary>A character the command box takes itself, or a press that places its caret: a refused text is the user's again.</summary>
        private void OnCommandEdited(object sender, RoutedEventArgs e) => _model?.ForgetRefused();

        private void OnCommandKeyDown(object sender, KeyEventArgs e)
        {
            if (_model == null)
            {
                return;
            }

            // An arrow, Home, Delete or a key of an input method edits a refused text; the keys that run it and those that make
            // no edit alone leave it refused.
            if (
                e.Key
                is not (
                    Key.Enter
                    or Key.Space
                    or Key.Tab
                    or Key.Escape
                    or Key.LeftShift
                    or Key.RightShift
                    or Key.LeftCtrl
                    or Key.RightCtrl
                    or Key.CapsLock
                    or Key.System
                )
            )
            {
                _model.ForgetRefused();
            }

            if (_model.IsSuggestionListOpen)
            {
                // The AutoComplete list open: the arrows move the row chosen, Enter or Space runs it.
                switch (e.Key)
                {
                    case Key.Up:
                    case Key.Down:
                        _model.MoveSuggestion(e.Key == Key.Down ? 1 : -1);
                        BringChosenIntoView();
                        e.Handled = true;
                        return;
                    case Key.Enter:
                    case Key.Space:
                        _suggest.Stop();
                        _model.RunSuggestion();
                        e.Handled = true;
                        return;
                }
            }

            // On the empty command line, where Space would end the line.
            if (CommandBox.Text.Length == 0 && ArmCyclingWith(e))
            {
                e.Handled = true;
                return;
            }

            switch (e.Key)
            {
                case Key.Space when _model.PromptTakesSpaces:
                    break;
                case Key.Enter:
                case Key.Space:
                    // Space ends the line as Enter does, as in AutoCAD.
                    _suggest.Stop();
                    SubmitCommandBox();
                    e.Handled = true;
                    break;
                case Key.Up:
                    _model.RecallPrevious();
                    CommandBox.CaretIndex = CommandBox.Text.Length;
                    e.Handled = true;
                    break;
                case Key.Down:
                    _model.RecallNext();
                    CommandBox.CaretIndex = CommandBox.Text.Length;
                    e.Handled = true;
                    break;
            }
        }

        /// <summary>What is typed changed: the AutoComplete list is asked for once the delay of Input Settings has gone by with no other key.</summary>
        private void OnModelPropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (_model == null)
            {
                return;
            }

            FollowPalettes(e.PropertyName);

            if (
                e.PropertyName == nameof(MainViewModel.IsCommandLineShown)
                || e.PropertyName == nameof(MainViewModel.Settings)
            )
            {
                ArrangeCommandLine();
            }

            if (e.PropertyName == nameof(MainViewModel.IsSuggestionListAtCommandLine))
            {
                PlaceSuggestionList();
            }

            switch (e.PropertyName)
            {
                case nameof(MainViewModel.IsDynamicInputShown):
                case nameof(MainViewModel.IsDynamicInputPolar):
                case nameof(MainViewModel.IsDynamicInputDimensional):
                case nameof(MainViewModel.IsSuggestionListAtCursor):
                case nameof(MainViewModel.IsDynamicInputMenuOpen):
                    // The box opened, or the list or the menu under it: placed again once laid out, so that it stays on the canvas.
                    Dispatcher.BeginInvoke(
                        new Action(() =>
                        {
                            DynamicInputLayer.UpdateLayout();
                            bool frozen =
                                _model != null && (_model.IsSuggestionListAtCursor || _model.IsDynamicInputMenuOpen);

                            if (frozen && Canvas.GetLeft(DynamicInputBox) is double left && !double.IsNaN(left))
                            {
                                KeepOnCanvas();
                            }
                            else
                            {
                                PlaceDynamicInput(_dynamicAt.X, _dynamicAt.Y);
                            }
                        }),
                        System.Windows.Threading.DispatcherPriority.Loaded
                    );
                    return;
                case nameof(MainViewModel.Document):
                    // A drawing made, opened or switched to (or the last one closed): the canvas takes the keyboard when it can.
                    QueueCanvasFocus(true);
                    return;
                case nameof(MainViewModel.AreSpaceTabsAbove):
                    SyncSpaceTabsPlacement();
                    return;
                case nameof(MainViewModel.RecentHistory):
                    // Before the first line, the welcome line stands for the history.
                    ShowWelcome();
                    return;
                case nameof(MainViewModel.PromptRuns):
                    UpdatePromptExtraLines();
                    return;
                case nameof(MainViewModel.IsCommandRunning):
                    FollowToolPaletteCommands();
                    break;
                case nameof(MainViewModel.HasDocument):
                    OpenParkedPalettes();
                    ScheduleStatusBarOverflowFit();
                    return;
                case nameof(MainViewModel.IsWorkspaceLabelShown):
                case nameof(MainViewModel.WorkspaceLabelText):
                case nameof(MainViewModel.HasStatusScale):
                case nameof(MainViewModel.IsProgressShown):
                case nameof(MainViewModel.Settings):
                case nameof(MainViewModel.Space):
                case nameof(MainViewModel.AreSpaceTabsShown):
                case nameof(MainViewModel.CanAddLayout):
                    ScheduleStatusBarOverflowFit();
                    return;
                case nameof(MainViewModel.ShowLineWeights):
                    // The drawing shown draws its own LWDISPLAY.
                    if (CanvasView.Options.ShowLineWeights != _model.ShowLineWeights)
                    {
                        CanvasView.Options.ShowLineWeights = _model.ShowLineWeights;

                        if (CanvasView.PixelWidth > 0 && CanvasView.PixelHeight > 0)
                        {
                            CanvasView.RenderNow();
                        }

                        CanvasView.InvalidateVisual();
                    }

                    return;
            }

            if (e.PropertyName != nameof(MainViewModel.CommandText))
            {
                return;
            }

            CanvasView.Typed = _model.CommandText;
            HoldAgain();
            _suggest.Stop();

            if (_model.CommandText.Length > 0 && !_model.IsSuggestionListOpen)
            {
                _suggest.Interval = TimeSpan.FromMilliseconds(_model.Settings.AutoCompleteDelay);
                _suggest.Start();
            }
        }

        /// <summary>The row chosen of the AutoComplete list scrolled into sight after the arrows moved it.</summary>
        private void BringChosenIntoView()
        {
            // Both lists, the command line's and the one under the box of dynamic input, show five rows at a time.
            int index = _model.Suggestions.ToList().FindIndex(s => s.IsSelected);
            SuggestionList.ShowRow(index);
            CursorSuggestionList.ShowRow(index);
        }

        /// <summary>A right click on the command line: its menu, as AutoCAD's (Recent Commands, Input Settings, Copy, Copy History, Paste, Paste To CmdLine, Options…).</summary>
        private void OnCommandLineRightUp(object sender, MouseButtonEventArgs e)
        {
            if (_model != null)
            {
                ShowMenu(CommandRightClickMenu((DependencyObject)e.OriginalSource), CommandInput);
                e.Handled = true;
            }
        }

        /// <summary>The application menu button: the application menu dropped under it, the keyboard in its search box.</summary>
        private void OnAppMenuButton(object sender, RoutedEventArgs e)
        {
            if (_model == null)
            {
                return;
            }

            _model.CloseSuggestions();
            _appMenu = _model.CreateAppMenu(AppName);
            _appMenu.Chosen += OnAppMenuChosen;
            _appMenu.ExitRequested += OnAppMenuExit;
            AppMenu.DataContext = _appMenu;
            AppMenuPopup.IsOpen = true;
            AppMenu.FocusSearch();
        }

        private void OnAppMenuChosen(object sender, EventArgs e) => AppMenuPopup.IsOpen = false;

        // The arrow beside Help on the title bar drops its menu; an item closes it.
        private void OnHelpMenuButton(object sender, RoutedEventArgs e) => HelpMenuPopup.IsOpen = !HelpMenuPopup.IsOpen;

        private void OnHelpMenuItem(object sender, RoutedEventArgs e) => HelpMenuPopup.IsOpen = false;

        /// <summary>Takes the content of the Help menu out of its popup, to be drawn alone by a screenshot.</summary>
        /// <returns>The menu.</returns>
        internal FrameworkElement TakeHelpMenu()
        {
            var menu = (FrameworkElement)HelpMenuPopup.Child;
            HelpMenuPopup.Child = null;
            return menu;
        }

        private void OnAppMenuExit(object sender, EventArgs e) => CloseWindowOnceSaved();

        private void OnAppMenuClosed(object sender, EventArgs e)
        {
            if (_appMenu != null)
            {
                _appMenu.Chosen -= OnAppMenuChosen;
                _appMenu.ExitRequested -= OnAppMenuExit;
                _appMenu = null;
            }

            AppMenu.DataContext = null;
            QueueCanvasFocus(false);
        }

        /// <summary>
        /// The warning of SECURELOAD 1, shown over the window on the window's thread: a load asked for from another thread (a
        /// Python script's) waits here for the answer.
        /// </summary>
        private CadLoadAnswer AskLoadSecurity(string path) =>
            Dispatcher.CheckAccess()
                ? LoadSecurityWindow.Ask(Window.GetWindow(this), path)
                : Dispatcher.Invoke(() => LoadSecurityWindow.Ask(Window.GetWindow(this), path));

        /// <summary>Import Text's Select File: a .txt or .rtf file of the user's choosing; null where none is picked.</summary>
        private string AskImportTextFile()
        {
            var dialog = new OpenFileDialog
            {
                Title = CadUiLanguage.Show(CadTexts.Get("ui.workspace.title.select-file")),
                CheckFileExists = true,
                Filter = CadUiLanguage.Show(CadTexts.Get("ui.workspace.text-files-txt-rtf-txt-rtf")),
            };
            return dialog.ShowDialog(Window.GetWindow(this)) == true ? dialog.FileName : null;
        }

        /// <summary>A menu of the Text Editor tab: Symbol, Justification, Line Spacing, Case, Clear; the editor keeps the keyboard.</summary>
        private void OnEditorMenu(object sender, RoutedEventArgs e)
        {
            var button = (Button)sender;

            if (button.DataContext is TextEditorViewModel editor)
            {
                ShowMenu(editor.Menu(button.CommandParameter as string ?? button.Tag as string), button);
            }
        }

        /// <summary>A box of the Text Editor tab (height, oblique, tracking, width) after Enter set its value or Esc put it back (<see cref="CommitOnEnter"/>): the keyboard goes back to the words.</summary>
        private void OnEditorBoxFinished(object sender, RoutedEventArgs e) => MTextEditorBox.Focus();

        // What leaves the edit box, by Copy, Cut or a drag, is the text's own code.
        private void OnInPlaceCopying(object sender, DataObjectCopyingEventArgs e)
        {
            if (_inPlaceDots && e.DataObject.GetData(DataFormats.UnicodeText) is string words)
            {
                words = words.Replace('\u2219', '\u00B7');
                e.DataObject.SetData(DataFormats.UnicodeText, words);
                e.DataObject.SetData(DataFormats.Text, words);
            }
        }

        /// <summary>The edit box of a single-line text: Enter ends the edit with its words, Esc cancels it, as AutoCAD 2021's TEXTEDIT.</summary>
        private void OnInPlaceKey(object sender, KeyEventArgs e)
        {
            if (_model == null)
            {
                return;
            }

            if (e.Key == Key.Insert && Modifiers == ModifierKeys.None)
            {
                _inPlaceOvertype = !_inPlaceOvertype;
            }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                _model.CommitInPlace(InPlaceWords);
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                _model.CancelInPlace();
            }
            else if (e.Key == Key.F && (Modifiers & ModifierKeys.Control) != 0 && _model.ShowField != null)
            {
                // Insert Field: the field's code goes in the box at the caret, as the words of a TEXT hold it while it is edited.
                e.Handled = true;
                try
                {
                    CadFieldRequest request = _model.NewFieldRequest();
                    _model.AskFieldInEditor(request, code =>
                    {
                        int at = InPlaceTextBox.SelectionStart;
                        InPlaceTextBox.SelectedText = code;
                        InPlaceTextBox.CaretIndex = at + code.Length;
                    });
                }
                finally
                {
                    InPlaceTextBox.Focus();
                }
            }
        }

        // Whether the edit box shows U+00B7 as the U+2219 its font has in its place, and reads it back.
        private bool _inPlaceDots;

        /// <summary>The words of the edit box as the text keeps them.</summary>
        private string InPlaceWords =>
            _inPlaceDots ? InPlaceTextBox.Text.Replace('\u2219', '\u00B7') : InPlaceTextBox.Text;

        // Whether Insert has set the edit box to overtype: the box keeps that to itself, and the box is the same one for
        // every text.
        private bool _inPlaceOvertype;

        // The U+2219 the font has goes in where U+00B7 is typed or pasted in the edit box of a TCVN font, before the letter
        // is in the box: the box's words are not rewritten, so its undo and caret are as for any letter.
        private void OnInPlaceTyped(object sender, TextCompositionEventArgs e)
        {
            if (!_inPlaceDots || e.Text.IndexOf('\u00B7') < 0)
            {
                return;
            }

            e.Handled = true;
            int start = InPlaceTextBox.SelectionStart;
            string words = e.Text.Replace('\u00B7', '\u2219');

            if (_inPlaceOvertype && InPlaceTextBox.SelectionLength == 0 && start < InPlaceTextBox.Text.Length)
            {
                InPlaceTextBox.Select(start, 1);
            }

            InPlaceTextBox.SelectedText = words;
            InPlaceTextBox.Select(start + words.Length, 0);
        }

        private void OnInPlacePasting(object sender, DataObjectPastingEventArgs e)
        {
            if (
                _inPlaceDots
                && e.DataObject.GetData(DataFormats.UnicodeText) is string words
                && words.IndexOf('\u00B7') >= 0
            )
            {
                e.DataObject = new DataObject(DataFormats.UnicodeText, words.Replace('\u00B7', '\u2219'));
                e.FormatToApply = DataFormats.UnicodeText;
            }
        }

        /// <summary>The edit box losing the keyboard to another part of the window ends the edit with its words, as a click outside it does.</summary>
        private void OnInPlaceLostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (
                _model != null
                && _model.IsTextEditShown
                && InPlaceTextBox.IsVisible
                && !_model.IsFieldDialogShown
                && !_model.IsPickingFieldObject
                && !InPlaceTextBox.IsKeyboardFocusWithin
                && e.NewFocus is UIElement
            )
            {
                _model.CommitInPlace(InPlaceWords);
            }
        }

        /// <summary>A click on the canvas while a text is edited in place ends the edit with its words, as in AutoCAD; it picks nothing.</summary>
        private void OnCanvasDownWhileEditing(object sender, MouseButtonEventArgs e)
        {
            if (_model == null || e.ChangedButton != MouseButton.Left)
            {
                return;
            }

            // A click on the canvas closes the AutoComplete list and the options menu at the cursor, and goes on as a click.
            if (_model.IsSuggestionListAtCursor)
            {
                _model.CloseSuggestions();
            }

            _model.CloseDynamicInputMenu();

            // The click that names the object of a field asked for in the editor picks it, and the editor stays.
            if (_model.IsPickingFieldObject)
            {
                if (_model.PickFieldObject(CanvasView.ObjectUnder(e)) && _model.IsTextEditShown)
                {
                    InPlaceTextBox.Focus();
                }

                e.Handled = true;
                return;
            }

            if (_model.IsTextEditShown)
            {
                _model.CommitInPlace(InPlaceWords);
                e.Handled = true;
            }
            else if (_model.IsMTextEditorShown)
            {
                _model.CloseTextEditor(true);
                e.Handled = true;
            }
        }

        private void OnInPlaceEditChanged(object sender, EventArgs e) => PlaceInPlace(true);

        /// <summary>The rows of a table whose cell is typed in moved: the table is drawn anew and the editor stands where its cell now is.</summary>
        private void OnTableLiveChanged(object sender, EventArgs e)
        {
            CanvasView.RefreshTableLive();
            PlaceInPlace(false);
        }

        /// <summary>
        /// Puts the editor of the text edited in place over it: the edit box of a single-line text with its baseline on the
        /// text's, as high as the text on the canvas and turned with it, its words all selected; the MTEXT editor's frame with
        /// the MTEXT's attachment point on its own. Hidden when no text is edited.
        /// </summary>
        /// <param name="opened">Whether the edit has just started, so that the editor takes the keyboard and its words.</param>
        private void PlaceInPlace(bool opened)
        {
            CadInPlaceEdit edit = _model?.InPlaceEdit;
            CadView view = CanvasView.View;

            if (edit == null || view == null || CanvasView.ActualWidth <= 0.0 || CanvasView.PixelWidth <= 0)
            {
                InPlaceTextBox.Visibility = Visibility.Collapsed;
                MTextEditorBox.Visibility = Visibility.Collapsed;

                if (MTextEditorBox.Model != null)
                {
                    MTextEditorBox.Model = null;
                }

                if (MTextEditorBox.Document != null)
                {
                    MTextEditorBox.Document = null;
                }

                if (opened && (InPlaceTextBox.IsKeyboardFocusWithin || MTextEditorBox.IsKeyboardFocused))
                {
                    CanvasView.Focus();
                }

                return;
            }

            double scale = CanvasView.PixelWidth / CanvasView.ActualWidth;
            double unit = view.PixelsPerUnit / scale;
            // A cell of a table typed in stands where its row has grown to: the point its text is attached at moves with it.
            GeoVector2 moved = edit.TableLive?.Shift(edit.Attachment) ?? new GeoVector2(0.0, 0.0);
            view.DrawingToPixel(edit.Location.X + moved.X, edit.Location.Y + moved.Y, out double px, out double py);
            double x = px / scale;
            double y = py / scale;
            double degrees = -edit.Rotation * 180.0 / Math.PI;

            if (edit.Kind == CadInPlaceKind.Text)
            {
                MTextEditorBox.Visibility = Visibility.Collapsed;
                MTextEditorBox.Model = null;
                MTextEditorBox.Document = null;
                string trueType = _model.TrueTypeFamilyOf(edit.StyleName);
                string family = trueType ?? "Arial";
                // The canvas's size for the style's font; an SHX style, typed in Arial, keeps a height over 0.72.
                double em =
                    trueType == null ? CadTextInk.UnreadEmPerHeight : CadTextInk.EmPerHeight(trueType, false, false);
                double size = Math.Max(8.0, edit.Height * unit * em);
                int rgb = _model.DrawnRgbOf(edit.Handle);
                rgb = ((rgb >> 16) & 0xFF) + ((rgb >> 8) & 0xFF) + (rgb & 0xFF) < 60 ? 0xFFFFFF : rgb;
                InPlaceTextBox.FontFamily = CadMTextEditBox.FontFamilyOf(family);
                InPlaceTextBox.FontSize = size;
                InPlaceTextBox.Foreground = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)
                );
                InPlaceTextBox.MinWidth = Math.Max(40.0, size * 3.0);

                // The box's baseline on the text's: the font's ascent and the box's padding and border above it.
                double ascent = size * InPlaceTextBox.FontFamily.Baseline;
                double left = x - 5.0;
                double top = y - ascent - 1.0;
                Canvas.SetLeft(InPlaceTextBox, left);
                Canvas.SetTop(InPlaceTextBox, top);
                InPlaceTextBox.RenderTransform = new System.Windows.Media.RotateTransform(degrees, 5.0, y - top);
                InPlaceTextBox.Visibility = Visibility.Visible;

                if (opened)
                {
                    // A text that holds U+2219 itself is left as it is: U+00B7 could not be told from it.
                    _inPlaceDots =
                        (edit.Value ?? string.Empty).IndexOf('\u2219') < 0
                        && CadMTextEditBox.DotsByBullet(
                            new System.Windows.Media.Typeface(
                                InPlaceTextBox.FontFamily,
                                FontStyles.Normal,
                                FontWeights.Normal,
                                FontStretches.Normal
                            )
                        );
                    InPlaceTextBox.PreviewTextInput -= OnInPlaceTyped;
                    InPlaceTextBox.PreviewTextInput += OnInPlaceTyped;
                    DataObject.RemovePastingHandler(InPlaceTextBox, OnInPlacePasting);
                    DataObject.AddPastingHandler(InPlaceTextBox, OnInPlacePasting);
                    DataObject.RemoveCopyingHandler(InPlaceTextBox, OnInPlaceCopying);
                    DataObject.AddCopyingHandler(InPlaceTextBox, OnInPlaceCopying);
                    InPlaceTextBox.Text = _inPlaceDots ? edit.Value?.Replace('\u00B7', '\u2219') : edit.Value;
                    InPlaceTextBox.UpdateLayout();
                    InPlaceTextBox.Focus();
                    InPlaceTextBox.SelectAll();
                }

                return;
            }

            InPlaceTextBox.Visibility = Visibility.Collapsed;

            MTextEditorBox.Document = _model.Document;

            if (MTextEditorBox.Model != _model.TextEditor)
            {
                MTextEditorBox.Model = _model.TextEditor;
            }

            MTextEditorBox.PixelsPerUnit = unit;
            MTextEditorBox.DefaultRgb = edit.Handle != null ? _model.DrawnRgbOf(edit.Handle) : _model.LayerRgbOf(null);
            MTextEditorBox.LayerRgb = _model.LayerRgbOf(edit.Handle);
            MTextEditorBox.Visibility = Visibility.Visible;
            MTextEditorBox.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Point anchor = MTextEditorBox.Anchor;
            Canvas.SetLeft(MTextEditorBox, x - anchor.X);
            Canvas.SetTop(MTextEditorBox, y - anchor.Y);
            MTextEditorBox.RenderTransform = new System.Windows.Media.RotateTransform(degrees, anchor.X, anchor.Y);

            if (opened)
            {
                MTextEditorBox.Focus();
                Keyboard.Focus(MTextEditorBox);
            }
        }

        /// <summary>Select Objects and Quick Select beside the selection box of Properties: the command named by the button's Tag is started.</summary>
        private void OnPaletteCommand(object sender, RoutedEventArgs e) =>
            (DataContext as MainViewModel)?.StartCommand((sender as FrameworkElement)?.Tag as string);

        /// <summary>A value of Properties: Enter commits it, Esc puts the old one back.</summary>
        private void OnValueKeyDown(object sender, KeyEventArgs e)
        {
            var editor = (TextBox)sender;

            if (e.Key == Key.Enter)
            {
                editor.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
                editor.SelectAll();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                editor.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
                CanvasView.Focus();
                e.Handled = true;
            }
        }
    }
}
