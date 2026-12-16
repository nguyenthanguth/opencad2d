using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The time FIND takes over a plan of many INSERTs of a few blocks (pfd1): a block is read once, not once for each INSERT of
    /// it, so a plan of 10 000 INSERTs of 6 blocks with a dimension in each takes as long as one of 6, and Replace All in a
    /// table of 200 cells draws the table once, not 200 times.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class FindBlocksOnceTimingTests
    {
        private readonly ITestOutputHelper _output;

        public FindBlocksOnceTimingTests(ITestOutputHelper output) => _output = output;

        /// <summary>
        /// A plan of 10 000 INSERTs of 6 blocks, each block holding 2 texts, an MTEXT and 2 dimensions (one reading its measure),
        /// the model holding a text of its own; the texts of the blocks say "M20".
        /// </summary>
        private static CadDocument ManyInserts(int count)
        {
            DxfDatabase database = EditingDrawings.BlankWithMLeaderStyle().Database;
            var blocks = new List<DxfBlockTableRecord>();

            for (int b = 0; b < 6; b++)
            {
                var block = new DxfBlockTableRecord { Name = "PART" + b };
                database.BlockTable.Add(block);
                block.AppendEntity(new DxfDBText { TextString = "Part " + b + " M20", Height = 2.5 });
                block.AppendEntity(new DxfDBText { TextString = "Mark " + b, Height = 2.5 });
                block.AppendEntity(new DxfMText { Contents = "{\\fArial|b1;Plate " + b + "}", TextHeight = 2.5 });

                foreach (string words in new[] { "<> TYP", string.Empty })
                {
                    block.AppendEntity(
                        new DxfAlignedDimension(
                            new GeoPoint3(0, 0, 0),
                            new GeoPoint3(100 + b, 0, 0),
                            new GeoPoint3(50, 5, 0),
                            words,
                            null
                        )
                        {
                            DimBlock = AnonymousBlock(database),
                        }
                    );
                }

                blocks.Add(block);
            }

            for (int i = 0; i < count; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(200.0 * (i % 100), 100.0 * (i / 100), 0), blocks[i % 6])
                );
            }

            database.ModelSpace.AppendEntity(new DxfDBText { TextString = "Top M20", Height = 2.5 });
            return CadDocument.From(database, "many-inserts.dxf");
        }

        private static DxfBlockTableRecord AnonymousBlock(DxfDatabase database)
        {
            var block = new DxfBlockTableRecord { Name = "*D" };
            database.BlockTable.Add(block);
            return block;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void Find_OverTenThousandInsertsOfSixBlocks_ReadsEachBlockOnce()
        {
            var options = new CadFindOptions();
            int none = -1;
            int some = -1;

            TimeSpan time = SpeedGuard.AssertWithin(
                LimitFind,
                () => ManyInserts(10000),
                document =>
                {
                    none = CadFind.Find(document, "ZZQX", options, CadFindScope.EntireDrawing).Count;
                    some = CadFind.Find(document, "M20", options, CadFindScope.EntireDrawing).Count;
                }
            );
            _output.WriteLine($"Find twice over 10 000 INSERTs of 6 blocks: {time.TotalMilliseconds:0} ms");

            Assert.Equal(0, none);
            Assert.Equal(10001, some);
        }

        /// <summary>A table of 20 rows by 10 columns, 200 cells each with "M20" and its place in the words, the 9 cells after the first of row 0 merged into it as the title of a table is.</summary>
        private static CadDocument TwoHundredCells(out string handle)
        {
            var database = new DxfDatabase("AC1027");
            var table = new DxfTable(new GeoPoint3(0, 0, 0), 20, 10, 8, 40);
            database.ModelSpace.AppendEntity(table);
            handle = table.Handle;

            for (int row = 0; row < 20; row++)
            {
                for (int column = 0; column < 10; column++)
                {
                    table.SetTextString(row, column, "Bolt M20 r" + row + " c" + column);
                }
            }

            return CadDocument.From(database, "table.dxf");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void ReplaceAll_InATableOfTwoHundredCells_DrawsTheTableOnce()
        {
            var options = new CadFindOptions();
            string handle = null;
            IReadOnlyList<CadFindResult> found = null;

            // The first draw of a table reads the machine's fonts once; it is not what is timed.
            CadDocument first = TwoHundredCells(out _);
            CadFind.ReplaceAll(
                first,
                CadFind.Find(first, "M20", options, CadFindScope.EntireDrawing),
                "M20",
                "M24",
                options
            );

            TimeSpan time = SpeedGuard.AssertWithin(
                LimitTable,
                () =>
                {
                    CadDocument document = TwoHundredCells(out handle);
                    found = CadFind.Find(document, "M20", options, CadFindScope.EntireDrawing);
                    return document;
                },
                document =>
                {
                    Assert.True(CadFind.ReplaceAll(document, found, "M20", "M24", options).Succeeded);
                    Assert.Equal("Bolt M24 r19 c9", ((DxfTable)document.FindEntity(handle)).TextString(19, 9));
                }
            );
            _output.WriteLine($"Replace All in a table of 200 cells: {time.TotalMilliseconds:0} ms");

            Assert.Equal(191, found.Count);
        }

        private const double LimitFind = 0.2;
        private const double LimitTable = 0.6;
    }
}
