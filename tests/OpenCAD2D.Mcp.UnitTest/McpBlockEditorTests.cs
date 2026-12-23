using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// A block that exists edited where it is, on a drawing file and on an app: <c>open_block_editor</c> and
    /// <c>close_block_editor</c>, and <c>edit_dynamic_block</c>'s parameters, actions and visibility states. DOOR is four
    /// lines, 900 by 50, placed twice.
    /// </summary>
    public partial class McpBlockEditorTests
    {
        private static readonly Tolerance Tol = new Tolerance(0.01, 1E-4);

        private sealed class Drawn : IAsyncDisposable
        {
            public string Path { get; set; }

            public string First { get; set; }

            public string Second { get; set; }

            public McpHarness Harness { get; set; }

            public TestApp App { get; set; }

            public async ValueTask DisposeAsync()
            {
                await Harness.DisposeAsync();
                App?.Dispose();
            }
        }

        private static async Task<Drawn> Start(
            bool attached,
            bool readOnly = false,
            Action<DxfBlockTableRecord> more = null
        )
        {
            var database = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "DOOR", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            var corners = new[] { new[] { 0, 0 }, new[] { 900, 0 }, new[] { 900, 50 }, new[] { 0, 50 } };

            for (int i = 0; i < 4; i++)
            {
                int[] a = corners[i];
                int[] b = corners[(i + 1) % 4];
                block.AppendEntity(new DxfLine(new GeoPoint3(a[0], a[1], 0), new GeoPoint3(b[0], b[1], 0)));
            }

            more?.Invoke(block);
            var first = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            var second = new DxfBlockReference(new GeoPoint3(0, 2000, 0), block);
            database.ModelSpace.AppendEntity(first);
            database.ModelSpace.AppendEntity(second);
            string path = System.IO.Path.Combine(TestFolder.Make("bedit"), "door.dxf");
            CadDocument.From(database, "door.dxf").SaveAs(path);
            var drawn = new Drawn
            {
                Path = path,
                First = first.Handle,
                Second = second.Handle,
            };

            if (attached)
            {
                drawn.App = TestApp.Start();
                await drawn.App.OpenAsync(path);
                drawn.Harness = await McpHarness.StartAsync(
                    new McpOptions
                    {
                        Attach = true,
                        RemoteFolder = drawn.App.Folder,
                        ReadOnly = readOnly,
                    }
                );
            }
            else
            {
                drawn.Harness = await McpHarness.StartAsync(new McpOptions { File = path, ReadOnly = readOnly });
            }

            return drawn;
        }

        private static JsonObject Json(string text) => (JsonObject)JsonNode.Parse(text);

        private static JsonObject[] List(params string[] texts) => texts.Select(Json).ToArray();

        private const string WidthParameter =
            "{\"op\": \"add\", \"parameter\": {\"kind\": \"linear\", \"label\": \"Width\", \"from\": [0, 0], \"to\": [900, 0], \"valueSet\": {\"values\": [600, 900]}}}";

        private const string WidthAction =
            "{\"op\": \"add\", \"action\": {\"kind\": \"stretch\", \"parameter\": \"Width\", \"entities\": [0, 1, 2], \"frame\": [850, -10, 950, 60]}}";

        private static Task<JsonNode> Edit(Drawn d, params string[] changes) =>
            d.Harness.CallAsync("edit_dynamic_block", ("block", "DOOR"), ("changes", List(changes)));

        private static Task<JsonNode> Block(Drawn d) => d.Harness.CallAsync("get_block", ("name", "DOOR"));

        private static async Task<double[]> Box(Drawn d, string handle)
        {
            JsonNode answer = await d.Harness.CallAsync("bounds", ("handles", new[] { handle }));
            return answer["rows"][0]["box"].AsArray().Select(v => (double)v).ToArray();
        }

        private static async Task<double> RightOf(Drawn d, string handle) => (await Box(d, handle))[2];

        private static void Near(double expected, double actual) =>
            Assert.True(Math.Abs(expected - actual) <= Tol.EqualPoint, "expected " + expected + ", was " + actual);

        private static async Task<double> Value(Drawn d, string handle, string name)
        {
            JsonNode answer = await d.Harness.CallAsync("get_dynamic_properties", ("handle", handle));
            return (double)answer["properties"].AsArray().Single(p => (string)p["name"] == name)["value"];
        }

        private static JsonNode Parameter(JsonNode block, string label) =>
            block["dynamic"]
                ["parameters"]
                .AsArray()
                .Single(p => (string)p["labels"]?.AsArray().FirstOrDefault() == label);

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task inside_the_editor_the_tools_work_in_the_block_and_one_undo_takes_the_session_back(
            bool attached
        )
        {
            await using Drawn d = await Start(attached);
            McpHarness h = d.Harness;
            JsonNode opened = await h.CallAsync("open_block_editor", ("block", "DOOR"));
            Assert.Equal("DOOR", (string)opened["block"]);
            Assert.Equal(4, (int)opened["entities"]);
            Assert.Equal("DOOR", (string)(await h.CallAsync("server_status"))["blockEditor"]);
            Assert.Equal("DOOR", (string)(await h.CallAsync("info"))["blockEditor"]);
            Assert.Equal(4, (int)(await h.CallAsync("query_entities"))["total"]);

            JsonNode added = await h.CallAsync("add_line", ("start", new[] { 0, 0 }), ("end", new[] { 1000, 0 }));
            JsonNode listed = await h.CallAsync("query_entities");
            Assert.Equal(5, (int)listed["total"]);
            Assert.Equal(5, (int)(await Block(d))["total"]);
            await h.CallAsync("set_properties", ("handles", new[] { (string)added["handle"] }), ("color", 1));
            await h.CallAsync("move", ("handles", new[] { (string)added["handle"] }), ("delta", new[] { 0, -5 }));
            Near(-5, (await Box(d, (string)added["handle"]))[1]);
            JsonNode every = await h.CallAsync("bounds");
            Assert.Equal(5, (int)every["total"]);
            Assert.False((await h.CallRawAsync("render_png")).IsError == true);
            Assert.Equal(1, (int)(await h.CallAsync("query_entities", ("layout", "Model")))["total"] - 1);

            await h.CallAsync("close_block_editor");
            Assert.Null((await h.CallAsync("server_status"))["blockEditor"]);
            Assert.Equal(2, (int)(await h.CallAsync("query_entities"))["total"]);
            Near(1000, await RightOf(d, d.First));
            Near(1000, await RightOf(d, d.Second));

            await h.CallAsync("undo");
            Near(900, await RightOf(d, d.First));
            Assert.Equal(4, (int)(await Block(d))["total"]);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task closing_without_saving_leaves_the_drawing_as_it_was(bool attached)
        {
            await using Drawn d = await Start(attached);
            McpHarness h = d.Harness;
            await h.CallAsync("open_block_editor", ("block", "DOOR"));
            await h.CallAsync("add_circle", ("center", new[] { 2000, 0 }), ("radius", 5));
            await h.CallAsync("close_block_editor", ("save", false));
            Assert.Equal(4, (int)(await Block(d))["total"]);
            Near(900, await RightOf(d, d.First));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task what_cannot_be_done_with_the_editor_open_is_refused_in_words(bool attached)
        {
            await using Drawn d = await Start(attached);
            McpHarness h = d.Harness;
            Assert.Contains("no block NOPE", await h.FailAsync("open_block_editor", ("block", "NOPE")));
            Assert.Contains("not open", await h.FailAsync("close_block_editor"));
            await h.CallAsync("open_block_editor", ("block", "DOOR"));
            Assert.Contains(
                "Not allowed in the Block Editor",
                await h.FailAsync("open_block_editor", ("block", "DOOR"))
            );
            string folder = TestFolder.Make("bedit-out");

            foreach ((string tool, string file) in new[] { ("save_as", "a.dxf"), ("plot_pdf", "a.pdf") })
            {
                string refused = await h.FailAsync(tool, ("path", Path.Combine(folder, file)));
                Assert.Contains("close_block_editor", refused);
                Assert.False(File.Exists(Path.Combine(folder, file)));
            }

            Assert.Contains("close_block_editor", await h.FailAsync("save"));
            Assert.Contains(
                "Not allowed in the Block Editor",
                await h.FailAsync("add_line", ("start", new[] { 0, 0 }), ("end", new[] { 1, 1 }), ("layout", "Model"))
            );
            Assert.Contains(
                "Not allowed in the Block Editor",
                await h.FailAsync("set_current_layout", ("name", "Layout1"))
            );
            Assert.Contains(
                "references itself",
                await h.FailAsync("insert_block_with_attributes", ("name", "DOOR"), ("at", new[] { 1, 1 }))
            );
            string plan = (await h.CallRawAsync("run_plan", ("steps", Steps("close_block_editor")))).Content.Aggregate(
                "",
                (text, block) => text + (block as ModelContextProtocol.Protocol.TextContentBlock)?.Text
            );
            Assert.Contains("which a plan that stops cannot take back", plan);
            Assert.Equal(4, (int)(await h.CallAsync("query_entities"))["total"]);

            // A plan run with the editor open works in the block and leaves it open; an app refuses one, as it keeps no snapshot then.
            var one = new object[]
            {
                Json("{\"tool\": \"add_line\", \"arguments\": {\"start\": [0, 0], \"end\": [5, 5]}}"),
            };

            if (attached)
            {
                Assert.Contains("Block Editor", await h.FailAsync("run_plan", ("steps", one)));
                Assert.Equal(4, (int)(await h.CallAsync("query_entities"))["total"]);
            }
            else
            {
                await h.CallAsync("run_plan", ("steps", one));
                Assert.Equal(5, (int)(await h.CallAsync("query_entities"))["total"]);
            }

            Assert.Equal("DOOR", (string)(await h.CallAsync("server_status"))["blockEditor"]);
        }

        private static object[] Steps(string tool) => new object[] { Json("{\"tool\": \"" + tool + "\"}") };

        [Fact]
        public async Task a_session_that_ends_with_the_editor_open_leaves_the_file_as_it_was_saved()
        {
            Drawn d = await Start(false);
            byte[] before = File.ReadAllBytes(d.Path);
            await d.Harness.CallAsync("open_block_editor", ("block", "DOOR"));
            await d.Harness.CallAsync("add_line", ("start", new[] { 0, 0 }), ("end", new[] { 5, 5 }));
            await d.DisposeAsync();
            Assert.Equal(before, File.ReadAllBytes(d.Path));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task parameters_and_actions_are_added_changed_and_removed_and_the_inserts_keep_their_values(
            bool attached
        )
        {
            await using Drawn d = await Start(attached);
            McpHarness h = d.Harness;

            // A plain block made dynamic, one step.
            JsonNode made = await Edit(d, WidthParameter, WidthAction);
            Assert.Equal("Width", (string)made["properties"][0]);
            await h.CallAsync(
                "set_dynamic_property",
                ("handles", new[] { d.Second }),
                ("name", "Width"),
                ("value", "600")
            );
            Near(600, await RightOf(d, d.Second));

            // A second parameter and its action beside the first.
            await Edit(
                d,
                "{\"op\": \"add\", \"parameter\": {\"kind\": \"flip\", \"label\": \"Hand\", \"from\": [0, 25], \"to\": [100, 25]}}",
                "{\"op\": \"add\", \"action\": {\"kind\": \"flip\", \"parameter\": \"Hand\", \"entities\": \"all\"}}"
            );
            Near(600, await Value(d, d.Second, "Width"));
            Near(600, await RightOf(d, d.Second));
            JsonNode block = await Block(d);
            Assert.Equal(2, block["dynamic"]["actions"].AsArray().Count);
            JsonNode stretch = block["dynamic"]["actions"][0];
            Assert.Equal(new[] { 0, 1, 2 }, stretch["indexes"].AsArray().Select(v => (int)v));
            Assert.Equal(new double[] { 850, -10, 950, 60 }, stretch["frame"].AsArray().Select(v => (double)v));
            Assert.Equal(2, (int)Parameter(block, "Width")["grips"]);

            // The value set, the label, the description and the name of the parameter; the multiplier of its action.
            await Edit(
                d,
                "{\"op\": \"change\", \"name\": \"Width\", \"valueSet\": {\"values\": [600, 900, 1200]}, \"description\": \"Door width\", \"label\": \"Leaf\", \"showProperties\": true}",
                "{\"op\": \"change\", \"name\": \""
                    + (string)stretch["name"]
                    + "\", \"rename\": \"Right edge\", \"multiplier\": 1}"
            );
            block = await Block(d);
            Assert.Equal("Door width", (string)Parameter(block, "Leaf")["descriptions"][0]);
            Assert.Equal(
                new double[] { 600, 900, 1200 },
                Parameter(block, "Leaf")["valueSets"][0]["values"].AsArray().Select(v => (double)v)
            );
            Assert.Equal("Right edge", (string)block["dynamic"]["actions"][0]["name"]);
            Near(600, await Value(d, d.Second, "Leaf"));
            Near(600, await RightOf(d, d.Second));
            await h.CallAsync(
                "set_dynamic_property",
                ("handles", new[] { d.First }),
                ("name", "Leaf"),
                ("value", "1200")
            );
            Near(1200, await RightOf(d, d.First));

            // The entities and the frame of an action: it is written again.
            await Edit(
                d,
                "{\"op\": \"change\", \"name\": \"Right edge\", \"entities\": [0, 1, 2], \"frame\": [800, -10, 1000, 60]}"
            );
            block = await Block(d);
            JsonNode changed = block["dynamic"]["actions"].AsArray().Single(a => (string)a["name"] == "Right edge");
            Assert.Equal(new[] { 0, 1, 2 }, changed["indexes"].AsArray().Select(v => (int)v));
            Assert.Equal(new double[] { 800, -10, 1000, 60 }, changed["frame"].AsArray().Select(v => (double)v));
            Near(1200, await RightOf(d, d.First));
            Near(600, await RightOf(d, d.Second));

            // Removing the flip takes its action with it; the other values stay, and one undo brings it back.
            await Edit(d, "{\"op\": \"remove\", \"name\": \"Hand\"}");
            block = await Block(d);
            Assert.Single(block["dynamic"]["parameters"].AsArray());
            Assert.Single(block["dynamic"]["actions"].AsArray());
            Near(1200, await Value(d, d.First, "Leaf"));
            await h.CallAsync("undo");
            Assert.Equal(2, (await Block(d))["dynamic"]["parameters"].AsArray().Count);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task a_change_that_is_refused_changes_nothing(bool attached)
        {
            await using Drawn d = await Start(attached);
            await Edit(d, WidthParameter, WidthAction);
            string before = (await Block(d))["dynamic"].ToJsonString();

            async Task Refused(string words, params string[] changes)
            {
                string message = await d.Harness.FailAsync(
                    "edit_dynamic_block",
                    ("block", "DOOR"),
                    ("changes", List(changes))
                );
                Assert.Contains(words, message);
                Assert.Equal(before, (await Block(d))["dynamic"].ToJsonString());
            }

            string label = "{\"op\": \"change\", \"name\": \"Width\", \"description\": \"x\"}";
            await Refused("no parameter or action Height", label, "{\"op\": \"remove\", \"name\": \"Height\"}");
            await Refused(
                "leaves out",
                label,
                "{\"op\": \"change\", \"name\": \"Width\", \"valueSet\": {\"values\": [700]}}"
            );
            await Refused("points", "{\"op\": \"change\", \"name\": \"Width\", \"to\": [800, 0]}");
            await Refused("misspelt", "{\"op\": \"change\", \"name\": \"Width\", \"misspelt\": 1}");
            await Refused(
                "already",
                "{\"op\": \"add\", \"parameter\": {\"kind\": \"point\", \"label\": \"Width\", \"at\": [0, 0]}}"
            );
            await Refused("entity 9", "{\"op\": \"change\", \"name\": \"Stretch\", \"entities\": [9]}");
            await Refused("op", "{\"name\": \"Width\"}");
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task visibility_states_are_added_renamed_ordered_and_deleted_and_their_objects_shown_and_hidden(
            bool attached
        )
        {
            await using Drawn d = await Start(attached);

            await Edit(
                d,
                "{\"op\": \"add\", \"parameter\": {\"kind\": \"visibility\", \"label\": \"Swing\", \"at\": [0, 100], \"states\": [{\"name\": \"Closed\", \"entities\": [0, 1, 2, 3]}]}}"
            );
            await Edit(
                d,
                "{\"op\": \"addState\", \"state\": \"Open\", \"show\": \"all\"}",
                "{\"op\": \"addState\", \"state\": \"None\"}",
                "{\"op\": \"hide\", \"entities\": [0, 1], \"state\": \"Open\"}",
                "{\"op\": \"show\", \"entities\": [0], \"state\": \"None\"}"
            );

            async Task<string> States()
            {
                JsonNode block = await Block(d);
                return string.Join(
                    "; ",
                    Parameter(block, "Swing")["visibilityStates"]
                        .AsArray()
                        .Select(s =>
                            (string)s["name"] + "=" + string.Join(",", s["indexes"].AsArray().Select(v => (int)v))
                        )
                );
            }

            Assert.Equal("Closed=0,1,2,3; Open=2,3; None=0", await States());
            await Edit(
                d,
                "{\"op\": \"renameState\", \"state\": \"None\", \"to\": \"Frame\"}",
                "{\"op\": \"moveState\", \"state\": \"Frame\", \"to\": 0}"
            );
            Assert.Equal("Frame=0; Closed=0,1,2,3; Open=2,3", await States());
            await Edit(d, "{\"op\": \"deleteState\", \"state\": \"Closed\"}");
            Assert.Equal("Frame=0; Open=2,3", await States());
            await d.Harness.CallAsync("undo");
            Assert.Equal("Frame=0; Closed=0,1,2,3; Open=2,3", await States());
            Assert.Contains(
                "no visibility state",
                await d.Harness.FailAsync(
                    "edit_dynamic_block",
                    ("block", "DOOR"),
                    ("changes", List("{\"op\": \"deleteState\", \"state\": \"Gone\"}"))
                )
            );
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task each_key_of_a_change_is_written_and_read_back(bool attached)
        {
            await using Drawn d = await Start(attached);
            await Edit(
                d,
                WidthParameter,
                WidthAction,
                "{\"op\": \"add\", \"parameter\": {\"kind\": \"xy\", \"label\": \"Panel\", \"yLabel\": \"Rise\", \"from\": [0, 0], \"to\": [200, 50]}}",
                "{\"op\": \"add\", \"action\": {\"kind\": \"array\", \"parameter\": \"Panel\", \"entities\": [3], \"spacing\": 100, \"rowSpacing\": 60}}",
                "{\"op\": \"add\", \"parameter\": {\"kind\": \"lookup\", \"label\": \"Size\", \"at\": [0, -100], \"inputs\": [\"Width\"], \"rows\": [{\"label\": \"Small\", \"values\": [600]}]}}"
            );
            await Edit(
                d,
                "{\"op\": \"change\", \"name\": \"Panel\", \"yLabel\": \"Height\", \"yDescription\": \"up\", \"yValueSet\": {\"minimum\": 50, \"maximum\": 200, \"increment\": 50}, \"chainActions\": true, \"showProperties\": false, \"labelAt\": [10, 20]}",
                "{\"op\": \"change\", \"action\": 0, \"parameterPoint\": \"start\", \"angleOffset\": 180, \"multiplier\": 0.5, \"labelAt\": [1, 2]}",
                "{\"op\": \"change\", \"name\": \"Array\", \"spacing\": 150, \"rowSpacing\": 70}"
            );
            JsonNode block = await Block(d);
            JsonNode panel = Parameter(block, "Panel");
            Assert.Equal("Height", (string)panel["labels"][1]);
            Assert.Equal("up", (string)panel["descriptions"][1]);
            Assert.Equal(200, (double)panel["valueSets"][1]["maximum"]);
            Assert.True((bool)panel["chainActions"]);
            Assert.False((bool)panel["showProperties"]);
            Assert.Equal(4, (int)panel["grips"]);
            JsonNode stretch = block["dynamic"]["actions"][0];
            Assert.Equal("start", (string)stretch["parameterPoint"]);
            Assert.Equal(180, (double)stretch["angleOffset"]);
            Assert.Equal(0.5, (double)stretch["multiplier"]);
            Assert.Equal(new[] { 3 }, block["dynamic"]["actions"][1]["indexes"].AsArray().Select(v => (int)v));

            // An action written again keeps what else it had.
            await Edit(d, "{\"op\": \"change\", \"action\": 0, \"entities\": [0, 1]}");
            JsonNode again = (await Block(d))["dynamic"]
                ["actions"]
                .AsArray()
                .Single(a => (string)a["name"] == (string)stretch["name"]);
            Assert.Equal("start", (string)again["parameterPoint"]);
            Assert.Equal(180, (double)again["angleOffset"]);
            Assert.Equal(0.5, (double)again["multiplier"]);
            Assert.Equal(new[] { 0, 1 }, again["indexes"].AsArray().Select(v => (int)v));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task a_plain_door_is_made_dynamic_and_edited_and_each_step_is_one_undo(bool attached)
        {
            await using Drawn d = await Start(attached);
            McpHarness h = d.Harness;
            var steps = new System.Collections.Generic.List<string>();

            async Task<string> Now()
            {
                JsonNode block = await Block(d);
                return block["dynamic"]?.ToJsonString()
                    + " "
                    + (int)block["total"]
                    + " "
                    + string.Join(",", await Box(d, d.First))
                    + " "
                    + string.Join(",", await Box(d, d.Second));
            }

            Task<JsonNode> Set(string handle, string name, string value) =>
                h.CallAsync("set_dynamic_property", ("handles", new[] { handle }), ("name", name), ("value", value));

            async Task Step(Func<Task> step)
            {
                steps.Add(await Now());
                await step();
            }

            await Step(() => Edit(d, WidthParameter, WidthAction));
            await Step(() => Set(d.Second, "Width", "600"));
            await Step(() =>
                Edit(
                    d,
                    "{\"op\": \"add\", \"parameter\": {\"kind\": \"flip\", \"label\": \"Hand\", \"from\": [0, 25], \"to\": [100, 25]}}",
                    "{\"op\": \"add\", \"action\": {\"kind\": \"flip\", \"parameter\": \"Hand\", \"entities\": \"all\"}}"
                )
            );
            await Step(() =>
                Edit(d, "{\"op\": \"change\", \"name\": \"Width\", \"valueSet\": {\"values\": [600, 900, 1200]}}")
            );
            await Step(() =>
                Edit(
                    d,
                    "{\"op\": \"add\", \"parameter\": {\"kind\": \"visibility\", \"label\": \"Swing\", \"at\": [0, 100], \"states\": [{\"name\": \"Closed\", \"entities\": [0, 1, 2, 3]}]}}",
                    "{\"op\": \"addState\", \"state\": \"Open\", \"show\": \"all\"}"
                )
            );
            await Step(async () =>
            {
                await h.CallAsync("open_block_editor", ("block", "DOOR"));
                await h.CallAsync("add_line", ("start", new[] { 0, 0 }), ("end", new[] { 0, -200 }));
                await h.CallAsync("close_block_editor");
            });
            await Step(() => Edit(d, "{\"op\": \"renameState\", \"state\": \"Open\", \"to\": \"Ajar\"}"));
            await Step(() => Set(d.First, "Width", "1200"));

            // Every INSERT right: each keeps its own width, and both show the line added inside the block.
            Near(1200, await Value(d, d.First, "Width"));
            Near(600, await Value(d, d.Second, "Width"));
            double[] first = await Box(d, d.First);
            double[] second = await Box(d, d.Second);
            Near(1200, first[2]);
            Near(600, second[2]);
            Near(-200, first[1]);
            Near(1800, second[1]);
            JsonNode swing = Parameter(await Block(d), "Swing");
            Assert.Equal(
                new[] { "Closed", "Ajar" },
                swing["visibilityStates"].AsArray().Select(s => (string)s["name"])
            );

            for (int i = steps.Count - 1; i >= 0; i--)
            {
                await h.CallAsync("undo");
                Assert.Equal(steps[i], await Now());
            }
        }

        /// <summary>The record of the block's first action of a type, as the drawing is saved: its groups from its AcDbBlockAction on.</summary>
        private static async Task<string> ActionRecord(Drawn d, string type)
        {
            string path = System.IO.Path.Combine(TestFolder.Make("bedit-record"), "r.dxf");
            await d.Harness.CallAsync("save_as", ("path", path));
            string[] lines = File.ReadAllText(path).Replace("\r", string.Empty).Split('\n');
            var groups = new System.Collections.Generic.List<string>();
            bool inside = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string code = lines[i].Trim();

                if (code == "0")
                {
                    if (inside)
                    {
                        break;
                    }

                    inside = lines[i + 1].Trim() == type;
                }
                else if (inside)
                {
                    groups.Add(code + "=" + lines[i + 1].Trim());
                }
            }

            int from = groups.IndexOf("100=AcDbBlockAction");
            return from < 0 ? string.Empty : string.Join(" ", groups.Skip(from)) + " ";
        }

        private static async Task<string> AttributeDefinitionInBlock(Drawn d)
        {
            await d.Harness.CallAsync("open_block_editor", ("block", "DOOR"));
            JsonNode added = await d.Harness.CallAsync(
                "add_attribute_definition",
                ("tag", "MARK"),
                ("prompt", "Mark"),
                ("default_value", "D1"),
                ("at", new[] { 900, 10 }),
                ("height", 10)
            );
            await d.Harness.CallAsync("close_block_editor");
            return (string)added["handle"];
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task an_action_given_other_entities_or_another_frame_keeps_all_else_its_record_holds(bool attached)
        {
            await using Drawn d = await Start(attached);
            await Edit(
                d,
                "{\"op\": \"add\", \"parameter\": {\"kind\": \"polar\", \"label\": \"Reach\", \"angleLabel\": \"Turn\", \"from\": [0, 0], \"to\": [900, 0]}}",
                "{\"op\": \"add\", \"action\": {\"kind\": \"polarStretch\", \"parameter\": \"Reach\", \"entities\": [0, 1, 2], \"frame\": [850, -10, 950, 60]}}"
            );
            await Edit(d, "{\"op\": \"change\", \"action\": 0, \"rename\": \"Right\", \"labelAt\": [5, 6]}");
            string before = await ActionRecord(d, "BLOCKPOLARSTRETCHACTION");

            // The same entities and the same frame, given in the other order of corners: not a group changes.
            await Edit(
                d,
                "{\"op\": \"change\", \"action\": 0, \"entities\": [2, 1, 0], \"frame\": [950, 60, 850, -10]}"
            );
            Assert.Equal(before, await ActionRecord(d, "BLOCKPOLARSTRETCHACTION"));

            await Edit(d, "{\"op\": \"change\", \"action\": 0, \"entities\": [0, 1]}");
            string fewer = await ActionRecord(d, "BLOCKPOLARSTRETCHACTION");
            Assert.Contains(" 71=2 ", fewer);
            Assert.Contains(" 74=2 ", fewer);
            await Edit(d, "{\"op\": \"change\", \"action\": 0, \"frame\": [800, -10, 950, 60]}");
            Assert.Contains("1011=800", await ActionRecord(d, "BLOCKPOLARSTRETCHACTION"));
            JsonNode action = (await Block(d))["dynamic"]["actions"][0];
            Assert.Equal("Right", (string)action["name"]);
            Assert.Equal(new[] { 0, 1 }, action["indexes"].AsArray().Select(v => (int)v));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task what_a_patched_action_cannot_keep_is_refused_in_words_and_nothing_is_lost(bool attached)
        {
            await using Drawn d = await Start(attached);
            await Edit(d, WidthParameter, WidthAction);
            await AttributeDefinitionInBlock(d);
            string before = await ActionRecord(d, "BLOCKSTRETCHACTION");
            JsonNode stretch = (await Block(d))["dynamic"]["actions"][0];
            Assert.Equal(stretch["indexes"].AsArray().Count, (int)stretch["entities"]);

            await Edit(d, "{\"op\": \"change\", \"action\": 0, \"entities\": [0, 1, 2]}");
            Assert.Equal(before, await ActionRecord(d, "BLOCKSTRETCHACTION"));
            Assert.Contains(
                "spacing",
                await d.Harness.FailAsync(
                    "edit_dynamic_block",
                    ("block", "DOOR"),
                    (
                        "changes",
                        List(
                            "{\"op\": \"add\", \"parameter\": {\"kind\": \"xy\", \"label\": \"Panel\", \"yLabel\": \"Rise\", \"from\": [0, 0], \"to\": [200, 50]}}",
                            "{\"op\": \"add\", \"action\": {\"kind\": \"array\", \"parameter\": \"Panel\", \"entities\": [3], \"spacing\": 100, \"rowSpacing\": 60}}",
                            "{\"op\": \"change\", \"name\": \"Array\", \"rowSpacing\": 0}"
                        )
                    )
                )
            );
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task with_the_editor_open_an_object_of_another_space_is_neither_changed_nor_copied(bool attached)
        {
            await using Drawn d = await Start(attached);
            McpHarness h = d.Harness;
            JsonNode opened = await h.CallAsync("open_block_editor", ("block", "DOOR"));
            Assert.Equal("DOOR", (string)opened["block"]);

            foreach (
                (string tool, (string, object)[] arguments) in new (string, (string, object)[])[]
                {
                    ("erase", new[] { ("handles", (object)new[] { d.First }) }),
                    ("move", new[] { ("handles", (object)new[] { d.First }), ("delta", (object)new[] { 10, 0 }) }),
                    (
                        "copy",
                        new[]
                        {
                            ("handles", (object)new[] { d.First }),
                            ("displacements", (object)new[] { new[] { 10, 0 } }),
                        }
                    ),
                    ("set_properties", new[] { ("handles", (object)new[] { d.First }), ("color", (object)1) }),
                }
            )
            {
                string refused = await h.FailAsync(tool, arguments);
                Assert.Contains("not in the block open in the Block Editor, DOOR", refused);
            }

            JsonNode added = await h.CallAsync("add_line", ("start", new[] { 0, 0 }), ("end", new[] { 5, 5 }));
            Assert.Equal("DOOR", (string)added["blockEditor"]);
            await h.CallAsync("move", ("handles", new[] { "00" + (string)added["handle"] }), ("delta", new[] { 1, 0 }));
            JsonNode erased = await h.CallAsync("erase", ("handles", new[] { (string)added["handle"] }));
            Assert.Equal("DOOR", (string)erased["blockEditor"]);
            Assert.Contains(
                "Not allowed in the Block Editor",
                await h.FailAsync("set_page_setup", ("layout", "Layout1"), ("paper", "ISO A3"))
            );
            await h.CallAsync("close_block_editor");
            Assert.Null(
                (await h.CallAsync("add_line", ("start", new[] { 0, 0 }), ("end", new[] { 5, 5 })))["blockEditor"]
            );
            Assert.Equal(3, (int)(await h.CallAsync("query_entities"))["total"]);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task a_state_an_insert_shows_gives_way_to_the_first_when_renamed_or_deleted(bool attached)
        {
            await using Drawn d = await Start(attached);
            McpHarness h = d.Harness;
            await Edit(
                d,
                "{\"op\": \"add\", \"parameter\": {\"kind\": \"visibility\", \"label\": \"Swing\", \"at\": [0, 100], \"states\": [{\"name\": \"Closed\", \"entities\": [0, 1, 2, 3]}, {\"name\": \"Open\", \"entities\": [0]}]}}"
            );
            await h.CallAsync(
                "set_dynamic_property",
                ("handles", new[] { d.First }),
                ("name", "Swing"),
                ("value", "Open")
            );

            async Task<string> Shown() =>
                (string)(await h.CallAsync("get_dynamic_properties", ("handle", d.First)))["properties"][0]["value"];

            await Edit(d, "{\"op\": \"renameState\", \"state\": \"Open\", \"to\": \"Ajar\"}");
            Assert.Equal("Closed", await Shown());
            Near(50, (await Box(d, d.First))[3]);
            await h.CallAsync("undo");
            Assert.Equal("Open", await Shown());
            Near(0, (await Box(d, d.First))[3]);
            await Edit(d, "{\"op\": \"deleteState\", \"state\": \"Open\"}");
            Assert.Equal("Closed", await Shown());
            Near(50, (await Box(d, d.First))[3]);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task with_every_parameter_removed_the_inserts_follow_the_block_again(bool attached)
        {
            await using Drawn d = await Start(attached);
            McpHarness h = d.Harness;
            await Edit(d, WidthParameter, WidthAction);
            await h.CallAsync(
                "set_dynamic_property",
                ("handles", new[] { d.Second }),
                ("name", "Width"),
                ("value", "600")
            );
            await Edit(d, "{\"op\": \"remove\", \"name\": \"Width\"}");
            Near(900, await RightOf(d, d.Second));
            await h.CallAsync("open_block_editor", ("block", "DOOR"));
            await h.CallAsync("add_line", ("start", new[] { 0, 0 }), ("end", new[] { 1500, 0 }));
            await h.CallAsync("close_block_editor");
            Near(1500, await RightOf(d, d.First));
            Near(1500, await RightOf(d, d.Second));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task a_label_is_not_the_name_of_another_property(bool attached)
        {
            await using Drawn d = await Start(attached);
            await Edit(
                d,
                WidthParameter,
                "{\"op\": \"add\", \"parameter\": {\"kind\": \"point\", \"label\": \"Pos\", \"at\": [0, 0]}}"
            );
            string refused = await d.Harness.FailAsync(
                "edit_dynamic_block",
                ("block", "DOOR"),
                ("changes", List("{\"op\": \"change\", \"name\": \"Width\", \"label\": \"Pos X\"}"))
            );
            Assert.Contains("every label is used once", refused);
            Assert.NotNull(Parameter(await Block(d), "Width"));
        }

        [Fact]
        public async Task a_read_only_server_opens_no_editor_and_edits_no_block()
        {
            await using Drawn d = await Start(false, readOnly: true);
            Assert.Contains("--read-only", await d.Harness.FailAsync("open_block_editor", ("block", "DOOR")));
            Assert.Contains(
                "--read-only",
                await d.Harness.FailAsync("edit_dynamic_block", ("block", "DOOR"), ("changes", List(WidthParameter)))
            );
        }
    }
}
