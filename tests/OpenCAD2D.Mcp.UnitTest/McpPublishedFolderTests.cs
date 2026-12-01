using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// The folder the setup installs: OpenCAD2D.exe and OpenCAD2D.Mcp.exe published into one folder, so one copy of each
    /// shared assembly. The server's packages name System.Text.Json and System.Diagnostics.DiagnosticSource 10, the app's
    /// runtime pack holds 8.0, and the server's publish keeps whichever file is newer, so the app must name the server's
    /// version of each package the runtime has too for the folder to hold it. OpenCAD2D.App.csproj checks the published
    /// folder itself (the task CheckSharedAssemblyVersions of its PublishMcpServer target); this is the same check made on the project files, at every test run.
    /// </summary>
    public class McpPublishedFolderTests
    {
        /// <summary>A package of the server: its id, its version and the assembly version of each dll it brings.</summary>
        private sealed class ServerPackage
        {
            public string Id;
            public string Version;
            public Dictionary<string, Version> Dlls = new Dictionary<string, Version>(StringComparer.OrdinalIgnoreCase);
        }

        private static string FolderOfSolution()
        {
            for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
            {
                if (File.Exists(Path.Combine(folder.FullName, "OpenCAD2D.slnx")))
                {
                    return folder.FullName;
                }
            }
            throw new InvalidOperationException(
                "The folder of OpenCAD2D.slnx is not above " + AppContext.BaseDirectory + "."
            );
        }

        /// <summary>The packages of the server's deps.json (the runtime pack's own entries are not packages), by id.</summary>
        private static List<ServerPackage> ServerPackages()
        {
            string deps = Path.Combine(AppContext.BaseDirectory, "OpenCAD2D.Mcp.deps.json");
            Assert.True(File.Exists(deps), "OpenCAD2D.Mcp.deps.json is not beside the tests: " + deps);
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(deps));
            JsonElement root = document.RootElement;
            var packages = new List<ServerPackage>();

            foreach (JsonProperty library in root.GetProperty("libraries").EnumerateObject())
            {
                if (library.Value.GetProperty("type").GetString() != "package")
                {
                    continue;
                }

                int slash = library.Name.LastIndexOf('/');
                var package = new ServerPackage
                {
                    Id = library.Name.Substring(0, slash),
                    Version = library.Name.Substring(slash + 1),
                };

                foreach (JsonProperty target in root.GetProperty("targets").EnumerateObject())
                {
                    if (
                        target.Value.TryGetProperty(library.Name, out JsonElement entry)
                        && entry.TryGetProperty("runtime", out JsonElement runtime)
                    )
                    {
                        foreach (JsonProperty dll in runtime.EnumerateObject())
                        {
                            package.Dlls[Path.GetFileName(dll.Name)] = Version.Parse(
                                dll.Value.GetProperty("assemblyVersion").GetString()
                            );
                        }
                    }
                }

                packages.Add(package);
            }

            return packages.OrderBy(p => p.Id, StringComparer.Ordinal).ToList();
        }

        /// <summary>The packages OpenCAD2D.App.csproj names, id to version.</summary>
        private static Dictionary<string, string> AppPackages()
        {
            string project = File.ReadAllText(
                Path.Combine(FolderOfSolution(), "src", "OpenCAD2D.App", "OpenCAD2D.App.csproj")
            );
            return Regex
                .Matches(project, "<PackageReference\\s+Include=\"([^\"]+)\"\\s+Version=\"([^\"]+)\"\\s*/>")
                .Cast<Match>()
                .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value, StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        public void The_app_names_every_package_of_the_server_that_the_runtime_holds_in_a_lower_version()
        {
            string runtime = RuntimeEnvironment.GetRuntimeDirectory();
            Dictionary<string, string> named = AppPackages();
            var missing = new List<string>();

            foreach (ServerPackage package in ServerPackages())
            {
                foreach (KeyValuePair<string, Version> dll in package.Dlls)
                {
                    string inRuntime = Path.Combine(runtime, dll.Key);
                    if (
                        File.Exists(inRuntime)
                        && AssemblyName.GetAssemblyName(inRuntime).Version < dll.Value
                        && !named.ContainsKey(package.Id)
                    )
                    {
                        missing.Add(package.Id + " " + package.Version + " (" + dll.Key + " " + dll.Value + ")");
                    }
                }
            }

            Assert.Empty(missing.Distinct().OrderBy(m => m, StringComparer.Ordinal));
        }

        [Fact]
        public void Every_package_the_app_names_is_at_the_version_the_server_needs_when_it_needs_it()
        {
            Dictionary<string, ServerPackage> server = ServerPackages()
                .ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
            var differ = new List<string>();

            foreach (KeyValuePair<string, string> named in AppPackages().OrderBy(n => n.Key, StringComparer.Ordinal))
            {
                if (server.TryGetValue(named.Key, out ServerPackage package) && package.Version != named.Value)
                {
                    differ.Add(named.Key + ": the app names " + named.Value + ", the server needs " + package.Version);
                }
            }

            Assert.Empty(differ);
        }

        [Fact]
        public void The_three_packages_the_setup_needed_are_named()
        {
            Dictionary<string, string> named = AppPackages();

            Assert.Contains("System.Text.Json", named.Keys);
            Assert.Contains("System.Text.Encodings.Web", named.Keys);
            Assert.Contains("System.Diagnostics.DiagnosticSource", named.Keys);
        }
    }
}
