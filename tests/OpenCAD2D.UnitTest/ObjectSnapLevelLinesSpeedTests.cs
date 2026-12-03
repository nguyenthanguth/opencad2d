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
    /// The intersection snap on 6 000 parallel level lines spanning the whole aperture, 0.2 mm apart, with three lines
    /// crossing them, at 0, 90 and 45 degrees. Sweeping along X alone stays quadratic on the 0-degree (horizontal) and
    /// 45-degree cases because the boxes all overlap in X (and at 45 degrees, in Y too).
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class ObjectSnapLevelLinesSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public ObjectSnapLevelLinesSpeedTests(ITestOutputHelper output) => _output = output;

        [Theory]
        [Trait("Category", "Timing")]
        [InlineData(0.0)]
        [InlineData(90.0)]
        [InlineData(45.0)]
        public void SixThousandParallelLevelLines_AtZeroNinetyAndFortyFiveDegrees_SnapInMilliseconds(
            double angleDegrees
        )
        {
            const int count = 6000;
            const double spacing = 0.2;
            const double halfSpan = 800.0;
            const double aperture = 700.0;

            double radians = angleDegrees * Math.PI / 180.0;
            double cos = Math.Cos(radians);
            double sin = Math.Sin(radians);

            GeoPoint2 Turn(double x, double y) => P(x * cos - y * sin, x * sin + y * cos);

            var entities = new List<string>(count + 3);

            for (int i = 0; i < count; i++)
            {
                double y = (i - count / 2) * spacing;
                GeoPoint2 a = Turn(-halfSpan, y);
                GeoPoint2 b = Turn(halfSpan, y);
                entities.Add(TestDrawings.Line(a.X, a.Y, b.X, b.Y, handle: "L" + i));
            }

            double[] crossX = { -150.0, 0.05, 180.0 };

            for (int i = 0; i < crossX.Length; i++)
            {
                GeoPoint2 a = Turn(crossX[i], -halfSpan);
                GeoPoint2 b = Turn(crossX[i], halfSpan);
                entities.Add(TestDrawings.Line(a.X, a.Y, b.X, b.Y, handle: "C" + (i + 1)));
            }

            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(null, null, entities.ToArray()),
                "levels-" + angleDegrees + ".dxf"
            );
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            var snap = new ObjectSnap(new Tolerance(1E-3, 1E-5)) { Modes = CadSnapModes.Intersection };
            GeoPoint2 cursor = Turn(0.02, 0.03);
            GeoPoint2 expected = Turn(0.05, 0.0);

            var times = new List<double>();
            CadSnapResult result = snap.Snap(index, cursor, aperture);

            for (int i = 0; i < 5; i++)
            {
                var clock = Stopwatch.StartNew();
                result = snap.Snap(index, cursor, aperture);
                times.Add(clock.Elapsed.TotalMilliseconds);
            }

            times.Sort();
            _output.WriteLine(
                $"6 000 parallel lines at {angleDegrees:F0} deg: median {times[2]:F1} ms, worst {times[4]:F1} ms"
            );
            Assert.Equal(CadSnapKind.Intersection, result.Kind);
            Near(expected, result.Point, 1E-9);
            Assert.Equal("C2", result.Handle);
            Assert.True(times[2] < 40.0, $"{angleDegrees:F0} deg median {times[2]:F1} ms");
        }
    }
}
