using System;
using System.Diagnostics;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Work a window selection and an object snap did again and again: the hidden clip frames (XCLIPFRAME 0) read through
    /// once for each entity a window takes, a block's closed polyline looked for once for each open polyline of the block
    /// under the cursor, and the whole display list read back to find which of two objects is drawn later.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class PickAndSnapRepeatedWorkSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public PickAndSnapRepeatedWorkSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static double Milliseconds(int times, Action action)
        {
            action();
            var clock = Stopwatch.StartNew();

            for (int i = 0; i < times; i++)
            {
                action();
            }

            return clock.Elapsed.TotalMilliseconds / times;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void AWindowOverManyClippedReferences_TakesAboutAsLongAsACrossing()
        {
            const int Entities = 8000;
            var list = new DisplayList2();
            var style = new DisplayStyle(0xFFFFFF, 0.0, null);

            for (int i = 0; i < Entities; i++)
            {
                string handle = (i + 256).ToString("X");
                int start = list.Count;
                double x = i * 20.0;
                list.Add(new DisplayPolyline2(new[] { x, 0.0, x + 10.0, 5.0 }, false, style, handle, "0"));
                list.AddHiddenClipFrame(
                    new DisplayPolyline2(new[] { x, 0.0, x + 10.0, 0.0, x + 10.0, 5.0 }, true, style, handle, "0")
                );
                list.AddRun(handle, start, 0, null);
            }

            var index = new PickIndex(list);
            var all = new DisplayBox(-10, -10, Entities * 20.0 + 10, 20);
            Assert.Equal(Entities, index.Window(all).Count);

            double crossing = Milliseconds(3, () => index.Crossing(all));
            double window = Milliseconds(3, () => index.Window(all));
            _output.WriteLine($"{Entities} clipped references: crossing {crossing:F1} ms, window {window:F1} ms");

            Assert.True(window < 8.0 * crossing + 40.0, $"window {window:F1} ms, crossing {crossing:F1} ms");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void GeometricCentreOnABlockOfManyOpenPolylines_TakesAboutAsLongAsWithout()
        {
            const int Pieces = 600;
            DxfDatabase database = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "MANY" };
            database.BlockTable.Add(block);

            for (int i = 0; i < Pieces; i++)
            {
                double angle = Math.PI * i / Pieces;
                var piece = new DxfPolyline();
                piece.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
                piece.AddVertexAt(1, new GeoPoint2(10 * Math.Cos(angle), 10 * Math.Sin(angle)), 0, 0, 0);
                block.AppendEntity(piece);
            }

            var round = new DxfPolyline();
            round.AddVertexAt(0, new GeoPoint2(0, 0), 1.0, 0, 0);
            round.AddVertexAt(1, new GeoPoint2(40, 0), 1.0, 0, 0);
            round.Closed = true;
            block.AppendEntity(round);

            for (int i = 0; i < 400; i++)
            {
                var other = new DxfPolyline();
                double x = 1000 + 10 * i;
                other.AddVertexAt(0, new GeoPoint2(x, 0), 0.5, 0, 0);
                other.AddVertexAt(1, new GeoPoint2(x + 5, 0), 0, 0, 0);
                other.Closed = true;
                block.AppendEntity(other);
            }

            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            CadDocument document = CadDocument.From(database, "centre.dxf");
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            var cursor = new GeoPoint2(0.05, 0.02);

            var centre = new ObjectSnap(Tolerance.Default)
            {
                Modes = CadSnapModes.GeometricCenter,
                EntityOf = document.FindEntity,
            };
            var end = new ObjectSnap(Tolerance.Default)
            {
                Modes = CadSnapModes.Endpoint,
                EntityOf = document.FindEntity,
            };
            CadSnapResult found = centre.Snap(index, cursor, 0.5);
            Assert.Equal(CadSnapKind.GeometricCenter, found.Kind);
            Assert.Equal(20.0, found.Point.X, 6);

            double without = Milliseconds(5, () => end.Snap(index, cursor, 0.5));
            double with = Milliseconds(5, () => centre.Snap(index, cursor, 0.5));
            _output.WriteLine($"{Pieces} open polylines under the cursor: END {without:F1} ms, GCE {with:F1} ms");

            Assert.True(with < 5.0 * without + 20.0, $"GCE {with:F1} ms, END {without:F1} ms");
        }

        private static (CadDocument Document, string Later) Crossed(bool first)
        {
            var database = new DxfDatabase("AC1027");
            var low = new DxfLine(new GeoPoint3(-10, 0, 0), new GeoPoint3(10, 0, 0));
            var high = new DxfLine(new GeoPoint3(0, -10, 7), new GeoPoint3(0, 10, 7));

            if (first)
            {
                database.ModelSpace.AppendEntity(low);
                database.ModelSpace.AppendEntity(high);
            }

            for (int i = 0; i < 100000; i++)
            {
                double x = 100 + (i % 316) * 20.0;
                double y = 100 + (i / 316) * 20.0;
                database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 12, y + 8, 0)));
            }

            if (!first)
            {
                database.ModelSpace.AppendEntity(low);
                database.ModelSpace.AppendEntity(high);
            }

            return (CadDocument.From(database, "z.dxf"), high.Handle);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void AnApparentIntersectionOfTwoObjectsDrawnEarly_TakesAboutAsLongAsOfTwoDrawnLate()
        {
            double[] times = new double[2];

            for (int pass = 0; pass < 2; pass++)
            {
                (CadDocument document, _) = Crossed(first: pass == 1);
                PickIndex index = document.GetPickIndex(document.ModelSpace);
                var snap = new ObjectSnap(Tolerance.Default)
                {
                    Modes = CadSnapModes.ApparentIntersection,
                    EntityOf = document.FindEntity,
                };
                var cursor = new GeoPoint2(0.05, 0.02);
                CadSnapResult found = snap.Snap(index, cursor, 1.0);

                // The object drawn later gives the height, as AutoCAD 2021.
                Assert.Equal(7.0, found.ExplicitZ.Value, 6);
                times[pass] = Milliseconds(200, () => snap.Snap(index, cursor, 1.0));
            }

            _output.WriteLine($"200 apparent intersections: drawn late {times[0]:F3} ms, drawn early {times[1]:F3} ms");
            Assert.True(times[1] < 5.0 * times[0] + 0.3, $"early {times[1]:F3} ms, late {times[0]:F3} ms");
        }
    }
}
