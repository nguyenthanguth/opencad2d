using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The areas HATCH and BOUNDARY find where the objects that close them or lie in them are drawn by INSERTs: a block whose
    /// entities lie far from the place looked at is not copied entity by entity, and what is found is what the same entities
    /// drawn in the space itself, each placed where the INSERT places it, give. Each case builds the drawing twice, once with
    /// the INSERT and once with what <see cref="DxfEntity.Explode"/> makes of it, and compares the loops.
    /// </summary>
    public class BoundaryFinderBlockCullTests
    {
        private static readonly GeoVector3 Up = new GeoVector3(0, 0, 1);

        private static void Square(DxfBlockTableRecord block, double x, double y, double side)
        {
            GeoPoint3[] corners =
            {
                new GeoPoint3(x, y, 0),
                new GeoPoint3(x + side, y, 0),
                new GeoPoint3(x + side, y + side, 0),
                new GeoPoint3(x, y + side, 0),
            };

            for (int i = 0; i < 4; i++)
            {
                block.AppendEntity(new DxfLine(corners[i], corners[(i + 1) % 4]));
            }
        }

        /// <summary>A room 800 by 600 of four lines in model space.</summary>
        private static void Room(DxfDatabase db)
        {
            GeoPoint3[] corners =
            {
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(800, 0, 0),
                new GeoPoint3(800, 600, 0),
                new GeoPoint3(0, 600, 0),
            };

            for (int i = 0; i < 4; i++)
            {
                db.ModelSpace.AppendEntity(new DxfLine(corners[i], corners[(i + 1) % 4]));
            }
        }

        /// <summary>
        /// A block "CONTENT" of a square 20 by 20, a circle of 6, a closed polyline of two bulged sides, a dimension, a line that closes
        /// nothing, a text beside it and one 5 000 away, an INSERT of a block of a square 10 by 10 turned 15 degrees and halved, and 300 lines 5 000 and
        /// more to the right of all that.
        /// </summary>
        private static DxfBlockTableRecord Content(DxfDatabase db)
        {
            var inner = new DxfBlockTableRecord { Name = "INNER" };
            db.BlockTable.Add(inner);
            Square(inner, 0, 0, 10);
            var block = new DxfBlockTableRecord { Name = "CONTENT" };
            db.BlockTable.Add(block);
            Square(block, 0, 0, 20);
            block.AppendEntity(new DxfCircle(new GeoPoint3(45, 10, 0), Up, 6.0));
            var lens = new DxfPolyline { Closed = true };
            lens.AddVertexAt(0, new GeoPoint2(60, -5), 0.0, 0.0, 0.0);
            lens.AddVertexAt(1, new GeoPoint2(80, -5), 0.3, 0.0, 0.0);
            lens.AddVertexAt(2, new GeoPoint2(80, 10), 0.0, 0.0, 0.0);
            lens.AddVertexAt(3, new GeoPoint2(60, 10), 0.3, 0.0, 0.0);
            block.AppendEntity(lens);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, -10, 0), new GeoPoint3(30, -12, 0)));
            var text = new DxfDBText();
            block.AppendEntity(text);
            text.TextString = "AB";
            text.Height = 4.0;
            text.Position = new GeoPoint3(10, 25, 0);
            var farText = new DxfDBText();
            block.AppendEntity(farText);
            farText.TextString = "FAR AWAY";
            farText.Height = 4.0;
            farText.Position = new GeoPoint3(5000, 60, 0);
            var picture = new DxfBlockTableRecord { Name = "*D" };
            db.BlockTable.Add(picture);
            picture.AppendEntity(new DxfLine(new GeoPoint3(0, -40, 0), new GeoPoint3(40, -40, 0)));
            var dimension = new DxfRotatedDimension(
                0.0,
                new GeoPoint3(0, -30, 0),
                new GeoPoint3(40, -30, 0),
                new GeoPoint3(20, -40, 0),
                string.Empty,
                null
            )
            {
                DimBlock = picture,
            };
            block.AppendEntity(dimension);
            block.AppendEntity(
                new DxfBlockReference(new GeoPoint3(-25, 5, 0), inner)
                {
                    Rotation = 15.0 * (Math.PI / 180.0),
                    ScaleFactors = new GeoVector3(0.5, 0.5, 1.0),
                }
            );

            for (int i = 0; i < 300; i++)
            {
                block.AppendEntity(new DxfLine(new GeoPoint3(5000 + i, 0, 0), new GeoPoint3(5000 + i, 5.0 + i % 7, 0)));
            }

            return block;
        }

        /// <summary>What an INSERT makes of itself, every INSERT in it made of itself in turn, a MINSERT in every cell.</summary>
        private static void Flatten(DxfEntity entity, List<DxfEntity> into)
        {
            if (entity is DxfBlockReference insert)
            {
                foreach (
                    DxfEntity part in insert is DxfMInsertBlock
                        ? CadFlatten.ExpandInsertPieces(insert)
                        : insert.Explode()
                )
                {
                    Flatten(part, into);
                }

                return;
            }

            into.Add(entity);
        }

        /// <summary>
        /// The room with the INSERT in it and, as the oracle, the same room with what the INSERT is made of in the space, which
        /// holds the layers of the drawing too.
        /// </summary>
        private static (CadDocument WithInsert, CadDocument Exploded) Both(
            Func<DxfDatabase, DxfBlockReference> insertIn,
            Action<DxfDatabase> layers = null
        )
        {
            var db = new DxfDatabase("AC1027");
            layers?.Invoke(db);
            Room(db);
            DxfBlockReference insert = insertIn(db);
            db.ModelSpace.AppendEntity(insert);
            var plain = new DxfDatabase("AC1027");
            layers?.Invoke(plain);
            Room(plain);
            var parts = new List<DxfEntity>();
            Flatten(insert, parts);

            foreach (DxfEntity part in parts)
            {
                plain.ModelSpace.AppendEntity(part);
            }

            return (CadDocument.From(db, "block.dxf"), CadDocument.From(plain, "exploded.dxf"));
        }

        /// <summary>The loops as numbers that do not depend on the corner a loop starts at: depth, area and corner count, then every corner.</summary>
        private static string[] Signature(IReadOnlyList<CadBoundaryLoop> loops)
        {
            Assert.NotNull(loops);
            string F(double d) => Math.Round(d, 4).ToString("0.####", CultureInfo.InvariantCulture);

            return loops
                .Select(l =>
                    l.Depth.ToString(CultureInfo.InvariantCulture)
                    + " "
                    + F(l.Area)
                    + " "
                    + l.Vertices.Count.ToString(CultureInfo.InvariantCulture)
                    + " "
                    + string.Join(
                        ";",
                        l.Vertices.Select(v => F(v.X) + "," + F(v.Y)).OrderBy(s => s, StringComparer.Ordinal)
                    )
                )
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToArray();
        }

        private static IReadOnlyList<CadBoundaryLoop> Pick(CadDocument document, DisplayBox? within) =>
            CadBoundaryFinder.Find(document, document.ModelSpace, new GeoPoint2(20, 20), Tolerance.Default, within);

        private static readonly DisplayBox View = new DisplayBox(-50, -50, 850, 650);

        public static IEnumerable<object[]> Placings()
        {
            // Plain; turned 30 degrees; mirrored along x; turned 20 and mirrored and stretched 1.5; stretched 2 by 1, which
            // makes an ellipse of the circle and shears the turned INSERT; turned 75 and squeezed to half the height.
            foreach (bool viewed in new[] { false, true })
            {
                yield return new object[] { 0.0, 1.0, 1.0, viewed };
                yield return new object[] { 30.0, 1.0, 1.0, viewed };
                yield return new object[] { 0.0, -1.0, 1.0, viewed };
                yield return new object[] { 20.0, -1.5, 1.5, viewed };
                yield return new object[] { 0.0, 2.0, 1.0, viewed };
                yield return new object[] { 75.0, 1.0, 0.5, viewed };
            }
        }

        [Theory]
        [MemberData(nameof(Placings))]
        public void ABlockWithEntitiesFarOffAndNear_GivesTheLoopsItsExplodedEntitiesGive(
            double degrees,
            double scaleX,
            double scaleY,
            bool viewed
        )
        {
            (CadDocument withInsert, CadDocument exploded) = Both(db => new DxfBlockReference(
                new GeoPoint3(400, 300, 0),
                Content(db)
            )
            {
                Rotation = degrees * (Math.PI / 180.0),
                ScaleFactors = new GeoVector3(scaleX, scaleY, 1.0),
            });
            DisplayBox? within = viewed ? View : (DisplayBox?)null;

            string[] expected = Signature(Pick(exploded, within));
            string[] found = Signature(Pick(withInsert, within));

            // The room, the square, the circle (an ellipse where stretched), the lens, the text and the small square inside
            // the nested INSERT are all loops.
            Assert.True(expected.Length >= 6, "the oracle holds " + expected.Length + " loops");
            Assert.Equal(expected, found);
        }

        [Fact]
        public void LinesOnAnOffLayerAndInvisibleOnesInABlock_AreNotBoundariesOrIslands()
        {
            (CadDocument withInsert, CadDocument exploded) = Both(
                db =>
                {
                    var block = new DxfBlockTableRecord { Name = "LAYERS" };
                    db.BlockTable.Add(block);
                    Square(block, 0, 0, 20);

                    foreach (
                        DxfEntity e in new DxfEntity[]
                        {
                            new DxfLine(new GeoPoint3(40, 0, 0), new GeoPoint3(60, 0, 0)),
                            new DxfLine(new GeoPoint3(60, 0, 0), new GeoPoint3(60, 20, 0)),
                            new DxfLine(new GeoPoint3(60, 20, 0), new GeoPoint3(40, 20, 0)),
                            new DxfLine(new GeoPoint3(40, 20, 0), new GeoPoint3(40, 0, 0)),
                        }
                    )
                    {
                        block.AppendEntity(e);
                        e.Layer = "OFF";
                    }

                    var hidden = new DxfCircle(new GeoPoint3(100, 10, 0), Up, 8.0);
                    block.AppendEntity(hidden);
                    hidden.Visible = false;
                    return new DxfBlockReference(new GeoPoint3(400, 300, 0), block) { Rotation = 0.5 };
                },
                db => db.LayerTable.Add(new DxfLayerTableRecord { Name = "OFF", IsOff = true })
            );

            IReadOnlyList<CadBoundaryLoop> found = Pick(withInsert, View);

            // The room and the one square that shows.
            Assert.Equal(2, found.Count);
            Assert.Equal(Signature(Pick(exploded, View)), Signature(found));
        }

        [Fact]
        public void AMInsertOfThreeColumnsByTwoRows_GivesTheLoopsOfItsCells()
        {
            (CadDocument withInsert, CadDocument exploded) = Both(db =>
            {
                var cell = new DxfBlockTableRecord { Name = "CELL" };
                db.BlockTable.Add(cell);
                Square(cell, 0, 0, 20);
                cell.AppendEntity(new DxfLine(new GeoPoint3(9000, 0, 0), new GeoPoint3(9000, 40, 0)));
                return new DxfMInsertBlock(new GeoPoint3(300, 200, 0), cell, 3, 2, 60.0, 50.0)
                {
                    Rotation = 25.0 * (Math.PI / 180.0),
                };
            });

            IReadOnlyList<CadBoundaryLoop> found = Pick(withInsert, View);

            Assert.Equal(7, found.Count);
            Assert.Equal(Signature(Pick(exploded, View)), Signature(found));
        }

        [Fact]
        public void ABlockAcrossTheWall_GivesTheLoopsItsExplodedEntitiesGive()
        {
            // A square half in the room and half out of it, crossing the wall at x 800, and a long line that runs through the
            // room's corner: the entities that reach the search box are kept whole, as the objects of the space are.
            (CadDocument withInsert, CadDocument exploded) = Both(db =>
            {
                var block = new DxfBlockTableRecord { Name = "ACROSS" };
                db.BlockTable.Add(block);
                Square(block, 0, 0, 100);
                block.AppendEntity(new DxfLine(new GeoPoint3(-4000, -3000, 0), new GeoPoint3(4000, 3000, 0)));
                return new DxfBlockReference(new GeoPoint3(750, 250, 0), block);
            });

            string[] expected = Signature(Pick(exploded, View));

            Assert.Equal(expected, Signature(Pick(withInsert, View)));
            Assert.Equal(expected, Signature(Pick(withInsert, null)));
        }
    }
}
