using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    // The System, User Preferences, Drafting and Selection tabs of Options as AutoCAD 2021's, and the four dialogs they open: Hidden
    // Message Settings, Right-Click Customization, Field Update Settings and Grip Colors. A control of AutoCAD's that OpenCAD2D does
    // not do is drawn grey, so that the layout is AutoCAD's and nothing moves when it is built.
    public sealed partial class GlobalSettingsViewModel
    {
        private const string UndoCombineKey = "UNDOCTL.COMBINE";
        private const string UndoLayerKey = "UNDOCTL.LAYER";
        private const string FieldEvalName = "FIELDEVAL";

        private static readonly string[] LayoutRegenChoices =
        {
            "Regen when switching layouts",
            "Cache model tab and last layout",
            "Cache model tab and all layouts",
        };

        private static readonly string[] WindowSelectionChoices =
        {
            "Click and click",
            "Press and drag",
            "Both - Automatic detection",
        };

        // The units the insertion scale's lists offer, as AutoCAD's INSUNITS numbers them (0 unitless to 24), and their names.
        private static readonly DxfUnits[] InsertionUnits = Enum.GetValues(typeof(DxfUnits))
            .Cast<DxfUnits>()
            .Where(u => (int)u >= 0 && (int)u <= 24)
            .Distinct()
            .OrderBy(u => (int)u)
            .ToArray();

        private int _lastShortcutMenu = 11;

        /// <summary>Gets the command of Hidden Messages Settings on the System tab: raises <see cref="SubDialogRequested"/>.</summary>
        public ICommand HiddenMessagesCommand { get; private set; }

        /// <summary>Gets the command of Right-click Customization... on the User Preferences tab: raises <see cref="SubDialogRequested"/>.</summary>
        public ICommand RightClickCommand { get; private set; }

        /// <summary>Gets the command of Field Update Settings... on the User Preferences tab: raises <see cref="SubDialogRequested"/>.</summary>
        public ICommand FieldUpdateCommand { get; private set; }

        /// <summary>Gets the command of Grip Colors... on the Selection tab: raises <see cref="SubDialogRequested"/>.</summary>
        public ICommand GripColorsCommand { get; private set; }

        /// <summary>Gets the command of Lineweight Settings... on the User Preferences tab: the LWEIGHT dialog, over the drawing shown; off with no drawing open.</summary>
        public ICommand LineweightSettingsCommand { get; private set; }

        /// <summary>Gets the command of Default Scale List... on the User Preferences tab: the SCALELISTEDIT dialog, over the drawing shown; off with no drawing open.</summary>
        public ICommand ScaleListCommand { get; private set; }

        /// <summary>Gets or sets how the window shows the Lineweight Settings dialog over itself: true when OK was pressed. Null falls back on the main window's.</summary>
        public Func<LineweightSettingsViewModel, bool> ShowLineweightSettings { get; set; }

        /// <summary>Gets or sets how the window shows the Edit Drawing Scales dialog over itself: true when OK was pressed. Null falls back on the main window's.</summary>
        public Func<ScaleListEditViewModel, bool> ShowScaleList { get; set; }

        /// <summary>Gets the logic of Hidden Message Settings, made over the settings being edited each time the dialog is opened (<see cref="BeginSubDialog"/>); null before.</summary>
        public HiddenMessagesViewModel HiddenMessages { get; private set; }

        /// <summary>Gets the logic of Right-Click Customization, made over the settings being edited each time the dialog is opened; null before.</summary>
        public RightClickViewModel RightClick { get; private set; }

        /// <summary>Gets the logic of Field Update Settings, made over FIELDEVAL of the drawing shown each time the dialog is opened; null before.</summary>
        public FieldUpdateViewModel FieldUpdate { get; private set; }

        /// <summary>Gets the logic of Grip Colors, made over the settings being edited each time the dialog is opened; null before.</summary>
        public GripColorsViewModel GripColors { get; private set; }

        private void MakePreferenceCommands()
        {
            HiddenMessagesCommand = new DelegateCommand(_ => RequestSubDialog(OptionsSubDialog.HiddenMessages));
            RightClickCommand = new DelegateCommand(_ => RequestSubDialog(OptionsSubDialog.RightClickCustomization));
            FieldUpdateCommand = new DelegateCommand(_ => RequestSubDialog(OptionsSubDialog.FieldUpdateSettings));
            GripColorsCommand = new DelegateCommand(_ => RequestSubDialog(OptionsSubDialog.GripColors));
            LineweightSettingsCommand = new DelegateCommand(
                _ =>
                    RunDialogCommand(
                        "LWEIGHT",
                        ShowLineweightSettings,
                        d => _model.ShowLineweightSettings = d,
                        () => _model.ShowLineweightSettings
                    ),
                _ => _model.Session != null
            );
            ScaleListCommand = new DelegateCommand(
                _ =>
                    RunDialogCommand(
                        "SCALELISTEDIT",
                        ShowScaleList,
                        d => _model.ShowScaleList = d,
                        () => _model.ShowScaleList
                    ),
                _ => _model.Session != null
            );
        }

        // Runs a command of the drawing shown whose dialog the window shows over Options, not over the main window: the function that
        // shows it is the model's for the length of the command.
        private void RunDialogCommand<T>(
            string command,
            Func<T, bool> show,
            Action<Func<T, bool>> set,
            Func<Func<T, bool>> get
        )
        {
            Func<T, bool> before = get();

            if (show != null)
            {
                set(show);
            }

            try
            {
                _model.Execute(command);
            }
            finally
            {
                set(before);
            }
        }

        /// <summary>Begins Hidden Message Settings, Right-Click Customization, Field Update Settings or Grip Colors, and gives back an undo that puts the settings as they were found.</summary>
        private Action BeginPreferenceDialog(OptionsSubDialog dialog)
        {
            if (dialog == OptionsSubDialog.HiddenMessages)
            {
                bool ask = _working.AskBeforeHidingCommandLine;
                bool shx = _working.ShowMissingShxDialog;
                string text = _working.MTextUnsavedChanges;
                HiddenMessages = new HiddenMessagesViewModel(_working);
                return () =>
                {
                    _working.AskBeforeHidingCommandLine = ask;
                    _working.ShowMissingShxDialog = shx;
                    _working.MTextUnsavedChanges = text;
                };
            }

            if (dialog == OptionsSubDialog.RightClickCustomization)
            {
                int menu = _working.ShortcutMenu;
                int duration = _working.ShortcutMenuDuration;
                RightClick = new RightClickViewModel(_working);
                return () =>
                {
                    _working.ShortcutMenu = menu;
                    _working.ShortcutMenuDuration = duration;
                    RefreshEnabled();
                };
            }

            if (dialog == OptionsSubDialog.FieldUpdateSettings)
            {
                // Held with the drawing's other variables until Apply: put back, a value never typed is not typed now.
                bool typed = _drawingValues.TryGetValue(FieldEvalName, out string value);
                FieldUpdate = new FieldUpdateViewModel(
                    () => int.Parse(DrawingValue(FieldEvalName, "31"), CultureInfo.InvariantCulture),
                    v => _drawingValues[FieldEvalName] = v.ToString(CultureInfo.InvariantCulture),
                    _model.Session != null
                );
                return () =>
                {
                    if (typed)
                    {
                        _drawingValues[FieldEvalName] = value;
                    }
                    else
                    {
                        _drawingValues.Remove(FieldEvalName);
                    }
                };
            }

            // Grip Colors: the four variables, as they were kept; one never kept is not kept now.
            var kept = new[] { "GRIPCOLOR", "GRIPHOVER", "GRIPHOT", "GRIPCONTOUR" }
                .Select(name => new
                {
                    Name = name,
                    Had = _working.SavedVariables.TryGetValue(name, out string was),
                    Was = was,
                })
                .ToList();
            GripColors = new GripColorsViewModel(_working);
            return () =>
            {
                foreach (var one in kept)
                {
                    if (one.Had)
                    {
                        _working.SavedVariables[one.Name] = one.Was;
                    }
                    else
                    {
                        _working.SavedVariables.Remove(one.Name);
                    }
                }
            };
        }

        // ---- Rows over the drawing's own variables that Options holds until Apply, beside those of the other tabs.

        private GlobalSettingRow DrawingBit(string label, string name, int fallback, int bit) =>
            Toggle(
                    label,
                    () => (DrawingWhole(name, fallback) & bit) != 0,
                    v =>
                    {
                        int now = DrawingWhole(name, fallback);
                        _drawingValues[name] = (v ? now | bit : now & ~bit).ToString(CultureInfo.InvariantCulture);
                    }
                )
                .EnabledWhen(() => _model.Session != null);

        private GlobalSettingRow DrawingRadios(string label, string name, int fallback, params string[] choices) =>
            Radios(
                    label,
                    choices,
                    () => DrawingWhole(name, fallback),
                    v => _drawingValues[name] = v.ToString(CultureInfo.InvariantCulture)
                )
                .EnabledWhen(() => _model.Session != null);

        private int DrawingWhole(string name, int fallback) =>
            int.TryParse(
                DrawingValue(name, fallback.ToString(CultureInfo.InvariantCulture)),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out int value
            )
                ? value
                : fallback;

        // The value of UNDO Control's two settings, read from the drawing shown: they have no variable of their own that can be set.
        private string UndoSetting(string key)
        {
            CadDocument document = _model.Session?.Document;
            return document != null && (key == UndoCombineKey ? document.UndoCombine : document.UndoLayer) ? "1" : "0";
        }

        private GlobalSettingRow UndoToggle(string label, string key) =>
            Toggle(
                    label,
                    () => (_drawingValues.TryGetValue(key, out string typed) ? typed : UndoSetting(key)) == "1",
                    v => _drawingValues[key] = v ? "1" : "0"
                )
                .EnabledWhen(() => _model.Session != null);

        private static GlobalSettingRow GreyChosenRadios(string label, int chosen, params string[] choices) =>
            new GlobalSettingRow(
                GlobalSettingKind.Radios,
                label,
                null,
                () => string.Empty,
                null,
                null,
                choices,
                choices.Select((c, i) => new GlobalSettingCheck(c, () => i == chosen, on => { }, label)).ToList()
            ).Unavailable();

        // ---- The System tab

        private IReadOnlyList<GlobalSettingSection> SystemLeft() =>
            new[]
            {
                Group(
                    "Hardware Acceleration",
                    Buttons("Graphics Performance", Button("Graphics Performance", null)),
                    GreyToggle("Automatically check for certification update", false)
                ),
                Group(
                    "Current Pointing Device",
                    GreyChoice("Current pointing device", "Current System Pointing Device").WithCaption(string.Empty),
                    Caption("Accept input from:"),
                    GreyChosenRadios("Accept input from", 1, "Digitizer only", "Digitizer and mouse")
                ),
                Group("Touch Experience", GreyToggle("Display touch mode ribbon panel", false)),
                Group("Layout Regen Options", DrawingRadios("Layout regen", "LAYOUTREGENCTL", 2, LayoutRegenChoices)),
            };

        private IReadOnlyList<GlobalSettingSection> SystemRight()
        {
            GlobalSettings s = _working;
            return new[]
            {
                Group(
                    "General Options",
                    Buttons("Hidden messages", Button("Hidden Messages Settings", HiddenMessagesCommand)),
                    GreyToggle("Display OLE Text Size Dialog", false),
                    Toggle("Beep on error in user input", () => s.BeepOnError, v => s.BeepOnError = v),
                    GreyToggle("Allow long symbol names", true).InTheDrawing()
                ),
                Group("Help", GreyToggle("Access online content when available", false)),
                Group("InfoCenter", Buttons("Balloon notifications", Button("Balloon Notifications...", null))),
                Group("Security", Buttons("Security", Button("Security Options...", SecurityOptionsCommand))),
                Group(
                    "dbConnect Options",
                    GreyToggle("Store Links index in drawing file", false),
                    GreyToggle("Open tables in read-only mode", false)
                ),
            };
        }

        // ---- The User Preferences tab

        private GlobalSettingRow UnitChoice(string label, string name)
        {
            IReadOnlyList<string> names = InsertionUnits.Select(BlockNumbers.UnitName).ToList();
            return Choice(
                label,
                names,
                () =>
                {
                    int index = Array.FindIndex(InsertionUnits, u => (int)u == AppWhole(name, 1));
                    return names[Math.Max(0, index)];
                },
                v => SetApp(name, (int)InsertionUnits[Math.Max(0, names.ToList().IndexOf(v))])
            );
        }

        private IReadOnlyList<GlobalSettingSection> UserPreferencesLeft()
        {
            GlobalSettings s = _working;

            if (s.ShortcutMenu != 0)
            {
                _lastShortcutMenu = s.ShortcutMenu;
            }

            GlobalSettingRow menus = Toggle(
                "Shortcut menus in drawing area",
                () => s.ShortcutMenu != 0,
                v =>
                {
                    if (!v && s.ShortcutMenu != 0)
                    {
                        _lastShortcutMenu = s.ShortcutMenu;
                    }

                    s.ShortcutMenu = v ? _lastShortcutMenu : 0;
                }
            );
            return new[]
            {
                Group(
                    "Windows Standard Behavior",
                    AppToggle("Double click editing", "DBLCLKEDIT", true),
                    menus,
                    Buttons("Right-click", Button("Right-click Customization...", RightClickCommand))
                        .EnabledWhen(() => s.ShortcutMenu != 0)
                ),
                Group(
                    "Insertion scale",
                    Caption("Default settings when units are set to unitless:"),
                    UnitChoice("Source content units", "INSUNITSDEFSOURCE"),
                    UnitChoice("Target drawing units", "INSUNITSDEFTARGET")
                ),
                Group(
                    "Hyperlink",
                    AppToggle("Display hyperlink cursor, tooltip, and shortcut menu", "HYPERLINKOPTIONS", true)
                ),
                Group(
                    "Fields",
                    AppToggle("Display background of fields", "FIELDDISPLAY", true),
                    Buttons("Field update", Button("Field Update Settings...", FieldUpdateCommand))
                ),
            };
        }

        private IReadOnlyList<GlobalSettingSection> UserPreferencesRight() =>
            new[]
            {
                Group(
                    "Priority for Coordinate Data Entry",
                    AppRadios(
                        "Coordinate data entry",
                        "OSNAPCOORD",
                        2,
                        "Running object snap",
                        "Keyboard entry",
                        "Keyboard entry except scripts"
                    )
                ),
                Group(
                    "Associative Dimensioning",
                    Toggle(
                            "Make new dimensions associative",
                            () => DrawingWhole("DIMASSOC", 2) == 2,
                            v => _drawingValues["DIMASSOC"] = v ? "2" : "1"
                        )
                        .InTheDrawing()
                        .EnabledWhen(() => _model.Session != null)
                ),
                Group(
                    "Undo/Redo",
                    UndoToggle("Combine zoom and pan commands", UndoCombineKey),
                    UndoToggle("Combine layer property change", UndoLayerKey)
                ),
                Group(
                    string.Empty,
                    Buttons("Block Editor", Button("Block Editor Settings...", null)),
                    Buttons("Lineweights", Button("Lineweight Settings...", LineweightSettingsCommand)),
                    Buttons("Scale list", Button("Default Scale List...", ScaleListCommand)),
                    Buttons("Aliases and keys", Button("Command Aliases and Keys...", CommandAliasesCommand)).Own()
                ),
            };

        // ---- The Drafting tab

        private IReadOnlyList<GlobalSettingSection> DraftingLeft() =>
            new[]
            {
                Group(
                    "AutoSnap Settings",
                    AppBit("Marker", "AUTOSNAP", 63, 1),
                    AppBit("Magnet", "AUTOSNAP", 63, 4),
                    AppBit("Display AutoSnap tooltip", "AUTOSNAP", 63, 2),
                    AppToggle("Display AutoSnap aperture box", "APBOX", false),
                    Buttons("AutoSnap colors", Button("Colors...", AutoSnapColorsCommand))
                ),
                Group(
                    "AutoSnap Marker Size",
                    Number(
                            "AutoSnap Marker Size",
                            null,
                            () => AppWhole("AUTOSNAPSIZE", 5),
                            v => SetApp("AUTOSNAPSIZE", Within(Whole(v), 1, 20))
                        )
                        .WithCaption(string.Empty)
                        .WithSlider(1, 20)
                ),
                Group(
                    "Object Snap Options",
                    DrawingBit("Ignore hatch objects", "OSOPTIONS", 3, 1),
                    DrawingBit("Ignore dimension extension lines", "OSOPTIONS", 3, 4),
                    GreyToggle("Ignore negative Z object snaps for Dynamic UCS", true),
                    GreyToggle("Replace Z value with current elevation", false)
                ),
            };

        private IReadOnlyList<GlobalSettingSection> DraftingRight(GlobalSettingRow aperture)
        {
            GlobalSettings s = _working;
            return new[]
            {
                Group(
                    "AutoTrack Settings",
                    Toggle(
                        "Display polar tracking vector",
                        () => (AppWhole("TRACKPATH", 0) & 2) == 0,
                        v => SetApp("TRACKPATH", v ? AppWhole("TRACKPATH", 0) & ~2 : AppWhole("TRACKPATH", 0) | 2)
                    ),
                    Toggle(
                        "Display full-screen tracking vector",
                        () => (AppWhole("TRACKPATH", 0) & 1) == 0,
                        v => SetApp("TRACKPATH", v ? AppWhole("TRACKPATH", 0) & ~1 : AppWhole("TRACKPATH", 0) | 1)
                    ),
                    AppBit("Display AutoTrack tooltip", "AUTOSNAP", 63, 32)
                ),
                Group(
                    "Alignment Point Acquisition",
                    Radios(
                        "Alignment point acquisition",
                        new[] { "Automatic", "Shift to acquire" },
                        () => (s.PolarMode & 8) != 0 ? 1 : 0,
                        v => s.PolarMode = v == 1 ? s.PolarMode | 8 : s.PolarMode & ~8
                    )
                ),
                Group("Aperture Size", aperture.WithCaption(string.Empty).WithSlider(1, 50)),
                Group(
                    string.Empty,
                    Buttons("Drafting tooltip", Button("Drafting Tooltip Settings...", null)),
                    Buttons("Lights glyph", Button("Lights Glyph Settings...", null)),
                    Buttons("Cameras glyph", Button("Cameras Glyph Settings...", null))
                ),
            };
        }

        // ---- The Selection tab

        private IReadOnlyList<GlobalSettingSection> SelectionLeft()
        {
            const string appearance = "Appearance";
            const string canvas = "Canvas and cursor";
            return new[]
            {
                Group("Pickbox size", Row(appearance, "Pickbox").WithCaption(string.Empty).WithSlider(0, 50)),
                Group(
                    "Selection modes",
                    Row(canvas, "Select first, then command").WithCaption("Noun/verb selection"),
                    Toggle(
                        "Use Shift to add to selection",
                        () => AppWhole("PICKADD", 2) == 0,
                        v => SetApp("PICKADD", v ? 0 : 2)
                    ),
                    AppBit("Object grouping", "PICKSTYLE", 1, 1),
                    AppBit("Associative Hatch", "PICKSTYLE", 1, 2),
                    Row(canvas, "Window, left to right").WithCaption("Implied windowing"),
                    AppBit("Allow press and drag on object", "PICKAUTO", 5, 2),
                    AppBit("Allow press and drag for Lasso", "PICKAUTO", 5, 4),
                    Caption("Window selection method:"),
                    AppChoice("Window selection method", "PICKDRAG", 2, WindowSelectionChoices)
                        .WithCaption(string.Empty),
                    Number(
                            "Object limit for Properties palette",
                            null,
                            () => AppWhole("PROPOBJLIMIT", 25000),
                            v => SetApp("PROPOBJLIMIT", Within(Whole(v), 0, 32767))
                        )
                        .WithCaption("Object limit for Properties palette")
                ),
                Group(
                    "Selection effect color",
                    Row(appearance, "Selected objects").WithCaption("Selection effect color")
                ),
                Group("Ribbon options", Buttons("Contextual tab states", Button("Contextual Tab States...", null))),
            };
        }

        private IReadOnlyList<GlobalSettingSection> SelectionRight()
        {
            const string appearance = "Appearance";
            const string canvas = "Canvas and cursor";
            GlobalSettings s = _working;
            return new[]
            {
                Group("Grip size", Row(appearance, "Grip size").WithCaption(string.Empty).WithSlider(1, 20)),
                Group(
                    "Grips",
                    Buttons("Grip colors", Button("Grip Colors...", GripColorsCommand)),
                    Toggle(
                        "Show grips",
                        () => AppWhole("GRIPS", 2) != 0,
                        v => SetApp("GRIPS", v ? (AppWhole("GRIPS", 2) != 0 ? AppWhole("GRIPS", 2) : 2) : 0)
                    ),
                    AppToggle("Show grips within blocks", "GRIPBLOCK", false),
                    AppToggle("Show grip tips", "GRIPTIPS", true),
                    Toggle(
                        "Show dynamic grip menu",
                        () => (s.GripMultifunctional & 2) != 0,
                        v => s.GripMultifunctional = v ? s.GripMultifunctional | 2 : s.GripMultifunctional & ~2
                    ),
                    Toggle(
                        "Allow Ctrl+cycling behavior",
                        () => (s.GripMultifunctional & 1) != 0,
                        v => s.GripMultifunctional = v ? s.GripMultifunctional | 1 : s.GripMultifunctional & ~1
                    ),
                    GreyToggle("Show single grip on groups", true),
                    GreyToggle("Show bounding box on groups", true),
                    Number(
                            "Object selection limit for display of grips",
                            null,
                            () => AppWhole("GRIPOBJLIMIT", 100),
                            v => SetApp("GRIPOBJLIMIT", Within(Whole(v), 0, 32767))
                        )
                        .WithCaption("Object selection limit for display of grips")
                ),
                Group(
                    "Preview",
                    Caption("Selection preview"),
                    Row(canvas, "Selection preview: when a command is active").WithCaption("When a command is active"),
                    Row(canvas, "Selection preview: when no command is active")
                        .WithCaption("When no command is active"),
                    Buttons("Visual effect", Button("Visual Effect Settings...", null)),
                    GreyToggle("Command preview", false),
                    GreyToggle("Property preview", false)
                ),
            };
        }
    }
}
