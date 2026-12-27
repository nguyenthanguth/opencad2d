using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// The third-party notices (<c>src/OpenCAD2D.Core/THIRD-PARTY-NOTICES.md</c>, installed beside the app and shown by
    /// ABOUT): every package a shipped project takes files of has a section that names it and its version, as the restore
    /// resolved them (<c>obj/project.assets.json</c>).
    /// </summary>
    public sealed class ThirdPartyNoticesTests
    {
        private static readonly string[] ShippedProjects =
        {
            "OpenCAD2D.App",
            "OpenCAD2D.Core",
            "OpenCAD2D.Mcp",
            "OpenCAD2D.Remote",
            "OpenCAD2D.Rendering",
            "OpenCAD2D.Viewer",
            "OpenCAD2D.Wpf",
        };

        private static string Root()
        {
            for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
            {
                if (File.Exists(Path.Combine(folder.FullName, "OpenCAD2D.slnx")))
                {
                    return folder.FullName;
                }
            }

            throw new InvalidOperationException("The folder of OpenCAD2D.slnx is not above the tests.");
        }

        // The sections of the file: each ## heading outside a fence with all that follows it.
        private static List<string> Sections()
        {
            var sections = new List<string>();
            bool fenced = false;

            foreach (
                string line in File.ReadAllText(Path.Combine(Root(), "src", "OpenCAD2D.Core", "THIRD-PARTY-NOTICES.md"))
                    .Replace("\r\n", "\n")
                    .Split('\n')
            )
            {
                if (line.StartsWith("```", StringComparison.Ordinal))
                {
                    fenced = !fenced;
                }

                if (!fenced && line.StartsWith("## ", StringComparison.Ordinal))
                {
                    sections.Add(line);
                }
                else if (sections.Count > 0)
                {
                    sections[sections.Count - 1] += "\n" + line;
                }
            }

            return sections;
        }

        // The packages a project's output holds files of: those with a runtime or native file. A package of the build alone
        // (an analyzer, a targets file, "_._") leaves nothing behind.
        private static IEnumerable<string> Shipped(string project)
        {
            string file = Path.Combine(Root(), "src", project, "obj", "project.assets.json");

            using (JsonDocument assets = JsonDocument.Parse(File.ReadAllText(file)))
            {
                var found = new List<string>();

                foreach (JsonProperty target in assets.RootElement.GetProperty("targets").EnumerateObject())
                {
                    foreach (JsonProperty library in target.Value.EnumerateObject())
                    {
                        if (library.Value.GetProperty("type").GetString() != "package")
                        {
                            continue;
                        }

                        bool carries = new[] { "runtime", "native", "runtimeTargets" }.Any(kind =>
                            library.Value.TryGetProperty(kind, out JsonElement files)
                            && files.EnumerateObject().Any(f => !f.Name.EndsWith("_._", StringComparison.Ordinal))
                        );

                        if (carries)
                        {
                            found.Add(library.Name);
                        }
                    }
                }

                return found;
            }
        }

        [Fact]
        public void EveryPackageAShippedProjectTakesFilesOfHasItsSection()
        {
            List<string> sections = Sections();
            var missing = new List<string>();

            // The macOS library of SkiaSharp is restored beside the Windows one and never shipped: the setup and every package
            // of OpenCAD2D are for Windows alone.
            foreach (
                string library in ShippedProjects
                    .SelectMany(Shipped)
                    .Where(l => !l.StartsWith("SkiaSharp.NativeAssets.macOS/", StringComparison.Ordinal))
                    .Distinct()
                    .OrderBy(l => l, StringComparer.Ordinal)
            )
            {
                string[] parts = library.Split('/');
                var named = new Regex("(`" + Regex.Escape(parts[0]) + "`|(?m:^## " + Regex.Escape(parts[0]) + "$))");

                if (!sections.Any(s => named.IsMatch(s) && s.Contains(parts[1])))
                {
                    missing.Add(library);
                }
            }

            Assert.Empty(missing);
        }

        // What no assets file lists: the runtime the self-contained setup carries, the Skia and HarfBuzz inside SkiaSharp's
        // native library, the code of others inside GeometryHelper.dll and the scripts of the help folder.
        [Theory]
        [InlineData("Microsoft.NETCore.App", "License notice for Zlib")]
        [InlineData("Microsoft.WindowsDesktop.App", "Permission is hereby granted")]
        [InlineData("HarfBuzz", "Old MIT")]
        [InlineData("Skia", "Google")]
        [InlineData("Clipper2", "Boost Software License")]
        [InlineData("ACadSharp", "Albert Domenech")]
        [InlineData("Bootstrap", "The Bootstrap Authors")]
        [InlineData("lit-html", "BSD-3-Clause")]
        public void WhatTheSetupCarriesBesidePackagesIsNamed(string name, string words)
        {
            Assert.Contains(Sections(), s => s.Contains(name) && s.Contains(words));
        }
    }
}
