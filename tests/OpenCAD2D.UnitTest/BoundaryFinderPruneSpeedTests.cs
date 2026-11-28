using System;
using System.Diagnostics;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The boundary finder on a long open polyline hanging from a wall: the pieces with a loose end are dropped by a work queue,
    /// so a tail of 32 000 vertices costs a fraction of a second whichever end of the polyline is listed first, where passes
    /// over every piece took 4 s with the free end last.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class BoundaryFinderPruneSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public BoundaryFinderPruneSpeedTests(ITestOutputHelper output) => _output = output;

        /// <summary>A square of four lines 100 by 100 and an open polyline of <paramref name="vertices"/> corners from (50, 0) going down.</summary>
        private static CadDocument SquareWithATail(int vertices, bool freeEndLast)
        {
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 100, 0)));
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(100, 100, 0), new GeoPoint3(0, 100, 0)));
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(0, 0, 0)));
            var tail = new DxfPolyline();

            for (int i = 0; i < vertices; i++)
            {
                int k = freeEndLast ? i : vertices - 1 - i;
                tail.AddVertexAt(i, new GeoPoint2(50 + (k % 2) * 5, -2.0 * k), 0.0, 0.0, 0.0);
            }

            database.ModelSpace.AppendEntity(tail);
            return CadDocument.From(database, "tail.dxf");
        }

        private static double AreaFound(CadDocument document)
        {
            var loops = CadBoundaryFinder.Find(document, document.ModelSpace, P(50, 50), Tolerance.Default);
            Assert.NotNull(loops);
            Assert.Single(loops);
            return loops[0].Area;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void ATailOf32000VerticesHangingFromAWall_IsDroppedInWellUnderASecond_ForEitherEndFirst()
        {
            CadDocument last = SquareWithATail(32000, true);
            CadDocument first = SquareWithATail(32000, false);

            Assert.Equal(10000.0, AreaFound(last), 6);
            Assert.Equal(10000.0, AreaFound(first), 6);
            var watch = Stopwatch.StartNew();
            AreaFound(last);
            double lastMs = watch.Elapsed.TotalMilliseconds;
            watch.Restart();
            AreaFound(first);
            _output.WriteLine(
                "free end last "
                    + lastMs.ToString("0")
                    + " ms, free end first "
                    + watch.Elapsed.TotalMilliseconds.ToString("0")
                    + " ms"
            );
            SpeedGuard.AssertWithin(1.0, () => AreaFound(last));
            SpeedGuard.AssertWithin(1.0, () => AreaFound(first));
        }
    }
}
