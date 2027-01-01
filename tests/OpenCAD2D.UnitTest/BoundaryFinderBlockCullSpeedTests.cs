using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Timing tests for the area HATCH finds round a point picked in a drawing of big blocks: a room of four lines 100 by
    /// 100 stands in the box of a block of 20 000 lines inserted four times, none of whose lines comes near the room, and the
    /// area is found without copying the 80 000 lines.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class BoundaryFinderBlockCullSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public BoundaryFinderBlockCullSpeedTests(ITestOutputHelper output) => _output = output;

        /// <summary>
        /// A block "BIG" of 20 000 lines of 1.4 along a grid of 230 columns by 100 rows of cells 10 apart, from (1000, 0), with a
        /// hole of 60 columns by 50 rows (x 1300 to 1900, y 300 to 800) left in it; and a room 100 by 100 at (500, 500) with
        /// four INSERTs of the block at (-1000, 0), (-1020, 0), (-1040, 0) and (-1060, 0), which put the hole over the room,
        /// so that the box of each covers the room and no line of any is within 200 of it.
        /// Given a <paramref name="height"/>, every line of the block lies that high off the floor. Given <paramref name="climbs"/>,
        /// the block holds a line that climbs as well, 5 over a run of 10, which the finder refuses.
        /// </summary>
        private static (CadDocument Doc, GeoPoint2 Pick) BigBlocksOverARoom(double height = 0.0, bool climbs = false)
        {
            var db = new DxfDatabase("AC1027");
            var big = new DxfBlockTableRecord { Name = "BIG" };
            db.BlockTable.Add(big);

            if (climbs)
            {
                big.AppendEntity(new DxfLine(new GeoPoint3(1000, 0, 0), new GeoPoint3(1010, 0, 5)));
            }

            for (int row = 0; row < 100; row++)
            {
                for (int column = 0; column < 230; column++)
                {
                    if (column >= 30 && column < 90 && row >= 30 && row < 80)
                    {
                        continue;
                    }

                    double x = 1000.0 + column * 10.0;
                    double y = row * 10.0;
                    big.AppendEntity(new DxfLine(new GeoPoint3(x, y, height), new GeoPoint3(x + 1.0, y + 1.0, height)));
                }
            }

            GeoPoint3[] corners =
            {
                new GeoPoint3(500, 500, 0),
                new GeoPoint3(600, 500, 0),
                new GeoPoint3(600, 600, 0),
                new GeoPoint3(500, 600, 0),
            };

            for (int i = 0; i < 4; i++)
            {
                db.ModelSpace.AppendEntity(new DxfLine(corners[i], corners[(i + 1) % 4]));
            }

            for (int i = 0; i < 4; i++)
            {
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(-1000.0 - 20.0 * i, 0, 0), big));
            }

            return (CadDocument.From(db, "big-blocks.dxf"), new GeoPoint2(510, 510));
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void ARoomInTheBoxOfFourBlocksOf20000Lines_IsFoundWithoutCopyingTheirLines()
        {
            (CadDocument doc, GeoPoint2 pick) = BigBlocksOverARoom();
            var view = new DisplayBox(300, 300, 800, 800);

            IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.Find(
                doc,
                doc.ModelSpace,
                pick,
                Tolerance.Default,
                view
            );
            Assert.NotNull(found);
            Assert.Single(found);
            Assert.Equal(10000.0, found[0].Area, 6);

            TimeSpan best = SpeedGuard.AssertWithin(0.5, () =>
                CadBoundaryFinder.Find(doc, doc.ModelSpace, pick, Tolerance.Default, view)
            );
            _output.WriteLine(
                "room in the box of 4 blocks of 20 000 lines: Find " + best.TotalMilliseconds.ToString("0.0") + " ms"
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void ARoomInTheBoxOfFourBlocksWhoseLinesAreOffTheFloor_IsFoundWithoutCopyingTheirLines()
        {
            // Lines 5 above the floor are projected onto it, as AutoCAD takes them: the blocks are taken into the search as the
            // blocks at height nought are, and their 80 000 lines are not copied either.
            (CadDocument doc, GeoPoint2 pick) = BigBlocksOverARoom(5.0);
            var view = new DisplayBox(300, 300, 800, 800);

            IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.Find(
                doc,
                doc.ModelSpace,
                pick,
                Tolerance.Default,
                view
            );
            Assert.NotNull(found);
            Assert.Single(found);
            Assert.Equal(10000.0, found[0].Area, 6);

            TimeSpan best = SpeedGuard.AssertWithin(0.5, () =>
                CadBoundaryFinder.Find(doc, doc.ModelSpace, pick, Tolerance.Default, view)
            );
            _output.WriteLine(
                "room in the box of 4 blocks of 20 000 lines off the floor: Find "
                    + best.TotalMilliseconds.ToString("0.0")
                    + " ms"
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void ARoomInTheBoxOfFourBlocksWhoseLinesLie2eMinus15OffTheFloor_IsFoundWithoutCopyingTheirLines()
        {
            // Lines 2E-15 above the floor, as a drawing turned and moved leaves them, are on the floor: the blocks are taken
            // into the search as the blocks at height nought are, and their 80 000 lines are not copied either.
            (CadDocument doc, GeoPoint2 pick) = BigBlocksOverARoom(2E-15);
            var view = new DisplayBox(300, 300, 800, 800);

            IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.Find(
                doc,
                doc.ModelSpace,
                pick,
                Tolerance.Default,
                view
            );
            Assert.NotNull(found);
            Assert.Single(found);
            Assert.Equal(10000.0, found[0].Area, 6);

            TimeSpan best = SpeedGuard.AssertWithin(0.5, () =>
                CadBoundaryFinder.Find(doc, doc.ModelSpace, pick, Tolerance.Default, view)
            );
            _output.WriteLine(
                "room in the box of 4 blocks of 20 000 lines 2E-15 off the floor: Find "
                    + best.TotalMilliseconds.ToString("0.0")
                    + " ms"
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void ARoomInTheBoxOfFourBlocksThatEachHoldALineThatClimbs_IsFoundWithoutCopyingTheirLines()
        {
            // The line that climbs is left out alone, as AutoCAD 2021 leaves it out, and the 20 000 lines beside it are not copied.
            (CadDocument doc, GeoPoint2 pick) = BigBlocksOverARoom(0.0, true);
            var view = new DisplayBox(300, 300, 800, 800);

            IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.Find(
                doc,
                doc.ModelSpace,
                pick,
                Tolerance.Default,
                view
            );
            Assert.NotNull(found);
            Assert.Single(found);
            Assert.Equal(10000.0, found[0].Area, 6);

            TimeSpan best = SpeedGuard.AssertWithin(0.5, () =>
                CadBoundaryFinder.Find(doc, doc.ModelSpace, pick, Tolerance.Default, view)
            );
            _output.WriteLine(
                "room in the box of 4 blocks of 20 000 lines and a line that climbs each: Find "
                    + best.TotalMilliseconds.ToString("0.0")
                    + " ms"
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void ARoomFarFromAMInsertWhoseCellsAllCross_IsFoundWithoutTracingItsCells()
        {
            // A MINSERT of 30 columns by 30 rows of two slanting lines 1 000 long each: its 1 800 lines make some 800 000
            // crossings, none within 500 of the room. HATCH of OpenCAD2D 7.1.0 traced them all for a pick in the room
            // (23 columns by 57 rows of a larger block took more than 4 GB and did not end).
            var db = new DxfDatabase("AC1027");
            var cross = new DxfBlockTableRecord { Name = "CROSS" };
            db.BlockTable.Add(cross);
            cross.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 1001, 0)));
            cross.AppendEntity(new DxfLine(new GeoPoint3(0, 1000, 0), new GeoPoint3(1000, -1, 0)));
            GeoPoint3[] corners =
            {
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 0, 0),
                new GeoPoint3(100, 100, 0),
                new GeoPoint3(0, 100, 0),
            };

            for (int i = 0; i < 4; i++)
            {
                db.ModelSpace.AppendEntity(new DxfLine(corners[i], corners[(i + 1) % 4]));
            }

            db.ModelSpace.AppendEntity(new DxfMInsertBlock(new GeoPoint3(2000, 2000, 0), cross, 30, 30, 13.0, 11.0));
            CadDocument doc = CadDocument.From(db, "minsert.dxf");
            var timer = Stopwatch.StartNew();

            IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.Find(
                doc,
                doc.ModelSpace,
                new GeoPoint2(50, 50),
                Tolerance.Default,
                null
            );

            timer.Stop();
            _output.WriteLine("room beside a MINSERT of 900 crossing cells: Find " + timer.ElapsedMilliseconds + " ms");
            Assert.Equal(10000.0, Assert.Single(found).Area, 6);
            Assert.True(timer.Elapsed.TotalSeconds < 1.0, timer.ElapsedMilliseconds + " ms");
        }

        /// <summary>An open cubic spline of 5 000 control points across a room 800 by 600, at a height, or with its height changing along it by a rise.</summary>
        private static CadDocument RoomWithALongSpline(double height, double rise = 0.0)
        {
            const int Count = 5000;
            var db = new DxfDatabase("AC1027");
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

            var points = new GeoPoint3[Count];

            for (int i = 0; i < Count; i++)
            {
                points[i] = new GeoPoint3(
                    800.0 * i / (Count - 1),
                    300.0 + 100.0 * Math.Sin(i * 0.05),
                    height + rise * Math.Sin(i * 0.01)
                );
            }

            var knots = new double[Count + 4];

            for (int i = 0; i < 4; i++)
            {
                knots[Count + i] = 1.0;
            }

            for (int k = 1; k <= Count - 4; k++)
            {
                knots[3 + k] = (double)k / (Count - 3);
            }

            db.ModelSpace.AppendEntity(new DxfSpline(3, false, false, false, points, knots, null, 1E-10, 1E-9));
            return CadDocument.From(db, "long-spline.dxf");
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(5.0)]
        [Trait("Category", "Timing")]
        public void ARoomCrossedByASplineOf5000ControlPoints_IsFoundWithoutReadingItsPointsOneByOne(double height)
        {
            CadDocument doc = RoomWithALongSpline(height);
            var pick = new GeoPoint2(400, 100);

            IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.Find(
                doc,
                doc.ModelSpace,
                pick,
                Tolerance.Default,
                null
            );
            Assert.NotNull(found);
            Assert.NotEmpty(found);

            TimeSpan best = SpeedGuard.AssertWithin(0.5, () =>
                CadBoundaryFinder.Find(doc, doc.ModelSpace, pick, Tolerance.Default, null)
            );
            _output.WriteLine(
                "room crossed by a spline of 5 000 control points at "
                    + height.ToString("0")
                    + ": Find "
                    + best.TotalMilliseconds.ToString("0.0")
                    + " ms"
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void ARoomCrossedByASplineOf5000ControlPointsAtDifferentHeights_IsFoundAtOnce()
        {
            CadDocument doc = RoomWithALongSpline(0.0, 40.0);
            var pick = new GeoPoint2(400, 100);

            IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.Find(
                doc,
                doc.ModelSpace,
                pick,
                Tolerance.Default,
                null
            );
            Assert.NotNull(found);
            Assert.NotEmpty(found);

            TimeSpan best = SpeedGuard.AssertWithin(0.5, () =>
                CadBoundaryFinder.Find(doc, doc.ModelSpace, pick, Tolerance.Default, null)
            );
            _output.WriteLine(
                "room crossed by a spline of 5 000 control points at different heights: Find "
                    + best.TotalMilliseconds.ToString("0.0")
                    + " ms"
            );
        }

        /// <summary>
        /// A room 20 by 20 at (-60, -60) and 20 000 INSERTs of a block of a RAY along x and a line 5 long, 200 rows of 100
        /// from (0, 0), 20 apart: the rays of a row lie along one another and none comes near the room. Given
        /// <paramref name="across"/>, one more RAY runs through the room, from (-100, -50).
        /// </summary>
        private static CadDocument RoomBesideRays(bool across = false)
        {
            var db = new DxfDatabase("AC1027");
            var ray = new DxfBlockTableRecord { Name = "R" };
            db.BlockTable.Add(ray);
            ray.AppendEntity(new DxfRay { BasePoint = new GeoPoint3(0, 0, 0), UnitDir = GeoVector3.XAxis });
            ray.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 5, 0)));

            for (int i = 0; i < 20000; i++)
            {
                var at = new GeoPoint3(i % 100 * 20.0, i / 100 * 20.0, 0);
                db.ModelSpace.AppendEntity(new DxfBlockReference(at, ray));
            }

            GeoPoint3[] corners =
            {
                new GeoPoint3(-60, -60, 0),
                new GeoPoint3(-40, -60, 0),
                new GeoPoint3(-40, -40, 0),
                new GeoPoint3(-60, -40, 0),
            };

            for (int i = 0; i < 4; i++)
            {
                db.ModelSpace.AppendEntity(new DxfLine(corners[i], corners[(i + 1) % 4]));
            }

            if (across)
            {
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(-100, -50, 0), ray));
            }

            return CadDocument.From(db, "rays.dxf");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void ARoomBeside20000BlocksOfARay_IsFoundWithoutCuttingTheRaysWithOneAnother()
        {
            CadDocument doc = RoomBesideRays();
            var pick = new GeoPoint2(-50, -50);
            DisplayBox? view = null;

            IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.Find(
                doc,
                doc.ModelSpace,
                pick,
                Tolerance.Default,
                view
            );
            Assert.Equal(400.0, Assert.Single(found).Area, 6);

            TimeSpan best = SpeedGuard.AssertWithin(0.95, () =>
                CadBoundaryFinder.Find(doc, doc.ModelSpace, pick, Tolerance.Default, view)
            );
            _output.WriteLine(
                "room beside 20 000 blocks of a ray: Find " + best.TotalMilliseconds.ToString("0") + " ms"
            );
        }

        // The rays are left out only where none comes near: one that crosses the room still cuts it.
        [Fact]
        public void ARayThatCrossesTheRoomAmongThemStillCutsIt()
        {
            CadDocument doc = RoomBesideRays(across: true);

            IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.Find(
                doc,
                doc.ModelSpace,
                new GeoPoint2(-50, -45),
                Tolerance.Default,
                null
            );

            Assert.Equal(200.0, Assert.Single(found).Area, 6);
        }
    }
}
