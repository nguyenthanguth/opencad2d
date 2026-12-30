using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Hosting;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>A table's own margins stay its own as it is appended, as in AutoCAD 2021.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class TableMarginTests
    {
        // 1.5 is what a table of no drawing starts with, so a margin set to it looked like none set.
        [Theory]
        [InlineData(1.5)]
        [InlineData(0.5)]
        public void Margins_set_before_the_table_is_appended_are_kept(double margin)
        {
            using var drawing = new HeadlessDrawing();
            Database database = drawing.Database;
            using Transaction tr = database.TransactionManager.StartTransaction();
            var space = (BlockTableRecord)tr.GetObject(database.CurrentSpaceId, OpenMode.ForWrite);
            // An imperial table style, as the one AutoCAD 2021 starts a drawing of inches with.
            var style = (TableStyle)tr.GetObject(database.Tablestyle, OpenMode.ForWrite);
            style.VerticalCellMargin = 0.06;
            style.HorizontalCellMargin = 0.06;
            var table = new Table { TableStyle = database.Tablestyle };
            table.SetSize(3, 2);
#pragma warning disable CS0618 // As AutoCAD 2021, obsolete and still used by tools.
            table.VerticalCellMargin = margin;
            table.HorizontalCellMargin = margin;

            space.AppendEntity(table);
            tr.AddNewlyCreatedDBObject(table, true);

            Assert.Equal(margin, table.VerticalCellMargin);
            Assert.Equal(margin, table.HorizontalCellMargin);
#pragma warning restore CS0618
        }
    }
}
