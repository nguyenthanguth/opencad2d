using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace OpenCAD2D.Converter
{
    /// <summary>
    /// A project that is not built names no place outside its copy, so that building it by hand writes nothing into the
    /// original; and what is said of a refusal is enough to act on.
    /// </summary>
    [Trait("Category", "Slow")]
    public class RefusedProjectTests : IClassFixture<MissingUsingTests.Libraries>
    {
        private readonly MissingUsingTests.Libraries _libraries;

        public RefusedProjectTests(MissingUsingTests.Libraries libraries) => _libraries = libraries;

        [Theory]
        [InlineData("<PropertyGroup><Where>{0}\\deploy\\</Where><OutputPath>$(Where)</OutputPath></PropertyGroup>")]
        [InlineData("<PropertyGroup><AssemblyName>..\\..\\..\\..\\tool\\a</AssemblyName></PropertyGroup>")]
        [InlineData(
            "<ItemGroup><None Include=\"a.txt\" CopyToOutputDirectory=\"Always\" Link=\"..\\..\\..\\..\\tool\\b.txt\" /></ItemGroup>"
        )]
        [InlineData(
            "<PropertyGroup><Lib>{0}\\..\\lib</Lib></PropertyGroup>\n  <ItemGroup><ProjectReference Include=\"$(Lib)\\L.csproj\" /></ItemGroup>"
        )]
        [InlineData(
            "<PropertyGroup><Ext>{0}\\..\\lib</Ext></PropertyGroup>\n  <Import Project=\"$(Ext)\\x.targets\" />"
        )]
        public void The_copy_of_a_refused_project_leads_nowhere_outside_and_can_be_built(string body)
        {
            using var folder = new TempFolder();
            folder.Write("lib/L.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
            folder.Write("tool/a.txt", "a");
            folder.Write(
                "lib/x.targets",
                "<Project><Target Name=\"Away\" AfterTargets=\"Build\"><Touch Files=\"$(MSBuildThisFileDirectory)t\" AlwaysCreate=\"true\" /></Target></Project>\n"
            );
            folder.Write(
                "tool/Tool.csproj",
                $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup><TargetFramework>net48</TargetFramework></PropertyGroup>\n  <ItemGroup><Reference Include=\"acdbmgd\" /></ItemGroup>\n  {body.Replace("{0}", folder.Input)}\n</Project>\n"
            );
            folder.Write("tool/Commands.cs", "public class C { }\n");
            foreach (string stop in new[] { "Directory.Build.props", "Directory.Build.targets" })
            {
                folder.Write($"tool/{stop}", "<Project/>");
            }

            string before = folder.Fingerprint("tool") + folder.Fingerprint("lib");

            ConversionReport report = ToolConverter.Convert(
                new ConversionOptions
                {
                    Input = folder.Input,
                    Output = folder.Output,
                    OpenCAD2DFolder = Path.GetDirectoryName(_libraries.Ours),
                }
            );

            ProjectReport project = Assert.Single(report.Projects);
            Assert.False(project.Builds);
            string message = Assert.Single(project.Findings, f => f.Kind == FindingKind.Setup).Message;
            Assert.Contains("Taken out of the copy", message);
            Assert.Contains("build it with dotnet build", message);

            string copy = Path.Combine(folder.Output, "Tool.csproj");
            var left = XDocument
                .Load(copy)
                .Descendants()
                .SelectMany(e =>
                    e.Attributes().Select(a => a.Value).Concat(e.HasElements ? new string[0] : new[] { e.Value })
                );
            Assert.DoesNotContain(left, v => v.Contains("..\\..\\") || v.StartsWith(folder.Input));

            // Built by hand, as the report says, it writes nothing into the original.
            (bool succeeded, var errors) = ToolBuild.Build(copy, Path.GetDirectoryName(_libraries.Ours));
            Assert.True(succeeded, string.Join("\n", errors));
            Assert.Equal(before, folder.Fingerprint("tool") + folder.Fingerprint("lib"));
        }

        [Theory]
        [InlineData("copy", "name a folder that is not there or is empty")]
        [InlineData("tool/inside", "name a folder outside it")]
        public void A_refusal_says_what_to_do(string output, string advice)
        {
            using var folder = new TempFolder();
            folder.Write("tool/C.cs", "public class C { }\n");
            folder.Write("copy/old.txt", "x");

            ConversionReport report = ToolConverter.Convert(
                new ConversionOptions { Input = folder.Input, Output = Path.Combine(folder.Root, output) }
            );

            Assert.Contains(advice, report.Refusal);
        }
    }
}
