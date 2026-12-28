using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Colors;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The review of M04B: colours through the app's commands, drawings of old formats, classes of a file.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class EntityColorReviewTests : Drawings
    {
        private const string Book = "PANTONE+ Solid Coated$PANTONE Yellow C";

        private static Color Yellow() =>
            Color.Of(
                DxfDatabase
                    .Parse(
                        "0\nSECTION\n2\nENTITIES\n0\nLINE\n8\n0\n62\n40\n420\n16702720\n430\n"
                            + Book
                            + "\n10\n0\n20\n0\n11\n1\n21\n0\n0\nENDSEC\n0\nEOF\n"
                    )
                    .ModelSpace.Single()
                    .Color
            );

        private static string Said(CadDocument drawing) =>
            string.Join(
                " | ",
                drawing
                    .Database.ModelSpace.Where(e => !e.IsErased)
                    .Select(e => e.DxfName + " " + e.Color.ColorName + " " + (e.Transparency.IsByAlpha ? "clear" : "-"))
            );

        private void Typed(params string[] typed)
        {
            Assert.True(Session.Start(typed[0]));

            foreach (string text in typed.Skip(1))
            {
                if (text.Length == 0)
                {
                    Session.Enter();
                }
                else
                {
                    Session.Feed(text);
                }
            }

            Assert.False(Session.IsRunning);
        }

        // A book's name set through OpenCAD2D.Mgd goes past the library's setter: the app's commands must carry it.
        [Fact]
        public void ABooksColor_AndATransparency_AreKeptByCopyBlockInsertExplodeWblockAndU()
        {
            Line line = NewLine(0);
            line.Color = Yellow();
            line.Transparency = new Transparency((byte)100);
            Append(Db, line);
            const string One = "LINE " + Book + " clear";

            Typed("_.MOVE", "ALL", "", "0,0", "0,5");
            Typed("_.COPY", "ALL", "", "0,0", "0,20", "");
            Assert.Equal(One + " | " + One, Said(Document));
            Typed("_.-BLOCK", "B1", "0,0", "ALL", "");
            Typed("_.-INSERT", "B1", "0,0", "1", "1", "0");
            Typed("_.EXPLODE", "L", "");
            Assert.Equal(One + " | " + One, Said(Document));

            string file = Path.Combine(Path.GetTempPath(), "mgd-wblock-" + Guid.NewGuid().ToString("N") + ".dwg");

            try
            {
                Typed("_.-WBLOCK", file, "B1");
                Assert.Equal(One + " | " + One, Said(CadDocument.Open(file)));
            }
            finally
            {
                File.Delete(file);
            }

            Assert.True(Document.Undo());
            Assert.True(Document.Redo());
            Assert.Equal(One + " | " + One, Said(Document));
        }

        [Fact]
        public void AnAbortedColor_LeavesTheDrawingToTheByte()
        {
            ObjectId line = Append(Db, NewLine(0));
            string before = StateButTheSeed();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var entity = (Entity)tr.GetObject(line, OpenMode.ForWrite);
                entity.Color = Yellow();
                entity.Transparency = new Transparency((byte)9);
                var zero = (LayerTableRecord)tr.GetObject(Db.LayerZero, OpenMode.ForWrite);
                zero.Color = Yellow();
                zero.Transparency = new Transparency((byte)9);
                Db.Cecolor = Yellow();
                tr.Abort();
            }

            Assert.Equal(before, StateButTheSeed());
        }

        // AutoCAD 2021 takes a true colour in a drawing read from an R2000 file; a drawing of OpenCAD2D keeps the form of
        // its file and refuses it whole (Differences).
        [Fact]
        public void ADrawingOfR2000_RefusesATrueColor_AndKeepsNothingOfIt()
        {
            CadDocument old = CadDocument.From(new DxfDatabase("AC1015"));
            DatabaseServices.Database db = DatabaseServices.Database.Of(old);
            ObjectId line = Append(db, NewLine(0));
            using Transaction tr = db.TransactionManager.StartTransaction();
            var entity = (Entity)tr.GetObject(line, OpenMode.ForWrite);
            var zero = (LayerTableRecord)tr.GetObject(db.LayerZero, OpenMode.ForWrite);
            BlockTableRecord space = Space(tr, db, OpenMode.ForWrite);
            Line fresh = NewLine(5);
            fresh.Color = Color.FromRgb(1, 2, 3);
            Action[] writes =
            {
                () => entity.Color = Color.FromRgb(10, 20, 30),
                () => entity.Color = Yellow(),
                () => entity.Transparency = new Transparency((byte)100),
                () => zero.Color = Color.FromRgb(10, 20, 30),
                () => db.Cecolor = Color.FromRgb(10, 20, 30),
                () => space.AppendEntity(fresh),
            };

            Assert.All(writes, w => Assert.Equal(ErrorStatus.InvalidInput, Assert.Throws<Exception>(w).ErrorStatus));
            Assert.Null(fresh.Database);
            Assert.Single(space.Cast<ObjectId>());
            Assert.Equal("ByLayer 256", entity.Color.ColorMethod + " " + entity.ColorIndex);
            entity.ColorIndex = 2;
            entity.Color = entity.Color;
            zero.Color = zero.Color;
            Assert.Equal(2, entity.ColorIndex);
        }

        // The reader gives a scale as an object of no type: its record says what it is, as AutoCAD 2021 names it.
        [Fact]
        public void AScaleReadFromAFile_IsAcDbScale()
        {
            CadDocument read = CadDocument.From(
                DxfDatabase.Parse(
                    "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1032\n9\n$HANDSEED\n5\n200\n0\nENDSEC\n"
                        + "0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nSECTION\n2\nOBJECTS\n0\nDICTIONARY\n5\nC\n330\n0\n100\nAcDbDictionary\n3\nACAD_SCALELIST\n350\n42\n"
                        + "0\nDICTIONARY\n5\n42\n330\nC\n100\nAcDbDictionary\n3\nA0\n350\n43\n"
                        + "0\nSCALE\n5\n43\n330\n42\n100\nAcDbScale\n70\n0\n300\n1:1\n140\n1.0\n141\n1.0\n290\n1\n"
                        + "0\nENDSEC\n0\nEOF\n"
                )
            );
            DatabaseServices.Database db = DatabaseServices.Database.Of(read);

            Assert.True(db.TryGetObjectId(new Handle(0x43), out ObjectId id));
            RXClass found = id.ObjectClass;

            Assert.Equal(("AcDbScale", "SCALE"), (found.Name, found.DxfName));
            Assert.Same(found, id.ObjectClass);
        }
    }
}
