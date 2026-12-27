using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>create_layout and layout_wizard with no paper in an imperial drawing: ANSI A in inches.</summary>
    public class McpImperialSheetTests
    {
        private static CadPlotSettings Sheet(Bench bench, string layout)
        {
            CadDocument snapshot = McpLayoutTests.Snapshot(bench);
            return CadPlotSettings.Read(snapshot, snapshot.Spaces.Single(s => s.Name == layout));
        }

        private static async Task<Bench> Imperial(string mode)
        {
            Bench bench = await Bench.Start(mode);
            await bench.Call("set_variable", ("name", "MEASUREMENT"), ("value", 0));
            return bench;
        }

        [Theory]
        [InlineData("file", "create_layout")]
        [InlineData("app", "create_layout")]
        [InlineData("file", "layout_wizard")]
        [InlineData("app", "layout_wizard")]
        public async Task With_no_paper_the_sheet_is_ansi_a_in_inches(string mode, string tool)
        {
            await using Bench bench = await Imperial(mode);

            JsonNode made = await bench.Call(tool, ("name", "Sheet1"));

            CadPlotSettings sheet = Sheet(bench, "Sheet1");
            Assert.Equal(279.4, sheet.Paper.Width, 3);
            Assert.Equal(25.4, sheet.PaperUnits, 6);
            Assert.Equal("ANSI A", (string)made["paper"]);
        }

        [Theory]
        [InlineData("file")]
        [InlineData("app")]
        public async Task A_paper_given_is_taken_as_it_is(string mode)
        {
            await using Bench bench = await Imperial(mode);

            await bench.Call("create_layout", ("name", "Sheet1"), ("paper", "ISO A3"));

            Assert.Equal(420.0, Sheet(bench, "Sheet1").Paper.Width, 3);
        }
    }
}
