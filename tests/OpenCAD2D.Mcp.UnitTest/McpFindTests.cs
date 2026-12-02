using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// The query tools of an agent attached to an app ask the app to filter, count, group and page (<c>find</c>), so no entity of the
    /// drawing and no block crosses the pipe but the page: each tool gives what the same drawing gives as a file, an answer is as
    /// long for a drawing of 2 000 blocks as for one of 4 000, and an app of an older version is queried the way the earlier
    /// versions did, with the same result.
    /// </summary>
    public class McpFindTests
    {
        private static string Save(string folder, BigDrawingSpec spec, string name = "find.dxf")
        {
            string path = Path.Combine(folder, name);
            CadDocument.From(BigDrawing.Make(spec)).SaveAs(path);
            return path;
        }

        private static async Task<McpHarness> Attach(string folder) =>
            await McpHarness.StartAsync(new McpOptions { Attach = true, RemoteFolder = folder });

        private static async Task<string> FirstOf(McpHarness harness, string kind)
        {
            JsonNode found = await harness.CallAsync("query_entities", ("kinds", new[] { kind }), ("page_size", 1));
            return (string)found["entities"][0]["handle"];
        }

        /// <summary>The calls whose answers a file and an app give alike, for the small drawing: every tool the plan moves into the app.</summary>
        private static async Task<(string Tool, (string, object)[] Arguments)[]> Calls(McpHarness file)
        {
            JsonNode info = await file.CallAsync("info");
            double[] extents = info["extents"].AsArray().Select(n => (double)n).ToArray();
            double[] quarter =
            {
                extents[0],
                extents[1],
                (extents[0] + extents[2]) / 2.0,
                (extents[1] + extents[3]) / 2.0,
            };
            string line = await FirstOf(file, "LINE");
            string insert = await FirstOf(file, "INSERT");
            string text = await FirstOf(file, "TEXT");
            var none = new (string, object)[0];

            return new (string, (string, object)[])[]
            {
                ("count_entities", none),
                ("count_entities", new[] { ("group_by", (object)"layer") }),
                ("count_entities", new[] { ("group_by", (object)"block"), ("page_size", (object)7), ("page", 2) }),
                ("count_entities", new[] { ("group_by", (object)"color") }),
                (
                    "count_entities",
                    new[] { ("kinds", (object)new[] { "line", "CIRCLE" }), ("layers", new[] { "l001", "L002" }) }
                ),
                ("count_entities", new[] { ("box", (object)quarter), ("group_by", "kind") }),
                ("count_entities", new[] { ("layout", (object)"Sheet1") }),
                ("aggregate", new[] { ("measure", (object)"length") }),
                ("aggregate", new[] { ("measure", (object)"length"), ("group_by", "layer") }),
                ("aggregate", new[] { ("measure", (object)"area"), ("group_by", "kind") }),
                ("aggregate", new[] { ("measure", (object)"area"), ("group_by", "block"), ("box", quarter) }),
                ("query_entities", none),
                ("query_entities", new[] { ("page", (object)2), ("page_size", 30) }),
                ("query_entities", new[] { ("kinds", (object)new[] { "INSERT", "line" }), ("page_size", 6) }),
                ("query_entities", new[] { ("layers", (object)new[] { "L003" }) }),
                ("query_entities", new[] { ("box", (object)quarter), ("page_size", 40) }),
                ("query_entities", new[] { ("layout", (object)"Sheet1") }),
                ("get_texts", none),
                ("get_texts", new[] { ("contains", (object)"1"), ("page_size", 5) }),
                ("get_texts", new[] { ("styles", (object)new[] { "standard" }), ("layers", new[] { "L000", "L001" }) }),
                ("get_texts", new[] { ("box", (object)quarter) }),
                ("get_dimensions", none),
                ("get_dimensions", new[] { ("types", (object)new[] { "Rotated" }) }),
                ("get_dimensions", new[] { ("styles", (object)new[] { "Standard" }), ("box", quarter) }),
                ("select", new[] { ("mode", (object)"all") }),
                ("select", new[] { ("mode", (object)"all"), ("layout", "Sheet1") }),
                ("select", new[] { ("mode", (object)"all"), ("kinds", new[] { "TEXT" }), ("page_size", 3) }),
                (
                    "select",
                    new[]
                    {
                        ("mode", (object)"window"),
                        ("points", new[] { new[] { quarter[0], quarter[1] }, new[] { quarter[2], quarter[3] } }),
                    }
                ),
                (
                    "select",
                    new[]
                    {
                        ("mode", (object)"crossing"),
                        ("points", new[] { new[] { quarter[0], quarter[1] }, new[] { quarter[2], quarter[3] } }),
                        ("layers", new[] { "L001" }),
                    }
                ),
                ("select", new[] { ("mode", (object)"previous") }),
                ("select_similar", new[] { ("handle", (object)line) }),
                ("select_similar", new[] { ("handle", (object)line), ("match", new[] { "color", "linetype" }) }),
                (
                    "select_similar",
                    new[] { ("handle", (object)insert), ("match", new[] { "block" }), ("page_size", 4) }
                ),
                ("select_similar", new[] { ("handle", (object)text), ("match", new[] { "text_style" }) }),
                ("bounds", new[] { ("page", (object)2), ("page_size", 17) }),
                ("bounds", new[] { ("layout", (object)"Sheet1") }),
            };
        }

        private static async Task AssertEqualAnswers(McpHarness file, McpHarness attached)
        {
            foreach ((string tool, (string, object)[] arguments) in await Calls(file))
            {
                JsonNode fromFile = await file.CallAsync(tool, arguments);
                JsonNode fromApp = await attached.CallAsync(tool, arguments);

                Assert.True(
                    fromFile.ToJsonString() == fromApp.ToJsonString(),
                    tool
                        + " "
                        + string.Join(
                            ", ",
                            arguments.Select(a => a.Item1 + "=" + System.Text.Json.JsonSerializer.Serialize(a.Item2))
                        )
                        + " differs between a file and the app: "
                        + fromFile
                        + " against "
                        + fromApp
                );
            }

            JsonNode fileInfo = await file.CallAsync("info");
            JsonNode appInfo = await attached.CallAsync("info");

            foreach (string member in new[] { "units", "layouts", "layout", "extents", "counts", "entityCount" })
            {
                Assert.Equal(fileInfo[member]?.ToJsonString(), appInfo[member]?.ToJsonString());
            }

            JsonNode sheetFile = await file.CallAsync("info", ("layout", "Sheet1"));
            JsonNode sheetApp = await attached.CallAsync("info", ("layout", "Sheet1"));

            foreach (string member in new[] { "layout", "extents", "counts", "entityCount" })
            {
                Assert.Equal(sheetFile[member]?.ToJsonString(), sheetApp[member]?.ToJsonString());
            }
        }

        [Fact]
        public async Task Every_query_tool_gives_what_the_file_backend_gives_on_the_small_drawing_and_asks_the_app_to_find()
        {
            using TestApp app = TestApp.Start();
            string path = Save(TestFolder.Make("find-parity"), BigDrawingSpec.Small);
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy.Folder);
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = path });

            await AssertEqualAnswers(file, attached);

            Assert.True(proxy.Count("find") > 0);
            Assert.Equal(0, proxy.Count("query"));
            Assert.Equal(0, proxy.Count("database"));
        }

        [Fact]
        public async Task The_attributes_the_colours_and_the_blocks_of_a_sheet_are_found_as_the_file_finds_them()
        {
            using TestApp app = TestApp.Start();
            string path = QueryDrawings.Sheet(TestFolder.Make("find-sheet"));
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy.Folder);
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = path });
            string circle = await FirstOf(file, "CIRCLE");
            string insert = await FirstOf(file, "INSERT");
            string[] kinds = { "LWPOLYLINE", "LINE" };

            foreach (
                (string tool, (string, object)[] arguments) in new (string, (string, object)[])[]
                {
                    ("get_texts", new (string, object)[0]),
                    ("get_texts", new[] { ("contains", (object)"a-101") }),
                    ("get_texts", new[] { ("layers", (object)new[] { "Sheet" }), ("page_size", 1) }),
                    ("count_entities", new[] { ("group_by", (object)"color") }),
                    ("count_entities", new[] { ("group_by", (object)"block") }),
                    ("count_entities", new[] { ("colors", (object)new[] { 1, 3 }) }),
                    ("count_entities", new[] { ("linetypes", (object)new[] { "ByLayer" }), ("group_by", "layer") }),
                    ("aggregate", new[] { ("measure", (object)"length"), ("group_by", "kind"), ("kinds", kinds) }),
                    ("aggregate", new[] { ("measure", (object)"area"), ("group_by", "color") }),
                    ("query_entities", new[] { ("kinds", (object)new[] { "text", "mtext" }) }),
                    ("select", new[] { ("mode", (object)"all"), ("colors", new[] { 3 }) }),
                    ("select_similar", new[] { ("handle", (object)circle), ("match", new[] { "color" }) }),
                    ("select_similar", new[] { ("handle", (object)insert), ("match", new[] { "layer", "block" }) }),
                }
            )
            {
                JsonNode fromFile = await file.CallAsync(tool, arguments);
                JsonNode fromApp = await attached.CallAsync(tool, arguments);

                Assert.True(
                    fromFile.ToJsonString() == fromApp.ToJsonString(),
                    tool + " differs between a file and the app: " + fromFile + " against " + fromApp
                );
            }

            JsonNode words = await attached.CallAsync("get_texts", ("contains", "a-101"));

            Assert.Equal("ATTRIB", (string)words["texts"][0]["kind"]);
            Assert.Equal("NUMBER", (string)words["texts"][0]["tag"]);
            Assert.Equal(0, proxy.Count("query"));
        }

        [Fact]
        public async Task An_app_of_an_older_version_is_queried_the_old_way_and_gives_the_same_answers()
        {
            using TestApp app = TestApp.Start();
            string path = Save(TestFolder.Make("find-old"), BigDrawingSpec.Small);
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app, true);
            await using McpHarness attached = await Attach(proxy.Folder);
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = path });

            await AssertEqualAnswers(file, attached);

            Assert.Equal(0, proxy.Count("find"));
            Assert.True(proxy.Count("query") > 0);
        }

        [Fact]
        public async Task An_older_app_that_sends_every_bounds_row_has_its_page_cut_by_the_client()
        {
            using TestApp app = TestApp.Start();
            string path = Save(TestFolder.Make("find-old-bounds"), BigDrawingSpec.Small);
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app, false, true);
            await using McpHarness attached = await Attach(proxy.Folder);
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = path });

            foreach ((int page, int size) in new[] { (1, 5), (2, 17), (3, 40), (500, 50) })
            {
                JsonNode fromFile = await file.CallAsync("bounds", ("page", page), ("page_size", size));
                JsonNode fromApp = await attached.CallAsync("bounds", ("page", page), ("page_size", size));

                Assert.Equal(fromFile.ToJsonString(), fromApp.ToJsonString());
            }

            Assert.Equal(4, proxy.Count("bounds"));
        }

        [Fact]
        public async Task A_file_with_more_than_10000_layers_pages_its_groups_and_the_app_refuses_that_many()
        {
            BigDrawingSpec spec = BigDrawingSpec.Small;
            spec.ModelEntities = 10001;
            spec.Layers = 10001;
            string path = Save(TestFolder.Make("find-groups"), spec);
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = path });

            JsonNode second = await file.CallAsync(
                "count_entities",
                ("group_by", "layer"),
                ("page", 2),
                ("page_size", 500)
            );

            Assert.True((int)second["total"] > 10000);
            Assert.Equal(500, second["groups"].AsArray().Count);

            using TestApp app = TestApp.Start();
            await app.OpenAsync(path);
            await using McpHarness attached = await Attach(app.Folder);

            Assert.Contains("10 000 groups", await attached.FailAsync("count_entities", ("group_by", "layer")));
        }

        [Fact]
        public async Task An_older_app_that_cannot_send_a_layout_the_pipe_takes_is_told_to_update()
        {
            using TestApp app = TestApp.Start();
            string path = Save(TestFolder.Make("find-hint"), BigDrawingSpec.Small);
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app, true);
            await using McpHarness attached = await Attach(proxy.Folder);
            proxy.FailOp(
                "query",
                "OpenCAD2D could not do the request query: Exception of type 'System.OutOfMemoryException' was thrown."
            );

            string message = await attached.FailAsync("count_entities");

            Assert.Contains(McpSession.UpdateHint, message);
        }

        [Fact]
        public async Task The_answers_of_find_stay_small_and_do_not_grow_with_the_blocks_of_the_drawing()
        {
            BigDrawingSpec two = BigDrawingSpec.Medium;
            BigDrawingSpec four = BigDrawingSpec.Medium;
            four.Blocks = 2 * two.Blocks;
            int[][] sizes = new int[2][];

            for (int run = 0; run < 2; run++)
            {
                using TestApp app = TestApp.Start();
                string path = Save(TestFolder.Make("find-size" + run), run == 0 ? two : four);
                await app.OpenAsync(path);
                using AppProxy proxy = AppProxy.Start(app);
                await using McpHarness attached = await Attach(proxy.Folder);
                proxy.Reset();

                await attached.CallAsync("info");
                await attached.CallAsync("count_entities", ("group_by", "block"));
                await attached.CallAsync("query_entities", ("kinds", new[] { "INSERT" }), ("page_size", 5));
                await attached.CallAsync("get_texts", ("page_size", 5));
                await attached.CallAsync("get_dimensions", ("page_size", 5));
                await attached.CallAsync("select", ("mode", "all"), ("page_size", 5));

                Assert.Equal(0, proxy.Count("query"));
                Assert.Equal(0, proxy.Count("database"));
                Assert.Equal(0, proxy.Count("get"));
                sizes[run] = proxy.Bytes("find");
                Assert.True(sizes[run].Length >= 6, "The tools asked find " + sizes[run].Length + " times.");
                Assert.All(sizes[run], bytes =>
                    Assert.True(bytes < 64 * 1024, "A find answer is " + bytes + " bytes.")
                );
            }

            Assert.Equal(sizes[0].Length, sizes[1].Length);

            for (int i = 0; i < sizes[0].Length; i++)
            {
                // Within 1 %, or 16 bytes for the short ones: a handle with one more digit is a byte in each place it is written.
                Assert.True(
                    Math.Abs(sizes[0][i] - sizes[1][i]) <= Math.Max(sizes[0][i] / 100.0, 16),
                    "The answer "
                        + i
                        + " is "
                        + sizes[0][i]
                        + " bytes with 2 000 blocks and "
                        + sizes[1][i]
                        + " with 4 000."
                );
            }
        }

        [Fact]
        public async Task Bounds_asks_the_app_for_the_page_alone()
        {
            using TestApp app = TestApp.Start();
            string path = Save(TestFolder.Make("find-bounds"), BigDrawingSpec.Medium);
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy.Folder);
            proxy.Reset();

            JsonNode page = await attached.CallAsync("bounds", ("page", 3), ("page_size", 5));

            Assert.Equal(5, page["rows"].AsArray().Count);
            Assert.True((int)page["total"] > 2000);
            Assert.All(proxy.Bytes("bounds"), bytes =>
                Assert.True(bytes < 4096, "The bounds answer is " + bytes + " bytes.")
            );
        }
    }
}
