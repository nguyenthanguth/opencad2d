using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using GeometryHelper;

namespace OpenCAD2D.Plugins
{
    /// <summary>
    /// The command plugins of the presenter, as AutoCAD's NETLOAD and APPLOAD keep them (A14 of the plan): loaded from a
    /// .dll, the folder of one, or the plugin folder, unloaded and loaded again while the presenter runs, their commands
    /// added to the command line of every drawing open (<see cref="Attach"/>), every load written in the load log
    /// (<see cref="Log"/>) and logged with its full path.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Shadow copy.</b> A plugin's files are copied to a folder of the manager's own (<see cref="ShadowFolder"/>) and
    /// loaded from there, so that the .dll a plugin's author builds is never locked: build it again and PLUGINRELOAD picks
    /// it up. On .NET 8 each plugin has a collectible load context, which unloading frees; on .NET Framework (hosted in
    /// Tekla) nothing can be unloaded, so PLUGINUNLOAD only takes the plugin's commands away and a new build is taken when
    /// the presenter restarts (D19). <see cref="CadPluginLoader"/> is what differs.
    /// </para>
    /// <para>
    /// <b>Trusted folders</b>, as AutoCAD's TRUSTEDPATHS (D21): loading a plugin runs its code with the user's rights, so a
    /// file outside <see cref="TrustedFolders"/> is loaded only when <see cref="ConfirmUntrusted"/> says yes, and never where
    /// it is not set. Where <see cref="LoadSecurity"/> is set, a plugin obeys SECURELOAD and TRUSTEDPATHS as AutoCAD 2021 does
    /// for NETLOAD, and <see cref="ConfirmUntrusted"/> is not used.
    /// </para>
    /// <para>
    /// <b>At every start</b> (<see cref="LoadAtStart"/>) the plugins of <see cref="PluginFolder"/> are loaded (each .dll
    /// directly in it, then each folder below it that holds .dll files as one plugin, at any depth), then those on the startup
    /// list, which is kept with the trusted folders in the JSON file <see cref="SettingsPath"/>.
    /// </para>
    /// <para>The manager is used from one thread, the window's.</para>
    /// </remarks>
    public sealed class CadPluginManager : IDisposable
    {
        /// <summary>The name of the command that loads a plugin by its path: PLUGINLOAD, alias NETLOAD.</summary>
        public const string LoadCommand = "PLUGINLOAD";

        /// <summary>The name of the command that unloads a plugin by its name: PLUGINUNLOAD.</summary>
        public const string UnloadCommand = "PLUGINUNLOAD";

        /// <summary>The name of the command that loads a plugin again from its file by its name: PLUGINRELOAD.</summary>
        public const string ReloadCommand = "PLUGINRELOAD";

        private const string LoadAlias = "NETLOAD";

        private readonly List<string> _bundleLisps = new List<string>();

        // The parts of bundles that wait for their first command, each with what stands for its commands until then.
        private readonly List<KeyValuePair<CadBundlePart, List<CadCommand>>> _waiting =
            new List<KeyValuePair<CadBundlePart, List<CadCommand>>>();

        private readonly CadPluginLoader _loader;
        private readonly List<CadLoadedPlugin> _plugins = new List<CadLoadedPlugin>();
        private readonly List<CadCommandRegistry> _registries = new List<CadCommandRegistry>();
        private readonly HashSet<CadCommandRegistry> _addedLoadAlias = new HashSet<CadCommandRegistry>();
        private readonly List<CadPluginLogEntry> _log = new List<CadPluginLogEntry>();
        private readonly List<string> _startup = new List<string>();
        private readonly List<string> _trusted = new List<string>();

        // The lists as they were last read or written here, which a save tells its own changes from.
        private List<string> _startupRead = new List<string>();
        private List<string> _trustedRead = new List<string>();

        // The settings file, where it could not be opened: it is left alone while it is there.
        private string _notRead;
        private readonly HashSet<string> _confirmed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static int _nextInstance;
        private readonly CadCommand[] _commands;
        private int _loads;

        /// <summary>Makes the manager of the presenter's plugins, reading its startup list and trusted folders from <paramref name="settingsPath"/>.</summary>
        /// <param name="loader">The loader of the runtime: <c>new CadPluginAssemblyLoader()</c> of OpenCAD2D.Wpf.</param>
        /// <param name="pluginFolder">
        /// The plugin folder, always trusted: each .dll directly in it and each folder below it that holds .dll files is loaded at start. The app
        /// gives its <c>Plugins</c> folder beside OpenCAD2D.Core.dll (<see cref="CadSupportKind.Plugins"/>).
        /// </param>
        /// <param name="settingsPath">The JSON file of the startup list and the trusted folders; read when it exists, written on each change.</param>
        /// <param name="shadowFolder">The folder the plugins' files are copied to and loaded from; a folder of this process's
        /// under the temporary folder where null, those left by processes that have ended deleted.</param>
        /// <exception cref="ArgumentNullException">Thrown when the loader, the plugin folder or the settings path is null.</exception>
        public CadPluginManager(
            CadPluginLoader loader,
            string pluginFolder,
            string settingsPath,
            string shadowFolder = null
        )
        {
            _loader = loader ?? throw new ArgumentNullException(nameof(loader));
            PluginFolder = NormalizePath(pluginFolder ?? throw new ArgumentNullException(nameof(pluginFolder)));
            SettingsPath = Path.GetFullPath(settingsPath ?? throw new ArgumentNullException(nameof(settingsPath)));

            if (shadowFolder == null)
            {
                string root = Path.Combine(Path.GetTempPath(), "OpenCAD2D", "PluginCopies");
                DeleteLeftCopies(root);
                shadowFolder = Path.Combine(
                    root,
                    Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture)
                        + "-"
                        + Interlocked.Increment(ref _nextInstance).ToString(CultureInfo.InvariantCulture)
                );
            }

            ShadowFolder = Path.GetFullPath(shadowFolder);
            _commands = new[]
            {
                new CadCommand(LoadCommand, LoadByPath),
                new CadCommand(UnloadCommand, c => ByName(c, "unload", (n, m) => Unload(n))), // not translated: which of the two, not shown
                new CadCommand(ReloadCommand, c => ByName(c, "reload", Reload)), // not translated: as above
            };
            ReadSettings();
        }

        /// <summary>Raised when a plugin is loaded or unloaded, or put on or off the startup list.</summary>
        public event EventHandler PluginsChanged;

        /// <summary>Raised when a line is added to <see cref="Log"/>.</summary>
        public event EventHandler LogChanged;

        /// <summary>Raised when <see cref="SettingsPath"/> could not be saved, with the user-facing error line.</summary>
        internal event EventHandler<string> SettingsSaveFailed;

        /// <summary>Gets the last error from saving <see cref="SettingsPath"/>, or null when the last save succeeded.</summary>
        internal string LastSettingsError { get; private set; }

        /// <summary>Called with the path and the result of a load or a reload a command made, once any question about its packages is answered, for the window to keep what stopped it.</summary>
        internal Action<string, CadPluginResult> AfterCommandLoad { get; set; }

        /// <summary>Gets the manager a load of which runs on this thread, for what a plugin does as it is loaded; null where none does.</summary>
        [field: ThreadStatic]
        internal static CadPluginManager Loading { get; private set; }

        /// <summary>Gets or sets the drawings of the window the plugins are loaded into, which each plugin's <see cref="CadPluginHost.Documents"/> is; null (an empty list that raises nothing) where no window holds them.</summary>
        internal CadDocuments Documents { get; set; }

        /// <summary>Gets the plugin folder, always trusted, whose plugins are loaded at every start.</summary>
        public string PluginFolder { get; }

        /// <summary>Gets the JSON file of the startup list and the trusted folders.</summary>
        public string SettingsPath { get; }

        // The folders of .bundle folders loaded at start, as AutoCAD's ApplicationPlugins: none until the app names its own. A
        // bundle's files stand behind the same trusted folders and SECURELOAD as any other.
        internal List<string> BundleFolders { get; } = new List<string>();

        // The bundles read at start, which Load/Unload Applications lists.
        internal List<CadBundle> Bundles { get; } = new List<CadBundle>();

        // What loads a CUIX of a bundle, given the file and the bundle's folder; null where there is no window for menus.
        internal Func<string, string, CadPluginResult> LoadMenu { get; set; }

        // Whether a part of a bundle waits for the first of its commands.
        internal bool IsWaiting(string path) => _waiting.Exists(w => SamePath(w.Key.Path, path));

        // The AutoLISP files of the bundles, which every drawing opened loads.
        internal IReadOnlyList<string> BundleLisps => _bundleLisps.ToArray();

        /// <summary>Gets the folder the plugins' files are copied to and loaded from.</summary>
        public string ShadowFolder { get; }

        /// <summary>Gets whether unloading a plugin frees its code (.NET 8), or only switches it off (.NET Framework).</summary>
        public bool CanUnload => _loader.CanUnload;

        /// <summary>
        /// Gets or sets what is asked before a plugin outside the trusted folders is loaded: given the file's full path, it
        /// says whether to load it, as a dialog that asks the user does. Null, as it is until set, loads none.
        /// </summary>
        /// <remarks>
        /// A yes is kept for the file's folder for the rest of the session, not on disk: a plugin loaded from C:\Dev\Labels\bin
        /// is reloaded with PLUGINRELOAD, as its author builds it again and again, without the question, and the other files of
        /// that folder load without it too. A no is not kept, so the next load of the file asks again.
        /// </remarks>
        public Func<string, bool> ConfirmUntrusted { get; set; }

        /// <summary>
        /// Gets or sets the gate of the program's code, the one AutoLISP's <c>load</c> and Python stand behind. Null, as it is
        /// until set, leaves a plugin to <see cref="TrustedFolders"/> and <see cref="ConfirmUntrusted"/>; set, it decides every
        /// plugin outside the plugin folder and <see cref="TrustedFolders"/>, as AutoCAD 2021 decides NETLOAD: SECURELOAD 0
        /// loads it, 1 loads it from a folder of TRUSTEDPATHS and asks (<see cref="CadLoadSecurity.Ask"/>) about any other, 2
        /// loads from those folders only. The files asked about are the one .dll, each .dll directly in a plugin's folder, or the
        /// .csproj of a plugin given as source, asked about once for it and its .cs files together.
        /// </summary>
        /// <remarks>
        /// Load Once holds for the file in this run of the app, so PLUGINRELOAD of a build made again does not ask. Always Load
        /// is kept with the file's bytes, so a build made again is asked about once more; put its folder in TRUSTEDPATHS (for
        /// example <c>C:\Dev\Labels\bin\...</c>) to build and reload without a question. A plugin given as source is asked about
        /// once, by its .csproj, and both answers are kept against the bytes of the .csproj and of every .cs file together, so an
        /// edit to any of them is asked about again, once.
        /// </remarks>
        public CadLoadSecurity LoadSecurity { get; set; }

        /// <summary>Gets the trusted folders, full paths: the plugin folder first, then those added, in the order they were added.</summary>
        public IReadOnlyList<string> TrustedFolders
        {
            get
            {
                var folders = new List<string> { PluginFolder };
                folders.AddRange(_trusted);
                return folders;
            }
        }

        /// <summary>Gets the paths of the startup list, loaded at every start after the plugin folder, in the order they were put on it.</summary>
        public IReadOnlyList<string> StartupList => _startup.ToArray();

        /// <summary>Gets the plugins known in this session, loaded or not, in ordinal order of their names, either case the same, then of their paths.</summary>
        public IReadOnlyList<CadLoadedPlugin> Plugins => _plugins.ToArray();

        /// <summary>Gets the load log, the oldest line first; <see cref="LogChanged"/> is raised as it grows.</summary>
        public IReadOnlyList<CadPluginLogEntry> Log => _log.AsReadOnly();

        /// <summary>Finds a plugin known in this session by its name, either case the same.</summary>
        /// <param name="name">The name.</param>
        /// <returns>The plugin, or null.</returns>
        public CadLoadedPlugin Find(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            string key = Unquote(name);
            return _plugins.Find(p => string.Equals(p.Name, key, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Adds the commands of the loaded plugins to a registry, and those of every plugin loaded later, with PLUGINLOAD
        /// (alias NETLOAD), PLUGINUNLOAD and PLUGINRELOAD, which ask on the command line for a path or a name. A command the
        /// registry has already is left, so that the window's own PLUGINLOAD, which shows a file dialog, can be added first.
        /// </summary>
        /// <param name="registry">The registry of a drawing's command line.</param>
        /// <returns>The commands and aliases left out as taken, a line each.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the registry is null.</exception>
        public IReadOnlyList<string> Attach(CadCommandRegistry registry)
        {
            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            var refused = new List<string>();

            if (_registries.Contains(registry))
            {
                return refused;
            }

            _registries.Add(registry);
            registry.Manager = this;

            foreach (CadCommand command in _commands)
            {
                if (registry.Find(command.Name) == null)
                {
                    registry.Add(command);
                }
            }

            if (!registry.Shortcuts.Aliases.ContainsKey(LoadAlias) && registry.Find(LoadAlias) == null)
            {
                var aliases = new List<KeyValuePair<string, string>>(registry.Shortcuts.Aliases)
                {
                    new KeyValuePair<string, string>(LoadAlias, LoadCommand),
                };
                registry.Shortcuts = new CadShortcuts(aliases, registry.Shortcuts.Keys);
                _addedLoadAlias.Add(registry);
            }

            foreach (CadLoadedPlugin plugin in LoadedInOrder())
            {
                AddDistinct(refused, plugin.Plugin.AddTo(registry));
            }

            foreach (KeyValuePair<CadBundlePart, List<CadCommand>> waiting in _waiting)
            {
                AddStubs(registry, waiting.Value);
            }

            return refused;
        }

        /// <summary>Takes the plugins' commands and those <see cref="Attach"/> added out of a registry, as when its drawing is closed.</summary>
        /// <param name="registry">The registry.</param>
        /// <returns>Whether it was attached.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the registry is null.</exception>
        public bool Detach(CadCommandRegistry registry)
        {
            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            if (!_registries.Remove(registry))
            {
                return false;
            }

            registry.Manager = null;

            foreach (CadLoadedPlugin plugin in _plugins)
            {
                plugin.Plugin?.RemoveFrom(registry);
            }

            foreach (KeyValuePair<CadBundlePart, List<CadCommand>> waiting in _waiting)
            {
                RemoveStubs(registry, waiting.Value);
            }

            foreach (CadCommand command in _commands)
            {
                if (ReferenceEquals(registry.Find(command.Name), command))
                {
                    registry.Remove(command.Name);
                }
            }

            if (
                _addedLoadAlias.Remove(registry)
                && registry.Shortcuts.Aliases.TryGetValue(LoadAlias, out string target)
                && string.Equals(target, LoadCommand, StringComparison.OrdinalIgnoreCase)
            )
            {
                var aliases = new List<KeyValuePair<string, string>>();

                foreach (KeyValuePair<string, string> alias in registry.Shortcuts.Aliases)
                {
                    if (!string.Equals(alias.Key, LoadAlias, StringComparison.OrdinalIgnoreCase))
                    {
                        aliases.Add(alias);
                    }
                }

                registry.Shortcuts = new CadShortcuts(aliases, registry.Shortcuts.Keys);
            }

            return true;
        }

        /// <summary>
        /// Loads a plugin for this session, as PLUGINLOAD and NETLOAD do: from a .dll (with the plugin.json beside it, where
        /// there is one), or the folder of a plugin. Its commands are added to every registry
        /// attached. Refused, with the reason, where the path is outside the trusted folders and not confirmed, the plugin
        /// needs a newer API, a plugin of its name or path is loaded already, or it has no command.
        /// </summary>
        /// <param name="path">The path.</param>
        /// <returns>What came of it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        public CadPluginResult Load(string path)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            return LoadFrom(Unquote(path), CadPluginAction.Load, CadDownloadMode.Ask);
        }

        /// <summary>
        /// Takes in an assembly a plugin loaded itself, as with <c>Assembly.LoadFrom</c>: its commands, functions and entry
        /// point, as AutoCAD 2021 takes those of any assembly loaded. Nothing is asked: the code that loaded it runs already.
        /// An assembly that is none of a plugin, or one of a name or file loaded already, is left alone.
        /// </summary>
        /// <param name="assembly">The assembly.</param>
        internal void Adopt(Assembly assembly)
        {
            string path = assembly.Location;
            string name = assembly.GetName().Name;

            if (
                path.Length == 0
                || _plugins.Exists(p =>
                    p.IsLoaded
                    && (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) || SamePath(p.Path, path))
                )
            )
            {
                return;
            }

            CadPlugin plugin;

            try
            {
                plugin = CadPlugin.MakeFrom(name, new[] { assembly }, null, Path.GetDirectoryName(path), Documents);
                plugin.LeaveOutClashes(LoadedPlugins());
            }
            catch (CadPluginException exception)
            {
                GeometryHelperLog.Debug("CadPluginManager: " + path + " is no plugin: " + exception.Message);
                return;
            }

            var warnings = new List<string>(plugin.Problems);

            foreach (CadCommandRegistry registry in _registries)
            {
                AddDistinct(warnings, plugin.AddTo(registry));
            }

            bool trusted = IsTrusted(path);
            _plugins.RemoveAll(p => !p.IsLoaded && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            _plugins.Add(
                new CadLoadedPlugin(name, path, null, IsInThePluginFolder(path), trusted, false)
                {
                    Plugin = plugin,
                    Assemblies = new[] { assembly },
                    ShadowFolder = Path.Combine(ShadowFolder, "adopted"),
                    LoadSequence = ++_loads,
                    Adopted = assembly,
                }
            );
            _plugins.Sort(Compare);
            Record(
                CadPluginAction.Load,
                name,
                path,
                trusted,
                true,
                CadTexts.Format("cmd.plugin-manager.loaded", name, string.Join(" ", warnings))
            );
            Changed();
        }

        /// <summary>
        /// The assembly of the .dll at a full path, loaded now as NETLOAD loads it where it is not: AutoCAD's
        /// <c>ExtensionLoader.Load</c>.
        /// </summary>
        /// <exception cref="FileNotFoundException">Thrown where there is no such file.</exception>
        /// <exception cref="FileLoadException">Thrown where it is not loaded, with the reason.</exception>
        internal Assembly LoadAssembly(string path)
        {
            if (!File.Exists(path))
            {
                throw new FileNotFoundException("Could not load file or assembly '" + path + "'.", path); // not translated: a name plugins and tools refer to, or a line of the log
            }

            Assembly loaded = AssemblyAt(path);

            if (loaded != null)
            {
                return loaded;
            }

            CadPluginResult result = Load(path);
            return AssemblyAt(path) ?? throw new FileLoadException(result.Message, path);
        }

        /// <summary>The assembly of the .dll at a path among the plugins loaded; null where it is of none.</summary>
        internal Assembly AssemblyAt(string path)
        {
            CadLoadedPlugin plugin = _plugins.Find(p => p.IsLoaded && SamePath(p.Path, path));
            return plugin?.Assemblies.Count > 0 ? plugin.Assemblies[0] : null;
        }

        /// <summary>
        /// Unloads a plugin, as PLUGINUNLOAD does: its commands go from every registry, and a run of one going on fails at its
        /// next step. On .NET 8 its load context is freed; on .NET Framework its code stays loaded, switched off, until the
        /// presenter restarts. It stays in <see cref="Plugins"/>, so that it can be loaded again.
        /// </summary>
        /// <param name="name">The plugin's name, either case.</param>
        /// <returns>What came of it.</returns>
        public CadPluginResult Unload(string name)
        {
            CadLoadedPlugin plugin = Find(name);

            if (plugin == null || !plugin.IsLoaded)
            {
                return Refuse(
                    CadPluginAction.Unload,
                    name ?? string.Empty,
                    string.Empty,
                    false,
                    CadTexts.Format("cmd.plugin-manager.no-plugin-is-loaded", name)
                );
            }

            bool freed = CanUnload && plugin.Adopted == null;
            UnloadQuietly(plugin);
            string message = freed
                ? CadTexts.Format("cmd.plugin-manager.unloaded", plugin.Name)
                : CadTexts.Format("cmd.plugin-manager.switched-off-its-commands-are-gone", plugin.Name);
            Record(CadPluginAction.Unload, plugin.Name, plugin.Path, plugin.IsTrusted, true, message);
            Changed();
            return new CadPluginResult(true, message, plugin, null);
        }

        /// <summary>
        /// Loads a plugin again from its file, as PLUGINRELOAD does, unloading it first where it is loaded: a plugin's author
        /// changes its code, builds it and reloads it with the presenter running. On .NET Framework the build loaded first in
        /// the session stays, and the result says so.
        /// </summary>
        /// <param name="name">The plugin's name, either case.</param>
        /// <returns>What came of it.</returns>
        public CadPluginResult Reload(string name) => Reload(name, CadDownloadMode.Ask);

        private CadPluginResult Reload(string name, CadDownloadMode mode)
        {
            CadLoadedPlugin plugin = Find(name);

            if (plugin == null)
            {
                return Refuse(
                    CadPluginAction.Reload,
                    name ?? string.Empty,
                    string.Empty,
                    false,
                    CadTexts.Format("cmd.plugin-manager.no-plugin-is-known-in-this", name)
                );
            }

            // A plugin whose file has gone stays loaded.
            if (!File.Exists(plugin.Path) && !Directory.Exists(plugin.Path))
            {
                return Refuse(
                    CadPluginAction.Reload,
                    plugin.Name,
                    plugin.Path,
                    plugin.IsTrusted,
                    CadTexts.Format("cmd.plugin-manager.there-is-no-file-to-reload", plugin.Path, plugin.Name)
                );
            }

            bool wasLoaded = plugin.IsLoaded;

            if (wasLoaded)
            {
                UnloadQuietly(plugin);
            }

            CadPluginResult result = LoadFrom(plugin.Path, CadPluginAction.Reload, mode);

            if (wasLoaded && !result.Succeeded)
            {
                Changed();
            }

            return result;
        }

        /// <summary>Puts a plugin on the startup list, or takes it off, and writes the list; a plugin of the plugin folder is loaded at every start anyway.</summary>
        /// <param name="name">The plugin's name, either case.</param>
        /// <param name="loadAtStartup">Whether it is to be loaded at every start.</param>
        /// <returns>False where no plugin of the name is known, or it lies in the plugin folder.</returns>
        public bool SetLoadAtStartup(string name, bool loadAtStartup)
        {
            CadLoadedPlugin plugin = Find(name);

            if (plugin == null || plugin.IsInstalled)
            {
                return false;
            }

            int at = _startup.FindIndex(p => SamePath(p, plugin.Path));

            if (loadAtStartup && at < 0)
            {
                _startup.Add(plugin.Path);
            }
            else if (!loadAtStartup && at >= 0)
            {
                _startup.RemoveAt(at);
            }

            plugin.LoadAtStartup = loadAtStartup;
            WriteSettings();
            Changed();
            return true;
        }

        /// <summary>
        /// Forgets a plugin: it is unloaded where it is loaded, taken out of <see cref="Plugins"/> and off the startup list, and
        /// the list is written. Loading its file again makes it known anew. A plugin of the plugin folder cannot be forgotten,
        /// because it is loaded at every start.
        /// </summary>
        /// <param name="name">The plugin's name, either case.</param>
        /// <returns>False where no plugin of the name is known, or it lies in the plugin folder.</returns>
        public bool Remove(string name)
        {
            CadLoadedPlugin plugin = Find(name);

            if (plugin == null || plugin.IsInstalled)
            {
                return false;
            }

            if (plugin.IsLoaded)
            {
                UnloadQuietly(plugin);
            }

            _plugins.Remove(plugin);

            if (_startup.RemoveAll(p => SamePath(p, plugin.Path)) > 0)
            {
                WriteSettings();
            }

            Changed();
            return true;
        }

        /// <summary>Adds a trusted folder, whose plugins load without asking, and writes the list.</summary>
        /// <param name="folder">The folder.</param>
        /// <returns>False where it is trusted already.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the folder is null.</exception>
        public bool AddTrustedFolder(string folder)
        {
            if (folder == null)
            {
                throw new ArgumentNullException(nameof(folder));
            }

            string full = NormalizePath(Unquote(folder));

            foreach (string trusted in TrustedFolders)
            {
                if (SamePath(trusted, full))
                {
                    return false;
                }
            }

            _trusted.Add(full);
            WriteSettings();
            return true;
        }

        /// <summary>Takes a trusted folder off the list and writes it; the plugin folder stays trusted.</summary>
        /// <param name="folder">The folder.</param>
        /// <returns>Whether it was on the list.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the folder is null.</exception>
        public bool RemoveTrustedFolder(string folder)
        {
            if (folder == null)
            {
                throw new ArgumentNullException(nameof(folder));
            }

            string full = NormalizePath(Unquote(folder));
            int at = _trusted.FindIndex(t => SamePath(t, full));

            if (at < 0)
            {
                return false;
            }

            _trusted.RemoveAt(at);
            WriteSettings();
            return true;
        }

        /// <summary>Gets whether a file or folder is one of the trusted folders or lies inside one.</summary>
        /// <param name="path">The path.</param>
        /// <returns>Whether it is trusted.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        public bool IsTrusted(string path)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            string full = NormalizePath(Unquote(path));

            foreach (string folder in TrustedFolders)
            {
                if (SamePath(full, folder) || IsIn(full, folder))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>What is told the name of each plugin <see cref="LoadAtStart"/> is about to load, for the start-up window; null for nothing.</summary>
        internal Action<string> LoadingAtStart { get; set; }

        /// <summary>
        /// Loads what is loaded at every start: each .dll directly in the plugin folder, in ordinal order of the names (either
        /// case the same), then each folder below it that has a plugin.json or a .dll directly in it as one plugin, at any depth,
        /// in the order of the walk (<see cref="CadSupportWalk"/>), then the startup list in its order. A folder with neither is walked into, and one with either is not. The plugin folder is
        /// trusted, so nothing is asked. A plugin loaded already is left; each other is a line of the log, and a .dll that is
        /// no plugin, or cannot be loaded, is refused with its line and does not stop the others.
        /// </summary>
        /// <returns>What came of each, in the order they were loaded.</returns>
        public IReadOnlyList<CadPluginResult> LoadAtStart()
        {
            void Announce(string path) =>
                LoadingAtStart?.Invoke(Path.GetFileNameWithoutExtension(path.TrimEnd('\\', '/')));

            var results = new List<CadPluginResult>();

            foreach (string path in InThePluginFolder())
            {
                if (!IsLoaded(path))
                {
                    Announce(path);
                    results.Add(LoadFrom(path, CadPluginAction.Load, CadDownloadMode.Ask));
                }
            }

            foreach (string path in _startup.ToArray())
            {
                if (!IsLoaded(path))
                {
                    Announce(path);
                    results.Add(LoadFrom(path, CadPluginAction.Load, CadDownloadMode.Ask));
                }
            }

            foreach (string folder in BundleFolders)
            {
                foreach (string bundle in CadBundle.In(folder))
                {
                    Announce(bundle);
                    LoadBundle(bundle, results);
                }
            }

            return results;
        }

        private void LoadBundle(string folder, List<CadPluginResult> results)
        {
            CadBundle bundle;

            try
            {
                bundle = CadBundle.Read(folder);
            }
            catch (Exception exception)
                when (exception is System.Xml.XmlException
                    || exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                results.Add(
                    Refuse(
                        CadPluginAction.Load,
                        Path.GetFileName(folder),
                        folder,
                        IsTrusted(folder),
                        CadTexts.Format("cmd.plugin-manager.the-bundle-cannot-be-read", folder, exception.Message),
                        exception
                    )
                );
                return;
            }

            Bundles.Add(bundle);

            foreach (CadBundlePart part in bundle.Parts.ToArray())
            {
                if (part.IsMenu)
                {
                    CadPluginResult menu = LoadMenu?.Invoke(part.Path, bundle.Folder);

                    if (menu != null && menu.Succeeded)
                    {
                        results.Add(menu);
                    }
                    else
                    {
                        // A menu that is not loaded is left out, with why.
                        bundle.Parts.Remove(part);
                        bundle.LeftOut.Add(
                            new KeyValuePair<string, string>(
                                part.Module,
                                menu?.Message ?? CadTexts.Get("cmd.plugin-manager.menus-and-ribbons-need-the-apps")
                            )
                        );
                    }
                }
                else if (part.IsLisp)
                {
                    if (!_bundleLisps.Exists(p => SamePath(p, part.Path)))
                    {
                        _bundleLisps.Add(part.Path);
                    }
                }
                else if (part.OnDemand)
                {
                    Wait(part);
                }
                else if (!IsLoaded(part.Path))
                {
                    results.Add(LoadFrom(part.Path, CadPluginAction.Load, CadDownloadMode.Ask));
                }
            }

            if (bundle.LeftOut.Count > 0)
            {
                string message = CadTexts.Format("cmd.plugin-manager.bundle-left-out", bundle.Name, bundle.LeftOutLine);
                Record(CadPluginAction.Load, bundle.Name, folder, IsTrusted(folder), true, message);
                results.Add(new CadPluginResult(true, message, null, null));
            }
        }

        private void Wait(CadBundlePart part)
        {
            var stubs = new List<CadCommand>();

            foreach (string name in part.Commands)
            {
                stubs.Add(
                    new CadCommand(name, c => Enumerable.Empty<CadPrompt>())
                    {
                        IsTool = true,
                        Demand = session => Demanded(part, session),
                    }
                );
            }

            _waiting.Add(new KeyValuePair<CadBundlePart, List<CadCommand>>(part, stubs));

            foreach (CadCommandRegistry registry in _registries)
            {
                AddStubs(registry, stubs);
            }
        }

        private static void AddStubs(CadCommandRegistry registry, List<CadCommand> stubs)
        {
            foreach (CadCommand stub in stubs)
            {
                if (registry.FindByName(stub.Name) == null)
                {
                    registry.Add(stub);
                }
            }
        }

        private static void RemoveStubs(CadCommandRegistry registry, List<CadCommand> stubs)
        {
            foreach (CadCommand stub in stubs)
            {
                if (ReferenceEquals(registry.FindByName(stub.Name), stub))
                {
                    registry.Remove(stub.Name);
                }
            }
        }

        // A command of a bundle part not loaded yet is started: the part is loaded, its commands taking the stubs' place. Where
        // it is refused the reason is written and the stubs stay, so that the next start tries again. A name another part
        // that waits lists too is that part's from here on, where the one loaded has no command of it.
        private void Demanded(CadBundlePart part, CadCommandSession session)
        {
            int at = _waiting.FindIndex(w => ReferenceEquals(w.Key, part));

            if (at < 0)
            {
                return;
            }

            List<CadCommand> stubs = _waiting[at].Value;
            _waiting.RemoveAt(at);

            foreach (CadCommandRegistry registry in _registries)
            {
                RemoveStubs(registry, stubs);
            }

            CadPluginResult result = InSession(session, () =>
                LoadFrom(part.Path, CadPluginAction.Load, CadDownloadMode.Ask)
            );

            if (!result.Succeeded && !IsLoaded(part.Path))
            {
                session.Write(result.Message);
                Wait(part);
            }

            foreach (CadCommandRegistry registry in _registries)
            {
                foreach (KeyValuePair<CadBundlePart, List<CadCommand>> waiting in _waiting)
                {
                    AddStubs(registry, waiting.Value);
                }
            }
        }

        /// <summary>Unloads every plugin and deletes the copies of their files that can be deleted; a copy the runtime still holds is deleted at a later start.</summary>
        public void Dispose()
        {
            foreach (CadCommandRegistry registry in _registries.ToArray())
            {
                Detach(registry);
            }

            foreach (CadLoadedPlugin plugin in _plugins.ToArray())
            {
                if (plugin.IsLoaded)
                {
                    UnloadQuietly(plugin);
                }
            }

            TryDelete(ShadowFolder);
        }

        private CadPluginResult LoadFrom(string path, CadPluginAction action, CadDownloadMode mode)
        {
            CadPluginManager was = Loading;
            Loading = this;

            try
            {
                return LoadNow(path, action, mode);
            }
            finally
            {
                Loading = was;
            }
        }

        private CadPluginResult LoadNow(string path, CadPluginAction action, CadDownloadMode mode)
        {
            string full;

            try
            {
                full = NormalizePath(path);
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                return Refuse(
                    action,
                    path,
                    path,
                    false,
                    CadTexts.Format("cmd.plugin-manager.is-not-a-path", path, exception.Message)
                );
            }

            Assembly adopted = _plugins.Find(p => !p.IsLoaded && p.Adopted != null && SamePath(p.Path, full))?.Adopted;

            if (adopted != null)
            {
                Adopt(adopted);
                CadLoadedPlugin again = _plugins.Find(p => p.IsLoaded && SamePath(p.Path, full));

                if (again != null)
                {
                    string said = CadTexts.Format("cmd.plugin-manager.loaded-as-a-tool-loaded-it", again.Name);
                    return new CadPluginResult(true, said, again, null);
                }
            }

            string extension = Path.GetExtension(full);

            // The .csproj of a plugin stands for its folder.
            if (string.Equals(extension, ".csproj", StringComparison.OrdinalIgnoreCase) && File.Exists(full))
            {
                full = Path.GetDirectoryName(full);
                extension = string.Empty;
            }

            string file = Path.GetFileName(full);
            bool isFolder = Directory.Exists(full);
            bool isDll = !isFolder && string.Equals(extension, ".dll", StringComparison.OrdinalIgnoreCase);
            bool isCs = !isFolder && string.Equals(extension, ".cs", StringComparison.OrdinalIgnoreCase);

            if (!(isFolder || ((isDll || isCs) && File.Exists(full))))
            {
                return Refuse(
                    action,
                    file,
                    full,
                    false,
                    CadTexts.Format("cmd.plugin-manager.there-is-no-plugin-a-plugin", full)
                );
            }

            if (isCs)
            {
                string stem = Path.GetFileNameWithoutExtension(full);
                return Refuse(
                    action,
                    stem,
                    full,
                    IsTrusted(full),
                    CadTexts.Format("cmd.plugin-manager.is-a-lone-source-file-a", file, stem, stem)
                );
            }

            // A folder with a .csproj is a plugin given as source, whatever .dll files lie beside it; a folder with .cs files and
            // no .csproj is not one.
            List<string> projects = isFolder ? ProjectsOf(full) : new List<string>();

            if (projects.Count > 1)
            {
                return Refuse(
                    action,
                    file,
                    full,
                    IsTrusted(full),
                    CadTexts.Plural("cmd.plugin-manager.holds-csproj-files-a-plugin-folder", projects.Count, full)
                );
            }

            if (projects.Count == 0 && isFolder && SourcesOf(full).Count > 0 && DllsOf(full).Count == 0)
            {
                return Refuse(
                    action,
                    file,
                    full,
                    IsTrusted(full),
                    CadTexts.Format("cmd.plugin-manager.the-folder-holds-cs-files-and", full, file)
                );
            }

            List<string> sources = null;
            List<string> code = LoadSecurity == null ? null : CodeFilesOf(full, isFolder, projects, out sources);

            // A library of a plugin's folder may run another file, below the folder: that one is asked about as well.
            if (code != null && isFolder && projects.Count == 0)
            {
                code.AddRange(code.Select(_loader.RunsInstead).Where(f => f != null).ToList());
            }

            bool trusted =
                IsTrusted(full) || (code != null && code.Count > 0 && code.TrueForAll(LoadSecurity.IsTrusted));
            CadPluginManifest manifest = null;
            string folderOf = isFolder ? full : Path.GetDirectoryName(full);
            string manifestPath = Path.Combine(folderOf, CadPluginManifest.FileName);

            // A plugin.json belongs to the folder of its plugin. Beside a .dll it is read for a plugin made by hand, but not
            // in the plugin folder itself, where every .dll is a plugin of its own and one file could not name them all.
            if (File.Exists(manifestPath) && (isFolder || !SamePath(folderOf, PluginFolder)))
            {
                try
                {
                    manifest = CadPluginManifest.ReadForPlugin(manifestPath);
                }
                catch (Exception exception)
                    when (exception is FormatException
                        || exception is IOException
                        || exception is UnauthorizedAccessException
                    )
                {
                    return Refuse(
                        action,
                        file,
                        full,
                        trusted,
                        CadTexts.Format("cmd.plugin-manager.the-manifest-of-cannot-be-read", full, exception.Message),
                        exception
                    );
                }

                string refusal = manifest.Refusal();

                if (refusal != null)
                {
                    return Refuse(action, manifest.Name, full, trusted, refusal);
                }
            }

            string name = manifest?.Name ?? (isFolder ? file : Path.GetFileNameWithoutExtension(full));

            if (string.IsNullOrEmpty(name) && projects.Count == 1)
            {
                name = Path.GetFileNameWithoutExtension(projects[0]);
            }

            foreach (CadLoadedPlugin loaded in _plugins)
            {
                if (
                    loaded.IsLoaded
                    && (
                        string.Equals(loaded.Name, name, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(loaded.Path, full, StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    return Refuse(
                        action,
                        name,
                        full,
                        trusted,
                        CadTexts.Format(
                            "cmd.plugin-manager.the-plugin-is-loaded-already-from",
                            loaded.Name,
                            loaded.Path
                        )
                    );
                }
            }

            string project = projects.Count == 1 ? projects[0] : null;

            if (project != null && !_loader.CanCompile)
            {
                return Refuse(
                    action,
                    name,
                    full,
                    trusted,
                    CadTexts.Format("cmd.plugin-manager.c-source-plugins-need-the-net", full)
                );
            }

            if (!trusted && !(code == null ? Confirmed(full) : MayLoad(code, sources)))
            {
                return Refuse(
                    action,
                    name,
                    full,
                    false,
                    NotTrusted(full, code != null && LoadSecurity.SecureLoad >= 2)
                );
            }

            string copies = Path.Combine(
                ShadowFolder,
                (++_loads).ToString("D3", CultureInfo.InvariantCulture) + "-" + Safe(name)
            );
            int sequence = _loads;
            IReadOnlyList<Assembly> assemblies = null;
            CadPlugin plugin = null;
            var buildWarnings = new List<string>();

            try
            {
                List<string> files =
                    project != null
                        ? Build(name, project, copies, buildWarnings, mode)
                        : Copy(full, isFolder, copies, ShadowFolder);
                assemblies = _loader.Load(name, files, isFolder ? null : Path.GetDirectoryName(full));

                // The folder files beside the plugin are read from: where it was loaded from.
                plugin = CadPlugin.MakeFrom(name, assemblies, manifest?.Version, folderOf, Documents);

                if (string.IsNullOrEmpty(name))
                {
                    name = plugin.Name;

                    foreach (CadLoadedPlugin loaded in _plugins)
                    {
                        if (loaded.IsLoaded && string.Equals(loaded.Name, name, StringComparison.OrdinalIgnoreCase))
                        {
                            throw new CadPluginException(
                                name,
                                CadTexts.Format(
                                    "cmd.plugin-manager.the-plugin-is-loaded-already-from",
                                    loaded.Name,
                                    loaded.Path
                                )
                            );
                        }
                    }
                }

                plugin.LeaveOutClashes(LoadedPlugins());
            }
            catch (CadPluginDownloadPending pending)
            {
                // The packages are to be downloaded and the question is the command line's: nothing is logged until it is answered.
                TryDelete(copies);
                const string notDownloaded = " was not loaded: its packages were not downloaded."; // not translated: a name plugins and tools refer to, or a line of the log
                return new CadPluginResult(false, name + notDownloaded, null, null)
                {
                    Download = pending.Lines,
                    Answer = yes =>
                        yes
                            ? LoadFrom(full, action, CadDownloadMode.Yes)
                            : Refuse(action, name, full, trusted, name + notDownloaded),
                };
            }
            catch (Exception exception)
            {
                // A plugin made and then refused lets go of what it holds, as an unloaded one does.
                plugin?.Disable();

                if (assemblies != null)
                {
                    _loader.Unload(assemblies);
                }

                TryDelete(copies);
                string reason =
                    exception is CadPluginException
                        ? exception.Message
                        : CadTexts.Format(
                            "cmd.plugin-manager.the-plugin-cannot-be-loaded-from",
                            name,
                            full,
                            exception.Message
                        );
                return Refuse(action, name, full, trusted, reason, exception is CadPluginException ? null : exception);
            }

            var warnings = new List<string>(buildWarnings);
            warnings.AddRange(plugin.Problems);

            if (!_loader.CanUnload && FirstBuildKept(assemblies, copies))
            {
                warnings.Add(
                    CadTexts.Lasting(CadTexts.Format("cmd.plugin-manager.the-build-of-loaded-first-in", name))
                );
            }

            // A part of a bundle loaded some other way, as by NETLOAD, waits no more: its commands take their names.
            foreach (KeyValuePair<CadBundlePart, List<CadCommand>> waiting in _waiting.ToArray())
            {
                if (SamePath(waiting.Key.Path, full))
                {
                    _waiting.Remove(waiting);

                    foreach (CadCommandRegistry registry in _registries)
                    {
                        RemoveStubs(registry, waiting.Value);
                    }
                }
            }

            foreach (CadCommandRegistry registry in _registries)
            {
                AddDistinct(warnings, plugin.AddTo(registry));
            }

            _plugins.RemoveAll(p =>
                !p.IsLoaded
                && (
                    string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(p.Path, full, StringComparison.OrdinalIgnoreCase)
                )
            );
            bool installed = IsInThePluginFolder(full) || BundleFolders.Exists(f => IsIn(full, Path.GetFullPath(f)));
            var entry = new CadLoadedPlugin(name, full, manifest, installed, trusted, isFolder)
            {
                IsSource = project != null,
                Plugin = plugin,
                Assemblies = assemblies,
                ShadowFolder = copies,
                LoadSequence = sequence,
                LoadAtStartup = installed || _startup.Exists(p => SamePath(p, full)),
            };
            _plugins.Add(entry);
            _plugins.Sort(Compare);

            var names = new List<string>();

            foreach (CadPluginCommand command in plugin.Commands)
            {
                names.Add(command.Name);
            }

            string what =
                name
                + (plugin.Version.Length > 0 ? " " + plugin.Version : string.Empty)
                + (names.Count > 0 ? ": " + string.Join(", ", names) : string.Empty);
            string message =
                action == CadPluginAction.Reload
                    ? CadTexts.Format("cmd.plugin-manager.reloaded-plugin", what)
                    : CadTexts.Format("cmd.plugin-manager.loaded-plugin", what);
            Record(
                action,
                name,
                full,
                trusted,
                true,
                warnings.Count > 0 ? CadTexts.Join(message, " ", string.Join(" ", warnings)) : message
            );
            Changed();
            return new CadPluginResult(true, message, entry, warnings);
        }

        /// <summary>
        /// Compiles a plugin given as a folder with a .csproj (or takes its build from the cache) and puts the assembly and its
        /// PDB, named after the plugin, into its folder of copies, with the files of its folder, but for its bin and obj, and its
        /// libraries (the .dll files below it) beside them where they are found; the assembly to load. Errors refuse it with a
        /// line <c>Plugin Stairs was not loaded: 1 error</c> and a line per error; what the project holds that is not read is
        /// added to <paramref name="warnings"/>.
        /// </summary>
        private List<string> Build(
            string name,
            string project,
            string copies,
            List<string> warnings,
            CadDownloadMode mode
        )
        {
            CadPluginBuild build;
            _loader.Download = mode;

            try
            {
                build = _loader.Compile(name, project);
            }
            finally
            {
                _loader.Download = CadDownloadMode.Ask;
            }

            if (!build.Succeeded)
            {
                throw new CadPluginException(
                    name,
                    CadTexts.Plural(
                        "cmd.plugin-manager.plugin-was-not-loaded-errors",
                        build.ErrorCount,
                        name,
                        build.ErrorCount.ToString(CultureInfo.InvariantCulture),
                        string.Join("\n", build.Errors)
                    )
                );
            }

            warnings.AddRange(build.Warnings);
            Directory.CreateDirectory(copies);
            CopyFolder(
                Path.GetDirectoryName(project),
                copies,
                NormalizePath(copies),
                NormalizePath(ShadowFolder),
                true
            );
            CopyLibraries(copies);
            string dll = Path.Combine(copies, Safe(name) + ".dll");

            if (File.Exists(dll))
            {
                throw new CadPluginException(
                    name,
                    CadTexts.Format("cmd.plugin-manager.the-folder-of-holds-a-source", name, Path.GetFileName(dll))
                );
            }

            File.Copy(build.AssemblyPath, dll);
            File.Copy(build.PdbPath, Path.ChangeExtension(dll, ".pdb"), true);
            return new List<string> { dll };
        }

        /// <summary>The .csproj files directly in a folder, in ordinal order; <c>*.csproj</c> alone would take "x.csproj2" too.</summary>
        private static List<string> ProjectsOf(string folder) => Sorted(FilesOf(folder, ".csproj"));

        /// <summary>The .cs files directly in a folder, in ordinal order; <c>*.cs</c> alone would take "x.csx" too.</summary>
        private static List<string> SourcesOf(string folder) => Sorted(FilesOf(folder, ".cs"));

        /// <summary>
        /// Puts each .dll found below a folder of copies beside the others, the first of a name in ordinal order of the paths
        /// winning, so that a <c>&lt;Reference HintPath="libs\Foo.dll"&gt;</c> is found when the plugin asks for Foo at run time.
        /// </summary>
        private static void CopyLibraries(string copies)
        {
            var found = new List<string>();

            foreach (string library in Directory.GetFiles(copies, "*.dll", SearchOption.AllDirectories))
            {
                if (string.Equals(Path.GetExtension(library), ".dll", StringComparison.OrdinalIgnoreCase))
                {
                    found.Add(library);
                }
            }

            found.Sort(StringComparer.Ordinal);

            foreach (string library in found)
            {
                string beside = Path.Combine(copies, Path.GetFileName(library));

                if (!File.Exists(beside))
                {
                    File.Copy(library, beside);
                    ClearReadOnly(beside);
                }
            }
        }

        /// <summary>Copies a plugin's files into its folder of copies; the .dll files to load, in ordinal order.</summary>
        private static List<string> Copy(string path, bool isFolder, string copies, string shadowFolder)
        {
            Directory.CreateDirectory(copies);

            if (isFolder)
            {
                CopyFolder(path, copies, NormalizePath(copies), NormalizePath(shadowFolder));
            }
            else
            {
                string dll = Path.Combine(copies, Path.GetFileName(path));
                File.Copy(path, dll, true);
                ClearReadOnly(dll);
                string pdb = Path.ChangeExtension(path, ".pdb");

                if (File.Exists(pdb))
                {
                    string copyPdb = Path.ChangeExtension(dll, ".pdb");
                    File.Copy(pdb, copyPdb, true);
                    ClearReadOnly(copyPdb);
                }

                return new List<string> { dll };
            }

            return Sorted(DllsOf(copies));
        }

        /// <summary>Copies a folder and the folders below it; <paramref name="project"/> leaves out its bin and obj, which a build of the project wrote.</summary>
        private static void CopyFolder(
            string from,
            string to,
            string targetRoot,
            string shadowRoot,
            bool project = false
        )
        {
            Directory.CreateDirectory(to);

            foreach (string file in Directory.GetFiles(from))
            {
                string target = Path.Combine(to, Path.GetFileName(file));
                File.Copy(file, target, true);
                ClearReadOnly(target);
            }

            foreach (string folder in Directory.GetDirectories(from))
            {
                if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
                {
                    continue;
                }

                if (SamePath(folder, targetRoot) || SamePath(folder, shadowRoot))
                {
                    continue;
                }

                string name = Path.GetFileName(folder);

                if (
                    project
                    && (
                        string.Equals(name, "bin", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(name, "obj", StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    continue;
                }

                CopyFolder(folder, Path.Combine(to, name), targetRoot, shadowRoot);
            }
        }

        /// <summary>Whether the runtime gave the assemblies loaded before in the session rather than the copies just made, as .NET Framework does.</summary>
        private static bool FirstBuildKept(IReadOnlyList<Assembly> assemblies, string copies)
        {
            foreach (Assembly assembly in assemblies)
            {
                if (assembly.IsDynamic)
                {
                    continue;
                }

                string location;

                try
                {
                    location = assembly.Location;
                }
                catch (NotSupportedException)
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(location) && !IsIn(location, copies))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The plugins loaded now, in the order they were loaded (a reload makes a plugin the last), which <see cref="Plugins"/>, ordinal by name, does not give: the order the window lays out their tabs and runs their providers in.</summary>
        internal List<CadLoadedPlugin> LoadedInOrder()
        {
            var loaded = new List<CadLoadedPlugin>();

            foreach (CadLoadedPlugin entry in _plugins)
            {
                if (entry.IsLoaded)
                {
                    loaded.Add(entry);
                }
            }

            loaded.Sort((a, b) => a.LoadSequence.CompareTo(b.LoadSequence));
            return loaded;
        }

        private List<CadPlugin> LoadedPlugins()
        {
            var loaded = new List<CadPlugin>();

            foreach (CadLoadedPlugin entry in LoadedInOrder())
            {
                loaded.Add(entry.Plugin);
            }

            return loaded;
        }

        private void UnloadQuietly(CadLoadedPlugin plugin)
        {
            plugin.Plugin.Disable();
            IReadOnlyList<Assembly> assemblies = plugin.Assemblies;
            plugin.Plugin = null;
            plugin.Assemblies = null;
            _loader.Unload(assemblies);

            // On .NET Framework the files stay in use; they go at a later start.
            if (_loader.CanUnload)
            {
                TryDelete(plugin.ShadowFolder);
            }
        }

        /// <summary>
        /// What the plugin folder loads at start, in the order of its walk (<see cref="CadSupportWalk"/>): the full paths of the
        /// .dll files directly in it by name, then, subfolder by subfolder in name order, each folder at any depth that holds a
        /// plugin.json or a .dll directly, as one plugin that the walk does not go below; a folder with neither is walked into,
        /// so that Plugins\Company\ToolA\ToolA.dll is the plugin ToolA. A folder that is missing or cannot be read has none.
        /// </summary>
        private List<string> InThePluginFolder()
        {
            var found = new List<string>();

            if (!Directory.Exists(PluginFolder))
            {
                return found;
            }

            try
            {
                found.AddRange(Sorted(DllsOf(PluginFolder)));
                found.AddRange(SourcesOf(PluginFolder));
                AddPluginFolders(PluginFolder, found);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                GeometryHelperLog.Warn(
                    "CadPluginManager: the plugin folder " + PluginFolder + " cannot be read; nothing of it is loaded.",
                    exception
                );
                found.Clear();
            }

            return found;
        }

        /// <summary>Adds the subfolders of a folder that are a plugin, in name order, and walks into those that are not.</summary>
        private static void AddPluginFolders(string folder, List<string> found)
        {
            foreach (string subfolder in CadSupportWalk.SubfoldersOf(folder))
            {
                if (HoldsAPlugin(subfolder))
                {
                    found.Add(subfolder);
                }
                else
                {
                    AddPluginFolders(subfolder, found);
                }
            }
        }

        /// <summary>Whether a subfolder of the plugin folder is a plugin: it has a plugin.json, or a .dll directly in it; one that cannot be read is not.</summary>
        private static bool HoldsAPlugin(string folder)
        {
            try
            {
                return File.Exists(Path.Combine(folder, CadPluginManifest.FileName))
                    || DllsOf(folder).Count > 0
                    || SourcesOf(folder).Count > 0
                    || ProjectsOf(folder).Count > 0;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                GeometryHelperLog.Debug(
                    "CadPluginManager: the folder " + folder + " cannot be read; it is passed over."
                );
                return false;
            }
        }

        /// <summary>The files directly in a folder whose extension is .dll: <c>*.dll</c> alone would take "x.dllx" too.</summary>
        private static List<string> DllsOf(string folder) => FilesOf(folder, ".dll");

        /// <summary>The files directly in a folder whose extension is the one given, either case.</summary>
        private static List<string> FilesOf(string folder, string extension)
        {
            var files = new List<string>();

            foreach (string file in Directory.GetFiles(folder))
            {
                if (string.Equals(Path.GetExtension(file), extension, StringComparison.OrdinalIgnoreCase))
                {
                    files.Add(file);
                }
            }

            return files;
        }

        private static List<string> Sorted(List<string> paths)
        {
            paths.Sort(
                (a, b) =>
                {
                    int order = StringComparer.OrdinalIgnoreCase.Compare(a, b);
                    return order != 0 ? order : string.CompareOrdinal(a, b);
                }
            );
            return paths;
        }

        /// <summary>Whether a plugin's path is in the plugin folder at any depth, as a plugin of Plugins\Company\ToolA is.</summary>
        private bool IsInThePluginFolder(string path) => IsIn(path, PluginFolder);

        private static string NormalizePath(string path)
        {
            string full = Path.GetFullPath(path);
            string root = Path.GetPathRoot(full);
            return string.Equals(full, root, StringComparison.OrdinalIgnoreCase)
                ? full
                : full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private static bool TryNormalizePath(string path, out string normalized)
        {
            normalized = null;

            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            try
            {
                normalized = NormalizePath(Unquote(path));
                return true;
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                return false;
            }
        }

        private static bool SamePath(string a, string b)
        {
            if (a == null || b == null)
            {
                return a == b;
            }

            return string.Equals(
                TryNormalizePath(a, out string na) ? na : a,
                TryNormalizePath(b, out string nb) ? nb : b,
                StringComparison.OrdinalIgnoreCase
            );
        }

        private bool IsLoaded(string path) => _plugins.Exists(p => p.IsLoaded && SamePath(p.Path, path));

        /// <summary>Whether a file outside the trusted folders may be loaded: asked until it is confirmed for its folder in the session.</summary>
        private bool Confirmed(string path)
        {
            string folder = Directory.Exists(path) ? path : Path.GetDirectoryName(path) ?? path;

            if (_confirmed.Contains(folder))
            {
                return true;
            }

            Func<string, bool> confirm = ConfirmUntrusted;

            if (confirm == null)
            {
                return false;
            }

            try
            {
                if (!confirm(path))
                {
                    return false;
                }

                _confirmed.Add(folder);
                return true;
            }
            catch (Exception exception)
            {
                GeometryHelperLog.Warn(
                    "CadPluginManager: asking whether to load " + path + " failed; it is not loaded.",
                    exception
                );
                return false;
            }
        }

        private static string NotTrusted(string path, bool secureLoadRefuses) =>
            secureLoadRefuses
                ? CadTexts.Format("cmd.plugin-manager.is-outside-the-trusted-folders-and", path)
                : CadTexts.Format("cmd.plugin-manager.is-outside-the-trusted-folders-and-2", path);

        /// <summary>
        /// The files of code a plugin's load runs, which <see cref="LoadSecurity"/> is asked about: the one .dll; each .dll
        /// directly in the folder of a plugin; or, for a plugin given as source, the .csproj alone, with in <paramref name="sources"/> the
        /// .cs files the build takes (those in its folder and below, but bin and obj), in ordinal order, which stand behind the
        /// one question so that an edit to any of them is asked about again, once. Null <paramref name="sources"/> otherwise.
        /// </summary>
        private static List<string> CodeFilesOf(
            string full,
            bool isFolder,
            List<string> projects,
            out List<string> sources
        )
        {
            sources = null;

            if (!isFolder)
            {
                return new List<string> { full };
            }

            if (projects.Count != 1)
            {
                return Sorted(DllsOf(full));
            }

            sources = new List<string>();

            foreach (string folder in CadSupportWalk.Folders(full))
            {
                string relative = folder.Substring(full.Length).Replace('\\', '/').TrimStart('/');

                if (
                    string.Equals(relative, "bin", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(relative, "obj", StringComparison.OrdinalIgnoreCase)
                    || relative.StartsWith("bin/", StringComparison.OrdinalIgnoreCase)
                    || relative.StartsWith("obj/", StringComparison.OrdinalIgnoreCase)
                )
                {
                    continue;
                }

                try
                {
                    sources.AddRange(SourcesOf(folder));
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    GeometryHelperLog.Debug(
                        "CadPluginManager: the folder " + folder + " cannot be read; its sources are passed over."
                    );
                }
            }

            sources = Sorted(sources);
            return new List<string> { projects[0] };
        }

        /// <summary>Whether <see cref="LoadSecurity"/> lets each file of a plugin load, asking about each in turn until one is refused.</summary>
        private bool MayLoad(List<string> code, List<string> sources) =>
            code.TrueForAll(file => LoadSecurity.MayLoad(file, sources));

        private CadPluginResult Refuse(
            CadPluginAction action,
            string plugin,
            string path,
            bool trusted,
            string reason,
            Exception exception = null
        )
        {
            Record(action, plugin, path, trusted, false, reason, exception);
            return new CadPluginResult(false, reason, null, null);
        }

        private void Record(
            CadPluginAction action,
            string plugin,
            string path,
            bool trusted,
            bool succeeded,
            string result,
            Exception exception = null
        )
        {
            _log.Add(new CadPluginLogEntry(DateTime.Now, plugin, action, path, trusted, succeeded, result));
            string line =
                "CadPluginManager: " // not translated: a name plugins and tools refer to, or a line of the log
                + action
                + " "
                + plugin
                + " from "
                + path
                + (trusted ? " (trusted): " : " (not trusted): ")
                + result;

            if (exception != null)
            {
                GeometryHelperLog.Warn(line, exception);
            }
            else
            {
                GeometryHelperLog.Info(line);
            }

            LogChanged?.Invoke(this, EventArgs.Empty);
        }

        private void Changed() => PluginsChanged?.Invoke(this, EventArgs.Empty);

        /// <summary>PLUGINLOAD on the command line: the path asked, then the load, with the question about its packages where file dialogs are off.</summary>
        internal IEnumerable<CadPrompt> LoadByPath(CadCommandContext c)
        {
            yield return CadPrompt.ForString(CadTexts.Get("cmd.plugin-manager.enter-the-path-of-a-plugin"));

            if (c.Input.Kind != CadInputKind.Text || string.IsNullOrWhiteSpace(c.Input.Text))
            {
                yield break;
            }

            // A source plugin that did not compile is refused with a line per error.
            string text = Unquote(c.Input.Text);

            // A name with no folder is looked for on the support path, as AutoCAD 2021's NETLOAD does, not in the current
            // folder, unless LEGACYCODESEARCH is on.
            string found = c.Session.FindCodeFile(text);

            if (found == null)
            {
                c.Write(CadTexts.Format("cmd.plugin-manager.unable-to-load-assembly", text));
                yield break;
            }

            text = found;

            foreach (CadPrompt prompt in Settle(c, text, m => LoadFrom(text, CadPluginAction.Load, m)))
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// Writes what came of a load a command makes. With file dialogs off (FILEDIA 0) a source plugin whose packages are not on
        /// this computer stops first: the packages are written, one to a line, and <c>Download these packages? [Yes/No] &lt;No&gt;:</c>
        /// is asked; Yes loads it, anything else leaves it not loaded, as the window's question answered No does. Nothing is
        /// downloaded before the Yes. Esc ends the command with nothing said.
        /// </summary>
        private IEnumerable<CadPrompt> Settle(
            CadCommandContext c,
            string path,
            Func<CadDownloadMode, CadPluginResult> load
        )
        {
            CadPluginResult result = InSession(c.Session, () =>
                load(c.Session.FileDialogs ? CadDownloadMode.Ask : CadDownloadMode.Defer)
            );

            if (result.Download != null)
            {
                foreach (string line in result.Download)
                {
                    c.Write(line);
                }

                bool answered = false;

                try
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.plugin-manager.download-these-packages"),
                        new[] { "Yes", "No" },
                        "No"
                    );
                    answered = true;
                }
                finally
                {
                    if (!answered && result.Answer != null)
                    {
                        CadPluginResult cancelled = result.Answer(false);
                        AfterCommandLoad?.Invoke(path, cancelled);
                    }
                }

                bool yes =
                    c.Input.Kind == CadInputKind.Keyword
                    && string.Equals(c.Input.Text, "Yes", StringComparison.OrdinalIgnoreCase);
                result = InSession(c.Session, () => result.Answer(yes));
            }

            AfterCommandLoad?.Invoke(path, result);

            foreach (string line in result.ToString().Split('\n'))
            {
                c.Write(line);
            }
        }

        // Loads with the session of the command known to what a plugin runs as it is loaded (CadCodeHost.Loading).
        private static CadPluginResult InSession(CadCommandSession session, Func<CadPluginResult> load)
        {
            CadCommandSession was = CadCodeHost.Loading;
            CadCodeHost.Loading = session;

            try
            {
                return load();
            }
            finally
            {
                CadCodeHost.Loading = was;
            }
        }

        private IEnumerable<CadPrompt> ByName(
            CadCommandContext c,
            string verb,
            Func<string, CadDownloadMode, CadPluginResult> act
        )
        {
            var names = new List<string>();

            foreach (CadLoadedPlugin plugin in _plugins)
            {
                if (plugin.IsLoaded || verb == "reload")
                {
                    names.Add(plugin.Name);
                }
            }

            if (names.Count == 0)
            {
                c.Write(
                    verb == "reload"
                        ? CadTexts.Get("cmd.plugin-manager.no-plugin-is-known")
                        : CadTexts.Get("cmd.plugin-manager.no-plugin-is-loaded-2")
                );
                yield break;
            }

            c.Write(CadTexts.Format("cmd.plugin-manager.plugins", string.Join(", ", names)));
            yield return CadPrompt.ForString(
                verb == "reload"
                    ? CadTexts.Get("cmd.plugin-manager.enter-the-name-to-reload")
                    : CadTexts.Get("cmd.plugin-manager.enter-the-name-to-unload"),
                names.Count == 1 ? names[0] : null
            );
            string name =
                c.Input.Kind == CadInputKind.Text && !string.IsNullOrWhiteSpace(c.Input.Text)
                    ? c.Input.Text
                    : (names.Count == 1 ? names[0] : null);

            if (name == null)
            {
                yield break;
            }

            if (verb != "reload")
            {
                c.Write(act(name, CadDownloadMode.Ask).ToString());
                yield break;
            }

            foreach (CadPrompt prompt in Settle(c, Find(name)?.Path, m => act(name, m)))
            {
                yield return prompt;
            }
        }

        private void ReadSettings()
        {
            string settingsPath = CadSettingsFile.LongIfNeeded(SettingsPath);

            if (!File.Exists(settingsPath))
            {
                return;
            }

            try
            {
                Settings settings;

                byte[] bytes = CadSettingsFile.ReadWithRetry(() => File.ReadAllBytes(settingsPath));

                if (!CadSettingsFile.IsWhole(bytes))
                {
                    throw new System.Xml.XmlException(
                        CadTexts.Get("cmd.plugin-manager.the-file-ends-before-its-objects")
                    );
                }

                using (var stream = new MemoryStream(bytes))
                {
                    settings = (Settings)new DataContractJsonSerializer(typeof(Settings)).ReadObject(stream);
                }

                foreach (string path in settings?.Startup ?? new List<string>())
                {
                    if (TryNormalizePath(path, out string normalized) && !_startup.Exists(p => SamePath(p, normalized)))
                    {
                        _startup.Add(normalized);
                    }
                }

                foreach (string folder in settings?.Trusted ?? new List<string>())
                {
                    if (
                        TryNormalizePath(folder, out string normalized)
                        && !_trusted.Exists(t => SamePath(t, normalized))
                    )
                    {
                        _trusted.Add(normalized);
                    }
                }
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is SerializationException
                    || exception is System.Xml.XmlException
                )
            {
                GeometryHelperLog.Warn(
                    "CadPluginManager: the plugin settings "
                        + SettingsPath
                        + " cannot be read; no plugin is on the startup list and only the plugin folder is trusted.",
                    exception
                );
                CadSettingsFile.KeepAside(SettingsPath);

                // A file that could not be opened was not read at all: the next save must not put an empty list over it.
                if (exception is IOException || exception is UnauthorizedAccessException)
                {
                    _notRead = SettingsPath;
                }
            }

            _startupRead = new List<string>(_startup);
            _trustedRead = new List<string>(_trusted);
        }

        // A list of the file as another running copy left it, with what this one added to its own since it read it and without
        // what it took away.
        private static List<string> Merged(List<string> read, List<string> own, IEnumerable<string> disk)
        {
            var merged = new List<string>();

            foreach (string path in disk)
            {
                bool takenHere = read.Exists(p => SamePath(p, path)) && !own.Exists(p => SamePath(p, path));

                if (!takenHere && !merged.Exists(p => SamePath(p, path)))
                {
                    merged.Add(path);
                }
            }

            merged.AddRange(own.Where(p => !read.Exists(r => SamePath(r, p)) && !merged.Exists(m => SamePath(m, p))));
            return merged;
        }

        // The file as it is now, or null where it is not there or does not read.
        private Settings ReadOthers()
        {
            try
            {
                string settingsPath = CadSettingsFile.LongIfNeeded(SettingsPath);

                if (!File.Exists(settingsPath))
                {
                    return null;
                }

                using (var stream = new MemoryStream(File.ReadAllBytes(settingsPath)))
                {
                    return (Settings)new DataContractJsonSerializer(typeof(Settings)).ReadObject(stream);
                }
            }
            catch (Exception exception)
                when (exception is SerializationException || exception is System.Xml.XmlException)
            {
                GeometryHelperLog.Warn(
                    "CadPluginManager: " + SettingsPath + " does not read; it is written again.",
                    exception
                );
                return null;
            }
        }

        private void WriteSettings()
        {
            if (CadSettingsFile.IsLeftAlone(_notRead, SettingsPath))
            {
                return;
            }

            try
            {
                CadSettingsFile.WithLock(SettingsPath, () =>
                {
                    // Another running copy's plugins and trusted folders are kept: the last to save does not take them away.
                    Settings others = ReadOthers();
                    var settings = new Settings
                    {
                        Startup =
                            others == null
                                ? new List<string>(_startup)
                                : Merged(_startupRead, _startup, others.Startup ?? new List<string>()),
                        Trusted =
                            others == null
                                ? new List<string>(_trusted)
                                : Merged(_trustedRead, _trusted, others.Trusted ?? new List<string>()),
                    };

                    using (var stream = new MemoryStream())
                    {
                        using (
                            var writer = JsonReaderWriterFactory.CreateJsonWriter(
                                stream,
                                Encoding.UTF8,
                                false,
                                true,
                                "  "
                            )
                        )
                        {
                            new DataContractJsonSerializer(typeof(Settings)).WriteObject(writer, settings);
                        }

                        string json =
                            Encoding.UTF8.GetString(stream.ToArray()).Replace("\\/", "/").Replace("\r\n", "\n") + "\n";
                        CadSettingsFile.Write(SettingsPath, json, new UTF8Encoding(false));
                    }

                    _startupRead = new List<string>(_startup);
                    _trustedRead = new List<string>(_trusted);
                });
                _notRead = null;
                LastSettingsError = null;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                string message = CadTexts.Format(
                    "cmd.plugin-manager.plugin-settings-could-not-be-saved",
                    exception.Message
                );
                LastSettingsError = message;
                GeometryHelperLog.Warn("CadPluginManager: " + message, exception);
                SettingsSaveFailed?.Invoke(this, message);
            }
        }

        private static void AddDistinct(List<string> lines, IEnumerable<string> more)
        {
            foreach (string line in more)
            {
                if (!lines.Contains(line))
                {
                    lines.Add(line);
                }
            }
        }

        private static int Compare(CadLoadedPlugin a, CadLoadedPlugin b)
        {
            int order = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
            return order != 0 ? order : string.CompareOrdinal(a.Path, b.Path);
        }

        /// <summary>Gets whether a full path lies strictly inside a folder.</summary>
        internal static bool IsIn(string path, string folder)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(folder))
            {
                return false;
            }

            string prefix =
                folder[folder.Length - 1] == Path.DirectorySeparatorChar
                || folder[folder.Length - 1] == Path.AltDirectorySeparatorChar
                    ? folder
                    : folder + Path.DirectorySeparatorChar;
            return path.Length > prefix.Length && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        private static string Unquote(string text)
        {
            string trimmed = text.Trim();
            return trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[trimmed.Length - 1] == '"'
                ? trimmed.Substring(1, trimmed.Length - 2).Trim()
                : trimmed;
        }

        private static readonly HashSet<string> ReservedDeviceNames = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase
        )
        {
            "CON",
            "PRN",
            "AUX",
            "NUL",
            "COM1",
            "COM2",
            "COM3",
            "COM4",
            "COM5",
            "COM6",
            "COM7",
            "COM8",
            "COM9",
            "LPT1",
            "LPT2",
            "LPT3",
            "LPT4",
            "LPT5",
            "LPT6",
            "LPT7",
            "LPT8",
            "LPT9",
        };

        internal static string Safe(string name)
        {
            var safe = new StringBuilder(name.Length);
            char[] invalid = Path.GetInvalidFileNameChars();

            foreach (char c in name)
            {
                safe.Append(Array.IndexOf(invalid, c) >= 0 || char.IsWhiteSpace(c) ? '_' : c);
            }

            string text = safe.ToString().TrimEnd('.', ' ');

            if (text.Length == 0)
            {
                return "plugin";
            }

            int dot = text.IndexOf('.');
            string stem = dot >= 0 ? text.Substring(0, dot) : text;
            return ReservedDeviceNames.Contains(stem) ? "_" + text : text;
        }

        private static void ClearReadOnly(string path)
        {
            try
            {
                FileAttributes attributes = File.GetAttributes(path);

                if ((attributes & FileAttributes.ReadOnly) != 0)
                {
                    File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException) { }
        }

        private static void ClearReadOnlyTree(string folder)
        {
            foreach (string file in Directory.GetFiles(folder))
            {
                ClearReadOnly(file);
            }

            foreach (string sub in Directory.GetDirectories(folder))
            {
                ClearReadOnly(sub);

                if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) == 0)
                {
                    ClearReadOnlyTree(sub);
                }
            }

            ClearReadOnly(folder);
        }

        private static void TryDelete(string folder)
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    ClearReadOnlyTree(folder);
                    Directory.Delete(folder, true);
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                GeometryHelperLog.Debug(
                    "CadPluginManager: the copies in "
                        + folder
                        + " are still in use; they are deleted at a later start."
                );
            }
        }

        /// <summary>Deletes the folders of copies left by processes that have ended, each named by its process id.</summary>
        private static void DeleteLeftCopies(string root)
        {
            if (!Directory.Exists(root))
            {
                return;
            }

            int self = Process.GetCurrentProcess().Id;
            List<string> folders;

            try
            {
                folders = Sorted(new List<string>(Directory.GetDirectories(root)));
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                GeometryHelperLog.Debug("CadPluginManager: the copies folder " + root + " cannot be listed.");
                return;
            }

            foreach (string folder in folders)
            {
                string leaf = Path.GetFileName(folder);
                int dash = leaf.IndexOf('-');
                string pidText = dash >= 0 ? leaf.Substring(0, dash) : leaf;

                if (
                    !int.TryParse(pidText, NumberStyles.None, CultureInfo.InvariantCulture, out int id)
                    || id == self
                    || Running(id)
                )
                {
                    continue;
                }

                TryDelete(folder);
            }
        }

        private static bool Running(int id)
        {
            try
            {
                using (Process process = Process.GetProcessById(id))
                {
                    return !process.HasExited;
                }
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            {
                return false;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // A process of another user's, which may not be asked: its copies are left alone.
                return true;
            }
        }

        [DataContract]
        private sealed class Settings
        {
            [DataMember(Name = "startup", Order = 0)]
            public List<string> Startup { get; set; }

            [DataMember(Name = "trusted", Order = 1)]
            public List<string> Trusted { get; set; }
        }
    }
}
