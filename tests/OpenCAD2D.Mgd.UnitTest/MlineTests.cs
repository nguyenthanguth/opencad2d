using System;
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
    /// <summary>Mline and MlineStyle as measured in AutoCAD 2021 (m15's q/Mline.cs and q/Three.cs).</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class MlineTests : Drawings
    {
        private static void Refused(ErrorStatus status, Action act) =>
            Assert.Equal(status, Assert.Throws<Exception>(act).ErrorStatus);

        private Mline Made(double scale, params (double X, double Y)[] points)
        {
            var line = new Mline
            {
                Style = Db.CmlstyleID,
                Normal = Vector3d.ZAxis,
                Scale = scale,
            };

            foreach ((double x, double y) in points)
            {
                line.AppendSegment(new Point3d(x, y, 0));
            }

            return line;
        }

        private static void Same(Point3d expected, Point3d actual) =>
            Assert.True(expected.DistanceTo(actual) < 1e-6, expected + " and " + actual);

        private static void Box(double x0, double y0, double x1, double y1, Extents3d box)
        {
            Same(new Point3d(x0, y0, 0), box.MinPoint);
            Same(new Point3d(x1, y1, 0), box.MaxPoint);
        }

        [Fact]
        public void ANewOne_HasNoStyleNoNormal_AndIsJustifiedAtItsMiddle()
        {
            var line = new Mline();

            Assert.Equal(0, line.NumberOfVertices);
            Assert.Equal(1.0, line.Scale);
            Assert.Equal(MlineJustification.Zero, line.Justification);
            Assert.False(line.IsClosed);
            Assert.True(line.Normal.IsZeroLength());
            Assert.True(line.Style.IsNull);
            Refused(ErrorStatus.InvalidNormal, () => line.AppendSegment(Point3d.Origin));
            Refused(ErrorStatus.AmbiguousInput, () => line.Normal = new Vector3d(0, 0, 0));
            Refused(ErrorStatus.NullObjectId, () => line.Style = ObjectId.Null);
            Refused(ErrorStatus.InvalidInput, () => line.Style = Db.LayerZero);
        }

        [Fact]
        public void TheElementsStandOneScaleApart_AndTheBoxIsTheirs()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            Mline line = Made(20, (0, 0), (100, 0), (100, 100));

            // Before and after it is in the drawing.
            for (int i = 0; i < 2; i++)
            {
                Assert.Equal(3, line.NumberOfVertices);
                Box(0, -10, 110, 100, line.GeometricExtents);
                Same(new Point3d(100, 0, 0), line.VertexAt(1));
                Same(Point3d.Origin, line.VertexAt(99));
                Same(Point3d.Origin, line.VertexAt(-1));
                Assert.Equal(0, line.Element(new Point3d(90, 50, 0)));
                Assert.Equal(1, line.Element(new Point3d(50, -10, 0)));
                Assert.Equal(-1, line.Element(new Point3d(50, 0, 0)));
                Same(new Point3d(110, 50, 0), line.GetClosestPointTo(new Point3d(120, 50, 0), false, false));
                Same(new Point3d(120, 50, 0), line.GetClosestPointTo(new Point3d(120, 50, 0), true, false));
                var pieces = new DBObjectCollection();
                line.Explode(pieces);
                Assert.Equal(4, pieces.Count);

                if (i == 0)
                {
                    Append(Db, line);
                }
            }

            tr.Commit();
        }

        [Fact]
        public void ItsVerticesAreAppendedMovedAndRemoved()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            Mline line = Made(20, (0, 0), (100, 0));
            Refused(ErrorStatus.InvalidInput, () => line.IsClosed = true);
            Append(Db, line);
            line.AppendSegment(new Point3d(100, 100, 50));
            Same(new Point3d(100, 100, 0), line.VertexAt(2));
            line.MoveVertexAt(1, new Point3d(100, -10, 0));
            Same(new Point3d(100, -10, 0), line.VertexAt(1));
            Refused(ErrorStatus.InvalidInput, () => line.MoveVertexAt(99, Point3d.Origin));
            line.RemoveLastSegment(new Point3d(7, 8, 0));
            Assert.Equal(2, line.NumberOfVertices);
            Refused(ErrorStatus.InvalidInput, () => line.RemoveLastSegment(Point3d.Origin));
            tr.Commit();
        }

        [Fact]
        public void ItIsMovedTurnedScaledAndMirrored_AndCopied()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            Mline line = Made(10, (400, 0), (500, 0), (500, 100));
            Append(Db, line);
            var about = new Point3d(400, 0, 0);
            line.TransformBy(Matrix3d.Rotation(Math.PI / 2, Vector3d.ZAxis, about));
            line.TransformBy(Matrix3d.Scaling(2, about));
            Assert.Equal(20, line.Scale, 9);
            line.TransformBy(Matrix3d.Mirroring(new Line3d(about, new Point3d(400, 1, 0))));
            Same(new Point3d(600, 200, 0), line.VertexAt(2));
            Assert.Equal(-1, line.Normal.Z, 9);
            Refused(ErrorStatus.InvalidInput, () =>
                line.TransformBy(new Matrix3d(new double[] { 2, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 }))
            );

            Refused(ErrorStatus.InvalidInput, () =>
                line.GetTransformedCopy(new Matrix3d(new double[] { 2, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 }))
            );
            var copy = (Mline)line.GetTransformedCopy(Matrix3d.Displacement(new Vector3d(0, 500, 0)));
            Same(new Point3d(400, 500, 0), copy.VertexAt(0));
            Assert.Equal(line.Style, copy.Style);
            var clone = (Mline)line.Clone();
            Assert.Equal(3, clone.NumberOfVertices);
            Append(Db, copy);
            Append(Db, clone);
            Same(new Point3d(400, 500, 0), copy.VertexAt(0));

            var grips = new Point3dCollection();
            line.GetGripPoints(grips, new IntegerCollection(), new IntegerCollection());
            Assert.Equal(3, grips.Count);
            line.MoveGripPointsAt(new IntegerCollection { 1 }, new Vector3d(5, 5, 0));
            Same(new Point3d(405, 205, 0), line.VertexAt(1));

            var cross = new Line(new Point3d(450, -1000, 0), new Point3d(450, 1000, 0));
            var met = new Point3dCollection();
            line.IntersectWith(cross, Intersect.OnBothOperands, met, IntPtr.Zero, IntPtr.Zero);
            Assert.Equal(2, met.Count);
            tr.Commit();
        }

        [Fact]
        public void AStyleKeepsItsElementsFromTheOutermost()
        {
            var style = new MlineStyle();
            Assert.Equal(string.Empty, style.Name);
            Assert.Equal(0.0, style.StartAngle);
            Assert.Empty(style.Elements);
            ObjectId layer = Db.ByLayerLinetype;
            Color red = Color.FromColorIndex(ColorMethod.ByAci, 1);
            Assert.Equal(0, style.Elements.Add(new MlineStyleElement(0, red, layer), false));
            Assert.Equal(0, style.Elements.Add(new MlineStyleElement(2, red, layer), false));
            Assert.Equal(2, style.Elements.Add(new MlineStyleElement(-1, red, layer), false));
            Assert.Equal(1, style.Elements.Add(new MlineStyleElement(1, red, layer), false));
            Assert.Equal(new double[] { 2, 1, 0, -1 }, style.Elements.Cast<MlineStyleElement>().Select(e => e.Offset));
            style.Elements[1] = new MlineStyleElement(5, red, layer);
            style.Elements.RemoveAt(3);
            Assert.Equal(new double[] { 5, 2, 0 }, style.Elements.Cast<MlineStyleElement>().Select(e => e.Offset));
            Refused(ErrorStatus.InvalidInput, () => style.Elements.RemoveAt(99));
            Refused(ErrorStatus.InvalidInput, () => style.StartAngle = 0.01);
            Refused(ErrorStatus.InvalidInput, () => style.EndAngle = Math.PI);
            style.StartAngle = 10 * Math.PI / 180;
            style.EndAngle = 170 * Math.PI / 180;
            style.Name = "lower";
            Assert.Equal("LOWER", style.Name);
            style.Reset();
            Assert.Empty(style.Elements);
            Assert.Equal(Math.PI / 2, style.StartAngle);
        }

        [Fact]
        public void AStyleInTheDictionary_IsDrawnBy_AndUTakesItAllBack()
        {
            string before = StateButTheSeed();
            ObjectId styleId;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var dictionary = (DBDictionary)tr.GetObject(Db.MLStyleDictionaryId, OpenMode.ForWrite);
                Assert.True(dictionary.Contains("Standard"));
                var style = new MlineStyle { Name = "made", Description = "Words" };
                style.StartAngle = Math.PI / 4;
                style.Filled = true;
                style.FillColor = Color.FromColorIndex(ColorMethod.ByAci, 5);
                Color two = Color.FromColorIndex(ColorMethod.ByAci, 2);
                style.Elements.Add(new MlineStyleElement(2, two, Db.ContinuousLinetype), false);
                style.Elements.Add(new MlineStyleElement(-1, two, Db.ByLayerLinetype), false);
                styleId = dictionary.SetAt("Wide", style);
                tr.AddNewlyCreatedDBObject(style, true);
                Assert.Equal("MADE", style.Name);
                Assert.Equal("Wide", dictionary.NameAt(styleId));
                style.Name = "Renamed";
                Assert.Equal("RENAMED", style.Name);
                Assert.Equal("Wide", dictionary.NameAt(styleId));
                Refused(ErrorStatus.ObjectIsReferenced, () =>
                    style.Elements.Add(new MlineStyleElement(3, two, Db.ByLayerLinetype), true)
                );
                style.Elements.Add(new MlineStyleElement(3, two, Db.ByLayerLinetype), false);
                style.Elements.RemoveAt(0);
                Assert.Equal(2, style.Elements.Count);

                Mline line = Made(2, (0, 0), (100, 0));
                line.Style = styleId;
                Append(Db, line);
                Assert.Equal(styleId, line.Style);
                Box(
                    0,
                    -2,
                    100,
                    4,
                    new Extents3d(
                        new Point3d(0, line.GeometricExtents.MinPoint.Y, 0),
                        new Point3d(100, line.GeometricExtents.MaxPoint.Y, 0)
                    )
                );
                Refused(ErrorStatus.ObjectIsReferenced, () =>
                    style.Elements.Add(new MlineStyleElement(3, two, Db.ByLayerLinetype), false)
                );
                Refused(ErrorStatus.ObjectIsReferenced, () => style.Elements.RemoveAt(0));
                tr.Commit();
            }

            string after = StateButTheSeed();
            Assert.True(Document.Undo());
            Assert.Equal(before, StateButTheSeed());
            Assert.True(Document.Redo());
            Assert.Equal(after, StateButTheSeed());
        }

        [Theory]
        [InlineData(DwgVersion.AC1024)]
        [InlineData(DwgVersion.AC1032)]
        public void AMultilineIsSavedAsDwgAndReadBackAsItWas(DwgVersion version)
        {
            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Mline line = Made(20, (0, 0), (100, 0), (100, 100));
                line.Justification = MlineJustification.Bottom;
                line.IsClosed = true;
                line.SupressEndCaps = true;
                Append(Db, line);
                tr.Commit();
            }

            string folder = Directory.CreateTempSubdirectory("mline").FullName;

            try
            {
                string path = Path.Combine(folder, "m.dwg");
                Db.SaveAs(path, version);
                using var read = new Database(false, true);
                read.ReadDwgFile(path, FileOpenMode.OpenForReadAndAllShare, false, null);
                using Transaction tr = read.TransactionManager.StartTransaction();
                BlockTableRecord space = Space(tr, read, OpenMode.ForRead);
                var line = (Mline)tr.GetObject(space.Cast<ObjectId>().Single(), OpenMode.ForRead);
                Assert.Equal(3, line.NumberOfVertices);
                Assert.Equal(20, line.Scale, 9);
                Assert.Equal(MlineJustification.Bottom, line.Justification);
                Assert.True(line.IsClosed);
                Assert.False(line.SupressStartCaps);
                Assert.True(line.SupressEndCaps);
                Assert.Equal(read.CmlstyleID, line.Style);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
