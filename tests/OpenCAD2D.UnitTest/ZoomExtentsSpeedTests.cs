using System;
using System.Diagnostics;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Timing guard for <c>ZOOM Extents</c> and <c>ZOOM All</c> on a 100 000-entity drawing (50 000 lines, 30 000
    /// texts and 20 000 block references) after the first regeneration, both with all layers on and with an Off layer.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class ZoomExtentsSpeedTests
    {
        private const double LimitMs = 50.0;

        private readonly ITestOutputHelper _output;

        public ZoomExtentsSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static CadDocument BuildHundredThousandEntityDrawing()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LOFF" });

            var block = new DxfBlockTableRecord { Name = "SYM" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(2, 2, 0)) { Layer = "0" });

            for (int i = 0; i < 50000; i++)
            {
                double x = (i % 500) * 10.0;
                double y = (i / 500) * 10.0;
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 5.0, y + 5.0, 0)));
            }

            for (int i = 0; i < 30000; i++)
            {
                double x = (i % 300) * 15.0;
                double y = (i / 300) * 10.0;
                db.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        Position = new GeoPoint3(x, y, 0),
                        Height = 2.5,
                        TextString = "T",
                    }
                );
            }

            for (int i = 0; i < 20000; i++)
            {
                double x = (i % 200) * 20.0;
                double y = (i / 200) * 10.0;
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(x, y, 0), block));
            }

            // One entity on LOFF far outside to verify Off-layer bounds stay accurate when LOFF is switched Off.
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(6000, 2000, 0)) { Layer = "LOFF" }
            );

            return CadDocument.From(db, "zoom-100k.dxf");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void ZoomExtentsAndAll_OnOneHundredThousandEntities_UnderFiftyMillisecondsAfterFirstRegen()
        {
            // Warm up JIT on a tiny drawing so one-time compilation does not land in the timed ZOOM calls.
            CadCommandSession warmup = Session(Blank());
            Run(warmup, "LINE", "0,0", "10,10", Enter);
            Run(warmup, "ZOOM", "E");
            Run(warmup, "ZOOM", "A");

            CadDocument document = BuildHundredThousandEntityDrawing();
            CadCommandSession session = Session(document);

            // First regeneration + display build + initial undo baseline (EnsureStart) before measuring ZOOM E/A.
            Run(session, "REGEN");
            document.GetDisplay(document.ModelSpace);
            Run(session, "ZOOM", "C", "100,100", "500");

            // Measure ZOOM E and ZOOM A with all layers On.
            var watch = Stopwatch.StartNew();
            Run(session, "ZOOM", "E");
            double zoomExtentsOnMs = watch.Elapsed.TotalMilliseconds;

            watch.Restart();
            Run(session, "ZOOM", "A");
            double zoomAllOnMs = watch.Elapsed.TotalMilliseconds;

            double[] extMaxOn = Assert.IsType<double[]>(session.Editor.GetVariable("EXTMAX"));
            Assert.True(Math.Abs(extMaxOn[0] - 6000.0) <= 1.0 && Math.Abs(extMaxOn[1] - 2000.0) <= 1.0);

            // Switch LOFF off and build its display list (brand-new DisplayList2, cold Off-layer cache), then measure ZOOM E and ZOOM A.
            Run(session, "-LAYER", "OFF", "LOFF", Enter);
            document.GetDisplay(document.ModelSpace);
            Run(session, "ZOOM", "C", "100,100", "500");

            watch.Restart();
            Run(session, "ZOOM", "E");
            double zoomExtentsOffMs = watch.Elapsed.TotalMilliseconds;

            watch.Restart();
            Run(session, "ZOOM", "A");
            double zoomAllOffMs = watch.Elapsed.TotalMilliseconds;

            double[] extMaxOff = Assert.IsType<double[]>(session.Editor.GetVariable("EXTMAX"));
            Assert.True(Math.Abs(extMaxOff[0] - 6000.0) <= 1.0 && Math.Abs(extMaxOff[1] - 2000.0) <= 1.0);

            _output.WriteLine(
                string.Format(
                    CultureInfo.InvariantCulture,
                    "100k entities: ZOOM E (all On) = {0:0.00} ms, ZOOM A (all On) = {1:0.00} ms, ZOOM E (LOFF Off) = {2:0.00} ms, ZOOM A (LOFF Off) = {3:0.00} ms",
                    zoomExtentsOnMs,
                    zoomAllOnMs,
                    zoomExtentsOffMs,
                    zoomAllOffMs
                )
            );

            Assert.True(
                zoomExtentsOnMs < LimitMs,
                $"ZOOM E (all On) took {zoomExtentsOnMs:0.00} ms (limit {LimitMs} ms)."
            );
            Assert.True(zoomAllOnMs < LimitMs, $"ZOOM A (all On) took {zoomAllOnMs:0.00} ms (limit {LimitMs} ms).");
            Assert.True(
                zoomExtentsOffMs < LimitMs,
                $"ZOOM E (LOFF Off) took {zoomExtentsOffMs:0.00} ms (limit {LimitMs} ms)."
            );
            Assert.True(zoomAllOffMs < LimitMs, $"ZOOM A (LOFF Off) took {zoomAllOffMs:0.00} ms (limit {LimitMs} ms).");
        }
    }
}
