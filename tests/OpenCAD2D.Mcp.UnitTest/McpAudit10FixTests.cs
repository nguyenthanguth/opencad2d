using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipelines;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// Regression tests for the audit10 MCP findings in scope (RemoteBackend, LocalBackend, McpSession, McpKit,
    /// McpOutput, McpViews, SnapshotStore, PlanRunner, PlanSchema, PlanTransaction, CheckedTool, StatusTools,
    /// VariableTools, MeasureTools).
    /// </summary>
    public class McpAudit10FixTests
    {
        private static async Task<McpHarness> FileHarness(string name, bool scripts = false, bool readOnly = false) =>
            await McpHarness.StartAsync(
                new McpOptions
                {
                    File = Drawings.Plate(TestFolder.Make(name)),
                    AllowScripts = scripts,
                    ReadOnly = readOnly,
                }
            );

        private static async Task<JsonNode> Plan(
            McpHarness harness,
            string steps,
            bool dryRun = false,
            bool stop = true
        ) =>
            await harness.CallAsync(
                "run_plan",
                ("steps", JsonNode.Parse(steps)),
                ("dry_run", dryRun),
                ("stop_on_error", stop)
            );

        internal static async Task<CallToolResult> RunCustomPlanAsync(
            McpSession session,
            IEnumerable<McpServerTool> customTools,
            string stepsJson,
            bool dryRun = false,
            bool stopOnError = true
        )
        {
            var tools = new McpServerPrimitiveCollection<McpServerTool>();

            foreach (McpServerTool tool in customTools)
            {
                tools.Add(tool);
            }

            var planTools = new PlanTools(session, tools);
            tools.Add(
                McpServerTool.Create(
                    (
                        PlanStep[] steps,
                        bool dry_run,
                        bool stop_on_error,
                        RequestContext<CallToolRequestParams> context,
                        CancellationToken cancel
                    ) => planTools.RunPlan(steps, dry_run, stop_on_error, context, cancel),
                    new McpServerToolCreateOptions { Name = "run_plan" }
                )
            );

            var toServer = new Pipe();
            var toClient = new Pipe();
            using var stop = new CancellationTokenSource();
            var options = new McpServerOptions
            {
                ServerInfo = new Implementation { Name = "test", Version = "1.0.0" },
                ToolCollection = tools,
            };
            await using McpServer server = McpServer.Create(
                new StreamServerTransport(toServer.Reader.AsStream(), toClient.Writer.AsStream()),
                options
            );
            Task run = server.RunAsync(stop.Token);
            await using McpClient client = await McpClient.CreateAsync(
                new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream())
            );
            CallToolResult result = await client
                .CallToolAsync(
                    "run_plan",
                    new Dictionary<string, object>
                    {
                        ["steps"] = JsonNode.Parse(stepsJson),
                        ["dry_run"] = dryRun,
                        ["stop_on_error"] = stopOnError,
                    }
                )
                .AsTask();
            stop.Cancel();

            try
            {
                await run.WaitAsync(TimeSpan.FromSeconds(5));
            }
            catch (OperationCanceledException) { }

            return result;
        }

        // ---- Row 12 (HIGH) ----

        [Fact]
        public async Task Row12_Attached_erase_and_set_properties_respect_locked_layers_viewports_and_atomicity()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("r12"));
            await app.OpenAsync(path);
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );

            await harness.CallAsync("add_layer", ("name", "Walls"));
            string line = (string)
                (
                    await harness.CallAsync(
                        "add_line",
                        ("start", new[] { 0.0, 0.0 }),
                        ("end", new[] { 50.0, 0.0 }),
                        ("layer", "Walls")
                    )
                )["handle"];
            await harness.CallAsync("set_layer", ("name", "Walls"), ("locked", true));

            string eraseError = await harness.FailAsync("erase", ("handles", new[] { line }));
            Assert.Contains("locked", eraseError, StringComparison.OrdinalIgnoreCase);
            Assert.NotNull(await harness.CallAsync("get_entity", ("handle", line)));

            string propError = await harness.FailAsync("set_properties", ("handles", new[] { line }), ("color", 1));
            Assert.Contains("locked", propError, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("BYLAYER", (string)(await harness.CallAsync("get_entity", ("handle", line)))["color"]);

            // Viewport properties: atomic when one property fails, and works when valid.
            await harness.CallAsync("add_layer", ("name", "VpLayer"));
            string vp = (string)
                (
                    await harness.CallAsync(
                        "add_viewport",
                        ("layout", "Layout1"),
                        ("frame", new[] { 10.0, 10.0, 110.0, 90.0 }),
                        ("scale", 10.0)
                    )
                )["handles"][0];
            await harness.FailAsync(
                "set_properties",
                ("handles", new[] { vp }),
                ("color", 1),
                ("linetype", "NO_SUCH_LINETYPE")
            );
            JsonNode vpAfterFail = await harness.CallAsync("get_entity", ("handle", vp));
            Assert.NotEqual("1", (string)vpAfterFail["color"]);

            await harness.CallAsync(
                "set_properties",
                ("handles", new[] { vp }),
                ("layer", "VpLayer"),
                ("color", 3),
                ("linetype", "BYLAYER")
            );
            JsonNode vpAfterOk = await harness.CallAsync("get_entity", ("handle", vp));
            Assert.Equal("VpLayer", (string)vpAfterOk["layer"]);
            Assert.Equal("3", (string)vpAfterOk["color"]);

            // Empty layer or linetype string is refused rather than silently ignored.
            string unlocked = (string)
                (await harness.CallAsync("add_line", ("start", new[] { 0.0, 10.0 }), ("end", new[] { 20.0, 10.0 })))[
                    "handle"
                ];
            await harness.FailAsync("set_properties", ("handles", new[] { unlocked }), ("layer", ""), ("color", 2));
            Assert.Equal("BYLAYER", (string)(await harness.CallAsync("get_entity", ("handle", unlocked)))["color"]);
        }

        // ---- Row 13 (HIGH) ----

        [Fact]
        public async Task Row13_Plan_stops_and_rolls_back_when_step_takes_group_back_inside_apply_edit()
        {
            await using McpHarness harness = await FileHarness("r13src");
            LocalBackend local = Assert.IsType<LocalBackend>(harness.Session.Backend);
            int before = local.Entities("Model").Count;

            McpServerTool addLine = McpServerTool.Create(
                () =>
                {
                    local.Add(
                        new DxfEntity[] { new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) },
                        "Model"
                    );
                    return new { ok = true };
                },
                new McpServerToolCreateOptions { Name = "step_add" }
            );
            McpServerTool takeBack = McpServerTool.Create(() => harness.Session.Run("step_boom", true, _ =>
                    {
                        CadEditResult res = local.Document.ApplyEdit("Boom", Array.Empty<CadEditRecord>(), __ =>
                            throw new InvalidOperationException("Exploded inside ApplyEdit.")
                        );
                        if (!res.Succeeded)
                        {
                            throw new InvalidOperationException(res.Message);
                        }

                        return new { ok = true };
                    }), new McpServerToolCreateOptions { Name = "step_boom" });
            bool saved = false;
            McpServerTool writeFile = McpServerTool.Create(
                () =>
                {
                    saved = true;
                    return new { written = true };
                },
                new McpServerToolCreateOptions { Name = "step_save" }
            );

            CallToolResult raw = await RunCustomPlanAsync(
                harness.Session,
                new[] { addLine, takeBack, writeFile },
                "[{\"id\":\"s1\",\"tool\":\"step_add\",\"arguments\":{}},"
                    + "{\"id\":\"s2\",\"tool\":\"step_boom\",\"arguments\":{}},"
                    + "{\"id\":\"s3\",\"tool\":\"step_save\",\"arguments\":{}}]",
                dryRun: false,
                stopOnError: false
            );
            string text = string.Join("\n", raw.Content.OfType<TextContentBlock>().Select(t => t.Text));
            Assert.False(raw.IsError == true, text);
            JsonNode result = JsonNode.Parse(text);

            Assert.True((bool)result["rolledBack"]);
            Assert.False((bool)result["changed"]);
            Assert.False(saved);
            Assert.True((bool)result["steps"][2]["skipped"]);
            Assert.False(local.Document.IsInGroup);
            Assert.Equal(before, local.Entities("Model").Count);
        }

        // ---- Row 14 (HIGH) ----

        [Fact]
        public async Task Row14_Plan_rolls_back_release_snapshot_and_zoom_in_dry_run()
        {
            await using McpHarness file = await FileHarness("r14file");
            string snap = (string)(await file.CallAsync("snapshot"))["snapshot"];

            JsonNode dryRelease = await Plan(
                file,
                "[{\"tool\":\"release_snapshot\",\"arguments\":{\"snapshot\":\"" + snap + "\"}}]",
                dryRun: true
            );
            Assert.True((bool)dryRelease["ok"], dryRelease.ToJsonString());
            JsonNode status = await file.CallAsync("server_status");
            Assert.Contains(snap, status["snapshots"].AsArray().Select(n => (string)n));

            // File mode: dry_run zoom_window must restore McpViews.
            await file.CallAsync("zoom_window", ("box", new[] { 0.0, 0.0, 100.0, 100.0 }));
            JsonNode dryZoom = await Plan(
                file,
                "[{\"tool\":\"zoom_window\",\"arguments\":{\"box\":[10,10,20,20]}}]",
                dryRun: true
            );
            Assert.True((bool)dryZoom["ok"], (string)dryZoom["message"]);
            LocalBackend local = Assert.IsType<LocalBackend>(file.Session.Backend);
            Assert.Equal(new[] { 0.0, 0.0, 100.0, 100.0 }, McpViews.Get(local.Document, "Model"));

            // Attach mode: dry_run zoom_window must roll back and not push a ZOOM undo step.
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("r14att"));
            await app.OpenAsync(path);
            await using McpHarness attached = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );
            JsonNode attDryZoom = await Plan(
                attached,
                "[{\"tool\":\"zoom_window\",\"arguments\":{\"box\":[10,10,20,20]}}]",
                dryRun: true
            );
            Assert.True((bool)attDryZoom["ok"], (string)attDryZoom["message"]);
            Assert.True((bool)attDryZoom["rolledBack"]);
            Assert.False((bool)(await attached.CallAsync("undo"))["undone"]);
        }

        // ---- Row 15 (HIGH) ----

        [Fact]
        public async Task Row15_Plan_refuses_forbidden_commands_in_multiline_and_lisp_run_command()
        {
            await using McpHarness harness = await FileHarness("r15", scripts: true);

            string[] badScripts =
            {
                "REGEN\nQSAVE\n",
                "(command \"_QSAVE\")",
                "(command \"-SAVEAS\" \"\" \"copy.dxf\")",
                "(command \"REGEN\" \"QSAVE\")",
                "(if t (command \"_QSAVE\"))",
                "(c:qsave)",
                "(setq x 1)\nQSAVE\n",
                "(setvar \"CMDECHO\" 0)\nU\n",
                "REGEN\nUNDO Control None\n",
                "REGEN QSAVE",
                "_QSAVE",
                ".SAVEAS",
                "-SAVE",
            };

            foreach (string bad in badScripts)
            {
                string steps = JsonSerializer.Serialize(
                    new[] { new { tool = "run_command", arguments = new { text = bad } } }
                );
                JsonNode refused = await Plan(harness, steps, dryRun: true);
                Assert.False((bool)refused["ok"], "Expected refusal for script: " + bad);
                Assert.Contains("not allowed", (string)refused["steps"][0]["error"]);
            }

            // A non-literal first command argument in (command ...) is refused with a reason explaining it cannot be verified.
            foreach (string dynamicScript in new[] { "(command (strcat \"Q\" \"SAVE\"))", "(command pause)" })
            {
                string steps = JsonSerializer.Serialize(
                    new[] { new { tool = "run_command", arguments = new { text = dynamicScript } } }
                );
                JsonNode refused = await Plan(harness, steps, dryRun: true);
                Assert.False((bool)refused["ok"], "Expected refusal for dynamic script: " + dynamicScript);
                string err = (string)refused["steps"][0]["error"];
                Assert.Contains("not allowed", err);
                Assert.Contains("non-literal", err);
                Assert.DoesNotContain("steps through the history", err);
            }

            // Ordinary drafting scripts whose prompt answers/keywords (including after default-taking blank lines or "")
            // happen to share command names must pass.
            string[] goodScripts =
            {
                "CIRCLE 50,50 5\n\n",
                "(command \"LINE\" '(0 0) '(10 0) \"\")",
                "-LAYER\nNew\nWALLS\n\n",
                "-VIEW\nSave\nV1\n",
                "UCS\nSave\nU1\n",
                "TEXT\n0,0\n2.5\n0\nOpen area\n",
                "TEXT\n0,0\n2.5\n\nOpen area\n",
                "TEXT\n0,0\n2.5\n\nNew wall\n",
                "(command \"-LAYER\")\nNew\nWALLS\n\n",
                "(command \"-LAYER\" \"New\" \"WALLS\" \"\")",
                "(command \"_.-VIEW\" \"_Save\" \"V2\")",
                "(command \"TEXT\" '(0 0) 2.5 0 \"Open area\")",
                "(command \"TEXT\" \"0,0\" \"2.5\" \"\" \"Open\")",
            };

            foreach (string good in goodScripts)
            {
                string goodSteps = JsonSerializer.Serialize(
                    new[] { new { tool = "run_command", arguments = new { text = good } } }
                );
                JsonNode ok = await Plan(harness, goodSteps, dryRun: true);
                Assert.True((bool)ok["ok"], "Expected success for script " + good + " but got: " + ok.ToJsonString());
            }
        }

        // ---- Row 16 (HIGH) ----

        [Fact]
        public async Task Row16_Attached_plan_pins_target_drawing_when_active_tab_changes_mid_plan()
        {
            using TestApp app = TestApp.Start();
            string pathA = Drawings.Plate(TestFolder.Make("r16a"));
            string pathB = Drawings.Plate(TestFolder.Make("r16b"));
            await app.OpenAsync(pathA);

            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );
            await using McpHarness other = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );

            // harness has _chosen == null, so its Backend points to active docA.
            IDrawingBackend pinned = harness.Session.Backend;
            Assert.Equal(pathA, pinned.Path);

            McpServerTool addLine = McpServerTool.Create(
                () =>
                {
                    harness.Session.Run("step_add", true, d =>
                        d.Add(new DxfEntity[] { new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)) }, "Model")
                    );
                    return new { ok = true };
                },
                new McpServerToolCreateOptions { Name = "step_add" }
            );
            McpServerTool switchTab = McpServerTool.Create(
                () =>
                {
                    // Simulate user opening/activating docB in the app while the plan is mid-flight.
                    other.Session.Open(pathB, false);
                    return new { switched = true };
                },
                new McpServerToolCreateOptions { Name = "step_switch" }
            );

            CallToolResult raw = await RunCustomPlanAsync(
                harness.Session,
                new[] { addLine, switchTab },
                "[{\"id\":\"s1\",\"tool\":\"step_add\",\"arguments\":{}},"
                    + "{\"id\":\"s2\",\"tool\":\"step_switch\",\"arguments\":{}},"
                    + "{\"id\":\"s3\",\"tool\":\"step_add\",\"arguments\":{}}]",
                dryRun: true,
                stopOnError: true
            );
            string text = string.Join("\n", raw.Content.OfType<TextContentBlock>().Select(t => t.Text));
            Assert.False(raw.IsError == true, text);
            JsonNode result = JsonNode.Parse(text);

            Assert.True((bool)result["ok"], (string)result["message"]);
            Assert.True((bool)result["rolledBack"]);

            // docB must remain untouched (4 entities, not 5!).
            JsonNode infoB = await other.CallAsync("info");
            Assert.Equal(pathB, (string)infoB["path"]);
            Assert.Equal(4, (int)infoB["entityCount"]);
        }

        // ---- Row 17 (HIGH) ----

        [Fact]
        public async Task Row17_Attached_app_restart_clears_snapshots_and_avoids_drawing_key_collision()
        {
            string path = Drawings.Plate(TestFolder.Make("r17"));
            string folder = TestFolder.Make("r17app");
            McpHarness harness;
            string snap;

            using (TestApp first = TestApp.Start(folder))
            {
                await first.OpenAsync(path);
                harness = await McpHarness.StartAsync(new McpOptions { Attach = true, RemoteFolder = folder });
                snap = (string)(await harness.CallAsync("snapshot"))["snapshot"];
            }

            await using (harness)
            {
                using TestApp second = TestApp.Start(folder);
                await second.OpenAsync(path);

                Assert.Contains("OpenCAD2D was restarted", await harness.FailAsync("info"));

                JsonNode status = await harness.CallAsync("server_status");
                Assert.Empty(status["snapshots"].AsArray());

                string resetError = await harness.FailAsync("reset", ("snapshot", snap));
                Assert.Contains("There is no snapshot " + snap, resetError);
            }
        }

        // ---- Row 48 (MEDIUM) ----

        [Fact]
        public async Task Row48_Dollar_prefixed_strings_are_type_checked_in_direct_calls_and_after_fill()
        {
            await using McpHarness harness = await FileHarness("r48");

            string directError = await harness.FailAsync(
                "add_circle",
                ("center", new[] { 0.0, 0.0 }),
                ("radius", "$r")
            );
            Assert.Contains("radius", directError);
            Assert.Contains("number", directError);
            Assert.DoesNotContain("An error occurred invoking", directError);

            JsonNode planResult = await Plan(
                harness,
                "[{\"tool\":\"add_circle\",\"arguments\":{\"center\":[0,0],\"radius\":\"$$PRICE\"}}]"
            );
            Assert.False((bool)planResult["ok"]);
            string stepError = (string)planResult["steps"][0]["error"];
            Assert.Contains("radius", stepError);
            Assert.Contains("number", stepError);
            Assert.DoesNotContain("An error occurred invoking", stepError);
        }

        // ---- Row 49 (MEDIUM) ----

        [Fact]
        public async Task Row49_Plan_step_strips_optional_null_produced_by_reference_fill()
        {
            await using McpHarness harness = await FileHarness("r49");
            McpServerTool producer = McpServerTool.Create(
                () => new JsonObject { ["extents"] = null },
                new McpServerToolCreateOptions { Name = "step_null" }
            );
            double[] received = new[] { -1.0 };
            McpServerTool consumer = McpServerTool.Create(
                (double[] box = null) =>
                {
                    received = box;
                    return new { hadBox = box != null };
                },
                new McpServerToolCreateOptions { Name = "step_take" }
            );

            CallToolResult raw = await RunCustomPlanAsync(
                harness.Session,
                new[] { producer, consumer },
                "[{\"id\":\"s1\",\"tool\":\"step_null\",\"arguments\":{}},"
                    + "{\"id\":\"s2\",\"tool\":\"step_take\",\"arguments\":{\"box\":\"$s1.extents\"}}]"
            );
            string text = string.Join("\n", raw.Content.OfType<TextContentBlock>().Select(t => t.Text));
            Assert.False(raw.IsError == true, text);
            JsonNode result = JsonNode.Parse(text);
            Assert.True((bool)result["ok"], text);
            Assert.Null(received);
        }

        // ---- Row 50 (MEDIUM) ----

        [Fact]
        public async Task Row50_PlanSchema_handles_index_overflow_integer_bounds_and_double_overflow()
        {
            await using McpHarness harness = await FileHarness("r50");

            // Overflow array index in reference must fail the step cleanly, not abort stop_on_error: false.
            JsonNode planResult = await Plan(
                harness,
                "[{\"id\":\"s1\",\"tool\":\"query_entities\",\"arguments\":{}},"
                    + "{\"id\":\"s2\",\"tool\":\"get_entity\",\"arguments\":{\"handle\":\"$s1.entities[99999999999].handle\"}},"
                    + "{\"id\":\"s3\",\"tool\":\"info\",\"arguments\":{}}]",
                dryRun: false,
                stop: false
            );
            Assert.False((bool)planResult["steps"][1]["ok"]);
            Assert.True((bool)planResult["steps"][2]["ok"]);

            // Integer out of Int32 range must be caught by CheckedTool, not SDK generic error.
            string intError = await harness.FailAsync("get_block", ("name", "A"), ("page", 3000000000L));
            Assert.Contains("page", intError);
            Assert.DoesNotContain("An error occurred invoking", intError);

            // Overflow JSON number (1e500) must produce a validation error, not throw FormatException.
            using JsonDocument schemaDoc = JsonDocument.Parse(
                "{\"type\":\"object\",\"properties\":{\"radius\":{\"type\":\"number\",\"minimum\":0}}}"
            );
            JsonObject hugeArgs = JsonNode.Parse("{\"radius\":1e500}").AsObject();
            List<string> errors = PlanSchema.Validate(schemaDoc.RootElement, hugeArgs);
            Assert.NotEmpty(errors);
        }

        // ---- Row 51 (MEDIUM) ----

        [Fact]
        public async Task Row51_Get_variables_converts_HPANG_to_degrees_and_marks_DIMSTYLE_read_only()
        {
            await using McpHarness harness = await FileHarness("r51", scripts: true);

            await harness.CallAsync("run_command", ("text", "SETVAR HPANG 45\n"));
            JsonNode hpang = (await harness.CallAsync("get_variables", ("names", new[] { "HPANG" })))["variables"][0];
            Assert.Equal("angle", (string)hpang["kind"]);
            Assert.Equal(45.0, (double)hpang["value"], 4);

            JsonNode jogang = (await harness.CallAsync("get_variables", ("names", new[] { "DIMJOGANG" })))["variables"][
                0
            ];
            Assert.Equal("angle", (string)jogang["kind"]);
            Assert.Equal(45.0, (double)jogang["value"], 4);

            JsonNode dimstyle = (await harness.CallAsync("get_variables", ("names", new[] { "DIMSTYLE" })))[
                "variables"
            ][0];
            Assert.False((bool)dimstyle["settable"]);

            string setError = await harness.FailAsync("set_variable", ("name", "DIMSTYLE"), ("value", "Standard"));
            Assert.Contains("DIMSTYLE is not one set_variable sets", setError);
        }

        // ---- Row 52 (MEDIUM) ----

        [Fact]
        public async Task Row52_RemoteBackend_Run_sends_escape_once_when_script_stays_waiting()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("r52"));
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = proxy.Folder }
            );
            RemoteBackend remote = Assert.IsType<RemoteBackend>(harness.Session.Backend);
            proxy.Reset();

            CommandScript unfinished = new CommandScript().Word("LINE").Point(0, 0);
            Assert.Throws<InvalidOperationException>(() => remote.Run(unfinished));
            // 1 command op for TypeScript + 1 command op for a single EscapeLine (not 2 escapes = 3).
            Assert.Equal(2, proxy.Count("command"));
        }

        // ---- Row 53 (MEDIUM) ----

        [Fact]
        public async Task Row53_McpOutput_leaves_no_empty_folder_when_plot_or_svg_fails()
        {
            await using McpHarness harness = await FileHarness("r53");
            string root = TestFolder.Make("r53out");

            string svgFolder = Path.Combine(root, "svg-fail");
            await harness.FailAsync("export_svg", ("path", Path.Combine(svgFolder, "a.svg")), ("width", 20000));
            Assert.False(Directory.Exists(svgFolder));

            string pdfFolder = Path.Combine(root, "pdf-fail");
            await harness.FailAsync(
                "plot_pdf",
                ("path", Path.Combine(pdfFolder, "a.pdf")),
                ("scale", "1:50"),
                ("fit", true)
            );
            Assert.False(Directory.Exists(pdfFolder));
        }

        // ---- Row 54 (MEDIUM) ----

        [Fact]
        public void Row54_McpKit_refuses_unc_share_root_and_trailing_slash_paths()
        {
            Assert.Throws<ArgumentException>(() => McpKit.Target(@"\\server\share", ".pdf", false, null));
            Assert.Throws<ArgumentException>(() => McpKit.SaveTarget(@"\\server\share", false, null));

            string folder = TestFolder.Make("r54");
            Assert.Throws<ArgumentException>(() =>
                McpKit.Target(folder + Path.DirectorySeparatorChar, ".pdf", false, null)
            );
            Assert.Throws<ArgumentException>(() =>
                McpKit.SaveTarget(folder + Path.DirectorySeparatorChar, false, null)
            );
        }

        // ---- Row 69 (MEDIUM) ----

        [Fact]
        public async Task Row69_McpViews_tracks_layout_rename_delete_undo_redo_and_snapshot_reset()
        {
            await using McpHarness harness = await FileHarness("r69");
            LocalBackend local = Assert.IsType<LocalBackend>(harness.Session.Backend);

            await harness.CallAsync("zoom_window", ("box", new[] { 0.0, 0.0, 50.0, 50.0 }), ("layout", "Layout1"));
            Assert.Equal(new[] { 0.0, 0.0, 50.0, 50.0 }, McpViews.Get(local.Document, "Layout1"));

            await harness.CallAsync("rename_layout", ("name", "Layout1"), ("new_name", "SheetA"));
            Assert.Equal(new[] { 0.0, 0.0, 50.0, 50.0 }, McpViews.Get(local.Document, "SheetA"));
            Assert.Null(McpViews.Get(local.Document, "Layout1"));

            await harness.CallAsync("undo");
            Assert.Equal(new[] { 0.0, 0.0, 50.0, 50.0 }, McpViews.Get(local.Document, "Layout1"));
            Assert.Null(McpViews.Get(local.Document, "SheetA"));

            await harness.CallAsync("redo");
            Assert.Equal(new[] { 0.0, 0.0, 50.0, 50.0 }, McpViews.Get(local.Document, "SheetA"));

            await harness.CallAsync("delete_layout", ("name", "SheetA"));
            Assert.Null(McpViews.Get(local.Document, "SheetA"));

            string snap = (string)(await harness.CallAsync("snapshot"))["snapshot"];
            await harness.CallAsync("zoom_window", ("box", new[] { 1.0, 1.0, 2.0, 2.0 }), ("layout", "Model"));
            Assert.Equal(new[] { 1.0, 1.0, 2.0, 2.0 }, McpViews.Get(local.Document, "Model"));

            await harness.CallAsync("reset", ("snapshot", snap));
            Assert.Null(McpViews.Get(local.Document, "Model"));
        }

        // ---- Row 70 (MEDIUM) ----

        [Fact]
        public async Task Row70_Open_drawing_trims_path_and_checks_unsaved_changes_before_reading_file()
        {
            string folder = TestFolder.Make("r70");
            string plate = Drawings.Plate(folder);
            string corrupt = Path.Combine(folder, "corrupt.dxf");
            File.WriteAllText(corrupt, "NOT A VALID DXF FILE");

            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            JsonNode opened = await harness.CallAsync("open_drawing", ("path", "  " + plate + "  "));
            Assert.Equal(plate, (string)opened["path"]);

            await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 5.0, 5.0 }));
            string error = await harness.FailAsync("open_drawing", ("path", corrupt), ("discard", false));
            Assert.Contains("changes that are not saved", error);
        }

        // ---- Row 75 (LOW) ----

        [Fact]
        public async Task Row75_PlanRunner_does_not_rollback_twice_when_commit_throws()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("r75"));
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = proxy.Folder }
            );

            McpServerTool breakEndGroup = McpServerTool.Create(
                () =>
                {
                    harness.Session.Run("step_add", true, d =>
                        d.Add(new DxfEntity[] { new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 5, 0)) }, "Model")
                    );
                    proxy.FailOp("undoGroup", "Simulated endUndoGroup failure.");
                    return new { ok = true };
                },
                new McpServerToolCreateOptions { Name = "step_add" }
            );
            proxy.Reset();

            CallToolResult raw = await RunCustomPlanAsync(
                harness.Session,
                new[] { breakEndGroup },
                "[{\"id\":\"s1\",\"tool\":\"step_add\",\"arguments\":{}}]"
            );
            Assert.True(raw.IsError == true);
            Assert.Equal(0, proxy.Count("reset"));
            Assert.Equal(1, proxy.Count("releaseSnapshot"));
        }

        // ---- Row 76 (LOW) ----

        [Fact]
        public async Task Row76_Status_variable_and_measure_area_edge_cases()
        {
            // measure_area with points works with no drawing open.
            await using McpHarness empty = await McpHarness.StartAsync(new McpOptions());
            JsonNode area = await empty.CallAsync(
                "measure_area",
                ("points", new[] { new[] { 0.0, 0.0 }, new[] { 10.0, 0.0 }, new[] { 10.0, 10.0 } })
            );
            Assert.Equal(50.0, (double)area["area"], 4);

            // server_status and set_variable IPC error handling.
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("r76"));
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = proxy.Folder }
            );

            proxy.FailOp("variable", "Simulated IPC variable failure.");
            string setErr = await attached.FailAsync("set_variable", ("name", "LTSCALE"), ("value", 2.0));
            Assert.Contains("Simulated IPC variable failure", setErr);

            proxy.FailOp("currentLayer", "Simulated IPC layer failure.");
            JsonNode status = await attached.CallAsync("server_status");
            Assert.False((bool)status["drawingOpen"]);
            Assert.NotNull((string)status["problem"]);
        }

        // ---- Row 78 (LOW) ----

        [Fact]
        public async Task Row78_Backend_session_and_output_minor_fixes()
        {
            // 78e: Double dispose of McpSession does not throw.
            var session = new McpSession(new McpOptions());
            session.Dispose();
            session.Dispose();

            // 78a & 78b: RemoteBackend FindAll normalizes handle case; !Shallow Objects preserves order with viewport.
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("r78"));
            await app.OpenAsync(path);
            using AppProxy oldProxy = AppProxy.Start(app, stripFeatures: true);
            await using McpHarness modern = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );
            string line = (string)
                (await modern.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 5.0, 0.0 })))[
                    "handle"
                ];
            string vp = (string)
                (
                    await modern.CallAsync(
                        "add_viewport",
                        ("layout", "Layout1"),
                        ("frame", new[] { 10.0, 10.0, 60.0, 50.0 }),
                        ("scale", 10.0)
                    )
                )["handles"][0];

            JsonNode entity = await modern.CallAsync("get_entity", ("handle", line.ToLowerInvariant()));
            Assert.Equal(line.ToUpperInvariant(), (string)entity["handle"]);

            await using McpHarness older = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = oldProxy.Folder }
            );
            RemoteBackend oldRemote = Assert.IsType<RemoteBackend>(older.Session.Backend);
            IReadOnlyList<EntityRef> ordered = oldRemote.Objects(new[] { vp, line });
            Assert.Equal(2, ordered.Count);
            Assert.Equal(vp, ordered[0].Handle, StringComparer.OrdinalIgnoreCase);
            Assert.Equal(line, ordered[1].Handle, StringComparer.OrdinalIgnoreCase);

            // 78d: LocalBackend.Run refuses a "make" step while a command is still waiting on a prompt.
            await using McpHarness file = await FileHarness("r78d");
            LocalBackend local = Assert.IsType<LocalBackend>(file.Session.Backend);
            CommandScript badMake = new CommandScript().Word("LINE").Point(0, 0).Make("handles", new CadMakeArgs());
            Assert.Throws<InvalidOperationException>(() => local.Run(badMake));
            Assert.False(local.Session.IsRunning);
        }
    }
}
