using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>What a review tried of layout_wizard: a read-only server, a dry run, wrong values and a relative path.</summary>
    public class McpLayoutWizardReviewTests
    {
        [Fact]
        public async Task A_read_only_server_refuses_it()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { ReadOnly = true });
            Assert.Contains("--read-only", await harness.FailAsync("layout_wizard", ("name", "Plan")));
        }

        [Theory]
        [InlineData("file")]
        [InlineData("app")]
        public async Task A_dry_run_of_a_plan_leaves_no_layout(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            int before = McpLayoutTests.Snapshot(bench).Spaces.Count;

            var steps = System.Text.Json.Nodes.JsonNode.Parse(
                "[{\"tool\":\"layout_wizard\",\"arguments\":{\"name\":\"Plan\"}}]"
            );
            var dry = await bench.Call("run_plan", ("steps", steps), ("dry_run", true));

            Assert.True((bool)dry["ok"], dry.ToJsonString());
            Assert.Equal(before, McpLayoutTests.Snapshot(bench).Spaces.Count);
        }

        [Theory]
        [InlineData("file")]
        [InlineData("app")]
        public async Task A_relative_title_block_is_refused_and_wrong_values_leave_nothing(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            int before = McpLayoutTests.Snapshot(bench).Spaces.Count;

            Assert.Contains(
                "full path",
                await bench.Fail("layout_wizard", ("name", "Plan"), ("title_block", "border.dwg"))
            );
            await bench.Fail("layout_wizard", ("name", "a*b"));
            await bench.Fail("layout_wizard", ("name", "Plan"), ("viewports", "two"));
            await bench.Fail("layout_wizard", ("name", "Plan"), ("scale", "big"));
            await bench.Fail("layout_wizard", ("name", "Plan"), ("viewports", "array"), ("rows", 0));
            await bench.Fail("layout_wizard", ("name", "Plan"), ("paper", "A99"));
            await bench.Fail(
                "layout_wizard",
                ("name", "Plan"),
                ("title_block", Path.Combine(Path.GetTempPath(), "gk", "no-such-title.dwg"))
            );
            Assert.Equal(before, McpLayoutTests.Snapshot(bench).Spaces.Count);
        }
    }
}
