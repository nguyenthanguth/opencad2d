extern alias converter;

using System;
using System.IO;
using converter::OpenCAD2D.Converter;
using OpenCAD2D.Plugins;
using Xunit;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>A tool given as C# source (M19) that refers to OpenCAD2D.Mgd, written by hand or by the converter.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class SourceToolTests : IDisposable
    {
        private readonly BuiltTool _tools = new BuiltTool();

        public void Dispose() => _tools.Dispose();

        private string Loaded(string folder, string command)
        {
            using CadPluginManager manager = _tools.Manager();
            CadCommandSession session = BuiltTool.Session(manager);
            CadPluginResult result = manager.Load(folder);
            Assert.True(result.Succeeded, result.ToString());
            string said = Tool.Type(session, command);
            Tool.AssertEnded(session);
            return said;
        }

        private const string Hello = """
            using {0}.ApplicationServices;
            using {0}.Runtime;

            public class HelloWorld
            {
                [CommandMethod("HELLOMGD")]
                public void Run() =>
                    Application.DocumentManager.MdiActiveDocument.Editor.WriteMessage("\nHello, World!");
            }
            """;

        [Fact]
        public void HelloWorld_AsSource_WithTheAttributesOfAutoCad()
        {
            _tools.Write("Hello/Hello.cs", Hello.Replace("{0}", "OpenCAD2D"));
            _tools.Write("Hello/Hello.csproj", BuiltTool.Project());

            Assert.Contains("Hello, World!", Loaded(Path.Combine(_tools.Folder, "Hello"), "HELLOMGD"));
        }

        [Fact]
        public void WhatTheConverterMakes_LoadsAsASourceTool()
        {
            _tools.Write("theirs/Theirs.cs", Hello.Replace("{0}", "Autodesk.AutoCAD"));
            _tools.Write(
                "theirs/Theirs.csproj",
                "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net48</TargetFramework></PropertyGroup>"
                    + "<ItemGroup><Reference Include=\"acmgd\"><HintPath>C:\\none\\acmgd.dll</HintPath></Reference>"
                    + "<Reference Include=\"accoremgd\"><HintPath>C:\\none\\accoremgd.dll</HintPath></Reference>"
                    + "</ItemGroup></Project>"
            );
            string ours = Path.Combine(_tools.Folder, "ours");
            ConversionReport report = ToolConverter.Convert(
                new ConversionOptions
                {
                    Input = Path.Combine(_tools.Folder, "theirs"),
                    Output = ours,
                    Build = false,
                }
            );
            Assert.True(report.Refusal == null, report.Refusal);

            Assert.Contains("Hello, World!", Loaded(ours, "HELLOMGD"));
        }

        [Fact]
        public void ASourceToolThatDoesNotNameIt_IsNotBuiltAgainstIt()
        {
            _tools.Write("Plain/Plain.cs", Hello.Replace("{0}", "OpenCAD2D"));
            _tools.Write(
                "Plain/Plain.csproj",
                "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net8.0-windows</TargetFramework></PropertyGroup></Project>"
            );
            using CadPluginManager manager = _tools.Manager();

            CadPluginResult result = manager.Load(Path.Combine(_tools.Folder, "Plain"));

            Assert.False(result.Succeeded);
            Assert.Contains("error CS0234", result.Message);
        }
    }
}
