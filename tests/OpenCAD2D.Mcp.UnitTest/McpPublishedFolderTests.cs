using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// The folder the setup installs: OpenCAD2D.exe and OpenCAD2D.Mcp.exe published into one folder, so one copy of each
    /// shared assembly. The server's own packages name System.Text.Json 10.0.13, the app's runtime pack holds 8.0, and the
    /// server's publish keeps whichever file is newer, so the app must name the server's version for the folder to hold it.
    /// </summary>
    public class McpPublishedFolderTests
    {
        private static string FolderOfSolution()
        {
            for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
            {
                if (File.Exists(Path.Combine(folder.FullName, "OpenCAD2D.slnx")))
                {
                    return folder.FullName;
                }
            }
            throw new InvalidOperationException(
                "The folder of OpenCAD2D.slnx is not above " + AppContext.BaseDirectory + "."
            );
        }

        /// <summary>The version a package has in the deps.json of the server ("System.Text.Json/10.0.13" gives "10.0.13").</summary>
        private static string ServerVersionOf(string package)
        {
            string deps = Path.Combine(AppContext.BaseDirectory, "OpenCAD2D.Mcp.deps.json");
            Assert.True(File.Exists(deps), "OpenCAD2D.Mcp.deps.json is not beside the tests: " + deps);
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(deps));
            string[] versions = document
                .RootElement.GetProperty("libraries")
                .EnumerateObject()
                .Select(library => library.Name)
                .Where(name => name.StartsWith(package + "/", StringComparison.Ordinal))
                .Select(name => name.Substring(package.Length + 1))
                .ToArray();
            return Assert.Single(versions);
        }

        [Theory]
        [InlineData("System.Text.Json")]
        [InlineData("System.Text.Encodings.Web")]
        public void The_app_names_the_version_of_the_server_for_the_packages_both_run_on(string package)
        {
            string project = File.ReadAllText(
                Path.Combine(FolderOfSolution(), "src", "OpenCAD2D.App", "OpenCAD2D.App.csproj")
            );
            Match named = Regex.Match(
                project,
                "<PackageReference\\s+Include=\"System\\.Text\\.Json\"\\s+Version=\"([^\"]+)\"\\s*/>"
            );

            Assert.True(named.Success, "OpenCAD2D.App.csproj has no PackageReference to System.Text.Json.");
            Assert.Equal(ServerVersionOf(package), named.Groups[1].Value);
        }
    }
}
