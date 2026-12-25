using System;
using System.Collections.Generic;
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
    /// One object far out, a point at 1e9 beside 100,000 lines in a square 6,320 wide: the grid of <see cref="PickIndex"/>
    /// still parts the near ones, so that picking, hovering, windows and snaps take about as long as without it and give the
    /// same.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class PickIndexFarObjectSpeedTests
    {
        private const int Columns = 316;
        private const int Lines = 100000;
        private const int Queries = 300;

        private readonly ITestOutputHelper _output;

        public PickIndexFarObjectSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static CadDocument Drawing(bool far)
        {
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < Lines; i++)
            {
                double x = (i % Columns) * 20.0;
                double y = (i / Columns) * 20.0;
                database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 12, y + 8, 0)));
            }

            if (far)
            {
                database.ModelSpace.AppendEntity(new DxfDBPoint(new GeoPoint3(1E9, 1E9, 0)));
            }

            return CadDocument.From(database, "far.dxf");
        }

        // Places near the ends of lines, spread over the whole square, always the same.
        private static IEnumerable<(double X, double Y)> Places()
        {
            for (int k = 0; k < Queries; k++)
            {
                int i = (int)((k * 7919L) % Lines);
                yield return ((i % Columns) * 20.0 + 0.3, (i / Columns) * 20.0 + 0.2);
            }
        }

        private static List<string> Ask(CadDocument document, out double pick, out double box, out double snap)
        {
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            var snaps = new ObjectSnap(new Tolerance(1E-6, 1E-9))
            {
                Modes = CadSnapModes.Endpoint | CadSnapModes.Midpoint | CadSnapModes.Intersection,
            };
            var answers = new List<string>();
            var clock = Stopwatch.StartNew();

            foreach ((double x, double y) in Places())
            {
                answers.Add(string.Join(",", index.Pick(x, y, 1.0)));
            }

            pick = clock.Elapsed.TotalMilliseconds;
            clock.Restart();

            foreach ((double x, double y) in Places())
            {
                var around = new DisplayBox(x - 25, y - 25, x + 25, y + 25);
                answers.Add(string.Join(",", index.Window(around).OrderBy(h => h, StringComparer.Ordinal)));
                answers.Add(string.Join(",", index.Crossing(around).OrderBy(h => h, StringComparer.Ordinal)));
            }

            box = clock.Elapsed.TotalMilliseconds;
            clock.Restart();

            foreach ((double x, double y) in Places())
            {
                CadSnapResult found = snaps.Snap(index, new GeoPoint2(x, y), 2.0);
                answers.Add(
                    FormattableString.Invariant($"{found.Kind} {found.Handle} {found.Point.X} {found.Point.Y}")
                );
            }

            snap = clock.Elapsed.TotalMilliseconds;
            return answers;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void OneObjectFarOutLeavesPickingAsFastAndTheSame()
        {
            CadDocument near = Drawing(far: false);
            CadDocument with = Drawing(far: true);

            // Once over first: the display lists, the indexes and the code are made.
            Ask(near, out _, out _, out _);
            Ask(with, out _, out _, out _);
            List<string> expected = Ask(near, out double pick, out double box, out double snap);
            List<string> actual = Ask(with, out double farPick, out double farBox, out double farSnap);
            _output.WriteLine(
                $"{Queries} picks {pick:F1} / {farPick:F1} ms, window and crossing {box:F1} / {farBox:F1} ms, "
                    + $"snaps {snap:F1} / {farSnap:F1} ms (without / with the far object)"
            );

            Assert.Equal(expected, actual);
            Assert.True(farPick < 5.0 * pick + 50.0, $"picks {pick:F1} ms, with the far object {farPick:F1} ms");
            Assert.True(farBox < 5.0 * box + 50.0, $"boxes {box:F1} ms, with the far object {farBox:F1} ms");
            Assert.True(farSnap < 5.0 * snap + 100.0, $"snaps {snap:F1} ms, with the far object {farSnap:F1} ms");

            // At the far object itself it is found.
            PickIndex index = with.GetPickIndex(with.ModelSpace);
            Assert.Single(index.Pick(1E9, 1E9, 1.0));
        }
    }
}
