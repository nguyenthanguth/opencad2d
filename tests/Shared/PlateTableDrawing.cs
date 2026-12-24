using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A plate with a block properties table to match, shared by the suites.</summary>
    internal static class PlateTableDrawing
    {
        private static GeoPoint3 At(double x, double y) => new GeoPoint3(x, y, 0);

        /// <summary>PLATE, 100 by 50 of a Width and a Height, whose table to match holds Width 200 in two rows.</summary>
        public static DxfDatabase Plate(out string insert)
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "PLATE", Origin = At(0, 0) };
            database.BlockTable.Add(block);
            DxfLine[] lines = PlainBlockDrawings.PanelLines();

            foreach (DxfLine line in lines)
            {
                block.AppendEntity(line);
            }

            DxfBlockLinearParameter width = block.AddLinearParameter("Width", null, At(0, 0), At(100, 0), -10, null);
            block.AddStretchAction(width, new GeoPoint2(90, -10), new GeoPoint2(110, 60), lines.Take(3));
            DxfBlockLinearParameter height = block.AddLinearParameter("Height", null, At(0, 0), At(0, 50), 10, null);
            block.AddStretchAction(
                height,
                new GeoPoint2(-10, 40),
                new GeoPoint2(110, 60),
                new[] { lines[0], lines[2], lines[3] }
            );
            block.AddBlockPropertiesTable(
                At(0, -20),
                new[] { DxfBlockPropertiesTableColumn.Distance(width), DxfBlockPropertiesTableColumn.Distance(height) },
                new[]
                {
                    new DxfBlockPropertiesTableRow(100.0, 50.0),
                    new DxfBlockPropertiesTableRow(200.0, 80.0),
                    new DxfBlockPropertiesTableRow(200.0, 50.0),
                    new DxfBlockPropertiesTableRow(150.0, 60.0),
                }
            );
            DxfBlockPropertiesTable table = block.BlockPropertiesTable;
            block.SetBlockPropertiesTable(table.Name, table.Description, true, table.Columns, table.Rows);
            var placed = new DxfBlockReference(At(0, 0), block);
            database.ModelSpace.AppendEntity(placed);
            insert = placed.Handle;
            return database;
        }
    }
}
