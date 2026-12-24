using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// The block properties table through <c>define_dynamic_block</c>, <c>edit_dynamic_block</c>, <c>get_block</c> and
    /// <c>test_block</c>, on DOOR of <see cref="PlainBlockDrawings"/> (900 by 50).
    /// </summary>
    public class McpBlockTableTests
    {
        private const string Width = "[{'kind': 'linear', 'label': 'Width', 'from': [0, 0], 'to': [900, 0]}]";

        private const string Stretch =
            "[{'kind': 'stretch', 'parameter': 'Width', 'entities': [0, 1, 2], 'frame': [850, -10, 950, 60]}]";

        private const string Table = "{'columns': ['Width'], 'rows': [[900], [1100]], 'location': [450, 100]}";

        private static JsonNode Node(string text) => JsonNode.Parse(PlainBlockDrawings.Json(text));

        private static async Task<(McpHarness, string)> Start()
        {
            DxfDatabase database = PlainBlockDrawings.Door(out string insert);
            string path = System.IO.Path.Combine(TestFolder.Make("blocktable"), "plain.dxf");
            CadDocument.From(database, "plain.dxf").SaveAs(path);
            return (await McpHarness.StartAsync(new McpOptions { File = path }), insert);
        }

        private static Task<JsonNode> Define(McpHarness harness, string table, bool replace = false) =>
            harness.CallAsync(
                "define_dynamic_block",
                ("block", "DOOR"),
                ("parameters", Node(Width)),
                ("actions", Node(Stretch)),
                ("table", Node(table)),
                ("replace", replace)
            );

        private static Task<JsonNode> Edit(McpHarness harness, string changes) =>
            harness.CallAsync("edit_dynamic_block", ("block", "DOOR"), ("changes", Node(changes)));

        private static async Task<JsonNode> Read(McpHarness harness) =>
            (await harness.CallAsync("get_block", ("name", "DOOR")))["dynamic"]["table"];

        private static async Task<double> Right(McpHarness harness, string insert) =>
            (double)(await harness.CallAsync("bounds", ("handles", new[] { insert })))["rows"][0]["box"][2];

        [Fact]
        public async Task A_table_is_defined_read_and_its_rows_set_the_block()
        {
            (McpHarness harness, string insert) = await Start();
            await using McpHarness owned = harness;
            await Define(harness, Table);

            JsonNode table = await Read(harness);
            Assert.Equal("Block Table1", (string)table["name"]);
            Assert.Equal("[\"Width\"]", table["columns"].ToJsonString());
            Assert.Equal("[[900],[1100]]", table["rows"].ToJsonString());
            Assert.Equal("[450,100]", table["location"].ToJsonString());

            await harness.CallAsync(
                "set_dynamic_property",
                ("handles", new[] { insert }),
                ("name", "Block Table1"),
                ("value", "1")
            );
            Assert.Equal(1100.0, await Right(harness, insert), 6);

            JsonNode trial = await harness.CallAsync(
                "test_block",
                ("block", "DOOR"),
                ("values", Node("[{'Block Table1': 0}, {'Block Table1': 1}]"))
            );
            Assert.Contains("1100", trial.ToJsonString());
        }

        [Fact]
        public async Task The_table_get_block_gives_is_taken_back_as_it_stands()
        {
            (McpHarness harness, string _) = await Start();
            await using McpHarness owned = harness;
            await Define(harness, "{'columns': ['Width'], 'rows': [[900], [933.33333333]], 'mustMatch': true}");
            string before = (await Read(harness)).ToJsonString();

            await Edit(harness, "[{'op': 'change', 'table': " + before.Replace('"', '\'') + "}]");
            Assert.Equal(before, (await Read(harness)).ToJsonString());

            await Define(harness, before.Replace('"', '\''), replace: true);
            Assert.Equal(before, (await Read(harness)).ToJsonString());
        }

        [Fact]
        public async Task A_table_is_removed_and_added_again()
        {
            (McpHarness harness, string _) = await Start();
            await using McpHarness owned = harness;
            await Define(harness, Table);

            await Edit(harness, "[{'op': 'remove', 'name': 'Block Table1'}]");
            Assert.Null(await Read(harness));

            await Edit(harness, "[{'op': 'add', 'table': {'columns': ['Width'], 'rows': [[900], [700]]}}]");
            Assert.Equal("[[900],[700]]", (await Read(harness))["rows"].ToJsonString());
        }

        [Theory]
        [InlineData(
            "{'columns': ['Width'], 'rows': [[900], ['wide']]}",
            "Row 2, Width: a cell value is blank or invalid."
        )]
        [InlineData("{'columns': ['Width'], 'rows': [[900], ['d1*2']]}", "Row 2, Width: an expression is not taken")]
        [InlineData("{'columns': ['Width'], 'rows': [[900], [900]]}", "duplicate rows")]
        [InlineData("{'columns': ['Height'], 'rows': [[900]]}", "Height")]
        [InlineData("{'columns': ['Width'], 'rows': [[900, 2]]}", "Row 1 has 2 cells for 1 columns")]
        public async Task A_fault_names_the_row_and_the_column_and_changes_nothing(string table, string said)
        {
            (McpHarness harness, string _) = await Start();
            await using McpHarness owned = harness;

            string refused = await harness.FailAsync(
                "define_dynamic_block",
                ("block", "DOOR"),
                ("parameters", Node(Width)),
                ("actions", Node(Stretch)),
                ("table", Node(table))
            );
            Assert.Contains(said, refused);
            Assert.Null((await harness.CallAsync("get_block", ("name", "DOOR")))["dynamic"]);
        }
    }
}
