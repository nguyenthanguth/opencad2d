using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// <c>get_dynamic_properties</c>, <c>set_dynamic_property</c>, <c>reset_block</c> and the <c>dynamic</c> section of
    /// <c>get_block</c>, over four dynamic blocks made in code: DOOR (a Width of 600 to 1 200 in steps of 100 with a stretch), SIGN
    /// (two visibility states), NEEDLE (a rotation) and PANEL (a lookup of Small and Large).
    /// </summary>
    public class McpDynamicBlockTests
    {
        private static readonly Tolerance Tol = new Tolerance(0.01, 1E-4);

        /// <summary>A drawing saved as a DXF: its file, the INSERT of the dynamic block, a line beside it and an INSERT of a plain block.</summary>
        private sealed class Drawn
        {
            public string Path { get; set; }

            public string Insert { get; set; }

            public string Line { get; set; }

            public string Plain { get; set; }
        }

        /// <summary>The drawing <paramref name="make"/> builds saved as a DXF in a folder of its own, with a plain block PLAIN inserted at (3 000, 0) and a line at (0, 500) beside the dynamic INSERT.</summary>
        private static Drawn Save(Func<DxfDatabase> make, bool locked = false)
        {
            DxfDatabase database = make();
            DxfBlockReference insert = database.ModelSpace.OfType<DxfBlockReference>().First();
            var plain = new DxfBlockTableRecord { Name = "PLAIN", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(plain);
            plain.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));
            var placed = new DxfBlockReference(new GeoPoint3(3000, 0, 0), plain);
            database.ModelSpace.AppendEntity(placed);
            var beside = new DxfLine(new GeoPoint3(0, 500, 0), new GeoPoint3(10, 500, 0));
            database.ModelSpace.AppendEntity(beside);

            if (locked)
            {
                database.LayerTable.Add(new DxfLayerTableRecord { Name = "Locked", IsLocked = true });
                insert.Layer = "Locked";
            }

            string path = System.IO.Path.Combine(TestFolder.Make("dyn"), "dyn.dxf");
            CadDocument.From(database, "dyn.dxf").SaveAs(path);
            return new Drawn
            {
                Path = path,
                Insert = insert.Handle,
                Line = beside.Handle,
                Plain = placed.Handle,
            };
        }

        private static Drawn Door(bool locked = false) => Save(() => DynamicBlockDrawings.Door(out _), locked);

        private static Drawn Sign() => Save(() => DynamicBlockDrawings.Sign(out _));

        private static Drawn Needle() => Save(() => DynamicBlockDrawings.Needle(out _));

        private static Drawn Panel() => Save(() => DynamicBlockDrawings.Panel(out _));

        private static async Task<McpHarness> Start(Drawn drawn, bool readOnly = false) =>
            await McpHarness.StartAsync(new McpOptions { File = drawn.Path, ReadOnly = readOnly });

        private static JsonNode Property(JsonNode answer, string name) =>
            answer["properties"].AsArray().Single(p => (string)p["name"] == name);

        private static void Near(double expected, JsonNode actual) =>
            Assert.True(
                Math.Abs(expected - (double)actual) <= Tol.EqualPoint,
                "Expected " + expected + " but it is " + (double)actual + "."
            );

        /// <summary>The box [minX, minY, maxX, maxY] of an object as the tool <c>bounds</c> gives it.</summary>
        private static async Task<double[]> Box(McpHarness harness, string handle)
        {
            JsonNode box = (await harness.CallAsync("bounds", ("handles", new[] { handle })))["rows"][0]["box"];
            return new[] { (double)box[0], (double)box[1], (double)box[2], (double)box[3] };
        }

        private static void AssertBox(double[] expected, double[] actual)
        {
            for (int i = 0; i < 4; i++)
            {
                Assert.True(
                    Math.Abs(expected[i] - actual[i]) <= Tol.EqualPoint,
                    "Box " + string.Join(", ", actual) + " is not " + string.Join(", ", expected) + " at " + i + "."
                );
            }
        }

        [Fact]
        public async Task get_dynamic_properties_of_a_door_gives_its_width_with_the_value_set()
        {
            Drawn d = Door();
            string insert = d.Insert;
            await using McpHarness harness = await Start(d);

            JsonNode answer = await harness.CallAsync("get_dynamic_properties", ("handle", insert));

            Assert.Equal(insert, (string)answer["handle"]);
            Assert.Equal("DOOR", (string)answer["block"]);
            JsonNode width = Property(answer, "Width");
            Near(900, width["value"]);
            Assert.Equal("Distance", (string)width["units"]);
            Assert.False((bool)width["readOnly"]);
            Assert.Null(width["allowed"]);
            Near(600, width["valueSet"]["minimum"]);
            Near(1200, width["valueSet"]["maximum"]);
            Near(100, width["valueSet"]["increment"]);
        }

        [Fact]
        public async Task get_dynamic_properties_of_a_sign_lists_the_states_allowed()
        {
            Drawn d = Sign();
            string insert = d.Insert;
            await using McpHarness harness = await Start(d);

            JsonNode state = Property(
                await harness.CallAsync("get_dynamic_properties", ("handle", insert)),
                "Visibility1"
            );

            Assert.Equal("Cross", (string)state["value"]);
            Assert.Equal(new[] { "Cross", "Tick" }, state["allowed"].AsArray().Select(a => (string)a).ToArray());
            Assert.Null(state["valueSet"]);
        }

        [Fact]
        public async Task get_dynamic_properties_of_a_needle_gives_the_angle_in_degrees()
        {
            Drawn d = Needle();
            string insert = d.Insert;
            await using McpHarness harness = await Start(d);
            await harness.CallAsync(
                "set_dynamic_property",
                ("handles", new[] { insert }),
                ("name", "Angle1"),
                ("value", "90")
            );

            JsonNode angle = Property(await harness.CallAsync("get_dynamic_properties", ("handle", insert)), "Angle1");

            Near(90, angle["value"]);
            Assert.Equal("Angular", (string)angle["units"]);
        }

        [Fact]
        public async Task get_dynamic_properties_of_a_panel_lists_the_width_the_height_and_the_size()
        {
            Drawn d = Panel();
            string insert = d.Insert;
            await using McpHarness harness = await Start(d);

            JsonNode answer = await harness.CallAsync("get_dynamic_properties", ("handle", insert));

            Assert.Equal(
                new[] { "Width", "Height", "Size" },
                answer["properties"].AsArray().Select(p => (string)p["name"]).ToArray()
            );
            JsonNode size = Property(answer, "Size");
            Assert.Equal("Small", (string)size["value"]);
            Assert.Equal(new[] { "Small", "Large" }, size["allowed"].AsArray().Select(a => (string)a).ToArray());
        }

        [Fact]
        public async Task set_dynamic_property_takes_the_width_of_a_door_to_its_value_set_and_stretches_it()
        {
            Drawn d = Door();
            string insert = d.Insert;
            await using McpHarness harness = await Start(d);

            JsonNode done = await harness.CallAsync(
                "set_dynamic_property",
                ("handles", new[] { insert }),
                ("name", "Width"),
                ("value", "1130")
            );

            Assert.Equal(1, (int)done["changed"]);
            Assert.Equal(insert, (string)done["handles"][0]);
            Near(
                1100,
                Property(await harness.CallAsync("get_dynamic_properties", ("handle", insert)), "Width")["value"]
            );
            AssertBox(new[] { 0.0, 0.0, 1100.0, 50.0 }, await Box(harness, insert));
        }

        [Fact]
        public async Task set_dynamic_property_is_one_undo_step()
        {
            Drawn d = Door();
            string insert = d.Insert;
            await using McpHarness harness = await Start(d);
            await harness.CallAsync(
                "set_dynamic_property",
                ("handles", new[] { insert }),
                ("name", "Width"),
                ("value", "1130")
            );

            JsonNode undone = await harness.CallAsync("undo");

            Assert.True((bool)undone["undone"]);
            Near(
                900,
                Property(await harness.CallAsync("get_dynamic_properties", ("handle", insert)), "Width")["value"]
            );
            AssertBox(new[] { 0.0, 0.0, 900.0, 50.0 }, await Box(harness, insert));
        }

        [Fact]
        public async Task set_dynamic_property_of_a_state_hides_the_geometry_of_the_other_state()
        {
            Drawn d = Sign();
            string insert = d.Insert;
            await using McpHarness harness = await Start(d);
            AssertBox(new[] { 0.0, 0.0, 40.0, 40.0 }, await Box(harness, insert));

            await harness.CallAsync(
                "set_dynamic_property",
                ("handles", new[] { insert }),
                ("name", "Visibility1"),
                ("value", "Tick")
            );

            Assert.Equal(
                "Tick",
                (string)
                    Property(await harness.CallAsync("get_dynamic_properties", ("handle", insert)), "Visibility1")[
                        "value"
                    ]
            );
            AssertBox(new[] { 0.0, 0.0, 40.0, 20.0 }, await Box(harness, insert));
        }

        [Fact]
        public async Task set_dynamic_property_turns_a_needle_by_the_angle_in_degrees()
        {
            Drawn d = Needle();
            string insert = d.Insert;
            await using McpHarness harness = await Start(d);

            await harness.CallAsync(
                "set_dynamic_property",
                ("handles", new[] { insert }),
                ("name", "Angle1"),
                ("value", "90")
            );

            AssertBox(new[] { 50.0, 25.0, 50.0, 55.0 }, await Box(harness, insert));
        }

        [Fact]
        public async Task set_dynamic_property_of_the_size_of_a_panel_sets_its_width_and_its_height()
        {
            Drawn d = Panel();
            string insert = d.Insert;
            await using McpHarness harness = await Start(d);

            await harness.CallAsync(
                "set_dynamic_property",
                ("handles", new[] { insert }),
                ("name", "Size"),
                ("value", "Large")
            );

            JsonNode answer = await harness.CallAsync("get_dynamic_properties", ("handle", insert));
            Near(200, Property(answer, "Width")["value"]);
            Near(80, Property(answer, "Height")["value"]);
            AssertBox(new[] { 0.0, 0.0, 200.0, 80.0 }, await Box(harness, insert));
        }

        [Fact]
        public async Task reset_block_puts_a_door_back_to_the_definition_in_one_undo_step()
        {
            Drawn d = Door();
            string insert = d.Insert;
            await using McpHarness harness = await Start(d);
            await harness.CallAsync(
                "set_dynamic_property",
                ("handles", new[] { insert }),
                ("name", "Width"),
                ("value", "1200")
            );

            JsonNode done = await harness.CallAsync("reset_block", ("handles", new[] { insert }));

            Assert.Equal(1, (int)done["changed"]);
            Near(
                900,
                Property(await harness.CallAsync("get_dynamic_properties", ("handle", insert)), "Width")["value"]
            );
            AssertBox(new[] { 0.0, 0.0, 900.0, 50.0 }, await Box(harness, insert));
            await harness.CallAsync("undo");
            Near(
                1200,
                Property(await harness.CallAsync("get_dynamic_properties", ("handle", insert)), "Width")["value"]
            );
        }

        [Fact]
        public async Task The_tools_refuse_in_a_full_sentence_what_cannot_be_done()
        {
            Drawn d = Door();
            string insert = d.Insert,
                line = d.Line,
                plain = d.Plain;
            await using McpHarness harness = await Start(d);
            (string Tool, (string, object)[] Arguments, string Message)[] refusals =
            {
                ("get_dynamic_properties", new (string, object)[] { ("handle", "FFFF") }, "has no object FFFF"),
                (
                    "get_dynamic_properties",
                    new (string, object)[] { ("handle", line) },
                    "The object " + line + " is a LINE, not an INSERT."
                ),
                (
                    "get_dynamic_properties",
                    new (string, object)[] { ("handle", plain) },
                    "places the block PLAIN, which is not a dynamic block"
                ),
                (
                    "set_dynamic_property",
                    new (string, object)[] { ("handles", new[] { insert }), ("name", "NoSuch"), ("value", "1") },
                    "No dynamic block selected has the property NoSuch. get_dynamic_properties lists the names."
                ),
                (
                    "set_dynamic_property",
                    new (string, object)[] { ("handles", new[] { insert }), ("name", "Width"), ("value", "wide") },
                    "The value of Width must be a number."
                ),
                (
                    "set_dynamic_property",
                    new (string, object)[] { ("handles", new[] { line }), ("name", "Width"), ("value", "1") },
                    "is a LINE, not an INSERT."
                ),
                (
                    "set_dynamic_property",
                    new (string, object)[] { ("handles", new[] { plain }), ("name", "Width"), ("value", "1") },
                    "not a dynamic block"
                ),
                (
                    "set_dynamic_property",
                    new (string, object)[] { ("handles", new[] { insert }), ("name", " "), ("value", "1") },
                    "Give the name of the property"
                ),
                (
                    "reset_block",
                    new (string, object)[] { ("handles", new[] { insert, line }) },
                    "is a LINE, not an INSERT."
                ),
                ("reset_block", new (string, object)[] { ("handles", new[] { plain }) }, "not a dynamic block"),
                ("reset_block", new (string, object)[] { ("handles", new[] { "FFFF" }) }, "has no object FFFF"),
            };

            foreach ((string tool, (string, object)[] arguments, string message) in refusals)
            {
                Assert.Contains(message, await harness.FailAsync(tool, arguments));
            }

            Near(
                900,
                Property(await harness.CallAsync("get_dynamic_properties", ("handle", insert)), "Width")["value"]
            );
        }

        [Fact]
        public async Task A_state_no_visibility_parameter_has_is_refused_with_the_words_of_the_properties()
        {
            Drawn d = Sign();
            string insert = d.Insert;
            await using McpHarness harness = await Start(d);

            string message = await harness.FailAsync(
                "set_dynamic_property",
                ("handles", new[] { insert }),
                ("name", "Visibility1"),
                ("value", "Nope")
            );

            Assert.Contains("The visibility parameter Visibility1 has no state named Nope.", message);
            Assert.Equal(
                "Cross",
                (string)
                    Property(await harness.CallAsync("get_dynamic_properties", ("handle", insert)), "Visibility1")[
                        "value"
                    ]
            );
        }

        [Fact]
        public async Task A_block_reference_on_a_locked_layer_is_refused()
        {
            Drawn d = Door(locked: true);
            string insert = d.Insert;
            await using McpHarness harness = await Start(d);

            string message = await harness.FailAsync(
                "set_dynamic_property",
                ("handles", new[] { insert }),
                ("name", "Width"),
                ("value", "1000")
            );
            string reset = await harness.FailAsync("reset_block", ("handles", new[] { insert }));

            Assert.Contains("locked layer", message);
            Assert.Contains("locked layer", reset);
        }

        [Fact]
        public async Task A_read_only_server_reads_the_properties_and_refuses_the_two_writers()
        {
            Drawn d = Door();
            string insert = d.Insert;
            await using McpHarness harness = await Start(d, readOnly: true);

            Near(
                900,
                Property(await harness.CallAsync("get_dynamic_properties", ("handle", insert)), "Width")["value"]
            );
            Assert.Contains(
                "--read-only",
                await harness.FailAsync(
                    "set_dynamic_property",
                    ("handles", new[] { insert }),
                    ("name", "Width"),
                    ("value", "1000")
                )
            );
            Assert.Contains("--read-only", await harness.FailAsync("reset_block", ("handles", new[] { insert })));
            Assert.NotNull(await harness.CallAsync("get_block", ("name", "DOOR")));
        }

        [Fact]
        public async Task get_block_of_a_door_gives_a_dynamic_section_with_the_parameter_and_the_stretch()
        {
            Drawn d = Door();
            await using McpHarness harness = await Start(d);

            JsonNode dynamic = (await harness.CallAsync("get_block", ("name", "door")))["dynamic"];

            JsonNode width = Assert.Single(dynamic["parameters"].AsArray());
            Assert.Equal("Linear parameter", (string)width["kind"]);
            Assert.Equal("Width", (string)width["labels"][0]);
            Near(0, width["basePoint"][0]);
            Near(900, width["endPoint"][0]);
            Near(600, width["valueSets"][0]["minimum"]);
            Near(1200, width["valueSets"][0]["maximum"]);
            Near(100, width["valueSets"][0]["increment"]);
            JsonNode stretch = Assert.Single(dynamic["actions"].AsArray());
            Assert.Equal("Stretch action", (string)stretch["kind"]);
            Assert.Equal((string)width["name"], (string)stretch["parameter"]);
            Assert.Equal(3, (int)stretch["entities"]);
        }

        [Fact]
        public async Task get_block_of_a_sign_a_needle_and_a_panel_gives_their_states_their_rotation_and_their_lookup()
        {
            Drawn sign = Sign();
            await using (McpHarness harness = await Start(sign))
            {
                JsonNode states = (await harness.CallAsync("get_block", ("name", "SIGN")))["dynamic"]["parameters"][0][
                    "visibilityStates"
                ];
                Assert.Equal(new[] { "Cross", "Tick" }, states.AsArray().Select(s => (string)s["name"]).ToArray());
                Assert.Equal(1, (int)states[0]["entities"]);
            }

            Drawn needle = Needle();
            await using (McpHarness harness = await Start(needle))
            {
                JsonNode dynamic = (await harness.CallAsync("get_block", ("name", "NEEDLE")))["dynamic"];
                Assert.Equal("Rotation parameter", (string)dynamic["parameters"][0]["kind"]);
                Assert.Equal("Rotate action", (string)dynamic["actions"][0]["kind"]);
                Near(50, dynamic["parameters"][0]["basePoint"][0]);
                Near(25, dynamic["parameters"][0]["basePoint"][1]);
            }

            Drawn panel = Panel();
            await using (McpHarness harness = await Start(panel))
            {
                JsonNode lookup = (await harness.CallAsync("get_block", ("name", "PANEL")))["dynamic"]["parameters"][2];
                Assert.Equal("Lookup parameter", (string)lookup["kind"]);
                Assert.Equal(
                    new[] { "Width", "Height" },
                    lookup["lookupColumns"].AsArray().Select(c => (string)c).ToArray()
                );
                Assert.Equal(
                    new[] { "Small", "Large" },
                    lookup["lookupRows"].AsArray().Select(r => (string)r["label"]).ToArray()
                );
                Assert.Equal(
                    200.0,
                    double.Parse(
                        (string)lookup["lookupRows"][1]["cells"][0],
                        System.Globalization.CultureInfo.InvariantCulture
                    ),
                    6
                );
                Assert.Equal(
                    80.0,
                    double.Parse(
                        (string)lookup["lookupRows"][1]["cells"][1],
                        System.Globalization.CultureInfo.InvariantCulture
                    ),
                    6
                );
            }
        }

        [Fact]
        public async Task get_block_of_a_plain_block_has_no_dynamic_section()
        {
            Drawn d = Door();
            await using McpHarness harness = await Start(d);

            JsonNode plain = await harness.CallAsync("get_block", ("name", "PLAIN"));

            Assert.Equal("PLAIN", (string)plain["name"]);
            Assert.Null(plain["dynamic"]);
        }

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public async Task The_answers_are_the_same_after_the_drawing_is_saved_and_opened_again(string extension)
        {
            Drawn d = Door();
            string insert = d.Insert;
            string copy = Path.Combine(TestFolder.Make("dynsave"), "again" + extension);

            await using (McpHarness first = await Start(d))
            {
                await first.CallAsync(
                    "set_dynamic_property",
                    ("handles", new[] { insert }),
                    ("name", "Width"),
                    ("value", "1130")
                );
                await first.CallAsync("save_as", ("path", copy));
            }

            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = copy });
            JsonNode properties = await harness.CallAsync("get_dynamic_properties", ("handle", insert));
            Assert.Equal("DOOR", (string)properties["block"]);
            Near(1100, Property(properties, "Width")["value"]);
            Near(600, Property(properties, "Width")["valueSet"]["minimum"]);
            JsonNode dynamic = (await harness.CallAsync("get_block", ("name", "DOOR")))["dynamic"];
            Assert.Equal("Linear parameter", (string)dynamic["parameters"][0]["kind"]);
            Assert.Equal("Stretch action", (string)dynamic["actions"][0]["kind"]);
            await harness.CallAsync("reset_block", ("handles", new[] { insert }));
            Near(
                900,
                Property(await harness.CallAsync("get_dynamic_properties", ("handle", insert)), "Width")["value"]
            );
            await harness.CallAsync(
                "set_dynamic_property",
                ("handles", new[] { insert }),
                ("name", "Width"),
                ("value", "700")
            );
            Near(
                700,
                Property(await harness.CallAsync("get_dynamic_properties", ("handle", insert)), "Width")["value"]
            );
        }

        [Fact]
        public async Task The_tools_work_on_a_drawing_in_an_app_as_they_do_on_a_file()
        {
            Drawn d = Door();
            string insert = d.Insert;
            using TestApp app = TestApp.Start();
            await app.OpenAsync(d.Path);
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = app.Folder }
            );

            Near(
                900,
                Property(await harness.CallAsync("get_dynamic_properties", ("handle", insert)), "Width")["value"]
            );
            await harness.CallAsync(
                "set_dynamic_property",
                ("handles", new[] { insert }),
                ("name", "Width"),
                ("value", "1130")
            );

            JsonNode properties = await harness.CallAsync("get_dynamic_properties", ("handle", insert));
            Near(1100, Property(properties, "Width")["value"]);
            Near(600, Property(properties, "Width")["valueSet"]["minimum"]);
            AssertBox(new[] { 0.0, 0.0, 1100.0, 50.0 }, await Box(harness, insert));
            Assert.Equal("DOOR", (string)(await harness.CallAsync("get_block", ("name", "DOOR")))["name"]);
            await harness.CallAsync("undo");
            Near(
                900,
                Property(await harness.CallAsync("get_dynamic_properties", ("handle", insert)), "Width")["value"]
            );
            await harness.CallAsync(
                "set_dynamic_property",
                ("handles", new[] { insert }),
                ("name", "Width"),
                ("value", "1200")
            );
            await harness.CallAsync("reset_block", ("handles", new[] { insert }));
            Near(
                900,
                Property(await harness.CallAsync("get_dynamic_properties", ("handle", insert)), "Width")["value"]
            );
            Assert.Contains("has no object", await harness.FailAsync("reset_block", ("handles", new[] { "FFFF" })));
            Assert.Contains(
                "No dynamic block selected has the property NoSuch. get_dynamic_properties lists the names.",
                await harness.FailAsync(
                    "set_dynamic_property",
                    ("handles", new[] { insert }),
                    ("name", "NoSuch"),
                    ("value", "1")
                )
            );
        }

        [Fact]
        public async Task An_app_of_an_older_version_refuses_the_writers_in_words_and_still_reads()
        {
            Drawn d = Door();
            using TestApp app = TestApp.Start();
            await app.OpenAsync(d.Path);
            using AppProxy proxy = AppProxy.Start(app, stripFeatures: true);
            await using McpHarness harness = await McpHarness.StartAsync(
                new McpOptions { Attach = true, RemoteFolder = proxy.Folder }
            );

            Near(
                900,
                Property(await harness.CallAsync("get_dynamic_properties", ("handle", d.Insert)), "Width")["value"]
            );
            Assert.Contains(
                "does not change dynamic blocks",
                await harness.FailAsync(
                    "set_dynamic_property",
                    ("handles", new[] { d.Insert }),
                    ("name", "Width"),
                    ("value", "1000")
                )
            );
            Assert.Contains(
                "does not change dynamic blocks",
                await harness.FailAsync("reset_block", ("handles", new[] { d.Insert }))
            );
            Near(
                900,
                Property(await harness.CallAsync("get_dynamic_properties", ("handle", d.Insert)), "Width")["value"]
            );
        }

        [Fact]
        public async Task A_read_only_property_is_listed_as_read_only_and_refused_when_set()
        {
            Drawn d = Panel();
            DynamicBlockDrawings.MakeLookupReadOnly(d.Path);
            await using McpHarness harness = await Start(d);

            JsonNode size = Property(await harness.CallAsync("get_dynamic_properties", ("handle", d.Insert)), "Size");

            Assert.True((bool)size["readOnly"]);
            Assert.Contains(
                "The property Size is read only.",
                await harness.FailAsync(
                    "set_dynamic_property",
                    ("handles", new[] { d.Insert }),
                    ("name", "Size"),
                    ("value", "Large")
                )
            );
            Assert.Equal(
                "Small",
                (string)
                    Property(await harness.CallAsync("get_dynamic_properties", ("handle", d.Insert)), "Size")["value"]
            );
        }

        [Fact]
        public async Task set_dynamic_property_on_several_block_references_counts_only_those_that_have_the_property()
        {
            string sign = null;
            Drawn d = Save(() =>
            {
                DxfDatabase database = DynamicBlockDrawings.Door(out _);
                DynamicBlockDrawings.Sign(out sign, database);
                return database;
            });
            await using McpHarness harness = await Start(d);

            JsonNode done = await harness.CallAsync(
                "set_dynamic_property",
                ("handles", new[] { d.Insert, sign }),
                ("name", "Visibility1"),
                ("value", "Tick")
            );

            Assert.Equal(1, (int)done["changed"]);
            Assert.Equal(new[] { sign }, done["handles"].AsArray().Select(h => (string)h).ToArray());
            Assert.Equal(
                "Tick",
                (string)
                    Property(await harness.CallAsync("get_dynamic_properties", ("handle", sign)), "Visibility1")[
                        "value"
                    ]
            );
            Near(
                900,
                Property(await harness.CallAsync("get_dynamic_properties", ("handle", d.Insert)), "Width")["value"]
            );
        }
    }
}
