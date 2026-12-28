using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Converter
{
    /// <summary>The copy and its project files; nothing is built.</summary>
    public class ConversionTests
    {
        private const string Command =
            "using Autodesk.AutoCAD.Runtime;\nnamespace Tool { public class C { [CommandMethod(\"X\")] public void X() { } } }\n";

        private static ConversionReport Convert(TempFolder folder, string input = null, string output = null) =>
            ToolConverter.Convert(
                new ConversionOptions
                {
                    Input = input ?? folder.Input,
                    Output = output ?? folder.Output,
                    Build = false,
                }
            );

        private static TempFolder SdkTool()
        {
            var folder = new TempFolder();
            folder.Write(
                "tool/Tool.csproj",
                """
                <Project Sdk="Microsoft.NET.Sdk">
                  <!-- Kept. -->
                  <PropertyGroup Condition="'$(Configuration)' == 'Debug'">
                    <TargetFramework>net48</TargetFramework>
                    <OutputPath>C:\Bundles\Tool.bundle\Contents</OutputPath>
                    <Unknown>stays</Unknown>
                  </PropertyGroup>
                  <ItemGroup>
                    <Reference Include="acdbmgd">
                      <HintPath>..\acad\acdbmgd.dll</HintPath>
                    </Reference>
                    <Reference Include="AdWindows, Version=1.0.0.0"><HintPath>..\acad\AdWindows.dll</HintPath></Reference>
                    <Reference Include="Outside"><HintPath>..\lib\Outside.dll</HintPath></Reference>
                    <Reference Include="System.Management" />
                    <Reference Include="System.Windows.Forms" />
                    <COMReference Include="VBIDE"><Guid>{0002E157-0000-0000-C000-000000000046}</Guid></COMReference>
                    <PackageReference Include="AutoCAD.NET" Version="24.0.0" />
                    <PackageReference Include="Newtonsoft.Json" Version="13.0.3" />
                  </ItemGroup>
                  <PropertyGroup>
                    <PostBuildEvent>xcopy "$(TargetPath)" "C:\Bundles\Tool.bundle" /Y</PostBuildEvent>
                  </PropertyGroup>
                  <Target Name="Deploy" AfterTargets="Build">
                    <Copy SourceFiles="$(TargetPath)" DestinationFolder="C:\Bundles" />
                  </Target>
                </Project>

                """
            );
            folder.Write("tool/Commands.cs", Command);
            folder.Write("tool/bin/Old.dll", "old");
            folder.Write("tool/obj/x.cs", "x");
            folder.Write("tool/.git/config", "x");
            folder.Write("lib/Outside.dll", "not an assembly");
            return folder;
        }

        [Fact]
        public void The_copy_leaves_the_original_as_it_was_and_leaves_out_what_is_built()
        {
            using TempFolder folder = SdkTool();
            string before = folder.Fingerprint("tool");

            ConversionReport report = Convert(folder);

            Assert.Null(report.Refusal);
            // The COM reference of the project is to be replaced by hand.
            Assert.Equal(1, report.ExitCode);
            Assert.Equal("VBIDE", Assert.Single(report.Wanted, w => w.Kind == FindingKind.Setup).Name);
            Assert.Equal(before, folder.Fingerprint("tool"));
            Assert.Equal(Command.Replace("Autodesk.AutoCAD", "OpenCAD2D"), folder.Read("copy/Commands.cs"));
            Assert.False(folder.Has("copy/bin/Old.dll"));
            Assert.False(folder.Has("copy/obj/x.cs"));
            Assert.False(folder.Has("copy/.git/config"));
            Assert.True(folder.Has("copy/conversion-report.md"));
            Assert.True(folder.Has("copy/conversion-report.json"));
        }

        [Fact]
        public void The_project_file_references_the_library_alone_and_runs_nothing_after_the_build()
        {
            using TempFolder folder = SdkTool();

            ProjectReport project = Assert.Single(Convert(folder).Projects);
            string text = folder.Read("copy/Tool.csproj");

            Assert.True(project.Converted);
            Assert.Contains("<!-- Kept. -->", text);
            Assert.Contains("<Unknown>stays</Unknown>", text);
            Assert.Contains("Condition=\"'$(Configuration)' == 'Debug'\"", text);
            Assert.Contains("<TargetFramework>net8.0-windows</TargetFramework>", text);
            Assert.DoesNotContain("net48", text);
            Assert.DoesNotContain("acdbmgd", text);
            Assert.DoesNotContain("AutoCAD.NET", text);
            Assert.DoesNotContain("<OutputPath>", text);
            Assert.Contains("<Reference Include=\"OpenCAD2D.Mgd\">", text);
            Assert.Contains("<HintPath>$(OpenCAD2DDir)\\OpenCAD2D.Mgd.dll</HintPath>", text);
            Assert.Contains("Include=\"Newtonsoft.Json\"", text);
            Assert.Contains("<PackageReference Include=\"System.Management\" Version=\"8.0.0\" />", text);
            Assert.Contains("<UseWPF>true</UseWPF>", text);
            Assert.Contains("<UseWindowsForms>true</UseWindowsForms>", text);
            Assert.Contains("Taken out by the OpenCAD2D converter", text);
            Assert.Contains(Path.Combine(folder.Root, "lib", "Outside.dll"), text);
            Assert.Contains(project.Changes, c =>
                c.StartsWith("PostBuildEvent taken out", System.StringComparison.Ordinal)
            );
            Assert.Contains(project.Changes, c =>
                c.StartsWith("Target Deploy taken out", System.StringComparison.Ordinal)
            );
            System.Xml.Linq.XDocument xml = System.Xml.Linq.XDocument.Parse(text);
            Assert.DoesNotContain(xml.Descendants(), e => e.Name.LocalName is "PostBuildEvent" or "Target");
        }

        [Fact]
        public void An_old_style_project_becomes_an_SDK_one_with_its_files_and_packages()
        {
            using var folder = new TempFolder();
            folder.Write(
                "tool/Old.csproj",
                """
                <?xml version="1.0" encoding="utf-8"?>
                <Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
                  <Import Project="$(MSBuildExtensionsPath)\$(MSBuildToolsVersion)\Microsoft.Common.props" />
                  <PropertyGroup>
                    <OutputType>Library</OutputType>
                    <TargetFrameworkVersion>v4.8</TargetFrameworkVersion>
                    <RootNamespace>Old</RootNamespace>
                  </PropertyGroup>
                  <ItemGroup>
                    <Reference Include="acmgd"><HintPath>C:\AutoCAD\acmgd.dll</HintPath></Reference>
                    <Reference Include="Newtonsoft.Json"><HintPath>packages\Newtonsoft.Json.13.0.3\lib\net45\Newtonsoft.Json.dll</HintPath></Reference>
                    <Reference Include="System" />
                  </ItemGroup>
                  <ItemGroup>
                    <Compile Include="Commands.cs" />
                    <Compile Include="Properties\AssemblyInfo.cs" />
                    <None Include="packages.config" />
                  </ItemGroup>
                  <Import Project="$(MSBuildToolsPath)\Microsoft.CSharp.targets" />
                </Project>

                """
            );
            folder.Write(
                "tool/packages.config",
                "<?xml version=\"1.0\"?>\n<packages>\n  <package id=\"Newtonsoft.Json\" version=\"13.0.3\" />\n  <package id=\"AutoCAD.NET\" version=\"24.0.0\" />\n</packages>\n"
            );
            folder.Write("tool/Commands.cs", Command);
            folder.Write("tool/Properties/AssemblyInfo.cs", "[assembly: System.Reflection.AssemblyVersion(\"1.0\")]\n");

            Convert(folder);
            string text = folder.Read("copy/Old.csproj");

            Assert.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Project Sdk=\"Microsoft.NET.Sdk\">", text);
            Assert.DoesNotContain("msbuild/2003", text);
            Assert.DoesNotContain("<Import", text);
            Assert.DoesNotContain("acmgd", text);
            Assert.Contains("<TargetFramework>net8.0-windows</TargetFramework>", text);
            Assert.Contains("<EnableDefaultItems>false</EnableDefaultItems>", text);
            Assert.Contains("<GenerateAssemblyInfo>false</GenerateAssemblyInfo>", text);
            Assert.Contains("<PackageReference Include=\"Newtonsoft.Json\" Version=\"13.0.3\" />", text);
            Assert.DoesNotContain("AutoCAD.NET", text);
            Assert.DoesNotContain("HintPath>packages", text);
            Assert.False(folder.Has("copy/packages.config"));
        }

        [Fact]
        public void What_a_project_refers_to_outside_the_input_goes_along()
        {
            using var folder = new TempFolder();
            folder.Write(
                "tool/Tool.csproj",
                "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <Import Project=\"..\\build\\Acad.props\" />\n  <PropertyGroup><TargetFramework>net48</TargetFramework></PropertyGroup>\n  <ItemGroup>\n    <ProjectReference Include=\"..\\common\\Common.csproj\" />\n    <Compile Include=\"..\\shared\\Linked.cs\" Link=\"Linked.cs\" />\n  </ItemGroup>\n</Project>\n"
            );
            folder.Write("tool/Commands.cs", Command);
            folder.Write(
                "common/Common.csproj",
                "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup><TargetFramework>net48</TargetFramework></PropertyGroup>\n</Project>\n"
            );
            folder.Write("common/Helper.cs", "public class Helper { }\n");
            folder.Write("shared/Linked.cs", "using Autodesk.AutoCAD.Geometry;\n");
            folder.Write(
                "build/Acad.props",
                "<Project>\n  <ItemGroup>\n    <Reference Include=\"accoremgd\" />\n    <Reference Include=\"Own\"><HintPath>$(MSBuildThisFileDirectory)Own.dll</HintPath></Reference>\n  </ItemGroup>\n</Project>\n"
            );
            folder.Write("build/Own.dll", "not an assembly");
            string before = folder.Fingerprint("common") + folder.Fingerprint("shared") + folder.Fingerprint("build");

            ConversionReport report = Convert(folder);

            Assert.Equal(
                before,
                folder.Fingerprint("common") + folder.Fingerprint("shared") + folder.Fingerprint("build")
            );
            Assert.Equal(
                new[] { "Tool.csproj", "_outside/common/Common.csproj" },
                report.Projects.Select(p => p.Path).OrderBy(p => p, System.StringComparer.Ordinal)
            );
            Assert.All(report.Projects, p => Assert.True(p.Converted));
            Assert.Equal("using OpenCAD2D.Geometry;\n", folder.Read("copy/_outside/_files/shared/Linked.cs"));
            string project = folder.Read("copy/Tool.csproj");
            Assert.Contains("Include=\"_outside\\common\\Common.csproj\"", project);
            Assert.Contains("Include=\"_outside\\_files\\shared\\Linked.cs\"", project);
            Assert.Contains("Project=\"_outside\\_files\\build\\Acad.props\"", project);
            string props = folder.Read("copy/_outside/_files/build/Acad.props");
            Assert.DoesNotContain("accoremgd", props);
            Assert.Contains(Path.Combine(folder.Root, "build", "Own.dll"), props);
        }

        [Fact]
        public void A_project_with_nothing_of_AutoCAD_is_copied_as_it_is()
        {
            using var folder = new TempFolder();
            const string Plain =
                "<Project Sdk=\"Microsoft.NET.Sdk\">\r\n  <PropertyGroup><TargetFramework>net48</TargetFramework></PropertyGroup>\r\n</Project>";
            folder.Write("tool/Plain/Plain.csproj", Plain);
            folder.Write("tool/Cad/Cad.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"/>");
            folder.Write("tool/Cad/C.cs", Command);

            ConversionReport report = Convert(folder);

            Assert.Equal(
                new[] { ("Cad/Cad.csproj", true), ("Plain/Plain.csproj", false) },
                report.Projects.Select(p => (p.Path, p.Converted))
            );
            Assert.Equal(Plain, folder.Read("copy/Plain/Plain.csproj"));
        }

        [Fact]
        public void A_project_that_is_not_converted_keeps_only_the_steps_that_stay_inside()
        {
            using var folder = new TempFolder();
            folder.Write(
                "tool/Plain.csproj",
                "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <Target Name=\"PostBuild\" AfterTargets=\"PostBuildEvent\">\n    <Exec Command=\"xcopy &quot;$(TargetPath)&quot; &quot;C:\\Other\\bin&quot; /Y\" />\n  </Target>\n  <Target Name=\"Samples\" AfterTargets=\"Build\">\n    <Exec Command=\"xcopy Samples &quot;$(TargetDir)Samples&quot;\" />\n  </Target>\n</Project>\n"
            );
            folder.Write("tool/P.cs", "public class P { }\n");

            ProjectReport project = Assert.Single(Convert(folder).Projects);
            var targets = System
                .Xml.Linq.XDocument.Load(Path.Combine(folder.Output, "Plain.csproj"))
                .Descendants("Target")
                .Select(t => (string)t.Attribute("Name"));

            Assert.False(project.Converted);
            Assert.Equal(new[] { "Samples" }, targets);
            Assert.Contains("Taken out", folder.Read("copy/Plain.csproj"));
        }

        [Fact]
        public void Projects_of_one_folder_keep_their_packages_and_an_output_inside_the_copy_stays()
        {
            using var folder = new TempFolder();
            const string Old =
                "<Project xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\">\n  <PropertyGroup><OutputPath>..\\bin\\r1\\</OutputPath></PropertyGroup>\n  <ItemGroup><Compile Include=\"C.cs\" /></ItemGroup>\n</Project>\n";
            folder.Write("tool/a/A.csproj", Old);
            folder.Write("tool/a/B.csproj", Old);
            folder.Write("tool/a/C.cs", Command);
            folder.Write(
                "tool/a/packages.config",
                "<packages><package id=\"Newtonsoft.Json\" version=\"13.0.3\" /></packages>\n"
            );

            Convert(folder);

            foreach (string name in new[] { "A", "B" })
            {
                string text = folder.Read($"copy/a/{name}.csproj");
                Assert.Contains("<PackageReference Include=\"Newtonsoft.Json\" Version=\"13.0.3\" />", text);
                Assert.Contains("<OutputPath>..\\bin\\r1\\</OutputPath>", text);
            }

            Assert.False(folder.Has("copy/a/packages.config"));
        }

        [Fact]
        public void One_source_file_gets_a_project()
        {
            using var folder = new TempFolder();
            folder.Write("tool/Draw.cs", "using System.Windows.Forms;\n" + Command);
            folder.Write("tool/Other.cs", "not copied");

            ConversionReport report = Convert(folder, Path.Combine(folder.Input, "Draw.cs"));

            Assert.Equal("Draw.csproj", Assert.Single(report.Projects).Path);
            Assert.Contains("<UseWindowsForms>true</UseWindowsForms>", folder.Read("copy/Draw.csproj"));
            Assert.False(folder.Has("copy/Other.cs"));
        }

        [Fact]
        public void A_solution_is_read_for_its_projects_and_its_folder_copied()
        {
            using var folder = new TempFolder();
            folder.Write(
                "tool/Tool.sln",
                "Microsoft Visual Studio Solution File, Format Version 12.00\nProject(\"{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}\") = \"Lib\", \"..\\lib\\Lib.csproj\", \"{1}\"\nEndProject\n"
            );
            folder.Write("lib/Lib.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"/>");
            folder.Write("lib/C.cs", Command);

            ConversionReport report = Convert(folder, Path.Combine(folder.Input, "Tool.sln"));

            Assert.Equal("_outside/lib/Lib.csproj", Assert.Single(report.Projects).Path);
            Assert.Contains("\"_outside", folder.Read("copy/Tool.sln"));
            Assert.DoesNotContain("..", folder.Read("copy/Tool.sln"));
        }

        [Theory]
        [InlineData("tool", "tool/copy")]
        [InlineData("tool", "full")]
        [InlineData("tool", "tool/Commands.cs")]
        [InlineData("nothing", "copy")]
        [InlineData("tool/readme.txt", "copy")]
        [InlineData("empty", "copy")]
        public void What_cannot_be_done_is_refused_and_nothing_written(string input, string output)
        {
            using var folder = new TempFolder();
            folder.Write("tool/Commands.cs", Command);
            folder.Write("tool/readme.txt", "x");
            folder.Write("full/x", "x");
            Directory.CreateDirectory(Path.Combine(folder.Root, "empty"));
            string before = folder.Fingerprint(string.Empty);

            ConversionReport report = Convert(
                folder,
                Path.Combine(folder.Root, input),
                Path.Combine(folder.Root, output)
            );

            Assert.NotNull(report.Refusal);
            Assert.Equal(2, report.ExitCode);
            Assert.Equal(before, folder.Fingerprint(string.Empty));
        }

        [Fact]
        public void An_output_inside_a_folder_the_tool_refers_to_is_refused()
        {
            using var folder = new TempFolder();
            folder.Write(
                "tool/Tool.csproj",
                "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><ProjectReference Include=\"..\\common\\Common.csproj\" /></ItemGroup></Project>\n"
            );
            folder.Write("common/Common.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"/>\n");
            string before = folder.Fingerprint(string.Empty);

            ConversionReport report = Convert(folder, output: Path.Combine(folder.Root, "common", "copy"));

            Assert.Equal(2, report.ExitCode);
            Assert.Equal(before, folder.Fingerprint(string.Empty));
        }

        [Fact]
        public void The_command_line_gives_the_exit_codes()
        {
            using var folder = new TempFolder();
            folder.Write("tool/Commands.cs", Command);
            folder.Write(
                "native/Commands.cs",
                Command
                    + "class N { [System.Runtime.InteropServices.DllImport(\"acad.exe\")] static extern void F(); }\n"
            );

            Assert.Equal(0, Program.Main(new[] { folder.Input, folder.Output, "--no-build" }));
            Assert.Equal(2, Program.Main(new[] { folder.Input, folder.Output, "--no-build" }));
            Assert.Equal(2, Program.Main(new[] { folder.Input }));
            Assert.Equal(
                1,
                Program.Main(
                    new[] { Path.Combine(folder.Root, "native"), Path.Combine(folder.Root, "n"), "--no-build" }
                )
            );
            Assert.Equal(
                1,
                Program.Main(new[] { folder.Input, Path.Combine(folder.Root, "nomgd"), "--opencad2d", folder.Root })
            );
        }
    }
}
