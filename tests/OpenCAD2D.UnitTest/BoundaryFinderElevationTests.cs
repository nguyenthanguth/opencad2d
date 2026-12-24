using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The areas HATCH and BOUNDARY find where what closes them stands at a height, as AutoCAD 2021 finds them (accoreconsole,
    /// <c>-HATCH</c> with a pick point and Retain boundary on, 2026-12-19): the objects are taken at any elevation and
    /// projected onto the plane of the drawing, so a square of lines at 5, a closed polyline at 5, a block whose lines are at 5
    /// or which is inserted at 5, and horizontal lines each at a height of its own, close the same area as at height nought.
    /// What stays out is a line that climbs: one that rises more than 1.42E-3 of its run (and more than the point tolerance) (1.40 over 1000 is taken, 1.425 is not).
    /// </summary>
    public class BoundaryFinderElevationTests
    {
        private static readonly GeoVector3 Up = new GeoVector3(0, 0, 1);
        private static readonly GeoVector3 Down = new GeoVector3(0, 0, -1);
        private static readonly DisplayBox View = new DisplayBox(-50, -50, 850, 650);
        private static readonly Tolerance Tol = Tolerance.Default;

        private static GeoPoint3 P3(double x, double y, double z) => new GeoPoint3(x, y, z);

        private static DxfLine Line(double x0, double y0, double z0, double x1, double y1, double z1) =>
            new DxfLine(P3(x0, y0, z0), P3(x1, y1, z1));

        /// <summary>The room 800 by 600 at height nought, the area a pick finds where nothing closes a smaller one.</summary>
        private static void Room(DxfDatabase db)
        {
            GeoPoint3[] corners = { P3(0, 0, 0), P3(800, 0, 0), P3(800, 600, 0), P3(0, 600, 0) };

            for (int i = 0; i < 4; i++)
            {
                db.ModelSpace.AppendEntity(new DxfLine(corners[i], corners[(i + 1) % 4]));
            }
        }

        private const double RoomArea = 480000.0;

        /// <summary>The area of the 64-sided polygon a selected whole ellipse (25 by 12.5) is made into.</summary>
        private static readonly double SampledEllipse = 0.5 * 64 * 25.0 * 12.5 * Math.Sin(2.0 * Math.PI / 64);

        /// <summary>A shape of a kind, 50 across with its corner at (dx, dy), at a height.</summary>
        private static IEnumerable<DxfEntity> Shape(string kind, double height, double dx, double dy)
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
                case "a circle with its normal down":
                    yield return new DxfCircle(P3(dx + 25, dy + 25, height), Down, 25.0);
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
                case "a closed polyline with its normal down":
                    // The plane turned over: its x is the world's -x, so the square stands at -x - 50 to -x in the plane.
                    var mirrored = new DxfPolyline
                    {
                        Closed = true,
                        Normal = Down,
                        Elevation = height,
                    };
                    mirrored.AddVertexAt(0, new GeoPoint2(-dx, dy), 0.0, 0.0, 0.0);
                    mirrored.AddVertexAt(1, new GeoPoint2(-dx - 50, dy), 0.0, 0.0, 0.0);
                    mirrored.AddVertexAt(2, new GeoPoint2(-dx - 50, dy + 50), 0.0, 0.0, 0.0);
                    mirrored.AddVertexAt(3, new GeoPoint2(-dx, dy + 50), 0.0, 0.0, 0.0);
                    yield return mirrored;
                    break;
                case "an old polyline":
                    var old = new DxfPolyline2d { Closed = true, Elevation = height };
                    old.AppendVertex(new DxfVertex2d(P3(dx, dy, height), 0.0, 0.0, 0.0, 0.0));
                    old.AppendVertex(new DxfVertex2d(P3(dx + 50, dy, height), 0.0, 0.0, 0.0, 0.0));
                    old.AppendVertex(new DxfVertex2d(P3(dx + 50, dy + 50, height), 0.0, 0.0, 0.0, 0.0));
                    old.AppendVertex(new DxfVertex2d(P3(dx, dy + 50, height), 0.0, 0.0, 0.0, 0.0));
                    yield return old;
                    break;
                case "an ellipse":
                    yield return new DxfEllipse(
                        P3(dx + 25, dy + 25, height),
                        Up,
                        new GeoVector3(25, 0, 0),
                        0.5,
                        0.0,
                        2.0 * Math.PI
                    );
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind), kind, "not a kind");
            }
        }

        private static double AreaOf(string kind) =>
            kind == "an ellipse" ? Math.PI * 25.0 * 12.5
            : kind.Contains("circle") || kind == "two arcs" ? Math.PI * 625.0
            : 2500.0;

        public static IEnumerable<object[]> Kinds()
        {
            foreach (
                string kind in new[]
                {
                    "four lines",
                    "a circle",
                    "a circle with its normal down",
                    "two arcs",
                    "a closed polyline",
                    "a closed polyline with its normal down",
                    "an old polyline",
                    "an ellipse",
                }
            )
            {
                foreach (bool viewed in new[] { false, true })
                {
                    yield return new object[] { kind, viewed };
                }
            }
        }

        private static IReadOnlyList<CadBoundaryLoop> Pick(
            CadDocument document,
            bool viewed,
            double x = 325,
            double y = 225
        ) =>
            CadBoundaryFinder.Find(
                document,
                document.ModelSpace,
                new GeoPoint2(x, y),
                Tol,
                viewed ? View : (DisplayBox?)null
            );

        private static CadDocument SpaceOf(string kind, double height)
        {
            var db = new DxfDatabase("AC1027");
            Room(db);

            foreach (DxfEntity part in Shape(kind, height, 300, 200))
            {
                db.ModelSpace.AppendEntity(part);
            }

            return CadDocument.From(db, "elevation.dxf");
        }

        /// <summary>The room with an INSERT at (300, 200, insertHeight) of a block that holds the shape at a height.</summary>
        private static CadDocument InsertOf(string kind, double height, double insertHeight)
        {
            var db = new DxfDatabase("AC1027");
            Room(db);
            var block = new DxfBlockTableRecord { Name = "SHAPE" };
            db.BlockTable.Add(block);

            foreach (DxfEntity part in Shape(kind, height, 0, 0))
            {
                block.AppendEntity(part);
            }

            db.ModelSpace.AppendEntity(new DxfBlockReference(P3(300, 200, insertHeight), block));
            return CadDocument.From(db, "elevation.dxf");
        }

        [Theory]
        [MemberData(nameof(Kinds))]
        public void TheShapeDrawnInTheSpaceAtHeightFive_ClosesItsAreaAsAtHeightNought(string kind, bool viewed)
        {
            foreach (double height in new[] { 0.0, 5.0, -5.0, 0.01 })
            {
                CadBoundaryLoop loop = Assert.Single(Pick(SpaceOf(kind, height), viewed));
                Assert.Equal(AreaOf(kind), loop.Area, 1);
            }
        }

        [Theory]
        [MemberData(nameof(Kinds))]
        public void ABlockWhoseEntitiesStandAtHeightFive_ClosesItsAreaAsAtHeightNought(string kind, bool viewed)
        {
            foreach (double height in new[] { 5.0, -5.0, 0.01 })
            {
                CadBoundaryLoop loop = Assert.Single(Pick(InsertOf(kind, height, 0.0), viewed));
                Assert.Equal(AreaOf(kind), loop.Area, 1);
            }
        }

        [Theory]
        [MemberData(nameof(Kinds))]
        public void ABlockInsertedAtHeightFive_ClosesItsAreaAsAtHeightNought(string kind, bool viewed)
        {
            CadBoundaryLoop loop = Assert.Single(Pick(InsertOf(kind, 0.0, 5.0), viewed));
            Assert.Equal(AreaOf(kind), loop.Area, 1);
        }

        [Theory]
        [MemberData(nameof(Kinds))]
        public void ABlockWhoseEntitiesAreAtTwoAndInsertedAtThree_ClosesItsAreaAsAtHeightNought(
            string kind,
            bool viewed
        )
        {
            CadBoundaryLoop loop = Assert.Single(Pick(InsertOf(kind, 2.0, 3.0), viewed));
            Assert.Equal(AreaOf(kind), loop.Area, 1);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ABlockInsideABlock_BothAboveTheFloor_ClosesItsArea(bool viewed)
        {
            var db = new DxfDatabase("AC1027");
            Room(db);
            var inner = new DxfBlockTableRecord { Name = "INNER" };
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            db.BlockTable.Add(inner);
            db.BlockTable.Add(outer);

            foreach (DxfEntity part in Shape("four lines", 5.0, 0, 0))
            {
                inner.AppendEntity(part);
            }

            outer.AppendEntity(new DxfBlockReference(P3(0, 0, 2.0), inner));
            db.ModelSpace.AppendEntity(new DxfBlockReference(P3(300, 200, 1.0), outer));
            CadDocument document = CadDocument.From(db, "elevation.dxf");

            Assert.Equal(2500.0, Assert.Single(Pick(document, viewed)).Area, 1);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void HorizontalLinesEachAtAHeightOfItsOwn_CloseTheirArea(bool viewed)
        {
            var db = new DxfDatabase("AC1027");
            Room(db);
            db.ModelSpace.AppendEntity(Line(300, 200, 1, 350, 200, 1));
            db.ModelSpace.AppendEntity(Line(350, 200, 2, 350, 250, 2));
            db.ModelSpace.AppendEntity(Line(350, 250, 3, 300, 250, 3));
            db.ModelSpace.AppendEntity(Line(300, 250, 4, 300, 200, 4));
            CadDocument document = CadDocument.From(db, "elevation.dxf");

            Assert.Equal(2500.0, Assert.Single(Pick(document, viewed)).Area, 1);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TwoLinesAtNoughtAndTwoAtFive_CloseTheirArea(bool viewed)
        {
            var db = new DxfDatabase("AC1027");
            Room(db);
            db.ModelSpace.AppendEntity(Line(300, 200, 0, 350, 200, 0));
            db.ModelSpace.AppendEntity(Line(350, 200, 5, 350, 250, 5));
            db.ModelSpace.AppendEntity(Line(350, 250, 0, 300, 250, 0));
            db.ModelSpace.AppendEntity(Line(300, 250, 5, 300, 200, 5));
            CadDocument document = CadDocument.From(db, "elevation.dxf");

            Assert.Equal(2500.0, Assert.Single(Pick(document, viewed)).Area, 1);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ABlockOfLinesEachAtAHeightOfItsOwn_ClosesItsArea(bool viewed)
        {
            var db = new DxfDatabase("AC1027");
            Room(db);
            var block = new DxfBlockTableRecord { Name = "SHAPE" };
            db.BlockTable.Add(block);
            block.AppendEntity(Line(0, 0, 1, 50, 0, 1));
            block.AppendEntity(Line(50, 0, 2, 50, 50, 2));
            block.AppendEntity(Line(50, 50, 3, 0, 50, 3));
            block.AppendEntity(Line(0, 50, 4, 0, 0, 4));
            db.ModelSpace.AppendEntity(new DxfBlockReference(P3(300, 200, 0), block));
            CadDocument document = CadDocument.From(db, "elevation.dxf");

            Assert.Equal(2500.0, Assert.Single(Pick(document, viewed)).Area, 1);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AnIslandAtHeightFive_InsideALoopAtNought_IsAnIsland(bool viewed)
        {
            var db = new DxfDatabase("AC1027");
            Room(db);

            foreach (DxfEntity part in Shape("a closed polyline", 5.0, 300, 200))
            {
                db.ModelSpace.AppendEntity(part);
            }

            CadDocument document = CadDocument.From(db, "elevation.dxf");

            // A point in the room, outside the island: the room and the island inside it.
            IReadOnlyList<CadBoundaryLoop> found = Pick(document, viewed, 100, 100);

            Assert.Equal(2, found.Count);
            Assert.Equal(RoomArea, found[0].Area, 1);
            Assert.Equal(0, found[0].Depth);
            Assert.Equal(2500.0, found[1].Area, 1);
            Assert.Equal(1, found[1].Depth);
        }

        [Fact]
        public void TwoSquaresOneOverTheOtherAtNoughtAndFive_GiveTheSquareOnce()
        {
            var db = new DxfDatabase("AC1027");

            foreach (double height in new[] { 0.0, 5.0 })
            {
                foreach (DxfEntity part in Shape("four lines", height, 0, 0))
                {
                    db.ModelSpace.AppendEntity(part);
                }
            }

            CadDocument document = CadDocument.From(db, "elevation.dxf");

            Assert.Equal(2500.0, Assert.Single(Pick(document, false, 25, 25)).Area, 1);
        }

        [Fact]
        public void ALineAtNineAcrossASquareAtNought_CutsTheSquareInTwo()
        {
            var db = new DxfDatabase("AC1027");

            foreach (DxfEntity part in Shape("four lines", 0.0, 0, 0))
            {
                db.ModelSpace.AppendEntity(part);
            }

            db.ModelSpace.AppendEntity(Line(25, -10, 9, 25, 60, 9));
            CadDocument document = CadDocument.From(db, "elevation.dxf");

            Assert.Equal(1250.0, Assert.Single(Pick(document, false, 10, 25)).Area, 1);
        }

        /// <summary>A square of 1000 whose right side climbs by a height over its run, the others at nought.</summary>
        private static CadDocument SquareWithAClimb(double climb, bool inBlock)
        {
            var db = new DxfDatabase("AC1027");
            DxfEntity[] sides =
            {
                Line(0, 0, 0, 1000, 0, 0),
                Line(1000, 0, 0, 1000, 1000, climb),
                Line(1000, 1000, 0, 0, 1000, 0),
                Line(0, 1000, 0, 0, 0, 0),
            };

            if (inBlock)
            {
                var block = new DxfBlockTableRecord { Name = "SQUARE" };
                db.BlockTable.Add(block);

                foreach (DxfEntity side in sides)
                {
                    block.AppendEntity(side);
                }

                db.ModelSpace.AppendEntity(new DxfBlockReference(P3(0, 0, 0), block));
            }
            else
            {
                foreach (DxfEntity side in sides)
                {
                    db.ModelSpace.AppendEntity(side);
                }
            }

            return CadDocument.From(db, "elevation.dxf");
        }

        [Theory]
        [InlineData(1.0, false)]
        [InlineData(1.0, true)]
        [InlineData(1.4, false)]
        [InlineData(1.4, true)]
        [InlineData(0.0, false)]
        public void ALineThatClimbsNoMoreThan1p42ThousandthsOfItsRun_IsTakenAsFlat(double climb, bool inBlock)
        {
            CadDocument document = SquareWithAClimb(climb, inBlock);

            CadBoundaryLoop loop = Assert.Single(
                CadBoundaryFinder.Find(document, document.ModelSpace, new GeoPoint2(500, 500), Tol, null)
            );
            Assert.Equal(1000000.0, loop.Area, 1);
        }

        [Theory]
        [InlineData(1.45, false)]
        [InlineData(1.45, true)]
        [InlineData(2.0, false)]
        [InlineData(5.0, false)]
        [InlineData(100.0, true)]
        public void ALineThatClimbsMoreThanThat_IsNotTakenAndLeavesTheSquareOpen(double climb, bool inBlock)
        {
            CadDocument document = SquareWithAClimb(climb, inBlock);

            Assert.Null(CadBoundaryFinder.Find(document, document.ModelSpace, new GeoPoint2(500, 500), Tol, null));
        }

        private static DxfSpline ClosedSpline(double height, double dx = 0.0, double dy = 0.0) =>
            new DxfSpline(
                3,
                false,
                true,
                false,
                new[]
                {
                    P3(dx, dy, height),
                    P3(dx + 50, dy, height),
                    P3(dx + 50, dy + 50, height),
                    P3(dx, dy + 50, height),
                    P3(dx, dy, height),
                },
                new[] { 0.0, 0.0, 0.0, 0.0, 0.5, 1.0, 1.0, 1.0, 1.0 },
                null,
                1E-10,
                1E-9
            );

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AClosedSplineAtHeightFive_ClosesTheAreaItClosesAtHeightNought(bool viewed)
        {
            var flat = new DxfDatabase("AC1027");
            Room(flat);
            flat.ModelSpace.AppendEntity(ClosedSpline(0.0, 300, 200));
            var raised = new DxfDatabase("AC1027");
            Room(raised);
            raised.ModelSpace.AppendEntity(ClosedSpline(5.0, 300, 200));

            CadBoundaryLoop expected = Assert.Single(Pick(CadDocument.From(flat, "elevation.dxf"), viewed));
            CadBoundaryLoop actual = Assert.Single(Pick(CadDocument.From(raised, "elevation.dxf"), viewed));

            Assert.True(expected.Area < 2500.0 && expected.Area > 1000.0);
            Assert.Equal(expected.Area, actual.Area, 3);
        }

        [Fact]
        public void AClosedSplineSelectedAtHeightFive_MakesTheLoopItMakesAtHeightNought()
        {
            double[] areas = new double[2];

            for (int i = 0; i < 2; i++)
            {
                var db = new DxfDatabase("AC1027");
                DxfSpline spline = ClosedSpline(i == 0 ? 0.0 : 5.0);
                db.ModelSpace.AppendEntity(spline);
                CadDocument document = CadDocument.From(db, "elevation.dxf");

                CadBoundaryLoop loop = Assert.Single(
                    CadBoundaryFinder.FromObjects(document, new[] { spline.Handle }, Tol, out int passed)
                );
                Assert.Equal(0, passed);
                areas[i] = loop.Area;
            }

            Assert.Equal(areas[0], areas[1], 3);
        }

        public static IEnumerable<object[]> SelectedKinds()
        {
            foreach (
                string kind in new[]
                {
                    "four lines",
                    "a circle",
                    "a circle with its normal down",
                    "two arcs",
                    "a closed polyline",
                    "a closed polyline with its normal down",
                    "an old polyline",
                    "an ellipse",
                }
            )
            {
                yield return new object[] { kind };
            }
        }

        [Theory]
        [MemberData(nameof(SelectedKinds))]
        public void ObjectsSelectedAtHeightFive_MakeTheLoopTheyMakeAtHeightNought(string kind)
        {
            foreach (double height in new[] { 0.0, 5.0, -5.0 })
            {
                var db = new DxfDatabase("AC1027");
                var handles = new List<string>();

                foreach (DxfEntity part in Shape(kind, height, 300, 200))
                {
                    db.ModelSpace.AppendEntity(part);
                    handles.Add(part.Handle);
                }

                CadDocument document = CadDocument.From(db, "elevation.dxf");

                CadBoundaryLoop loop = Assert.Single(
                    CadBoundaryFinder.FromObjects(document, handles, Tol, out int passed)
                );
                Assert.Equal(0, passed);
                Assert.Equal(kind == "an ellipse" ? SampledEllipse : AreaOf(kind), loop.Area, 1);
            }
        }

        [Theory]
        [MemberData(nameof(SelectedKinds))]
        public void ABlockSelectedWhoseEntitiesAreAtHeightFiveAndWhichIsInsertedAtThree_MakesItsLoops(string kind)
        {
            CadDocument document = InsertOf(kind, 5.0, 3.0);
            string insert = document.ModelSpace.Block.OfType<DxfBlockReference>().Select(r => r.Handle).Single();

            // AutoCAD 2021 (accoreconsole, -HATCH Select objects): the loose lines of a block are not joined, each is a loop of
            // its own flagged NotClosed, four of them for four lines and two for two arcs.
            if (kind == "four lines" || kind == "two arcs")
            {
                IReadOnlyList<CadBoundaryLoop> open = CadBoundaryFinder.FromObjects(
                    document,
                    new[] { insert },
                    Tol,
                    out _
                );
                Assert.Equal(kind == "four lines" ? 4 : 2, open.Count);
                Assert.All(open, o => Assert.Equal(0.0, o.Area));
                return;
            }

            CadBoundaryLoop loop = Assert.Single(
                CadBoundaryFinder.FromObjects(document, new[] { insert }, Tol, out int passed)
            );
            Assert.Equal(0, passed);
            Assert.Equal(kind == "an ellipse" ? SampledEllipse : AreaOf(kind), loop.Area, 1);
        }

        /// <summary>The box a loop's outline fills, as (min x, max x, min y, max y).</summary>
        private static double[] BoxOf(CadBoundaryLoop loop) =>
            new[]
            {
                loop.Outline.Min(p => p.X),
                loop.Outline.Max(p => p.X),
                loop.Outline.Min(p => p.Y),
                loop.Outline.Max(p => p.Y),
            };

        private static void AssertBox(double[] expected, CadBoundaryLoop loop, double delta = 1E-6)
        {
            double[] box = BoxOf(loop);

            for (int i = 0; i < 4; i++)
            {
                Assert.InRange(box[i], expected[i] - delta, expected[i] + delta);
            }
        }

        private static DxfBlockTableRecord NewBlock(DxfDatabase db)
        {
            var block = new DxfBlockTableRecord { Name = "SHAPE" };
            db.BlockTable.Add(block);
            return block;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ARotatedInsertAtHeightThree_OfLinesAtFive_ClosesTheSquareWhereItStands(bool viewed)
        {
            var db = new DxfDatabase("AC1027");
            Room(db);
            DxfBlockTableRecord block = NewBlock(db);

            foreach (DxfEntity part in Shape("four lines", 5.0, -25, -25))
            {
                block.AppendEntity(part);
            }

            db.ModelSpace.AppendEntity(new DxfBlockReference(P3(300, 200, 3), block) { Rotation = Math.PI / 6 });

            CadBoundaryLoop loop = Assert.Single(Pick(CadDocument.From(db, "elevation.dxf"), viewed, 300, 200));

            Assert.Equal(2500.0, loop.Area, 3);
            double half = 25.0 * (Math.Cos(Math.PI / 6) + Math.Sin(Math.PI / 6));
            AssertBox(new[] { 300 - half, 300 + half, 200 - half, 200 + half }, loop);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ACircleAtFiveInABlockStretchedTwoToOne_IsTheEllipseItIsAtHeightNought(bool viewed)
        {
            double[] areas = new double[2];
            CadBoundaryLoop[] loops = new CadBoundaryLoop[2];

            for (int i = 0; i < 2; i++)
            {
                var db = new DxfDatabase("AC1027");
                Room(db);
                DxfBlockTableRecord block = NewBlock(db);
                block.AppendEntity(new DxfCircle(P3(0, 0, i == 0 ? 0.0 : 5.0), Up, 25.0));
                db.ModelSpace.AppendEntity(
                    new DxfBlockReference(P3(300, 200, 0), block) { ScaleFactors = new GeoVector3(2, 1, 1) }
                );
                loops[i] = Assert.Single(Pick(CadDocument.From(db, "elevation.dxf"), viewed, 300, 200));
                areas[i] = loops[i].Area;
            }

            Assert.InRange(areas[0], Math.PI * 1250.0 - 20.0, Math.PI * 1250.0 + 20.0);
            Assert.Equal(areas[0], areas[1], 6);
            AssertBox(BoxOf(loops[0]), loops[1]);
            AssertBox(new[] { 250.0, 350.0, 175.0, 225.0 }, loops[1], 0.5);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AnInsertWithItsNormalDown_OfLinesAtFive_ClosesTheSquareWhereItStands(bool viewed)
        {
            var db = new DxfDatabase("AC1027");
            Room(db);
            DxfBlockTableRecord block = NewBlock(db);

            foreach (DxfEntity part in Shape("four lines", 5.0, -25, -25))
            {
                block.AppendEntity(part);
            }

            var insert = new DxfBlockReference(P3(0, 0, 0), block) { Normal = Down };
            insert.Position = P3(300, 200, 4);
            db.ModelSpace.AppendEntity(insert);

            CadBoundaryLoop loop = Assert.Single(Pick(CadDocument.From(db, "elevation.dxf"), viewed, 300, 200));

            Assert.Equal(2500.0, loop.Area, 3);
            AssertBox(new[] { 275.0, 325.0, 175.0, 225.0 }, loop);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AClosedPolylineWithItsNormalDownAtFive_InABlockInsertedAtTwo_ClosesTheSquareWhereItStands(
            bool viewed
        )
        {
            var db = new DxfDatabase("AC1027");
            Room(db);
            DxfBlockTableRecord block = NewBlock(db);

            foreach (DxfEntity part in Shape("a closed polyline with its normal down", 5.0, 0, 0))
            {
                block.AppendEntity(part);
            }

            db.ModelSpace.AppendEntity(new DxfBlockReference(P3(300, 200, 2), block));

            CadBoundaryLoop loop = Assert.Single(Pick(CadDocument.From(db, "elevation.dxf"), viewed, 325, 225));

            Assert.Equal(2500.0, loop.Area, 3);
            AssertBox(new[] { 300.0, 350.0, 200.0, 250.0 }, loop);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ASquareOfLinesAtFive_ClosesTheSquareWhereItStands(bool viewed)
        {
            CadBoundaryLoop loop = Assert.Single(Pick(SpaceOf("four lines", 5.0), viewed));

            AssertBox(new[] { 300.0, 350.0, 200.0, 250.0 }, loop);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AClosedSplineWhoseControlPointsDifferWithinTheTolerance_ClosesAsAtHeightNought(bool viewed)
        {
            double[] areas = new double[2];

            for (int i = 0; i < 2; i++)
            {
                double h = i == 0 ? 0.0 : 5.0;
                double k = h + 0.0005;
                var db = new DxfDatabase("AC1027");
                Room(db);
                db.ModelSpace.AppendEntity(
                    new DxfSpline(
                        3,
                        false,
                        true,
                        false,
                        new[] { P3(300, 200, h), P3(350, 200, k), P3(350, 250, h), P3(300, 250, k), P3(300, 200, h) },
                        new[] { 0.0, 0.0, 0.0, 0.0, 0.5, 1.0, 1.0, 1.0, 1.0 },
                        null,
                        1E-10,
                        1E-9
                    )
                );
                areas[i] = Assert.Single(Pick(CadDocument.From(db, "elevation.dxf"), viewed)).Area;
            }

            Assert.True(areas[0] < 2500.0);
            Assert.Equal(areas[0], areas[1], 3);
        }

        /// <summary>The square 50 across at (300, 200) at a height, its bottom side in two lines, the short one 0.5 long and rising by a height.</summary>
        private static CadDocument SquareWithAShortRise(double height, double rise, bool inBlock)
        {
            var db = new DxfDatabase("AC1027");
            double ox = inBlock ? 0.0 : 300.0;
            double oy = inBlock ? 0.0 : 200.0;
            DxfEntity[] sides =
            {
                Line(ox, oy, height, ox + 49.5, oy, height),
                Line(ox + 49.5, oy, height, ox + 50, oy, height + rise),
                Line(ox + 50, oy, height + rise, ox + 50, oy + 50, height),
                Line(ox + 50, oy + 50, height, ox, oy + 50, height),
                Line(ox, oy + 50, height, ox, oy, height),
            };

            if (inBlock)
            {
                DxfBlockTableRecord block = NewBlock(db);

                foreach (DxfEntity side in sides)
                {
                    block.AppendEntity(side);
                }

                db.ModelSpace.AppendEntity(new DxfBlockReference(P3(300, 200, 0), block));
            }
            else
            {
                foreach (DxfEntity side in sides)
                {
                    db.ModelSpace.AppendEntity(side);
                }
            }

            return CadDocument.From(db, "elevation.dxf");
        }

        [Theory]
        [InlineData(0.0, false)]
        [InlineData(0.0, true)]
        [InlineData(5.0, false)]
        [InlineData(5.0, true)]
        public void AShortLineThatRisesWithinThePointToleranceOfItsEnds_IsTakenAtAnyHeight(double height, bool inBlock)
        {
            // 0.0009 over 0.5 is 1.8E-3 of the run, above 1.42E-3, and under the point tolerance of 1E-3 in itself.
            CadDocument document = SquareWithAShortRise(height, 0.0009, inBlock);

            CadBoundaryLoop loop = Assert.Single(
                CadBoundaryFinder.Find(document, document.ModelSpace, new GeoPoint2(325, 225), Tol, null)
            );
            Assert.Equal(2500.0, loop.Area, 3);
        }

        [Theory]
        [InlineData(0.0, false)]
        [InlineData(0.0, true)]
        [InlineData(5.0, false)]
        [InlineData(5.0, true)]
        public void AShortLineThatRisesMoreThanThePointTolerance_IsNotTakenAtAnyHeight(double height, bool inBlock)
        {
            CadDocument document = SquareWithAShortRise(height, 0.002, inBlock);

            Assert.Null(CadBoundaryFinder.Find(document, document.ModelSpace, new GeoPoint2(325, 225), Tol, null));
        }
    }
}
