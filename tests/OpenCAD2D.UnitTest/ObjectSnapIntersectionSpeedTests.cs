using System;
using System.Collections.Generic;
using System.Diagnostics;
using GeometryHelper;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The intersection snap under a crowded cursor: 6 000 lines of 1 to 3 long laid at random over a patch 100 by 100, all of
    /// them within a 70 aperture of the cursor, and two long lines crossing at (50, 50). Crossing every pair of the 6 000 is
    /// 18 million tries (0.8 s); the crossing of the long lines is found, as the nearest, in a few milliseconds once only the
    /// pairs whose boxes meet are tried. The limit is a ceiling the all-pairs search crosses by a long way; the times are
    /// written to the test output.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class ObjectSnapIntersectionSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public ObjectSnapIntersectionSpeedTests(ITestOutputHelper output) => _output = output;

        [Fact]
        [Trait("Category", "Timing")]
        public void SixThousandCurvesUnderTheAperture_GiveTheNearestCrossingInMilliseconds()
        {
            var random = new Random(6000);
            var entities = new List<string>
            {
                TestDrawings.Line(0, 50, 100, 50, handle: "LONG1"),
                TestDrawings.Line(50.2, 0, 50.2, 100, handle: "LONG2"),
            };

            for (int i = 0; i < 6000; i++)
            {
                double x = random.NextDouble() * 100.0;
                double y = random.NextDouble() * 100.0;
                double length = 1.0 + random.NextDouble() * 2.0;
                double angle = random.NextDouble() * Math.PI;
                entities.Add(
                    TestDrawings.Line(x, y, x + length * Math.Cos(angle), y + length * Math.Sin(angle), handle: "S" + i)
                );
            }

            CadDocument document = CadDocument.From(TestDrawings.Drawing(null, null, entities.ToArray()), "dense.dxf");
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            var snap = new ObjectSnap(new Tolerance(1E-3, 1E-5)) { Modes = CadSnapModes.Intersection };
            var cursor = P(50.2, 50.0);
            var times = new List<double>();
            CadSnapResult result = snap.Snap(index, cursor, 70.0);

            for (int i = 0; i < 5; i++)
            {
                var clock = Stopwatch.StartNew();
                result = snap.Snap(index, cursor, 70.0);
                times.Add(clock.Elapsed.TotalMilliseconds);
            }

            times.Sort();
            _output.WriteLine($"6 000 curves under the aperture: median {times[2]:F1} ms, worst {times[4]:F1} ms");
            Assert.Equal(CadSnapKind.Intersection, result.Kind);
            Near(P(50.2, 50.0), result.Point, 1E-9);
            Assert.Equal("LONG1", result.Handle);
            Assert.True(times[2] < 100.0, "median " + times[2] + " ms");
        }
    }
}
