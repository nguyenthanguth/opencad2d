using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// A <c>modifyLayer</c> that leaves a property out leaves it as the layer has it. The layer Plate is colour 3, linetype
    /// DASHED, 0.50 mm, locked, not plottable and described "Cut lines": a request that names the layer and one other property
    /// changes that property and no other.
    /// </summary>
    public class Fb3ModifyLayerOmittedTests
    {
        private static DxfDatabase Drawing()
        {
            var db = new DxfDatabase("AC1027");
            var dashed = new DxfLinetypeTableRecord { Name = "DASHED", NumDashes = 2 };
            dashed.SetDashLengthAt(0, 12.0);
            dashed.SetDashLengthAt(1, -6.0);
            db.LinetypeTable.Add(dashed);
            db.LayerTable.Add(
                new DxfLayerTableRecord
                {
                    Name = "Plate",
                    ColorIndex = 3,
                    LinetypeName = "DASHED",
                    LineWeight = DxfLineWeight.LineWeight050,
                    IsLocked = true,
                    IsPlottable = false,
                    Description = "Cut lines",
                }
            );
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)) { Layer = "Plate" }
            );
            return db;
        }

        private static (Harness harness, CadDocument document, CadApplication app, CadRemoteDocument remote) Start()
        {
            var harness = new Harness();
            var host = new TestHost();
            CadDocument document = CadDocument.From(Drawing(), "plate.dxf");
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

        private static JsonObject ModifyLayer(JsonObject layer) =>
            new JsonObject().Set("op", "modifyLayer").Set("layer", layer);

        /// <summary>The layer Plate has what the drawing gave it, but for the one property a test changed.</summary>
        private static void AssertAsGivenExcept(DxfLayerTableRecord plate, string changed)
        {
            Assert.True(changed == "colour" || plate.ColorIndex == 3, "colour");
            Assert.True(changed == "linetype" || plate.LinetypeName == "DASHED", "linetype");
            Assert.True(changed == "lineWeight" || plate.LineWeight == DxfLineWeight.LineWeight050, "lineWeight");
            Assert.True(changed == "on" || !plate.IsOff, "on");
            Assert.True(changed == "frozen" || !plate.IsFrozen, "frozen");
            Assert.True(changed == "locked" || plate.IsLocked, "locked");
            Assert.True(changed == "plottable" || !plate.IsPlottable, "plottable");
            Assert.True(changed == "description" || plate.Description == "Cut lines", "description");
        }

        [Fact]
        public void AModifyThatOmitsTheLineWeight_LeavesTheLineWeightOfTheLayer()
        {
            var (harness, document, app, remote) = Start();
            using (harness)
            {
                app.Connection.Request(
                    Commit(remote, ModifyLayer(new JsonObject().Set("name", "Plate").Set("colorIndex", 5L)))
                );

                DxfLayerTableRecord plate = document.Database.LayerTable["Plate"];
                Assert.Equal(5, plate.ColorIndex);
                AssertAsGivenExcept(plate, "colour");
            }
        }

        [Fact]
        public void AModifyThatOmitsTheColour_LeavesTheColourOfTheLayer()
        {
            var (harness, document, app, remote) = Start();
            using (harness)
            {
                app.Connection.Request(
                    Commit(
                        remote,
                        ModifyLayer(
                            new JsonObject().Set("name", "Plate").Set("lineWeight", (long)DxfLineWeight.LineWeight100)
                        )
                    )
                );

                DxfLayerTableRecord plate = document.Database.LayerTable["Plate"];
                Assert.Equal(DxfLineWeight.LineWeight100, plate.LineWeight);
                AssertAsGivenExcept(plate, "lineWeight");
            }
        }

        [Fact]
        public void AModifyThatOmitsTheColourOfATrueColourLayer_LeavesTheTrueColour()
        {
            var (harness, document, app, remote) = Start();
            using (harness)
            {
                document.Database.LayerTable["Plate"].Color = DxfColor.FromRgb(10, 200, 30);

                app.Connection.Request(
                    Commit(remote, ModifyLayer(new JsonObject().Set("name", "Plate").Set("description", "Other")))
                );

                DxfLayerTableRecord plate = document.Database.LayerTable["Plate"];
                Assert.True(plate.Color.IsByColor);
                Assert.Equal(DxfColor.FromRgb(10, 200, 30).ColorValue, plate.Color.ColorValue);
                Assert.Equal("Other", plate.Description);
            }
        }

        [Fact]
        public void AModifyThatOmitsTheLinetypeAndTheDescription_LeavesBothOfTheLayer()
        {
            var (harness, document, app, remote) = Start();
            using (harness)
            {
                app.Connection.Request(
                    Commit(remote, ModifyLayer(new JsonObject().Set("name", "Plate").Set("plottable", true)))
                );

                DxfLayerTableRecord plate = document.Database.LayerTable["Plate"];
                Assert.True(plate.IsPlottable);
                AssertAsGivenExcept(plate, "plottable");
            }
        }

        [Fact]
        public void AModifyThatNamesOnlyTheLinetype_LeavesTheFlagsOfTheLayer()
        {
            var (harness, document, app, remote) = Start();
            using (harness)
            {
                app.Connection.Request(
                    Commit(remote, ModifyLayer(new JsonObject().Set("name", "Plate").Set("linetype", "Continuous")))
                );

                DxfLayerTableRecord plate = document.Database.LayerTable["Plate"];
                Assert.Equal("Continuous", plate.LinetypeName);
                AssertAsGivenExcept(plate, "linetype");
            }
        }

        [Fact]
        public void AModifyThatNamesOnlyOn_LeavesTheLockAndThePlotFlagOfTheLayer()
        {
            var (harness, document, app, remote) = Start();
            using (harness)
            {
                app.Connection.Request(
                    Commit(remote, ModifyLayer(new JsonObject().Set("name", "Plate").Set("on", false)))
                );

                DxfLayerTableRecord plate = document.Database.LayerTable["Plate"];
                Assert.True(plate.IsOff);
                AssertAsGivenExcept(plate, "on");
            }
        }

        [Fact]
        public void AModifyThatOmitsLocked_StillSeesTheLayerLockedForARefuseLockedDeleteOfTheSameCommit()
        {
            var (harness, document, app, remote) = Start();
            using (harness)
            {
                string handle = document.Database.ModelSpace.Single().Handle;

                CadRemoteException refused = Assert.Throws<CadRemoteException>(() =>
                    app.Connection.Request(
                        Commit(
                            remote,
                            ModifyLayer(new JsonObject().Set("name", "Plate").Set("description", "Other")),
                            new JsonObject().Set("op", "delete").Set("handle", handle).Set("refuseLocked", true)
                        )
                    )
                );

                Assert.Contains("locked layer Plate", refused.Message);
                Assert.NotNull(document.FindEntity(handle));
                Assert.Equal("Cut lines", document.Database.LayerTable["Plate"].Description);
            }
        }
    }
}
