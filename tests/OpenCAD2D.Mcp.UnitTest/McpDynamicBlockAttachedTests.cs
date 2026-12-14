using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// What the tools say of dynamic blocks in a drawing in an app (attached) as of the same drawing as a file: the <c>dynamic</c>
    /// section of <c>get_block</c>, the block references placed and changed through the app, and the values kept when the app saves.
    /// </summary>
    public class McpDynamicBlockAttachedTests
    {
        private const double Tol = 0.01;

        private static string Save(DxfDatabase database)
        {
            string path = Path.Combine(TestFolder.Make("dynatt"), "dyn.dxf");
            CadDocument.From(database, "dyn.dxf").SaveAs(path);
            return path;
        }

        private static JsonNode Property(JsonNode answer, string name) =>
            answer["properties"].AsArray().Single(p => (string)p["name"] == name);

        private static async Task<double> Width(McpHarness harness, string insert) =>
            (double)Property(await harness.CallAsync("get_dynamic_properties", ("handle", insert)), "Width")["value"];

        private static async Task<string> SectionOf(McpHarness harness, string block)
        {
            JsonNode dynamic = (await harness.CallAsync("get_block", ("name", block)))["dynamic"];
            Assert.NotNull(dynamic);
            return dynamic.ToJsonString();
        }

        [Theory]
        [InlineData("DOOR")]
        [InlineData("SIGN")]
        [InlineData("NEEDLE")]
        [InlineData("PANEL")]
        public async Task get_block_in_an_app_gives_the_same_dynamic_section_as_on_the_file(string block)
        {
            DxfDatabase database =
                block == "DOOR" ? DynamicBlockDrawings.Door(out _)
                : block == "SIGN" ? DynamicBlockDrawings.Sign(out _)
                : block == "NEEDLE" ? DynamicBlockDrawings.Needle(out _)
                : DynamicBlockDrawings.Panel(out _);
            string path = Save(database);
            string expected;

            await using (McpHarness file = await McpHarness.StartAsync(new McpOptions { File = path }))
            {
                expected = await SectionOf(file, block);
            }

            using TestApp app = TestApp.Start();
            await app.OpenAsync(path);
            await using McpHarness attached = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );

            Assert.Equal(expected, await SectionOf(attached, block));
        }

        [Fact]
        public async Task get_block_in_an_app_gives_the_dynamic_section_with_the_first_page_only()
        {
            string path = Save(DynamicBlockDrawings.Door(out _));
            string expected;

            await using (McpHarness file = await McpHarness.StartAsync(new McpOptions { File = path }))
            {
                expected = await SectionOf(file, "DOOR");
            }

            using TestApp app = TestApp.Start();
            await app.OpenAsync(path);
            await using McpHarness attached = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );

            foreach (int page in new[] { 1, 2 })
            {
                JsonNode answer = await attached.CallAsync(
                    "get_block",
                    ("name", "DOOR"),
                    ("page", page),
                    ("page_size", 2)
                );
                Assert.Equal(2, answer["entities"].AsArray().Count);

                // The section comes with the first page only (a later page would carry the whole block again).
                if (page == 1)
                {
                    Assert.Equal(expected, answer["dynamic"].ToJsonString());
                }
                else
                {
                    Assert.Null(answer["dynamic"]);
                }
            }
        }

        [Fact]
        public async Task get_block_in_an_app_of_a_plain_block_has_no_dynamic_section()
        {
            DxfDatabase database = PlainBlockDrawings.Door(out _);
            string path = Save(database);
            using TestApp app = TestApp.Start();
            await app.OpenAsync(path);
            await using McpHarness attached = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );

            Assert.Null((await attached.CallAsync("get_block", ("name", "DOOR")))["dynamic"]);
        }

        [Fact]
        public async Task define_dynamic_block_in_an_app_answers_with_the_block_as_get_block_gives_it()
        {
            DxfDatabase database = PlainBlockDrawings.Door(out _);
            string path = Save(database);
            using TestApp app = TestApp.Start();
            await app.OpenAsync(path);
            await using McpHarness attached = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );
            JsonNode spec = JsonNode.Parse(PlainBlockDrawings.Json(PlainBlockDrawings.DoorSpec));

            JsonNode made = await attached.CallAsync(
                "define_dynamic_block",
                ("block", "DOOR"),
                ("parameters", spec["parameters"].DeepClone()),
                ("actions", spec["actions"].DeepClone()),
                ("replace", false)
            );

            Assert.Equal((await SectionOf(attached, "DOOR")), made["dynamic"].ToJsonString());
            Assert.Equal("Linear parameter", (string)made["dynamic"]["parameters"][0]["kind"]);
        }

        [Fact]
        public async Task get_dynamic_properties_in_an_app_answers_the_handle_of_the_drawing_not_of_the_read_copy()
        {
            string path = Save(DynamicBlockDrawings.Door(out string insert));
            using TestApp app = TestApp.Start();
            await app.OpenAsync(path);
            await using McpHarness attached = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );
            string other = (string)
                (
                    await attached.CallAsync(
                        "insert_block_with_attributes",
                        ("name", "DOOR"),
                        ("at", new[] { 3000.0, 0.0 })
                    )
                )["handle"];

            foreach (string handle in new[] { insert, other })
            {
                JsonNode answer = await attached.CallAsync("get_dynamic_properties", ("handle", handle));
                Assert.Equal(handle, (string)answer["handle"], ignoreCase: true);
            }
        }

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public async Task A_value_set_in_an_app_is_kept_when_the_app_saves_and_the_file_is_opened_again(
            string extension
        )
        {
            DxfDatabase database = DynamicBlockDrawings.Door(out string insert);
            string path = Save(database);
            string copy = Path.Combine(TestFolder.Make("dynattsave"), "after" + extension);
            using TestApp app = TestApp.Start();
            await app.OpenAsync(path);

            await using (
                McpHarness attached = await McpHarness.StartAsync(
                    new McpOptions { Attach = true, RemoteFolder = app.Folder }
                )
            )
            {
                string other = (string)
                    (
                        await attached.CallAsync(
                            "insert_block_with_attributes",
                            ("name", "DOOR"),
                            ("at", new[] { 3000.0, 0.0 })
                        )
                    )["handle"];
                await attached.CallAsync(
                    "set_dynamic_property",
                    ("handles", new[] { insert }),
                    ("name", "Width"),
                    ("value", "1130")
                );
                await attached.CallAsync(
                    "set_dynamic_property",
                    ("handles", new[] { other }),
                    ("name", "Width"),
                    ("value", "700")
                );
                await attached.CallAsync("add_layer", ("name", "Marked"));
                await attached.CallAsync("set_properties", ("handles", new[] { insert }), ("layer", "Marked"));
                Assert.InRange(Math.Abs(await Width(attached, insert) - 1100), 0, Tol);
                Assert.InRange(Math.Abs(await Width(attached, other) - 700), 0, Tol);
                await attached.CallAsync("save_as", ("path", copy));
            }

            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = copy });
            Assert.InRange(Math.Abs(await Width(harness, insert) - 1100), 0, Tol);
            JsonNode properties = await harness.CallAsync("get_dynamic_properties", ("handle", insert));
            Assert.Equal("DOOR", (string)properties["block"]);
            Assert.Equal(
                "Linear parameter",
                (string)(await harness.CallAsync("get_block", ("name", "DOOR")))["dynamic"]["parameters"][0]["kind"]
            );
            string second = (string)
                (await harness.CallAsync("query_entities", ("kinds", new[] { "INSERT" })))["entities"]
                    .AsArray()
                    .Select(e => (string)e["handle"])
                    .Single(h => h != insert);
            Assert.InRange(Math.Abs(await Width(harness, second) - 700), 0, Tol);
        }
    }
}
