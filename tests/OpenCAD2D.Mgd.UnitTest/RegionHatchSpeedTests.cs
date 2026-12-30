using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using OpenCAD2D.DatabaseServices;
using Xunit;
using Xunit.Abstractions;
using Point2d = OpenCAD2D.Geometry.Point2d;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// Regions and hatches made through the wrappers against the same work through the library, both on a drawing of their
    /// own, run in turns: the medians of five.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class RegionHatchSpeedTests
    {
        private const int Runs = 5;

        // 500 regions united one by one were measured once: 109 s through the wrappers against 126 s, the library's own work
        // growing with each; the test unites fewer.
        private const int United = 100;

        private readonly ITestOutputHelper _output;

        public RegionHatchSpeedTests(ITestOutputHelper output) => _output = output;

        private static List<GeoPoint2> Ring(int i)
        {
            double x = (i % 40) * 30.0;
            double y = (i / 40) * 30.0;
            return Enumerable
                .Range(0, 20)
                .Select(k => new GeoPoint2(
                    x + 10.0 * Math.Cos(k * Math.PI / 10.0),
                    y + 10.0 * Math.Sin(k * Math.PI / 10.0)
                ))
                .ToList();
        }

        private static DxfPolyline Outline(List<GeoPoint2> ring)
        {
            var line = new DxfPolyline();

            for (int k = 0; k < ring.Count; k++)
            {
                line.AddVertexAt(k, ring[k], 0, 0, 0);
            }

            line.Closed = true;
            return line;
        }

        // Counted in the processor cycles of the test's own thread (SpeedGuard.Cycles), which another program's work does not
        // add to, so that the two sides are compared alike on a busy machine; as milliseconds of work nothing interrupts.
        private static readonly double PerMillisecond = SpeedGuard.CyclesPerMillisecond();

        private static double Time(Action work) => SpeedGuard.Cycles(work) / PerMillisecond;

        private void Compare(string what, Action ours, Action library)
        {
            var mine = new List<double>();
            var theirs = new List<double>();
            ours();
            library();

            for (int run = 0; run < Runs; run++)
            {
                theirs.Add(Time(library));
                mine.Add(Time(ours));
            }

            mine.Sort();
            theirs.Sort();
            _output.WriteLine(
                $"{what}: {mine[Runs / 2]:F1} ms through the wrappers, {theirs[Runs / 2]:F1} ms through the library"
            );
            Assert.True(
                mine[Runs / 2] <= theirs[Runs / 2] * 1.5 + 20.0,
                $"{what}: {mine[Runs / 2]:F1} ms against {theirs[Runs / 2]:F1} ms"
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void AThousandRegionsOfTwentyEdges_AreMadeAsFast()
        {
            var lines = Enumerable.Range(0, 1000).Select(i => Outline(Ring(i))).ToList();
            Polyline[] wrapped = Enumerable
                .Range(0, 1000)
                .Select(i =>
                {
                    var line = new Polyline();
                    List<GeoPoint2> ring = Ring(i);

                    for (int k = 0; k < ring.Count; k++)
                    {
                        line.AddVertexAt(k, new Point2d(ring[k].X, ring[k].Y), 0, 0, 0);
                    }

                    line.Closed = true;
                    return line;
                })
                .ToArray();

            Compare(
                "1000 regions",
                () =>
                {
                    foreach (Polyline line in wrapped)
                    {
                        var set = new DBObjectCollection();
                        set.Add(line);
                        Region.CreateFromCurves(set);
                    }
                },
                () =>
                {
                    var database = new DxfDatabase("AC1032");

                    foreach (DxfPolyline line in lines)
                    {
                        DxfUnknownEntity.CreateRegion(
                            DxfRegionShape.Create(new[] { line }, null, Tolerance.Default),
                            database
                        );
                    }
                }
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void RegionsUnitedOneByOne_AreAsFast()
        {
            var shapes = Enumerable
                .Range(0, United)
                .Select(i => DxfRegionShape.Create(new[] { Outline(Ring(i)) }, null, Tolerance.Default))
                .ToList();

            Region Made(int i)
            {
                var set = new DBObjectCollection();
                var line = new Polyline();
                List<GeoPoint2> ring = Ring(i);

                for (int k = 0; k < ring.Count; k++)
                {
                    line.AddVertexAt(k, new Point2d(ring[k].X, ring[k].Y), 0, 0, 0);
                }

                line.Closed = true;
                set.Add(line);
                return (Region)Region.CreateFromCurves(set)[0];
            }

            Compare(
                $"{United} unions",
                () =>
                {
                    Region all = Made(0);

                    for (int i = 1; i < United; i++)
                    {
                        all.BooleanOperation(BooleanOperationType.BoolUnite, Made(i));
                    }
                },
                () =>
                {
                    var database = new DxfDatabase("AC1032");
                    DxfUnknownEntity all = DxfUnknownEntity.CreateRegion(shapes[0], database);

                    for (int i = 1; i < United; i++)
                    {
                        DxfUnknownEntity next = DxfUnknownEntity.CreateRegion(
                            DxfRegionShape.Create(new[] { Outline(Ring(i)) }, null, Tolerance.Default),
                            database
                        );
                        all.SetRegionShape(
                            DxfRegionShape.Unite(
                                new[] { all.GetRegionShape(), next.GetRegionShape() },
                                Tolerance.Default
                            )
                        );
                    }
                }
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TwoThousandHatches_AreAppendedAndEvaluatedAsFast()
        {
            Compare(
                "2000 hatches",
                () =>
                {
                    using var db = new Database(true, true);
                    // Both in millimetres, whose ANSI31 draws the same lines.
                    db.Measurement = MeasurementValue.Metric;
                    using Transaction tr = db.TransactionManager.StartTransaction();
                    var table = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var space = (BlockTableRecord)tr.GetObject(table[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                    for (int i = 0; i < 2000; i++)
                    {
                        var hatch = new Hatch();
                        space.AppendEntity(hatch);
                        tr.AddNewlyCreatedDBObject(hatch, true);
                        hatch.SetHatchPattern(HatchPatternType.PreDefined, "ANSI31");
                        var points = new OpenCAD2D.Geometry.Point2dCollection();

                        foreach (GeoPoint2 p in Ring(i))
                        {
                            points.Add(new Point2d(p.X, p.Y));
                        }

                        hatch.AppendLoop(HatchLoopTypes.External, points, new OpenCAD2D.Geometry.DoubleCollection());
                        hatch.EvaluateHatch(true);
                    }

                    tr.Commit();
                },
                () =>
                {
                    var database = new DxfDatabase("AC1032");
                    var lines = CadPatternFile
                        .InUnitsOf(CadPatternFile.FindBuiltIn("ANSI31"), database)
                        .Place(0.0, 1.0, 0.0, 0.0);

                    for (int i = 0; i < 2000; i++)
                    {
                        var hatch = new DxfHatch();
                        database.ModelSpace.AppendEntity(hatch);
                        hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "ANSI31");
                        hatch.SetPatternDefinitions(lines);
                        List<GeoPoint2> ring = Ring(i);
                        hatch.AppendLoop(DxfHatchLoopTypes.External, ring, new double[ring.Count]);
                        hatch.EvaluateHatch(true);
                    }
                }
            );
        }
    }
}
