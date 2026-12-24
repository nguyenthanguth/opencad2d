using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using ModelContextProtocol.Protocol;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// The keys of <c>define_dynamic_block</c>, <c>edit_dynamic_block</c> and <c>test_block</c> for construction geometry, the
    /// number of grips, the insertion cycling order and the Property Lookup Table, on a block made with the tools alone: UNIT, a
    /// frame 900 by 50 (entities 0 to 3), a hinge mark (4), a circle (5), a line across it (6), a line under the frame (7) and
    /// the attribute definitions TAG1 and TAG2.
    /// </summary>
    public class McpBlockEditorKeysTests
    {
        private const double Tol = 0.01;

        private const string Parameters =
            "[{'kind': 'linear', 'label': 'Width', 'from': [0, 0], 'to': [900, 0], 'grips': 1},"
            + " {'kind': 'linear', 'label': 'Height', 'from': [0, 0], 'to': [0, 50]},"
            + " {'kind': 'flip', 'label': 'Hand', 'from': [450, -10], 'to': [450, 60], 'grips': 1},"
            + " {'kind': 'visibility', 'label': 'Show', 'at': [450, 120], 'states': [{'name': 'Round', 'entities': [5]},"
            + " {'name': 'Cross', 'entities': [6]}]},"
            + " {'kind': 'lookup', 'label': 'Size', 'at': [450, -80], 'inputs': ['Width', 'Height'], 'unmatched': 'Other',"
            + " 'rows': [{'label': 'Small', 'values': [900, 50]}, {'label': 'Large', 'values': [[1200, 1300], 80]}]}]";

        private const string Actions =
            "[{'kind': 'stretch', 'parameter': 'Width', 'entities': [0, 1, 2], 'frame': [850, -10, 950, 60]},"
            + " {'kind': 'stretch', 'parameter': 'Height', 'entities': [0, 2, 3], 'frame': [-10, 40, 950, 60]},"
            + " {'kind': 'flip', 'parameter': 'Hand', 'entities': [4]}]";

        private static JsonNode Json(string text) => JsonNode.Parse(text.Replace('\'', '"'));

        private static async Task<McpHarness> Start()
        {
            McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            await harness.CallAsync("new_drawing", ("discard", true));
            return harness;
        }

        private static async Task<string> Line(McpHarness harness, double x1, double y1, double x2, double y2) =>
            (string)
                (await harness.CallAsync("add_line", ("start", new[] { x1, y1 }), ("end", new[] { x2, y2 })))["handle"];

        /// <summary>UNIT drawn and made a block, then made dynamic with every key.</summary>
        private static async Task<McpHarness> Unit()
        {
            McpHarness harness = await Start();
            var handles = new System.Collections.Generic.List<string>
            {
                await Line(harness, 900, 0, 900, 50),
                await Line(harness, 0, 0, 900, 0),
                await Line(harness, 0, 50, 900, 50),
                await Line(harness, 0, 0, 0, 50),
                await Line(harness, 100, 70, 200, 90),
                (string)
                    (await harness.CallAsync("add_circle", ("center", new[] { 450.0, 25.0 }), ("radius", 10.0)))[
                        "handle"
                    ],
                await Line(harness, 440, 15, 460, 35),
                await Line(harness, 0, -30, 900, -30),
            };

            foreach (string tag in new[] { "TAG1", "TAG2" })
            {
                handles.Add(
                    (string)
                        (
                            await harness.CallAsync(
                                "add_attribute_definition",
                                ("tag", tag),
                                ("at", new[] { 20.0, 20.0 }),
                                ("height", 5.0),
                                ("default_value", tag + "-value")
                            )
                        )["handle"]
                );
            }

            await harness.CallAsync(
                "define_block",
                ("name", "UNIT"),
                ("base_point", new[] { 0.0, 0.0 }),
                ("handles", handles.ToArray()),
                ("source", "delete")
            );
            await harness.CallAsync(
                "define_dynamic_block",
                ("block", "UNIT"),
                ("parameters", Json(Parameters)),
                ("actions", Json(Actions)),
                ("construction", new[] { 7 }),
                ("cycling", new[] { "Height end", "Width" })
            );
            return harness;
        }

        private static async Task<JsonNode> Block(McpHarness harness) =>
            await harness.CallAsync("get_block", ("name", "UNIT"));

        private static JsonNode Parameter(JsonNode block, string label) =>
            block["dynamic"]["parameters"].AsArray().Single(p => (string)p["labels"].AsArray().First() == label);

        private static string[] Texts(JsonNode list) => list.AsArray().Select(x => (string)x).ToArray();

        private static int[] Numbers(JsonNode list) => list.AsArray().Select(x => (int)x).ToArray();

        private static async Task<string> Place(McpHarness harness, double x = 0) =>
            (string)
                (await harness.CallAsync("insert_block_with_attributes", ("name", "UNIT"), ("at", new[] { x, 0.0 })))[
                    "handle"
                ];

        private static Task Set(McpHarness harness, string insert, string name, string value) =>
            harness.CallAsync("set_dynamic_property", ("handles", new[] { insert }), ("name", name), ("value", value));

        private static async Task<JsonNode> Property(McpHarness harness, string insert, string name) =>
            (await harness.CallAsync("get_dynamic_properties", ("handle", insert)))["properties"]
                .AsArray()
                .Single(p => (string)p["name"] == name);

        private static Task<JsonNode> Edit(McpHarness harness, string changes) =>
            harness.CallAsync("edit_dynamic_block", ("block", "UNIT"), ("changes", Json(changes)));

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

        [Fact]
        public async Task A_block_made_with_the_tools_alone_is_read_back_placed_and_set()
        {
            await using McpHarness harness = await Unit();

            await harness.CallAsync("edit_block", ("block", "UNIT"), ("attribute_order", new[] { "TAG2", "TAG1" }));
            JsonNode block = await Block(harness);

            Assert.Equal(
                new[] { "TAG2", "TAG1" },
                block["attributeDefinitions"].AsArray().Select(a => (string)a["tag"]).ToArray()
            );
            Assert.Equal(new[] { 7 }, Numbers(block["dynamic"]["construction"]));
            Assert.Equal(new[] { "Height end", "Width" }, Texts(block["dynamic"]["cyclingOrder"]));
            Assert.Equal(1, (int)Parameter(block, "Width")["grips"]);
            Assert.Equal(2, (int)Parameter(block, "Height")["grips"]);
            JsonNode lookup = Parameter(block, "Size");
            Assert.Equal(new[] { "Width", "Height" }, Texts(lookup["lookupColumns"]));
            Assert.Equal(new[] { "1200, 1300", "80" }, Texts(lookup["lookupRows"][1]["cells"]));
            Assert.Equal("Other", (string)lookup["unmatched"]);
            Assert.Null(lookup["reverseLookup"]);
            Assert.Null(lookup["lookedUpColumns"]);
            // A parameter with its grips taken away says so, and hands that back as it stands.
            await Edit(harness, "[{'op': 'change', 'name': 'Width', 'grips': 0}]");
            Assert.Equal(0, (int)Parameter(await Block(harness), "Width")["grips"]);
            await Edit(harness, "[{'op': 'change', 'name': 'Width', 'grips': 1}]");

            string insert = await Place(harness);
            // The frame, the mark and the circle; nothing of the construction line under the frame.
            AssertBox(new[] { 0.0, 0.0, 900.0, 90.0 }, await Box(harness, insert));
            Assert.Equal("Small", (string)(await Property(harness, insert, "Size"))["value"]);
            await Set(harness, insert, "Size", "Large");
            Assert.Equal(1200.0, (double)(await Property(harness, insert, "Width"))["value"], 4);
            Assert.Equal(80.0, (double)(await Property(harness, insert, "Height"))["value"], 4);
            await Set(harness, insert, "Width", "1300");
            Assert.Equal("Large", (string)(await Property(harness, insert, "Size"))["value"]);
            await Set(harness, insert, "Width", "1000");
            Assert.Equal("Other", (string)(await Property(harness, insert, "Size"))["value"]);
            await Set(harness, insert, "Hand", "Flipped");
            await Set(harness, insert, "Show", "Cross");
            AssertBox(new[] { 0.0, 0.0, 1000.0, 90.0 }, await Box(harness, insert));
        }

        [Fact]
        public async Task The_table_the_grips_the_cycling_and_the_construction_geometry_are_changed_in_place()
        {
            await using McpHarness harness = await Unit();
            string insert = await Place(harness);

            await Edit(
                harness,
                "[{'op': 'change', 'name': 'Size', 'reverseLookup': false,"
                    + " 'inputs': ['Width', 'Show', 'Hand'],"
                    + " 'rows': [{'label': 'Plain', 'values': [900, 'Round', 'Not flipped']},"
                    + " {'label': 'Turned', 'values': ['900, 1200', 'cross', 1]}]},"
                    + " {'op': 'change', 'name': 'Width', 'grips': 2},"
                    + " {'op': 'cycleOrder', 'grips': ['Width end']},"
                    + " {'op': 'revert', 'entities': [7]},"
                    + " {'op': 'convert', 'entities': [4]}]"
            );
            JsonNode block = await Block(harness);

            JsonNode lookup = Parameter(block, "Size");
            Assert.Equal(new[] { "Width", "Show", "Hand" }, Texts(lookup["lookupColumns"]));
            Assert.Equal(new[] { "900", "Round", "Not flipped" }, Texts(lookup["lookupRows"][0]["cells"]));
            Assert.Equal(new[] { "900, 1200", "Cross", "Flipped" }, Texts(lookup["lookupRows"][1]["cells"]));
            Assert.False((bool)lookup["reverseLookup"]);
            Assert.Equal("Other", (string)lookup["unmatched"]);
            Assert.Equal(2, (int)Parameter(block, "Width")["grips"]);
            Assert.Equal(new[] { "Width end" }, Texts(block["dynamic"]["cyclingOrder"]));
            Assert.Equal(new[] { 4 }, Numbers(block["dynamic"]["construction"]));

            await Set(harness, insert, "Show", "Cross");
            await Set(harness, insert, "Hand", "Flipped");
            JsonNode size = await Property(harness, insert, "Size");
            Assert.Equal("Turned", (string)size["value"]);
            Assert.True((bool)size["readOnly"]);
            // The mark is construction geometry now, and the line under the frame ordinary geometry again.
            AssertBox(new[] { 0.0, -30.0, 900.0, 50.0 }, await Box(harness, insert));

            var tried = await harness.CallRawAsync(
                "test_block",
                ("block", "UNIT"),
                ("values", Json("[{'Width': 1200}]"))
            );
            Assert.Contains(
                "\"Size\":\"Other\"",
                string.Join("\n", tried.Content.OfType<TextContentBlock>().Select(t => t.Text))
            );
        }

        [Fact]
        public async Task A_key_that_is_refused_leaves_the_block_as_it_was()
        {
            await using McpHarness harness = await Unit();
            string before = (await Block(harness))["dynamic"].ToJsonString();

            async Task Refused(string change, string words) =>
                Assert.Contains(
                    words,
                    await harness.FailAsync("edit_dynamic_block", ("block", "UNIT"), ("changes", Json(change)))
                );

            await Refused("[{'op': 'change', 'name': 'Width', 'grips': 4}]", "Width: grips is 0, 1, 2");
            await Refused("[{'op': 'cycleOrder', 'grips': ['Width', 'Nope']}]", "no grip Nope");
            // A grip that is not there is answered with the names of those that are.
            await Refused("[{'op': 'cycleOrder', 'grips': ['Nope']}]", "Grips: Height end, Width, Height start");
            await Refused("[{'op': 'change', 'name': 'Size', 'rows': []}]", "needs one at least");
            await Refused("[{'op': 'cycleOrder', 'grips': null}]", "[] leaves none");
            await Refused(
                "[{'op': 'change', 'name': 'Size', 'rows': [{'label': 'A', 'values': ['[1,2]', 50]}]}]",
                "A range such as"
            );
            await Refused(
                "[{'op': 'change', 'name': 'Size', 'inputs': ['Show'], 'rows': [{'label': 'A', 'values': ['Nope']}]}]",
                "There is no visibility state Nope"
            );
            await Refused("[{'op': 'change', 'name': 'Size', 'inputs': ['Width']}]", "give rows with inputs");
            await Refused(
                "[{'op': 'change', 'name': 'Size', 'rows': [{'label': 'A', 'values': [900, 50]},"
                    + " {'label': 'B', 'values': [900, 50]}]}]",
                "Duplicate row of input values"
            );

            Assert.Equal(before, (await Block(harness))["dynamic"].ToJsonString());
        }

        [Fact]
        public async Task An_angle_of_a_lookup_row_is_given_and_read_back_in_degrees()
        {
            await using McpHarness harness = await Start();
            string line = await Line(harness, 50, 25, 80, 25);
            await harness.CallAsync(
                "define_block",
                ("name", "UNIT"),
                ("base_point", new[] { 0.0, 0.0 }),
                ("handles", new[] { line }),
                ("source", "delete")
            );
            await harness.CallAsync(
                "define_dynamic_block",
                ("block", "UNIT"),
                (
                    "parameters",
                    Json(
                        "[{'kind': 'rotation', 'label': 'Turn', 'at': [50, 25], 'radius': 30},"
                            + " {'kind': 'lookup', 'label': 'Side', 'at': [0, 0], 'inputs': ['Turn'], 'rows':"
                            + " [{'label': 'East', 'values': [0]}, {'label': 'North', 'values': [90]}]}]"
                    )
                ),
                ("actions", Json("[{'kind': 'rotate', 'parameter': 'Turn', 'entities': [0]}]"))
            );

            JsonNode lookup = Parameter(await Block(harness), "Side");

            Assert.Equal(new[] { "90" }, Texts(lookup["lookupRows"][1]["cells"]));
            string insert = await Place(harness);
            await Set(harness, insert, "Side", "North");
            Assert.Equal(90.0, (double)(await Property(harness, insert, "Turn"))["value"], 4);
        }
    }
}
