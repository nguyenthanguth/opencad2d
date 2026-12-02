using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using OpenCAD2D.Remote;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// The tools that type a command, with an object the user has selected in the app: STRETCH, TRIM and EXTEND take that selection
    /// as their objects or edges whatever the script picks, so every command a tool starts asks for none to be implied. Copy in a
    /// layout and of a viewport, which the edit API reads by handle. An app that announced no <c>ignoreSelection</c> is refused
    /// only for a command that uses the selection.
    /// </summary>
    public class McpTypedToolsSelectionTests
    {
        public static IEnumerable<object[]> Modes => new[] { new object[] { "file" }, new object[] { "app" } };

        private static string[] Strings(JsonNode array) => array.AsArray().Select(n => (string)n).ToArray();

        private static CadRemoteDocument AppDocument(Bench bench) =>
            ((RemoteBackend)bench.Harness.Session.Backend).Document;

        private static string[] SelectedInApp(Bench bench)
        {
            CadRemoteDocument document = AppDocument(bench);
            return document.GetSelectedObjects().Select(document.HandleOf).ToArray();
        }

        /// <summary>Puts TRIM or EXTEND in Standard mode, as a user who asked it does: the command asks its edges, and takes the selection made before it.</summary>
        private static void StandardMode(Bench bench, string command)
        {
            CadRemoteDocument document = AppDocument(bench);
            document.SendCommand(command + "\nO\nS\n", TimeSpan.Zero);
            document.SendCommand("\u001b", TimeSpan.Zero);
            Assert.False(document.GetHistory(1).IsRunning);
        }

        /// <summary>A line [x1, y1, x2, y2].</summary>
        private static Task<string> Line(
            Bench bench,
            double x1,
            double y1,
            double x2,
            double y2,
            string layout = null
        ) =>
            layout == null
                ? bench.Add("add_line", ("start", new[] { x1, y1 }), ("end", new[] { x2, y2 }))
                : bench.Add("add_line", ("start", new[] { x1, y1 }), ("end", new[] { x2, y2 }), ("layout", layout));

        private static async Task<double[]> Ends(Bench bench, string handle) =>
            Bench.LineEnds((await bench.Entities("LINE")).Single(l => (string)l["handle"] == handle));

        [Fact]
        public async Task Stretch_in_an_app_takes_its_window_while_the_user_has_another_object_selected()
        {
            await using Bench bench = await Bench.Start("app");
            string line = await Line(bench, 0, 0, 50, 0);
            string theirs = await Line(bench, 0, 500, 50, 500);
            AppDocument(bench).Select(new[] { theirs });

            JsonNode stretched = await bench.Call(
                "stretch",
                ("window", new[] { 40.0, -5.0, 60.0, 5.0 }),
                ("displacement", new[] { 10.0, 0.0 })
            );

            Assert.Equal(new[] { line }, Strings(stretched["changed"]));
            Assert.Equal(60.0, (await Ends(bench, line))[2], 3);
            Assert.Equal(new[] { 0.0, 500.0, 50.0, 500.0 }, await Ends(bench, theirs));
            Assert.Equal(new[] { theirs }, SelectedInApp(bench));
        }

        // In Standard mode the command asks its edges first, which the tool's script does not answer (its first point is taken as an
        // edge), so these tools change nothing there whatever is selected; what they must not do is take the user's selection as the edges.
        [Theory]
        [InlineData("trim")]
        [InlineData("extend")]
        public async Task Trim_and_extend_in_Standard_mode_ask_their_edges_and_do_not_take_the_users_selection(
            string tool
        )
        {
            await using Bench bench = await Bench.Start("app");
            await Line(bench, 0, 0, 100, 0);
            await Line(bench, 50, -10, 50, 10);
            string theirs = await Line(bench, 0, 500, 50, 500);
            StandardMode(bench, tool.ToUpperInvariant());
            AppDocument(bench).Select(new[] { theirs });

            string said = await bench.Fail(tool, ("pick_points", new[] { new[] { 80.0, 0.0 } }));

            Assert.Matches(@"Select (cutting|boundary) edges \.\.\. \| Select objects or", said);
            Assert.Equal(new[] { theirs }, SelectedInApp(bench));
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Copy_works_on_an_object_of_a_layout_that_is_not_the_shown_one(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            await bench.Call("create_layout", ("name", "Sheet1"), ("paper", "ISO A3"));
            string line = await Line(bench, 10, 10, 60, 10, "Sheet1");

            JsonNode copied = await bench.Call(
                "copy",
                ("handles", new[] { line }),
                ("displacements", new[] { new[] { 0.0, 30.0 } })
            );

            string made = Strings(copied["created"]).Single();
            Assert.Equal(2, (await bench.Entities("LINE", "Sheet1")).Length);
            Assert.Equal(0, await bench.Count("LINE"));
            Assert.Equal(
                40.0,
                Bench.LineEnds((await bench.Entities("LINE", "Sheet1")).Single(l => (string)l["handle"] == made))[1],
                3
            );
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Copy_of_a_viewport_makes_a_second_viewport_in_one_undo_step(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            await bench.Call("create_layout", ("name", "Sheet1"), ("paper", "ISO A3"));
            JsonNode added = await bench.Call(
                "add_viewport",
                ("layout", "Sheet1"),
                ("frame", new[] { 10.0, 10.0, 210.0, 150.0 }),
                ("scale", 10.0),
                ("center", new[] { 500.0, 300.0 })
            );
            string viewport = (string)added["handles"][0];
            int before = (await bench.Entities("VIEWPORT", "Sheet1")).Length;

            JsonNode copied = await bench.Call(
                "copy",
                ("handles", new[] { viewport }),
                ("displacements", new[] { new[] { 0.0, 160.0 } })
            );

            string made = Strings(copied["created"]).Single();
            Assert.NotEqual(viewport, made, StringComparer.OrdinalIgnoreCase);
            JsonNode[] viewports = await bench.Entities("VIEWPORT", "Sheet1");
            Assert.Contains(viewports, v => (string)v["handle"] == made);
            Assert.Equal(before + 1, viewports.Length);

            await bench.Call("undo");
            Assert.DoesNotContain(await bench.Entities("VIEWPORT", "Sheet1"), v => (string)v["handle"] == made);
        }

        [Theory]
        [InlineData("STRETCH", true)]
        [InlineData("MIRROR", true)]
        [InlineData("ERASE", true)]
        [InlineData("TRIM", true)]
        [InlineData("EXTEND", true)]
        [InlineData("EXPLODE", true)]
        [InlineData("JOIN", true)]
        [InlineData("-ARRAY", true)]
        [InlineData("DRAWORDER", true)]
        [InlineData("OFFSET", false)]
        [InlineData("FILLET", false)]
        [InlineData("CHAMFER", false)]
        [InlineData("BREAK", false)]
        [InlineData("LENGTHEN", false)]
        [InlineData("-PURGE", false)]
        public void Only_the_commands_that_use_the_selection_made_before_them_are_refused_on_an_old_app(
            string command,
            bool takes
        )
        {
            Assert.Equal(takes, RemoteBackend.TakesUserSelection(new CommandScript().Word(command).Word("0,0")));
        }

        [Fact]
        public void A_command_after_an_edit_of_the_core_counts_as_a_command_that_starts()
        {
            var script = new CommandScript()
                .Word("OFFSET")
                .Make("current_layer", new CadMakeArgs().Set("name", "0"))
                .Word("ERASE");

            Assert.True(RemoteBackend.TakesUserSelection(script));
            Assert.False(RemoteBackend.TakesUserSelection(new CommandScript().Word("OFFSET").Word("ERASE")));
        }

        /// <summary>
        /// An app of an older version, which announces no <c>features</c>, behind a proxy; the agent works through it and the user's
        /// selection is made through a server of its own on the app.
        /// </summary>
        private sealed class OldApp : IAsyncDisposable
        {
            private readonly TestApp _app;
            private readonly AppProxy _proxy;

            private OldApp(TestApp app, AppProxy proxy, McpHarness agent, McpHarness user)
            {
                _app = app;
                _proxy = proxy;
                Agent = agent;
                User = user;
            }

            public McpHarness Agent { get; }

            public McpHarness User { get; }

            public CadRemoteDocument Document => ((RemoteBackend)User.Session.Backend).Document;

            public static async Task<OldApp> Start(bool stripFeatures)
            {
                TestApp app = TestApp.Start();
                AppProxy proxy = AppProxy.Start(app, stripFeatures);
                var agent = await McpHarness.StartAsync(new McpOptions { Attach = true, RemoteFolder = proxy.Folder });
                var user = await McpHarness.StartAsync(new McpOptions { Attach = true, RemoteFolder = app.Folder });
                await agent.CallAsync("new_drawing");
                return new OldApp(app, proxy, agent, user);
            }

            public async Task<string> Add(double x1, double y1, double x2, double y2) =>
                (string)
                    (await Agent.CallAsync("add_line", ("start", new[] { x1, y1 }), ("end", new[] { x2, y2 })))[
                        "handle"
                    ];

            public async ValueTask DisposeAsync()
            {
                await Agent.DisposeAsync();
                await User.DisposeAsync();
                _proxy.Dispose();
                _app.Dispose();
            }
        }

        [Fact]
        public async Task An_app_that_announced_no_ignoreSelection_is_refused_for_a_command_that_takes_the_selection()
        {
            await using OldApp old = await OldApp.Start(true);
            string first = await old.Add(0, 0, 50, 0);
            string theirs = await old.Add(0, 500, 50, 500);
            old.Document.Select(new[] { theirs });
            int typed = old.Document.GetHistory(1).Total;

            string refused = await old.Agent.FailAsync(
                "mirror",
                ("handles", new[] { first }),
                ("line_start", new[] { 0.0, 0.0 }),
                ("line_end", new[] { 0.0, 100.0 })
            );

            Assert.Contains("Deselect the objects selected in the app (Esc), or update the app.", refused);
            Assert.Equal(typed, old.Document.GetHistory(1).Total);
            Assert.Equal(new[] { theirs }, old.Document.GetSelectedObjects().Select(old.Document.HandleOf));
        }

        [Fact]
        public async Task An_app_that_announced_ignoreSelection_is_typed_to_through_a_proxy_and_keeps_the_users_selection()
        {
            await using OldApp app = await OldApp.Start(false);
            string first = await app.Add(0, 0, 50, 0);
            string theirs = await app.Add(0, 500, 50, 500);
            app.Document.Select(new[] { theirs });

            JsonNode mirrored = await app.Agent.CallAsync(
                "mirror",
                ("handles", new[] { first }),
                ("line_start", new[] { 0.0, 0.0 }),
                ("line_end", new[] { 0.0, 100.0 })
            );

            Assert.Single(mirrored["created"].AsArray());
            Assert.Equal(new[] { theirs }, app.Document.GetSelectedObjects().Select(app.Document.HandleOf));
        }

        [Fact]
        public async Task An_old_app_with_nothing_selected_is_typed_to_as_the_earlier_versions_did()
        {
            await using OldApp old = await OldApp.Start(true);
            string first = await old.Add(0, 0, 50, 0);

            JsonNode mirrored = await old.Agent.CallAsync(
                "mirror",
                ("handles", new[] { first }),
                ("line_start", new[] { 0.0, 0.0 }),
                ("line_end", new[] { 0.0, 100.0 })
            );

            Assert.Single(mirrored["created"].AsArray());
        }

        [Fact]
        public async Task An_old_app_is_typed_to_for_offset_and_lengthen_with_a_selection_but_not_for_stretch()
        {
            await using OldApp old = await OldApp.Start(true);
            string line = await old.Add(0, 0, 50, 0);
            string theirs = await old.Add(0, 500, 50, 500);
            old.Document.Select(new[] { theirs });

            // OFFSET and LENGTHEN never took the selection: typed, as the earlier versions did, the user's selection kept.
            JsonNode offset = await old.Agent.CallAsync(
                "offset",
                ("handle", line),
                ("side", new[] { 25.0, 5.0 }),
                ("distance", 5.0)
            );
            Assert.Single(offset["created"].AsArray());
            await old.Agent.CallAsync(
                "lengthen",
                ("handle", line),
                ("mode", "delta"),
                ("value", 10.0),
                ("end_point", new[] { 48.0, 0.0 })
            );
            Assert.Equal(new[] { theirs }, old.Document.GetSelectedObjects().Select(old.Document.HandleOf));

            // STRETCH takes it, whatever the script picks: refused, and nothing typed.
            int typed = old.Document.GetHistory(1).Total;
            string refused = await old.Agent.FailAsync(
                "stretch",
                ("window", new[] { 55.0, -5.0, 65.0, 5.0 }),
                ("displacement", new[] { 10.0, 0.0 })
            );
            Assert.Contains("Deselect the objects selected in the app (Esc), or update the app.", refused);
            Assert.Equal(typed, old.Document.GetHistory(1).Total);
        }
    }
}
