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
    /// What the MCP tools answer, in a drawing file and in an app (package mcp7): an insert of a block with attributes through
    /// add_insert, the name of a dynamic block, edit_text under ANGBASE and ANGDIR, array_polar under AUNITS and ANGDIR, stretch
    /// past the edge of the view, an attribute's own layer in get_texts and the margin of zoom_object.
    /// </summary>
    public class McpResultsFixTests
    {
        public static IEnumerable<object[]> Modes => new[] { new object[] { "file" }, new object[] { "app" } };

        private static double AngleOf(JsonNode line)
        {
            double[] ends = Bench.LineEnds(line);
            return Math.Atan2(ends[1], ends[0]) * 180.0 / Math.PI;
        }

        // ---- F08 ----

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task add_insert_of_a_block_with_an_attribute_makes_the_attribute_with_its_default(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string frame = await bench.Add(
                "add_rectangle",
                ("corner1", new[] { 0.0, 0.0 }),
                ("corner2", new[] { 60.0, 20.0 })
            );
            string id = await bench.Add(
                "add_attribute_definition",
                ("tag", "ID"),
                ("at", new[] { 4.0, 4.0 }),
                ("height", 5.0),
                ("default_value", "A-1")
            );
            await bench.Call(
                "define_block",
                ("name", "PLATE"),
                ("base_point", new[] { 0.0, 0.0 }),
                ("handles", new[] { frame, id }),
                ("source", "delete")
            );

            string insert = await bench.Add(
                "add_insert",
                ("name", "PLATE"),
                ("at", new[] { 100.0, 50.0 }),
                ("scale", 2.0),
                ("rotation", 90.0)
            );

            JsonNode attributes = await bench.Call("get_attributes", ("handle", insert));
            Assert.Equal(
                new[] { "ID=A-1" },
                attributes["attributes"].AsArray().Select(a => (string)a["tag"] + "=" + (string)a["value"]).ToArray()
            );
            Assert.Empty(attributes["missing"].AsArray());
            await bench.Call("set_attribute", ("handle", insert), ("tag", "ID"), ("value", "B-2"));
            JsonNode entity = (await bench.Entities("INSERT")).Single();
            Assert.Equal(2.0, (double)entity["geometry"]["scale"], 3);
            Assert.Equal(90.0, (double)entity["geometry"]["rotation"], 3);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task add_insert_keeps_the_layer_colour_and_linetype_it_is_given(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string id = await bench.Add(
                "add_attribute_definition",
                ("tag", "ID"),
                ("at", new[] { 4.0, 4.0 }),
                ("height", 5.0),
                ("default_value", "A-1")
            );
            await bench.Call(
                "define_block",
                ("name", "TAG"),
                ("base_point", new[] { 0.0, 0.0 }),
                ("handles", new[] { id }),
                ("source", "delete")
            );
            await bench.Call("add_layer", ("name", "Marks"));

            await bench.Call(
                "add_insert",
                ("name", "TAG"),
                ("at", new[] { 10.0, 10.0 }),
                ("layer", "Marks"),
                ("color", 3),
                ("linetype", "Continuous")
            );
            string refused = await bench.Fail(
                "add_insert",
                ("name", "TAG"),
                ("at", new[] { 10.0, 10.0 }),
                ("linetype", "NoSuchLine")
            );
            Assert.Contains("no linetype NoSuchLine", refused);

            JsonNode summary = (await bench.Entities("INSERT")).Single();
            JsonNode entity = await bench.Call("get_entity", ("handle", (string)summary["handle"]));
            Assert.Equal("Marks", (string)entity["layer"]);
            Assert.Equal("3", (string)entity["color"]);
            Assert.Equal("CONTINUOUS", ((string)entity["linetype"]).ToUpperInvariant());
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task add_insert_keeps_the_height_of_the_insertion_point(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string id = await bench.Add(
                "add_attribute_definition",
                ("tag", "ID"),
                ("at", new[] { 4.0, 4.0 }),
                ("height", 5.0)
            );
            await bench.Call(
                "define_block",
                ("name", "TAG"),
                ("base_point", new[] { 0.0, 0.0 }),
                ("handles", new[] { id }),
                ("source", "delete")
            );

            string insert = await bench.Add("add_insert", ("name", "TAG"), ("at", new[] { 10.0, 10.0, 7.5 }));

            JsonNode entity = await bench.Call("get_entity", ("handle", insert));
            JsonNode height = entity["properties"]
                ["groups"]
                .AsArray()
                .SelectMany(g => g["rows"].AsArray())
                .Single(r => (string)r["label"] == "Position Z");
            Assert.Equal(
                7.5,
                double.Parse((string)height["value"], System.Globalization.CultureInfo.InvariantCulture),
                3
            );
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task add_insert_takes_the_current_colour_as_INSERT_does(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string id = await bench.Add(
                "add_attribute_definition",
                ("tag", "ID"),
                ("at", new[] { 4.0, 4.0 }),
                ("height", 5.0)
            );
            await bench.Call(
                "define_block",
                ("name", "TAG"),
                ("base_point", new[] { 0.0, 0.0 }),
                ("handles", new[] { id }),
                ("source", "delete")
            );
            await bench.Call("set_variable", ("name", "CECOLOR"), ("value", "3"));

            string insert = await bench.Add("add_insert", ("name", "TAG"), ("at", new[] { 10.0, 10.0 }));

            Assert.Equal("3", (string)(await bench.Call("get_entity", ("handle", insert)))["color"]);
        }

        // ---- F09 ----

        private static async Task WithDoor(string mode, Func<McpHarness, string, Task> body)
        {
            DxfDatabase database = DynamicBlockDrawings.Door(out string insert);
            string path = Path.Combine(TestFolder.Make("mcp7door"), "door.dxf");
            CadDocument.From(database, "door.dxf").SaveAs(path);
            await WithFile(mode, path, harness => body(harness, insert));
        }

        private static async Task WithFile(string mode, string path, Func<McpHarness, Task> body)
        {
            if (mode == "file")
            {
                await using McpHarness file = await McpHarness.StartAsync(new McpOptions { File = path });
                await body(file);
                return;
            }

            using TestApp app = TestApp.Start();
            await app.OpenAsync(path);
            await using McpHarness attached = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );
            await body(attached);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task A_dynamic_block_that_has_been_changed_is_still_named_by_its_block(string mode)
        {
            await WithDoor(mode, async (harness, insert) =>
            {
                await harness.CallAsync(
                    "set_dynamic_property",
                    ("handles", new[] { insert }),
                    ("name", "Width"),
                    ("value", "1100")
                );

                JsonNode entity = await harness.CallAsync("get_entity", ("handle", insert));
                Assert.Equal("DOOR", (string)entity["details"]["block"]);
                JsonNode listed = (await harness.CallAsync("query_entities", ("kinds", new[] { "INSERT" })))[
                    "entities"
                ][0];
                Assert.Equal("DOOR", (string)listed["geometry"]["block"]);
                JsonNode counted = await harness.CallAsync("count_entities", ("group_by", "block"));
                JsonNode[] groups = counted["groups"].AsArray().ToArray();
                Assert.Equal("DOOR", (string)Assert.Single(groups)["key"]);

                // A second insert of the block, not changed, is like the changed one by block.
                string other = (string)
                    (
                        await harness.CallAsync(
                            "insert_block_with_attributes",
                            ("name", "DOOR"),
                            ("at", new[] { 3000.0, 0.0 })
                        )
                    )["handle"];
                JsonNode similar = await harness.CallAsync(
                    "select_similar",
                    ("handle", insert),
                    ("match", new[] { "block" })
                );
                Assert.Equal(
                    new[] { insert, other }.OrderBy(h => h, StringComparer.OrdinalIgnoreCase),
                    similar["handles"]
                        .AsArray()
                        .Select(h => (string)h)
                        .OrderBy(h => h, StringComparer.OrdinalIgnoreCase)
                );
            });
        }

        // ---- F10, F11 ----

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task edit_text_rotation_is_counter_clockwise_degrees_whatever_ANGBASE_and_ANGDIR_are(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string text = await bench.Add("add_text", ("text", "ROOM"), ("at", new[] { 10.0, 10.0 }), ("height", 5.0));
            await bench.Call("set_variable", ("name", "ANGBASE"), ("value", 90));
            await bench.Call("set_variable", ("name", "ANGDIR"), ("value", 1));

            await bench.Call("edit_text", ("handle", text), ("rotation", 30));

            JsonNode entity = await bench.Call("get_entity", ("handle", text));
            Assert.Equal(30.0, (double)entity["details"]["rotation"], 6);
            await bench.Call("edit_text", ("handle", text), ("rotation", 400));
            entity = await bench.Call("get_entity", ("handle", text));
            Assert.Equal(40.0, (double)entity["details"]["rotation"], 6);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task edit_text_rotation_of_an_mtext_is_counter_clockwise_degrees_under_ANGDIR(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string text = await bench.Add("add_mtext", ("text", "NOTE"), ("at", new[] { 10.0, 10.0 }), ("height", 5.0));
            await bench.Call("set_variable", ("name", "ANGDIR"), ("value", 1));

            await bench.Call("edit_text", ("handle", text), ("rotation", 30));

            JsonNode entity = await bench.Call("get_entity", ("handle", text));
            Assert.Equal(30.0, (double)entity["details"]["rotation"], 6);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task edit_text_keeps_the_spaces_round_the_words(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string text = await bench.Add("add_text", ("text", "ROOM"), ("at", new[] { 10.0, 10.0 }), ("height", 5.0));

            await bench.Call("edit_text", ("handle", text), ("contents", "  Note  "));

            JsonNode entity = await bench.Call("get_entity", ("handle", text));
            Assert.Equal("  Note  ", (string)entity["details"]["text"]);
            string blank = await bench.Fail("edit_text", ("handle", text), ("contents", "   "));
            Assert.Contains("contents", blank);
        }

        // ---- F12 ----

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task array_polar_turns_counter_clockwise_degrees_under_AUNITS_and_ANGDIR(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string line = await bench.Add("add_line", ("start", new[] { 100.0, 0.0 }), ("end", new[] { 110.0, 0.0 }));
            await bench.Call("set_variable", ("name", "AUNITS"), ("value", 3));
            await bench.Call("set_variable", ("name", "ANGDIR"), ("value", 1));

            await bench.Call(
                "array_polar",
                ("handles", new[] { line }),
                ("center", new[] { 0.0, 0.0 }),
                ("count", 4),
                ("angle", 90.0)
            );

            double[] angles = (await bench.Entities("LINE")).Select(AngleOf).OrderBy(a => a).ToArray();
            Assert.Equal(new[] { 0.0, 30.0, 60.0, 90.0 }, angles.Select(a => Math.Round(a, 3)).ToArray());

            // A negative angle goes clockwise.
            await bench.Call(
                "array_polar",
                ("handles", new[] { line }),
                ("center", new[] { 0.0, 0.0 }),
                ("count", 2),
                ("angle", -90.0)
            );
            double[] more = (await bench.Entities("LINE")).Select(AngleOf).Select(a => Math.Round(a, 3)).ToArray();
            Assert.Contains(-90.0, more);
        }

        // ---- F13 ----

        [Fact]
        public async Task stretch_in_an_app_takes_what_the_window_crosses_though_the_view_does_not_show_it()
        {
            using TestApp app = TestApp.Start();
            await app.NewAsync();

            // A canvas of 800 by 600 pixels showing 10 units of height about the origin: the second line is far outside it.
            Assert.Equal("DONE", app.Tell("window 800 600"));
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );
            string near = (string)
                (await harness.CallAsync("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 3.0, 0.0 })))[
                    "handle"
                ];
            string far = (string)
                (await harness.CallAsync("add_line", ("start", new[] { 5000.0, 0.0 }), ("end", new[] { 5100.0, 0.0 })))[
                    "handle"
                ];

            JsonNode stretched = await harness.CallAsync(
                "stretch",
                ("window", new[] { -10.0, -10.0, 5200.0, 10.0 }),
                ("displacement", new[] { 0.0, 25.0 })
            );

            string[] changed = stretched["changed"].AsArray().Select(h => (string)h).ToArray();
            Assert.Contains(near, changed);
            Assert.Contains(far, changed);
            JsonNode[] lines = (await harness.CallAsync("query_entities", ("kinds", new[] { "LINE" })))["entities"]
                .AsArray()
                .ToArray();
            Assert.Equal(2, lines.Length);
            foreach (JsonNode line in lines)
            {
                Assert.Equal(25.0, Bench.LineEnds(line)[1], 3);
                Assert.Equal(25.0, Bench.LineEnds(line)[3], 3);
            }
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task stretch_with_a_window_of_no_height_or_no_area_takes_what_it_touches(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string line = await bench.Add("add_line", ("start", new[] { 10.0, 0.0 }), ("end", new[] { 10.0, 5.0 }));

            // A window of no height across the top end of the line, then a window that is one point on it.
            JsonNode first = await bench.Call(
                "stretch",
                ("window", new[] { 0.0, 5.0, 20.0, 5.0 }),
                ("displacement", new[] { 0.0, 10.0 })
            );
            Assert.Equal(line, (string)Assert.Single(first["changed"].AsArray()));
            Assert.Equal(new[] { 10.0, 0.0, 10.0, 15.0 }, Bench.LineEnds((await bench.Entities("LINE")).Single()));

            await bench.Call(
                "stretch",
                ("window", new[] { 10.0, 0.0, 10.0, 0.0 }),
                ("displacement", new[] { 0.0, -3.0 })
            );
            Assert.Equal(new[] { 10.0, -3.0, 10.0, 15.0 }, Bench.LineEnds((await bench.Entities("LINE")).Single()));
        }

        // ---- F27 ----

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task get_texts_by_layer_filters_an_attribute_by_its_own_layer(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            await bench.Call("add_layer", ("name", "Frames"));
            await bench.Call("add_layer", ("name", "Notes"));
            string id = await bench.Add(
                "add_attribute_definition",
                ("tag", "ID"),
                ("at", new[] { 4.0, 4.0 }),
                ("height", 5.0),
                ("default_value", "A-1"),
                ("layer", "Notes")
            );
            await bench.Call(
                "define_block",
                ("name", "TAG"),
                ("base_point", new[] { 0.0, 0.0 }),
                ("handles", new[] { id }),
                ("source", "delete")
            );
            await bench.Call("add_insert", ("name", "TAG"), ("at", new[] { 10.0, 10.0 }), ("layer", "Frames"));

            JsonNode[] onNotes = (await bench.Call("get_texts", ("layers", new[] { "Notes" })))["texts"]
                .AsArray()
                .ToArray();
            JsonNode[] onFrames = (await bench.Call("get_texts", ("layers", new[] { "Frames" })))["texts"]
                .AsArray()
                .ToArray();

            Assert.Equal("Notes", (string)Assert.Single(onNotes)["layer"]);
            Assert.Empty(onFrames);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task get_texts_by_layer_puts_an_attribute_on_layer_0_on_the_layer_of_its_block_reference(
            string mode
        )
        {
            // A title block as a drawing from another program has it: the attribute definition, and so the attribute, on layer 0.
            var database = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "TITLE", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            var definition = new DxfAttributeDefinition(new GeoPoint3(4, 4, 0), "A-1", "ID", "Number", null)
            {
                Height = 5.0,
            };
            block.AppendEntity(definition);
            var insert = new DxfBlockReference(new GeoPoint3(10, 10, 0), block) { Layer = "A-TTLB" };
            database.ModelSpace.AppendEntity(insert);
            var attribute = new DxfAttributeReference();
            attribute.SetAttributeFromBlock(definition, insert.BlockTransform);
            attribute.TextString = "A-1";
            attribute.Layer = "0";
            insert.AttributeCollection.AppendAttribute(attribute);
            CadDocument document = CadDocument.From(database, "title.dxf");
            CadLayerEditor.Add(document, "A-TTLB");
            string path = Path.Combine(TestFolder.Make("mcp7title"), "title.dxf");
            document.SaveAs(path);

            await WithFile(mode, path, async harness =>
            {
                JsonNode[] found = (await harness.CallAsync("get_texts", ("layers", new[] { "A-TTLB" })))["texts"]
                    .AsArray()
                    .ToArray();
                JsonNode[] onZero = (await harness.CallAsync("get_texts", ("layers", new[] { "0" })))["texts"]
                    .AsArray()
                    .ToArray();

                JsonNode row = Assert.Single(found);
                Assert.Equal("ATTRIB", (string)row["kind"]);
                Assert.Equal("A-TTLB", (string)row["layer"]);
                Assert.Empty(onZero);
            });
        }

        // ---- get_attributes of a changed dynamic block ----

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task get_attributes_of_a_changed_dynamic_block_names_the_block_and_lists_its_missing_tags(
            string mode
        )
        {
            DxfDatabase database = DynamicBlockDrawings.Door(out string insert);
            database
                .BlockTable["DOOR"]
                .AppendEntity(
                    new DxfAttributeDefinition(new GeoPoint3(10, 10, 0), "D-1", "ID", "Door number", null)
                    {
                        Height = 5.0,
                    }
                );
            string path = Path.Combine(TestFolder.Make("mcp7doorattr"), "door.dxf");
            CadDocument.From(database, "door.dxf").SaveAs(path);
            await WithFile(mode, path, async harness =>
            {
                await harness.CallAsync(
                    "set_dynamic_property",
                    ("handles", new[] { insert }),
                    ("name", "Width"),
                    ("value", "1100")
                );

                JsonNode answer = await harness.CallAsync("get_attributes", ("handle", insert));

                Assert.Equal("DOOR", (string)answer["block"]);
                Assert.Equal("ID", (string)Assert.Single(answer["missing"].AsArray()));
            });
        }

        // ---- a dynamic block scaled unlike along its axes ----

        [Fact]
        public async Task A_changed_dynamic_block_scaled_unlike_is_still_named_by_its_block()
        {
            DxfDatabase database = DynamicBlockDrawings.Door(out string insert);
            string first = Path.Combine(TestFolder.Make("mcp7unlike"), "door.dxf");
            string second = Path.Combine(Path.GetDirectoryName(first), "scaled.dxf");
            CadDocument.From(database, "door.dxf").SaveAs(first);
            await using (McpHarness file = await McpHarness.StartAsync(new McpOptions { File = first }))
            {
                await file.CallAsync(
                    "set_dynamic_property",
                    ("handles", new[] { insert }),
                    ("name", "Width"),
                    ("value", "1100")
                );
                await file.CallAsync("save_as", ("path", second));
            }

            CadDocument changed = CadDocument.Open(second);
            DxfBlockReference placed = changed.ModelSpace.Block.OfType<DxfBlockReference>().Single();
            Assert.StartsWith("*U", placed.Name);
            placed.ScaleFactors = new GeoVector3(2, 3, 2);
            string third = Path.Combine(Path.GetDirectoryName(first), "unlike.dxf");
            changed.SaveAs(third);

            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = third });
            JsonNode entity = await harness.CallAsync("get_entity", ("handle", placed.Handle));
            Assert.Equal("DOOR", (string)entity["details"]["block"]);
            JsonNode counted = await harness.CallAsync("count_entities", ("group_by", "block"));
            Assert.Equal("DOOR", (string)Assert.Single(counted["groups"].AsArray())["key"]);
        }

        // ---- F33 ----

        [Fact]
        public async Task zoom_object_on_a_file_leaves_a_margin_of_a_180th_of_the_view_on_each_side()
        {
            await using Bench bench = await Bench.Start("file");
            string line = await bench.Add("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 1780.0, 0.0 }));

            JsonNode zoomed = await bench.Call("zoom_object", ("handles", new[] { line }));

            // 1 780 long: 1/180 of the view is 10 mm each side.
            double[] box = zoomed["box"].AsArray().Select(n => (double)n).ToArray();
            Assert.Equal(-10.0, box[0], 3);
            Assert.Equal(1790.0, box[2], 3);
            Assert.Equal(-10.0, box[1], 3);
            Assert.Equal(10.0, box[3], 3);
        }
    }
}
