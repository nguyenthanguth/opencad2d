using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The API's edit of properties (<see cref="CadPropertyEditor.Set"/>) and RESETBLOCK's
    /// (<see cref="CadDynamicBlocks.ResetBlock"/>) of a selection with an object on a locked layer among others refuse the whole,
    /// as AutoCAD's API refuses an object on a locked layer: nothing is written, and the words name the object. The window
    /// splits such a selection itself (see the Wpf suite).
    /// </summary>
    public class PropertiesLockedLayerSelectionTests
    {
        private static CadDocument Drawing(out DxfLine free, out DxfLine second, out DxfLine locked)
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Locked", IsLocked = true });
            free = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            second = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(100, 10, 0));
            locked = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(100, 20, 0)) { Layer = "Locked" };
            db.ModelSpace.AppendEntity(free);
            db.ModelSpace.AppendEntity(second);
            db.ModelSpace.AppendEntity(locked);
            return CadDocument.From(db, "locked.dxf");
        }

        [Fact]
        public void AMixedSelection_IsRefusedWhole_NamingTheLockedObject_AndNothingIsWritten()
        {
            CadDocument document = Drawing(out DxfLine free, out DxfLine second, out DxfLine locked);

            CadEditResult result = CadPropertyEditor.Set(
                document,
                new[] { free.Handle, second.Handle, locked.Handle },
                "Color",
                "Red"
            );

            Assert.False(result.Succeeded);
            Assert.True(result.Refused);
            Assert.Equal("The line " + locked.Handle + " is on a locked layer.", result.Message);
            Assert.True(free.Color.IsByLayer);
            Assert.True(second.Color.IsByLayer);
            Assert.True(locked.Color.IsByLayer);
            Assert.False(document.CanUndo);
        }

        [Fact]
        public void ResetBlockOfSeveralInserts_OneOnALockedLayer_IsRefusedWhole()
        {
            DxfDatabase database = DynamicBlockDrawings.Door(out string first);
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "Locked", IsLocked = true });
            var other = new DxfBlockReference(new GeoPoint3(2000, 0, 0), database.BlockTable["DOOR"]);
            database.ModelSpace.AppendEntity(other);
            CadDocument document = CadDocument.From(database, "doors.dxf");
            Assert.True(
                CadDynamicBlocks.SetProperty(document, new[] { first, other.Handle }, "Width", "1100").Succeeded
            );
            DxfBlockReference[] inserts = database
                .ModelSpace.OfType<DxfBlockReference>()
                .Where(e => !e.IsErased)
                .OrderBy(e => e.Position.X)
                .ToArray();
            inserts[1].Layer = "Locked";

            CadEditResult result = CadDynamicBlocks.ResetBlock(document, inserts.Select(e => e.Handle).ToList());

            Assert.False(result.Succeeded);
            Assert.Equal("The block reference " + inserts[1].Handle + " is on a locked layer.", result.Message);
            Assert.All(inserts, i => Assert.Equal(1100.0, Width(i), 6));
        }

        private static double Width(DxfBlockReference insert) =>
            (double)insert.DynamicBlockReferencePropertyCollection.Single(p => p.PropertyName == "Width").Value;
    }
}
