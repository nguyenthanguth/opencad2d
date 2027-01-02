using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using GeometryHelper;
using OpenCAD2D.Plugins;
#if NET8_0_OR_GREATER
using System.Runtime.Loader;
#endif

namespace OpenCAD2D.Wpf.Plugins
{
    /// <summary>
    /// The loader of plugins for the runtime the presenter runs on, given to <see cref="CadPluginManager"/>. On .NET 8 each
    /// plugin is loaded into a collectible <c>AssemblyLoadContext</c> of its own, which unloading frees, so that a new build
    /// is taken without a restart and two plugins' dependencies do not clash (D19 of the plan). On .NET Framework, hosted in
    /// Tekla, every plugin is loaded into the one AppDomain with <c>Assembly.LoadFrom</c>, and nothing is unloaded: unloading
    /// only switches a plugin off.
    /// </summary>
    /// <remarks>
    /// Either way the presenter's own assemblies (GeometryHelper, OpenCAD2D, ...) are never loaded from a
    /// plugin's folder: a plugin is given the presenter's, so that the <see cref="CadCommandContext"/> it is handed is of the
    /// type it was built against. A dependency a plugin asks for is taken from its folder of copies, copied there first from
    /// the folder of a bare .dll where it is missing, and then from the NuGet packages its .csproj names, loaded in place
    /// from the packages folder. So two plugins may run two versions of one package, Foo 1.0 and Foo 2.0 each in its own
    /// load context, but not of a library the app carries itself (the framework, SkiaSharp, Roslyn's and NuGet's own): the
    /// app's copy is compiled against and runs, and a package asking a higher version gets a line of the load log. A native
    /// file of a package is loaded by its full path; it stays loaded until the app exits.
    /// </remarks>
    public sealed class CadPluginAssemblyLoader : CadPluginLoader
    {
        /// <summary>The presenter's own assemblies, by simple name, never loaded from a plugin's folder.</summary>
        private static readonly string[] Own =
        {
            typeof(GeometryHelperLog).Assembly.GetName().Name,
            typeof(CadPlugin).Assembly.GetName().Name,
            typeof(CadPluginAssemblyLoader).Assembly.GetName().Name,
            // Not referenced here: the app carries it, and a tool built against it is given the app's.
            "OpenCAD2D.Mgd",
        };

#if NET8_0_OR_GREATER
        private readonly CadPluginCompiler _compiler;

        /// <summary>The packages of the plugins compiled and not yet loaded, by plugin name: what <see cref="Compile(string, string)"/> found for <see cref="Load"/>.</summary>
        private readonly Dictionary<string, CadPackageSet> _packages = new Dictionary<string, CadPackageSet>(
            StringComparer.OrdinalIgnoreCase
        );

        /// <summary>
        /// The load contexts of the plugins loaded and not unloaded. A collectible context is held by the runtime only weakly,
        /// and its finalizer starts the unloading: where nothing holds it, a collection puts it in the state of unloading while
        /// its plugin is in use, and a library the plugin first asks for after that is refused (<c>AssemblyLoadContext is
        /// unloading</c>).
        /// </summary>
        private readonly List<AssemblyLoadContext> _contexts = new List<AssemblyLoadContext>();
#endif

        /// <summary>Initializes the loader of the app: on .NET 8 plugins given as C# source are cached in <c>%LocalAppData%\OpenCAD2D\PluginCache</c>.</summary>
        public CadPluginAssemblyLoader()
            : this(null) { }

        /// <summary>Initializes a loader that caches the builds of plugins given as C# source in a folder of its own (on .NET 8; .NET Framework compiles none).</summary>
        /// <param name="cacheFolder">The cache folder; null for the app's, <c>%LocalAppData%\OpenCAD2D\PluginCache</c>.</param>
        public CadPluginAssemblyLoader(string cacheFolder)
        {
#if NET8_0_OR_GREATER
            _compiler = new CadPluginCompiler(cacheFolder ?? CadPluginCompiler.DefaultCacheFolder);
#endif
        }

#if NET8_0_OR_GREATER
        /// <summary>Initializes a loader whose NuGet packages come from a restorer of its own, which the tests point at a folder of .nupkg and a temporary folder.</summary>
        internal CadPluginAssemblyLoader(string cacheFolder, CadPackageRestorer restorer)
        {
            _compiler = new CadPluginCompiler(cacheFolder, restorer);
        }

        /// <summary>
        /// Gets or sets what is asked before the NuGet packages of a plugin are downloaded: given the plugin's name and its
        /// packages (the direct ones first, then the rest, each in ordinal order, those already in the cache marked), it says
        /// whether to download them from nuget.org. The window asks with a dialog; a command with FILEDIA 0 asks on the command line
        /// before the compile and does not call it. Null, as it is until set, downloads none and refuses a plugin whose
        /// packages are not all in the cache with <c>Stairs was not loaded: its packages were not downloaded.</c>; it is not
        /// asked where every package is in the cache already.
        /// </summary>
        public Func<string, IReadOnlyList<CadPackage>, bool> ConfirmDownload
        {
            get => _compiler.ConfirmDownload;
            set => _compiler.ConfirmDownload = value;
        }

        /// <summary>
        /// Gets the path of the .csproj being compiled while <see cref="Compile(string, string)"/> runs, which
        /// <see cref="ConfirmDownload"/> is asked in the middle of, so that the question can name the plugin's file; null at any
        /// other time.
        /// </summary>
        public string CompilingProject { get; private set; }

        /// <summary>Gets true: a plugin's load context is freed when it is unloaded.</summary>
        public override bool CanUnload => true;

        /// <summary>Gets true: on .NET 8 plugins given as C# source are compiled.</summary>
        public override bool CanCompile => true;

        /// <summary>
        /// The lines the command line writes before it asks whether to download: <c>Stairs needs these packages from
        /// nuget.org:</c>, then a line <c>  Newtonsoft.Json 13.0.3</c> for each package not in the cache, with
        /// <c> (needed by another)</c> after one the .csproj does not name.
        /// </summary>
        private static List<string> PackageLines(string tool, IReadOnlyList<CadPackage> packages)
        {
            var lines = new List<string>
            {
                CadTexts.Format("ui.plugin-assembly-loader.needs-these-packages-from-nuget-org", tool),
            };

            foreach (CadPackage package in packages)
            {
                if (!package.IsCached)
                {
                    lines.Add(
                        package.IsDirect
                            ? "  " + package
                            : CadTexts.Join(
                                "  ",
                                CadTexts.Format("ui.plugin-assembly-loader.needed-by-another", package)
                            )
                    );
                }
            }

            return lines;
        }

        /// <inheritdoc/>
        public override CadPluginBuild Compile(string name, string projectPath)
        {
            CadPluginBuild build;
            CadPackageSet packages;
            CompilingProject = projectPath;
            Func<string, IReadOnlyList<CadPackage>, bool> asked = _compiler.ConfirmDownload;

            // The command line asks outside the compile: a yes was given already, or the load stops for it to be asked.
            if (Download == CadDownloadMode.Yes)
            {
                _compiler.ConfirmDownload = (tool, list) => true;
            }
            else if (Download == CadDownloadMode.Defer)
            {
                _compiler.ConfirmDownload = (tool, list) =>
                    throw new CadPluginDownloadPending(PackageLines(tool, list));
            }

            try
            {
                build = _compiler.Compile(name, projectPath, out packages);
            }
            finally
            {
                CompilingProject = null;
                _compiler.ConfirmDownload = asked;
            }

            lock (_packages)
            {
                _packages[name] = packages;
            }

            return build;
        }

        /// <inheritdoc/>
        public override IReadOnlyList<Assembly> Load(string name, IReadOnlyList<string> files, string probeFolder)
        {
            if (files == null)
            {
                throw new ArgumentNullException(nameof(files));
            }

            var loaded = new List<Assembly>();

            if (files.Count == 0)
            {
                return loaded;
            }

            CadPackageSet packages;

            lock (_packages)
            {
                if (_packages.TryGetValue(name, out packages))
                {
                    _packages.Remove(name);
                }
            }

            var context = new PluginContext(
                name,
                Path.GetDirectoryName(files[0]),
                probeFolder,
                packages ?? CadPackageSet.None
            );

            lock (_contexts)
            {
                _contexts.Add(context);
            }

            try
            {
                foreach (string file in files)
                {
                    if (!PluginContext.IsShared(AssemblyName.GetAssemblyName(file)))
                    {
                        string windows = LocateForWindows(
                            Path.GetDirectoryName(file),
                            null,
                            Path.GetFileNameWithoutExtension(file)
                        );
                        loaded.Add(context.LoadFromAssemblyPath(windows ?? file));
                    }
                }
            }
            catch
            {
                Release(context);
                context.Unload();
                throw;
            }

            if (loaded.Count == 0)
            {
                Release(context);
                context.Unload();
            }

            return loaded;
        }

        /// <inheritdoc/>
        public override void Unload(IReadOnlyList<Assembly> assemblies)
        {
            if (assemblies == null || assemblies.Count == 0)
            {
                return;
            }

            if (AssemblyLoadContext.GetLoadContext(assemblies[0]) is PluginContext context)
            {
                Release(context);
                context.IsUnloaded = true;
                context.Unload();

                // Also those of plugins unloaded before, which a lookup made before they were collected took in again.
                WpfAssemblyNames.Forget(assembly =>
                    assembly.IsCollectible
                    && AssemblyLoadContext.GetLoadContext(assembly) is PluginContext { IsUnloaded: true }
                );
            }
        }

        private void Release(AssemblyLoadContext context)
        {
            lock (_contexts)
            {
                _contexts.Remove(context);
            }
        }

        /// <summary>
        /// The version of the app's own copy of an assembly the plugin is given instead of its own (the framework, the app's
        /// libraries); null where the name is not shared.
        /// </summary>
        internal static Version SharedVersion(AssemblyName name) => SharedAssembly(name)?.GetName().Version;

        /// <summary>The app's own copy of an assembly the plugin is given instead of its own, which the source is compiled against; null where the name is not shared.</summary>
        internal static Assembly SharedAssembly(AssemblyName name)
        {
            if (!PluginContext.IsShared(name))
            {
                return null;
            }

            foreach (Assembly assembly in AssemblyLoadContext.Default.Assemblies)
            {
                if (string.Equals(assembly.GetName().Name, name.Name, StringComparison.OrdinalIgnoreCase))
                {
                    return assembly;
                }
            }

            return AssemblyLoadContext.Default.LoadFromAssemblyName(new AssemblyName(name.Name));
        }

        /// <summary>The collectible load context of one plugin.</summary>
        private sealed class PluginContext : AssemblyLoadContext
        {
            private readonly string _folder;
            private readonly string _probeFolder;
            private readonly Dictionary<string, string> _managed = new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase
            );
            private readonly Dictionary<string, string> _native = new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase
            );

            internal PluginContext(string name, string folder, string probeFolder, CadPackageSet packages)
                // not translated: the name of a load context
                : base("OpenCAD2D plugin " + name, true)
            {
                _folder = folder;
                _probeFolder = probeFolder;

                // The first package to give a name is the one that does: the packages are in a fixed order.
                foreach (KeyValuePair<CadPackageEntry, string> asset in packages.RuntimePaths)
                {
                    string simple = Path.GetFileNameWithoutExtension(asset.Value);

                    if (!_managed.ContainsKey(simple))
                    {
                        _managed.Add(simple, asset.Value);
                    }
                }

                foreach (string path in packages.NativePaths)
                {
                    string file = Path.GetFileName(path);

                    if (!_native.ContainsKey(file))
                    {
                        _native.Add(file, path);
                    }
                }
            }

            /// <summary>Whether the presenter has an assembly of the name, or can load one: then the plugin is given the presenter's.</summary>
            internal bool IsUnloaded { get; set; }

            internal static bool IsShared(AssemblyName name)
            {
                if (Array.Exists(Own, n => string.Equals(n, name.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }

                foreach (Assembly assembly in Default.Assemblies)
                {
                    if (string.Equals(assembly.GetName().Name, name.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }

                try
                {
                    Default.LoadFromAssemblyName(new AssemblyName(name.Name));
                    return true;
                }
                catch (Exception exception)
                    when (exception is FileNotFoundException
                        || exception is FileLoadException
                        || exception is BadImageFormatException
                    )
                {
                    return false;
                }
            }

            protected override Assembly Load(AssemblyName assemblyName)
            {
                // Null hands the name to the default context: the presenter's own assembly.
                if (IsShared(assemblyName))
                {
                    return null;
                }

                // The plugin's own folder first, then the package folders in the cache, from where they are loaded in place. A
                // build for Windows under runtimes comes before the file beside the plugin, which is then a stub.
                string path = LocateForWindows(_folder, _probeFolder, assemblyName.Name)
                    ?? Locate(_folder, _probeFolder, assemblyName.Name);

                if (path == null)
                {
                    _managed.TryGetValue(assemblyName.Name, out path);
                }

                return path != null ? LoadFromAssemblyPath(path) : null;
            }

            /// <summary>A native file of a package, loaded by its full path in the packages folder; the default search finds any other.</summary>
            protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
            {
                string file = Path.GetFileName(unmanagedDllName);

                if (
                    _native.TryGetValue(file, out string path)
                    || (
                        !file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                        && _native.TryGetValue(file + ".dll", out path)
                    )
                )
                {
                    return LoadUnmanagedDllFromPath(path);
                }

                path = LocateNative(_folder, _probeFolder, file);
                return path != null ? LoadUnmanagedDllFromPath(path) : IntPtr.Zero;
            }
        }

        /// <summary>The folders under a plugin's <c>runtimes</c> a build of a library for this computer lies in, the nearest first.</summary>
        private static readonly string[] Runtimes = { "win-x64", "win" };

        /// <summary>The targets a library under <c>runtimes</c> is built for that this app runs, the nearest first.</summary>
        private static readonly string[] Targets = Enumerable
            .Range(5, Environment.Version.Major - 4)
            .Reverse()
            .SelectMany(v => new[] { "net" + v + ".0-windows", "net" + v + ".0" })
            .Concat(new[] { "netcoreapp3.1", "netstandard2.1", "netstandard2.0" })
            .ToArray();

        internal override string RunsInstead(string file)
        {
            string folder = Path.GetDirectoryName(file);
            string below = ForWindows(folder, Path.GetFileNameWithoutExtension(file));
            return below == null ? null : Path.Combine(folder, below);
        }

        /// <summary>A library for Windows under <c>runtimes\win*\lib</c>, of the nearest target this app runs; null where there is none.</summary>
        private static string LocateForWindows(string folder, string probeFolder, string name)
        {
            foreach (string root in new[] { folder, probeFolder })
            {
                string below = root == null ? null : ForWindows(root, name);

                if (below != null)
                {
                    return InCopies(folder, root, below);
                }
            }

            return null;
        }

        // The path below a folder of the build for Windows of a library; null where there is none.
        private static string ForWindows(string root, string name)
        {
            foreach (string runtime in Runtimes)
            {
                string lib = Path.Combine(root, "runtimes", runtime, "lib");

                if (!Directory.Exists(lib))
                {
                    continue;
                }

                foreach (string target in Targets)
                {
                    string below = Path.Combine("runtimes", runtime, "lib", target, name + ".dll");

                    if (File.Exists(Path.Combine(root, below)))
                    {
                        return below;
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// A native file beside a plugin or under its <c>runtimes\win*\native</c>, copied into the folder of copies where it
        /// lies beside a bare .dll alone; null where there is none.
        /// </summary>
        private static string LocateNative(string folder, string probeFolder, string file)
        {
            string[] names = file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                ? new[] { file }
                : new[] { file + ".dll", file };

            foreach (string root in new[] { folder, probeFolder })
            {
                if (root == null)
                {
                    continue;
                }

                foreach (string name in names)
                {
                    foreach (string runtime in Runtimes)
                    {
                        string below = Path.Combine("runtimes", runtime, "native", name);

                        if (File.Exists(Path.Combine(root, below)))
                        {
                            return InCopies(folder, root, below);
                        }
                    }

                    if (File.Exists(Path.Combine(root, name)))
                    {
                        return InCopies(folder, root, name);
                    }
                }
            }

            return null;
        }

        // The file in the folder of copies, copied there first from where it lies, so that the original is not held.
        private static string InCopies(string folder, string root, string below)
        {
            string path = Path.Combine(folder, below);

            if (!File.Exists(path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.Copy(Path.Combine(root, below), path);
            }

            return path;
        }
#else
        private static readonly object Gate = new object();

        /// <summary>The folders of copies of the plugins loaded, the latest first, each with the folder its dependencies are copied from.</summary>
        private static readonly List<KeyValuePair<string, string>> Folders = new List<KeyValuePair<string, string>>();

        private static bool _resolving;

        /// <summary>Gets false: .NET Framework cannot unload an assembly, so unloading only switches a plugin off.</summary>
        public override bool CanUnload => false;

        /// <inheritdoc/>
        public override IReadOnlyList<Assembly> Load(string name, IReadOnlyList<string> files, string probeFolder)
        {
            if (files == null)
            {
                throw new ArgumentNullException(nameof(files));
            }

            var loaded = new List<Assembly>();

            if (files.Count == 0)
            {
                return loaded;
            }

            lock (Gate)
            {
                if (!_resolving)
                {
                    AppDomain.CurrentDomain.AssemblyResolve += Resolve;
                    _resolving = true;
                }

                Folders.Insert(0, new KeyValuePair<string, string>(Path.GetDirectoryName(files[0]), probeFolder));
            }

            foreach (string file in files)
            {
                if (Shared(AssemblyName.GetAssemblyName(file).Name) == null)
                {
                    loaded.Add(Assembly.LoadFrom(file));
                }
            }

            return loaded;
        }

        /// <summary>Does nothing: an assembly loaded into an AppDomain stays until the process ends.</summary>
        /// <param name="assemblies">The assemblies.</param>
        public override void Unload(IReadOnlyList<Assembly> assemblies) { }

        /// <summary>The presenter's own assembly of a simple name, loaded from outside the plugins' copies; null where there is none.</summary>
        private static Assembly Shared(string name)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (
                    !string.Equals(assembly.GetName().Name, name, StringComparison.OrdinalIgnoreCase)
                    || assembly.IsDynamic
                )
                {
                    continue;
                }

                bool own = Array.Exists(Own, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));

                if (own || !InCopies(assembly.Location))
                {
                    return assembly;
                }
            }

            return null;
        }

        private static bool InCopies(string location)
        {
            lock (Gate)
            {
                foreach (KeyValuePair<string, string> folder in Folders)
                {
                    string prefix =
                        folder.Key.EndsWith("\\", StringComparison.Ordinal)
                        || folder.Key.EndsWith("/", StringComparison.Ordinal)
                            ? folder.Key
                            : folder.Key + Path.DirectorySeparatorChar;

                    if (
                        !string.IsNullOrEmpty(location)
                        && location.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            var name = new AssemblyName(args.Name);
            Assembly shared = Shared(name.Name);

            if (shared != null)
            {
                return shared;
            }

            // The folder of the plugin that asks first, then every plugin's, the latest loaded first.
            string askingLocation =
                args.RequestingAssembly != null && !args.RequestingAssembly.IsDynamic
                    ? args.RequestingAssembly.Location
                    : null;
            string asking = !string.IsNullOrEmpty(askingLocation) ? Path.GetDirectoryName(askingLocation) : null;
            var folders = new List<KeyValuePair<string, string>>();

            lock (Gate)
            {
                folders.AddRange(
                    Folders.FindAll(f => string.Equals(f.Key, asking, StringComparison.OrdinalIgnoreCase))
                );
                folders.AddRange(
                    Folders.FindAll(f => !string.Equals(f.Key, asking, StringComparison.OrdinalIgnoreCase))
                );
            }

            foreach (KeyValuePair<string, string> folder in folders)
            {
                string path = Locate(folder.Key, folder.Value, name.Name);

                if (path != null)
                {
                    return Assembly.LoadFrom(path);
                }
            }

            return null;
        }
#endif

        /// <summary>The path of a dependency in a plugin's folder of copies, copied there from the probe folder where missing; null where neither has it.</summary>
        private static string Locate(string folder, string probeFolder, string name)
        {
            string path = Path.Combine(folder, name + ".dll");

            if (File.Exists(path))
            {
                return path;
            }

            string original = probeFolder == null ? null : Path.Combine(probeFolder, name + ".dll");

            if (original == null || !File.Exists(original))
            {
                return null;
            }

            File.Copy(original, path, true);
            return path;
        }
    }
}
