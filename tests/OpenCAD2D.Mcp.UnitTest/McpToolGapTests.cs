using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using ModelContextProtocol.Client;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// The gaps an agent met in the tools (package mcp9): a current dimension style, a table's cells and a layout's page setup
    /// changed by a tool, the words and the geometry of query_entities, a turned and justified MTEXT, a bulged and widened
    /// polyline, a mirrored INSERT, the lineweight units said in words, and a dump that compare_drawings finds by its name.
    /// </summary>
    public class McpToolGapTests
    {
        public static IEnumerable<object[]> Modes => new[] { new object[] { "file" }, new object[] { "app" } };

        private static async Task<JsonNode> Details(Bench bench, string handle) =>
            (await bench.Call("get_entity", ("handle", handle)))["details"];

        private static async Task<string> Description(Bench bench, string tool) =>
            (await bench.Harness.Client.ListToolsAsync()).Single(t => t.Name == tool).Description;

        private static async Task<string[]> Parameters(Bench bench, string tool) =>
            (await bench.Harness.Client.ListToolsAsync())
                .Single(t => t.Name == tool)
                .JsonSchema.GetProperty("properties")
                .EnumerateObject()
                .Select(p => p.Name)
                .ToArray();

        // ---- U01: set_current_dimension_style, edit_table, set_page_setup ----

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Set_current_dimension_style_makes_a_style_current_and_the_next_dimension_is_drawn_in_it(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            await bench.Call("add_dimension_style", ("name", "PLAN-DIM"), ("scale", 50.0));
            string before = (string)
                (await bench.Call("list_dimension_styles")).AsArray().Single(s => (bool)s["current"])["name"];

            JsonNode made = await bench.Call("set_current_dimension_style", ("name", "plan-dim"));

            Assert.Equal("PLAN-DIM", (string)made["name"]);
            Assert.Equal(
                "PLAN-DIM",
                (string)(await bench.Call("list_dimension_styles")).AsArray().Single(s => (bool)s["current"])["name"]
            );
            string dim = await bench.Add(
                "add_linear_dim",
                ("first", new[] { 0.0, 0.0 }),
                ("second", new[] { 100.0, 0.0 }),
                ("location", new[] { 50.0, 20.0 })
            );
            Assert.Equal("PLAN-DIM", (string)(await Details(bench, dim))["style"]);

            Assert.True((bool)(await bench.Call("undo"))["undone"]);
            Assert.True((bool)(await bench.Call("undo"))["undone"]);
            Assert.Equal(
                before,
                (string)(await bench.Call("list_dimension_styles")).AsArray().Single(s => (bool)s["current"])["name"]
            );
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Set_current_dimension_style_refuses_a_style_the_drawing_has_not_and_a_blank_name(string mode)
        {
            await using Bench bench = await Bench.Start(mode);

            Assert.Contains("no dimension style", await bench.Fail("set_current_dimension_style", ("name", "Nowhere")));
            Assert.Contains("needs a name", await bench.Fail("set_current_dimension_style", ("name", " ")));
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task The_new_setting_tools_are_refused_by_a_read_only_server(string mode)
        {
            await using Bench bench = await Bench.Start(mode, readOnly: true);

            Assert.Contains("--read-only", await bench.Fail("set_current_dimension_style", ("name", "Standard")));
            Assert.Contains(
                "--read-only",
                await bench.Fail("edit_table", ("handle", "2F"), ("cells", new[] { new[] { "A" } }))
            );
            Assert.Contains(
                "--read-only",
                await bench.Fail("set_page_setup", ("layout", "Layout1"), ("paper", "ISO A4"))
            );
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Edit_table_writes_the_cells_given_from_the_top_left_and_leaves_an_empty_text_alone(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            string table = await bench.Add(
                "add_table",
                ("at", new[] { 0.0, 0.0 }),
                ("columns", 2),
                ("rows", 2),
                ("cells", new[] { new[] { "TITLE" }, new[] { "KEY", "VALUE" }, new[] { "a", "1" } })
            );

            JsonNode changed = await bench.Call(
                "edit_table",
                ("handle", table),
                ("cells", new[] { new[] { "NEW TITLE" }, new[] { string.Empty, "AMOUNT" }, new[] { "b" } })
            );

            Assert.Equal(1, (int)changed["changed"]);
            Assert.Equal(table, (string)changed["handles"][0]);
            JsonNode cells = (await Details(bench, table))["cells"];
            Assert.Equal("NEW TITLE", (string)cells[0][0]);
            Assert.Equal("KEY", (string)cells[1][0]);
            Assert.Equal("AMOUNT", (string)cells[1][1]);
            Assert.Equal("b", (string)cells[2][0]);
            Assert.Equal("1", (string)cells[2][1]);

            Assert.True((bool)(await bench.Call("undo"))["undone"]);
            Assert.Equal("TITLE", (string)(await Details(bench, table))["cells"][0][0]);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Edit_table_refuses_what_is_not_a_table_cells_that_do_not_fit_and_a_locked_layer(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string line = await bench.Add("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 9.0, 0.0 }));
            await bench.Call("add_layer", ("name", "TABLES"));
            string table = await bench.Add(
                "add_table",
                ("at", new[] { 0.0, 0.0 }),
                ("columns", 2),
                ("rows", 1),
                ("layer", "TABLES")
            );

            Assert.Contains(
                "not a table",
                await bench.Fail("edit_table", ("handle", line), ("cells", new[] { new[] { "A" } }))
            );
            Assert.Contains(
                "do not fit",
                await bench.Fail("edit_table", ("handle", table), ("cells", new[] { new[] { "A", "B", "C" } }))
            );
            Assert.Contains("Give", await bench.Fail("edit_table", ("handle", table), ("cells", new string[0][])));
            await bench.Call("set_layer", ("name", "TABLES"), ("locked", true));
            Assert.Contains(
                "locked layer",
                await bench.Fail("edit_table", ("handle", table), ("cells", new[] { new[] { "A" } }))
            );
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Set_page_setup_gives_a_layout_a_new_sheet_and_turns_it(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            await bench.Call("create_layout", ("name", "Sheet1"), ("paper", "ISO A3"));

            JsonNode made = await bench.Call(
                "set_page_setup",
                ("layout", "sheet1"),
                ("paper", "ISO A4"),
                ("landscape", false)
            );

            Assert.Equal("Sheet1", (string)made["name"]);
            CadDocument snapshot = McpLayoutTests.Snapshot(bench);
            CadPlotSettings settings = CadPlotSettings.Read(snapshot, snapshot.Spaces.Single(s => s.Name == "Sheet1"));
            Assert.Equal(297.0, settings.Paper.Width, 3);
            Assert.Equal(210.0, settings.Paper.Height, 3);
            Assert.False(settings.Landscape);

            await bench.Call("set_page_setup", ("layout", "Sheet1"), ("paper", "420x297"));
            snapshot = McpLayoutTests.Snapshot(bench);
            settings = CadPlotSettings.Read(snapshot, snapshot.Spaces.Single(s => s.Name == "Sheet1"));
            Assert.Equal(420.0, settings.Paper.Width, 3);
            Assert.True(settings.Landscape);

            Assert.True((bool)(await bench.Call("undo"))["undone"]);
            snapshot = McpLayoutTests.Snapshot(bench);
            Assert.Equal(
                297.0,
                CadPlotSettings.Read(snapshot, snapshot.Spaces.Single(s => s.Name == "Sheet1")).Paper.Width,
                3
            );
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Set_page_setup_refuses_model_a_layout_the_drawing_has_not_and_a_paper_it_does_not_know(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            await bench.Call("create_layout", ("name", "Sheet1"));

            Assert.Contains(
                "not a sheet",
                await bench.Fail("set_page_setup", ("layout", "Model"), ("paper", "ISO A4"))
            );
            Assert.Contains("Nowhere", await bench.Fail("set_page_setup", ("layout", "Nowhere"), ("paper", "ISO A4")));
            Assert.Contains(
                "paper is one of",
                await bench.Fail("set_page_setup", ("layout", "Sheet1"), ("paper", "Foolscap"))
            );
        }

        // ---- U06: query_entities text and geometry ----

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Query_entities_gives_the_plain_words_of_an_mtext_as_get_entity_does(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string mtext = await bench.Add(
                "add_mtext",
                ("text", "{\\C1;Red} and plain\\Pnext line"),
                ("at", new[] { 0.0, 0.0 }),
                ("height", 2.5),
                ("width", 100.0)
            );

            string asked = (string)(await bench.Entities("MTEXT")).Single()["geometry"]["text"];

            Assert.Equal((string)(await Details(bench, mtext))["text"], asked);
            Assert.DoesNotContain("\\", asked);
            Assert.DoesNotContain("{", asked);
            Assert.Contains("Red and plain", asked);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Query_entities_describes_an_ellipse_a_spline_a_note_a_table_and_a_point_as_get_entity_does(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            var made = new Dictionary<string, string>
            {
                ["ELLIPSE"] = await bench.Add(
                    "add_ellipse",
                    ("center", new[] { 0.0, 0.0 }),
                    ("major_axis_end", new[] { 40.0, 0.0 }),
                    ("ratio", 0.5)
                ),
                ["SPLINE"] = await bench.Add(
                    "add_spline",
                    ("fit_points", new[] { new[] { 0.0, 0.0 }, new[] { 10.0, 20.0 }, new[] { 30.0, 5.0 } })
                ),
                ["MULTILEADER"] = await bench.Add(
                    "add_mleader",
                    ("arrow", new[] { 0.0, 100.0 }),
                    ("landing", new[] { 50.0, 140.0 }),
                    ("text", "NOTCH")
                ),
                ["ACAD_TABLE"] = await bench.Add(
                    "add_table",
                    ("at", new[] { 200.0, 0.0 }),
                    ("columns", 2),
                    ("rows", 1),
                    ("cells", new[] { new[] { "TITLE" } })
                ),
                ["POINT"] = await bench.Add("add_point", ("at", new[] { 5.0, 5.0 })),
            };

            JsonNode[] rows = await bench.Entities();

            foreach (KeyValuePair<string, string> item in made)
            {
                JsonNode row = rows.Single(r =>
                    string.Equals((string)r["handle"], item.Value, StringComparison.OrdinalIgnoreCase)
                );
                JsonNode geometry = row["geometry"];
                Assert.True(geometry.AsObject().Count > 0, item.Key + " has no geometry.");
                // Every key is the same but the cells of a table and the points of a leader, which a page cuts at 24.
                JsonObject whole = (await Details(bench, item.Value)).AsObject().DeepClone().AsObject();
                JsonObject asked = geometry.AsObject().DeepClone().AsObject();
                foreach (string trimmed in new[] { "cells", "points" })
                {
                    whole.Remove(trimmed);
                    asked.Remove(trimmed);
                }

                Assert.Equal(whole.ToJsonString(), asked.ToJsonString());
            }

            JsonNode ellipse = rows.Single(r => (string)r["handle"] == made["ELLIPSE"])["geometry"];
            Assert.Equal(40.0, (double)ellipse["majorRadius"], 3);
            Assert.Equal(20.0, (double)ellipse["minorRadius"], 3);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Query_entities_cuts_a_big_table_and_a_long_leader_at_24_and_get_entity_gives_them_whole(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            string table = await bench.Add("add_table", ("at", new[] { 0.0, 0.0 }), ("columns", 5), ("rows", 10));
            double[][] points = Enumerable.Range(0, 30).Select(i => new[] { i * 10.0, (i % 2) * 5.0 }).ToArray();
            string leader = await bench.Add("add_leader", ("points", points));
            JsonNode[] rows = await bench.Entities();

            JsonNode cut = rows.Single(r => (string)r["handle"] == table)["geometry"];
            JsonNode whole = await Details(bench, table);
            Assert.Equal(60, (int)cut["cellCount"]);
            Assert.Equal(60, (int)whole["cellCount"]);
            Assert.Equal(24, cut["cells"].AsArray().Sum(line => line.AsArray().Count));
            Assert.Equal(60, whole["cells"].AsArray().Sum(line => line.AsArray().Count));
            Assert.Equal(5, cut["cells"][0].AsArray().Count);
            Assert.Equal(5, cut["cells"].AsArray().Count);
            Assert.Equal((string)whole["style"], (string)cut["style"]);
            Assert.Equal(12, (int)cut["rows"]);
            Assert.Equal(5, (int)cut["columns"]);

            JsonNode shortLeader = rows.Single(r => (string)r["handle"] == leader)["geometry"];
            Assert.Equal(30, (int)shortLeader["pointCount"]);
            Assert.Equal(24, shortLeader["points"].AsArray().Count);
            Assert.Equal(30, (await Details(bench, leader))["points"].AsArray().Count);
            Assert.Equal(
                (await Details(bench, leader))["points"][23].ToJsonString(),
                shortLeader["points"][23].ToJsonString()
            );
        }

        // ---- U02: add_mtext rotation and justify ----

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Add_mtext_takes_a_rotation_in_degrees_and_an_attachment_and_measure_mtext_gives_its_box(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            double[] at = { 100.0, 50.0 };
            JsonNode measured = await bench.Call(
                "measure_mtext",
                ("text", "TURNED"),
                ("at", at),
                ("height", 5.0),
                ("rotation", 30.0),
                ("justify", "MC")
            );

            string handle = await bench.Add(
                "add_mtext",
                ("text", "TURNED"),
                ("at", at),
                ("height", 5.0),
                ("rotation", 30.0),
                ("justify", "mc")
            );

            JsonNode details = await Details(bench, handle);
            Assert.Equal(30.0, (double)details["rotation"], 3);
            Assert.Equal("MiddleCenter", (string)details["attachment"]);
            JsonNode box = (await bench.Call("bounds", ("handles", new[] { handle })))["rows"][0]["box"];

            for (int i = 0; i < 4; i++)
            {
                Assert.Equal((double)measured["box"][i], (double)box[i], 3);
            }

            string plain = await bench.Add("add_mtext", ("text", "PLAIN"), ("at", at), ("height", 5.0));
            Assert.Equal(0.0, (double)(await Details(bench, plain))["rotation"], 3);
            Assert.Equal("TopLeft", (string)(await Details(bench, plain))["attachment"]);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Add_mtext_refuses_an_attachment_it_does_not_know(string mode)
        {
            await using Bench bench = await Bench.Start(mode);

            Assert.Contains(
                "justification is one of",
                await bench.Fail(
                    "add_mtext",
                    ("text", "A"),
                    ("at", new[] { 0.0, 0.0 }),
                    ("height", 5.0),
                    ("justify", "centre")
                )
            );
            Assert.Empty(await bench.Entities("MTEXT"));
        }

        // ---- U03: add_polyline bulges and widths, add_insert scale_x/y/z ----

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Add_polyline_takes_a_bulge_and_a_start_and_end_width_for_each_vertex(string mode)
        {
            await using Bench bench = await Bench.Start(mode);

            string handle = await bench.Add(
                "add_polyline",
                ("points", new[] { new[] { 0.0, 0.0 }, new[] { 100.0, 0.0 }, new[] { 100.0, 50.0 } }),
                ("bulges", new[] { 1.0, 0.0, 0.0 }),
                ("widths", new[] { new[] { 2.0, 1.0 }, new[] { 1.0, 1.0 }, new[] { 0.0, 0.0 } })
            );

            JsonNode vertices = (await Details(bench, handle))["vertices"];
            Assert.Equal(1.0, (double)vertices[0]["bulge"], 6);
            Assert.Equal(2.0, (double)vertices[0]["startWidth"], 3);
            Assert.Equal(1.0, (double)vertices[0]["endWidth"], 3);
            Assert.Null(vertices[1]["bulge"]);
            Assert.Equal(1.0, (double)vertices[1]["startWidth"], 3);
            Assert.Null(vertices[2]["startWidth"]);

            // A bulge of 1 is a half circle on the chord, so the first side is Pi/2 times 100 long, not 100.
            Assert.Equal(Math.PI / 2.0 * 100.0 + 50.0, (double)(await Details(bench, handle))["length"], 2);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Add_polyline_refuses_bulges_and_widths_that_do_not_match_its_corners(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            double[][] two = { new[] { 0.0, 0.0 }, new[] { 100.0, 0.0 } };

            Assert.Contains(
                "one for each corner",
                await bench.Fail("add_polyline", ("points", two), ("bulges", new[] { 1.0 }))
            );
            Assert.Contains(
                "one [start, end] pair for each corner",
                await bench.Fail("add_polyline", ("points", two), ("widths", new[] { new[] { 1.0, 1.0 } }))
            );
            Assert.Contains(
                "is a [start, end] pair of lengths",
                await bench.Fail(
                    "add_polyline",
                    ("points", two),
                    ("widths", new[] { new[] { 1.0 }, new[] { 1.0, 1.0 } })
                )
            );
            Assert.Contains(
                "is a [start, end] pair of lengths",
                await bench.Fail(
                    "add_polyline",
                    ("points", two),
                    ("widths", new[] { new[] { -1.0, 1.0 }, new[] { 1.0, 1.0 } })
                )
            );
            Assert.Empty(await bench.Entities("LWPOLYLINE"));
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Add_insert_takes_a_scale_for_each_axis_and_a_mirrored_block_is_one_call(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string leg = await bench.Add("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 10.0, 0.0 }));
            await bench.Call(
                "define_block",
                ("name", "LEG"),
                ("handles", new[] { leg }),
                ("base_point", new[] { 0.0, 0.0 }),
                ("source", "delete")
            );

            string mirrored = await bench.Add(
                "add_insert",
                ("name", "LEG"),
                ("at", new[] { 100.0, 0.0 }),
                ("scale_x", -1.0)
            );
            string stretched = await bench.Add(
                "add_insert",
                ("name", "LEG"),
                ("at", new[] { 200.0, 0.0 }),
                ("scale", 2.0),
                ("scale_y", 3.0)
            );
            string uniform = await bench.Add(
                "add_insert",
                ("name", "LEG"),
                ("at", new[] { 300.0, 0.0 }),
                ("scale", 2.0)
            );

            JsonNode a = (await Details(bench, mirrored))["scale"];
            Assert.Equal(new[] { -1.0, 1.0, 1.0 }, new[] { (double)a[0], (double)a[1], (double)a[2] });
            JsonNode b = (await Details(bench, stretched))["scale"];
            Assert.Equal(new[] { 2.0, 3.0, 2.0 }, new[] { (double)b[0], (double)b[1], (double)b[2] });
            JsonNode c = (await Details(bench, uniform))["scale"];
            Assert.Equal(new[] { 2.0, 2.0, 2.0 }, new[] { (double)c[0], (double)c[1], (double)c[2] });

            // The mirrored leg runs from x = 100 back to x = 90.
            JsonNode box = (await bench.Call("bounds", ("handles", new[] { mirrored })))["rows"][0]["box"];
            Assert.Equal(90.0, (double)box[0], 3);
            Assert.Equal(100.0, (double)box[2], 3);
            JsonNode geometry = (await bench.Entities("INSERT")).Single(e => (string)e["handle"] == mirrored)[
                "geometry"
            ];
            Assert.Equal(-1.0, (double)geometry["scaleFactors"][0], 3);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Add_insert_takes_a_negative_scale_for_an_axis_and_refuses_a_scale_of_nought(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string leg = await bench.Add("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 10.0, 0.0 }));
            await bench.Call(
                "define_block",
                ("name", "LEG"),
                ("handles", new[] { leg }),
                ("base_point", new[] { 0.0, 0.0 }),
                ("source", "delete")
            );
            double[] at = { 0.0, 0.0 };

            string both = await bench.Add(
                "add_insert",
                ("name", "LEG"),
                ("at", at),
                ("scale_x", -2.0),
                ("scale_y", -3.0)
            );
            JsonNode scale = (await Details(bench, both))["scale"];
            Assert.Equal(new[] { -2.0, -3.0, 2.0 }, new[] { (double)scale[0], (double)scale[1], (double)scale[2] });

            Assert.Contains("scale_x", await bench.Fail("add_insert", ("name", "LEG"), ("at", at), ("scale_x", 0.0)));
            Assert.Contains("scale_y", await bench.Fail("add_insert", ("name", "LEG"), ("at", at), ("scale_y", 0.0)));
            Assert.Contains("scale_z", await bench.Fail("add_insert", ("name", "LEG"), ("at", at), ("scale_z", 0.0)));
            Assert.Equal(1, await bench.Count("INSERT"));
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Add_insert_with_a_uniform_scale_and_a_negative_scale_x_takes_the_size_of_x_for_z(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string leg = await bench.Add("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 10.0, 0.0 }));
            await bench.Call(
                "define_block",
                ("name", "LEG"),
                ("handles", new[] { leg }),
                ("base_point", new[] { 0.0, 0.0 }),
                ("source", "delete")
            );

            // AutoCAD's -INSERT with x -1 and y 2 gives z 1 (measured): z follows the size of x, not the uniform scale.
            string both = await bench.Add(
                "add_insert",
                ("name", "LEG"),
                ("at", new[] { 0.0, 0.0 }),
                ("scale", 2.0),
                ("scale_x", -1.0)
            );

            JsonNode scale = (await Details(bench, both))["scale"];
            Assert.Equal(new[] { -1.0, 2.0, 1.0 }, new[] { (double)scale[0], (double)scale[1], (double)scale[2] });
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Edit_table_refuses_a_row_that_is_null_and_answers_changed_0_where_no_cell_changes(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string table = await bench.Add(
                "add_table",
                ("at", new[] { 0.0, 0.0 }),
                ("columns", 2),
                ("rows", 1),
                ("cells", new[] { new[] { "TITLE" }, new[] { "KEY", "VALUE" } })
            );

            Assert.Contains(
                "cells[1] is null but the tool takes array",
                await bench.Fail("edit_table", ("handle", table), ("cells", new[] { new[] { "A" }, null }))
            );
            Assert.Equal("TITLE", (string)(await Details(bench, table))["cells"][0][0]);

            JsonNode same = await bench.Call(
                "edit_table",
                ("handle", table),
                ("cells", new[] { new[] { "TITLE" }, new[] { string.Empty, "VALUE" } })
            );
            Assert.Equal(0, (int)same["changed"]);
            Assert.Empty(same["handles"].AsArray());

            JsonNode different = await bench.Call(
                "edit_table",
                ("handle", table),
                ("cells", new[] { new[] { "TITLE" }, new[] { string.Empty, "OTHER" } })
            );
            Assert.Equal(1, (int)different["changed"]);
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Insert_block_with_attributes_takes_the_scale_of_each_axis_as_add_insert_does(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string leg = await bench.Add("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 10.0, 0.0 }));
            await bench.Call(
                "define_block",
                ("name", "LEG"),
                ("handles", new[] { leg }),
                ("base_point", new[] { 0.0, 0.0 }),
                ("source", "delete")
            );

            string mirrored = await bench.Add(
                "insert_block_with_attributes",
                ("name", "LEG"),
                ("at", new[] { 100.0, 0.0 }),
                ("scale", 2.0),
                ("scale_x", -1.0)
            );

            JsonNode scale = (await Details(bench, mirrored))["scale"];
            Assert.Equal(new[] { -1.0, 2.0, 1.0 }, new[] { (double)scale[0], (double)scale[1], (double)scale[2] });
            Assert.Contains(
                "scale_y",
                await bench.Fail(
                    "insert_block_with_attributes",
                    ("name", "LEG"),
                    ("at", new[] { 0.0, 0.0 }),
                    ("scale_y", 0.0)
                )
            );
        }

        // ---- U04: lineweight units in words ----

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task The_tools_that_read_and_give_a_lineweight_say_the_answer_is_in_hundredths_of_a_millimetre(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            await bench.Call("add_layer", ("name", "WALLS"), ("lineweight", 0.5));
            Assert.Equal(
                50,
                (int)
                    (await bench.Call("list_layers"))["layers"].AsArray().Single(l => (string)l["name"] == "WALLS")[
                        "lineWeight"
                    ]
            );

            // What answers says so in its description, and what takes a lineweight says what comes back.
            foreach (string tool in new[] { "list_layers", "get_entity" })
            {
                string description = await Description(bench, tool);
                Assert.Contains("lineWeight, in hundredths of a millimetre only", description);
                Assert.Contains("50 is 0.5 mm", description);
            }

            foreach (string tool in new[] { "add_layer", "set_layer", "set_properties" })
            {
                string parameter = (await bench.Harness.Client.ListToolsAsync())
                    .Single(t => t.Name == tool)
                    .JsonSchema.GetProperty("properties")
                    .GetProperty("lineweight")
                    .GetProperty("description")
                    .GetString();
                Assert.Contains("in hundredths of a millimetre only: 0.5 is answered as 50", parameter);
            }
        }

        // ---- U12: compare_drawings finds a dump by the name dump_drawing was given ----

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Compare_drawings_finds_a_dump_by_the_name_dump_drawing_took_with_no_extension(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            string name = "gap-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            await bench.Add("add_line", ("start", new[] { 0.0, 0.0 }), ("end", new[] { 10.0, 0.0 }));
            string path = (string)(await bench.Call("dump_drawing", ("path", name)))["path"];

            try
            {
                Assert.EndsWith(name + ".dxf", path);
                Assert.True((bool)(await bench.Call("compare_drawings", ("a", name)))["same"]);
                Assert.True((bool)(await bench.Call("compare_drawings", ("a", name + ".dxf")))["same"]);
                Assert.True((bool)(await bench.Call("compare_drawings", ("a", "current"), ("b", name)))["same"]);

                await bench.Add("add_line", ("start", new[] { 0.0, 5.0 }), ("end", new[] { 10.0, 5.0 }));
                Assert.Equal(1, (int)(await bench.Call("compare_drawings", ("a", name)))["addedCount"]);
                Assert.Contains("no file", await bench.Fail("compare_drawings", ("a", name + "-missing")));
            }
            finally
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }

        [Fact]
        public async Task The_new_tools_are_among_the_tools_a_file_server_lists()
        {
            await using Bench bench = await Bench.Start("file");

            Assert.Equal(
                new[] { "cells", "handle" },
                (await Parameters(bench, "edit_table")).OrderBy(n => n, StringComparer.Ordinal).ToArray()
            );
            Assert.Contains("bulges", await Parameters(bench, "add_polyline"));
            Assert.Contains("widths", await Parameters(bench, "add_polyline"));
            Assert.Contains("scale_x", await Parameters(bench, "add_insert"));
            Assert.Contains("rotation", await Parameters(bench, "add_mtext"));
            Assert.Contains("justify", await Parameters(bench, "add_mtext"));
        }
    }
}
