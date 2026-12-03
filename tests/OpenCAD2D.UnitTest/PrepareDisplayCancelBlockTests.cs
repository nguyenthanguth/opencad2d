using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.TestDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Cancellation of <see cref="CadDocument.PrepareDisplay"/> while drawing a block (including nested blocks) or at the
    /// final progress report must throw <see cref="OperationCanceledException"/> without storing a partial display list,
    /// and a subsequent <see cref="CadDocument.GetDisplay"/> must produce the complete list item for item.
    /// </summary>
    public class PrepareDisplayCancelBlockTests
    {
        private static string Handle(int index) => (0x100 + index).ToString("X", CultureInfo.InvariantCulture);

        private static DxfDatabase LinesBeforeBlock(int plainLines, int blockLines, bool nested)
        {
            string[] blockEntities = Enumerable.Range(0, blockLines).Select(i => Line(0.0, i, 10.0, i)).ToArray();
            string blocks = nested
                ? Block("INNER", blockEntities) + Block("OUTER", Insert("INNER", 0.0, 0.0))
                : Block("BIG", blockEntities);

            var entities = new string[plainLines + 1];

            for (int i = 0; i < plainLines; i++)
            {
                entities[i] = Line(0.0, i, 5.0, i, handle: Handle(i));
            }

            entities[plainLines] = Insert(nested ? "OUTER" : "BIG", 100.0, 0.0, handle: Handle(plainLines));
            return Drawing(string.Empty, blocks, entities);
        }

        [Fact]
        public void PrepareDisplayCancelledAt4096BeforeLargeBlockInsert_DoesNotKeepPartialDisplayList()
        {
            const int plainLines = 4096;
            const int blockLines = 5000;
            CadDocument document = CadDocument.From(LinesBeforeBlock(plainLines, blockLines, nested: false), "r5.dxf");
            CadDocument plain = CadDocument.From(LinesBeforeBlock(plainLines, blockLines, nested: false), "plain.dxf");

            using (var stop = new CancellationTokenSource())
            {
                Assert.Throws<OperationCanceledException>(() =>
                    document.PrepareDisplay(document.ModelSpace, new SyncProgress(_ => stop.Cancel()), stop.Token)
                );
            }

            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            Assert.Equal(plainLines + blockLines, list.Count);
            Assert.Equal(
                DisplayPatchTests.Describe(plain.GetDisplay(plain.ModelSpace)),
                DisplayPatchTests.Describe(list)
            );
        }

        [Fact]
        public void PrepareDisplayCancelledAt4096BeforeNestedLargeBlockInsert_DoesNotKeepPartialDisplayList()
        {
            const int plainLines = 4096;
            const int blockLines = 5000;
            CadDocument document = CadDocument.From(
                LinesBeforeBlock(plainLines, blockLines, nested: true),
                "r5-nested.dxf"
            );
            CadDocument plain = CadDocument.From(
                LinesBeforeBlock(plainLines, blockLines, nested: true),
                "plain-nested.dxf"
            );

            using (var stop = new CancellationTokenSource())
            {
                Assert.Throws<OperationCanceledException>(() =>
                    document.PrepareDisplay(document.ModelSpace, new SyncProgress(_ => stop.Cancel()), stop.Token)
                );
            }

            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            Assert.Equal(plainLines + blockLines, list.Count);
            Assert.Equal(
                DisplayPatchTests.Describe(plain.GetDisplay(plain.ModelSpace)),
                DisplayPatchTests.Describe(list)
            );
        }

        [Fact]
        public void PrepareDisplayCancelledAt4096Of4097PlainLines_DoesNotCacheTheList()
        {
            const int plainLines = 4097;
            string[] entities = Enumerable
                .Range(0, plainLines)
                .Select(i => Line(0.0, i, 5.0, i, handle: Handle(i)))
                .ToArray();
            CadDocument document = CadDocument.From(Drawing(string.Empty, string.Empty, entities), "r5-plain.dxf");

            using (var stop = new CancellationTokenSource())
            {
                Assert.Throws<OperationCanceledException>(() =>
                    document.PrepareDisplay(document.ModelSpace, new SyncProgress(_ => stop.Cancel()), stop.Token)
                );
            }

            // If the cancelled call kept the list, a second PrepareDisplay would hit the cache and report no progress.
            var shares = new List<double>();
            document.PrepareDisplay(document.ModelSpace, new SyncProgress(shares.Add), CancellationToken.None);

            Assert.Single(shares);
            Assert.Equal(plainLines, document.GetDisplay(document.ModelSpace).Count);
        }

        [Fact]
        public void PrepareDisplayWithoutCancellation_WithLargeBlockInsert_MatchesGetDisplayItemForItem()
        {
            const int plainLines = 4096;
            const int blockLines = 5000;
            CadDocument ahead = CadDocument.From(LinesBeforeBlock(plainLines, blockLines, nested: false), "ahead.dxf");
            CadDocument plain = CadDocument.From(LinesBeforeBlock(plainLines, blockLines, nested: false), "plain.dxf");

            using (var stop = new CancellationTokenSource())
            {
                ahead.PrepareDisplay(ahead.ModelSpace, null, stop.Token);
            }

            DisplayList2 list = ahead.GetDisplay(ahead.ModelSpace);
            Assert.Equal(plainLines + blockLines, list.Count);
            Assert.Equal(
                DisplayPatchTests.Describe(plain.GetDisplay(plain.ModelSpace)),
                DisplayPatchTests.Describe(list)
            );
        }

        private sealed class SyncProgress : IProgress<double>
        {
            private readonly Action<double> _report;

            public SyncProgress(Action<double> report)
            {
                _report = report;
            }

            public void Report(double value) => _report(value);
        }
    }
}
