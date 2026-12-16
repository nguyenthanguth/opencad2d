using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The polygon selections (WPolygon, CPolygon and the lasso, live preview included) of a drawing of many short lines and chains: the
    /// handles are the ones an exact test of every segment against every edge of the polygon gives, for convex, concave,
    /// self-touching and self-crossing polygons and polygons with corners on the ends of the lines, and a 120-corner lasso over
    /// 100 000 lines is answered in a fraction of a second.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class PickIndexPolygonTests
    {
        private readonly ITestOutputHelper _output;

        public PickIndexPolygonTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static readonly DisplayStyle Style = new DisplayStyle(0xFFFFFF, 0.25, null);

        private sealed class Piece
        {
            public string Handle;
            public long[] Xy;
        }

        private static string HandleOf(int index) => index.ToString("X6", CultureInfo.InvariantCulture);

        /// <summary>Builds lines, open and closed chains and loose segments on whole-number coordinates from a fixed seed.</summary>
        private static DisplayList2 RandomDrawing(Random random, int count, int size, int reach, List<Piece> pieces)
        {
            var list = new DisplayList2();

            for (int i = 0; i < count; i++)
            {
                int vertices = 2 + random.Next(3);
                long x = random.Next(size);
                long y = random.Next(size);
                var xy = new List<long> { x, y };

                for (int v = 1; v < vertices; v++)
                {
                    x += random.Next(-reach, reach + 1);
                    y += random.Next(-reach, reach + 1);
                    xy.Add(x);
                    xy.Add(y);
                }

                var piece = new Piece { Handle = HandleOf(i + 1), Xy = xy.ToArray() };
                pieces.Add(piece);
                double[] values = piece.Xy.Select(v => (double)v).ToArray();
                bool closed = vertices > 2 && random.Next(4) == 0;

                if (vertices == 2 && random.Next(2) == 0)
                {
                    list.Add(new DisplaySegments2(values, Style, piece.Handle, "0"));
                }
                else
                {
                    list.Add(new DisplayPolyline2(values, closed, Style, piece.Handle, "0"));
                    piece.Xy = closed ? piece.Xy.Concat(new[] { piece.Xy[0], piece.Xy[1] }).ToArray() : piece.Xy;
                }
            }

            return list;
        }

        private static long Cross(long ax, long ay, long bx, long by, long px, long py) =>
            (bx - ax) * (py - ay) - (by - ay) * (px - ax);

        private static bool OnSegment(long ax, long ay, long bx, long by, long px, long py) =>
            Cross(ax, ay, bx, by, px, py) == 0
            && px >= Math.Min(ax, bx)
            && px <= Math.Max(ax, bx)
            && py >= Math.Min(ay, by)
            && py <= Math.Max(ay, by);

        /// <summary>Whether two segments share a point, an end on the other or two along one line counted, by exact whole-number arithmetic.</summary>
        private static bool SegmentsMeet(long ax, long ay, long bx, long by, long cx, long cy, long dx, long dy)
        {
            long d1 = Math.Sign(Cross(cx, cy, dx, dy, ax, ay));
            long d2 = Math.Sign(Cross(cx, cy, dx, dy, bx, by));
            long d3 = Math.Sign(Cross(ax, ay, bx, by, cx, cy));
            long d4 = Math.Sign(Cross(ax, ay, bx, by, dx, dy));

            if (d1 * d2 < 0 && d3 * d4 < 0)
            {
                return true;
            }

            return OnSegment(cx, cy, dx, dy, ax, ay)
                || OnSegment(cx, cy, dx, dy, bx, by)
                || OnSegment(ax, ay, bx, by, cx, cy)
                || OnSegment(ax, ay, bx, by, dx, dy);
        }

        /// <summary>Whether a point is inside a ring by the even-odd rule, exactly; a point on an edge counts as outside.</summary>
        private static bool StrictlyInside(long[] ring, long px, long py)
        {
            int n = ring.Length / 2;
            bool inside = false;

            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                long xi = ring[2 * i];
                long yi = ring[2 * i + 1];
                long xj = ring[2 * j];
                long yj = ring[2 * j + 1];

                if (OnSegment(xi, yi, xj, yj, px, py))
                {
                    return false;
                }

                if ((yi > py) != (yj > py))
                {
                    // px < xi + (xj - xi) * (py - yi) / (yj - yi), both sides times (yj - yi).
                    long left = (px - xi) * (yj - yi);
                    long right = (xj - xi) * (py - yi);

                    if (yj - yi > 0 ? left < right : left > right)
                    {
                        inside = !inside;
                    }
                }
            }

            return inside;
        }

        private static bool MeetsRing(long[] ring, long ax, long ay, long bx, long by)
        {
            int n = ring.Length / 2;

            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                if (SegmentsMeet(ring[2 * j], ring[2 * j + 1], ring[2 * i], ring[2 * i + 1], ax, ay, bx, by))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The handles of the pieces a polygon takes, found segment by segment against every edge, in ordinal order.</summary>
        private static List<string> Expected(List<Piece> pieces, long[] ring, bool crossing)
        {
            var found = new List<string>();

            foreach (Piece piece in pieces)
            {
                bool any = false;
                bool all = true;

                for (int k = 0; k + 3 < piece.Xy.Length; k += 2)
                {
                    long ax = piece.Xy[k];
                    long ay = piece.Xy[k + 1];
                    long bx = piece.Xy[k + 2];
                    long by = piece.Xy[k + 3];
                    bool meets = MeetsRing(ring, ax, ay, bx, by);
                    bool aIn = StrictlyInside(ring, ax, ay);
                    bool bIn = StrictlyInside(ring, bx, by);
                    any |= aIn || bIn || meets;
                    all &= aIn && bIn && !meets;
                }

                if (crossing ? any : all && any)
                {
                    found.Add(piece.Handle);
                }
            }

            found.Sort(StringComparer.Ordinal);
            return found;
        }

        private static GeoPoint2[] Points(long[] ring)
        {
            var points = new GeoPoint2[ring.Length / 2];

            for (int i = 0; i < points.Length; i++)
            {
                points[i] = new GeoPoint2(ring[2 * i], ring[2 * i + 1]);
            }

            return points;
        }

        private static long[] Around(Random random, long cx, long cy, long radius, int count, double spread)
        {
            var angles = new double[count];

            for (int i = 0; i < count; i++)
            {
                angles[i] = random.NextDouble() * 2.0 * Math.PI;
            }

            Array.Sort(angles);
            var ring = new long[2 * count];

            for (int i = 0; i < count; i++)
            {
                double r = radius * (1.0 - spread * random.NextDouble());
                ring[2 * i] = cx + (long)Math.Round(r * Math.Cos(angles[i]));
                ring[2 * i + 1] = cy + (long)Math.Round(r * Math.Sin(angles[i]));
            }

            return ring;
        }

        private static long[] FromEndpoints(Random random, List<Piece> pieces, long cx, long cy, int count)
        {
            var chosen = new List<long[]>();

            for (int i = 0; i < count; i++)
            {
                Piece piece = pieces[random.Next(pieces.Count)];
                int v = random.Next(piece.Xy.Length / 2);
                chosen.Add(new[] { piece.Xy[2 * v], piece.Xy[2 * v + 1] });
            }

            chosen.Sort(
                (p, q) =>
                {
                    int order = Math.Atan2(p[1] - cy, p[0] - cx).CompareTo(Math.Atan2(q[1] - cy, q[0] - cx));
                    order = order != 0 ? order : p[0].CompareTo(q[0]);
                    return order != 0 ? order : p[1].CompareTo(q[1]);
                }
            );
            return chosen.SelectMany(p => p).ToArray();
        }

        private static IEnumerable<long[]> Rings(Random random, List<Piece> pieces, int size)
        {
            int[] counts = { 3, 4, 5, 8, 16, 40, 120 };
            long mid = size / 2;

            for (int round = 0; round < 4; round++)
            {
                foreach (int count in counts)
                {
                    long radius = size / 8 + random.Next(size / 3);
                    long cx = mid + random.Next(-size / 6, size / 6 + 1);
                    long cy = mid + random.Next(-size / 6, size / 6 + 1);

                    // Convex (every corner on one circle), concave (radii drawn from 30 to 100 percent) and chosen from line ends.
                    yield return Around(random, cx, cy, radius, count, 0.0);
                    yield return Around(random, cx, cy, radius, count, 0.7);
                    yield return FromEndpoints(random, pieces, cx, cy, count);

                    // Self-touching: a corner repeated further on, and a corner doubled on the spot.
                    long[] touching = Around(random, cx, cy, radius, count, 0.5);
                    var list = touching.ToList();
                    int at = 2 * random.Next(count);
                    list.InsertRange(at, new[] { touching[at], touching[at + 1] });
                    int other = 2 * random.Next(list.Count / 2);
                    list.InsertRange(other, new[] { touching[at], touching[at + 1] });
                    yield return list.ToArray();

                    // Self-crossing: corners anywhere, in the order drawn.
                    var tangled = new long[2 * count];

                    for (int i = 0; i < tangled.Length; i++)
                    {
                        tangled[i] = cx + random.Next((int)-radius, (int)radius + 1);
                    }

                    yield return tangled;
                }
            }
        }

        [Fact]
        public void WindowPolygonAndCrossingPolygon_OfManyRandomPolygons_TakeWhatAnExactTestOfEverySegmentTakes()
        {
            var random = new Random(20261216);
            var pieces = new List<Piece>();
            const int Size = 300;
            DisplayList2 list = RandomDrawing(random, 900, Size, 4, pieces);
            var index = new PickIndex(list);
            int polygons = 0;
            int takenByWindow = 0;
            int takenByCrossing = 0;

            foreach (long[] ring in Rings(random, pieces, Size))
            {
                GeoPoint2[] points = Points(ring);

                List<string> window = Expected(pieces, ring, false);
                List<string> crossing = Expected(pieces, ring, true);
                Assert.Equal(window, index.WindowPolygon(points));
                Assert.Equal(crossing, index.CrossingPolygon(points));
                takenByWindow += window.Count;
                takenByCrossing += crossing.Count;
                polygons++;
            }

            Assert.True(polygons >= 100, "Too few polygons to mean anything: " + polygons);
            Assert.True(takenByWindow > 500, "The polygons took too little to mean anything: " + takenByWindow);
            Assert.True(takenByCrossing > takenByWindow, "Crossing took no more than window: " + takenByCrossing);
        }

        private static DisplayClipRegion ClipTo(double x0, double y0, double x1, double y1) =>
            new DisplayClipRegion(new DisplayClip2(new[] { x0, y0, x1, y0, x1, y1, x0, y1 }, new double[4]), null);

        [Fact]
        public void WindowPolygonAndCrossingPolygon_OfArcsFillsAndClippedChains_TakeThemWholeOrNotAtAll()
        {
            var list = new DisplayList2();
            list.Add(new DisplayArc2(50, 50, 5, 0.0, 2.0 * Math.PI, Style, "A", "0"));
            list.Add(new DisplayArc2(150, 50, 5, 0.0, 2.0 * Math.PI, Style, "B", "0"));
            list.Add(new DisplayArc2(100, 50, 5, 0.0, 2.0 * Math.PI, Style, "C", "0"));
            list.Add(new DisplayFill2(new[] { new[] { 10.0, 10, 20, 10, 20, 20, 10, 20 } }, false, Style, "D", "0"));
            list.Add(
                new DisplayFill2(new[] { new[] { 200.0, 200, 210, 200, 210, 210, 200, 210 } }, false, Style, "E", "0")
            );
            list.Add(
                new DisplayFill2(new[] { new[] { -50.0, -50, 150, -50, 150, 150, -50, 150 } }, false, Style, "F", "0")
            );
            list.Add(
                new DisplayPolyline2(new[] { 10.0, 10, 90, 10 }, false, Style, "G", "0")
                {
                    BlockClip = ClipTo(0, 0, 100, 100),
                }
            );
            list.Add(
                new DisplayPolyline2(new[] { 10.0, 10, 90, 10 }, false, Style, "G2", "0")
                {
                    BlockClip = ClipTo(20, 20, 30, 30),
                }
            );
            list.Add(
                new DisplayPolyline2(new[] { 10.0, 50, 190, 50 }, false, Style, "H", "0")
                {
                    BlockClip = ClipTo(0, 0, 50, 100),
                }
            );
            list.Add(
                new DisplayPolyline2(new[] { 150.0, 50, 190, 50 }, false, Style, "I", "0")
                {
                    BlockClip = ClipTo(140, 0, 200, 100),
                }
            );
            list.Add(
                new DisplayPolyline2(new[] { 150.0, 50, 190, 50 }, false, Style, "J", "0")
                {
                    BlockClip = ClipTo(0, 0, 50, 100),
                }
            );
            list.Add(new DisplayPolyline2(new[] { 0.001, 50, 0.001, 60 }, false, Style, "K", "0"));
            list.Add(new DisplayPolyline2(new[] { 0.0, 50, 10, 50 }, false, Style, "L", "0"));
            var index = new PickIndex(list);

            // The square, and the same square with a corner every 10: the answers are the same.
            var square = new List<GeoPoint2>
            {
                new GeoPoint2(0, 0),
                new GeoPoint2(100, 0),
                new GeoPoint2(100, 100),
                new GeoPoint2(0, 100),
            };
            var studded = new List<GeoPoint2>();

            for (int i = 0; i < 10; i++)
            {
                studded.Add(new GeoPoint2(10 * i, 0));
            }

            for (int i = 0; i < 10; i++)
            {
                studded.Add(new GeoPoint2(100, 10 * i));
            }

            for (int i = 0; i < 10; i++)
            {
                studded.Add(new GeoPoint2(100 - 10 * i, 100));
            }

            for (int i = 0; i < 10; i++)
            {
                studded.Add(new GeoPoint2(0, 100 - 10 * i));
            }

            foreach (List<GeoPoint2> ring in new[] { square, studded })
            {
                Assert.Equal(new[] { "A", "D", "G", "H", "K" }, index.WindowPolygon(ring));
                Assert.Equal(new[] { "A", "C", "D", "F", "G", "H", "K", "L" }, index.CrossingPolygon(ring));
            }
        }

        [Fact]
        public void WindowPolygon_OfAClippedLineWhoseOnlyVisiblePartIsASliver_TakesItAsTheRectangleWindowDoes()
        {
            // The line runs from (-100, 5) to (1E-10, 5); the clip shows only the 1E-10 of it from x = 0, which is a hair of its
            // length. A rectangle window counts that part as shown (a vertex of the line lies in the clip), so the
            // polygon window does the same.
            var list = new DisplayList2();
            list.Add(
                new DisplayPolyline2(new[] { -100.0, 5, 1E-10, 5 }, false, Style, "S", "0")
                {
                    BlockClip = ClipTo(0, 0, 10, 10),
                }
            );
            list.Add(new DisplayPolyline2(new[] { -0.5, 5, 0.5, 5 }, false, Style, "T", "0"));
            var index = new PickIndex(list);
            GeoPoint2[] ring = { new GeoPoint2(-1, 4), new GeoPoint2(1, 4), new GeoPoint2(1, 6), new GeoPoint2(-1, 6) };
            var box = new DisplayBox(-1, 4, 1, 6);

            Assert.Contains("S", index.Window(box));
            Assert.Equal(index.Window(box), index.WindowPolygon(ring));
        }

        [Fact]
        public void CrossingPolygon_OfAClippedLineWhoseOnlyVisiblePartIsASliver_LeavesItAsTheRectangleCrossingDoes()
        {
            // The same line and clip: the walk of the visible part gives no piece of a trillionth of the line, and a rectangle
            // crossing does not take it; nor does the polygon crossing.
            var list = new DisplayList2();
            list.Add(
                new DisplayPolyline2(new[] { -100.0, 5, 1E-10, 5 }, false, Style, "S", "0")
                {
                    BlockClip = ClipTo(0, 0, 10, 10),
                }
            );
            list.Add(new DisplayPolyline2(new[] { -0.5, 5, 0.5, 5 }, false, Style, "T", "0"));
            var index = new PickIndex(list);
            GeoPoint2[] ring = { new GeoPoint2(-1, 4), new GeoPoint2(1, 4), new GeoPoint2(1, 6), new GeoPoint2(-1, 6) };

            Assert.Equal(new[] { "T" }, index.Crossing(new DisplayBox(-1, 4, 1, 6)));
            Assert.Equal(new[] { "T" }, index.CrossingPolygon(ring));
        }

        [Fact]
        public void WindowPolygonAndCrossingPolygon_OfALongLineAcrossAThinPolygon_AreWhatAnExactTestGives()
        {
            var pieces = new List<Piece>();
            var list = new DisplayList2();
            long[][] lines =
            {
                new long[] { -100, 5, 200, 5 },
                new long[] { 5, -100, 5, 200 },
                new long[] { 0, 0, 10, 10 },
                new long[] { 3, 3, 4, 4 },
                new long[] { 30, 30, 40, 40 },
                new long[] { 10, 0, 10, 10 },
            };

            for (int i = 0; i < lines.Length; i++)
            {
                var piece = new Piece { Handle = HandleOf(i + 1), Xy = lines[i] };
                pieces.Add(piece);
                list.Add(
                    new DisplayPolyline2(lines[i].Select(v => (double)v).ToArray(), false, Style, piece.Handle, "0")
                );
            }

            var index = new PickIndex(list);
            long[] ring = { 0, 0, 10, 0, 10, 10, 0, 10 };
            GeoPoint2[] points = Points(ring);

            Assert.Equal(Expected(pieces, ring, false), index.WindowPolygon(points));
            Assert.Equal(Expected(pieces, ring, true), index.CrossingPolygon(points));
        }

        /// <summary>A star of <paramref name="corners"/> corners, its tips at 100 percent and its dents at 80 percent of the radius.</summary>
        private static GeoPoint2[] Star(double cx, double cy, double radius, int corners)
        {
            var ring = new GeoPoint2[corners];

            for (int i = 0; i < corners; i++)
            {
                double angle = 2.0 * Math.PI * i / corners;
                double r = i % 2 == 0 ? radius : radius * 0.8;
                ring[i] = new GeoPoint2(cx + r * Math.Cos(angle), cy + r * Math.Sin(angle));
            }

            return ring;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void A120CornerLassoOverAHundredThousandShortChains_IsAnsweredInUnderASecondTenth()
        {
            const int Side = 316;
            const double Pitch = 10.0;
            var list = new DisplayList2();
            int count = 0;

            for (int row = 0; row < Side; row++)
            {
                for (int column = 0; column < Side; column++)
                {
                    double x = column * Pitch;
                    double y = row * Pitch;
                    var xy = new double[16];

                    for (int k = 0; k < 8; k++)
                    {
                        xy[2 * k] = x + k * 0.5;
                        xy[2 * k + 1] = y + (k % 2) * 3.0;
                    }

                    list.Add(new DisplayPolyline2(xy, false, Style, HandleOf(++count), "0"));
                }
            }

            double extent = Side * Pitch;
            GeoPoint2[] lasso = Star(extent * 0.5, extent * 0.5, extent * 0.3, 120);
            var index = new PickIndex(list);

            // The first call builds the grid of the index and warms the code; the timings are of the calls after it.
            IReadOnlyList<string> window = index.WindowPolygon(lasso);
            IReadOnlyList<string> crossing = index.CrossingPolygon(lasso);
            double windowBest = double.MaxValue;
            double crossingBest = double.MaxValue;

            for (int run = 0; run < 3; run++)
            {
                var watch = Stopwatch.StartNew();
                window = index.WindowPolygon(lasso);
                windowBest = Math.Min(windowBest, watch.Elapsed.TotalMilliseconds);
                watch.Restart();
                crossing = index.CrossingPolygon(lasso);
                crossingBest = Math.Min(crossingBest, watch.Elapsed.TotalMilliseconds);
            }

            _output.WriteLine(
                "window {0:0.0} ms for {1} lines, crossing {2:0.0} ms for {3} lines",
                windowBest,
                window.Count,
                crossingBest,
                crossing.Count
            );
            Assert.True(window.Count > 20000, "Too few lines in the lasso to mean anything: " + window.Count);
            Assert.True(crossing.Count >= window.Count);
            Assert.True(windowBest < 100.0, "Window lasso took " + windowBest.ToString("0.0") + " ms");
            Assert.True(crossingBest < 100.0, "Crossing lasso took " + crossingBest.ToString("0.0") + " ms");
        }
    }
}
