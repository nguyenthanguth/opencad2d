using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using ModelContextProtocol.Protocol;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>An attached server looks for the app again when the one it found is gone, and never acts on another app unannounced.</summary>
    public class McpAttachRestartTests
    {
        [Fact]
        public async Task After_the_app_is_closed_and_started_again_the_first_call_says_so_and_the_next_is_answered_by_the_new_app()
        {
            string path = Drawings.Plate(TestFolder.Make("restart"));
            string folder = TestFolder.Make("restartapp");
            McpHarness harness;

            using (TestApp first = TestApp.Start(folder))
            {
                await first.OpenAsync(path);
                harness = await McpHarness.StartAsync(new McpOptions { Attach = true, RemoteFolder = folder });
                Assert.Equal(4, (int)(await harness.CallAsync("info"))["entityCount"]);
            }

            await using (harness)
            {
                using TestApp second = TestApp.Start(folder);
                await second.OpenAsync(path);

                string refused = await harness.FailAsync("info");

                Assert.Contains("OpenCAD2D was restarted", refused);
                Assert.Contains("open_drawing", refused);

                await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 9.0, 9.0 }));
                JsonNode after = await harness.CallAsync("info");

                Assert.Equal(second.ProcessId, harness.Session.Application.Running.ProcessId);
                Assert.Equal(5, (int)after["entityCount"]);
            }
        }

        [Fact]
        public async Task When_the_app_is_closed_and_no_other_is_running_the_tool_says_so_and_a_new_app_is_announced_as_a_restart()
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

                Assert.Contains("OpenCAD2D was restarted", await harness.FailAsync("info"));
                Assert.Equal(4, (int)(await harness.CallAsync("info"))["entityCount"]);
            }
        }

        [Fact]
        public async Task A_drawing_opened_after_a_restart_is_refused_too_and_then_opens_in_the_new_app()
        {
            string path = Drawings.Plate(TestFolder.Make("restartopen"));
            string folder = TestFolder.Make("restartopenapp");
            McpHarness harness;

            using (TestApp first = TestApp.Start(folder))
            {
                await first.OpenAsync(path);
                harness = await McpHarness.StartAsync(new McpOptions { Attach = true, RemoteFolder = folder });
                await harness.CallAsync("open_drawing", ("path", path));
            }

            await using (harness)
            {
                using TestApp second = TestApp.Start(folder);

                Assert.Contains("OpenCAD2D was restarted", await harness.FailAsync("open_drawing", ("path", path)));

                JsonNode opened = await harness.CallAsync("open_drawing", ("path", path));
                Assert.Equal(path, (string)opened["path"]);
            }
        }

        [Fact]
        public async Task A_refusal_of_an_app_that_is_still_running_keeps_the_drawing_chosen()
        {
            string chosen = Drawings.Plate(TestFolder.Make("busychosen"));
            string other = Drawings.Plate(TestFolder.Make("busyother"));
            using TestApp app = TestApp.Start();
            await app.OpenAsync(chosen);
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );
            await harness.CallAsync("open_drawing", ("path", chosen));
            await app.OpenAsync(other);
            Assert.Equal(chosen, (string)(await harness.CallAsync("info"))["path"]);

            // Another program has the app waiting for a pick: the app answers every other request that it is busy.
            await using McpHarness picker = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );
            await picker.CallAsync("open_drawing", ("path", other));
            Task pick = Task.Run(() =>
            {
                try
                {
                    picker.Session.Application.ActiveDocument.PickPoint("Pick:", null, TimeSpan.FromSeconds(30));
                }
                catch (Remote.CadRemoteException) { }
            });

            // The pick reaches the app through another process, so ask until the app says it is busy, then cancel the
            // pick via Escape so the test finishes immediately without waiting for the 30-second timeout.
            string busy = null;

            try
            {
                while (busy == null)
                {
                    Assert.False(pick.IsCompleted, "The pick ended before the app answered that it was busy.");
                    CallToolResult result = await harness.CallRawAsync("info");

                    if (result.IsError == true)
                    {
                        busy = string.Join("\n", result.Content.OfType<TextContentBlock>().Select(t => t.Text));
                    }
                    else
                    {
                        await Task.Delay(50);
                    }
                }
            }
            finally
            {
                app.Tell("escape");
                await pick;
            }

            Assert.Contains("busy", busy);
            Assert.Equal(chosen, (string)(await harness.CallAsync("info"))["path"]);
        }
    }
}
