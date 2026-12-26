using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The drawing's units are those of the palette: what a program gives (<see cref="CadPropertyEditor.Set"/>, MCP, Remote, a
    /// plugin) is a bare number in degrees whatever AUNITS is, and what the palette shows, typed back, is the value shown.
    /// </summary>
    public class PropertiesUnitsProgramTests
    {
        private static string Shown(CadDocument document, DxfEntity entity, string label) =>
            CadProperties
                .Describe(document, null, new[] { entity.Handle })
                .Groups.SelectMany(g => g.Rows)
                .Single(r => r.Label == label)
                .Value;

        private static void Ok(CadEditResult result) => Assert.True(result.Succeeded, result.Message);

        private static DxfArc Arc(CadDocument document)
        {
            var arc = new DxfArc
            {
                Center = new GeoPoint3(0, 0, 0),
                Radius = 10,
                StartAngle = 0.5,
                EndAngle = 2.0,
            };
            document.Database.ModelSpace.AppendEntity(arc);
            return arc;
        }

        [Theory]
        [InlineData(2)]
        [InlineData(3)]
        public void A_bare_number_a_program_gives_an_angle_row_is_degrees(short aunits)
        {
            CadDocument document = Blank();
            document.Database.Aunits = aunits;
            DxfArc arc = Arc(document);

            Ok(CadPropertyEditor.Set(document, new[] { arc.Handle }, "Start angle", "90"));

            Assert.Equal(Math.PI / 2.0, arc.StartAngle, 9);
        }

        [Theory]
        [InlineData(2)]
        [InlineData(3)]
        public void The_rotation_edit_text_gives_is_degrees_whatever_the_drawings_angle_units(short aunits)
        {
            CadDocument document = Blank();
            document.Database.Aunits = aunits;
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
                TextString = "a",
            };
            document.Database.ModelSpace.AppendEntity(text);

            CadMake.Run(document, "edit_text", new CadMakeArgs().Set("handle", text.Handle).Set("rotation", 30.0));

            Assert.Equal(Math.PI / 6.0, text.Rotation, 9);
        }

        [Fact]
        public void The_mode_rows_of_an_attribute_definition_are_set_in_the_block_editor_too()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-ATTDEF", Enter, "TAG", "Prompt", "Value", "0,0", "2.5", "0");
            string handle = All<DxfAttributeDefinition>(document.ModelSpace).Single().Handle;
            Pdo1DrawOrderDisplayTests.MakeBlock(session, "B", CadBlockObjectAction.Delete, false, handle);
            Run(session, "-BEDIT", "B");
            DxfAttributeDefinition edited = All<DxfAttributeDefinition>(document.WorkingSpace).Single();

            foreach (string label in new[] { "Verify", "Preset", "Lock position" })
            {
                Ok(CadPropertyEditor.Set(document, new[] { edited.Handle }, label, "Yes"));
                Assert.Equal("Yes", Shown(document, document.FindEntity(edited.Handle), label));
            }

            Run(session, "BCLOSE", "S");

            DxfAttributeDefinition saved = document.Database.BlockTable["B"].OfType<DxfAttributeDefinition>().Single();
            Assert.True(saved.Verifiable);
            Assert.True(saved.Preset);
            Assert.True(saved.LockPositionInBlock);
        }

        [Fact]
        public void The_end_of_a_whole_ellipse_typed_as_shown_leaves_it_whole()
        {
            CadDocument document = Blank();
            document.Database.Aunits = 3;
            document.Database.Auprec = 4;
            var ellipse = new DxfEllipse(
                new GeoPoint3(0, 0, 0),
                GeoVector3.ZAxis,
                new GeoVector3(10, 0, 0),
                0.5,
                0,
                2 * Math.PI
            );
            document.Database.ModelSpace.AppendEntity(ellipse);
            Assert.Equal("6.2832r", Shown(document, ellipse, "End angle"));

            Ok(CadPropertyEditor.Set(document, new[] { ellipse.Handle }, "End angle", "6.2832r"));

            Assert.True(ellipse.Closed, "end " + ellipse.EndAngle.ToString(CultureInfo.InvariantCulture));
        }

        [Theory]
        [InlineData(2, "=3+4")]
        [InlineData(2, "3,5")]
        [InlineData(2, "14mm")]
        [InlineData(4, "=3+4")]
        [InlineData(4, "3,5")]
        [InlineData(4, "14mm")]
        [InlineData(2, "*VARIES*")]
        public void What_is_no_number_is_refused_and_moves_nothing(short lunits, string typed)
        {
            CadDocument document = Blank();
            document.Database.Lunits = lunits;
            var line = new DxfLine(new GeoPoint3(1, 2, 0), new GeoPoint3(3, 4, 0));
            document.Database.ModelSpace.AppendEntity(line);

            CadEditResult result = CadPropertyEditor.SetTyped(document, new[] { line.Handle }, "End X", typed);

            Assert.False(result.Succeeded);
            Assert.Equal(3.0, line.EndPoint.X);
        }

        [Fact]
        public void A_plain_value_that_says_what_a_dimension_has_writes_no_override_in_architectural_units()
        {
            CadDocument document = Blank();
            document.Database.Lunits = 4;
            CadCommandSession session = Session(document);
            Run(session, "DIMLINEAR", P(0, 0), P(30, 0), P(15, 10));
            DxfDimension dimension = All<DxfDimension>(document.ModelSpace).Single();
            string plain = dimension.Dimasz.ToString("0.0000", CultureInfo.InvariantCulture);

            Ok(CadPropertyEditor.Set(document, new[] { dimension.Handle }, "Arrow size", plain));

            Assert.Null(All<DxfDimension>(document.ModelSpace).Single().GetXDataForApplication("ACAD"));
        }

        // One direction written two ways: S 90d E is N 90d E, and 6.3r, past a whole turn once rounded, is the 0.0r shown.
        private static bool SameDirection(string shown, string again, int aunits)
        {
            if (!CadUnits.TryAngle(shown, aunits, out double a) || !CadUnits.TryAngle(again, aunits, out double b))
            {
                return false;
            }

            return a >= 2 * Math.PI ? b < 0.05 : Math.Abs(a - b) < 1E-9;
        }

        [Theory]
        [InlineData(1, 0)]
        [InlineData(2, 1)]
        [InlineData(3, 2)]
        [InlineData(4, 3)]
        [InlineData(5, 4)]
        public void What_the_palette_shows_typed_back_shows_the_same(short lunits, short aunits)
        {
            var random = new Random(1000 + lunits);
            var wrong = new List<string>();

            for (int n = 0; n < 400; n++)
            {
                CadDocument document = Blank();
                DxfDatabase database = document.Database;
                database.Lunits = lunits;
                database.Aunits = aunits;
                database.Luprec = (short)random.Next(0, 9);
                database.Auprec = (short)random.Next(0, 9);
                database.Angbase = n % 2 == 0 ? 0.0 : random.NextDouble() * 2 * Math.PI;
                database.Angdir = n % 3 == 0;
                double x = (random.NextDouble() - 0.5) * Math.Pow(10, random.Next(0, 5));
                var line = new DxfLine(new GeoPoint3(x, -x / 7, 0), new GeoPoint3(x + 14.5, 3, 0))
                {
                    LinetypeScale = 0.01 + random.NextDouble() * 100,
                };
                database.ModelSpace.AppendEntity(line);
                DxfArc arc = Arc(document);
                arc.StartAngle = random.NextDouble() * 2 * Math.PI;

                var ellipse = new DxfEllipse(
                    new GeoPoint3(0, 0, 0),
                    GeoVector3.ZAxis,
                    new GeoVector3(10, 0, 0),
                    0.5,
                    0.1 + random.NextDouble(),
                    2.0 + random.NextDouble() * 4
                );
                database.ModelSpace.AppendEntity(ellipse);
                var text = new DxfDBText
                {
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 2.5,
                    TextString = "a",
                    Rotation = random.NextDouble() * 2 * Math.PI,
                    Oblique = (random.NextDouble() - 0.5) * 2.0,
                };
                database.ModelSpace.AppendEntity(text);
                var words = new DxfMText
                {
                    Location = new GeoPoint3(0, 0, 0),
                    TextHeight = 2.5,
                    Contents = "a",
                    Rotation = random.NextDouble() * 2 * Math.PI,
                };
                database.ModelSpace.AppendEntity(words);

                foreach (
                    (DxfEntity entity, string label) in new (DxfEntity, string)[]
                    {
                        (ellipse, "Start angle"),
                        (ellipse, "End angle"),
                        (text, "Rotation"),
                        (text, "Obliquing"),
                        (words, "Rotation"),
                        (line, "Start X"),
                        (line, "Start Y"),
                        (line, "End X"),
                        (line, "Linetype scale"),
                        (arc, "Start angle"),
                        (arc, "Radius"),
                    }
                )
                {
                    string shown = Shown(document, entity, label);

                    // A factor that rounds to nought is no factor.
                    if (label == "Linetype scale" && double.Parse(shown, CultureInfo.InvariantCulture) == 0.0)
                    {
                        continue;
                    }

                    CadEditResult result = CadPropertyEditor.SetTyped(document, new[] { entity.Handle }, label, shown);
                    string again = result.Succeeded ? Shown(document, entity, label) : result.Message;

                    if (again != shown && !SameDirection(shown, again, aunits))
                    {
                        wrong.Add(
                            $"{label} LUPREC {database.Luprec} AUPREC {database.Auprec} ANGBASE {database.Angbase:R} ANGDIR {database.Angdir}: {shown} -> {again}"
                        );
                    }
                }
            }

            Assert.True(wrong.Count == 0, wrong.Count + ": " + string.Join(" | ", wrong.Take(8)));
        }
    }
}
