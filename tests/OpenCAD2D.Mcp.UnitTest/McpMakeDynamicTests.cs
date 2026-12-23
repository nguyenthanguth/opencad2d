using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// <c>define_dynamic_block</c>: DOOR, SIGN, NEEDLE and PANEL made dynamic from plain blocks (<see cref="PlainBlockDrawings"/>),
    /// then read and set by <c>get_dynamic_properties</c> and <c>set_dynamic_property</c> on block references placed before and after,
    /// each refusal leaving the drawing as it was, a read-only server, a plan, an app attached and the drawing saved as DXF and DWG.
    /// </summary>
    public class McpMakeDynamicTests
    {
        private const double Tol = 0.01;

        private sealed class Drawn
        {
            public string Path { get; set; }

            public string Insert { get; set; }
        }

        private static Drawn Save(DxfDatabase database, string insert)
        {
            string path = System.IO.Path.Combine(TestFolder.Make("mkdyn"), "plain.dxf");
            CadDocument.From(database, "plain.dxf").SaveAs(path);
            return new Drawn { Path = path, Insert = insert };
        }

        private static Drawn Door()
        {
            DxfDatabase database = PlainBlockDrawings.Door(out string insert);
            return Save(database, insert);
        }

        private static Task<McpHarness> Start(Drawn drawn, bool readOnly = false) =>
            McpHarness.StartAsync(new McpOptions { File = drawn.Path, ReadOnly = readOnly });

        private static JsonNode Spec(string spec) => JsonNode.Parse(PlainBlockDrawings.Json(spec));

        private static Task<JsonNode> Define(McpHarness harness, string block, string spec, bool replace = false)
        {
            JsonNode node = Spec(spec);
            return harness.CallAsync(
                "define_dynamic_block",
                ("block", block),
                ("parameters", node["parameters"].DeepClone()),
                ("actions", node["actions"]?.DeepClone() ?? new JsonArray()),
                ("replace", replace)
            );
        }

        private static Task<string> FailDefine(McpHarness harness, string block, string spec, bool replace = false)
        {
            JsonNode node = Spec(spec);
            return harness.FailAsync(
                "define_dynamic_block",
                ("block", block),
                ("parameters", node["parameters"].DeepClone()),
                ("actions", node["actions"]?.DeepClone() ?? new JsonArray()),
                ("replace", replace)
            );
        }

        private static async Task<JsonNode> Properties(McpHarness harness, string insert) =>
            await harness.CallAsync("get_dynamic_properties", ("handle", insert));

        private static JsonNode Property(JsonNode answer, string name) =>
            answer["properties"].AsArray().Single(p => (string)p["name"] == name);

        private static Task Set(McpHarness harness, string insert, string name, string value) =>
            harness.CallAsync("set_dynamic_property", ("handles", new[] { insert }), ("name", name), ("value", value));

        private static void Near(double expected, JsonNode actual) =>
            Assert.True(
                Math.Abs(expected - (double)actual) <= Tol,
                "Expected " + expected + " but it is " + (double)actual + "."
            );

        private static async Task<double[]> Box(McpHarness harness, string handle)
        {
            JsonNode box = (await harness.CallAsync("bounds", ("handles", new[] { handle })))["rows"][0]["box"];
            return new[] { (double)box[0], (double)box[1], (double)box[2], (double)box[3] };
        }

        private static void AssertBox(double[] expected, double[] actual)
        {
            for (int i = 0; i < 4; i++)
            {
                Assert.True(
                    Math.Abs(expected[i] - actual[i]) <= Tol,
                    "Box " + string.Join(", ", actual) + " is not " + string.Join(", ", expected) + " at " + i + "."
                );
            }
        }

        private static async Task<string> PlaceAnother(McpHarness harness, string block, double x)
        {
            JsonNode placed = await harness.CallAsync(
                "insert_block_with_attributes",
                ("name", block),
                ("at", new[] { x, 0.0 })
            );
            return (string)placed["handle"];
        }

        [Fact]
        public async Task A_door_made_from_a_plain_block_is_set_on_the_insert_placed_before_and_the_one_placed_after()
        {
            Drawn d = Door();
            await using McpHarness harness = await Start(d);

            JsonNode made = await Define(harness, "door", PlainBlockDrawings.DoorSpec);

            Assert.Equal("DOOR", (string)made["block"]);
            Assert.Equal(new[] { "Width" }, made["properties"].AsArray().Select(p => (string)p).ToArray());
            JsonNode width = Assert.Single(made["dynamic"]["parameters"].AsArray());
            Assert.Equal("Linear parameter", (string)width["kind"]);
            Near(600, width["valueSets"][0]["minimum"]);
            JsonNode stretch = Assert.Single(made["dynamic"]["actions"].AsArray());
            Assert.Equal("Stretch action", (string)stretch["kind"]);
            Assert.Equal(3, (int)stretch["entities"]);
            string after = await PlaceAnother(harness, "DOOR", 3000);
            foreach (string insert in new[] { d.Insert, after })
            {
                JsonNode before = await Properties(harness, insert);
                Assert.Equal("DOOR", (string)before["block"]);
                Near(900, Property(before, "Width")["value"]);
                Near(600, Property(before, "Width")["valueSet"]["minimum"]);
                await Set(harness, insert, "Width", "1130");
                Near(1100, Property(await Properties(harness, insert), "Width")["value"]);
            }

            AssertBox(new[] { 0.0, 0.0, 1100.0, 50.0 }, await Box(harness, d.Insert));
            AssertBox(new[] { 3000.0, 0.0, 4100.0, 50.0 }, await Box(harness, after));
            Assert.NotNull((await harness.CallAsync("get_block", ("name", "DOOR")))["dynamic"]);
        }

        [Fact]
        public async Task A_sign_a_needle_and_a_panel_made_from_plain_blocks_follow_their_properties()
        {
            DxfDatabase sign = PlainBlockDrawings.Sign(out string signInsert);
            await using (McpHarness harness = await Start(Save(sign, signInsert)))
            {
                JsonNode made = await Define(harness, "SIGN", PlainBlockDrawings.SignSpec);
                Assert.Equal(new[] { "Visibility1" }, made["properties"].AsArray().Select(p => (string)p).ToArray());
                JsonNode state = Property(await Properties(harness, signInsert), "Visibility1");
                Assert.Equal("Cross", (string)state["value"]);
                Assert.Equal(new[] { "Cross", "Tick" }, state["allowed"].AsArray().Select(a => (string)a).ToArray());
                AssertBox(new[] { 0.0, 0.0, 40.0, 40.0 }, await Box(harness, signInsert));
                await Set(harness, signInsert, "Visibility1", "Tick");
                AssertBox(new[] { 0.0, 0.0, 40.0, 20.0 }, await Box(harness, signInsert));
            }

            DxfDatabase needle = PlainBlockDrawings.Needle(out string needleInsert);
            await using (McpHarness harness = await Start(Save(needle, needleInsert)))
            {
                await Define(harness, "NEEDLE", PlainBlockDrawings.NeedleSpec);
                JsonNode angle = Property(await Properties(harness, needleInsert), "Angle1");
                Assert.Equal("Angular", (string)angle["units"]);
                await Set(harness, needleInsert, "Angle1", "90");
                Near(90, Property(await Properties(harness, needleInsert), "Angle1")["value"]);
                AssertBox(new[] { 50.0, 25.0, 50.0, 55.0 }, await Box(harness, needleInsert));
            }

            DxfDatabase panel = PlainBlockDrawings.Panel(out string panelInsert);
            await using (McpHarness harness = await Start(Save(panel, panelInsert)))
            {
                JsonNode made = await Define(harness, "PANEL", PlainBlockDrawings.PanelSpec);
                Assert.Equal(
                    new[] { "Width", "Height", "Size" },
                    made["properties"].AsArray().Select(p => (string)p).ToArray()
                );
                JsonNode lookup = made["dynamic"]["parameters"][2];
                Assert.Equal(
                    new[] { "Small", "Large" },
                    lookup["lookupRows"].AsArray().Select(r => (string)r["label"]).ToArray()
                );
                await Set(harness, panelInsert, "Size", "Large");
                JsonNode properties = await Properties(harness, panelInsert);
                Near(200, Property(properties, "Width")["value"]);
                Near(80, Property(properties, "Height")["value"]);
                AssertBox(new[] { 0.0, 0.0, 200.0, 80.0 }, await Box(harness, panelInsert));
            }
        }

        [Fact]
        public async Task Undo_makes_the_block_plain_again_in_one_step()
        {
            Drawn d = Door();
            await using McpHarness harness = await Start(d);
            await Define(harness, "DOOR", PlainBlockDrawings.DoorSpec);

            await harness.CallAsync("undo");

            Assert.Null((await harness.CallAsync("get_block", ("name", "DOOR")))["dynamic"]);
            Assert.Contains(
                "not a dynamic block",
                await harness.FailAsync("get_dynamic_properties", ("handle", d.Insert))
            );
        }

        [Theory]
        [InlineData(
            "NOBLOCK",
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [9, 0]}]}",
            "has no block NOBLOCK"
        )]
        [InlineData(
            "DOOR",
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [9, 0]}], 'actions': [{'kind': 'stretch', 'parameter': 'W', 'entities': [9], 'frame': [0, 0, 1, 1]}]}",
            "names the entity 9, but the block has 4 entities"
        )]
        [InlineData(
            "DOOR",
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [9, 0]}], 'actions': [{'kind': 'rotate', 'parameter': 'W', 'entities': [0]}]}",
            "a rotate follows a rotation parameter"
        )]
        [InlineData(
            "DOOR",
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [900, 0]}], 'actions': [{'kind': 'stretch', 'parameter': 'W', 'entities': [3], 'frame': [850, -10, 950, 60]}]}",
            "Action 1 (stretch of W) is refused"
        )]
        [InlineData(
            "DOOR",
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [900, 0]}], 'actions': [{'kind': 'stretch', 'parameter': 'W', 'entities': [0], 'frame': [0, 0, 1, 1, 2, 2]}]}",
            "needs frame, the stretch frame as a rectangle"
        )]
        [InlineData(
            "DOOR",
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [900, 0]}, {'kind': 'flip', 'label': 'Hand', 'from': [450, 0], 'to': [450, 50]}], 'actions': [{'kind': 'stretch', 'parameter': 'W', 'entities': [0, 1, 2], 'frame': [850, -10, 950, 60]}, {'kind': 'flip', 'parameter': 'Hand', 'entities': [1]}]}",
            "mirrors a part of what another action"
        )]
        [InlineData(
            "DOOR",
            "{'parameters': [{'kind': 'linear', 'label': 'W', 'from': [0, 0], 'to': [900, 0]}], 'actions': [{'kind': 'stretch', 'parameter': 'W', 'entities': [0], 'frame': [[850, -10], [950, -10], [950, 60], [700, 60], [800, 80], [800, 50]]}]}",
            "does not cross or touch itself"
        )]
        public async Task A_refused_spec_changes_nothing(string block, string spec, string words)
        {
            Drawn d = Door();
            await using McpHarness harness = await Start(d);

            Assert.Contains(words, await FailDefine(harness, block, spec));

            Assert.Null((await harness.CallAsync("get_block", ("name", "DOOR")))["dynamic"]);
            Assert.Contains(
                "not a dynamic block",
                await harness.FailAsync("get_dynamic_properties", ("handle", d.Insert))
            );
        }

        [Fact]
        public async Task No_parameters_a_missing_block_name_and_a_block_dynamic_already_are_refused_in_words()
        {
            Drawn d = Door();
            await using McpHarness harness = await Start(d);

            Assert.Contains(
                "Give the parameters",
                await harness.FailAsync("define_dynamic_block", ("block", "DOOR"), ("parameters", new JsonArray()))
            );
            Assert.Contains(
                "block",
                await harness.FailAsync(
                    "define_dynamic_block",
                    ("block", ""),
                    ("parameters", Spec(PlainBlockDrawings.DoorSpec)["parameters"].DeepClone())
                )
            );
            await Define(harness, "DOOR", PlainBlockDrawings.DoorSpec);

            string again = await FailDefine(harness, "DOOR", PlainBlockDrawings.DoorSpec);

            Assert.Contains("DOOR is dynamic already", again);
            Assert.Contains("replace", again);
            JsonNode replaced = await Define(
                harness,
                "DOOR",
                "{'parameters': [{'kind': 'linear', 'label': 'Height', 'from': [0, 0], 'to': [0, 50]}],"
                    + " 'actions': [{'kind': 'stretch', 'parameter': 'Height', 'entities': [2], 'frame': [-10, 40, 910, 60]}]}",
                replace: true
            );
            Assert.Equal(new[] { "Height" }, replaced["properties"].AsArray().Select(p => (string)p).ToArray());
            Near(50, Property(await Properties(harness, d.Insert), "Height")["value"]);
        }

        [Fact]
        public async Task A_read_only_server_refuses_define_dynamic_block()
        {
            Drawn d = Door();
            await using McpHarness harness = await Start(d, readOnly: true);

            Assert.Contains("--read-only", await FailDefine(harness, "DOOR", PlainBlockDrawings.DoorSpec));
            Assert.Null((await harness.CallAsync("get_block", ("name", "DOOR")))["dynamic"]);
        }

        [Fact]
        public async Task A_plan_defines_a_dynamic_block_and_uses_it_as_one_undo_step()
        {
            Drawn d = Door();
            await using McpHarness harness = await Start(d);
            JsonNode door = Spec(PlainBlockDrawings.DoorSpec);
            var steps = new JsonArray
            {
                new JsonObject
                {
                    ["tool"] = "define_dynamic_block",
                    ["id"] = "make",
                    ["arguments"] = new JsonObject
                    {
                        ["block"] = "DOOR",
                        ["parameters"] = door["parameters"].DeepClone(),
                        ["actions"] = door["actions"].DeepClone(),
                    },
                },
                new JsonObject
                {
                    ["tool"] = "set_dynamic_property",
                    ["arguments"] = new JsonObject
                    {
                        ["handles"] = new JsonArray(d.Insert),
                        ["name"] = "Width",
                        ["value"] = "1130",
                    },
                },
            };

            JsonNode answer = await harness.CallAsync("run_plan", ("steps", steps));

            Assert.True((bool)answer["ok"], answer.ToJsonString());
            Assert.Equal("Width", (string)answer["steps"][0]["result"]["properties"][0]);
            Near(1100, Property(await Properties(harness, d.Insert), "Width")["value"]);
            AssertBox(new[] { 0.0, 0.0, 1100.0, 50.0 }, await Box(harness, d.Insert));
            await harness.CallAsync("undo");
            Assert.Null((await harness.CallAsync("get_block", ("name", "DOOR")))["dynamic"]);
            AssertBox(new[] { 0.0, 0.0, 900.0, 50.0 }, await Box(harness, d.Insert));
        }

        [Fact]
        public async Task A_plan_that_refuses_a_spec_takes_the_whole_plan_back()
        {
            Drawn d = Door();
            await using McpHarness harness = await Start(d);
            var steps = new JsonArray
            {
                new JsonObject
                {
                    ["tool"] = "define_dynamic_block",
                    ["arguments"] = new JsonObject
                    {
                        ["block"] = "DOOR",
                        ["parameters"] = Spec(PlainBlockDrawings.DoorSpec)["parameters"].DeepClone(),
                        ["actions"] = Spec(PlainBlockDrawings.DoorSpec)["actions"].DeepClone(),
                    },
                },
                new JsonObject
                {
                    ["tool"] = "define_dynamic_block",
                    ["arguments"] = new JsonObject
                    {
                        ["block"] = "NOBLOCK",
                        ["parameters"] = Spec(PlainBlockDrawings.DoorSpec)["parameters"].DeepClone(),
                    },
                },
            };

            JsonNode answer = await harness.CallAsync("run_plan", ("steps", steps));

            Assert.False((bool)answer["ok"]);
            Assert.Null((await harness.CallAsync("get_block", ("name", "DOOR")))["dynamic"]);
        }

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public async Task The_dynamic_block_is_the_same_after_the_drawing_is_saved_and_opened_again(string extension)
        {
            Drawn d = Door();
            string copy = Path.Combine(TestFolder.Make("mkdynsave"), "again" + extension);

            await using (McpHarness first = await Start(d))
            {
                await Define(first, "DOOR", PlainBlockDrawings.DoorSpec);
                await Set(first, d.Insert, "Width", "1130");
                await first.CallAsync("save_as", ("path", copy));
            }

            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = copy });
            JsonNode properties = await Properties(harness, d.Insert);
            Near(1100, Property(properties, "Width")["value"]);
            Near(1200, Property(properties, "Width")["valueSet"]["maximum"]);
            JsonNode dynamic = (await harness.CallAsync("get_block", ("name", "DOOR")))["dynamic"];
            Assert.Equal("Linear parameter", (string)dynamic["parameters"][0]["kind"]);
            Assert.Equal("Stretch action", (string)dynamic["actions"][0]["kind"]);
        }

        [Fact]
        public async Task A_drawing_in_an_app_is_made_dynamic_and_set_as_a_file_is()
        {
            Drawn d = Door();
            using TestApp app = TestApp.Start();
            await app.OpenAsync(d.Path);
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );

            JsonNode made = await Define(harness, "DOOR", PlainBlockDrawings.DoorSpec);

            Assert.Equal("DOOR", (string)made["block"]);
            Assert.Equal("Width", (string)made["properties"][0]);
            Assert.Equal("Linear parameter", (string)made["dynamic"]["parameters"][0]["kind"]);
            await Set(harness, d.Insert, "Width", "1130");
            Near(1100, Property(await Properties(harness, d.Insert), "Width")["value"]);
            AssertBox(new[] { 0.0, 0.0, 1100.0, 50.0 }, await Box(harness, d.Insert));
            Assert.Contains("is dynamic already", await FailDefine(harness, "DOOR", PlainBlockDrawings.DoorSpec));
            await harness.CallAsync("undo");
            await harness.CallAsync("undo");
            Assert.Contains(
                "not a dynamic block",
                await harness.FailAsync("get_dynamic_properties", ("handle", d.Insert))
            );
        }

        [Fact]
        public async Task An_app_of_an_older_version_refuses_define_dynamic_block_in_words()
        {
            Drawn d = Door();
            using TestApp app = TestApp.Start();
            await app.OpenAsync(d.Path);
            using AppProxy proxy = AppProxy.Start(app, stripFeatures: true);
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = proxy.Folder }
            );

            Assert.Contains(
                "does not make blocks dynamic",
                await FailDefine(harness, "DOOR", PlainBlockDrawings.DoorSpec)
            );
        }
    }
}
