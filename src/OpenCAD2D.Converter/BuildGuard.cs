using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace OpenCAD2D.Converter
{
    /// <summary>
    /// Why a project is not built, the project file of the copy it lies in, and what takes it out of a project file: it
    /// gives each thing it took out, in words. Null where there is nothing that can be taken out.
    /// </summary>
    internal sealed record GuardRefusal(string Why, string Project, Func<ProjectFile, List<string>> TakeOut = null);

    /// <summary>
    /// Asks MSBuild, which runs no target for it, what a project of the copy means before it is built: where it would
    /// write, which projects it builds with it and what it imports. A value that comes through a property, a condition or
    /// an imported file the converter did not change is seen here as the build would see it.
    /// </summary>
    internal static class BuildGuard
    {
        private static readonly string[] Destinations =
        {
            "Link",
            "TargetPath",
            "DestinationSubDirectory",
            "DestinationSubPath",
        };

        /// <summary>
        /// Why a project is not to be built, because the build could write outside the copy; null where it can be built.
        /// </summary>
        /// <param name="project">The project file of the copy.</param>
        /// <param name="copy">The folder of the copy.</param>
        /// <param name="properties">The properties the build is given, as <c>-p:Name=Value</c>.</param>
        public static GuardRefusal Refusal(string project, string copy, IReadOnlyList<string> properties)
        {
            var pending = new Queue<string>();
            var seen = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            pending.Enqueue(project);
            while (pending.Count > 0)
            {
                string path = pending.Dequeue();
                if (!seen.Add(path))
                {
                    continue;
                }

                if (!ToolCopy.IsInside(path, copy))
                {
                    return new GuardRefusal($"it builds {path}, which is not in the copy.", project, file =>
                        TakeOutReferences(file, copy)
                    );
                }

                GuardRefusal why = Check(path, copy, properties, pending);
                if (why != null)
                {
                    return why;
                }
            }

            return null;
        }

        private static GuardRefusal Check(
            string project,
            string copy,
            IReadOnlyList<string> properties,
            Queue<string> referred
        )
        {
            string name = Path.GetFileName(project);
            var ask = new List<string>
            {
                "-getProperty:" + string.Join(",", ProjectRewriter.Writes),
                "-getItem:ProjectReference,"
                    + string.Join(",", ProjectRewriter.CopiedWhereAsked.Concat(ProjectRewriter.CopiedAlways)),
            };
            (int exit, string output) = ToolBuild.MsBuild(project, properties.Concat(ask));
            if (exit != 0)
            {
                // What cannot be asked about is not run.
                string first = output.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
                return new GuardRefusal($"MSBuild could not read {name}: {first}", project);
            }

            // Warnings may come before and after what was asked for, which stands between braces on lines of their own.
            string[] lines = output.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
            int open = Array.IndexOf(lines, "{");
            int close = Array.LastIndexOf(lines, "}");
            using JsonDocument json = JsonDocument.Parse(string.Join("\n", lines[open..(close + 1)]));
            JsonElement values = json.RootElement.GetProperty("Properties");
            string Value(string property) => values.GetProperty(property).GetString() ?? string.Empty;
            string folder = Path.GetDirectoryName(project);
            string Full(string value, string from) =>
                Path.GetFullPath(value.Replace('\\', Path.DirectorySeparatorChar), from);

            foreach (string property in ProjectRewriter.Writes)
            {
                // ErrorLog may have its version after a comma.
                string value = Value(property).Split(',')[0].Trim();
                if (value.Length > 0 && !ToolCopy.IsInside(Full(value, folder), copy))
                {
                    return new GuardRefusal(
                        $"{name} would write to {Full(value, folder)} ({property}), outside the copy.",
                        project,
                        file => TakeOutProperty(file, property, copy)
                    );
                }
            }

            JsonElement items = json.RootElement.GetProperty("Items");
            foreach (JsonElement item in items.GetProperty("ProjectReference").EnumerateArray())
            {
                referred.Enqueue(item.GetProperty("FullPath").GetString());
            }

            string outDir = Full(Value("OutDir").Length > 0 ? Value("OutDir") : ".", folder);
            foreach (string kind in ProjectRewriter.CopiedWhereAsked.Concat(ProjectRewriter.CopiedAlways))
            {
                bool asked = ProjectRewriter.CopiedWhereAsked.Contains(kind);
                foreach (JsonElement item in items.GetProperty(kind).EnumerateArray())
                {
                    string Metadata(string key) =>
                        item.TryGetProperty(key, out JsonElement value) ? value.GetString() : string.Empty;
                    if (asked && Metadata("CopyToOutputDirectory") is "" or "Never")
                    {
                        continue;
                    }

                    // A reference that is not copied has no place of its own to be copied to.
                    foreach (string target in Destinations.Skip(asked ? 0 : 2).Select(Metadata))
                    {
                        if (target.Length > 0 && !ToolCopy.IsInside(Full(target, outDir), copy))
                        {
                            return new GuardRefusal(
                                $"{name} would copy {Metadata("Identity")} to {Full(target, outDir)}, outside the copy.",
                                project,
                                file => TakeOutLinks(file, outDir, copy)
                            );
                        }
                    }
                }
            }

            // What the machine's own SDK, NuGet packages and Visual Studio bring is not the tool's. The folders are asked
            // of the machine, never of the project, which may name any.
            var machine = ToolBuild
                .MachineFolders()
                .Concat(
                    new[]
                    {
                        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                        Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                            "Microsoft",
                            "MSBuild"
                        ),
                    }
                )
                .Where(m => m.Length > 0)
                .ToList();
            foreach (string import in Imports(project, properties).Prepend(project))
            {
                if (machine.Any(m => ToolCopy.IsInside(import, m)) && !ToolCopy.IsInside(import, copy))
                {
                    continue;
                }

                if (ProjectFile.Load(import) is ProjectFile file && ProjectRewriter.Acting(file) is string acting)
                {
                    return new GuardRefusal(
                        import == project
                            ? $"{name} holds a {acting}, which the converter did not take out."
                            : $"{name} imports {import}, whose {acting} the converter did not take out.",
                        project,
                        import == project ? TakeOutSteps : copied => TakeOutImports(copied, import, copy)
                    );
                }
            }

            return null;
        }

        private static List<string> TakeOutSteps(ProjectFile file)
        {
            var taken = new List<string>();
            ProjectRewriter.TakeOutBuildSteps(file, false, taken);
            return taken;
        }

        // A property that names where the build writes, and those its value is made of that lead out.
        private static List<string> TakeOutProperty(ProjectFile file, string property, string copy)
        {
            var taken = new List<string>();
            var names = new Queue<string>();
            names.Enqueue(property);

            // MSBuild makes OutDir of OutputPath, and that of BaseOutputPath.
            if (property == "OutDir")
            {
                names.Enqueue("OutputPath");
                names.Enqueue("BaseOutputPath");
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (names.Count > 0)
            {
                string name = names.Dequeue();
                if (!seen.Add(name))
                {
                    continue;
                }

                foreach (XElement element in file.Elements(name).ToList())
                {
                    if (element.Parent?.Name.LocalName != "PropertyGroup")
                    {
                        continue;
                    }

                    // The one the build writes to goes; what it is made of only where that itself leads out.
                    if (name != property && !LeadsOut(file, element.Value, copy))
                    {
                        continue;
                    }

                    Used(element.Value).ForEach(names.Enqueue);
                    taken.Add($"{name} {element.Value.Trim()}");
                    ProjectFile.TakeOut(element);
                }
            }

            return taken;
        }

        private static List<string> TakeOutReferences(ProjectFile file, string copy)
        {
            var taken = new List<string>();
            var properties = new List<string>();
            foreach (XElement element in file.Elements("ProjectReference").ToList())
            {
                string include = (string)element.Attribute("Include") ?? string.Empty;
                if (LeadsOut(file, include, copy))
                {
                    properties.AddRange(Used(include));
                    taken.Add($"ProjectReference {include}");
                    ProjectFile.TakeOut(element);
                }
            }

            TakeOutMadeOf(file, properties, copy, taken);
            return taken;
        }

        // The properties a taken-out path was made of, where they themselves lead out.
        private static void TakeOutMadeOf(ProjectFile file, List<string> properties, string copy, List<string> taken)
        {
            foreach (string property in properties.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                foreach (XElement element in file.Elements(property).ToList())
                {
                    if (element.Parent?.Name.LocalName == "PropertyGroup" && LeadsOut(file, element.Value, copy))
                    {
                        taken.Add($"{property} {element.Value.Trim()}");
                        ProjectFile.TakeOut(element);
                    }
                }
            }
        }

        // The items that would be copied to a place outside the copy. A source file only shown under another name (its
        // Link) is not copied, and stays.
        private static List<string> TakeOutLinks(ProjectFile file, string outDir, string copy)
        {
            var taken = new List<string>();
            foreach (
                XElement element in file
                    .Document.Descendants()
                    .Where(e =>
                        ProjectRewriter.CopiedWhereAsked.Concat(ProjectRewriter.CopiedAlways).Contains(e.Name.LocalName)
                    )
                    .ToList()
            )
            {
                if (
                    element.Name.LocalName == "Compile"
                    && element.Attribute("CopyToOutputDirectory") == null
                    && ProjectFile.Child(element, "CopyToOutputDirectory") == null
                )
                {
                    continue;
                }

                string to = Destinations
                    .Select(n => (string)element.Attribute(n) ?? ProjectFile.Child(element, n))
                    .FirstOrDefault(v =>
                        v != null
                        && LeadsOut(file, Path.Combine(outDir, Regex.Replace(v.Trim(), @"%\(\w+\)", "x")), copy)
                    );
                if (to != null)
                {
                    taken.Add($"{element.Name.LocalName} {(string)element.Attribute("Include")} to {to}");
                    ProjectFile.TakeOut(element);
                }
            }

            return taken;
        }

        private static List<string> TakeOutImports(ProjectFile file, string import, string copy)
        {
            var taken = new List<string>();
            var properties = new List<string>();
            foreach (XElement element in file.Elements("Import").ToList())
            {
                string value = (string)element.Attribute("Project");
                // One of MSBuild's own folders is not the tool's, though what it names cannot be told either.
                if (
                    value != null
                    && element.Attribute("Sdk") == null
                    && !Used(value)
                        .Any(p => p.StartsWith("MSBuild", StringComparison.Ordinal) && p != "MSBuildThisFileDirectory")
                    && (file.Resolve(value) ?? import).Equals(import, StringComparison.OrdinalIgnoreCase)
                )
                {
                    properties.AddRange(Used(value));
                    taken.Add($"Import {value}");
                    ProjectFile.TakeOut(element);
                }
            }

            TakeOutMadeOf(file, properties, copy, taken);
            return taken;
        }

        private static List<string> Used(string value) =>
            Regex.Matches(value, @"\$\((\w+)\)").Select(m => m.Groups[1].Value).ToList();

        // Whether a value names a place outside the copy, or cannot be told where it leads.
        private static bool LeadsOut(ProjectFile file, string value, string copy) =>
            file.Resolve(value) is string full ? !ToolCopy.IsInside(full, copy) : value.Trim().Length > 0;

        // The files MSBuild imports, as it names them in the project written out whole.
        internal static List<string> Imports(string project, IReadOnlyList<string> properties)
        {
            string whole = Path.Combine(Path.GetTempPath(), "opencad2d-converter-" + Guid.NewGuid().ToString("N"));
            try
            {
                ToolBuild.MsBuild(project, properties.Append("-preprocess:" + whole));
                return File.Exists(whole)
                    ? File.ReadLines(whole)
                        .Where(l => Path.IsPathFullyQualified(l) && File.Exists(l))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .Where(l => !l.Equals(project, StringComparison.OrdinalIgnoreCase))
                        .ToList()
                    : new List<string>();
            }
            finally
            {
                File.Delete(whole);
            }
        }
    }
}
