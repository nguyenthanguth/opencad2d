using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using OpenCAD2D.Remote;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The venvs of the Python tools: one for each tool, <c>envs\&lt;name&gt;-&lt;8 hex&gt;</c> (the hex is the start of the SHA-256 of
    /// the tool folder's full path, so two tools of one name in two places have two), made from the Python of the app's settings,
    /// holding the packages of the tool's <c>requirements.txt</c> and never the user's own Python environment. So two tools may
    /// pin two versions of one package, and both run.
    /// </summary>
    /// <remarks>
    /// A venv is made with no pip of its own (0.07 s and 0.5 MB, against 4 s and 12 MB), and the Python's pip installs into it
    /// with <c>--python</c>. <c>opencad2d</c> is not installed in a venv: a <c>.pth</c> file puts the app's own copy of the package
    /// and a shared base on the path, after the venv's own packages. The base, <c>base\cp3XY</c>, holds pythonnet, clr_loader,
    /// cffi and pycparser, installed once for a Python version from the wheels the app ships (no network, no question: they are
    /// the app's own). The tool's packages come after a yes: pip's dry run lists what would be installed (wheels only, so that no package's build code runs before the question: a package with only a source archive is not taken, and a link or a path in <c>requirements.txt</c> is refused), the
    /// <see cref="Confirm"/> hook is asked with the list, and only on a yes is anything installed: exactly the list, each package as <c>name==version</c> with no dependency chosen again, so that a newer release made while the question was open is not taken. A key (the tool's
    /// <c>requirements.txt</c>, the Python's path and version) is kept in the venv; when it changes, a new venv is built beside the
    /// old and swapped in once it works, so a failed install leaves the old venv as it was. Nothing here touches
    /// <c>%LocalAppData%\OpenCAD2D</c> except through the folders given to the constructor.
    /// </remarks>
    internal sealed class PythonEnvironments
    {
        private const string KeyFile = "opencad2d-tool.json";
        private const string PathFile = "opencad2d-tool.pth";
        private const string RequirementsFile = "opencad2d-requirements.txt";
        private const string ReportFile = "opencad2d-report.json";
        private const int PipMilliseconds = 600000;
        private const int PipLines = 5;
        private static readonly string[] BasePackages = { "pythonnet", "clr_loader", "cffi", "pycparser" };

        // A tool's packages are wheels and nothing is built: pip's dry run for the question downloads, and a source archive it
        // downloads is built to learn its metadata, which runs the package's own code before anyone has said yes.
        private static readonly string[] OnlyWheels = { "--only-binary", ":all:" };

        // Every Python the app starts to run pip or venv is isolated: -I leaves the folder it was started from and the PYTHON*
        // variables out (a planted pip.py or sitecustomize.py is never imported). -I implies -E, which drops PYTHONUTF8, so
        // -X utf8 says it again: without it a path with a letter outside the ANSI page ("Thắng") fails in pip.
        private static readonly string[] Isolated = { "-I", "-X", "utf8" };

        private readonly string _environments;
        private readonly string _base;
        private readonly string _appPython;

        /// <summary>What is said where a tool asked for the app's own package, which its venv has without an install.</summary>
        internal static readonly string OwnPackageNote = CadTexts.Get(
            "ui.python-environments.opencad2d-was-not-installed-from-the"
        );
        private readonly string _wheels;
        private readonly string[] _pipOptions;
        private readonly object _lock = new object();

        /// <summary>Makes the venvs of the folders given. Tests pass temporary folders and a wheelhouse of their own.</summary>
        /// <param name="environments">The folder of the venvs, <c>%LocalAppData%\OpenCAD2D\python\envs</c> for the app.</param>
        /// <param name="baseFolder">The folder of the shared bases, one folder <c>cp3XY</c> for each Python version.</param>
        /// <param name="appPython">The folder that holds the app's copy of the package <c>opencad2d</c>.</param>
        /// <param name="wheels">The folder of the wheels the base is installed from (pythonnet, clr_loader, cffi for each supported Python, pycparser).</param>
        /// <param name="pipOptions">Options added to every pip run that installs a tool's packages, such as <c>--no-index</c> and <c>--find-links</c> of a local wheelhouse; none for pip's own index.</param>
        /// <exception cref="ArgumentNullException">Thrown when a folder is null.</exception>
        public PythonEnvironments(
            string environments,
            string baseFolder,
            string appPython,
            string wheels,
            IEnumerable<string> pipOptions = null
        )
        {
            _environments = Path.GetFullPath(environments ?? throw new ArgumentNullException(nameof(environments)));
            _base = Path.GetFullPath(baseFolder ?? throw new ArgumentNullException(nameof(baseFolder)));
            _appPython = Path.GetFullPath(appPython ?? throw new ArgumentNullException(nameof(appPython)));
            _wheels = Path.GetFullPath(wheels ?? throw new ArgumentNullException(nameof(wheels)));
            _pipOptions = pipOptions?.ToArray() ?? new string[0];
        }

        /// <summary>Gets or sets what is asked before a tool's packages are installed: given the tool's name and the packages pip would install (the ones the tool names first, then the rest, each in ordinal order), whether to install them. Null means no one can be asked, and nothing is installed.</summary>
        public Func<string, IReadOnlyList<PythonPackage>, bool> Confirm { get; set; }

        /// <summary>Makes the venvs of the app: <c>%LocalAppData%\OpenCAD2D\python\envs</c> and <c>base</c>, the package and the wheels beside the app's exe in <c>python</c> and <c>python\wheels</c>.</summary>
        /// <param name="appFolder">The folder of the app's exe.</param>
        /// <returns>The venvs.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the folder is null.</exception>
        public static PythonEnvironments ForApp(string appFolder)
        {
            if (appFolder == null)
            {
                throw new ArgumentNullException(nameof(appFolder));
            }

            string python = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "OpenCAD2D",
                "python"
            );
            return new PythonEnvironments(
                Path.Combine(python, "envs"),
                Path.Combine(python, "base"),
                Path.Combine(appFolder, "python"),
                Path.Combine(appFolder, "python", "wheels")
            );
        }

        /// <summary>
        /// Gets the folder of the stand-in tool of the default venv, <c>_default</c> beside the venvs, with an empty
        /// <c>requirements.txt</c> (made now where it is not there): the venv a lone script runs in (PYRUN), which holds nothing
        /// but the package <c>opencad2d</c> and its base, is <see cref="FolderOf"/> this folder and is made by
        /// <see cref="Prepare"/> as any tool's is.
        /// </summary>
        /// <returns>The folder's full path.</returns>
        /// <exception cref="IOException">Thrown when the folder cannot be made.</exception>
        public string DefaultTool()
        {
            string folder = Path.Combine(Path.GetDirectoryName(_environments) ?? _environments, "_default");
            Directory.CreateDirectory(folder);
            string requirements = Path.Combine(folder, "requirements.txt");

            if (!File.Exists(requirements))
            {
                File.WriteAllBytes(requirements, new byte[0]);
            }

            return folder;
        }

        /// <summary>Gets the folder of a tool's venv: <c>&lt;envs&gt;\Stairs-1a2b3c4d</c>, made or not.</summary>
        /// <param name="toolFolder">The tool's folder.</param>
        /// <returns>The venv's full path.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the folder is null.</exception>
        public string FolderOf(string toolFolder)
        {
            if (toolFolder == null)
            {
                throw new ArgumentNullException(nameof(toolFolder));
            }

            string full = PythonToolFolder.NormalizeFolder(toolFolder);
            byte[] hash;

            using (SHA256 sha = SHA256.Create())
            {
                hash = sha.ComputeHash(Encoding.UTF8.GetBytes(full.ToLowerInvariant()));
            }

            return Path.Combine(_environments, Path.GetFileName(full) + "-" + Hex(hash).Substring(0, 8));
        }

        /// <summary>
        /// Makes a tool's venv ready: nothing is done where the venv holds the key of the tool's <c>requirements.txt</c> and the
        /// Python already; otherwise a venv is built, the packages are listed by pip's dry run, <see cref="Confirm"/> is asked, and
        /// on a yes they are installed and the venv put in place. It takes as long as pip does: call it off the window's thread.
        /// </summary>
        /// <param name="toolFolder">The tool's folder, with its <c>requirements.txt</c>.</param>
        /// <param name="python">The Python the venv is made from.</param>
        /// <param name="beforeSwap">Called when a venv that exists is about to be replaced, to stop the tool's process, which holds its files; null for none.</param>
        /// <param name="installing">Called, on this thread, when <see cref="Confirm"/> has said yes and pip is about to install the packages, so that the window can show the tool as installing; null for none.</param>
        /// <param name="ask">False for a start nobody asked for, as a snap's first question to a tool whose process is not running: <see cref="Confirm"/> is never called and pip never runs, so a venv is made only where the tool names no package and the shared base is there already, and a tool that needs more is not ready (and never a venv left from before in its place).</param>
        /// <returns>The venv; or the lines to show where it could not be made, and then, where a venv was there, that venv left as it was and ready, with <see cref="PythonEnvironment.Failure"/> holding the lines.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the folder or the Python is null.</exception>
        public PythonEnvironment Prepare(
            string toolFolder,
            PythonInstallation python,
            Action beforeSwap = null,
            Action installing = null,
            bool ask = true
        )
        {
            if (toolFolder == null)
            {
                throw new ArgumentNullException(nameof(toolFolder));
            }

            if (python == null)
            {
                throw new ArgumentNullException(nameof(python));
            }

            string folder = PythonToolFolder.NormalizeFolder(toolFolder);
            string tool = Path.GetFileName(folder);
            string target = FolderOf(folder);
            string requirementsPath = Path.Combine(folder, "requirements.txt");

            if (!python.IsUsable)
            {
                return PythonEnvironment.Failed(target, python.Problem);
            }

            if (!File.Exists(requirementsPath))
            {
                return PythonEnvironment.Failed(
                    target,
                    CadTexts.Format("ui.python-environments.has-no-requirements-txt-a-python", tool)
                );
            }

            byte[] written = File.ReadAllBytes(requirementsPath);
            IReadOnlyList<PythonRequirement> requirements = PythonRequirement.Read(
                new UTF8Encoding(false).GetString(written),
                out string refused
            );

            if (refused != null)
            {
                PythonEnvironment bad = PythonEnvironment.Failed(target, refused);
                return ask ? KeepOld(bad) : bad;
            }

            // The app's own package is on a venv's path already: one from the index would hide it.
            bool appsOwn = requirements.Any(r => IsAppPackage(NameOf(r.Written)));
            requirements = requirements.Where(r => !IsAppPackage(NameOf(r.Written))).ToList();
            string key = Key(written, python);

            lock (_lock)
            {
                if (IsCurrent(target, key))
                {
                    return PythonEnvironment.Ready(target, new PythonPackage[0]);
                }

                // Nobody was asked: what needs pip, to make the shared base or to install the tool's packages, waits for a command.
                if (!ask && (requirements.Count > 0 || !Directory.Exists(BaseFolder(python))))
                {
                    return PythonEnvironment.Failed(
                        target,
                        CadTexts.Format("ui.python-environments.needs-its-packages-installed-first-its", tool)
                    );
                }

                try
                {
                    return KeepOld(
                        Build(tool, folder, target, key, requirements, appsOwn, python, beforeSwap, installing)
                    );
                }
                catch (Exception exception)
                    when (exception is IOException
                        || exception is UnauthorizedAccessException
                        || exception is System.ComponentModel.Win32Exception
                    )
                {
                    return KeepOld(
                        PythonEnvironment.Failed(
                            target,
                            CadTexts.Format(
                                "ui.python-environments.was-not-installed-its-environment-could",
                                tool,
                                exception.Message
                            )
                        )
                    );
                }
            }
        }

        /// <summary>Where a venv is there already, a change that failed leaves the tool on it: ready, with the failure to show. A first venv that failed stays failed.</summary>
        private static PythonEnvironment KeepOld(PythonEnvironment failed) =>
            failed.IsReady
            || !File.Exists(Path.Combine(failed.Folder, KeyFile))
            || !File.Exists(Path.Combine(failed.Folder, "Scripts", "python.exe"))
                ? failed
                : PythonEnvironment.Kept(failed.Folder, failed.Error);

        private PythonEnvironment Build(
            string tool,
            string folder,
            string target,
            string key,
            IReadOnlyList<PythonRequirement> requirements,
            bool appsOwn,
            PythonInstallation python,
            Action beforeSwap,
            Action installing
        )
        {
            // Pip is asked for only where it will be used: to make the base, or to list and install the tool's packages.
            bool needsPip = requirements.Count > 0 || !Directory.Exists(BaseFolder(python));

            if (needsPip && PythonRun.Start(python.Executable, PipVersionArguments(), 60000).ExitCode != 0)
            {
                return PythonEnvironment.Failed(
                    target,
                    CadTexts.Format("ui.python-environments.the-python-at-has-no-pip", python.Executable)
                );
            }

            string error = EnsureBase(python);

            if (error != null)
            {
                return PythonEnvironment.Failed(target, error);
            }

            // A venv that is there is replaced only when the new one works; a first venv is made where it will stay.
            bool replacing = Directory.Exists(target);
            string staging = replacing ? target + ".new" : target;
            Discard(staging);
            PythonRun made = PythonRun.Start(python.Executable, VenvArguments(staging), 120000);

            if (made.ExitCode != 0)
            {
                Discard(staging);
                return PythonEnvironment.Failed(
                    target,
                    CadTexts.Format(
                        "ui.python-environments.was-not-installed-its-environment-could-2",
                        tool,
                        Lines(made)
                    )
                );
            }

            string venvPython = Path.Combine(staging, "Scripts", "python.exe");
            File.WriteAllText(
                Path.Combine(staging, "Lib", "site-packages", PathFile),
                _appPython + "\n" + BaseFolder(python) + "\n",
                new UTF8Encoding(false)
            );
            IReadOnlyList<PythonPackage> packages = new PythonPackage[0];

            if (requirements.Count > 0)
            {
                packages = Resolve(requirements, python, staging, venvPython, out string resolution);

                if (packages == null)
                {
                    Discard(staging);
                    return PythonEnvironment.Failed(
                        target,
                        resolution + "\n" + NotInstalled(tool, folder, python, target, true)
                    );
                }

                // A package of another's that asks for the app's own is installed without it: the install chooses no dependency.
                appsOwn |= packages.Any(p => IsAppPackage(p.Name));
                packages = packages.Where(p => !IsAppPackage(p.Name)).ToList();

                bool approved;

                try
                {
                    approved = Confirm != null && Confirm(tool, packages);
                }
                catch
                {
                    Discard(staging);
                    throw;
                }

                if (!approved)
                {
                    Discard(staging);
                    return PythonEnvironment.Failed(target, NotInstalled(tool, folder, python, target, false));
                }

                installing?.Invoke();

                // What was approved is what is installed: the packages of the question as exact versions, with no dependency
                // chosen again, so that a release made since the dry run (while the question was open) is not taken.
                File.WriteAllText(
                    Path.Combine(staging, RequirementsFile),
                    string.Join("\n", packages.Select(p => p.Name + "==" + p.Version)) + "\n",
                    new UTF8Encoding(false)
                );
                PythonRun installed = PythonRun.Start(
                    python.Executable,
                    ApprovedInstallArguments(venvPython, Path.Combine(staging, RequirementsFile)),
                    PipMilliseconds,
                    staging
                );

                if (installed.ExitCode != 0)
                {
                    Discard(staging);
                    return PythonEnvironment.Failed(
                        target,
                        PipError(installed) + "\n" + NotInstalled(tool, folder, python, target, true)
                    );
                }
            }

            File.WriteAllText(
                Path.Combine(staging, KeyFile),
                RemoteJson.Write(
                    new JsonObject().Set("key", key).Set("python", python.Executable).Set("version", python.Version)
                ),
                new UTF8Encoding(false)
            );

            if (replacing)
            {
                error = Swap(tool, target, staging, beforeSwap);

                if (error != null)
                {
                    Discard(staging);
                    return PythonEnvironment.Failed(target, error);
                }
            }

            return PythonEnvironment.Ready(target, packages, appsOwn ? OwnPackageNote : null);
        }

        private static bool IsAppPackage(string name) => SameName(name, "opencad2d");

        /// <summary>Builds the pip argument list for installing the approved exact-version package set into a tool's venv.</summary>
        internal string[] ApprovedInstallArguments(string venvPython, string requirementsFile) =>
            Isolated
                .Concat(new[] { "-m", "pip", "--python", venvPython, "install", "--no-deps", "-r", requirementsFile })
                .Concat(_pipOptions)
                .Concat(OnlyWheels)
                .ToArray();

        /// <summary>Builds the argument list that asks the Python whether it has pip.</summary>
        internal static string[] PipVersionArguments() => Isolated.Concat(new[] { "-m", "pip", "--version" }).ToArray();

        /// <summary>Builds the argument list that makes a venv, with no pip, in a folder.</summary>
        internal static string[] VenvArguments(string folder) =>
            Isolated.Concat(new[] { "-m", "venv", "--without-pip", folder }).ToArray();

        /// <summary>Builds the pip argument list for the dry run that writes the report of what a requirements file would install into a venv.</summary>
        internal string[] DryRunArguments(string venvPython, string report, string requirementsFile) =>
            Isolated
                .Concat(
                    new[]
                    {
                        "-m",
                        "pip",
                        "--python",
                        venvPython,
                        "install",
                        "--dry-run",
                        "--report",
                        report,
                        "-r",
                        requirementsFile,
                    }
                )
                .Concat(_pipOptions)
                .Concat(OnlyWheels)
                .ToArray();

        /// <summary>Builds the pip argument list that installs the base packages from the shipped wheels, with no index, into a folder.</summary>
        internal string[] BaseInstallArguments(string target) =>
            Isolated
                .Concat(new[] { "-m", "pip", "install", "--target", target, "--no-index", "--find-links", _wheels })
                .Concat(BasePackages)
                .ToArray();

        /// <summary>Lists what pip would install, with the pins of <see cref="PythonRequirement"/> taken back one at a time where pip cannot install them; null with the lines to show where pip cannot resolve the file at all.</summary>
        private IReadOnlyList<PythonPackage> Resolve(
            IReadOnlyList<PythonRequirement> requirements,
            PythonInstallation python,
            string staging,
            string venvPython,
            out string error
        )
        {
            string file = Path.Combine(staging, RequirementsFile);
            string report = Path.Combine(staging, ReportFile);

            // At most three dry runs: with the pins, with the pins pip named taken back, with all of them taken back.
            for (int attempt = 0; ; attempt++)
            {
                List<PythonRequirement> pinned = requirements.Where(r => r.IsPinned).ToList();
                File.WriteAllText(
                    file,
                    string.Join("\n", requirements.Select(r => r.Text)) + "\n",
                    new UTF8Encoding(false)
                );
                PythonRun run = PythonRun.Start(
                    python.Executable,
                    DryRunArguments(venvPython, report, file),
                    PipMilliseconds,
                    staging
                );

                if (run.ExitCode == 0)
                {
                    error = null;
                    return ReadReport(report, requirements);
                }

                if (pinned.Count == 0 || attempt == 2)
                {
                    error = PipError(run);

                    if (error.IndexOf("No matching distribution", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        error = CadTexts.Join(error, "\n", CadTexts.Get("ui.python-environments.wheels-only"));
                    }
                    return null;
                }

                // A pin pip says it found no version of is taken back alone; any other failure (the pins clashing with another
                // line) takes them all back, since the file as written may well work.
                string said = run.Error + run.Output;
                List<PythonRequirement> missing = said.Contains("satisfies the requirement")
                    ? pinned
                        .Where(r => said.IndexOf(r.Text.Split(';')[0].Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
                        .ToList()
                    : new List<PythonRequirement>();

                foreach (PythonRequirement requirement in missing.Count > 0 && attempt == 0 ? missing : pinned)
                {
                    requirement.Unpin();
                }
            }
        }

        /// <summary>
        /// Reads the list pip's dry run made: each package with the version chosen, the ones the tool names first, then the rest, each
        /// in ordinal order. The third column of the question is the line of <c>requirements.txt</c> that names the package, or
        /// <c>for</c> and the first package of the list that needs it (<c>for shapely</c>), read from the packages' own metadata.
        /// </summary>
        private static IReadOnlyList<PythonPackage> ReadReport(
            string path,
            IReadOnlyList<PythonRequirement> requirements
        )
        {
            var found = new List<KeyValuePair<JsonObject, bool>>();
            var report = (JsonObject)RemoteJson.Parse(File.ReadAllText(path, Encoding.UTF8));
            File.Delete(path);

            foreach (object item in report.GetArray("install"))
            {
                var install = (JsonObject)item;
                found.Add(
                    new KeyValuePair<JsonObject, bool>(install.GetObject("metadata"), install.GetBool("requested"))
                );
            }

            found.Sort(
                (a, b) =>
                {
                    int order = a.Value == b.Value ? 0 : (a.Value ? -1 : 1);
                    order =
                        order != 0
                            ? order
                            : string.Compare(
                                a.Key.GetString("name"),
                                b.Key.GetString("name"),
                                StringComparison.OrdinalIgnoreCase
                            );
                    order =
                        order != 0 ? order : string.CompareOrdinal(a.Key.GetString("name"), b.Key.GetString("name"));
                    return order != 0
                        ? order
                        : string.CompareOrdinal(a.Key.GetString("version"), b.Key.GetString("version"));
                }
            );
            var packages = new List<PythonPackage>();

            foreach (KeyValuePair<JsonObject, bool> package in found)
            {
                string name = package.Key.GetString("name");
                string asked = null;

                if (package.Value)
                {
                    PythonRequirement line = requirements.FirstOrDefault(r => SameName(NameOf(r.Written), name));
                    asked = line?.Written;
                }
                else
                {
                    // The first package of the list, the tool's own first, whose metadata names this one.
                    KeyValuePair<JsonObject, bool> needs = found.FirstOrDefault(other =>
                        !ReferenceEquals(other.Key, package.Key)
                        && other.Key.GetArray("requires_dist").OfType<string>().Any(r => SameName(NameOf(r), name))
                    );
                    asked =
                        needs.Key == null
                            ? CadTexts.Get("ui.python-environments.needed-by-another")
                            : CadTexts.Format("ui.python-environments.for", needs.Key.GetString("name"));
                }

                packages.Add(new PythonPackage(name, package.Key.GetString("version"), package.Value, asked));
            }

            return packages;
        }

        /// <summary>The package a requirement names: the letters, digits, dots, dashes and underscores it starts with; empty where it starts with none.</summary>
        private static string NameOf(string requirement)
        {
            if (requirement == null)
            {
                return string.Empty;
            }

            int end = 0;

            while (
                end < requirement.Length
                && (
                    char.IsLetterOrDigit(requirement[end])
                    || requirement[end] == '.'
                    || requirement[end] == '-'
                    || requirement[end] == '_'
                )
            )
            {
                end++;
            }

            return requirement.Substring(0, end);
        }

        /// <summary>Whether two names are one package: pip treats <c>Demo_Pkg</c>, <c>demo-pkg</c> and <c>demo.pkg</c> alike.</summary>
        private static bool SameName(string a, string b)
        {
            string Normal(string name) =>
                System.Text.RegularExpressions.Regex.Replace(name.ToLowerInvariant(), "[-_.]+", "-");
            return a.Length > 0 && string.Equals(Normal(a), Normal(b), StringComparison.Ordinal);
        }

        /// <summary>Makes the base of a Python version, once: pythonnet, clr_loader, cffi and pycparser from the wheels the app ships, with no index. Null where it is there or was made; the line to show where it could not be.</summary>
        private string EnsureBase(PythonInstallation python)
        {
            string folder = BaseFolder(python);

            if (Directory.Exists(folder))
            {
                return null;
            }

            // Made beside and moved in whole, so that a folder that exists is a base that is complete.
            string temporary = folder + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            PythonRun run = PythonRun.Start(python.Executable, BaseInstallArguments(temporary), PipMilliseconds);

            if (run.ExitCode != 0)
            {
                Discard(temporary);
                return CadTexts.Format(
                    "ui.python-environments.the-python-tools-could-not-be",
                    string.Join(", ", BasePackages),
                    _wheels,
                    PipError(run)
                );
            }

            try
            {
                Directory.Move(temporary, folder);
            }
            catch (IOException)
            {
                // Another copy of the app made it first.
                Discard(temporary);

                if (!Directory.Exists(folder))
                {
                    throw;
                }
            }

            return null;
        }

        private string BaseFolder(PythonInstallation python) => Path.Combine(_base, python.Tag);

        /// <summary>Puts a built venv where the tool's is: the tool's process is stopped, the old venv set aside, the new one moved in, the old one deleted. Null where it is done; the line to show where it is not, with the old venv back.</summary>
        private static string Swap(string tool, string target, string staging, Action beforeSwap)
        {
            string old = target + ".old";
            Discard(old);
            beforeSwap?.Invoke();

            try
            {
                Directory.Move(target, old);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return CadTexts.Format(
                    "ui.python-environments.was-not-installed-its-environment-is",
                    tool,
                    exception.Message
                );
            }

            try
            {
                Directory.Move(staging, target);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                Directory.Move(old, target);
                return CadTexts.Format(
                    "ui.python-environments.was-not-installed-its-new-environment",
                    tool,
                    exception.Message
                );
            }

            Discard(old);
            return null;
        }

        private static bool IsCurrent(string target, string key)
        {
            string file = Path.Combine(target, KeyFile);

            if (!File.Exists(file) || !File.Exists(Path.Combine(target, "Scripts", "python.exe")))
            {
                return false;
            }

            try
            {
                return RemoteJson.Parse(File.ReadAllText(file, Encoding.UTF8)) is JsonObject json
                    && string.Equals(json.GetString("key"), key, StringComparison.Ordinal);
            }
            catch (FormatException)
            {
                return false;
            }
        }

        /// <summary>The key of a venv: the SHA-256 of the tool's requirements.txt, the Python's path and its version.</summary>
        private static string Key(byte[] requirements, PythonInstallation python)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] tail = Encoding.UTF8.GetBytes("\n" + python.Executable + "\n" + python.Version);
                return Hex(sha.ComputeHash(requirements.Concat(tail).ToArray()));
            }
        }

        private static string Hex(byte[] bytes) => string.Concat(bytes.Select(b => b.ToString("x2")));

        /// <summary>The line of the app after pip's own: what was not done, and the command that does it by hand.</summary>
        private static string NotInstalled(
            string tool,
            string folder,
            PythonInstallation python,
            string target,
            bool offline
        )
        {
            // A venv not made yet is made first by hand, as the app makes it.
            string hand =
                // not translated: a command line to type
                (
                    Directory.Exists(target)
                        ? string.Empty
                        : "\"" + python.Executable + "\" -m venv --without-pip \"" + target + "\", then "
                )
                + "\""
                + python.Executable
                + "\" -m pip --python \""
                + Path.Combine(target, "Scripts", "python.exe")
                + "\" install -r \""
                + Path.Combine(folder, "requirements.txt")
                + "\"";
            return offline
                ? CadTexts.Format("ui.python-environments.was-not-installed-if-this-computer", tool, hand)
                : CadTexts.Format("ui.python-environments.was-not-installed-its-packages-were", tool, hand);
        }

        /// <summary>Pip's own words for a run that failed: from its first <c>ERROR:</c> line to the end, else the last lines.</summary>
        private static string PipError(PythonRun run) => Lines(run, true);

        private static string Lines(PythonRun run, bool fromError = false)
        {
            string[] lines = (run.Error.Trim().Length > 0 ? run.Error : run.Output).Trim().Split('\n');
            int first = Array.FindIndex(lines, l => l.StartsWith("ERROR:", StringComparison.Ordinal));
            int from = fromError && first >= 0 ? first : Math.Max(0, lines.Length - PipLines);
            return string.Join("\n", lines.Skip(from).Select(l => l.TrimEnd())).Trim();
        }

        /// <summary>Deletes a folder that is not kept. A file of the pip run that has just ended may be held for a moment (by a virus scanner or the indexer), so a delete that fails is tried again, five times in 1.5 s; one that still fails leaves the folder.</summary>
        internal static void Discard(string folder)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    if (Directory.Exists(folder))
                    {
                        Directory.Delete(folder, true);
                    }

                    return;
                }
                catch (Exception exception)
                    when (attempt < 5 && (exception is IOException || exception is UnauthorizedAccessException))
                {
                    System.Threading.Thread.Sleep(50 << attempt);
                }
                catch (IOException)
                {
                    return;
                }
                catch (UnauthorizedAccessException)
                {
                    return;
                }
            }
        }
    }

    /// <summary>
    /// What <see cref="PythonEnvironments.Prepare"/> made of a tool's venv: the <c>python.exe</c> to start the tool with, or the
    /// lines to show where it could not be made.
    /// </summary>
    internal sealed class PythonEnvironment
    {
        private PythonEnvironment() { }

        /// <summary>Gets the folder of the venv.</summary>
        public string Folder { get; private set; }

        /// <summary>Gets the <c>python.exe</c> of the venv, the program a tool's process is started with; null where the venv is not ready.</summary>
        public string Python { get; private set; }

        /// <summary>Gets what to show where the venv is not ready: pip's own lines and the app's after them; null where it is.</summary>
        public string Error { get; private set; }

        /// <summary>Gets the lines to show where a change of the tool's packages failed and the venv that was there is kept, ready as it was (<see cref="IsReady"/> is true and <see cref="Python"/> is its <c>python.exe</c>); null otherwise.</summary>
        public string Failure { get; private set; }

        /// <summary>Gets whether the venv is ready: there is no <see cref="Error"/>.</summary>
        public bool IsReady => Error == null;

        /// <summary>Gets the packages installed by this call, in the order they were asked about; none where the venv was ready already or the tool names none.</summary>
        public IReadOnlyList<PythonPackage> Installed { get; private set; } = new PythonPackage[0];

        /// <summary>Gets a line to say of a venv just made, ready as it is; null where there is none.</summary>
        public string Note { get; private set; }

        internal static PythonEnvironment Ready(
            string folder,
            IReadOnlyList<PythonPackage> installed,
            string note = null
        ) =>
            new PythonEnvironment
            {
                Note = note,
                Folder = folder,
                Python = Path.Combine(folder, "Scripts", "python.exe"),
                Installed = installed,
            };

        internal static PythonEnvironment Kept(string folder, string failure) =>
            new PythonEnvironment
            {
                Folder = folder,
                Python = Path.Combine(folder, "Scripts", "python.exe"),
                Failure = failure,
            };

        internal static PythonEnvironment Failed(string folder, string error) =>
            new PythonEnvironment { Folder = folder, Error = error };
    }
}
