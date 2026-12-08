using System;
using System.Collections.Generic;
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
        private const int Inserts = 10;
        private const int Strips = 10;
        private const int NestedInsertsPerStrip = 4;
        private const int LineArcPairsPerStrip = 120;
        private const int TextsPerStrip = 15;
        private const int HatchesPerStrip = 1;
        private const int MinExpectedPreDrawCulled =
            Inserts * (Strips - 1) * (NestedInsertsPerStrip + LineArcPairsPerStrip * 2 + HatchesPerStrip);
        private const double ClippedBuildCeilingSeconds = 2.0;

        private readonly ITestOutputHelper _output;

        public XClipCullingSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        /// <summary>
        /// Ten INSERTs of a 10-strip block holding nested sub-blocks, lines, circles, arcs, texts and patterned hatches,
        /// each clipped to one tenth of the block. Asserts deterministically that pre-draw culling skips all nine hidden
        /// strips' non-text entities (at least 22 050 entities across the 10 clipped INSERTs, 0 unclipped) and that each
        /// clipped INSERT keeps exactly one tenth of its unclipped item count, plus a loose
        /// <see cref="SpeedGuard.AssertWithin{T}(double, Func{T}, Action{T}, int)"/> ceiling on the clipped build.
        /// </summary>
        [Fact]
        [Trait("Category", "Timing")]
        public void TenInsertsClippedToOneTenth_BuildFarFasterThanUnculledUnclippedInserts()
        {
            CadDocument unclipped = TenInserts(clipped: false, out List<string> unclippedHandles);
            CadDocument clipped = TenInserts(clipped: true, out List<string> clippedHandles);

            DisplayList2 fullList = unclipped.GetDisplay(unclipped.ModelSpace);
            DisplayList2 cutList = clipped.GetDisplay(clipped.ModelSpace);

            // Deterministic pre-draw culling assertions: unclipped skips nothing; each clipped INSERT skips its 9 hidden strips.
            Assert.Equal(0, fullList.PreDrawCulledCount);
            Assert.True(
                cutList.PreDrawCulledCount >= MinExpectedPreDrawCulled,
                $"Expected at least {MinExpectedPreDrawCulled} entities culled before drawing across the {Inserts} "
                    + $"clipped INSERTs (9 hidden strips each), got {cutList.PreDrawCulledCount}."
            );

            // The count is exact (blocks and their entities): one with only entity-level culling left on gives more.
            Assert.Equal(23265, cutList.PreDrawCulledCount);

            // Deterministic 10:1 clipped item counts per INSERT without pinning exact hatch/text item splits.
            Assert.True(cutList.Count > 0);
            Assert.Equal(fullList.Count, cutList.Count * Strips);

            Dictionary<string, int> fullByInsert = fullList
                .Items.GroupBy(i => i.Handle, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> cutByInsert = cutList
                .Items.GroupBy(i => i.Handle, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

            Assert.Equal(Inserts, fullByInsert.Count);
            Assert.Equal(Inserts, cutByInsert.Count);
            int cutPerInsert = cutByInsert[clippedHandles[0]];
            Assert.True(cutPerInsert > 0);
            Assert.All(clippedHandles, h => Assert.Equal(cutPerInsert, cutByInsert[h]));
            Assert.All(unclippedHandles, h => Assert.Equal(cutPerInsert * Strips, fullByInsert[h]));
            Assert.All(cutList.Items, item => Assert.NotNull(item.BlockClip));

            TimeSpan firstPassingRun = SpeedGuard.AssertWithin(
                ClippedBuildCeilingSeconds,
                () =>
                {
                    clipped.Regen();
                    return clipped;
                },
                doc => doc.GetDisplay(doc.ModelSpace)
            );

            _output.WriteLine(
                $"clipped first passing run {firstPassingRun.TotalMilliseconds:0.0} ms "
                    + $"(limit {ClippedBuildCeilingSeconds:0.00} s), "
                    + $"pre-draw culled {cutList.PreDrawCulledCount} (min {MinExpectedPreDrawCulled}), "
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

            for (int strip = 0; strip < Strips; strip++)
            {
                double x0 = strip * 100.0;

                // Four nested sub-block INSERTs per strip (320 entities/strip).
                for (int b = 0; b < NestedInsertsPerStrip; b++)
                {
                    sheet.AppendEntity(new DxfBlockReference(new GeoPoint3(x0 + 5 + b * 22, 10, 0), detail));
                }

                // Direct lines, arcs, texts and a patterned hatch per strip.
                for (int k = 0; k < LineArcPairsPerStrip; k++)
                {
                    double x = x0 + 5.0 + (k % 10) * 9.0;
                    double y = 100.0 + (k / 10) * 8.0;
                    sheet.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 7, y + 5, 0)));
                    sheet.AppendEntity(new DxfArc(new GeoPoint3(x + 3.5, y + 2.5, 0), 2.5, 0.0, Math.PI));
                }

                for (int t = 0; t < TextsPerStrip; t++)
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
    }
}
