using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Win32;

namespace OpenCAD2D.Converter
{
    /// <summary>
    /// Makes a copy of a C# tool written for AutoCAD that builds for OpenCAD2D: the namespaces and the project files are
    /// changed in the copy, the copy is built with the .NET SDK, and the errors of the compiler are the list of what is
    /// missing. The original is only read. A project of net48 that references <c>acdbmgd</c> and writes
    /// <c>using Autodesk.AutoCAD.DatabaseServices;</c> gives a copy for net8.0-windows that references OpenCAD2D.Mgd and
    /// writes <c>using OpenCAD2D.DatabaseServices;</c>.
    /// </summary>
    public sealed class ToolConverter
    {
        /// <summary>What is said before a build, which runs what the project files of the tool say.</summary>
        public const string BuildWarning =
            "The copy is built now. A build runs whatever the project files and packages say (targets, analyzers, generators) with your rights: build only a tool you trust; --no-build leaves it out.";

        private const string ReportName = "conversion-report";

        private static readonly Regex UsesAutoCad = new Regex(@"\bAutodesk\s*\.\s*(AutoCAD|Windows)\b");

        private readonly ConversionOptions _options;
        private readonly Action<string> _progress;
        private readonly ConversionReport _report = new ConversionReport();
        private readonly SortedDictionary<string, ProjectFile> _files = new SortedDictionary<string, ProjectFile>(
            StringComparer.OrdinalIgnoreCase
        );

        // The projects in the order of their paths, and what of them is AutoCAD's.
        private readonly SortedSet<string> _projects = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly SortedSet<string> _cad = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly SortedSet<string> _cadFiles = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly SortedSet<string> _libraries = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        // The path of a source file of the copy to what the rewriting saw in it.
        private readonly SortedDictionary<string, Rewritten> _code = new SortedDictionary<string, Rewritten>(
            StringComparer.OrdinalIgnoreCase
        );

        // The code page each source was read in, and the sources of each project once asked for.
        private readonly SortedDictionary<string, int> _codePages = new SortedDictionary<string, int>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly SortedDictionary<string, SortedSet<string>> _sources = new SortedDictionary<
            string,
            SortedSet<string>
        >(StringComparer.OrdinalIgnoreCase);
        private ToolCopy _copy;
        private string _tooWide;
        private List<string> _asked;

        private ToolConverter(ConversionOptions options, Action<string> progress)
        {
            _options = options;
            _progress = progress ?? (_ => { });
        }

        /// <summary>
        /// Converts a tool. A refusal (no such input, an output that holds something or lies inside the input) is in the
        /// report, and then nothing was written. Otherwise the copy is in the output folder with conversion-report.md and
        /// conversion-report.json.
        /// </summary>
        /// <param name="options">What to convert, where to and whether to build it.</param>
        /// <param name="progress">Told what is being done, a line at a time; may be null.</param>
        public static ConversionReport Convert(ConversionOptions options, Action<string> progress = null)
        {
            Guard.NotNull(options, nameof(options));
            var converter = new ToolConverter(options, progress);
            try
            {
                converter.Run();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is XmlException)
            {
                converter._report.Refusal =
                    e.Message
                    + (
                        converter._copy != null && Directory.Exists(converter._copy.Output)
                            ? $" The copy in {converter._copy.Output} is not whole: cure this, remove that folder and run again."
                            : " Nothing was written: cure this and run again."
                    );
            }

            return converter._report;
        }

        private void Run()
        {
            if (!Plan())
            {
                return;
            }

            _progress($"Copying to {_copy.Output}");
            _copy.Write();
            foreach (string skipped in _copy.Skipped)
            {
                _report.Findings.Add(Note(null, $"The folder {skipped} is a link and was not copied."));
            }

            KeepTheMachinesSdk();
            RewriteCode();
            FindCadProjects();
            foreach (string project in _projects)
            {
                _report.Projects.Add(
                    new ProjectReport { Path = Relative(_copy.Map(project)), Converted = _cad.Contains(project) }
                );
            }

            TakeOutMissingUsings();
            RewriteProjectFiles();
            RewriteSolutions();
            WriteStops();
            AddCodeNotes();
            Build();

            foreach (ProjectReport project in _report.Projects)
            {
                Sort(project.Findings);
            }

            Sort(_report.Findings);
            var utf8 = new UTF8Encoding(false);
            File.WriteAllText(Path.Combine(_copy.Output, ReportName + ".md"), ReportText.ToMarkdown(_report), utf8);
            File.WriteAllText(Path.Combine(_copy.Output, ReportName + ".json"), ReportText.ToJson(_report), utf8);
        }

        private bool Refuse(string why)
        {
            _report.Refusal = why;
            return false;
        }

        // What is copied: the input's folder, and what its projects refer to outside it.
        private bool Plan()
        {
            if (string.IsNullOrWhiteSpace(_options.Input) || string.IsNullOrWhiteSpace(_options.Output))
            {
                return Refuse("An input and an output folder are needed: OpenCAD2D.Converter <input> <output folder>.");
            }

            string input = RealPath.Plain(_options.Input);
            string output = RealPath.Plain(_options.Output);
            _report.Input = input;
            _report.Output = output;
            bool folder = Directory.Exists(input);
            string kind = folder ? string.Empty : Path.GetExtension(input).ToLowerInvariant();
            if (!folder && !File.Exists(input))
            {
                return Refuse($"There is no {input}: name a .sln, .slnx, .csproj or .cs file, or a folder.");
            }

            if (!folder && kind is not (".sln" or ".slnx" or ".csproj" or ".cs"))
            {
                return Refuse("The input is a .sln, .slnx or .csproj file, a folder, or one .cs file.");
            }

            if (File.Exists(output) || (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()))
            {
                return Refuse(
                    $"{output} is there already and is not empty: name a folder that is not there or is empty."
                );
            }

            string root = folder ? input : Path.GetDirectoryName(input);
            if (kind != ".cs" && RealPath.Lies(output, root))
            {
                return Refuse($"{output} lies inside the input, {root}: name a folder outside it.");
            }

            _copy = new ToolCopy(root, output);
            if (kind == ".cs")
            {
                _copy.AddFile(input);
                return true;
            }

            _copy.AddFolder(root);
            _asked =
                kind == ".csproj" ? new List<string> { input }
                : kind == ".sln" || kind == ".slnx" ? SolutionProjects(input)
                : _copy.Files.Where(f => f.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)).ToList();
            if (_asked.Count == 0 && !_copy.Files.Any(f => f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
            {
                return Refuse(
                    $"There is no C# project or source in {input}: name the folder that holds the tool's .sln or .csproj."
                );
            }

            // A solution may name projects beside its folder.
            foreach (string project in _asked)
            {
                AddProjectFolder(project, input);
            }

            AddFromAbove(root);
            if (_tooWide != null)
            {
                return Refuse(_tooWide);
            }

            Follow(
                _asked
                    .Concat(_copy.Files.Where(f => f.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)))
                    .ToList()
            );
            if (_tooWide != null)
            {
                return Refuse(_tooWide);
            }

            if (
                _copy.Folders.Any(f => RealPath.Lies(output, f))
                || _copy
                    .Files.Select(Path.GetDirectoryName)
                    .Any(d => output.Equals(d, StringComparison.OrdinalIgnoreCase))
            )
            {
                return Refuse($"{output} is a folder of the tool itself: name another folder.");
            }

            return true;
        }

        private static List<string> SolutionProjects(string solution)
        {
            string text = File.ReadAllText(solution);
            IEnumerable<string> paths = solution.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase)
                ? XDocument.Parse(text).Descendants("Project").Select(e => (string)e.Attribute("Path"))
                : Regex
                    .Matches(text, @"^Project\([^)]*\)\s*=\s*""[^""]*""\s*,\s*""([^""]+)""", RegexOptions.Multiline)
                    .Select(m => m.Groups[1].Value);
            return paths
                .Where(p => p != null && p.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
                .Select(p =>
                    Path.GetFullPath(p.Replace('\\', Path.DirectorySeparatorChar), Path.GetDirectoryName(solution))
                )
                .Where(File.Exists)
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        // The files MSBuild and NuGet look for above the project's folder, which the copy would lose.
        private void AddFromAbove(string root)
        {
            foreach (
                string name in new[]
                {
                    "Directory.Build.props",
                    "Directory.Build.targets",
                    "Directory.Packages.props",
                    "global.json",
                    "nuget.config",
                }
            )
            {
                if (File.Exists(Path.Combine(root, name)))
                {
                    continue;
                }

                for (DirectoryInfo above = Directory.GetParent(root); above != null; above = above.Parent)
                {
                    string file = Path.Combine(above.FullName, name);
                    if (File.Exists(file))
                    {
                        _copy.AddFileAt(file, Path.Combine(_copy.Output, name));
                        break;
                    }
                }
            }
        }

        // A project beside the input is copied with its folder. One whose folder holds the input, or is a whole drive,
        // would take along all that lies there.
        private void AddProjectFolder(string project, string by)
        {
            string folder = Path.GetDirectoryName(project);
            if (TooWide(folder))
            {
                _tooWide ??=
                    $"{by} names {project}, whose folder {folder} holds the input itself or is a whole drive: all of it would be copied. Convert that folder instead.";
                return;
            }

            _copy.AddFolder(folder);
        }

        private bool TooWide(string folder) =>
            !ToolCopy.IsInside(folder, _copy.Root)
            && (ToolCopy.IsInside(_copy.Root, folder) || Path.GetDirectoryName(folder) == null);

        // Of a folder that is too wide to copy, the files a pattern of one folder names are taken one by one.
        private void AddWildcard(string folder, string value, string by)
        {
            if (!TooWide(folder))
            {
                _copy.AddFolder(folder);
                return;
            }

            string pattern = value.Substring(value.LastIndexOfAny(new[] { '\\', '/' }) + 1).Trim();
            if (value.Contains("**", StringComparison.Ordinal) || !Directory.Exists(folder))
            {
                _tooWide ??=
                    $"{by} names {value.Trim()}, all below a folder that holds the input or a whole drive. Convert that folder instead.";
                return;
            }

            _copy.AddFiles(folder, pattern);
        }

        // Loads the project files, those they name and those those name, and takes into the copy what lies outside.
        private void Follow(IReadOnlyList<string> projects)
        {
            var pending = new Queue<string>(projects.Concat(_copy.Files.Where(IsProjectFile)));
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (pending.Count > 0)
            {
                string path = pending.Dequeue();
                if (!seen.Add(path) || IsInPackages(path) || ProjectFile.Load(path) is not ProjectFile file)
                {
                    continue;
                }

                _files[path] = file;
                if (file.IsProject)
                {
                    _projects.Add(path);
                }

                NoteLibraries(file);
                foreach ((string item, string value, _) in file.Paths())
                {
                    bool wildcard = value.IndexOfAny(new[] { '*', '?' }) >= 0;
                    string full = file.Resolve(wildcard ? BeforeWildcard(value) : value);
                    if (full == null)
                    {
                        continue;
                    }

                    if (item == "ProjectReference")
                    {
                        if (File.Exists(full))
                        {
                            AddProjectFolder(full, path);
                            pending.Enqueue(full);
                        }
                    }
                    else if (item == "Import")
                    {
                        if (File.Exists(full) && !IsInPackages(full))
                        {
                            // One outside is copied where it has to be changed; else the copy imports the original's.
                            if (
                                !ToolCopy.IsInside(full, _copy.Root)
                                && HasToChange(full, new HashSet<string>(StringComparer.OrdinalIgnoreCase))
                            )
                            {
                                _copy.AddFile(full);
                            }

                            pending.Enqueue(full);
                        }
                    }
                    else if (
                        item
                        is "Compile"
                            or "EmbeddedResource"
                            or "Resource"
                            or "Page"
                            or "ApplicationDefinition"
                            or "None"
                            or "Content"
                            or "SplashScreen"
                    )
                    {
                        if (!ToolCopy.IsInside(full, _copy.Root))
                        {
                            if (wildcard)
                            {
                                AddWildcard(full, value, path);
                            }
                            else
                            {
                                _copy.AddFile(full);
                            }
                        }
                    }
                }
            }
        }

        // The assemblies of AutoCAD the references lead to; read for their names only.
        private void NoteLibraries(ProjectFile file)
        {
            string packages = Environment.GetEnvironmentVariable("NUGET_PACKAGES")
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
            foreach (ProjectReferenceItem reference in file.References().Where(r => r.IsAutoCad))
            {
                if (reference.HintPath != null && file.Resolve(reference.HintPath) is string path && File.Exists(path))
                {
                    _libraries.Add(path);
                }
                else if (reference.Item == "PackageReference" && reference.Version != null)
                {
                    foreach (string id in new[] { reference.Name, reference.Name + ".Core", reference.Name + ".Model" })
                    {
                        string lib = Path.Combine(packages, id.ToLowerInvariant(), reference.Version, "lib");
                        if (Directory.Exists(lib))
                        {
                            _libraries.UnionWith(Directory.EnumerateFiles(lib, "*.dll", SearchOption.AllDirectories));
                        }
                    }
                }
            }
        }

        private static string BeforeWildcard(string value)
        {
            int star = value.IndexOfAny(new[] { '*', '?' });
            int slash = value.LastIndexOfAny(new[] { '\\', '/' }, star);
            return slash < 0 ? "." : value.Substring(0, slash);
        }

        private static bool IsProjectFile(string path) =>
            Path.GetExtension(path).ToLowerInvariant() is ".csproj" or ".props" or ".targets" or ".projitems";

        private static bool IsInPackages(string path) =>
            path.Split(Path.DirectorySeparatorChar).Contains("packages", StringComparer.OrdinalIgnoreCase);

        // Whether an imported file, or one it imports, holds what is changed in the copy.
        private static bool HasToChange(string path, HashSet<string> seen)
        {
            if (!seen.Add(path) || IsInPackages(path) || ProjectFile.Load(path) is not ProjectFile file)
            {
                return false;
            }

            return file.References().Any(r => r.IsAutoCad || r.IsAutoCadCom)
                || file.Elements("PostBuildEvent").Any()
                || file.Elements("PreBuildEvent").Any()
                || file.Elements("Target").Any()
                || file.Elements("Using").Any(e => UsesAutoCad.IsMatch((string)e.Attribute("Include") ?? string.Empty))
                || file.Document.Descendants().Any(e => ProjectRewriter.Writes.Contains(e.Name.LocalName))
                || file.Paths()
                    .Any(p =>
                        p.Item == "Import"
                        && file.Resolve(p.Value) is string next
                        && File.Exists(next)
                        && HasToChange(next, seen)
                    );
        }

        // A global.json may name folders to run the .NET SDK from, the tool's own among them (.NET 10): what runs would be
        // the tool's from the first question about a project on. The copy does not say where.
        private void KeepTheMachinesSdk()
        {
            foreach (
                string original in _copy
                    .Files.Where(f => Path.GetFileName(f).Equals("global.json", StringComparison.OrdinalIgnoreCase))
                    .ToList()
            )
            {
                string copy = _copy.Map(original);
                SourceText source = SourceText.Read(copy);
                if (source == null)
                {
                    continue;
                }

                // Read as JSON, not as text: a key may be written with escapes.
                string text = "{}" + source.NewLine;
                try
                {
                    var options = new JsonDocumentOptions
                    {
                        CommentHandling = JsonCommentHandling.Skip,
                        AllowTrailingCommas = true,
                    };
                    var json = JsonNode.Parse(source.Text, documentOptions: options);
                    if (json is not JsonObject whole || whole["sdk"] is not JsonObject sdk || !sdk.Remove("paths"))
                    {
                        continue;
                    }

                    text = json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + source.NewLine;
                }
                catch (Exception e) when (e is JsonException || e is ArgumentException)
                {
                    // What cannot be read is not kept.
                }

                source.Write(copy, text);
                _report.Findings.Add(
                    Note(Relative(copy), "Where the .NET SDK is run from (sdk, paths) was taken out of the copy.")
                );
            }
        }

        private void RewriteCode()
        {
            foreach (string original in _copy.Files.ToList())
            {
                string extension = Path.GetExtension(original).ToLowerInvariant();
                if (extension is not (".cs" or ".xaml") || IsInPackages(original))
                {
                    continue;
                }

                string copy = _copy.Map(original);
                SourceText source = SourceText.Read(copy);
                if (source == null)
                {
                    _report.Findings.Add(
                        Note(
                            Relative(copy),
                            "Not read: it is not text the converter knows (NUL bytes and no byte order mark)."
                        )
                    );
                    continue;
                }

                Rewritten rewritten =
                    extension == ".cs"
                        ? CodeRewriter.CSharp(source.Text, source.CodePage)
                        : CodeRewriter.Xaml(source.Text);
                if (rewritten.Changes > 0)
                {
                    source.Write(copy, rewritten.Text);
                    _cadFiles.Add(copy);
                }

                _code[copy] = rewritten;
                _codePages[copy] = source.CodePage;
            }
        }

        // The project and the files it imports, those MSBuild imports by their names among them.
        private List<string> ImportedBy(string project)
        {
            var pending = new Queue<string>();
            pending.Enqueue(project);
            foreach (
                string name in new[] { "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props" }
            )
            {
                // The nearest one above; one that was above the input's folder counts for all.
                string at = _files
                    .Keys.Where(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase))
                    .Where(f => ToolCopy.IsInside(project, Path.GetDirectoryName(f)))
                    .OrderByDescending(f => f.Length)
                    .FirstOrDefault();
                if (at != null)
                {
                    pending.Enqueue(at);
                }
            }

            var found = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (pending.Count > 0)
            {
                string path = pending.Dequeue();
                if (!seen.Add(path) || !_files.TryGetValue(path, out ProjectFile file))
                {
                    continue;
                }

                found.Add(path);
                foreach ((string item, string value, _) in file.Paths())
                {
                    if (item == "Import" && file.Resolve(value) is string full)
                    {
                        pending.Enqueue(full);
                    }
                }
            }

            return found;
        }

        // The source files a project compiles or shows: those of its folder that no nearer project has, and those it links.
        private SortedSet<string> SourcesOf(string project)
        {
            if (_sources.TryGetValue(project, out SortedSet<string> known))
            {
                return known;
            }

            string folder = Path.GetDirectoryName(project);
            List<string> nearer = _projects
                .Select(Path.GetDirectoryName)
                .Where(d => d.Length > folder.Length && ToolCopy.IsInside(d, folder))
                .ToList();
            var sources = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in _copy.Files)
            {
                if (ToolCopy.IsInside(file, folder) && !nearer.Any(d => ToolCopy.IsInside(file, d)))
                {
                    sources.Add(file);
                }
            }

            foreach (string imported in ImportedBy(project))
            {
                ProjectFile file = _files[imported];
                foreach ((string item, string value, _) in file.Paths())
                {
                    if (item is "Compile" or "Page" or "ApplicationDefinition")
                    {
                        bool wildcard = value.IndexOfAny(new[] { '*', '?' }) >= 0;
                        string full = file.Resolve(wildcard ? BeforeWildcard(value) : value);
                        if (full != null && !ToolCopy.IsInside(full, folder))
                        {
                            sources.UnionWith(
                                _copy.Files.Where(f =>
                                    wildcard
                                        ? ToolCopy.IsInside(f, full)
                                        : f.Equals(full, StringComparison.OrdinalIgnoreCase)
                                )
                            );
                        }
                    }
                }
            }

            return _sources[project] = sources;
        }

        private List<string> ReferencedBy(string project)
        {
            ProjectFile file = _files[project];
            return file.Paths()
                .Where(p => p.Item == "ProjectReference")
                .Select(p => file.Resolve(p.Value))
                .Where(p => p != null && _projects.Contains(p))
                .ToList();
        }

        private void FindCadProjects()
        {
            foreach (string project in _projects)
            {
                List<ProjectFile> files = ImportedBy(project).Select(f => _files[f]).ToList();
                if (
                    files.Any(f => f.References().Any(r => r.IsAutoCad || r.IsAutoCadCom || IsBuiltAgainst(f, r)))
                    || files.Any(f =>
                        f.Elements("Using")
                            .Any(u => UsesAutoCad.IsMatch((string)u.Attribute("Include") ?? string.Empty))
                    )
                    || SourcesOf(project).Select(_copy.Map).Any(_cadFiles.Contains)
                )
                {
                    _cad.Add(project);
                }
            }

            // One that refers to a converted project, or is referred to by one, has to have its target.
            for (bool more = true; more; )
            {
                more = false;
                foreach (string project in _projects)
                {
                    foreach (string other in ReferencedBy(project))
                    {
                        if (_cad.Contains(project) != _cad.Contains(other))
                        {
                            _cad.Add(project);
                            _cad.Add(other);
                            more = true;
                        }
                    }
                }
            }
        }

        // A "using" of what OpenCAD2D.Mgd does not have stops the build although nothing of it may be used. It is known
        // only where the library is at hand.
        private void TakeOutMissingUsings()
        {
            if (FindOpenCad2D() is not string openCad2D)
            {
                return;
            }

            // The files are read side by side; what is made of them follows the order of their paths.
            var files = new SortedDictionary<string, SourceFile>(
                _code
                    .Where(c => Path.GetExtension(c.Key).Equals(".cs", StringComparison.OrdinalIgnoreCase))
                    .AsParallel()
                    .Select(c => SourceFile.Read(c.Key, c.Value.Text, _codePages[c.Key]))
                    .ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase),
                StringComparer.OrdinalIgnoreCase
            );

            // Every library of AutoCAD's that can be had: a namespace may lie in one the tool does not name.
            var check = new MissingUsings(
                LibraryNames.Read(new[] { Path.Combine(openCad2D, "OpenCAD2D.Mgd.dll") }),
                LibraryNames.Read(_libraries.Concat(InstalledLibraries())),
                files.Values
            );
            var projects = _projects.ToDictionary(
                p => p,
                p => SourcesOf(p).Select(_copy.Map).Where(files.ContainsKey).Select(s => files[s]).ToList(),
                StringComparer.OrdinalIgnoreCase
            );

            // Every file is judged as it was rewritten, before any is changed here.
            var taken = new List<(SourceFile File, UsingDirective Directive)>();
            var found = new List<MissingUsing>();
            foreach (SourceFile file in files.Values)
            {
                foreach (UsingDirective directive in file.Usings)
                {
                    List<SourceFile> scope = new List<SourceFile> { file };
                    if (directive.Global)
                    {
                        scope = _projects
                            .Where(p => projects[p].Contains(file))
                            .SelectMany(p => projects[p])
                            .Distinct()
                            .ToList();
                        scope = scope.Count > 0 ? scope : files.Values.ToList();
                    }

                    if (check.Judge(directive, file, scope) is MissingUsing judged)
                    {
                        found.Add(judged);
                        if (judged.Verdict == UsingVerdict.Unused)
                        {
                            taken.Add((file, directive));
                        }
                    }
                }
            }

            TakeOutUsingItems(check, projects, found);

            foreach (var byFile in taken.GroupBy(t => t.File))
            {
                string text = byFile.Key.Text;

                // From the end, so that the places before stay.
                foreach (var (_, directive) in byFile.OrderByDescending(t => t.Directive.Start))
                {
                    text = MissingUsings.TakeOut(text, directive);
                }

                WriteCode(byFile.Key.Path, text);
            }

            foreach ((string copy, Rewritten code) in _code.ToList())
            {
                if (Path.GetExtension(copy).Equals(".xaml", StringComparison.OrdinalIgnoreCase))
                {
                    string text = check.Xaml(code.Text, copy, found);
                    if (text != code.Text)
                    {
                        WriteCode(copy, text);
                    }
                }
            }

            Dictionary<string, ProjectReport> owners = Owners();
            foreach (MissingUsing missing in found)
            {
                (
                    (missing.File != null ? owners.GetValueOrDefault(missing.File) : null)
                    ?? _report.Projects.FirstOrDefault()
                )?.Findings.Add(Say(missing));
            }
        }

        // The "Using" items of a project and the files it imports are global usings. A file several projects import counts
        // for the sources of them all.
        private void TakeOutUsingItems(
            MissingUsings check,
            Dictionary<string, List<SourceFile>> projects,
            List<MissingUsing> found
        )
        {
            var scopes = new SortedDictionary<string, List<SourceFile>>(StringComparer.OrdinalIgnoreCase);
            foreach (string project in _projects.Where(_cad.Contains))
            {
                // One read from the original's place is not written.
                foreach (string imported in ImportedBy(project).Where(f => _copy.Map(f) != null))
                {
                    if (!scopes.TryGetValue(imported, out List<SourceFile> scope))
                    {
                        scopes[imported] = scope = new List<SourceFile>();
                    }

                    scope.AddRange(projects[project].Except(scope).ToList());
                }
            }

            foreach ((string imported, List<SourceFile> scope) in scopes)
            {
                foreach (XElement element in _files[imported].Elements("Using").ToList())
                {
                    string target = (string)element.Attribute("Include");
                    if (target == null)
                    {
                        continue;
                    }

                    target = Regex.Replace(target, @"^Autodesk\.AutoCAD(?!\.Interop)", "OpenCAD2D");
                    target = Regex.Replace(target, @"^Autodesk\.Windows", "OpenCAD2D.UI");
                    var directive = new UsingDirective(
                        (string)element.Attribute("Alias"),
                        target,
                        string.Equals((string)element.Attribute("Static"), "true", StringComparison.OrdinalIgnoreCase),
                        true
                    );
                    if (check.Judge(directive, null, scope) is not MissingUsing judged)
                    {
                        continue;
                    }

                    found.Add(judged with { File = _copy.Map(imported) });
                    if (judged.Verdict == UsingVerdict.Unused)
                    {
                        ProjectFile.TakeOut(element);
                    }
                }
            }
        }

        private void WriteCode(string copy, string text)
        {
            SourceText.Read(copy).Write(copy, text);
            _code[copy] = new Rewritten
            {
                Text = text,
                Changes = _code[copy].Changes + 1,
                Notes = _code[copy].Notes,
            };
        }

        private Finding Say(MissingUsing missing)
        {
            string lacks = $"\"{missing.Directive}\" names what OpenCAD2D.Mgd does not have";
            Finding finding = Note(
                Relative(missing.File),
                missing.Verdict switch
                {
                    UsingVerdict.Unused => $"{lacks}, and nothing of it is used: it was taken out.",
                    UsingVerdict.Used =>
                        $"{lacks}, and it was left: {missing.Name} at {Relative(missing.UsedIn)}({missing.UsedAt}) is taken to be of it. If it is, take out what uses it, then this line; a name of your own needs none of it.",
                    _ =>
                        $"{lacks}, and it was left: without AutoCAD's library that names it, what is used from it cannot be told. Where the build asks for nothing else of it, take this line out.",
                }
            );
            finding.Line = missing.Line;
            finding.Column = missing.Line > 0 ? 1 : 0;
            return finding;
        }

        // The project whose report a source file of the copy belongs to.
        private Dictionary<string, ProjectReport> Owners()
        {
            var owners = new Dictionary<string, ProjectReport>(StringComparer.OrdinalIgnoreCase);
            foreach (string project in _projects)
            {
                ProjectReport report = _report.Projects.First(r => r.Path == Relative(_copy.Map(project)));
                owners.TryAdd(_copy.Map(project), report);
                foreach (string source in SourcesOf(project))
                {
                    owners.TryAdd(_copy.Map(source), report);
                }
            }

            return owners;
        }

        private static bool IsBuiltAgainst(ProjectFile file, ProjectReferenceItem reference) =>
            reference.Item == "Reference"
            && reference.HintPath != null
            && !reference.IsAutoCad
            && !reference.IsAutoCadCom
            && file.Resolve(reference.HintPath) is string path
            && File.Exists(path)
            && LibraryNames.References(path).Any(AutoCadNames.IsLibrary);

        private void RewriteProjectFiles()
        {
            bool central = _files.Values.Any(f =>
                f.Elements("ManagePackageVersionsCentrally")
                    .Any(e => e.Value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase))
            );
            var converted = new SortedSet<string>(_cad.SelectMany(ImportedBy), StringComparer.OrdinalIgnoreCase);

            // Asked before any file is changed.
            Dictionary<string, ProjectNeeds> needs = _cad.ToDictionary(
                p => p,
                NeedsOf,
                StringComparer.OrdinalIgnoreCase
            );
            Dictionary<string, List<ProjectReport>> reports = _files.Keys.ToDictionary(
                f => f,
                ReportsFor,
                StringComparer.OrdinalIgnoreCase
            );
            // Removed at the end: projects of one folder share their packages.config.
            var configs = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach ((string path, ProjectFile file) in _files)
            {
                string copy = _copy.Map(path);
                if (copy == null)
                {
                    continue;
                }

                var changes = new List<string>();
                var notes = new List<Finding>();
                if (converted.Contains(path))
                {
                    foreach (ProjectReferenceItem reference in file.References().ToList())
                    {
                        if (IsBuiltAgainst(file, reference))
                        {
                            Finding built = Note(
                                Relative(copy),
                                $"The library {reference.Name} was built against AutoCAD."
                            );
                            built.Kind = FindingKind.OutsidePlan;
                            built.Name = reference.Name;
                            built.Advice = Explainer.BuiltAgainstAdvice;
                            notes.Add(built);
                        }
                        else if (reference.IsAutoCadCom)
                        {
                            notes.Add(Note(Relative(copy), $"The COM reference {reference.Name} was taken out."));
                        }
                    }

                    ProjectRewriter.TakeOutBuildSteps(file, false, changes);
                    ProjectRewriter.ChangeReferences(file, changes, central);
                    ProjectRewriter.ChangeUsings(file, changes);
                    foreach (string name in ProjectRewriter.TakeOutComReferences(file, changes))
                    {
                        Finding com = Note(Relative(copy), $"The COM reference {name} was taken out.");
                        com.Kind = FindingKind.Setup;
                        com.Name = name;
                        com.Advice = Explainer.ComReferenceAdvice;
                        notes.Add(com);
                    }
                }
                else
                {
                    // Not built here, but who builds the copy is not to write into the original by it.
                    ProjectRewriter.TakeOutBuildSteps(file, true, changes);
                }

                ProjectRewriter.TakeOutOutputPaths(file, Path.GetDirectoryName(copy), _copy.Output, changes);

                MovePaths(file, path, copy, changes);
                if (file.IsProject && LiesAbove(copy))
                {
                    ProjectRewriter.LeaveOutside(file, changes);
                }

                if (converted.Contains(path))
                {
                    if (file.IsOldStyle)
                    {
                        string config = Path.Combine(Path.GetDirectoryName(copy), "packages.config");
                        ProjectRewriter.ToSdkStyle(file, ProjectRewriter.Packages(config), changes);
                        configs.Add(config);
                    }

                    ProjectRewriter.ChangeFramework(file, changes);
                    if (needs.TryGetValue(path, out ProjectNeeds need))
                    {
                        ProjectRewriter.Complete(file, need, changes, central);
                    }
                }

                file.Save(copy);
                foreach (ProjectReport report in reports[path])
                {
                    report.Changes.AddRange(file.IsProject ? changes : changes.Select(c => $"{Relative(copy)}: {c}"));
                }

                // A finding is said once, at the first project that has the file.
                (reports[path].FirstOrDefault()?.Findings ?? _report.Findings).AddRange(notes);
            }

            foreach (string config in configs)
            {
                File.Delete(config);
            }
        }

        // Whether the patterns of an SDK-style project would take what is in _outside with its own files.
        private bool LiesAbove(string project) =>
            Path.GetDirectoryName(project).Equals(_copy.Output, StringComparison.OrdinalIgnoreCase)
            && _copy.Files.Any(f => ToolCopy.IsInside(_copy.Map(f), Path.Combine(_copy.Output, "_outside")));

        private List<ProjectReport> ReportsFor(string file) =>
            _projects
                .Where(p => ImportedBy(p).Contains(file, StringComparer.OrdinalIgnoreCase))
                .Select(p => Relative(_copy.Map(p)))
                .Select(path => _report.Projects.First(r => r.Path == path))
                .ToList();

        // A path that means something else from the copy, or that leads out of it, is written anew: to the file of the
        // copy, or to the original's.
        private void MovePaths(ProjectFile file, string original, string copy, List<string> changes)
        {
            string from = Path.GetDirectoryName(original);
            string to = Path.GetDirectoryName(copy);
            foreach ((string item, string value, Action<string> set) in file.Paths().ToList())
            {
                bool wildcard = value.IndexOfAny(new[] { '*', '?' }) >= 0;
                string start = wildcard ? BeforeWildcard(value) : value;
                string full = file.Resolve(start);
                if (full == null)
                {
                    continue;
                }

                string meant = file.Resolve(start, to);
                string mapped = _copy.Map(full);
                string rest = wildcard ? value.Substring(start == "." ? 0 : start.Length).TrimStart('\\', '/') : null;
                string With(string path) => wildcard ? path + "\\" + rest : path;
                if (mapped != null)
                {
                    if (!mapped.Equals(meant, StringComparison.OrdinalIgnoreCase))
                    {
                        set(With(Path.GetRelativePath(to, mapped).Replace('/', '\\')));
                    }
                }
                else if (
                    (
                        !full.Equals(meant, StringComparison.OrdinalIgnoreCase)
                        || (!Path.IsPathRooted(value.Trim()) && !ToolCopy.IsInside(meant, _copy.Output))
                    ) && (File.Exists(full) || Directory.Exists(full))
                )
                {
                    set(With(full));
                    changes.Add($"{item} {value.Trim()} is read from the original's place, {full}.");
                }
            }

            // A file taken alone names its own folder in properties: the original's, where its neighbours are.
            if (_copy.IsAlone(original))
            {
                foreach (XText text in file.Document.DescendantNodes().OfType<XText>().ToList())
                {
                    if (ProjectRewriter.Writes.Contains(text.Parent?.Name.LocalName))
                    {
                        continue;
                    }

                    text.Value = text.Value.Replace(
                        "$(MSBuildThisFileDirectory)",
                        from + "\\",
                        StringComparison.OrdinalIgnoreCase
                    );
                }
            }
        }

        private ProjectNeeds NeedsOf(string project)
        {
            var needs = new ProjectNeeds();
            foreach (
                ProjectReferenceItem reference in ImportedBy(project)
                    .SelectMany(f => _files[f].References())
                    .Where(r => r.Item == "Reference")
            )
            {
                needs.Wpf |=
                    reference.Name
                        is "PresentationFramework"
                            or "PresentationCore"
                            or "WindowsBase"
                            or "System.Xaml"
                            or "AdWindows"
                            or "AcWindows"
                            or "WindowsFormsIntegration";
                needs.WindowsForms |= reference.Name is "System.Windows.Forms" or "WindowsFormsIntegration";
            }

            foreach (string source in SourcesOf(project))
            {
                string extension = Path.GetExtension(source).ToLowerInvariant();
                if (extension == ".xaml")
                {
                    needs.Wpf = true;
                }
                else if (extension == ".cs" && _code.TryGetValue(_copy.Map(source), out Rewritten code))
                {
                    needs.Wpf |= UsesWpf(code.Text);
                    needs.WindowsForms |= UsesWindowsForms(code.Text);
                }
                else if (extension == ".resx")
                {
                    needs.BinaryResources |= Regex.IsMatch(
                        File.ReadAllText(source),
                        @"<data[^>]*mimetype\s*=\s*""application/x-microsoft\.net\.object|<data[^>]*type\s*=\s*""System\.(Drawing|Windows)|ResXFileRef[^<]*<value>[^<;]*;(?!\s*System\.String)"
                    );
                }
            }

            return needs;
        }

        private static bool UsesWpf(string code) =>
            Regex.IsMatch(
                code,
                @"\busing\s+System\.Windows(\s*;|\.(Controls|Media|Input|Data|Markup|Shapes|Documents)\b)"
            );

        private static bool UsesWindowsForms(string code) =>
            code.Contains("System.Windows.Forms", StringComparison.Ordinal);

        // A solution names its projects by path: those that lie elsewhere in the copy are named where they are.
        private void RewriteSolutions()
        {
            foreach (
                string original in _copy
                    .Files.Where(f => Path.GetExtension(f).ToLowerInvariant() is ".sln" or ".slnx")
                    .ToList()
            )
            {
                string copy = _copy.Map(original);
                SourceText source = SourceText.Read(copy);
                if (source == null)
                {
                    continue;
                }

                string text = Regex.Replace(source.Text, @"""([^""\r\n]+\.csproj)""", match =>
                {
                    string full = Path.GetFullPath(
                        match.Groups[1].Value.Replace('\\', Path.DirectorySeparatorChar),
                        Path.GetDirectoryName(original)
                    );
                    string mapped = _copy.Map(full);
                    return mapped == null || ToolCopy.IsInside(full, _copy.Root)
                        ? match.Value
                        : "\"" + Path.GetRelativePath(Path.GetDirectoryName(copy), mapped) + "\"";
                });
                if (text != source.Text)
                {
                    source.Write(copy, text);
                }
            }
        }

        // What MSBuild and NuGet would take from above the output folder is stopped at it; sources alone get a project.
        private void WriteStops()
        {
            var utf8 = new UTF8Encoding(false);
            foreach (
                string name in new[] { "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props" }
            )
            {
                string path = Path.Combine(_copy.Output, name);
                if (!File.Exists(path))
                {
                    File.WriteAllText(
                        path,
                        "<!-- Written by the OpenCAD2D converter: nothing from the folders above is taken. -->\n<Project />\n",
                        utf8
                    );
                }
            }

            if (_projects.Count > 0 || _code.Count == 0)
            {
                return;
            }

            string name0 = Path.GetFileNameWithoutExtension(
                _report.Input.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                    ? _report.Input
                    : _report.Input + ".csproj"
            );
            string project = Path.Combine(_copy.Output, name0 + ".csproj");
            bool info = _copy.Files.Any(f =>
                Path.GetFileName(f).Equals("AssemblyInfo.cs", StringComparison.OrdinalIgnoreCase)
            );
            File.WriteAllText(
                project,
                "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>"
                    + ProjectRewriter.Framework
                    + "</TargetFramework>\n"
                    + (_code.Values.Any(c => UsesWpf(c.Text)) ? "    <UseWPF>true</UseWPF>\n" : string.Empty)
                    + (
                        _code.Values.Any(c => UsesWindowsForms(c.Text))
                            ? "    <UseWindowsForms>true</UseWindowsForms>\n"
                            : string.Empty
                    )
                    + (info ? "    <GenerateAssemblyInfo>false</GenerateAssemblyInfo>\n" : string.Empty)
                    + "    <OpenCAD2DDir Condition=\"'$(OpenCAD2DDir)' == ''\">$(LOCALAPPDATA)\\Programs\\OpenCAD2D\\</OpenCAD2DDir>\n"
                    + "  </PropertyGroup>\n  <ItemGroup>\n    <Reference Include=\"OpenCAD2D.Mgd\">\n"
                    + "      <HintPath>$(OpenCAD2DDir)\\OpenCAD2D.Mgd.dll</HintPath>\n      <Private>False</Private>\n"
                    + "    </Reference>\n  </ItemGroup>\n</Project>\n",
                utf8
            );
            _report.Projects.Add(
                new ProjectReport
                {
                    Path = Relative(project),
                    Converted = true,
                    Changes = { "Project written for the sources." },
                }
            );
        }

        private static Finding Note(string file, string message) =>
            new Finding
            {
                Kind = FindingKind.Note,
                File = file,
                Message = message,
            };

        private void AddCodeNotes()
        {
            Dictionary<string, ProjectReport> owners = Owners();
            foreach ((string copy, Rewritten code) in _code)
            {
                ProjectReport owner = owners.GetValueOrDefault(copy)
                    ?? (_projects.Count == 0 ? _report.Projects.FirstOrDefault() : null);
                foreach (CodeNote note in code.Notes)
                {
                    (FindingKind kind, string advice, string name, string message) = note.Kind switch
                    {
                        CodeNoteKind.StringChanged => (
                            FindingKind.Note,
                            null,
                            null,
                            $"The string \"{note.Text}\" is a name of AutoCAD's and was changed."
                        ),
                        CodeNoteKind.StringLeft => (
                            FindingKind.Note,
                            null,
                            null,
                            $"The string \"{note.Text}\" names Autodesk and was left as it is."
                        ),
                        CodeNoteKind.NameLeft => (FindingKind.Note, null, null, $"{note.Text} was left as it is."),
                        CodeNoteKind.Native => (
                            FindingKind.OutsidePlan,
                            Explainer.NativeAdvice,
                            note.Text,
                            $"A function of {note.Text} is called."
                        ),
                        CodeNoteKind.FailsOnNet8 => (
                            FindingKind.Net8,
                            Explainer.DomainAdvice,
                            note.Text,
                            $"{note.Text} builds and fails when it runs."
                        ),
                        CodeNoteKind.Com => (
                            FindingKind.OutsidePlan,
                            Explainer.ComAdvice,
                            note.Text,
                            $"AutoCAD is reached by COM, \"{note.Text}\"."
                        ),
                        _ => ((FindingKind, string, string, string))
                            (
                                FindingKind.OutsidePlan,
                                Explainer.ProgramAdvice,
                                "acad.exe",
                                $"\"{note.Text}\" looks for or starts AutoCAD."
                            ),
                    };
                    (owner?.Findings ?? _report.Findings).Add(
                        new Finding
                        {
                            Kind = kind,
                            File = Relative(copy),
                            Line = note.Line,
                            Column = 1,
                            Name = name,
                            Message = message,
                            Advice = advice,
                        }
                    );
                }
            }
        }

        private string FindOpenCad2D()
        {
            IEnumerable<string> folders =
                _options.OpenCAD2DFolder != null
                    ? new[] { Path.GetFullPath(_options.OpenCAD2DFolder) }
                    : new[]
                    {
                        AppContext.BaseDirectory,
                        Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                            "Programs",
                            "OpenCAD2D"
                        ),
                    };
            return folders.FirstOrDefault(f => File.Exists(Path.Combine(f, "OpenCAD2D.Mgd.dll")));
        }

        private IEnumerable<string> AutoCadLibraries()
        {
            if (_libraries.Count > 0)
            {
                return _libraries;
            }

            // None named by the tool: those of an installed AutoCAD, where there is one.
            return InstalledLibraries();
        }

        private static IEnumerable<string> InstalledLibraries()
        {
            string installed = InstalledAutoCad();
            return installed == null
                ? Array.Empty<string>()
                : new[] { "acdbmgd.dll", "acmgd.dll", "accoremgd.dll", "AdWindows.dll", "AcWindows.dll" }
                    .Select(n => Path.Combine(installed, n))
                    .Where(File.Exists);
        }

        // The folder of the newest AutoCAD the registry names (R24.0 is 2021), on whatever drive it is.
        private static string InstalledAutoCad()
        {
            if (!OperatingSystem.IsWindows())
            {
                return null;
            }

            using RegistryKey all = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Autodesk\AutoCAD");
            foreach (
                string release in (all?.GetSubKeyNames() ?? Array.Empty<string>()).OrderByDescending(
                    n => n,
                    StringComparer.OrdinalIgnoreCase
                )
            )
            {
                using RegistryKey versions = all.OpenSubKey(release);
                foreach (string product in versions.GetSubKeyNames().OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
                {
                    using RegistryKey key = versions.OpenSubKey(product);
                    if (
                        key?.GetValue("AcadLocation") is string folder
                        && File.Exists(Path.Combine(folder, "acdbmgd.dll"))
                    )
                    {
                        return folder;
                    }
                }
            }

            return null;
        }

        // The projects asked for and those they refer to, of those that were converted.
        private List<ProjectReport> ToBuild()
        {
            List<ProjectReport> converted = _report.Projects.Where(p => p.Converted).ToList();
            if (_asked == null || _asked.Count == 0)
            {
                return converted;
            }

            var asked = new SortedSet<string>(_asked, StringComparer.OrdinalIgnoreCase);
            var pending = new Queue<string>(asked);
            while (pending.Count > 0)
            {
                string project = pending.Dequeue();
                if (_projects.Contains(project))
                {
                    foreach (string other in ReferencedBy(project).Where(asked.Add))
                    {
                        pending.Enqueue(other);
                    }
                }
            }

            var paths = new HashSet<string>(
                asked.Select(_copy.Map).Where(a => a != null).Select(Relative),
                StringComparer.OrdinalIgnoreCase
            );
            return converted.Where(p => paths.Contains(p.Path)).ToList();
        }

        private void Build()
        {
            List<ProjectReport> wanted = ToBuild();
            if (!_options.Build)
            {
                _report.NotBuilt = "Nothing was built, as asked: what is missing is not known before a build.";
                return;
            }

            if (wanted.Count == 0)
            {
                _report.NotBuilt = "No project of the copy uses AutoCAD, so nothing was built.";
                return;
            }

            string openCad2D = FindOpenCad2D();
            string lack =
                openCad2D == null
                    ? "OpenCAD2D.Mgd.dll was not found (--opencad2d names its folder), so nothing was built."
                    : ToolBuild.Lack();
            if (lack != null)
            {
                _report.NotBuilt = lack;
                _report.NotBuiltByLack = true;
                return;
            }

            LibraryNames acad = LibraryNames.Read(AutoCadLibraries());
            if (!acad.Any)
            {
                _report.Findings.Add(
                    Note(
                        null,
                        "AutoCAD's libraries were not found, so a name that OpenCAD2D.Mgd lacks is taken to be AutoCAD's: a misspelled name of yours can be among them."
                    )
                );
            }

            var explainer = new Explainer(
                LibraryNames.Read(new[] { Path.Combine(openCad2D, "OpenCAD2D.Mgd.dll") }),
                acad
            );
            _progress(BuildWarning);
            var seen = new HashSet<BuildError>();
            int at = 0;
            foreach (ProjectReport project in wanted)
            {
                _progress($"Building {++at} of {wanted.Count}: {project.Path}");
                string path = Path.Combine(_copy.Output, project.Path);
                if (BuildGuard.Refusal(path, _copy.Output, ToolBuild.Properties(openCad2D)) is GuardRefusal refusal)
                {
                    project.Builds = false;
                    Finding refused = Note(project.Path, "Not built: " + Cure(path, refusal, openCad2D));
                    refused.Kind = FindingKind.Setup;
                    refused.Advice = Explainer.GuardAdvice;
                    project.Findings.Add(refused);
                    continue;
                }

                (bool succeeded, List<BuildError> errors) = ToolBuild.Build(path, openCad2D);
                project.Builds = succeeded;
                bool own = false;
                foreach (BuildError error in errors)
                {
                    string of = Relative(Path.GetFullPath(error.Project));
                    ProjectReport report = _report.Projects.FirstOrDefault(p =>
                        p.Path.Equals(of, StringComparison.OrdinalIgnoreCase)
                    ) ?? project;
                    own |= report == project;

                    // A project referred to gives its errors at every build of those that refer to it: said once.
                    if (!seen.Add(error))
                    {
                        continue;
                    }

                    string file = Path.GetFullPath(error.File, Path.GetDirectoryName(path));
                    string left = _code.TryGetValue(file, out Rewritten code)
                        ? code.Notes.FirstOrDefault(n => n.Kind == CodeNoteKind.NameLeft && n.Line == error.Line).Text
                        : null;
                    Finding finding = explainer.Explain(error.Code, error.Message, _cadFiles.Contains(file), left);
                    finding.File = Relative(file);
                    finding.Line = error.Line;
                    finding.Column = error.Column;
                    report.Findings.Add(finding);
                }

                if (!succeeded && !own)
                {
                    project.Findings.Add(Note(project.Path, "Not built: a project it refers to does not build."));
                }
            }
        }

        // Takes out of the copy what a project is refused for, until MSBuild finds nothing more that leads out, so that
        // who builds the copy by hand does not write outside it either. Says what was found and what was done.
        private string Cure(string project, GuardRefusal refusal, string openCad2D)
        {
            var said = new StringBuilder(refusal.Why);
            var taken = new List<string>();
            for (int round = 0; refusal?.TakeOut != null && round < 8; round++)
            {
                int before = taken.Count;
                foreach (
                    string path in new[] { refusal.Project }.Concat(
                        BuildGuard
                            .Imports(refusal.Project, ToolBuild.Properties(openCad2D))
                            .Where(i => ToolCopy.IsInside(i, _copy.Output))
                    )
                )
                {
                    if (ProjectFile.Load(path) is ProjectFile file)
                    {
                        taken.AddRange(refusal.TakeOut(file).Select(t => $"{t} in {Relative(path)}"));
                        file.Save(path);
                    }
                }

                if (taken.Count == before)
                {
                    break;
                }

                refusal = BuildGuard.Refusal(project, _copy.Output, ToolBuild.Properties(openCad2D));
            }

            if (taken.Count > 0)
            {
                said.Append(" Taken out of the copy and kept there as comments: ")
                    .Append(string.Join("; ", taken))
                    .Append('.');
            }

            said.Append(
                refusal == null
                    ? " The copy now stays inside itself: build it with dotnet build, and add a place inside the copy where one is wanted."
                    : " The copy still leads there, so do not build it as it is: "
                        + (taken.Count > 0 ? refusal.Why : "change what is named above.")
            );
            return said.ToString();
        }

        private string Relative(string path) =>
            ToolCopy.IsInside(path, _copy.Output) ? Path.GetRelativePath(_copy.Output, path).Replace('\\', '/') : path;

        private static void Sort(List<Finding> findings)
        {
            List<Finding> sorted = findings
                .OrderBy(f => f.File, StringComparer.Ordinal)
                .ThenBy(f => f.Line)
                .ThenBy(f => f.Column)
                .ThenBy(f => f.Code, StringComparer.Ordinal)
                .ThenBy(f => f.Message, StringComparer.Ordinal)
                .ToList();
            findings.Clear();
            findings.AddRange(sorted);
        }
    }
}
