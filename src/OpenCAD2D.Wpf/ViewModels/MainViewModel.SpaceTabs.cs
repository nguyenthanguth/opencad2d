using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Model and layout tab interactions (U9 M1, board UicLayoutTabMenu): right-click menu on layout and Model tabs,
    /// rename in place, multi-tab selection (Select All Layouts, Ctrl+click, Shift+click), Move or Copy dialog,
    /// drag-to-reorder, Activate Previous Layout, Dock above Status Bar, and LAYOUTTAB visibility.
    /// </summary>
    public sealed partial class MainViewModel
    {
        private CadSpace _previousSpace;
        private CadSpace _lastActiveSpace;
        private SpaceTabViewModel _chosenTabAnchor;

        /// <summary>
        /// Gets or sets how the workspace confirms deleting one or more layout tabs (<see cref="CadQuestionWindow.ConfirmDeleteLayouts"/>).
        /// Null proceeds without prompting (for window-free tests that do not supply a handler).
        /// </summary>
        public Func<IReadOnlyList<string>, bool> ConfirmDeleteLayouts { get; set; }

        /// <summary>
        /// Gets or sets how the workspace shows the Move or Copy dialog (<see cref="MoveCopyLayoutWindow.Show"/>).
        /// </summary>
        public Func<MoveCopyLayoutViewModel, bool> ShowMoveCopyLayout { get; set; }

        /// <summary>
        /// Gets or sets whether the Model and layout tabs dock in their own 24-high row above the status bar rather
        /// than inline with it. Persisted in <see cref="GlobalSettings.LayoutTabsAbove"/>.
        /// </summary>
        public bool AreSpaceTabsAbove
        {
            get => _settings.LayoutTabsAbove;
            set
            {
                if (_settings.LayoutTabsAbove == value)
                {
                    return;
                }

                ChangeSettings(s => s.LayoutTabsAbove = value);
                RaiseSpaceTabsLayout();
            }
        }

        /// <summary>Gets whether the Model and layout tabs are shown inline inside the status bar.</summary>
        public bool AreSpaceTabsInline => AreSpaceTabsShown && !AreSpaceTabsAbove;

        /// <summary>Gets whether the docked-above 24-high layout tab row above the status bar is shown.</summary>
        public bool AreSpaceTabsAboveShown => HasDocument && AreSpaceTabsShown && AreSpaceTabsAbove;

        /// <summary>Gets whether Activate Previous Layout has a valid previous space to return to.</summary>
        internal bool CanActivatePreviousLayout =>
            _current != null
            && !IsBlockEditing
            && _previousSpace != null
            && _previousSpace != _current.Document.CurrentSpace
            && _current.Document.Spaces.Contains(_previousSpace);

        /// <summary>Sets <see cref="AreSpaceTabsShown"/> (LAYOUTTAB 0/1, QVLAYOUT/QVLAYOUTCLOSE, Hide/Display) and persists it.</summary>
        internal void SetSpaceTabsShown(bool shown)
        {
            if (_settings.ShowLayoutTabs == shown)
            {
                return;
            }

            ChangeSettings(s => s.ShowLayoutTabs = shown);
            RaiseSpaceTabsLayout();
        }

        /// <summary>Raises all layout-tab visibility and dock-placement properties together.</summary>
        private void RaiseSpaceTabsLayout()
        {
            Raise(nameof(AreSpaceTabsShown));
            Raise(nameof(AreSpaceTabsAbove));
            Raise(nameof(AreSpaceTabsInline));
            Raise(nameof(AreSpaceTabsAboveShown));
        }

        /// <summary>Records the space being left so Activate Previous Layout can return to it.</summary>
        private void TrackPreviousSpace(CadSpace fromSpace, CadSpace toSpace)
        {
            if (fromSpace != null && toSpace != null && fromSpace != toSpace)
            {
                _previousSpace = fromSpace;
            }

            _lastActiveSpace = toSpace;
        }

        /// <summary>Resets tab selection and previous-space tracking when switching or closing documents.</summary>
        private void ResetSpaceTabTracking(CadSpace activeSpace)
        {
            _previousSpace = null;
            _lastActiveSpace = activeSpace;
            _chosenTabAnchor = null;
        }

        /// <summary>
        /// Builds the right-click menu for a Model or layout tab:
        /// layout tabs show New Layout, From Template…, Delete, Rename, Move or Copy…, Select All Layouts,
        /// Activate Previous Layout, Activate Model Tab, Page Setup Manager…, Plot…, Import Layout as Sheet…,
        /// Export Layout to Model… (greyed), Hide Layout and Model tabs, and Dock above Status Bar (or inline),
        /// following AutoCAD 2021's <c>acadres.dll</c> Layouts menu order.
        /// The Model tab omits layout-only items (Delete, Rename, Move or Copy…, Activate Model Tab, Import, Export).
        /// </summary>
        /// <param name="tab">The right-clicked tab.</param>
        /// <returns>The menu items.</returns>
        public IReadOnlyList<CadMenuItemViewModel> SpaceTabMenu(SpaceTabViewModel tab)
        {
            if (tab == null || _current == null)
            {
                return Array.Empty<CadMenuItemViewModel>();
            }

            bool editable = !IsBlockEditing;
            bool hasLayouts = SpaceTabs.Any(t => !t.IsModel);
            string dockHeader = AreSpaceTabsAbove
                ? CadTexts.Get("ui.main.dock-inline-with-status-bar")
                : CadTexts.Get("ui.main.dock-above-status-bar");
            var items = new List<CadMenuItemViewModel>
            {
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.new-layout"),
                    NewLayout,
                    isEnabled: editable,
                    accessKey: 'N'
                ),
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.from-template"),
                    NewLayoutFromTemplate,
                    isEnabled: editable,
                    accessKey: 'T'
                ),
            };

            if (!tab.IsModel)
            {
                items.Add(
                    new CadMenuItemViewModel(
                        CadTexts.Get("ui.main.delete"),
                        () => DeleteLayoutTabs(tab),
                        isEnabled: editable,
                        accessKey: 'D'
                    )
                );
                items.Add(
                    new CadMenuItemViewModel(
                        CadTexts.Get("ui.main.rename"),
                        () => BeginRenameTab(tab),
                        isEnabled: editable,
                        accessKey: 'R'
                    )
                );
                items.Add(
                    new CadMenuItemViewModel(
                        CadTexts.Get("ui.main.move-or-copy"),
                        () => MoveOrCopyLayoutTabs(tab),
                        isEnabled: editable,
                        accessKey: 'M'
                    )
                );
            }

            items.Add(
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.select-all-layouts"),
                    SelectAllLayouts,
                    isEnabled: editable && hasLayouts,
                    accessKey: 'A'
                )
            );
            items.Add(CadMenuItemViewModel.Separator());
            items.Add(
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.activate-previous-layout"),
                    ActivatePreviousLayout,
                    isEnabled: CanActivatePreviousLayout,
                    accessKey: 'L'
                )
            );

            if (!tab.IsModel)
            {
                items.Add(
                    new CadMenuItemViewModel(
                        CadTexts.Get("ui.main.activate-model-tab"),
                        () => SelectSpace(_current.Document.ModelSpace),
                        isEnabled: editable,
                        accessKey: 'c'
                    )
                );
            }

            items.Add(CadMenuItemViewModel.Separator());
            items.Add(
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.page-setup-manager"),
                    () => OpenPageSetupForTab(tab),
                    isEnabled: editable,
                    accessKey: 'g'
                )
            );
            items.Add(
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.plot"),
                    () => PlotForTab(tab),
                    isEnabled: editable,
                    accessKey: 'P'
                )
            );

            if (!tab.IsModel)
            {
                items.Add(CadMenuItemViewModel.Separator());
                bool hasSheetSet = _sheetSetManager != null && _sheetSetManager.HasSet;
                bool canImport = editable && hasSheetSet && !_sheetSetManager.IsLocked;
                string importTip =
                    !hasSheetSet ? CadTexts.Get("ui.main.open-a-sheet-set-in-the-2")
                    : _sheetSetManager.IsLocked ? CadTexts.Get("ui.main.the-current-sheet-set-is-read")
                    : null;
                items.Add(
                    new CadMenuItemViewModel(
                        CadTexts.Get("ui.main.import-layout-as-sheet"),
                        () => ImportLayoutAsSheetForTab(tab),
                        isEnabled: canImport,
                        toolTip: importTip,
                        accessKey: 'I'
                    )
                );
                items.Add(NotBuilt(CadTexts.Get("ui.main.export-layout-to-model"), 'x'));
            }

            items.Add(CadMenuItemViewModel.Separator());
            items.Add(
                new CadMenuItemViewModel(CadTexts.Get("ui.main.hide-layout-and-model-tabs"), () =>
                    SetSpaceTabsShown(false)
                )
            );
            items.Add(new CadMenuItemViewModel(dockHeader, () => AreSpaceTabsAbove = !AreSpaceTabsAbove));
            return items;
        }

        /// <summary>
        /// Builds the right-click menu for the status bar's MODEL/PAPER button: offers "Display Layout and Model Tabs"
        /// (LAYOUTTAB 1) while the layout tabs are hidden, and nothing while they are shown.
        /// </summary>
        /// <returns>The menu items.</returns>
        public IReadOnlyList<CadMenuItemViewModel> SpaceButtonMenu()
        {
            if (_current == null || AreSpaceTabsShown)
            {
                return Array.Empty<CadMenuItemViewModel>();
            }

            return new[]
            {
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.display-layout-and-model-tabs"),
                    () => SetSpaceTabsShown(true),
                    accessKey: 'D'
                ),
            };
        }

        /// <summary>
        /// Handles a left click on a space tab: plain click clears chosen tabs and switches to the tab; Ctrl+click
        /// toggles the layout tab in the chosen set; Shift+click selects a contiguous range of layout tabs. Model is never chosen.
        /// </summary>
        /// <param name="tab">The clicked tab.</param>
        /// <param name="ctrl">Whether Ctrl is held.</param>
        /// <param name="shift">Whether Shift is held.</param>
        public void ClickSpaceTab(SpaceTabViewModel tab, bool ctrl, bool shift)
        {
            if (tab == null || _current == null || tab.IsRenaming)
            {
                return;
            }

            CancelRenamingTabs();

            if (!ctrl && !shift)
            {
                ClearChosenSpaceTabs();
                _chosenTabAnchor = tab.IsModel ? null : tab;
                SelectSpace(tab.Space);
                return;
            }

            if (tab.IsModel)
            {
                return;
            }

            if (shift)
            {
                int clickedIndex = SpaceTabs.IndexOf(tab);

                if (clickedIndex < 0)
                {
                    return;
                }

                SpaceTabViewModel anchor =
                    _chosenTabAnchor != null && !_chosenTabAnchor.IsModel && SpaceTabs.Contains(_chosenTabAnchor)
                        ? _chosenTabAnchor
                        : SpaceTabs.FirstOrDefault(t => t.IsActive && !t.IsModel) ?? tab;
                int anchorIndex = SpaceTabs.IndexOf(anchor);

                if (anchorIndex < 0)
                {
                    anchorIndex = clickedIndex;
                }

                if (!ctrl)
                {
                    ClearChosenSpaceTabs();
                }

                int from = Math.Min(anchorIndex, clickedIndex);
                int to = Math.Max(anchorIndex, clickedIndex);

                for (int i = from; i <= to; i++)
                {
                    if (!SpaceTabs[i].IsModel)
                    {
                        SpaceTabs[i].IsChosen = true;
                    }
                }

                return;
            }

            // Ctrl+click toggles the layout tab; if nothing was chosen yet, include the active layout tab too.
            if (!SpaceTabs.Any(t => t.IsChosen))
            {
                SpaceTabViewModel active = SpaceTabs.FirstOrDefault(t => t.IsActive && !t.IsModel);

                if (active != null && active != tab)
                {
                    active.IsChosen = true;
                }
            }

            tab.IsChosen = !tab.IsChosen;
            _chosenTabAnchor = tab;
        }

        /// <summary>Marks every layout tab (excluding Model) as chosen.</summary>
        public void SelectAllLayouts()
        {
            if (_current == null || IsBlockEditing)
            {
                return;
            }

            CancelRenamingTabs();

            foreach (SpaceTabViewModel tab in SpaceTabs)
            {
                tab.IsChosen = !tab.IsModel;
            }

            _chosenTabAnchor = SpaceTabs.FirstOrDefault(t => t.IsActive && !t.IsModel)
                ?? SpaceTabs.FirstOrDefault(t => !t.IsModel);
        }

        /// <summary>Clears the chosen state of every tab.</summary>
        public void ClearChosenSpaceTabs()
        {
            foreach (SpaceTabViewModel tab in SpaceTabs)
            {
                tab.IsChosen = false;
            }
        }

        /// <summary>Starts in-place rename on a layout tab (ends any running command first). Refuses Model.</summary>
        /// <param name="tab">The layout tab to rename.</param>
        /// <returns><see langword="true"/> when editing started.</returns>
        public bool BeginRenameTab(SpaceTabViewModel tab)
        {
            if (tab == null || tab.IsModel || _current == null || IsBlockEditing)
            {
                return false;
            }

            CancelRenamingTabs();
            _current.Session.EndCommands(CadEndReason.Cancel);
            SyncHistory();
            tab.EditName = tab.Name;
            tab.IsRenaming = true;
            return true;
        }

        /// <summary>
        /// Commits an in-place tab rename through LAYOUT Rename (one undo step). An unchanged name closes the editor with
        /// no undo step; a taken or invalid name writes AutoCAD's refusal to the command line and keeps the editor open.
        /// </summary>
        /// <param name="tab">The tab being renamed.</param>
        /// <param name="newName">Optional override name; null uses <see cref="SpaceTabViewModel.EditName"/>.</param>
        /// <returns><see langword="true"/> when the rename succeeded or was unchanged; <see langword="false"/> when refused.</returns>
        public bool CommitRenameTab(SpaceTabViewModel tab, string newName = null)
        {
            if (tab == null || tab.IsModel || _current == null || IsBlockEditing || RefusedWhileOpening("LAYOUT"))
            {
                return false;
            }

            string candidate = (newName ?? tab.EditName ?? string.Empty).Trim();

            if (string.Equals(candidate, tab.Name, StringComparison.Ordinal))
            {
                tab.IsRenaming = false;
                return true;
            }

            var layout = tab.Space.Layout;
            StartCommand("LAYOUT");

            if (IsCommandRunning)
            {
                Execute("Rename"); // not translated: a keyword of the command
            }

            if (IsCommandRunning)
            {
                FeedPromptAnswer(tab.Name);
            }

            if (IsCommandRunning)
            {
                FeedPromptAnswer(candidate);
            }

            bool succeeded = layout != null && string.Equals(layout.LayoutName, candidate, StringComparison.Ordinal);

            if (succeeded)
            {
                tab.IsRenaming = false;
                return true;
            }

            tab.EditName = candidate;
            tab.IsRenaming = true;
            return false;
        }

        /// <summary>Cancels in-place rename on a tab without modifying the layout.</summary>
        /// <param name="tab">The tab.</param>
        public void CancelRenameTab(SpaceTabViewModel tab)
        {
            if (tab != null)
            {
                tab.IsRenaming = false;
                tab.EditName = tab.Name;
            }
        }

        /// <summary>
        /// Deletes the right-clicked layout tab (or the chosen layout set when the tab is chosen) in one undo step after
        /// confirmation; when the last remaining layout is deleted, a new <c>LayoutN</c> replaces it as <c>LAYOUT Delete</c> does.
        /// </summary>
        /// <param name="tab">The right-clicked tab.</param>
        /// <returns><see langword="true"/> when one or more layouts were deleted.</returns>
        public bool DeleteLayoutTabs(SpaceTabViewModel tab)
        {
            if (tab == null || tab.IsModel || _current == null || IsBlockEditing || RefusedWhileOpening("LAYOUT"))
            {
                return false;
            }

            IReadOnlyList<string> targets = TargetLayoutNames(tab);

            if (targets.Count == 0)
            {
                return false;
            }

            if (ConfirmDeleteLayouts != null && !ConfirmDeleteLayouts(targets))
            {
                return false;
            }

            _current.Session.EndCommands(CadEndReason.Cancel);
            CadEditResult result = CadLayouts.DeleteLayouts(_current.Document, targets);

            if (!result.Succeeded)
            {
                _current.Session.Write(result.Message);
                SyncHistory();
                return false;
            }

            foreach (string name in targets)
            {
                _current.Session.Write(CadTexts.Line("ui.main.layout-deleted", name));
            }

            ClearChosenSpaceTabs();
            SyncSpaceTabs();
            SyncActiveSpaceTab();
            SyncHistory();
            RaiseModified();
            RaiseUndoRedoCommands();
            return true;
        }

        /// <summary>Opens the Move or Copy dialog for the tab (or chosen set) and applies the move or copy on OK.</summary>
        /// <param name="tab">The right-clicked tab.</param>
        /// <returns><see langword="true"/> when a move or copy was applied.</returns>
        public bool MoveOrCopyLayoutTabs(SpaceTabViewModel tab)
        {
            if (
                tab == null
                || tab.IsModel
                || _current == null
                || IsBlockEditing
                || ShowMoveCopyLayout == null
                || RefusedWhileOpening("LAYOUT")
            )
            {
                return false;
            }

            IReadOnlyList<string> targets = TargetLayoutNames(tab);

            if (targets.Count == 0)
            {
                return false;
            }

            List<string> allLayouts = _current.Document.Spaces.Where(s => !s.IsModel).Select(s => s.Name).ToList();
            var dialog = new MoveCopyLayoutViewModel(allLayouts, targets);

            if (!ShowMoveCopyLayout(dialog) || !dialog.CanOk)
            {
                return false;
            }

            return dialog.CreateCopy
                ? CopyLayoutTabs(dialog.SelectedLayouts, dialog.BeforeLayout)
                : MoveLayoutTabs(dialog.SelectedLayouts, dialog.BeforeLayout);
        }

        /// <summary>
        /// Shared reorder path used by Move or Copy and drag-to-reorder: ends any running command, moves the named layouts
        /// before <paramref name="before"/> (or to the end when null) in one undo step (<c>TABORDER</c>), and syncs the tabs.
        /// </summary>
        /// <param name="names">The layout names to move.</param>
        /// <param name="before">The layout to place them before, or null for the end.</param>
        /// <returns><see langword="true"/> when the call succeeded.</returns>
        public bool MoveLayoutTabs(IReadOnlyList<string> names, string before)
        {
            if (
                _current == null
                || IsBlockEditing
                || names == null
                || names.Count == 0
                || RefusedWhileOpening("LAYOUT")
            )
            {
                return false;
            }

            _current.Session.EndCommands(CadEndReason.Cancel);
            CadEditResult result = CadLayouts.TryMove(_current.Document, names, before);

            if (!result.Succeeded)
            {
                _current.Session.Write(result.Message);
                SyncHistory();
                return false;
            }

            ClearChosenSpaceTabs();
            SyncSpaceTabs();
            SyncActiveSpaceTab();
            SyncHistory();
            RaiseModified();
            RaiseUndoRedoCommands();
            return true;
        }

        /// <summary>
        /// Shared copy path used by Move or Copy: ends any running command, copies the named layouts (named <c>Layout1 (2)</c>,
        /// etc.) before <paramref name="before"/> (or at the end when null) in one undo step, and writes each copy message.
        /// </summary>
        /// <param name="names">The layout names to copy.</param>
        /// <param name="before">The layout to place the copies before, or null for the end.</param>
        /// <returns><see langword="true"/> when copies were created.</returns>
        public bool CopyLayoutTabs(IReadOnlyList<string> names, string before)
        {
            if (
                _current == null
                || IsBlockEditing
                || names == null
                || names.Count == 0
                || RefusedWhileOpening("LAYOUT")
            )
            {
                return false;
            }

            _current.Session.EndCommands(CadEndReason.Cancel);
            CadEditResult result = CadLayouts.TryCopy(
                _current.Document,
                names,
                before,
                out List<KeyValuePair<string, string>> copiedPairs
            );

            if (!result.Succeeded)
            {
                _current.Session.Write(result.Message);
                SyncHistory();
                return false;
            }

            foreach (KeyValuePair<string, string> pair in copiedPairs)
            {
                _current.Session.Write(CadTexts.Line("ui.main.layout-copied-to", pair.Key, pair.Value));
            }

            ClearChosenSpaceTabs();
            SyncSpaceTabs();
            SyncActiveSpaceTab();
            SyncHistory();
            RaiseModified();
            RaiseUndoRedoCommands();
            return copiedPairs.Count > 0;
        }

        /// <summary>Switches back to the space shown before the current one.</summary>
        public void ActivatePreviousLayout()
        {
            if (CanActivatePreviousLayout)
            {
                SelectSpace(_previousSpace);
            }
        }

        // Whether moving the named layouts before another, null for the end, would leave the tabs in the order they are in.
        internal bool KeepsTabOrder(IReadOnlyList<string> names, string before)
        {
            List<string> order = SpaceTabs.Where(t => !t.IsModel).Select(t => t.Name).ToList();
            List<string> kept = order.Where(n => !names.Contains(n)).ToList();

            // Before one of those moved is before the first staying one after it.
            int from = before == null ? -1 : order.IndexOf(before);
            string next = from < 0 ? null : order.Skip(from).FirstOrDefault(kept.Contains);
            kept.InsertRange(next == null ? kept.Count : kept.IndexOf(next), order.Where(names.Contains));
            return kept.SequenceEqual(order);
        }

        /// <summary>Returns the layout names targeted by an action on <paramref name="tab"/>: the chosen set if the tab is chosen, else just the tab.</summary>
        internal IReadOnlyList<string> TargetLayoutNames(SpaceTabViewModel tab)
        {
            if (tab == null || tab.IsModel)
            {
                return Array.Empty<string>();
            }

            if (tab.IsChosen)
            {
                return SpaceTabs.Where(t => !t.IsModel && t.IsChosen).Select(t => t.Name).ToList();
            }

            return new[] { tab.Name };
        }

        private void NewLayoutFromTemplate()
        {
            if (_current == null || IsBlockEditing || RefusedWhileOpening("LAYOUT"))
            {
                return;
            }

            StartCommand("LAYOUT");

            if (IsCommandRunning)
            {
                Execute("Template"); // not translated: a keyword of the command
            }
        }

        private void OpenPageSetupForTab(SpaceTabViewModel tab)
        {
            if (_current == null || tab == null || IsBlockEditing || RefusedWhileOpening("PAGESETUP"))
            {
                return;
            }

            _current.Session.EndCommands(CadEndReason.Cancel);

            if (ShowPageSetupManager != null)
            {
                OpenPageSetupManager(_current.Document, tab.Space);
                SyncHistory();
                return;
            }

            if (ShowPlot != null)
            {
                var job = new CadPlotJob(
                    tab.Space,
                    CadPlotSettings.Read(_current.Document, tab.Space),
                    CadCommands.DisplayOf(_current.Session, _current.Document, tab.Space),
                    null
                );
                OnPlotRequested(_current.Session, new CadUiRequestEventArgs("PAGESETUP", _current.Document, job));
                SyncHistory();
                return;
            }

            if (tab.Space != _current.Document.CurrentSpace)
            {
                SelectSpace(tab.Space);
            }

            StartCommand("PAGESETUP");
        }

        private void PlotForTab(SpaceTabViewModel tab)
        {
            if (_current == null || tab == null || IsBlockEditing)
            {
                return;
            }

            _current.Session.EndCommands(CadEndReason.Cancel);
            IReadOnlyList<string> chosen = tab.IsModel ? Array.Empty<string>() : TargetLayoutNames(tab);

            if (chosen.Count > 1)
            {
                if (ShowPublish != null)
                {
                    var wanted = new HashSet<string>(chosen, StringComparer.OrdinalIgnoreCase);
                    var list = new CadPublishList(_current.Document) { Session = _current.Session };

                    if (_publishOptions != null)
                    {
                        list.Options = _publishOptions.Clone();
                    }

                    list.AddCurrentDrawing();

                    for (int i = list.Sheets.Count - 1; i >= 0; i--)
                    {
                        if (!wanted.Contains(list.Sheets[i].LayoutName))
                        {
                            list.Remove(list.Sheets[i]);
                        }
                    }

                    RunPublishDialog(_current.Session, list);
                    SyncHistory();
                    return;
                }

                StartCommand("PUBLISH");
                return;
            }

            if (tab.Space == _current.Document.CurrentSpace)
            {
                StartCommand("PLOT");
                return;
            }

            if (ShowPlot != null)
            {
                var job = new CadPlotJob(
                    tab.Space,
                    CadPlotSettings.Read(_current.Document, tab.Space),
                    CadCommands.DisplayOf(_current.Session, _current.Document, tab.Space),
                    null
                );
                OnPlotRequested(_current.Session, new CadUiRequestEventArgs("PLOT", _current.Document, job));
                SyncHistory();
                return;
            }

            SelectSpace(tab.Space);
            StartCommand("PLOT");
        }

        private void ImportLayoutAsSheetForTab(SpaceTabViewModel tab)
        {
            if (_current == null || tab == null || tab.IsModel || IsBlockEditing)
            {
                return;
            }

            if (_sheetSetManager == null || !_sheetSetManager.HasSet || _sheetSetManager.IsLocked)
            {
                return;
            }

            _current.Session.EndCommands(CadEndReason.Cancel);
            _sheetSetManager.RequestImportLayouts();
            SyncHistory();
        }

        private void CancelRenamingTabs()
        {
            foreach (SpaceTabViewModel tab in SpaceTabs)
            {
                if (tab.IsRenaming)
                {
                    tab.IsRenaming = false;
                    tab.EditName = tab.Name;
                }
            }
        }
    }
}
