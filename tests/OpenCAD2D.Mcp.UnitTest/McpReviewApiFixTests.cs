using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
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
        public async Task Set_properties_with_blank_or_unknown_linetype_and_transparency_refuses_with_core_message(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            string line = await bench.Add(
                "add_line",
                ("start", new[] { 0.0, 0.0 }),
                ("end", new[] { 10.0, 0.0 }),
                ("linetype", "ByBlock")
            );

            string blankError = await bench.Fail(
                "set_properties",
                ("handles", new[] { line }),
                ("linetype", "   "),
                ("transparency", 50)
            );
            Assert.Contains("no linetype \"\"", blankError);

            string unknownError = await bench.Fail(
                "set_properties",
                ("handles", new[] { line }),
                ("linetype", "NOPE"),
                ("transparency", 50)
            );
            Assert.Contains("no linetype \"NOPE\"", unknownError);

            JsonNode entity = await bench.Call("get_entity", ("handle", line));
            Assert.Equal("ByBlock", (string)entity["linetype"]);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Set_properties_on_r12_dxf_accepts_ByLayer_and_ByBlock_and_refuses_blank_and_unknown_linetype(
            string mode
        )
        {
            string folder = TestFolder.Make("r12-linetype-" + mode);
            string path = Path.Combine(folder, "r12.dxf");
            File.WriteAllText(
                path,
                string.Join(
                    "\n",
                    "0",
                    "SECTION",
                    "2",
                    "HEADER",
                    "9",
                    "$ACADVER",
                    "1",
                    "AC1009",
                    "0",
                    "ENDSEC",
                    "0",
                    "SECTION",
                    "2",
                    "TABLES",
                    "0",
                    "TABLE",
                    "2",
                    "LTYPE",
                    "70",
                    "1",
                    "0",
                    "LTYPE",
                    "2",
                    "CONTINUOUS",
                    "70",
                    "0",
                    "3",
                    "Solid line",
                    "72",
                    "65",
                    "73",
                    "0",
                    "40",
                    "0.0",
                    "0",
                    "ENDTAB",
                    "0",
                    "TABLE",
                    "2",
                    "LAYER",
                    "70",
                    "1",
                    "0",
                    "LAYER",
                    "2",
                    "0",
                    "70",
                    "0",
                    "62",
                    "7",
                    "6",
                    "CONTINUOUS",
                    "0",
                    "ENDTAB",
                    "0",
                    "ENDSEC",
                    "0",
                    "SECTION",
                    "2",
                    "ENTITIES",
                    "0",
                    "LINE",
                    "8",
                    "0",
                    "10",
                    "0",
                    "20",
                    "0",
                    "30",
                    "0",
                    "11",
                    "10",
                    "21",
                    "0",
                    "31",
                    "0",
                    "0",
                    "ENDSEC",
                    "0",
                    "EOF",
                    ""
                ),
                new UTF8Encoding(false)
            );

            using TestApp app = mode == "app" ? TestApp.Start() : null;
            await using McpHarness harness = await McpHarness.StartAsync(
                mode == "app" ? new McpOptions { Attach = true, RemoteFolder = app.Folder } : new McpOptions()
            );
            await harness.CallAsync("open_drawing", ("path", path), ("discard", true));

            string line = (string)(await harness.CallAsync("query_entities"))["entities"][0]["handle"];

            await harness.CallAsync("set_properties", ("handles", new[] { line }), ("linetype", "ByBlock"));
            Assert.Equal("ByBlock", (string)(await harness.CallAsync("get_entity", ("handle", line)))["linetype"]);

            await harness.CallAsync("set_properties", ("handles", new[] { line }), ("linetype", "ByLayer"));
            Assert.Equal("ByLayer", (string)(await harness.CallAsync("get_entity", ("handle", line)))["linetype"]);

            string blankError = await harness.FailAsync(
                "set_properties",
                ("handles", new[] { line }),
                ("linetype", "   ")
            );
            Assert.Contains("no linetype \"\"", blankError);

            string unknownError = await harness.FailAsync(
                "set_properties",
                ("handles", new[] { line }),
                ("linetype", "NOPE")
            );
            Assert.Contains("no linetype \"NOPE\"", unknownError);
            Assert.Equal("ByLayer", (string)(await harness.CallAsync("get_entity", ("handle", line)))["linetype"]);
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
