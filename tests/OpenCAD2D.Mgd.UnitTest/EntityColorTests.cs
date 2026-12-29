using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Colors;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Colors.Color and Transparency on entities, layers and the drawing, each answer as AutoCAD 2021 gave it.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class EntityColorTests : Drawings
    {
        private static Color Aci(short index) => Color.FromColorIndex(ColorMethod.ByAci, index);

        private static Color Of(ColorMethod method) => Color.FromEntityColor(new EntityColor(method));

        private static string Said(Color c) =>
            string.Join(
                " ",
                c.ColorMethod,
                c.ColorIndex,
                c.ColorNameForDisplay,
                c.EntityColor.TrueColor.ToString("X8")
            );

        private static Line NewLine() => new Line(new Point3d(0, 0, 0), new Point3d(10, 0, 0));

        private static BlockTableRecord ModelSpaceOf(Transaction tr, Database db, OpenMode mode = OpenMode.ForWrite)
        {
            var blocks = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            return (BlockTableRecord)tr.GetObject(blocks[BlockTableRecord.ModelSpace], mode);
        }

        private ObjectId Added(Entity entity)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            ObjectId id = ModelSpaceOf(tr, Db).AppendEntity(entity);
            tr.AddNewlyCreatedDBObject(entity, true);
            tr.Commit();
            return id;
        }

        private ObjectId AddedLayer(string name, Action<LayerTableRecord> set = null)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var table = (LayerTable)tr.GetObject(Db.LayerTableId, OpenMode.ForWrite);
            var layer = new LayerTableRecord { Name = name };
            set?.Invoke(layer);
            ObjectId id = table.Add(layer);
            tr.AddNewlyCreatedDBObject(layer, true);
            tr.Commit();
            return id;
        }

        private T Read<T>(ObjectId id, Func<DBObject, T> read)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            T answer = read(tr.GetObject(id, OpenMode.ForRead));
            tr.Commit();
            return answer;
        }

        private void Write(ObjectId id, Action<DBObject> write)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            write(tr.GetObject(id, OpenMode.ForWrite));
            tr.Commit();
        }

        public static TheoryData<string, string> Kinds =>
            new()
            {
                { "aci1", "ByAci 1 red C3000001" },
                { "aci0", "ByBlock 0 BYBLOCK C1000000" },
                { "aci256", "ByLayer 256 BYLAYER C0000000" },
                { "rgb", "ByColor 168 10,20,30 C20A141E" },
                { "white", "ByColor 7 255,255,255 C2FFFFFF" },
                { "black", "ByColor 18 0,0,0 C2000000" },
            };

        private static Color Kind(string name) =>
            name switch
            {
                "aci1" => Aci(1),
                "aci0" => Aci(0),
                "aci256" => Aci(256),
                "rgb" => Color.FromRgb(10, 20, 30),
                "white" => Color.FromRgb(255, 255, 255),
                "black" => Color.FromRgb(0, 0, 0),
                _ => throw new ArgumentException(name),
            };

        [Theory]
        [MemberData(nameof(Kinds))]
        public void AnEntitysColor_ReadsAsAutoCadsDoes_LooseAppendedAndSet(string kind, string said)
        {
            Line line = NewLine();
            line.Color = Kind(kind);
            Assert.Equal(said, Said(line.Color));

            ObjectId id = Added(line);
            Assert.Equal(said, Read(id, o => Said(((Entity)o).Color)));
            Write(id, o => ((Entity)o).Color = Aci(3));
            Write(id, o => ((Entity)o).Color = Kind(kind));

            Assert.Equal(said, Read(id, o => Said(((Entity)o).Color)));
            Assert.Equal(said.Split(' ')[1], Read(id, o => ((Entity)o).ColorIndex.ToString()));
            Assert.Equal(said.Split(' ')[3], Read(id, o => ((Entity)o).EntityColor.TrueColor.ToString("X8")));
        }

        // A new line has no colour until it is given one, then the drawing's current one.
        [Fact]
        public void ANewEntity_HasNoColor_AndTakesTheCurrentOne()
        {
            Line line = NewLine();
            Assert.Equal("None 257  C8000000", Said(line.Color));
            Assert.True(line.Transparency.IsByLayer);
            Db.Cecolor = Color.FromRgb(1, 2, 3);
            Db.Cetransparency = new Transparency((byte)100);

            ObjectId id = Added(line);

            Assert.Equal("ByColor 178 1,2,3 C2010203", Read(id, o => Said(((Entity)o).Color)));
            Assert.Equal((byte)100, Read(id, o => ((Entity)o).Transparency.Alpha));
        }

        // A color set, ByLayer too, is kept; a transparency by layer is the drawing's current one.
        [Fact]
        public void WhatWasSetOnANewEntity_IsKept_ButATransparencyByLayer()
        {
            Db.Cecolor = Aci(1);
            Db.Cetransparency = new Transparency((byte)100);
            Line byLayer = NewLine();
            byLayer.Color = new Color();
            byLayer.Transparency = new Transparency(TransparencyMethod.ByLayer);
            Line own = NewLine();
            own.Color = Color.FromRgb(10, 20, 30);
            own.Transparency = new Transparency((byte)200);

            ObjectId first = Added(byLayer);
            ObjectId second = Added(own);

            Assert.Equal("ByLayer 256 BYLAYER C0000000", Read(first, o => Said(((Entity)o).Color)));
            Assert.Equal((byte)100, Read(first, o => ((Entity)o).Transparency.Alpha));
            Assert.Equal("ByColor 168 10,20,30 C20A141E", Read(second, o => Said(((Entity)o).Color)));
            Assert.Equal((byte)200, Read(second, o => ((Entity)o).Transparency.Alpha));
        }

        [Fact]
        public void ColorIndex_TakesTheTrueColorOut()
        {
            ObjectId id = Added(NewLine());
            Write(id, o => ((Entity)o).Color = Color.FromRgb(255, 0, 0));

            Write(id, o => ((Entity)o).ColorIndex = 1);

            Assert.Equal("ByAci 1 red C3000001", Read(id, o => Said(((Entity)o).Color)));
        }

        [Theory]
        [InlineData(ColorMethod.None, ErrorStatus.InvalidIndex)]
        [InlineData(ColorMethod.Foreground, ErrorStatus.InvalidInput)]
        [InlineData(ColorMethod.LayerOff, ErrorStatus.InvalidInput)]
        public void AnEntityRefusesWhatItCannotHold(ColorMethod method, ErrorStatus status)
        {
            Line line = NewLine();

            Assert.Equal(status, Assert.Throws<Exception>(() => line.Color = Of(method)).ErrorStatus);
            Assert.Equal(ErrorStatus.InvalidIndex, Assert.Throws<Exception>(() => line.Color = Aci(-3)).ErrorStatus);
            Assert.Throws<NullReferenceException>(() => line.Color = null);
            Assert.True(line.Color.IsNone);
        }

        [Fact]
        public void AWriteToAnEntityOrALayerOpenForRead_Throws()
        {
            ObjectId line = Added(NewLine());
            ObjectId layer = AddedLayer("a");
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var entity = (Entity)tr.GetObject(line, OpenMode.ForRead);
            var record = (LayerTableRecord)tr.GetObject(layer, OpenMode.ForRead);

            Action[] writes =
            {
                () => entity.Color = Aci(1),
                () => entity.Transparency = new Transparency((byte)9),
                () => record.Color = Aci(1),
                () => record.Transparency = new Transparency((byte)9),
            };

            Assert.All(writes, w => Assert.Equal(ErrorStatus.NotOpenForWrite, Assert.Throws<Exception>(w).ErrorStatus));
        }

        [Fact]
        public void ALayersColor_IsSevenAsItIsMade_AndByLayerAndByBlockChangeNothing()
        {
            Assert.Equal("ByAci 7 white C3000007", Said(new LayerTableRecord().Color));
            ObjectId id = AddedLayer("a", l => l.Color = Aci(3));

            foreach (Color nothing in new[] { new Color(), Aci(0), Aci(256), Of(ColorMethod.ByBlock) })
            {
                Write(id, o => ((LayerTableRecord)o).Color = nothing);
            }

            Assert.Equal("ByAci 3 green C3000003", Read(id, o => Said(((LayerTableRecord)o).Color)));
            Write(id, o => ((LayerTableRecord)o).Color = Color.FromRgb(10, 20, 30));
            Write(id, o => ((LayerTableRecord)o).IsOff = true);
            Assert.Equal("ByColor 168 10,20,30 C20A141E", Read(id, o => Said(((LayerTableRecord)o).Color)));
            Assert.Equal(unchecked((int)0xC20A141E), Read(id, o => ((LayerTableRecord)o).EntityColor.TrueColor));
            Assert.Equal(
                ErrorStatus.InvalidInput,
                Assert.Throws<Exception>(() => new LayerTableRecord().Color = Of(ColorMethod.Foreground)).ErrorStatus
            );
            Assert.Throws<NullReferenceException>(() => new LayerTableRecord().Color = null);
        }

        [Fact]
        public void ALayersTransparency_IsByLayerUntilSet_AndKeepsByBlockAndSolid()
        {
            ObjectId id = AddedLayer("a");
            Assert.True(Read(id, o => ((LayerTableRecord)o).Transparency.IsByLayer));

            foreach (
                Transparency value in new[]
                {
                    new Transparency((byte)127),
                    new Transparency((byte)255),
                    new Transparency(TransparencyMethod.ByBlock),
                    new Transparency((byte)0),
                    new Transparency(TransparencyMethod.ByLayer),
                }
            )
            {
                Write(id, o => ((LayerTableRecord)o).Transparency = value);
                Assert.Equal(value, Read(id, o => ((LayerTableRecord)o).Transparency));
            }

            Assert.Equal(
                ErrorStatus.InvalidInput,
                Assert
                    .Throws<Exception>(() =>
                        new LayerTableRecord().Transparency = new Transparency(TransparencyMethod.ErrorValue)
                    )
                    .ErrorStatus
            );
        }

        // The colours are refused as AutoCAD 2021 refuses them; it takes an alpha of 0, which the library does not
        // (Differences).
        [Fact]
        public void TheCurrentColorAndTransparency_AreReadBack_AndWhatCannotBeKeptIsRefused()
        {
            Assert.Equal("ByLayer 256 BYLAYER C0000000", Said(Db.Cecolor));
            Assert.True(Db.Cetransparency.IsByLayer);

            foreach (Color color in new[] { Aci(1), Aci(0), Color.FromRgb(10, 20, 30), new Color() })
            {
                Db.Cecolor = color;
                Assert.Equal(color, Db.Cecolor);
            }

            foreach (Color refused in new[] { Aci(257), Aci(-3), Of(ColorMethod.None), Of(ColorMethod.LayerOff) })
            {
                Assert.Equal(ErrorStatus.OutOfRange, Assert.Throws<Exception>(() => Db.Cecolor = refused).ErrorStatus);
            }

            Assert.Throws<NullReferenceException>(() => Db.Cecolor = null);
            Db.Cetransparency = new Transparency(TransparencyMethod.ByBlock);
            Assert.True(Db.Cetransparency.IsByBlock);
            Assert.Equal(
                ErrorStatus.InvalidInput,
                Assert.Throws<Exception>(() => Db.Cetransparency = new Transparency((byte)0)).ErrorStatus
            );
        }

        [Fact]
        public void UTakesBackTheColorsAsOneStepOfTheCommand()
        {
            ObjectId line = Added(NewLine());
            ObjectId layer = AddedLayer("a");
            string before = StateButTheSeed();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                ((Entity)tr.GetObject(line, OpenMode.ForWrite)).Color = Color.FromRgb(10, 20, 30);
                ((Entity)tr.GetObject(line, OpenMode.ForWrite)).Transparency = new Transparency((byte)50);
                ((LayerTableRecord)tr.GetObject(layer, OpenMode.ForWrite)).Color = Aci(2);
                ((LayerTableRecord)tr.GetObject(layer, OpenMode.ForWrite)).Transparency = new Transparency((byte)50);
                tr.Commit();
            }

            Assert.True(Document.Undo());

            Assert.Equal(before, StateButTheSeed());
        }

        [Fact]
        public void UTakesBackTheCurrentColorAndTransparency()
        {
            Added(NewLine());
            string before = StateButTheSeed();

            Db.Cecolor = Color.FromRgb(10, 20, 30);
            Db.Cetransparency = new Transparency((byte)50);
            Assert.True(Document.Undo());
            Assert.True(Document.Undo());

            Assert.True(Db.Cecolor.IsByLayer && Db.Cetransparency.IsByLayer);
            Assert.Equal(before, StateButTheSeed());
        }

        // A color of a book, as a drawing of AutoCAD has one: the names are kept, go to what the color is given to, and are
        // written in the file.
        [Fact]
        public void ABooksColor_KeepsItsNames_WhereverItIsGiven()
        {
            const string Book = "PANTONE+ Solid Coated";
            const string Name = "PANTONE Yellow C";
            var from = new DxfDatabase("AC1032");
            var yellow = new DxfLayerTableRecord { Name = "book" };
            from.LayerTable.Add(yellow);
            yellow.Color = DxfDatabase
                .Parse(
                    "0\nSECTION\n2\nENTITIES\n0\nLINE\n8\n0\n62\n40\n420\n16702720\n430\n"
                        + Book
                        + "$"
                        + Name
                        + "\n10\n0\n20\n0\n11\n1\n21\n0\n0\nENDSEC\n0\nEOF\n"
                )
                .ModelSpace.Single()
                .Color;
            string file = Path.Combine(Path.GetTempPath(), "mgd-book-" + Guid.NewGuid().ToString("N") + ".dwg");

            try
            {
                Color color;

                using (var source = new Database(false, true))
                {
                    DatabaseServices.Database.Of(CadDocument.From(from)).SaveAs(file, DwgVersion.AC1032);
                    source.ReadDwgFile(file, FileShare.Read, true, null);
                    using Transaction tr = source.TransactionManager.StartTransaction();
                    var table = (LayerTable)tr.GetObject(source.LayerTableId, OpenMode.ForRead);
                    color = ((LayerTableRecord)tr.GetObject(table["book"], OpenMode.ForRead)).Color;
                }

                Assert.Equal((Book, Name, Name), (color.BookName, color.ColorName, color.ColorNameForDisplay));
                Assert.Equal(
                    (Name, Book + "$" + Name, 38),
                    (color.ToString(), color.DictionaryKey, color.DictionaryKeyLength)
                );
                Assert.True(color.HasBookName && color.HasColorName);
                Assert.Equal("ByColor 40 " + Name + " C2FEDD00", Said(color));
                Assert.NotEqual(Color.FromRgb(color.Red, color.Green, color.Blue), color);
                Assert.Equal(1, color.CompareTo(Color.FromRgb(color.Red, color.Green, color.Blue)));
                Assert.Equal(color, color.Clone());

                Db.Cecolor = color;
                ObjectId current = Added(NewLine());
                Line line = NewLine();
                line.Color = color;
                ObjectId own = Added(line);
                ObjectId layer = AddedLayer("yellow", l => l.Color = color);

                Assert.Equal(color, Db.Cecolor);
                Assert.Equal(color, Read(current, o => ((Entity)o).Color));
                Assert.Equal(color, Read(own, o => ((Entity)o).Color));
                Assert.Equal(color, Read(layer, o => ((LayerTableRecord)o).Color));

                Db.SaveAs(file, DwgVersion.AC1032);
                using var back = new Database(false, true);
                back.ReadDwgFile(file, FileShare.Read, true, null);
                using Transaction reading = back.TransactionManager.StartTransaction();
                Assert.All(ModelSpaceOf(reading, back, OpenMode.ForRead).Cast<ObjectId>(), id =>
                    Assert.Equal(color, ((Entity)reading.GetObject(id, OpenMode.ForRead)).Color)
                );
                var layers = (LayerTable)reading.GetObject(back.LayerTableId, OpenMode.ForRead);
                Assert.Equal(color, ((LayerTableRecord)reading.GetObject(layers["yellow"], OpenMode.ForRead)).Color);

                // A plain color given in its place takes the names out.
                Write(own, o => ((Entity)o).Color = Color.FromRgb(color.Red, color.Green, color.Blue));
                Assert.Equal(string.Empty, Read(own, o => ((Entity)o).Color.ColorName));
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Theory]
        [InlineData(typeof(Interval))]
        [InlineData(typeof(Point3dCollection))]
        [InlineData(typeof(Plane))]
        [InlineData(typeof(BoundedPlane))]
        public void WhatAutoCadDerivesFromDisposableWrapper_DoesSoHere(Type type)
        {
            Assert.True(typeof(DisposableWrapper).IsAssignableFrom(type));
        }

        [Fact]
        public void ADisposedRangeOrList_SaysSo()
        {
            var range = new Interval(1, 4, 0.25);
            var points = new Point3dCollection();

            range.Dispose();
            points.Dispose();

            Assert.True(range.IsDisposed && points.IsDisposed);
            Assert.Throws<ObjectDisposedException>(() => range.LowerBound);
            Assert.Throws<NullReferenceException>(() => points.Count);
        }
    }
}
