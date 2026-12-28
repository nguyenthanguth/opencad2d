using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// A linetype and a text style of the drawing's own with a | in their names (x|zl, x|zs), which AutoCAD 2021's entmod
    /// gives any object, are given through Remote too, and an object in a text style of an external reference (x|XS), which
    /// AutoCAD's entmake takes, is changed like any other.
    /// </summary>
    public class RemoteNamesWithABarTests
    {
        private static T Named<T>(DxfSymbolTable table, T record, string name)
            where T : DxfSymbolTableRecord
        {
            record.Name = name.Replace('|', '_');
            table.Add(record);
            record.Name = name;
            return record;
        }

        private static DxfDatabase Own()
        {
            var db = new DxfDatabase("AC1027");
            Named(db.LinetypeTable, new DxfLinetypeTableRecord(), "x|zl");
            Named(db.TextStyleTable, new DxfTextStyleTableRecord { FileName = "arial.ttf" }, "x|zs");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            db.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "A",
                    Position = new GeoPoint3(0, 20, 0),
                    Height = 5,
                }
            );
            return db;
        }

        [Fact]
        public void AnOwnLinetypeAndTextStyle_AreSetOnObjectsRead()
        {
            var host = new TestHost();
            host.Add(CadDocument.From(Own(), "A-101.dxf"));

            using (var harness = new Harness())
            {
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();
                DxfDatabase db = host.Documents.Single().Database;

                var line = (DxfLine)remote.GetObject(db.ModelSpace.OfType<DxfLine>().Single().Handle);
                line.Linetype = "x|zl";
                remote.Modify(line);
                var text = (DxfDBText)remote.GetObject(db.ModelSpace.OfType<DxfDBText>().Single().Handle);
                text.TextStyleName = "x|zs";
                remote.Modify(text);
                remote.CommitChanges();

                db = host.Documents.Single().Database;
                Assert.Equal("x|zl", db.ModelSpace.OfType<DxfLine>().Single().Linetype);
                Assert.Equal("x|zs", db.ModelSpace.OfType<DxfDBText>().Single().TextStyleName);
                Assert.Equal("arial.ttf", db.TextStyleTable["x|zs"].FileName);
            }
        }

        [Fact]
        public void AnObjectAlreadyOnThem_IsChangedAndCommitted()
        {
            DxfDatabase made = Own();
            made.ModelSpace.OfType<DxfLine>().Single().Linetype = "x|zl";
            made.ModelSpace.OfType<DxfDBText>().Single().TextStyleName = "x|zs";
            var host = new TestHost();
            host.Add(CadDocument.From(made, "A-101.dxf"));

            using (var harness = new Harness())
            {
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();
                DxfDatabase db = host.Documents.Single().Database;

                var line = (DxfLine)remote.GetObject(db.ModelSpace.OfType<DxfLine>().Single().Handle);
                line.ColorIndex = 1;
                remote.Modify(line);
                var text = (DxfDBText)remote.GetObject(db.ModelSpace.OfType<DxfDBText>().Single().Handle);
                text.TextString = "B";
                remote.Modify(text);
                string added = remote.Insert(
                    new DxfDBText
                    {
                        TextString = "C",
                        Position = new GeoPoint3(0, 40, 0),
                        Height = 5,
                    }
                );
                remote.CommitChanges();

                db = host.Documents.Single().Database;
                Assert.Equal("x|zl", db.ModelSpace.OfType<DxfLine>().Single().Linetype);
                Assert.Equal(
                    "x|zs B",
                    db.ModelSpace.OfType<DxfDBText>().First().TextStyleName
                        + " "
                        + db.ModelSpace.OfType<DxfDBText>().First().TextString
                );
            }
        }

        [Fact]
        public void ATextInAStyleOfAReference_IsChangedAndCommitted()
        {
            DxfDatabase made = Own();
            var style = new DxfTextStyleTableRecord { Name = "x_XS" };
            made.TextStyleTable.Add(style);
            style.Name = "x|XS";
            made.ModelSpace.OfType<DxfDBText>().Single().TextStyleName = "x|XS";
            var host = new TestHost();
            host.Add(CadDocument.From(made, "A-101.dxf"));

            using (var harness = new Harness())
            {
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();
                DxfDatabase db = host.Documents.Single().Database;

                var text = (DxfDBText)remote.GetObject(db.ModelSpace.OfType<DxfDBText>().Single().Handle);
                Assert.Equal("x|XS", text.TextStyleName);
                text.TextString = "B";
                remote.Modify(text);
                remote.CommitChanges();

                DxfDBText held = host.Documents.Single().Database.ModelSpace.OfType<DxfDBText>().Single();
                Assert.Equal("x|XS B", held.TextStyleName + " " + held.TextString);
            }
        }
    }
}
