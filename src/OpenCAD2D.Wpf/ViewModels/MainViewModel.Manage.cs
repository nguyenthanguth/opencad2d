using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows.Input;
using System.Windows.Threading;
using GeometryHelper;
using OpenCAD2D.Plugins;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The Manage ribbon tab, as AutoCAD 2021's for what the presenter has: Customization (User Interface and Edit Aliases open Options on User Preferences with Command Aliases and Keys, Tool Palettes shows the tool palettes), Applications
    /// (Load Manager, which opens Load/Unload Applications, greyed where the window cannot show it; From Share, which opens Download from Share; Load Lisp, Load Plugin and Load
    /// Python, which ask for files; Run Script), CAD Standards
    /// (Layer Translator; Check and Configure parked, greyed) and Cleanup (Purge, Find Non-Purgeable Items, Overkill, Audit,
    /// Recover). A button starts its command through <see cref="MainViewModel.StartCommandCommand"/>, as the buttons of Home do.
    /// </summary>
    public sealed class ManageRibbonViewModel : ObservableObject
    {
        internal ManageRibbonViewModel(MainViewModel model)
        {
            Model = model;
            FindNonPurgeableCommand = new DelegateCommand(_ => model.FindNonPurgeableItems(), _ => model.HasDocument);
            model.PropertyChanged += (s, e) =>
            {
                if (
                    e.PropertyName == nameof(MainViewModel.HasDocument)
                    || e.PropertyName == nameof(MainViewModel.ShowAppLoad)
                )
                {
                    Raise(nameof(CanLoadApplication));
                    (FindNonPurgeableCommand as DelegateCommand)?.RaiseCanExecuteChanged();
                }

                if (
                    e.PropertyName == nameof(MainViewModel.HasDocument)
                    || e.PropertyName == nameof(MainViewModel.Plugins)
                )
                {
                    Raise(nameof(CanLoadPlugin));
                }

                if (
                    e.PropertyName == nameof(MainViewModel.HasDocument)
                    || e.PropertyName == nameof(MainViewModel.UsesPython)
                )
                {
                    Raise(nameof(CanLoadPython));
                }
            };
        }

        /// <summary>Gets the window's view model, whose commands the buttons run.</summary>
        public MainViewModel Model { get; }

        /// <summary>Gets whether Load Manager can be pressed: a drawing is open and the window can show Load/Unload Applications.</summary>
        public bool CanLoadApplication => Model.HasDocument && Model.ShowAppLoad != null;

        /// <summary>Gets whether Load Plugin can be pressed: a drawing is open and command plugins are attached.</summary>
        public bool CanLoadPlugin => Model.HasDocument && Model.Plugins != null;

        /// <summary>Gets whether Load Python can be pressed: a drawing is open and Python is in use.</summary>
        public bool CanLoadPython => Model.HasDocument && Model.UsesPython;

        /// <summary>Gets the command of Find Non-Purgeable Items: PURGE started, its window opening on the named items in use and why each cannot be purged.</summary>
        public ICommand FindNonPurgeableCommand { get; }
    }

    /// <summary>
    /// The Manage ribbon tab and the commands CUI, ALIASEDIT and APPLOAD, which open the window's own pages where AutoCAD opens
    /// its dialogs: Options on User Preferences, with Command Aliases and Keys, for the first two, Load/Unload Applications for the third.
    /// </summary>
    public sealed partial class MainViewModel
    {
        private CadBuiltInTab _manageTab;
        private Func<AppLoadViewModel, bool> _showAppLoad;
        private bool _openNonPurgeable;

        // What APPLOAD refuses to load: AutoCAD's other kinds of application, which the presenter cannot run.
        private static readonly string[] RefusedApplicationTypes = { ".arx", ".dbx", ".dvb", ".fas", ".vlx" };

        /// <summary>Gets the Manage ribbon tab, always shown, after View and before Output.</summary>
        public CadWorkspaceExtension ManageTab
        {
            get
            {
                if (_manageTab == null)
                {
                    _manageTab = new CadBuiltInTab(CadTexts.Get("ui.main.manage"), new ManageRibbonViewModel(this));
                    _builtInTabs.Add(_manageTab);
                }

                return _manageTab;
            }
        }

        /// <summary>
        /// Adds CUI and ALIASEDIT, which show Options on User Preferences and its Command Aliases and Keys dialog (the aliases and the keys the presenter lets
        /// a drafter change), APPLOAD, which shows Load/Unload Applications and says so where the window cannot, and LISPLOAD,
        /// which asks for AutoLISP files in a file dialog and loads them, and SHAREDOWNLOAD, which shows Download from Share.
        /// </summary>
        private void AddManageWindowCommands(CadCommandRegistry registry)
        {
            registry.Add(
                new CadCommand("CUI", c => RunWindow(() => RequestSettings("Shortcuts"))) // not translated: the name of a page of Options
            );
            registry.Add(
                new CadCommand("ALIASEDIT", c => RunWindow(() => RequestSettings("Shortcuts"))) // not translated: the name of a page of Options
            );
            registry.Add(new CadCommand("APPLOAD", c => RunWindow(LoadApplications)));
            AddCustomizationCommands(registry);
            registry.Add(new CadCommand("LISPLOAD", c => RunWindow(LoadLispByDialog)));
            registry.Add(new CadCommand("SHAREDOWNLOAD", c => RunWindow(DownloadFromShare)));
            registry.Add(new CadCommand(McpConfigName, c => RunWindow(CopyMcpConfig)));
        }

        /// <summary>
        /// Gets or sets how the window asks for the files of LISPLOAD: given the filter (<see cref="AppLoadViewModel.LispFilter"/>)
        /// and the folder of the last load, it shows an Open dialog with several files allowed and gives the paths chosen; null
        /// where none was. Null where no window shows one, when LISPLOAD says so.
        /// </summary>
        public Func<string, string, IReadOnlyList<string>> AskLispFiles { get; set; }

        /// <summary>
        /// LISPLOAD: asks for AutoLISP files with <see cref="AskLispFiles"/> and loads them in the order chosen, as the Load…
        /// button of Load/Unload Applications does, the folder chosen kept for the next load.
        /// </summary>
        private void LoadLispByDialog()
        {
            if (AskLispFiles == null)
            {
                Say(CadTexts.Get("ui.main.lispload-needs-a-file-dialog-which"));
                return;
            }

            IReadOnlyList<string> paths = AskLispFiles(CadTexts.Get("ui.app-load.lisp-filter"), Settings.AppLoadFolder);

            if (paths != null && paths.Count > 0)
            {
                using (var loading = new AppLoadViewModel(this))
                {
                    loading.Load(paths);
                }
            }
        }

        /// <summary>
        /// Find Non-Purgeable Items of the Manage tab: PURGE started, the window opening on its second view, the named items in use,
        /// which the command's own Purgeable Items view starts on.
        /// </summary>
        internal void FindNonPurgeableItems()
        {
            _openNonPurgeable = true;

            try
            {
                StartCommand("PURGE");
            }
            finally
            {
                _openNonPurgeable = false;
            }
        }

        /// <summary>
        /// Gets or sets how the window shows Load/Unload Applications, over the view model it is given, until the dialog is
        /// closed; the window is modal. It is the window of APPLOAD and of the Load Manager button. Null where no window
        /// does, when APPLOAD says so.
        /// </summary>
        public Func<AppLoadViewModel, bool> ShowAppLoad
        {
            get => _showAppLoad;
            set => Set(ref _showAppLoad, value);
        }

        /// <summary>
        /// APPLOAD, and the Load Manager button: shows Load/Unload Applications with <see cref="ShowAppLoad"/>, which lists
        /// the AutoLISP files and the plugins loaded. A window with no such dialog says that it cannot show it.
        /// </summary>
        private void LoadApplications()
        {
            if (ShowAppLoad == null)
            {
                Say(CadTexts.Get("ui.main.load-unload-applications-cannot-be-shown"));
                return;
            }

            ShowAppLoad(new AppLoadViewModel(this));
        }

        /// <summary>
        /// Loads one application as the Load button of Load/Unload Applications does, and says what came of it on the command
        /// line: an AutoLISP file into the document's interpreter (what it wrote, then <c>name.lsp successfully loaded.</c>, or
        /// the <c>; error:</c> line), a Python tool, a folder with a requirements.txt or that file, into Python (see <see cref="LoadPythonApplication"/>; a lone .py is refused), a .dll, a .csproj (its folder),
        /// a folder (a plugin's, as PLUGINLOAD takes it) or a .cs (which the manager refuses, saying how to make it a folder) into the
        /// plugin manager;
        /// <c>.arx</c>, <c>.dbx</c>, <c>.dvb</c>, <c>.fas</c> and <c>.vlx</c> files are refused, and any other type is said to be
        /// neither an AutoLISP file, a Python file nor a plugin.
        /// </summary>
        /// <param name="path">The full path.</param>
        /// <returns>The kind of outcome and the line the footer shows.</returns>
        internal AppLoadResult LoadApplication(string path)
        {
            string name = System.IO.Path.GetFileName(path);
            string extension = System.IO.Path.GetExtension(path).ToLowerInvariant();
            bool isFolder = System.IO.Directory.Exists(path);

            if (extension == ".lsp" && !isFolder)
            {
                int before = _current.Session.History.Count;
                bool loaded = _current.Session.LoadLisp(path);
                SyncHistory();

                if (loaded)
                {
                    return new AppLoadResult(
                        AppLoadStatusKind.Loaded,
                        CadTexts.Format("ui.main.successfully-loaded", name)
                    );
                }

                string error = _current
                    .Session.History.Skip(before)
                    .LastOrDefault(l =>
                        l.StartsWith("; error:", StringComparison.Ordinal) || l == "Can't reenter LISP."
                    )
                    ?? string.Empty;
                return new AppLoadResult(
                    AppLoadStatusKind.Failed,
                    CadTexts.Format("ui.main.was-not-loaded", name, error).TrimEnd(),
                    name,
                    error
                );
            }

            if (extension == ".py" || PythonToolFolder.Resolve(path) != null)
            {
                return LoadPythonApplication(path);
            }

            if (isFolder || extension == ".dll" || extension == ".csproj" || extension == ".cs")
            {
                if (_plugins == null)
                {
                    var none = CadTexts.Get("ui.main.no-plugin-manager-is-in-use-2");
                    Say(none);
                    return new AppLoadResult(AppLoadStatusKind.Failed, none, name, none);
                }

                CadPluginResult result = LoadPlugin(path);
                return new AppLoadResult(
                    result.Succeeded ? AppLoadStatusKind.Loaded : AppLoadStatusKind.Failed,
                    result.ToString(),
                    name,
                    result.ToString()
                );
            }

            string why =
                Array.IndexOf(RefusedApplicationTypes, extension) >= 0
                    ? CadTexts.Get("ui.main.cannot-be-loaded-arx-dbx-dvb")
                    : CadTexts.Get("ui.main.is-not-an-autolisp-file-a");
            Say(name + why);
            return new AppLoadResult(AppLoadStatusKind.Refused, name + why, name, why);
        }

        /// <summary>
        /// A Python tool of <see cref="LoadApplication"/>, a folder with a <c>requirements.txt</c> or that file: loaded into the
        /// drawing shown as PYLOAD does, which writes its own line (<c>Stairs loaded: STAIRSPY.</c>) to the command line; the footer
        /// says <c>Stairs successfully loaded.</c>, or <c>Stairs failed to load:</c> and the last line the load wrote. A <c>.py</c>
        /// file alone is no tool: it is refused, with the line that says how to make it one.
        /// </summary>
        private AppLoadResult LoadPythonApplication(string path)
        {
            string folder = PythonToolFolder.Resolve(path);
            string name = System.IO.Path.GetFileName((folder ?? path).TrimEnd('\\', '/'));
            string reason;

            if (PythonFiles == null)
            {
                reason = CadTexts.Get("ui.main.python-is-not-in-use-applications");
                Say(reason);
            }
            else if (_current == null)
            {
                reason = CadTexts.Format("ui.main.open-a-drawing-to-load", name);
                Say(reason);
            }
            else if (PythonToolFolder.IsLoneFile(path))
            {
                reason = PythonToolFolder.LoneFileLine(path);
                Say(reason);
                return new AppLoadResult(AppLoadStatusKind.Refused, reason, name, reason);
            }
            else
            {
                int before = _current.Session.History.Count;
                bool loaded = PythonFiles.Load(_current.Session, folder);
                SyncHistory();

                if (loaded)
                {
                    return new AppLoadResult(
                        AppLoadStatusKind.Loaded,
                        CadTexts.Format("ui.main.successfully-loaded", name)
                    );
                }

                reason = _current.Session.History.Skip(before).LastOrDefault() ?? string.Empty;
            }

            return new AppLoadResult(
                AppLoadStatusKind.Failed,
                CadTexts.Format("ui.main.failed-to-load", name, reason),
                name,
                reason
            );
        }

        /// <summary>Gets the AutoLISP files loaded into the document shown, as full paths in the order they loaded; empty with no document.</summary>
        internal IReadOnlyList<string> LoadedLispFiles =>
            _current?.Session.LoadedLispFiles ?? (IReadOnlyList<string>)Array.Empty<string>();

        /// <summary>Gets the AutoLISP files of the document shown whose load failed after they defined a command, as full paths; their commands stay bound and a row lists them; empty with no document.</summary>
        internal IReadOnlyList<string> FailedLispFiles =>
            _current?.Session.FailedLispFiles ?? (IReadOnlyList<string>)Array.Empty<string>();

        /// <summary>Gets the commands a loaded AutoLISP file defined in the document shown, without <c>c:</c>, in the order it defined them; empty with no document.</summary>
        internal IReadOnlyList<string> LispCommandsOf(string path) =>
            _current?.Session.LispCommandsOf(path) ?? (IReadOnlyList<string>)Array.Empty<string>();

        /// <summary>Unloads an AutoLISP file from the document shown: it leaves the loaded files and its <c>c:</c> commands are unknown again.</summary>
        internal bool UnloadLispFile(string path) => _current != null && _current.Session.UnloadLisp(path);

        /// <summary>
        /// Keeps the applications in use in <see cref="GlobalSettings.KnownApplications"/>, so that Load/Unload Applications still
        /// lists them once unloaded: each AutoLISP file loaded or failed half way in the document shown, with the commands it
        /// defines now, and each plugin of the manager that is not of the plugin folder (loaded now, or unloaded with the
        /// commands it last had). A file of the Lisps or Pythons folder is kept too, so that it stays in the table, unticked, once
        /// unloaded (it loads again at the next start). The settings are
        /// saved only where something changed. Called after the history grows (a <c>(load)</c> says something), after a plugin
        /// is loaded or unloaded, and when the window lists its rows.
        /// </summary>
        internal void RememberApplications()
        {
            var known = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, string> pair in _settings.KnownApplications)
            {
                known[pair.Key] = pair.Value;
            }

            bool changed = false;

            foreach (string file in LoadedLispFiles.Concat(FailedLispFiles))
            {
                string full = AppLoadViewModel.Normal(file);
                changed |= Keep(known, full, string.Join(", ", LispCommandsOf(full)));
            }

            foreach (string file in LoadedPythonFiles)
            {
                // The tool is kept with the commands its plugin.json names, so that its row stays, unticked and naming them, after a restart.
                string full = AppLoadViewModel.Normal(file);
                changed |= Keep(known, full, string.Join(", ", PythonCommandsOf(full)));
            }

            if (_plugins != null)
            {
                foreach (CadLoadedPlugin plugin in _plugins.Plugins.Where(p => !p.IsInstalled))
                {
                    known.TryGetValue(plugin.Path, out string before);
                    string commands = plugin.IsLoaded
                        ? string.Join(", ", AppLoadViewModel.CommandsOf(plugin))
                        : before ?? string.Join(", ", AppLoadViewModel.CommandsOf(plugin));
                    changed |= Keep(known, plugin.Path, commands);
                }
            }

            if (changed)
            {
                // not translated: the reason a log of the settings gives
                ChangeSettings(s => s.SetKnownApplications(known), "the applications in use were remembered");
            }
        }

        private static bool Keep(IDictionary<string, string> known, string file, string commands)
        {
            if (known.TryGetValue(file, out string before) && before == commands)
            {
                return false;
            }

            known[file] = commands;
            return true;
        }

        /// <summary>
        /// Changes the settings in use in place and saves them to <see cref="SettingsPath"/>, as the dialogs that keep a choice
        /// of their own do (Do not show again); a file that cannot be written is logged and the change stays for this run.
        /// </summary>
        /// <param name="change">What to change.</param>
        /// <param name="what">What was changed, for the log line.</param>
        internal void ChangeSettings(Action<GlobalSettings> change, string what)
        {
            change(_settings);
            SaveSettings(what);
        }

        // Writes of variables set one after another, by a program, a script or a routine, are merged: one a second after the last
        // change, and at the latest five seconds after the first one not written, so that a crash loses
        // only the last moments.
        private static readonly TimeSpan SettingsDelay = TimeSpan.FromSeconds(1);
        private static readonly TimeSpan SettingsDelayLimit = TimeSpan.FromSeconds(5);
        private DispatcherTimer _settingsTimer;
        private Stopwatch _settingsWaiting;
        private string _settingsWaitingFor;

        // How many lines typed (Execute) are being run, which end with a flush of what their routines and scripts left waiting.
        private int _executingLine;

        /// <summary>
        /// Writes what changed in the settings to <see cref="SettingsPath"/>: at once, except while a program sets a variable
        /// (<see cref="CadEditor.SetVariable"/>) or while a script or a routine that a line typed runs, where the write waits for
        /// <see cref="FlushSettings"/> (which the end of the line calls) or a short while.
        /// </summary>
        /// <param name="what">What changed, for the log.</param>
        internal void SaveSettings(string what)
        {
            bool merged = _files.Values.Any(f =>
                f.Session != null
                && (
                    f.Session.IsSettingByProgram
                    || (_executingLine > 0 && (f.Session.IsPumpingLisp || f.Session.IsScriptRunning))
                )
            );

            if (!merged || _settingsWaiting?.Elapsed >= SettingsDelayLimit)
            {
                WriteSettings(what);
                return;
            }

            _settingsWaiting = _settingsWaiting ?? Stopwatch.StartNew();
            _settingsWaitingFor = what;

            if (_settingsTimer == null)
            {
                _settingsTimer = new DispatcherTimer(
                    DispatcherPriority.Background,
                    System.Windows.Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher
                )
                {
                    Interval = SettingsDelay,
                };
                _settingsTimer.Tick += (s, e) => FlushSettings();
            }

            _settingsTimer.Stop();
            _settingsTimer.Start();
        }

        /// <summary>Writes at once the settings a program's changes left waiting; does nothing where none are.</summary>
        internal void FlushSettings()
        {
            if (_settingsWaiting != null)
            {
                WriteSettings(_settingsWaitingFor);
            }
        }

        private void WriteSettings(string what)
        {
            _settingsTimer?.Stop();
            _settingsWaiting = null;

            try
            {
                _settings.SaveChanged(SettingsPath);
                SettingsSaveFailed = false;
            }
            catch (Exception ex)
                when (ex is System.IO.IOException
                    || ex is UnauthorizedAccessException
                    || ex is ArgumentException
                    || ex is NotSupportedException
                )
            {
                SettingsSaveFailed = true;
                GeometryHelperLog.Warn("MainViewModel: Global settings were not saved after " + what + ".", ex);
            }
        }

        /// <summary>
        /// Gets whether the last <see cref="ChangeSettings(Action{GlobalSettings}, string)"/> could not write the file: what is in use is then newer than the file,
        /// and the close of the window writes all of it (<see cref="CadWindowPlacer.OnClosing"/>).
        /// </summary>
        internal bool SettingsSaveFailed { get; private set; }
    }
}
