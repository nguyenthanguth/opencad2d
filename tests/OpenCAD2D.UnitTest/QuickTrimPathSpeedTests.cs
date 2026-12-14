using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A path dragged at TRIM in Quick mode is a fence of hundreds of short segments: it must cost what the objects near it
    /// cost, not what the whole drawing costs for each segment.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class QuickTrimPathSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public QuickTrimPathSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static DxfLine Line(double x1, double y1, double x2, double y2) =>
            new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));

        /// <summary>
        /// 100 000 short lines in a field above y = 0, and below it a pair of walls (y = -120 and y = -80, 10 000 long) with two
        /// lines across them at x = 3 000 and x = 7 000.
        /// </summary>
        private static CadDocument Field()
        {
            var database = new DxfDatabase("AC1027");

            for (int row = 0; row < 250; row++)
            {
                for (int column = 0; column < 400; column++)
                {
                    double x = column * 25.0;
                    double y = 100.0 + row * 10.0;
                    database.ModelSpace.AppendEntity(Line(x, y, x + 8, y + 3));
                }
            }

            database.ModelSpace.AppendEntity(Line(0, -120, 10000, -120));
            database.ModelSpace.AppendEntity(Line(0, -80, 10000, -80));
            database.ModelSpace.AppendEntity(Line(3000, -150, 3000, -50));
            database.ModelSpace.AppendEntity(Line(7000, -150, 7000, -50));
            return CadDocument.From(database, "field.dxf");
        }

        private static List<string> Pieces(CadDocument document) =>
            document
                .ModelSpace.Block.OfType<DxfLine>()
                .Where(l => l.StartPoint.Y < 0.0 || l.EndPoint.Y < 0.0)
                .Select(l =>
                {
                    GeoPoint3 a = l.StartPoint;
                    GeoPoint3 b = l.EndPoint;
                    bool swap = a.X > b.X || (a.X == b.X && a.Y > b.Y);
                    return swap
                        ? $"{b.X:0.###},{b.Y:0.###},{a.X:0.###},{a.Y:0.###}"
                        : $"{a.X:0.###},{a.Y:0.###},{b.X:0.###},{b.Y:0.###}";
                })
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToList();

        private static CadCommandSession Begin(CadDocument document)
        {
            document.GetPickIndex(document.ModelSpace);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, "TRIM");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void AFiveHundredPointPathAmongAHundredThousandLines_CutsWhatItCrossesInUnderHalfASecond() =>
            AssertPathCutsAsTheFenceDoes(500, 0.3);

        [Fact]
        [Trait("Category", "Timing")]
        public void ATwoThousandPointPathAmongAHundredThousandLines_CutsWhatItCrossesInUnderHalfASecond() =>
            AssertPathCutsAsTheFenceDoes(2000, 0.3);

        [Fact]
        [Trait("Category", "Timing")]
        public void AFiveHundredPointPathWobblingByAPixelOrLess_IsThinnedAndCutsAsTheFenceDoes() =>
            AssertPathCutsAsTheFenceDoes(500, 0.1);

        private void AssertPathCutsAsTheFenceDoes(int points, double wobble)
        {
            // A 2-point fence is the reference for what is cut.
            CadDocument reference = Field();
            CadCommandSession fence = Begin(reference);
            Run(fence, P(100, -100), P(9900, -100), Enter, Enter);
            List<string> expected = Pieces(reference);

            // The same stroke as many points, wobbling by the amount given on the way.
            var path = new GeoPoint2[points];

            for (int i = 0; i < path.Length; i++)
            {
                path[i] = new GeoPoint2(
                    100.0 + i * (9800.0 / (path.Length - 1)),
                    -100.0 + (i % 2 == 0 ? wobble : -wobble)
                );
            }

            CadDocument document = Field();
            CadCommandSession session = Begin(document);
            var watch = Stopwatch.StartNew();
            Assert.True(session.FeedPath(path));
            watch.Stop();
            _output.WriteLine($"{points}-point path, 100 000 lines: {watch.Elapsed.TotalMilliseconds:0} ms");
            session.Enter();

            Assert.Equal(expected, Pieces(document));
            Assert.Equal(6, expected.Count);
            Assert.True(watch.Elapsed.TotalMilliseconds < 500.0, $"took {watch.Elapsed.TotalMilliseconds:0} ms");
        }
    }
}
