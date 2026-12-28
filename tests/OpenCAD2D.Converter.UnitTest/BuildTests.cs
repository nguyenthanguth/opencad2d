using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Converter
{
    /// <summary>
    /// The copy built by the SDK, against two small libraries made here: one in place of AutoCAD's acdbmgd and one in place
    /// of OpenCAD2D.Mgd with less in it, so that nothing hangs on how much of the real one is there.
    /// </summary>
    [Trait("Category", "Slow")]
    public class BuildTests : IClassFixture<BuildTests.Libraries>
    {
        private readonly Libraries _libraries;

        public BuildTests(Libraries libraries) => _libraries = libraries;

        public sealed class Libraries : System.IDisposable
        {
            private readonly TempFolder _folder = new TempFolder();

            public Libraries()
            {
                Acad = Build(
                    "acdbmgd",
                    "namespace Autodesk.AutoCAD.DatabaseServices {\n  public class Line { public double Length => 1; public double Area => 0; public void Explode(int i) { } }\n  public class Table { }\n  public class Solid3d { }\n}\n"
                );
                Ours = Build(
                    "OpenCAD2D.Mgd",
                    "namespace OpenCAD2D.DatabaseServices {\n  public class Line { public double Length => 1; public void Explode() { } }\n}\n"
                );
            }

            public string Acad { get; }

            public string Ours { get; }

            private string Build(string name, string source)
            {
                string project = _folder.Write(
                    $"{name}/{name}.csproj",
                    "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup>\n</Project>\n"
                );
                _folder.Write($"{name}/{name}.cs", source);
                foreach (string stop in new[] { "Directory.Build.props", "Directory.Build.targets" })
                {
                    _folder.Write($"{name}/{stop}", "<Project/>");
                }

                (bool succeeded, var errors) = ToolBuild.Build(project, _folder.Root);
                Assert.True(succeeded, string.Join("\n", errors));
                return Path.Combine(_folder.Root, name, "bin", "Debug", "net8.0", name + ".dll");
            }

            public void Dispose() => _folder.Dispose();
        }

        private (ConversionReport Report, TempFolder Folder) Convert(string code)
        {
            var folder = new TempFolder();
            folder.Write(
                "tool/Tool.csproj",
                $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup><TargetFramework>net48</TargetFramework></PropertyGroup>\n  <ItemGroup>\n    <Reference Include=\"acdbmgd\"><HintPath>{_libraries.Acad}</HintPath></Reference>\n  </ItemGroup>\n</Project>\n"
            );
            folder.Write("tool/Commands.cs", code);
            foreach (string stop in new[] { "Directory.Build.props", "Directory.Build.targets" })
            {
                folder.Write($"tool/{stop}", "<Project/>");
            }

            var options = new ConversionOptions
            {
                Input = folder.Input,
                Output = folder.Output,
                OpenCAD2DFolder = Path.GetDirectoryName(_libraries.Ours),
            };
            return (ToolConverter.Convert(options), folder);
        }

        [Fact]
        public void A_tool_whose_names_are_all_there_builds()
        {
            (ConversionReport report, TempFolder folder) = Convert(
                "using Autodesk.AutoCAD.DatabaseServices;\npublic class C { public double F() => new Line().Length; }\n"
            );
            using (folder)
            {
                Assert.Null(report.NotBuilt);
                Assert.True(Assert.Single(report.Projects).Builds, ReportText.ToMarkdown(report));
                Assert.Equal(0, report.ExitCode);
            }
        }

        [Fact]
        public void The_errors_of_the_build_are_told_apart_by_file_and_line()
        {
            (ConversionReport report, TempFolder folder) = Convert(
                string.Join(
                    "\n",
                    "using Autodesk.AutoCAD.DatabaseServices;",
                    "public class C {",
                    "  public void F(Line line) {",
                    "    var a = line.Area;",
                    "    var b = line.Area + line.Nonsense;",
                    "    line.Explode(1);",
                    "    Table t = null;",
                    "    Solid3d s = null;",
                    "    var d = System.Runtime.InteropServices.Marshal.GetActiveObject(\"x\");",
                    "    System.AppDomain.CreateDomain(\"y\");",
                    "    var e = typo;",
                    "  }",
                    "}"
                )
            );
            using (folder)
            {
                ProjectReport project = Assert.Single(report.Projects);
                Assert.False(project.Builds);
                Assert.Equal(1, report.ExitCode);
                Assert.Equal(
                    new[]
                    {
                        (4, FindingKind.Missing, "Line.Area"),
                        (5, FindingKind.Missing, "Line.Area"),
                        (5, FindingKind.Source, "Line.Nonsense"),
                        (6, FindingKind.Missing, "Explode (another form)"),
                        (7, FindingKind.Missing, "Table"),
                        (8, FindingKind.OutsidePlan, "Solid3d"),
                        (9, FindingKind.Net8, "Marshal.GetActiveObject"),
                        (10, FindingKind.Net8, "AppDomain.CreateDomain"),
                        (11, FindingKind.Source, "typo"),
                    },
                    project.Findings.Where(f => f.Kind != FindingKind.Note).Select(f => (f.Line, f.Kind, f.Name))
                );
                Assert.All(project.Findings, f => Assert.Equal("Commands.cs", f.File));
                Assert.Equal(("Line.Area", 2), (report.Wanted[0].Name, report.Wanted[0].Count));
            }
        }

        [Theory]
        [InlineData("<PropertyGroup><Where>{0}\\deploy\\</Where><OutputPath>$(Where)</OutputPath></PropertyGroup>")]
        [InlineData("<PropertyGroup><AssemblyName>..\\..\\..\\..\\tool\\a</AssemblyName></PropertyGroup>")]
        [InlineData(
            "<ItemGroup><None Include=\"a.txt\" CopyToOutputDirectory=\"Always\" Link=\"..\\..\\..\\..\\tool\\b.txt\" /></ItemGroup>"
        )]
        [InlineData(
            "<PropertyGroup><Lib>{0}\\..\\lib</Lib></PropertyGroup>\n  <ItemGroup><ProjectReference Include=\"$(Lib)\\L.csproj\" /></ItemGroup>"
        )]
        public void A_build_that_would_write_outside_the_copy_is_not_run(string body)
        {
            using var folder = new TempFolder();
            folder.Write("lib/L.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
            folder.Write("tool/a.txt", "a");

            (ConversionReport report, string before) = Build(folder, body.Replace("{0}", folder.Input));

            ProjectReport project = Assert.Single(report.Projects);
            Assert.False(project.Builds);
            Assert.Equal(1, report.ExitCode);
            Assert.StartsWith("Not built: ", Assert.Single(project.Findings, f => f.Kind == FindingKind.Setup).Message);
            Assert.Equal(before, folder.Fingerprint("tool") + folder.Fingerprint("lib"));
        }

        // Each of these wrote into the original: nothing of it reaches the build.
        [Theory]
        [InlineData(
            "tool/nuget.config",
            "<configuration><config><add key=\"globalPackagesFolder\" value=\"{0}\\pk\" /></config></configuration>\n"
        )]
        [InlineData("tool/Directory.Build.rsp", "-p:OutDir={0}\\rsp\\\n")]
        public void The_settings_beside_a_tool_do_not_lead_a_build_out(string file, string text)
        {
            using var folder = new TempFolder();
            folder.Write(file, text.Replace("{0}", folder.Input));

            (ConversionReport report, string before) = Build(folder, string.Empty);

            Assert.True(Assert.Single(report.Projects).Builds, ReportText.ToMarkdown(report));
            Assert.Equal(before, folder.Fingerprint("tool"));
        }

        private (ConversionReport Report, string Before) Build(TempFolder folder, string body)
        {
            folder.Write(
                "tool/Tool.csproj",
                $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup><TargetFramework>net48</TargetFramework></PropertyGroup>\n  <ItemGroup><Reference Include=\"acdbmgd\" /></ItemGroup>\n  {body}\n</Project>\n"
            );
            folder.Write("tool/Commands.cs", "public class C { }\n");
            string before =
                folder.Fingerprint("tool")
                + (Directory.Exists(Path.Combine(folder.Root, "lib")) ? folder.Fingerprint("lib") : string.Empty);
            var options = new ConversionOptions
            {
                Input = folder.Input,
                Output = folder.Output,
                OpenCAD2DFolder = Path.GetDirectoryName(_libraries.Ours),
            };
            return (ToolConverter.Convert(options), before);
        }
    }
}
