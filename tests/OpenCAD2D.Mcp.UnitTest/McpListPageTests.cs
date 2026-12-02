using System;
using System.Collections.Generic;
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
    /// list_blocks and list_layers answer a page at a time with the total, take a wildcard on the name and a sort, and give the
    /// same rows from a drawing file and from an app. The drawing has 40 670 blocks, as the maintainer's real one does, and 367
    /// layers.
    /// </summary>
    public class McpListPageTests : IClassFixture<McpListPageTests.BigLists>
    {
        /// <summary>The blocks of the drawing; the real drawing the plan measures has 40 670.</summary>
        private const int BlockCount = 40670;

        /// <summary>The layers of the drawing, as many as the real one.</summary>
        private const int LayerCount = 367;

        private readonly BigLists _lists;

        public McpListPageTests(BigLists lists)
        {
            _lists = lists;
        }

        /// <summary>
        /// A drawing saved once for all the tests: block <c>i</c> is named <c>1F-WALL-00000</c>, <c>2F-DOOR-00001</c>,
        /// <c>3F-STAIR-00002</c>, <c>B1-PIPE-00003</c> in turn (the number is the index) and holds <c>i % 7</c> lines, so seven
        /// counts are shared by thousands of blocks; layer <c>j</c> is named <c>Wall-000</c> and on, with every third one in
        /// capitals so that sorting without regard to case differs from sorting by ordinal order.
        /// </summary>
        public sealed class BigLists
        {
            public BigLists()
            {
                string folder = TestFolder.Make("list-pages");
                var db = new DxfDatabase("AC1027");
                var names = new List<string>();

                for (int i = 0; i < BlockCount; i++)
                {
                    string name = BlockName(i);
                    names.Add(name);
                    var block = new DxfBlockTableRecord { Name = name };
                    db.BlockTable.Add(block);

                    for (int e = 0; e < i % 7; e++)
                    {
                        block.AppendEntity(new DxfLine(new GeoPoint3(e, 0, 0), new GeoPoint3(e + 1, 1, 0)));
                    }
                }

                for (int j = 0; j < LayerCount; j++)
                {
                    db.LayerTable.Add(new DxfLayerTableRecord { Name = LayerName(j), ColorIndex = 1 + j % 7 });
                }

                Path = System.IO.Path.Combine(folder, "lists.dxf");
                CadDocument.From(db).SaveAs(Path);
                BlockNames = names;
            }

            /// <summary>Gets the path of the drawing.</summary>
            public string Path { get; }

            /// <summary>Gets the names of the blocks, in the order they were made.</summary>
            public IReadOnlyList<string> BlockNames { get; }
        }

        private static readonly string[] Floors = { "1F-WALL-", "2F-DOOR-", "3F-STAIR-", "B1-PIPE-" };

        private static string BlockName(int i) =>
            Floors[i % 4] + i.ToString("D5", System.Globalization.CultureInfo.InvariantCulture);

        private static string LayerName(int j)
        {
            string name = "Wall-" + j.ToString("D3", System.Globalization.CultureInfo.InvariantCulture);
            return j % 3 == 0 ? name.ToUpperInvariant() : name;
        }

        private static string[] Names(JsonNode page, string list) =>
            page[list].AsArray().Select(r => (string)r["name"]).ToArray();

        private static IEnumerable<string> ByName(IEnumerable<string> names) =>
            names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ThenBy(n => n, StringComparer.Ordinal);

        private async Task<(TestApp App, AppProxy Proxy, McpHarness Attached, McpHarness File)> Start()
        {
            TestApp app = TestApp.Start();
            await app.OpenAsync(_lists.Path);
            AppProxy proxy = AppProxy.Start(app);
            McpHarness attached = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = proxy.Folder }
            );
            McpHarness file = await McpHarness.StartAsync(new McpOptions { File = _lists.Path });
            return (app, proxy, attached, file);
        }

        [Fact]
        public async Task A_page_of_blocks_comes_with_the_total_and_the_numbers_of_the_page()
        {
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = _lists.Path });
            string[] byName = ByName(_lists.BlockNames).ToArray();

            JsonNode first = await file.CallAsync("list_blocks", ("page", 1), ("page_size", 50));
            JsonNode last = await file.CallAsync("list_blocks", ("page", 814), ("page_size", 50));
            JsonNode past = await file.CallAsync("list_blocks", ("page", 815), ("page_size", 50));

            Assert.Equal(BlockCount, (int)first["total"]);
            Assert.Equal(1, (int)first["page"]);
            Assert.Equal(50, (int)first["pageSize"]);
            Assert.Equal(814, (int)first["pages"]);
            Assert.Equal(byName.Take(50).ToArray(), Names(first, "blocks"));
            Assert.Equal(byName.Skip(813 * 50).ToArray(), Names(last, "blocks"));
            Assert.Equal(20, last["blocks"].AsArray().Count);
            Assert.Empty(past["blocks"].AsArray());
            Assert.Equal(BlockCount, (int)past["total"]);
        }

        [Fact]
        public async Task All_the_blocks_walked_page_by_page_are_each_listed_once_with_their_count()
        {
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = _lists.Path });
            var seen = new List<string>();

            for (int page = 1; page <= 82; page++)
            {
                JsonNode rows = await file.CallAsync("list_blocks", ("page", page), ("page_size", 500));

                foreach (JsonNode row in rows["blocks"].AsArray())
                {
                    string name = (string)row["name"];
                    seen.Add(name);
                    Assert.Equal(int.Parse(name.Substring(name.Length - 5)) % 7, (int)row["entities"]);
                }
            }

            Assert.Equal(ByName(_lists.BlockNames).ToArray(), seen.ToArray());
        }

        [Fact]
        public async Task A_filter_keeps_the_blocks_whose_name_the_wildcard_matches_either_case()
        {
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = _lists.Path });
            string[] expected = ByName(_lists.BlockNames.Where(n => n.StartsWith("1F", StringComparison.Ordinal)))
                .ToArray();

            JsonNode upper = await file.CallAsync("list_blocks", ("filter", "1F*"), ("page_size", 50));
            JsonNode lower = await file.CallAsync("list_blocks", ("filter", "1f*"), ("page_size", 50));
            JsonNode one = await file.CallAsync("list_blocks", ("filter", "1F-WALL-0000?"), ("page_size", 50));
            JsonNode none = await file.CallAsync("list_blocks", ("filter", "NoSuch*"));

            Assert.Equal(10168, expected.Length);
            Assert.Equal(expected.Length, (int)upper["total"]);
            Assert.Equal(204, (int)upper["pages"]);
            Assert.Equal(expected.Take(50).ToArray(), Names(upper, "blocks"));
            Assert.Equal(upper.ToJsonString(), lower.ToJsonString());
            Assert.Equal(3, (int)one["total"]);
            Assert.Equal(new[] { "1F-WALL-00000", "1F-WALL-00004", "1F-WALL-00008" }, Names(one, "blocks"));
            Assert.Equal(0, (int)none["total"]);
            Assert.Equal(0, (int)none["pages"]);
            Assert.Empty(none["blocks"].AsArray());
        }

        [Fact]
        public async Task Sorting_by_entities_gives_the_most_first_and_equal_counts_by_name()
        {
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = _lists.Path });
            string[] expected = _lists
                .BlockNames.OrderByDescending(n => int.Parse(n.Substring(n.Length - 5)) % 7)
                .ThenBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ThenBy(n => n, StringComparer.Ordinal)
                .ToArray();

            JsonNode first = await file.CallAsync("list_blocks", ("sort", "entities"), ("page_size", 500));
            JsonNode second = await file.CallAsync(
                "list_blocks",
                ("sort", "Entities"),
                ("page", 2),
                ("page_size", 500)
            );
            JsonNode small = await file.CallAsync(
                "list_blocks",
                ("sort", "entities"),
                ("filter", "2F*"),
                ("page_size", 5)
            );

            Assert.Equal(expected.Take(500).ToArray(), Names(first, "blocks"));
            Assert.Equal(expected.Skip(500).Take(500).ToArray(), Names(second, "blocks"));
            Assert.All(first["blocks"].AsArray().Take(500), r => Assert.Equal(6, (int)r["entities"]));

            Assert.Equal(new[] { 6, 6, 6, 6, 6 }, small["blocks"].AsArray().Select(r => (int)r["entities"]).ToArray());
            string[] names = Names(small, "blocks");
            Assert.Equal(ByName(names).ToArray(), names);
        }

        [Fact]
        public async Task A_page_of_layers_comes_with_the_total_and_a_filter_and_name_order()
        {
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = _lists.Path });
            string[] byName = ByName(Enumerable.Range(0, LayerCount).Select(LayerName).Append("0")).ToArray();

            JsonNode first = await file.CallAsync("list_layers", ("page_size", 100));
            JsonNode last = await file.CallAsync("list_layers", ("page", 4), ("page_size", 100));
            JsonNode filtered = await file.CallAsync("list_layers", ("filter", "wall-00?"), ("page_size", 5));

            Assert.Equal(LayerCount + 1, (int)first["total"]);
            Assert.Equal(4, (int)first["pages"]);
            Assert.Equal(byName.Take(100).ToArray(), Names(first, "layers"));
            Assert.Equal(byName.Skip(300).ToArray(), Names(last, "layers"));
            Assert.Equal(10, (int)filtered["total"]);
            Assert.Equal(2, (int)filtered["pages"]);
            Assert.Equal(
                new[] { "WALL-000", "Wall-001", "Wall-002", "WALL-003", "Wall-004" },
                Names(filtered, "layers")
            );
        }

        [Fact]
        public async Task A_filter_that_would_take_minutes_to_match_is_refused_with_a_sentence()
        {
            string folder = TestFolder.Make("list-filter-slow");
            var db = new DxfDatabase("AC1027");
            db.BlockTable.Add(new DxfBlockTableRecord { Name = new string('a', 60) });
            string path = System.IO.Path.Combine(folder, "slow.dxf");
            CadDocument.From(db).SaveAs(path);
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = path });

            string error = await file.FailAsync("list_blocks", ("filter", "*a*a*a*a*a*a*a*a*b"));

            Assert.Contains("filter takes too long", error);
        }

        [Fact]
        public async Task A_page_that_is_not_possible_is_refused_with_a_sentence()
        {
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = _lists.Path });

            Assert.Contains("numbered from 1", await file.FailAsync("list_blocks", ("page", 0)));
            Assert.Contains("1 to 500", await file.FailAsync("list_blocks", ("page_size", 501)));
            Assert.Contains("1 to 500", await file.FailAsync("list_layers", ("page_size", 0)));
            Assert.Contains("sort is \"name\" or \"entities\".", await file.FailAsync("list_blocks", ("sort", "size")));
            Assert.Contains(
                "sort is \"name\": layers have no other order.",
                await file.FailAsync("list_layers", ("sort", "entities"))
            );

            JsonNode huge = await file.CallAsync("list_blocks", ("page", int.MaxValue), ("page_size", 500));

            Assert.Equal(BlockCount, (int)huge["total"]);
            Assert.Empty(huge["blocks"].AsArray());
        }

        [Fact]
        public async Task An_app_and_a_file_give_the_same_pages_and_the_reply_stays_small()
        {
            (TestApp app, AppProxy proxy, McpHarness attached, McpHarness file) = await Start();

            try
            {
                var calls = new[]
                {
                    ("list_blocks", new[] { ("page", (object)3), ("page_size", 50) }),
                    ("list_blocks", new[] { ("filter", (object)"1F*"), ("page", 2), ("page_size", 50) }),
                    ("list_blocks", new[] { ("sort", (object)"entities"), ("page_size", 50) }),
                    ("list_blocks", new[] { ("sort", (object)"entities"), ("filter", "B1*"), ("page", 9) }),
                    ("list_layers", new[] { ("page_size", (object)100), ("page", 2) }),
                    ("list_layers", new[] { ("filter", (object)"WALL-1*") }),
                };

                foreach ((string tool, (string Name, object Value)[] arguments) in calls)
                {
                    JsonNode fromApp = await attached.CallAsync(tool, arguments);
                    JsonNode fromFile = await file.CallAsync(tool, arguments);

                    Assert.Equal(fromFile.ToJsonString(), fromApp.ToJsonString());
                }

                JsonNode page = await attached.CallAsync("list_blocks", ("page_size", 50));

                Assert.True(
                    page.ToJsonString().Length < 10_000,
                    "A page of 50 blocks is " + page.ToJsonString().Length
                );
                Assert.Equal(BlockCount, (int)page["total"]);
                Assert.Equal(0, proxy.Count("database"));
                Assert.Equal(0, proxy.Count("blocks"));
            }
            finally
            {
                await attached.DisposeAsync();
                await file.DisposeAsync();
                proxy.Dispose();
                app.Dispose();
            }
        }
    }
}
