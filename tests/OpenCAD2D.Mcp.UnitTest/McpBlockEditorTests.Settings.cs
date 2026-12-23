using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using ModelContextProtocol.Protocol;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    public partial class McpBlockEditorTests
    {
        private static double[] Numbers(JsonNode node) => node.AsArray().Select(v => (double)v).ToArray();

        /// <summary>Two attribute definitions, A and B, added to the door in the Block Editor.</summary>
        private static async Task TwoDefinitions(Drawn d)
        {
            McpHarness h = d.Harness;
            await h.CallAsync("open_block_editor", ("block", "DOOR"));

            foreach ((string tag, int y) in new[] { ("A", 10), ("B", 30) })
            {
                await h.CallAsync(
                    "add_attribute_definition",
                    ("tag", tag),
                    ("default_value", tag + "1"),
                    ("at", new[] { 100, y }),
                    ("height", 10)
                );
            }

            await h.CallAsync("close_block_editor");
        }

        private static async Task<string> Insert(Drawn d, string block, int y) =>
            (string)(await d.Harness.CallAsync("add_insert", ("name", block), ("at", new[] { 0, y })))["handle"];

        private static async Task<string> Attributes(Drawn d, string handle) =>
            string.Join(
                " ",
                (await d.Harness.CallAsync("get_attributes", ("handle", handle)))["attributes"]
                    .AsArray()
                    .Select(a => (string)a["tag"] + "=" + (string)a["value"])
            );

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task the_block_itself_is_changed_in_one_step_and_read_back(bool attached)
        {
            await using Drawn d = await Start(attached);
            McpHarness h = d.Harness;
            JsonNode before = await Block(d);

            JsonNode answer = await h.CallAsync(
                "edit_block",
                ("block", "DOOR"),
                ("units", "Inches"),
                ("description", "A door"),
                ("explodable", false),
                ("scale_uniformly", true),
                ("base_point", new[] { 100, 20 })
            );

            JsonNode after = await Block(d);

            foreach (JsonNode read in new[] { answer, after })
            {
                Assert.Equal("Inches", (string)read["units"]);
                Assert.Equal("A door", (string)read["description"]);
                Assert.False((bool)read["explodable"]);
                Assert.True((bool)read["scaleUniformly"]);
                Assert.Equal(new double[] { 100, 20 }, Numbers(read["basePoint"]));
            }

            // As AutoCAD 2021 does for a new origin: the insert stays at (0, 0) and its drawing moves by the base point.
            Near(800, await RightOf(d, d.First));
            await h.CallAsync("undo");
            Assert.Equal(before.ToJsonString(), (await Block(d)).ToJsonString());
            Near(900, await RightOf(d, d.First));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task what_the_block_cannot_take_is_refused_and_nothing_changes(bool attached)
        {
            await using Drawn d = await Start(attached);
            McpHarness h = d.Harness;
            await TwoDefinitions(d);
            await Edit(d, WidthParameter, WidthAction);
            string before = (await Block(d)).ToJsonString();

            async Task Refused(string words, params (string, object)[] change) =>
                Assert.Contains(
                    words,
                    await h.FailAsync("edit_block", new[] { ("block", (object)"DOOR") }.Concat(change).ToArray())
                );

            await Refused("dynamic block is not moved", ("base_point", new[] { 1, 1 }), ("description", "x"));
            await Refused("no attribute C", ("attribute_order", new[] { "C" }));
            await Refused("one word", ("attributes", List("{\"tag\": \"A\", \"to\": \"TWO WORDS\"}")));
            await Refused("above nought", ("attributes", List("{\"tag\": \"A\", \"height\": 0}")));
            await Refused("unknown key", ("attributes", List("{\"tag\": \"A\", \"size\": 5}")));
            await Refused("unit's name", ("units", "Cubit"));
            await Refused("at least one");
            Assert.Equal(before, (await Block(d)).ToJsonString());
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task attribute_definitions_are_edited_ordered_and_synchronized(bool attached)
        {
            await using Drawn d = await Start(attached);
            McpHarness h = d.Harness;
            await TwoDefinitions(d);
            string placed = await Insert(d, "DOOR", 500);
            await h.CallAsync("set_attribute", ("handle", placed), ("tag", "A"), ("value", "kept"));

            await h.CallAsync(
                "edit_block",
                ("block", "DOOR"),
                (
                    "attributes",
                    List(
                        "{\"tag\": \"A\", \"prompt\": \"Number\", \"default\": \"N1\", \"invisible\": true, \"verify\": true, \"height\": 12, \"rotation\": 90, \"justify\": \"MiddleCenter\", \"color\": 3}"
                    )
                )
            );

            // The block reference keeps its old attributes until it is synchronized.
            Assert.Equal("A=kept B=B1", await Attributes(d, placed));

            // A renamed tag keeps its value where the references are synchronized in the same call, as BATTMAN does.
            await h.CallAsync(
                "edit_block",
                ("block", "DOOR"),
                ("attributes", List("{\"tag\": \"A\", \"to\": \"NUM\"}")),
                ("attribute_order", new[] { "B", "NUM" }),
                ("sync", true)
            );

            JsonNode[] definitions = (await Block(d))["attributeDefinitions"].AsArray().ToArray();
            Assert.Equal(new[] { "B", "NUM" }, definitions.Select(a => (string)a["tag"]));
            JsonNode number = definitions[1];
            Assert.Equal("Number", (string)number["prompt"]);
            Assert.Equal("N1", (string)number["value"]);
            Assert.True((bool)number["invisible"]);
            Assert.True((bool)number["verify"]);
            Assert.Equal(12, (double)number["height"]);
            Assert.Equal(90, (double)number["rotation"]);
            Assert.Equal("MiddleCenter", (string)number["justify"]);
            Assert.Equal(3, (int)number["color"]);
            Assert.Equal("B=B1 NUM=kept", await Attributes(d, placed));

            await h.CallAsync("undo");
            Assert.Equal("A=kept B=B1", await Attributes(d, placed));
            Assert.Equal("A", (string)(await Block(d))["attributeDefinitions"][0]["tag"]);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task a_block_is_saved_as_a_copy_and_an_existing_one_only_with_replace(bool attached)
        {
            await using Drawn d = await Start(attached);
            McpHarness h = d.Harness;
            await h.CallAsync("save_block_as", ("block", "DOOR"), ("new_name", "PLAIN"));
            await Edit(d, WidthParameter, WidthAction);

            await h.CallAsync("save_block_as", ("block", "DOOR"), ("new_name", "DOOR2"));

            JsonNode copy = await h.CallAsync("get_block", ("name", "DOOR2"));
            Assert.Equal((await Block(d))["dynamic"].ToJsonString(), copy["dynamic"].ToJsonString());
            Assert.Contains(
                "already exists",
                await h.FailAsync("save_block_as", ("block", "DOOR"), ("new_name", "PLAIN"))
            );
            Assert.Contains(
                "dynamic block",
                await h.FailAsync("save_block_as", ("block", "DOOR"), ("new_name", "PLAIN"), ("replace", true))
            );

            // Plain over plain: the block references show the copy.
            await h.CallAsync("save_block_as", ("block", "PLAIN"), ("new_name", "OTHER"));
            string placed = await Insert(d, "OTHER", 700);
            await h.CallAsync("open_block_editor", ("block", "PLAIN"));
            await h.CallAsync("add_line", ("start", new[] { 0, 0 }), ("end", new[] { 1500, 0 }));
            await h.CallAsync("close_block_editor");
            await h.CallAsync("save_block_as", ("block", "PLAIN"), ("new_name", "OTHER"), ("replace", true));
            Near(1500, await RightOf(d, placed));
            await h.CallAsync("undo");
            Near(900, await RightOf(d, placed));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task a_block_is_tried_at_several_values_and_the_drawing_is_not_touched(bool attached)
        {
            await using Drawn d = await Start(attached);
            McpHarness h = d.Harness;
            await TwoDefinitions(d);
            await Edit(d, WidthParameter, WidthAction);
            int total = (int)(await h.CallAsync("query_entities"))["total"];

            CallToolResult result = await h.CallRawAsync(
                "test_block",
                ("block", "DOOR"),
                ("values", List("{\"Width\": 600}", "{}", "{\"Width\": 1000}"))
            );

            Assert.NotEqual(true, result.IsError);
            Assert.Single(result.Content.OfType<ImageContentBlock>());
            JsonNode[] trials = JsonNode
                .Parse(result.Content.OfType<TextContentBlock>().Single().Text)["trials"]
                .AsArray()
                .ToArray();
            Assert.Equal(3, trials.Length);

            // The value set holds 600 and 900: 1000 is taken to 900, as AutoCAD takes it.
            Assert.Equal(new double[] { 600, 900, 900 }, trials.Select(t => (double)t["values"]["Width"]));
            Assert.Equal(new double[] { 600, 900, 900 }, trials.Select(t => Numbers(t["box"])[2]));
            Assert.Equal(new[] { 4, 4, 4 }, trials.Select(t => (int)t["entities"]));
            Assert.Equal(total, (int)(await h.CallAsync("query_entities"))["total"]);

            // The last step of undo is still the edit of the block: the trial made none.
            await h.CallAsync("undo");
            Assert.Null((await Block(d))["dynamic"]);
            Assert.Contains(
                "NoSuch",
                await h.FailAsync("test_block", ("block", "DOOR"), ("values", List("{\"NoSuch\": 1}")))
            );
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task a_block_is_tried_by_a_server_that_only_reads(bool attached)
        {
            await using Drawn d = await Start(attached, readOnly: true);

            (JsonNode[] trials, byte[] png) = await Try(d, "{}");

            Assert.Equal(new double[] { 0, 0, 900, 50 }, Numbers(trials[0]["box"]));
            Assert.Equal(4, (int)trials[0]["entities"]);
            Assert.True(Drawn3(png, 0, 1) > 100);
        }

        /// <summary>test_block of the door at the sets given: what it says of each, and the picture.</summary>
        private static async Task<(JsonNode[] Trials, byte[] Png)> Try(Drawn d, params string[] sets)
        {
            CallToolResult result = await d.Harness.CallRawAsync(
                "test_block",
                ("block", "DOOR"),
                ("values", List(sets)),
                ("background", "white")
            );
            Assert.NotEqual(true, result.IsError);
            JsonNode said = JsonNode.Parse(result.Content.OfType<TextContentBlock>().Single().Text);
            return (
                said["trials"].AsArray().ToArray(),
                result.Content.OfType<ImageContentBlock>().Single().DecodedData.ToArray()
            );
        }

        /// <summary>How many pixels of the picture's part, the <paramref name="part"/>th of <paramref name="parts"/> columns, are drawn on.</summary>
        private static int Drawn3(byte[] png, int part, int parts)
        {
            using SKBitmap picture = SKBitmap.Decode(png);
            SKColor paper = picture.GetPixel(0, 0);
            int count = 0;

            for (int x = picture.Width * part / parts; x < picture.Width * (part + 1) / parts; x++)
            {
                for (int y = 0; y < picture.Height; y++)
                {
                    count += picture.GetPixel(x, y) == paper ? 0 : 1;
                }
            }

            return count;
        }

        [Theory]
        [InlineData(false, "layout")]
        [InlineData(true, "layout")]
        [InlineData(false, "inches")]
        [InlineData(true, "inches")]
        [InlineData(false, "annotative")]
        [InlineData(true, "annotative")]
        public async Task a_block_is_tried_at_the_values_given_whatever_the_drawing_is_set_to(bool attached, string set)
        {
            await using Drawn d = await Start(attached);
            McpHarness h = d.Harness;
            await Edit(
                d,
                "{\"op\": \"add\", \"parameter\": {\"kind\": \"linear\", \"label\": \"Width\", \"from\": [0, 0], \"to\": [900, 0], \"valueSet\": {\"values\": [600, 900, 1200]}}}",
                WidthAction
            );

            if (set == "layout")
            {
                await h.CallAsync("set_current_layout", ("name", "Layout1"));
            }
            else if (set == "inches")
            {
                await h.CallAsync("set_variable", ("name", "INSUNITS"), ("value", 4));
                await h.CallAsync("edit_block", ("block", "DOOR"), ("units", "Inches"));
            }
            else
            {
                await h.CallAsync("edit_block", ("block", "DOOR"), ("annotative", true));
                await h.CallAsync("set_variable", ("name", "CANNOSCALE"), ("value", "1:50"));
            }

            (JsonNode[] trials, byte[] png) = await Try(d, "{\"Width\": 600}", "{\"Width\": 900}", "{\"Width\": 1200}");

            Assert.Equal(new double[] { 600, 900, 1200 }, trials.Select(t => (double)t["values"]["Width"]));
            Assert.Equal(new double[] { 600, 900, 1200 }, trials.Select(t => Numbers(t["box"])[2]));
            Assert.Equal(new double[] { 50, 50, 50 }, trials.Select(t => Numbers(t["box"])[3]));

            foreach (int part in new[] { 0, 1, 2 })
            {
                Assert.True(Drawn3(png, part, 3) > 100);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task a_small_block_fills_its_picture(bool attached)
        {
            // A block half a unit wide: the gap and the margin follow its size, and it is not lost in them.
            await using Drawn d = await Start(attached, more: block =>
            {
                foreach (DxfEntity line in block.ToList())
                {
                    line.Erase();
                }

                block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0.5, 0, 0)));
                block.AppendEntity(new DxfLine(new GeoPoint3(0.5, 0, 0), new GeoPoint3(0.5, 0.25, 0)));
            });

            (JsonNode[] _, byte[] png) = await Try(d, "{}", "{}");

            using SKBitmap picture = SKBitmap.Decode(png);
            SKColor paper = picture.GetPixel(0, 0);
            var columns = Enumerable
                .Range(0, picture.Width)
                .Where(x => Enumerable.Range(0, picture.Height).Any(y => picture.GetPixel(x, y) != paper))
                .ToList();
            Assert.True(columns.Count > 0 && columns[^1] - columns[0] > picture.Width * 0.8);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task a_door_is_made_dynamic_edited_copied_and_tried_each_step_one_undo(bool attached)
        {
            await using Drawn d = await Start(attached);
            McpHarness h = d.Harness;
            await TwoDefinitions(d);
            var steps = new System.Collections.Generic.List<string>();

            async Task<string> Now() =>
                (await Block(d)).ToJsonString()
                + (await h.CallAsync("list_blocks")).ToJsonString()
                + (await h.CallAsync("query_entities")).ToJsonString();

            async Task Step(Func<Task> work)
            {
                steps.Add(await Now());
                await work();
            }

            await Step(() =>
                Edit(
                    d,
                    WidthParameter,
                    WidthAction,
                    "{\"op\": \"add\", \"parameter\": {\"kind\": \"flip\", \"label\": \"Hand\", \"from\": [0, -20], \"to\": [900, -20]}}",
                    "{\"op\": \"add\", \"action\": {\"kind\": \"flip\", \"parameter\": \"Hand\", \"entities\": [1]}}"
                )
            );
            await Step(() =>
                Edit(d, "{\"op\": \"change\", \"name\": \"Width\", \"valueSet\": {\"values\": [600, 900, 1200]}}")
            );
            await Step(() =>
                Edit(
                    d,
                    "{\"op\": \"add\", \"parameter\": {\"kind\": \"visibility\", \"label\": \"Swing\", \"at\": [0, 100], \"states\": [{\"name\": \"Closed\", \"entities\": [0, 1, 2, 3]}, {\"name\": \"Open\", \"entities\": [0]}]}}"
                )
            );
            await Step(async () =>
            {
                await h.CallAsync("open_block_editor", ("block", "DOOR"));
                await h.CallAsync("add_line", ("start", new[] { 0, 0 }), ("end", new[] { 0, -100 }));
                await h.CallAsync("close_block_editor");
            });
            await Step(() => Edit(d, "{\"op\": \"renameState\", \"state\": \"Open\", \"to\": \"Ajar\"}"));
            await Step(() =>
                h.CallAsync("edit_block", ("block", "DOOR"), ("attribute_order", new[] { "B", "A" }), ("sync", true))
            );
            await Step(() => h.CallAsync("save_block_as", ("block", "DOOR"), ("new_name", "DOOR2")));
            await Step(() => Insert(d, "DOOR2", 4000));

            CallToolResult tried = await h.CallRawAsync(
                "test_block",
                ("block", "DOOR2"),
                ("values", List("{\"Width\": 600}", "{\"Width\": 900}", "{\"Width\": 1200}"))
            );
            JsonNode trials = JsonNode.Parse(tried.Content.OfType<TextContentBlock>().Single().Text)["trials"];
            Assert.Equal(new double[] { 600, 900, 1200 }, trials.AsArray().Select(t => Numbers(t["box"])[2]));

            for (int i = steps.Count - 1; i >= 0; i--)
            {
                await h.CallAsync("undo");
                Assert.Equal(steps[i], await Now());
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task get_block_lists_the_entities_a_polar_stretch_turns_only(bool attached)
        {
            // The left edge turned with the polar parameter and not stretched, which no tool here sets: AutoCAD's blocks do.
            await using Drawn d = await Start(attached, more: block =>
            {
                DxfBlockPolarParameter reach = block.AddPolarParameter(
                    "Reach",
                    "",
                    "Turn",
                    "",
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(900, 0, 0),
                    -90,
                    null,
                    null
                );
                block.AddPolarStretchAction(
                    reach,
                    new GeoPoint2(850, -10),
                    new GeoPoint2(950, 60),
                    block.Take(3).ToList(),
                    block.Skip(3).ToList()
                );
            });

            JsonNode action = (await Block(d))["dynamic"]["actions"][0];

            Assert.Equal(new double[] { 0, 1, 2 }, Numbers(action["indexes"]));
            Assert.Equal(new double[] { 3 }, Numbers(action["turnOnly"]));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task a_plan_saves_a_copy_of_a_dynamic_block(bool attached)
        {
            await using Drawn d = await Start(attached);
            McpHarness h = d.Harness;
            await Edit(d, WidthParameter, WidthAction);
            string before = (await h.CallAsync("list_blocks")).ToJsonString();

            await h.CallAsync(
                "run_plan",
                (
                    "steps",
                    List("{\"tool\": \"save_block_as\", \"arguments\": {\"block\": \"DOOR\", \"new_name\": \"DOOR2\"}}")
                )
            );

            JsonNode copy = await h.CallAsync("get_block", ("name", "DOOR2"));
            Assert.Equal("Width", (string)copy["dynamic"]["parameters"][0]["labels"][0]);
            Assert.Equal(4, (int)copy["total"]);

            await h.CallAsync("undo");
            Assert.Equal(before, (await h.CallAsync("list_blocks")).ToJsonString());
        }
    }
}
