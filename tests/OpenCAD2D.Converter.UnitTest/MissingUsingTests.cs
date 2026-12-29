using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Converter
{
    /// <summary>
    /// The "using" of what AutoCAD has and OpenCAD2D.Mgd does not, against two small libraries made here: AutoCAD's with a
    /// namespace <c>Gadgets</c>, ours without it. The names are made up, so that an installed AutoCAD changes nothing.
    /// </summary>
    [Trait("Category", "Slow")]
    public class MissingUsingTests : IClassFixture<MissingUsingTests.Libraries>
    {
        private const string Gadgets = "using Autodesk.AutoCAD.Gadgets;\n";

        private readonly Libraries _libraries;

        public MissingUsingTests(Libraries libraries) => _libraries = libraries;

        public sealed class Libraries : System.IDisposable
        {
            private readonly TempFolder _folder = new TempFolder();

            public Libraries()
            {
                Acad = Build(
                    "acdbmgd",
                    "namespace Autodesk.AutoCAD.DatabaseServices {\n  public class Line { }\n}\n"
                        + "namespace Autodesk.AutoCAD.Gadgets {\n  public class Gadget { }\n  public class GadgetAttribute : System.Attribute { }\n"
                        + "  public static class Spinning { public static void Spin(this object o) { } }\n"
                        + "  public static class Tools { public static void Sharpen() { } public class Edge { } }\n"
                        + "  public class Widget<T> { }\n  public enum Knob { Left }\n  public delegate void Turned();\n}\n"
                );
                Ours = Build("OpenCAD2D.Mgd", "namespace OpenCAD2D.DatabaseServices {\n  public class Line { }\n}\n");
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

        private (ConversionReport Report, TempFolder Folder) Convert(
            (string Name, string Text)[] files,
            string items = "",
            bool build = false
        )
        {
            var folder = new TempFolder();
            folder.Write(
                "tool/Tool.csproj",
                $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup><TargetFramework>net48</TargetFramework></PropertyGroup>\n  <ItemGroup>\n    <Reference Include=\"acdbmgd\"><HintPath>{_libraries.Acad}</HintPath></Reference>\n  </ItemGroup>\n{items}</Project>\n"
            );
            foreach ((string name, string text) in files)
            {
                folder.Write("tool/" + name, text);
            }

            foreach (string stop in new[] { "Directory.Build.props", "Directory.Build.targets" })
            {
                folder.Write($"tool/{stop}", "<Project/>");
            }

            var options = new ConversionOptions
            {
                Input = folder.Input,
                Output = folder.Output,
                Build = build,
                OpenCAD2DFolder = Path.GetDirectoryName(_libraries.Ours),
            };
            return (ToolConverter.Convert(options), folder);
        }

        private static string Said(ConversionReport report) =>
            string.Join(
                "\n",
                report.Projects.SelectMany(p => p.Findings).Select(f => $"{f.File}({f.Line}) {f.Message}")
            );

        [Fact]
        public void A_using_that_nothing_is_used_of_is_taken_out_and_the_copy_builds()
        {
            (ConversionReport report, TempFolder folder) = Convert(
                new[]
                {
                    (
                        "C.cs",
                        "using Autodesk.AutoCAD.DatabaseServices;\nusing Autodesk.AutoCAD.Gadgets;\n// a Gadget\npublic class C { public string F(Line line) => \"Gadget\"; }\n"
                    ),
                },
                build: true
            );
            using (folder)
            {
                Assert.True(Assert.Single(report.Projects).Builds, ReportText.ToMarkdown(report));
                Assert.Equal(0, report.ExitCode);
                string copy = folder.Read("copy/C.cs");
                Assert.Contains("using OpenCAD2D.DatabaseServices;\n/* taken out", copy);
                Assert.Equal(5, copy.Split('\n').Length);
                Finding note = Assert.Single(report.Projects[0].Findings);
                Assert.Equal((FindingKind.Note, "C.cs", 2), (note.Kind, note.File, note.Line));
                Assert.Contains("taken out", note.Message);
            }
        }

        [Theory]
        [InlineData("public class C { Gadget g; }\n", "Gadget")]
        [InlineData("[Gadget] public class C { }\n", "Gadget")]
        [InlineData("public class C { void F(int i) { i.Spin(); } }\n", "Spin")]
        public void A_using_that_something_is_used_of_is_left_with_a_warning(string code, string name)
        {
            (ConversionReport report, TempFolder folder) = Convert(new[] { ("C.cs", Gadgets + code) });
            using (folder)
            {
                Assert.Equal("using OpenCAD2D.Gadgets;\n" + code, folder.Read("copy/C.cs"));
                Assert.Contains($"it was left: {name} at C.cs(2)", Said(report));
            }
        }

        [Theory]
        // A member of the same name after a dot, a type the tool declares itself, a comment and a string are no use.
        [InlineData("public class C { int F(C c) => c.Gadget; public int Gadget2; }\n")]
        [InlineData("public class Gadget { }\npublic class C { Gadget g; }\n")]
        [InlineData("/* Gadget */ public class C { string s = $\"Spin {1}\"; }\n")]
        public void What_is_not_a_use_of_it_does_not_keep_a_using(string code)
        {
            (ConversionReport report, TempFolder folder) = Convert(new[] { ("C.cs", Gadgets + code) });
            using (folder)
            {
                Assert.StartsWith("/* taken out", folder.Read("copy/C.cs"));
                Assert.Contains("nothing of it is used", Said(report));
            }
        }

        [Theory]
        [InlineData("public class C { Gadget g; }\n", false)]
        [InlineData("public class C { }\n", true)]
        public void A_global_using_counts_for_every_file_of_the_project(string other, bool taken)
        {
            (ConversionReport report, TempFolder folder) = Convert(
                new[] { ("G.cs", "global using Autodesk.AutoCAD.Gadgets;\n"), ("C.cs", other) }
            );
            using (folder)
            {
                Assert.Equal(
                    taken,
                    folder.Read("copy/G.cs").StartsWith("/* taken out", System.StringComparison.Ordinal)
                );
                Assert.Contains(taken ? "taken out" : "Gadget at C.cs(1)", Said(report));
            }
        }

        [Theory]
        [InlineData("using static Autodesk.AutoCAD.Gadgets.Tools;\n", "void F() { Sharpen(); }", false)]
        [InlineData("using static Autodesk.AutoCAD.Gadgets.Tools;\n", "void F(C c) { c.Sharpen(); }", true)]
        [InlineData("using G = Autodesk.AutoCAD.Gadgets;\n", "G.Gadget g;", false)]
        [InlineData("using G = Autodesk.AutoCAD.Gadgets.Gadget;\n", "G g;", false)]
        [InlineData("using G = Autodesk.AutoCAD.Gadgets;\n", "int G2;", true)]
        public void A_using_static_and_an_alias_are_judged_by_what_they_bring(string directive, string body, bool taken)
        {
            (ConversionReport report, TempFolder folder) = Convert(
                new[] { ("C.cs", directive + "public class C { " + body + " }\n") }
            );
            using (folder)
            {
                Assert.Equal(
                    taken,
                    folder.Read("copy/C.cs").StartsWith("/* taken out", System.StringComparison.Ordinal)
                );
                Assert.Contains(taken ? "taken out" : "it was left", Said(report));
            }
        }

        [Fact]
        public void A_namespace_no_library_at_hand_names_is_left_and_said()
        {
            (ConversionReport report, TempFolder folder) = Convert(
                new[] { ("C.cs", "using Autodesk.AutoCAD.Nowhere;\npublic class C { }\n") }
            );
            using (folder)
            {
                Assert.StartsWith("using OpenCAD2D.Nowhere;", folder.Read("copy/C.cs"));
                Assert.Contains("cannot be told", Said(report));
            }
        }

        [Fact]
        public void A_using_item_of_the_project_is_taken_out_where_nothing_of_it_is_used()
        {
            (ConversionReport report, TempFolder folder) = Convert(
                new[] { ("C.cs", "public class C { }\n") },
                "  <ItemGroup><Using Include=\"Autodesk.AutoCAD.Gadgets\" /></ItemGroup>\n",
                build: true
            );
            using (folder)
            {
                Assert.True(Assert.Single(report.Projects).Builds, ReportText.ToMarkdown(report));
                Assert.Contains("nothing of it is used", Said(report));
            }
        }

        [Theory]
        [InlineData("public class B { Gadget g; }\n", false)]
        [InlineData("public class B { }\n", true)]
        public void A_using_item_two_projects_share_counts_for_the_files_of_both(string second, bool taken)
        {
            string project =
                "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <Import Project=\"..\\shared.props\" />\n  <ItemGroup><Reference Include=\"acdbmgd\"><HintPath>"
                + _libraries.Acad
                + "</HintPath></Reference></ItemGroup>\n</Project>\n";
            var folder = new TempFolder();
            folder.Write(
                "tool/shared.props",
                "<Project><ItemGroup><Using Include=\"Autodesk.AutoCAD.Gadgets\" /></ItemGroup></Project>\n"
            );
            folder.Write("tool/a/A.csproj", project);
            folder.Write("tool/a/A.cs", "public class A { }\n");
            folder.Write("tool/b/B.csproj", project);
            folder.Write("tool/b/B.cs", second);

            ConversionReport report = ToolConverter.Convert(
                new ConversionOptions
                {
                    Input = folder.Input,
                    Output = folder.Output,
                    Build = false,
                    OpenCAD2DFolder = Path.GetDirectoryName(_libraries.Ours),
                }
            );

            using (folder)
            {
                string shared = folder.Read("copy/shared.props");
                Assert.Equal(taken, shared.Contains("Taken out", System.StringComparison.Ordinal));
                Assert.Contains(taken ? "taken out" : "Gadget at b/B.cs(1)", Said(report));
            }
        }

        [Fact]
        public void A_namespace_of_xaml_is_taken_out_where_its_prefix_is_not_used()
        {
            const string xaml =
                "<Window xmlns:a=\"clr-namespace:Autodesk.AutoCAD.Gadgets;assembly=acdbmgd\"\n    xmlns:b=\"clr-namespace:Autodesk.AutoCAD.Gadgets\">\n  <b:Gadget />\n</Window>\n";
            (ConversionReport report, TempFolder folder) = Convert(new[] { ("V.xaml", xaml), ("C.cs", Gadgets) });
            using (folder)
            {
                string copy = folder.Read("copy/V.xaml");
                Assert.DoesNotContain("xmlns:a", copy);
                Assert.Contains("xmlns:b=\"clr-namespace:OpenCAD2D.Gadgets\"", copy);
                Assert.Equal(5, copy.Split('\n').Length);
                Assert.Contains("b:Gadget at V.xaml(3)", Said(report));
            }
        }
    }
}
