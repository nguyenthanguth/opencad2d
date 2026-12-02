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
    /// An agent attached to an app reads an object, a viewport and a block without the app sending the drawing's blocks: the
    /// answer to an INSERT does not grow with what its block holds, a viewport comes with no copy of the whole database, and a
    /// block is read a page at a time. An app of an older version (no <c>features</c> in its hello) is worked as before.
    /// </summary>
    public class McpShallowTests
    {
        /// <summary>The entities of the big block; its INSERT is what a "whole block" answer would carry along.</summary>
        private const int BigCount = 2000;

        /// <summary>
        /// A drawing of the small generated kind, with two blocks of the same shape and different size: HUGE1 holds 2 000 lines and
        /// TINY1 holds 20, each with an attribute definition TAG1, each inserted once in model space (HUGE1 at x = 0, TINY1 at 500).
        /// </summary>
        private static string Drawing(string folder, int huge = BigCount)
        {
            DxfDatabase db = BigDrawing.Make(
                new BigDrawingSpec
                {
                    ModelEntities = 12,
                    Blocks = 2,
                    EntitiesPerBlock = 6,
                    NestingDepth = 1,
                    InsertsInModel = 2,
                    Layers = 2,
                    Layouts = 1,
                }
            );

            foreach ((string name, int count, double x) in new[] { ("HUGE1", huge, 0.0), ("TINY1", 20, 500.0) })
            {
                var block = new DxfBlockTableRecord { Name = name };
                db.BlockTable.Add(block);

                for (int i = 0; i < count; i++)
                {
                    double at = i % 50 * 2.0;
                    double up = i / 50 * 2.0;
                    block.AppendEntity(new DxfLine(new GeoPoint3(at, up, 0), new GeoPoint3(at + 1, up + 1, 0)));
                }

                block.AppendEntity(
                    new DxfAttributeDefinition(new GeoPoint3(0, -5, 0), "NONE", "TAG1", "Tag one", null)
                    {
                        Height = 2.5,
                    }
                );
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(x, -1000, 0), block));
            }

            string path = Path.Combine(folder, "shallow.dxf");
            CadDocument.From(db).SaveAs(path);
            return path;
        }

        private static async Task<McpHarness> Attach(string folder) =>
            await McpHarness.StartAsync(new McpOptions { Attach = true, RemoteFolder = folder });

        private static async Task<string> HandleOfInsert(McpHarness harness, string block)
        {
            JsonNode found = await harness.CallAsync("query_entities", ("kinds", new[] { "INSERT" }));
            return (string)
                found["entities"].AsArray().Single(e => string.Equals((string)e["geometry"]["block"], block))["handle"];
        }

        private static async Task<string> HandleOfViewport(McpHarness harness)
        {
            JsonNode found = await harness.CallAsync(
                "query_entities",
                ("kinds", new[] { "VIEWPORT" }),
                ("layout", "Sheet1")
            );
            return (string)found["entities"][0]["handle"];
        }

        [Fact]
        public async Task Get_entity_of_an_insert_answers_the_same_size_whatever_its_block_holds()
        {
            using TestApp app = TestApp.Start();
            string path = Drawing(TestFolder.Make("shallow-size"));
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy.Folder);
            string huge = await HandleOfInsert(attached, "HUGE1");
            string tiny = await HandleOfInsert(attached, "TINY1");
            proxy.Reset();

            JsonNode big = await attached.CallAsync("get_entity", ("handle", huge));
            JsonNode small = await attached.CallAsync("get_entity", ("handle", tiny));

            Assert.Equal("HUGE1", (string)big["details"]["block"]);
            Assert.Equal("TINY1", (string)small["details"]["block"]);
            int[] sizes = proxy.Bytes("objectsShallow");
            Assert.Equal(2, sizes.Length);
            Assert.True(
                Math.Abs(sizes[0] - sizes[1]) < sizes[0] / 100.0,
                "The answers are " + sizes[0] + " and " + sizes[1] + " bytes: they grow with the block."
            );
            Assert.Equal(0, proxy.Count("get"));
        }

        [Fact]
        public async Task Get_entity_gives_the_same_for_an_insert_and_a_viewport_as_the_file_does()
        {
            using TestApp app = TestApp.Start();
            string path = Drawing(TestFolder.Make("shallow-parity"));
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy.Folder);
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = path });

            foreach (string block in new[] { "HUGE1", "TINY1", "B0000" })
            {
                string handle = await HandleOfInsert(file, block);

                Assert.Equal(
                    (await file.CallAsync("get_entity", ("handle", handle))).ToJsonString(),
                    (await attached.CallAsync("get_entity", ("handle", handle))).ToJsonString()
                );
            }

            string viewport = await HandleOfViewport(file);
            JsonNode fromFile = await file.CallAsync("get_entity", ("handle", viewport));
            JsonNode fromApp = await attached.CallAsync("get_entity", ("handle", viewport));

            Assert.Equal(fromFile.ToJsonString(), fromApp.ToJsonString());
        }

        [Fact]
        public async Task A_viewport_is_read_with_no_copy_of_the_whole_database()
        {
            using TestApp app = TestApp.Start();
            string path = Drawing(TestFolder.Make("shallow-viewport"));
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy.Folder);
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = path });

            JsonNode inLayout = await attached.CallAsync("query_entities", ("layout", "Sheet1"));
            string viewport = await HandleOfViewport(attached);
            JsonNode entity = await attached.CallAsync("get_entity", ("handle", viewport));
            JsonNode measured = await attached.CallAsync("list_properties", ("handles", new[] { viewport }));

            Assert.Equal(0, proxy.Count("database"));
            Assert.Equal(
                (await file.CallAsync("query_entities", ("layout", "Sheet1"))).ToJsonString(),
                inLayout.ToJsonString()
            );
            Assert.Equal(
                (await file.CallAsync("get_entity", ("handle", viewport))).ToJsonString(),
                entity.ToJsonString()
            );
            Assert.Equal(
                (await file.CallAsync("list_properties", ("handles", new[] { viewport }))).ToJsonString(),
                measured.ToJsonString()
            );
        }

        [Fact]
        public async Task Get_block_pages_a_block_of_a_hundred_thousand_entities()
        {
            using TestApp app = TestApp.Start();
            string path = Drawing(TestFolder.Make("shallow-huge"), 100000);
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy.Folder);
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = path });

            foreach (int page in new[] { 1, 2, 200 })
            {
                JsonNode fromApp = await attached.CallAsync(
                    "get_block",
                    ("name", "huge1"),
                    ("page", page),
                    ("page_size", 500)
                );
                JsonNode fromFile = await file.CallAsync(
                    "get_block",
                    ("name", "huge1"),
                    ("page", page),
                    ("page_size", 500)
                );

                Assert.Equal(100000, (int)fromApp["total"]);
                Assert.Equal(200, (int)fromApp["pages"]);
                Assert.Equal(500, fromApp["entities"].AsArray().Count);
                Assert.Equal(fromFile.ToJsonString(), fromApp.ToJsonString());
            }

            Assert.Equal(0, proxy.Count("blocks"));
            Assert.Equal(3, proxy.Count("block"));
            Assert.All(proxy.Bytes("block"), bytes =>
                Assert.True(bytes < 1_000_000, "A page was " + bytes + " bytes.")
            );
        }

        [Fact]
        public async Task The_block_tools_read_the_attribute_definitions_and_not_the_blocks()
        {
            using TestApp app = TestApp.Start();
            string path = Drawing(TestFolder.Make("shallow-tools"), 100000);
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy.Folder);
            proxy.Reset();

            JsonNode inserted = await attached.CallAsync(
                "insert_block_with_attributes",
                ("name", "HUGE1"),
                ("at", new[] { 50.0, 50.0 }),
                ("values", new System.Collections.Generic.Dictionary<string, string> { ["TAG1"] = "one" })
            );
            JsonNode attributes = await attached.CallAsync("get_attributes", ("handle", (string)inserted["handle"]));
            JsonNode small = await attached.CallAsync("get_block", ("name", "TINY1"));

            Assert.Equal("one", (string)attributes["attributes"][0]["value"]);
            Assert.Equal("Tag one", (string)attributes["attributes"][0]["prompt"]);
            Assert.Equal("TAG1", (string)small["attributeDefinitions"][0]["tag"]);
            Assert.Equal(0, proxy.Count("blocks"));
            Assert.Equal(0, proxy.Count("database"));
            Assert.All(proxy.Bytes("block").Concat(proxy.Bytes("objectsShallow")), bytes =>
                Assert.True(bytes < 400_000, "An answer was " + bytes + " bytes.")
            );
        }

        [Fact]
        public async Task Define_block_asks_the_app_for_the_name_and_not_for_every_block()
        {
            using TestApp app = TestApp.Start();
            string path = Drawing(TestFolder.Make("shallow-define"));
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy.Folder);
            string tiny = await HandleOfInsert(attached, "TINY1");
            proxy.Reset();

            string refused = await attached.FailAsync(
                "define_block",
                ("name", "huge1"),
                ("base_point", new[] { 0.0, 0.0 }),
                ("handles", new[] { tiny })
            );
            JsonNode made = await attached.CallAsync(
                "define_block",
                ("name", "FRESH1"),
                ("base_point", new[] { 0.0, 0.0 }),
                ("handles", new[] { tiny }),
                ("source", "keep")
            );

            Assert.Contains("already exists", refused);
            Assert.Equal("FRESH1", (string)made["name"]);
            Assert.Equal(0, proxy.Count("blocks"));
            Assert.Equal(0, proxy.Count("database"));
        }

        [Fact]
        public async Task An_edit_of_an_insert_does_not_bring_its_block_back_and_leaves_the_block_as_it_is()
        {
            using TestApp app = TestApp.Start();
            string path = Drawing(TestFolder.Make("shallow-edit"));
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app);
            await using McpHarness attached = await Attach(proxy.Folder);
            string huge = await HandleOfInsert(attached, "HUGE1");
            proxy.Reset();

            await attached.CallAsync("move", ("handles", new[] { huge }), ("delta", new[] { 10.0, 5.0 }));
            await attached.CallAsync("set_properties", ("handles", new[] { huge }), ("layer", "L001"));

            JsonNode entity = await attached.CallAsync("get_entity", ("handle", huge));
            JsonNode block = await attached.CallAsync("get_block", ("name", "HUGE1"), ("page_size", 1));
            Assert.Equal("L001", (string)entity["layer"]);
            Assert.Equal(10.0, (double)entity["details"]["at"][0], 6);
            Assert.Equal(BigCount, (int)block["total"]);
            Assert.Single(block["attributeDefinitions"].AsArray());
            Assert.All(proxy.Bytes("commit"), bytes =>
                Assert.True(bytes < 200_000, "A commit answer was " + bytes + " bytes.")
            );
            Assert.Equal(0, proxy.Count("get"));
            Assert.Equal(0, proxy.Count("database"));
        }

        [Fact]
        public async Task An_app_without_features_is_worked_as_the_earlier_versions_did_and_gives_the_same_answers()
        {
            using TestApp app = TestApp.Start();
            string path = Drawing(TestFolder.Make("shallow-old"));
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app, true);
            await using McpHarness attached = await Attach(proxy.Folder);
            await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = path });

            Assert.Empty(attached.Session.Features);
            string huge = await HandleOfInsert(file, "HUGE1");
            string viewport = await HandleOfViewport(file);

            foreach (string handle in new[] { huge, viewport })
            {
                Assert.Equal(
                    (await file.CallAsync("get_entity", ("handle", handle))).ToJsonString(),
                    (await attached.CallAsync("get_entity", ("handle", handle))).ToJsonString()
                );
            }

            Assert.Equal(
                (await file.CallAsync("get_block", ("name", "TINY1"))).ToJsonString(),
                (await attached.CallAsync("get_block", ("name", "TINY1"))).ToJsonString()
            );
            Assert.Equal(0, proxy.Count("objectsShallow"));
            Assert.Equal(0, proxy.Count("block"));
            Assert.True(proxy.Count("blocks") > 0);
            Assert.True(proxy.Count("get") > 0);
            Assert.True(proxy.Count("database") > 0);
        }

        [Fact]
        public async Task An_older_app_that_cannot_send_a_block_the_pipe_takes_is_told_to_update()
        {
            using TestApp app = TestApp.Start();
            string path = Drawing(TestFolder.Make("shallow-hint"));
            await app.OpenAsync(path);
            using AppProxy proxy = AppProxy.Start(app, true);
            await using McpHarness attached = await Attach(proxy.Folder);
            string huge = await HandleOfInsert(attached, "HUGE1");
            proxy.FailOp(
                "get",
                "OpenCAD2D could not do the request get: Exception of type 'System.OutOfMemoryException' was thrown."
            );
            proxy.FailOp(
                "blocks",
                "OpenCAD2D could not do the request blocks: Exception of type 'System.OutOfMemoryException' was thrown."
            );

            string entity = await attached.FailAsync("get_entity", ("handle", huge));
            string block = await attached.FailAsync("get_block", ("name", "HUGE1"));

            Assert.Contains(McpSession.UpdateHint, entity);
            Assert.Contains(McpSession.UpdateHint, block);
        }
    }
}
