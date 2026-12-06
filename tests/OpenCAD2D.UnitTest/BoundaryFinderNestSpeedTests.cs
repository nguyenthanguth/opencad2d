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
    /// Timing tests for <see cref="CadBoundaryFinder"/> nesting depth calculation on many-vertex concentric loops
    /// and many circle islands (audit19 row #49): BVH edge pruning keeps nesting fast rather than O(n*m).
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class BoundaryFinderNestSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public BoundaryFinderNestSpeedTests(ITestOutputHelper output) => _output = output;

        private static (CadDocument Doc, string[] Handles) ConcentricPolylines(int rings, int verticesPerRing)
        {
            var db = new DxfDatabase("AC1027");
            var handles = new string[rings];

            for (int r = 0; r < rings; r++)
            {
                double radius = 100.0 + r * 20.0;
                var poly = new DxfPolyline { Closed = true };

                for (int i = 0; i < verticesPerRing; i++)
                {
                    double angle = 2.0 * Math.PI * i / verticesPerRing;
                    poly.AddVertexAt(
                        i,
                        new GeoPoint2(radius * Math.Cos(angle), radius * Math.Sin(angle)),
                        0.0,
                        0.0,
                        0.0
                    );
                }

                db.ModelSpace.AppendEntity(poly);
                handles[r] = poly.Handle;
            }

            return (CadDocument.From(db, "concentric.dxf"), handles);
        }

        private static (CadDocument Doc, string[] Handles) CircleIslandsInCircle(int islandCount)
        {
            var db = new DxfDatabase("AC1027");
            var handles = new List<string>(islandCount + 1);
            int cols = (int)Math.Ceiling(Math.Sqrt(islandCount));
            double spacing = 10.0;
            double halfSpan = cols * spacing / 2.0;
            double outerRadius = Math.Sqrt(2.0) * halfSpan + 20.0;

            var outer = new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), outerRadius);
            db.ModelSpace.AppendEntity(outer);
            handles.Add(outer.Handle);

            for (int k = 0; k < islandCount; k++)
            {
                int row = k / cols;
                int col = k % cols;
                double cx = (col - cols / 2.0 + 0.5) * spacing;
                double cy = (row - cols / 2.0 + 0.5) * spacing;
                var island = new DxfCircle(new GeoPoint3(cx, cy, 0), new GeoVector3(0, 0, 1), 2.0);
                db.ModelSpace.AppendEntity(island);
                handles.Add(island.Handle);
            }

            return (CadDocument.From(db, "islands.dxf"), handles.ToArray());
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TwentyConcentric1000VertexPolylines_NestFastInFromObjectsAndFind()
        {
            (CadDocument doc, string[] handles) = ConcentricPolylines(20, 1000);

            // Warm up and verify depths 0..19
            IReadOnlyList<CadBoundaryLoop> selected = CadBoundaryFinder.FromObjects(
                doc,
                handles,
                Tolerance.Default,
                out int passed
            );
            Assert.Equal(0, passed);
            Assert.Equal(20, selected.Count);
            Assert.Equal(Enumerable.Range(0, 20), selected.Select(l => l.Depth));

            // Pick a point between the outermost two rings (r = 460 and r = 480)
            IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.Find(
                doc,
                doc.ModelSpace,
                new GeoPoint2(470.0, 0.0),
                Tolerance.Default
            );
            Assert.NotNull(found);
            Assert.Equal(20, found.Count);
            Assert.Equal(Enumerable.Range(0, 20), found.Select(l => l.Depth));

            TimeSpan fromObjBest = SpeedGuard.AssertWithin(0.5, () =>
                CadBoundaryFinder.FromObjects(doc, handles, Tolerance.Default, out _)
            );
            TimeSpan findBest = SpeedGuard.AssertWithin(1.0, () =>
                CadBoundaryFinder.Find(doc, doc.ModelSpace, new GeoPoint2(470.0, 0.0), Tolerance.Default)
            );
            _output.WriteLine(
                "20x1000 concentric: FromObjects "
                    + fromObjBest.TotalMilliseconds.ToString("0.0")
                    + " ms, Find "
                    + findBest.TotalMilliseconds.ToString("0.0")
                    + " ms"
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void FourHundredCircleIslands_NestFastInFromObjectsAndFind()
        {
            (CadDocument doc, string[] handles) = CircleIslandsInCircle(400);

            IReadOnlyList<CadBoundaryLoop> selected = CadBoundaryFinder.FromObjects(
                doc,
                handles,
                Tolerance.Default,
                out int passed
            );
            Assert.Equal(0, passed);
            Assert.Equal(401, selected.Count);
            Assert.Equal(0, selected[0].Depth);
            Assert.Equal(400, selected.Count(l => l.Depth == 1));

            // Pick inside outer circle away from all small islands
            var outerCircle = (DxfCircle)doc.FindEntity(handles[0]);
            var pick = new GeoPoint2(outerCircle.Radius - 5.0, 0.0);
            IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.Find(doc, doc.ModelSpace, pick, Tolerance.Default);
            Assert.NotNull(found);
            Assert.Equal(401, found.Count);

            TimeSpan fromObjBest = SpeedGuard.AssertWithin(0.5, () =>
                CadBoundaryFinder.FromObjects(doc, handles, Tolerance.Default, out _)
            );
            TimeSpan findBest = SpeedGuard.AssertWithin(0.5, () =>
                CadBoundaryFinder.Find(doc, doc.ModelSpace, pick, Tolerance.Default)
            );
            _output.WriteLine(
                "400 circle islands: FromObjects "
                    + fromObjBest.TotalMilliseconds.ToString("0.0")
                    + " ms, Find "
                    + findBest.TotalMilliseconds.ToString("0.0")
                    + " ms"
            );
        }
    }
}
