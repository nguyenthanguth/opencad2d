using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    [Collection(ViewerSpeedCollection.Name)]
    public class XClipCullingSpeedTests
    {
        private const int Runs = 3;
        private const int MostRuns = 8;
        private const double MaxRatio = 0.60;
        private const int Inserts = 10;
        private const int ItemsPerStrip = 576;
        private const int ItemsPerUnclippedInsert = ItemsPerStrip * 10;

        private readonly ITestOutputHelper _output;

        public XClipCullingSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        /// <summary>
        /// Ten INSERTs of a 10-strip block holding nested sub-blocks, lines, circles, arcs, texts and patterned hatches,
        /// each clipped to one tenth of the block. Checks deterministically that every clipped INSERT keeps only its visible
        /// tenth (576 vs 5 760 items per INSERT, 5 760 vs 57 600 overall), and guards pre-draw culling speed through
        /// <see cref="SpeedGuard.AssertWithin{T}(double, Func{T}, Action{T}, int)"/> against 60% of the
        /// unclipped build time (culling on is ~0.14 idle / ~0.40 loaded; pre-draw culling off is ~0.86).
        /// </summary>
        [Fact]
        [Trait("Category", "Timing")]
        public void TenInsertsClippedToOneTenth_BuildFarFasterThanUnculledUnclippedInserts()
        {
            CadDocument unclipped = TenInserts(clipped: false, out List<string> unclippedHandles);
            CadDocument clipped = TenInserts(clipped: true, out List<string> clippedHandles);

            // Warm up JIT and lazy caches on both documents.
            DisplayList2 fullList = unclipped.GetDisplay(unclipped.ModelSpace);
            DisplayList2 cutList = clipped.GetDisplay(clipped.ModelSpace);

            // Deterministic culling assertions that machine load cannot change.
            Assert.Equal(Inserts * ItemsPerUnclippedInsert, fullList.Count);
            Assert.Equal(Inserts * ItemsPerStrip, cutList.Count);
            Assert.Equal(fullList.Count, cutList.Count * 10);

            Dictionary<string, int> fullByInsert = fullList
                .Items.GroupBy(i => i.Handle, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> cutByInsert = cutList
                .Items.GroupBy(i => i.Handle, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

            Assert.Equal(Inserts, fullByInsert.Count);
            Assert.Equal(Inserts, cutByInsert.Count);
            Assert.All(unclippedHandles, h => Assert.Equal(ItemsPerUnclippedInsert, fullByInsert[h]));
            Assert.All(clippedHandles, h => Assert.Equal(ItemsPerStrip, cutByInsert[h]));
            Assert.All(cutList.Items, item => Assert.NotNull(item.BlockClip));

            double bestFull = double.MaxValue;
            var fullTimes = new List<double>(Runs);

            for (int run = 0; run < Runs; run++)
            {
                unclipped.Regen();
                double f = Time(() => unclipped.GetDisplay(unclipped.ModelSpace));
                fullTimes.Add(f);
                bestFull = Math.Min(bestFull, f);
            }

            TimeSpan bestCut = SpeedGuard.AssertWithin(
                (bestFull * MaxRatio) / 1000.0,
                () =>
                {
                    clipped.Regen();
                    return clipped;
                },
                doc => doc.GetDisplay(doc.ModelSpace),
                attempts: MostRuns
            );

            _output.WriteLine(
                $"unclipped best {bestFull:0.0} ms ({SpeedGuard.Describe(fullTimes)}), "
                    + $"clipped best {bestCut.TotalMilliseconds:0.0} ms, "
                    + $"ratio {bestCut.TotalMilliseconds / bestFull:0.00} (limit {MaxRatio:0.00}), "
                    + $"items {cutList.Count}/{fullList.Count}"
            );
        }

        private static CadDocument TenInserts(bool clipped, out List<string> insertHandles)
        {
            var database = new DxfDatabase("AC1027");
            database.XclipFrame = 0;
            insertHandles = new List<string>(Inserts);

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

            for (int n = 0; n < Inserts; n++)
            {
                double ox = n * 1200.0;
                var insert = new DxfBlockReference(new GeoPoint3(ox, 0, 0), sheet);
                database.ModelSpace.AppendEntity(insert);
                insertHandles.Add(insert.Handle);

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
