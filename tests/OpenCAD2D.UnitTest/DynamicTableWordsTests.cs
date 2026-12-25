using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>What the app says of a block properties table, and when it refuses one.</summary>
    public class DynamicTableWordsTests
    {
        [Fact]
        public void ARowThatIsNotOfTheTable_IsRefusedInWordsOfTheApp()
        {
            DxfDatabase database = PlateTableDrawing.Plate(out string insert);
            CadDocument document = CadDocument.From(database, "plate.dxf");
            string table = database.BlockTable["PLATE"].BlockPropertiesTable.Name;

            CadEditResult refused = CadDynamicBlocks.SetProperty(document, new[] { insert }, table, "9");

            Assert.False(refused.Succeeded);
            Assert.Equal(
                "The value of " + table + " must be a row of the table, by its place from 0 to 3.",
                refused.Message
            );
            Assert.False(CadDynamicBlocks.SetProperty(document, new[] { insert }, table, "-1").Succeeded);
            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { insert }, table, "1").Succeeded);
        }

        [Fact]
        public void AColumnOfTheTable_SaysTheRowIsSetByItsPlaceFromNought()
        {
            DxfDatabase database = PlateTableDrawing.Plate(out string insert);
            CadDocument document = CadDocument.From(database, "plate.dxf");
            string table = database.BlockTable["PLATE"].BlockPropertiesTable.Name;

            CadEditResult refused = CadDynamicBlocks.SetProperty(document, new[] { insert }, "Width", "200");

            Assert.False(refused.Succeeded);
            Assert.Contains("Set " + table + " to a row. A row is given by its place from 0.", refused.Message);
        }

        [Fact]
        public void TwoColumnsSpeltTheSame_HaveEachItsOwnDefault()
        {
            var database = new DxfDatabase("AC1032") { Insunits = DxfUnits.Millimeters };
            var block = new DxfBlockTableRecord { Name = "SIZED", Units = DxfUnits.Millimeters };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 50, 0)));
            block.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(10, 20, 0), "100", "Width", "Width", null) { Height = 5 }
            );
            block.AddLinearParameter("Width", null, new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0), -10, null);
            CadDocument document = CadDocument.From(database, "sized.dxf");

            CadDynamicBlockMaker.Edit(
                document,
                "SIZED",
                "[{\"op\": \"add\", \"table\": {\"columns\": [\"Width\", \"Width\"], \"rows\": [[\"100\", \"7\"]],"
                    + " \"unmatched\": {\"Width\": \"55\", \"Width (2)\": \"none\"}}}]"
            );

            DxfBlockPropertiesTable made = document.Database.BlockTable["SIZED"].BlockPropertiesTable;
            Assert.Equal(new[] { "Width", "Width" }, made.ColumnNames);
            Assert.Equal(new object[] { 55.0, "none" }, made.Columns.Select(c => c.UnmatchedValue));
        }

        [Fact]
        public void AColumnNamedAsACountOfAnother_KeepsItsOwnDefault()
        {
            var database = new DxfDatabase("AC1032") { Insunits = DxfUnits.Millimeters };
            var block = new DxfBlockTableRecord { Name = "SIZED", Units = DxfUnits.Millimeters };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 50, 0)));
            block.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(10, 20, 0), "100", "Width", "Width", null) { Height = 5 }
            );
            block.AddLinearParameter("Width", null, new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0), -10, null);
            block.AddLinearParameter("Width (2)", null, new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0), 10, null);
            CadDocument document = CadDocument.From(database, "sized.dxf");

            CadDynamicBlockMaker.Edit(
                document,
                "SIZED",
                "[{\"op\": \"add\", \"table\": {\"columns\": [\"Width\", \"Width\", \"Width (2)\"],"
                    + " \"rows\": [[\"100\", \"7\", \"100\"]],"
                    + " \"unmatched\": {\"Width\": \"55\", \"Width (2)\": \"66\", \"Width (3)\": \"none\"}}}]"
            );

            DxfBlockPropertiesTable made = document.Database.BlockTable["SIZED"].BlockPropertiesTable;
            Assert.Equal(new[] { "Width", "Width", "Width (2)" }, made.ColumnNames);
            Assert.Equal(new object[] { 55.0, "none", 66.0 }, made.Columns.Select(c => c.UnmatchedValue));
        }

        [Fact]
        public void BtableInADrawingOlderThan2010_IsRefusedBeforeAnythingIsAsked()
        {
            var database = new DxfDatabase("AC1021") { Insunits = DxfUnits.Millimeters };
            var block = new DxfBlockTableRecord { Name = "PLATE", Units = DxfUnits.Millimeters };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            block.AppendEntity(
                new DxfAttributeDefinition(new GeoPoint3(10, 20, 0), "A", "MARK", "Mark", null) { Height = 5 }
            );
            CadDocument document = CadDocument.From(database, "plate.dxf");
            CadCommandSession session = Run(Session(document), "-BEDIT", "PLATE");

            Run(session, "BTABLE");

            Assert.False(session.IsRunning, string.Join("\n", session.History));
            Assert.Contains("R2010 (AC1024)", string.Join("\n", session.History));
        }
    }
}
