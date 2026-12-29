using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;
using ErrorStatus = OpenCAD2D.Runtime.ErrorStatus;
using Exception = OpenCAD2D.Runtime.Exception;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// Images, wipeouts, underlays and OLE frames as AutoCAD 2021 answers, measured in accoreconsole by a probe of the same
    /// calls.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ImageUnderlayTests : Drawings
    {
        private readonly List<string> _written = new List<string>();

        public override void Dispose()
        {
            _written.ForEach(File.Delete);
            base.Dispose();
        }

        // A red picture of 40 by 20 pixels, written where the test needs one.
        private string Picture()
        {
            var raw = new MemoryStream();

            using (var packed = new ZLibStream(raw, CompressionMode.Compress, true))
            {
                for (int row = 0; row < 20; row++)
                {
                    packed.WriteByte(0);

                    for (int column = 0; column < 40; column++)
                    {
                        packed.Write(new byte[] { 200, 30, 30 }, 0, 3);
                    }
                }
            }

            var file = new MemoryStream();
            file.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            Chunk(file, "IHDR", new byte[] { 0, 0, 0, 40, 0, 0, 0, 20, 8, 2, 0, 0, 0 });
            Chunk(file, "IDAT", raw.ToArray());
            Chunk(file, "IEND", Array.Empty<byte>());
            string path = Path.Combine(Path.GetTempPath(), "m12-" + Guid.NewGuid().ToString("N") + ".png");
            File.WriteAllBytes(path, file.ToArray());
            _written.Add(path);
            return path;
        }

        private static void Chunk(Stream file, string kind, byte[] data)
        {
            byte[] body = System.Text.Encoding.ASCII.GetBytes(kind).Concat(data).ToArray();
            uint crc = 0xFFFFFFFFu;

            foreach (byte b in body)
            {
                crc ^= b;

                for (int k = 0; k < 8; k++)
                {
                    crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
                }
            }

            var word = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
            file.Write(word);
            file.Write(body);
            BinaryPrimitives.WriteUInt32BigEndian(word, ~crc);
            file.Write(word);
        }

        private static Point2dCollection Points(params double[] xy)
        {
            var points = new Point2dCollection();

            for (int i = 0; i < xy.Length; i += 2)
            {
                points.Add(new Point2d(xy[i], xy[i + 1]));
            }

            return points;
        }

        private static CoordinateSystem3d Frame(double x, double y, double width, double height) =>
            new CoordinateSystem3d(new Point3d(x, y, 0), new Vector3d(width, 0, 0), new Vector3d(0, height, 0));

        // The way tools attach a picture.
        private (ObjectId Definition, ObjectId Image) Attached(string path)
        {
            ObjectId dictionaryId = RasterImageDef.GetImageDictionary(Db);

            if (dictionaryId.IsNull)
            {
                dictionaryId = RasterImageDef.CreateImageDictionary(Db);
            }

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var dictionary = (DBDictionary)tr.GetObject(dictionaryId, OpenMode.ForWrite);
            var definition = new RasterImageDef { SourceFileName = path };
            definition.Load();
            ObjectId definitionId = dictionary.SetAt(RasterImageDef.SuggestName(dictionary, path), definition);
            tr.AddNewlyCreatedDBObject(definition, true);
            var image = new RasterImage { ImageDefId = definitionId };
            image.Orientation = Frame(10, 20, 100, 50);
            Space(tr, Db, OpenMode.ForWrite).AppendEntity(image);
            tr.AddNewlyCreatedDBObject(image, true);
            image.AssociateRasterDef(definition);
            tr.Commit();
            return (definitionId, image.ObjectId);
        }

        [Fact]
        public void AnImageIsAttachedByItsDefinition()
        {
            string path = Picture();
            (ObjectId definitionId, ObjectId imageId) = Attached(path);
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var image = (RasterImage)tr.GetObject(imageId, OpenMode.ForRead);
            var definition = (RasterImageDef)tr.GetObject(definitionId, OpenMode.ForRead);

            Assert.Equal(definitionId, image.ImageDefId);
            Assert.Equal(new Vector2d(40, 20), definition.Size);
            Assert.Equal(0.025, definition.ResolutionMMPerPixel.X, 9);
            Assert.True(definition.IsLoaded);
            Assert.Equal(1, definition.GetEntityCount(out bool locked));
            Assert.False(locked);
            Assert.Equal(100.0, image.Width, 9);
            Assert.Equal(50.0, image.Height, 9);
            Assert.Equal(40.0, image.ImageWidth, 9);
            Assert.Equal(new Point3d(110, 70, 0), image.Position);
            Assert.Equal(new Vector2d(100, 100), image.Scale);
            Assert.Equal(5, image.GetClipBoundary().Count);
            Assert.Equal(new Point2d(-0.5, -0.5), image.GetClipBoundary()[0]);
            Assert.Equal(Path.GetFileNameWithoutExtension(path), image.Name);
            Matrix3d pixels = image.PixelToModelTransform;
            Assert.Equal(2.5, pixels[0, 0], 9);
            Assert.Equal(11.25, pixels[0, 3], 9);
            Assert.Equal(68.75, pixels[1, 3], 9);
            var names = (DBDictionary)tr.GetObject(RasterImageDef.GetImageDictionary(Db), OpenMode.ForRead);
            Assert.Equal(Path.GetFileNameWithoutExtension(path) + "_1", RasterImageDef.SuggestName(names, path));
        }

        [Fact]
        public void TheClipAndTheBrightnessOfAnImage()
        {
            (_, ObjectId imageId) = Attached(Picture());
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var image = (RasterImage)tr.GetObject(imageId, OpenMode.ForWrite);

            image.Brightness = 60;
            image.SetClipBoundary(ClipBoundaryType.Poly, Points(1, 1, 30, 1, 20, 15, 1, 1));
            Point3dCollection shown = image.GetVertices();

            Assert.Equal(60, image.Brightness);
            Assert.Equal(ClipBoundaryType.Poly, image.ClipBoundaryType);
            Assert.Equal(13.75, shown[0].X, 9);
            Assert.Equal(66.25, shown[0].Y, 9);
            Assert.Equal(ErrorStatus.InvalidInput, Assert.Throws<Exception>(() => image.Brightness = 101).ErrorStatus);
            Assert.Equal(
                ErrorStatus.InvalidInput,
                Assert
                    .Throws<Exception>(() => image.SetClipBoundary(ClipBoundaryType.Rectangle, Points(1, 2, 20, 10)))
                    .ErrorStatus
            );
            Assert.Equal(
                ErrorStatus.InvalidInput,
                Assert
                    .Throws<Exception>(() => image.SetClipBoundary(ClipBoundaryType.Poly, Points(1, 1, 30, 1, 20, 15)))
                    .ErrorStatus
            );
            image.SetClipBoundaryToWholeImage();
            Assert.Equal(ClipBoundaryType.Rectangle, image.ClipBoundaryType);
        }

        [Fact]
        public void APictureThatIsNotThere_IsFileAccessErr()
        {
            var definition = new RasterImageDef();

            var refused = Assert.Throws<Exception>(() => definition.SourceFileName = "C:\\no\\such.png");

            Assert.Equal(ErrorStatus.FileAccessErr, refused.ErrorStatus);
            Assert.Equal(string.Empty, definition.SourceFileName);
            Assert.False(definition.IsLoaded);
            Assert.Equal(50, new RasterImage().Brightness);
        }

        [Fact]
        public void UTakesTheImageBack()
        {
            string path = Picture();
            string before = StateButTheSeed();
            RasterImageDef.CreateImageDictionary(Db);
            string made = StateButTheSeed();
            (_, ObjectId imageId) = Attached(path);

            Assert.True(Document.Undo());
            Assert.Equal(made, StateButTheSeed());
            Assert.NotEqual(before, made);
            Assert.True(imageId.IsErased);
        }

        [Fact]
        public void AWipeoutIsGivenItsArea()
        {
            var wipeout = new Wipeout();
            wipeout.SetFrom(Points(0, 0, 10, 0, 10, 5, 0, 0), Vector3d.ZAxis);
            ObjectId id = Append(Db, wipeout);
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var read = (Wipeout)tr.GetObject(id, OpenMode.ForRead);

            Assert.True(read.HasFrame);
            Assert.Equal(10.0, read.GeometricExtents.MaxPoint.X, 9);
            Assert.Equal(5.0, read.GeometricExtents.MaxPoint.Y, 9);
            Assert.Equal(ClipBoundaryType.Poly, read.ClipBoundaryType);
            Assert.Equal(
                ErrorStatus.NullExtents,
                Assert
                    .Throws<Exception>(() => new Wipeout().SetFrom(Points(0, 0, 10, 0, 0, 0), Vector3d.ZAxis))
                    .ErrorStatus
            );

            var open = new Wipeout();
            open.SetFrom(Points(0, 0, 10, 0, 10, 5), Vector3d.ZAxis);
            Assert.Equal(10.0, open.GeometricExtents.MaxPoint.X, 9);
            Assert.Equal(ClipBoundaryType.Invalid, new RasterImage().ClipBoundaryType);
            Assert.Equal(ErrorStatus.NotApplicable, Assert.Throws<Exception>(() => read.GetPlane()).ErrorStatus);
        }

        [Fact]
        public void APdfPageIsAttachedAndItsLookSet()
        {
            string path = Picture();
            var definition = new PdfDefinition { SourceFileName = path, ItemName = "1" };
            ObjectId id;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var root = (DBDictionary)tr.GetObject(Db.NamedObjectsDictionaryId, OpenMode.ForWrite);
                var pages = new DBDictionary();
                root.SetAt(UnderlayDefinition.GetDictionaryKey(typeof(PdfDefinition)), pages);
                tr.AddNewlyCreatedDBObject(pages, true);
                ObjectId definitionId = pages.SetAt("sheet - 1", definition);
                tr.AddNewlyCreatedDBObject(definition, true);
                var reference = new PdfReference { DefinitionId = definitionId };
                Space(tr, Db, OpenMode.ForWrite).AppendEntity(reference);
                tr.AddNewlyCreatedDBObject(reference, true);
                reference.Position = new Point3d(50, 0, 0);
                reference.ScaleFactors = new Scale3d(2);
                reference.Contrast = 50;
                reference.Contrast = 101;
                reference.Fade = 30;
                reference.Monochrome = true;
                reference.SetClipBoundary(new[] { new Point2d(1, 1), new Point2d(4, 5) });
                tr.Commit();
                id = reference.ObjectId;
            }

            using Transaction read = Db.TransactionManager.StartTransaction();
            var found = (PdfReference)read.GetObject(id, OpenMode.ForRead);
            Assert.Equal(50, found.Contrast);
            Assert.Equal(30, found.Fade);
            Assert.True(found.Monochrome);
            Assert.True(found.IsClipped);
            Assert.Equal("1", found.NameOfSheet);
            Assert.Equal(path, found.Path);
            Assert.Equal("sheet - 1", found.Name);
            Assert.Equal(2, found.GetClipBoundary().Length);
            Assert.Equal(new Point3d(50, 0, 0), found.Position);
        }

        [Fact]
        public void AnOleFrameIsReadMovedAndErased()
        {
            var frame = new DxfOle2Frame(File.ReadAllBytes(Picture()));
            Document.Database.ModelSpace.AppendEntity(frame);
            ObjectId id = Db.IdOf(frame);
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var read = Assert.IsType<Ole2Frame>(tr.GetObject(id, OpenMode.ForWrite));

            double width = read.WcsWidth;
            double left = read.Location.X;
            read.TransformBy(Matrix3d.Displacement(new Vector3d(5, 0, 0)));

            Assert.Equal(width, read.WcsWidth, 9);
            Assert.Equal(left + 5, read.Location.X, 9);
            Assert.Equal(Ole2Frame.ItemType.Static, read.Type);
            read.Erase();
            Assert.True(read.IsErased);
        }

        [Fact]
        public void ImagesWipeoutsAndUnderlaysAreSavedAndReadBack()
        {
            Attached(Picture());
            var wipeout = new Wipeout();
            wipeout.SetFrom(Points(0, 0, 10, 0, 10, 5, 0, 0), Vector3d.ZAxis);
            Append(Db, wipeout);

            foreach (string version in new[] { "AC1015", "AC1024", "AC1032" })
            {
                var stream = new MemoryStream();
                Document.Database.Save(stream, version);
                stream.Position = 0;
                DxfDatabase read = DxfDatabase.Open(stream);

                DxfRasterImage image = read.ModelSpace.OfType<DxfRasterImage>().Single(i => i is not DxfWipeout);
                Assert.Equal(100.0, image.Width, 9);
                Assert.NotNull(image.ImageDef);
                Assert.Single(read.ModelSpace.OfType<DxfWipeout>());
            }
        }
    }
}
