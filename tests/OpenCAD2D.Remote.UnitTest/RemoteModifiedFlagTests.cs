using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// <see cref="CadRemoteDocument.IsModified"/> after requests that answer no drawing of their own: a program that saves, then
    /// undoes or changes the current layer, and reads "nothing to save" would close the drawing and lose the change.
    /// </summary>
    public class RemoteModifiedFlagTests
    {
        private static CadDocument Blank()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Steel" });
            return CadDocument.From(db, "Drawing1.dxf");
        }

        private static CadRemoteDocument Saved(Harness harness, TestHost host)
        {
            host.Add(Blank());
            harness.Serve(host);
            CadRemoteDocument drawing = harness.Connect().Documents.Single();
            drawing.Insert(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 5, 0)));
            drawing.CommitChanges();
            drawing.SaveAs(Path.Combine(harness.Folder, "saved.dxf"));
            Assert.False(drawing.IsModified);
            return drawing;
        }

        [Fact]
        public void AfterAnUndoOfASavedDrawing_ItHasChangesToSave()
        {
            using (var harness = new Harness())
            {
                CadRemoteDocument drawing = Saved(harness, new TestHost());

                drawing.Undo();

                Assert.True(drawing.IsModified);
            }
        }

        [Fact]
        public void AfterTheCurrentLayerIsSet_ItHasChangesToSave()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadRemoteDocument drawing = Saved(harness, host);

                drawing.CurrentLayer = "Steel";

                Assert.Equal(host.Documents.Single().IsModified, drawing.IsModified);
                Assert.True(drawing.IsModified);
            }
        }
    }
}
