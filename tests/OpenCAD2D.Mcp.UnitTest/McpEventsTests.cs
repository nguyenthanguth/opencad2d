using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// <c>get_events</c> (EV-7): the app's event log polled by an agent, against the app with no window of
    /// <c>tests/OpenCAD2D.Remote.TestServer</c>.
    /// </summary>
    public class McpEventsTests
    {
        private static async Task<McpHarness> Attach(TestApp app, bool readOnly = false, bool scripts = false) =>
            await McpHarness.StartAsync(
                new McpOptions
                {
                    Attach = true,
                    RemoteFolder = app.Folder,
                    ReadOnly = readOnly,
                    AllowScripts = scripts,
                }
            );

        [Fact]
        public async Task Get_events_starts_the_log_then_gives_what_a_command_did_with_the_next_number_to_ask_from()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("eventsapp"));
            await using McpHarness typist = await Attach(app, scripts: true);
            await typist.CallAsync("open_drawing", ("path", path));
            await using McpHarness reader = await Attach(app, readOnly: true);

            JsonNode first = await reader.CallAsync("get_events");
            await typist.CallAsync("run_command", ("text", "LINE 0,0 30,40" + Drawings.TwoEnters));
            JsonNode read = await reader.CallAsync("get_events", ("since", (long)first["next"]));

            Assert.Empty(first["events"].AsArray());
            Assert.False((bool)first["dropped"]);
            string[] kinds = read["events"].AsArray().Select(e => (string)e["kind"]).ToArray();
            Assert.Equal(new[] { "commandWillStart", "objectAppended", "commandEnded" }, kinds);
            JsonNode appended = read["events"][1];
            Assert.Equal("LINE", (string)read["events"][0]["command"]);
            Assert.Equal("LINE", (string)appended["entity"]);
            Assert.Equal("plate.dxf", (string)appended["document"]);
            Assert.Equal(System.IO.Path.GetFullPath(path), System.IO.Path.GetFullPath((string)appended["path"]));
            Assert.Equal("edit", (string)appended["cause"]);
            Assert.NotNull(appended["handle"]);
            Assert.Null(appended["table"]);
            Assert.Null(appended["erased"]);
            Assert.Equal(3, (long)read["next"] - (long)first["next"]);
            Assert.Empty((await reader.CallAsync("get_events", ("since", (long)read["next"])))["events"].AsArray());
        }

        [Fact]
        public async Task Get_events_filters_by_kind_cuts_at_max_and_refuses_what_it_cannot_take()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("eventskinds"));
            await using McpHarness typist = await Attach(app, scripts: true);
            await typist.CallAsync("open_drawing", ("path", path));
            await typist.CallAsync("get_events");
            await typist.CallAsync("run_command", ("text", "LINE 0,0 30,40" + Drawings.TwoEnters));

            JsonNode only = await typist.CallAsync("get_events", ("kinds", new[] { "commandEnded" }));
            JsonNode one = await typist.CallAsync("get_events", ("max", 1));

            Assert.Equal("commandEnded", (string)Assert.Single(only["events"].AsArray())["kind"]);
            Assert.Equal(3, (long)only["next"]);
            Assert.Single(one["events"].AsArray());
            Assert.Equal(1, (long)one["next"]);
            Assert.Contains(
                "There is no event kind idle",
                await typist.FailAsync("get_events", ("kinds", new[] { "idle" }))
            );
            Assert.Contains("max is from 1 to 1000", await typist.FailAsync("get_events", ("max", 0)));
            Assert.Contains("since is 0 or more", await typist.FailAsync("get_events", ("since", -1)));
        }

        [Fact]
        public async Task Get_events_works_under_read_only_and_says_a_drawing_file_has_no_app_to_log()
        {
            using TestApp app = TestApp.Start();
            await using McpHarness readOnly = await Attach(app, readOnly: true);
            string path = Drawings.Plate(TestFolder.Make("eventsfile"));
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = path });

            JsonNode read = await readOnly.CallAsync("get_events");
            string message = await file.FailAsync("get_events");

            Assert.Empty(read["events"].AsArray());
            Assert.Contains("running app", message);
            Assert.Contains("drawing file", message);
        }
    }
}
