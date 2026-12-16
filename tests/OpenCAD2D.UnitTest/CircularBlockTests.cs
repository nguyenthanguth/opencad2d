using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A block that holds an INSERT of itself, directly or through other blocks, as a damaged file can (E4-15). AutoCAD 2021
    /// opens such a file, tells of it in AUDIT ("Blocks are self referencing ... The reference to block "A" from block "A" will
    /// be deleted") and draws the block once; it does not follow the reference for ever. Each test reads the drawing from a
    /// file, as the damaged one comes, and runs on a thread of its own that a limit ends, so that a hang is a failure.
    /// </summary>
    public sealed class CircularBlockTests : IDisposable
    {
        private const int TimeLimit = 20000;

        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gh-circular-" + Guid.NewGuid().ToString("N")
        );

        public CircularBlockTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
        }

        /// <summary>A drawing whose block A holds a line 10 long and <paramref name="own"/> INSERTs of A, and whose model space holds one INSERT of A.</summary>
        private string SelfInserting(int own)
        {
            string[] parts = new[] { TestDrawings.Line(0, 0, 10, 0) }
                .Concat(Enumerable.Range(1, own).Select(i => TestDrawings.Insert("A", 15 * i, 0)))
                .ToArray();
            return Save(TestDrawings.Drawing(null, TestDrawings.Block("A", parts), TestDrawings.Insert("A", 0, 0)));
        }

        /// <summary>A drawing whose block A holds a line and <paramref name="each"/> INSERTs of B, B a line and as many INSERTs of A, and whose model space holds one INSERT of A.</summary>
        private string Mutual(int each)
        {
            string[] a = new[] { TestDrawings.Line(0, 0, 10, 0) }
                .Concat(Enumerable.Range(1, each).Select(i => TestDrawings.Insert("B", 15 * i, 0)))
                .ToArray();
            string[] b = new[] { TestDrawings.Line(0, 5, 10, 5) }
                .Concat(Enumerable.Range(1, each).Select(i => TestDrawings.Insert("A", 0, 15 * i)))
                .ToArray();
            return Save(
                TestDrawings.Drawing(
                    null,
                    TestDrawings.Block("A", a) + TestDrawings.Block("B", b),
                    TestDrawings.Insert("A", 0, 0)
                )
            );
        }

        private string Save(DxfDatabase database)
        {
            string path = Path.Combine(_folder, "circular-" + Guid.NewGuid().ToString("N") + ".dxf");
            CadDocument.From(database, path).SaveAs(path);
            return path;
        }

        // Runs the work on a thread of its own and says whether it came back in time; a hung one is left behind.
        private static bool Within(int milliseconds, Action work, out Exception failure)
        {
            Exception caught = null;
            var thread = new Thread(() =>
            {
                try
                {
                    work();
                }
                catch (Exception exception)
                {
                    caught = exception;
                }
            })
            {
                IsBackground = true,
            };
            thread.Start();
            bool done = thread.Join(milliseconds);
            failure = caught;
            return done;
        }

        [Theory]
        [InlineData(1)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(6)]
        public void ABlockThatHoldsInsertsOfItself_OpensAndDrawsTheBlockOnce(int own)
        {
            string path = SelfInserting(own);
            int items = -1;

            bool done = Within(
                TimeLimit,
                () =>
                {
                    CadDocument document = CadDocument.Open(path);
                    items = document.GetDisplay(document.ModelSpace).Count;
                },
                out Exception failure
            );

            Assert.True(done, "opening and drawing took more than " + TimeLimit + " ms");
            Assert.Null(failure);
            Assert.Equal(1, items);
        }

        [Theory]
        [InlineData(2)]
        [InlineData(4)]
        public void TwoBlocksThatHoldEachOther_DrawEachOncePerPath(int each)
        {
            string path = Mutual(each);
            int items = -1;

            bool done = Within(
                TimeLimit,
                () =>
                {
                    CadDocument document = CadDocument.Open(path);
                    items = document.GetDisplay(document.ModelSpace).Count;
                },
                out Exception failure
            );

            // Model space draws A: its line, and in each of its INSERTs of B the line of B; B's INSERTs of A are the cycle and draw nothing.
            Assert.True(done, "opening and drawing took more than " + TimeLimit + " ms");
            Assert.Null(failure);
            Assert.Equal(1 + each, items);
        }

        [Fact]
        public void ZoomExtents_FitsTheLineOfTheBlock()
        {
            string path = SelfInserting(4);
            DisplayBox box = default;

            bool done = Within(
                TimeLimit,
                () =>
                {
                    CadDocument document = CadDocument.Open(path);
                    box = CadZoom.Extents(document, document.ModelSpace);
                },
                out Exception failure
            );

            Assert.True(done, "the extents took more than " + TimeLimit + " ms");
            Assert.Null(failure);
            Assert.Equal(0.0, box.MinX, 6);
            Assert.Equal(10.0, box.MaxX, 6);
        }

        [Fact]
        public void Find_ReadsTheTextOfTheBlockOnce()
        {
            string[] parts = new[] { TestDrawings.Text(1, 1, 2.5, "needle") }
                .Concat(Enumerable.Range(1, 4).Select(i => TestDrawings.Insert("A", 15 * i, 0)))
                .ToArray();
            string path = Save(
                TestDrawings.Drawing(null, TestDrawings.Block("A", parts), TestDrawings.Insert("A", 0, 0))
            );
            int found = -1;

            bool done = Within(
                TimeLimit,
                () =>
                    found = CadFind
                        .Find(CadDocument.Open(path), "needle", new CadFindOptions(), CadFindScope.EntireDrawing)
                        .Count,
                out Exception failure
            );

            Assert.True(done, "the search took more than " + TimeLimit + " ms");
            Assert.Null(failure);
            Assert.Equal(1, found);
        }

        [Fact]
        public void TheElevationOfTheBlock_IsFoundWithoutFollowingTheLoop()
        {
            string path = SelfInserting(4);
            var heights = new List<double>();
            bool found = false;

            bool done = Within(
                TimeLimit,
                () =>
                {
                    CadDocument document = CadDocument.Open(path);
                    DxfBlockReference reference = All<DxfBlockReference>(document.ModelSpace).Single();
                    found = CadCommands.TryEntityZsAt(null, reference, new GeoPoint2(5, 0), 1E-6, heights);
                },
                out Exception failure
            );

            Assert.True(done, "the elevation took more than " + TimeLimit + " ms");
            Assert.Null(failure);
            Assert.True(found);
            Assert.Equal(0.0, Assert.Single(heights), 6);
        }

        [Fact]
        public void ABoundaryPickInsideTheBlock_FindsTheBoxOnce()
        {
            string[] parts = new[]
            {
                TestDrawings.Line(0, 0, 10, 0),
                TestDrawings.Line(10, 0, 10, 10),
                TestDrawings.Line(10, 10, 0, 10),
                TestDrawings.Line(0, 10, 0, 0),
            }
                .Concat(Enumerable.Range(1, 4).Select(i => TestDrawings.Insert("A", 40 * i, 0)))
                .ToArray();
            string path = Save(
                TestDrawings.Drawing(null, TestDrawings.Block("A", parts), TestDrawings.Insert("A", 0, 0))
            );
            int loops = -1;

            bool done = Within(
                TimeLimit,
                () =>
                {
                    CadDocument document = CadDocument.Open(path);
                    loops = CadBoundaryFinder
                        .Find(document, document.ModelSpace, new GeoPoint2(5, 5), Tolerance.Default)
                        ?.Count
                        ?? 0;
                },
                out Exception failure
            );

            Assert.True(done, "the boundary took more than " + TimeLimit + " ms");
            Assert.Null(failure);
            Assert.Equal(1, loops);
        }
    }
}
