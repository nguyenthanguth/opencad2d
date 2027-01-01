using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The logic of the Layer manager: the layer table of a drawing with its on, frozen and locked flags, colour, linetype and
    /// weight, each change made through <see cref="CadLayerEditor"/> as one undo step and refused as AutoCAD refuses it (the
    /// current layer cannot be frozen), the refusal said on the command line. It reads the table again whenever the drawing's
    /// tables change, an undo among them.
    /// </summary>
    public sealed partial class LayerManagerViewModel : ObservableObject, IDisposable
    {
        /// <summary>The colour names of AutoCAD's indices 1 to 7, which the colour cell offers.</summary>
        public static readonly IReadOnlyList<string> ColorNames = new[]
        {
            CadTexts.Get("ui.layer-manager.red"),
            CadTexts.Get("ui.layer-manager.yellow"),
            CadTexts.Get("ui.layer-manager.green"),
            CadTexts.Get("ui.layer-manager.cyan"),
            CadTexts.Get("ui.layer-manager.blue"),
            CadTexts.Get("ui.layer-manager.magenta"),
            CadTexts.Get("ui.layer-manager.white"),
        };

        /// <summary>The weights the weight cell offers: Default and AutoCAD's widths in millimetres.</summary>
        public static readonly IReadOnlyList<string> WeightNames = new[]
        {
            CadTexts.Get("ui.layer-manager.default"),
            "0.00",
            "0.05",
            "0.09",
            "0.13",
            "0.15",
            "0.18",
            "0.20",
            "0.25",
            "0.30",
            "0.35",
            "0.40",
            "0.50",
            "0.53",
            "0.60",
            "0.70",
            "0.80",
            "0.90",
            "1.00",
            "1.06",
            "1.20",
            "1.40",
            "1.58",
            "2.00",
            "2.11",
        };

        private readonly Action<string> _say;
        private readonly CadCommandSession _session;
        private readonly DelegateCommand _newLayer;
        private readonly DelegateCommand _setCurrent;
        private readonly DelegateCommand _delete;
        private readonly DelegateCommand _rename;
        private readonly DelegateCommand _layerStates;
        private string _searchText = string.Empty;
        private string _sortColumn = CadTexts.Get("ui.layer-manager.name");
        private bool _sortDescending;
        private bool _isFilterTreeExpanded = true;
        private bool _lastEditable = true;
        private string _lastRunningCommand = string.Empty;
        private string _shownCurrent;
        private LayerRowViewModel _selected;
        private string _summary = string.Empty;
        private bool _disposed;

        /// <summary>Makes the Layer manager of a document.</summary>
        /// <param name="document">The document.</param>
        /// <param name="say">Writes a line on the command line, as a refusal; null for none.</param>
        public LayerManagerViewModel(CadDocument document, Action<string> say = null)
            : this(document, say, null) { }

        /// <summary>Makes the Layer manager of a document, tracking a command session so edits pause while a command runs.</summary>
        /// <param name="document">The document.</param>
        /// <param name="say">Writes a line on the command line, as a refusal; null for none.</param>
        /// <param name="session">The command session to watch for running commands; null for none.</param>
        public LayerManagerViewModel(CadDocument document, Action<string> say, CadCommandSession session)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            _say = say ?? (_ => { });
            _session = session;
            _lastEditable = IsEditable;
            _lastRunningCommand = RunningCommand;
            _newLayer = new DelegateCommand(_ => NewLayer());
            NewLayerCommand = _newLayer;
            _setCurrent = new DelegateCommand(_ => SetCurrent(), _ => _selected != null && !_selected.IsCurrent);
            SetCurrentCommand = _setCurrent;
            _delete = new DelegateCommand(_ => Delete(), _ => IsEditable && _selected != null);
            DeleteCommand = _delete;
            _rename = new DelegateCommand(_ => BeginRename(), _ => IsEditable && CanRename(_selected));
            RenameCommand = _rename;
            _layerStates = new DelegateCommand(_ => OpenLayerStates?.Invoke(), _ => IsEditable);
            LayerStatesCommand = _layerStates;
            SortCommand = new DelegateCommand(p => SortBy(p as string));
            ToggleFilterTreeCommand = new DelegateCommand(_ => IsFilterTreeExpanded = !IsFilterTreeExpanded);
            Document.Changed += OnChanged;
            Document.ActiveViewportChanged += OnActiveViewportChanged;
            Document.LayerFilterChanged += OnLayerFilterChanged;

            if (_session != null)
            {
                _session.PromptChanged += OnSessionPromptChanged;
            }

            Refresh();
        }

        /// <summary>Gets the document.</summary>
        public CadDocument Document { get; }

        /// <summary>Gets the title of the dialog: "Layer manager · plan.dxf", and in a layout " · Layout1, viewport 2 1:20 current" after it.</summary>
        public string Title => CadTexts.Format("ui.layer-manager.title.layer-manager", Document.Title, ViewportTitle());

        /// <summary>Gets the header line above the toolbar: "Current layer: WALLS · plan-level2.dxf".</summary>
        public string CurrentLayerLabel =>
            CadTexts.Format("ui.layer-manager.current-layer", (Document.Database.Clayer ?? "0"), Document.Title);

        /// <summary>
        /// Gets whether Delete, Rename, the layer states and the filters are allowed: false while a command is running on the
        /// watched session. The settings of layers (on, freeze, lock, colour, linetype, lineweight, transparency, plot, the
        /// viewport overrides), New layer and Set current change at any time, as AutoCAD's palette lets them while a command runs.
        /// </summary>
        public bool IsEditable => _session == null || !_session.IsRunning;

        /// <summary>Gets the name of the running command while Delete, Rename and the layer states are paused; empty when idle.</summary>
        public string RunningCommand =>
            _session != null && _session.IsRunning ? (_session.Current?.Name ?? string.Empty) : string.Empty;

        /// <summary>Gets the notice shown in the yellow strip while a command runs and Delete, Rename and the layer states wait; empty when idle.</summary>
        public string RunningCommandBanner =>
            IsEditable ? string.Empty
            : RunningCommand.Length > 0
                ? CadTexts.Format("ui.layer-manager.is-running-layers-can-be-changed", RunningCommand)
            : CadTexts.Get("ui.layer-manager.a-command-is-running-layers-can");

        /// <summary>Gets or sets the column the rows are sorted by (Name by default).</summary>
        public string SortColumn
        {
            get => _sortColumn;
            set
            {
                string next = string.IsNullOrWhiteSpace(value) ? CadTexts.Get("ui.layer-manager.name") : value.Trim();

                if (Set(ref _sortColumn, next))
                {
                    Refresh();
                }
            }
        }

        /// <summary>Gets or sets whether the current sort column runs in descending order.</summary>
        public bool SortDescending
        {
            get => _sortDescending;
            set
            {
                if (Set(ref _sortDescending, value))
                {
                    Refresh();
                }
            }
        }

        /// <summary>Gets or sets whether the filter tree sidebar is expanded (false when folded behind »).</summary>
        public bool IsFilterTreeExpanded
        {
            get => _isFilterTreeExpanded;
            set => Set(ref _isFilterTreeExpanded, value);
        }

        /// <summary>Gets the command that sorts rows by a column header name, toggling direction when already sorted by it.</summary>
        public ICommand SortCommand { get; }

        /// <summary>Gets the command that folds or unfolds the filter tree sidebar.</summary>
        public ICommand ToggleFilterTreeCommand { get; }

        /// <summary>Gets the command that opens the Layer States Manager (LAYERSTATE).</summary>
        public ICommand LayerStatesCommand { get; }

        /// <summary>Gets or sets what opens the Layer States Manager when the Layer states toolbar button is pressed.</summary>
        public Action OpenLayerStates { get; set; }

        /// <summary>Sorts the rows by the named column, reversing direction if already sorted by that column.</summary>
        /// <param name="column">The column name, as Name, On, Frz, Lock, Colour, Linetype, Weight, Transparency, Plot Style, Plot or Description.</param>
        public void SortBy(string column)
        {
            if (string.IsNullOrWhiteSpace(column))
            {
                return;
            }

            string trimmed = column.Trim();

            if (string.Equals(_sortColumn, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                _sortDescending = !_sortDescending;
                Raise(nameof(SortDescending));
            }
            else
            {
                _sortColumn = trimmed;
                _sortDescending = false;
                Raise(nameof(SortColumn));
                Raise(nameof(SortDescending));
            }

            Refresh();
        }

        /// <summary>Gets the rows of the layers whose name holds the search text, by name.</summary>
        public ObservableCollection<LayerRowViewModel> Rows { get; } = new ObservableCollection<LayerRowViewModel>();

        /// <summary>Gets or sets the text the rows are filtered by.</summary>
        public string SearchText
        {
            get => _searchText;
            set
            {
                if (Set(ref _searchText, value ?? string.Empty))
                {
                    Refresh();
                }
            }
        }

        /// <summary>Gets or sets the row chosen, which Set current acts on.</summary>
        public LayerRowViewModel SelectedRow
        {
            get => _selected;
            set
            {
                if (Set(ref _selected, value))
                {
                    _setCurrent.RaiseCanExecuteChanged();
                    _delete.RaiseCanExecuteChanged();
                    _rename.RaiseCanExecuteChanged();
                }
            }
        }

        /// <summary>Gets the linetypes of the drawing, which the linetype cell offers.</summary>
        public IReadOnlyList<string> LinetypeNames { get; private set; } = Array.Empty<string>();

        /// <summary>Gets the line under the table: "8 layers · 1 frozen · 1 locked".</summary>
        public string Summary
        {
            get => _summary;
            private set => Set(ref _summary, value);
        }

        /// <summary>Gets the command that adds a layer named Layer1, Layer2 and on, as AutoCAD's New layer.</summary>
        public ICommand NewLayerCommand { get; }

        /// <summary>Gets the command that makes the chosen layer current.</summary>
        public ICommand SetCurrentCommand { get; }

        /// <summary>Gets the command that deletes the chosen layer; one in use, the current layer, 0 and Defpoints are refused.</summary>
        public ICommand DeleteCommand { get; }

        /// <summary>
        /// Gets or sets what shows AutoCAD's Select Color dialog for a row's colour cell, as the window shows
        /// <see cref="SelectColorWindow"/>: given the dialog's logic, it says whether OK was pressed. Null for none, when the
        /// cell does nothing.
        /// </summary>
        public Func<SelectColorViewModel, bool> PickColor { get; set; }

        /// <summary>
        /// Gets or sets what shows AutoCAD's Select Linetype dialog for a row's linetype cell, as the window shows
        /// <see cref="SelectLinetypeWindow"/>: given the dialog's logic, it says whether OK was pressed. Null for none, when the
        /// cell does nothing.
        /// </summary>
        public Func<SelectLinetypeViewModel, bool> PickLinetype { get; set; }

        /// <summary>Adds a layer named Layer1, or the first LayerN the drawing has not, and chooses it.</summary>
        /// <returns>The name added, or null where it was refused.</returns>
        public string NewLayer()
        {
            int n = 1;

            while (Document.Database.LayerTable.Has("Layer" + n.ToString(CultureInfo.InvariantCulture)))
            {
                n++;
            }

            string name = "Layer" + n.ToString(CultureInfo.InvariantCulture);

            if (!RunLayerEdit(() => CadLayerEditor.Add(Document, name)))
            {
                return null;
            }

            SelectedRow = Rows.FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase));
            return name;
        }

        /// <summary>
        /// Deletes the chosen layer, as AutoCAD deletes one nothing uses; with several rows chosen, every one of them that can be
        /// deleted, as one undo step, each one that cannot said on the command line with its reason.
        /// </summary>
        /// <returns>Whether every layer was deleted; why not is said on the command line.</returns>
        public bool Delete() =>
            IsEditable && _selected != null && Each(_selected, name => CadLayerEditor.Delete(Document, name));

        /// <summary>
        /// Makes a change of a row's layer as AutoCAD's Layer Properties Manager does: of every layer chosen where the row is among
        /// them, as one undo step, else of the layer of the row alone. Changed one by one, each refusal is said on the command
        /// line and the others are made; changed in one edit (<paramref name="changeAll"/>), a refusal leaves every layer as it
        /// was, except that freezing the current layer is refused alone and the others are frozen.
        /// </summary>
        /// <param name="row">The row clicked or edited.</param>
        /// <param name="change">What changes one layer, given its name.</param>
        /// <param name="changeAll">What changes all the layers chosen in one edit, given their names, so that the window is told once; null to change each by <paramref name="change"/>.</param>
        /// <param name="leftOut">The layers left out of the change; null for none. With all of them left out there is no edit, and false.</param>
        /// <returns>Whether every change was made.</returns>
        internal bool Each(
            LayerRowViewModel row,
            Func<string, CadEditResult> change,
            Func<IReadOnlyList<string>, CadEditResult> changeAll = null,
            Predicate<string> leftOut = null
        )
        {
            List<string> names = NamesOf(row);

            if (leftOut != null)
            {
                names.RemoveAll(leftOut);
            }

            if (names.Count < 2)
            {
                return names.Count == 1 && RunLayerEdit(() => change(names[0]));
            }

            bool all = true;
            Document.TellingVariables(() => all = EachInOneStep(names, change, changeAll));
            return all;
        }

        // The change of several layers chosen, as one step.
        private bool EachInOneStep(
            List<string> names,
            Func<string, CadEditResult> change,
            Func<IReadOnlyList<string>, CadEditResult> changeAll
        )
        {
            bool all = true;
            JoinRunningCommand();
            Document.BeginLayerSet();

            try
            {
                Document.BeginGroup("LAYER");

                try
                {
                    if (changeAll != null)
                    {
                        all = Done(changeAll(names));
                    }
                    else
                    {
                        foreach (string name in names)
                        {
                            all &= Done(change(name));
                        }
                    }
                }
                finally
                {
                    Document.EndGroup();
                }
            }
            finally
            {
                Document.EndLayerSet();
            }

            return all;
        }

        /// <summary>The names of the layers a box of a row changes: those of every row chosen where it is one of two or more, else its own.</summary>
        private List<string> NamesOf(LayerRowViewModel row)
        {
            List<string> names = row.IsChosen
                ? Rows.Where(r => r.IsChosen).Select(r => r.Name).ToList()
                : new List<string>();

            return names.Count < 2 ? new List<string> { row.Name } : names;
        }

        /// <summary>
        /// Gets or sets what is asked before the current layer is turned off (Layer - Current Layer Off): true to turn it off,
        /// false to keep it on. Null for none, when it is turned off.
        /// </summary>
        public Func<bool> AskTurnCurrentOff { get; set; }

        /// <summary>Asks about the current layer where it is on and among layers about to be turned off.</summary>
        /// <returns>The current layer's name where it is to be kept on, else null.</returns>
        private string CurrentKeptOn(IEnumerable<string> turningOff)
        {
            string current = Document.Database.Clayer;
            bool asks =
                turningOff.Contains(current, StringComparer.OrdinalIgnoreCase)
                && Document.Database.LayerTable.Any(l =>
                    !l.IsOff && string.Equals(l.Name, current, StringComparison.OrdinalIgnoreCase)
                );

            return !asks || AskTurnCurrentOff == null || AskTurnCurrentOff() ? null : current;
        }

        /// <summary>The On box of a row, and of every row chosen with it; the current layer asked about first.</summary>
        /// <returns>Whether every layer was changed.</returns>
        internal bool SetOn(LayerRowViewModel row, bool on)
        {
            string kept = on ? null : CurrentKeptOn(NamesOf(row));
            // The current layer kept on, and the layers that are so already: an edit of those alone is an empty undo step.
            var leftOut = new HashSet<string>(
                Document.Database.LayerTable.Where(l => l.IsOff != on).Select(l => l.Name),
                StringComparer.OrdinalIgnoreCase
            );

            if (kept != null)
            {
                leftOut.Add(kept);
            }

            bool all = Each(
                row,
                name => CadLayerEditor.SetOn(Document, name, on),
                names => CadLayerEditor.SetOn(Document, names, on),
                leftOut.Contains
            );

            return all && kept == null;
        }

        /// <summary>
        /// Freezes or thaws layers in one edit, the current layer left out of it and then asked alone to be frozen, so that its
        /// refusal is said (and the whole edit is not refused) where it is among them.
        /// </summary>
        internal CadEditResult FreezeAll(IReadOnlyList<string> names, bool frozen)
        {
            List<string> current = frozen
                ? names
                    .Where(n => string.Equals(n, Document.Database.Clayer, StringComparison.OrdinalIgnoreCase))
                    .ToList()
                : new List<string>();
            CadEditResult rest = CadLayerEditor.SetFrozen(Document, names.Except(current).ToList(), frozen);

            return current.Count == 0 || !rest.Succeeded ? rest : CadLayerEditor.SetFrozen(Document, current[0], true);
        }

        /// <summary>
        /// Whether an edit of a row's layer has something to do: the layer of the row differs from the value chosen, or the row is
        /// among several chosen and one of the others does, as <see cref="Each"/> makes the change of every layer chosen. A row
        /// already holding the value chosen, in a selection whose other layers do not, still has the others to change.
        /// </summary>
        /// <param name="row">The row clicked or edited.</param>
        /// <param name="differs">Whether a row's layer differs from the value chosen.</param>
        /// <returns>True when a layer is to change.</returns>
        internal bool HasChange(LayerRowViewModel row, Func<LayerRowViewModel, bool> differs) =>
            differs(row) || (row.IsChosen && Rows.Any(r => r.IsChosen && differs(r)));

        /// <summary>Gets the command of Rename Layer and F2: the name cell of the chosen layer opened, greyed for layer 0 and a layer of an xref.</summary>
        public ICommand RenameCommand { get; }

        /// <summary>
        /// Gets or sets how the window shows why a rename is refused, as AutoCAD's Layer manager shows a message: given the
        /// message, "The selected layer cannot be renamed." for layer 0 and a layer of an xref, as AutoCAD 2021's task dialog
        /// "Layer - Rename" says it; null to say it on the command line.
        /// </summary>
        public Action<string> ShowMessage { get; set; }

        /// <summary>Gets whether a layer's name can be edited: not layer 0, not a layer of an xref; Defpoints can, as AutoCAD renames it.</summary>
        /// <param name="row">The row.</param>
        /// <returns>True when it can.</returns>
        public bool CanRename(LayerRowViewModel row) => row != null && row.Name != "0" && !IsXrefLayer(row.Name);

        /// <summary>
        /// Opens the name cell of a layer, as F2, a slow second click on the chosen name, a double click on it or Rename Layer
        /// open it, the whole name chosen. Layer 0 and a layer of an xref are refused at once, the message shown and the cell
        /// left shut: <c>The selected layer cannot be renamed.</c>
        /// </summary>
        /// <param name="row">The row; null for the chosen one.</param>
        /// <returns>Whether the cell was opened.</returns>
        public bool BeginRename(LayerRowViewModel row = null)
        {
            if (!IsEditable)
            {
                return false;
            }

            row = row ?? _selected;

            if (row == null)
            {
                return false;
            }

            if (row.Name == "0" || IsXrefLayer(row.Name))
            {
                Tell(CadQuestionTexts.RenameRefused);
                return false;
            }

            foreach (LayerRowViewModel other in Rows.Where(r => r.IsRenaming && r != row))
            {
                other.IsRenaming = false;
            }

            SelectedRow = row;
            row.EditName = row.Name;
            row.IsRenaming = true;
            return true;
        }

        /// <summary>
        /// Enter or a click elsewhere in a name cell: the layer renamed to the name typed, the spaces around it taken off, one
        /// undo step. A name already used, letters of either case the same, or one a layer name cannot hold is refused in
        /// AutoCAD 2021's words (<c>A layer named "DIM" already exists.</c>, <c>Invalid layer name.</c>), the cell left open
        /// with the name typed; the name the layer has shuts the cell with nothing changed.
        /// </summary>
        /// <param name="row">The row being renamed.</param>
        /// <returns>Whether the cell was shut: the layer renamed, or its name left as it was.</returns>
        public bool CommitRename(LayerRowViewModel row)
        {
            if (!IsEditable || row == null || !row.IsRenaming)
            {
                return false;
            }

            string wanted = (row.EditName ?? string.Empty).Trim();
            string old = row.Name;
            CadEditResult result;
            Document.BeginLayerSet();

            try
            {
                result = CadLayerEditor.Rename(Document, old, wanted);
            }
            finally
            {
                Document.EndLayerSet();
            }

            if (!result.Succeeded)
            {
                Tell(result.Message);
                return false;
            }

            row.IsRenaming = false;
            Refresh();
            SelectedRow = Rows.FirstOrDefault(r => string.Equals(r.Name, wanted, StringComparison.Ordinal))
                ?? SelectedRow;
            return true;
        }

        /// <summary>Esc in a name cell: the cell shut, the old name kept.</summary>
        /// <param name="row">The row being renamed.</param>
        public void CancelRename(LayerRowViewModel row)
        {
            if (row != null)
            {
                row.IsRenaming = false;
                row.EditName = row.Name;
            }
        }

        /// <summary>Makes the chosen layer current.</summary>
        public void SetCurrent()
        {
            if (_selected != null)
            {
                RunLayerEdit(() => CadLayerEditor.SetCurrent(Document, _selected.Name));
            }
        }

        /// <summary>Stops following the document's changes, as the dialog does when it closes.</summary>
        public void Dispose()
        {
            Document.Changed -= OnChanged;
            Document.ActiveViewportChanged -= OnActiveViewportChanged;
            Document.LayerFilterChanged -= OnLayerFilterChanged;

            if (_session != null)
            {
                _session.PromptChanged -= OnSessionPromptChanged;
            }

            if (!_disposed)
            {
                _disposed = true;

                // The filter chosen is kept in the drawing as the current one, as AutoCAD keeps it, one undo step where it changed.
                Document.KeepLayerFilter();
            }
        }

        /// <summary>Carries over the user's filter name (when the new drawing has it), sort state, Name column width and tree state.</summary>
        internal void ApplyCarriedState(
            IReadOnlyList<string> filterPath,
            string sortColumn,
            bool sortDescending,
            double nameWidth,
            bool isFilterTreeExpanded
        )
        {
            NameWidth = nameWidth;
            _sortColumn = string.IsNullOrWhiteSpace(sortColumn) ? CadTexts.Get("ui.layer-manager.name") : sortColumn;
            _sortDescending = sortDescending;
            _isFilterTreeExpanded = isFilterTreeExpanded;
            Raise(nameof(SortColumn));
            Raise(nameof(SortDescending));
            Raise(nameof(IsFilterTreeExpanded));

            if (filterPath != null && filterPath.Count > 0)
            {
                LayerFilterNodeViewModel match = Find(filterPath);

                if (match != null)
                {
                    SelectedFilter = match;
                    return;
                }
            }

            Refresh();
        }

        /// <summary>Reads the layer table again.</summary>
        public void Refresh()
        {
            string chosen = _selected?.Name;
            var chosenNames = new HashSet<string>(
                Rows.Where(r => r.IsChosen).Select(r => r.Name),
                StringComparer.OrdinalIgnoreCase
            );
            string current = Document.Database.Clayer;
            _shownCurrent = current;
            ReadViewport();
            var layers = Document.Layers.ToList();
            layers.Sort(
                (a, b) =>
                {
                    int order = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                    return order != 0 ? order : string.CompareOrdinal(a.Name, b.Name);
                }
            );
            LinetypeNames = Document
                .Database.LinetypeTable.Select(l => l.Name)
                .Where(n =>
                    !string.Equals(n, "ByLayer", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(n, "ByBlock", StringComparison.OrdinalIgnoreCase)
                )
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ThenBy(n => n, StringComparer.Ordinal)
                .ToList();
            RefreshFilters();
            HashSet<string> shown = CadLayerFilters.Visible(
                Document.Database,
                Document.LayerFilterPath,
                Document.InvertLayerFilter,
                _target
            );
            int total = layers.Count;
            layers = layers.Where(l => shown.Contains(l.Name)).ToList();
            FilterStatus = StatusOf(layers.Count, total);
            Rows.Clear();
            var built = new List<LayerRowViewModel>(layers.Count);

            foreach (CadLayerInfo layer in layers)
            {
                if (_searchText.Length > 0 && layer.Name.IndexOf(_searchText, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                DxfLayerTableRecord record = Document.Database.LayerTable.Has(layer.Name)
                    ? Document.Database.LayerTable[layer.Name]
                    : null;
                int index = record == null ? 7 : Math.Abs(record.ColorIndex);
                DxfLineWeight weight = record == null ? DxfLineWeight.ByLineWeightDefault : record.LineWeight;
                DxfColor color = record == null ? DxfColor.FromColorIndex(DxfColorMethod.ByAci, 7) : record.Color;
                var row = new LayerRowViewModel(
                    this,
                    layer,
                    index,
                    color,
                    weight,
                    string.Equals(layer.Name, current, StringComparison.OrdinalIgnoreCase)
                )
                {
                    IsChosen = chosenNames.Contains(layer.Name),
                };

                if (record != null)
                {
                    row.ReadViewport(record, _target);
                    row.ReadColumns(record, Document.Database);
                }

                built.Add(row);
            }

            built.Sort(CompareRows);

            foreach (LayerRowViewModel row in built)
            {
                Rows.Add(row);
            }

            _selected =
                chosen == null
                    ? null
                    : Rows.FirstOrDefault(r => string.Equals(r.Name, chosen, StringComparison.OrdinalIgnoreCase));
            Raise(nameof(SelectedRow));
            Raise(nameof(CurrentLayerLabel));
            _setCurrent.RaiseCanExecuteChanged();
            _delete.RaiseCanExecuteChanged();
            _rename.RaiseCanExecuteChanged();
            int frozen = layers.Count(l => l.IsFrozen);
            int locked = layers.Count(l => l.IsLocked);
            Summary =
                _target != null
                    ? ViewportSummary(layers.Count)
                    : CadTexts.Plural(
                        "ui.layer-manager.layers-frozen-locked",
                        layers.Count,
                        MainViewModel.Count(layers.Count),
                        MainViewModel.Count(frozen),
                        MainViewModel.Count(locked)
                    );
        }

        /// <summary>The name of a colour index: Red to White for 1 to 7, else "Color 30".</summary>
        /// <param name="index">The index.</param>
        /// <returns>The name.</returns>
        public static string ColorName(int index) =>
            index >= 1 && index <= 7
                ? ColorNames[index - 1]
                : CadTexts.Format("ui.layer-manager.color", index.ToString(CultureInfo.InvariantCulture));

        internal void Say(string line) => _say(line);

        private void Tell(string message)
        {
            if (ShowMessage != null)
            {
                ShowMessage(message);
            }
            else
            {
                _say(message);
            }
        }

        private bool IsXrefLayer(string name) =>
            Document.Database.LayerTable.Has(name) && Document.Database.LayerTable[name].IsDependent;

        /// <summary>Shows Select Color for a row and gives its layer the colour chosen, one undo step; nothing on Cancel.</summary>
        internal void ChooseColor(LayerRowViewModel row)
        {
            var dialog = new SelectColorViewModel(row.Color, false);

            if (PickColor != null && PickColor(dialog) && HasChange(row, r => !dialog.Color.Equals(r.Color)))
            {
                Each(row, name => CadLayerEditor.SetColor(Document, name, dialog.Color));
            }
        }

        /// <summary>Shows Select Linetype for a row and gives its layer the linetype chosen, one undo step; nothing on Cancel. A linetype loaded by its Load... is its own undo step.</summary>
        internal void ChooseLinetype(LayerRowViewModel row)
        {
            var dialog = new SelectLinetypeViewModel(Document, row.Linetype);

            if (
                PickLinetype != null
                && PickLinetype(dialog)
                && HasChange(row, r => !string.Equals(dialog.Linetype, r.Linetype, StringComparison.OrdinalIgnoreCase))
            )
            {
                Each(row, name => CadLayerEditor.SetLinetype(Document, name, dialog.Linetype));
            }
        }

        /// <summary>
        /// Opens the undo step of the command running, so that a change made here joins it as a transparent <c>'LAYER</c> does, as
        /// AutoCAD records it: one U takes the command and the change back. Does nothing where no command runs.
        /// </summary>
        internal void JoinRunningCommand()
        {
            if (_session != null && _session.IsRunning)
            {
                _session.OpenUndoStep();
            }
        }

        /// <summary>Runs one palette edit inside its own LAYERP set so each edit is one LAYERP step without blocking command-line changes.</summary>
        internal bool RunLayerEdit(Func<CadEditResult> edit)
        {
            JoinRunningCommand();
            Document.BeginLayerSet();

            try
            {
                return Done(Document.TellingVariables(edit));
            }
            finally
            {
                Document.EndLayerSet();
            }
        }

        internal bool Done(CadEditResult result)
        {
            if (result.Succeeded)
            {
                return true;
            }

            _say(result.Message);
            return false;
        }

        private int CompareRows(LayerRowViewModel a, LayerRowViewModel b)
        {
            int primary = ComparePrimary(a, b);

            if (primary != 0)
            {
                return _sortDescending ? -primary : primary;
            }

            int byName = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            return byName != 0 ? byName : string.CompareOrdinal(a.Name, b.Name);
        }

        private int ComparePrimary(LayerRowViewModel a, LayerRowViewModel b)
        {
            switch (_sortColumn.ToUpperInvariant())
            {
                case "ON":
                    return a.IsOn.CompareTo(b.IsOn);
                case "FRZ":
                case "FREEZE":
                    return a.IsFrozen.CompareTo(b.IsFrozen);
                case "LOCK":
                    return a.IsLocked.CompareTo(b.IsLocked);
                case "COLOUR":
                case "COLOR":
                    return a.ColorSortKey.CompareTo(b.ColorSortKey);
                case "LINETYPE":
                    return string.Compare(a.Linetype, b.Linetype, StringComparison.OrdinalIgnoreCase);
                case "WEIGHT":
                case "LINEWEIGHT":
                    return string.Compare(a.Weight, b.Weight, StringComparison.OrdinalIgnoreCase);
                case "TRANSPARENCY":
                    return a.TransparencyPercent.CompareTo(b.TransparencyPercent);
                case "PLOT STYLE":
                    return string.Compare(a.PlotStyle, b.PlotStyle, StringComparison.OrdinalIgnoreCase);
                case "PLOT":
                    return a.IsPlotted.CompareTo(b.IsPlotted);
                case "DESCRIPTION":
                    return string.Compare(a.Description, b.Description, StringComparison.OrdinalIgnoreCase);
                default:
                    int byName = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                    return byName != 0 ? byName : string.CompareOrdinal(a.Name, b.Name);
            }
        }

        private void OnSessionPromptChanged(object sender, EventArgs e)
        {
            bool editable = IsEditable;
            string command = RunningCommand;

            if (editable != _lastEditable || !string.Equals(command, _lastRunningCommand, StringComparison.Ordinal))
            {
                _lastEditable = editable;
                _lastRunningCommand = command;
                Raise(nameof(IsEditable));
                Raise(nameof(RunningCommand));
                Raise(nameof(RunningCommandBanner));
                RaiseEditCommands();
            }
        }

        private void RaiseEditCommands()
        {
            DelegateCommand.RaiseCanExecuteChanged(_newLayer, _setCurrent, _delete, _rename, _layerStates);
            RaiseViewportEditCommands();
            UpdateFilterCommands();

            foreach (LayerRowViewModel row in Rows)
            {
                row.RaiseEditCommands();
            }
        }

        private void OnActiveViewportChanged(object sender, EventArgs e) => Refresh();

        private void OnChanged(object sender, CadDocumentChangedEventArgs e)
        {
            // The current layer is a setting, not a change of the table: Set current, CLAYER typed and a program's SetCurrent come
            // with TablesChanged false, and the check mark and the header follow the setting all the same.
            // A viewport's frozen layers are of the viewport, not of the layer table: the VP Freeze column reads them again.
            if (
                e.TablesChanged
                || !string.Equals(_shownCurrent, Document.Database.Clayer, StringComparison.Ordinal)
                || e.Kind == CadChangeKind.Undo
                || e.Kind == CadChangeKind.Redo
                || (HasViewportColumns && e.Handles.Any(h => Document.FindEntity(h) is DxfViewport))
            )
            {
                Refresh();
            }
        }
    }

    /// <summary>One layer of the Layer manager.</summary>
    public sealed partial class LayerRowViewModel : ObservableObject
    {
        private readonly LayerManagerViewModel _owner;
        private readonly CadLayerInfo _layer;
        private readonly int _colorIndex;
        private readonly DxfLineWeight _weight;
        private readonly DelegateCommand _chooseColor;
        private readonly DelegateCommand _chooseLinetype;
        private bool _isRenaming;
        private string _editName = string.Empty;

        internal LayerRowViewModel(
            LayerManagerViewModel owner,
            CadLayerInfo layer,
            int colorIndex,
            DxfColor color,
            DxfLineWeight weight,
            bool isCurrent
        )
        {
            _owner = owner;
            _layer = layer;
            _colorIndex = colorIndex;
            Color = color;
            _weight = weight;
            IsCurrent = isCurrent;
            _chooseColor = new DelegateCommand(_ => _owner.ChooseColor(this));
            _chooseLinetype = new DelegateCommand(_ => _owner.ChooseLinetype(this));
            ChooseColorCommand = _chooseColor;
            ChooseLinetypeCommand = _chooseLinetype;
        }

        internal void RaiseEditCommands()
        {
            DelegateCommand.RaiseCanExecuteChanged(_chooseColor, _chooseLinetype, _chooseVpColor, _chooseVpLinetype);
        }

        /// <summary>Gets the name.</summary>
        public string Name => _layer.Name;

        /// <summary>Gets or sets whether the name cell is open for a new name, as F2 opens it.</summary>
        public bool IsRenaming
        {
            get => _isRenaming;
            set => Set(ref _isRenaming, value);
        }

        /// <summary>Gets or sets the name typed in the open name cell.</summary>
        public string EditName
        {
            get => _editName;
            set => Set(ref _editName, value ?? string.Empty);
        }

        /// <summary>Gets the command of the linetype cell: AutoCAD's Select Linetype dialog, through <see cref="LayerManagerViewModel.PickLinetype"/>.</summary>
        public ICommand ChooseLinetypeCommand { get; }

        /// <summary>Gets whether it is the current layer, marked with a tick.</summary>
        public bool IsCurrent { get; }

        /// <summary>Gets the tick of the current layer, empty for the others.</summary>
        public string CurrentMark => IsCurrent ? "✓" : string.Empty;

        /// <summary>Gets or sets whether the layer is on.</summary>
        public bool IsOn
        {
            get => _layer.IsOn;
            set =>
                Change(_owner.HasChange(this, r => value != r._layer.IsOn) && _owner.SetOn(this, value), nameof(IsOn));
        }

        /// <summary>Gets or sets whether the layer is frozen; the current layer is refused.</summary>
        public bool IsFrozen
        {
            get => _layer.IsFrozen;
            set =>
                Change(
                    _owner.HasChange(this, r => value != r._layer.IsFrozen)
                        && _owner.Each(
                            this,
                            name => CadLayerEditor.SetFrozen(_owner.Document, name, value),
                            names => _owner.FreezeAll(names, value)
                        ),
                    nameof(IsFrozen)
                );
        }

        /// <summary>Gets or sets whether the layer is locked.</summary>
        public bool IsLocked
        {
            get => _layer.IsLocked;
            set =>
                Change(
                    _owner.HasChange(this, r => value != r._layer.IsLocked)
                        && _owner.Each(
                            this,
                            name => CadLayerEditor.SetLocked(_owner.Document, name, value),
                            names => CadLayerEditor.SetLocked(_owner.Document, names, value)
                        ),
                    nameof(IsLocked)
                );
        }

        /// <summary>Gets the colour as 0xRRGGBB, the swatch.</summary>
        public int Rgb => _layer.Rgb;

        /// <summary>Gets the colour of the layer: one of the index, or a true colour.</summary>
        public DxfColor Color { get; }

        /// <summary>Numeric sort key for the Color column: ACI 1..255 first, then true colours by RGB.</summary>
        internal int ColorSortKey => Color.IsByColor ? 256 + (Rgb & 0xFFFFFF) : _colorIndex;

        /// <summary>Gets the command that shows Select Color for the layer, the colour cell clicked, as in AutoCAD's Layer manager.</summary>
        public ICommand ChooseColorCommand { get; }

        /// <summary>Gets or sets the colour by name (Red to White) or by AutoCAD's index (1 to 255); a true colour reads as its red, green and blue, 10,20,30.</summary>
        public string ColorName
        {
            get => Color.IsByColor ? SelectColorViewModel.Text(Color) : LayerManagerViewModel.ColorName(_colorIndex);
            set
            {
                string typed = (value ?? string.Empty).Trim();
                int index = -1;

                for (int i = 0; i < LayerManagerViewModel.ColorNames.Count; i++)
                {
                    if (string.Equals(LayerManagerViewModel.ColorNames[i], typed, StringComparison.OrdinalIgnoreCase))
                    {
                        index = i + 1;
                    }
                }

                if (index < 0)
                {
                    string number = typed.StartsWith("Color ", StringComparison.OrdinalIgnoreCase)
                        ? typed.Substring(6)
                        : typed;

                    if (!int.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out index))
                    {
                        _owner.Done(
                            CadEditResult.Refuse(
                                CadTexts.Format("ui.layer-manager.invalid-colour-give-red-to-white", typed)
                            )
                        );
                        Raise(nameof(ColorName));
                        return;
                    }
                }

                Change(
                    _owner.HasChange(this, r => index != r._colorIndex || r.Color.IsByColor)
                        && _owner.Each(this, name => CadLayerEditor.SetColor(_owner.Document, name, index)),
                    nameof(ColorName)
                );
            }
        }

        /// <summary>Gets the colours the colour cell offers: Red to White, and the layer's own where it is another.</summary>
        public IReadOnlyList<string> ColorOptions
        {
            get
            {
                var options = new List<string>(LayerManagerViewModel.ColorNames);

                if (!options.Contains(ColorName))
                {
                    options.Add(ColorName);
                }

                return options;
            }
        }

        /// <summary>Gets or sets the linetype's name: one of the drawing's linetypes.</summary>
        public string Linetype
        {
            get =>
                _owner.LinetypeNames.FirstOrDefault(n =>
                    string.Equals(n, _layer.Linetype, StringComparison.OrdinalIgnoreCase)
                ) ?? _layer.Linetype;
            set
            {
                string wanted = (value ?? string.Empty).Trim();
                Change(
                    _owner.HasChange(this, r =>
                        !string.Equals(wanted, r._layer.Linetype, StringComparison.OrdinalIgnoreCase)
                    ) && _owner.Each(this, name => CadLayerEditor.SetLinetype(_owner.Document, name, wanted)),
                    nameof(Linetype)
                );
            }
        }

        /// <summary>Gets the linetypes the linetype cell offers: the drawing's, and the layer's own where the drawing lists it not.</summary>
        public IReadOnlyList<string> LinetypeOptions
        {
            get
            {
                var options = new List<string>(_owner.LinetypeNames);

                if (!options.Contains(Linetype, StringComparer.OrdinalIgnoreCase))
                {
                    options.Add(Linetype);
                }

                return options;
            }
        }

        /// <summary>Gets or sets the line weight: Default, or one of AutoCAD's widths in millimetres as 0.35.</summary>
        public string Weight
        {
            get =>
                _weight == DxfLineWeight.ByLineWeightDefault
                    ? CadTexts.Get("ui.layer-manager.default")
                    : ((int)_weight / 100.0).ToString("0.00", CultureInfo.InvariantCulture);
            set
            {
                if (!TryWeight(value, out DxfLineWeight weight))
                {
                    Raise(nameof(Weight));
                    return;
                }

                Change(
                    _owner.HasChange(this, r => weight != r._weight)
                        && _owner.Each(this, name => CadLayerEditor.SetLineWeight(_owner.Document, name, weight)),
                    nameof(Weight)
                );
            }
        }

        /// <summary>Gets the weights the weight cell offers.</summary>
        public IReadOnlyList<string> WeightOptions => LayerManagerViewModel.WeightNames;

        /// <inheritdoc/>
        public override string ToString() => Name;

        /// <summary>Reads a lineweight typed or picked: Default, or one of AutoCAD's widths in millimetres; another is refused on the command line.</summary>
        private bool TryWeight(string value, out DxfLineWeight weight)
        {
            string typed = (value ?? string.Empty).Trim();

            if (string.Equals(typed, "Default", StringComparison.OrdinalIgnoreCase))
            {
                weight = DxfLineWeight.ByLineWeightDefault;
                return true;
            }

            if (
                double.TryParse(
                    typed.Replace("mm", string.Empty).Trim(),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out double mm
                )
                && Enum.IsDefined(typeof(DxfLineWeight), (int)Math.Round(mm * 100.0))
                && mm >= 0.0
            )
            {
                weight = (DxfLineWeight)(int)Math.Round(mm * 100.0);
                return true;
            }

            weight = DxfLineWeight.ByLineWeightDefault;
            _owner.Done(
                CadEditResult.Refuse(CadTexts.Format("ui.layer-manager.invalid-lineweight-give-default-or-one", typed))
            );
            return false;
        }

        /// <summary>After a change made, the manager has read the table again; after one refused, the cell shows the old value.</summary>
        private void Change(bool made, string property)
        {
            if (!made)
            {
                Raise(property);
            }
        }
    }
}
