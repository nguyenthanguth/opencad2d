using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Remote;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// The tools that took a step back, put it forward again, grouped a plan's steps or offset a curve used to type U, REDO, UNDO
    /// BEgin, UNDO End and OFFSET on the command line of the app, which filled the user's history and could take a command of
    /// theirs for its own answers. They now ask the app through its own operations and write nothing on the command line, and a
    /// tool that still types refuses while the user has a command running.
    /// </summary>
    public class McpUndoWithoutTypingTests
    {
        public static IEnumerable<object[]> Modes => new[] { new object[] { "file" }, new object[] { "app" } };

        private static CadRemoteDocument AppDocument(Bench bench) =>
            ((RemoteBackend)bench.Harness.Session.Backend).Document;

        /// <summary>The lines the command line of the app holds, all of them (1 000 at most).</summary>
        private static string[] History(Bench bench) => AppDocument(bench).GetHistory(1000).Lines.ToArray();

        private const string TwoAdds =
            "[{\"tool\":\"add_line\",\"id\":\"l\",\"arguments\":{\"start\":[0,50],\"end\":[50,50]}},"
            + "{\"tool\":\"add_circle\",\"arguments\":{\"center\":[25,25],\"radius\":5}}]";

        [Fact]
        public async Task A_plan_undo_redo_and_offset_write_nothing_on_the_command_line_of_the_app()
        {
            await using Bench bench = await Bench.Start("app");
            string line = await bench.Add("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 100.0, 0.0 }));
            string[] before = History(bench);

            JsonNode plan = await bench.Call("run_plan", ("steps", JsonNode.Parse(TwoAdds)));
            Assert.True((bool)plan["ok"], (string)plan["message"]);
            Assert.Equal(3, await bench.Count());

            // The plan is one step: one undo takes both adds back, one redo puts them again.
            Assert.True((bool)(await bench.Call("undo"))["undone"]);
            Assert.Equal(1, await bench.Count());
            Assert.True((bool)(await bench.Call("redo"))["redone"]);
            Assert.Equal(3, await bench.Count());
            Assert.True((bool)(await bench.Call("undo"))["undone"]);
            Assert.Equal(1, await bench.Count());

            await bench.Call("offset", ("handle", line), ("side", new[] { 50.0, 10.0 }), ("distance", 10.0));
            await bench.Call("offset", ("handle", line), ("side", new[] { 50.0, -25.0 }));
            Assert.Equal(3, await bench.Count("LINE"));

            Assert.Equal(before, History(bench));
            Assert.False(AppDocument(bench).GetHistory(1).IsRunning);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task The_undo_tool_stops_at_the_start_of_an_open_undo_group(string mode)
        {
            await using Bench bench = await Bench.Start(mode, scripts: true);
            await bench.Add("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 5.0, 5.0 }));
            await bench.Call("run_command", ("text", "UNDO\nBE"));
            await bench.Add("add_line", ("start", new[] { 0.0, 10.0 }), ("end", new[] { 5.0, 10.0 }));

            Assert.True((bool)(await bench.Call("undo"))["undone"]);
            Assert.False((bool)(await bench.Call("undo"))["undone"]);
            Assert.Equal(1, await bench.Count());
        }

        [Fact]
        public async Task A_tool_that_groups_its_own_steps_writes_nothing_on_the_command_line_either()
        {
            await using Bench bench = await Bench.Start("app");
            string[] before = History(bench);

            // create_layout adds the layout and sets its page up in one group, as a plan groups its steps.
            await bench.Call("create_layout", ("name", "Sheet1"));

            Assert.Equal(before, History(bench));
            Assert.Contains("Sheet1", (await bench.Harness.CallAsync("list_layouts")).ToJsonString());
            Assert.True((bool)(await bench.Call("undo"))["undone"]);
            Assert.DoesNotContain("Sheet1", (await bench.Harness.CallAsync("list_layouts")).ToJsonString());
            Assert.Equal(before, History(bench));
        }

        [Fact]
        public async Task Undo_of_a_plan_that_failed_puts_everything_back_and_writes_nothing_on_the_command_line()
        {
            await using Bench bench = await Bench.Start("app");
            await bench.Add("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 5.0, 5.0 }));
            string[] before = History(bench);

            JsonNode plan = await bench.Call(
                "run_plan",
                (
                    "steps",
                    JsonNode.Parse(
                        TwoAdds.TrimEnd(']') + ",{\"tool\":\"erase\",\"arguments\":{\"handles\":[\"FFFFF\"]}}]"
                    )
                )
            );

            Assert.False((bool)plan["ok"]);
            Assert.True((bool)plan["rolledBack"]);
            Assert.Equal(1, await bench.Count());
            Assert.Equal(before, History(bench));
            Assert.True((bool)(await bench.Call("undo"))["undone"]);
            Assert.Equal(0, await bench.Count());
        }

        [Fact]
        public async Task Redo_with_nothing_taken_back_says_so_and_changes_nothing()
        {
            await using Bench bench = await Bench.Start("app");

            // Nothing was undone yet.
            JsonNode none = await bench.Call("redo");
            Assert.False((bool)none["redone"]);
            Assert.Equal("There was nothing to do again.", (string)none["message"]);

            await bench.Add("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 5.0, 5.0 }));
            await bench.Call("undo");
            Assert.True((bool)(await bench.Call("redo"))["redone"]);
            Assert.Equal(1, await bench.Count());

            // The step is put again: a second redo has nothing left.
            JsonNode again = await bench.Call("redo");
            Assert.False((bool)again["redone"]);
            Assert.Equal("There was nothing to do again.", (string)again["message"]);

            // Past the beginning of the list: undo says so, and a redo then puts the one step again, once.
            Assert.True((bool)(await bench.Call("undo"))["undone"]);
            JsonNode past = await bench.Call("undo");
            Assert.False((bool)past["undone"]);
            Assert.True((bool)(await bench.Call("redo"))["redone"]);
            Assert.False((bool)(await bench.Call("redo"))["redone"]);
            Assert.Equal(1, await bench.Count());
        }

        [Theory]
        [InlineData("undo")]
        [InlineData("redo")]
        [InlineData("offset")]
        [InlineData("trim")]
        [InlineData("run_plan")]
        public async Task A_tool_that_would_type_is_refused_while_the_users_command_runs_and_leaves_it_running(
            string tool
        )
        {
            await using Bench bench = await Bench.Start("app", scripts: true);
            string line = await bench.Add("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 100.0, 0.0 }));
            await bench.Call("run_command", ("text", "LINE\n0,200\n10,200\n"));
            CadRemoteHistory started = AppDocument(bench).GetHistory(1000);
            Assert.True(started.IsRunning);
            int lines = await bench.Count("LINE");

            (string, object)[] arguments =
                tool == "offset"
                    ? new (string, object)[] { ("handle", line), ("side", new[] { 50.0, 10.0 }), ("distance", 10.0) }
                : tool == "trim" ? new (string, object)[] { ("pick_points", new[] { new[] { 80.0, 0.0 } }) }
                : tool == "run_plan" ? new (string, object)[] { ("steps", JsonNode.Parse(TwoAdds)) }
                : Array.Empty<(string, object)>();
            string message = await bench.Fail(tool, arguments);

            Assert.Contains("The app is busy with a command of the user: LINE", message);

            // Nothing was typed and the command goes on where it was: its next point is the user's to give.
            CadRemoteHistory now = AppDocument(bench).GetHistory(1000);
            Assert.True(now.IsRunning);
            Assert.Equal(started.Lines, now.Lines);
            Assert.Equal(started.Prompt, now.Prompt);
            await bench.Call("run_command", ("text", "\u001b"));
            Assert.False(AppDocument(bench).GetHistory(1).IsRunning);
            Assert.Equal(lines, await bench.Count("LINE"));
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Offset_through_a_point_with_the_source_erased_gives_the_curve_through_it(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string line = await bench.Add("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 100.0, 0.0 }));

            JsonNode result = await bench.Call(
                "offset",
                ("handle", line),
                ("side", new[] { 50.0, 30.0 }),
                ("erase_source", true)
            );

            string[] created = result["created"].AsArray().Select(n => (string)n).ToArray();
            Assert.Single(created);
            Assert.Equal(new[] { line }, result["erased"].AsArray().Select(n => (string)n).ToArray());
            JsonNode[] lines = await bench.Entities("LINE");
            Assert.Single(lines);
            double[] ends = Bench.LineEnds(lines[0]);
            Assert.Equal(30.0, ends[1], 3);
            Assert.Equal(30.0, ends[3], 3);
            Assert.Equal(created[0], (string)lines[0]["handle"]);

            // One undo step takes the new line away and brings the old one back.
            await bench.Call("undo");
            JsonNode[] back = await bench.Entities("LINE");
            Assert.Single(back);
            Assert.Equal(line, (string)back[0]["handle"]);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Offset_by_a_distance_keeps_the_source_unless_it_is_asked_to_erase_it(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string line = await bench.Add("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 100.0, 0.0 }));

            JsonNode kept = await bench.Call(
                "offset",
                ("handle", line),
                ("side", new[] { 50.0, 10.0 }),
                ("distance", 10.0)
            );
            Assert.Single(kept["created"].AsArray());
            Assert.Empty(kept["erased"].AsArray());
            Assert.Equal(2, await bench.Count("LINE"));

            JsonNode erased = await bench.Call(
                "offset",
                ("handle", line),
                ("side", new[] { 50.0, -10.0 }),
                ("distance", 10.0),
                ("erase_source", true)
            );
            Assert.Single(erased["created"].AsArray());
            Assert.Equal(new[] { line }, erased["erased"].AsArray().Select(n => (string)n).ToArray());
            Assert.Equal(2, await bench.Count("LINE"));
        }

        /// <summary>The Erase option OFFSET shows as the current one, read by starting it and finding it unfinished; ends it again.</summary>
        private static string EraseOption(Bench bench)
        {
            var editing = (IDrawingEditing)bench.Harness.Session.Backend;

            try
            {
                editing.Run(new CommandScript().Word("OFFSET"));
            }
            catch (InvalidOperationException e)
            {
                const string Marker = "Erase source=";
                int at = e.Message.IndexOf(Marker, StringComparison.Ordinal);
                Assert.True(at >= 0, e.Message);
                return e.Message.Substring(at + Marker.Length, 3).TrimEnd(' ', '|');
            }

            throw new InvalidOperationException("OFFSET ended with no input.");
        }

        [Fact]
        public async Task Offset_leaves_the_users_selection_command_line_and_offset_settings_as_they_were()
        {
            await using Bench bench = await Bench.Start("app");
            string line = await bench.Add("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 100.0, 0.0 }));
            string other = await bench.Add("add_line", ("start", new[] { 0.0, 50.0 }), ("end", new[] { 100.0, 50.0 }));
            var editing = (IDrawingEditing)bench.Harness.Session.Backend;

            // The user has Erase on, a distance of 7 and a line selected.
            editing.Run(new CommandScript().Word("OFFSET").Word("E").Word("Y").Word("7").Enter());
            AppDocument(bench).Select(new[] { other });
            object distance = bench.Harness.Session.Backend.Variable("OFFSETDIST");
            string[] before = History(bench);

            // The tool's own offsets keep the source (the user has Erase on) and then erase it (the user's Erase was not asked).
            await bench.Call("offset", ("handle", line), ("side", new[] { 50.0, 10.0 }), ("distance", 10.0));
            await bench.Call("offset", ("handle", line), ("side", new[] { 50.0, -10.0 }), ("erase_source", true));

            Assert.Equal(before, History(bench));
            Assert.Equal(
                new[] { other },
                AppDocument(bench).GetSelectedObjects().Select(AppDocument(bench).HandleOf).ToArray()
            );
            Assert.Equal(distance, bench.Harness.Session.Backend.Variable("OFFSETDIST"));
            Assert.Equal("Yes", EraseOption(bench));
        }

        [Fact]
        public async Task An_offset_through_a_point_on_an_app_without_the_feature_is_refused_before_anything_is_sent()
        {
            using TestApp app = TestApp.Start();
            await app.OpenAsync(Drawings.Plate(TestFolder.Make("offset-old")));
            using AppProxy proxy = AppProxy.Start(app, true);
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = proxy.Folder }
            );
            await harness.CallAsync("info");
            CadRemoteDocument document = ((RemoteBackend)harness.Session.Backend).Document;
            var curve = (DxfCurve)document.GetObjects().First(e => e is DxfCurve);
            proxy.Reset();

            CadRemoteException refused = Assert.Throws<CadRemoteException>(() =>
                document.Offset(curve, new GeoPoint2(1000, 1000), true)
            );

            Assert.Contains("update OpenCAD2D", refused.Message);
            Assert.Equal(0, proxy.Count("commit"));

            // The tool types OFFSET as before for such an app: it does not ask for what the app lacks.
            JsonNode made = await harness.CallAsync(
                "offset",
                ("handle", document.HandleOf(curve)),
                ("side", new[] { 1000.0, 1000.0 }),
                ("distance", 10.0)
            );
            Assert.Single(made["created"].AsArray());
            Assert.Equal(0, proxy.Count("commit"));
        }

        [Fact]
        public async Task An_app_without_the_features_is_typed_to_as_the_earlier_versions_did()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("undo-old"));
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app, true);
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = proxy.Folder }
            );

            Assert.Empty(harness.Session.Features);
            JsonNode plan = await harness.CallAsync("run_plan", ("steps", JsonNode.Parse(TwoAdds)));
            Assert.True((bool)plan["ok"], (string)plan["message"]);
            Assert.True((bool)(await harness.CallAsync("undo"))["undone"]);
            Assert.True((bool)(await harness.CallAsync("redo"))["redone"]);
            Assert.False((bool)(await harness.CallAsync("redo"))["redone"]);

            // U at the beginning of the list says "Nothing to undo", which is no step taken back.
            Assert.True((bool)(await harness.CallAsync("undo"))["undone"]);
            Assert.False((bool)(await harness.CallAsync("undo"))["undone"]);
            Assert.False((bool)(await harness.CallAsync("undo"))["undone"]);
            Assert.True((bool)(await harness.CallAsync("redo"))["redone"]);

            JsonNode history = await harness.CallAsync("command_history", ("count", 50));
            string typed = string.Join("\n", history["lines"].AsArray().Select(n => (string)n));
            Assert.Contains("UNDO", typed);
            Assert.Contains("REDO", typed);
            Assert.Equal(0, proxy.Count("undo"));
            Assert.Equal(0, proxy.Count("redo"));
            Assert.Equal(0, proxy.Count("undoGroup"));
        }

        [Fact]
        public async Task An_app_with_the_features_is_asked_for_each_step_and_for_the_group_once_each()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("undo-new"));
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = proxy.Folder }
            );

            Assert.True(harness.Session.HasFeature("undo"));
            JsonNode plan = await harness.CallAsync("run_plan", ("steps", JsonNode.Parse(TwoAdds)));
            Assert.True((bool)plan["ok"], (string)plan["message"]);
            await harness.CallAsync("undo");
            await harness.CallAsync("redo");

            Assert.Equal(2, proxy.Count("undoGroup"));
            Assert.Equal(1, proxy.Count("undo"));
            Assert.Equal(1, proxy.Count("redo"));
            Assert.Equal(0, proxy.Count("command"));
        }

        // ---- TRIM and EXTEND in both modes ----

        /// <summary>A horizontal line from (0, 0) to (100, 0) and an upright one from (50, -50) to (50, 50), which cross at (50, 0).</summary>
        private static async Task<(string Horizontal, string Upright)> Cross(Bench bench)
        {
            string horizontal = await bench.Add(
                "add_line",
                ("start", new[] { 0.0, 0.0 }),
                ("end", new[] { 100.0, 0.0 })
            );
            string upright = await bench.Add(
                "add_line",
                ("start", new[] { 50.0, -50.0 }),
                ("end", new[] { 50.0, 50.0 })
            );
            return (horizontal, upright);
        }

        private static void SetMode(Bench bench, int mode) =>
            ((IDrawingEditing)bench.Harness.Session.Backend).SetVariable("TRIMEXTENDMODE", mode);

        public static IEnumerable<object[]> ModesAndTrimModes =>
            new[]
            {
                new object[] { "file", 0 },
                new object[] { "file", 1 },
                new object[] { "app", 0 },
                new object[] { "app", 1 },
            };

        [Theory]
        [MemberData(nameof(ModesAndTrimModes))]
        public async Task Trim_with_every_object_an_edge_cuts_the_part_picked_in_both_trim_modes(
            string mode,
            int trimMode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            (string horizontal, _) = await Cross(bench);
            SetMode(bench, trimMode);

            JsonNode result = await bench.Call("trim", ("pick_points", new[] { new[] { 80.0, 0.0 } }));

            Assert.Contains(horizontal, result["changed"].AsArray().Select(n => (string)n));
            JsonNode cut = (await bench.Entities("LINE")).Single(l => (string)l["handle"] == horizontal);
            double[] ends = Bench.LineEnds(cut);
            Assert.Equal(0.0, Math.Min(ends[0], ends[2]), 3);
            Assert.Equal(50.0, Math.Max(ends[0], ends[2]), 3);
        }

        [Theory]
        [MemberData(nameof(ModesAndTrimModes))]
        public async Task Trim_at_the_edges_given_cuts_at_them_in_both_trim_modes(string mode, int trimMode)
        {
            await using Bench bench = await Bench.Start(mode);
            (string horizontal, string upright) = await Cross(bench);
            string spare = await bench.Add("add_line", ("start", new[] { 80.0, -50.0 }), ("end", new[] { 80.0, 50.0 }));
            SetMode(bench, trimMode);

            await bench.Call("trim", ("pick_points", new[] { new[] { 95.0, 0.0 } }), ("edges", new[] { upright }));

            // The line at 80 is not an edge here, so the trim goes to the one at 50 and not to it.
            JsonNode cut = (await bench.Entities("LINE")).Single(l => (string)l["handle"] == horizontal);
            double[] ends = Bench.LineEnds(cut);
            Assert.Equal(50.0, Math.Max(ends[0], ends[2]), 3);
            Assert.NotNull(spare);
        }

        [Theory]
        [MemberData(nameof(ModesAndTrimModes))]
        public async Task Extend_runs_the_end_picked_to_the_boundary_in_both_trim_modes(string mode, int trimMode)
        {
            await using Bench bench = await Bench.Start(mode);
            string shortLine = await bench.Add("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 30.0, 0.0 }));
            string boundary = await bench.Add(
                "add_line",
                ("start", new[] { 50.0, -50.0 }),
                ("end", new[] { 50.0, 50.0 })
            );
            SetMode(bench, trimMode);

            JsonNode all = await bench.Call("extend", ("pick_points", new[] { new[] { 28.0, 0.0 } }));
            Assert.Contains(shortLine, all["changed"].AsArray().Select(n => (string)n));
            double[] ends = Bench.LineEnds(
                (await bench.Entities("LINE")).Single(l => (string)l["handle"] == shortLine)
            );
            Assert.Equal(50.0, Math.Max(ends[0], ends[2]), 3);

            // Put it back, and give the boundary as the one edge.
            await bench.Call("undo");
            JsonNode given = await bench.Call(
                "extend",
                ("pick_points", new[] { new[] { 28.0, 0.0 } }),
                ("boundaries", new[] { boundary })
            );
            Assert.Contains(shortLine, given["changed"].AsArray().Select(n => (string)n));
        }

        [Theory]
        [InlineData("trim")]
        [InlineData("extend")]
        public async Task Trim_and_extend_in_Standard_mode_work_and_leave_the_users_selection_as_it_is(string tool)
        {
            await using Bench bench = await Bench.Start("app");
            string target = await bench.Add(
                "add_line",
                ("start", new[] { 0.0, 0.0 }),
                ("end", new[] { tool == "trim" ? 100.0 : 30.0, 0.0 })
            );
            await bench.Add("add_line", ("start", new[] { 50.0, -50.0 }), ("end", new[] { 50.0, 50.0 }));
            string theirs = await bench.Add(
                "add_line",
                ("start", new[] { 0.0, 500.0 }),
                ("end", new[] { 50.0, 500.0 })
            );
            SetMode(bench, 0);
            AppDocument(bench).Select(new[] { theirs });

            JsonNode result = await bench.Call(
                tool,
                ("pick_points", new[] { new[] { tool == "trim" ? 80.0 : 28.0, 0.0 } })
            );

            Assert.Contains(target, result["changed"].AsArray().Select(n => (string)n));
            double[] ends = Bench.LineEnds((await bench.Entities("LINE")).Single(l => (string)l["handle"] == target));
            Assert.Equal(50.0, Math.Max(ends[0], ends[2]), 3);
            Assert.Equal(
                new[] { theirs },
                AppDocument(bench).GetSelectedObjects().Select(AppDocument(bench).HandleOf).ToArray()
            );
        }

        [Fact]
        public void An_error_line_the_app_writes_for_U_or_REDO_is_no_step_taken_and_is_told_as_it_is()
        {
            // An app short of memory writes this line for REDO; read as a line that is not the echo, it passed for a step done.
            string[] output =
            {
                "Command: REDO",
                "*Error* Exception of type 'System.OutOfMemoryException' was thrown.",
            };

            InvalidOperationException told = Assert.Throws<InvalidOperationException>(() =>
                RemoteBackend.ThrowIfFailed(output, "redo")
            );

            Assert.Contains("The app could not redo", told.Message);
            Assert.Contains("OutOfMemoryException", told.Message);
            RemoteBackend.ThrowIfFailed(new[] { "Command: REDO", "REMOTE", "Everything has been redone" }, "redo");
        }
    }
}
