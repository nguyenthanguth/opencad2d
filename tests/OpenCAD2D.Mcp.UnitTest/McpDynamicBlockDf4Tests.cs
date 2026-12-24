using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using ModelContextProtocol.Protocol;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>The MCP tools on a block properties table to match that holds a Width twice.</summary>
    public sealed class McpDynamicBlockDf4Tests
    {
        [Fact]
        public async Task test_block_lists_what_a_table_holds_and_a_held_property_is_refused_with_the_reason()
        {
            string folder = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "df4a-" + System.Guid.NewGuid().ToString("N")
            );
            System.IO.Directory.CreateDirectory(folder);
            string path = System.IO.Path.Combine(folder, "plate.dxf");

            try
            {
                OpenCAD2D.UnitTest.PlateTableDrawing.Plate(out string insert).Save(path);
                await using McpHarness h = await McpHarness.StartAsync(new McpOptions { File = path });

                CallToolResult result = await h.CallRawAsync(
                    "test_block",
                    ("block", "PLATE"),
                    ("values", new[] { new JsonObject { ["Block Table1"] = 1 } })
                );

                Assert.NotEqual(true, result.IsError);
                JsonNode trial = JsonNode
                    .Parse(result.Content.OfType<TextContentBlock>().Single().Text)["trials"]
                    .AsArray()
                    .Single();
                Assert.Equal(200.0, (double)trial["values"]["Width"]);
                Assert.Equal(80.0, (double)trial["values"]["Height"]);

                Assert.Contains(
                    "Set Block Table1 to a row.",
                    await h.FailAsync(
                        "set_dynamic_property",
                        ("handles", new[] { insert }),
                        ("name", "Width"),
                        ("value", "200")
                    )
                );
            }
            finally
            {
                System.IO.Directory.Delete(folder, true);
            }
        }

        [Fact]
        public async Task set_dynamic_property_takes_a_name_as_it_is_listed_with_the_space_at_its_end()
        {
            string folder = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "slat-" + System.Guid.NewGuid().ToString("N")
            );
            System.IO.Directory.CreateDirectory(folder);
            string path = System.IO.Path.Combine(folder, "slat.dxf");

            try
            {
                OpenCAD2D.UnitTest.SpacedPropertyDrawing.Slat(true, out string insert).Save(path);
                await using McpHarness h = await McpHarness.StartAsync(new McpOptions { File = path });

                await h.CallAsync(
                    "set_dynamic_property",
                    ("handles", new[] { insert }),
                    ("name", "Width "),
                    ("value", "150")
                );

                string listed = (await h.CallAsync("get_dynamic_properties", ("handle", insert))).ToJsonString();
                JsonNode[] properties = JsonNode.Parse(listed)["properties"].AsArray().ToArray();
                Assert.Equal(150.0, (double)properties.Single(p => (string)p["name"] == "Width ")["value"]);
                Assert.Equal(50.0, (double)properties.Single(p => (string)p["name"] == "Width")["value"]);
            }
            finally
            {
                System.IO.Directory.Delete(folder, true);
            }
        }
    }
}
