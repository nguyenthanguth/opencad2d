using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>An attached server looks for the app again when the one it found is gone.</summary>
    public class McpAttachRestartTests
    {
        [Fact]
        public async Task After_the_app_is_closed_and_started_again_the_next_tool_is_answered_by_the_new_app()
        {
            string drawings = TestFolder.Make("restart");
            string path = Drawings.Plate(drawings);
            string folder = TestFolder.Make("restartapp");
            McpHarness harness;

            using (TestApp first = TestApp.Start(folder))
            {
                await first.OpenAsync(path);
                harness = await McpHarness.StartAsync(new McpOptions { Attach = true, RemoteFolder = folder });
                JsonNode before = await harness.CallAsync("info");
                Assert.Equal(4, (int)before["entityCount"]);
            }

            await using (harness)
            {
                using TestApp second = TestApp.Start(folder);
                await second.OpenAsync(path);
                await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 9.0, 9.0 }));

                JsonNode after = await harness.CallAsync("info");

                Assert.Equal(second.ProcessId, harness.Session.Application.Running.ProcessId);
                Assert.Equal(5, (int)after["entityCount"]);
            }
        }

        [Fact]
        public async Task When_the_app_is_closed_and_no_other_is_running_the_tool_says_so_and_works_again_once_one_is()
        {
            string path = Drawings.Plate(TestFolder.Make("restartnone"));
            string folder = TestFolder.Make("restartnoneapp");
            McpHarness harness;

            using (TestApp first = TestApp.Start(folder))
            {
                await first.OpenAsync(path);
                harness = await McpHarness.StartAsync(new McpOptions { Attach = true, RemoteFolder = folder });
                await harness.CallAsync("info");
            }

            await using (harness)
            {
                Assert.Contains("No OpenCAD2D is running", await harness.FailAsync("info"));

                using TestApp second = TestApp.Start(folder);
                await second.OpenAsync(path);

                Assert.Equal(4, (int)(await harness.CallAsync("info"))["entityCount"]);
            }
        }
    }
}
