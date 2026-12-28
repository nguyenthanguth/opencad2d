using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A MINSERT of more cells than a display can hold is drawn in part, the far corners of its array with it: 32 767 columns
    /// by 32 767 rows are a billion cells.
    /// </summary>
    public class MInsertOfManyCellsTests
    {
        [Fact]
        public void TheDisplayHoldsNoMoreThanTwoMillionPieces_AndReachesTheFarCorner()
        {
            var database = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "B" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 5, 0)));
            var insert = new DxfMInsertBlock(new GeoPoint3(0, 0, 0), block, 1, 1, 0.0, 0.0);
            database.ModelSpace.AppendEntity(insert);
            insert.Columns = 1500;
            insert.Rows = 2000;
            insert.ColumnSpacing = 10.0;
            insert.RowSpacing = 20.0;
            CadDocument document = CadDocument.From(database, "many.dxf");

            DisplayList2 list = document.GetDisplay(document.ModelSpace);

            Assert.InRange(list.Items.Count, 1000000, 2000010);
            Assert.Equal(1499 * 10.0 + 5.0, list.Bounds.MaxX, 6);
            Assert.Equal(1999 * 20.0 + 5.0, list.Bounds.MaxY, 6);
        }
    }
}
