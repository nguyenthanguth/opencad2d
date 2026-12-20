using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.Remote.UnitTest.Sp14RemoteNewNamesDisplayTests;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// A Remote commit that modifies a layer (<c>modifyLayer</c>) tells the edit as a layer's look and nothing else, so that
    /// only what is on the layer is drawn again and every other item of the model space list is kept. The drawing is as a
    /// regeneration draws it, in every space, after the commit, its undo and its redo; it holds the record in the narrow form.
    /// The record was already narrow when sp5 looked at it: the test guards that existing behaviour and is not the test of a change.
    /// </summary>
    public class Sp15RemoteLayerModifyDisplayTests
    {
        /// <summary>A drawing with layers Steel and Iron and, in model space and on the layout, a line on each and one on layer 0.</summary>
        private static CadDocument Drawing()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Steel", ColorIndex = 1 });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Iron", ColorIndex = 5 });

            foreach (DxfBlockTableRecord space in new[] { db.ModelSpace, db.PaperSpace })
            {
                space.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(50, 100, 0)) { Layer = "Steel" }
                );
                space.AppendEntity(new DxfLine(new GeoPoint3(0, 110, 0), new GeoPoint3(50, 110, 0)) { Layer = "Iron" });
                space.AppendEntity(new DxfLine(new GeoPoint3(0, 120, 0), new GeoPoint3(50, 120, 0)));
            }

            return CadDocument.From(db, "sp15.dxf");
        }

        [Fact]
        public void AModifyOfALayersColourAndFreeze_KeepsWhatIsNotOnTheLayer_AndDrawsAsARegenerationDraws()
        {
            var harness = new Harness();
            var host = new TestHost();
            CadDocument document = Drawing();
            host.Add(document);
            harness.Serve(host);

            using (harness)
            {
                CadApplication app = harness.Connect();
                CadRemoteDocument remote = app.Documents.Single();
                Draw(document);
                DisplayList2[] before = document.Spaces.Select(document.GetDisplay).ToArray();
                DisplayItem2 untouched = before[0].Items.Single(i => i.Layer == "0");

                app.Connection.Request(
                    new JsonObject()
                        .Set("op", RemoteOps.Commit)
                        .Set("doc", (long)remote.Id)
                        .Set("fragment", string.Empty)
                        .Set(
                            "operations",
                            new JsonArray(
                                new[]
                                {
                                    new JsonObject()
                                        .Set("op", "modifyLayer")
                                        .Set(
                                            "layer",
                                            new JsonObject()
                                                .Set("name", "Steel")
                                                .Set("colorIndex", 3L)
                                                .Set("frozen", true)
                                        ),
                                }
                            )
                        )
                );

                Assert.Equal(3, document.Database.LayerTable["Steel"].ColorIndex);
                CadEditRecord look = Assert.Single(document.NextUndo.Records, r =>
                    r.Kind == CadEditRecordKind.TableChanged
                );
                Assert.True(look.IsLayerLook);
                DisplayList2[] after = document.Spaces.Select(document.GetDisplay).ToArray();

                Assert.Contains(after[0].Items, i => ReferenceEquals(i, untouched));
                Draw(document);
                AssertAsRegen(document, "modifyLayer");
                Assert.True(document.Undo());
                Draw(document);
                AssertAsRegen(document, "modifyLayer, undone");
                Assert.True(document.Redo());
                Draw(document);
                AssertAsRegen(document, "modifyLayer, redone");
            }
        }
    }
}
