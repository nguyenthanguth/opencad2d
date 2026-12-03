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
    /// The intersection snap on parallel level lines (side by side), collinear short pieces (end to end — a 6 000-vertex
    /// polyline and 6 000 collinear dashes), and two perpendicular rows of short pieces rotated off the axes.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class ObjectSnapLevelLinesSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public ObjectSnapLevelLinesSpeedTests(ITestOutputHelper output) => _output = output;

        private static GeoPoint2 Turn(double x, double y, double cos, double sin) =>
            P(x * cos - y * sin, x * sin + y * cos);

        private double MeasureMedian(
            PickIndex index,
            GeoPoint2 cursor,
            double aperture,
            out CadSnapResult result,
            out double worst
        )
        {
            var snap = new ObjectSnap(new Tolerance(1E-3, 1E-5)) { Modes = CadSnapModes.Intersection };
            var times = new List<double>(5);
            result = snap.Snap(index, cursor, aperture);

            for (int i = 0; i < 5; i++)
            {
                var clock = Stopwatch.StartNew();
                result = snap.Snap(index, cursor, aperture);
                times.Add(clock.Elapsed.TotalMilliseconds);
            }

            times.Sort();
            worst = times[4];
            return times[2];
        }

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
            var entities = new List<string>(count + 3);

            for (int i = 0; i < count; i++)
            {
                double y = (i - count / 2) * spacing;
                GeoPoint2 a = Turn(-halfSpan, y, cos, sin);
                GeoPoint2 b = Turn(halfSpan, y, cos, sin);
                entities.Add(TestDrawings.Line(a.X, a.Y, b.X, b.Y, handle: "L" + i));
            }

            double[] crossX = { -150.0, 0.05, 180.0 };

            for (int i = 0; i < crossX.Length; i++)
            {
                GeoPoint2 a = Turn(crossX[i], -halfSpan, cos, sin);
                GeoPoint2 b = Turn(crossX[i], halfSpan, cos, sin);
                entities.Add(TestDrawings.Line(a.X, a.Y, b.X, b.Y, handle: "C" + (i + 1)));
            }

            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(null, null, entities.ToArray()),
                "levels-" + angleDegrees + ".dxf"
            );
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            GeoPoint2 cursor = Turn(0.02, 0.03, cos, sin);
            GeoPoint2 expected = Turn(0.05, 0.0, cos, sin);

            double median = MeasureMedian(index, cursor, aperture, out CadSnapResult result, out double worst);
            _output.WriteLine(
                $"6 000 parallel lines at {angleDegrees:F0} deg: median {median:F1} ms, worst {worst:F1} ms"
            );
            Assert.Equal(CadSnapKind.Intersection, result.Kind);
            Near(expected, result.Point, 1E-9);
            Assert.Equal("C2", result.Handle);
            Assert.True(median < 40.0, $"{angleDegrees:F0} deg median {median:F1} ms");
        }

        [Theory]
        [Trait("Category", "Timing")]
        [InlineData(0.0)]
        [InlineData(30.0)]
        [InlineData(45.0)]
        [InlineData(90.0)]
        public void SixThousandVertexPolyline_AtZeroThirtyFortyFiveAndNinetyDegrees_SnapsInMilliseconds(
            double angleDegrees
        )
        {
            const int vertices = 6000;
            const double pitch = 0.25;
            const double aperture = 700.0;

            double radians = angleDegrees * Math.PI / 180.0;
            double cos = Math.Cos(radians);
            double sin = Math.Sin(radians);
            var random = new Random(6000);
            var xyBulge = new double[vertices * 3];

            for (int i = 0; i < vertices; i++)
            {
                double x = (i - vertices / 2) * pitch;
                double y = i == vertices / 2 ? 0.0 : (random.NextDouble() * 2.0 - 1.0) * 0.01;
                GeoPoint2 pt = Turn(x, y, cos, sin);
                xyBulge[i * 3] = pt.X;
                xyBulge[i * 3 + 1] = pt.Y;
            }

            GeoPoint2 c0 = Turn(0.0, -5.0, cos, sin);
            GeoPoint2 c1 = Turn(0.0, 5.0, cos, sin);
            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(
                    null,
                    null,
                    TestDrawings.Polyline("0", "P1", false, xyBulge),
                    TestDrawings.Line(c0.X, c0.Y, c1.X, c1.Y, handle: "C1")
                ),
                "polyline-" + angleDegrees + ".dxf"
            );
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            GeoPoint2 cursor = Turn(0.02, 0.03, cos, sin);
            GeoPoint2 expected = Turn(0.0, 0.0, cos, sin);

            double median = MeasureMedian(index, cursor, aperture, out CadSnapResult result, out double worst);
            _output.WriteLine(
                $"6 000-vertex polyline at {angleDegrees:F0} deg: median {median:F1} ms, worst {worst:F1} ms"
            );
            Assert.Equal(CadSnapKind.Intersection, result.Kind);
            Near(expected, result.Point, 1E-9);
            Assert.Equal("C1", result.Handle);
            Assert.True(median < 20.0, $"polyline {angleDegrees:F0} deg median {median:F1} ms");
        }

        [Theory]
        [Trait("Category", "Timing")]
        [InlineData(0.0)]
        [InlineData(30.0)]
        [InlineData(45.0)]
        [InlineData(90.0)]
        public void SixThousandCollinearDashes_AtZeroThirtyFortyFiveAndNinetyDegrees_SnapInMilliseconds(
            double angleDegrees
        )
        {
            const int dashes = 6000;
            const double pitch = 0.25;
            const double dashLength = 0.12;
            const double aperture = 700.0;

            double radians = angleDegrees * Math.PI / 180.0;
            double cos = Math.Cos(radians);
            double sin = Math.Sin(radians);
            var entities = new List<string>(dashes + 1);

            for (int i = 0; i < dashes; i++)
            {
                double x = (i - dashes / 2) * pitch;
                GeoPoint2 a = Turn(x, 0.0, cos, sin);
                GeoPoint2 b = Turn(x + dashLength, 0.0, cos, sin);
                entities.Add(TestDrawings.Line(a.X, a.Y, b.X, b.Y, handle: "D" + i));
            }

            GeoPoint2 c0 = Turn(0.06, -5.0, cos, sin);
            GeoPoint2 c1 = Turn(0.06, 5.0, cos, sin);
            entities.Add(TestDrawings.Line(c0.X, c0.Y, c1.X, c1.Y, handle: "C1"));

            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(null, null, entities.ToArray()),
                "dashes-" + angleDegrees + ".dxf"
            );
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            GeoPoint2 cursor = Turn(0.05, 0.02, cos, sin);
            GeoPoint2 expected = Turn(0.06, 0.0, cos, sin);

            double median = MeasureMedian(index, cursor, aperture, out CadSnapResult result, out double worst);
            _output.WriteLine(
                $"6 000 collinear dashes at {angleDegrees:F0} deg: median {median:F1} ms, worst {worst:F1} ms"
            );
            Assert.Equal(CadSnapKind.Intersection, result.Kind);
            Near(expected, result.Point, 1E-9);
            Assert.Equal("C1", result.Handle);
            Assert.True(median < 20.0, $"dashes {angleDegrees:F0} deg median {median:F1} ms");
        }

        [Theory]
        [Trait("Category", "Timing")]
        [InlineData(30.0)]
        [InlineData(45.0)]
        public void TwoPerpendicularThreeThousandVertexPolylines_AtThirtyAndFortyFiveDegrees_SnapInMilliseconds(
            double angleDegrees
        )
        {
            const int vertices = 3000;
            const double pitch = 0.25;
            const double aperture = 700.0;

            double radians = angleDegrees * Math.PI / 180.0;
            double cos = Math.Cos(radians);
            double sin = Math.Sin(radians);
            var random = new Random(3000);
            var horiz = new double[vertices * 3];
            var vert = new double[vertices * 3];

            for (int i = 0; i < vertices; i++)
            {
                double along = (i - vertices / 2) * pitch;
                double noiseA = i == vertices / 2 ? 0.0 : (random.NextDouble() * 2.0 - 1.0) * 0.01;
                double noiseB = i == vertices / 2 ? 0.0 : (random.NextDouble() * 2.0 - 1.0) * 0.01;
                GeoPoint2 pH = Turn(along, noiseA, cos, sin);
                horiz[i * 3] = pH.X;
                horiz[i * 3 + 1] = pH.Y;
                GeoPoint2 pV = Turn(noiseB, along, cos, sin);
                vert[i * 3] = pV.X;
                vert[i * 3 + 1] = pV.Y;
            }

            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(
                    null,
                    null,
                    TestDrawings.Polyline("0", "P1", false, horiz),
                    TestDrawings.Polyline("0", "P2", false, vert)
                ),
                "perp-polylines-" + angleDegrees + ".dxf"
            );
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            GeoPoint2 cursor = Turn(0.02, 0.03, cos, sin);
            GeoPoint2 expected = Turn(0.0, 0.0, cos, sin);

            double median = MeasureMedian(index, cursor, aperture, out CadSnapResult result, out double worst);
            _output.WriteLine(
                $"two 3 000-vertex perpendicular polylines at {angleDegrees:F0} deg: median {median:F1} ms, worst {worst:F1} ms"
            );
            Assert.Equal(CadSnapKind.Intersection, result.Kind);
            Near(expected, result.Point, 1E-9);
            Assert.Equal("P1", result.Handle);
            Assert.True(median < 10.0, $"perp polylines {angleDegrees:F0} deg median {median:F1} ms");
        }

        [Theory]
        [Trait("Category", "Timing")]
        [InlineData(30.0)]
        [InlineData(45.0)]
        public void TwoPerpendicularRowsOfThreeThousandDashes_AtThirtyAndFortyFiveDegrees_SnapInMilliseconds(
            double angleDegrees
        )
        {
            const int dashes = 3000;
            const double pitch = 0.25;
            const double dashLength = 0.12;
            const double aperture = 700.0;

            double radians = angleDegrees * Math.PI / 180.0;
            double cos = Math.Cos(radians);
            double sin = Math.Sin(radians);
            var entities = new List<string>(dashes * 2);

            for (int i = 0; i < dashes; i++)
            {
                double x = (i - dashes / 2) * pitch;
                GeoPoint2 a = Turn(x, 0.0, cos, sin);
                GeoPoint2 b = Turn(x + dashLength, 0.0, cos, sin);
                entities.Add(TestDrawings.Line(a.X, a.Y, b.X, b.Y, handle: "A" + i));

                double y = (i - dashes / 2) * pitch - 0.5 * dashLength;
                GeoPoint2 c = Turn(0.5 * dashLength, y, cos, sin);
                GeoPoint2 d = Turn(0.5 * dashLength, y + dashLength, cos, sin);
                entities.Add(TestDrawings.Line(c.X, c.Y, d.X, d.Y, handle: "B" + i));
            }

            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(null, null, entities.ToArray()),
                "perp-dashes-" + angleDegrees + ".dxf"
            );
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            GeoPoint2 cursor = Turn(0.05, 0.02, cos, sin);
            GeoPoint2 expected = Turn(0.5 * dashLength, 0.0, cos, sin);

            double median = MeasureMedian(index, cursor, aperture, out CadSnapResult result, out double worst);
            _output.WriteLine(
                $"two 3 000-dash perpendicular rows at {angleDegrees:F0} deg: median {median:F1} ms, worst {worst:F1} ms"
            );
            Assert.Equal(CadSnapKind.Intersection, result.Kind);
            Near(expected, result.Point, 1E-9);
            Assert.Equal("A1500", result.Handle);
            Assert.True(median < 10.0, $"perp dashes {angleDegrees:F0} deg median {median:F1} ms");
        }
    }
}
