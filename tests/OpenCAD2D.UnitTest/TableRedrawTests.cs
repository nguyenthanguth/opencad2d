using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A table drawn anew: rows grown to their words, and words measured once however often they stand.</summary>
    public class TableRedrawTests
    {
        internal static CadDocument Words(int rows, out DxfTable table)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "table.dxf");
            CadTableStyleEditor.EnsureStandard(document.Database);
            table = new DxfTable(new GeoPoint3(0, 0, 0), rows, 4, 10.0, 40.0);
            document.Database.ModelSpace.AppendEntity(table);

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < 4; c++)
                {
                    table.SetTextString(r, c, "HEA300 S355");
                }
            }

            return document;
        }

        // Words wrapped to two lines in 40 make every row higher than its 10: the rows are written at once, the same as one
        // by one, and each keeps its height.
        [Fact]
        public void RowsGrownTogether_EachStandsAtItsOwnHeight()
        {
            CadDocument document = Words(30, out DxfTable table);
            table.SetTextString(7, 2, "HEA300 S355 with end plates both sides");

            CadTableEditor.Redraw(table, document);

            double usual = table.RowHeight(5);
            Assert.True(usual > 10.0);
            Assert.True(table.RowHeight(7) > usual);
            Assert.All(Enumerable.Range(2, 28).Where(r => r != 7), r => Assert.Equal(usual, table.RowHeight(r)));
            Assert.Equal(Enumerable.Range(0, 30).Sum(r => table.RowHeight(r)), table.Height, 6);
        }

        [Fact]
        public void WordsThatStandInManyCells_AreLaidOutOnce_AndAChangedCellLaysOutItsOwnAlone()
        {
            CadDocument document = Words(50, out DxfTable table);
            int before = document.KeptLayoutCount;

            CadTableEditor.Redraw(table, document);
            int drawn = document.KeptLayoutCount;
            CadTableEditor.Redraw(table, document);

            // A title, a header and data: a layout or so of each height and width, not one of each of the 200 cells.
            Assert.InRange(drawn - before, 1, 6);
            Assert.Equal(drawn, document.KeptLayoutCount);
            Assert.True(CadTableEditor.SetText(document, table.Handle, 9, 1, "M16").Succeeded);
            Assert.Equal(drawn + 1, document.KeptLayoutCount);
        }

        // The same words measured once for each height and width they stand at, not once for all: the row of the words met
        // second, low and in a wide column, is as high as in a table that holds them alone. Met the other way round, a row
        // measured too low would be grown by the library, and nothing would show.
        [Theory]
        [InlineData(8.0, 40.0)]
        [InlineData(4.5, 18.0)]
        public void TheSameWordsAtAnotherHeightOrWidth_AreMeasuredForThemselves(double height, double width)
        {
            const string Long = "HEA300 S355 with end plates both sides";
            CadDocument both = Words(10, out DxfTable table);
            table.SetColumnWidth(1, width);
            table.SetTextString(3, 1, Long);
            table.SetTextHeight(3, 1, height);
            table.SetTextString(7, 2, Long);
            CadTableEditor.Redraw(table, both);

            CadDocument alone = Words(10, out DxfTable single);
            single.SetColumnWidth(1, width);
            single.SetTextString(7, 2, Long);
            CadTableEditor.Redraw(single, alone);

            Assert.True(table.RowHeight(3) > table.RowHeight(7));
            Assert.Equal(single.RowHeight(7), table.RowHeight(7), 9);
        }

        // The kept layouts are taken again only for the fonts and the style they were laid out in.
        [Fact]
        public void ATextStyleMadeWider_IsMeasuredAgain()
        {
            CadDocument document = Words(10, out DxfTable table);
            CadTableEditor.Redraw(table, document);
            double narrow = table.RowHeight(5);

            var standard = (DxfTextStyleTableRecord)document.Database.TextStyleTable["Standard"];
            standard.XScale = 4.0;
            CadTableEditor.Redraw(table, document);

            Assert.True(table.RowHeight(5) > narrow);
        }
    }

    /// <summary>A long table whose rows all grow is drawn in seconds.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class TableRedrawSpeedTests
    {
        // Each of 1,000 rows grown was a writing of the whole record: 7 s for this table of 4 columns, 36 s for one of 2,000 rows by 8.
        [Fact]
        [Trait("Category", "Timing")]
        public void AThousandRowsGrownToTheirWords_AreDrawnInSeconds()
        {
            SpeedGuard.AssertWithin(
                3.0,
                () => (TableRedrawTests.Words(1000, out DxfTable table), table),
                state => CadTableEditor.Redraw(state.Item2, state.Item1)
            );
        }
    }
}
