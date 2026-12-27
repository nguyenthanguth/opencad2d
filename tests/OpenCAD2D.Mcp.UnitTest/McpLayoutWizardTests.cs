using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>layout_wizard: the layout the app's Create Layout wizard makes, in a drawing file and in a drawing of an app, in one undo step.</summary>
    public class McpLayoutWizardTests
    {
        public static IEnumerable<object[]> Modes => new[] { new object[] { "file" }, new object[] { "app" } };

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task An_array_of_four_is_made_and_one_undo_takes_the_layout_back(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            await bench.Add("add_rectangle", ("corner1", new[] { 0.0, 0.0 }), ("corner2", new[] { 1000.0, 600.0 }));

            await bench.Call("layout_wizard", ("name", "Plan"), ("viewports", "array"), ("scale", "1:50"));

            Assert.Equal(
                4,
                McpLayoutTests
                    .Snapshot(bench)
                    .Spaces.Single(s => s.Name == "Plan")
                    .Block.OfType<DxfViewport>()
                    .Count(v => !v.IsErased && v.Number != 1)
            );
            await bench.Call("undo");
            Assert.DoesNotContain(McpLayoutTests.Snapshot(bench).Spaces, s => s.Name == "Plan");
        }
    }
}
