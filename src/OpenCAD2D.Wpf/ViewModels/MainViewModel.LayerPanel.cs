using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// What Home › Layers needs of the model beyond the layer box's list: the three state glyphs of each layer in the box, a
    /// click on one toggling that state of that layer through <see cref="CadLayerEditor"/> as the Layer manager's cells do
    /// (one undo step, taken back by LAYERP), and the Layer State box of the slide-out, which lists the drawing's layer states,
    /// restores the one picked and opens LAYERSTATE for "New Layer State..." and "Manage Layer States...".
    /// </summary>
    public sealed partial class MainViewModel
    {
        private static string UnsavedLayerState => CadTexts.Get("ui.main.unsaved-layer-state");
        private static string NewLayerState => CadTexts.Get("ui.main.new-layer-state");
        private static string ManageLayerStates => CadTexts.Get("ui.main.manage-layer-states");

        private ICommand _toggleLayerOn;
        private ICommand _toggleLayerFreeze;
        private ICommand _toggleLayerLock;
        private List<CadLayerStateRow> _layerStateRows;
        private bool _layerStatesRaising;
        private LayerManagerViewModel _layerManager;
        private bool _isLayerManagerShown;
        private IReadOnlyList<string> _carriedLayerFilterPath;
        private string _carriedLayerSortColumn = CadTexts.Get("ui.main.name");
        private bool _carriedLayerSortDescending;
        private double _carriedLayerNameWidth = 140.0;
        private bool _carriedLayerFilterTreeExpanded = true;
        private bool _layerManagerAllowDocking = true;
        private bool _layerManagerRememberPosition = true;

        /// <summary>Raised when the Layer Properties Manager palette closes, so a floating host closes too.</summary>
        public event EventHandler LayerManagerClosed;

        /// <summary>Gets the modeless Layer Properties Manager view model for the drawing shown, or null when closed or with no drawing.</summary>
        public LayerManagerViewModel LayerManager
        {
            get => _layerManager;
            private set => Set(ref _layerManager, value);
        }

        /// <summary>Gets whether the Layer Properties Manager palette is open (kept true across the start screen so the next drawing shows it again).</summary>
        public bool IsLayerManagerShown
        {
            get => _isLayerManagerShown;
            private set
            {
                if (Set(ref _isLayerManagerShown, value))
                {
                    Raise(nameof(IsLayerManagerDocked));
                    Raise(nameof(IsLayerManagerFloating));
                }
            }
        }

        /// <summary>Gets whether the Layer Properties Manager palette is currently visible docked beside the canvas.</summary>
        public bool IsLayerManagerDocked =>
            _isLayerManagerShown
            && !IsLayerManagerHidden
            && HasDocument
            && !string.Equals(_settings.LayerManagerDock, "Float", StringComparison.OrdinalIgnoreCase);

        /// <summary>Gets whether the Layer Properties Manager palette is currently visible as a floating window.</summary>
        public bool IsLayerManagerFloating =>
            _isLayerManagerShown
            && !IsLayerManagerHidden
            && HasDocument
            && string.Equals(_settings.LayerManagerDock, "Float", StringComparison.OrdinalIgnoreCase);

        /// <summary>Gets whether HIDEPALETTES has put the Layer Properties Manager, still open, out of sight.</summary>
        internal bool IsLayerManagerHidden { get; private set; }

        /// <summary>
        /// Gets or sets where the floating Layer Properties Manager stood when it was put out of sight, still open, so that it
        /// is shown there again with "Remember position" off too; null once it is shown, closed, docked, floated or placed by
        /// a workspace.
        /// </summary>
        internal CadWindowPlacement LayerManagerHiddenPlace { get; set; }

        private void SetLayerManagerHidden(bool hidden)
        {
            if (IsLayerManagerHidden == hidden)
            {
                return;
            }

            IsLayerManagerHidden = hidden;
            Raise(nameof(IsLayerManagerDocked));
            Raise(nameof(IsLayerManagerFloating));

            // Shown again as from the ribbon: the drawing keeps the keyboard.
            ReshowLayerManager();
        }

        /// <summary>Asks for the Layer Properties Manager again, still open, the drawing keeping the keyboard.</summary>
        internal void ReshowLayerManager()
        {
            if (_isLayerManagerShown && HasDocument)
            {
                LayerManagerOpenedFromRibbon = true;
                LayerManagerRequested?.Invoke(this, EventArgs.Empty);
                LayerManagerOpenedFromRibbon = false;
            }
        }

        /// <summary>Gets or sets whether the Layer Properties Manager palette may dock left or right of the canvas.</summary>
        public bool LayerManagerAllowDocking
        {
            get => _layerManagerAllowDocking;
            set => Set(ref _layerManagerAllowDocking, value);
        }

        /// <summary>Gets or sets whether moving or resizing the floating Layer Properties Manager palette saves its bounds.</summary>
        public bool LayerManagerRememberPosition
        {
            get => _layerManagerRememberPosition;
            set => Set(ref _layerManagerRememberPosition, value);
        }

        /// <summary>Gets whether the current Layer Properties Manager open came from the ribbon or start-up, so focus stays on the canvas.</summary>
        internal bool LayerManagerOpenedFromRibbon { get; private set; }

        /// <summary>Opens the modeless Layer Properties Manager palette for the current drawing, or brings it to front if already open.</summary>
        /// <param name="fromRibbon">True when opened from a ribbon button or start-up so focus stays on the canvas.</param>
        /// <param name="hidden">True to open it out of sight, as HIDEPALETTES has the other palettes.</param>
        internal void OpenLayerManager(bool fromRibbon = false, bool hidden = false)
        {
            if (_current == null)
            {
                return;
            }

            LayerManagerOpenedFromRibbon = fromRibbon;

            if (_layerManager == null || _layerManager.Document != _current.Document)
            {
                RebuildLayerManager();
            }

            IsLayerManagerHidden = hidden;
            IsLayerManagerShown = true;
            Raise(nameof(IsLayerManagerDocked));
            Raise(nameof(IsLayerManagerFloating));

            if (!_settings.LayerManagerOpen)
            {
                PersistSettings(s => s.LayerManagerOpen = true);
            }

            LayerManagerRequested?.Invoke(this, EventArgs.Empty);
            LayerManagerOpenedFromRibbon = false;
        }

        /// <summary>Closes the modeless Layer Properties Manager palette and disposes its view model.</summary>
        public void CloseLayerManager()
        {
            CaptureLayerManagerState();
            DisposeLayerManager();
            IsLayerManagerShown = false;
            IsLayerManagerHidden = false;
            LayerManagerHiddenPlace = null;

            if (_settings.LayerManagerOpen)
            {
                PersistSettings(s => s.LayerManagerOpen = false);
            }

            LayerManagerClosed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Ribbon Layer Properties toggle (AutoCAD's <c>^C^C'_Layer</c>): ends any running command first, then closes the
        /// palette if shown or opens it without taking focus from the canvas.
        /// </summary>
        /// <returns>True when a drawing is open and the toggle ran.</returns>
        internal bool ToggleLayerManagerFromRibbon()
        {
            if (_current == null)
            {
                return false;
            }

            CancelRunningCommand();

            if (_isLayerManagerShown && IsLayerManagerHidden)
            {
                SetLayerManagerHidden(false);
                return true;
            }

            if (_isLayerManagerShown)
            {
                StartCommand("LAYERCLOSE");
            }
            else
            {
                LayerManagerOpenedFromRibbon = true;

                try
                {
                    StartCommand("LAYER");
                }
                finally
                {
                    LayerManagerOpenedFromRibbon = false;
                }
            }

            return true;
        }

        /// <summary>Rebuilds or hides the Layer Properties Manager when the active drawing changes or closes, and reopens it at start-up if saved open.</summary>
        internal void FollowLayerManagerDocument()
        {
            if (_current == null)
            {
                CaptureLayerManagerState();
                DisposeLayerManager();
                Raise(nameof(IsLayerManagerDocked));
                Raise(nameof(IsLayerManagerFloating));
                LayerManagerClosed?.Invoke(this, EventArgs.Empty);
                return;
            }

            if (!_isLayerManagerShown && _settings.LayerManagerOpen)
            {
                OpenLayerManager(fromRibbon: true, hidden: ArePalettesHidden);
                return;
            }

            if (_isLayerManagerShown)
            {
                if (_layerManager == null || _layerManager.Document != _current.Document)
                {
                    RebuildLayerManager();
                }

                Raise(nameof(IsLayerManagerDocked));
                Raise(nameof(IsLayerManagerFloating));
                LayerManagerOpenedFromRibbon = true;
                LayerManagerRequested?.Invoke(this, EventArgs.Empty);
                LayerManagerOpenedFromRibbon = false;
            }
        }

        /// <summary>Switches the Layer Properties Manager palette between Float, Left and Right dock modes and saves the choice.</summary>
        internal void SetLayerManagerDock(string dock, double? width = null, CadWindowPlacement bounds = null)
        {
            bool docked = !string.Equals(dock, "Float", StringComparison.OrdinalIgnoreCase);

            if (docked && !_layerManagerAllowDocking)
            {
                return;
            }

            _carriedLayerFilterTreeExpanded = !docked;
            LayerManagerHiddenPlace = null;

            if (_layerManager != null)
            {
                _layerManager.IsFilterTreeExpanded = !docked;
            }

            ChangeSettings(s =>
            {
                s.LayerManagerDock = dock;

                if (width.HasValue)
                {
                    s.LayerManagerWidth = width.Value;
                }

                if (bounds != null && _layerManagerRememberPosition)
                {
                    s.LayerManagerBounds = bounds;
                }
            });
            Raise(nameof(IsLayerManagerDocked));
            Raise(nameof(IsLayerManagerFloating));

            if (_isLayerManagerShown && HasDocument)
            {
                LayerManagerOpenedFromRibbon = true;
                LayerManagerRequested?.Invoke(this, EventArgs.Empty);
                LayerManagerOpenedFromRibbon = false;
            }
        }

        /// <summary>Saves the floating Layer Properties Manager palette's rectangle when Remember position is ticked.</summary>
        internal void KeepLayerManagerBounds(CadWindowPlacement bounds)
        {
            if (_layerManagerRememberPosition && bounds != null)
            {
                PersistSettings(s => s.LayerManagerBounds = bounds);
            }
        }

        /// <summary>Saves the docked Layer Properties Manager palette's width.</summary>
        internal void KeepLayerManagerWidth(double width) => PersistSettings(s => s.LayerManagerWidth = width);

        /// <summary>Updates a remembered palette setting and saves settings.json without re-applying all canvas options.</summary>
        private void PersistSettings(Action<GlobalSettings> change)
        {
            change(_settings);
            Raise(nameof(Settings));
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }

        private void RebuildLayerManager()
        {
            CaptureLayerManagerState();
            DisposeLayerManager();

            if (_current == null)
            {
                return;
            }

            bool docked = !string.Equals(_settings.LayerManagerDock, "Float", StringComparison.OrdinalIgnoreCase);
            LayerManagerViewModel fresh = CreateLayerManager();

            if (fresh != null)
            {
                fresh.ApplyCarriedState(
                    _carriedLayerFilterPath,
                    _carriedLayerSortColumn,
                    _carriedLayerSortDescending,
                    _carriedLayerNameWidth,
                    docked ? false : _carriedLayerFilterTreeExpanded
                );
            }

            LayerManager = fresh;
        }

        private void CaptureLayerManagerState()
        {
            if (_layerManager == null)
            {
                return;
            }

            _carriedLayerFilterPath = _layerManager.SelectedFilter?.Path;
            _carriedLayerSortColumn = _layerManager.SortColumn;
            _carriedLayerSortDescending = _layerManager.SortDescending;
            _carriedLayerNameWidth = _layerManager.NameWidth;
            _carriedLayerFilterTreeExpanded = _layerManager.IsFilterTreeExpanded;
        }

        private void DisposeLayerManager()
        {
            if (_layerManager != null)
            {
                LayerManagerViewModel old = _layerManager;
                LayerManager = null;
                old.Dispose();
            }
        }

        /// <summary>
        /// Gets the command of the bulb glyph of a layer in the layer box: its parameter is the layer, and it switches the layer
        /// on or off, the current layer too, as AutoCAD's box does.
        /// </summary>
        public ICommand ToggleLayerOnCommand =>
            _toggleLayerOn ??= new DelegateCommand(p =>
            {
                if (
                    p is CadLayerInfo layer
                    && layer.IsOn
                    && string.Equals(layer.Name, _current?.Document.Database.Clayer, StringComparison.OrdinalIgnoreCase)
                    && !TurnsCurrentLayerOff()
                )
                {
                    return;
                }

                ToggleLayer(p, (d, l) => CadLayerEditor.SetOn(d, l.Name, !l.IsOn));
            });

        /// <summary>
        /// Gets or sets how the workspace asks Layer - Current Layer Off when the current layer is turned off: true to turn it
        /// off, false to keep it on, null for the window closed, which keeps it on;
        /// <see cref="LayerCurrentOffViewModel.AlwaysPerform"/> set where Always perform my current choice was ticked. Null for
        /// none, when the layer is turned off.
        /// </summary>
        public Func<LayerCurrentOffViewModel, bool?> AskTurnCurrentLayerOff { get; set; }

        /// <summary>
        /// Whether the current layer is to be turned off: the answer kept (<see cref="GlobalSettings.CurrentLayerOff"/>), else
        /// the one asked, kept and saved where Always perform my current choice was ticked.
        /// </summary>
        internal bool TurnsCurrentLayerOff()
        {
            if (_settings.CurrentLayerOff != "Ask")
            {
                return _settings.CurrentLayerOff == "Yes";
            }

            if (AskTurnCurrentLayerOff == null)
            {
                return true;
            }

            var question = new LayerCurrentOffViewModel();
            bool? off = AskTurnCurrentLayerOff(question);

            if (off.HasValue && question.AlwaysPerform)
            {
                // not translated: the reason a log of the settings gives
                ChangeSettings(s => s.CurrentLayerOff = off.Value ? "Yes" : "No", "Always perform my current choice");
            }

            return off == true;
        }

        /// <summary>
        /// Gets the command of the sun or snowflake glyph of a layer: it freezes the layer or thaws it; freezing the current
        /// layer is refused in the words of the Layer manager, on the command line, and nothing changes.
        /// </summary>
        public ICommand ToggleLayerFreezeCommand =>
            _toggleLayerFreeze ??= new DelegateCommand(p =>
                ToggleLayer(p, (d, l) => CadLayerEditor.SetFrozen(d, l.Name, !l.IsFrozen))
            );

        /// <summary>Gets the command of the padlock glyph of a layer: it locks the layer or unlocks it.</summary>
        public ICommand ToggleLayerLockCommand =>
            _toggleLayerLock ??= new DelegateCommand(p =>
                ToggleLayer(p, (d, l) => CadLayerEditor.SetLocked(d, l.Name, !l.IsLocked))
            );

        /// <summary>
        /// Gets the entries of the Layer State box: "Unsaved Layer State" while no saved state matches the layers, the drawing's
        /// layer states in ordinal order of their names, then "New Layer State..." and "Manage Layer States...".
        /// </summary>
        public IReadOnlyList<string> LayerStateItems
        {
            get
            {
                var items = new List<string>();
                List<CadLayerStateRow> rows = LayerStateRows();

                if (!rows.Any(r => r.SameAsDrawing))
                {
                    items.Add(UnsavedLayerState);
                }

                items.AddRange(rows.Select(r => r.Name));
                items.Add(NewLayerState);
                items.Add(ManageLayerStates);
                return items;
            }
        }

        /// <summary>
        /// Gets or sets the entry of the Layer State box: the state the layers are in (the one restored last where several match),
        /// else "Unsaved Layer State". Setting a state restores it as LAYERSTATE's Restore does, one undo step; the two last
        /// entries start LAYERSTATE. The box goes back to the state the drawing is in after any pick.
        /// </summary>
        public string SelectedLayerState
        {
            get
            {
                if (EntryShown(nameof(SelectedLayerState)) is string entry)
                {
                    return entry;
                }

                List<CadLayerStateRow> rows = LayerStateRows();
                CadLayerStateRow same = rows.FirstOrDefault(r =>
                    r.SameAsDrawing && (r.Mask & CadLayerStates.LastRestored) != 0
                ) ?? rows.FirstOrDefault(r => r.SameAsDrawing);
                return same?.Name ?? UnsavedLayerState;
            }
            set
            {
                if (_current != null && value != null && value != UnsavedLayerState)
                {
                    if (value == NewLayerState || value == ManageLayerStates)
                    {
                        PickBoxEntry(nameof(SelectedLayerState), value, () => StartCommand("LAYERSTATE"));
                        return;
                    }

                    CancelBoxPick(nameof(SelectedLayerState));

                    if (!RefusedWhileOpening("-LAYER"))
                    {
                        StartCommand("-LAYER");
                        Execute("stAte");
                        Execute("Restore"); // not translated: a keyword of the command

                        if (_current != null && _current.Session.IsRunning)
                        {
                            _current.Session.Feed(value);
                        }

                        Execute("");
                        Execute("");
                    }
                }

                // The box shows what it was picked to; the state the drawing is in is put back once the pick is done.
                (System.Windows.Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher).BeginInvoke(
                    new Action(() => Raise(nameof(SelectedLayerState)))
                );
            }
        }

        /// <summary>
        /// The layers or their states changed: the Layer State box reads its list and its selection again, once the commands and
        /// the edits that follow one another have run. Reading them compares every saved layer state with the layers, which took
        /// 180 ms on a drawing of 355 layers with a saved state, so a loop of 100 single-layer edits waited 18 s for it. What is
        /// read in between is read from the layers as they are then.
        /// </summary>
        private void RaiseLayerStates()
        {
            _layerStateRows = null;

            if (_layerStatesRaising)
            {
                return;
            }

            _layerStatesRaising = true;
            (System.Windows.Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher).BeginInvoke(
                DispatcherPriority.Background,
                new Action(() =>
                {
                    _layerStatesRaising = false;
                    Raise(nameof(LayerStateItems));
                    Raise(nameof(SelectedLayerState));
                })
            );
        }

        private List<CadLayerStateRow> LayerStateRows() =>
            _layerStateRows ??=
                _current == null
                    ? new List<CadLayerStateRow>()
                    : CadLayerStates.Rows(_current.Document.Database, false);

        private void ToggleLayer(object parameter, Func<CadDocument, CadLayerInfo, CadEditResult> edit)
        {
            if (_current != null && parameter is CadLayerInfo layer)
            {
                CadEditResult result = edit(_current.Document, layer);

                if (!result.Succeeded)
                {
                    Say(result.Message);
                }
            }
        }
    }
}
