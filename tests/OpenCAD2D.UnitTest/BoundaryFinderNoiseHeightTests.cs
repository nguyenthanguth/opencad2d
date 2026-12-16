using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The areas HATCH and BOUNDARY find where what closes them lies a hair off the floor, as a drawing moved and turned
    /// leaves it (a height of 2E-15 for a height of nought): such a block closes an area as the same block at height nought
    /// does, objects within the point tolerance of the floor being on it. OpenCAD2D still refuses a height that is real (5 up,
    /// or a hundredth of a millimetre up) and leaves its INSERT out; AutoCAD 2021 projects such objects onto the plane and
    /// closes the area with them, which is a separate item and is not tested here.
    /// </summary>
    public class BoundaryFinderNoiseHeightTests
    {
        private static readonly GeoVector3 Up = new GeoVector3(0, 0, 1);
        private static readonly DisplayBox View = new DisplayBox(-50, -50, 850, 650);

        /// <summary>The room 800 by 600, whose area it is where nothing closes a smaller one.</summary>
        private const double RoomArea = 480000.0;

        private static GeoPoint3 P3(double x, double y, double z) => new GeoPoint3(x, y, z);

        private static void Room(DxfDatabase db)
        {
            GeoPoint3[] corners = { P3(0, 0, 0), P3(800, 0, 0), P3(800, 600, 0), P3(0, 600, 0) };

            for (int i = 0; i < 4; i++)
            {
                db.ModelSpace.AppendEntity(new DxfLine(corners[i], corners[(i + 1) % 4]));
            }
        }

        /// <summary>A shape of a kind, 50 across with its corner at the origin, at a height, as entities of a block or of a space.</summary>
        private static IEnumerable<DxfEntity> Shape(string kind, double height, double dx = 0.0, double dy = 0.0)
        {
            switch (kind)
            {
                case "four lines":
                    GeoPoint3[] corners =
                    {
                        P3(dx, dy, height),
                        P3(dx + 50, dy, height),
                        P3(dx + 50, dy + 50, height),
                        P3(dx, dy + 50, height),
                    };

                    for (int i = 0; i < 4; i++)
                    {
                        yield return new DxfLine(corners[i], corners[(i + 1) % 4]);
                    }

                    break;
                case "a circle":
                    yield return new DxfCircle(P3(dx + 25, dy + 25, height), Up, 25.0);
                    break;
                case "two arcs":
                    yield return new DxfArc(P3(dx + 25, dy + 25, height), 25.0, 0.0, Math.PI);
                    yield return new DxfArc(P3(dx + 25, dy + 25, height), 25.0, Math.PI, 2.0 * Math.PI);
                    break;
                case "a closed polyline":
                    var chain = new DxfPolyline { Closed = true, Elevation = height };
                    chain.AddVertexAt(0, new GeoPoint2(dx, dy), 0.0, 0.0, 0.0);
                    chain.AddVertexAt(1, new GeoPoint2(dx + 50, dy), 0.0, 0.0, 0.0);
                    chain.AddVertexAt(2, new GeoPoint2(dx + 50, dy + 50), 0.0, 0.0, 0.0);
                    chain.AddVertexAt(3, new GeoPoint2(dx, dy + 50), 0.0, 0.0, 0.0);
                    yield return chain;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind), kind, "not a kind");
            }
        }

        private static double AreaOf(string kind) =>
            kind == "four lines" || kind == "a closed polyline" ? 2500.0 : Math.PI * 625.0;

        /// <summary>The room with an INSERT at (300, 200, <paramref name="insertHeight"/>) of a block that holds the shape at a height.</summary>
        private static CadDocument InsertOf(string kind, double height, double insertHeight = 0.0)
        {
            var db = new DxfDatabase("AC1027");
            Room(db);
            var block = new DxfBlockTableRecord { Name = "SHAPE" };
            db.BlockTable.Add(block);

            foreach (DxfEntity part in Shape(kind, height))
            {
                block.AppendEntity(part);
            }

            db.ModelSpace.AppendEntity(new DxfBlockReference(P3(300, 200, insertHeight), block));
            return CadDocument.From(db, "noise-height.dxf");
        }

        /// <summary>The room with the shape drawn in the space itself, at (300, 200).</summary>
        private static CadDocument SpaceOf(string kind, double height)
        {
            var db = new DxfDatabase("AC1027");
            Room(db);

            foreach (DxfEntity part in Shape(kind, height, 300, 200))
            {
                db.ModelSpace.AppendEntity(part);
            }

            return CadDocument.From(db, "noise-height.dxf");
        }

        private static IReadOnlyList<CadBoundaryLoop> Pick(CadDocument document, DisplayBox? within) =>
            CadBoundaryFinder.Find(document, document.ModelSpace, new GeoPoint2(325, 225), Tolerance.Default, within);

        public static IEnumerable<object[]> Kinds()
        {
            foreach (string kind in new[] { "four lines", "a circle", "two arcs", "a closed polyline" })
            {
                foreach (bool viewed in new[] { false, true })
                {
                    yield return new object[] { kind, viewed };
                }
            }
        }

        [Theory]
        [MemberData(nameof(Kinds))]
        public void ABlockAtHeightNought_ClosesItsAreaAsBefore(string kind, bool viewed)
        {
            IReadOnlyList<CadBoundaryLoop> found = Pick(InsertOf(kind, 0.0), viewed ? View : (DisplayBox?)null);

            CadBoundaryLoop loop = Assert.Single(found);
            Assert.Equal(AreaOf(kind), loop.Area, 1);
        }

        [Theory]
        [MemberData(nameof(Kinds))]
        public void ABlockWhoseEntitiesLieA2eMinus15OffTheFloor_ClosesItsAreaAsAtHeightNought(string kind, bool viewed)
        {
            IReadOnlyList<CadBoundaryLoop> found = Pick(InsertOf(kind, 2E-15), viewed ? View : (DisplayBox?)null);

            CadBoundaryLoop loop = Assert.Single(found);
            Assert.Equal(AreaOf(kind), loop.Area, 1);
        }

        [Theory]
        [MemberData(nameof(Kinds))]
        public void ABlockWhoseEntitiesLieAHairUnderTheTolerance_ClosesItsAreaAsAtHeightNought(string kind, bool viewed)
        {
            IReadOnlyList<CadBoundaryLoop> found = Pick(InsertOf(kind, -4E-4), viewed ? View : (DisplayBox?)null);

            CadBoundaryLoop loop = Assert.Single(found);
            Assert.Equal(AreaOf(kind), loop.Area, 1);
        }

        [Theory]
        [MemberData(nameof(Kinds))]
        public void ABlockInsertedA2eMinus15OffTheFloor_ClosesItsAreaAsAtHeightNought(string kind, bool viewed)
        {
            IReadOnlyList<CadBoundaryLoop> found = Pick(InsertOf(kind, 0.0, 2E-15), viewed ? View : (DisplayBox?)null);

            CadBoundaryLoop loop = Assert.Single(found);
            Assert.Equal(AreaOf(kind), loop.Area, 1);
        }

        [Theory]
        [MemberData(nameof(Kinds))]
        public void TheShapeDrawnInTheSpaceA2eMinus15OffTheFloor_ClosesItsAreaAsAtHeightNought(string kind, bool viewed)
        {
            IReadOnlyList<CadBoundaryLoop> found = Pick(SpaceOf(kind, 2E-15), viewed ? View : (DisplayBox?)null);

            CadBoundaryLoop loop = Assert.Single(found);
            Assert.Equal(AreaOf(kind), loop.Area, 1);
        }

        [Theory]
        [MemberData(nameof(Kinds))]
        public void ABlockWhoseEntitiesReallyStandAbove_IsStillLeftOutWholeAsBefore(string kind, bool viewed)
        {
            foreach (double height in new[] { 5.0, 0.01 })
            {
                IReadOnlyList<CadBoundaryLoop> found = Pick(InsertOf(kind, height), viewed ? View : (DisplayBox?)null);

                CadBoundaryLoop room = Assert.Single(found);
                Assert.Equal(RoomArea, room.Area, 1);
            }
        }

        [Theory]
        [MemberData(nameof(Kinds))]
        public void ABlockInsertedReallyAbove_IsStillLeftOutWholeAsBefore(string kind, bool viewed)
        {
            IReadOnlyList<CadBoundaryLoop> found = Pick(InsertOf(kind, 0.0, 5.0), viewed ? View : (DisplayBox?)null);

            CadBoundaryLoop room = Assert.Single(found);
            Assert.Equal(RoomArea, room.Area, 1);
        }

        public static IEnumerable<object[]> Placed()
        {
            // A line of the block that the finder is given 5E-10 of height or 5E-11 of height, 3 000 away from the room or in
            // the square the block closes.
            foreach (bool far in new[] { true, false })
            {
                foreach (bool viewed in new[] { false, true })
                {
                    yield return new object[] { far, viewed };
                }
            }
        }

        /// <summary>The room with an INSERT of a block of a square 50 by 50 and a line at a height, far from the room or in the square.</summary>
        private static CadDocument SquareAndALineAt(double height, bool far)
        {
            var db = new DxfDatabase("AC1027");
            Room(db);
            var block = new DxfBlockTableRecord { Name = "SHAPE" };
            db.BlockTable.Add(block);

            foreach (DxfEntity part in Shape("four lines", 0.0))
            {
                block.AppendEntity(part);
            }

            double x = far ? 3000.0 : 10.0;
            double y = far ? 3000.0 : 10.0;
            block.AppendEntity(new DxfLine(P3(x, y, height), P3(x + 5, y, height)));
            db.ModelSpace.AppendEntity(new DxfBlockReference(P3(300, 200, 0.0), block));
            return CadDocument.From(db, "tight-tolerance.dxf");
        }

        [Theory]
        [MemberData(nameof(Placed))]
        public void ALineBetweenTheToleranceAndOneNanometre_LeavesItsInsertOutAsTheReaderRefusesIt_WhereverItLies(
            bool far,
            bool viewed
        )
        {
            // The reader is given the point tolerance 1E-10 itself, not the 1E-9 the search never goes under: a line 5E-10 up is
            // off the floor for it, whether the cull sees the line near the room or far from it.
            var tight = new Tolerance(1E-10, 1E-9);
            CadDocument document = SquareAndALineAt(5E-10, far);

            IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.Find(
                document,
                document.ModelSpace,
                new GeoPoint2(325, 225),
                tight,
                viewed ? View : (DisplayBox?)null
            );

            CadBoundaryLoop room = Assert.Single(found);
            Assert.Equal(RoomArea, room.Area, 1);
        }

        [Theory]
        [MemberData(nameof(Placed))]
        public void ALineUnderTheTolerance_KeepsItsInsertWhereverItLies(bool far, bool viewed)
        {
            var tight = new Tolerance(1E-10, 1E-9);
            CadDocument document = SquareAndALineAt(5E-11, far);

            IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.Find(
                document,
                document.ModelSpace,
                new GeoPoint2(325, 225),
                tight,
                viewed ? View : (DisplayBox?)null
            );

            Assert.Equal(2500.0, Assert.Single(found).Area, 1);
        }
    }
}
