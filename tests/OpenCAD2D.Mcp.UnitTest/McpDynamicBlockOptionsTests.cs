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
    /// <c>define_dynamic_block</c> with a flip beside other parameters, an action by another point of its parameter than the end,
    /// a polygonal stretch frame and the options of BPARAMETER and BACTION, on DOOR of <see cref="PlainBlockDrawings"/> (900 by 50,
    /// its entities the right edge, the bottom, the top and the left edge).
    /// </summary>
    public class McpDynamicBlockOptionsTests
    {
        private const double Tol = 0.01;

        private const string Width = "{'kind': 'linear', 'label': 'Width', 'from': [0, 0], 'to': [900, 0]}";

        private const string Stretch =
            "{'kind': 'stretch', 'parameter': 'Width', 'entities': [0, 1, 2], 'frame': [850, -10, 950, 60]}";

        private sealed class Drawn
        {
            public string Path { get; set; }

            public string Insert { get; set; }
        }

        private static Drawn Door()
        {
            DxfDatabase database = PlainBlockDrawings.Door(out string insert);
            string path = System.IO.Path.Combine(TestFolder.Make("dynopt"), "plain.dxf");
            CadDocument.From(database, "plain.dxf").SaveAs(path);
            return new Drawn { Path = path, Insert = insert };
        }

        private static Task<McpHarness> Start(Drawn drawn) =>
            McpHarness.StartAsync(new McpOptions { File = drawn.Path });

        private static (string, object)[] Arguments(string parameters, string actions) =>
            new (string, object)[]
            {
                ("block", "DOOR"),
                ("parameters", JsonNode.Parse(PlainBlockDrawings.Json("[" + parameters + "]"))),
                ("actions", JsonNode.Parse(PlainBlockDrawings.Json("[" + actions + "]"))),
            };

        private static Task<JsonNode> Define(McpHarness harness, string parameters, string actions) =>
            harness.CallAsync("define_dynamic_block", Arguments(parameters, actions));

        private static Task Set(McpHarness harness, string insert, string name, string value) =>
            harness.CallAsync("set_dynamic_property", ("handles", new[] { insert }), ("name", name), ("value", value));

        private static async Task<JsonNode> Property(McpHarness harness, string insert, string name) =>
            (await harness.CallAsync("get_dynamic_properties", ("handle", insert)))["properties"]
                .AsArray()
                .Single(p => (string)p["name"] == name);

        private static async Task<JsonNode> Section(McpHarness harness) =>
            (await harness.CallAsync("get_block", ("name", "DOOR")))["dynamic"];

        private static async Task Box(McpHarness harness, string handle, params double[] expected)
        {
            JsonNode box = (await harness.CallAsync("bounds", ("handles", new[] { handle })))["rows"][0]["box"];
            double[] actual = Enumerable.Range(0, 4).Select(i => (double)box[i]).ToArray();

            for (int i = 0; i < 4; i++)
            {
                Assert.True(
                    Math.Abs(expected[i] - actual[i]) <= Tol,
                    "Box " + string.Join(", ", actual) + " is not " + string.Join(", ", expected) + " at " + i + "."
                );
            }
        }

        [Fact]
        public async Task A_door_with_a_width_and_two_flips_is_flipped_and_set_wider()
        {
            Drawn d = Door();
            await using McpHarness harness = await Start(d);
            await Define(
                harness,
                "{'kind': 'flip', 'label': 'Hand', 'from': [200, -10], 'to': [200, 60]},"
                    + " {'kind': 'flip', 'label': 'Swing', 'from': [-10, 40], 'to': [950, 40]}, "
                    + Width,
                "{'kind': 'flip', 'parameter': 'Hand', 'entities': 'all'},"
                    + " {'kind': 'flip', 'parameter': 'Swing', 'entities': 'all'}, "
                    + Stretch
            );

            await Set(harness, d.Insert, "Hand", "1");
            await Box(harness, d.Insert, -500, 0, 400, 50);
            await Set(harness, d.Insert, "Width", "1100");
            await Box(harness, d.Insert, -700, 0, 400, 50);
            await Set(harness, d.Insert, "Swing", "Flipped");
            await Box(harness, d.Insert, -700, 30, 400, 80);

            Assert.Equal("Flipped", (string)(await Property(harness, d.Insert, "Hand"))["value"]);
            Assert.Equal("Flipped", (string)(await Property(harness, d.Insert, "Swing"))["value"]);
            Assert.Equal(1100.0, (double)(await Property(harness, d.Insert, "Width"))["value"], 6);
            await Set(harness, d.Insert, "Hand", "0");
            await Box(harness, d.Insert, 0, 30, 1100, 80);
        }

        [Fact]
        public async Task Chain_actions_on_a_parameter_a_flip_holds_is_refused_with_the_sentence()
        {
            Drawn d = Door();
            await using McpHarness harness = await Start(d);

            Exception refused = await Assert.ThrowsAnyAsync<Exception>(() =>
                Define(
                    harness,
                    "{'kind': 'linear', 'label': 'Width', 'from': [0, 0], 'to': [900, 0], 'chainActions': true},"
                        + " {'kind': 'flip', 'label': 'Hand', 'from': [200, -10], 'to': [200, 60]}",
                    Stretch + ", {'kind': 'flip', 'parameter': 'Hand', 'entities': 'all'}"
                )
            );

            Assert.Contains("turn Chain actions off", refused.Message);
            Assert.Null(await Section(harness));
        }

        [Fact]
        public async Task The_options_of_a_parameter_and_a_stretch_are_written_and_given_back()
        {
            Drawn d = Door();
            await using McpHarness harness = await Start(d);
            await Define(
                harness,
                "{'kind': 'linear', 'label': 'Width', 'from': [0, 0], 'to': [900, 0], 'description': 'Door width',"
                    + " 'chainActions': true, 'showProperties': false, 'labelAt': [450, -120]}",
                "{'kind': 'stretch', 'parameter': 'Width', 'entities': [0, 1, 2], 'frame': [850, -10, 950, 60],"
                    + " 'multiplier': 0.5, 'angleOffset': 90}"
            );

            JsonNode dynamic = await Section(harness);
            JsonNode width = dynamic["parameters"][0];
            Assert.Equal("Door width", (string)width["descriptions"][0]);
            Assert.True((bool)width["chainActions"]);
            Assert.False((bool)width["showProperties"]);
            Assert.Equal(450.0, (double)width["labelAt"][0], 6);
            Assert.Equal(-120.0, (double)width["labelAt"][1], 6);
            JsonNode stretch = dynamic["actions"][0];
            Assert.Equal(0.5, (double)stretch["multiplier"], 6);
            Assert.Equal(90.0, (double)stretch["angleOffset"], 6);
            Assert.Null(stretch["parameterPoint"]);
        }

        [Fact]
        public async Task A_multiplied_and_turned_stretch_moves_the_points_it_holds_so()
        {
            Drawn d = Door();
            await using McpHarness harness = await Start(d);
            await Define(
                harness,
                Width,
                "{'kind': 'stretch', 'parameter': 'Width', 'entities': [0, 1, 2], 'frame': [850, -10, 950, 60],"
                    + " 'multiplier': 0.5, 'angleOffset': 90}"
            );

            // 200 wider, halved and turned a quarter: the right edge 100 up.
            await Set(harness, d.Insert, "Width", "1100");

            await Box(harness, d.Insert, 0, 0, 900, 150);
        }

        [Fact]
        public async Task A_stretch_by_the_start_point_stays_when_the_width_is_set_and_is_given_back()
        {
            Drawn d = Door();
            await using McpHarness harness = await Start(d);
            await Define(
                harness,
                Width,
                Stretch
                    + ", {'kind': 'stretch', 'parameter': 'Width', 'entities': [1, 2, 3], 'frame': [-50, -10, 50, 60],"
                    + " 'parameterPoint': 'start'}"
            );

            await Set(harness, d.Insert, "Width", "1100");

            await Box(harness, d.Insert, 0, 0, 1100, 50);
            Assert.Equal("start", (string)(await Section(harness))["actions"][1]["parameterPoint"]);
        }

        [Fact]
        public async Task The_corners_of_an_xy_parameter_follow_one_distance_each()
        {
            Drawn d = Door();
            await using McpHarness harness = await Start(d);
            await Define(
                harness,
                "{'kind': 'xy', 'label': 'W', 'yLabel': 'H', 'from': [0, 0], 'to': [900, 50]}",
                // The top left corner follows H alone.
                "{'kind': 'stretch', 'parameter': 'W', 'entities': [2, 3], 'frame': [-10, 40, 10, 60],"
                    + " 'parameterPoint': 'yCorner'}"
            );

            await Set(harness, d.Insert, "W", "1100");
            await Box(harness, d.Insert, 0, 0, 900, 50);
            await Set(harness, d.Insert, "H", "80");

            await Box(harness, d.Insert, 0, 0, 900, 80);
            Assert.Equal("yCorner", (string)(await Section(harness))["actions"][0]["parameterPoint"]);
        }

        [Fact]
        public async Task A_polygon_frame_holds_the_points_inside_it()
        {
            Drawn d = Door();
            await using McpHarness harness = await Start(d);
            const string triangle = "[[850, 40], [950, 40], [900, 100]]";

            string refusal = await harness.FailAsync(
                "define_dynamic_block",
                Arguments(
                    Width,
                    "{'kind': 'stretch', 'parameter': 'Width', 'entities': [0, 1, 2], 'frame': " + triangle + "}"
                )
            );
            Assert.Contains("entity 1 has no point in the stretch frame", refusal);

            await Define(
                harness,
                Width,
                "{'kind': 'stretch', 'parameter': 'Width', 'entities': [0, 2], 'frame': " + triangle + "}"
            );
            await Set(harness, d.Insert, "Width", "1100");

            // The top of the right edge and of the top line go; the bottom line stays 900 long.
            await Box(harness, d.Insert, 0, 0, 1100, 50);
        }

        [Theory]
        [InlineData(
            Width,
            "{'kind': 'move', 'parameter': 'Width', 'entities': [0], 'parameterPoint': 'xCorner'}",
            "parameterPoint is start, end for this parameter"
        )]
        [InlineData(
            "{'kind': 'point', 'label': 'P', 'at': [0, 0]}",
            "{'kind': 'move', 'parameter': 'P', 'entities': [0], 'parameterPoint': 'start'}",
            "a point parameter has one point"
        )]
        [InlineData(
            Width,
            "{'kind': 'move', 'parameter': 'Width', 'entities': [0], 'multiplier': 0}",
            "the multiplier is not nought"
        )]
        [InlineData(
            Width,
            "{'kind': 'stretch', 'parameter': 'Width', 'entities': [0], 'frame': [[0, 0], [1, 1]]}",
            "a crossing polygon"
        )]
        [InlineData(
            "{'kind': 'flip', 'label': 'Hand', 'from': [0, 0], 'to': [0, 5], 'chainActions': true}",
            "",
            "unknown key chainActions"
        )]
        [InlineData(
            Width + ", {'kind': 'flip', 'label': 'Hand', 'from': [0, 0], 'to': [0, 5]}",
            Stretch + ", {'kind': 'flip', 'parameter': 'Hand', 'entities': [0]}",
            "Action 2 (flip of Hand) is refused"
        )]
        public async Task A_refused_option_changes_nothing(string parameters, string actions, string words)
        {
            Drawn d = Door();
            await using McpHarness harness = await Start(d);

            Assert.Contains(words, await harness.FailAsync("define_dynamic_block", Arguments(parameters, actions)));

            Assert.Null(await Section(harness));
        }
    }
}
