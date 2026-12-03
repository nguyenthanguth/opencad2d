using System;
using System.Collections.Generic;
using System.Diagnostics;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    [Collection(ViewerSpeedCollection.Name)]
    public class XClipCullingSpeedTests
    {
        private const int Runs = 3;
        private const int MostRuns = 8;

        private readonly ITestOutputHelper _output;

        public XClipCullingSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        /// <summary>
        /// Ten INSERTs of a 10-strip block holding nested sub-blocks, lines, circles, arcs, texts and patterned hatches,
        /// each clipped to one tenth of the block. With pre-draw block and entity culling, building the display list skips
        /// the nine hidden tenths before drawing them and runs in well under a third of the unclipped build time.
        /// </summary>
        [Fact]
        [Trait("Category", "Timing")]
        public void TenInsertsClippedToOneTenth_BuildFarFasterThanUnculledUnclippedInserts()
        {
            CadDocument unclipped = TenInserts(clipped: false);
            CadDocument clipped = TenInserts(clipped: true);

            // Warm up JIT and lazy caches on both documents.
            DisplayList2 fullList = unclipped.GetDisplay(unclipped.ModelSpace);
            DisplayList2 cutList = clipped.GetDisplay(clipped.ModelSpace);

            Assert.True(
                cutList.Count * 5 < fullList.Count,
                $"Expected clipped item count ({cutList.Count}) to be well below unclipped ({fullList.Count})."
            );

            double bestFull = double.MaxValue;
            double bestCut = double.MaxValue;
            var fullTimes = new List<double>();
            var cutTimes = new List<double>();

            for (int run = 0; run < MostRuns && (run < Runs || bestCut >= bestFull * 0.35); run++)
            {
                unclipped.Regen();
                double f = Time(() => unclipped.GetDisplay(unclipped.ModelSpace));
                fullTimes.Add(f);
                bestFull = Math.Min(bestFull, f);

                clipped.Regen();
                double c = Time(() => clipped.GetDisplay(clipped.ModelSpace));
                cutTimes.Add(c);
                bestCut = Math.Min(bestCut, c);
            }

            _output.WriteLine(
                $"unclipped best {bestFull:0.0} ms ({string.Join(", ", fullTimes.ConvertAll(t => t.ToString("0.0")))}), "
                    + $"clipped best {bestCut:0.0} ms ({string.Join(", ", cutTimes.ConvertAll(t => t.ToString("0.0")))}), "
                    + $"ratio {bestCut / bestFull:0.00}, items {cutList.Count}/{fullList.Count}"
            );

            Assert.True(
                bestCut < bestFull * 0.35,
                $"Clipped 10-INSERT GetDisplay took {bestCut:0.0} ms vs unclipped {bestFull:0.0} ms "
                    + $"(ratio {bestCut / bestFull:0.00}, expected < 0.35)."
            );
        }

        private static CadDocument TenInserts(bool clipped)
        {
            var database = new DxfDatabase("AC1027");
            database.XclipFrame = 0;

            var detail = new DxfBlockTableRecord { Name = "DETAIL" };
            database.BlockTable.Add(detail);

            for (int i = 0; i < 40; i++)
            {
                double y = i * 2.0;
                detail.AppendEntity(new DxfLine(new GeoPoint3(0, y, 0), new GeoPoint3(18, y + 1, 0)));
                detail.AppendEntity(new DxfCircle(new GeoPoint3(9, y + 0.5, 0), new GeoVector3(0, 0, 1), 0.7));
            }

            var sheet = new DxfBlockTableRecord { Name = "SHEET" };
            database.BlockTable.Add(sheet);

            for (int strip = 0; strip < 10; strip++)
            {
                double x0 = strip * 100.0;

                // Four nested sub-block INSERTs per strip (320 entities/strip).
                for (int b = 0; b < 4; b++)
                {
                    sheet.AppendEntity(new DxfBlockReference(new GeoPoint3(x0 + 5 + b * 22, 10, 0), detail));
                }

                // Direct lines, arcs, texts and a patterned hatch per strip.
                for (int k = 0; k < 120; k++)
                {
                    double x = x0 + 5.0 + (k % 10) * 9.0;
                    double y = 100.0 + (k / 10) * 8.0;
                    sheet.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 7, y + 5, 0)));
                    sheet.AppendEntity(new DxfArc(new GeoPoint3(x + 3.5, y + 2.5, 0), 2.5, 0.0, Math.PI));
                }

                for (int t = 0; t < 15; t++)
                {
                    sheet.AppendEntity(
                        new DxfDBText
                        {
                            Position = new GeoPoint3(x0 + 10, 210 + t * 5, 0),
                            Height = 2.5,
                            TextString = "TAG-" + strip + "-" + t,
                        }
                    );
                }

                var hatch = new DxfHatch();
                hatch.SetHatchPattern(DxfHatchPatternType.UserDefined, "_USER");
                hatch.PatternAngle = 0.0;
                hatch.PatternSpace = 2.0;
                hatch.AppendLoop(
                    DxfHatchLoopTypes.External,
                    new[]
                    {
                        new GeoPoint2(x0 + 10, 300),
                        new GeoPoint2(x0 + 90, 300),
                        new GeoPoint2(x0 + 90, 360),
                        new GeoPoint2(x0 + 10, 360),
                    },
                    null
                );
                sheet.AppendEntity(hatch);
            }

            for (int n = 0; n < 10; n++)
            {
                double ox = n * 1200.0;
                var insert = new DxfBlockReference(new GeoPoint3(ox, 0, 0), sheet);
                database.ModelSpace.AppendEntity(insert);

                if (clipped)
                {
                    double stripX = ox + n * 100.0;
                    insert.ClipTo(
                        new[] { new GeoPoint2(stripX, 0), new GeoPoint2(stripX + 100.0, 400.0) },
                        GeoTransform3.Identity
                    );
                }
            }

            return CadDocument.From(database, clipped ? "ten-clipped.dxf" : "ten-unclipped.dxf");
        }

        private static double Time(Action action)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            var watch = Stopwatch.StartNew();
            action();
            watch.Stop();
            return watch.Elapsed.TotalMilliseconds;
        }
    }
}
