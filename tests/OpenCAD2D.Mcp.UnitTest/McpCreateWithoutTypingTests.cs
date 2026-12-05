using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using OpenCAD2D.Remote;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// <c>add_table</c> and <c>add_mleader</c> build their entities through the engine (<see cref="CadMake"/>), never typing
    /// on the user's command line, leaving the command history untouched and each recording one undo step.
    /// </summary>
    public class McpCreateWithoutTypingTests
    {
        private static CadRemoteDocument AppDocument(Bench bench) =>
            ((RemoteBackend)bench.Harness.Session.Backend).Document;

        private static string[] History(Bench bench) => AppDocument(bench).GetHistory(1000).Lines.ToArray();

        [Fact]
        public async Task Add_table_and_add_mleader_write_nothing_on_the_command_line_and_send_no_command_op()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("create-no-type"));
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = proxy.Folder }
            );

            await harness.CallAsync("add_table_style", ("name", "BOM"), ("data_height", 10.0));
            await harness.CallAsync("add_multileader_style", ("name", "NOTE"), ("scale", 5.0));
            CadRemoteDocument doc = ((RemoteBackend)harness.Session.Backend).Document;
            string[] before = doc.GetHistory(1000).Lines.ToArray();
            proxy.Reset();

            JsonNode table = await harness.CallAsync(
                "add_table",
                ("at", new[] { 100.0, 100.0 }),
                ("columns", 3),
                ("rows", 2),
                ("column_width", 40.0),
                ("row_lines", 2),
                ("style", "BOM"),
                ("cells", new[] { new[] { "PARTS" }, new[] { "NO", "NAME", "QTY" }, new[] { "1", "BASE", "2" } })
            );
            JsonNode note = await harness.CallAsync(
                "add_mleader",
                ("arrow", new[] { 10.0, 20.0 }),
                ("landing", new[] { 50.0, 60.0 }),
                ("text", "STEEL PLATE 10 THK"),
                ("style", "NOTE")
            );

            Assert.Equal("ACAD_TABLE", (string)table["kind"]);
            Assert.Equal("MULTILEADER", (string)note["kind"]);
            Assert.Equal(0, proxy.Count("command"));
            Assert.Equal(2, proxy.Count("make"));
            Assert.Equal(before, doc.GetHistory(1000).Lines.ToArray());

            // Spaces in the note text survived in app mode without typing on the command line.
            string noteHandle = (string)note["handle"];
            DxfMLeader mleader = (DxfMLeader)
                harness
                    .Session.Backend.Entities("Model")
                    .Single(e => string.Equals(e.Handle, noteHandle, StringComparison.OrdinalIgnoreCase))
                    .Entity;
            Assert.Equal("STEEL PLATE 10 THK", mleader.MText.Contents);

            // One undo removes the multileader; one more removes the table; history still untouched.
            await harness.CallAsync("undo");
            Assert.DoesNotContain(harness.Session.Backend.Entities("Model"), e => e.Handle == noteHandle);
            await harness.CallAsync("undo");
            Assert.DoesNotContain(harness.Session.Backend.Entities("Model"), e => e.Handle == (string)table["handle"]);
            Assert.Equal(before, doc.GetHistory(1000).Lines.ToArray());
        }

        [Fact]
        public async Task Busy_app_tools_all_refuse_with_the_same_BusyWords_sentence()
        {
            await using Bench bench = await Bench.Start("app", scripts: true);
            string line = await bench.Add("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 100.0, 0.0 }));
            JsonNode snap = await bench.Call("snapshot");
            string snapId = (string)snap["snapshot"];
            await bench.Call("run_command", ("text", "LINE\n0,200\n"));
            string[] before = History(bench);

            var tools = new (string Name, (string, object)[] Args)[]
            {
                ("add_table", new (string, object)[] { ("at", new[] { 0.0, 0.0 }), ("columns", 2), ("rows", 1) }),
                (
                    "add_mleader",
                    new (string, object)[]
                    {
                        ("arrow", new[] { 0.0, 0.0 }),
                        ("landing", new[] { 20.0, 20.0 }),
                        ("text", "X"),
                    }
                ),
                (
                    "copy",
                    new (string, object)[]
                    {
                        ("handles", new[] { line }),
                        ("displacements", new[] { new[] { 5.0, 0.0 } }),
                    }
                ),
                ("move", new (string, object)[] { ("handles", new[] { line }), ("delta", new[] { 5.0, 0.0 }) }),
                ("undo", Array.Empty<(string, object)>()),
                ("redo", Array.Empty<(string, object)>()),
                ("snapshot", Array.Empty<(string, object)>()),
                ("reset", new (string, object)[] { ("snapshot", snapId) }),
                ("set_current_layout", new (string, object)[] { ("name", "Layout1") }),
            };

            const string Prefix =
                "The app is busy with a command of the user: LINE. A command is running in the app: end it (answer it or press Esc) and try again. ";

            foreach ((string name, (string, object)[] args) in tools)
            {
                string message = await bench.Fail(name, args);
                Assert.True(message.Contains(Prefix), name + " said: " + message);
            }

            Assert.Equal(before, History(bench));
            await bench.Call("run_command", ("text", "\u001b"));
        }

        [Fact]
        public async Task Busy_app_with_program_run_refuses_with_program_run_wording_in_MCP_and_server()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("program-run-busy"));
            await app.OpenAsync(path);
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );
            string handle = (string)
                (await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 100.0, 0.0 })))[
                    "handle"
                ];

            // Start a program's own run ("STAIRSPY") on the app via TestServer's tools/run control lines.
            string toolsReply = app.Tell("tools");
            Assert.StartsWith("DONE ", toolsReply);
            string token = toolsReply.Split(' ')[2];
            string runReply = app.Tell("run STAIRSPY " + token);
            Assert.StartsWith("DONE ", runReply);

            try
            {
                const string ExpectedPrefix =
                    "The app is busy with a command: STAIRSPY. A command is running in the app: end it (answer it or press Esc) and try again. ";

                // MCP-side checks (RefuseWhileRunning and PlanTransaction.EnsureIdle) and server-side check (make) must match.
                string mirrorMsg = await harness.FailAsync(
                    "mirror",
                    ("handles", new[] { handle }),
                    ("line_start", new[] { 0.0, 50.0 }),
                    ("line_end", new[] { 100.0, 50.0 })
                );
                string planMsg = await harness.FailAsync(
                    "run_plan",
                    (
                        "steps",
                        new object[]
                        {
                            new
                            {
                                tool = "add_line",
                                arguments = new { start = new[] { 0.0, 10.0 }, end = new[] { 10.0, 10.0 } },
                            },
                        }
                    )
                );
                string tableMsg = await harness.FailAsync(
                    "add_table",
                    ("at", new[] { 0.0, 0.0 }),
                    ("columns", 2),
                    ("rows", 1)
                );

                Assert.True(mirrorMsg.Contains(ExpectedPrefix), "mirror said: " + mirrorMsg);
                Assert.True(planMsg.Contains(ExpectedPrefix), "run_plan said: " + planMsg);
                Assert.True(tableMsg.Contains(ExpectedPrefix), "add_table said: " + tableMsg);
            }
            finally
            {
                app.Tell("escape");
            }
        }
    }
}
