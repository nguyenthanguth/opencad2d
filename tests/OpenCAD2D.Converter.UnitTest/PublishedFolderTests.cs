using System;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace OpenCAD2D.Converter.UnitTest
{
    /// <summary>
    /// The setup publishes the converter into the folder of the app, which holds System.Text.Json 10 for the MCP server in
    /// place of the runtime's 8. The converter must then name the same version, or its deps.json does not list what that
    /// file needs and it stops as it builds a tool: "Could not load file or assembly 'System.IO.Pipelines'".
    /// </summary>
    public sealed class PublishedFolderTests
    {
        [Fact]
        public void TheConverter_NamesTheAppsVersionOfSystemTextJson()
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);

            while (!File.Exists(Path.Combine(folder.FullName, "OpenCAD2D.slnx")))
            {
                folder = folder.Parent;
            }

            string app = File.ReadAllText(
                Path.Combine(folder.FullName, "src", "OpenCAD2D.App", "OpenCAD2D.App.csproj")
            );
            string version = Regex.Match(app, "Include=\"System.Text.Json\" Version=\"([^\"]+)\"").Groups[1].Value;
            string deps = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "OpenCAD2D.Converter.deps.json"));

            Assert.Contains("\"System.Text.Json/" + version + "\"", deps);
            Assert.Contains("\"System.IO.Pipelines/", deps);
        }
    }
}
