using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using OpenCAD2D.Remote;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>The drawing an attached server chose with <c>open_drawing</c> and the user then closed in the app.</summary>
    public sealed class McpSessionChosenClosedTests
    {
        [Fact]
        public async Task The_call_after_the_chosen_drawing_was_closed_says_so_and_changes_nothing()
        {
            using TestApp app = TestApp.Start();
            string folder = TestFolder.Make("chosenclosed");
            string chosen = Drawings.Plate(folder);
            string other = Path.Combine(folder, "other.dxf");
            File.Copy(chosen, other);
            await app.OpenAsync(other);

            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );
            await harness.CallAsync("open_drawing", ("path", chosen));

            using (var client = new CadApplication(CadApplication.GetRunning(app.Folder)[0]))
            {
                client.Documents.Single(d => d.Name == Path.GetFileName(chosen)).Close(discard: true);
            }

            // Asking how the server stands says it too, and leaves the refusal for the tool that would change something.
            JsonNode status = await harness.CallAsync("server_status");
            Assert.Contains("was closed", (string)status["problem"]);

            string refused = await harness.FailAsync(
                "add_line",
                ("start", new[] { 0.0, 0.0 }),
                ("end", new[] { 1.0, 1.0 })
            );

            Assert.Contains(Path.GetFileName(chosen), refused);
            Assert.Contains("was closed", refused);
            Assert.Contains("other.dxf", refused);

            // Nothing was drawn in the drawing left, and the next call works on it, as it says.
            JsonNode info = await harness.CallAsync("info");
            Assert.Equal(4, (int)info["entityCount"]);
            await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 1.0, 1.0 }));
            Assert.Equal(5, (int)(await harness.CallAsync("info"))["entityCount"]);
        }
    }
}
