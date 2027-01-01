using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>A dialog the Options window opens from a button of one of its tabs, over the same settings being edited.</summary>
    public enum OptionsSubDialog
    {
        /// <summary>None.</summary>
        None,

        /// <summary>Security Options, of the System tab: SECURELOAD, the trusted folders, LEGACYCODESEARCH and the files always loaded.</summary>
        SecurityOptions,

        /// <summary>Command Aliases and Keys, of the User Preferences tab: the commands with their aliases and keys.</summary>
        CommandAliases,

        /// <summary>Drawing Window Colors, of the Display tab's Colors... and the Drafting tab's: the colours of the elements of the drawing window.</summary>
        DrawingWindowColors,

        /// <summary>Plot Style Table Settings, of the Plot and Publish tab: the plot style behaviour and the default table of new drawings.</summary>
        PlotStyleTableSettings,

        /// <summary>Hidden Message Settings, of the System tab: the messages of the app that can be hidden, and the answer kept for each.</summary>
        HiddenMessages,

        /// <summary>Right-Click Customization, of the User Preferences tab: what a right-click means, and how long it is held for the shortcut menu.</summary>
        RightClickCustomization,

        /// <summary>Field Update Settings, of the User Preferences tab: the events at which the fields of the drawing are updated by themselves.</summary>
        FieldUpdateSettings,

        /// <summary>Grip Colors, of the Selection tab: the colours of an unselected grip, one hovered, a selected one and the outline.</summary>
        GripColors,
    }

    /// <summary>
    /// A tab of the Options window, as AutoCAD 2021's Options has them. A tab of settings holds its groups in two columns,
    /// <see cref="Left"/> and <see cref="Right"/>; Files and Profiles have pages of their own.
    /// </summary>
    public sealed class OptionsTab : ObservableObject
    {
        private bool _selected;
        private IReadOnlyList<GlobalSettingSection> _left = Array.Empty<GlobalSettingSection>();
        private IReadOnlyList<GlobalSettingSection> _right = Array.Empty<GlobalSettingSection>();

        internal OptionsTab(string name)
        {
            Name = name;
        }

        /// <summary>Gets the name on the tab: Files, Display, Open and Save, Plot and Publish, System, User Preferences, Drafting, Selection, Profiles or OpenCAD2D.</summary>
        public string Name { get; }

        /// <summary>Gets whether the tab is the one shown.</summary>
        public bool IsSelected
        {
            get => _selected;
            internal set => Set(ref _selected, value);
        }

        /// <summary>Gets the groups of settings in the left column, each a titled set of rows.</summary>
        public IReadOnlyList<GlobalSettingSection> Left => _left;

        /// <summary>Gets the groups of settings in the right column.</summary>
        public IReadOnlyList<GlobalSettingSection> Right => _right;

        /// <summary>Gets the rows of both columns, the left one first, top to bottom.</summary>
        public IEnumerable<GlobalSettingRow> Rows => _left.Concat(_right).SelectMany(s => s.Rows);

        /// <summary>Gets whether no group is on the tab: its page says so.</summary>
        public bool HasNoGroups => _left.Count == 0 && _right.Count == 0;

        internal void SetGroups(IReadOnlyList<GlobalSettingSection> left, IReadOnlyList<GlobalSettingSection> right)
        {
            _left = left ?? Array.Empty<GlobalSettingSection>();
            _right = right ?? Array.Empty<GlobalSettingSection>();
            Raise(nameof(Left));
            Raise(nameof(Right));
            Raise(nameof(HasNoGroups));
        }

        /// <inheritdoc/>
        public override string ToString() => Name;
    }

    // The tabbed frame of Options, as AutoCAD 2021's: the header with the profile and the drawing, ten tabs, the sub-dialogs a
    // button opens, and the old category names kept as aliases of the tab that holds what they held.
    public sealed partial class GlobalSettingsViewModel
    {
        internal static readonly string[] TabNames =
        {
            CadTexts.Get("ui.global-settings.files"),
            CadTexts.Get("ui.global-settings.display"),
            CadTexts.Get("ui.global-settings.open-and-save"),
            CadTexts.Get("ui.global-settings.plot-and-publish"),
            CadTexts.Get("ui.global-settings.system"),
            CadTexts.Get("ui.global-settings.user-preferences"),
            CadTexts.Get("ui.global-settings.drafting"),
            CadTexts.Get("ui.global-settings.selection"),
            CadTexts.Get("ui.global-settings.profiles"),
            "OpenCAD2D",
        };

        // Where each category of the window before the tabs went: its tab, and the dialog that held its page, if it was one.
        private static readonly Dictionary<string, KeyValuePair<string, OptionsSubDialog>> CategoryAliases =
            new Dictionary<string, KeyValuePair<string, OptionsSubDialog>>(StringComparer.OrdinalIgnoreCase)
            {
                [CadTexts.Get("ui.global-settings.appearance")] = Alias(CadTexts.Get("ui.global-settings.display")),
                [CadTexts.Get("ui.global-settings.canvas-and-cursor")] = Alias(
                    CadTexts.Get("ui.global-settings.drafting")
                ),
                [CadTexts.Get("ui.global-settings.units-and-rounding")] = Alias("OpenCAD2D"),
                [CadTexts.Get("ui.global-settings.text-and-fonts")] = Alias("OpenCAD2D"),
                [CadTexts.Get("ui.global-settings.folder-preference")] = Alias(
                    CadTexts.Get("ui.global-settings.files")
                ),
                [CadTexts.Get("ui.global-settings.security")] = Alias(
                    CadTexts.Get("ui.global-settings.system"),
                    OptionsSubDialog.SecurityOptions
                ),
                [CadTexts.Get("ui.global-settings.shortcuts")] = Alias(
                    CadTexts.Get("ui.global-settings.user-preferences"),
                    OptionsSubDialog.CommandAliases
                ),
                [CadTexts.Get("ui.global-settings.save-and-export")] = Alias(
                    CadTexts.Get("ui.global-settings.open-and-save")
                ),
            };

        private OptionsTab _tab;
        private OptionsSubDialog _pendingSubDialog;
        private Action _subDialogUndo;
        private bool _subDialogFromName;
        private GlobalSettingRow _numbersExample;

        /// <summary>Gets the name of the only profile: <c>&lt;&lt;Unnamed Profile&gt;&gt;</c>, the settings of this machine.</summary>
        // not translated: the profile, as AutoCAD names it
        public string ProfileName => "<<Unnamed Profile>>";

        /// <summary>Gets the name of the drawing shown, as the header says "Current drawing: Level 2 plan.dwg"; "None" with no drawing open.</summary>
        public string CurrentDrawingName
        {
            get
            {
                string title = _model.Document?.Title;
                return string.IsNullOrEmpty(title) ? CadTexts.Get("ui.global-settings.none") : title;
            }
        }

        /// <summary>Gets the tabs, in the order of AutoCAD 2021's Options with OpenCAD2D's own last.</summary>
        public IReadOnlyList<OptionsTab> Tabs { get; } = TabNames.Select(n => new OptionsTab(n)).ToList();

        /// <summary>Gets or sets the tab shown; a tab that is not one of <see cref="Tabs"/> is ignored.</summary>
        public OptionsTab SelectedTab
        {
            get => _tab;
            set
            {
                if (value != null && Tabs.Contains(value) && Set(ref _tab, value))
                {
                    foreach (OptionsTab tab in Tabs)
                    {
                        tab.IsSelected = tab == value;
                    }

                    _model.LastOptionsTab = value.Name;
                }
            }
        }

        /// <summary>Gets the dialog the category the view model was made on stood for, not shown yet: Security Options for "Security", Command Aliases and Keys for "Shortcuts"; none for any other.</summary>
        public OptionsSubDialog PendingSubDialog => _pendingSubDialog;

        /// <summary>Gets the command of Security Options... on the System tab: raises <see cref="SubDialogRequested"/>.</summary>
        public ICommand SecurityOptionsCommand { get; private set; }

        /// <summary>Gets the command of Command Aliases and Keys... on the User Preferences tab: raises <see cref="SubDialogRequested"/>.</summary>
        public ICommand CommandAliasesCommand { get; private set; }

        /// <summary>Raised when a button asks for a sub-dialog: the window shows it over the same settings, between <see cref="BeginSubDialog"/> and <see cref="EndSubDialog"/>.</summary>
        public event EventHandler<OptionsSubDialog> SubDialogRequested;

        /// <summary>
        /// Shows a tab by its name, or by the name of a category of the window before it had tabs, which stands for the tab that
        /// holds what the category held: Appearance for Display, Canvas and cursor for Drafting (as DSETTINGS' Options...
        /// opens), Units and rounding and Text and fonts for OpenCAD2D, Folder preference for Files, Save and export for Open
        /// and Save, Security for System and Shortcuts for User Preferences; these last two also leave their dialog in
        /// <see cref="PendingSubDialog"/>. The case of the name does not matter.
        /// </summary>
        /// <param name="name">The tab's name or the old category's.</param>
        /// <returns>Whether the name was known; false leaves the tab as it was.</returns>
        public bool SelectTab(string name)
        {
            string key = name?.Trim();

            if (string.IsNullOrEmpty(key))
            {
                return false;
            }

            OptionsTab tab = Tabs.FirstOrDefault(t => string.Equals(t.Name, key, StringComparison.OrdinalIgnoreCase));
            OptionsSubDialog sub = OptionsSubDialog.None;

            if (tab == null && CategoryAliases.TryGetValue(key, out KeyValuePair<string, OptionsSubDialog> alias))
            {
                tab = Tabs.First(t => t.Name == alias.Key);
                sub = alias.Value;
                SelectedCategory = Categories.First(c =>
                    string.Equals(c.Name, key, StringComparison.OrdinalIgnoreCase)
                );
            }

            if (tab == null)
            {
                return false;
            }

            SelectedTab = tab;
            _pendingSubDialog = sub;
            return true;
        }

        /// <summary>
        /// Takes the dialog <see cref="PendingSubDialog"/> names, so that it is shown once. A dialog taken so was asked for by
        /// name (CUI, ALIASEDIT, the SECURELOAD warning), not by a button of Options: OK of it applies and saves the settings and
        /// closes Options too (<see cref="EndSubDialog"/>), so that one OK is enough, as it was before the tabs.
        /// </summary>
        /// <returns>The dialog, or <see cref="OptionsSubDialog.None"/>.</returns>
        public OptionsSubDialog TakePendingSubDialog()
        {
            OptionsSubDialog taken = _pendingSubDialog;
            _pendingSubDialog = OptionsSubDialog.None;
            _subDialogFromName = taken != OptionsSubDialog.None;
            return taken;
        }

        /// <summary>
        /// Notes how a sub-dialog found the settings it edits, so that <see cref="EndSubDialog"/> with false gives them back:
        /// Cancel of Security Options leaves SECURELOAD, the trusted folders, LEGACYCODESEARCH and the files always loaded as
        /// they were; Cancel of Command Aliases and Keys leaves every alias and key as it was.
        /// </summary>
        /// <param name="dialog">The dialog about to be shown.</param>
        public void BeginSubDialog(OptionsSubDialog dialog)
        {
            _subDialogUndo = null;

            if (dialog == OptionsSubDialog.DrawingWindowColors)
            {
                int canvas = _working.CanvasBackground;
                int paper = _working.Paper;
                int block = _working.BlockEditorBackground;
                var colours = _working.WindowColors.ToList();
                WindowColors = new DrawingWindowColorsViewModel(_working, _colorsContext, _colorsElement);
                _colorsContext = null;
                _colorsElement = null;
                _subDialogUndo = () =>
                {
                    _working.CanvasBackground = canvas;
                    _working.Paper = paper;
                    _working.BlockEditorBackground = block;

                    foreach (string key in GlobalSettings.WindowColorKeys)
                    {
                        _working.SetWindowColor(key, null);
                    }

                    foreach (KeyValuePair<string, int> pair in colours)
                    {
                        _working.SetWindowColor(pair.Key, pair.Value);
                    }

                    RefreshAppearanceRows();
                };
            }
            else if (dialog == OptionsSubDialog.PlotStyleTableSettings)
            {
                bool hadPolicy = _working.SavedVariables.TryGetValue("PSTYLEPOLICY", out string policy);
                string table = _working.DefaultPlotStyleTable;
                string layer = _working.DefaultLayerPlotStyle;
                string objects = _working.DefaultObjectPlotStyle;
                RaisePlotStyleSettings();
                _subDialogUndo = () =>
                {
                    // Exactly as it was: a policy never kept is not kept now.
                    if (hadPolicy)
                    {
                        _working.SavedVariables["PSTYLEPOLICY"] = policy;
                    }
                    else
                    {
                        _working.SavedVariables.Remove("PSTYLEPOLICY");
                    }

                    _working.DefaultPlotStyleTable = table;
                    _working.DefaultLayerPlotStyle = layer;
                    _working.DefaultObjectPlotStyle = objects;
                    RaisePlotStyleSettings();
                };
            }
            else if (
                dialog == OptionsSubDialog.HiddenMessages
                || dialog == OptionsSubDialog.RightClickCustomization
                || dialog == OptionsSubDialog.FieldUpdateSettings
                || dialog == OptionsSubDialog.GripColors
            )
            {
                _subDialogUndo = BeginPreferenceDialog(dialog);
            }
            else if (dialog == OptionsSubDialog.SecurityOptions)
            {
                int secureLoad = _working.SecureLoad;
                string trusted = _working.TrustedPaths;
                bool legacy = _working.LegacyCodeSearch;
                IReadOnlyList<string> always = _working.AlwaysLoadedFiles;
                _subDialogUndo = () =>
                {
                    _working.SecureLoad = secureLoad;
                    _working.TrustedPaths = trusted;
                    _working.LegacyCodeSearch = legacy;
                    _working.AlwaysLoadedFiles = always;
                    LoadTrustedFolders();
                    RaiseSecurity();
                    RefreshFileList(OptionsFileList.Trusted, null);
                };
            }
            else if (dialog == OptionsSubDialog.CommandAliases)
            {
                // Reset to AutoCAD defaults makes the rows again, so the list is kept as well as the values of its rows.
                List<ShortcutRowViewModel> rows = _allShortcuts;
                var before = rows.Select(r => new
                    {
                        Row = r,
                        r.Aliases,
                        r.Keys,
                    })
                    .ToList();
                _subDialogUndo = () =>
                {
                    _allShortcuts = rows;

                    foreach (var one in before)
                    {
                        one.Row.Aliases = one.Aliases;
                        one.Row.Keys = one.Keys;
                    }

                    ShortcutSearch = string.Empty;
                    FindConflicts();
                    FilterShortcuts();
                    Notice = string.Empty;
                };
            }
        }

        /// <summary>
        /// Ends a sub-dialog: with false, the settings it edited go back to what <see cref="BeginSubDialog"/> found. With true,
        /// the changes wait for Apply or OK of Options, unless the dialog was taken from <see cref="TakePendingSubDialog"/>:
        /// then they are applied and saved at once (<see cref="Ok"/>) and Options closes.
        /// </summary>
        /// <param name="accepted">True after OK, false after Cancel.</param>
        public void EndSubDialog(bool accepted)
        {
            if (!accepted)
            {
                _subDialogUndo?.Invoke();
            }

            _subDialogUndo = null;
            RefreshAppearanceRows();
            RaiseErrors();

            if (accepted && _subDialogFromName)
            {
                Ok();
            }

            _subDialogFromName = false;
        }

        private static KeyValuePair<string, OptionsSubDialog> Alias(
            string tab,
            OptionsSubDialog dialog = OptionsSubDialog.None
        ) => new KeyValuePair<string, OptionsSubDialog>(tab, dialog);

        /// <summary>Gets the command of Check Now in the Updates group of the OpenCAD2D tab: Check for Updates opened and looking at once, over Options, whatever has been typed here and not applied.</summary>
        public ICommand CheckNowCommand { get; private set; }

        private void MakeOptionsCommands()
        {
            SecurityOptionsCommand = new DelegateCommand(_ => RequestSubDialog(OptionsSubDialog.SecurityOptions));
            CommandAliasesCommand = new DelegateCommand(_ => RequestSubDialog(OptionsSubDialog.CommandAliases));
            CheckNowCommand = new DelegateCommand(_ => _model.OpenCheckForUpdates());
            MakeDisplayCommands();
            MakePreferenceCommands();
            MakeFileCommands();
            MakeProfileCommands();
        }

        // The rows that a sub-dialog changes in the settings (Drawing Window Colors the colours of Appearance, Right-Click Customization
        // the shortcut menus of User Preferences, Hidden Message Settings the answers of Text and fonts), read again after it ended.
        private void RefreshAppearanceRows()
        {
            foreach (
                string label in new[]
                {
                    CadTexts.Get("ui.global-settings.canvas-background"),
                    CadTexts.Get("ui.global-settings.paper"),
                    CadTexts.Get("ui.global-settings.block-editor-background"),
                }
            )
            {
                Row(CadTexts.Get("ui.global-settings.appearance"), label)?.Refresh();
            }

            Row(
                CadTexts.Get("ui.global-settings.text-and-fonts"),
                CadTexts.Get("ui.global-settings.esc-in-the-mtext-editor-with")
            )
                ?.Refresh();
            Row(
                CadTexts.Get("ui.global-settings.text-and-fonts"),
                CadTexts.Get("ui.global-settings.show-the-missing-fonts-dialog-on")
            )
                ?.Refresh();

            foreach (GlobalSettingRow row in Tabs.SelectMany(t => t.Rows))
            {
                row.Refresh();
            }

            RefreshEnabled();
        }

        private void RequestSubDialog(OptionsSubDialog dialog)
        {
            _subDialogFromName = false;
            SubDialogRequested?.Invoke(this, dialog);
        }

        private static GlobalSettingSection Group(string title, params GlobalSettingRow[] rows) =>
            new GlobalSettingSection(title, rows);

        /// <summary>
        /// Lays out the tabs of settings over the rows of the settings being edited, where Where every existing setting goes
        /// says: the rows are those of the categories the window had, the same objects, so that a value typed on a tab is the
        /// value its category holds. The tabs are made again, with the rows, whenever the settings are loaded.
        /// </summary>
        private void BuildTabs()
        {
            var appearance = CadTexts.Get("ui.global-settings.appearance");
            var canvas = CadTexts.Get("ui.global-settings.canvas-and-cursor");
            var units = CadTexts.Get("ui.global-settings.units-and-rounding");
            var text = CadTexts.Get("ui.global-settings.text-and-fonts");
            var save = CadTexts.Get("ui.global-settings.save-and-export");
            GlobalSettingRow tinyText = Row(appearance, CadTexts.Get("ui.global-settings.draw-text-too-small-to-read"));

            Tab(CadTexts.Get("ui.global-settings.display"))
                .SetGroups(
                    DisplayLeft(
                        Row(appearance, CadTexts.Get("ui.global-settings.mode"))
                            .WithCaption(CadTexts.Get("ui.global-settings.color-theme"))
                    ),
                    DisplayRight(tinyText, Row(appearance, CadTexts.Get("ui.global-settings.crosshair-size")))
                );
            Tab(CadTexts.Get("ui.global-settings.open-and-save"))
                .SetGroups(
                    OpenAndSaveLeft(
                        Row(save, CadTexts.Get("ui.global-settings.autosave-every"))
                            .WithCaption(CadTexts.Get("ui.global-settings.minutes-between-saves")),
                        Row(save, CadTexts.Get("ui.global-settings.autosave-format"))
                            .WithCaption(CadTexts.Get("ui.global-settings.automatic-save-format"))
                    ),
                    OpenAndSaveRight()
                );
            Tab(CadTexts.Get("ui.global-settings.plot-and-publish")).SetGroups(PlotLeft(), PlotRight());
            Tab(CadTexts.Get("ui.global-settings.system")).SetGroups(SystemLeft(), SystemRight());
            Tab(CadTexts.Get("ui.global-settings.user-preferences"))
                .SetGroups(UserPreferencesLeft(), UserPreferencesRight());
            Tab(CadTexts.Get("ui.global-settings.drafting"))
                .SetGroups(DraftingLeft(), DraftingRight(Row(canvas, CadTexts.Get("ui.global-settings.aperture"))));
            Tab(CadTexts.Get("ui.global-settings.selection")).SetGroups(SelectionLeft(), SelectionRight());
            Tab("OpenCAD2D")
                .SetGroups(
                    new[]
                    {
                        LanguageGroup(),
                        Group(
                            CadTexts.Get("ui.global-settings.title.interface"),
                            Row(text, CadTexts.Get("ui.global-settings.ui-font"))
                                .WithCaption(CadTexts.Get("ui.global-settings.interface-font"))
                        ),
                        Group(
                            CadTexts.Get("ui.global-settings.colours"),
                            Row(appearance, CadTexts.Get("ui.global-settings.visible-lines-on-dark"))
                                .WithCaption(CadTexts.Get("ui.global-settings.colour-7-on-a-dark-background")),
                            Row(appearance, CadTexts.Get("ui.global-settings.table-indicator"))
                        ),
                        Group(
                            CadTexts.Get("ui.global-settings.title.start-up"),
                            Row(appearance, CadTexts.Get("ui.global-settings.grid"))
                                .WithCaption(CadTexts.Get("ui.global-settings.show-the-grid-at-start-f7"))
                        ),
                        Group(
                            CadTexts.Get("ui.global-settings.zoom-and-pan"),
                            Row(canvas, CadTexts.Get("ui.global-settings.wheel-zoom-factor")),
                            Row(canvas, CadTexts.Get("ui.global-settings.reverse-the-wheel"))
                        ),
                        Group(
                            CadTexts.Get("ui.global-settings.other-programs"),
                            Row(save, CadTexts.Get("ui.global-settings.allow-other-programs-to-connect"))
                                .WithCaption(CadTexts.Get("ui.global-settings.allow-other-programs-to-connect-remote")),
                            Row(save, CadTexts.Get("ui.global-settings.now"))
                        ),
                    },
                    new[]
                    {
                        Group(
                            CadTexts.Get("ui.global-settings.numbers-shown"),
                            Caption(CadTexts.Get("ui.global-settings.units-are-millimetres-throughout-these-change")),
                            Row(units, CadTexts.Get("ui.global-settings.coordinate-decimals")),
                            Row(units, CadTexts.Get("ui.global-settings.thousands-separator")),
                            Row(units, CadTexts.Get("ui.global-settings.decimal-separator")),
                            Row(units, CadTexts.Get("ui.global-settings.decimals"))
                                .WithCaption(CadTexts.Get("ui.global-settings.angle-decimals")),
                            _numbersExample
                        ),
                        Group(
                            CadTexts.Get("ui.global-settings.command-line-and-keys"),
                            Row(canvas, CadTexts.Get("ui.global-settings.f3-toggles-snaps")),
                            Row(canvas, CadTexts.Get("ui.global-settings.command-history-kept"))
                                .WithCaption(CadTexts.Get("ui.global-settings.command-history-kept-lines"))
                        ),
                        Group(
                            CadTexts.Get("ui.global-settings.updates"),
                            Row(save, CadTexts.Get("ui.global-settings.check-for-updates-when-opencad2d-starts")),
                            Row(save, CadTexts.Get("ui.global-settings.check-now"))
                        ),
                    }
                );
        }

        // The language of the window, the first group of the OpenCAD2D tab: each by its own name, which no file translates.
        // Settings that name none show the one in use; Apply and OK take the choice, Cancel leaves it.
        private GlobalSettingSection LanguageGroup()
        {
            GlobalSettings s = _working;
            return Group(
                CadTexts.Get("options.language"),
                Choice(
                    CadTexts.Get("ui.global-settings.display-language"),
                    CadLanguage.All.Select(l => l.Name).ToList(),
                    () => (CadLanguage.Find(s.Language) ?? CadUiLanguage.Current).Name,
                    v => s.Language = CadLanguage.All.First(l => l.Name == v).Tag
                ),
                Caption(CadTexts.Get("ui.global-settings.command-names-stay-in-english"))
            );
        }

        private OptionsTab Tab(string name) => Tabs.First(t => t.Name == name);
    }
}
