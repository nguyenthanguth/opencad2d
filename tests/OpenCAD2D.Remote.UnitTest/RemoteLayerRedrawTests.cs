using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>A layer a program adds, with or without an object on it, redraws only what the object adds (Plan L + E, P10).</summary>
    public class RemoteLayerRedrawTests
    {
        private static CadDocument Drawing()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Steel", ColorIndex = 1 });
            db.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)) { Layer = "Steel" }
            );
            return CadDocument.From(db, "A-101.dxf");
        }

        private static (Harness harness, CadDocument document, CadRemoteDocument remote) Start()
        {
            var harness = new Harness();
            var host = new TestHost();
            CadDocument document = Drawing();
            host.Add(document);
            harness.Serve(host);
            return (harness, document, harness.Connect().Documents.Single());
        }

        [Fact]
        public void ALayerAddedAlone_LeavesTheDisplayListOfModelSpaceAsItWas()
        {
            var (harness, document, remote) = Start();
            using (harness)
            {
                DisplayList2 before = document.GetDisplay(document.ModelSpace);

                remote.AddLayer(new CadRemoteLayer("Bolts") { Color = DxfColor.FromRgb(10, 200, 30) });
                remote.CommitChanges();

                Assert.True(document.Database.LayerTable.Has("Bolts"));
                Assert.Same(before, document.GetDisplay(document.ModelSpace));
            }
        }

        [Fact]
        public void ALayerAddedWithALineOnIt_DrawsTheLineInTheColourOfTheLayer_AndOneAddedOffDrawsNothing()
        {
            var (harness, document, remote) = Start();
            using (harness)
            {
                document.GetDisplay(document.ModelSpace);

                remote.AddLayer(new CadRemoteLayer("Bolts") { Color = DxfColor.FromRgb(10, 200, 30) });
                remote.Insert(new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(50, 5, 0)) { Layer = "Bolts" });
                remote.AddLayer(new CadRemoteLayer("Hidden") { IsOn = false });
                remote.Insert(new DxfLine(new GeoPoint3(0, 9, 0), new GeoPoint3(50, 9, 0)) { Layer = "Hidden" });
                remote.CommitChanges();

                DisplayList2 list = document.GetDisplay(document.ModelSpace);
                DisplayItem2 bolts = Assert.Single(list.Items, i => i.Layer == "Bolts");
                Assert.Equal(0x0AC81E, bolts.Style.Rgb);
                Assert.DoesNotContain(list.Items, i => i.Layer == "Hidden");
                Assert.Equal(2, list.Items.Count);
            }
        }
    }
}
