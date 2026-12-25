using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using ModelContextProtocol.Protocol;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>A constrained block made, read back and set with the keys of the dynamic block tools alone.</summary>
    public class McpConstraintParameterTests
    {
        private const double Tol = 0.01;

        // A block PLATE of a closed rectangle 100 by 50 and a circle of radius 10 in its middle.
        private static string Plate()
        {
            var database = new DxfDatabase("AC1032") { Insunits = DxfUnits.Millimeters };
            var block = new DxfBlockTableRecord { Name = "PLATE", Units = DxfUnits.Millimeters };
            database.BlockTable.Add(block);
            var outline = new DxfPolyline { Closed = true };
            outline.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            outline.AddVertexAt(1, new GeoPoint2(100, 0), 0, 0, 0);
            outline.AddVertexAt(2, new GeoPoint2(100, 50), 0, 0, 0);
            outline.AddVertexAt(3, new GeoPoint2(0, 50), 0, 0, 0);
            block.AppendEntity(outline);
            block.AppendEntity(new DxfCircle(new GeoPoint3(50, 25, 0), GeoVector3.ZAxis, 10));
            string path = System.IO.Path.Combine(TestFolder.Make("mcpheld"), "plate.dxf");
            CadDocument.From(database, "plate.dxf").SaveAs(path);
            return path;
        }

        private static JsonNode Json(string text) => JsonNode.Parse(text.Replace('\'', '"'));

        private static Task<McpHarness> Start() => McpHarness.StartAsync(new McpOptions { File = Plate() });

        private static async Task<JsonNode> Define(McpHarness harness)
        {
            string sides = string.Join(
                ", ",
                Enumerable
                    .Range(0, 4)
                    .Select(i =>
                        "{'type': '"
                        + (i % 2 == 0 ? "horizontal" : "vertical")
                        + "', 'on': [{'entity': 0, 'segment': "
                        + i
                        + "}]}"
                    )
            );
            return await harness.CallAsync(
                "define_dynamic_block",
                ("block", "PLATE"),
                ("constraints", Json("[" + sides + "]")),
                (
                    "constraintParameters",
                    Json(
                        "[{'type': 'horizontal', 'name': 'Width', 'on': [{'entity': 0, 'vertex': 0}, {'entity': 0, 'vertex': 1}], 'offset': -20, 'expression': 'Gap*10'},"
                            + "{'type': 'radial', 'name': 'Hole', 'on': [{'entity': 1}], 'valueSet': {'values': [5, 10, 15]}}]"
                    )
                ),
                ("userParameters", Json("[{'type': 'distance', 'name': 'Gap', 'value': 10}]"))
            );
        }

        private static async Task<string> Place(McpHarness harness) =>
            (string)
                (
                    await harness.CallAsync(
                        "insert_block_with_attributes",
                        ("name", "PLATE"),
                        ("at", new[] { 0.0, 0.0 })
                    )
                )["handle"];

        private static async Task<double> Right(McpHarness harness, string insert) =>
            (double)(await harness.CallAsync("bounds", ("handles", new[] { insert })))["rows"][0]["box"][2];

        [Fact]
        public async Task A_constrained_block_is_made_read_back_and_each_parameter_set()
        {
            await using McpHarness harness = await Start();

            JsonNode made = await Define(harness);

            Assert.Equal(new[] { "Width", "Hole", "Gap" }, made["properties"].AsArray().Select(p => (string)p));
            JsonNode read = (await harness.CallAsync("get_block", ("name", "PLATE")))["dynamic"];
            // The library joins the sides of a polyline by Coincident constraints, as AutoCAD does.
            string[] types = read["constraints"].AsArray().Select(c => (string)c["type"]).ToArray();
            Assert.Equal(2, types.Count(t => t == "horizontal"));
            Assert.Equal(2, types.Count(t => t == "vertical"));
            Assert.Equal(4, types.Count(t => t == "coincident"));
            JsonNode width = read["constraintParameters"][0];
            Assert.Equal("horizontal", (string)width["type"]);
            Assert.Equal("Gap*10", (string)width["expression"]);
            Assert.Equal(100.0, (double)width["value"], 3);
            Assert.Equal("distance", (string)read["userParameters"][0]["type"]);

            string insert = await Place(harness);
            await harness.CallAsync(
                "set_dynamic_property",
                ("handles", new[] { insert }),
                ("name", "Gap"),
                ("value", "15")
            );
            Assert.InRange(await Right(harness, insert), 150 - Tol, 150 + Tol);
            await harness.CallAsync(
                "set_dynamic_property",
                ("handles", new[] { insert }),
                ("name", "Hole"),
                ("value", "15")
            );
            JsonNode properties = (await harness.CallAsync("get_dynamic_properties", ("handle", insert)))["properties"];
            Assert.Equal(15.0, (double)properties.AsArray().Single(p => (string)p["name"] == "Hole")["value"], 3);

            // Width is worked out from Gap, so it is not set by itself.
            await harness.FailAsync(
                "set_dynamic_property",
                ("handles", new[] { insert }),
                ("name", "Width"),
                ("value", "200")
            );
        }

        [Fact]
        public async Task The_parameters_of_a_block_are_changed_and_removed_by_name()
        {
            await using McpHarness harness = await Start();
            await Define(harness);

            JsonNode changed = await harness.CallAsync(
                "edit_dynamic_block",
                ("block", "PLATE"),
                (
                    "changes",
                    Json(
                        "[{'op': 'change', 'name': 'Width', 'expression': '120', 'rename': 'Length'},"
                            + "{'op': 'change', 'name': 'Gap', 'value': 'Length/10', 'description': 'A tenth'},"
                            + "{'op': 'remove', 'name': 'Hole'},"
                            + "{'op': 'add', 'userParameter': {'type': 'string', 'name': 'Mark', 'value': 'P1'}},"
                            + "{'op': 'add', 'constraintParameter': {'type': 'diameter', 'name': 'Bore', 'on': [{'entity': 1}]}},"
                            + "{'op': 'remove', 'constraint': 0}]"
                    )
                )
            );

            JsonNode read = changed["dynamic"];
            Assert.Equal(
                new[] { "Length", "Bore" },
                read["constraintParameters"].AsArray().Select(p => (string)p["name"])
            );
            Assert.Equal(120.0, (double)read["constraintParameters"][0]["value"], 3);
            Assert.Equal(new[] { "Gap", "Mark" }, read["userParameters"].AsArray().Select(p => (string)p["name"]));
            Assert.Equal("Length/10", (string)read["userParameters"][0]["expression"]);
            Assert.Equal(7, read["constraints"].AsArray().Count);
        }

        [Fact]
        public async Task What_get_block_tells_is_taken_back_and_makes_the_same_block()
        {
            await using McpHarness harness = await Start();
            await Define(harness);
            await harness.CallAsync(
                "edit_dynamic_block",
                ("block", "PLATE"),
                (
                    "changes",
                    Json(
                        "[{'op': 'add', 'userParameter': {'type': 'distance', 'name': 'Half', 'value': 'Width/2', 'showProperties': false}},"
                            + "{'op': 'add', 'userParameter': {'type': 'string', 'name': 'Mark', 'value': 'P1'}},"
                            + "{'op': 'add', 'userParameter': {'type': 'angle', 'name': 'Slope', 'value': 30}},"
                            + "{'op': 'change', 'name': 'Hole', 'showProperties': false}]"
                    )
                )
            );
            JsonNode read = (await harness.CallAsync("get_block", ("name", "PLATE")))["dynamic"];

            await harness.CallAsync(
                "define_dynamic_block",
                ("block", "PLATE"),
                ("constraints", read["constraints"].DeepClone()),
                ("constraintParameters", read["constraintParameters"].DeepClone()),
                ("userParameters", read["userParameters"].DeepClone()),
                ("replace", true)
            );

            JsonNode again = (await harness.CallAsync("get_block", ("name", "PLATE")))["dynamic"];
            Assert.Equal(8, read["constraints"].AsArray().Count);
            Assert.Equal(
                read["constraints"].AsArray().Select(c => c.ToJsonString()).OrderBy(c => c, StringComparer.Ordinal),
                again["constraints"].AsArray().Select(c => c.ToJsonString()).OrderBy(c => c, StringComparer.Ordinal)
            );
            Assert.Equal(read["constraintParameters"].ToJsonString(), again["constraintParameters"].ToJsonString());
            Assert.Equal(read["userParameters"].ToJsonString(), again["userParameters"].ToJsonString());
            Assert.Contains("Width/2", again["userParameters"].ToJsonString());
        }

        // A block ARM of two lines from (0, 0), 100 long and at 45 degrees, and an arc about (200, 0).
        private static string Arm()
        {
            var database = new DxfDatabase("AC1032") { Insunits = DxfUnits.Millimeters };
            var block = new DxfBlockTableRecord { Name = "ARM", Units = DxfUnits.Millimeters };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(70, 70, 0)));
            block.AppendEntity(new DxfArc(new GeoPoint3(200, 0, 0), 30, 0, Math.PI / 2));
            string path = System.IO.Path.Combine(TestFolder.Make("mcpheld"), "arm.dxf");
            CadDocument.From(database, "arm.dxf").SaveAs(path);
            return path;
        }

        [Fact]
        public async Task Each_kind_of_constraint_parameter_tells_what_it_is_on()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = Arm() });
            JsonNode held = Json(
                "[{'type': 'horizontal', 'name': 'Base', 'on': [{'entity': 0, 'at': 'end'}, {'entity': 0, 'at': 'start'}]},"
                    + "{'type': 'angular', 'name': 'Turn', 'on': [{'entity': 0, 'at': 'start'}, {'entity': 0, 'at': 'end'}, {'entity': 1, 'at': 'end'}]},"
                    + "{'type': 'aligned', 'name': 'Arm', 'on': [{'entity': 1, 'at': 'start'}, {'entity': 1, 'at': 'end'}]},"
                    + "{'type': 'vertical', 'name': 'Rise', 'on': [{'entity': 2, 'at': 'centre'}, {'entity': 2, 'at': 'end'}]}]"
            );

            await harness.CallAsync(
                "define_dynamic_block",
                ("block", "ARM"),
                (
                    "constraints",
                    Json(
                        "[{'type': 'coincident', 'on': [{'entity': 0, 'at': 'start'}, {'entity': 1, 'at': 'start'}]}, {'type': 'fix', 'on': [{'entity': 0, 'at': 'start'}]}, {'type': 'horizontal', 'on': [{'entity': 0}]}]"
                    )
                ),
                ("constraintParameters", held.DeepClone())
            );

            JsonNode read = (await harness.CallAsync("get_block", ("name", "ARM")))["dynamic"]["constraintParameters"];
            Assert.Equal(
                held.AsArray().Select(h => h["on"].ToJsonString()),
                read.AsArray().Select(h => h["on"]?.ToJsonString())
            );
        }

        [Theory]
        [InlineData("{'values': [45, 90, 135]}")]
        [InlineData("{'minimum': 15, 'maximum': 90, 'increment': 15}")]
        public async Task An_angle_of_a_list_or_of_steps_is_read_and_defined_again(string set)
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = Arm() });
            await harness.CallAsync(
                "define_dynamic_block",
                ("block", "ARM"),
                (
                    "constraints",
                    Json(
                        "[{'type': 'coincident', 'on': [{'entity': 0, 'at': 'start'}, {'entity': 1, 'at': 'start'}]}, {'type': 'fix', 'on': [{'entity': 0, 'at': 'start'}]}, {'type': 'horizontal', 'on': [{'entity': 0}]}]"
                    )
                ),
                (
                    "constraintParameters",
                    Json(
                        "[{'type': 'angular', 'name': 'Turn', 'on': [{'entity': 0, 'at': 'start'}, {'entity': 0, 'at': 'end'}, {'entity': 1, 'at': 'end'}], 'valueSet': "
                            + set
                            + "}]"
                    )
                )
            );
            JsonNode read = (await harness.CallAsync("get_block", ("name", "ARM")))["dynamic"];
            JsonNode held = read["constraintParameters"];
            Assert.NotNull(held[0]["valueSet"]);

            await harness.CallAsync(
                "define_dynamic_block",
                ("block", "ARM"),
                ("constraints", read["constraints"].DeepClone()),
                ("constraintParameters", held.DeepClone()),
                ("replace", true)
            );

            JsonNode again = (await harness.CallAsync("get_block", ("name", "ARM")))["dynamic"]["constraintParameters"];
            Assert.Equal(held.ToJsonString(), again.ToJsonString());
        }

        [Fact]
        public async Task A_replace_of_a_block_whose_table_reads_a_parameter_keeps_its_sides_joined()
        {
            await using McpHarness harness = await Start();
            await Define(harness);
            const string Table =
                "{'op': 'add', 'table': {'columns': ['Gap', 'Hole'], 'rows': [[10, 5], [15, 10]], 'location': [0, -40]}}";
            await harness.CallAsync("edit_dynamic_block", ("block", "PLATE"), ("changes", Json("[" + Table + "]")));
            string insert = await Place(harness);

            await harness.CallAsync(
                "define_dynamic_block",
                ("block", "PLATE"),
                (
                    "constraints",
                    Json(
                        "[{'type': 'horizontal', 'on': [{'entity': 0, 'segment': 0}]}, {'type': 'vertical', 'on': [{'entity': 0, 'segment': 1}]}, {'type': 'horizontal', 'on': [{'entity': 0, 'segment': 2}]}, {'type': 'vertical', 'on': [{'entity': 0, 'segment': 3}]}]"
                    )
                ),
                (
                    "constraintParameters",
                    Json(
                        "[{'type': 'horizontal', 'name': 'Wide', 'on': [{'entity': 0, 'vertex': 0}, {'entity': 0, 'vertex': 1}]}]"
                    )
                ),
                ("replace", true)
            );

            JsonNode read = (await harness.CallAsync("get_block", ("name", "PLATE")))["dynamic"];
            Assert.Equal(4, read["constraints"].AsArray().Count(c => (string)c["type"] == "coincident"));
            Assert.Null(read["table"]);
            await harness.CallAsync(
                "set_dynamic_property",
                ("handles", new[] { insert }),
                ("name", "Wide"),
                ("value", "150")
            );
            Assert.InRange(await Right(harness, insert), 150 - Tol, 150 + Tol);
        }

        [Fact]
        public async Task Two_points_are_held_level_and_the_table_of_a_constraint_parameter_is_changed()
        {
            await using McpHarness harness = await McpHarness.StartAsync(new McpOptions { File = Arm() });
            await harness.CallAsync(
                "define_dynamic_block",
                ("block", "ARM"),
                (
                    "constraints",
                    Json(
                        "[{'type': 'fix', 'on': [{'entity': 1, 'at': 'start'}]}, {'type': 'horizontal', 'on': [{'entity': 1, 'at': 'start'}, {'entity': 0, 'at': 'end'}]}]"
                    )
                ),
                (
                    "constraintParameters",
                    Json(
                        "[{'type': 'horizontal', 'name': 'Reach', 'on': [{'entity': 1, 'at': 'start'}, {'entity': 0, 'at': 'end'}]}]"
                    )
                ),
                ("table", Json("{'columns': ['Reach'], 'rows': [[100], [150]], 'location': [0, -40]}"))
            );

            JsonNode changed = await harness.CallAsync(
                "edit_dynamic_block",
                ("block", "ARM"),
                (
                    "changes",
                    Json(
                        "[{'op': 'change', 'table': {'columns': ['Reach'], 'rows': [[100], [160]], 'location': [0, -40]}}]"
                    )
                )
            );

            Assert.Equal(160.0, (double)changed["dynamic"]["table"]["rows"][1][0], 6);
            Assert.Equal(2, changed["dynamic"]["constraints"][1]["on"].AsArray().Count);
        }

        [Fact]
        public async Task Grips_of_a_change_are_a_whole_number_from_0_to_2()
        {
            await using McpHarness harness = await Start();
            await Define(harness);

            string refused = await harness.FailAsync(
                "edit_dynamic_block",
                ("block", "PLATE"),
                ("changes", Json("[{'op': 'change', 'name': 'Width', 'grips': 1.7}]"))
            );

            Assert.Contains("grips is 0, 1 or 2", refused);
        }

        [Theory]
        [InlineData("[{'type': 'symmetric', 'on': [{'entity': 0}]}]", "has the type symmetric")]
        [InlineData("[{'type': 'horizontal', 'on': [{'entity': 7}]}]", "names the entity 7")]
        [InlineData("[{'type': 'horizontal', 'on': [{'entity': 1, 'vertex': 0}]}]", "of a polyline")]
        [InlineData("[{'type': 'horizontal', 'onn': []}]", "unknown key onn")]
        public async Task A_constraint_refused_is_said_in_words_and_nothing_changes(string constraints, string said)
        {
            await using McpHarness harness = await Start();

            string refused = await harness.FailAsync(
                "define_dynamic_block",
                ("block", "PLATE"),
                ("constraints", Json(constraints))
            );

            Assert.Contains(said, refused);
            Assert.Null((await harness.CallAsync("get_block", ("name", "PLATE")))["dynamic"]);
        }

        [Fact]
        public async Task test_block_takes_the_parameters_by_name()
        {
            await using McpHarness harness = await Start();
            await Define(harness);

            var tried = await harness.CallRawAsync(
                "test_block",
                ("block", "PLATE"),
                ("values", Json("[{'Gap': 10}, {'Gap': 20}]"))
            );
            string answer = string.Join("\n", tried.Content.OfType<TextContentBlock>().Select(t => t.Text));

            Assert.Contains("200", answer);
        }
    }
}
