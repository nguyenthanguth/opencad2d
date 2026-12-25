using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Two clusters of lines ten thousand kilometres apart, the far one with under a hundredth of them: <see cref="PickIndex"/>,
    /// whose grid is laid over the large one, answers picks, windows and crossings as a plain scan of the lines does, before
    /// and after lines are erased, added far out and moved.
    /// </summary>
    public class PickIndexFarClusterTests
    {
        private const double Far = 1E10;

        private static DxfLine Line(Random random, double atX, double atY, double side)
        {
            double x = atX + random.NextDouble() * side;
            double y = atY + random.NextDouble() * side;
            return new DxfLine(
                new GeoPoint3(x, y, 0),
                new GeoPoint3(x + random.NextDouble() * 20 - 10, y + random.NextDouble() * 20 - 10, 0)
            );
        }

        private readonly struct Segment
        {
            public Segment(string handle, double x1, double y1, double x2, double y2)
            {
                Handle = handle;
                X1 = x1;
                Y1 = y1;
                X2 = x2;
                Y2 = y2;
            }

            public string Handle { get; }

            public double X1 { get; }

            public double Y1 { get; }

            public double X2 { get; }

            public double Y2 { get; }
        }

        // Whether the segment has a point in the box (Liang-Barsky).
        private static bool Crosses(Segment line, DisplayBox box)
        {
            double from = 0.0;
            double to = 1.0;
            double x = line.X1;
            double y = line.Y1;
            double dx = line.X2 - x;
            double dy = line.Y2 - y;

            bool Clip(double direction, double room)
            {
                if (direction == 0.0)
                {
                    return room >= 0.0;
                }

                double at = room / direction;

                if (direction < 0.0)
                {
                    from = Math.Max(from, at);
                }
                else
                {
                    to = Math.Min(to, at);
                }

                return from <= to;
            }

            return Clip(-dx, x - box.MinX)
                && Clip(dx, box.MaxX - x)
                && Clip(-dy, y - box.MinY)
                && Clip(dy, box.MaxY - y);
        }

        private static double Distance(Segment line, double x, double y)
        {
            double ax = line.X1;
            double ay = line.Y1;
            double dx = line.X2 - ax;
            double dy = line.Y2 - ay;
            double length = dx * dx + dy * dy;
            double t = length > 0.0 ? Math.Max(0.0, Math.Min(1.0, ((x - ax) * dx + (y - ay) * dy) / length)) : 0.0;
            double px = ax + t * dx - x;
            double py = ay + t * dy - y;
            return Math.Sqrt(px * px + py * py);
        }

        private static void Same(CadDocument document, Random random, string when)
        {
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            List<Segment> lines = document
                .ModelSpace.Block.OfType<DxfLine>()
                .Select(l => new Segment(l.Handle, l.StartPoint.X, l.StartPoint.Y, l.EndPoint.X, l.EndPoint.Y))
                .ToList();

            for (int k = 0; k < 300; k++)
            {
                Segment near = lines[random.Next(lines.Count)];
                double x = near.X1 + random.NextDouble() * 4 - 2;
                double y = near.Y1 + random.NextDouble() * 4 - 2;
                double wide = k % 3 == 0 ? 2000.0 : 40.0;
                var box = new DisplayBox(x - wide, y - wide, x + wide, y + wide);
                var picked = lines.Where(l => Distance(l, x, y) <= 1.0).Select(l => l.Handle);
                var inside = lines.Where(l => box.Contains(l.X1, l.Y1) && box.Contains(l.X2, l.Y2));
                var crossed = lines.Where(l => Crosses(l, box)).Select(l => l.Handle);

                Assert.True(Sorted(picked).SequenceEqual(Sorted(index.Pick(x, y, 1.0))), when + " pick " + k);
                Assert.True(
                    Sorted(inside.Select(l => l.Handle)).SequenceEqual(Sorted(index.Window(box))),
                    when + " window " + k
                );
                Assert.True(Sorted(crossed).SequenceEqual(Sorted(index.Crossing(box))), when + " crossing " + k);
            }
        }

        private static IEnumerable<string> Sorted(IEnumerable<string> handles) =>
            handles.OrderBy(h => h, StringComparer.Ordinal);

        [Fact]
        public void PicksWindowsAndCrossingsAreThoseOfAPlainScan()
        {
            var random = new Random(20261225);
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < 20000; i++)
            {
                database.ModelSpace.AppendEntity(Line(random, 0, 0, 2800));
            }

            for (int i = 0; i < 150; i++)
            {
                database.ModelSpace.AppendEntity(Line(random, Far, -Far, 300));
            }

            CadDocument document = CadDocument.From(database, "clusters.dxf");
            Same(document, random, "made");

            CadCommandSession session = EditingDrawings.Session(document);
            string[] some = document
                .ModelSpace.Block.OfType<DxfLine>()
                .Where((_, i) => i % 401 == 0)
                .Select(l => l.Handle)
                .ToArray();
            EditingDrawings.Run(session, "ERASE", some, EditingDrawings.Enter);
            Same(document, random, "erased");

            EditingDrawings.Run(session, "LINE", "-5e10,40", "-5e10,90", EditingDrawings.Enter);
            EditingDrawings.Run(session, "LINE", "10,10", "20,40", EditingDrawings.Enter);
            Same(document, random, "added");

            EditingDrawings.Run(session, "UNDO", "3");
            Same(document, random, "undone");
        }
    }
}
