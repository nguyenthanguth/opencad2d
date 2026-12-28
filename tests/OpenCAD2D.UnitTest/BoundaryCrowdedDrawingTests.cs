using System;
using System.Diagnostics;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A point picked among many curves that all cross is searched round before the whole drawing is traced: the first pick
    /// among 2,000 crossing splines took 11 to 16 s, the graph of all of them built for one point.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class BoundaryCrowdedDrawingTests
    {
        private readonly ITestOutputHelper _output;

        public BoundaryCrowdedDrawingTests(ITestOutputHelper output) => _output = output;

        private static DxfSpline Spline(params GeoPoint3[] p) =>
            new DxfSpline(
                3,
                false,
                false,
                false,
                p,
                Enumerable
                    .Range(0, p.Length + 4)
                    .Select(k => (double)Math.Max(0, Math.Min(p.Length - 3, k - 3)))
                    .ToArray(),
                null,
                0,
                0
            );

        private static GeoPoint3 P(double x, double y) => new GeoPoint3(x, y, 0);

        // 120 splines across and 120 up, 10 apart, straight: 57,600 crossings and squares of 100.
        private static CadDocument Grid()
        {
            var db = new DxfDatabase("AC1032");

            for (int i = 0; i < 120; i++)
            {
                double t = i * 10.0;
                db.ModelSpace.AppendEntity(Spline(P(-5, t), P(400, t), P(800, t), P(1195, t)));
                db.ModelSpace.AppendEntity(Spline(P(t, -5), P(t, 400), P(t, 800), P(t, 1195)));
            }

            return CadDocument.From(db);
        }

        [Fact]
        public void APickAmongCrowdedSplines_FindsItsSquare_AndOpenSpaceNothing()
        {
            CadDocument document = Grid();

            var found = CadBoundaryFinder.Find(
                document,
                document.ModelSpace,
                new GeoPoint2(505, 505),
                Tolerance.Default
            );

            Assert.Equal(100.0, Assert.Single(found).Area, 6);
            Assert.Null(
                CadBoundaryFinder.Find(document, document.ModelSpace, new GeoPoint2(1300, 505), Tolerance.Default)
            );
        }

        // 1,000 places over 1,000 by 800, two splines about 60 by 40 at each: every spline crosses some twenty others.
        private static CadDocument Tangle()
        {
            var random = new Random(5);
            var db = new DxfDatabase("AC1032");

            for (int k = 0; k < 1000; k++)
            {
                double a = random.NextDouble() * 1000;
                double b = random.NextDouble() * 800;
                db.ModelSpace.AppendEntity(Spline(P(a, b), P(a + 40, b + 30), P(a - 30, b + 30), P(a + 20, b)));
                db.ModelSpace.AppendEntity(
                    Spline(P(a - 10, b + 5), P(a + 10, b + 40), P(a + 30, b - 20), P(a + 50, b + 10))
                );
            }

            return CadDocument.From(db);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TheFirstPickAmongCrowdedSplines_DoesNotTraceThemAll()
        {
            CadDocument document = Tangle();
            var random = new Random(77);
            GeoPoint2[] points = Enumerable
                .Range(0, 5)
                .Select(i => new GeoPoint2(50 + random.NextDouble() * 900, 50 + random.NextDouble() * 700))
                .ToArray();
            var watch = Stopwatch.StartNew();

            // The fifth is in a face of area 54.9; tracing all 2,000 took 12 s for it.
            var found = CadBoundaryFinder.Find(document, document.ModelSpace, points[4], Tolerance.Default);

            _output.WriteLine("the first pick: " + watch.ElapsedMilliseconds + " ms");
            Assert.Equal(54.91872, found[0].Area, 3);
            Assert.True(watch.ElapsedMilliseconds < 2000, watch.ElapsedMilliseconds + " ms");
        }
    }
}
