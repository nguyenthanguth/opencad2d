using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using OpenCAD2D.Plugins;
using Xunit;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// The code and the commands of docs/presenter/from-autocad.md, each block marked <c>&lt;!-- test: name --&gt;</c>:
    /// built, run and loaded as the guide says.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class FromAutoCadGuideTests : IDisposable
    {
        private readonly BuiltTool _built = new BuiltTool();

        public void Dispose() => _built.Dispose();

        private static string Guide =>
            Path.Combine(GeneratedTests.Library, "..", "..", "docs", "presenter", "from-autocad.md");

        // The marked blocks by name, their indent taken off.
        private static Dictionary<string, string> Blocks()
        {
            string text = File.ReadAllText(Guide).Replace("\r", "");
            return Regex
                .Matches(text, "( *)<!-- test: (\\w+) -->\n *```\\w+\n(.*?)\n *```", RegexOptions.Singleline)
                .ToDictionary(
                    m => m.Groups[2].Value,
                    m =>
                        string.Join(
                            "\n",
                            m.Groups[3]
                                .Value.Split('\n')
                                .Select(l => l.StartsWith(m.Groups[1].Value) ? l.Substring(m.Groups[1].Length) : l)
                        )
                );
        }

        [Fact]
        public void EveryCodeBlockOfTheGuide_IsMarkedForATest()
        {
            string text = File.ReadAllText(Guide);

            Assert.Equal(Regex.Matches(text, "```").Count / 2, Blocks().Count);
            Assert.Equal(
                new[] { "bundle", "convert", "launch", "project", "test", "tool" },
                Blocks().Keys.OrderBy(k => k, StringComparer.Ordinal)
            );
        }

        [Fact]
        public void TheGuidesTool_BuildsAsItsProjectSays_ItsTestPasses_AndItsBundleLoads()
        {
            Dictionary<string, string> blocks = Blocks();
            _built.Write("src/Posts/Posts.csproj", blocks["project"]);
            _built.Write("src/Posts/PostCommands.cs", blocks["tool"]);
            // The test project as the guide describes it in words.
            string tests = File.ReadAllText(
                    Path.Combine(SampleToolsTests.Examples, "BoltRows.Tests", "BoltRows.Tests.csproj")
                )
                .Replace("..\\BoltRows\\BoltRows.csproj", "..\\Posts\\Posts.csproj");
            _built.Write("src/Posts.Tests/Posts.Tests.csproj", tests);
            _built.Write("src/Posts.Tests/PostTests.cs", blocks["test"]);
            string at = Path.GetDirectoryName(_built.At("src", "Posts.Tests", "x"));

            string said = Run(
                at,
                0,
                "test",
                "-c",
                "Release",
                "-warnaserror",
                "-nodeReuse:false",
                "-p:OpenCAD2DDir=" + AppContext.BaseDirectory.TrimEnd('\\', '/')
            );
            Assert.Contains("Passed!", said);

            // The bundle, in a folder of bundles, loaded at start.
            _built.Write("bundles/Posts.bundle/PackageContents.xml", blocks["bundle"]);
            File.Copy(
                Path.Combine(at, "bin", "Release", "net8.0-windows", "Posts.dll"),
                _built.At("bundles", "Posts.bundle", "Contents", "Posts.dll")
            );
            using CadPluginManager manager = _built.Manager();
            manager.BundleFolders.Add(Path.GetDirectoryName(_built.At("bundles", "x")));
            CadCommandSession session = BuiltTool.Session(manager);
            manager.LoadAtStart();

            Assert.Contains("Post of 114 mm placed.", Tool.Type(session, "POST", "0,0"));
            Tool.AssertEnded(session);
        }

        [Fact]
        public void TheGuidesConvertCommand_MakesACopyThatBuilds()
        {
            Dictionary<string, string> blocks = Blocks();
            string[] words = Regex
                .Matches(blocks["convert"], "\"([^\"]*)\"|(\\S+)")
                .Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)
                .ToArray();
            Assert.Equal("%LOCALAPPDATA%\\Programs\\OpenCAD2D\\OpenCAD2D.Converter.exe", words[0]);
            Assert.Equal(3, words.Length);

            // The guide's tool as it was before it was moved: AutoCAD's names alone, a project of .NET Framework.
            string source = Regex.Replace(blocks["tool"], "(?s)#else.*?#endif\n", "").Replace("#if AUTOCAD\n", "");
            _built.Write("Stairs/PostCommands.cs", source);
            _built.Write(
                "Stairs/Stairs.csproj",
                "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net48</TargetFramework>"
                    + "</PropertyGroup><ItemGroup><Reference Include=\"acdbmgd\"><Private>false</Private></Reference>"
                    + "<Reference Include=\"acmgd\"><Private>false</Private></Reference></ItemGroup></Project>"
            );
            string input = Path.GetDirectoryName(_built.At("Stairs", "x"));
            string output = input + "-opencad2d";

            // The converter beside these tests, with the library beside it, as the installed one has it.
            Run(input, 0, Path.Combine(AppContext.BaseDirectory, "OpenCAD2D.Converter.dll"), input, output);

            Assert.True(File.Exists(Path.Combine(output, "conversion-report.md")));
            Assert.Contains(
                "using OpenCAD2D.DatabaseServices;",
                File.ReadAllText(Path.Combine(output, "PostCommands.cs"))
            );
        }

        [Fact]
        public void TheGuidesLaunchProfile_AndAutoCadChoose_AreThoseOfTheSample()
        {
            Dictionary<string, string> blocks = Blocks();
            string sample = Path.Combine(SampleToolsTests.Examples, "BoltRows");

            Assert.Equal(
                File.ReadAllText(Path.Combine(sample, "Properties", "launchSettings.json")).Replace("\r", "").Trim(),
                blocks["launch"].Trim()
            );
            Assert.Equal(Choose(File.ReadAllText(Path.Combine(sample, "BoltRows.csproj"))), Choose(blocks["project"]));
        }

        private static string Choose(string project) =>
            XElement.Parse(project).Element("Choose").ToString(SaveOptions.DisableFormatting);

        private static string Run(string folder, int exit, params string[] arguments)
        {
            var start = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = folder,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            foreach (string argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }

            using Process process = Process.Start(start);
            System.Threading.Tasks.Task<string> errors = process.StandardError.ReadToEndAsync();
            string output = process.StandardOutput.ReadToEnd();
            Assert.True(process.WaitForExit(300_000), "dotnet did not end");
            Assert.True(process.ExitCode == exit, "exit " + process.ExitCode + "\n" + output + errors.Result);
            return output;
        }
    }
}
