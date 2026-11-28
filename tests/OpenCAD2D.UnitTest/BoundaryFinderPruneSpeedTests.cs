using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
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
    /// The boundary finder on a long open polyline hanging from a wall: the pieces with a loose end are dropped by a work queue
    /// and the sweep along the axis with the fewer pairs is chosen without counting every pair of a long thin chain, so a tail
    /// of 32 000 vertices costs a fraction of a second whichever end of the polyline is listed first, and one of 200 000 that
    /// crosses the view (taken whole) well under a second, where passes over every piece took 4 s and counting the pairs 15 s.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class BoundaryFinderPruneSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public BoundaryFinderPruneSpeedTests(ITestOutputHelper output) => _output = output;

        /// <summary>
        /// A square of four lines 100 by 100 and an open polyline of <paramref name="vertices"/> corners from (50, 0) going down,
        /// x 50 and 55 by turns and y -2 a corner. The polyline is written as text and read: adding vertices one by one is slow,
        /// and it is not what is timed.
        /// </summary>
        private static CadDocument SquareWithATail(int vertices, bool freeEndLast)
        {
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 100, 0)));
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(100, 100, 0), new GeoPoint3(0, 100, 0)));
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(0, 0, 0)));
            string whole = database.ToText();
            int end = whole.IndexOf(
                "  0\nENDSEC",
                whole.IndexOf("  2\nENTITIES", StringComparison.Ordinal),
                StringComparison.Ordinal
            );
            var tail = new StringBuilder();
            tail.Append("  0\nLWPOLYLINE\n  5\nFFFFFF\n100\nAcDbEntity\n  8\n0\n100\nAcDbPolyline\n 90\n")
                .Append(vertices.ToString(CultureInfo.InvariantCulture))
                .Append("\n 70\n0\n");

            for (int i = 0; i < vertices; i++)
            {
                int k = freeEndLast ? i : vertices - 1 - i;
                tail.Append(" 10\n")
                    .Append((50 + (k % 2) * 5).ToString(CultureInfo.InvariantCulture))
                    .Append("\n 20\n")
                    .Append((-2.0 * k).ToString(CultureInfo.InvariantCulture))
                    .Append('\n');
            }

            CadDocument document = CadDocument.From(DxfDatabase.Parse(whole.Insert(end, tail.ToString())), "tail.dxf");
            Assert.Equal(vertices, All<DxfPolyline>(document.ModelSpace).Single().NumberOfVertices);
            return document;
        }

        private static double AreaFound(CadDocument document, DisplayBox? view = null)
        {
            var loops = CadBoundaryFinder.Find(document, document.ModelSpace, P(50, 50), Tolerance.Default, view);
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

        /// <summary>
        /// The same tail of 200 000 vertices, found through a view box that crosses it (the box the app passes), so that the
        /// whole object is taken: no phase of the finder is quadratic in the length of a thin chain.
        /// </summary>
        [Fact]
        [Trait("Category", "Timing")]
        public void ATailOf200000VerticesCrossingTheView_IsFoundInLessThanTwoSeconds_NotQuadratically()
        {
            CadDocument document = SquareWithATail(200000, true);
            var view = new DisplayBox(-10, -10, 110, 110);

            var watch = Stopwatch.StartNew();
            double area = AreaFound(document, view);
            _output.WriteLine("200 000 vertices in a view " + watch.Elapsed.TotalMilliseconds.ToString("0") + " ms");

            Assert.Equal(10000.0, area, 6);
            TimeSpan best = SpeedGuard.AssertWithin(2.0, () => AreaFound(document, view));
            _output.WriteLine("best of the runs " + best.TotalMilliseconds.ToString("0") + " ms");
        }
    }
}
