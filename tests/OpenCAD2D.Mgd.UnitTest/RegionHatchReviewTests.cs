using System;
using System.IO;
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
    /// <summary>What the review of regions, hatches, MPolygons and images found, with AutoCAD 2021's answers.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class RegionHatchReviewTests : Drawings
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "m12review" + Guid.NewGuid().ToString("N"));

        public override void Dispose()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }

            base.Dispose();
        }

        private static Polyline Box(double x, double y, double w, double h)
        {
            var box = new Polyline();
            double[] xy = { x, y, x + w, y, x + w, y + h, x, y + h };

            for (int i = 0; i < 4; i++)
            {
                box.AddVertexAt(i, new Point2d(xy[2 * i], xy[2 * i + 1]), 0, 0, 0);
            }

            box.Closed = true;
            return box;
        }

        private static Region Made(double x, double y)
        {
            var set = new DBObjectCollection();
            set.Add(Box(x, y, 10, 10));
            return (Region)Region.CreateFromCurves(set)[0];
        }

        private static Region Open(Transaction tr, ObjectId id) => (Region)tr.GetObject(id, OpenMode.ForWrite, true);

        [Fact]
        public void ARegionABooleanLeftEmpty_IsUnitedAgain()
        {
            ObjectId a = Append(Db, Made(0, 0));
            ObjectId c = Append(Db, Made(100, 0));

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Region first = Open(tr, a);
                first.BooleanOperation(BooleanOperationType.BoolIntersect, Open(tr, c));
                Assert.True(first.IsNull);

                first.BooleanOperation(BooleanOperationType.BoolUnite, Made(200, 0));

                Assert.False(first.IsNull);
                Assert.Equal(100.0, first.Area, 9);
                tr.Commit();
            }

            Assert.False(a.IsErased);
            Assert.True(Document.Undo());
            Assert.Equal(0.0, Read<Region>(Db, a, r => r).GeometricExtents.MinPoint.X, 6);
            Assert.False(c.IsErased);
        }

        [Fact]
        public void AfterAnAbortOfAUnion_TheOtherIsWholeWhenItIsErasedOrCopied()
        {
            ObjectId a = Append(Db, Made(0, 0));
            ObjectId b = Append(Db, Made(5, 5));

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Open(tr, a).BooleanOperation(BooleanOperationType.BoolUnite, Open(tr, b));
                tr.Abort();
            }

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Region other = Open(tr, b);
                Assert.False(((Region)other.Clone()).IsNull);
                other.Erase();
                Assert.False(other.IsNull);
                Assert.Equal(100.0, other.Area, 9);
                tr.Commit();
            }
        }

        [Fact]
        public void AfterUOfAUnion_TheOtherErasedByTheToolIsNotEmpty_AndRedoEmptiesIt()
        {
            ObjectId a = Append(Db, Made(0, 0));
            ObjectId b = Append(Db, Made(5, 5));

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Open(tr, a).BooleanOperation(BooleanOperationType.BoolUnite, Open(tr, b));
                tr.Commit();
            }

            Assert.True(Document.Undo());
            Assert.True(Document.Redo());
            Assert.True(b.IsErased);
            Assert.True(Read<Region>(Db, b, r => r).IsNull);
            Assert.Equal(175.0, Read<Region>(Db, a, r => r).Area, 9);
            Assert.True(Document.Undo());

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Region other = Open(tr, b);
                other.Erase();
                Assert.False(other.IsNull);
                tr.Commit();
            }
        }

        [Fact]
        public void UnionThenIntersectionWithNothingInOneTransaction_Commits()
        {
            ObjectId a = Append(Db, Made(0, 0));
            ObjectId b = Append(Db, Made(5, 5));
            ObjectId c = Append(Db, Made(100, 0));

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Region first = Open(tr, a);
                Region second = Open(tr, b);
                first.BooleanOperation(BooleanOperationType.BoolUnite, second);
                second.Erase();
                second.Dispose();
                first.BooleanOperation(BooleanOperationType.BoolIntersect, Open(tr, c));
                first.BooleanOperation(BooleanOperationType.BoolUnite, Made(200, 0));
                tr.Commit();
            }

            Assert.Equal(100.0, Read<Region>(Db, a, r => r).Area, 9);
        }

        [Fact]
        public void AfterUOfAnIntersectionWithNothing_ARegionErasedByTheToolIsWhole()
        {
            ObjectId a = Append(Db, Made(0, 0));
            ObjectId c = Append(Db, Made(100, 0));
            string before = StateButTheSeed();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Open(tr, a).BooleanOperation(BooleanOperationType.BoolIntersect, Open(tr, c));
                tr.Commit();
            }

            Assert.True(Document.Undo());
            Assert.Equal(before, StateButTheSeed());

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                foreach (ObjectId id in new[] { a, c })
                {
                    Region region = Open(tr, id);
                    region.Erase();
                    Assert.False(region.IsNull);
                    Assert.Equal(100.0, region.Area, 9);
                }

                tr.Commit();
            }
        }

        private static int Followers(Database db, ObjectId boundary)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            return ((Entity)tr.GetObject(boundary, OpenMode.ForRead)).GetPersistentReactorIds().Count;
        }

        [Theory]
        [InlineData("append")]
        [InlineData("remove loop")]
        [InlineData("remove ids")]
        [InlineData("erase")]
        public void WhatAHatchFollows_IsTakenBackByAnAbortAndByU(string what)
        {
            ObjectId outer = Append(Db, Box(0, 0, 100, 100));
            ObjectId inner = Append(Db, Box(10, 10, 20, 20));
            var hatch = new Hatch();
            hatch.SetHatchPattern(HatchPatternType.PreDefined, "ANSI31");
            ObjectId id = Append(Db, hatch);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var made = (Hatch)tr.GetObject(id, OpenMode.ForWrite);
                made.Associative = true;
                made.AppendLoop(HatchLoopTypes.External, new ObjectIdCollection { outer });
                made.EvaluateHatch(true);
                tr.Commit();
            }

            string before = StateButTheSeed();

            void Act(bool commit)
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                var made = (Hatch)tr.GetObject(id, OpenMode.ForWrite);

                switch (what)
                {
                    case "append":
                        made.AppendLoop(HatchLoopTypes.Default, new ObjectIdCollection { inner });
                        break;
                    case "remove loop":
                        made.RemoveLoopAt(0);
                        break;
                    case "remove ids":
                        made.RemoveAssociatedObjectIds();
                        break;
                    default:
                        made.Erase();
                        break;
                }

                if (commit)
                {
                    tr.Commit();
                }
            }

            Act(false);
            Assert.Equal(before, StateButTheSeed());
            Act(true);
            string done = StateButTheSeed();
            Assert.True(Document.Undo());
            Assert.Equal(before, StateButTheSeed());
            Assert.True(Document.Redo());
            Assert.Equal(done, StateButTheSeed());
        }

        [Theory]
        [InlineData("definition")]
        [InlineData("resolution")]
        [InlineData("erase")]
        public void WhatIsSetOfAnImagesDefinition_IsTakenBackByU(string what)
        {
            ObjectId definition = Definition();
            ObjectId image = Append(Db, new RasterImage { ImageDefId = definition });
            var other = new RasterImageDef { SourceFileName = Picture() };

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var images = (DBDictionary)tr.GetObject(RasterImageDef.GetImageDictionary(Db), OpenMode.ForWrite);
                images.SetAt("two", other);
                tr.AddNewlyCreatedDBObject(other, true);
                tr.Commit();
            }

            string before = StateButTheSeed();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var shown = (RasterImage)tr.GetObject(image, OpenMode.ForWrite);
                var first = (RasterImageDef)tr.GetObject(definition, OpenMode.ForWrite);

                if (what == "definition")
                {
                    shown.ImageDefId = other.ObjectId;
                }
                else if (what == "resolution")
                {
                    first.ResolutionMMPerPixel = new Vector2d(2, 2);
                }
                else
                {
                    shown.Erase();
                }

                tr.Commit();
            }

            string done = StateButTheSeed();
            Assert.NotEqual(before, done);
            Assert.True(Document.Undo());
            Assert.Equal(before, StateButTheSeed());
            Assert.True(Document.Redo());
            Assert.Equal(done, StateButTheSeed());
        }

        [Fact]
        public void ARegionClonedIntoAnOlderDrawing_IsMadeForIt_AndARevivedOneIsSaved()
        {
            ObjectId a = Append(Db, Made(0, 0));
            ObjectId c = Append(Db, Made(100, 0));

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Region first = Open(tr, a);
                first.BooleanOperation(BooleanOperationType.BoolIntersect, Open(tr, c));
                first.BooleanOperation(BooleanOperationType.BoolUnite, Made(200, 0));
                tr.Commit();
            }

            foreach (string version in new[] { "AC1024", "AC1032" })
            {
                var stream = new MemoryStream();
                Document.Database.Save(stream, version);
                stream.Position = 0;
                var region = Assert.IsType<DxfUnknownEntity>(Assert.Single(DxfDatabase.Open(stream).ModelSpace));
                Assert.Equal(100.0, region.GetRegionShape().Area, 6);
            }

            var old = DatabaseServices.Database.Of(CadDocument.From(new DxfDatabase("AC1027")));
            Entity copy;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                copy = (Entity)((Region)tr.GetObject(a, OpenMode.ForRead)).Clone();
            }

            Assert.Equal(100.0, Read<Region>(old, Append(old, copy), r => r).Area, 9);
        }

        [Theory]
        [InlineData("new")]
        [InlineData("moved")]
        [InlineData("resident")]
        [InlineData("never given")]
        public void ACopyOfASolidHatch_KeepsItsPatternsName(string how)
        {
            var hatch = new Hatch();

            if (how == "never given")
            {
                Assert.Equal(string.Empty, ((Hatch)hatch.Clone()).PatternName);
                return;
            }

            hatch.SetHatchPattern(HatchPatternType.PreDefined, "SOLID");

            if (how == "resident")
            {
                Append(Db, hatch);
            }

            using Transaction tr = Db.TransactionManager.StartTransaction();
            Hatch from = how == "resident" ? (Hatch)tr.GetObject(hatch.ObjectId, OpenMode.ForRead) : hatch;
            var copy = (Hatch)(
                how == "moved" ? from.GetTransformedCopy(Matrix3d.Displacement(new Vector3d(1, 0, 0))) : from.Clone()
            );

            Assert.Equal("SOLID", copy.PatternName);
            Assert.True(copy.IsSolidFill);
            Assert.Equal(HatchPatternType.PreDefined, copy.PatternType);
        }

        private string Picture()
        {
            Directory.CreateDirectory(_folder);
            string file = Path.Combine(_folder, "pic.bmp");
            var bytes = new byte[54 + 16];
            var write = new BinaryWriter(new MemoryStream(bytes));
            write.Write((ushort)0x4D42);
            write.Write(bytes.Length);
            write.Write(0);
            write.Write(54);
            write.Write(40);
            write.Write(2);
            write.Write(2);
            write.Write((ushort)1);
            write.Write((ushort)24);
            File.WriteAllBytes(file, bytes);
            return file;
        }

        private ObjectId Definition()
        {
            var definition = new RasterImageDef { SourceFileName = Picture() };
            ObjectId dictionary = RasterImageDef.CreateImageDictionary(Db);
            using Transaction tr = Db.TransactionManager.StartTransaction();
            ((DBDictionary)tr.GetObject(dictionary, OpenMode.ForWrite)).SetAt("pic", definition);
            tr.AddNewlyCreatedDBObject(definition, true);
            tr.Commit();
            return definition.ObjectId;
        }

        [Fact]
        public void APictureNamedFromTheDrawingsFolder_IsReadThere()
        {
            string file = Picture();
            string drawing = Path.Combine(_folder, "drawing.dwg");
            Db.SaveAs(drawing, DwgVersion.AC1032);
            using var side = new DatabaseServices.Database(false, true);
            side.ReadDwgFile(drawing, FileOpenMode.OpenForReadAndAllShare, false, null);
            HostApplicationServices.WorkingDatabase = side;

            var definition = new RasterImageDef { SourceFileName = ".\\pic.bmp" };
            definition.Load();

            Assert.Equal(".\\pic.bmp", definition.SourceFileName);
            Assert.Equal(file, definition.ActiveFileName);
            Assert.True(definition.IsLoaded);
            Assert.Equal(2.0, definition.Size.X, 9);
        }

        [Fact]
        public void ACopyOfAnImage_KeepsItsDefinition()
        {
            ObjectId definition = Definition();
            var image = new RasterImage { ImageDefId = definition };

            Assert.Equal(definition, ((RasterImage)image.Clone()).ImageDefId);

            Append(Db, image);
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var resident = (RasterImage)tr.GetObject(image.ObjectId, OpenMode.ForRead);
            var copy = (RasterImage)resident.Clone();
            var moved = (RasterImage)resident.GetTransformedCopy(Matrix3d.Displacement(new Vector3d(5, 0, 0)));

            Assert.Equal(definition, copy.ImageDefId);
            Assert.Equal(definition, moved.ImageDefId);
            Space(tr, Db, OpenMode.ForWrite).AppendEntity(copy);
            tr.AddNewlyCreatedDBObject(copy, true);
            Assert.Equal(definition, copy.ImageDefId);
        }

        [Fact]
        public void ACopyOfAnUnderlay_KeepsItsDefinition_AndUTakesBackThePathSetThroughIt()
        {
            var definition = new PdfDefinition { SourceFileName = "first.pdf", ItemName = "1" };

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var root = (DBDictionary)tr.GetObject(Db.NamedObjectsDictionaryId, OpenMode.ForWrite);
                var sheets = new DBDictionary();
                root.SetAt("ACAD_PDFDEFINITIONS", sheets);
                tr.AddNewlyCreatedDBObject(sheets, true);
                sheets.SetAt("sheet", definition);
                tr.AddNewlyCreatedDBObject(definition, true);
                tr.Commit();
            }

            var underlay = new PdfReference { DefinitionId = definition.ObjectId };
            Assert.Equal(definition.ObjectId, ((PdfReference)underlay.Clone()).DefinitionId);
            ObjectId id = Append(Db, underlay);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var resident = (PdfReference)tr.GetObject(id, OpenMode.ForWrite);
                Assert.Equal(definition.ObjectId, ((PdfReference)resident.Clone()).DefinitionId);
                resident.Path = "second.pdf";
                tr.Commit();
            }

            Assert.Equal("second.pdf", Read<PdfDefinition>(Db, definition.ObjectId, d => d).SourceFileName);
            Assert.True(Document.Undo());
            Assert.Equal("first.pdf", Read<PdfDefinition>(Db, definition.ObjectId, d => d).SourceFileName);
            Assert.True(Document.Redo());
            Assert.Equal("second.pdf", Read<PdfDefinition>(Db, definition.ObjectId, d => d).SourceFileName);
        }

        [Fact]
        public void TheNameGivenToAnImagesDefinition_IsTakenBackByU()
        {
            ObjectId id = Append(Db, new RasterImage { ImageDefId = Definition() });

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                ((RasterImage)tr.GetObject(id, OpenMode.ForWrite)).Name = "other";
                tr.Commit();
            }

            Assert.Equal("other", Read<RasterImage>(Db, id, i => i).Name);
            Assert.True(Document.Undo());
            Assert.Equal("pic", Read<RasterImage>(Db, id, i => i).Name);
            Assert.True(Document.Redo());
            Assert.Equal("other", Read<RasterImage>(Db, id, i => i).Name);
        }

        [Theory]
        [InlineData("mpolygon")]
        [InlineData("region of nothing")]
        [InlineData("image of no picture")]
        [InlineData("underlay of no sheet")]
        public void WhatIsNotAppended_DoesNotTakeAnothersPlaceEither(string what)
        {
            Entity made = what switch
            {
                "mpolygon" => new MPolygon(),
                "region of nothing" => new Region(),
                "image of no picture" => new RasterImage(),
                _ => new PdfReference(),
            };
            ObjectId id = Append(Db, NewLine(0));
            byte[] before = State();
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var line = (Line)tr.GetObject(id, OpenMode.ForWrite);
            // A transaction's object is not handed over; one opened by itself is.
            tr.Commit();
            Assert.Equal(before, State());
#pragma warning disable CS0618
            var opened = (Line)id.Open(OpenMode.ForWrite);
#pragma warning restore CS0618

            var refused = Assert.Throws<Exception>(() => opened.HandOverTo(made, false, false));

            Assert.Contains(refused.ErrorStatus, new[] { ErrorStatus.NotImplementedYet, ErrorStatus.NotApplicable });
            opened.Close();
            Assert.Equal(before, State());
        }

        [Fact]
        public void ARegionMadeForANewerDrawing_TakesAPlaceInAnOlderOne()
        {
            var old = DatabaseServices.Database.Of(CadDocument.From(new DxfDatabase("AC1027")));
            ObjectId id = Append(old, NewLine(0));
#pragma warning disable CS0618
            var opened = (Line)id.Open(OpenMode.ForWrite);
#pragma warning restore CS0618
            var region = Made(0, 0);

            opened.HandOverTo(region, false, false);
            region.Close();

            Assert.Equal(100.0, Read<Region>(old, id, r => r).Area, 9);
        }

        private static MPolygon Bulged()
        {
            var polygon = new MPolygon();
            Polyline box = Box(10, 20, 30, 40);
            box.SetBulgeAt(0, 0.5);
            polygon.AppendLoopFromBoundary(box, false, 1e-6);
            return polygon;
        }

        private static string Told(MPolygon polygon)
        {
            static string R(double v) =>
                (Math.Round(v, 4) + 0.0).ToString(System.Globalization.CultureInfo.InvariantCulture);
            MPolygonLoop loop = polygon.GetMPolygonLoopAt(0);
            Extents3d box = polygon.GeometricExtents;
            return $"n {R(polygon.Normal.X)} {R(polygon.Normal.Y)} {R(polygon.Normal.Z)} at {R(polygon.Elevation)} "
                + string.Join(
                    " ",
                    Enumerable
                        .Range(0, loop.Count - 1)
                        .Select(i => $"{R(loop[i].Vertex.X)},{R(loop[i].Vertex.Y)},{R(loop[i].Bulge)}")
                )
                + $" box {R(box.MinPoint.X)},{R(box.MinPoint.Y)},{R(box.MinPoint.Z)}"
                + $" {R(box.MaxPoint.X)},{R(box.MaxPoint.Y)},{R(box.MaxPoint.Z)}";
        }

        [Theory]
        [InlineData("aboutX90", "n 0 -1 0 at 0 10,20,0.5 40,20,0 40,60,0 10,60,0 box 10,0,12.5 40,0,60")]
        [InlineData("aboutX180", "n 0 0 -1 at 0 -10,-20,0.5 -40,-20,0 -40,-60,0 -10,-60,0 box 10,-60,0 40,-12.5,0")]
        [InlineData("turnedAboutY", "n 0 0 -1 at 0 10,20,0.5 40,20,0 40,60,0 10,60,0 box -40,12.5,0 -10,60,0")]
        [InlineData("mirrored", "n 0 0 1 at 0 -10,20,0 -10,60,0 -40,60,0 -40,20,0.5 box -40,12.5,0 -10,60,0")]
        [InlineData("up", "n 0 0 1 at 7 11,22,0.5 41,22,0 41,62,0 11,62,0 box 11,14.5,7 41,62,7")]
        public void AnMPolygonMoved_IsAsAutoCadsIs(string how, string told)
        {
            Matrix3d by = how switch
            {
                "aboutX90" => Matrix3d.Rotation(Math.PI / 2, Vector3d.XAxis, Point3d.Origin),
                "aboutX180" => Matrix3d.Rotation(Math.PI, Vector3d.XAxis, Point3d.Origin),
                "turnedAboutY" => Matrix3d.Mirroring(new Line3d(Point3d.Origin, new Point3d(0, 1, 0))),
                "mirrored" => Matrix3d.Mirroring(new Plane(Point3d.Origin, Vector3d.XAxis)),
                _ => Matrix3d.Displacement(new Vector3d(1, 2, 7)),
            };
            MPolygon moved = Bulged();
            moved.TransformBy(by);
            var copy = (MPolygon)Bulged().GetTransformedCopy(by);

            Assert.Equal(told, Told(moved));
            Assert.Equal(told, Told(copy));
            Assert.Single(moved.IsPointInsideMPolygon(new Point3d(25, 40, 0).TransformBy(by), 1e-6).Cast<int>());
        }

        private static Polyline Ring(params double[] xy)
        {
            var ring = new Polyline();

            for (int i = 0; i < xy.Length / 2; i++)
            {
                ring.AddVertexAt(i, new Point2d(xy[2 * i], xy[2 * i + 1]), 0, 0, 0);
            }

            ring.Closed = true;
            return ring;
        }

        [Theory]
        [InlineData(new double[] { 0, 0, 10, 0, 10, 0, 10, 10, 0, 10 })]
        [InlineData(new double[] { 0, 0, 10, 0, 10.0002, 0.0002, 10, 10, 0, 10 })]
        [InlineData(new double[] { 0, 0, 10, 0, 10, 10, 0, 10, 0.0001, 0.0001 })]
        public void CornersNearerThanTheTolerance_AreOneInAnMPolygonsLoop(double[] corners)
        {
            var polygon = new MPolygon();
            polygon.AppendLoopFromBoundary(Ring(corners), true, 0.001);
            MPolygonLoop loop = polygon.GetMPolygonLoopAt(0);

            Assert.Equal(5, loop.Count);
            Assert.Equal(100.0, polygon.Area, 6);
            Assert.Single(polygon.IsPointInsideMPolygon(new Point3d(5, 5, 4), 0.001).Cast<int>());
            Assert.Single(polygon.IsPointInsideMPolygon(new Point3d(10, 5, 0), 0.001).Cast<int>());
        }

        [Fact]
        public void AtNoTolerance_NoPointIsOnAnMPolygonsLoop()
        {
            var polygon = new MPolygon();
            polygon.AppendLoopFromBoundary(Box(0, 0, 10, 10), true, 0);

            Assert.Single(polygon.IsPointInsideMPolygon(new Point3d(5, 5, 0), 0).Cast<int>());
            Assert.Empty(polygon.IsPointInsideMPolygon(new Point3d(10, 5, 0), 0).Cast<int>());
            Assert.Empty(polygon.IsPointInsideMPolygon(new Point3d(0, 0, 0), 0).Cast<int>());
            Assert.False(polygon.IsPointOnLoopBoundary(new Point3d(10, 5, 0), 0, 0));
        }

        [Fact]
        public void TakingAnUnderlaysBoundaryAway_LeavesItInvertedAsItWas()
        {
            var underlay = new PdfReference { IsClipInverted = true };
            underlay.SetClipBoundary(new[] { new Point2d(0, 0), new Point2d(1, 1) });

            underlay.SetClipBoundary(Array.Empty<Point2d>());

            Assert.True(underlay.IsClipInverted);
            Assert.Empty(underlay.GetClipBoundary());
        }

        [Fact]
        public void AValueOutsideItsRange_IsRefusedOfAnImageAndLeftOutOfAnUnderlay()
        {
            var image = new RasterImage();
            var underlay = new PdfReference { Fade = 40, Contrast = 60 };

            var refused = Assert.Throws<Exception>(() => image.Brightness = 101);
            underlay.Fade = 101;
            underlay.Contrast = -1;

            Assert.Equal(ErrorStatus.InvalidInput, refused.ErrorStatus);
            Assert.Equal((40, 60), (underlay.Fade, underlay.Contrast));
        }

        [Fact]
        public void TheSizeOfAnOleFrame_IsSetAndTakenBackByU()
        {
            var frame = new DxfOle2Frame(File.ReadAllBytes(Picture()));
            frame.WcsWidth = 20;
            Document.Database.ModelSpace.AppendEntity(frame);
            ObjectId id = Db.IdOf(frame);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                ((Ole2Frame)tr.GetObject(id, OpenMode.ForWrite)).WcsWidth = 50;
                tr.Commit();
            }

            Assert.Equal(50.0, Read<Ole2Frame>(Db, id, o => o).WcsWidth, 9);
            Assert.True(Document.Undo());
            Assert.Equal(20.0, Read<Ole2Frame>(Db, id, o => o).WcsWidth, 9);
        }

        [Fact]
        public void AWipeoutOfCornersInALine_IsRefused()
        {
            var corners = new Point2dCollection { new Point2d(0, 0), new Point2d(5, 0), new Point2d(10, 0) };

            var refused = Assert.Throws<Exception>(() => new Wipeout().SetFrom(corners, Vector3d.ZAxis));

            Assert.Equal(ErrorStatus.NullExtents, refused.ErrorStatus);
        }
    }
}
