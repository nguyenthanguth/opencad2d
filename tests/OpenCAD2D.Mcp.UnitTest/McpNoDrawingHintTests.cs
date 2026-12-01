using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>What a server started with no arguments says when no drawing is open: it also names the way to the app's drawing.</summary>
    public class McpNoDrawingHintTests
    {
        [Fact]
        public async Task Server_status_in_file_mode_with_no_drawing_names_attach_for_the_drawing_of_the_app()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());

            JsonNode status = await harness.CallAsync("server_status");

            Assert.Equal("file", (string)status["mode"]);
            Assert.False((bool)status["drawingOpen"]);
            string problem = (string)status["problem"];
            Assert.Contains("open_drawing", problem);
            Assert.Contains("new_drawing", problem);
            Assert.Contains("the drawing open in the OpenCAD2D app", problem);
            Assert.Contains("--attach", problem);
        }

        [Fact]
        public async Task A_tool_refused_for_want_of_a_drawing_names_attach_too()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());

            string refusal = await harness.FailAsync("info");

            Assert.Contains("No drawing is open", refusal);
            Assert.Contains("--attach", refusal);
        }
    }
}
