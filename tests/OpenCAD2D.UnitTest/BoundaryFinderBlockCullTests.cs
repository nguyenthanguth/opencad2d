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
        public void AMInsertWithCellsInTheRoomAndCellsFarAway_GivesTheLoopsOfThoseInIt()
        {
            // Six columns 500 apart: two stand in the room 800 by 600, the other four beyond its wall.
            (CadDocument withInsert, CadDocument exploded) = Both(db =>
            {
                var cell = new DxfBlockTableRecord { Name = "ROUND" };
                db.BlockTable.Add(cell);
                Square(cell, 0, 0, 40);
                cell.AppendEntity(new DxfCircle(new GeoPoint3(80, 20, 0), Up, 15.0));
                return new DxfMInsertBlock(new GeoPoint3(100, 200, 0), cell, 6, 1, 500.0, 0.0);
            });

            foreach (DisplayBox? within in new DisplayBox?[] { null, View })
            {
                IReadOnlyList<CadBoundaryLoop> found = Pick(withInsert, within);

                Assert.Equal(5, found.Count);
                Assert.Equal(Signature(Pick(exploded, within)), Signature(found));
            }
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

        private static IReadOnlyList<CadBoundaryLoop> PickAt(
            CadDocument document,
            double x,
            double y,
            DisplayBox? within
        ) => CadBoundaryFinder.Find(document, document.ModelSpace, new GeoPoint2(x, y), Tolerance.Default, within);

        private static GeoPoint3 P3(double x, double y, double z = 0.0) => new GeoPoint3(x, y, z);

        /// <summary>A closed old-style polyline (POLYLINE with VERTEX records) of a square of a side, its corner at (x, y).</summary>
        private static DxfPolyline2d OldSquare(double x, double y, double side) =>
            new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[] { P3(x, y), P3(x + side, y), P3(x + side, y + side), P3(x, y + side) },
                0.0,
                true,
                0.0,
                0.0,
                null
            );

        [Theory]
        [InlineData(1.0, 1.0, 0.0, false)]
        [InlineData(1.0, 1.0, 0.0, true)]
        [InlineData(2.0, 1.0, 0.0, false)]
        [InlineData(2.0, 1.0, 0.0, true)]
        [InlineData(1.0, 1.0, 40.0, true)]
        [InlineData(-1.0, 1.0, 0.0, true)]
        public void AnOldStylePolylineInABlock_IsABoundaryAndAnIsland(
            double scaleX,
            double scaleY,
            double degrees,
            bool viewed
        )
        {
            // The old-style polyline is the only thing near the room's middle; a line far off gives the block a second entity.
            (CadDocument withInsert, CadDocument exploded) = Both(db =>
            {
                var block = new DxfBlockTableRecord { Name = "OLD" };
                db.BlockTable.Add(block);
                block.AppendEntity(OldSquare(0, 0, 50));
                block.AppendEntity(new DxfLine(P3(3000, 3000), P3(3010, 3000)));
                return new DxfBlockReference(P3(300, 200), block)
                {
                    Rotation = degrees * (Math.PI / 180.0),
                    ScaleFactors = new GeoVector3(scaleX, scaleY, 1.0),
                };
            });
            DisplayBox? within = viewed ? View : (DisplayBox?)null;
            double r = degrees * (Math.PI / 180.0);
            double x = 300 + scaleX * 25 * Math.Cos(r) - scaleY * 25 * Math.Sin(r);
            double y = 200 + scaleX * 25 * Math.Sin(r) + scaleY * 25 * Math.Cos(r);

            // On the square: the square alone, a loop of its area. In the room's corner: the room and the square as an island.
            IReadOnlyList<CadBoundaryLoop> inside = PickAt(withInsert, x, y, within);
            CadBoundaryLoop square = Assert.Single(inside);
            Assert.Equal(2500.0 * Math.Abs(scaleX * scaleY), square.Area, 4);
            Assert.Equal(Signature(PickAt(exploded, x, y, within)), Signature(inside));

            IReadOnlyList<CadBoundaryLoop> corner = PickAt(withInsert, 100, 100, within);
            Assert.Equal(2, corner.Count);
            Assert.Equal(Signature(PickAt(exploded, 100, 100, within)), Signature(corner));
        }

        [Fact]
        public void ANestedInsertOnAnOffLayerUnderAShearedPlacing_IsJudgedByItsPartsAsBefore()
        {
            // OUT holds IN, a square of 40 on layer 0 turned 30 degrees, by an INSERT on the layer OFF, which is off. OUT is
            // stretched 2 by 1, which shears the turned INSERT: the library explodes it, and its lines, on layer 0, show.
            (CadDocument withInsert, CadDocument exploded) = Both(
                db =>
                {
                    var inner = new DxfBlockTableRecord { Name = "IN" };
                    db.BlockTable.Add(inner);
                    Square(inner, 0, 0, 40);
                    var outer = new DxfBlockTableRecord { Name = "OUT" };
                    db.BlockTable.Add(outer);
                    var nested = new DxfBlockReference(P3(0, 0), inner) { Rotation = 30.0 * (Math.PI / 180.0) };
                    outer.AppendEntity(nested);
                    nested.Layer = "OFF";
                    outer.AppendEntity(new DxfLine(P3(3000, 3000), P3(3010, 3000)));
                    return new DxfBlockReference(P3(400, 300), outer) { ScaleFactors = new GeoVector3(2.0, 1.0, 1.0) };
                },
                db => db.LayerTable.Add(new DxfLayerTableRecord { Name = "OFF", IsOff = true })
            );
            double r = 30.0 * (Math.PI / 180.0);
            double x = 400 + 2.0 * (20 * Math.Cos(r) - 20 * Math.Sin(r));
            double y = 300 + (20 * Math.Sin(r) + 20 * Math.Cos(r));

            foreach (DisplayBox? within in new DisplayBox?[] { null, View })
            {
                IReadOnlyList<CadBoundaryLoop> found = PickAt(withInsert, x, y, within);

                CadBoundaryLoop loop = Assert.Single(found);
                Assert.Equal(3200.0, loop.Area, 4);
                Assert.Equal(Signature(PickAt(exploded, x, y, within)), Signature(found));
            }
        }

        /// <summary>The entity kinds that a block may hold far from a room whose pick reads none of it, which the finder reads or refuses.</summary>
        private static DxfEntity FarEntity(string kind)
        {
            const double Far = 3000.0;

            switch (kind)
            {
                case "a line":
                    return new DxfLine(P3(Far, Far), P3(Far + 10, Far));
                case "a circle":
                    return new DxfCircle(P3(Far, Far), Up, 10.0);
                case "an arc":
                    return new DxfArc(P3(Far, Far), 10.0, 0.0, 1.5);
                case "an open polyline":
                    return Chain(false, P3(Far, Far), P3(Far + 10, Far), P3(Far + 10, Far + 10));
                case "a closed polyline":
                    return Chain(true, P3(Far, Far), P3(Far + 10, Far), P3(Far + 10, Far + 10));
                case "an old-style polyline":
                    return OldSquare(Far, Far, 10);
                case "a spline":
                    return Curve(0.0, 10.0);
                case "an ellipse":
                    return new DxfEllipse(P3(Far, Far), Up, new GeoVector3(10, 0, 0), 0.5, 0.0, 2.0 * Math.PI);
                case "a line of no length":
                    return new DxfLine(P3(Far, Far), P3(Far, Far));
                case "a short line that rises within the tolerance":
                    return new DxfLine(P3(Far, Far, 0.0), P3(Far + 0.5, Far, 0.0009));
                case "a short line that rises within the tolerance at five":
                    return new DxfLine(P3(Far, Far, 5.0), P3(Far + 0.5, Far, 5.0009));
                case "a line that climbs":
                    return new DxfLine(P3(Far, Far, 0.0), P3(Far + 10, Far, 5.0));
                case "a line off the floor":
                    return new DxfLine(P3(Far, Far, 5.0), P3(Far + 10, Far, 5.0));
                case "a circle off the floor":
                    return new DxfCircle(P3(Far, Far, 5.0), Up, 10.0);
                case "an arc off the floor":
                    return new DxfArc(P3(Far, Far, 5.0), 10.0, 0.0, 1.5);
                case "a closed polyline off the floor":
                {
                    DxfPolyline raised = Chain(true, P3(Far, Far), P3(Far + 10, Far), P3(Far + 10, Far + 10));
                    raised.Elevation = 5.0;
                    return raised;
                }
                case "a circle too small":
                    return new DxfCircle(P3(Far, Far), Up, 1E-5);
                case "an arc too small":
                    return new DxfArc(P3(Far, Far), 1E-5, 0.0, 1.5);
                case "a circle in a tilted plane":
                    return new DxfCircle(P3(Far, Far), new GeoVector3(0, 1, 1).Normalize(), 10.0);
                case "a closed polyline on a line":
                    return Chain(true, P3(Far, Far), P3(Far + 5, Far), P3(Far + 10, Far));
                case "a polyline of one corner":
                    return Chain(false, P3(Far, Far));
                case "a polyline of one place":
                    return Chain(false, P3(Far, Far), P3(Far, Far));
                case "an old-style polyline of one place":
                    return new DxfPolyline2d(
                        DxfPoly2dType.SimplePoly,
                        new[] { P3(Far, Far), P3(Far, Far) },
                        0.0,
                        false,
                        0.0,
                        0.0,
                        null
                    );
                case "a line 2E-15 above the floor":
                    return new DxfLine(P3(Far, Far, 2E-15), P3(Far + 10, Far, 2E-15));
                case "a circle 2E-15 above the floor":
                    return new DxfCircle(P3(Far, Far, 2E-15), Up, 10.0);
                case "an arc 2E-15 above the floor":
                    return new DxfArc(P3(Far, Far, 2E-15), 10.0, 0.0, 1.5);
                case "a closed polyline 2E-15 above the floor":
                {
                    DxfPolyline raised = Chain(true, P3(Far, Far), P3(Far + 10, Far), P3(Far + 10, Far + 10));
                    raised.Elevation = 2E-15;
                    return raised;
                }
                case "a spline off the floor":
                    return Curve(5.0, 10.0);
                case "a spline of one place":
                    return Curve(0.0, 0.0);
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind), kind, "not a kind");
            }
        }

        private static DxfPolyline Chain(bool closed, params GeoPoint3[] corners)
        {
            var chain = new DxfPolyline { Closed = closed };

            for (int i = 0; i < corners.Length; i++)
            {
                chain.AddVertexAt(i, new GeoPoint2(corners[i].X, corners[i].Y), 0.0, 0.0, 0.0);
            }

            return chain;
        }

        /// <summary>A cubic spline of four control points spread a size apart at the height z, near (3000, 3000).</summary>
        private static DxfSpline Curve(double z, double size) =>
            new DxfSpline(
                3,
                false,
                false,
                false,
                new[]
                {
                    P3(3000, 3000, z),
                    P3(3000 + size, 3000 + size, z),
                    P3(3000 + 2 * size, 3000 - size, z),
                    P3(3000 + 3 * size, 3000, z),
                },
                new double[] { 0, 0, 0, 0, 1, 1, 1, 1 },
                null,
                1E-10,
                1E-10
            );

        public static IEnumerable<object[]> SoundKinds()
        {
            foreach (
                string kind in new[]
                {
                    "a line",
                    "a circle",
                    "an arc",
                    "an open polyline",
                    "a closed polyline",
                    "an old-style polyline",
                    "a spline",
                    "an ellipse",
                    "a line 2E-15 above the floor",
                    "a circle 2E-15 above the floor",
                    "an arc 2E-15 above the floor",
                    "a closed polyline 2E-15 above the floor",
                    "a line off the floor",
                    "a circle off the floor",
                    "an arc off the floor",
                    "a closed polyline off the floor",
                    "a spline off the floor",
                    "a short line that rises within the tolerance",
                    "a short line that rises within the tolerance at five",
                }
            )
            {
                foreach (double scaleX in new[] { 1.0, 2.0, -1.0 })
                {
                    foreach (bool viewed in new[] { false, true })
                    {
                        yield return new object[] { kind, scaleX, viewed };
                    }
                }
            }
        }

        public static IEnumerable<object[]> RefusedKinds()
        {
            foreach (
                string kind in new[]
                {
                    "a line of no length",
                    "a line that climbs",
                    "a circle too small",
                    "an arc too small",
                    "a circle in a tilted plane",
                    "a closed polyline on a line",
                    "a polyline of one corner",
                    "a polyline of one place",
                    "an old-style polyline of one place",
                    "a spline of one place",
                }
            )
            {
                // A circle or an arc that the INSERT stretches 2 to 1 is read as an ellipse, which another rule refuses or not.
                foreach (
                    double scaleX in StretchedMakesAnEllipse(kind) ? new[] { 1.0, -1.0 } : new[] { 1.0, 2.0, -1.0 }
                )
                {
                    foreach (bool viewed in new[] { false, true })
                    {
                        yield return new object[] { kind, scaleX, viewed };
                    }
                }
            }
        }

        /// <summary>Whether a far entity of a kind that is refused is a circle or an arc, which an INSERT stretched 2 to 1 makes an ellipse of, read by another rule.</summary>
        private static bool StretchedMakesAnEllipse(string kind) =>
            kind.EndsWith("too small", StringComparison.Ordinal);

        private static CadDocument SquareAndFar(string kind, double scaleX)
        {
            var db = new DxfDatabase("AC1027");
            Room(db);
            var block = new DxfBlockTableRecord { Name = "FAR" };
            db.BlockTable.Add(block);
            Square(block, 0, 0, 50);
            block.AppendEntity(FarEntity(kind));
            db.ModelSpace.AppendEntity(
                new DxfBlockReference(P3(300, 200), block) { ScaleFactors = new GeoVector3(scaleX, 1.0, 1.0) }
            );
            return CadDocument.From(db, "far.dxf");
        }

        [Theory]
        [MemberData(nameof(SoundKinds))]
        public void AnEntityFarFromTheRoomThatTheFinderReads_LeavesTheSquareOfItsBlockFound(
            string kind,
            double scaleX,
            bool viewed
        )
        {
            CadDocument document = SquareAndFar(kind, scaleX);

            IReadOnlyList<CadBoundaryLoop> found = PickAt(
                document,
                300 + 25 * scaleX,
                225,
                viewed ? View : (DisplayBox?)null
            );

            CadBoundaryLoop square = Assert.Single(found);
            Assert.Equal(2500.0 * Math.Abs(scaleX), square.Area, 4);
        }

        [Theory]
        [MemberData(nameof(RefusedKinds))]
        public void AnEntityFarFromTheRoomThatTheFinderRefuses_IsLeftOutAndTheSquareOfItsBlockIsFound(
            string kind,
            double scaleX,
            bool viewed
        )
        {
            CadDocument document = SquareAndFar(kind, scaleX);

            IReadOnlyList<CadBoundaryLoop> found = PickAt(
                document,
                300 + 25 * scaleX,
                225,
                viewed ? View : (DisplayBox?)null
            );

            // Only the entity refused is left out, as AutoCAD 2021 leaves it out: the rest of the block still closes its square.
            CadBoundaryLoop square = Assert.Single(found);
            Assert.Equal(2500.0 * Math.Abs(scaleX), square.Area, 4);
        }

        public static IEnumerable<object[]> NestedPlacings()
        {
            // The outer INSERT as it is, turned 30 degrees, and mirrored.
            foreach (var (rotation, scaleX) in new[] { (0.0, 1.0), (30.0, 1.0), (0.0, -1.0) })
            {
                foreach (bool viewed in new[] { false, true })
                {
                    yield return new object[] { rotation, scaleX, viewed };
                }
            }
        }

        public static IEnumerable<object[]> NestedRefusedKinds()
        {
            foreach (
                object[] kind in RefusedKinds()
                    .Select(row => new[] { row[0] })
                    .GroupBy(row => (string)row[0])
                    .Select(g => g.First())
            )
            {
                foreach (object[] placing in NestedPlacings())
                {
                    yield return new object[] { kind[0], placing[0], placing[1], placing[2] };
                }
            }
        }

        public static IEnumerable<object[]> NestedSoundKinds()
        {
            foreach (
                object[] kind in SoundKinds()
                    .Select(row => new[] { row[0] })
                    .GroupBy(row => (string)row[0])
                    .Select(g => g.First())
            )
            {
                foreach (object[] placing in NestedPlacings())
                {
                    yield return new object[] { kind[0], placing[0], placing[1], placing[2] };
                }
            }
        }

        /// <summary>A room 800 by 600 and a block of a square 50 by 50 and an INSERT of a second block that holds one far entity, the block placed at (300, 200).</summary>
        private static CadDocument SquareAndNestedFar(string kind, double rotation, double scaleX)
        {
            var db = new DxfDatabase("AC1027");
            Room(db);
            var inner = new DxfBlockTableRecord { Name = "IN" };
            db.BlockTable.Add(inner);
            inner.AppendEntity(FarEntity(kind));
            var block = new DxfBlockTableRecord { Name = "FAR" };
            db.BlockTable.Add(block);
            Square(block, 0, 0, 50);
            block.AppendEntity(new DxfBlockReference(P3(0, 0), inner));
            db.ModelSpace.AppendEntity(
                new DxfBlockReference(P3(300, 200), block)
                {
                    ScaleFactors = new GeoVector3(scaleX, 1.0, 1.0),
                    Rotation = rotation * (Math.PI / 180.0),
                }
            );
            return CadDocument.From(db, "nested.dxf");
        }

        [Theory]
        [MemberData(nameof(NestedRefusedKinds))]
        public void AnEntityFarFromTheRoomInABlockNestedInTheBlock_IsLeftOutAndTheSquareIsFound(
            string kind,
            double rotation,
            double scaleX,
            bool viewed
        )
        {
            CadDocument document = SquareAndNestedFar(kind, rotation, scaleX);

            IReadOnlyList<CadBoundaryLoop> found = PickAt(document, 100, 100, viewed ? View : (DisplayBox?)null);

            // The finder refuses the entity when it opens the nested block and leaves out that entity only: the room and the square.
            Assert.Equal(2, found.Count);
            Assert.Contains(found, loop => Math.Abs(loop.Area - 2500.0) < 1E-4);
            Assert.Contains(found, loop => Math.Abs(loop.Area - 480000.0) < 1E-4);
        }

        [Theory]
        [MemberData(nameof(NestedSoundKinds))]
        public void AnEntityFarFromTheRoomThatTheFinderReadsInABlockNestedInTheBlock_LeavesTheSquareFound(
            string kind,
            double rotation,
            double scaleX,
            bool viewed
        )
        {
            CadDocument document = SquareAndNestedFar(kind, rotation, scaleX);

            IReadOnlyList<CadBoundaryLoop> found = PickAt(document, 100, 100, viewed ? View : (DisplayBox?)null);

            Assert.Equal(2, found.Count);
            Assert.Contains(found, loop => Math.Abs(loop.Area - 2500.0) < 1E-4);
        }

        [Theory]
        [InlineData(760.0, 1.0, 1.0, 0.0, 2)]
        [InlineData(800.0, 1.0, 1.0, 180.0, 2)]
        [InlineData(800.0, -1.0, 1.0, 0.0, 1)]
        [InlineData(760.0, 1.0, -1.0, 0.0, 1)]
        [InlineData(800.0, -1.0, -1.0, 0.0, 2)]
        public void ATextAtTheEdgeOfTheSearchMirroredOrNot_IsAnIslandAsItsExplodedTextIs(
            double insertX,
            double scaleX,
            double scaleY,
            double degrees,
            int fewestLoops
        )
        {
            // The text lies in the room just inside the right wall, 5 to 30 long and 4 high in its block, and the INSERT puts it
            // there turned or mirrored from the other side of the wall: a box of the text mapped the wrong way would lie outside
            // the room, and the text be left out. A text mirrored in one axis is no island, as the same text exploded is none.
            (CadDocument withInsert, CadDocument exploded) = Both(db =>
            {
                var block = new DxfBlockTableRecord { Name = "TXT" };
                db.BlockTable.Add(block);
                var text = new DxfDBText();
                block.AppendEntity(text);
                text.TextString = "ABCD";
                text.Height = 4.0;
                text.Position = new GeoPoint3(5, 0, 0);
                block.AppendEntity(new DxfLine(P3(3000, 3000), P3(3010, 3000)));
                return new DxfBlockReference(P3(insertX, 300), block)
                {
                    Rotation = degrees * (Math.PI / 180.0),
                    ScaleFactors = new GeoVector3(scaleX, scaleY, 1.0),
                };
            });

            foreach (DisplayBox? within in new DisplayBox?[] { null, View })
            {
                string[] expected = Signature(PickAt(exploded, 100, 100, within));
                string[] found = Signature(PickAt(withInsert, 100, 100, within));

                Assert.True(expected.Length >= fewestLoops, "the oracle holds " + expected.Length + " loops");
                Assert.Equal(expected, found);
            }
        }
    }
}
