using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using Xunit;

namespace OpenCAD2D.Converter
{
    /// <summary>The original is never written to, however the output is spelled and whatever the project files say.</summary>
    public class OriginalTests
    {
        private const string Command = "using Autodesk.AutoCAD.Runtime;\npublic class C { }\n";

        private static string Project(string body = "", string attributes = "") =>
            "<Project Sdk=\"Microsoft.NET.Sdk\""
            + attributes
            + ">\n  <PropertyGroup><TargetFramework>net48</TargetFramework></PropertyGroup>\n"
            + "  <ItemGroup><Reference Include=\"acdbmgd\" /></ItemGroup>\n"
            + body
            + "\n</Project>\n";

        private static ConversionReport Convert(TempFolder folder, string output = null) =>
            ToolConverter.Convert(
                new ConversionOptions
                {
                    Input = folder.Input,
                    Output = output ?? folder.Output,
                    Build = false,
                }
            );

        private static XDocument Copy(TempFolder folder, string file) =>
            XDocument.Load(Path.Combine(folder.Output, file));

        private static void Junction(string link, string target)
        {
            using Process process = Process.Start(
                new ProcessStartInfo("cmd", $"/c mklink /J \"{link}\" \"{target}\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                }
            );
            process.WaitForExit();
            Assert.Equal(0, process.ExitCode);
        }

        [Theory]
        [InlineData("link/out")]
        [InlineData("empty")]
        [InlineData(@"\\?\tool\copy")]
        public void An_output_that_is_inside_by_another_spelling_is_refused(string spelling)
        {
            using var folder = new TempFolder();
            folder.Write("tool/C.cs", Command);
            Directory.CreateDirectory(Path.Combine(folder.Input, "sub"));
            string link = Path.Combine(folder.Root, spelling == "empty" ? "empty" : "link");
            Junction(link, Path.Combine(folder.Input, "sub"));
            string output = spelling.StartsWith(@"\\?\", System.StringComparison.Ordinal)
                ? @"\\?\" + Path.Combine(folder.Input, "copy")
                : Path.Combine(folder.Root, spelling.Replace('/', '\\'));
            string before = folder.Fingerprint("tool");
            try
            {
                ConversionReport report = Convert(folder, output);

                Assert.Equal(2, report.ExitCode);
                Assert.Equal(before, folder.Fingerprint("tool"));
            }
            finally
            {
                Directory.Delete(link);
            }
        }

        [Theory]
        [InlineData(
            "<Target Name=\"Gen\" BeforeTargets=\"Build\"><WriteLinesToFile File=\"..\\tool\\x.txt\" Lines=\"x\" /></Target>"
        )]
        [InlineData("<Target Name=\"Gen\" BeforeTargets=\"BeforeBuild\"><Exec Command=\"tool.exe\" /></Target>")]
        [InlineData("<PropertyGroup><PreBuildEvent>echo x&gt;x.txt</PreBuildEvent></PropertyGroup>")]
        [InlineData(
            "<Target Name=\"Where\" BeforeTargets=\"Build\"><PropertyGroup><OutDir>C:\\x\\</OutDir></PropertyGroup></Target>"
        )]
        public void Nothing_of_the_tool_runs_in_a_build_of_a_converted_project(string body)
        {
            using var folder = new TempFolder();
            folder.Write("tool/T.csproj", Project(body));
            folder.Write("tool/C.cs", Command);

            ProjectReport project = Assert.Single(Convert(folder).Projects);

            Assert.DoesNotContain(Copy(folder, "T.csproj").Descendants(), e =>
                e.Name.LocalName is "Target" or "PreBuildEvent"
            );
            Assert.Contains(project.Changes, c => c.Contains("taken out, not run", System.StringComparison.Ordinal));
        }

        [Fact]
        public void A_target_that_is_asked_for_by_name_stays_empty()
        {
            using var folder = new TempFolder();
            folder.Write(
                "tool/T.csproj",
                Project(
                    "<Target Name=\"Gen\"><Exec Command=\"x\" /></Target>\n<Target Name=\"Says\" DependsOnTargets=\"Gen\"><Message Text=\"x\" /></Target>"
                )
            );
            folder.Write("tool/C.cs", Command);

            Convert(folder);
            var targets = Copy(folder, "T.csproj").Descendants("Target").ToList();

            Assert.Equal(new[] { "Gen", "Says" }, targets.Select(t => (string)t.Attribute("Name")));
            Assert.Empty(targets[0].Elements());
        }

        [Fact]
        public void A_project_not_converted_loses_a_step_that_climbs_out_and_an_output_outside()
        {
            using var folder = new TempFolder();
            folder.Write(
                "tool/P.csproj",
                "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup><OutputPath>C:\\x\\</OutputPath></PropertyGroup>\n  <Target Name=\"Out\" AfterTargets=\"Build\"><Exec Command=\"xcopy a ..\\..\\tool\\\" /></Target>\n</Project>\n"
            );

            Convert(folder);
            XDocument copy = Copy(folder, "P.csproj");

            Assert.DoesNotContain(copy.Descendants(), e => e.Name.LocalName is "Target" or "OutputPath");
        }

        [Fact]
        public void An_output_named_from_the_folder_of_a_file_above_is_in_the_copy()
        {
            using var folder = new TempFolder();
            folder.Write(
                "Directory.Build.props",
                "<Project><PropertyGroup><OutDir>$(MSBuildThisFileDirectory)artifacts\\</OutDir></PropertyGroup></Project>\n"
            );
            folder.Write("tool/T.csproj", Project());
            folder.Write("tool/C.cs", Command);

            Convert(folder);

            Assert.Contains("$(MSBuildThisFileDirectory)artifacts", folder.Read("copy/Directory.Build.props"));
        }

        [Fact]
        public void An_import_of_an_import_goes_along_where_it_has_to_change()
        {
            using var folder = new TempFolder();
            folder.Write("build/a.props", "<Project><Import Project=\"b.props\" /></Project>\n");
            folder.Write(
                "build/b.props",
                "<Project><Target Name=\"W\" AfterTargets=\"Build\"><Touch Files=\"x\" /></Target></Project>\n"
            );
            folder.Write("tool/T.csproj", Project("<Import Project=\"..\\build\\a.props\" />"));
            folder.Write("tool/C.cs", Command);

            Convert(folder);

            Assert.Contains("Taken out", folder.Read("copy/_outside/_files/build/b.props"));
            // The one that imports it goes along too: the original's would import the original's.
            Assert.True(folder.Has("copy/_outside/_files/build/a.props"));
            Assert.Contains("_outside\\_files\\build\\a.props", folder.Read("copy/T.csproj"));
        }

        [Theory]
        [InlineData("<ProjectReference Include=\"..\\P.csproj\" />")]
        [InlineData("<Compile Include=\"..\\**\\*.cs\" />")]
        public void A_folder_that_holds_the_input_is_not_copied(string item)
        {
            using var folder = new TempFolder();
            folder.Write("P.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
            folder.Write("tool/T.csproj", Project("<ItemGroup>" + item + "</ItemGroup>"));
            folder.Write("tool/C.cs", Command);

            ConversionReport report = Convert(folder);

            Assert.Contains("Convert that folder instead", report.Refusal);
            Assert.False(Directory.Exists(folder.Output));
        }

        [Fact]
        public void Of_a_folder_that_holds_the_input_the_files_of_a_pattern_are_taken_alone()
        {
            using var folder = new TempFolder();

            // Nothing from above the input: the temporary folder may itself lie in a repository.
            folder.Write("tool/Directory.Build.props", "<Project />\n");
            folder.Write("tool/Directory.Build.targets", "<Project />\n");
            folder.Write("tool/Directory.Packages.props", "<Project />\n");
            folder.Write("Info.cs", "using Autodesk.AutoCAD.Runtime;\n");
            folder.Write("other/big.cs", "x");
            folder.Write("tool/T.csproj", Project("<ItemGroup><Compile Include=\"..\\*.cs\" /></ItemGroup>"));
            folder.Write("tool/C.cs", Command);

            ConversionReport report = Convert(folder);
            string name = Path.GetFileName(folder.Root);

            Assert.Null(report.Refusal);
            Assert.Equal("using OpenCAD2D.Runtime;\n", folder.Read($"copy/_outside/_files/{name}/Info.cs"));
            Assert.Contains($"_outside\\_files\\{name}\\*.cs", folder.Read("copy/T.csproj"));
            Assert.Single(
                Directory.GetFiles(Path.Combine(folder.Output, "_outside"), "*", SearchOption.AllDirectories)
            );
        }

        [Fact]
        public void The_patterns_of_a_project_at_the_top_leave_outside_alone()
        {
            using var folder = new TempFolder();
            folder.Write("common/Common.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
            folder.Write(
                "tool/T.csproj",
                Project("<ItemGroup><ProjectReference Include=\"..\\common\\Common.csproj\" /></ItemGroup>")
            );
            folder.Write("tool/C.cs", Command);

            Convert(folder);

            Assert.Contains("_outside\\**</DefaultItemExcludes>", folder.Read("copy/T.csproj"));
            Assert.DoesNotContain("DefaultItemExcludes", folder.Read("copy/_outside/common/Common.csproj"));
        }

        [Fact]
        public void Pages_a_project_lists_are_not_taken_twice_and_a_picture_named_by_a_resource_is_known()
        {
            using var folder = new TempFolder();
            folder.Write("tool/T.csproj", Project("<ItemGroup><Page Include=\"V.xaml\" /></ItemGroup>"));
            folder.Write("tool/V.xaml", "<Grid />\n");
            folder.Write("tool/C.cs", Command);
            folder.Write(
                "tool/R.resx",
                "<root><data name=\"p\" type=\"System.Resources.ResXFileRef, System.Windows.Forms\"><value>p.png;System.Drawing.Bitmap, System.Drawing</value></data></root>\n"
            );

            Convert(folder);
            string text = folder.Read("copy/T.csproj");

            Assert.Contains("<EnableDefaultPageItems>false</EnableDefaultPageItems>", text);
            Assert.Contains("Include=\"System.Resources.Extensions\"", text);
        }

        [Theory]
        // Two characters of code page 932 whose second byte is 5C, "\", and one whose second byte is 7B, "{".
        [InlineData("var s = \"\u0095\\\"; Autodesk.AutoCAD.Geometry.Point2d p;")]
        [InlineData("var c = '\u0095\\'; Autodesk.AutoCAD.Geometry.Point2d p;")]
        [InlineData("var s = $\"\u0083{\"; Autodesk.AutoCAD.Geometry.Point2d p;")]
        public void The_second_byte_of_a_double_byte_character_is_not_read_as_code(string code) =>
            Assert.Equal(code.Replace("Autodesk.AutoCAD", "OpenCAD2D"), CodeRewriter.CSharp(code, 932).Text);

        [Fact]
        public void The_lines_of_one_message_of_NuGet_are_one_error_and_a_call_that_will_throw_is_kept()
        {
            string output = string.Join(
                "\n",
                "T.csproj : error NU1102: Unable to find package A [T.csproj]",
                "T.csproj : error NU1102:   - Found 1 version(s) in here [T.csproj]",
                "C.cs(3,5): warning SYSLIB0006: 'Thread.Abort()' is obsolete [T.csproj]",
                "C.cs(4,5): warning CS0168: unused [T.csproj]"
            );

            var errors = ToolBuild.Parse(output, "T.csproj");

            Assert.Equal(new[] { "NU1102", "SYSLIB0006" }, errors.Select(e => e.Code));
            Assert.Equal("Unable to find package A - Found 1 version(s) in here", errors[0].Message);
            var none = LibraryNames.Read(new string[0]);
            Assert.Equal(
                FindingKind.Net8,
                new Explainer(none, none).Explain("SYSLIB0006", errors[1].Message, true).Kind
            );
        }

        [Fact]
        public void A_name_of_Autodesk_left_in_the_code_is_outside_the_plan_under_its_whole_name()
        {
            var none = LibraryNames.Read(new string[0]);

            Finding finding = new Explainer(none, none).Explain(
                "CS0246",
                "The type or namespace name 'Autodesk' could not be found",
                true,
                "Autodesk.Civil.DatabaseServices.Alignment"
            );

            Assert.Equal(FindingKind.OutsidePlan, finding.Kind);
            Assert.Equal("Autodesk.Civil.DatabaseServices.Alignment", finding.Name);
        }
    }
}
