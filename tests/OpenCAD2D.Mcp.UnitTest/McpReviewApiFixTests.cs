using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// Regression tests for the review-api MCP findings (MCP-1..MCP-3): blank linetype in <c>set_properties</c>,
    /// <c>open_drawing</c>/<c>new_drawing</c> descriptions for <c>--attach</c>, and case-insensitive reference check in
    /// <c>set_draw_order</c>.
    /// </summary>
    public class McpReviewApiFixTests
    {
        public static IEnumerable<object[]> Modes => new[] { new object[] { "file" }, new object[] { "app" } };

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Set_properties_with_blank_linetype_and_lineweight_is_refused_and_keeps_ByBlock(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string line = await bench.Add(
                "add_line",
                ("start", new[] { 0.0, 0.0 }),
                ("end", new[] { 10.0, 0.0 }),
                ("linetype", "ByBlock")
            );

            string error = await bench.Fail(
                "set_properties",
                ("handles", new[] { line }),
                ("linetype", "   "),
                ("lineweight", 25)
            );

            Assert.Contains("no linetype \"\"", error);

            JsonNode entity = await bench.Call("get_entity", ("handle", line));
            Assert.Equal("ByBlock", (string)entity["linetype"]);
            Assert.NotEqual(25, (int?)entity["lineWeight"]);

            string outerSpaceLayerError = await bench.Fail(
                "set_properties",
                ("handles", new[] { line }),
                ("layer", " 0 ")
            );
            Assert.Contains("no layer  0 ", outerSpaceLayerError);

            string outerSpaceLayerRowsError = await bench.Fail(
                "set_properties",
                ("handles", new[] { line }),
                ("layer", " 0 "),
                ("lineweight", 25)
            );
            Assert.Contains("no layer  0 ", outerSpaceLayerRowsError);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Set_properties_plain_path_refuses_blank_and_unknown_linetype_and_keeps_linetype(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string line = await bench.Add(
                "add_line",
                ("start", new[] { 0.0, 0.0 }),
                ("end", new[] { 10.0, 0.0 }),
                ("linetype", "ByBlock")
            );

            string blankError = await bench.Fail("set_properties", ("handles", new[] { line }), ("linetype", "   "));
            Assert.Contains("no linetype \"\"", blankError);

            string unknownError = await bench.Fail("set_properties", ("handles", new[] { line }), ("linetype", "NOPE"));
            Assert.Contains("no linetype", unknownError, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("NOPE", unknownError);

            JsonNode entity = await bench.Call("get_entity", ("handle", line));
            Assert.Equal("ByBlock", (string)entity["linetype"]);
        }

        [Fact]
        public async Task Open_drawing_and_new_drawing_descriptions_explain_attached_new_tab_behavior()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            var tools = (await harness.Client.ListToolsAsync()).ToDictionary(t => t.Name, StringComparer.Ordinal);

            string openDescription = tools["open_drawing"].Description;
            string newDescription = tools["new_drawing"].Description;

            Assert.Contains("In file mode", openDescription);
            Assert.Contains("tab that already has it", openDescription);
            Assert.Contains("discard", openDescription, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("In file mode", newDescription);
            Assert.Contains("new tab", newDescription, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("discard", newDescription, StringComparison.OrdinalIgnoreCase);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Set_draw_order_refuses_reference_differing_from_handles_only_in_case(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string handle = null;

            for (int i = 0; i < 20; i++)
            {
                string made = await bench.Add(
                    "add_line",
                    ("start", new[] { 0.0, i * 10.0 }),
                    ("end", new[] { 20.0, i * 10.0 })
                );

                if (made.Any(char.IsLetter))
                {
                    handle = made;
                    break;
                }
            }

            Assert.NotNull(handle);
            string upper = handle.ToUpperInvariant();
            string lower = handle.ToLowerInvariant();
            Assert.NotEqual(upper, lower);

            string aboveError = await bench.Fail(
                "set_draw_order",
                ("handles", new[] { upper }),
                ("where", "above"),
                ("reference", lower)
            );
            Assert.Contains("not among handles", aboveError);

            string underError = await bench.Fail(
                "set_draw_order",
                ("handles", new[] { lower }),
                ("where", "under"),
                ("reference", upper)
            );
            Assert.Contains("not among handles", underError);
        }
    }
}
