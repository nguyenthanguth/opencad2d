using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// The package OpenCAD2D.Mgd as it would be published: what it holds, and that a new project restores it from a local
    /// folder and builds the tool its readme shows.
    /// </summary>
    public sealed class PackageTests : IDisposable
    {
        private readonly BuiltTool _built = new BuiltTool();

        public void Dispose() => _built.Dispose();

        private static string Root => Path.GetFullPath(Path.Combine(GeneratedTests.Library, "..", ".."));

        private static string Configuration =>
            AppContext.BaseDirectory.Contains(
                Path.DirectorySeparatorChar + "Release" + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase
            )
                ? "Release"
                : "Debug";

        // The packages of Mgd and of what it depends on, made of what is built.
        private string Pack()
        {
            string feed = Path.GetDirectoryName(_built.At("feed", "x"));

            foreach (string project in new[] { "OpenCAD2D.Remote", "OpenCAD2D.Core", "OpenCAD2D.Mgd" })
            {
                Dotnet(
                    Root,
                    "pack",
                    Path.Combine("src", project, project + ".csproj"),
                    "--no-build",
                    "-c",
                    Configuration,
                    "-o",
                    feed
                );
            }

            return feed;
        }

        private static string[] Blocks(string markdown, string language) =>
            Regex
                .Matches(
                    File.ReadAllText(markdown).Replace("\r", ""),
                    "```" + language + "\n(.*?)```",
                    RegexOptions.Singleline
                )
                .Select(m => m.Groups[1].Value)
                .ToArray();

        [Fact]
        public void ThePackage_HoldsNoDllOfTheApp_AndANewProjectBuildsTheReadmesTool()
        {
            string feed = Pack();
            string package = Assert.Single(Directory.GetFiles(feed, "OpenCAD2D.Mgd.*.nupkg"));
            string version = Path.GetFileNameWithoutExtension(package).Substring("OpenCAD2D.Mgd.".Length);

            using (ZipArchive zip = ZipFile.OpenRead(package))
            {
                string[] names = zip.Entries.Select(e => e.FullName).ToArray();
                Assert.Equal(
                    new[] { "lib/net8.0-windows7.0/OpenCAD2D.Mgd.dll", "lib/net8.0-windows7.0/OpenCAD2D.Mgd.xml" },
                    names.Where(n => n.StartsWith("lib/") || n.EndsWith(".dll") || n.EndsWith(".exe")).OrderBy(n => n)
                );
                Assert.Contains("PACKAGE.md", names);
                Assert.Contains("icon.png", names);

                using var reader = new StreamReader(zip.GetEntry("OpenCAD2D.Mgd.nuspec").Open());
                string nuspec = reader.ReadToEnd();
                Assert.Contains("<dependency id=\"OpenCAD2D.Core\" version=\"[" + version + "]\"", nuspec);
                Assert.Contains("include=\"All\"", nuspec);
                Assert.Contains("<license type=\"expression\">MIT</license>", nuspec);
                Assert.Contains("<readme>PACKAGE.md</readme>", nuspec);
                Assert.Contains("<tags>autocad migration cad dwg</tags>", nuspec);
                Assert.Contains("Not affiliated with Autodesk.", nuspec);
                Assert.Contains("Microsoft.WindowsDesktop.App", nuspec);
            }

            string readme = Path.Combine(GeneratedTests.Library, "PACKAGE.md");
            string tool = Path.GetDirectoryName(_built.At("tool", "x"));
            string project = Assert.Single(Blocks(readme, "xml"));
            var named = new Regex("(Include=\"OpenCAD2D.Mgd\" Version=\")[0-9.]+(\")");
            Assert.Matches(named, project);
            File.WriteAllText(Path.Combine(tool, "Hello.csproj"), named.Replace(project, "${1}" + version + "${2}"));
            File.WriteAllText(Path.Combine(tool, "Commands.cs"), Assert.Single(Blocks(readme, "csharp")));

            // OpenCAD2D's packages from the folder just packed, the rest from the machine's own cache, nothing from the web.
            string cache = Environment.GetEnvironmentVariable("NUGET_PACKAGES")
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
            File.WriteAllText(
                Path.Combine(tool, "nuget.config"),
                "<configuration><packageSources><clear/><add key=\"feed\" value=\""
                    + feed
                    + "\"/><add key=\"cache\" value=\""
                    + cache
                    + "\"/></packageSources><packageSourceMapping><packageSource key=\"feed\">"
                    + "<package pattern=\"OpenCAD2D.*\"/></packageSource><packageSource key=\"cache\">"
                    + "<package pattern=\"*\"/></packageSource></packageSourceMapping></configuration>"
            );

            Dotnet(
                tool,
                "build",
                "-warnaserror",
                "-p:RestorePackagesPath=" + Path.GetDirectoryName(_built.At("packages", "x")),
                "-p:RestoreFallbackFolders="
            );

            string[] made = Directory
                .GetFiles(Path.Combine(tool, "bin"), "*.dll", SearchOption.AllDirectories)
                .Select(Path.GetFileName)
                .ToArray();
            Assert.Equal(new[] { "Hello.dll" }, made);
            // Nor the fonts and patterns of the app.
            Assert.Empty(Directory.GetFiles(Path.Combine(tool, "bin"), "*.pat", SearchOption.AllDirectories));
        }

        private static void Dotnet(string folder, params string[] arguments)
        {
            var start = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = folder,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            foreach (string argument in arguments.Append("-nodeReuse:false"))
            {
                start.ArgumentList.Add(argument);
            }

            using Process process = Process.Start(start);
            System.Threading.Tasks.Task<string> errors = process.StandardError.ReadToEndAsync();
            string output = process.StandardOutput.ReadToEnd();
            Assert.True(process.WaitForExit(300_000), "dotnet did not end");
            Assert.True(process.ExitCode == 0, output + errors.Result);
        }
    }
}
