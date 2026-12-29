using System;
using System.IO;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Drawings opened in the background: read, changed, saved and let go.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class BackgroundDrawingTests : Drawings
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("mgd").FullName;

        private string Path(string name) => System.IO.Path.Combine(_folder, name);

        [Theory]
        [InlineData(DwgVersion.AC1024, "AC1024")]
        [InlineData(DwgVersion.AC1032, "AC1032")]
        public void ADrawingMadeInTheBackground_IsSavedAsADwg_AndReadBack(DwgVersion version, string named)
        {
            string file = Path("made.dwg");

            using (var side = new Database(true, true))
            {
                Append(side, NewLine(0));
                Append(side, new Circle(new Point3d(1, 2, 0), Vector3d.ZAxis, 3));
                Append(side, new DBText { TextString = "abc", Height = 2.5 });
                side.SaveAs(file, version);

                // As AutoCAD: SaveAs gives the drawing no file name.
                Assert.Equal(string.Empty, side.Filename);
            }

            Assert.Equal(named, System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(file), 0, 6));
            using var read = new Database(false, true);
            Assert.True(read.BlockTableId.IsNull);
            read.ReadDwgFile(file, FileOpenMode.OpenForReadAndReadShare, true, null);
            read.CloseInput(true);
            Assert.Equal(file, read.Filename);
            using var tr = read.TransactionManager.StartTransaction();
            var names = Space(tr, read, OpenMode.ForRead).Cast<ObjectId>().Select(i => i.ObjectClass.DxfName);
            Assert.Equal(new[] { "LINE", "CIRCLE", "TEXT" }, names);

            // Read whole: the file is nobody's.
            using var alone = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }

        [Fact]
        public void TwoDrawingsAtOnce_AndTheActiveOne_KeepTheirObjectsToThemselves()
        {
            using var first = new Database(true, true);
            using var second = new Database(true, true);
            ObjectId mine = Append(first, NewLine(1));
            ObjectId theirs = Append(second, NewLine(2));
            ObjectId active = Append(Db, NewLine(3));
            Assert.NotEqual(mine, theirs);

            using var tr = Db.TransactionManager.StartTransaction();
            Refused(ErrorStatus.NotFromThisDocument, () => tr.GetObject(mine, OpenMode.ForRead));
            var line = (Line)tr.GetObject(active, OpenMode.ForWrite);
            Refused(ErrorStatus.WrongDatabase, () => line.LayerId = first.LayerZero);

            using var other = first.TransactionManager.StartTransaction();
            var held = (Line)other.GetObject(mine, OpenMode.ForWrite);
            // As AutoCAD 2021 (accoreconsole): a background drawing's transaction opens another background drawing's object.
            Assert.Equal(2.0, ((Line)other.GetObject(theirs, OpenMode.ForRead)).StartPoint.Y);
            Refused(ErrorStatus.NotFromThisDocument, () => Space(tr, Db, OpenMode.ForWrite).AppendEntity(held));
            Assert.Equal(1.0, Line(first, mine).StartPoint.Y);
        }

        [Fact]
        public void AnAbortInTheBackground_TakesNothingBack_AsInAutoCad()
        {
            using var side = new Database(true, true);
            ObjectId changed = Append(side, NewLine(0));
            ObjectId erased = Append(side, NewLine(1));
            ObjectId made;

            using (var tr = side.TransactionManager.StartTransaction())
            {
                ((Line)tr.GetObject(changed, OpenMode.ForWrite)).EndPoint = new Point3d(2, 2, 0);
                tr.GetObject(erased, OpenMode.ForWrite).Erase();
                var line = NewLine(2);
                Space(tr, side, OpenMode.ForWrite).AppendEntity(line);
                made = line.ObjectId;
                tr.Abort();
            }

            Assert.Equal(new Point3d(2, 2, 0), Line(side, changed).EndPoint);
            Assert.True(erased.IsErased);
            Assert.False(made.IsErased);
        }

        [Fact]
        public void ADrawingDisposed_EndsItsTransactions_AndItsIdsAreNotValid()
        {
            var side = new Database(true, true);
            ObjectId id = Append(side, NewLine(0));
            var tr = side.TransactionManager.StartTransaction();
            var line = (Line)tr.GetObject(id, OpenMode.ForWrite);
            side.Dispose();
            side.Dispose();

            Assert.True(side.IsDisposed);
            Assert.False(id.IsNull);
            Assert.False(id.IsValid);
            Assert.False(id.IsErased);
            Assert.False(line.IsWriteEnabled);
            tr.Dispose();
        }

        [Fact]
        public void ReadingRefuses_AsAutoCadDoes()
        {
            string dwg = Path("one.dwg");
            string dxf = Path("one.dxf");

            using (var made = new Database(true, true))
            {
                made.SaveAs(dwg, DwgVersion.AC1032);
                Refused(ErrorStatus.FilerError, () => made.SaveAs(Path("no/such/x.dwg"), DwgVersion.AC1032));
            }

            Document.Database.Save(dxf);
            using var side = new Database(false, true);
            Refused(ErrorStatus.FileNotFound, () => side.ReadDwgFile(Path("none.dwg"), FileShare.Read, true, null));
            Refused(ErrorStatus.BadDwgHeader, () => side.ReadDwgFile(dxf, FileShare.Read, true, null));
            side.DxfIn(dxf, null);
            Refused(ErrorStatus.RepeatedDwgRead, () => side.ReadDwgFile(dwg, FileShare.Read, true, null));
            Refused(ErrorStatus.RepeatedDwgRead, () => Db.ReadDwgFile(dwg, FileShare.Read, true, null));
        }

        [Fact]
        public void ANewObject_LooksNamesUpInTheWorkingDrawing()
        {
            using var side = new Database(true, true);
            Assert.Same(Db, HostApplicationServices.WorkingDatabase);

            using (var tr = side.TransactionManager.StartTransaction())
            {
                var layers = (LayerTable)tr.GetObject(side.LayerTableId, OpenMode.ForWrite);
                var record = new LayerTableRecord { Name = "Side" };
                layers.Add(record);
                tr.AddNewlyCreatedDBObject(record, true);
                side.Clayer = record.ObjectId;
                tr.Commit();
            }

            Refused(ErrorStatus.KeyNotFound, () => new Line().Layer = "Side");
            HostApplicationServices.WorkingDatabase = side;
            new Line().Layer = "side";

            // The drawing appended to gives the current layer, not the working one.
            var line = NewLine(0);
            HostApplicationServices.WorkingDatabase = Db;
            ObjectId id = Append(side, line);
            Assert.Equal("Side", Line(side, id).Layer);
        }

        public override void Dispose()
        {
            base.Dispose();
            Directory.Delete(_folder, true);
        }

        private static void Refused(ErrorStatus status, Action call) =>
            Assert.Equal(status, Assert.Throws<Exception>(call).ErrorStatus);
    }
}
