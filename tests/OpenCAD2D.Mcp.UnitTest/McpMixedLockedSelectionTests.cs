using System;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>A tool that changes several objects of which one is on a locked layer refuses all of them, as AutoCAD's API refuses an object on a locked layer.</summary>
    public class McpMixedLockedSelectionTests
    {
        [Fact]
        public async Task SetProperties_OfALockedAndAnOpenLine_IsRefusedWhole_NothingChanges()
        {
            using TestApp app = TestApp.Start();
            await app.OpenAsync(Drawings.Plate(TestFolder.Make("mixed-locked")));
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );
            await harness.CallAsync("add_layer", ("name", "Walls"));
            string open = (string)
                (await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 50.0, 0.0 })))[
                    "handle"
                ];
            string locked = (string)
                (
                    await harness.CallAsync(
                        "add_line",
                        ("start", new[] { 0.0, 10.0 }),
                        ("end", new[] { 50.0, 10.0 }),
                        ("layer", "Walls")
                    )
                )["handle"];
            await harness.CallAsync("set_layer", ("name", "Walls"), ("locked", true));

            string error = await harness.FailAsync("set_properties", ("handles", new[] { open, locked }), ("color", 1));

            Assert.Contains("locked", error, StringComparison.OrdinalIgnoreCase);
            JsonNode after = await harness.CallAsync("get_entity", ("handle", open));
            Assert.Equal("BYLAYER", (string)after["color"]);
        }
    }
}
