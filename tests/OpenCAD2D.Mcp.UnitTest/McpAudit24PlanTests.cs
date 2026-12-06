using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Remote;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// Regression tests for the audit24 MCP findings in scope (PlanRunner, RemoteBackend, LocalBackend,
    /// McpSession, McpViews, McpOptions, StatusTools, CheckedTool, PlanSchema, SystemVariables, IDrawingEditing,
    /// CadRemoteServer.Tables, CadRemoteServer.Make, CadRemoteDocument).
    /// </summary>
    public class McpAudit24PlanTests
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

        // ---- Row 10 (HIGH) ----

        [Fact]
        public async Task Row10_Plan_refuses_all_run_command_bypasses()
        {
            await using McpHarness harness = await FileHarness("a24-r10", scripts: true);

            string[] badScripts =
            {
                "!(command \"QSAVE\")",
                "; QSAVE",
                "(command \" _QSAVE\")",
                "_DXFIN",
                "(command \"_DXFIN\")",
                "(command nil \"QSAVE\")",
                "(command \" \" \"QSAVE\")",
                "(command \"\" \"QSAVE\")",
                "(command \"LINE\" '(0 0) '(10 0) nil \"QSAVE\")",
                "RE\nQSAVE",
                "R\nQSAVE",
                "(command \"RE\" \"QSAVE\")",
                "(setq x 1) QSAVE",
                "REGEN (command \"QSAVE\")",
                "() ) (command \"QSAVE\")",
                "() ) QSAVE",
                "! (command \"QSAVE\")",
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

            string[] goodScripts =
            {
                "(command \"TEXT\" \"0,0\" \"2.5\" \"\" \"Open\")",
                "TEXT\n0,0\n2.5\n\nOpen area\n",
                "RE\nLINE 0,0 10,0\n\n",
                "; comment\nCIRCLE 0,0 5\n",
                "(setq x 1) CIRCLE 0,0 5\n",
            };

            foreach (string good in goodScripts)
            {
                string steps = JsonSerializer.Serialize(
                    new[] { new { tool = "run_command", arguments = new { text = good } } }
                );
                JsonNode ok = await Plan(harness, steps, dryRun: true);
                Assert.True((bool)ok["ok"], "Expected success for script " + good + " but got: " + ok.ToJsonString());
            }
        }

        // ---- Row 11 (HIGH) ----

        [Fact]
        public async Task Row11_RemoteBackend_discards_pending_queue_when_queueing_fails()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("a24-r11"));
            await app.OpenAsync(path);

            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );

            string kept = (string)
                (await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 20.0, 0.0 })))[
                    "handle"
                ];

            // Erase fails on the second element ("~99") after queueing the delete of kept.
            string error = await harness.FailAsync("erase", ("handles", new[] { kept, "~99" }));
            Assert.Contains("not in the drawing yet", error);

            // Subsequent commit from an unrelated tool must NOT flush the stale delete of kept.
            await harness.CallAsync("add_line", ("start", new[] { 0.0, 10.0 }), ("end", new[] { 10.0, 10.0 }));
            JsonNode stillThere = await harness.CallAsync("get_entity", ("handle", kept));
            Assert.Equal(kept, (string)stillThere["handle"]);

            // Same guard for RemoteBackend.Add failing mid-batch before CommitChanges.
            RemoteBackend remote = Assert.IsType<RemoteBackend>(harness.Session.Backend);
            int beforeCount = remote.Entities("Model").Count;
            var good = new DxfLine { StartPoint = new GeoPoint3(0, 20, 0), EndPoint = new GeoPoint3(5, 20, 0) };
            var bad = new DxfDBText
            {
                TextString = "X",
                Position = new GeoPoint3(0, 25, 0),
                Height = 2.5,
                TextStyleName = "NO_SUCH_STYLE_A24",
            };
            Assert.Throws<ArgumentException>(() => remote.Add(new DxfEntity[] { good, bad }, "Model"));

            await harness.CallAsync("add_line", ("start", new[] { 0.0, 30.0 }), ("end", new[] { 10.0, 30.0 }));
            Assert.Equal(beforeCount + 1, remote.Entities("Model").Count);
        }

        // ---- Row 34 (MEDIUM) ----

        [Fact]
        public async Task Row34_Attached_layers_refuse_ByLayer_ByBlock_linetype_and_allow_xref_dependent_overrides()
        {
            string folder = TestFolder.Make("a24-r34");
            string file = Path.Combine(folder, "xref-layer.dxf");
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "GRIDWALL" });
            File.WriteAllText(file, db.ToText().Replace("GRIDWALL", "grid|WALL"));

            using TestApp app = TestApp.Start();
            await app.OpenAsync(file);

            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );

            // ByLayer and ByBlock linetypes must be refused on add_layer and set_layer in --attach just as in file mode.
            string addByLayer = await harness.FailAsync("add_layer", ("name", "L1"), ("linetype", "ByLayer"));
            Assert.Contains("ByLayer", addByLayer);
            string addByBlock = await harness.FailAsync("add_layer", ("name", "L2"), ("linetype", "ByBlock"));
            Assert.Contains("ByBlock", addByBlock);
            string setByLayer = await harness.FailAsync("set_layer", ("name", "0"), ("linetype", "ByLayer"));
            Assert.Contains("ByLayer", setByLayer);
            string setByBlock = await harness.FailAsync("set_layer", ("name", "0"), ("linetype", "ByBlock"));
            Assert.Contains("ByBlock", setByBlock);

            // Xref-dependent layer override must succeed in --attach and mark CadXrefLayers override.
            JsonNode updated = await harness.CallAsync("set_layer", ("name", "grid|WALL"), ("frozen", true));
            Assert.True((bool)updated["frozen"]);
        }

        // ---- Row 35 (MEDIUM) ----

        [Fact]
        public async Task Row35_McpViews_undo_preserves_unrelated_layouts_and_run_command_syncs_views()
        {
            await using McpHarness harness = await FileHarness("a24-r35", scripts: true);
            LocalBackend local = Assert.IsType<LocalBackend>(harness.Session.Backend);
            CadDocument doc = local.Document;

            // 1) Undoing a run_plan that touched no layout/view must not wipe a later zoom on Model.
            string addPlan = JsonSerializer.Serialize(
                new[]
                {
                    new
                    {
                        tool = "add_line",
                        arguments = new { start = new[] { 0.0, 0.0 }, end = new[] { 10.0, 0.0 } },
                    },
                }
            );
            JsonNode planResult = await Plan(harness, addPlan);
            Assert.True((bool)planResult["ok"]);

            await harness.CallAsync("zoom_window", ("box", new[] { 0.0, 0.0, 50.0, 50.0 }), ("layout", "Model"));
            await harness.CallAsync("undo");
            double[] modelView = McpViews.Get(doc, "Model");
            Assert.NotNull(modelView);
            Assert.Equal(50.0, modelView[2], 6);

            // 2) Undoing rename_layout must restore Layout1's view without wiping Model's later zoom.
            await harness.CallAsync("zoom_window", ("box", new[] { 0.0, 0.0, 50.0, 50.0 }), ("layout", "Layout1"));
            await harness.CallAsync("rename_layout", ("name", "Layout1"), ("new_name", "SheetA"));
            await harness.CallAsync("zoom_window", ("box", new[] { 10.0, 10.0, 20.0, 20.0 }), ("layout", "Model"));
            await harness.CallAsync("undo");

            Assert.NotNull(McpViews.Get(doc, "Layout1"));
            Assert.Null(McpViews.Get(doc, "SheetA"));
            double[] keptModel = McpViews.Get(doc, "Model");
            Assert.NotNull(keptModel);
            Assert.Equal(10.0, keptModel[0], 6);
            Assert.Equal(20.0, keptModel[2], 6);

            // 3) run_command -LAYOUT Rename moves McpViews and undo moves it back.
            await harness.CallAsync("run_command", ("text", "-LAYOUT\nRename\nLayout1\nSheetB\n"));
            Assert.Null(McpViews.Get(doc, "Layout1"));
            Assert.NotNull(McpViews.Get(doc, "SheetB"));
            await harness.CallAsync("undo");
            Assert.NotNull(McpViews.Get(doc, "Layout1"));
            Assert.Null(McpViews.Get(doc, "SheetB"));

            // 4) run_command -LAYOUT Delete prunes McpViews and undo restores it.
            await harness.CallAsync("run_command", ("text", "-LAYOUT\nDelete\nLayout1\n"));
            Assert.Null(McpViews.Get(doc, "Layout1"));
            await harness.CallAsync("undo");
            Assert.NotNull(McpViews.Get(doc, "Layout1"));
        }

        // ---- Row 38 (MEDIUM) ----

        [Fact]
        public async Task Row38_LocalBackend_ProvideFor_handles_insert_attributes_and_dimstyles()
        {
            await using McpHarness harness = await FileHarness("a24-r38");
            LocalBackend local = Assert.IsType<LocalBackend>(harness.Session.Backend);
            CadDocument doc = local.Document;

            doc.Database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "NOTE", FileName = "arial.ttf" });
            doc.Database.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "DASHED" });
            doc.Database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "MYDIM", Dimtxt = 4.0 });
            var blk = new DxfBlockTableRecord { Name = "TAG" };
            doc.Database.BlockTable.Add(blk);
            blk.AppendEntity(new DxfLine { StartPoint = new GeoPoint3(0, 0, 0), EndPoint = new GeoPoint3(5, 0, 0) });

            // Block reference built in code (unattached) with attribute referencing drawing's NOTE style and DASHED linetype.
            var insert = new DxfBlockReference(new GeoPoint3(10, 10, 0), new DxfBlockTableRecord { Name = "TAG" });
            insert.AttributeCollection.AppendAttribute(
                new DxfAttributeReference
                {
                    Tag = "ID",
                    TextString = "A1",
                    Position = new GeoPoint3(10, 10, 0),
                    Height = 2.5,
                    TextStyleName = "NOTE",
                    Linetype = "DASHED",
                }
            );

            IReadOnlyList<string> added = local.Add(new DxfEntity[] { insert }, "Model");
            Assert.Single(added);
            DxfBlockReference placed = Assert.IsType<DxfBlockReference>(doc.FindEntity(added[0]));
            DxfAttributeReference attr = Assert.Single(placed.AttributeCollection);
            Assert.Equal("NOTE", attr.TextStyleName, StringComparer.OrdinalIgnoreCase);
            Assert.Equal("DASHED", attr.Linetype, StringComparer.OrdinalIgnoreCase);

            // Dimension with existing custom dimstyle succeeds; missing dimstyle is refused with ArgumentException.
            var goodDim = new DxfAlignedDimension
            {
                XLine1Point = new GeoPoint3(0, 0, 0),
                XLine2Point = new GeoPoint3(10, 0, 0),
                DimLinePoint = new GeoPoint3(5, 5, 0),
                DimensionStyleName = "MYDIM",
            };
            IReadOnlyList<string> dimAdded = local.Add(new DxfEntity[] { goodDim }, "Model");
            Assert.Single(dimAdded);
            DxfAlignedDimension placedDim = Assert.IsType<DxfAlignedDimension>(doc.FindEntity(dimAdded[0]));
            Assert.Equal("MYDIM", placedDim.DimensionStyleName, StringComparer.OrdinalIgnoreCase);

            var badDim = new DxfAlignedDimension
            {
                XLine1Point = new GeoPoint3(0, 0, 0),
                XLine2Point = new GeoPoint3(10, 0, 0),
                DimLinePoint = new GeoPoint3(5, 5, 0),
                DimensionStyleName = "NO_SUCH_DIMSTYLE",
            };
            ArgumentException ex = Assert.Throws<ArgumentException>(() =>
                local.Add(new DxfEntity[] { badDim }, "Model")
            );
            Assert.Contains("NO_SUCH_DIMSTYLE", ex.Message);
        }

        // ---- Row 40 (MEDIUM) ----

        [Fact]
        public async Task Row40_RunWithout_and_RunReplacing_record_actual_tool_name_in_last_errors()
        {
            await using McpHarness harness = await FileHarness("a24-r40");

            await harness.FailAsync("app_screenshot");
            await harness.FailAsync("measure_distance", ("a", new[] { 0.0 }), ("b", new[] { 1.0, 0.0 }));
            await harness.FailAsync(
                "open_drawing",
                ("path", Path.Combine(TestFolder.Make("a24-r40-miss"), "none.dxf"))
            );

            JsonNode errors = await harness.CallAsync("last_errors", ("count", 10));
            List<string> whereList = errors["server"].AsArray().Select(e => (string)e["where"]).ToList();
            Assert.Contains("app_screenshot", whereList);
            Assert.Contains("measure_distance", whereList);
            Assert.Contains("open_drawing", whereList);
            Assert.DoesNotContain("open or new drawing", whereList);
        }

        // ---- Row 49 (MEDIUM) ----

        [Fact]
        public async Task Row49_ServerStatus_prunes_stale_snapshots_before_reporting_them()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("a24-r49"));
            await app.OpenAsync(path);

            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );

            JsonNode snap = await harness.CallAsync("snapshot");
            string snapId = (string)snap["snapshot"];
            Assert.False(string.IsNullOrEmpty(snapId));

            // Close the drawing in the app via another client so the tab is gone.
            using (var client = new CadApplication(CadApplication.GetRunning(app.Folder)[0]))
            {
                client.ActiveDocument.Close(discard: true);
            }

            // First server_status call must prune the closed drawing's snapshot before reading Snapshots.Ids.
            JsonNode status = await harness.CallAsync("server_status");
            Assert.False((bool)status["drawingOpen"]);
            Assert.Empty(status["snapshots"].AsArray());
        }

        // ---- Row 58 (LOW) ----

        [Fact]
        public async Task Row58_Unknown_null_arguments_are_refused_in_direct_calls_and_plans()
        {
            await using McpHarness harness = await FileHarness("a24-r58");

            string directLine = await harness.FailAsync(
                "add_line",
                ("start", new[] { 0.0, 0.0 }),
                ("end", new[] { 10.0, 0.0 }),
                ("layerr", (object)null)
            );
            Assert.Contains("layerr", directLine);

            string directLayouts = await harness.FailAsync("list_layouts", ("bogus", (object)null));
            Assert.Contains("bogus", directLayouts);

            string planSteps =
                "[{\"tool\":\"add_line\",\"arguments\":{\"start\":[0,0],\"end\":[10,0],\"layerr\":null}}]";
            JsonNode plan = await Plan(harness, planSteps, dryRun: true);
            Assert.False((bool)plan["ok"]);
            Assert.Contains("layerr", (string)plan["steps"][0]["error"]);

            // Declared optional null still works in both direct call and plan.
            JsonNode okDirect = await harness.CallAsync(
                "add_line",
                ("start", new[] { 0.0, 0.0 }),
                ("end", new[] { 10.0, 0.0 }),
                ("layer", (object)null)
            );
            Assert.False(string.IsNullOrEmpty((string)okDirect["handle"]));

            string okPlanSteps =
                "[{\"tool\":\"add_line\",\"arguments\":{\"start\":[0,0],\"end\":[10,0],\"layer\":null}}]";
            JsonNode okPlan = await Plan(harness, okPlanSteps, dryRun: true);
            Assert.True((bool)okPlan["ok"]);
        }

        // ---- Row 65 (LOW) ----

        [Fact]
        public async Task Row65_RemoteBackend_Entities_on_paper_layout_succeeds_while_user_command_is_running()
        {
            using TestApp app = TestApp.Start();
            string path = Drawings.Plate(TestFolder.Make("a24-r65"));
            await app.OpenAsync(path);

            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions
                {
                    Attach = true,
                    RemoteFolder = app.Folder,
                    AllowScripts = true,
                }
            );

            string vp = (string)
                (
                    await harness.CallAsync(
                        "add_viewport",
                        ("layout", "Layout1"),
                        ("frame", new[] { 10.0, 10.0, 60.0, 50.0 }),
                        ("scale", 10.0)
                    )
                )["handles"][0];

            // Start a user command and leave it waiting on a prompt.
            await harness.CallAsync("run_command", ("text", "LINE 0,0"));
            try
            {
                RemoteBackend remote = Assert.IsType<RemoteBackend>(harness.Session.Backend);
                IReadOnlyList<EntityRef> entities = remote.Entities("Layout1");
                Assert.Contains(entities, e => string.Equals(e.Handle, vp, StringComparison.OrdinalIgnoreCase));
            }
            finally
            {
                await harness.CallAsync("run_command", ("text", "\u001b"));
            }
        }

        // ---- Row 66 (LOW) ----

        [Theory]
        [InlineData("file")]
        [InlineData("app")]
        public async Task Row66_SetLayer_explicit_aci_color_replaces_matching_truecolor(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            DxfColor rgb = DxfColor.FromRgb(255, 128, 0);
            int fallbackAci = rgb.ColorIndex;

            if (bench.Harness.Session.Backend is LocalBackend local)
            {
                local.Document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "RGB", Color = rgb });
            }
            else
            {
                var app = (RemoteBackend)bench.Harness.Session.Backend;
                app.Document.AddLayer(new CadRemoteLayer("RGB") { Color = rgb });
                app.Document.CommitChanges();
            }

            // Toggling another property without color preserves TrueColor.
            await bench.Call("set_layer", ("name", "RGB"), ("on", false));
            DxfColor kept = ReadLayerColor(bench.Harness.Session.Backend, "RGB");
            Assert.True(kept.IsByColor);
            Assert.Equal(rgb, kept);

            // Setting color explicitly to the fallback ACI replaces TrueColor with ACI.
            await bench.Call("set_layer", ("name", "RGB"), ("color", fallbackAci));
            DxfColor now = ReadLayerColor(bench.Harness.Session.Backend, "RGB");
            Assert.False(now.IsByColor);
            Assert.Equal(fallbackAci, now.ColorIndex);
        }

        private static DxfColor ReadLayerColor(IDrawingBackend backend, string name) =>
            backend is LocalBackend local
                ? local.Document.Database.LayerTable[name].Color
                : ((RemoteBackend)backend).Document.Layers.Single(l => l.Name == name).Color;

        // ---- Row 67 (LOW) ----

        [Theory]
        [InlineData("--pid", "0")]
        [InlineData("--attach", "--pid", "0")]
        [InlineData("--file", "a.dxf", "--pid", "0")]
        public void Row67_McpOptions_refuses_pid_zero(params string[] args)
        {
            Assert.Throws<ArgumentException>(() => McpOptions.Parse(args));
        }

        // ---- Row 68 (LOW) ----

        [Fact]
        public void Row68_CommandScript_Number_and_Point_refuse_non_finite_values()
        {
            Assert.Throws<ArgumentException>(() => new CommandScript().Number(double.NaN));
            Assert.Throws<ArgumentException>(() => new CommandScript().Number(double.PositiveInfinity));
            Assert.Throws<ArgumentException>(() => new CommandScript().Number(double.NegativeInfinity));
            Assert.Throws<ArgumentException>(() => new CommandScript().Point(double.PositiveInfinity, 0.0));
            Assert.Throws<ArgumentException>(() => new CommandScript().Point(0.0, double.NaN));
        }

        // ---- Row 69 (LOW) ----

        [Fact]
        public void Row69_SystemVariables_marks_DIMSTYLE_read_only_and_excludes_it_from_SettableNames()
        {
            SystemVariables.Entry entry = SystemVariables.Find("DIMSTYLE");
            Assert.NotNull(entry);
            Assert.False(entry.Settable);
            Assert.DoesNotContain("DIMSTYLE", SystemVariables.SettableNames(), StringComparison.OrdinalIgnoreCase);
        }
    }
}
