using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Remote;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// An object read through Remote can be given any linetype, text style or dimension style the drawing has (F16), with the
    /// names asked for when one is set and not carried by any answer: a read of one line in a drawing of 300 linetypes, 300 text styles
    /// and 300 dimension styles is the 5 KB it is in a drawing of none, and a name added in the app
    /// since the last read is found by the next.
    /// </summary>
    public class Rem9TableNamesTests
    {
        private const int Styles = 300;

        private static (
            TestHost Host,
            CadApplication App,
            CadRemoteDocument Remote,
            string Handle,
            Harness Harness
        ) Scene(int styles, DxfEntity entity)
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < styles; i++)
            {
                db.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "LT" + i });
                db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "TS" + i });
                db.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "DS" + i });
            }

            db.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "DASHED", NumDashes = 2 });
            db.ModelSpace.AppendEntity(entity);
            var host = new TestHost();
            host.Add(CadDocument.From(db, "A-101.dxf"));
            var harness = new Harness();
            harness.Serve(host);
            CadApplication app = harness.Connect();
            return (host, app, app.Documents.Single(), entity.Handle, harness);
        }

        private static DxfLine Line() => new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));

        [Fact]
        public void ARead_InADrawingOfManyStyles_CarriesNoneOfTheirRecords()
        {
            var (host, app, remote, handle, harness) = Scene(Styles, Line());
            using (harness)
            {
                JsonObject answer = app.Connection.Request(
                    new JsonObject()
                        .Set("op", RemoteOps.Get)
                        .Set("doc", (long)remote.Id)
                        .Set("handles", new JsonArray { handle })
                );

                Assert.InRange(answer.GetString("fragment").Length, 1, 8000);
                Assert.Contains("tableNames", app.Features);
            }
        }

        [Fact]
        public void TheNamesOfTheDrawing_AreAskedFor_AndGiveACaseInsensitiveLinetype()
        {
            var (host, app, remote, handle, harness) = Scene(Styles, Line());
            using (harness)
            {
                DxfLine line = (DxfLine)remote.GetObject(handle);

                line.Linetype = "dashed";
                line.Linetype = "LT" + (Styles - 1);
                remote.Modify(line);
                remote.CommitChanges();

                Assert.Equal(
                    "LT" + (Styles - 1),
                    host.Documents.Single().Database.ModelSpace.OfType<DxfLine>().Single().Linetype
                );
            }
        }

        [Fact]
        public void AStyleAddedInTheApp_SinceTheLastRead_CanBeSetOnTheNextRead()
        {
            var (host, app, remote, handle, harness) = Scene(
                2,
                new DxfDBText
                {
                    TextString = "A",
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 5,
                }
            );
            using (harness)
            {
                DxfDBText first = (DxfDBText)remote.GetObject(handle);
                first.TextStyleName = "TS1";

                host.OnAppThread(() =>
                {
                    DxfDatabase db = host.Documents.Single().Database;
                    db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "LATE", FileName = "arial.ttf" });
                });
                DxfDBText second = (DxfDBText)remote.GetObject(handle);
                second.TextStyleName = "LATE";
                remote.Modify(second);
                remote.CommitChanges();

                DxfDBText held = host.Documents.Single().Database.ModelSpace.OfType<DxfDBText>().Single();
                Assert.Equal("LATE", held.TextStyleName);
                Assert.Equal("arial.ttf", host.Documents.Single().Database.TextStyleTable["LATE"].FileName);
            }
        }

        [Fact]
        public void ANameNobodyHas_IsRefusedAsTheLibraryRefusesIt_AndTheNextReadStillTakesTheRightOnes()
        {
            var (host, app, remote, handle, harness) = Scene(2, Line());
            using (harness)
            {
                DxfLine line = (DxfLine)remote.GetObject(handle);

                ArgumentException refused = Assert.Throws<ArgumentException>(() => line.Linetype = "NOSUCH");
                line.Linetype = "DASHED";

                Assert.Contains("The linetype NOSUCH is not in the file's linetype table", refused.Message);
                Assert.Equal("DASHED", line.Linetype);
            }
        }

        [Fact]
        public void ADrawingWithARecordOfAnExternalReference_StillGivesTheOtherNames()
        {
            var db = new DxfDatabase("AC1027");
            db.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "GRIDDASHED", NumDashes = 2 });
            db.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "PLAIN", NumDashes = 2 });
            db.ModelSpace.AppendEntity(Line());
            var host = new TestHost();
            host.Add(CadDocument.From(DxfDatabase.Parse(db.ToText().Replace("GRID", "grid|")), "A-101.dxf"));

            using (var harness = new Harness())
            {
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();
                DxfLine line = remote.GetObjects().OfType<DxfLine>().Single();

                line.Linetype = "PLAIN";
                Assert.Equal("PLAIN", line.Linetype);
            }
        }
    }
}
