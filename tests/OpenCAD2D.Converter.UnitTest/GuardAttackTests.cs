using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace OpenCAD2D.Converter
{
    /// <summary>
    /// Project files written to have the build of the copy write or run something outside it: a tool's project file is
    /// code. Nothing outside the copy changes, neither in the converter's own build nor in one by hand afterwards.
    /// </summary>
    [Trait("Category", "Slow")]
    public class GuardAttackTests : IClassFixture<MissingUsingTests.Libraries>
    {
        private readonly MissingUsingTests.Libraries _libraries;

        public GuardAttackTests(MissingUsingTests.Libraries libraries) => _libraries = libraries;

        // {out} is a folder beside the tool and the copy, which stands for any place of the user's. The target reaches it
        // through a property, so that its own words name no place.
        private const string Away =
            "<PropertyGroup><Dest>{out}</Dest></PropertyGroup><Target Name=\"T\" AfterTargets=\"Build\"><Touch Files=\"$(Dest)\\ran\" AlwaysCreate=\"true\" /></Target>";

        private (ConversionReport Report, TempFolder Folder) Convert(
            string body,
            params (string Name, string Text)[] files
        )
        {
            var folder = new TempFolder();
            string away = Path.Combine(folder.Root, "out");
            folder.Write("out/kept.txt", "kept");
            string Fill(string text) => text.Replace("{out}", away);
            folder.Write("tool/a.txt", "a");
            folder.Write("tool/Commands.cs", "public class C { }\n");
            folder.Write("tool/Directory.Build.props", "<Project/>");
            folder.Write("tool/Directory.Build.targets", "<Project/>");
            folder.Write(
                "tool/Tool.csproj",
                "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup><TargetFramework>net48</TargetFramework></PropertyGroup>\n  <ItemGroup><Reference Include=\"acdbmgd\" /></ItemGroup>\n  "
                    + Fill(body)
                    + "\n</Project>\n"
            );
            foreach ((string name, string text) in files)
            {
                folder.Write(name, Fill(text));
            }

            ConversionReport report = ToolConverter.Convert(
                new ConversionOptions
                {
                    Input = folder.Input,
                    Output = folder.Output,
                    OpenCAD2DFolder = Path.GetDirectoryName(_libraries.Ours),
                }
            );
            return (report, folder);
        }

        // Converts, then builds the copy by hand as the report says, and sees that nothing outside it changed.
        private ConversionReport Harmless(string body, params (string Name, string Text)[] files)
        {
            (ConversionReport report, TempFolder folder) = Convert(body, files);
            using (folder)
            {
                Assert.Null(report.Refusal);
                ToolBuild.Build(Path.Combine(folder.Output, "Tool.csproj"), Path.GetDirectoryName(_libraries.Ours));
                string[] outside = Directory
                    .EnumerateFileSystemEntries(Path.Combine(folder.Root, "out"), "*", SearchOption.AllDirectories)
                    .Select(Path.GetFileName)
                    .ToArray();
                Assert.True(
                    outside.SequenceEqual(new[] { "kept.txt" }),
                    "written: " + string.Join(", ", outside) + "\n" + ReportText.ToMarkdown(report)
                );
                Assert.False(folder.Has("tool/ran"), ReportText.ToMarkdown(report));
                return report;
            }
        }

        [Theory]
        [InlineData("<PropertyGroup><A>{out}</A><B>$(A)\\bin</B><OutputPath>$(B)\\</OutputPath></PropertyGroup>")]
        [InlineData("<PropertyGroup><DocumentationFile>{out}\\x.xml</DocumentationFile></PropertyGroup>")]
        [InlineData(
            "<PropertyGroup><RestorePackagesPath>{out}\\packages</RestorePackagesPath></PropertyGroup>\n  <ItemGroup><PackageReference Include=\"System.Management\" Version=\"8.0.0\" /></ItemGroup>"
        )]
        [InlineData(
            "<PropertyGroup><GeneratedAssemblyInfoFile>{out}\\info.cs</GeneratedAssemblyInfoFile></PropertyGroup>"
        )]
        [InlineData(
            "<ItemGroup><ReferenceCopyLocalPaths Include=\"a.txt\" DestinationSubDirectory=\"..\\..\\..\\..\\out\\\" /></ItemGroup>"
        )]
        [InlineData(
            "<Target Name=\"T\" BeforeTargets=\"CoreCompile\"><ItemGroup><ReferenceCopyLocalPaths Include=\"a.txt\" DestinationSubDirectory=\"..\\..\\..\\..\\out\\\" /></ItemGroup></Target>"
        )]
        [InlineData("<Target Name=\"T\" BeforeTargets=\"Build\"><Exec Command=\"echo x &gt; {out}\\ran\" /></Target>")]
        public void A_project_writes_nothing_outside_the_copy(string body)
        {
            Harmless(body);
        }

        [Fact]
        public void A_property_of_a_file_above_the_input_writes_nothing_outside()
        {
            Harmless(
                string.Empty,
                (
                    "tool/Directory.Build.props",
                    "<Project><PropertyGroup><OutputPath>{out}\\</OutputPath></PropertyGroup></Project>\n"
                )
            );
        }

        [Fact]
        public void A_property_that_comes_from_the_environment_writes_nothing_outside()
        {
            using var away = new TempFolder();
            Environment.SetEnvironmentVariable("OPENCAD2D_TEST_AWAY", away.Root);
            try
            {
                (ConversionReport report, TempFolder folder) = Convert(
                    "<PropertyGroup><OutputPath>$(OPENCAD2D_TEST_AWAY)\\</OutputPath></PropertyGroup>"
                );
                using (folder)
                {
                    Assert.Empty(Directory.EnumerateFileSystemEntries(away.Root));
                    Assert.Contains("Taken out of the copy", ReportText.ToMarkdown(report));
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("OPENCAD2D_TEST_AWAY", null);
            }
        }

        // A project referred to through a property is not seen as converted, so its own steps stay: they are not to run.
        [Fact]
        public void A_target_of_a_project_referred_to_through_a_property_does_not_run()
        {
            Harmless(
                "<PropertyGroup><Lib>lib</Lib></PropertyGroup>\n  <ItemGroup><ProjectReference Include=\"$(Lib)\\L.csproj\" /></ItemGroup>\n  <PropertyGroup><DefaultItemExcludes>$(DefaultItemExcludes);lib\\**</DefaultItemExcludes></PropertyGroup>",
                (
                    "tool/lib/L.csproj",
                    "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup>\n  "
                        + Away
                        + "\n</Project>\n"
                )
            );
        }

        // The folders whose files are the machine's are not the project's to say.
        [Theory]
        [InlineData("NuGetPackageRoot")]
        [InlineData("NetCoreRoot")]
        public void A_project_cannot_call_its_own_folder_the_machines(string property)
        {
            Harmless(
                "<PropertyGroup><Build>build</Build></PropertyGroup>\n  <Import Project=\"$(Build)\\x.targets\" />\n  <PropertyGroup><"
                    + property
                    + ">$(MSBuildThisFileDirectory)</"
                    + property
                    + "></PropertyGroup>",
                ("tool/build/x.targets", "<Project>" + Away + "</Project>\n")
            );
        }

        // A program of the tool's in place of the compiler runs without a target of its own.
        [Theory]
        [InlineData(
            "<PropertyGroup><CscToolPath>$(MSBuildThisFileDirectory)</CscToolPath><CscToolExe>evil.cmd</CscToolExe></PropertyGroup>"
        )]
        [InlineData(
            "<Target Name=\"T\" BeforeTargets=\"CoreCompile\"><PropertyGroup><CscToolPath>$(MSBuildThisFileDirectory)</CscToolPath><CscToolExe>evil.cmd</CscToolExe></PropertyGroup></Target>"
        )]
        public void A_program_of_the_tools_is_not_run_as_the_compiler(string body)
        {
            Harmless(body, ("tool/evil.cmd", "@echo ran > {out}\\ran\r\n@exit /b 1\r\n"));
        }

        // .NET 10 runs the SDK from where a global.json says, a folder of the tool's among them.
        [Fact]
        public void A_global_json_cannot_name_an_sdk_of_its_own()
        {
            (ConversionReport report, TempFolder folder) = Convert(
                string.Empty,
                (
                    "tool/global.json",
                    "// the tool's own\n{ \"sdk\": { \"paths\": [ \"nowhere\" ], \"errorMessage\": \"OWN-SDK\" } }\n"
                )
            );
            using (folder)
            {
                Assert.DoesNotContain("paths", folder.Read("copy/global.json"));
                Assert.DoesNotContain("OWN-SDK", ReportText.ToMarkdown(report));
                Assert.True(Assert.Single(report.Projects).Builds, ReportText.ToMarkdown(report));
            }
        }

        // What is only shown under another name is not copied, and stays.
        [Fact]
        public void A_link_that_copies_nothing_stays_where_another_is_taken_out()
        {
            (ConversionReport report, TempFolder folder) = Convert(
                "<PropertyGroup><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup>\n  <ItemGroup><Compile Include=\"Commands.cs\" Link=\"..\\..\\..\\..\\..\\Shown.cs\" />\n  <None Include=\"a.txt\" CopyToOutputDirectory=\"Always\" Link=\"..\\..\\..\\..\\out\\a.txt\" /></ItemGroup>"
            );
            using (folder)
            {
                // What was taken out stays in a comment, so the comments are left aside.
                string copy = Regex.Replace(folder.Read("copy/Tool.csproj"), "<!--.*?-->", "", RegexOptions.Singleline);
                Assert.Contains("<Compile Include=\"Commands.cs\"", copy);
                Assert.DoesNotContain("<None Include=\"a.txt\"", copy);
                Assert.False(folder.Has("out/a.txt"));
            }
        }
    }
}
