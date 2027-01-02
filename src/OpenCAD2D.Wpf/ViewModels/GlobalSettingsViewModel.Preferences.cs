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
            CadTexts.Get("ui.global-settings.regen-when-switching-layouts"),
            CadTexts.Get("ui.global-settings.cache-model-tab-and-last-layout"),
            CadTexts.Get("ui.global-settings.cache-model-tab-and-all-layouts"),
        };

        private static readonly string[] WindowSelectionChoices =
        {
            CadTexts.Get("ui.global-settings.click-and-click"),
            CadTexts.Get("ui.global-settings.press-and-drag"),
            CadTexts.Get("ui.global-settings.both-automatic-detection"),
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
            // Shown from their view models over Options, as AutoCAD's Options buttons show them: no command is run or fed.
            LineweightSettingsCommand = new DelegateCommand(
                _ => _model.EditLineweightSettings(ShowLineweightSettings ?? _model.ShowLineweightSettings),
                _ => _model.Session != null
            );
            ScaleListCommand = new DelegateCommand(
                _ => _model.EditScaleList(ShowScaleList ?? _model.ShowScaleList),
                _ => _model.Session != null
            );
        }

        /// <summary>Begins Hidden Message Settings, Right-Click Customization, Field Update Settings or Grip Colors, and gives back an undo that puts the settings as they were found.</summary>
        private Action BeginPreferenceDialog(OptionsSubDialog dialog)
        {
            if (dialog == OptionsSubDialog.HiddenMessages)
            {
                bool ask = _working.AskBeforeHidingCommandLine;
                bool shx = _working.ShowMissingShxDialog;
                string text = _working.MTextUnsavedChanges;
                string layer = _working.CurrentLayerOff;
                HiddenMessages = new HiddenMessagesViewModel(_working);
                return () =>
                {
                    _working.AskBeforeHidingCommandLine = ask;
                    _working.ShowMissingShxDialog = shx;
                    _working.MTextUnsavedChanges = text;
                    _working.CurrentLayerOff = layer;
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
                    CadTexts.Get("ui.global-settings.hardware-acceleration"),
                    Buttons(
                        CadTexts.Get("ui.global-settings.graphics-performance"),
                        Button(CadTexts.Get("ui.global-settings.graphics-performance"), null)
                    ),
                    GreyToggle(CadTexts.Get("ui.global-settings.automatically-check-for-certification-update"), false)
                ),
                Group(
                    CadTexts.Get("ui.global-settings.current-pointing-device-2"),
                    GreyChoice(
                            CadTexts.Get("ui.global-settings.current-pointing-device"),
                            CadTexts.Get("ui.global-settings.current-system-pointing-device")
                        )
                        .WithCaption(string.Empty),
                    Caption(CadTexts.Get("ui.global-settings.accept-input-from")),
                    GreyChosenRadios(
                        CadTexts.Get("ui.global-settings.accept-input-from-2"),
                        1,
                        CadTexts.Get("ui.global-settings.digitizer-only"),
                        CadTexts.Get("ui.global-settings.digitizer-and-mouse")
                    )
                ),
                Group(
                    CadTexts.Get("ui.global-settings.title.touch-experience"),
                    GreyToggle(CadTexts.Get("ui.global-settings.display-touch-mode-ribbon-panel"), false)
                ),
                Group(
                    CadTexts.Get("ui.global-settings.title.layout-regen-options"),
                    DrawingRadios(
                        CadTexts.Get("ui.global-settings.layout-regen"),
                        "LAYOUTREGENCTL",
                        2,
                        LayoutRegenChoices
                    )
                ),
            };

        private IReadOnlyList<GlobalSettingSection> SystemRight()
        {
            GlobalSettings s = _working;
            return new[]
            {
                Group(
                    CadTexts.Get("ui.global-settings.general-options"),
                    Buttons(
                        CadTexts.Get("ui.global-settings.hidden-messages"),
                        Button(CadTexts.Get("ui.global-settings.hidden-messages-settings"), HiddenMessagesCommand)
                    ),
                    GreyToggle(CadTexts.Get("ui.global-settings.display-ole-text-size-dialog"), false),
                    Toggle(
                        CadTexts.Get("ui.global-settings.beep-on-error-in-user-input"),
                        () => s.BeepOnError,
                        v => s.BeepOnError = v
                    ),
                    GreyToggle(CadTexts.Get("ui.global-settings.allow-long-symbol-names"), true).InTheDrawing()
                ),
                Group(
                    CadTexts.Get("ui.global-settings.title.help"),
                    Toggle(
                        CadTexts.Get("ui.global-settings.access-online-content-when-available"),
                        () => s.AccessOnlineContent,
                        v => s.AccessOnlineContent = v
                    )
                ),
                Group(
                    "InfoCenter",
                    Buttons(
                        CadTexts.Get("ui.global-settings.balloon-notifications"),
                        Button(CadTexts.Get("ui.global-settings.balloon-notifications-2"), null)
                    )
                ),
                Group(
                    CadTexts.Get("ui.global-settings.title.security"),
                    Buttons(
                        CadTexts.Get("ui.global-settings.security"),
                        Button(CadTexts.Get("ui.global-settings.security-options"), SecurityOptionsCommand)
                    )
                ),
                Group(
                    CadTexts.Get("ui.global-settings.dbconnect-options"),
                    GreyToggle(CadTexts.Get("ui.global-settings.store-links-index-in-drawing-file"), false),
                    GreyToggle(CadTexts.Get("ui.global-settings.open-tables-in-read-only-mode"), false)
                ),
            };
        }

        // ---- The User Preferences tab

        // A unit by the engine's name of it (BlockNumbers.UnitName), by key so that the list is shown in the language.
        private static string UnitText(DxfUnits units)
        {
            switch (units)
            {
                case DxfUnits.Undefined:
                    return CadTexts.Get("ui.global-settings.units.undefined");
                case DxfUnits.Inches:
                    return CadTexts.Get("ui.global-settings.units.inches");
                case DxfUnits.Feet:
                    return CadTexts.Get("ui.global-settings.units.feet");
                case DxfUnits.Miles:
                    return CadTexts.Get("ui.global-settings.units.miles");
                case DxfUnits.Millimeters:
                    return CadTexts.Get("ui.global-settings.units.millimeters");
                case DxfUnits.Centimeters:
                    return CadTexts.Get("ui.global-settings.units.centimeters");
                case DxfUnits.Meters:
                    return CadTexts.Get("ui.global-settings.units.meters");
                case DxfUnits.Kilometers:
                    return CadTexts.Get("ui.global-settings.units.kilometers");
                case DxfUnits.MicroInches:
                    return CadTexts.Get("ui.global-settings.units.microinches");
                case DxfUnits.Mils:
                    return CadTexts.Get("ui.global-settings.units.mils");
                case DxfUnits.Yards:
                    return CadTexts.Get("ui.global-settings.units.yards");
                case DxfUnits.Angstroms:
                    return CadTexts.Get("ui.global-settings.units.angstroms");
                case DxfUnits.Nanometers:
                    return CadTexts.Get("ui.global-settings.units.nanometers");
                case DxfUnits.Microns:
                    return CadTexts.Get("ui.global-settings.units.microns");
                case DxfUnits.Decimeters:
                    return CadTexts.Get("ui.global-settings.units.decimeters");
                case DxfUnits.Dekameters:
                    return CadTexts.Get("ui.global-settings.units.dekameters");
                case DxfUnits.Hectometers:
                    return CadTexts.Get("ui.global-settings.units.hectometers");
                case DxfUnits.Gigameters:
                    return CadTexts.Get("ui.global-settings.units.gigameters");
                case DxfUnits.Astronomical:
                    return CadTexts.Get("ui.global-settings.units.astronomical");
                case DxfUnits.LightYears:
                    return CadTexts.Get("ui.global-settings.units.light-years");
                case DxfUnits.Parsecs:
                    return CadTexts.Get("ui.global-settings.units.parsecs");
                case DxfUnits.USSurveyFeet:
                    return CadTexts.Get("ui.global-settings.units.us-survey-feet");
                case DxfUnits.USSurveyInch:
                    return CadTexts.Get("ui.global-settings.units.us-survey-inch");
                case DxfUnits.USSurveyYard:
                    return CadTexts.Get("ui.global-settings.units.us-survey-yard");
                case DxfUnits.USSurveyMile:
                    return CadTexts.Get("ui.global-settings.units.us-survey-mile");
                default:
                    return BlockNumbers.UnitName(units);
            }
        }

        private GlobalSettingRow UnitChoice(string label, string name)
        {
            IReadOnlyList<string> names = InsertionUnits.Select(UnitText).ToList();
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
                CadTexts.Get("ui.global-settings.shortcut-menus-in-drawing-area"),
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
                    CadTexts.Get("ui.global-settings.windows-standard-behavior"),
                    AppToggle(CadTexts.Get("ui.global-settings.double-click-editing"), "DBLCLKEDIT", true),
                    menus,
                    Buttons(
                            CadTexts.Get("ui.global-settings.right-click"),
                            Button(CadTexts.Get("ui.global-settings.right-click-customization"), RightClickCommand)
                        )
                        .EnabledWhen(() => s.ShortcutMenu != 0)
                ),
                Group(
                    CadTexts.Get("ui.global-settings.insertion-scale"),
                    Caption(CadTexts.Get("ui.global-settings.default-settings-when-units-are-set")),
                    UnitChoice(CadTexts.Get("ui.global-settings.source-content-units"), "INSUNITSDEFSOURCE"),
                    UnitChoice(CadTexts.Get("ui.global-settings.target-drawing-units"), "INSUNITSDEFTARGET")
                ),
                Group(
                    CadTexts.Get("ui.global-settings.title.hyperlink"),
                    AppToggle(
                        CadTexts.Get("ui.global-settings.display-hyperlink-cursor-tooltip-and-shortcut"),
                        "HYPERLINKOPTIONS",
                        true
                    )
                ),
                Group(
                    CadTexts.Get("ui.global-settings.fields"),
                    AppToggle(CadTexts.Get("ui.global-settings.display-background-of-fields"), "FIELDDISPLAY", true),
                    Buttons(
                        CadTexts.Get("ui.global-settings.field-update"),
                        Button(CadTexts.Get("ui.global-settings.field-update-settings"), FieldUpdateCommand)
                    )
                ),
            };
        }

        private IReadOnlyList<GlobalSettingSection> UserPreferencesRight() =>
            new[]
            {
                Group(
                    CadTexts.Get("ui.global-settings.title.priority-for-coordinate-data-entry"),
                    AppRadios(
                        CadTexts.Get("ui.global-settings.coordinate-data-entry"),
                        "OSNAPCOORD",
                        2,
                        CadTexts.Get("ui.global-settings.running-object-snap"),
                        CadTexts.Get("ui.global-settings.keyboard-entry"),
                        CadTexts.Get("ui.global-settings.keyboard-entry-except-scripts")
                    )
                ),
                Group(
                    CadTexts.Get("ui.global-settings.title.associative-dimensioning"),
                    Toggle(
                            CadTexts.Get("ui.global-settings.make-new-dimensions-associative"),
                            () => DrawingWhole("DIMASSOC", 2) == 2,
                            v => _drawingValues["DIMASSOC"] = v ? "2" : "1"
                        )
                        .InTheDrawing()
                        .EnabledWhen(() => _model.Session != null)
                ),
                Group(
                    CadTexts.Get("ui.global-settings.undo-redo"),
                    UndoToggle(CadTexts.Get("ui.global-settings.combine-zoom-and-pan-commands"), UndoCombineKey),
                    UndoToggle(CadTexts.Get("ui.global-settings.combine-layer-property-change"), UndoLayerKey)
                ),
                Group(
                    string.Empty,
                    Buttons(
                        CadTexts.Get("ui.global-settings.block-editor"),
                        Button(CadTexts.Get("ui.global-settings.block-editor-settings"), null)
                    ),
                    Buttons(
                        CadTexts.Get("ui.global-settings.lineweights"),
                        Button(CadTexts.Get("ui.global-settings.lineweight-settings"), LineweightSettingsCommand)
                    ),
                    Buttons(
                        CadTexts.Get("ui.global-settings.scale-list"),
                        Button(CadTexts.Get("ui.global-settings.default-scale-list"), ScaleListCommand)
                    ),
                    Buttons(
                            CadTexts.Get("ui.global-settings.aliases-and-keys"),
                            Button(CadTexts.Get("ui.global-settings.command-aliases-and-keys"), CommandAliasesCommand)
                        )
                        .Own()
                ),
            };

        // ---- The Drafting tab

        private IReadOnlyList<GlobalSettingSection> DraftingLeft() =>
            new[]
            {
                Group(
                    CadTexts.Get("ui.global-settings.autosnap-settings"),
                    AppBit(CadTexts.Get("ui.global-settings.marker"), "AUTOSNAP", 63, 1),
                    AppBit(CadTexts.Get("ui.global-settings.magnet"), "AUTOSNAP", 63, 4),
                    AppBit(CadTexts.Get("ui.global-settings.display-autosnap-tooltip"), "AUTOSNAP", 63, 2),
                    AppToggle(CadTexts.Get("ui.global-settings.display-autosnap-aperture-box"), "APBOX", false),
                    Buttons(
                        CadTexts.Get("ui.global-settings.autosnap-colors"),
                        Button(CadTexts.Get("ui.global-settings.colors"), AutoSnapColorsCommand)
                    )
                ),
                Group(
                    CadTexts.Get("ui.global-settings.title.autosnap-marker-size"),
                    Number(
                            CadTexts.Get("ui.global-settings.autosnap-marker-size"),
                            null,
                            () => AppWhole("AUTOSNAPSIZE", 5),
                            v => SetApp("AUTOSNAPSIZE", Within(Whole(v), 1, 20))
                        )
                        .WithCaption(string.Empty)
                        .WithSlider(1, 20)
                ),
                Group(
                    CadTexts.Get("ui.global-settings.object-snap-options"),
                    DrawingBit(CadTexts.Get("ui.global-settings.ignore-hatch-objects"), "OSOPTIONS", 3, 1),
                    DrawingBit(CadTexts.Get("ui.global-settings.ignore-dimension-extension-lines"), "OSOPTIONS", 3, 4),
                    GreyToggle(CadTexts.Get("ui.global-settings.ignore-negative-z-object-snaps-for"), true),
                    GreyToggle(CadTexts.Get("ui.global-settings.replace-z-value-with-current-elevation"), false)
                ),
            };

        private IReadOnlyList<GlobalSettingSection> DraftingRight(GlobalSettingRow aperture)
        {
            GlobalSettings s = _working;
            return new[]
            {
                Group(
                    CadTexts.Get("ui.global-settings.autotrack-settings"),
                    Toggle(
                        CadTexts.Get("ui.global-settings.display-polar-tracking-vector"),
                        () => (AppWhole("TRACKPATH", 0) & 2) == 0,
                        v => SetApp("TRACKPATH", v ? AppWhole("TRACKPATH", 0) & ~2 : AppWhole("TRACKPATH", 0) | 2)
                    ),
                    Toggle(
                        CadTexts.Get("ui.global-settings.display-full-screen-tracking-vector"),
                        () => (AppWhole("TRACKPATH", 0) & 1) == 0,
                        v => SetApp("TRACKPATH", v ? AppWhole("TRACKPATH", 0) & ~1 : AppWhole("TRACKPATH", 0) | 1)
                    ),
                    AppBit(CadTexts.Get("ui.global-settings.display-autotrack-tooltip"), "AUTOSNAP", 63, 32)
                ),
                Group(
                    CadTexts.Get("ui.global-settings.title.alignment-point-acquisition"),
                    Radios(
                        CadTexts.Get("ui.global-settings.alignment-point-acquisition"),
                        new[]
                        {
                            CadTexts.Get("ui.global-settings.automatic-2"),
                            CadTexts.Get("ui.global-settings.shift-to-acquire"),
                        },
                        () => (s.PolarMode & 8) != 0 ? 1 : 0,
                        v => s.PolarMode = v == 1 ? s.PolarMode | 8 : s.PolarMode & ~8
                    )
                ),
                Group(
                    CadTexts.Get("ui.global-settings.title.aperture-size"),
                    aperture.WithCaption(string.Empty).WithSlider(1, 50)
                ),
                Group(
                    string.Empty,
                    Buttons(
                        CadTexts.Get("ui.global-settings.drafting-tooltip"),
                        Button(CadTexts.Get("ui.global-settings.drafting-tooltip-settings"), null)
                    ),
                    Buttons(
                        CadTexts.Get("ui.global-settings.lights-glyph"),
                        Button(CadTexts.Get("ui.global-settings.lights-glyph-settings"), null)
                    ),
                    Buttons(
                        CadTexts.Get("ui.global-settings.cameras-glyph"),
                        Button(CadTexts.Get("ui.global-settings.cameras-glyph-settings"), null)
                    )
                ),
            };
        }

        // ---- The Selection tab

        private IReadOnlyList<GlobalSettingSection> SelectionLeft()
        {
            var appearance = CadTexts.Get("ui.global-settings.appearance");
            var canvas = CadTexts.Get("ui.global-settings.canvas-and-cursor");
            return new[]
            {
                Group(
                    CadTexts.Get("ui.global-settings.title.pickbox-size"),
                    Row(appearance, CadTexts.Get("ui.global-settings.pickbox"))
                        .WithCaption(string.Empty)
                        .WithSlider(0, 50)
                ),
                Group(
                    CadTexts.Get("ui.global-settings.selection-modes"),
                    Row(canvas, CadTexts.Get("ui.global-settings.select-first-then-command"))
                        .WithCaption(CadTexts.Get("ui.global-settings.noun-verb-selection")),
                    Toggle(
                        CadTexts.Get("ui.global-settings.use-shift-to-add-to-selection"),
                        () => AppWhole("PICKADD", 2) == 0,
                        v => SetApp("PICKADD", v ? 0 : 2)
                    ),
                    AppBit(CadTexts.Get("ui.global-settings.object-grouping"), "PICKSTYLE", 1, 1),
                    AppBit(CadTexts.Get("ui.global-settings.associative-hatch"), "PICKSTYLE", 1, 2),
                    Row(canvas, CadTexts.Get("ui.global-settings.window-left-to-right"))
                        .WithCaption(CadTexts.Get("ui.global-settings.implied-windowing")),
                    AppBit(CadTexts.Get("ui.global-settings.allow-press-and-drag-on-object"), "PICKAUTO", 5, 2),
                    AppBit(CadTexts.Get("ui.global-settings.allow-press-and-drag-for-lasso"), "PICKAUTO", 5, 4),
                    Caption(CadTexts.Get("ui.global-settings.window-selection-method")),
                    AppChoice(
                            CadTexts.Get("ui.global-settings.window-selection-method-2"),
                            "PICKDRAG",
                            2,
                            WindowSelectionChoices
                        )
                        .WithCaption(string.Empty),
                    Number(
                            CadTexts.Get("ui.global-settings.object-limit-for-properties-palette"),
                            null,
                            () => AppWhole("PROPOBJLIMIT", 25000),
                            v => SetApp("PROPOBJLIMIT", Within(Whole(v), 0, 32767))
                        )
                        .WithCaption(CadTexts.Get("ui.global-settings.object-limit-for-properties-palette"))
                ),
                Group(
                    CadTexts.Get("ui.global-settings.title.selection-effect-color"),
                    Row(appearance, CadTexts.Get("ui.global-settings.selected-objects"))
                        .WithCaption(CadTexts.Get("ui.global-settings.selection-effect-color"))
                ),
                Group(
                    CadTexts.Get("ui.global-settings.title.ribbon-options"),
                    Buttons(
                        CadTexts.Get("ui.global-settings.contextual-tab-states"),
                        Button(CadTexts.Get("ui.global-settings.contextual-tab-states-2"), null)
                    )
                ),
            };
        }

        private IReadOnlyList<GlobalSettingSection> SelectionRight()
        {
            var appearance = CadTexts.Get("ui.global-settings.appearance");
            var canvas = CadTexts.Get("ui.global-settings.canvas-and-cursor");
            GlobalSettings s = _working;
            return new[]
            {
                Group(
                    CadTexts.Get("ui.global-settings.title.grip-size"),
                    Row(appearance, CadTexts.Get("ui.global-settings.grip-size"))
                        .WithCaption(string.Empty)
                        .WithSlider(1, 20)
                ),
                Group(
                    CadTexts.Get("ui.global-settings.grips"),
                    Buttons(
                        CadTexts.Get("ui.global-settings.grip-colors"),
                        Button(CadTexts.Get("ui.global-settings.grip-colors-2"), GripColorsCommand)
                    ),
                    Toggle(
                        CadTexts.Get("ui.global-settings.show-grips"),
                        () => AppWhole("GRIPS", 2) != 0,
                        v => SetApp("GRIPS", v ? (AppWhole("GRIPS", 2) != 0 ? AppWhole("GRIPS", 2) : 2) : 0)
                    ),
                    AppToggle(CadTexts.Get("ui.global-settings.show-grips-within-blocks"), "GRIPBLOCK", false),
                    AppToggle(CadTexts.Get("ui.global-settings.show-grip-tips"), "GRIPTIPS", true),
                    Toggle(
                        CadTexts.Get("ui.global-settings.show-dynamic-grip-menu"),
                        () => (s.GripMultifunctional & 2) != 0,
                        v => s.GripMultifunctional = v ? s.GripMultifunctional | 2 : s.GripMultifunctional & ~2
                    ),
                    Toggle(
                        CadTexts.Get("ui.global-settings.allow-ctrl-cycling-behavior"),
                        () => (s.GripMultifunctional & 1) != 0,
                        v => s.GripMultifunctional = v ? s.GripMultifunctional | 1 : s.GripMultifunctional & ~1
                    ),
                    GreyToggle(CadTexts.Get("ui.global-settings.show-single-grip-on-groups"), true),
                    GreyToggle(CadTexts.Get("ui.global-settings.show-bounding-box-on-groups"), true),
                    Number(
                            CadTexts.Get("ui.global-settings.object-selection-limit-for-display-of"),
                            null,
                            () => AppWhole("GRIPOBJLIMIT", 100),
                            v => SetApp("GRIPOBJLIMIT", Within(Whole(v), 0, 32767))
                        )
                        .WithCaption(CadTexts.Get("ui.global-settings.object-selection-limit-for-display-of"))
                ),
                Group(
                    CadTexts.Get("ui.global-settings.preview"),
                    Caption(CadTexts.Get("ui.global-settings.selection-preview")),
                    Row(canvas, CadTexts.Get("ui.global-settings.selection-preview-when-a-command-is"))
                        .WithCaption(CadTexts.Get("ui.global-settings.when-a-command-is-active")),
                    Row(canvas, CadTexts.Get("ui.global-settings.selection-preview-when-no-command-is"))
                        .WithCaption(CadTexts.Get("ui.global-settings.when-no-command-is-active")),
                    Buttons(
                        CadTexts.Get("ui.global-settings.visual-effect"),
                        Button(CadTexts.Get("ui.global-settings.visual-effect-settings"), null)
                    ),
                    AppToggle(CadTexts.Get("ui.global-settings.command-preview"), "COMMANDPREVIEW", true),
                    GreyToggle(CadTexts.Get("ui.global-settings.property-preview"), false)
                ),
            };
        }
    }
}
