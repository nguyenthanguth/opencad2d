using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows.Input;
using System.Windows.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using OpenCAD2D.Plugins;

namespace OpenCAD2D.Wpf
{
    /// <summary>A source of model objects a host that makes drawings from a model keeps beside the presenter: its name, its state and whether it can give objects. The presenter shows none.</summary>
    public sealed class CadSourceInfo
    {
        /// <summary>Makes a source as the list shows it.</summary>
        /// <param name="name">The name, as "Test bodies".</param>
        /// <param name="detail">Its state in words, as "Not connected · ...".</param>
        /// <param name="isAvailable">Whether it can give objects now.</param>
        public CadSourceInfo(string name, string detail, bool isAvailable)
        {
            Name = name ?? string.Empty;
            Detail = detail ?? string.Empty;
            IsAvailable = isAvailable;
        }

        /// <summary>Gets the name.</summary>
        public string Name { get; }

        /// <summary>Gets the state in words.</summary>
        public string Detail { get; }

        /// <summary>Gets whether it can give objects now.</summary>
        public bool IsAvailable { get; }
    }

    /// <summary>The Settings ribbon tab: a button per category of the window before it had tabs, each opening Options on the tab that holds it.</summary>
    public sealed class SettingsRibbonViewModel
    {
        internal SettingsRibbonViewModel(MainViewModel model)
        {
            OpenCommand = new DelegateCommand(p => model.RequestSettings(p as string));
        }

        /// <summary>Gets the command that opens Options, given the old category name or the tab to show; null for Files.</summary>
        public ICommand OpenCommand { get; }
    }

    /// <summary>The Global settings of the presenter's window: applied to the canvas, the snaps, the status bar and the command lines.</summary>
    public sealed partial class MainViewModel
    {
        private GlobalSettings _settings = new GlobalSettings();
        private CadBuiltInTab _settingsTab;
        private EventHandler<string> _settingsRequested;
        private IReadOnlyList<CadSourceInfo> _sources = Array.Empty<CadSourceInfo>();
        private bool _settingsApplied;
        private bool _notifiedSettingsSaveSkipped;
        private bool _notifiedSettingsNotRead;
        private readonly ConditionalWeakTable<CadCommandRegistry, AppliedShortcuts> _appliedShortcuts =
            new ConditionalWeakTable<CadCommandRegistry, AppliedShortcuts>();

        /// <summary>Raised when settings are applied: the window gives the canvas their colours, font, zoom factor, pickbox and aperture.</summary>
        public event EventHandler SettingsApplied;

        /// <summary>
        /// Keeps where the user docked and how wide they dragged DRAWINGS, PROPERTIES and an extension's panel in the settings
        /// in use, which the window saves (<see cref="SettingsChanged"/>) and lays out again.
        /// </summary>
        internal void KeepPanelLayout(
            double fileListWidth,
            double propertiesWidth,
            double sidePanelWidth,
            bool fileListOnRight,
            bool propertiesOnLeft
        ) =>
            ChangeSettings(s =>
            {
                s.FileListWidth = fileListWidth;
                s.PropertiesWidth = propertiesWidth;
                s.SidePanelWidth = sidePanelWidth;
                s.FileListOnRight = fileListOnRight;
                s.PropertiesOnLeft = propertiesOnLeft;
            });

        /// <summary>Raised by OPTIONS and the Settings tab: the window shows Options over <see cref="CreateGlobalSettings"/>, on the tab or old category name given (null for Files).</summary>
        public event EventHandler<string> SettingsRequested
        {
            add => _settingsRequested += value;
            remove => _settingsRequested -= value;
        }

        /// <summary>Gets the settings in use; change them through <see cref="ApplySettings"/>, which takes a copy.</summary>
        public GlobalSettings Settings => _settings;

        /// <summary>
        /// Gets or sets the file a new view model keeps its settings in until its <see cref="SettingsPath"/> is set: the user's
        /// own. The tests set a file of their own before they make a view model, so that none of them writes the user's.
        /// </summary>
        internal static string DefaultSettingsPath { get; set; } = GlobalSettings.DefaultPath;

        /// <summary>Gets or sets the file the settings are saved to by the dialog's OK: <see cref="GlobalSettings.DefaultPath"/> until set.</summary>
        public string SettingsPath { get; set; } = DefaultSettingsPath;

        /// <summary>
        /// Gets or sets the user's acad.pgp, the file the command aliases are kept in beside the settings and the only one the app
        /// writes: Options writes the aliases changed there to it, and it is read, over the first acad.pgp of the support folders, when a
        /// drawing is opened and by REINIT. The app sets <c>%AppData%\OpenCAD2D\acad.pgp</c>; null, as in a test, for none.
        /// </summary>
        public string PgpPath { get; set; }

        /// <summary>Gets or sets the model sources a host that makes drawings from a model gives; nothing of the presenter shows or reads them.</summary>
        public IReadOnlyList<CadSourceInfo> SettingsSources
        {
            get => _sources;
            set => _sources = value ?? Array.Empty<CadSourceInfo>();
        }

        /// <summary>
        /// Starts a session with the shortest and longest arc of a revision cloud the settings keep (REVCLOUDMINARCLENGTH and
        /// REVCLOUDMAXARCLENGTH, which AutoCAD keeps in the profile between sessions, probe m/routines M6); nothing where none is kept.
        /// The approximate length (REVCLOUDAPPROXARCLEN) is not kept, as AutoCAD does not keep it.
        /// </summary>
        private void SeedRevcloudLengths(CadCommandSession session)
        {
            if (_settings.RevcloudMinimumArcLength > 0.0 && _settings.RevcloudMaximumArcLength > 0.0)
            {
                session.Remembered["revcloud.least"] = _settings.RevcloudMinimumArcLength;
                session.Remembered["revcloud.most"] = _settings.RevcloudMaximumArcLength;
            }
        }

        /// <summary>Keeps the arc lengths REVCLOUD, Arc length or a SETVAR left in a session in the settings, once a command has ended, where they differ from those kept, and gives them to every drawing open.</summary>
        private void KeepRevcloudLengths(CadCommandSession session)
        {
            if (
                session.IsRunning
                || !session.Remembered.TryGetValue("revcloud.least", out double least)
                || !session.Remembered.TryGetValue("revcloud.most", out double most)
                || !(least > 0.0)
                || !(most > 0.0)
                || (least == _settings.RevcloudMinimumArcLength && most == _settings.RevcloudMaximumArcLength)
            )
            {
                return;
            }

            ChangeSettings(
                s =>
                {
                    s.RevcloudMinimumArcLength = least;
                    s.RevcloudMaximumArcLength = most;
                },
                "REVCLOUD"
            );

            // One value for every drawing, as AutoCAD keeps it in the profile: a drawing open before keeps no older one to put back.
            foreach (KnownFile file in _files.Values)
            {
                if (file.Session != null)
                {
                    file.Session.Remembered["revcloud.least"] = least;
                    file.Session.Remembered["revcloud.most"] = most;
                }
            }
        }

        /// <summary>
        /// Starts a session with the ARRAYASSOCIATIVITY value the settings keep (1 associative or 0 separate objects, which
        /// AutoCAD 2021 keeps in the user profile between drawings and sessions).
        /// </summary>
        private void SeedArrayAssociativity(CadCommandSession session) =>
            session.Remembered[CadCommands.ArrayAssociativityKey] = _settings.ArrayAssociativity;

        /// <summary>
        /// Keeps ARRAYASSOCIATIVITY left in a session in the settings where it differs from the value kept (whether changed by
        /// ARRAYASSOCIATIVITY, SETVAR, AutoLISP setvar or ASsociative inside an array command) and gives it to every open drawing.
        /// </summary>
        private void KeepArrayAssociativity(CadCommandSession session)
        {
            if (!session.Remembered.TryGetValue(CadCommands.ArrayAssociativityKey, out double remembered))
            {
                return;
            }

            int value = remembered != 0.0 ? 1 : 0;

            if (value == _settings.ArrayAssociativity)
            {
                return;
            }

            ChangeSettings(s => s.ArrayAssociativity = value, "ARRAYASSOCIATIVITY");

            // One value for every drawing, as AutoCAD keeps it in the profile: a drawing open before keeps no older one to put back.
            foreach (KnownFile file in _files.Values)
            {
                if (file.Session != null)
                {
                    file.Session.Remembered[CadCommands.ArrayAssociativityKey] = value;
                }
            }
        }

        /// <summary>
        /// Starts a session with the LAYISO setting the settings keep (0 off, 1 off with Vpfreeze in a viewport, 2 lock and fade,
        /// which AutoCAD 2021 keeps in the profile as ISO_Vpfreeze between sessions).
        /// </summary>
        private void SeedLayerIsolate(CadCommandSession session)
        {
            session.Remembered[CadCommands.LayerIsolateModeKey] = _settings.LayerIsolate == 2 ? 1.0 : 0.0;
            session.Remembered[CadCommands.LayerIsolateViewportsKey] = _settings.LayerIsolate == 0 ? 1.0 : 0.0;
        }

        /// <summary>
        /// Keeps the LAYISO setting left in a session in the settings where it differs from the one kept, and gives it to every
        /// open drawing, as one value for all of them as AutoCAD keeps it in the profile.
        /// </summary>
        private void KeepLayerIsolate(CadCommandSession session)
        {
            if (
                session.IsRunning
                || !session.Remembered.TryGetValue(CadCommands.LayerIsolateModeKey, out double mode)
                || !session.Remembered.TryGetValue(CadCommands.LayerIsolateViewportsKey, out double viewports)
            )
            {
                return;
            }

            int value =
                mode > 0.5 ? 2
                : viewports > 0.5 ? 0
                : 1;

            if (value == _settings.LayerIsolate)
            {
                return;
            }

            ChangeSettings(s => s.LayerIsolate = value, "LAYISO");

            foreach (KnownFile file in _files.Values)
            {
                if (file.Session != null)
                {
                    SeedLayerIsolate(file.Session);
                }
            }
        }

        /// <summary>
        /// Starts a session with the PLOTTRANSPARENCYOVERRIDE value the settings keep (0 never, 1 obey plot setting, 2 always,
        /// which AutoCAD 2021 keeps in the user profile registry between drawings and sessions).
        /// </summary>
        private void SeedPlotTransparencyOverride(CadCommandSession session) =>
            session.Remembered[CadCommands.PlotTransparencyOverrideKey] = _settings.PlotTransparencyOverride;

        /// <summary>
        /// Keeps PLOTTRANSPARENCYOVERRIDE left in a session in the settings where it differs from the value kept and gives it
        /// to every open drawing.
        /// </summary>
        private void KeepPlotTransparencyOverride(CadCommandSession session)
        {
            if (!session.Remembered.TryGetValue(CadCommands.PlotTransparencyOverrideKey, out double remembered))
            {
                return;
            }

            int value = Math.Max(0, Math.Min(2, (int)Math.Round(remembered)));

            if (value == _settings.PlotTransparencyOverride)
            {
                return;
            }

            ChangeSettings(s => s.PlotTransparencyOverride = value, "PLOTTRANSPARENCYOVERRIDE");

            foreach (KnownFile file in _files.Values)
            {
                if (file.Session != null)
                {
                    file.Session.Remembered[CadCommands.PlotTransparencyOverrideKey] = value;
                }
            }
        }

        // Registry-stored system variables kept across sessions in GlobalSettings.SavedVariables (AutoCAD 2021 Registry parity).
        private static readonly string[] PersistedAppVariables =
        {
            "ACADLSPASDOC",
            "ANNOAUTOSCALE",
            "APBOX",
            "ATTDIA",
            "ATTMULTI",
            "ATTREQ",
            "AUTOSNAP",
            "AUTOSNAPSIZE",
            "BACKGROUNDPLOT",
            "BLIPMODE",
            "CCONSTRAINTFORM",
            "CENTERMT",
            "CMDDIA",
            "COMMANDPREVIEW",
            "CONSTRAINTBARDISPLAY",
            "CONSTRAINTBARMODE",
            "CONSTRAINTINFER",
            "CONSTRAINTNAMEFORMAT",
            "CONSTRAINTSOLVEMODE",
            "COPYMODE",
            "DBLCLKEDIT",
            "DIMCONTINUEMODE",
            "DRAGMODE",
            "DRAGP1",
            "DRAGP2",
            "DYNCONSTRAINTMODE",
            "DYNDIGRIP",
            "DYNDIVIS",
            "DYNINFOTIPS",
            "DYNPICOORDS",
            "DYNPIFORMAT",
            "DYNPIVIS",
            "DYNTOOLTIPS",
            "FIELDDISPLAY",
            "FILEDIA",
            "GRIPBLOCK",
            "GRIPCOLOR",
            "GRIPCONTOUR",
            "GRIPHOT",
            "GRIPHOVER",
            "GRIPOBJLIMIT",
            "GRIPS",
            "GRIPSUBOBJMODE",
            "GRIPTIPS",
            "HPASSOC",
            "HPDLGMODE",
            "HPGAPTOL",
            "HPORIGINMODE",
            "HYPERLINKOPTIONS",
            "INSUNITSDEFSOURCE",
            "INSUNITSDEFTARGET",
            "LAYLOCKFADECTL",
            "LAYOUTCREATEVIEWPORT",
            "LISPINIT",
            "MATCHMODE",
            "OBJECTISOLATIONMODE",
            "OLEHIDE",
            "OLEQUALITY",
            "OSNAPCOORD",
            "PAPERUPDATE",
            "PARAMETERCOPYMODE",
            "PDFIMPORTFILTER",
            "PDFIMPORTIMAGEPATH",
            "PDFIMPORTLAYERS",
            "PDFIMPORTMODE",
            "PDFOSNAP",
            "PDFSHX",
            "PEDITACCEPT",
            "PICKADD",
            "PICKAUTO",
            "PICKDRAG",
            "PICKFIRST",
            "PICKSTYLE",
            "PLINECONVERTMODE",
            "PLINETYPE",
            "PLOTOFFSET",
            "PREVIEWCREATIONTRANSPARENCY",
            "PREVIEWFILTER",
            "PROPOBJLIMIT",
            "PSTYLEPOLICY",
            "PUBLISHALLSHEETS",
            "QAFLAGS",
            "QPLOCATION",
            "QPMODE",
            "REVCLOUDARCVARIANCE",
            "REVCLOUDCREATEMODE",
            "REVCLOUDGRIPS",
            "SELECTIONANNODISPLAY",
            "SELECTIONAREA",
            "SELECTIONAREAOPACITY",
            "SELECTIONCYCLING",
            "SELECTIONEFFECT",
            "SELECTSIMILARMODE",
            "SETBYLAYERMODE",
            "SHOWPAGESETUPFORNEWLAYOUTS",
            "TEMPOVERRIDES",
            "TRACKPATH",
            "TRIMEXTENDMODE",
            "UCSSELECTMODE",
            "XDWGFADECTL",
            "XFADECTL",
            "XLOADCTL",
            "XREFTYPE",
        };

        // The app-kept variables that something shown reads from the settings: the canvas (the fade of external references, how a
        // window is selected, the AutoSnap marker, the aperture box, the tracking paths, the double click, the grips), the Properties palette
        // (its limit) and the hyperlinks.
        private static readonly HashSet<string> LiveAppVariables = new HashSet<string>(
            new[]
            {
                "APBOX",
                "AUTOSNAPSIZE",
                "DBLCLKEDIT",
                "GRIPBLOCK",
                "GRIPCOLOR",
                "GRIPCONTOUR",
                "GRIPHOT",
                "GRIPHOVER",
                "GRIPOBJLIMIT",
                "GRIPS",
                "GRIPTIPS",
                "HYPERLINKOPTIONS",
                "PICKAUTO",
                "PICKDRAG",
                "PREVIEWFILTER",
                "PROPOBJLIMIT",
                "TRACKPATH",
                "XDWGFADECTL",
            },
            StringComparer.OrdinalIgnoreCase
        );

        private readonly Dictionary<string, string> _lastAppVariables = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase
        );

        /// <summary>Seeds registry-stored system variables from GlobalSettings when a session starts or settings are applied.</summary>
        private void SeedAppVariables(CadCommandSession session)
        {
            session.Remembered["lwunits"] = _settings.LineweightsInInches ? 0.0 : 1.0;
            session.Document.DefaultLineWeight = _settings.DefaultLineweight / 100.0;
            session.Document.GripSize = _settings.GripSize;
            session.Document.GripMultifunctional = _settings.GripMultifunctional;
            session.Document.GripDynamicColor = _settings.GripDynamicColor;

            foreach (string name in PersistedAppVariables)
            {
                CadSystemVariable variable = session.Registry.FindVariable(name);

                if (variable == null || variable.IsReadOnly)
                {
                    continue;
                }

                if (
                    _settings.SavedVariables.TryGetValue(name, out string saved)
                    && TryParseAppVariable(variable, saved, out object parsed)
                )
                {
                    variable.SeedValue(session, parsed);
                }

                _lastAppVariables[name] = FormatAppVariable(variable, session);
            }
        }

        /// <summary>
        /// Keeps AUTOSNAP as it is once POLAR or OTRACK was switched by a key or a button, ORTHO turning POLAR off too: no command
        /// need end after it for the switch to hold at the next start, as AutoCAD writes it to the registry at once.
        /// </summary>
        internal void KeepAutosnap(StatusToggleViewModel toggle)
        {
            if (toggle.Name != "POLAR" && toggle.Name != "OTRACK" && toggle.Name != "ORTHO")
            {
                return;
            }

            KeepSavedVariable("AUTOSNAP", Autosnap());
        }

        /// <summary>Keeps QPMODE at once when Quick Properties is switched by the button or the key, as <see cref="KeepAutosnap"/> keeps AUTOSNAP.</summary>
        private void KeepQuickPropertiesMode() => KeepSavedVariable("QPMODE", QuickPropertiesMode);

        private void KeepSavedVariable(string name, int number)
        {
            string value = number.ToString(CultureInfo.InvariantCulture);
            _lastAppVariables[name] = value;

            if (!_settings.SavedVariables.TryGetValue(name, out string saved) || saved != value)
            {
                ChangeSettings(s => s.SavedVariables[name] = value, name);
            }
        }

        private static readonly TimeSpan KeptVariableBurst = TimeSpan.FromSeconds(2);

        // Far more than a person sets in the span: only a program's sets are held back.
        private const int KeptVariablesAtOnce = 10;

        private DispatcherTimer _keptVariableTimer;

        private Stopwatch _keptVariableSpan;

        private int _keptVariableWrites;

        private bool _keptVariablesUnwritten;

        /// <summary>Persists changed registry-stored system variables (including LWUNITS and LWDEFAULT) into GlobalSettings and propagates them to open drawings.</summary>
        private void KeepAppVariables(CadCommandSession session)
        {
            if (session.IsRunning)
            {
                return;
            }

            if (session.Remembered.TryGetValue("lwunits", out double lwUnitsRaw))
            {
                bool inInches = lwUnitsRaw == 0.0;

                if (inInches != _settings.LineweightsInInches)
                {
                    ChangeSettings(s => s.LineweightsInInches = inInches, "LWUNITS");

                    foreach (KnownFile file in _files.Values)
                    {
                        if (file.Session != null)
                        {
                            file.Session.Remembered["lwunits"] = inInches ? 0.0 : 1.0;
                        }
                    }
                }
            }

            int lwDefault = (int)Math.Round(session.Document.DefaultLineWeight * 100.0);

            if (lwDefault != _settings.DefaultLineweight && GlobalSettings.Lineweights.Contains(lwDefault))
            {
                ChangeSettings(s => s.DefaultLineweight = lwDefault, "LWDEFAULT");

                foreach (KnownFile file in _files.Values)
                {
                    if (file.Document != null && !ReferenceEquals(file.Document, session.Document))
                    {
                        file.Document.DefaultLineWeight = lwDefault / 100.0;
                        file.Document.Regen();
                    }
                }
            }

            List<KeyValuePair<string, string>> changed = null;

            foreach (string name in PersistedAppVariables)
            {
                CadSystemVariable variable = session.Registry.FindVariable(name);

                if (variable == null || variable.IsReadOnly)
                {
                    continue;
                }

                string now = FormatAppVariable(variable, session);

                if (
                    _lastAppVariables.TryGetValue(name, out string prev)
                    && string.Equals(now, prev, StringComparison.Ordinal)
                )
                {
                    continue;
                }

                _lastAppVariables[name] = now;

                if (prev != null)
                {
                    (changed ?? (changed = new List<KeyValuePair<string, string>>())).Add(
                        new KeyValuePair<string, string>(name, now)
                    );
                }
            }

            if (changed == null)
            {
                return;
            }

            KeepVariables(
                s =>
                {
                    foreach (KeyValuePair<string, string> pair in changed)
                    {
                        s.SavedVariables[pair.Key] = pair.Value;
                    }
                },
                session.LastCommandName ?? "SETVAR"
            );

            // A variable the canvas or the palettes draw by reaches them at once, as one of Options does.
            if (changed.Any(c => LiveAppVariables.Contains(c.Key)))
            {
                SettingsApplied?.Invoke(this, EventArgs.Empty);
            }

            if (changed.Any(c => string.Equals(c.Key, "PROPOBJLIMIT", StringComparison.OrdinalIgnoreCase)))
            {
                RaiseSelectedGeneral();
                UpdateProperties();
            }

            foreach (KnownFile file in _files.Values)
            {
                if (file.Session == null || ReferenceEquals(file.Session, session))
                {
                    continue;
                }

                foreach (KeyValuePair<string, string> pair in changed)
                {
                    CadSystemVariable variable = file.Session.Registry.FindVariable(pair.Key);

                    if (variable != null && TryParseAppVariable(variable, pair.Value, out object parsed))
                    {
                        variable.SeedValue(file.Session, parsed);
                    }
                }
            }
        }

        /// <summary>
        /// Keeps variables set from outside a command: <see cref="KeptVariablesAtOnce"/> sets within
        /// <see cref="KeptVariableBurst"/> are each written to the settings file at once; those beyond are in use at once
        /// and written together when the span is over, so that a program setting a variable a thousand times does not write
        /// the file a thousand times. A crash loses no more than that span.
        /// </summary>
        /// <param name="change">What to change.</param>
        /// <param name="what">What was changed, for the log line.</param>
        private void KeepVariables(Action<GlobalSettings> change, string what)
        {
            if (_keptVariableSpan == null || _keptVariableSpan.Elapsed >= KeptVariableBurst)
            {
                _keptVariableSpan = Stopwatch.StartNew();
                _keptVariableWrites = 0;
            }

            if (_keptVariableWrites < KeptVariablesAtOnce)
            {
                _keptVariableWrites++;
                _keptVariableTimer?.Stop();
                _keptVariablesUnwritten = false;
                ChangeSettings(change, what);
                return;
            }

            change(_settings);
            _keptVariablesUnwritten = true;

            if (_keptVariableTimer == null)
            {
                _keptVariableTimer = new DispatcherTimer(DispatcherPriority.Background)
                {
                    Interval = KeptVariableBurst,
                };
                _keptVariableTimer.Tick += (s, e) => WriteKeptVariables();
            }

            // Not started again by the sets that follow: a burst without an end is still written once a span.
            if (!_keptVariableTimer.IsEnabled)
            {
                _keptVariableTimer.Start();
            }
        }

        /// <summary>Writes the kept variables of a burst that are not yet in the settings file.</summary>
        internal void WriteKeptVariables()
        {
            _keptVariableTimer?.Stop();

            if (_keptVariablesUnwritten)
            {
                _keptVariablesUnwritten = false;
                ChangeSettings(_ => { }, "variables were set");
            }
        }

        private static string FormatAppVariable(CadSystemVariable variable, CadCommandSession session)
        {
            object value = variable.ValueForLisp(session);
            return value is int i ? i.ToString(CultureInfo.InvariantCulture)
                : value is double d ? (d + 0.0).ToString("R", CultureInfo.InvariantCulture)
                : value as string ?? string.Empty;
        }

        private static bool TryParseAppVariable(CadSystemVariable variable, string text, out object parsed)
        {
            parsed = null;

            if (text == null)
            {
                return false;
            }

            if (variable.Kind == CadVariableKind.Integer)
            {
                if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i))
                {
                    parsed = i;
                    return true;
                }

                return false;
            }

            if (variable.Kind == CadVariableKind.Real)
            {
                if (
                    double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)
                    && !double.IsNaN(d)
                    && !double.IsInfinity(d)
                )
                {
                    parsed = d;
                    return true;
                }

                return false;
            }

            parsed = text;
            return true;
        }

        /// <summary>Gets the Settings ribbon tab, always shown, last.</summary>
        public CadWorkspaceExtension SettingsTab
        {
            get
            {
                if (_settingsTab == null)
                {
                    _settingsTab = new CadBuiltInTab("Settings", new SettingsRibbonViewModel(this));
                    _builtInTabs.Add(_settingsTab);
                }

                return _settingsTab;
            }
        }

        /// <summary>
        /// Applies settings at once: a copy is kept; the snaps, the grid, the coordinates of the status bar and the aliases and
        /// keys of every command line take them now; the window gives the canvas the rest (<see cref="SettingsApplied"/>).
        /// </summary>
        /// <param name="settings">The settings.</param>
        /// <exception cref="ArgumentNullException">Thrown when the settings are null.</exception>
        public void ApplySettings(GlobalSettings settings)
        {
            bool openOnly = _settings.DrawingsShowOpenOnly;
            int propertiesLimit = _settings.SavedWhole("PROPOBJLIMIT", 25000);
            bool firstApply = !_settingsApplied;

            if (_settings != null)
            {
                _settings.SaveSkipped -= OnSettingsSaveSkipped;
            }

            SwapSettings((settings ?? throw new ArgumentNullException(nameof(settings))).Clone());
            _settings.SaveSkipped += OnSettingsSaveSkipped;

            ApplySheetSetOptions();
            UseLoadSecuritySettings();
            UseLispEnvironmentSettings();
            Snap.Modes = _settings.Snaps;
            SyncPluginSnaps();
            Snap.PolarAngle = _settings.PolarAngle * Math.PI / 180.0;
            ApplyPolarMode(_settings.PolarMode);
            Snap.PolarSnap = _settings.PolarSnap;
            Snap.PolarDistance = _settings.PolarDistance;
            Raise(nameof(SnapGridLegacy));
            // GRID and the lineweights are a drawing's own where it has them; the settings' only where it has none.
            foreach (KnownFile file in _files.Values.Where(f => f.Document != null))
            {
                FollowSettings(file);
            }

            if (_current == null)
            {
                SetToggle(Toggles.First(t => t.Name == "GRID"), _settings.Grid);
            }
            else
            {
                LoadDrafting();
            }

            SetToggle(DynamicInput, _settings.DynamicInput);

            foreach (KnownFile file in _files.Values.Where(f => f.Session != null))
            {
                ApplyShortcuts(file.Session.Registry);
            }

            if (firstApply)
            {
                RestoreWindowState();
            }
            else
            {
                // What the window shows stays, whatever the settings given say: they are what it opens with next.
                StoreWindowState();
            }

            _settingsApplied = true;
            RaiseWorkspace();
            TrimHistory();

            foreach (KnownFile file in _files.Values.Where(f => f.Session != null))
            {
                ApplyTextDefaults(file.Session);
                SeedArrayAssociativity(file.Session);
                SeedLayerIsolate(file.Session);
                SeedPlotTransparencyOverride(file.Session);
                SeedAppVariables(file.Session);
                file.Document.Fonts = FontsOf(file.Document);
                file.Document.SupportFolders = _settings.SupportSearchFolders;
                file.Document.PlotStyleFolder = PlotStyleFolder;
                CadCommands.ReloadPgp(file.Session);
            }

            foreach (StatusToggleViewModel toggle in Toggles)
            {
                toggle.ShowShortcutKeys = _settings.ShowShortcutKeysInToolTips;
            }

            Raise(nameof(Title));
            SetCursor(0.0, 0.0);
            RebuildRecent();

            // Settings read from the file, or reset to their defaults, may turn the open drawings view on or off.
            if (openOnly != _settings.DrawingsShowOpenOnly)
            {
                RaiseDrawingsView();
            }

            Raise(nameof(Settings));
            Raise(nameof(GridStyle));
            SyncStatusBarVisibility();
            SyncStatusBarControls();
            _carriedLayerFilterTreeExpanded = string.Equals(
                _settings.LayerManagerDock,
                "Float",
                StringComparison.OrdinalIgnoreCase
            );
            FollowLayerManagerDocument();
            Raise(nameof(IsLayerManagerDocked));
            Raise(nameof(IsLayerManagerFloating));
            RaiseSpaceTabsLayout();
            NoteSettingsNotRead();
            SettingsApplied?.Invoke(this, EventArgs.Empty);

            // PROPOBJLIMIT changed: the palette shows or leaves out the properties of the selection now.
            if (propertiesLimit != _settings.SavedWhole("PROPOBJLIMIT", 25000))
            {
                RaiseSelectedGeneral();
                UpdateProperties();
            }

            if (firstApply)
            {
                OfferRecoveryAtStart();
            }
        }

        private readonly HashSet<string> _autosaveCopies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<CadDocument, HashSet<string>> _untitledAutosaveCopies =
            new Dictionary<CadDocument, HashSet<string>>();
        private FileStream _sessionMarkerStream;
        private string _sessionMarkerPath;
        private string _sessionMarkerFolder;

        /// <summary>
        /// Gets the folder autosave writes copies of untitled drawings to: <see cref="GlobalSettings.EffectiveAutosaveFolder"/>
        /// when <see cref="GlobalSettings.AutosaveFolder"/> is a rooted path or <see cref="SettingsPath"/> is the user's own
        /// settings file; otherwise <c>Autosave</c> beside <see cref="SettingsPath"/>. Tests that create a
        /// <see cref="MainViewModel"/> with a <see cref="SettingsPath"/> of their own get isolated folders; tests sharing
        /// <see cref="DefaultSettingsPath"/> share its folder.
        /// </summary>
        internal string AutosaveFolder
        {
            get
            {
                string configured = GlobalSettings.RootedFolder(_settings.AutosaveFolder);

                if (configured != null)
                {
                    return configured;
                }

                string settingsFile = string.IsNullOrWhiteSpace(SettingsPath)
                    ? GlobalSettings.DefaultPath
                    : System.IO.Path.GetFullPath(SettingsPath);

                if (
                    string.Equals(
                        settingsFile,
                        System.IO.Path.GetFullPath(GlobalSettings.DefaultPath),
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    return _settings.EffectiveAutosaveFolder;
                }

                return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(settingsFile), "Autosave");
            }
        }

        /// <summary>
        /// Runs <see cref="Autosave()"/> once <see cref="GlobalSettings.AutosaveMinutes"/> have passed since
        /// <paramref name="lastAutosave"/>. Advances <paramref name="lastAutosave"/> to <paramref name="now"/> only when no
        /// due drawing was skipped (for the Block Editor, REFEDIT, a running command, an open undo group or a sheet set
        /// publish), so the window's 1-minute timer retries on the very next check after the reason ends instead of waiting
        /// another <see cref="GlobalSettings.AutosaveMinutes"/>.
        /// </summary>
        internal IReadOnlyList<string> AutosaveIfDue(DateTime now, ref DateTime lastAutosave)
        {
            int minutes = _settings.AutosaveMinutes;

            if (minutes <= 0 || (now - lastAutosave).TotalMinutes < minutes)
            {
                return Array.Empty<string>();
            }

            IReadOnlyList<string> written = RunAutosave(out bool skipped);

            if (!skipped)
            {
                lastAutosave = now;
            }

            // As AutoCAD 2021 writes it for its own timed save.
            foreach (string copy in written)
            {
                Say("Automatic save to " + copy + " ...");
            }

            return written;
        }

        /// <summary>
        /// Saves a copy of each open drawing with changes not saved since its last copy, as AutoCAD's autosave does: for a
        /// named drawing, beside the file (plan.autosave.dxf for plan.dxf, plan.dwg.autosave.dxf for plan.dwg,
        /// plan.dwt.autosave.dxf for plan.dwt); for an untitled drawing, in <see cref="AutosaveFolder"/> with a per-drawing
        /// token (Drawing1.dwg_a1b2c3d4.autosave.dxf) so two drawings or two running apps never clash. There is one copy of a
        /// drawing, written over at each autosave, and the user's file itself is never written. With
        /// <see cref="GlobalSettings.AutosaveFormat"/> DWG the copy is .dwg, written by the DWG writer in the version the
        /// drawing is saved as (AutoCAD 2018 where it never was saved as a DWG); a drawing the DWG writer refuses gets no copy
        /// that time, said in the log; a copy that could not be written is said on the command line once, and tried again at the next
        /// autosave with no new edit needed. The numbered copies older versions wrote (plan.autosave1.dxf) are left where they are.
        /// A drawing with a command running, with a reference edited in place (its file would hold the working set's copies, as
        /// <see cref="SaveAs(string)"/> refuses), with the Block Editor open (its copy would hold uncommitted block edits, as
        /// <see cref="Save()"/> refuses; logged when skipped), or with nothing changed since its last copy, is left for the next
        /// time, but that of a command waiting in a drawing not shown is written as it stood before the command, the command left
        /// as it is; so are all of them while a sheet set publish runs. When any due drawing is skipped, the window's autosave clock
        /// is not restarted so the next 1-minute check writes it once the reason ends. A copy this run wrote is removed when the
        /// drawing is saved or closed, as AutoCAD removes its .sv$ file.
        /// </summary>
        /// <returns>The copies written.</returns>
        public IReadOnlyList<string> Autosave() => RunAutosave(out _);

        /// <summary>
        /// Writes the autosave copies as <see cref="Autosave()"/> does, for the moment before the app ends on a fault it cannot go
        /// on from (out of memory): whatever SAVETIME is (even 0, which is off), and for a drawing with a command running or an
        /// undo group open too, as the drawing stands, since the copy is the one chance to keep the work. What a command has changed
        /// for itself meanwhile (the current layer and colour ADDSELECTED sets, until the command ends) is written as it stands, as AutoCAD's
        /// save after a crash writes the drawing as it stands. A drawing with a
        /// reference edited in place or the Block Editor open, or any while a sheet set publish runs, is left as
        /// <see cref="Autosave()"/> leaves it. A drawing in a dry run (trial edits a client means
        /// to throw away) is left out too.
        /// </summary>
        /// <returns>The copies written.</returns>
        public IReadOnlyList<string> AutosaveBeforeEnd() => RunAutosave(out _, true);

        /// <summary>
        /// Writes an autosave copy: of <paramref name="before"/> where given, else of the drawing as it stands, readied as for a
        /// save (<see cref="CadDocument.ReadiedForCopy"/>).
        /// </summary>
        private static void WriteAutosave(CadDocument document, DxfDatabase before, string copy, string version)
        {
            if (before != null)
            {
                CadDrawingFile.Save(before, copy, version, null, null);
                return;
            }

            using (document.ReadiedForCopy())
            {
                CadDrawingFile.Save(document.Database, copy, version, null, null);
            }
        }

        /// <summary>
        /// Runs <see cref="Autosave()"/> and reports in <paramref name="skipped"/> whether any modified drawing due for
        /// autosave was left for later (Block Editor, REFEDIT, a running command, an open undo group or a sheet set publish).
        /// </summary>
        private IReadOnlyList<string> RunAutosave(out bool skipped, bool beforeEnd = false)
        {
            var written = new List<string>();
            skipped = false;

            if (!beforeEnd && _settings.AutosaveMinutes <= 0)
            {
                return written;
            }

            // A sheet set publish reads the drawings on another thread: nothing is written until it ends, and the next autosave
            // takes the changes.
            if (IsPublishing)
            {
                skipped = _files.Values.Any(f => f.Document != null && f.Document.IsModified && f.AutosaveDue);
                return written;
            }

            bool dwg = _settings.AutosaveFormat == "DWG";

            foreach (
                KnownFile file in _files
                    .Values.Where(f => f.Document != null && f.Document.IsModified && f.AutosaveDue)
                    .OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(f => f.Path, StringComparer.Ordinal)
            )
            {
                // A drawing opened read-only may be open elsewhere, where the copy beside it is that one's.
                bool hasFile = file.Document.HasFile && !file.Document.IsReadOnly;
                string path = hasFile ? file.Document.FileName : file.Document.Title;

                if (file.Document.BlockEditor != null)
                {
                    skipped = true;
                    GeometryHelperLog.Info(
                        "MainViewModel: autosave skipped " + path + " while the Block Editor is open."
                    );
                    continue;
                }

                // A command waiting in a drawing not shown may wait for hours: the drawing is written as it stood before it.
                bool waiting = !beforeEnd && file != _current && (file.Session.IsRunning || file.Session.IsLispWaiting);

                if (
                    (!beforeEnd && !waiting && (file.Session.IsRunning || file.Document.IsInGroup))
                    || file.Document.RefEdit != null
                    || (beforeEnd && file.Document.IsDryRun)
                )
                {
                    skipped = true;
                    continue;
                }

                try
                {
                    string copy = hasFile ? AutosaveCopy(path, dwg) : UntitledAutosaveCopy(file, dwg);
                    bool storedInAutosaveFolder = !hasFile;

                    if (storedInAutosaveFolder)
                    {
                        CadSettingsFile.EnsureDirectory(CadSettingsFile.DirectoryOf(copy));
                    }

                    // The copy is written to a .tmp file and put in the place of the last one when whole, so that a drawing the
                    // writer fails on, or a disk that fills, leaves the last copy; a viewport VPMAX has maximized is written as it
                    // was before, as a save writes it.
                    string version =
                        dwg && CadDrawingFile.IsDwgVersion(file.Document.SaveVersion)
                            ? file.Document.SaveVersion
                            : null;

                    // Null where the waiting command has written nothing: the drawing as it stands is the one before it.
                    DxfDatabase before = waiting ? file.Document.StateBeforeGroup() : null;

                    try
                    {
                        WriteAutosave(file.Document, before, copy, version);
                    }
                    catch (Exception ex) when (hasFile && (ex is IOException || ex is UnauthorizedAccessException))
                    {
                        // Drawing folder is read-only or unavailable: fall back to AutosaveFolder so the user keeps a copy.
                        GeometryHelperLog.Warn(
                            "MainViewModel: could not write autosave copy beside "
                                + path
                                + "; falling back to the autosave folder.",
                            ex
                        );
                        copy = UntitledAutosaveCopy(file, dwg);
                        storedInAutosaveFolder = true;
                        CadSettingsFile.EnsureDirectory(CadSettingsFile.DirectoryOf(copy));

                        WriteAutosave(file.Document, before, copy, version);
                    }

                    // What the command has changed is not in a copy of the drawing before it: the drawing stays due.
                    file.AutosaveDue = before != null;
                    file.AutosaveFailed = false;

                    if (!storedInAutosaveFolder)
                    {
                        _autosaveCopies.Add(copy);
                    }
                    else
                    {
                        if (!_untitledAutosaveCopies.TryGetValue(file.Document, out HashSet<string> copies))
                        {
                            copies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            _untitledAutosaveCopies[file.Document] = copies;
                        }

                        copies.Add(copy);
                    }

                    written.Add(copy);
                }
                catch (Exception ex)
                    when (ex is IOException
                        || ex is UnauthorizedAccessException
                        || ex is NotSupportedException
                        || ex is ArgumentException
                    )
                {
                    // The drawing stays due, so that the next try (a lock may have ended) writes it without another edit; the
                    // failure is said the first time only.
                    GeometryHelperLog.Warn(
                        "MainViewModel: the autosave copy of " + path + " could not be written.",
                        ex
                    );

                    if (!file.AutosaveFailed)
                    {
                        file.AutosaveFailed = true;
                        Say(
                            "Autosave could not write a copy of " + CadSettingsFile.FileNameOf(path) + ": " + ex.Message
                        );
                    }
                }
            }

            if (written.Count > 0)
            {
                RecordAutosaveSessionMarker();
                GeometryHelperLog.Info("MainViewModel: autosaved " + written.Count + " drawing(s).");
            }

            return written;
        }

        /// <summary>
        /// Keeps a per-session lock marker (<c>session-&lt;guid&gt;.lock</c>) held open with <see cref="FileShare.None"/> in
        /// <see cref="AutosaveFolder"/> listing every autosave copy this session has written, so the next start after a crash
        /// offers only dead sessions' copies and ignores live sessions.
        /// </summary>
        private void RecordAutosaveSessionMarker()
        {
            string folder = AutosaveFolder;

            try
            {
                if (
                    _sessionMarkerStream != null
                    && !string.Equals(_sessionMarkerFolder, folder, StringComparison.OrdinalIgnoreCase)
                )
                {
                    CloseAutosaveSessionMarker();
                }

                if (_sessionMarkerStream == null)
                {
                    Directory.CreateDirectory(folder);
                    _sessionMarkerPath = System.IO.Path.Combine(
                        folder,
                        "session-" + Guid.NewGuid().ToString("N") + ".lock"
                    );
                    _sessionMarkerStream = new FileStream(
                        _sessionMarkerPath,
                        FileMode.CreateNew,
                        FileAccess.ReadWrite,
                        FileShare.None
                    );
                    _sessionMarkerFolder = folder;
                }
            }
            catch (Exception ex)
                when (ex is IOException
                    || ex is UnauthorizedAccessException
                    || ex is NotSupportedException
                    || ex is ArgumentException
                )
            {
                GeometryHelperLog.Warn("MainViewModel: the autosave session marker could not be written.", ex);
                return;
            }

            RewriteAutosaveSessionMarker();
        }

        /// <summary>Rewrites the active session marker with the copies this session still holds, when a marker is open.</summary>
        private void RewriteAutosaveSessionMarker()
        {
            if (_sessionMarkerStream == null)
            {
                return;
            }

            try
            {
                _sessionMarkerStream.Seek(0, SeekOrigin.Begin);
                _sessionMarkerStream.SetLength(0);

                var active = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (string copy in _autosaveCopies)
                {
                    active.Add(copy);
                }

                foreach (HashSet<string> copies in _untitledAutosaveCopies.Values)
                {
                    foreach (string copy in copies)
                    {
                        active.Add(copy);
                    }
                }

                using (var writer = new StreamWriter(_sessionMarkerStream, new UTF8Encoding(false), 1024, true))
                {
                    foreach (string copy in active)
                    {
                        writer.WriteLine(copy);
                    }

                    writer.Flush();
                }

                _sessionMarkerStream.Flush();
            }
            catch (Exception ex)
                when (ex is IOException
                    || ex is UnauthorizedAccessException
                    || ex is NotSupportedException
                    || ex is ArgumentException
                )
            {
                GeometryHelperLog.Warn("MainViewModel: the autosave session marker could not be written.", ex);
            }
        }

        /// <summary>Releases and deletes this session's autosave lock marker on a normal shutdown.</summary>
        private void CloseAutosaveSessionMarker()
        {
            string path = _sessionMarkerPath;
            FileStream stream = _sessionMarkerStream;
            _sessionMarkerStream = null;
            _sessionMarkerPath = null;
            _sessionMarkerFolder = null;

            if (stream != null)
            {
                stream.Dispose();
            }

            if (!string.IsNullOrEmpty(path))
            {
                DeleteAutosaveFile(path);
            }
        }

        /// <summary>
        /// Releases the session lock handle without deleting the marker or any autosave copies, matching what Windows does
        /// when the process terminates abnormally in a crash (for window-free recovery tests).
        /// </summary>
        internal void AbandonAutosaveSessionForTest()
        {
            FileStream stream = _sessionMarkerStream;
            _sessionMarkerStream = null;
            _sessionMarkerPath = null;
            _sessionMarkerFolder = null;

            if (stream != null)
            {
                stream.Dispose();
            }
        }

        private sealed class DeadSessionMarker
        {
            public string MarkerPath;
            public List<string> Paths;
        }

        /// <summary>
        /// Reads stale <c>session-*.lock</c> markers left by dead sessions in <paramref name="folder"/>,
        /// skipping any marker still held open by a live app.
        /// </summary>
        private List<DeadSessionMarker> ReadDeadSessionAutosaveMarkers(string folder)
        {
            var result = new List<DeadSessionMarker>();

            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            {
                return result;
            }

            string[] markers;

            try
            {
                markers = Directory.GetFiles(folder, "session-*.lock");
            }
            catch (Exception ex)
                when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
            {
                return result;
            }

            Array.Sort(markers, StringComparer.OrdinalIgnoreCase);

            foreach (string marker in markers)
            {
                if (
                    !string.IsNullOrEmpty(_sessionMarkerPath)
                    && string.Equals(marker, _sessionMarkerPath, StringComparison.OrdinalIgnoreCase)
                )
                {
                    continue;
                }

                var paths = new List<string>();

                try
                {
                    using (var stream = new FileStream(marker, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        string line;

                        while ((line = reader.ReadLine()) != null)
                        {
                            string trimmed = line.Trim();

                            if (trimmed.Length > 0)
                            {
                                paths.Add(trimmed);
                            }
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    // Held open by another running app: skip it and its copies.
                    continue;
                }

                result.Add(new DeadSessionMarker { MarkerPath = marker, Paths = paths });
            }

            return result;
        }

        /// <summary>
        /// The copy autosave keeps of a drawing's file: plan.autosave.dxf (or .dwg) for plan.dxf, and the whole name of any other
        /// file kept in the copy's, plan.dwg.autosave.dxf for plan.dwg and plan.dwt.autosave.dxf for plan.dwt, as plan.dxf's
        /// would be the same copy otherwise.
        /// </summary>
        private static string AutosaveCopy(string path, bool dwg)
        {
            string fileName = CadSettingsFile.FileNameOf(path);
            string name = fileName.EndsWith(".dxf", StringComparison.OrdinalIgnoreCase)
                ? fileName.Substring(0, fileName.Length - 4)
                : fileName;
            string dir = CadSettingsFile.DirectoryOf(path) ?? string.Empty;
            string combined = string.IsNullOrEmpty(dir)
                ? name + ".autosave" + (dwg ? ".dwg" : ".dxf")
                : dir.TrimEnd('\\', '/') + "\\" + name + ".autosave" + (dwg ? ".dwg" : ".dxf");
            return combined;
        }

        /// <summary>
        /// The copy autosave keeps of an untitled drawing in <see cref="AutosaveFolder"/>: Drawing1.dwg_a1b2c3d4.autosave.dxf
        /// (or .dwg), keeping the drawing's title to tell Drawing1 and Drawing2 apart and a per-drawing 8-hex-char tag so two
        /// running apps or a crash copy left behind never clash.
        /// </summary>
        private string UntitledAutosaveCopy(KnownFile file, bool dwg)
        {
            if (string.IsNullOrEmpty(file.AutosaveToken))
            {
                file.AutosaveToken = Guid.NewGuid().ToString("N").Substring(0, 8);
            }

            string title = file.Document?.Title;
            string name =
                !string.IsNullOrEmpty(title) && title.EndsWith(".dxf", StringComparison.OrdinalIgnoreCase)
                    ? System.IO.Path.GetFileNameWithoutExtension(title)
                    : title;
            string safe = SanitizeAutosaveName(name);
            return System.IO.Path.Combine(
                AutosaveFolder,
                safe + "_" + file.AutosaveToken + ".autosave" + (dwg ? ".dwg" : ".dxf")
            );
        }

        /// <summary>Turns an untitled drawing's title into a safe file-name stem, falling back to "Drawing" when empty.</summary>
        private static string SanitizeAutosaveName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return "Drawing";
            }

            char[] invalid = System.IO.Path.GetInvalidFileNameChars();
            char[] chars = name.Trim().ToCharArray();

            for (int i = 0; i < chars.Length; i++)
            {
                if (Array.IndexOf(invalid, chars[i]) >= 0)
                {
                    chars[i] = '_';
                }
            }

            string cleaned = new string(chars).Trim().TrimEnd('.');
            return cleaned.Length == 0 ? "Drawing" : cleaned;
        }

        /// <summary>Removes one autosave copy file quietly, logging any failure to delete.</summary>
        private static void DeleteAutosaveFile(string copy)
        {
            try
            {
                if (File.Exists(copy))
                {
                    File.Delete(copy);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                GeometryHelperLog.Warn("MainViewModel: the autosave copy " + copy + " could not be removed.", ex);
            }
        }

        /// <summary>
        /// Removes the copies this run of the app wrote of a file, in either format, where there are any; a copy an earlier run
        /// left (after a crash) is kept for the Drawing Recovery Manager, and one that cannot be removed is left.
        /// </summary>
        private void DeleteAutosaveCopies(string path)
        {
            bool removed = false;

            foreach (bool dwg in new[] { false, true })
            {
                string copy = AutosaveCopy(path, dwg);

                if (!_autosaveCopies.Remove(copy))
                {
                    continue;
                }

                DeleteAutosaveFile(copy);
                removed = true;
            }

            if (removed)
            {
                RewriteAutosaveSessionMarker();
            }
        }

        /// <summary>Removes the copies this run of the app wrote for an untitled drawing when it is saved or closed normally.</summary>
        private void DeleteUntitledAutosaveCopies(CadDocument document)
        {
            if (document == null || !_untitledAutosaveCopies.TryGetValue(document, out HashSet<string> copies))
            {
                return;
            }

            _untitledAutosaveCopies.Remove(document);

            foreach (string copy in copies)
            {
                DeleteAutosaveFile(copy);
            }

            RewriteAutosaveSessionMarker();
        }

        /// <summary>Strips the trailing <c>_&lt;8 hex chars&gt;</c> token written by <see cref="UntitledAutosaveCopy"/>, if present.</summary>
        private static bool TryStripAutosaveToken(string name, out string stripped)
        {
            if (!string.IsNullOrEmpty(name) && name.Length > 9 && name[name.Length - 9] == '_')
            {
                for (int i = name.Length - 8; i < name.Length; i++)
                {
                    char c = name[i];
                    bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');

                    if (!hex)
                    {
                        stripped = name;
                        return false;
                    }
                }

                stripped = name.Substring(0, name.Length - 9);
                return true;
            }

            stripped = name;
            return false;
        }

        /// <summary>
        /// Whether a file is a copy autosave keeps, and of which drawing: plan.autosave.dxf and plan.autosave.dwg of the DXF
        /// plan.dxf, plan.dwg.autosave.dxf of the DWG plan.dwg, and the numbered copies older versions wrote
        /// (plan.autosave2.dxf, plan.dwg.autosave1.dxf).
        /// </summary>
        /// <param name="path">The file.</param>
        /// <param name="original">The name of the drawing it is a copy of, without the extension where it is a DXF: "plan", "plan.dwg".</param>
        /// <param name="age">0 for the copy autosave writes now, else the number of an older version's copy: 1 is the newest.</param>
        private static bool TryParseAutosaveCopy(string path, out string original, out int age)
        {
            original = null;
            age = 0;
            string extension = System.IO.Path.GetExtension(path);

            if (
                !extension.Equals(".dxf", StringComparison.OrdinalIgnoreCase)
                && !extension.Equals(".dwg", StringComparison.OrdinalIgnoreCase)
            )
            {
                return false;
            }

            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            int at = name.LastIndexOf(".autosave", StringComparison.OrdinalIgnoreCase);

            if (
                at <= 0
                || (
                    name.Length > at + 9
                    && !int.TryParse(
                        name.Substring(at + 9),
                        System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out age
                    )
                )
            )
            {
                return false;
            }

            original = name.Substring(0, at);
            return true;
        }

        /// <summary>Whether a file is a copy autosave keeps: plan.autosave.dxf, plan.autosave.dwg, plan.dwg.autosave2.dxf.</summary>
        private static bool IsAutosaveCopy(string path) => TryParseAutosaveCopy(path, out _, out _);

        /// <summary>
        /// Gives a command line, once settings are applied, what of them its commands read. The text height of Global settings
        /// is not here: it is the <c>$TEXTSIZE</c> and the DIMTXT of a new drawing made from the built-in metric template
        /// (<see cref="NewDrawingWithNoTemplate"/>), and the DIM commands write their words at the current style's DIMTXT. The
        /// width factor of TEXT and MTEXT is not a setting: it is the current text style's, as AutoCAD's.
        /// </summary>
        private void ApplyTextDefaults(CadCommandSession session)
        {
            if (_settingsApplied)
            {
                session.Remembered["lwunits"] = _settings.LineweightsInInches ? 0.0 : 1.0;
            }
        }

        /// <summary>Makes the view model of Options over a copy of the settings in use, on a tab or on a category of the window before it had tabs, which stands for one; null for Files.</summary>
        /// <param name="category">The tab shown first, as Selection, or an old category name, as Shortcuts; null for Files.</param>
        /// <returns>The view model.</returns>
        public GlobalSettingsViewModel CreateGlobalSettings(string category = null) =>
            new GlobalSettingsViewModel(this, category);

        /// <summary>Gets whether the shortcuts table gives <paramref name="gesture"/> a command or toggle.</summary>
        internal bool HasKeyShortcut(string gesture) => TryGetKeyShortcut(gesture, out _);

        private bool TryGetKeyShortcut(string gesture, out string target)
        {
            if (string.IsNullOrEmpty(gesture))
            {
                target = null;
                return false;
            }

            return (Session?.Registry.Shortcuts.Keys ?? _settings.Keys).TryGetValue(gesture, out target);
        }

        /// <summary>
        /// Runs what a key pressed is given in the shortcuts, as "Ctrl+1": a toggle of the status bar, or a command started on the
        /// command line; nothing for a key given nothing, but Ctrl+9, which shows or hides the command line as in AutoCAD,
        /// Ctrl+Shift+H, which hides Properties, the Drawings list and the command line and, pressed again, shows them as they
        /// were (HIDEPALETTES, SHOWPALETTES), Ctrl+R, which works through the next viewport of the layout shown while one is worked through, and F5 and Ctrl+E,
        /// which turn to the next isometric plane (SNAPISOPAIR), a command running going on, F1, which opens the guide at the page of the command running (HELP) and does not end it, and Ctrl+0, which hides the ribbon, Properties and the Drawings list and, pressed again, shows them as they were (CLEANSCREENON, CLEANSCREENOFF).
        /// U, MREDO 1 (and legacy REDO), QSAVE and ERASE get the window's own handling only on Ctrl+Z, Ctrl+Y, Ctrl+S and Delete; given to any other key they run as typed on the command line (QSAVE then asks there, and REDO or MREDO 1 ends a running command even with nothing to redo).
        /// </summary>
        /// <param name="gesture">The key, as the shortcuts write it: Ctrl+1, F3, Ctrl+Shift+P.</param>
        /// <returns>Whether the key was given something, and it ran.</returns>
        public bool RunKey(string gesture)
        {
            if (!TryGetKeyShortcut(gesture, out string target))
            {
                if (string.Equals(gesture, "Ctrl+9", StringComparison.OrdinalIgnoreCase))
                {
                    IsCommandLineShown = !IsCommandLineShown;
                    return true;
                }

                if (string.Equals(gesture, "Ctrl+Shift+H", StringComparison.OrdinalIgnoreCase))
                {
                    // Hides the palettes shown and, pressed again, shows them as they were, as AutoCAD's Ctrl+Shift+H does.
                    if (ArePalettesHidden)
                    {
                        ShowPalettes();
                    }
                    else
                    {
                        HidePalettes();
                    }

                    return true;
                }

                if (string.Equals(gesture, "Ctrl+R", StringComparison.OrdinalIgnoreCase))
                {
                    return CycleViewport();
                }

                if (string.Equals(gesture, "Ctrl+0", StringComparison.OrdinalIgnoreCase))
                {
                    // The clean screen, as AutoCAD's Ctrl+0: the ribbon and the palettes hidden, and shown again when pressed again.
                    ToggleCleanScreen();
                    return true;
                }

                if (
                    string.Equals(gesture, "F5", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(gesture, "Ctrl+E", StringComparison.OrdinalIgnoreCase)
                )
                {
                    return CycleIsoplane();
                }

                return false;
            }

            // A key given PICKSTYLE (Ctrl+Shift+A) or SELECTIONCYCLING switches it, as AutoCAD's, a command running going on.
            if (Session != null && (target == "PICKSTYLE" || target == "SELECTIONCYCLING"))
            {
                if (target == "PICKSTYLE")
                {
                    Session.TogglePickStyle();
                }
                else
                {
                    Session.ToggleSelectionCycling();
                    SyncStatusBarControls();
                }

                return true;
            }

            // A key given PROPERTIES (Ctrl+1) shows Properties when it is hidden and hides it when it is shown while a
            // drawing is open, as AutoCAD's Ctrl+1; on the start screen (no drawing open) Properties is hidden, so Ctrl+1
            // leaves the saved state untouched. Typed, PROPERTIES still shows Properties and PROPERTIESCLOSE hides it.
            if (target == "PROPERTIES")
            {
                if (!HasDocument)
                {
                    return true;
                }

                if (IsPropertiesPanelShown)
                {
                    IsPropertiesPanelShown = false;
                }
                else
                {
                    IsPropertiesPanelShown = true;
                    PropertiesRequested?.Invoke(this, EventArgs.Empty);
                }

                return true;
            }

            // A key given QPMODE (Ctrl+Shift+P) switches the Quick Properties panel on or off, as AutoCAD's.
            if (target == "QPMODE")
            {
                ToggleQuickPropertiesMode();
                return true;
            }

            if (target == "DRAWINGS")
            {
                IsFileListShown = !IsFileListShown;
                return true;
            }

            // A key given ADCENTER shows the DesignCenter palette when it is closed and closes it when it is open, as AutoCAD's Ctrl+2.
            if (target == "ADCENTER" && ToggleDesignCenter())
            {
                return true;
            }

            // A key given TOOLPALETTES shows the tool palettes when they are closed and closes them when they are open, as AutoCAD's Ctrl+3.
            if (target == "TOOLPALETTES" && ToggleToolPalettes())
            {
                return true;
            }

            // A key given QUICKCALC or SHEETSET (AutoCAD's Ctrl+8 and Ctrl+4) works as the palette's button does: it shows the palette when it
            // is closed and closes it when it is open, and leaves a command running going on where the palette may be shown with one.
            if (target == "QUICKCALC" || target == "SHEETSET")
            {
                StartButtonCommand(target);
                return _current != null || CanRunWithoutDocument(target);
            }

            // A key given RIBBON (no key at first) shows the ribbon when it is hidden and hides it when it is shown; typed, RIBBON still
            // shows it and RIBBONCLOSE hides it.
            if (target == "RIBBON")
            {
                IsRibbonShown = !IsRibbonShown;
                return true;
            }

            // A key given TEXTSCR (F2) shows the text window beside a command running, which it does not end, as AutoCAD's F2.
            if (target == "TEXTSCR" && OpenTextWindow())
            {
                return true;
            }

            // A key given HELP (F1) opens the guide at the page of the command running, which it does not end, as AutoCAD's F1;
            // with none running, or no drawing open, at the index of the guide. It is no command typed, as F2 is none: nothing is
            // written, and Enter does not repeat it.
            if (target == "HELP")
            {
                if (Session != null && Session.IsRunning)
                {
                    return Session.ShowHelp();
                }

                OpenGuide?.Invoke(CadHelp.Index);
                return OpenGuide != null;
            }

            // The built-in defaults (Ctrl+Z for U, Ctrl+Y for MREDO 1 / legacy REDO, Ctrl+S for QSAVE, Delete for ERASE) keep the
            // window's own behaviour: committing a pending wheel view first, leaving a running command alone on an
            // empty Redo, cancelling a running command before Save As on an untitled drawing, and erasing only when
            // objects are selected. Another key assigned to U, REDO, MREDO 1, QSAVE or ERASE runs the command as typed below.
            if (target == "U" && string.Equals(gesture, "Ctrl+Z", StringComparison.OrdinalIgnoreCase))
            {
                Undo();
                return true;
            }

            if (
                (target == "MREDO 1" || target == "REDO")
                && string.Equals(gesture, "Ctrl+Y", StringComparison.OrdinalIgnoreCase)
            )
            {
                Redo();
                return true;
            }

            if (target == "QSAVE" && string.Equals(gesture, "Ctrl+S", StringComparison.OrdinalIgnoreCase))
            {
                Save();
                return true;
            }

            if (target == "ERASE" && string.Equals(gesture, "Delete", StringComparison.OrdinalIgnoreCase))
            {
                EraseSelection();
                return true;
            }

            StatusToggleViewModel toggle = FindToggle(target);

            if (toggle != null)
            {
                if (
                    toggle.Name == "OSNAP"
                    && string.Equals(gesture, "F3", StringComparison.OrdinalIgnoreCase)
                    && !_settings.F3TogglesSnaps
                )
                {
                    return false;
                }

                toggle.IsOn = !toggle.IsOn;
                return true;
            }

            if (_current == null)
            {
                // QUIT and the other commands of the window that need no drawing (Ctrl+Q), then the extensions' own.
                return RunWindowCommandWithoutDocument(target) || _extensions.Any(e => e.TryRunWithoutDocument(target));
            }

            StartCommand(target);
            return true;
        }

        /// <summary>The names of the commands of the command line shown, or of a new one where none is, in ordinal order.</summary>
        internal IReadOnlyList<string> CommandNames()
        {
            var names = new SortedSet<string>(Preview().Commands.Select(c => c.Name), StringComparer.OrdinalIgnoreCase);

            if (Session == null && _plugins != null)
            {
                names.UnionWith(
                    new[]
                    {
                        CadPluginManager.LoadCommand,
                        CadPluginManager.UnloadCommand,
                        CadPluginManager.ReloadCommand,
                    }
                );
                names.UnionWith(
                    _plugins.Plugins.Where(p => p.IsLoaded).SelectMany(p => p.Plugin.Commands).Select(c => c.Name)
                );
            }

            return names.ToList();
        }

        /// <summary>The aliases and keys of the command line shown, or of a new one where none is.</summary>
        internal CadShortcuts CurrentShortcuts() => Preview().Shortcuts;

        /// <summary>
        /// The aliases and keys added to the command line shown (or a new one where none is) outside AutoCAD's table and
        /// outside the settings, such as by plugins, extensions or the window.
        /// </summary>
        internal CadShortcuts ExtraShortcuts() => ExtraShortcutsOf(Preview());

        /// <summary>
        /// Merges the aliases or keys of <paramref name="settings"/> over <paramref name="extras"/> (those a plugin, an
        /// extension or the window added), the settings winning on a shared key.
        /// </summary>
        internal static IReadOnlyDictionary<string, string> MergeShortcuts(
            IReadOnlyDictionary<string, string> extras,
            IReadOnlyDictionary<string, string> settings
        )
        {
            var merged = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, string> pair in extras)
            {
                merged[pair.Key] = pair.Value;
            }

            foreach (KeyValuePair<string, string> pair in settings)
            {
                merged[pair.Key] = pair.Value;
            }

            return merged;
        }

        /// <summary>The command line shown's registry, or one made as a new document's would be, with no plugin attached.</summary>
        private CadCommandRegistry Preview()
        {
            if (Session != null)
            {
                return Session.Registry;
            }

            CadCommandRegistry registry = CadCommandRegistry.CreateDefault();
            AddWindowCommands(registry);

            foreach (CadWorkspaceExtension extension in _extensions)
            {
                extension.AddCommands(registry);
            }

            ApplyShortcuts(registry);
            return registry;
        }

        /// <summary>Asks the window for Options on a tab or an old category name.</summary>
        internal void RequestSettings(string category) => _settingsRequested?.Invoke(this, category);

        /// <summary>
        /// Tells the user once per session when a settings save is skipped because the settings file could not be opened when
        /// OpenCAD2D started.
        /// </summary>
        /// <param name="path">The path of the settings file that was left alone.</param>
        internal void NoteSettingsSaveSkipped(string path)
        {
            if (_notifiedSettingsSaveSkipped)
            {
                return;
            }

            _notifiedSettingsSaveSkipped = true;
            Say(
                "The settings were not saved: "
                    + path
                    + " could not be read when OpenCAD2D started (another program may hold it). Close the other program and restart OpenCAD2D."
            );
        }

        private void OnSettingsSaveSkipped(object sender, string path) => NoteSettingsSaveSkipped(path);

        // Tells the user, once, that the settings file did not read: the defaults are in use, and where the file's copy is.
        private void NoteSettingsNotRead()
        {
            if (_notifiedSettingsNotRead || !_settings.DidNotParse)
            {
                return;
            }

            _notifiedSettingsNotRead = true;
            string copy = _settings.KeptAsidePath;
            Say(
                "The settings file "
                    + SettingsPath
                    + " does not read (it is damaged or cut off); the defaults are used."
                    + (copy == null ? string.Empty : " A copy of it is kept as " + copy + ".")
            );
        }

        /// <summary>
        /// The aliases acad.pgp gives the command lines: those of the first acad.pgp of the support folders, then those of
        /// <see cref="PgpPath"/> over them, that a command line can use. Where no drawing is open, the same as a new drawing reads.
        /// </summary>
        internal IReadOnlyList<KeyValuePair<string, string>> PgpAliases() =>
            CadCommands.UsablePgpAliases(Preview(), CadPgpFile.FilesOf(_settings.SupportSearchFolders, PgpPath))
            ?? new List<KeyValuePair<string, string>>();

        /// <summary>
        /// Writes the aliases the user changed in Options to <see cref="PgpPath"/>, the only acad.pgp the app writes, as AutoCAD's alias
        /// editor does: those new or with another command are set, those taken out are dropped, every other line of the file is left as it
        /// is, and a file not there is made with the changed aliases alone. The command line says which file was written, or why it was not.
        /// </summary>
        /// <param name="before">The aliases Options showed when it opened or was last applied.</param>
        /// <param name="now">The aliases it has now.</param>
        internal void SaveAliasesToPgp(
            IReadOnlyDictionary<string, string> before,
            IReadOnlyDictionary<string, string> now
        )
        {
            var set = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var removed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, string> pair in now)
            {
                if (
                    !before.TryGetValue(pair.Key, out string old)
                    || !string.Equals(old, pair.Value, StringComparison.OrdinalIgnoreCase)
                )
                {
                    set[pair.Key] = pair.Value;
                }
            }

            foreach (string alias in before.Keys.Where(a => !now.ContainsKey(a)))
            {
                removed.Add(alias);
            }

            if (set.Count == 0 && removed.Count == 0)
            {
                return;
            }

            SaySupportAliases(removed);

            if (string.IsNullOrWhiteSpace(PgpPath))
            {
                return;
            }

            // An alias that is AutoCAD's own already is not written new: a reset to AutoCAD's aliases leaves the file clean.
            var notAdded = new HashSet<string>(
                set.Where(p =>
                        CadShortcuts.Default.Aliases.TryGetValue(p.Key, out string own)
                        && string.Equals(own, p.Value, StringComparison.OrdinalIgnoreCase)
                    )
                    .Select(p => p.Key),
                StringComparer.OrdinalIgnoreCase
            );
            string error = CadPgpFile.Write(PgpPath, set, removed, notAdded, out bool changed);

            if (error != null)
            {
                Say("acad.pgp was not saved: " + error);
            }
            else if (changed)
            {
                Say("The command aliases were written to " + PgpPath);
            }
        }

        /// <summary>
        /// Says which of the aliases the user took out come from the acad.pgp of a support folder, which the app only reads: the file the
        /// app writes cannot take them out, so they can only be removed there.
        /// </summary>
        /// <param name="removed">The aliases taken out.</param>
        private void SaySupportAliases(ISet<string> removed)
        {
            string support = CadPgpFile.FilesOf(_settings.SupportSearchFolders, null).FirstOrDefault();
            HashSet<string> held = support == null ? null : CadPgpFile.AliasesOf(support);

            if (held == null)
            {
                return;
            }

            List<string> stay = removed
                .Where(held.Contains)
                .OrderBy(a => a, StringComparer.OrdinalIgnoreCase)
                .ThenBy(a => a, StringComparer.Ordinal)
                .ToList();

            if (stay.Count > 0)
            {
                Say(
                    (stay.Count == 1 ? "The alias " : "The aliases ")
                        + string.Join(", ", stay)
                        + (stay.Count == 1 ? " comes" : " come")
                        + " from "
                        + support
                        + " and can only be removed there."
                );
            }
        }

        /// <summary>
        /// Gives a command line the settings' aliases and keys: those the settings hold win, and those a plugin or an extension
        /// added that AutoCAD's table and the settings before did not stay.
        /// </summary>
        private void ApplyShortcuts(CadCommandRegistry registry)
        {
            CadShortcuts extras = ExtraShortcutsOf(registry);
            IReadOnlyDictionary<string, string> aliases = MergeShortcuts(extras.Aliases, _settings.Aliases);
            IReadOnlyDictionary<string, string> keys = MergeShortcuts(extras.Keys, _settings.Keys);
            AppliedShortcuts applied = _appliedShortcuts.GetOrCreateValue(registry);
            RecordApplied(applied.Aliases, _settings.Aliases, extras.Aliases, CadShortcuts.Default.Aliases);
            RecordApplied(applied.Keys, _settings.Keys, extras.Keys, CadShortcuts.Default.Keys);
            registry.Shortcuts = new CadShortcuts(aliases, keys);

            // What acad.pgp gave is gone with the table replaced; the sessions read the file again after this.
            registry.PgpApplied.Clear();
        }

        /// <summary>
        /// The aliases and keys of <paramref name="registry"/> that came neither from <see cref="CadShortcuts.Default"/> nor
        /// from an earlier <see cref="ApplyShortcuts"/> call, restoring any extra target an earlier <see cref="ApplyShortcuts"/>
        /// call replaced while that command is still in the registry.
        /// </summary>
        private CadShortcuts ExtraShortcutsOf(CadCommandRegistry registry)
        {
            _appliedShortcuts.TryGetValue(registry, out AppliedShortcuts applied);
            return new CadShortcuts(
                ExtraEntries(
                    registry.Shortcuts.Aliases,
                    CadShortcuts.Default.Aliases,
                    applied?.Aliases,
                    registry,
                    registry.PgpApplied
                ),
                ExtraEntries(registry.Shortcuts.Keys, CadShortcuts.Default.Keys, applied?.Keys, registry, null)
            );
        }

        private static IEnumerable<KeyValuePair<string, string>> ExtraEntries(
            IReadOnlyDictionary<string, string> current,
            IReadOnlyDictionary<string, string> autoCad,
            Dictionary<string, AppliedShortcut> applied,
            CadCommandRegistry registry,
            Dictionary<string, CadPgpFile.Applied> fromPgp
        )
        {
            foreach (KeyValuePair<string, string> given in current)
            {
                KeyValuePair<string, string> pair = given;

                // An alias acad.pgp gave is the file's, not an extra: what it replaced, if anything, is the extra.
                if (
                    fromPgp != null
                    && fromPgp.TryGetValue(pair.Key, out CadPgpFile.Applied read)
                    && string.Equals(read.Target, pair.Value, StringComparison.OrdinalIgnoreCase)
                )
                {
                    if (read.Replaced == null)
                    {
                        continue;
                    }

                    pair = new KeyValuePair<string, string>(pair.Key, read.Replaced);
                }

                if (autoCad.ContainsKey(pair.Key))
                {
                    continue;
                }

                if (
                    applied != null
                    && applied.TryGetValue(pair.Key, out AppliedShortcut entry)
                    && string.Equals(entry.Target, pair.Value, StringComparison.OrdinalIgnoreCase)
                )
                {
                    if (entry.Replaced != null && registry.Find(entry.Replaced) != null)
                    {
                        yield return new KeyValuePair<string, string>(pair.Key, entry.Replaced);
                    }

                    continue;
                }

                yield return pair;
            }
        }

        private static void RecordApplied(
            Dictionary<string, AppliedShortcut> applied,
            IReadOnlyDictionary<string, string> settings,
            IReadOnlyDictionary<string, string> extras,
            IReadOnlyDictionary<string, string> autoCad
        )
        {
            applied.Clear();

            foreach (KeyValuePair<string, string> pair in settings)
            {
                if (autoCad.ContainsKey(pair.Key))
                {
                    continue;
                }

                extras.TryGetValue(pair.Key, out string existing);

                if (existing != null && string.Equals(existing, pair.Value, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                applied[pair.Key] = new AppliedShortcut(pair.Value, existing);
            }
        }

        private readonly struct AppliedShortcut
        {
            public AppliedShortcut(string target, string replaced)
            {
                Target = target;
                Replaced = replaced;
            }

            public string Target { get; }

            public string Replaced { get; }
        }

        private sealed class AppliedShortcuts
        {
            public Dictionary<string, AppliedShortcut> Aliases { get; } =
                new Dictionary<string, AppliedShortcut>(StringComparer.OrdinalIgnoreCase);

            public Dictionary<string, AppliedShortcut> Keys { get; } =
                new Dictionary<string, AppliedShortcut>(StringComparer.OrdinalIgnoreCase);
        }
    }
}
