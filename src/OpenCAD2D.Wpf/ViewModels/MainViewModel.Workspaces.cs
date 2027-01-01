using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D.Wpf
{
    /// <summary>What the workspaces need of the window that shows the palettes.</summary>
    internal interface ICadWorkspaceHost
    {
        /// <summary>Gets whether the window is closing, its palettes with it: nothing that goes then is a change.</summary>
        bool IsClosing { get; }

        /// <summary>Whether a palette of <see cref="GlobalSettings.PaletteNames"/> beside Properties is open, shown or hidden.</summary>
        bool IsPaletteOpen(string name);

        /// <summary>Writes where each floating palette stands now, which the settings learn only as it closes.</summary>
        void CapturePlaces(GlobalSettings arrangement);

        /// <summary>
        /// Holds the palettes where they are until <see cref="EndSwitch"/>, so that they are arranged once; a floating window
        /// that <paramref name="target"/> does without goes now, keeping its place in the settings still in use.
        /// </summary>
        void BeginSwitch(GlobalSettings target);

        /// <summary>Puts everything where the settings say now.</summary>
        void EndSwitch();

        /// <summary>
        /// Shows again the one palette, of <see cref="GlobalSettings.PaletteNames"/> beside Properties or "QuickCalc", that
        /// HIDEPALETTES or Clean Screen hid; false where it is not hidden, so that the toggle that asks goes on to close it.
        /// </summary>
        bool ShowHiddenPalette(string name);
    }

    /// <summary>
    /// Workspaces, as AutoCAD 2021's: the arrangement of the window under a name, switched from the gear of the status bar,
    /// WORKSPACE and WSCURRENT, saved by WSSAVE, set up by WSSETTINGS.
    /// </summary>
    public sealed partial class MainViewModel
    {
        private static string WorkspaceSettingsMessage =>
            CadTexts.Get("ui.main.workspace-settings-is-a-dialog-workspace");

        private readonly HashSet<string> _parkedPalettes = new HashSet<string>(StringComparer.Ordinal);
        private ICadWorkspaceHost _workspaceHost;
        private bool _arranging;

        /// <summary>A toggle of a palette HIDEPALETTES hid shows it: closing it would close it unseen.</summary>
        private bool ShowHiddenPalette(string name) => _workspaceHost?.ShowHiddenPalette(name) == true;

        /// <summary>Gets or sets the window that shows the palettes; null where there is none.</summary>
        internal ICadWorkspaceHost WorkspaceHost
        {
            get => _workspaceHost;
            set => _workspaceHost = value;
        }

        /// <summary>Gets or sets how the window shows Save Workspace.</summary>
        internal Func<SaveWorkspaceViewModel, bool> ShowSaveWorkspace { get; set; }

        /// <summary>Gets or sets how the window shows Workspace Settings.</summary>
        internal Func<WorkspaceSettingsViewModel, bool> ShowWorkspaceSettings { get; set; }

        /// <summary>Gets the name of the workspace in use; empty once it was deleted.</summary>
        internal string CurrentWorkspace => _settings.WorkspaceCurrent;

        /// <summary>Gets whether the status bar says the workspace's name beside its gear.</summary>
        public bool IsWorkspaceLabelShown => _settings.WorkspaceLabel;

        /// <summary>Gets the name the status bar says beside the gear.</summary>
        public string WorkspaceLabelText => _settings.WorkspaceCurrent;

        /// <summary>Gets whether the gear is shown on the status bar.</summary>
        public bool IsWorkspaceStatusShown =>
            HasDocument && IsStatusBarItemVisible(CadTexts.Get("ui.main.workspace-switching"));

        // Before the window's own persistence listens, so that what it saves already holds what this keeps.
        private void StartWorkspaces()
        {
            // The one that saves the file listens after this: what follows here goes into the same write.
            SettingsChanged += (s, e) => NoteArrangementChanged(save: false);
            PropertyChanged += (s, e) =>
            {
                if (
                    e.PropertyName == nameof(IsRibbonShown)
                    || e.PropertyName == nameof(IsPropertiesPanelShown)
                    || e.PropertyName == nameof(IsFileListShown)
                    || e.PropertyName == nameof(IsCommandLineShown)
                )
                {
                    NoteArrangementChanged();
                }
            };
        }

        private void AddWorkspaceCommands(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("WORKSPACE", WorkspaceBody));
            registry.Add(new CadCommand("WSSAVE", WsSaveBody));
            registry.Add(new CadCommand("-WSSAVE", WsSaveTyped));
            registry.Add(new CadCommand("WSSETTINGS", WsSettingsBody));
        }

        private void AddWorkspaceVariables(CadCommandRegistry registry)
        {
            registry.AddVariable(
                CadSystemVariable
                    // The value it has is taken too, "" once the workspace in use was deleted.
                    .Text(
                        "WSCURRENT",
                        () => _settings.WorkspaceCurrent,
                        name => SwitchWorkspace(name) || name.Trim() == _settings.WorkspaceCurrent
                    )
                    .KeptIn(CadVariableStorage.App)
                    .AllowingSpaces()
                    .WithoutUndo()
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "WSAUTOSAVE",
                        0,
                        1,
                        () => _settings.WorkspaceAutoSave ? 1 : 0,
                        v => SetWorkspaceAutoSave(v != 0)
                    )
                    .KeptIn(CadVariableStorage.App)
                    .WithoutUndo()
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer(
                        "WORKSPACELABEL",
                        0,
                        1,
                        () => _settings.WorkspaceLabel ? 1 : 0,
                        v => SetWorkspaceLabel(v != 0)
                    )
                    .KeptIn(CadVariableStorage.App)
                    .WithoutUndo()
            );
            registry.AddVariable(
                CadSystemVariable
                    .ReadOnly(
                        "RIBBONSTATE",
                        CadVariableKind.Integer,
                        s => IsRibbonShown ? "1" : "0",
                        s => new[] { IsRibbonShown ? 1.0 : 0.0 }
                    )
                    .KeptIn(CadVariableStorage.App)
            );
            registry.AddVariable(
                CadSystemVariable
                    .Integer("MENUBAR", 0, 1, () => _settings.MenuBar, v => PersistSettings(s => s.MenuBar = v))
                    .KeptIn(CadVariableStorage.App)
                    .WithoutUndo()
            );
        }

        private void SetWorkspaceAutoSave(bool on)
        {
            PersistSettings(s => s.WorkspaceAutoSave = on);
        }

        private void SetWorkspaceLabel(bool on)
        {
            PersistSettings(s => s.WorkspaceLabel = on);
            RaiseWorkspace();
        }

        /// <summary>
        /// Gets the menu of the status bar's gear: the workspaces, the current one ticked, then Save Current As, Workspace
        /// Settings, Customize and Display Workspace Label.
        /// </summary>
        public IReadOnlyList<CadMenuItemViewModel> WorkspaceMenu()
        {
            string current = _settings.WorkspaceCurrent;
            List<CadMenuItemViewModel> items = _settings
                .Workspaces.Where(w => w.InMenu || CadSavedWorkspace.Same(w.Name, current))
                .Select(w => new CadMenuItemViewModel(
                    // An underscore of a name is no access key.
                    w.Name.Replace("_", "__"),
                    () => SwitchWorkspace(w.Name),
                    isChecked: CadSavedWorkspace.Same(w.Name, current)
                ))
                .ToList();
            items.Add(CadMenuItemViewModel.Separator());
            items.Add(new CadMenuItemViewModel(CadTexts.Get("ui.main.save-current-as"), AskSaveWorkspace));
            items.Add(new CadMenuItemViewModel(CadTexts.Get("ui.main.workspace-settings"), AskWorkspaceSettings));
            items.Add(
                new CadMenuItemViewModel(CadTexts.Get("ui.main.customize"), () =>
                    RequestSettings("Shortcuts") // not translated: the name of a page of Options
                )
            );
            items.Add(CadMenuItemViewModel.Separator());
            items.Add(
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.display-workspace-label"),
                    () => SetWorkspaceLabel(!_settings.WorkspaceLabel),
                    isChecked: _settings.WorkspaceLabel
                )
            );
            return items;
        }

        private void RaiseWorkspace()
        {
            Raise(nameof(IsWorkspaceLabelShown));
            Raise(nameof(WorkspaceLabelText));
        }

        /// <summary>Shows Save Workspace.</summary>
        internal void AskSaveWorkspace() => ShowSaveWorkspace?.Invoke(new SaveWorkspaceViewModel(this));

        /// <summary>Shows Workspace Settings.</summary>
        internal void AskWorkspaceSettings() => ShowWorkspaceSettings?.Invoke(new WorkspaceSettingsViewModel(this));

        // ---- The arrangement of the window

        /// <summary>
        /// The arrangement of the window as it is now. What Clean Screen and HIDEPALETTES have hidden counts as it was before
        /// them.
        /// </summary>
        internal GlobalSettings CaptureArrangement()
        {
            StoreWindowState();
            GlobalSettings arrangement = _settings.ArrangementOnly();
            _workspaceHost?.CapturePlaces(arrangement);
            return arrangement;
        }

        private bool IsPaletteOpenNow(string name) =>
            _parkedPalettes.Contains(name) || (_workspaceHost?.IsPaletteOpen(name) ?? false);

        // What the settings keep of the window so that it opens as it was left.
        private bool StoreWindowState()
        {
            bool[] clean = _cleanScreenFrom;
            bool[] hidden = _palettesHiddenFrom;
            bool ribbon = IsRibbonShown || (clean?[0] ?? false);
            bool properties =
                IsPropertiesPanelShown
                || (clean != null && !_cleanScreenLeftProperties && clean[1])
                || (hidden?[0] ?? false);
            bool drawings = IsFileListShown || (clean?[2] ?? false) || (hidden?[1] ?? false);
            bool commandLine = IsCommandLineShown || (hidden?[2] ?? false);
            List<string> open = GlobalSettings
                .PaletteNames.Where(n => n != "Properties" && IsPaletteOpenNow(n))
                .ToList();

            if (
                ribbon == _settings.RibbonShown
                && properties == _settings.PropertiesShown
                && drawings == _settings.DrawingsShown
                && commandLine == _settings.CommandLineShown
                && open.SequenceEqual(_settings.OpenPalettes)
            )
            {
                return false;
            }

            _settings.RibbonShown = ribbon;
            _settings.PropertiesShown = properties;
            _settings.DrawingsShown = drawings;
            _settings.CommandLineShown = commandLine;
            _settings.OpenPalettes = open;
            return true;
        }

        /// <summary>Something of the window changed: it is kept, and with WSAUTOSAVE the workspace in use follows.</summary>
        internal void NoteArrangementChanged(bool save = true)
        {
            if (!_settingsApplied || _arranging || (_workspaceHost?.IsClosing ?? false))
            {
                return;
            }

            _arranging = true;

            try
            {
                bool changed = StoreWindowState();
                changed |= _settings.WorkspaceAutoSave && FollowCurrentWorkspace();

                if (changed && save)
                {
                    PersistSettings(_ => { });
                }
            }
            finally
            {
                _arranging = false;
            }
        }

        private bool FollowCurrentWorkspace()
        {
            CadSavedWorkspace current = _settings.FindWorkspace(_settings.WorkspaceCurrent);

            if (current == null)
            {
                return false;
            }

            GlobalSettings now = CaptureArrangement();

            if (now.ArrangementJson() == (current.Arrangement ?? new GlobalSettings()).ArrangementJson())
            {
                return false;
            }

            _settings.PutWorkspace(current.Name, now);
            return true;
        }

        /// <summary>Keeps the window as it is now under a name, which becomes the workspace in use.</summary>
        /// <returns>False where the name is not one a workspace can have.</returns>
        internal bool SaveWorkspace(string name)
        {
            name = (name ?? string.Empty).Trim();

            if (!CadSavedWorkspace.IsValidName(name))
            {
                return false;
            }

            GlobalSettings arrangement = CaptureArrangement();
            PersistSettings(s =>
            {
                s.PutWorkspace(name, arrangement);
                s.WorkspaceCurrent = s.FindWorkspace(name).Name;
            });
            RaiseWorkspace();
            return true;
        }

        /// <summary>
        /// Switches to the workspace of a name: at once, a command running going on, nothing of the drawing touched. Clean
        /// Screen and HIDEPALETTES stay on, and what they give back is then the new workspace's.
        /// </summary>
        /// <returns>False where there is no workspace of the name.</returns>
        internal bool SwitchWorkspace(string name)
        {
            CadSavedWorkspace workspace = _settings.FindWorkspace((name ?? string.Empty).Trim());

            if (workspace == null)
            {
                return false;
            }

            if (_settings.WorkspaceAutoSave)
            {
                FollowCurrentWorkspace();
                // The one picked may be the one that was in use, just kept.
                workspace = _settings.FindWorkspace(workspace.Name);
            }

            ApplyArrangement(workspace.Arrangement ?? new GlobalSettings());
            _settings.WorkspaceCurrent = workspace.Name;
            SyncStatusBarVisibility();
            RaiseWorkspace();
            PersistSettings(_ => { });
            return true;
        }

        // Closed first, while the settings are still the old ones; then the settings; then what opens.
        private void ApplyArrangement(GlobalSettings target)
        {
            _arranging = true;
            _workspaceHost?.BeginSwitch(target);

            try
            {
                foreach (string name in GlobalSettings.PaletteNames.Where(n => n != "Properties"))
                {
                    if (!target.OpenPalettes.Contains(name))
                    {
                        _parkedPalettes.Remove(name);

                        if (_workspaceHost?.IsPaletteOpen(name) ?? false)
                        {
                            ClosePalette(name);
                        }
                    }
                }

                if (!target.LayerManagerOpen && _isLayerManagerShown)
                {
                    CloseLayerManager();
                }

                _settings.CopyArrangementFrom(target);
                ApplyShownState(target);

                foreach (string name in target.OpenPalettes)
                {
                    if (!IsPaletteOpenNow(name))
                    {
                        _parkedPalettes.Add(name);
                    }
                }

                OpenParkedPalettes();

                if (target.LayerManagerOpen)
                {
                    if (!_isLayerManagerShown)
                    {
                        // Hidden before the window is asked for, so that none flashes.
                        OpenLayerManager(fromRibbon: true, hidden: ArePalettesHidden);
                    }
                    else
                    {
                        Raise(nameof(IsLayerManagerDocked));
                        Raise(nameof(IsLayerManagerFloating));
                        LayerManagerOpenedFromRibbon = true;
                        LayerManagerRequested?.Invoke(this, EventArgs.Empty);
                        LayerManagerOpenedFromRibbon = false;
                    }
                }
            }
            finally
            {
                _arranging = false;
                _workspaceHost?.EndSwitch();
            }
        }

        // The ribbon, Properties, the Drawings list and the command line; under Clean Screen and HIDEPALETTES into what
        // they give back.
        private void ApplyShownState(GlobalSettings target)
        {
            bool ribbon = target.RibbonShown;
            bool properties = target.PropertiesShown;
            bool drawings = target.DrawingsShown;
            bool commandLine = target.CommandLineShown;

            if (IsCleanScreen)
            {
                _cleanScreenLeftProperties = IsPropertiesFloating;
                _cleanScreenFrom = new[] { ribbon, properties, drawings };
                ribbon = false;
                drawings = false;
                properties = properties && _cleanScreenLeftProperties;
            }

            if (ArePalettesHidden)
            {
                _palettesHiddenFrom = new[] { target.PropertiesShown, target.DrawingsShown, commandLine };
                properties = false;
                drawings = false;
                commandLine = false;
            }

            IsRibbonShown = ribbon;
            IsPropertiesPanelShown = properties;
            IsFileListShown = drawings;
            IsCommandLineShown = commandLine;
        }

        /// <summary>At the first settings of a run: the window as it was left, its palettes once a drawing is shown.</summary>
        private void RestoreWindowState()
        {
            if (!_settings.RibbonShown)
            {
                IsRibbonShown = false;
            }

            if (!_settings.PropertiesShown)
            {
                IsPropertiesPanelShown = false;
            }

            if (_settings.DrawingsShown)
            {
                IsFileListShown = true;
            }

            if (!_settings.CommandLineShown)
            {
                IsCommandLineShown = false;
            }

            _parkedPalettes.UnionWith(_settings.OpenPalettes);
        }

        /// <summary>Gets whether a palette that waited is being opened now, by no command of the user.</summary>
        internal bool IsOpeningParked { get; private set; }

        /// <summary>
        /// Opens the palettes that wait for a drawing, as AutoCAD shows none on its Start tab. No command runs for it, so a
        /// command running goes on.
        /// </summary>
        internal void OpenParkedPalettes()
        {
            if (_current == null)
            {
                return;
            }

            foreach (string name in GlobalSettings.PaletteNames.Where(_parkedPalettes.Contains).ToList())
            {
                Action open = PaletteOpener(name);

                if (open != null)
                {
                    _parkedPalettes.Remove(name);
                    IsOpeningParked = true;

                    try
                    {
                        open();
                    }
                    finally
                    {
                        IsOpeningParked = false;
                    }
                }
            }
        }

        private Action PaletteOpener(string name)
        {
            switch (name)
            {
                case "ToolPalettes":
                    return ShowToolPalettes == null
                        ? (Action)null
                        : () => ShowToolPalettes(new ToolPalettesViewModel(this));
                case "DesignCenter":
                    return ShowDesignCenter == null
                        ? (Action)null
                        : () => ShowDesignCenter(new DesignCenterViewModel(this));
                case "ExternalReferences":
                    return ShowExternalReferences == null
                        ? (Action)null
                        : () => ShowExternalReferences(new ExternalReferencesViewModel(this));
                case "SheetSetManager":
                    return ShowSheetSetManager == null ? (Action)null : () => ShowSheetSetManager(SheetSetManager);
                case "Blocks":
                    return ShowBlocksPalette == null ? (Action)null : () => ShowBlocksPalette(NewBlocksPalette());
                default:
                    return null;
            }
        }

        private void ClosePalette(string name)
        {
            switch (name)
            {
                case "ToolPalettes":
                    CloseToolPalettes?.Invoke();
                    break;
                case "DesignCenter":
                    CloseDesignCenter?.Invoke();
                    break;
                case "ExternalReferences":
                    CloseExternalReferences?.Invoke();
                    break;
                case "SheetSetManager":
                    CloseSheetSetManager?.Invoke();
                    break;
                case "Blocks":
                    CloseBlocksPalette?.Invoke();
                    break;
            }
        }

        // ---- The commands

        private void ListWorkspaces(CadCommandContext c)
        {
            c.Write(CadTexts.Get("ui.main.workspace-name"));
            c.Write("--------------");

            foreach (CadSavedWorkspace workspace in _settings.Workspaces)
            {
                c.Write(workspace.Name);
            }
        }

        private IEnumerable<CadPrompt> WorkspaceBody(CadCommandContext c)
        {
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("ui.main.enter-workspace-option"),
                new[] { "setCurrent", "SAveas", "Edit", "Rename", "Delete", "SEttings", "?" },
                "setCurrent"
            );

            if (c.Input.Is("SAveas"))
            {
                foreach (CadPrompt prompt in WsSaveTyped(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            if (c.Input.Is("Edit"))
            {
                if (c.Session.FileDialogs)
                {
                    _afterCommand = () => RequestSettings("Shortcuts"); // not translated: the name of a page of Options
                }
                else
                {
                    c.Write(CadTexts.Get("ui.main.customize-is-a-dialog"));
                }

                yield break;
            }

            if (c.Input.Is("SEttings"))
            {
                foreach (CadPrompt prompt in WsSettingsBody(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            if (c.Input.Is("?"))
            {
                ListWorkspaces(c);
                yield break;
            }

            bool rename = c.Input.Is("Rename");
            bool delete = c.Input.Is("Delete");
            CadSavedWorkspace picked = null;

            while (picked == null)
            {
                yield return (
                    rename
                        ? CadPrompt.ForString(
                            CadTexts.Prompt("ui.main.enter-workspace-to-rename", "[?]", null),
                            NotEmpty(_settings.WorkspaceCurrent)
                        )
                    : delete ? CadPrompt.ForString(CadTexts.Prompt("ui.main.enter-workspace-to-delete", "[?]", null))
                    : CadPrompt.ForString(
                        CadTexts.Prompt("ui.main.enter-name-of-workspace-to-make", "[?]", null),
                        NotEmpty(_settings.WorkspaceMine)
                    )
                ).AllowingSpaces();
                string typed = TypedName(
                    c,
                    rename ? _settings.WorkspaceCurrent
                        : delete ? string.Empty
                        : _settings.WorkspaceMine
                );

                if (typed.Length == 0)
                {
                    yield break;
                }

                if (typed == "?")
                {
                    ListWorkspaces(c);
                    continue;
                }

                picked = _settings.FindWorkspace(typed);

                if (picked == null)
                {
                    c.Write(CadTexts.Line("ui.main.workspace-does-not-exist", typed));
                }
                else if ((rename || delete) && picked.IsDrafting)
                {
                    c.Write(CadTexts.Line("ui.main.workspace-is-write-protected", picked.Name));
                    picked = null;
                }
            }

            if (delete)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Format("ui.main.do-you-really-want-to-delete", picked.Name),
                    new[] { "Yes", "No" }
                );

                if (c.Input.Is("Yes"))
                {
                    PersistSettings(s => s.RemoveWorkspace(picked.Name));
                    RaiseWorkspace();
                    c.Write(CadTexts.Format("ui.main.workspace-deleted", picked.Name));
                }
            }
            else if (rename)
            {
                while (true)
                {
                    yield return CadPrompt
                        .ForString(CadTexts.Get("ui.main.enter-new-workspace-name"), picked.Name)
                        .AllowingSpaces();
                    string name = TypedName(c, picked.Name);

                    if (name.Length == 0 || name == picked.Name)
                    {
                        yield break;
                    }

                    if (!CadSavedWorkspace.IsValidName(name))
                    {
                        SayInvalidWorkspaceName(c, name);
                    }
                    else if (_settings.FindWorkspace(name) is CadSavedWorkspace other && other.Name != picked.Name)
                    {
                        c.Write(WorkspaceNameInUse(other.Name));
                    }
                    else
                    {
                        PersistSettings(s => s.RenameWorkspace(picked.Name, name));
                        RaiseWorkspace();
                        c.Write(CadTexts.Line("ui.main.workspace-renamed-to", picked.Name, name));
                        yield break;
                    }
                }
            }
            else
            {
                SwitchWorkspace(picked.Name);
            }
        }

        private static string NotEmpty(string text) => text.Length == 0 ? null : text;

        private static string TypedName(CadCommandContext c, string otherwise)
        {
            string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;
            return typed.Length == 0 ? otherwise : typed;
        }

        /// <summary>Why a name is refused, in two lines.</summary>
        internal static string InvalidWorkspaceName(string name) =>
            CadTexts.Format("ui.main.is-an-invalid-workspace-name-the", name, CadSavedWorkspace.NotInNames);

        /// <summary>What is said of a name another workspace has.</summary>
        internal static string WorkspaceNameInUse(string name) => CadTexts.Format("ui.main.already-exists", name);

        private static void SayInvalidWorkspaceName(CadCommandContext c, string name)
        {
            foreach (string line in InvalidWorkspaceName(name).Split('\n'))
            {
                c.Write(line);
            }
        }

        private IEnumerable<CadPrompt> WsSaveBody(CadCommandContext c)
        {
            if (c.Session.FileDialogs && ShowSaveWorkspace != null)
            {
                _afterCommand = AskSaveWorkspace;
                yield break;
            }

            foreach (CadPrompt prompt in WsSaveTyped(c))
            {
                yield return prompt;
            }
        }

        private IEnumerable<CadPrompt> WsSaveTyped(CadCommandContext c)
        {
            while (true)
            {
                yield return CadPrompt
                    .ForString(CadTexts.Get("ui.main.save-workspace-as"), NotEmpty(_settings.WorkspaceCurrent))
                    .AllowingSpaces();
                string name = TypedName(c, _settings.WorkspaceCurrent);

                if (name.Length == 0)
                {
                    yield break;
                }

                if (!CadSavedWorkspace.IsValidName(name))
                {
                    SayInvalidWorkspaceName(c, name);
                    continue;
                }

                if (_settings.FindWorkspace(name) is CadSavedWorkspace there)
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Format("ui.main.already-exists-do-you-wish-to", there.Name),
                        new[] { "Yes", "No" },
                        "No"
                    );

                    if (!c.Input.Is("Yes"))
                    {
                        yield break;
                    }
                }

                SaveWorkspace(name);
                yield break;
            }
        }

        private IEnumerable<CadPrompt> WsSettingsBody(CadCommandContext c)
        {
            if (c.Session.FileDialogs && ShowWorkspaceSettings != null)
            {
                _afterCommand = AskWorkspaceSettings;
            }
            else
            {
                c.Write(WorkspaceSettingsMessage);
            }

            yield break;
        }

        // ---- The dialogs

        /// <summary>The workspaces as the dialogs list them.</summary>
        internal IReadOnlyList<CadSavedWorkspace> SavedWorkspaces => _settings.Workspaces;

        /// <summary>Gets My Workspace.</summary>
        internal string MyWorkspace => _settings.WorkspaceMine;

        /// <summary>Gets whether the workspace in use follows each change.</summary>
        internal bool WorkspacesAutoSave => _settings.WorkspaceAutoSave;

        /// <summary>
        /// Takes what Workspace Settings was left with: the list in its order, My Workspace, and whether changes are saved. A
        /// current workspace that was reset is put back in the window.
        /// </summary>
        internal void ApplyWorkspaceSettings(
            IReadOnlyList<CadSavedWorkspace> list,
            string current,
            string mine,
            bool autoSave,
            bool reset
        )
        {
            PersistSettings(s =>
            {
                s.SetWorkspaces(list);
                s.WorkspaceCurrent = current;
                s.WorkspaceMine = mine;
                s.WorkspaceAutoSave = autoSave;
            });

            if (reset && CadSavedWorkspace.Same(current, CadSavedWorkspace.Drafting))
            {
                ApplyArrangement(new GlobalSettings());
                SyncStatusBarVisibility();
                PersistSettings(_ => { });
            }

            RaiseWorkspace();
        }
    }
}
