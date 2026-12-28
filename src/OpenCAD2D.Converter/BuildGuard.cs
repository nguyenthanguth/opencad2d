using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace OpenCAD2D.Converter
{
    /// <summary>
    /// Asks MSBuild, which runs no target for it, what a project of the copy means before it is built: where it would
    /// write, which projects it builds with it and what it imports. A value that comes through a property, a condition or
    /// an imported file the converter did not change is seen here as the build would see it.
    /// </summary>
    internal static class BuildGuard
    {
        private static readonly string[] Projects = { "ProjectReference" };

        private static readonly string[] Copied = { "None", "Content", "EmbeddedResource", "Compile" };

        /// <summary>
        /// Why a project is not to be built, because the build could write outside the copy; null where it can be built.
        /// </summary>
        /// <param name="project">The project file of the copy.</param>
        /// <param name="copy">The folder of the copy.</param>
        /// <param name="properties">The properties the build is given, as <c>-p:Name=Value</c>.</param>
        public static string Refusal(string project, string copy, IReadOnlyList<string> properties)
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
                    return $"it builds {path}, which is not in the copy.";
                }

                string why = Check(path, copy, properties, pending);
                if (why != null)
                {
                    return why;
                }
            }

            return null;
        }

        private static string Check(
            string project,
            string copy,
            IReadOnlyList<string> properties,
            Queue<string> referred
        )
        {
            string name = Path.GetFileName(project);
            var ask = new List<string>
            {
                "-getProperty:" + string.Join(",", ProjectRewriter.Writes.Concat(Machine)),
                "-getItem:" + string.Join(",", Projects.Concat(Copied)),
            };
            (int exit, string output) = ToolBuild.MsBuild(project, properties.Concat(ask));
            if (exit != 0)
            {
                // What cannot be asked about is not run.
                string first = output.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
                return $"MSBuild could not read {name}: {first}";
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
                    return $"{name} would write to {Full(value, folder)} ({property}), outside the copy.";
                }
            }

            JsonElement items = json.RootElement.GetProperty("Items");
            foreach (JsonElement item in items.GetProperty("ProjectReference").EnumerateArray())
            {
                referred.Enqueue(item.GetProperty("FullPath").GetString());
            }

            string outDir = Full(Value("OutDir").Length > 0 ? Value("OutDir") : ".", folder);
            foreach (string kind in Copied)
            {
                foreach (JsonElement item in items.GetProperty(kind).EnumerateArray())
                {
                    string Metadata(string key) =>
                        item.TryGetProperty(key, out JsonElement value) ? value.GetString() : string.Empty;
                    if (Metadata("CopyToOutputDirectory") is "" or "Never")
                    {
                        continue;
                    }

                    foreach (string target in new[] { Metadata("Link"), Metadata("TargetPath") })
                    {
                        if (target.Length > 0 && !ToolCopy.IsInside(Full(target, outDir), copy))
                        {
                            return $"{name} would copy {Metadata("Identity")} to {Full(target, outDir)}, outside the copy.";
                        }
                    }
                }
            }

            // What the machine's own SDK, NuGet packages and Visual Studio bring is not the tool's.
            var machine = Machine
                .Select(Value)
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
            foreach (string import in Imports(project, properties))
            {
                if (machine.Any(m => ToolCopy.IsInside(import, m)) || ProjectFile.Load(import) is not ProjectFile file)
                {
                    continue;
                }

                if (ProjectRewriter.Acting(file) is string acting)
                {
                    return $"{name} imports {import}, whose {acting} the converter did not take out.";
                }
            }

            return null;
        }

        private static readonly string[] Machine = { "NetCoreRoot", "NuGetPackageRoot" };

        // The files MSBuild imports, as it names them in the project written out whole.
        private static List<string> Imports(string project, IReadOnlyList<string> properties)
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
