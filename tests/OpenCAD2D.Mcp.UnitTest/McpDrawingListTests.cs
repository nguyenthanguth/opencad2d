using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>list_drawings, switch_drawing and close_drawing on a server that works on a file.</summary>
    public sealed class McpDrawingListTests
    {
        [Fact]
        public async Task ListSwitchAndClose_OfTheDrawingHeld()
        {
            string folder = TestFolder.Make("drawings");
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            Assert.Empty((JsonArray)(await harness.CallAsync("list_drawings"))["drawings"]);

            await harness.CallAsync("new_drawing");
            await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 10.0, 0.0 }));
            JsonNode listed = ((JsonArray)(await harness.CallAsync("list_drawings"))["drawings"]).Single();
            Assert.True((bool)listed["modified"]);
            Assert.True((bool)listed["current"]);
            await harness.CallAsync("switch_drawing", ("drawing", (string)listed["name"]));
            Assert.Contains("holds one", await harness.FailAsync("switch_drawing", ("drawing", "other.dxf")));

            Assert.Contains("not saved", await harness.FailAsync("close_drawing"));
            Assert.Contains("not both", await harness.FailAsync("close_drawing", ("save", true), ("discard", true)));
            string path = Path.Combine(folder, "a.dxf");
            await harness.CallAsync("save", ("path", path));
            await harness.CallAsync("add_line", ("start", new[] { 0.0, 5.0 }), ("end", new[] { 10.0, 5.0 }));
            JsonNode closed = await harness.CallAsync("close_drawing", ("save", true));
            Assert.True((bool)closed["saved"]);
            Assert.Empty((JsonArray)(await harness.CallAsync("list_drawings"))["drawings"]);
            Assert.Contains("No drawing is open", await harness.FailAsync("info"));

            // What was saved on closing is in the file; a drawing opened again and changed is thrown away when asked.
            await harness.CallAsync("open_drawing", ("path", path));
            Assert.Equal(2, (int)(await harness.CallAsync("info"))["entityCount"]);
            await harness.CallAsync("add_line", ("start", new[] { 0.0, 9.0 }), ("end", new[] { 10.0, 9.0 }));
            Assert.False((bool)(await harness.CallAsync("close_drawing", ("discard", true)))["saved"]);
        }

        [Fact]
        public async Task Close_AfterSaving_ClosesTheDrawingItSaved_ThoughAnotherWasShownMeanwhile()
        {
            string folder = TestFolder.Make("drawings-switched");

            foreach (string name in new[] { "other.dxf", "worked.dxf" })
            {
                CadDocument.From(new GeometryHelper.Dxf.DxfDatabase("AC1032"), name).SaveAs(Path.Combine(folder, name));
            }

            using TestApp app = TestApp.Start();
            await app.OpenAsync(Path.Combine(folder, "other.dxf"));
            await app.OpenAsync(Path.Combine(folder, "worked.dxf"));
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );
            await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 10.0, 0.0 }));
            Assert.Equal("DONE", app.Tell("switchonsave"));

            JsonNode closed = await harness.CallAsync("close_drawing", ("save", true));

            Assert.Equal("worked.dxf", (string)closed["closed"]);
            JsonNode left = ((JsonArray)(await harness.CallAsync("list_drawings"))["drawings"]).Single();
            Assert.Equal("other.dxf", (string)left["name"]);
        }
    }
}
