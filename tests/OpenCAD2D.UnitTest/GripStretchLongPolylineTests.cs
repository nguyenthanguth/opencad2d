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
    /// The stretch preview of a long polyline of straight segments moves its hot vertices in the chain drawn once, and shows
    /// what the click then makes: the same points as the committed polyline's, for a vertex grip, a segment's middle grip and
    /// several at once.
    /// </summary>
    public sealed class GripStretchLongPolylineTests
    {
        private const int Vertices = 1500;

        private static CadDocument Drawing(bool closed, double normal, out DxfPolyline line, int vertices = Vertices)
        {
            var db = new DxfDatabase("AC1027");
            line = new DxfPolyline();

            for (int i = 0; i < vertices; i++)
            {
                line.AddVertexAt(i, new GeoPoint2(i, (i % 2) * 5.0), 0.0, 0.0, 0.0);
            }

            line.Closed = closed;

            if (normal < 0.0)
            {
                line.Normal = new GeoVector3(0, 0, -1);
            }

            db.ModelSpace.AppendEntity(line);
            return CadDocument.From(db, "long.dxf");
        }

        private static List<double> Points(IReadOnlyList<DisplayItem2> items)
        {
            DisplayPolyline2 chain = Assert.IsType<DisplayPolyline2>(Assert.Single(items));
            return chain.Xy.ToList();
        }

        [Theory]
        [InlineData(false, 1.0, new[] { 0 })]
        [InlineData(false, 1.0, new[] { 700 })]
        [InlineData(true, 1.0, new[] { 2 * Vertices - 1 })]
        [InlineData(false, 1.0, new[] { Vertices + 10 })]
        [InlineData(false, 1.0, new[] { 3, 900, Vertices + 900 })]
        [InlineData(true, -1.0, new[] { 700 })]
        public void ThePreview_ShowsThePolylineTheClickMakes(bool closed, double normal, int[] grips)
        {
            CadDocument doc = Drawing(closed, normal, out DxfPolyline line);
            string handle = line.Handle;
            doc.Selection.Set(new[] { handle });
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;
            Assert.True(session.StartGripEdit(grips.Select(g => new KeyValuePair<string, int>(handle, g)).ToArray()));
            GeoPoint2 from = CadGrips.FindByIndex(CadGrips.Of(line), grips[0]).Point;
            var cursor = new GeoPoint2(from.X + 17.0, from.Y - 31.0);

            List<double> shown = Points(session.Prompt.Preview.Items(cursor));
            Run(session, cursor);
            doc.Regen();
            List<double> made = Points(
                doc.GetDisplay(doc.ModelSpace).Items.Where(item => item.Handle == handle).ToList()
            );

            Assert.Equal(made.Count, shown.Count);

            for (int i = 0; i < made.Count; i++)
            {
                Assert.Equal(made[i], shown[i], 6);
            }
        }
    }

    /// <summary>Timing guard for the stretch preview of a polyline of 100 000 vertices.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class GripStretchLongPolylineSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public GripStretchLongPolylineSpeedTests(ITestOutputHelper output) => _output = output;

        [Fact]
        [Trait("Category", "Timing")]
        public void AMoveOfTheCursor_CostsUnderFiftyMilliseconds()
        {
            var db = new DxfDatabase("AC1027");
            var line = new DxfPolyline();

            for (int i = 0; i < 100000; i++)
            {
                line.AddVertexAt(i, new GeoPoint2(i, (i % 2) * 5.0), 0.0, 0.0, 0.0);
            }

            db.ModelSpace.AppendEntity(line);
            CadDocument doc = CadDocument.From(db, "long.dxf");
            doc.Selection.Set(new[] { line.Handle });
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;
            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(line.Handle, 50000) }));
            CadPreview preview = session.Prompt.Preview;
            var first = Stopwatch.StartNew();
            Assert.NotEmpty(preview.Items(P(50010, 40)));
            first.Stop();
            var times = new List<double>();

            for (int i = 0; i < 25; i++)
            {
                var watch = Stopwatch.StartNew();
                Assert.NotEmpty(preview.Items(P(50011 + i, 40 + i)));
                times.Add(watch.Elapsed.TotalMilliseconds);
            }

            times.Sort();
            _output.WriteLine($"first {first.Elapsed.TotalMilliseconds:F0} ms, then median {times[12]:F1} ms");
            Assert.True(times[12] < 50.0, "a move took " + times[12] + " ms");
            Run(session, Esc);
        }
    }
}
