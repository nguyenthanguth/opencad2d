using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Picking where two or more large entities overlap: <see cref="PickIndex.Pick"/> orders hits by their first or last item
    /// place from the list's runs when whole, without building <c>ByHandle</c> over every item, keeping the exact order of
    /// handles with SORTENTS on and off.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class PickIndexSpeedTests
    {
        private const int Runs = 3;
        private const int MostRuns = 7;

        private readonly ITestOutputHelper _output;

        public PickIndexSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        /// <summary>
        /// Builds a display list with two overlapping XREF-like entities of <paramref name="itemsPerEntity"/> items each,
        /// spread across a grid so only one item from each entity meets (5, 0), closed as whole runs.
        /// </summary>
        private static DisplayList2 TwoLargeOverlappingEntities(
            int itemsPerEntity,
            string firstHandle,
            string secondHandle
        )
        {
            var list = new DisplayList2();
            var style = new DisplayStyle(0xFFFFFF, 0.0, null);
            const int Columns = 450;

            int firstStart = list.Count;

            for (int i = 0; i < itemsPerEntity; i++)
            {
                double x = (i % Columns) * 20.0;
                double y = (i / Columns) * 20.0;
                list.Add(new DisplayPolyline2(new[] { x, y, x + 10.0, y }, false, style, firstHandle, "0"));
            }

            list.AddRun(firstHandle, firstStart, 0, null);

            int secondStart = list.Count;

            for (int i = 0; i < itemsPerEntity; i++)
            {
                double x = (i % Columns) * 20.0 + 5.0;
                double y = (i / Columns) * 20.0 - 5.0;
                list.Add(new DisplayPolyline2(new[] { x, y, x, y + 10.0 }, false, style, secondHandle, "0"));
            }

            list.AddRun(secondHandle, secondStart, 0, null);
            return list;
        }

        /// <summary>Copies the items of a display list without its runs, forcing the <c>ByHandle</c> fallback path.</summary>
        private static DisplayList2 CopyWithoutRuns(DisplayList2 source)
        {
            var copy = new DisplayList2();

            for (int i = 0; i < source.Count; i++)
            {
                copy.Add(source.Items[i]);
            }

            return copy;
        }

        /// <summary>Times one cold first pick after a full collection, matching <c>SpeedGuard</c>'s pattern.</summary>
        private static double TimeColdFirstPick(DisplayList2 list, bool byDrawOrder, out IReadOnlyList<string> hits)
        {
            var index = new PickIndex(list) { ByDrawOrder = byDrawOrder };
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            var watch = Stopwatch.StartNew();
            hits = index.Pick(5.0, 0.0, 1.0);
            watch.Stop();
            return watch.Elapsed.TotalMilliseconds;
        }

        private static string FormatMs(IEnumerable<double> values) =>
            string.Join(", ", values.Select(t => t.ToString("0.00", CultureInfo.InvariantCulture) + " ms"));

        private void AssertFirstPickFasterThanFallback(
            DisplayList2 list,
            DisplayList2 withoutRuns,
            bool byDrawOrder,
            out IReadOnlyList<string> hits,
            out IReadOnlyList<string> expected
        )
        {
            double runsBest = double.MaxValue;
            double fallbackBest = double.MaxValue;
            var runsTimes = new List<double>();
            var fallbackTimes = new List<double>();
            hits = null;
            expected = null;

            for (int i = 0; i < MostRuns && (i < Runs || runsBest >= fallbackBest * 0.5 || runsBest >= 50.0); i++)
            {
                double runsMs = TimeColdFirstPick(list, byDrawOrder, out hits);
                runsTimes.Add(runsMs);
                runsBest = Math.Min(runsBest, runsMs);

                double fallbackMs = TimeColdFirstPick(withoutRuns, byDrawOrder, out expected);
                fallbackTimes.Add(fallbackMs);
                fallbackBest = Math.Min(fallbackBest, fallbackMs);
            }

            string label = byDrawOrder ? "SORTENTS on" : "SORTENTS off";
            string detail =
                label
                + ": runs best "
                + runsBest.ToString("0.00", CultureInfo.InvariantCulture)
                + " ms ("
                + FormatMs(runsTimes)
                + "), fallback best "
                + fallbackBest.ToString("0.00", CultureInfo.InvariantCulture)
                + " ms ("
                + FormatMs(fallbackTimes)
                + ")";
            _output.WriteLine(detail);

            Assert.True(runsBest < 50.0, "Cold first pick exceeded 50 ms hang bound — " + detail);
            Assert.True(runsBest < fallbackBest * 0.5, "Runs path was not under half of fallback — " + detail);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void FirstPickHittingTwoOverlappingTwoHundredThousandItemEntities_StaysFastAndMatchesSortentsOrder()
        {
            const int ItemsPerEntity = 200000;
            DisplayList2 list = TwoLargeOverlappingEntities(ItemsPerEntity, "10A0F1", "10A0F2");
            DisplayList2 withoutRuns = CopyWithoutRuns(list);

            // Warm JIT on both the runs path and the fallback path on a tiny list before timing the 400 000-item index.
            DisplayList2 tiny = TwoLargeOverlappingEntities(4, "10A0F1", "10A0F2");
            DisplayList2 tinyNoRuns = CopyWithoutRuns(tiny);

            foreach (DisplayList2 sample in new[] { tiny, tinyNoRuns })
            {
                var warm = new PickIndex(sample) { ByDrawOrder = true };
                warm.Pick(5.0, 0.0, 1.0);
                warm.ByDrawOrder = false;
                warm.Pick(5.0, 0.0, 1.0);
            }

            AssertFirstPickFasterThanFallback(
                list,
                withoutRuns,
                true,
                out IReadOnlyList<string> hitsOn,
                out IReadOnlyList<string> expectedOn
            );
            AssertFirstPickFasterThanFallback(
                list,
                withoutRuns,
                false,
                out IReadOnlyList<string> hitsOff,
                out IReadOnlyList<string> expectedOff
            );

            Assert.Equal(expectedOn, hitsOn);
            Assert.Equal(expectedOff, hitsOff);
            Assert.Equal(new[] { "10A0F2", "10A0F1" }, hitsOn);
            Assert.Equal(new[] { "10A0F1", "10A0F2" }, hitsOff);
        }

        [Fact]
        public void PickOrder_WithRuns_MatchesByHandleFallbackForSortentsOnAndOff()
        {
            // Document with two overlapping block references (XREF-like multi-item runs) and SORTENTS on/off + DRAWORDER.
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "PAIR" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(20, 0, 0)));
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(20, 10, 0)));

            var first = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            var second = new DxfBlockReference(new GeoPoint3(5, 0, 0), block);
            db.ModelSpace.AppendEntity(first);
            db.ModelSpace.AppendEntity(second);

            CadDocument document = CadDocument.From(db, "overlap-xrefs.dxf");
            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            PickIndex reference = new PickIndex(CopyWithoutRuns(list));

            document.Database.SortEnts = 127;
            reference.ByDrawOrder = true;
            Assert.Equal(
                reference.Pick(10.0, 0.0, 1.0),
                document.GetPickIndex(document.ModelSpace).Pick(10.0, 0.0, 1.0)
            );
            Assert.Equal(
                new[] { second.Handle, first.Handle },
                document.GetPickIndex(document.ModelSpace).Pick(10.0, 0.0, 1.0)
            );

            document.Database.SortEnts = 126;
            reference.ByDrawOrder = false;
            Assert.Equal(
                reference.Pick(10.0, 0.0, 1.0),
                document.GetPickIndex(document.ModelSpace).Pick(10.0, 0.0, 1.0)
            );
            Assert.Equal(
                new[] { first.Handle, second.Handle },
                document.GetPickIndex(document.ModelSpace).Pick(10.0, 0.0, 1.0)
            );
        }

        [Fact]
        public void PickOrder_ChainedDuplicateRunsEmptyRunsAndCaseVariants_MatchByHandleFallback()
        {
            // Chained runs for the same handle (e.g. a damaged file): A1 at [0], B2 at [1], empty B2 run, C3 at [2], b2 at [3..4].
            // First places: A1=0, B2=1, C3=2 => SORTENTS off gives A1, B2, C3.
            // Last places:  B2=4, C3=2, A1=0 => SORTENTS on  gives B2, C3, A1.
            var list = new DisplayList2();
            var style = new DisplayStyle(0xFFFFFF, 0.0, null);

            int s0 = list.Count;
            list.Add(new DisplayPolyline2(new[] { -10.0, 0.0, 10.0, 0.0 }, false, style, "A1", "0"));
            list.AddRun("A1", s0, 0, null);

            int s1 = list.Count;
            list.Add(new DisplayPolyline2(new[] { 0.0, -10.0, 0.0, 10.0 }, false, style, "B2", "0"));
            list.AddRun("B2", s1, 0, null);

            // Empty run for B2 and empty run with no handle: must be ignored.
            list.AddRun("B2", list.Count, 0, null);
            list.AddRun(null, list.Count, 0, null);

            int s2 = list.Count;
            list.Add(new DisplayPolyline2(new[] { -10.0, -10.0, 10.0, 10.0 }, false, style, "C3", "0"));
            list.AddRun("C3", s2, 0, null);

            int s3 = list.Count;
            list.Add(new DisplayPolyline2(new[] { -10.0, 10.0, 10.0, -10.0 }, false, style, "b2", "0"));
            list.Add(new DisplayPolyline2(new[] { -5.0, 5.0, 5.0, -5.0 }, false, style, "b2", "0"));
            list.AddRun("b2", s3, 0, null);

            // Empty trailing run for A1: must NOT advance Last("A1").
            list.AddRun("A1", list.Count, 0, null);

            var withRuns = new PickIndex(list);
            var fallback = new PickIndex(CopyWithoutRuns(list));

            withRuns.ByDrawOrder = true;
            fallback.ByDrawOrder = true;
            IReadOnlyList<string> expectedOn = fallback.Pick(0.0, 0.0, 1.0);
            IReadOnlyList<string> actualOn = withRuns.Pick(0.0, 0.0, 1.0);
            Assert.Equal(expectedOn, actualOn);
            Assert.Equal(new[] { "B2", "C3", "A1" }, actualOn, StringComparer.OrdinalIgnoreCase);

            withRuns.ByDrawOrder = false;
            fallback.ByDrawOrder = false;
            IReadOnlyList<string> expectedOff = fallback.Pick(0.0, 0.0, 1.0);
            IReadOnlyList<string> actualOff = withRuns.Pick(0.0, 0.0, 1.0);
            Assert.Equal(expectedOff, actualOff);
            Assert.Equal(new[] { "A1", "B2", "C3" }, actualOff, StringComparer.OrdinalIgnoreCase);
        }

        [Fact]
        public void PickOrder_NonWholeRuns_FallsBackToByHandle()
        {
            // A list with a trailing item outside any run (IsWhole == false) must fall back to ByHandle cleanly.
            var list = new DisplayList2();
            var style = new DisplayStyle(0xFFFFFF, 0.0, null);

            int s0 = list.Count;
            list.Add(new DisplayPolyline2(new[] { -10.0, 0.0, 10.0, 0.0 }, false, style, "A1", "0"));
            list.AddRun("A1", s0, 0, null);

            // Uncovered item (no AddRun).
            list.Add(new DisplayPolyline2(new[] { 0.0, -10.0, 0.0, 10.0 }, false, style, "B2", "0"));

            var index = new PickIndex(list) { ByDrawOrder = true };
            Assert.Equal(new[] { "B2", "A1" }, index.Pick(0.0, 0.0, 1.0));

            index.ByDrawOrder = false;
            Assert.Equal(new[] { "A1", "B2" }, index.Pick(0.0, 0.0, 1.0));
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void MovingOneObjectFiftyTimesAmongAHundredThousandItems_UpdatesPickIndexInPlaceAndAnswersPickFast()
        {
            const int ItemCount = 100000;
            const int Moves = 50;
            const int Columns = 400;

            var db = new DxfDatabase("AC1027");
            string movedHandle = null;

            for (int i = 0; i < ItemCount; i++)
            {
                double x = (i % Columns) * 20.0;
                double y = (i / Columns) * 20.0;
                var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 10.0, y, 0));
                db.ModelSpace.AppendEntity(line);

                if (i == ItemCount / 2)
                {
                    movedHandle = line.Handle;
                }
            }

            CadDocument doc = CadDocument.From(db, "move-50-100k.dxf");
            DisplayList2 initialList = doc.GetDisplay(doc.ModelSpace);
            PickIndex initialIndex = doc.GetPickIndex(doc.ModelSpace);
            Assert.Equal(ItemCount, initialList.Count);

            // Warm JIT on one move before timing the 50 moves.
            double baseX = ((ItemCount / 2) % Columns) * 20.0;
            double baseY = ((ItemCount / 2) / Columns) * 20.0;
            double currentX = baseX;
            double currentY = baseY;

            Assert.True(
                doc.ApplyEdit("MOVE", new[] { new CadEditRecord(CadEditRecordKind.Transformed, movedHandle) }, s =>
                    s.Document.FindEntity(movedHandle)
                        .TransformBy(GeoTransform3.Translation(new GeoVector3(1.0, 0.0, 0.0)))
                ).Succeeded
            );
            currentX += 1.0;
            PickIndex warmed = doc.GetPickIndex(doc.ModelSpace);
            Assert.Same(initialIndex, warmed);
            Assert.Contains(movedHandle, warmed.Pick(currentX + 5.0, currentY, 1.0));

            // Measure fresh rebuild baseline once for comparison.
            var rebuildWatch = Stopwatch.StartNew();

            for (int r = 0; r < 5; r++)
            {
                var fresh = new PickIndex(initialList);
                fresh.Pick(currentX + 5.0, currentY, 1.0);
            }

            rebuildWatch.Stop();
            double freshRebuildPerMoveMs = rebuildWatch.Elapsed.TotalMilliseconds / 5.0;

            double editToPickTotalMs = 0.0;
            int inPlaceUpdates = 0;

            for (int step = 0; step < Moves; step++)
            {
                double dx = step % 2 == 0 ? 3.0 : -3.0;
                double dy = step % 2 == 0 ? 2.0 : -2.0;
                currentX += dx;
                currentY += dy;

                Assert.True(
                    doc.ApplyEdit("MOVE", new[] { new CadEditRecord(CadEditRecordKind.Transformed, movedHandle) }, s =>
                        s.Document.FindEntity(movedHandle)
                            .TransformBy(GeoTransform3.Translation(new GeoVector3(dx, dy, 0)))
                    ).Succeeded
                );

                // Time from right after the edit to the next pick answered (includes GetDisplay + in-place PickIndex update + Pick).
                var totalWatch = Stopwatch.StartNew();
                PickIndex updated = doc.GetPickIndex(doc.ModelSpace);
                IReadOnlyList<string> hits = updated.Pick(currentX + 5.0, currentY, 1.0);
                totalWatch.Stop();

                editToPickTotalMs += totalWatch.Elapsed.TotalMilliseconds;

                if (ReferenceEquals(initialIndex, updated))
                {
                    inPlaceUpdates++;
                }

                Assert.Contains(movedHandle, hits);
            }

            double avgEditToPickMs = editToPickTotalMs / Moves;
            _output.WriteLine(
                "100k items x 50 moves: total edit-to-pick "
                    + editToPickTotalMs.ToString("0.00", CultureInfo.InvariantCulture)
                    + " ms (avg "
                    + avgEditToPickMs.ToString("0.00", CultureInfo.InvariantCulture)
                    + " ms/move), fresh PickIndex+Pick avg "
                    + freshRebuildPerMoveMs.ToString("0.00", CultureInfo.InvariantCulture)
                    + " ms, in-place "
                    + inPlaceUpdates
                    + "/"
                    + Moves
            );

            Assert.Equal(Moves, inPlaceUpdates);
            Assert.True(
                avgEditToPickMs < 100.0,
                "Edit-to-pick avg ("
                    + avgEditToPickMs.ToString("0.00", CultureInfo.InvariantCulture)
                    + " ms) exceeded 100 ms hang bound."
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void MovingTwoAdjacentLinesAndOneFarLineAmongAHundredThousand_UpdatesInPlaceAndIsNotSlowerThanFreshRebuild()
        {
            const int ItemCount = 100000;
            const int Columns = 400;
            const int Moves = 20;

            var db = new DxfDatabase("AC1027");
            var handles = new List<string>(ItemCount);

            for (int i = 0; i < ItemCount; i++)
            {
                double x = (i % Columns) * 20.0;
                double y = (i / Columns) * 20.0;
                var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 10.0, y, 0));
                db.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            CadDocument doc = CadDocument.From(db, "speed-100k-far.dxf");
            string[] chosen = { handles[10], handles[11], handles[ItemCount - 10] };
            CadEditRecord[] records = chosen.Select(h => new CadEditRecord(CadEditRecordKind.Transformed, h)).ToArray();

            // Measure fresh-rebuild baseline (GetDisplay + new PickIndex + Pick) before the document caches a PickIndex.
            doc.GetDisplay(doc.ModelSpace);
            var baselineTimes = new List<double>(7);

            for (int r = 0; r < 7; r++)
            {
                double dx = r % 2 == 0 ? 3.0 : -3.0;
                Assert.True(doc.ApplyEdit("MOVE", records, s =>
                    {
                        foreach (string h in chosen)
                        {
                            s.Document.FindEntity(h)
                                .TransformBy(GeoTransform3.Translation(new GeoVector3(dx, 0.0, 0.0)));
                        }
                    }).Succeeded);

                var sw = Stopwatch.StartNew();
                DisplayList2 list = doc.GetDisplay(doc.ModelSpace);
                var fresh = new PickIndex(list);
                fresh.Pick(100.0, 0.0, 1.0);
                sw.Stop();

                if (r > 0)
                {
                    baselineTimes.Add(sw.Elapsed.TotalMilliseconds);
                }
            }

            // Now build and warm the in-place PickIndex once, then measure 20 moves of {hs[10], hs[11], hs[N-10]}.
            PickIndex first = doc.GetPickIndex(doc.ModelSpace);
            Assert.True(doc.ApplyEdit("MOVE", records, s =>
                {
                    foreach (string h in chosen)
                    {
                        s.Document.FindEntity(h).TransformBy(GeoTransform3.Translation(new GeoVector3(1.0, 0.0, 0.0)));
                    }
                }).Succeeded);
            PickIndex warmed = doc.GetPickIndex(doc.ModelSpace);
            Assert.Same(first, warmed);

            var inPlaceTimes = new List<double>(Moves);
            int inPlaceCount = 0;

            for (int step = 0; step < Moves; step++)
            {
                double dx = step % 2 == 0 ? 3.0 : -3.0;
                Assert.True(doc.ApplyEdit("MOVE", records, s =>
                    {
                        foreach (string h in chosen)
                        {
                            s.Document.FindEntity(h)
                                .TransformBy(GeoTransform3.Translation(new GeoVector3(dx, 0.0, 0.0)));
                        }
                    }).Succeeded);

                var sw = Stopwatch.StartNew();
                PickIndex updated = doc.GetPickIndex(doc.ModelSpace);
                updated.Pick(100.0, 0.0, 1.0);
                sw.Stop();

                inPlaceTimes.Add(sw.Elapsed.TotalMilliseconds);

                if (ReferenceEquals(updated, first))
                {
                    inPlaceCount++;
                }
            }

            baselineTimes.Sort();
            inPlaceTimes.Sort();
            double freshMedianMs = baselineTimes[baselineTimes.Count / 2];
            double inPlaceMedianMs = inPlaceTimes[inPlaceTimes.Count / 2];

            _output.WriteLine(
                "100k far move {10,11,99990} x 20: in-place median "
                    + inPlaceMedianMs.ToString("0.00", CultureInfo.InvariantCulture)
                    + " ms vs fresh rebuild median "
                    + freshMedianMs.ToString("0.00", CultureInfo.InvariantCulture)
                    + " ms, in-place "
                    + inPlaceCount
                    + "/"
                    + Moves
            );

            Assert.Equal(Moves, inPlaceCount);
            Assert.True(
                inPlaceMedianMs <= freshMedianMs,
                "In-place edit-to-pick median ("
                    + inPlaceMedianMs.ToString("0.00", CultureInfo.InvariantCulture)
                    + " ms) was slower than fresh rebuild median ("
                    + freshMedianMs.ToString("0.00", CultureInfo.InvariantCulture)
                    + " ms)."
            );
        }
    }
}
