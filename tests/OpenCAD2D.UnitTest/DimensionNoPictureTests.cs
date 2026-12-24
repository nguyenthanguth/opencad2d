using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The dimensions of a file that carry no picture, drawn as the drawing opens, as AutoCAD 2021 was measured to draw them
    /// (accoreconsole): a record naming no block in model or paper space, and in a DXF an empty block whose record names no
    /// dimension style or is a 3-point angular one. Not one inside a block definition, and no other empty block.
    /// </summary>
    public sealed class DimensionNoPictureTests
    {
        public enum Without
        {
            /// <summary>No group 2 and no <c>*D</c> block.</summary>
            Name,

            /// <summary>Group 2 names a block that is not there.</summary>
            Block,

            /// <summary>The block is empty.</summary>
            Entities,

            /// <summary>The block is empty and the record has no group 3.</summary>
            EntitiesAndStyle,
        }

        /// <summary>
        /// The parts of the picture of each kind of <see cref="Dimensions"/> as the DIM commands draw it. AutoCAD 2021 draws
        /// 10, 10, 10, 11, 8, 8, 5, 12 and 10: the app's angular and jogged radius pictures leave out some definition points.
        /// </summary>
        private static readonly int[] Parts = { 10, 10, 8, 10, 8, 8, 5, 12, 8 };

        private static GeoPoint3 P(double x, double y) => new GeoPoint3(x, y, 0.0);

        /// <summary>One of each kind, the points AutoCAD's were measured with.</summary>
        private static List<DxfDimension> Dimensions(DxfDimStyleTableRecord style) =>
            new List<DxfDimension>
            {
                new DxfRotatedDimension(0.0, P(0, 200), P(100, 230), P(100, 260), "", style),
                new DxfAlignedDimension(P(150, 200), P(230, 260), P(212, 284), "", style),
                new DxfLineAngularDimension2(P(0, 0), P(100, 0), P(0, 0), P(60, 80), P(55.546, 17.738), "", style),
                new DxfPoint3AngularDimension(P(300, 200), P(380, 200), P(340, 270), P(354.763, 220.024), "", style),
                new DxfRadialDimension(P(400, 0), P(444.7213595499957, 22.36067977499789), 0.0, "", style),
                new DxfDiametricDimension(
                    P(355.2786404500042, -22.36067977499784),
                    P(444.7213595499956, 22.36067977499792),
                    0.0,
                    "",
                    style
                ),
                new DxfOrdinateDimension(true, P(500, 200), P(500, 250), "", style),
                new DxfArcDimension(P(600, 0), P(650, 0), P(550, 0), P(645, 77.94228634059948), "", style),
                new DxfRadialDimensionLarge(
                    P(600, 0),
                    P(550.0431966814719, -2.077932191843597),
                    P(600, -150),
                    P(599.0638480854395, -75.03893884457169),
                    Math.PI / 4.0,
                    "",
                    style
                ),
            };

        private static DxfDimension WithBlock(DxfDatabase database, DxfDimension dimension, DxfBlockTableRecord owner)
        {
            var picture = new DxfBlockTableRecord { Name = "*D" };
            database.BlockTable.Add(picture);
            dimension.DimBlock = picture;
            owner.AppendEntity(dimension);
            return dimension;
        }

        private static DxfDatabase Drawing(Action<DxfDatabase> fill = null)
        {
            var database = new DxfDatabase("AC1032");

            if (fill != null)
            {
                fill(database);
                return database;
            }

            foreach (DxfDimension dimension in Dimensions(database.DimStyleTable["Standard"]))
            {
                WithBlock(database, dimension, database.ModelSpace);
            }

            return database;
        }

        /// <summary>The DXF of a drawing with its dimensions' pictures taken away, as another program writes one.</summary>
        private static byte[] Dxf(DxfDatabase database, Without without)
        {
            string[] lines = database.ToText().Replace("\r\n", "\n").Split('\n');
            var records = new List<List<(string Code, string Value)>> { new List<(string, string)>() };

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (lines[i].Trim() == "0")
                {
                    records.Add(new List<(string, string)>());
                }

                records[records.Count - 1].Add((lines[i].Trim(), lines[i + 1]));
            }

            var text = new StringBuilder();
            bool inside = false;

            foreach (List<(string Code, string Value)> record in records.Where(r => r.Count > 0))
            {
                string kind = record[0].Value.Trim();
                bool anonymous = record.Any(g => g.Code == "2" && g.Value.StartsWith("*D", StringComparison.Ordinal));
                bool drop = false;
                IEnumerable<(string Code, string Value)> groups = record;

                if (kind == "BLOCK_RECORD" && anonymous)
                {
                    drop = without == Without.Name || without == Without.Block;
                }
                else if (kind == "BLOCK" && anonymous)
                {
                    inside = true;
                    drop = without == Without.Name || without == Without.Block;
                }
                else if (inside)
                {
                    drop = without == Without.Name || without == Without.Block;
                    inside = kind != "ENDBLK";
                }
                else if (kind.EndsWith("DIMENSION", StringComparison.Ordinal))
                {
                    if (without == Without.Name)
                    {
                        groups = record.Where(g => g.Code != "2");
                    }
                    else if (without == Without.EntitiesAndStyle)
                    {
                        groups = record.Where(g => g.Code != "3");
                    }
                }

                if (!drop)
                {
                    foreach ((string code, string value) in groups)
                    {
                        text.Append(code).Append('\n').Append(value).Append('\n');
                    }
                }
            }

            return Encoding.UTF8.GetBytes(text.ToString());
        }

        private static CadDocument Open(byte[] dxf) => CadDocument.Open(new MemoryStream(dxf));

        private static List<DxfDimension> In(DxfBlockTableRecord block) =>
            block.OfType<DxfDimension>().Where(d => !d.IsErased).ToList();

        private static int Count(DxfDimension dimension) => dimension.DimBlock?.Count(e => !e.IsErased) ?? 0;

        [Theory]
        [InlineData(Without.Name)]
        [InlineData(Without.Block)]
        [InlineData(Without.EntitiesAndStyle)]
        public void A_dimension_with_no_picture_is_drawn_as_the_drawing_opens(Without without)
        {
            CadDocument document = Open(Dxf(Drawing(), without));
            List<DxfDimension> dimensions = In(document.Database.ModelSpace);

            Assert.Equal(Parts, dimensions.Select(Count).ToArray());
            Assert.Equal(Parts.Length, dimensions.Select(d => d.DimBlock.Name).Distinct().Count());
            Assert.False(document.IsModified);
            Assert.False(document.CanUndo);
        }

        [Fact]
        public void An_empty_block_is_a_picture_where_the_record_names_its_style_but_for_a_3_point_angular_one()
        {
            CadDocument document = Open(Dxf(Drawing(), Without.Entities));

            int[] expected = Parts.Select((parts, i) => i == 3 ? parts : 0).ToArray();
            Assert.Equal(expected, In(document.Database.ModelSpace).Select(Count).ToArray());
            Assert.False(document.IsModified);
        }

        [Fact]
        public void The_drawing_saved_after_opening_keeps_the_pictures()
        {
            CadDocument document = Open(Dxf(Drawing(), Without.Name));
            CadDocument saved = Open(Encoding.UTF8.GetBytes(document.Database.ToText()));

            Assert.Equal(Parts, In(saved.Database.ModelSpace).Select(Count).ToArray());
        }

        [Fact]
        public void A_DWG_whose_dimensions_name_no_block_is_drawn_and_one_with_empty_blocks_is_not()
        {
            string folder = Path.Combine(Path.GetTempPath(), "dm2-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string none = Path.Combine(folder, "none.dwg");
                DwgWriter.Write(DxfDatabase.Open(new MemoryStream(Dxf(Drawing(), Without.Name))), none, "AC1032");
                string empty = Path.Combine(folder, "empty.dwg");
                DwgWriter.Write(Drawing(), empty, "AC1032");

                Assert.Equal(Parts, In(CadDocument.Open(none).Database.ModelSpace).Select(Count).ToArray());
                Assert.All(In(CadDocument.Open(empty).Database.ModelSpace), d => Assert.Equal(0, Count(d)));
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        [Fact]
        public void A_dimension_of_a_layout_is_drawn_and_one_inside_a_block_definition_is_not()
        {
            DxfDatabase drawing = Drawing(database =>
            {
                DxfDimStyleTableRecord style = database.DimStyleTable["Standard"];
                var block = new DxfBlockTableRecord { Name = "DB" };
                database.BlockTable.Add(block);
                WithBlock(database, Dimensions(style)[0], block);
                database.ModelSpace.AppendEntity(new DxfBlockReference(P(0, 0), block));
                WithBlock(
                    database,
                    Dimensions(style)[0],
                    database.Layouts.First(l => l.LayoutName != "Model").BlockTableRecord
                );
            });

            CadDocument document = Open(Dxf(drawing, Without.Name));

            Assert.Equal(0, Count(Assert.Single(In(document.Database.BlockTable["DB"]))));
            DxfLayout layout = document.Database.Layouts.First(l => l.LayoutName != "Model");
            Assert.Equal(10, Count(Assert.Single(In(layout.BlockTableRecord))));
        }

        [Fact]
        public void EXPLODE_of_a_block_draws_the_dimension_that_had_no_picture()
        {
            DxfDatabase drawing = Drawing(database =>
            {
                var block = new DxfBlockTableRecord { Name = "DB" };
                database.BlockTable.Add(block);
                WithBlock(database, Dimensions(database.DimStyleTable["Standard"])[0], block);
                database.ModelSpace.AppendEntity(new DxfBlockReference(P(0, 0), block));
            });
            CadDocument document = Open(Dxf(drawing, Without.Name));
            var session = new CadCommandSession(document);

            session.Feed("EXPLODE");
            session.Feed("ALL");
            session.Feed("");

            Assert.Equal(10, Count(Assert.Single(In(document.Database.ModelSpace))));
        }

        [Fact]
        public void Dimensions_that_share_an_empty_block_get_one_each()
        {
            DxfDatabase drawing = Drawing(database =>
            {
                DxfDimStyleTableRecord style = database.DimStyleTable["Standard"];
                DxfDimension first = WithBlock(database, Dimensions(style)[0], database.ModelSpace);
                DxfDimension second = Dimensions(style)[1];
                second.DimBlock = first.DimBlock;
                database.ModelSpace.AppendEntity(second);
            });

            List<DxfDimension> dimensions = In(Open(Dxf(drawing, Without.EntitiesAndStyle)).Database.ModelSpace);

            Assert.Equal(new[] { 10, 10 }, dimensions.Select(Count).ToArray());
            Assert.NotEqual(dimensions[0].DimBlock.Name, dimensions[1].DimBlock.Name);
        }

        // A DXF with no BLOCKS section has no place for a picture: the drawing opens, its dimensions as they were.
        [Fact]
        public void A_dimension_whose_picture_cannot_be_made_does_not_keep_the_drawing_from_opening()
        {
            string text = Encoding.UTF8.GetString(Dxf(Drawing(), Without.Name));
            int start = text.IndexOf("\n0\nSECTION\n2\nBLOCKS\n", StringComparison.Ordinal);
            int end = text.IndexOf("\n0\nENDSEC\n", start + 1, StringComparison.Ordinal) + "\n0\nENDSEC".Length;
            text = text.Remove(start, end - start);

            DxfDatabase opened = Open(Encoding.UTF8.GetBytes(text)).Database;

            Assert.Equal(9, In(opened.ModelSpace).Count);
            Assert.All(In(opened.ModelSpace), d => Assert.Null(d.DimBlock));
            Assert.DoesNotContain(opened.BlockTable, b => b.Name.StartsWith("*D", StringComparison.Ordinal));
        }

        // The records of annotative dimensions name no block and their contexts name blocks that are not there: a picture
        // numbered as one of those was drawn over another dimension's.
        [Fact]
        public void Annotative_dimensions_with_no_picture_are_each_drawn_in_a_block_of_their_own()
        {
            CadDocument made = CadDocument.From(new DxfDatabase("AC1032"), "annotative.dxf");

            // So that the contexts name other numbers than the pictures drawn would be given unasked.
            made.Database.BlockTable.Add(new DxfBlockTableRecord { Name = "*D" });

            foreach (double x in new[] { 0.0, 200.0, 400.0 })
            {
                DxfDimension dimension = WithBlock(
                    made.Database,
                    new DxfRotatedDimension(
                        0.0,
                        P(x, 200),
                        P(x + 100, 200),
                        P(x + 100, 260),
                        "",
                        made.Database.DimStyleTable["Standard"]
                    ),
                    made.Database.ModelSpace
                );
                Assert.Null(CadCommands.MakeDimensionAnnotative(made.Database, dimension, true));
            }

            DxfDatabase opened = Open(Dxf(made.Database, Without.Name)).Database;
            List<DxfDimension> dimensions = In(opened.ModelSpace);

            Assert.Equal(3, dimensions.Select(d => d.DimBlock.Name).Distinct().Count());
            // The blocks the contexts name (group 2 of AcDbDimensionObjectContextData) are those of the records.
            string[] lines = opened.ToText().Replace("\r", string.Empty).Split('\n');
            string[] named = Enumerable
                .Range(0, lines.Length - 2)
                .Where(i => lines[i] == "AcDbDimensionObjectContextData")
                .Select(i => lines[i + 2])
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToArray();
            Assert.Equal(dimensions.Select(d => d.DimBlock.Name).OrderBy(n => n, StringComparer.Ordinal), named);

            foreach (DxfDimension dimension in dimensions)
            {
                DxfMText words = Assert.Single(dimension.DimBlock.OfType<DxfMText>(), w => !w.IsErased);
                Assert.Equal(dimension.TextPosition.X, words.Location.X, 6);
                Assert.Equal(dimension.TextPosition.Y, words.Location.Y, 6);
            }
        }

        // AutoCAD 2021 moves the picture of a file that leaves flag 32 out of group 70 with its dimension.
        [Fact]
        public void A_picture_of_the_file_without_flag_32_moves_with_its_dimension()
        {
            DxfDatabase drawing = Drawing(database =>
            {
                DxfDimension dimension = WithBlock(
                    database,
                    Dimensions(database.DimStyleTable["Standard"])[0],
                    database.ModelSpace
                );
                CadDimensionPicture.Redraw(dimension);
            });
            string text = drawing.ToText().Replace("\r\n", "\n");
            string plain = System.Text.RegularExpressions.Regex.Replace(text, "(\n *70\n *)32\n", "${1}0\n");
            Assert.NotEqual(text, plain);
            CadDocument document = Open(Encoding.UTF8.GetBytes(plain));
            Assert.False(document.IsModified);
            var session = new CadCommandSession(document);

            session.Feed("MOVE");
            session.Feed("ALL");
            session.Feed("");
            session.Feed("0,0");
            session.Feed("0,500");

            DxfDimension moved = Assert.Single(In(document.Database.ModelSpace));
            DxfMText words = Assert.Single(moved.DimBlock.OfType<DxfMText>(), w => !w.IsErased);
            Assert.Equal(760.0, words.Location.Y, 6);
        }

        // AutoCAD 2021 opens such a drawing, adds the linetype and draws the mark of the arc length in it.
        [Fact]
        public void A_drawing_with_no_linetype_Continuous_opens_and_is_drawn()
        {
            string text = Encoding.UTF8.GetString(Dxf(Drawing(), Without.EntitiesAndStyle));
            int name = text.IndexOf("\n2\nContinuous\n", StringComparison.OrdinalIgnoreCase);
            int start = text.LastIndexOf("\n0\nLTYPE\n", name, StringComparison.Ordinal);
            int end = new[] { "\n0\nLTYPE\n", "\n0\nENDTAB\n" }
                .Select(next => text.IndexOf(next, name, StringComparison.Ordinal))
                .Where(at => at >= 0)
                .Min();
            text = text.Remove(start, end - start);

            CadDocument document = Open(Encoding.UTF8.GetBytes(text));

            Assert.Equal(Parts, In(document.Database.ModelSpace).Select(Count).ToArray());
            Assert.True(document.Database.LinetypeTable.Has("Continuous"));
            Assert.False(document.IsModified);
        }

        // AutoCAD 2021 draws a dimension whose DIMLWD (371) is no lineweight by layer.
        [Theory]
        [InlineData("371\n10\n", 9)]
        [InlineData("372\n99\n", 9)]
        [InlineData("278\n10\n", 0)]
        public void A_style_with_a_value_nothing_can_be_drawn_with_does_not_keep_the_drawing_from_opening(
            string group,
            int drawn
        )
        {
            string text = Encoding.UTF8.GetString(Dxf(Drawing(), Without.EntitiesAndStyle));
            const string Marker = "AcDbDimStyleTableRecord\n";
            text = text.Insert(text.IndexOf(Marker, StringComparison.Ordinal) + Marker.Length, group);

            List<DxfDimension> dimensions = In(Open(Encoding.UTF8.GetBytes(text)).Database.ModelSpace);

            Assert.Equal(9, dimensions.Count);
            Assert.True(dimensions.Count(d => Count(d) > 0) >= drawn);
        }

        // Each name of a block that is not there had the whole file read for the name of the block drawn: 41 s for 5 000.
        [Fact]
        public void The_pictures_are_numbered_past_the_names_of_blocks_that_are_not_there()
        {
            DxfDatabase drawing = Drawing(database =>
            {
                DxfDimStyleTableRecord style = database.DimStyleTable["Standard"];
                WithBlock(database, Dimensions(style)[0], database.ModelSpace);
                WithBlock(database, Dimensions(style)[1], database.ModelSpace);
                var block = new DxfBlockTableRecord { Name = "DB" };
                database.BlockTable.Add(block);
                WithBlock(database, Dimensions(style)[0], block);
            });

            DxfDatabase opened = Open(Dxf(drawing, Without.Block)).Database;

            Assert.Equal(new[] { "*D4", "*D5" }, In(opened.ModelSpace).Select(d => d.DimBlock.Name).ToArray());
            Assert.Null(Assert.Single(In(opened.BlockTable["DB"])).DimBlock);
        }

        // AutoCAD 2021 gives the dimension flag 32 with the picture it draws; without it a move left the picture behind.
        [Fact]
        public void A_picture_drawn_as_the_drawing_opens_moves_with_a_dimension_that_had_no_flag_32()
        {
            DxfDatabase drawing = Drawing(database =>
                WithBlock(database, Dimensions(database.DimStyleTable["Standard"])[0], database.ModelSpace)
            );
            string text = Encoding.UTF8.GetString(Dxf(drawing, Without.EntitiesAndStyle));
            Assert.Contains("\n70\n32\n", text);
            CadDocument document = Open(Encoding.UTF8.GetBytes(text.Replace("\n70\n32\n", "\n70\n0\n")));
            var session = new CadCommandSession(document);

            session.Feed("MOVE");
            session.Feed("ALL");
            session.Feed("");
            session.Feed("0,0");
            session.Feed("0,500");

            DxfDimension moved = Assert.Single(In(document.Database.ModelSpace));
            DxfMText words = Assert.Single(moved.DimBlock.OfType<DxfMText>());
            Assert.Equal(760.0, moved.TextPosition.Y, 6);
            Assert.Equal(760.0, words.Location.Y, 6);
        }

        // AutoCAD 2021 draws it whether the empty BLOCK *D1 has flag 1 of an anonymous block or not.
        [Fact]
        public void An_empty_block_without_the_flag_of_an_anonymous_one_is_no_picture_either()
        {
            string text = Encoding.UTF8.GetString(Dxf(Drawing(), Without.EntitiesAndStyle));
            string plain = System.Text.RegularExpressions.Regex.Replace(text, "(\n2\n\\*D\\d+\n70\n)1\n", "${1}0\n");
            Assert.NotEqual(text, plain);

            CadDocument document = Open(Encoding.UTF8.GetBytes(plain));

            Assert.Equal(Parts, In(document.Database.ModelSpace).Select(Count).ToArray());
        }

        // AutoCAD 2021 draws the words of a radius and a diameter put by hand at their point (group 11): they were drawn
        // (0.61, 0.33) from it, and (15, 8.2) with words 5 high.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void The_words_of_a_radius_or_a_diameter_put_by_hand_are_drawn_at_their_point(bool diameter)
        {
            DxfDatabase drawing = Drawing(database =>
            {
                DxfDimension dimension = Dimensions(database.DimStyleTable["Standard"])[diameter ? 5 : 4];
                WithBlock(database, dimension, database.ModelSpace);
                dimension.TextPosition = diameter ? P(319.13, -40.0) : P(480.825, 40.0);
                dimension.UsingDefaultTextPosition = false;
            });

            DxfDimension opened = Assert.Single(In(Open(Dxf(drawing, Without.Name)).Database.ModelSpace));

            DxfMText words = Assert.Single(opened.DimBlock.OfType<DxfMText>());
            Assert.Equal(diameter ? 319.13 : 480.825, words.Location.X, 2);
            Assert.Equal(diameter ? -40.0 : 40.0, words.Location.Y, 6);
        }

        /// <summary>The text of a drawing without its linetype Continuous.</summary>
        private static string WithoutContinuous(string text)
        {
            int name = text.IndexOf("\n2\nContinuous\n", StringComparison.OrdinalIgnoreCase);
            int start = text.LastIndexOf("\n0\nLTYPE\n", name, StringComparison.Ordinal);
            int end = new[] { "\n0\nLTYPE\n", "\n0\nENDTAB\n" }
                .Select(next => text.IndexOf(next, name, StringComparison.Ordinal))
                .Where(at => at >= 0)
                .Min();
            return text.Remove(start, end - start);
        }

        /// <summary>The text of a drawing whose styles have a DIMDSEP no measurement can be written with.</summary>
        private static string WithBadSeparator(string text)
        {
            const string Marker = "AcDbDimStyleTableRecord\n";
            return text.Insert(text.IndexOf(Marker, StringComparison.Ordinal) + Marker.Length, "278\n10\n");
        }

        /// <summary>The ENTITIES section of a drawing, and the picture each annotation scale context names.</summary>
        private static string EntitiesAndContexts(string text)
        {
            text = text.Replace("\r", string.Empty);
            int start = text.IndexOf("\nENTITIES\n", StringComparison.Ordinal);
            IEnumerable<string> contexts = System
                .Text.RegularExpressions.Regex.Matches(text, "AcDbDimensionObjectContextData\n *2\n.*\n")
                .Cast<System.Text.RegularExpressions.Match>()
                .Select(match => match.Value);
            return text.Substring(start, text.IndexOf("\nOBJECTS\n", start, StringComparison.Ordinal) - start)
                + string.Concat(contexts);
        }

        // The linetype was to be taken back where the arc length could not be drawn, and Continuous is one no drawing gives
        // back: the drawing was refused whole.
        [Fact]
        public void A_drawing_with_no_linetype_Continuous_opens_where_its_arc_length_cannot_be_drawn()
        {
            string text = Encoding.UTF8.GetString(Dxf(Drawing(), Without.EntitiesAndStyle));

            CadDocument document = Open(Encoding.UTF8.GetBytes(WithoutContinuous(WithBadSeparator(text))));

            Assert.Equal(9, In(document.Database.ModelSpace).Count);
        }

        // An annotative dimension is given its block before the picture is made.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void A_dimension_that_cannot_be_drawn_is_left_as_it_was(bool annotative)
        {
            CadDocument made = CadDocument.From(new DxfDatabase("AC1032"), "left.dxf");
            DxfDimension dimension = WithBlock(
                made.Database,
                Dimensions(made.Database.DimStyleTable["Standard"])[0],
                made.Database.ModelSpace
            );

            if (annotative)
            {
                Assert.Null(CadCommands.MakeDimensionAnnotative(made.Database, dimension, true));
            }

            string text = WithBadSeparator(Encoding.UTF8.GetString(Dxf(made.Database, Without.Name)));
            DxfDatabase before = DxfDatabase.Open(new MemoryStream(Encoding.UTF8.GetBytes(text)));

            DxfDatabase opened = Open(Encoding.UTF8.GetBytes(text)).Database;

            Assert.Equal(0, Count(Assert.Single(In(opened.ModelSpace))));
            Assert.Equal(before.BlockTable.Select(b => b.Name), opened.BlockTable.Select(b => b.Name));
            Assert.Equal(EntitiesAndContexts(before.ToText()), EntitiesAndContexts(opened.ToText()));
        }

        [Fact]
        public void Pictures_given_to_dimensions_with_none_and_to_those_that_share_one_have_a_name_each()
        {
            DxfDatabase drawing = Drawing(database =>
            {
                DxfDimStyleTableRecord style = database.DimStyleTable["Standard"];
                WithBlock(database, Dimensions(style)[0], database.ModelSpace);
                DxfDimension first = WithBlock(database, Dimensions(style)[1], database.ModelSpace);
                DxfDimension second = Dimensions(style)[1];
                second.DimBlock = first.DimBlock;
                database.ModelSpace.AppendEntity(second);
                WithBlock(database, Dimensions(style)[0], database.ModelSpace);
                WithBlock(database, Dimensions(style)[0], database.ModelSpace);
            });
            string text = Encoding.UTF8.GetString(Dxf(drawing, Without.EntitiesAndStyle));

            foreach (string name in new[] { "*D1", "*D3", "*D4" })
            {
                int record = text.IndexOf("AcDbDimension\n", StringComparison.Ordinal);

                while (text.IndexOf("\n2\n" + name + "\n", record, StringComparison.Ordinal) is int at && at >= 0)
                {
                    text = text.Remove(at, ("\n2\n" + name).Length);
                }
            }

            DxfDatabase opened = Open(Encoding.UTF8.GetBytes(text)).Database;
            List<DxfDimension> dimensions = In(opened.ModelSpace);

            Assert.Equal(5, dimensions.Count);
            Assert.Equal(5, dimensions.Select(d => d.DimBlock.Name).Distinct().Count());
            Assert.Equal(new[] { 10, 10, 10, 10, 10 }, dimensions.Select(Count).ToArray());
            Assert.Equal(opened.BlockTable.Count(), opened.BlockTable.Select(b => b.Name).Distinct().Count());
        }

        [Fact]
        public void A_picture_is_not_numbered_as_a_block_that_is_not_there_and_an_insert_names()
        {
            DxfDatabase drawing = Drawing(database =>
            {
                WithBlock(database, Dimensions(database.DimStyleTable["Standard"])[0], database.ModelSpace);
                var block = new DxfBlockTableRecord { Name = "ZZ" };
                database.BlockTable.Add(block);
                database.ModelSpace.AppendEntity(new DxfBlockReference(P(0, 0), block));
            });
            string text = Encoding.UTF8.GetString(Dxf(drawing, Without.Name));
            string named = text.Replace("AcDbBlockReference\n2\nZZ\n", "AcDbBlockReference\n2\n*D1\n");
            Assert.NotEqual(text, named);

            DxfDatabase opened = Open(Encoding.UTF8.GetBytes(named)).Database;

            Assert.Equal("*D2", Assert.Single(In(opened.ModelSpace)).DimBlock.Name);
        }

        // Marked its own, a picture goes with a move of the dimension, and an INSERT or another dimension drawn by it would
        // change with it.
        [Theory]
        [InlineData("alone", true)]
        [InlineData("insert", false)]
        [InlineData("context", false)]
        [InlineData("definition", false)]
        [InlineData("layout", false)]
        public void A_picture_of_the_file_is_marked_a_dimensions_own_only_where_nothing_else_is_drawn_by_it(
            string user,
            bool own
        )
        {
            CadDocument made = CadDocument.From(new DxfDatabase("AC1032"), "own.dxf");
            DxfDatabase database = made.Database;
            DxfDimStyleTableRecord style = database.DimStyleTable["Standard"];
            DxfDimension dimension = WithBlock(database, Dimensions(style)[0], database.ModelSpace);
            Assert.True(CadCommands.Redraw(dimension, database));
            DxfBlockTableRecord picture = dimension.DimBlock;

            if (user == "insert")
            {
                database.ModelSpace.AppendEntity(new DxfBlockReference(P(0, 0), picture));
            }
            else if (user == "context")
            {
                DxfDimension other = WithBlock(database, Dimensions(style)[0], database.ModelSpace);
                Assert.Null(CadCommands.MakeDimensionAnnotative(database, other, true));
                Assert.Equal(new[] { "*D1", "*D2" }, new[] { picture.Name, other.DimBlock.Name });
            }
            else if (user != "alone")
            {
                var block = new DxfBlockTableRecord { Name = "DEF" };
                database.BlockTable.Add(block);
                DxfDimension other = Dimensions(style)[0];
                other.DimBlock = picture;
                (user == "layout" ? database.PaperSpace : block).AppendEntity(other);
            }

            // Entities takes nothing away where the pictures are drawn.
            string text = Encoding.UTF8.GetString(Dxf(database, Without.Entities));
            text = text.Replace("AcDbDimensionObjectContextData\n2\n*D2\n", "AcDbDimensionObjectContextData\n2\n*D1\n");
            Assert.Contains("\n70\n32\n", text);
            text = text.Replace("\n70\n32\n", "\n70\n0\n");

            DxfDatabase opened = Open(Encoding.UTF8.GetBytes(text)).Database;
            string saved = Encoding.UTF8.GetString(Dxf(opened, Without.Entities));

            int record = saved.IndexOf(
                "\nAcDbDimension\n",
                saved.IndexOf("\nENTITIES\n", StringComparison.Ordinal),
                StringComparison.Ordinal
            );
            int flags = saved.IndexOf("\n70\n", record, StringComparison.Ordinal) + "\n70\n".Length;
            Assert.Equal(own ? "32" : "0", saved.Substring(flags, saved.IndexOf('\n', flags) - flags));
        }

        // AutoCAD 2021 takes an empty block of an R12 file for the picture; eTransmit opens such a file as it is stored.
        [Fact]
        public void An_R12_drawing_opened_as_it_is_stored_keeps_its_empty_blocks()
        {
            string path = Path.Combine(Path.GetTempPath(), "dm2-" + Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                Drawing(database =>
                        WithBlock(database, Dimensions(database.DimStyleTable["Standard"])[3], database.ModelSpace)
                    )
                    .Save(path, "AC1009");

                Assert.Equal(0, Count(Assert.Single(In(CadDocument.OpenAsStored(path).Database.ModelSpace))));
                Assert.Equal(0, Count(Assert.Single(In(CadDocument.Open(path).Database.ModelSpace))));
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
