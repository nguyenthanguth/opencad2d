using System;
using System.Collections.Generic;
using System.Diagnostics;
using GeometryHelper;
using GeometryHelper.Dxf;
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

        [Fact]
        [Trait("Category", "Timing")]
        public void FourHundredRandomLinesWithEntityOf_IntAndApparentSnap_StaysInMilliseconds()
        {
            var random = new Random(400);
            var entities = new List<string>
            {
                TestDrawings.Line(0, 50, 100, 50, handle: "LONG1"),
                TestDrawings.Line(50.2, 0, 50.2, 100, handle: "LONG2"),
            };

            for (int i = 0; i < 400; i++)
            {
                double x = random.NextDouble() * 100.0;
                double y = random.NextDouble() * 100.0;
                double length = 5.0 + random.NextDouble() * 20.0;
                double angle = random.NextDouble() * Math.PI;
                entities.Add(
                    TestDrawings.Line(x, y, x + length * Math.Cos(angle), y + length * Math.Sin(angle), handle: "L" + i)
                );
            }

            CadDocument document = CadDocument.From(TestDrawings.Drawing(null, null, entities.ToArray()), "app400.dxf");
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            var snap = new ObjectSnap(new Tolerance(1E-3, 1E-5))
            {
                Modes = CadSnapModes.Intersection | CadSnapModes.ApparentIntersection,
                EntityOf = document.FindEntity,
            };
            var cursor = P(50.2, 50.0);
            CadSnapResult result = snap.Snap(index, cursor, 70.0);
            var times = new List<double>(9);

            for (int i = 0; i < 9; i++)
            {
                var clock = Stopwatch.StartNew();
                result = snap.Snap(index, cursor, 70.0);
                times.Add(clock.Elapsed.TotalMilliseconds);
            }

            times.Sort();
            _output.WriteLine($"400 lines with EntityOf (INT|APP): median {times[4]:F2} ms, worst {times[8]:F2} ms");
            Assert.NotNull(result);
            Assert.True(times[4] < 15.0, "median " + times[4] + " ms");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void LargeBlockReferenceWithEntityOf_IntAndIntAppEnd_StaySubMillisecond()
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "BIG_GRID" };
            db.BlockTable.Add(block);

            // 800 LINEs (400x400 grid) + 300 small circles inside one INSERT, matching the Round 2 review probe.
            for (int i = 0; i < 400; i++)
            {
                block.AppendEntity(new DxfLine(new GeoPoint3(0.0, i, 0.0), new GeoPoint3(400.0, i, 0.0)));
                block.AppendEntity(new DxfLine(new GeoPoint3(i, 0.0, 0.0), new GeoPoint3(i, 400.0, 0.0)));
            }

            for (int c = 0; c < 300; c++)
            {
                block.AppendEntity(
                    new DxfCircle(
                        new GeoPoint3((c % 20) * 20.0 + 0.5, (c / 20) * 20.0 + 0.5, 0.0),
                        new GeoVector3(0.0, 0.0, 1.0),
                        0.25
                    )
                );
            }

            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0.0, 0.0, 0.0), block));
            CadDocument document = CadDocument.From(db, "bigblock.dxf");
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            var cursor = P(200.1, 200.2);

            double Measure(CadSnapModes modes, string label)
            {
                var snap = new ObjectSnap(Tolerance.Default) { Modes = modes, EntityOf = document.FindEntity };
                CadSnapResult hit = snap.Snap(index, cursor, 1.5);
                Assert.NotNull(hit);
                var times = new List<double>(15);

                for (int i = 0; i < 15; i++)
                {
                    var clock = Stopwatch.StartNew();
                    hit = snap.Snap(index, cursor, 1.5);
                    times.Add(clock.Elapsed.TotalMilliseconds);
                }

                times.Sort();
                _output.WriteLine(
                    $"INSERT 800 lines + 300 circles ({label}): median {times[7]:F4} ms, worst {times[14]:F4} ms"
                );
                return times[7];
            }

            double intOnly = Measure(CadSnapModes.Intersection, "INT");
            double intAppEnd = Measure(
                CadSnapModes.Intersection | CadSnapModes.ApparentIntersection | CadSnapModes.Endpoint,
                "INT|APP|END"
            );

            Assert.True(intOnly < 1.0, "INT median " + intOnly + " ms");
            Assert.True(intAppEnd < 1.0, "INT|APP|END median " + intAppEnd + " ms");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void ThreeHundredWavySplinesUnderAperture_Osmode167PerEndAndNea_StayInMilliseconds()
        {
            var db = new DxfDatabase("AC1027");

            for (int s = 0; s < 300; s++)
            {
                double yBase = s * 0.06;
                var fit = new[]
                {
                    new GeoPoint3(0.0, yBase, 0.0),
                    new GeoPoint3(5.0, yBase + 1.5, 0.0),
                    new GeoPoint3(10.0, yBase - 1.5, 0.0),
                    new GeoPoint3(15.0, yBase + 1.0, 0.0),
                    new GeoPoint3(20.0, yBase, 0.0),
                };
                db.ModelSpace.AppendEntity(new DxfSpline { FitData = new DxfFitData(fit, 3, 0.0) });
            }

            CadDocument document = CadDocument.From(db, "splines300.dxf");
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            var cursor = P(10.0, 5.0);
            var basePoint = P(0.0, 0.0);

            double Measure(CadSnapModes modes, string label)
            {
                var snap = new ObjectSnap(Tolerance.Default) { Modes = modes };
                snap.Snap(index, cursor, 2.0, basePoint);
                var times = new List<double>(9);

                for (int i = 0; i < 9; i++)
                {
                    var clock = Stopwatch.StartNew();
                    snap.Snap(index, cursor, 2.0, basePoint);
                    times.Add(clock.Elapsed.TotalMilliseconds);
                }

                times.Sort();
                _output.WriteLine($"300 wavy splines ({label}): median {times[4]:F2} ms, worst {times[8]:F2} ms");
                return times[4];
            }

            // Real OSMODE 167 = END(1) | MID(2) | CEN(4) | INT(32) | PER(128).
            const CadSnapModes realOsmode167 =
                CadSnapModes.Endpoint
                | CadSnapModes.Midpoint
                | CadSnapModes.Center
                | CadSnapModes.Intersection
                | CadSnapModes.Perpendicular;
            Assert.Equal(167, (int)realOsmode167);

            double osmode167 = Measure(realOsmode167, "OSMODE 167");
            double perOnly = Measure(CadSnapModes.Perpendicular, "PER only");
            double endOnly = Measure(CadSnapModes.Endpoint, "END only");
            double neaOnly = Measure(CadSnapModes.Nearest, "NEA only");

            Assert.True(osmode167 < 15.0, "OSMODE 167 median " + osmode167 + " ms");
            Assert.True(perOnly < 15.0, "PER only median " + perOnly + " ms");
            Assert.True(endOnly < 2.5, "END only median " + endOnly + " ms");
            Assert.True(neaOnly < 8.0, "NEA only median " + neaOnly + " ms");
        }
    }
}
