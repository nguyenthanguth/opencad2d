using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// A <c>delete</c> with <c>refuseLocked</c> looks at the lock the layer has once the whole commit is made, whatever
    /// the order of the operations: a commit makes its layer changes before its object changes, so a <c>modifyLayer</c>
    /// written after the delete still comes first. The layer Steel is unlocked and holds one 100 mm line.
    /// </summary>
    public class Om1DeleteLockOrderTests
    {
        private static DxfDatabase Drawing(bool locked)
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Steel", IsLocked = locked });
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)) { Layer = "Steel" }
            );
            return db;
        }

        private static (Harness harness, CadDocument document, CadApplication app, CadRemoteDocument remote) Start(
            bool locked
        )
        {
            var harness = new Harness();
            var host = new TestHost();
            CadDocument document = CadDocument.From(Drawing(locked), "steel.dxf");
            host.Add(document);
            harness.Serve(host);
            CadApplication app = harness.Connect();
            return (harness, document, app, app.Documents.Single());
        }

        private static JsonObject Commit(CadRemoteDocument remote, params JsonObject[] operations) =>
            new JsonObject()
                .Set("op", RemoteOps.Commit)
                .Set("doc", (long)remote.Id)
                .Set("fragment", string.Empty)
                .Set("operations", new JsonArray(operations));

        private static JsonObject Lock(bool locked) =>
            new JsonObject()
                .Set("op", "modifyLayer")
                .Set("layer", new JsonObject().Set("name", "Steel").Set("locked", locked));

        private static JsonObject Delete(string handle) =>
            new JsonObject().Set("op", "delete").Set("handle", handle).Set("refuseLocked", true);

        [Fact]
        public void ALockWrittenAfterTheDelete_RefusesTheDelete_AndChangesNothing()
        {
            var (harness, document, app, remote) = Start(locked: false);
            using (harness)
            {
                string handle = document.Database.ModelSpace.Single().Handle;

                CadRemoteException refused = Assert.Throws<CadRemoteException>(() =>
                    app.Connection.Request(Commit(remote, Delete(handle), Lock(true)))
                );

                Assert.Contains("locked layer Steel", refused.Message);
                Assert.NotNull(document.FindEntity(handle));
                Assert.False(document.Database.LayerTable["Steel"].IsLocked);
            }
        }

        [Fact]
        public void AnUnlockWrittenAfterTheDelete_LetsTheDeleteThrough()
        {
            var (harness, document, app, remote) = Start(locked: true);
            using (harness)
            {
                string handle = document.Database.ModelSpace.Single().Handle;

                app.Connection.Request(Commit(remote, Delete(handle), Lock(false)));

                Assert.Null(document.FindEntity(handle));
                Assert.False(document.Database.LayerTable["Steel"].IsLocked);
            }
        }
    }
}
