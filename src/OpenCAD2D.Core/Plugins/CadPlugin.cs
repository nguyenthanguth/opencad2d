using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using GeometryHelper;

namespace OpenCAD2D.Plugins
{
    /// <summary>
    /// A command plugin made from its assemblies: the methods marked <see cref="CadCommandAttribute"/> as commands, the
    /// properties marked <see cref="CadSettingAttribute"/> as settings, found by reflection, and added to the command lines
    /// of the open drawings with <see cref="AddTo"/>.
    /// </summary>
    /// <remarks>
    /// Every run of one of its commands is one undo step, whatever it edits through the document, and a run that throws has
    /// every change of it taken back, the error written on the command line with the plugin's name and logged as a Warn by
    /// the command line. A plugin edits only through the public members of <see cref="CadCommandContext"/> and
    /// <see cref="CadDocument"/>, so the owners' gate (<see cref="CadDocument.EditGate"/>) refuses what it refuses for any
    /// command. <see cref="CadPluginManager"/> loads and unloads plugins from files; a plugin's own tests can make one from
    /// its assembly with <see cref="FromAssemblies"/> and run its commands in a <see cref="CadCommandSession"/>.
    /// </remarks>
    public sealed class CadPlugin
    {
        private readonly List<Registration> _registrations = new List<Registration>();
        private readonly List<ICadPluginApplication> _applications = new List<ICadPluginApplication>();
        private readonly List<CadLispExport> _functions = new List<CadLispExport>();
        private readonly List<ICadPluginApplication> _initialized = new List<ICadPluginApplication>();
        private List<string> _problems = new List<string>();
        private bool _terminated;
        private IReadOnlyList<Assembly> _assemblies = Array.Empty<Assembly>();

        private CadPlugin(
            string name,
            string version,
            Version requiredApiVersion,
            string folder,
            CadDocuments documents
        )
        {
            Name = name;
            Version = version;
            RequiredApiVersion = requiredApiVersion;
            Host = new CadPluginHost(name, folder, documents);
        }

        /// <summary>
        /// Gets the version of the plugin API this build of the presenter has: 1.9. Version 1.1 added what
        /// <see cref="ICadPluginApplication"/> and <see cref="CadPluginHost"/> give the window; 1.2 added the slide-outs and
        /// dialog launchers of <see cref="CadRibbonPanel"/> and the macro buttons of <see cref="CadRibbonButton"/>; 1.3 added the
        /// <see cref="CadEditor"/> of <see cref="CadCommandContext.Editor"/> and <see cref="CadPluginContext.Editor"/>; 1.4 added
        /// the <see cref="CadDocuments"/> of <see cref="CadCommandContext.Documents"/> and <see cref="CadPluginContext.Documents"/>; 1.5 added <see cref="CadEditor.Check(Action{CadEditor})"/>; 1.6 added
        /// <see cref="CadEditor.Check(Action{CadEditor}, bool)"/>, which can leave locked layers out of the check; 1.7 added the events of
        /// <see cref="CadCommandSession"/> (<see cref="CadCommandSession.CommandWillStart"/> and the others, <see cref="CadCommandSession.SystemVariableChanging"/>)
        /// and of <see cref="CadDocument"/> (<see cref="CadDocument.BeginSave"/>, <see cref="CadDocument.SaveComplete"/>, <see cref="CadDocument.AbortSave"/>); 1.8 added the object events of <see cref="CadDocument"/> (<see cref="CadDocument.ObjectAppended"/>, <see cref="CadDocument.ObjectModified"/>, <see cref="CadDocument.ObjectErased"/>) and made <see cref="CadDocumentChangedEventArgs.Records"/> public; 1.9 added <see cref="CadPluginHost.Documents"/> with the events of <see cref="CadDocuments"/> (<see cref="CadDocuments.DocumentCreated"/>, <see cref="CadDocuments.DocumentActivated"/>, <see cref="CadDocuments.DocumentToBeDestroyed"/>, <see cref="CadDocuments.BeginQuit"/>, <see cref="CadDocuments.Idle"/>), and the object events of tables and blocks (<see cref="CadObjectEventArgs.Table"/>).
        /// A plugin that uses the first states <c>[assembly: CadPluginApi("1.1")]</c>, one that uses the second <c>"1.2"</c>, one
        /// that uses the third <c>"1.3"</c>, one that uses the fourth <c>"1.4"</c>, one that uses the fifth <c>"1.5"</c>, one that uses the sixth <c>"1.6"</c>, one that hears the events <c>"1.7"</c>, one that hears the object events <c>"1.8"</c>, one that hears the events of the drawings or of tables and blocks <c>"1.9"</c>.
        /// </summary>
        public static Version ApiVersion { get; } = new Version(1, 9);

        /// <summary>Gets the plugin's name: the name of its manifest, or of its assembly.</summary>
        public string Name { get; }

        /// <summary>Gets the plugin's version: its manifest's, or its first assembly's informational or assembly version.</summary>
        public string Version { get; }

        /// <summary>Gets the least version of the plugin API its assemblies state they need; 1.0 where none states one.</summary>
        public Version RequiredApiVersion { get; }

        /// <summary>Gets the commands, in ordinal order of their names.</summary>
        public IReadOnlyList<CadPluginCommand> Commands { get; private set; }

        /// <summary>Gets the settings, by the full name of the class that declares each, then in the order the class declares them.</summary>
        public IReadOnlyList<CadPluginSetting> Settings { get; private set; }

        /// <summary>Gets what was left out while the plugin was read, a line each: a method marked as a command that cannot be one, a name taken twice.</summary>
        public IReadOnlyList<string> Problems { get; private set; }

        /// <summary>
        /// Gets what the plugin's application classes added to the window in <see cref="ICadPluginApplication.Initialize"/>;
        /// never null, and empty for a plugin that has none.
        /// </summary>
        public CadPluginHost Host { get; }

        /// <summary>Gets whether its commands still run; false once it is unloaded, after which a run of one that was going on fails.</summary>
        public bool IsEnabled { get; private set; } = true;

        /// <summary>
        /// Makes a plugin from its assemblies, already loaded. A plugin that states a newer version of the plugin API than
        /// <see cref="ApiVersion"/>, or that has neither a command nor a class that implements
        /// <see cref="ICadPluginApplication"/>, is refused; a method marked as a command that cannot be one is left out and
        /// said in <see cref="Problems"/>. Each application class is made and initialised, in ordinal order of its full name;
        /// <see cref="CadPluginHost.Folder"/> is the folder of the first assembly.
        /// </summary>
        /// <param name="name">The plugin's name; the name of the first assembly where null or empty.</param>
        /// <param name="assemblies">The assemblies, read in ordinal order of their full names.</param>
        /// <param name="version">The plugin's version, as its manifest gives it; the first assembly's where null.</param>
        /// <returns>The plugin.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the assemblies are null.</exception>
        /// <exception cref="CadPluginException">Thrown when the plugin needs a newer API, states an API version that is not
        /// one, or has no command.</exception>
        public static CadPlugin FromAssemblies(string name, IEnumerable<Assembly> assemblies, string version = null) =>
            MakeFrom(name, assemblies, version, null);

        /// <summary>A plugin from its assemblies, the folder its files are read from given.</summary>
        internal static CadPlugin MakeFrom(
            string name,
            IEnumerable<Assembly> assemblies,
            string version,
            string folder,
            CadDocuments documents = null
        )
        {
            if (assemblies == null)
            {
                throw new ArgumentNullException(nameof(assemblies));
            }

            var sorted = new List<Assembly>();

            foreach (Assembly assembly in assemblies)
            {
                if (assembly != null)
                {
                    sorted.Add(assembly);
                }
            }

            sorted.Sort((a, b) => string.CompareOrdinal(a.FullName, b.FullName));

            if (string.IsNullOrEmpty(name))
            {
                name = sorted.Count > 0 ? sorted[0].GetName().Name : "(no assembly)";
            }

            Version required = new Version(1, 0);

            foreach (Assembly assembly in sorted)
            {
                var api = (CadPluginApiAttribute)Attribute.GetCustomAttribute(assembly, typeof(CadPluginApiAttribute));

                if (api == null)
                {
                    continue;
                }

                if (!System.Version.TryParse(api.Version, out Version stated))
                {
                    throw new CadPluginException(
                        name,
                        "The plugin "
                            + name
                            + " states the API version \""
                            + api.Version
                            + "\", which is not a version."
                    );
                }

                if (CompareApiVersion(stated, required) > 0)
                {
                    required = stated;
                }
            }

            if (CompareApiVersion(required, ApiVersion) > 0)
            {
                throw new CadPluginException(
                    name,
                    "The plugin "
                        + name
                        + " needs version "
                        + required
                        + " of the plugin API, and this presenter has "
                        + ApiVersion
                        + ": it needs a newer presenter."
                );
            }

            foreach (CadCommandReader reader in CadCommandReader.All)
            {
                foreach (Assembly assembly in sorted)
                {
                    string refused = reader.Refuses(assembly);

                    if (refused != null)
                    {
                        throw new CadPluginException(name, "The plugin " + name + " cannot be loaded: " + refused);
                    }
                }
            }

            var plugin = new CadPlugin(
                name,
                version ?? (sorted.Count > 0 ? VersionOf(sorted[0]) : string.Empty),
                required,
                folder ?? (sorted.Count > 0 ? FolderOf(sorted[0]) : null),
                documents
            );
            plugin.Read(sorted);

            if (plugin.Commands.Count == 0 && plugin._functions.Count == 0 && plugin._applications.Count == 0)
            {
                string why = plugin.Problems.Count > 0 ? " " + string.Join(" ", plugin.Problems) : string.Empty;
                throw new CadPluginException(
                    name,
                    "The plugin "
                        + name
                        + " has no command: no public method marked [CadCommand] that takes a CadCommandContext and returns IEnumerable<CadPrompt>."
                        + why
                );
            }

            plugin.Start();
            return plugin;
        }

        /// <summary>The folder an assembly was loaded from; null where it has no location, as a dynamic assembly has none.</summary>
        private static string FolderOf(Assembly assembly)
        {
            try
            {
                string location = assembly.Location;
                return string.IsNullOrEmpty(location) ? null : System.IO.Path.GetDirectoryName(location);
            }
            catch (NotSupportedException)
            {
                return null;
            }
        }

        /// <summary>
        /// Whether the plugin has a class that implements <see cref="ICadPluginApplication"/>, which makes a plugin with no
        /// command a plugin all the same.
        /// </summary>
        internal bool HasApplications => _applications.Count > 0;

        /// <summary>
        /// Initialises the application classes in order. One that throws drops every addition of the plugin, with a line in
        /// <see cref="Problems"/> and a Warn, and the classes after it are not initialised; the commands stay. The host takes
        /// no more additions once this returns.
        /// </summary>
        private void Start()
        {
            foreach (ICadPluginApplication application in _applications)
            {
                try
                {
                    application.Initialize(Host);
                    _initialized.Add(application);
                }
                catch (Exception exception)
                {
                    Host.Clear();
                    string line =
                        "The plugin "
                        + Name
                        + "'s Initialize failed: "
                        + exception.Message
                        + "; its ribbon, Properties, DRAWINGS and snap additions are left out.";
                    _problems.Add(line);
                    GeometryHelperLog.Warn("CadPlugin: " + line, exception);
                    break;
                }
            }

            Host.Close();
        }

        /// <summary>
        /// Leaves out what clashes with another plugin or an earlier addition of this one: a tab whose id is used, a snap
        /// whose keyword is used (either case the same), the first loaded winning; each said in <see cref="Problems"/>.
        /// </summary>
        /// <param name="loaded">The plugins loaded already, in load order; this one is not among them.</param>
        internal void LeaveOutClashes(IEnumerable<CadPlugin> loaded)
        {
            var others = new List<CadPlugin>(loaded ?? new CadPlugin[0]);
            LeaveOutClashes(
                others,
                p => p.Host.RibbonTabs,
                t => t.Id,
                StringComparer.OrdinalIgnoreCase,
                t => Host.RemoveTab(t),
                (id, owner) =>
                    "The ribbon tab "
                    + id
                    + " of the plugin "
                    + Name
                    + " is left out: "
                    + owner
                    + " has a tab of that id.",
                "an earlier tab of the plugin"
            );
            LeaveOutClashes(
                others,
                p => p.Host.ObjectSnaps,
                s => s.Keyword,
                StringComparer.Ordinal,
                s => Host.RemoveSnap(s),
                (keyword, owner) =>
                    "The snap "
                    + keyword
                    + " of the plugin "
                    + Name
                    + " is left out: "
                    + owner
                    + " has a snap of that keyword.",
                "an earlier snap of the plugin"
            );
        }

        private void LeaveOutClashes<T>(
            List<CadPlugin> others,
            Func<CadPlugin, IReadOnlyList<T>> itemsOf,
            Func<T, string> keyOf,
            StringComparer comparer,
            Action<T> remove,
            Func<string, string, string> describe,
            string earlierOwner
        )
        {
            var taken = new Dictionary<string, string>(comparer);

            foreach (CadPlugin other in others)
            {
                foreach (T used in itemsOf(other))
                {
                    string key = keyOf(used);

                    if (!taken.ContainsKey(key))
                    {
                        taken[key] = "the plugin " + other.Name;
                    }
                }
            }

            foreach (T item in new List<T>(itemsOf(this)))
            {
                string key = keyOf(item);

                if (taken.TryGetValue(key, out string owner))
                {
                    remove(item);
                    _problems.Add(describe(key, owner));
                }
                else
                {
                    taken[key] = earlierOwner;
                }
            }
        }

        /// <summary>
        /// Lets the application classes that were initialised let go, once, in the reverse order. One that throws is logged as
        /// a Warn and the others still run.
        /// </summary>
        internal void Terminate()
        {
            if (_terminated)
            {
                return;
            }

            _terminated = true;

            for (int i = _initialized.Count - 1; i >= 0; i--)
            {
                try
                {
                    _initialized[i].Terminate();
                }
                catch (Exception exception)
                {
                    GeometryHelperLog.Warn(
                        "CadPlugin: Terminate of "
                            + _initialized[i].GetType().FullName
                            + " of the plugin "
                            + Name
                            + " failed.",
                        exception
                    );
                }
            }

            CadCodeHost.PluginEnded?.Invoke(_assemblies);
        }

        /// <summary>
        /// Adds the commands to a registry, and their aliases to its shortcuts. A command whose name is already a command or an
        /// alias of the registry is left out, and so is an alias already taken; each is said in the lines returned.
        /// </summary>
        /// <param name="registry">The registry, as a <see cref="CadCommandSession"/> of a drawing has it.</param>
        /// <returns>What was left out, a line each; empty when every command and alias was added.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the registry is null.</exception>
        /// <exception cref="InvalidOperationException">Thrown when the plugin is unloaded, or already added to the registry.</exception>
        public IReadOnlyList<string> AddTo(CadCommandRegistry registry)
        {
            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            if (!IsEnabled)
            {
                throw new InvalidOperationException("The plugin " + Name + " is unloaded.");
            }

            if (Find(registry) != null)
            {
                throw new InvalidOperationException("The plugin " + Name + " is already added to the registry.");
            }

            var refused = new List<string>();
            var registration = new Registration(registry);
            var added = new List<CadPluginCommand>();
            var aliases = new List<KeyValuePair<string, string>>();

            foreach (CadPluginCommand command in Commands)
            {
                CadCommand taken = registry.Find(command.Name);

                // A tool's command of the reader's: a later tool's replaces it, and a command of the app keeps its name.
                if (command.Command.IsTool)
                {
                    CadCommand app = registry.FindByName(command.Name);

                    if (app != null && !app.IsTool)
                    {
                        refused.Add(
                            "The command "
                                + command.Name
                                + " of the plugin "
                                + Name
                                + " is not added: "
                                + command.Name
                                + " already runs "
                                + app.Name
                                + "."
                        );
                    }

                    registry.AddTool(command.Command);
                    registration.Commands.Add(command.Command);
                    added.Add(command);
                    continue;
                }

                if (taken != null)
                {
                    refused.Add(
                        "The command "
                            + command.Name
                            + " of the plugin "
                            + Name
                            + " is not added: "
                            + command.Name
                            + " already runs "
                            + taken.Name
                            + "."
                    );
                    continue;
                }

                registry.Add(command.Command);
                registration.Commands.Add(command.Command);
                added.Add(command);
            }

            foreach (CadPluginCommand command in added)
            {
                if (command.Alias == null)
                {
                    continue;
                }

                if (
                    registry.Shortcuts.Aliases.TryGetValue(command.Alias, out string owner)
                    || registry.Find(command.Alias) != null
                    || registration.Aliases.ContainsKey(command.Alias)
                )
                {
                    string takenBy = owner ?? registry.Find(command.Alias)?.Name ?? registration.Aliases[command.Alias];
                    refused.Add(
                        "The alias "
                            + command.Alias
                            + " of the command "
                            + command.Name
                            + " is not added: it is already the alias of "
                            + takenBy
                            + "."
                    );
                    continue;
                }

                aliases.Add(new KeyValuePair<string, string>(command.Alias, command.Name));
                registration.Aliases[command.Alias] = command.Name;
            }

            if (aliases.Count > 0)
            {
                aliases.AddRange(registry.Shortcuts.Aliases);
                registry.Shortcuts = new CadShortcuts(aliases, registry.Shortcuts.Keys);
            }

            foreach (CadLispExport function in _functions)
            {
                registry.AddLispExport(function);
            }

            _registrations.Add(registration);
            return refused;
        }

        /// <summary>Takes the commands and aliases <see cref="AddTo"/> added out of a registry again; a command since replaced there is left.</summary>
        /// <param name="registry">The registry.</param>
        /// <returns>Whether the plugin was added to it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the registry is null.</exception>
        public bool RemoveFrom(CadCommandRegistry registry)
        {
            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            Registration registration = Find(registry);

            if (registration == null)
            {
                return false;
            }

            _registrations.Remove(registration);

            foreach (CadLispExport function in _functions)
            {
                registry.RemoveLispExport(function);
            }

            foreach (CadCommand command in registration.Commands)
            {
                if (command.IsTool)
                {
                    registry.RemoveTool(command);
                }
                else if (ReferenceEquals(registry.Find(command.Name), command))
                {
                    registry.Remove(command.Name);
                }
            }

            if (registration.Aliases.Count > 0)
            {
                var aliases = new List<KeyValuePair<string, string>>();
                bool removed = false;

                foreach (KeyValuePair<string, string> alias in registry.Shortcuts.Aliases)
                {
                    if (
                        registration.Aliases.TryGetValue(alias.Key, out string commandName)
                        && string.Equals(alias.Value, commandName, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        removed = true;
                        continue;
                    }

                    aliases.Add(alias);
                }

                if (removed)
                {
                    registry.Shortcuts = new CadShortcuts(aliases, registry.Shortcuts.Keys);
                }
            }

            return true;
        }

        /// <inheritdoc/>
        public override string ToString() => Name + " " + Version;

        /// <summary>Switches the plugin off: taken out of every registry, a run going on fails at its next step.</summary>
        internal void Disable()
        {
            Terminate();

            while (_registrations.Count > 0)
            {
                RemoveFrom(_registrations[_registrations.Count - 1].Registry);
            }

            IsEnabled = false;
        }

        private Registration Find(CadCommandRegistry registry)
        {
            foreach (Registration registration in _registrations)
            {
                if (ReferenceEquals(registration.Registry, registry))
                {
                    return registration;
                }
            }

            return null;
        }

        private void Read(List<Assembly> assemblies)
        {
            _assemblies = assemblies;

            var found = new List<PendingCommand>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var settings = new List<CadPluginSetting>();
            var settingNames = new HashSet<string>(StringComparer.Ordinal);
            var problems = new List<string>();

            foreach (Assembly assembly in assemblies)
            {
                foreach (Type type in TypesOf(assembly, problems))
                {
                    ReadType(type, found, names, settings, settingNames, problems);
                }
            }

            var commands = new SortedDictionary<string, CadPluginCommand>(StringComparer.OrdinalIgnoreCase);
            var usedAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (PendingCommand pending in found)
            {
                string alias = pending.Alias;

                if (alias != null && (names.Contains(alias) || !usedAliases.Add(alias)))
                {
                    problems.Add(
                        "The alias "
                            + alias
                            + " of the command "
                            + pending.Name
                            + " is left out: the plugin uses it already."
                    );
                    alias = null;
                }

                var made = new CadPluginCommand(
                    this,
                    pending.Name,
                    alias,
                    pending.Description,
                    pending.UsesSelection,
                    pending.Body
                );
                made.Command.IsTransparent = pending.IsTransparent;

                if (pending.Reader != null)
                {
                    made.Command.IsTool = true;
                    made.Command.Group = pending.Reader.Group;
                    made.Command.StartsUndefined = pending.Reader.StartsUndefined;
                    made.Command.NoHistory = pending.Reader.NoHistory;
                    made.Command.NoMultiple = pending.Reader.NoMultiple;
                    made.Command.NoUndoMarker = pending.Reader.NoUndoMarker;
                }

                // A space sorts before what a name holds, so the order stays that of the names.
                commands.Add(
                    pending.Reader?.Group == null ? pending.Name : pending.Name + " " + pending.Reader.Group,
                    made
                );
            }

            Commands = new List<CadPluginCommand>(commands.Values);
            Settings = settings;
            _problems = problems;
            Problems = problems;
        }

        private void ReadType(
            Type type,
            List<PendingCommand> found,
            HashSet<string> names,
            List<CadPluginSetting> settings,
            HashSet<string> settingNames,
            List<string> problems
        )
        {
            const BindingFlags all =
                BindingFlags.Public
                | BindingFlags.NonPublic
                | BindingFlags.Static
                | BindingFlags.Instance
                | BindingFlags.DeclaredOnly;
            var methods = new List<MethodInfo>();
            var properties = new List<PropertyInfo>();

            foreach (MethodInfo method in type.GetMethods(all))
            {
                if (method.IsDefined(typeof(CadCommandAttribute), false))
                {
                    methods.Add(method);
                }
            }

            foreach (PropertyInfo property in type.GetProperties(all))
            {
                if (property.IsDefined(typeof(CadSettingAttribute), false))
                {
                    properties.Add(property);
                }
            }

            bool implementsApplication = !type.IsAbstract && typeof(ICadPluginApplication).IsAssignableFrom(type);
            ReadForeign(type, found, names, problems);

            if (methods.Count == 0 && properties.Count == 0 && !implementsApplication)
            {
                return;
            }

            // The order the class declares them in, which reflection does not promise to give.
            methods.Sort((a, b) => a.MetadataToken.CompareTo(b.MetadataToken));
            properties.Sort((a, b) => a.MetadataToken.CompareTo(b.MetadataToken));
            string where = type.FullName;

            if (!type.IsVisible || type.IsGenericTypeDefinition || type.IsInterface)
            {
                problems.Add(
                    "The class "
                        + where
                        + " is left out: a plugin's "
                        + (
                            implementsApplication
                                ? "commands, settings and application are"
                                : "commands and settings are"
                        )
                        + " in a public class that is not generic."
                );
                return;
            }

            object instance = null;
            bool needsInstance =
                implementsApplication
                || methods.Exists(m =>
                    !m.IsStatic
                    && Unusable(
                        m,
                        (CadCommandAttribute)Attribute.GetCustomAttribute(m, typeof(CadCommandAttribute), false)
                    ) == null
                )
                || properties.Exists(p =>
                {
                    MethodInfo get = p.GetGetMethod();
                    MethodInfo set = p.GetSetMethod();
                    return get != null
                        && set != null
                        && !get.IsStatic
                        && CadPluginSetting.KindOf(p.PropertyType) != null
                        && p.GetIndexParameters().Length == 0;
                });

            if (needsInstance)
            {
                try
                {
                    instance = Activator.CreateInstance(type);
                }
                catch (Exception exception)
                {
                    problems.Add(
                        "The class "
                            + where
                            + " is left out: it could not be made with a public constructor that takes nothing ("
                            + Unwrap(exception).Message
                            + ")."
                    );
                    return;
                }
            }

            if (implementsApplication)
            {
                _applications.Add((ICadPluginApplication)instance);
            }

            foreach (MethodInfo method in methods)
            {
                var attribute = (CadCommandAttribute)
                    Attribute.GetCustomAttribute(method, typeof(CadCommandAttribute), false);
                string at = where + "." + method.Name;
                string problem = Unusable(method, attribute);

                if (problem != null)
                {
                    problems.Add("The command " + attribute.Name + " (" + at + ") is left out: " + problem);
                    continue;
                }

                string name = attribute.Name.Trim().ToUpperInvariant();

                if (!names.Add(name))
                {
                    problems.Add(
                        "The command "
                            + name
                            + " ("
                            + at
                            + ") is left out: the plugin has a command of that name already."
                    );
                    continue;
                }

                string alias = string.IsNullOrWhiteSpace(attribute.Alias)
                    ? null
                    : attribute.Alias.Trim().ToUpperInvariant();

                if (alias != null && (HasWhiteSpace(alias) || string.Equals(alias, name, StringComparison.Ordinal)))
                {
                    problems.Add(
                        "The alias "
                            + alias
                            + " of the command "
                            + name
                            + " is left out: an alias is one word other than the name."
                    );
                    alias = null;
                }

                var body =
                    (Func<CadCommandContext, IEnumerable<CadPrompt>>)(
                        method.IsStatic
                            ? Delegate.CreateDelegate(typeof(Func<CadCommandContext, IEnumerable<CadPrompt>>), method)
                            : Delegate.CreateDelegate(
                                typeof(Func<CadCommandContext, IEnumerable<CadPrompt>>),
                                instance,
                                method
                            )
                    );
                found.Add(new PendingCommand(name, alias, attribute.Description, attribute.UsesSelection, body));
            }

            foreach (PropertyInfo property in properties)
            {
                var attribute = (CadSettingAttribute)
                    Attribute.GetCustomAttribute(property, typeof(CadSettingAttribute), false);
                CadSettingKind? kind = CadPluginSetting.KindOf(property.PropertyType);
                MethodInfo get = property.GetGetMethod();
                MethodInfo set = property.GetSetMethod();

                if (kind == null || get == null || set == null || property.GetIndexParameters().Length > 0)
                {
                    problems.Add(
                        "The setting "
                            + attribute.Label
                            + " ("
                            + where
                            + "."
                            + property.Name
                            + ") is left out: a setting is a property with a public get and set, of type double, int, bool, string or an enumeration."
                    );
                    continue;
                }

                if (!settingNames.Add(property.Name))
                {
                    problems.Add(
                        "The setting "
                            + attribute.Label
                            + " ("
                            + where
                            + "."
                            + property.Name
                            + ") is left out: the plugin has a setting named "
                            + property.Name
                            + " already."
                    );
                    continue;
                }

                try
                {
                    settings.Add(new CadPluginSetting(property, get.IsStatic ? null : instance, attribute, kind.Value));
                }
                catch (Exception exception)
                {
                    settingNames.Remove(property.Name);
                    problems.Add(
                        "The setting "
                            + attribute.Label
                            + " ("
                            + where
                            + "."
                            + property.Name
                            + ") is left out: its value could not be read ("
                            + Unwrap(exception).Message
                            + ")."
                    );
                }
            }
        }

        // The commands and the entry point a library the app carries finds in a class (CadCommandReader).
        private void ReadForeign(Type type, List<PendingCommand> found, HashSet<string> names, List<string> problems)
        {
            foreach (CadCommandReader reader in CadCommandReader.All)
            {
                var commands = new List<CadReadCommand>();
                ICadPluginApplication application = reader.Read(type, commands, problems);

                if (application != null)
                {
                    _applications.Add(application);
                }

                foreach (CadReadCommand command in commands)
                {
                    string name = (command.Name ?? string.Empty).Trim().ToUpperInvariant();
                    string at = type.FullName + "." + command.Method.Name;

                    if (command.Function != null)
                    {
                        _functions.Add(command.Function);
                    }
                    else if (name.Length == 0 || HasWhiteSpace(name))
                    {
                        problems.Add(
                            "The command " + name + " (" + at + ") is left out: a command's name is one word."
                        );
                    }
                    // Of two of one name in two groups both are reached, each as GROUP.NAME; typed bare the later runs.
                    else if (!names.Add(name) && !found.TrueForAll(p => p.StandsBeside(name, command.Group)))
                    {
                        problems.Add(
                            "The command "
                                + name
                                + " ("
                                + at
                                + ") is left out: the plugin has a command of that name already."
                        );
                    }
                    else
                    {
                        found.Add(
                            new PendingCommand(name, null, null, command.UsesSelection, command.Body)
                            {
                                IsTransparent = command.IsTransparent,
                                Reader = command,
                            }
                        );
                    }
                }
            }
        }

        /// <summary>Why a method marked as a command cannot be one, or null where it can.</summary>
        private static string Unusable(MethodInfo method, CadCommandAttribute attribute)
        {
            string name = attribute.Name.Trim();

            if (name.Length == 0 || HasWhiteSpace(name))
            {
                return "a command's name is one word.";
            }

            if (!method.IsPublic)
            {
                return "it is not public.";
            }

            ParameterInfo[] parameters = method.GetParameters();
            bool takesContext = parameters.Length == 1 && parameters[0].ParameterType == typeof(CadCommandContext);

            if (method.ContainsGenericParameters)
            {
                return "it is generic.";
            }

            if (takesContext && method.ReturnType == typeof(void))
            {
                return "it returns void; write it as an iterator, returning IEnumerable<CadPrompt>, that yields each prompt and reads the answer from the context's Input, as the presenter's own commands do.";
            }

            if (!takesContext || method.ReturnType != typeof(IEnumerable<CadPrompt>))
            {
                return "a command takes one CadCommandContext and returns IEnumerable<CadPrompt>.";
            }

            return null;
        }

        private static bool HasWhiteSpace(string text)
        {
            foreach (char c in text)
            {
                if (char.IsWhiteSpace(c))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Compares two plugin API versions, normalising missing Build and Revision components (-1) to 0 so 1.5 equals 1.5.0 and 1.5.0.0.</summary>
        internal static int CompareApiVersion(Version a, Version b) =>
            NormalizeVersion(a).CompareTo(NormalizeVersion(b));

        private static Version NormalizeVersion(Version version) =>
            new Version(
                version.Major,
                version.Minor,
                version.Build < 0 ? 0 : version.Build,
                version.Revision < 0 ? 0 : version.Revision
            );

        private static Exception Unwrap(Exception exception) =>
            exception is TargetInvocationException invocation && invocation.InnerException != null
                ? invocation.InnerException
                : exception;

        /// <summary>The public types of an assembly, in ordinal order of their full names; those that cannot be read said in the problems.</summary>
        private static List<Type> TypesOf(Assembly assembly, List<string> problems)
        {
            Type[] types;

            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException exception)
            {
                types = exception.Types;
                Exception first =
                    exception.LoaderExceptions != null && exception.LoaderExceptions.Length > 0
                        ? exception.LoaderExceptions[0]
                        : exception;
                problems.Add("Some classes of " + assembly.GetName().Name + " could not be read: " + first?.Message);
            }

            var found = new List<Type>();

            foreach (Type type in types)
            {
                if (type != null && type.IsClass)
                {
                    found.Add(type);
                }
            }

            found.Sort((a, b) => string.CompareOrdinal(a.FullName, b.FullName));
            return found;
        }

        private static string VersionOf(Assembly assembly)
        {
            var informational = (AssemblyInformationalVersionAttribute)
                Attribute.GetCustomAttribute(assembly, typeof(AssemblyInformationalVersionAttribute));

            if (informational != null && !string.IsNullOrEmpty(informational.InformationalVersion))
            {
                // The build's source revision, which the SDK adds after a '+', says nothing to a user.
                string text = informational.InformationalVersion;
                int plus = text.IndexOf('+');
                return plus > 0 ? text.Substring(0, plus) : text;
            }

            // 0.0.0.0 is what an assembly that states no version has, as a plugin given as source with no [AssemblyVersion].
            Version version = assembly.GetName().Version;
            return version == null || version == new Version(0, 0, 0, 0) ? string.Empty : version.ToString();
        }

        /// <summary>Runs one command of the plugin: one undo step, a failure taken back with the plugin's name.</summary>
        internal IEnumerable<CadPrompt> Run(CadPluginCommand command, CadCommandContext context)
        {
            if (!IsEnabled)
            {
                throw new CadPluginException(
                    Name,
                    "The plugin " + Name + " was unloaded while " + command.Name + " ran."
                );
            }

            // Opened first, so that an edit made through the document's own methods joins the step and a failure takes it back.
            context.OpenUndoStep();
            IEnumerable<CadPrompt> prompts;

            try
            {
                prompts = command.Body(context);
            }
            catch (Exception exception)
            {
                throw Failed(command, exception);
            }

            if (prompts == null)
            {
                yield break;
            }

            IEnumerator<CadPrompt> body;

            try
            {
                body = prompts.GetEnumerator();
            }
            catch (Exception exception)
            {
                throw Failed(command, exception);
            }

            if (body == null)
            {
                yield break;
            }

            try
            {
                while (true)
                {
                    if (!IsEnabled)
                    {
                        throw new CadPluginException(
                            Name,
                            "The plugin " + Name + " was unloaded while " + command.Name + " ran."
                        );
                    }

                    bool more;
                    CadPrompt next;

                    try
                    {
                        more = body.MoveNext();
                        next = more ? body.Current : null;
                    }
                    catch (Exception exception)
                    {
                        throw Failed(command, exception);
                    }

                    if (!more)
                    {
                        yield break;
                    }

                    yield return next;
                }
            }
            finally
            {
                try
                {
                    body.Dispose();
                }
                catch (Exception exception)
                {
                    throw Failed(command, exception);
                }
            }
        }

        private CadPluginException Failed(CadPluginCommand command, Exception exception) =>
            new CadPluginException(
                Name,
                string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} of the plugin {1} failed: {2}",
                    command.Name,
                    Name,
                    exception.Message
                ),
                exception
            );

        private sealed class Registration
        {
            internal Registration(CadCommandRegistry registry)
            {
                Registry = registry;
            }

            internal CadCommandRegistry Registry { get; }

            internal List<CadCommand> Commands { get; } = new List<CadCommand>();

            internal Dictionary<string, string> Aliases { get; } =
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        private sealed class PendingCommand
        {
            internal PendingCommand(
                string name,
                string alias,
                string description,
                bool usesSelection,
                Func<CadCommandContext, IEnumerable<CadPrompt>> body
            )
            {
                Name = name;
                Alias = alias;
                Description = description;
                UsesSelection = usesSelection;
                Body = body;
            }

            internal string Name { get; }

            internal string Alias { get; }

            internal string Description { get; }

            internal bool UsesSelection { get; }

            internal Func<CadCommandContext, IEnumerable<CadPrompt>> Body { get; }

            internal bool IsTransparent { get; set; }

            // What a reader found it with; null for a [CadCommand].
            internal CadReadCommand Reader { get; set; }

            // Whether a command of this name may stand beside this one: each in a group of its own.
            internal bool StandsBeside(string name, string group) =>
                !string.Equals(Name, name, StringComparison.OrdinalIgnoreCase)
                || (
                    Reader?.Group != null
                    && group != null
                    && !string.Equals(Reader.Group, group, StringComparison.OrdinalIgnoreCase)
                );
        }
    }

    /// <summary>One command of a plugin: its name, alias and description as its attribute gives them, and the command the registry runs.</summary>
    public sealed class CadPluginCommand
    {
        internal CadPluginCommand(
            CadPlugin plugin,
            string name,
            string alias,
            string description,
            bool usesSelection,
            Func<CadCommandContext, IEnumerable<CadPrompt>> body
        )
        {
            Plugin = plugin;
            Name = name;
            Alias = alias;
            Description = description;
            Body = body;
            Command = new CadCommand(name, c => plugin.Run(this, c), usesSelection) { AsksForCode = true };
        }

        /// <summary>Gets the plugin.</summary>
        public CadPlugin Plugin { get; }

        /// <summary>Gets the name, in capitals: NUMCIRCLES.</summary>
        public string Name { get; }

        /// <summary>Gets the alias, in capitals, as NC; null for none.</summary>
        public string Alias { get; }

        /// <summary>Gets what the command does; null where the plugin does not say.</summary>
        public string Description { get; }

        /// <summary>Gets the command a registry runs: the plugin's method, one undo step a run.</summary>
        public CadCommand Command { get; }

        internal Func<CadCommandContext, IEnumerable<CadPrompt>> Body { get; }

        /// <inheritdoc/>
        public override string ToString() => Name;
    }

    /// <summary>A plugin refused, or one of its commands failed: the message names the plugin, and the exception it threw is the inner one.</summary>
    public sealed class CadPluginException : Exception
    {
        /// <summary>Makes the exception.</summary>
        /// <param name="pluginName">The plugin's name.</param>
        /// <param name="message">What happened, the plugin named.</param>
        /// <param name="innerException">The exception the plugin threw; null for none.</param>
        public CadPluginException(string pluginName, string message, Exception innerException = null)
            : base(message, innerException)
        {
            PluginName = pluginName;
        }

        /// <summary>Gets the plugin's name.</summary>
        public string PluginName { get; }
    }
}
