using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The build of a drawing of dashed lines, which lays the pattern out along each of them, takes no longer than it did.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class Par2DashSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public Par2DashSpeedTests(ITestOutputHelper output) => _output = output;

        private static CadDocument DashedLines(int count, bool distinctLengths, bool polylines)
        {
            var db = new DxfDatabase("AC1027");
            var dashed = new DxfLinetypeTableRecord { Name = "DASHED", NumDashes = 2 };
            dashed.SetDashLengthAt(0, 12.7);
            dashed.SetDashLengthAt(1, -6.35);
            db.LinetypeTable.Add(dashed);

            for (int i = 0; i < count; i++)
            {
                double x = (i % 200) * 150.0;
                double y = (i / 200) * 10.0;
                double length = distinctLengths ? 100.0 + (i % 997) * 0.0137 : 100.0;
                DxfEntity entity;

                if (polylines)
                {
                    var polyline = new DxfPolyline();
                    polyline.AddVertexAt(0, new GeoPoint2(x, y), 0.0, 0.0, 0.0);
                    polyline.AddVertexAt(1, new GeoPoint2(x + length, y), 0.0, 0.0, 0.0);
                    polyline.AddVertexAt(2, new GeoPoint2(x + length, y + 5.0), 0.0, 0.0, 0.0);
                    entity = polyline;
                }
                else
                {
                    entity = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + length, y, 0));
                }

                entity.Linetype = "DASHED";
                db.ModelSpace.AppendEntity(entity);
            }

            return CadDocument.From(db, "dashed.dxf");
        }

        private static double MedianMs(CadDocument doc, int runs)
        {
            var times = new List<double>();

            for (int i = 0; i < runs; i++)
            {
                doc.Regen();
                var watch = Stopwatch.StartNew();
                doc.GetDisplay(doc.ModelSpace);
                watch.Stop();
                times.Add(watch.Elapsed.TotalMilliseconds);
            }

            times.Sort();
            return times[times.Count / 2];
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void FiftyThousandDashedLines_AreBuiltInTheTimeTheyWere()
        {
            CadDocument same = DashedLines(50000, false, false);
            CadDocument distinct = DashedLines(50000, true, false);
            CadDocument polylines = DashedLines(50000, true, true);
            MedianMs(same, 2);
            double sameMs = MedianMs(same, 7);
            double distinctMs = MedianMs(distinct, 7);
            double polylineMs = MedianMs(polylines, 7);
            DisplayList2 list = distinct.GetDisplay(distinct.ModelSpace);

            _output.WriteLine(
                $"50000 DASHED lines of one length {sameMs:0.0} ms, of 997 lengths {distinctMs:0.0} ms, 50000 polylines of 2 segments {polylineMs:0.0} ms; {list.Count} items"
            );
            Assert.Equal(50000, list.Count);
            Assert.InRange(sameMs, 0.0, 2000.0);
            Assert.InRange(distinctMs, 0.0, 2000.0);
            Assert.InRange(polylineMs, 0.0, 3000.0);
        }
    }
}
