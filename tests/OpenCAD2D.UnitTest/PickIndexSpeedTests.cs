using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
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

        [Fact]
        [Trait("Category", "Timing")]
        public void FirstPickHittingTwoOverlappingTwoHundredThousandItemEntities_StaysFastAndMatchesSortentsOrder()
        {
            const int ItemsPerEntity = 200000;
            DisplayList2 list = TwoLargeOverlappingEntities(ItemsPerEntity, "10A0F1", "10A0F2");
            DisplayList2 withoutRuns = CopyWithoutRuns(list);
            IReadOnlyList<string> hitsOn = null;
            IReadOnlyList<string> hitsOff = null;

            // Warm JIT on a tiny list so only the cold first pick on the 400 000-item index is measured.
            PickIndex warm = new PickIndex(TwoLargeOverlappingEntities(4, "10A0F1", "10A0F2"));
            warm.ByDrawOrder = true;
            warm.Pick(5.0, 0.0, 1.0);
            warm.ByDrawOrder = false;
            warm.Pick(5.0, 0.0, 1.0);

            TimeSpan elapsedOn = SpeedGuard.AssertWithin(
                0.008,
                () => new PickIndex(list) { ByDrawOrder = true },
                index => hitsOn = index.Pick(5.0, 0.0, 1.0)
            );
            TimeSpan elapsedOff = SpeedGuard.AssertWithin(
                0.008,
                () => new PickIndex(list) { ByDrawOrder = false },
                index => hitsOff = index.Pick(5.0, 0.0, 1.0)
            );

            // Reference order from the ByHandle() fallback path on the same items (without runs).
            IReadOnlyList<string> expectedOn = new PickIndex(withoutRuns) { ByDrawOrder = true }.Pick(5.0, 0.0, 1.0);
            IReadOnlyList<string> expectedOff = new PickIndex(withoutRuns) { ByDrawOrder = false }.Pick(5.0, 0.0, 1.0);

            _output.WriteLine(
                "400k items (2 x 200k): first pick SORTENTS on = "
                    + elapsedOn.TotalMilliseconds.ToString("0.00", CultureInfo.InvariantCulture)
                    + " ms, off = "
                    + elapsedOff.TotalMilliseconds.ToString("0.00", CultureInfo.InvariantCulture)
                    + " ms"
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
    }
}
