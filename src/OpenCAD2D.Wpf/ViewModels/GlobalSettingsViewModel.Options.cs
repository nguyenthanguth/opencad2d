using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    // The Display, Open and Save and Plot and Publish tabs of Options as AutoCAD 2021's, and the two dialogs they open: Drawing
    // Window Colors and Plot Style Table Settings. A control of AutoCAD's that OpenCAD2D does not do yet is drawn grey, so that the
    // layout is AutoCAD's and nothing moves when it is built.
    public sealed partial class GlobalSettingsViewModel
    {
        private const string ViewresName = "VIEWRES";

        private static readonly string[] XrefLoadChoices =
        {
            CadTexts.Get("ui.global-settings.disabled"),
            CadTexts.Get("ui.global-settings.enabled"),
            CadTexts.Get("ui.global-settings.enabled-with-copy"),
        };

        private static readonly string[] OleQualityChoices =
        {
            CadTexts.Get("ui.global-settings.monochrome"),
            CadTexts.Get("ui.global-settings.low-quality"),
            CadTexts.Get("ui.global-settings.high-quality"),
            CadTexts.Get("ui.global-settings.automatically-select"),
        };

        private static readonly string[] TransparencyChoices =
        {
            CadTexts.Get("ui.global-settings.never-plot-transparency"),
            CadTexts.Get("ui.global-settings.use-the-plot-setting"),
            CadTexts.Get("ui.global-settings.always-plot-transparency"),
        };

        // The values of the drawing's own variables typed in Options, kept until Apply gives them to the drawing shown.
        private readonly Dictionary<string, string> _drawingValues = new Dictionary<string, string>(
            StringComparer.Ordinal
        );

        private int _lastAutosaveMinutes = 10;
        private string _colorsContext;
        private string _colorsElement;

        /// <summary>Gets the logic of Drawing Window Colors, made over the settings being edited each time the dialog is opened (<see cref="BeginSubDialog"/>); null before.</summary>
        public DrawingWindowColorsViewModel WindowColors { get; private set; }

        /// <summary>Gets the command of Colors... on the Display tab: raises <see cref="SubDialogRequested"/> for Drawing Window Colors, on 2D model space.</summary>
        public ICommand ColorsCommand { get; private set; }

        /// <summary>Gets the command of Colors... of the AutoSnap settings of the Drafting tab: Drawing Window Colors opened on the 2d Autosnap marker of 2D model space.</summary>
        public ICommand AutoSnapColorsCommand { get; private set; }

        /// <summary>Gets the command of Plot Style Table Settings... on the Plot and Publish tab.</summary>
        public ICommand PlotStyleTableSettingsCommand { get; private set; }

        /// <summary>Gets the command of Plot Stamp Settings... on the Plot and Publish tab: the Plot Stamp dialog over the stamp the session plots with.</summary>
        public ICommand PlotStampSettingsCommand { get; private set; }

        /// <summary>Gets the command of ... beside the default location for plot to file operations: a folder asked for through <see cref="BrowseFolder"/>.</summary>
        public ICommand BrowsePlotFolderCommand { get; private set; }

        /// <summary>Gets the command of Add or Edit Plot Style Tables... in Plot Style Table Settings: the Plot Styles folder (STYLESMANAGER) shown through <see cref="ShowPlotStyles"/>.</summary>
        public ICommand EditPlotStyleTablesCommand { get; private set; }

        /// <summary>Gets or sets how the window shows the Plot Stamp dialog over itself: true when OK was pressed. Null falls back on the main window's.</summary>
        public Func<PlotStampViewModel, bool> ShowPlotStamp { get; set; }

        /// <summary>Gets or sets how the window shows the Plot Styles folder over itself: true when OK was pressed. Null where the window shows none.</summary>
        public Func<PlotStylesManagerViewModel, bool> ShowPlotStyles { get; set; }

        private void MakeDisplayCommands()
        {
            ColorsCommand = new DelegateCommand(_ => RequestColors(null, null));
            AutoSnapColorsCommand = new DelegateCommand(_ =>
                RequestColors(DrawingWindowColorsViewModel.ModelSpace, DrawingWindowColorsViewModel.AutosnapMarker)
            );
            PlotStyleTableSettingsCommand = new DelegateCommand(_ =>
                RequestSubDialog(OptionsSubDialog.PlotStyleTableSettings)
            );
            PlotStampSettingsCommand = new DelegateCommand(_ => EditPlotStamp());
            BrowsePlotFolderCommand = new DelegateCommand(_ =>
            {
                string folder = BrowseFolder?.Invoke();

                if (!string.IsNullOrWhiteSpace(folder))
                {
                    _working.PlotToFileFolder = folder;
                    PlotFolderRow?.Refresh();
                }
            });
            EditPlotStyleTablesCommand = new DelegateCommand(_ => EditPlotStyleTables());
        }

        private GlobalSettingRow PlotFolderRow { get; set; }

        /// <summary>
        /// Begins Drawing Window Colors on a context, as <see cref="BeginSubDialog"/> does for the dialog a button opens, for a
        /// host that shows it by itself (the screenshot of the dialog).
        /// </summary>
        /// <param name="context">The name of the context shown first, as "Sheet / layout"; null for 2D model space.</param>
        public void BeginDrawingWindowColors(string context)
        {
            _colorsContext = context;
            BeginSubDialog(OptionsSubDialog.DrawingWindowColors);
        }

        private void RequestColors(string context, string element)
        {
            _colorsContext = context;
            _colorsElement = element;
            RequestSubDialog(OptionsSubDialog.DrawingWindowColors);
        }

        // ---- The drawing's own variables and the app's, kept as Options' rows give them.

        // A whole number the app keeps as a system variable, from the settings being edited; the default where none was saved.
        private int AppWhole(string name, int fallback) => _working.SavedWhole(name, fallback);

        private void SetApp(string name, int value) =>
            _working.SavedVariables[name] = value.ToString(CultureInfo.InvariantCulture);

        // The value of a variable the drawing shown keeps, as text; what was typed in Options and not yet applied is read first.
        private string DrawingValue(string name, string fallback)
        {
            if (_drawingValues.TryGetValue(name, out string typed))
            {
                return typed;
            }

            CadCommandSession session = _model.Session;

            if (session == null)
            {
                return fallback;
            }

            if (name == ViewresName)
            {
                return session.Remembered.TryGetValue(CadCommands.ViewresPercentKey, out double percent)
                    ? ((int)Math.Round(percent)).ToString(CultureInfo.InvariantCulture)
                    : fallback;
            }

            CadSystemVariable variable = session.Registry.FindVariable(name);
            object value = variable?.ValueForLisp(session);
            return value is int i ? i.ToString(CultureInfo.InvariantCulture)
                : value is double d ? Math.Round(d, 6).ToString("0.######", CultureInfo.InvariantCulture)
                : value as string ?? fallback;
        }

        private GlobalSettingRow DrawingNumber(string label, string name, int fallback, int least, int most) =>
            Number(
                    label,
                    null,
                    () =>
                        double.Parse(
                            DrawingValue(name, fallback.ToString(CultureInfo.InvariantCulture)),
                            CultureInfo.InvariantCulture
                        ),
                    v => _drawingValues[name] = Within(Whole(v), least, most).ToString(CultureInfo.InvariantCulture)
                )
                .InTheDrawing()
                .EnabledWhen(() => _model.Session != null);

        private GlobalSettingRow DrawingToggle(string label, string name, bool fallback) =>
            Toggle(
                    label,
                    () => DrawingValue(name, fallback ? "1" : "0") != "0",
                    v => _drawingValues[name] = v ? "1" : "0"
                )
                .InTheDrawing()
                .EnabledWhen(() => _model.Session != null);

        private GlobalSettingRow AppToggle(string label, string name, bool fallback) =>
            Toggle(label, () => AppWhole(name, fallback ? 1 : 0) != 0, v => SetApp(name, v ? 1 : 0));

        private GlobalSettingRow AppChoice(string label, string name, int fallback, IReadOnlyList<string> choices) =>
            Choice(
                label,
                choices,
                () => choices[Math.Max(0, Math.Min(choices.Count - 1, AppWhole(name, fallback)))],
                v => SetApp(name, Math.Max(0, choices.ToList().IndexOf(v)))
            );

        private GlobalSettingRow AppBit(string label, string name, int fallback, int bit) =>
            Toggle(
                label,
                () => (AppWhole(name, fallback) & bit) != 0,
                v => SetApp(name, v ? AppWhole(name, fallback) | bit : AppWhole(name, fallback) & ~bit)
            );

        private GlobalSettingRow AppRadios(string label, string name, int fallback, params string[] choices) =>
            Radios(label, choices, () => AppWhole(name, fallback), v => SetApp(name, v));

        // A set of radio buttons over a whole number: the choice's place in the list.
        private GlobalSettingRow Radios(string label, IReadOnlyList<string> choices, Func<int> get, Action<int> set) =>
            new GlobalSettingRow(
                GlobalSettingKind.Radios,
                label,
                null,
                () => string.Empty,
                null,
                Changed,
                choices,
                choices
                    .Select(
                        (choice, index) =>
                            new GlobalSettingCheck(
                                choice,
                                () => get() == index,
                                on =>
                                {
                                    if (on)
                                    {
                                        set(index);
                                        Changed();
                                    }
                                },
                                label
                            )
                    )
                    .ToList()
            );

        private GlobalSettingRow Buttons(string label, params GlobalSettingButton[] buttons) =>
            new GlobalSettingRow(GlobalSettingKind.Button, label, null, () => string.Empty, null, null).WithButtons(
                buttons
            );

        private static GlobalSettingButton Button(string caption, ICommand command) =>
            new GlobalSettingButton(caption, command);

        // A control drawn grey, as AutoCAD shows it, with the value AutoCAD starts with.
        private static GlobalSettingRow GreyToggle(string label, bool on, int indent = 0) =>
            new GlobalSettingRow(GlobalSettingKind.Toggle, label, null, () => on ? "1" : "0", v => { }, null)
                .Unavailable()
                .Indented(indent);

        private static GlobalSettingRow GreyNumber(string label, string value, int indent = 0) =>
            new GlobalSettingRow(GlobalSettingKind.Number, label, null, () => value, v => { }, null)
                .Unavailable()
                .Indented(indent);

        private static GlobalSettingRow GreyText(string label, string value) =>
            new GlobalSettingRow(GlobalSettingKind.Text, label, null, () => value, v => { }, null).Unavailable();

        private static GlobalSettingRow GreyChoice(string label, string value) =>
            new GlobalSettingRow(
                GlobalSettingKind.Choice,
                label,
                null,
                () => value,
                v => { },
                null,
                new[] { value }
            ).Unavailable();

        private static GlobalSettingRow GreyRadios(string label, params string[] choices) =>
            new GlobalSettingRow(
                GlobalSettingKind.Radios,
                label,
                null,
                () => string.Empty,
                null,
                null,
                choices,
                choices.Select((c, i) => new GlobalSettingCheck(c, () => i == 0, on => { }, label)).ToList()
            ).Unavailable();

        private static GlobalSettingRow Caption(string words) =>
            new GlobalSettingRow(GlobalSettingKind.Info, words, null, () => string.Empty, null, null);

        // ---- The three tabs

        private IReadOnlyList<GlobalSettingSection> DisplayLeft(GlobalSettingRow mode)
        {
            GlobalSettings s = _working;
            GlobalSettingRow toolTips = Toggle(
                CadTexts.Get("ui.global-settings.show-tooltips"),
                () => s.ShowToolTips,
                v => s.ShowToolTips = v
            );
            GlobalSettingRow keys = Toggle(
                    CadTexts.Get("ui.global-settings.show-shortcut-keys-in-tooltips"),
                    () => s.ShowShortcutKeysInToolTips,
                    v => s.ShowShortcutKeysInToolTips = v
                )
                .Indented(20)
                .EnabledWhen(() => s.ShowToolTips);
            return new[]
            {
                Group(
                    CadTexts.Get("ui.global-settings.window-elements"),
                    mode,
                    GreyToggle(CadTexts.Get("ui.global-settings.display-scroll-bars-in-drawing-window"), false),
                    GreyToggle(CadTexts.Get("ui.global-settings.use-large-buttons-for-toolbars"), false),
                    GreyToggle(CadTexts.Get("ui.global-settings.resize-ribbon-icons-to-standard-sizes"), false),
                    toolTips,
                    GreyNumber(CadTexts.Get("ui.global-settings.number-of-seconds-before-display"), "1.000", 20),
                    keys,
                    GreyToggle(CadTexts.Get("ui.global-settings.show-extended-tooltips"), false, 20),
                    GreyNumber(CadTexts.Get("ui.global-settings.number-of-seconds-to-delay"), "2.000", 40),
                    GreyToggle(CadTexts.Get("ui.global-settings.show-rollover-tooltips"), false),
                    Toggle(
                        CadTexts.Get("ui.global-settings.display-file-tabs"),
                        () => s.FileTabsShown,
                        v => s.FileTabsShown = v
                    ),
                    Toggle(
                        CadTexts.Get("ui.global-settings.show-transparency-transparencydisplay"),
                        () => s.TransparencyDisplay,
                        v => s.TransparencyDisplay = v
                    ),
                    Buttons(
                        CadTexts.Get("ui.global-settings.window-colors"),
                        Button(CadTexts.Get("ui.global-settings.colors"), ColorsCommand),
                        Button(CadTexts.Get("ui.global-settings.fonts"), null)
                    )
                ),
                Group(
                    CadTexts.Get("ui.global-settings.layout-elements"),
                    Toggle(
                        CadTexts.Get("ui.global-settings.display-layout-and-model-tabs"),
                        () => s.ShowLayoutTabs,
                        v => s.ShowLayoutTabs = v
                    ),
                    Toggle(
                        CadTexts.Get("ui.global-settings.display-printable-area"),
                        () => s.ShowPrintableArea,
                        v => s.ShowPrintableArea = v
                    ),
                    Toggle(
                        CadTexts.Get("ui.global-settings.display-paper-background"),
                        () => s.ShowPaperBackground,
                        v => s.ShowPaperBackground = v
                    ),
                    Toggle(
                        CadTexts.Get("ui.global-settings.display-paper-shadow"),
                        () => s.ShowPaperShadow,
                        v => s.ShowPaperShadow = v
                    ),
                    AppToggle(
                        CadTexts.Get("ui.global-settings.show-page-setup-manager-for-new"),
                        "SHOWPAGESETUPFORNEWLAYOUTS",
                        false
                    ),
                    AppToggle(
                        CadTexts.Get("ui.global-settings.create-viewport-in-new-layouts"),
                        "LAYOUTCREATEVIEWPORT",
                        true
                    )
                ),
            };
        }

        private IReadOnlyList<GlobalSettingSection> DisplayRight(GlobalSettingRow tinyText, GlobalSettingRow crosshair)
        {
            return new[]
            {
                Group(
                    CadTexts.Get("ui.global-settings.display-resolution"),
                    DrawingNumber(
                        CadTexts.Get("ui.global-settings.arc-and-circle-smoothness"),
                        ViewresName,
                        100,
                        1,
                        20000
                    ),
                    DrawingNumber(
                        CadTexts.Get("ui.global-settings.segments-in-a-polyline-curve"),
                        "SPLINESEGS",
                        8,
                        -32767,
                        32767
                    ),
                    GreyNumber(CadTexts.Get("ui.global-settings.rendered-object-smoothness"), "0.5").InTheDrawing(),
                    GreyNumber(CadTexts.Get("ui.global-settings.contour-lines-per-surface"), "4").InTheDrawing()
                ),
                Group(
                    CadTexts.Get("ui.global-settings.display-performance"),
                    GreyToggle(CadTexts.Get("ui.global-settings.pan-and-zoom-with-raster-ole"), false),
                    AppToggle(CadTexts.Get("ui.global-settings.highlight-raster-image-frame-only"), "IMAGEHLT", false),
                    DrawingToggle(CadTexts.Get("ui.global-settings.apply-solid-fill"), "FILLMODE", true),
                    DrawingToggle(CadTexts.Get("ui.global-settings.show-text-boundary-frame-only"), "QTEXTMODE", false),
                    GreyToggle(CadTexts.Get("ui.global-settings.draw-true-silhouettes-for-solids-and"), false)
                        .InTheDrawing(),
                    tinyText.WithCaption(CadTexts.Get("ui.global-settings.draw-text-too-small-to-read-2")).Own()
                ),
                Group(
                    CadTexts.Get("ui.global-settings.title.crosshair-size"),
                    crosshair.WithCaption(string.Empty).WithSlider(1, 100)
                ),
                Group(
                    CadTexts.Get("ui.global-settings.fade-control"),
                    Number(
                            CadTexts.Get("ui.global-settings.xref-display"),
                            "%",
                            () => Math.Max(0, AppWhole("XDWGFADECTL", 50)),
                            v => SetApp("XDWGFADECTL", Within(Whole(v), 0, 90))
                        )
                        .WithSlider(0, 90),
                    Number(
                            CadTexts.Get("ui.global-settings.in-place-edit-and-annotative-representations"),
                            "%",
                            () => AppWhole("XFADECTL", 70),
                            v => SetApp("XFADECTL", Within(Whole(v), 0, 90))
                        )
                        .WithSlider(0, 90)
                ),
            };
        }

        private IReadOnlyList<GlobalSettingSection> OpenAndSaveLeft(GlobalSettingRow minutes, GlobalSettingRow format)
        {
            GlobalSettings s = _working;

            if (s.AutosaveMinutes > 0)
            {
                _lastAutosaveMinutes = s.AutosaveMinutes;
            }

            return new[]
            {
                Group(
                    CadTexts.Get("ui.global-settings.file-save"),
                    Choice(
                        CadTexts.Get("ui.global-settings.save-as"),
                        GlobalSettings.SaveFormats,
                        () => s.DefaultSaveFormat,
                        v => s.DefaultSaveFormat = v
                    ),
                    GreyToggle(
                        CadTexts.Get("ui.global-settings.maintain-visual-fidelity-for-annotative-objects"),
                        false
                    ),
                    GreyToggle(CadTexts.Get("ui.global-settings.maintain-drawing-size-compatibility"), false),
                    Buttons(
                        CadTexts.Get("ui.global-settings.thumbnail"),
                        Button(CadTexts.Get("ui.global-settings.thumbnail-preview-settings"), null)
                    ),
                    GreyNumber(CadTexts.Get("ui.global-settings.incremental-save-percentage"), "50")
                ),
                Group(
                    CadTexts.Get("ui.global-settings.file-safety-precautions"),
                    Toggle(
                        CadTexts.Get("ui.global-settings.automatic-save"),
                        () => s.AutosaveMinutes > 0,
                        v =>
                        {
                            if (s.AutosaveMinutes > 0)
                            {
                                _lastAutosaveMinutes = s.AutosaveMinutes;
                            }

                            s.AutosaveMinutes = v ? _lastAutosaveMinutes : 0;
                        }
                    ),
                    minutes.Indented(20).EnabledWhen(() => s.AutosaveMinutes > 0),
                    format.Indented(20).Own(),
                    Toggle(
                        CadTexts.Get("ui.global-settings.create-backup-copy-with-each-save"),
                        () => s.SaveBackup,
                        v => s.SaveBackup = v
                    ),
                    GreyToggle(CadTexts.Get("ui.global-settings.full-time-crc-validation"), false),
                    GreyToggle(CadTexts.Get("ui.global-settings.maintain-a-log-file"), false),
                    GreyText(CadTexts.Get("ui.global-settings.file-extension-for-temporary-files"), "ac$"),
                    Buttons(
                        CadTexts.Get("ui.global-settings.digital-signatures"),
                        Button(CadTexts.Get("ui.global-settings.digital-signatures-2"), null)
                    ),
                    GreyToggle(CadTexts.Get("ui.global-settings.display-digital-signature-information"), false)
                ),
            };
        }

        private IReadOnlyList<GlobalSettingSection> OpenAndSaveRight()
        {
            GlobalSettings s = _working;
            return new[]
            {
                Group(
                    CadTexts.Get("ui.global-settings.file-open"),
                    Number(
                        CadTexts.Get("ui.global-settings.number-of-recently-used-files"),
                        null,
                        () => s.RecentFilesCount,
                        v => s.RecentFilesCount = Whole(v)
                    ),
                    Toggle(
                        CadTexts.Get("ui.global-settings.display-full-path-in-title"),
                        () => s.ShowFullPathInTitle,
                        v => s.ShowFullPathInTitle = v
                    )
                ),
                Group(
                    CadTexts.Get("ui.global-settings.title.application-menu"),
                    Number(
                            CadTexts.Get("ui.global-settings.number-of-recently-used-files-application"),
                            null,
                            () => s.RecentFilesInMenu,
                            v => s.RecentFilesInMenu = Whole(v)
                        )
                        .WithCaption(CadTexts.Get("ui.global-settings.number-of-recently-used-files"))
                ),
                Group(
                    CadTexts.Get("ui.global-settings.external-references-xrefs"),
                    AppChoice(CadTexts.Get("ui.global-settings.demand-load-xrefs"), "XLOADCTL", 2, XrefLoadChoices),
                    DrawingToggle(CadTexts.Get("ui.global-settings.retain-changes-to-xref-layers"), "VISRETAIN", true),
                    DrawingToggle(
                        CadTexts.Get("ui.global-settings.allow-other-users-to-refedit-current"),
                        "XEDIT",
                        true
                    )
                ),
                Group(
                    CadTexts.Get("ui.global-settings.objectarx-applications"),
                    GreyChoice(
                        CadTexts.Get("ui.global-settings.demand-load-objectarx-apps"),
                        CadTexts.Get("ui.global-settings.object-detect-and-command-invoke")
                    ),
                    GreyChoice(
                        CadTexts.Get("ui.global-settings.proxy-images-for-custom-objects"),
                        CadTexts.Get("ui.global-settings.show-proxy-graphics")
                    ),
                    GreyToggle(CadTexts.Get("ui.global-settings.show-proxy-information-dialog-box"), false)
                ),
            };
        }

        private IReadOnlyList<GlobalSettingSection> PlotLeft()
        {
            GlobalSettings s = _working;
            GlobalSettingRow device = Choice(
                    CadTexts.Get("ui.global-settings.default-output-device"),
                    _model.PlotDeviceNames(),
                    () => s.DefaultPlotDevice,
                    v => s.DefaultPlotDevice = v
                )
                .Indented(20)
                .EnabledWhen(() => s.UseDefaultPlotDevice);
            GlobalSettingRow folder = Text(
                    CadTexts.Get("ui.global-settings.default-location-for-plot-to-file"),
                    () => s.PlotToFileFolder,
                    v => s.PlotToFileFolder = v
                )
                .WithCaption(CadTexts.Get("ui.global-settings.default-location-for-plot-to-file-2"))
                .WithInlineButton(Button("...", BrowsePlotFolderCommand));
            PlotFolderRow = folder;
            return new[]
            {
                Group(
                    CadTexts.Get("ui.global-settings.default-plot-settings-for-new-drawings"),
                    Radios(
                        CadTexts.Get("ui.global-settings.default-plot-settings"),
                        new[]
                        {
                            CadTexts.Get("ui.global-settings.use-as-default-output-device"),
                            CadTexts.Get("ui.global-settings.use-last-successful-plot-settings"),
                        },
                        () => s.UseDefaultPlotDevice ? 0 : 1,
                        v => s.UseDefaultPlotDevice = v == 0
                    ),
                    device,
                    Buttons(
                        CadTexts.Get("ui.global-settings.plotters"),
                        Button(CadTexts.Get("ui.global-settings.add-or-configure-plotters"), null)
                    )
                ),
                Group(CadTexts.Get("ui.global-settings.title.plot-to-file"), folder),
                Group(
                    CadTexts.Get("ui.global-settings.background-processing-options"),
                    Caption(CadTexts.Get("ui.global-settings.enable-background-plot-when")),
                    AppBit(CadTexts.Get("ui.global-settings.plotting"), "BACKGROUNDPLOT", 2, 1),
                    AppBit(CadTexts.Get("ui.global-settings.publishing"), "BACKGROUNDPLOT", 2, 2)
                ),
                Group(
                    CadTexts.Get("ui.global-settings.plot-and-publish-log-file"),
                    GreyToggle(CadTexts.Get("ui.global-settings.automatically-save-plot-and-publish-log"), false),
                    GreyRadios(
                        CadTexts.Get("ui.global-settings.log-file"),
                        CadTexts.Get("ui.global-settings.save-one-continuous-plot-log"),
                        CadTexts.Get("ui.global-settings.save-one-log-per-plot")
                    )
                ),
                Group(
                    CadTexts.Get("ui.global-settings.auto-publish"),
                    GreyToggle(CadTexts.Get("ui.global-settings.automatic-publish"), false),
                    Buttons(
                        CadTexts.Get("ui.global-settings.automatic-publish-2"),
                        Button(CadTexts.Get("ui.global-settings.automatic-publish-settings"), null)
                    )
                ),
            };
        }

        private IReadOnlyList<GlobalSettingSection> PlotRight()
        {
            GlobalSettings s = _working;
            return new[]
            {
                Group(
                    CadTexts.Get("ui.global-settings.general-plot-options"),
                    Caption(CadTexts.Get("ui.global-settings.when-changing-the-plot-device")),
                    AppRadios(
                        CadTexts.Get("ui.global-settings.when-changing-the-plot-device-2"),
                        "PAPERUPDATE",
                        0,
                        CadTexts.Get("ui.global-settings.keep-the-layout-paper-size-if"),
                        CadTexts.Get("ui.global-settings.use-the-plot-device-paper-size")
                    ),
                    GreyChoice(
                        CadTexts.Get("ui.global-settings.system-printer-spool-alert"),
                        CadTexts.Get("ui.global-settings.always-alert-and-log-errors")
                    ),
                    AppChoice(CadTexts.Get("ui.global-settings.ole-plot-quality"), "OLEQUALITY", 3, OleQualityChoices),
                    GreyToggle(CadTexts.Get("ui.global-settings.use-ole-application-when-plotting-ole"), false),
                    Toggle(
                        CadTexts.Get("ui.global-settings.hide-system-printers"),
                        () => s.HideSystemPrinters,
                        v => s.HideSystemPrinters = v
                    ),
                    Choice(
                            CadTexts.Get("ui.global-settings.plot-transparency-override"),
                            TransparencyChoices,
                            () => TransparencyChoices[Math.Max(0, Math.Min(2, s.PlotTransparencyOverride))],
                            v => s.PlotTransparencyOverride = Math.Max(0, TransparencyChoices.ToList().IndexOf(v))
                        )
                        .Own()
                ),
                Group(
                    CadTexts.Get("ui.global-settings.title.specify-plot-offset-relative-to"),
                    AppRadios(
                        CadTexts.Get("ui.global-settings.plot-offset"),
                        "PLOTOFFSET",
                        0,
                        CadTexts.Get("ui.global-settings.printable-area"),
                        CadTexts.Get("ui.global-settings.edge-of-paper")
                    )
                ),
                Group(
                    CadTexts.Get("ui.global-settings.title.plot-settings"),
                    Buttons(
                        CadTexts.Get("ui.global-settings.plot-settings"),
                        Button(CadTexts.Get("ui.global-settings.plot-stamp-settings"), PlotStampSettingsCommand),
                        Button(
                            CadTexts.Get("ui.global-settings.plot-style-table-settings"),
                            PlotStyleTableSettingsCommand
                        )
                    )
                ),
            };
        }

        /// <summary>Says to every control of the tabs that it may have been enabled or disabled by the value just changed.</summary>
        private void RefreshEnabled()
        {
            foreach (GlobalSettingRow row in Tabs.SelectMany(t => t.Rows))
            {
                row.RefreshEnabled();
            }
        }

        // ---- Applying what the drawing's own rows were given.

        /// <summary>Gives the drawing shown the values typed for its own variables, one SETVAR each in the order of their names; what one refuses is said in the notice.</summary>
        private bool ApplyDrawingValues()
        {
            if (_drawingValues.Count == 0)
            {
                return true;
            }

            CadCommandSession session = _model.Session;
            var typed = _drawingValues.OrderBy(p => p.Key, StringComparer.Ordinal).ToList();
            _drawingValues.Clear();
            bool taken = true;

            if (session == null)
            {
                return true;
            }

            foreach (KeyValuePair<string, string> pair in typed)
            {
                string refused;

                if (pair.Key == ViewresName)
                {
                    refused = SetViewres(session, pair.Value);
                }
                else if (pair.Key == UndoCombineKey || pair.Key == UndoLayerKey)
                {
                    // UNDO Control's Combine and Layer, which UNDOCTL shows but cannot set: the drawing's own settings.
                    if (pair.Key == UndoCombineKey)
                    {
                        session.Document.UndoCombine = pair.Value == "1";
                    }
                    else
                    {
                        session.Document.UndoLayer = pair.Value == "1";
                    }

                    refused = null;
                }
                else
                {
                    CadSystemVariable variable = session.Registry.FindVariable(pair.Key);
                    refused =
                        variable == null
                            ? CadTexts.Format("ui.global-settings.is-not-a-variable", pair.Key)
                            : variable.SetFromText(session, pair.Value);
                }

                if (refused != null)
                {
                    Notice = refused;
                    taken = false;
                }
            }

            return taken;
        }

        // VIEWRES is a command, not a variable: its circle zoom percent is kept by the session, and a change draws the model again.
        private static string SetViewres(CadCommandSession session, string percent)
        {
            if (session.IsRunning)
            {
                return CadTexts.Format("ui.global-settings.is-running", session.Current.Name);
            }

            int next = int.Parse(percent, CultureInfo.InvariantCulture);
            bool changed = !session.Remembered.TryGetValue(CadCommands.ViewresPercentKey, out double before)
                ? next != 100
                : (int)Math.Round(before) != next;
            session.Remembered[CadCommands.ViewresPercentKey] = next;

            if (changed)
            {
                CadZoom.Regen(session);
            }

            return null;
        }

        // ---- Plot Stamp Settings... and Plot Style Table Settings...

        private void EditPlotStamp() => _model.EditPlotStampSettings(ShowPlotStamp ?? _model.ShowPlotStamp);

        private void EditPlotStyleTables()
        {
            Func<PlotStylesManagerViewModel, bool> show = ShowPlotStyles ?? _model.ShowPlotStyles;
            show?.Invoke(new PlotStylesManagerViewModel(_model.PlotStyleFolder, !UsesColorDependentStyles));
            RefreshDefaultStyleTables();
        }

        /// <summary>Gets or sets whether new drawings plot by the colours of their objects (PSTYLEPOLICY 1, the default): a colour-dependent plot style table, .ctb.</summary>
        public bool UsesColorDependentStyles
        {
            get => AppWhole("PSTYLEPOLICY", 1) != 0;
            set
            {
                if (value != UsesColorDependentStyles)
                {
                    SetApp("PSTYLEPOLICY", value ? 1 : 0);
                    _working.DefaultPlotStyleTable = string.Empty;
                    RaisePlotStyleSettings();
                }
            }
        }

        /// <summary>Gets or sets whether new drawings plot by named plot styles (PSTYLEPOLICY 0): a named plot style table, .stb, and the default styles of layer 0 and of objects.</summary>
        public bool UsesNamedStyles
        {
            get => !UsesColorDependentStyles;
            set => UsesColorDependentStyles = !value;
        }

        /// <summary>Gets the choices of Default plot style table: None, then the .ctb or .stb tables of the plot styles folder the behaviour chosen plots with, in the order of their names.</summary>
        public IReadOnlyList<string> DefaultStyleTables
        {
            get
            {
                if (_defaultStyleTables == null)
                {
                    string none = NoStyleTable;
                    IReadOnlyList<string> names = CadPlotStyleFolder.Names(_model.PlotStyleFolder, UsesNamedStyles);
                    _defaultStyleTables = new[] { none }.Concat(names).ToList();
                }

                return _defaultStyleTables;
            }
        }

        private IReadOnlyList<string> _defaultStyleTables;

        /// <summary>The words of the choice of no default plot style table.</summary>
        public static string NoStyleTable => CadTexts.Get("ui.global-settings.none");

        /// <summary>Gets or sets the plot style table new drawings' layouts plot with: None, or the name of a table of <see cref="DefaultStyleTables"/>.</summary>
        public string DefaultStyleTable
        {
            get =>
                string.IsNullOrEmpty(_working.DefaultPlotStyleTable)
                || !DefaultStyleTables.Contains(_working.DefaultPlotStyleTable, StringComparer.OrdinalIgnoreCase)
                    ? NoStyleTable
                    : _working.DefaultPlotStyleTable;
            set
            {
                _working.DefaultPlotStyleTable = value == NoStyleTable ? string.Empty : value ?? string.Empty;
                Raise(nameof(DefaultStyleTable));
            }
        }

        /// <summary>Gets or sets DEFLPLSTYLE, the plot style layer 0 takes in a drawing plotted by named styles; used only while <see cref="UsesNamedStyles"/>.</summary>
        public string DefaultLayerStyle
        {
            get => _working.DefaultLayerPlotStyle;
            set
            {
                _working.DefaultLayerPlotStyle = value;
                Raise(nameof(DefaultLayerStyle));
            }
        }

        /// <summary>Gets or sets DEFPLSTYLE, the plot style a new object takes in a drawing plotted by named styles; used only while <see cref="UsesNamedStyles"/>.</summary>
        public string DefaultObjectStyle
        {
            get => _working.DefaultObjectPlotStyle;
            set
            {
                _working.DefaultObjectPlotStyle = value;
                Raise(nameof(DefaultObjectStyle));
            }
        }

        /// <summary>Gets the plot styles DEFLPLSTYLE and DEFPLSTYLE offer: AutoCAD's three of a drawing plotted by names.</summary>
        public IReadOnlyList<string> NamedPlotStyles { get; } =
            new[] { CadTexts.Get("ui.global-settings.normal"), "ByLayer", "ByBlock" };

        private void RefreshDefaultStyleTables()
        {
            _defaultStyleTables = null;
            RaisePlotStyleSettings();
        }

        private void RaisePlotStyleSettings()
        {
            _defaultStyleTables = null;
            Raise(nameof(UsesColorDependentStyles));
            Raise(nameof(UsesNamedStyles));
            Raise(nameof(DefaultStyleTables));
            Raise(nameof(DefaultStyleTable));
            Raise(nameof(DefaultLayerStyle));
            Raise(nameof(DefaultObjectStyle));
        }
    }
}
