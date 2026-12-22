using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>
    /// A text added with a justification and saved as a DWG (fix3-txt1): AutoCAD draws a TEXT from its first point (group 10, the start
    /// of its baseline) and does not work it out again from the alignment point (group 11), so a TEXT whose first point was left at
    /// the point it stands about opened in AutoCAD slid right and up, whatever its justification said.
    /// </summary>
    public class McpTextJustifySavedTests
    {
        public static IEnumerable<object[]> Modes => new[] { new object[] { "file" }, new object[] { "app" } };

        private static readonly string[] Codes =
        {
            "TL",
            "TC",
            "TR",
            "ML",
            "MC",
            "MR",
            "BL",
            "BC",
            "BR",
            "center",
            "right",
            "middle",
        };

        /// <summary>
        /// How far the box of the text left on its baseline at its first point stands from the box of the justified text, along the
        /// line. The file bench's new drawing sets Standard in arial.ttf, as acadiso.dwt does; the app bench's sets txt. measure_text's
        /// box centres a text on the pen's advances; AutoCAD 2021 centres the span from min(0, ink left) to max(advance, ink right).
        /// Arial's A reaches 3 units of 1466 left of the pen, so at 10 high a centred text that starts with A, and ends in a letter
        /// inked within its advance, begins 10 x 3 / 1466 / 2 = 0.01023 further on (accoreconsole: MC "ABCDEFGHIJ" about (100,50)
        /// has group 10 x 55.76739427, the advances alone give 55.75716). "AAAA" starts exactly where its advances put it
        /// (81.36425648), for its overhangs cancel. A text held by its left or its right end is not moved.
        /// </summary>
        private static double Overhang(string mode, string justify) =>
            mode == "file" && justify is "TC" or "MC" or "BC" or "center" or "middle" ? 10.0 * 3.0 / 1466.0 / 2.0 : 0.0;

        private static double[] Moved(double[] box, double along, double rotation)
        {
            double x = along * Math.Cos(rotation * Math.PI / 180.0);
            double y = along * Math.Sin(rotation * Math.PI / 180.0);
            return new[] { box[0] + x, box[1] + y, box[2] + x, box[3] + y };
        }

        private static async Task<double[]> BoxOf(
            Bench bench,
            string words,
            double[] at,
            double rotation,
            string justify
        )
        {
            var arguments = new List<(string, object)>
            {
                ("text", words),
                ("at", at),
                ("height", 10.0),
                ("rotation", rotation),
            };

            if (justify != null)
            {
                arguments.Add(("justify", justify));
            }

            JsonNode box = (await bench.Call("measure_text", arguments.ToArray()))["box"];
            return new[] { (double)box[0], (double)box[1], (double)box[2], (double)box[3] };
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task A_justified_text_saved_as_a_DWG_holds_the_start_of_its_baseline_as_its_first_point(
            string mode
        )
        {
            string folder = TestFolder.Make("txt-justify-" + mode);
            string path = Path.Combine(folder, "texts.dwg");
            await using Bench bench = await Bench.Start(mode);
            var at = new Dictionary<string, double[]>();

            for (int i = 0; i < Codes.Length; i++)
            {
                string words = "ABC" + (char)('A' + i);
                at[words] = new[] { 100.0 + 50.0 * (i % 4), 40.0 + 40.0 * (i / 4) };
                await bench.Add(
                    "add_text",
                    ("text", words),
                    ("at", at[words]),
                    ("height", 10.0),
                    ("rotation", i % 2 == 0 ? 0.0 : 30.0),
                    ("justify", Codes[i])
                );
            }

            await bench.Call("save_as", ("path", path));
            DxfDatabase back;

            using (FileStream stream = File.OpenRead(path))
            {
                back = DwgReader.Open(stream);
            }

            DxfDBText[] read = back
                .ModelSpace.OfType<DxfDBText>()
                .OrderBy(t => t.TextString, StringComparer.Ordinal)
                .ToArray();
            Assert.Equal(Codes.Length, read.Length);

            foreach (DxfDBText text in read)
            {
                int i = text.TextString[3] - 'A';
                double rotation = i % 2 == 0 ? 0.0 : 30.0;

                // The point it stands about is kept.
                Assert.Equal(at[text.TextString][0], text.AlignmentPoint.X, 6);
                Assert.Equal(at[text.TextString][1], text.AlignmentPoint.Y, 6);

                // Held by a point other than its first, its first point is not the point it stands about.
                Assert.True(
                    Math.Abs(text.Position.X - text.AlignmentPoint.X)
                        + Math.Abs(text.Position.Y - text.AlignmentPoint.Y)
                        > 1.5,
                    Codes[i] + ": the first point is the point the words stand about"
                );

                // Left on its baseline at the first point, it takes the box the justified text takes about its point, on the side the words start from, to a thousandth of a millimetre, and
                // on the other side to the gap after the last letter, which the box of a text held by its middle or its end leaves out.
                double[] justified = Moved(
                    await BoxOf(bench, text.TextString, at[text.TextString], rotation, Codes[i]),
                    Overhang(mode, Codes[i]),
                    rotation
                );
                double[] fromFirstPoint = await BoxOf(
                    bench,
                    text.TextString,
                    new[] { text.Position.X, text.Position.Y },
                    rotation,
                    null
                );

                for (int k = 0; k < 4; k++)
                {
                    Assert.True(
                        Math.Abs(justified[k] - fromFirstPoint[k]) < (k < 2 ? 0.001 : 2.5),
                        Codes[i]
                            + ": the first point is ("
                            + text.Position.X
                            + ", "
                            + text.Position.Y
                            + ") and the box from it ["
                            + string.Join(", ", fromFirstPoint)
                            + "] is not the box about the point ["
                            + string.Join(", ", justified)
                            + "]"
                    );
                }
            }
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task An_attribute_definition_and_the_attribute_of_its_insert_are_saved_with_the_start_of_their_baseline(
            string mode
        )
        {
            string path = Path.Combine(TestFolder.Make("attdef-justify-" + mode), "bubble.dwg");
            await using Bench bench = await Bench.Start(mode);
            string circle = await bench.Add("add_circle", ("center", new[] { 0.0, 0.0 }), ("radius", 2.0));
            string name = await bench.Add(
                "add_attribute_definition",
                ("tag", "NAME"),
                ("at", new[] { 0.0, 0.0 }),
                ("height", 10.0),
                ("default_value", "?"),
                ("justify", "MC")
            );
            await bench.Call(
                "define_block",
                ("name", "BUBBLE"),
                ("base_point", new[] { 0.0, 0.0 }),
                ("handles", new[] { circle, name }),
                ("source", "delete")
            );
            await bench.Add(
                "insert_block_with_attributes",
                ("name", "BUBBLE"),
                ("at", new[] { 200.0, 100.0 }),
                ("values", new Dictionary<string, string> { ["NAME"] = "Hello" })
            );
            await bench.Call("save_as", ("path", path));
            DxfDatabase back;

            using (FileStream stream = File.OpenRead(path))
            {
                back = DwgReader.Open(stream);
            }

            DxfAttributeDefinition definition = back.BlockTable["BUBBLE"].OfType<DxfAttributeDefinition>().Single();
            DxfAttributeReference attribute = back
                .ModelSpace.OfType<DxfBlockReference>()
                .Single()
                .AttributeCollection.Single();

            foreach (DxfDBText text in new DxfDBText[] { definition, attribute })
            {
                Assert.Equal(DxfAttachmentPoint.MiddleCenter, text.Justify);
                Assert.True(
                    Math.Abs(text.Position.X - text.AlignmentPoint.X) > 1.5
                        && Math.Abs(text.Position.Y - text.AlignmentPoint.Y) > 1.5,
                    text.GetType().Name
                        + ": the first point ("
                        + text.Position.X
                        + ", "
                        + text.Position.Y
                        + ") is the point the words stand about"
                );
            }
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task A_justified_text_whose_words_are_changed_is_saved_with_the_start_of_its_new_baseline(
            string mode
        )
        {
            string path = Path.Combine(TestFolder.Make("edit-justify-" + mode), "edited.dwg");
            await using Bench bench = await Bench.Start(mode);
            string handle = await bench.Add(
                "add_text",
                ("text", "Hi"),
                ("at", new[] { 100.0, 50.0 }),
                ("height", 10.0),
                ("justify", "MC")
            );
            await bench.Call("edit_text", ("handle", handle), ("contents", "ABCDEFGHIJ"));
            await bench.Call("save_as", ("path", path));
            DxfDatabase back;

            using (FileStream stream = File.OpenRead(path))
            {
                back = DwgReader.Open(stream);
            }

            DxfDBText text = back.ModelSpace.OfType<DxfDBText>().Single();
            double[] held = Moved(
                await BoxOf(bench, "ABCDEFGHIJ", new[] { 100.0, 50.0 }, 0.0, "MC"),
                Overhang(mode, "MC"),
                0.0
            );

            if (mode == "file")
            {
                // AutoCAD 2021's own first point of this text.
                Assert.Equal(55.76739427, text.Position.X, 6);
                Assert.Equal(45.0, text.Position.Y, 6);
            }

            double[] fromFirstPoint = await BoxOf(
                bench,
                "ABCDEFGHIJ",
                new[] { text.Position.X, text.Position.Y },
                0.0,
                null
            );

            for (int k = 0; k < 4; k++)
            {
                Assert.True(
                    Math.Abs(held[k] - fromFirstPoint[k]) < (k < 2 ? 0.001 : 2.5),
                    "from the first point ("
                        + text.Position.X
                        + ", "
                        + text.Position.Y
                        + ") the box is ["
                        + string.Join(", ", fromFirstPoint)
                        + "], held ["
                        + string.Join(", ", held)
                        + "]"
                );
            }
        }

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task An_attribute_whose_value_set_attribute_changes_is_saved_with_the_start_of_its_new_baseline(
            string mode
        )
        {
            string path = Path.Combine(TestFolder.Make("set-attribute-" + mode), "attribute.dwg");
            await using Bench bench = await Bench.Start(mode);
            string name = await bench.Add(
                "add_attribute_definition",
                ("tag", "NAME"),
                ("at", new[] { 0.0, 0.0 }),
                ("height", 10.0),
                ("default_value", "?"),
                ("justify", "MC")
            );
            await bench.Call(
                "define_block",
                ("name", "BUBBLE"),
                ("base_point", new[] { 0.0, 0.0 }),
                ("handles", new[] { name }),
                ("source", "delete")
            );
            string insert = await bench.Add(
                "insert_block_with_attributes",
                ("name", "BUBBLE"),
                ("at", new[] { 200.0, 100.0 }),
                ("values", new Dictionary<string, string> { ["NAME"] = "Hi" })
            );
            await bench.Call("set_attribute", ("handle", insert), ("tag", "NAME"), ("value", "ABCDEFGHIJ"));
            await bench.Call("save_as", ("path", path));
            DxfDatabase back;

            using (FileStream stream = File.OpenRead(path))
            {
                back = DwgReader.Open(stream);
            }

            DxfAttributeReference attribute = back
                .ModelSpace.OfType<DxfBlockReference>()
                .Single()
                .AttributeCollection.Single();
            double[] held = Moved(
                await BoxOf(
                    bench,
                    "ABCDEFGHIJ",
                    new[] { attribute.AlignmentPoint.X, attribute.AlignmentPoint.Y },
                    0.0,
                    "MC"
                ),
                Overhang(mode, "MC"),
                0.0
            );

            if (mode == "file")
            {
                // As AutoCAD 2021 starts the same words about the insert's point (200,100).
                Assert.Equal(155.76739427, attribute.Position.X, 6);
                Assert.Equal(95.0, attribute.Position.Y, 6);
            }

            double[] fromFirstPoint = await BoxOf(
                bench,
                "ABCDEFGHIJ",
                new[] { attribute.Position.X, attribute.Position.Y },
                0.0,
                null
            );

            for (int k = 0; k < 4; k++)
            {
                Assert.True(
                    Math.Abs(held[k] - fromFirstPoint[k]) < (k < 2 ? 0.001 : 2.5),
                    "from the first point ("
                        + attribute.Position.X
                        + ", "
                        + attribute.Position.Y
                        + ") the box is ["
                        + string.Join(", ", fromFirstPoint)
                        + "], held ["
                        + string.Join(", ", held)
                        + "]"
                );
            }
        }
    }
}
