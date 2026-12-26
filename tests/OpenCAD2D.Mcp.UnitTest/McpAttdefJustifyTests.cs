using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// An attribute definition added with a justification and a rotation (M2): the words of each insert stand about the point the
    /// definition names, as a text added with justify does, so a grid bubble holds "1", "10" and "A1'" on its centre.
    /// </summary>
    public class McpAttdefJustifyTests
    {
        public static IEnumerable<object[]> Modes => new[] { new object[] { "file" }, new object[] { "app" } };

        /// <summary>
        /// Defines the block BUBBLE: a circle of radius 2 about (0, 0) and an attribute NAME 20 high at (0, 0) with the justification
        /// and the rotation, the circle smaller than the words so that the box of an insert is the box of its words.
        /// </summary>
        private static async Task DefineBubble(Bench bench, string justify, double? rotation)
        {
            string circle = await bench.Add("add_circle", ("center", new[] { 0.0, 0.0 }), ("radius", 2.0));
            var arguments = new List<(string, object)>
            {
                ("tag", "NAME"),
                ("at", new[] { 0.0, 0.0 }),
                ("height", 20.0),
                ("default_value", "?"),
            };

            if (justify != null)
            {
                arguments.Add(("justify", justify));
            }

            if (rotation != null)
            {
                arguments.Add(("rotation", rotation.Value));
            }

            string name = await bench.Add("add_attribute_definition", arguments.ToArray());
            await bench.Call(
                "define_block",
                ("name", "BUBBLE"),
                ("base_point", new[] { 0.0, 0.0 }),
                ("handles", new[] { circle, name }),
                ("source", "delete")
            );
        }

        /// <summary>The box the words would take about the point, as measure_text gives it: the box add_text with the same justify makes.</summary>
        private static async Task<double[]> Measured(Bench bench, double x, double y, string value, double rotation)
        {
            JsonNode box = (
                await bench.Call(
                    "measure_text",
                    ("text", value),
                    ("at", new[] { x, y }),
                    ("height", 20.0),
                    ("rotation", rotation),
                    ("justify", "mc")
                )
            )["box"];
            return new[] { (double)box[0], (double)box[1], (double)box[2], (double)box[3] };
        }

        private static async Task<double[]> InsertBox(Bench bench, double x, double y, string value)
        {
            string insert = await bench.Add(
                "insert_block_with_attributes",
                ("name", "BUBBLE"),
                ("at", new[] { x, y }),
                ("values", new Dictionary<string, string> { ["NAME"] = value })
            );
            JsonNode box = (await bench.Call("bounds", ("handles", new[] { insert })))["rows"][0]["box"];
            return new[] { (double)box[0], (double)box[1], (double)box[2], (double)box[3] };
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task An_attribute_with_justify_mc_stands_on_the_centre_of_the_circle_whatever_its_words(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            await DefineBubble(bench, "MC", null);
            double width = 0.0;

            foreach ((string value, double x) in new[] { ("1", 1000.0), ("10", 2000.0), ("A1'", 3000.0) })
            {
                double[] box = await InsertBox(bench, x, 500.0, value);
                // Arial (the file bench's Standard) has the ink of the A reach 3 units of 1466 left of the pen, and AutoCAD centres
                // the ink: the pen's span begins half of that further on.
                double ink = mode == "file" && value[0] == 'A' ? 20.0 * 3.0 / 1466.0 / 2.0 : 0.0;
                Assert.Equal(x + ink, (box[0] + box[2]) / 2.0, 2);
                Assert.Equal(await Measured(bench, x, 500.0, value, 0.0), box, new BoxComparer());
                Assert.True(box[2] - box[0] > width, value + " is wider than the words before it.");
                width = box[2] - box[0];
            }
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task An_attribute_with_a_rotation_of_90_degrees_stands_upright_about_the_same_point(string mode)
        {
            await using Bench bench = await Bench.Start(mode);
            await DefineBubble(bench, "MC", 90.0);

            double[] box = await InsertBox(bench, 1000.0, 500.0, "1234");

            Assert.Equal(await Measured(bench, 1000.0, 500.0, "1234", 90.0), box, new BoxComparer());
            Assert.True(box[3] - box[1] > box[2] - box[0], "Four digits turned a quarter stand taller than wide.");
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task An_attribute_with_no_justify_still_starts_at_its_point_and_the_justify_is_one_of_the_texts(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            await DefineBubble(bench, null, null);

            double[] box = await InsertBox(bench, 1000.0, 500.0, "10");

            Assert.True(box[0] < 1000.0 + 0.5 && box[2] > 1000.0 + 5.0, "The words start at the point and run right.");
            Assert.Contains(
                "justification",
                await bench.Fail(
                    "add_attribute_definition",
                    ("tag", "X"),
                    ("at", new[] { 0.0, 0.0 }),
                    ("height", 5.0),
                    ("justify", "sideways")
                )
            );
        }

        [Fact]
        public async Task The_justification_and_the_rotation_of_an_attribute_survive_a_write_and_a_read_of_the_dxf()
        {
            string folder = TestFolder.Make("attdef-justify");
            string dxf = Path.Combine(folder, "bubble.dxf");
            await using (Bench bench = await Bench.Start("file"))
            {
                await DefineBubble(bench, "MC", 90.0);
                await InsertBox(bench, 1000.0, 500.0, "A1'");
                await bench.Call("save_as", ("path", dxf));
            }

            DxfDatabase database = DxfDatabase.Parse(File.ReadAllText(dxf));
            DxfAttributeDefinition definition = database.BlockTable["BUBBLE"].OfType<DxfAttributeDefinition>().Single();
            Assert.Equal(DxfAttachmentPoint.MiddleCenter, definition.Justify);
            Assert.Equal(0.0, definition.AlignmentPoint.X, 3);
            Assert.Equal(0.0, definition.AlignmentPoint.Y, 3);
            Assert.Equal(Math.PI / 2.0, definition.Rotation, 5);

            DxfBlockReference insert = database.ModelSpace.OfType<DxfBlockReference>().Single();
            DxfAttributeReference attribute = insert.AttributeCollection.Single();
            Assert.Equal("A1'", attribute.TextString);
            Assert.Equal(DxfAttachmentPoint.MiddleCenter, attribute.Justify);
            Assert.Equal(1000.0, attribute.AlignmentPoint.X, 3);
            Assert.Equal(500.0, attribute.AlignmentPoint.Y, 3);
            Assert.Equal(Math.PI / 2.0, attribute.Rotation, 5);

            // Opened again, an insert of the block still stands its words on the centre.
            await using McpHarness reopened = await McpHarness.StartAsync(new McpOptions { File = dxf });
            string again = (string)
                (
                    await reopened.CallAsync(
                        "insert_block_with_attributes",
                        ("name", "BUBBLE"),
                        ("at", new[] { 3000.0, 800.0 }),
                        ("values", new Dictionary<string, string> { ["NAME"] = "10" })
                    )
                )["handle"];
            JsonNode box = (await reopened.CallAsync("bounds", ("handles", new[] { again })))["rows"][0]["box"];
            JsonNode measured = (
                await reopened.CallAsync(
                    "measure_text",
                    ("text", "10"),
                    ("at", new[] { 3000.0, 800.0 }),
                    ("height", 20.0),
                    ("rotation", 90.0),
                    ("justify", "mc")
                )
            )["box"];

            for (int i = 0; i < 4; i++)
            {
                Assert.Equal((double)measured[i], (double)box[i], 2);
            }
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task A_text_and_an_attribute_definition_give_back_their_justification_and_alignment_point(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            string centred = await bench.Add(
                "add_text",
                ("text", "MID"),
                ("at", new[] { 100.0, 50.0 }),
                ("height", 5.0),
                ("justify", "MC")
            );
            string plain = await bench.Add("add_text", ("text", "LEFT"), ("at", new[] { 10.0, 10.0 }), ("height", 5.0));
            string definition = await bench.Add(
                "add_attribute_definition",
                ("tag", "NAME"),
                ("at", new[] { 200.0, 80.0 }),
                ("height", 5.0),
                ("justify", "TR"),
                ("rotation", 90.0)
            );

            JsonNode text = (await bench.Call("get_entity", ("handle", centred)))["details"];
            Assert.Equal("MiddleCenter", (string)text["justify"]);
            Assert.Equal(100.0, (double)text["alignment"][0], 3);
            Assert.Equal(50.0, (double)text["alignment"][1], 3);
            JsonNode row = Assert.Single(await bench.Entities("TEXT"), e => (string)e["handle"] == centred);
            Assert.Equal("MiddleCenter", (string)row["geometry"]["justify"]);
            Assert.Equal(100.0, (double)row["geometry"]["alignment"][0], 3);

            JsonNode left = (await bench.Call("get_entity", ("handle", plain)))["details"];
            Assert.Null(left["alignment"]);

            JsonNode attdef = (await bench.Call("get_entity", ("handle", definition)))["details"];
            Assert.Equal("TopRight", (string)attdef["justify"]);
            Assert.Equal(200.0, (double)attdef["alignment"][0], 3);
            Assert.Equal(80.0, (double)attdef["alignment"][1], 3);
            Assert.Equal(90.0, (double)attdef["rotation"], 3);
        }

        /// <summary>Two boxes are the same where each of their four numbers agrees to 0.01 mm.</summary>
        private sealed class BoxComparer : IEqualityComparer<double[]>
        {
            public bool Equals(double[] a, double[] b) =>
                a.Length == b.Length && a.Zip(b, (x, y) => Math.Abs(x - y) <= 0.01).All(same => same);

            public int GetHashCode(double[] box) => box.Length;
        }
    }
}
