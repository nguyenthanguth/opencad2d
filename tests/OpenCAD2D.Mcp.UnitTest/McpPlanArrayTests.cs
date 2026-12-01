using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// A reference <c>$id.path</c> inside a list of the arguments of a step of <c>run_plan</c> (M2): a block is made and inserted,
    /// and a line is arrayed, each in one plan and one undo step.
    /// </summary>
    public class McpPlanArrayTests
    {
        public static IEnumerable<object[]> Modes => new[] { new object[] { "file" }, new object[] { "app" } };

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task A_plan_draws_a_circle_and_an_attribute_defines_a_block_of_both_and_inserts_it_in_one_undo_step(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            const string steps =
                "[{\"tool\":\"add_circle\",\"id\":\"c\",\"arguments\":{\"center\":[0,0],\"radius\":100}},"
                + "{\"tool\":\"add_attribute_definition\",\"id\":\"a\",\"arguments\":{\"tag\":\"NAME\",\"at\":[0,0],\"height\":80,\"justify\":\"MC\"}},"
                + "{\"tool\":\"define_block\",\"arguments\":{\"name\":\"BUBBLE\",\"base_point\":[0,0],\"handles\":[\"$c.handle\",\"$a.handle\"],\"source\":\"delete\"}},"
                + "{\"tool\":\"insert_block_with_attributes\",\"id\":\"i\",\"arguments\":{\"name\":\"BUBBLE\",\"at\":[1000,500],\"values\":{\"NAME\":\"A1\"}}}]";

            JsonNode result = await bench.Call("run_plan", ("steps", JsonNode.Parse(steps)));

            Assert.True((bool)result["ok"], result.ToJsonString());
            JsonNode[] inserts = await bench.Entities("INSERT");
            JsonNode insert = Assert.Single(inserts);
            JsonNode attributes = await bench.Call("get_attributes", ("handle", (string)insert["handle"]));
            Assert.Equal("A1", (string)attributes["attributes"][0]["value"]);
            JsonNode block = await bench.Call("get_block", ("name", "BUBBLE"));
            Assert.Single(block["attributeDefinitions"].AsArray());
            Assert.Single(block["entities"].AsArray());

            // One undo takes the circle, the attribute, the block and the insert back.
            Assert.True((bool)(await bench.Call("undo"))["undone"]);
            Assert.Equal(0, await bench.Count());
            Assert.Contains("no block BUBBLE", await bench.Fail("get_block", ("name", "BUBBLE")));
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task A_plan_draws_a_line_and_arrays_it_from_the_handle_of_the_step_in_one_undo_step(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            const string steps =
                "[{\"tool\":\"add_line\",\"id\":\"l\",\"arguments\":{\"start\":[0,0],\"end\":[0,1000]}},"
                + "{\"tool\":\"array_rectangular\",\"arguments\":{\"handles\":[\"$l.handle\"],\"rows\":1,\"columns\":12,\"row_distance\":0,\"column_distance\":120}}]";

            JsonNode result = await bench.Call("run_plan", ("steps", JsonNode.Parse(steps)));

            Assert.True((bool)result["ok"], result.ToJsonString());
            JsonNode[] lines = await bench.Entities("LINE");
            Assert.Equal(12, lines.Length);
            Assert.Equal(
                Enumerable.Range(0, 12).Select(i => i * 120.0),
                lines.Select(l => Bench.LineEnds(l)[0]).OrderBy(x => x),
                new Near()
            );
            Assert.True((bool)(await bench.Call("undo"))["undone"]);
            Assert.Equal(0, await bench.Count());
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task A_reference_inside_a_list_of_numbers_gives_the_number_of_an_earlier_answer(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            const string steps =
                "[{\"tool\":\"add_circle\",\"id\":\"c\",\"arguments\":{\"center\":[10,20],\"radius\":5}},"
                + "{\"tool\":\"bounds\",\"id\":\"b\",\"arguments\":{\"handles\":[\"$c.handle\"]}},"
                + "{\"tool\":\"add_text\",\"arguments\":{\"text\":\"CORNER\",\"at\":[\"$b.rows[0].box[0]\",\"$b.rows[0].box[1]\"],\"height\":3}}]";

            JsonNode result = await bench.Call("run_plan", ("steps", JsonNode.Parse(steps)));

            Assert.True((bool)result["ok"], result.ToJsonString());
            JsonNode text = Assert.Single(await bench.Entities("TEXT"));
            Assert.Equal(5.0, (double)text["geometry"]["at"][0], 3);
            Assert.Equal(15.0, (double)text["geometry"]["at"][1], 3);
        }

        private sealed class Near : IEqualityComparer<double>
        {
            public bool Equals(double a, double b) => System.Math.Abs(a - b) <= 0.001;

            public int GetHashCode(double value) => 0;
        }
    }
}
