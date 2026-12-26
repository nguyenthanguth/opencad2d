using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    public sealed class CopyRaisesNoSaveEventTests
    {
        [Fact]
        public void ACopyWrittenBesideTheDrawing_RaisesNoSaveEvent()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                var db = new DxfDatabase("AC1027");
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
                CadDocument document = CadDocument.From(db, "beside.dxf");
                host.Add(document);
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();
                var told = new List<string>();
                document.BeginSave += (s, e) => told.Add("begin");
                document.SaveComplete += (s, e) => told.Add("complete");

                remote.SaveCopy(Path.Combine(harness.Folder, "beside.dxf"), "dxf", null, false);

                Assert.Empty(told);
            }
        }
    }
}
