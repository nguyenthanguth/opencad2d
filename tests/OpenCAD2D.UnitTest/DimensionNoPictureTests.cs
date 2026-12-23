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
    }
}
