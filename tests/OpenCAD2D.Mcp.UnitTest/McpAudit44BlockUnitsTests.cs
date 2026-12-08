using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>Round 2 regression tests for audit 44 (b44a) findings F2 and F3 in MCP block tools.</summary>
    public sealed class McpAudit44BlockUnitsTests
    {
        [Fact]
        public async Task Round2_F2_InsertBlockWithAttributes_DescriptionNotesDefaultUnitsNotApplied()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions());
            var tools = await harness.Client.ListToolsAsync();
            var tool = tools.Single(t => t.Name == "insert_block_with_attributes");

            Assert.Contains("INSUNITSDEFSOURCE", tool.Description);
            Assert.Contains("INSUNITSDEFTARGET", tool.Description);
        }

        [Fact]
        public async Task Round2_F3_DefineBlock_InheritsDrawingInsunits()
        {
            await using Bench bench = await Bench.Start("file");

            // Metric drawing (INSUNITS = 4): define_block sets Units = Millimeters so -INSERT scales 1x.
            string line1 = await bench.Add("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 10.0, 0.0 }));
            await bench.Call(
                "define_block",
                ("name", "MCP_MM"),
                ("base_point", new[] { 0.0, 0.0 }),
                ("handles", new[] { line1 }),
                ("source", "delete")
            );
            JsonNode mmBlock = await bench.Call("get_block", ("name", "MCP_MM"));
            Assert.Equal("Millimeters", (string)mmBlock["units"]);

            // Unitless drawing (INSUNITS = 0): define_block keeps Units = Undefined (Row 4).
            await bench.Call("set_variable", ("name", "INSUNITS"), ("value", 0));
            string line2 = await bench.Add("add_line", ("start", new[] { 0.0, 5.0 }), ("end", new[] { 10.0, 5.0 }));
            await bench.Call(
                "define_block",
                ("name", "MCP_UL"),
                ("base_point", new[] { 0.0, 5.0 }),
                ("handles", new[] { line2 }),
                ("source", "delete")
            );
            JsonNode ulBlock = await bench.Call("get_block", ("name", "MCP_UL"));
            Assert.Equal("Undefined", (string)ulBlock["units"]);
        }
    }
}
