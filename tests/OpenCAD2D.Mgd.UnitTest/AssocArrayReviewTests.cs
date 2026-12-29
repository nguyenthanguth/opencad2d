using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>What the review of M15 measured in AutoCAD 2021 (m15's review1/q/Arr.cs, Misc.cs).</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class AssocArrayReviewTests : Drawings
    {
        // The lines and circles an array draws, in world coordinates, rounded, in a fixed order.
        private static string Drawn(Transaction tr, ObjectId array)
        {
            var insert = (BlockReference)tr.GetObject(array, OpenMode.ForRead);
            var block = (BlockTableRecord)tr.GetObject(insert.BlockTableRecord, OpenMode.ForRead);
            var said = new List<string>();

            foreach (ObjectId one in block)
            {
                using Entity item = ((Entity)tr.GetObject(one, OpenMode.ForRead)).GetTransformedCopy(
                    insert.BlockTransform
                );
                var pieces = new DBObjectCollection();
                item.Explode(pieces);

                foreach (DBObject piece in pieces)
                {
                    said.Add(
                        piece switch
                        {
                            Line line => "L" + At(line.StartPoint) + At(line.EndPoint),
                            Circle circle => "C" + At(circle.Center) + Number(circle.Radius),
                            _ => piece.GetType().Name,
                        }
                    );
                }
            }

            said.Sort(StringComparer.Ordinal);
            return string.Join(" ", said);
        }

        private static string Number(double value)
        {
            double rounded = Math.Round(value, 4);
            return (rounded == 0 ? 0 : rounded).ToString(CultureInfo.InvariantCulture);
        }

        private static string At(Point3d point) => "(" + Number(point.X) + "," + Number(point.Y) + ")";

        private ObjectId Segment(double x0, double y0, double x1, double y1) =>
            Append(Db, new Line(new Point3d(x0, y0, 0), new Point3d(x1, y1, 0)));

        private static AssocArray Array(AssocArrayParameters parameters, Point3d basePoint, params ObjectId[] ids) =>
            AssocArray.CreateArray(new ObjectIdCollection(ids), new VertexRef(basePoint), parameters);

        private static void Move(Transaction tr, ObjectId id, Matrix3d by) =>
            ((Entity)tr.GetObject(id, OpenMode.ForWrite)).TransformBy(by);

        [Fact]
        public void AScaledArrayKeepsAnUnscaledInsert_AndAnItemMovesInTheWorld()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            AssocArray array = Array(
                new AssocArrayRectangularParameters(20, 30, 1, 2, 1, 1, 0, 90),
                Point3d.Origin,
                Segment(0, 0, 3, 0)
            );
            var at = new Point3d(100, 200, 0);
            Move(tr, array.EntityId, Matrix3d.Displacement(at - Point3d.Origin));
            Move(tr, array.EntityId, Matrix3d.Rotation(Math.PI / 2, Vector3d.ZAxis, at));
            Move(tr, array.EntityId, Matrix3d.Scaling(2, at));

            var insert = (BlockReference)tr.GetObject(array.EntityId, OpenMode.ForRead);
            Assert.Equal(1.0, insert.ScaleFactors.X, 9);
            var parameters = (AssocArrayRectangularParameters)array.GetParameters();
            Assert.Equal(40, parameters.ColumnSpacing, 9);
            Assert.Equal("L(100,200)(100,206) L(100,240)(100,246)", Drawn(tr, array.EntityId));
            Assert.Equal(
                new Point3d(40, 0, 0),
                Point3d.Origin.TransformBy(array.GetItemTransform(new ItemLocator(1, 0, 0)))
            );

            array.TransformItemBy(new ItemLocator(1, 0, 0), Matrix3d.Displacement(new Vector3d(3, 0, 0)));
            Assert.Equal("L(100,200)(100,206) L(103,240)(103,246)", Drawn(tr, array.EntityId));

            // What replaces an item keeps the size it has, turned with the array.
            array.ReplaceItems(
                new[] { new ItemLocator(0, 0, 0) },
                new ObjectIdCollection { Segment(500, 500, 500, 507) },
                new VertexRef(new Point3d(500, 500, 0))
            );
            Assert.Equal("L(100,200)(93,200) L(103,240)(103,246)", Drawn(tr, array.EntityId));
            tr.Commit();
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void APathArraysObjectsTurnWithThePath_TheFirstToo(bool align)
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var path = new Polyline();
            path.AddVertexAt(0, new Point2d(0, 1000), 0, 0, 0);
            path.AddVertexAt(1, new Point2d(0, 1100), 0, 0, 0);
            path.AddVertexAt(2, new Point2d(100, 1100), 0, 0, 0);
            Append(Db, path);
            var parameters = new AssocArrayPathParameters(150, 5, 1, 2, 1, 1, 0) { Path = new EdgeRef(path) };
            parameters.AlignItems = align;
            AssocArray array = Array(parameters, new Point3d(-300, 0, 0), Segment(-300, 0, -297, 0));

            // Not aligned, every item stands as the first does.
            string second = align ? "L(50,1100)(53,1100)" : "L(50,1100)(50,1103)";
            Assert.Equal("L(0,1000)(0,1003) " + second, Drawn(tr, array.EntityId));

            var read = (AssocArrayPathParameters)array.GetParameters();
            read.ItemCount = 3;
            read.ItemSpacing = 50;
            read.Commit();
            Assert.StartsWith("L(0,1000)(0,1003) L(0,1050)(0,1053) ", Drawn(tr, array.EntityId));
            tr.Commit();
        }

        [Fact]
        public void ADeepCloneOfAnArrayIsAnArrayOfItsOwn()
        {
            ObjectId source = Segment(0, 0, 3, 0);
            ObjectId made;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                made = Array(
                    new AssocArrayRectangularParameters(20, 30, 1, 3, 1, 1, 0, 90),
                    Point3d.Origin,
                    source
                ).EntityId;
                tr.Commit();
            }

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var mapping = new IdMapping();
                Db.DeepCloneObjects(
                    new ObjectIdCollection { made },
                    Space(tr, Db, OpenMode.ForRead).ObjectId,
                    mapping,
                    false
                );
                ObjectId copy = mapping[made].Value;
                var parameters = (AssocArrayRectangularParameters)AssocArray.GetAssociativeArray(copy).GetParameters();
                parameters.ColumnCount = 2;
                parameters.Commit();
                Assert.Equal("L(0,0)(3,0) L(20,0)(23,0)", Drawn(tr, copy));
                Assert.Equal("L(0,0)(3,0) L(20,0)(23,0) L(40,0)(43,0)", Drawn(tr, made));
                tr.Commit();
            }
        }

        [Fact]
        public void TheEvaluationOfANetworkHasNothingLeftToDo() =>
            Assert.True(AssocManager.EvaluateTopLevelNetwork(Db, null, 0));

        private static string Text(DxfDatabase drawing)
        {
            var bytes = new MemoryStream();
            drawing.Save(bytes);
            return System.Text.Encoding.Latin1.GetString(bytes.ToArray());
        }

        // AutoCAD 2021's drawings hold STANDARD from the start: asking for it writes nothing.
        [Fact]
        public void ReadingTheCurrentMultilineStyle_ChangesNothing()
        {
            using var fresh = new Database(true, false);
            Assert.False(fresh.CmlstyleID.IsNull);
            Assert.False(fresh.MLStyleDictionaryId.IsNull);

            var drawing = new DxfDatabase("AC1032");
            Assert.Null(drawing.MLStyleDictionary);
            CadDocument shown = CadDocument.From(drawing);
            Database database = Database.Of(shown);
            Assert.False(shown.CanUndo);
            Assert.False(shown.IsModified);
            string before = Text(shown.Database);
            Assert.False(database.CmlstyleID.IsNull);
            Assert.False(database.MLStyleDictionaryId.IsNull);
            Assert.Equal(before, Text(shown.Database));
        }

        [Fact]
        public void ADrawingReadFromAFileWithNoMultilineStyle_HoldsStandard()
        {
            string folder = Directory.CreateTempSubdirectory("mline").FullName;

            try
            {
                string path = Path.Combine(folder, "a.dxf");
                File.WriteAllBytes(path, System.Text.Encoding.Latin1.GetBytes(Text(new DxfDatabase("AC1032"))));
                using var read = new Database(false, true);
                read.DxfIn(path, null);
                Assert.False(read.CmlstyleID.IsNull);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // The library writes no style of no element; AutoCAD 2021 does (Differences).
        [Fact]
        public void AStyleOfNoElement_GoesIntoNoDrawing()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var styles = (DBDictionary)tr.GetObject(Db.MLStyleDictionaryId, OpenMode.ForWrite);
            var style = new MlineStyle();
            Exception refused = Assert.Throws<Exception>(() => styles.SetAt("EMPTY", style));
            Assert.Equal(ErrorStatus.InvalidInput, refused.ErrorStatus);
            Assert.False(styles.Contains("EMPTY"));
        }

        // A mirroring turns the normal over, so that a multiline in no drawing keeps its elements on their sides.
        [Fact]
        public void AMultilineInNoDrawingMirrored_HasItsNormalTurnedOver()
        {
            var line = new Mline { Style = Db.CmlstyleID, Normal = Vector3d.ZAxis };
            line.AppendSegment(Point3d.Origin);
            line.AppendSegment(new Point3d(100, 0, 0));
            line.TransformBy(Matrix3d.Mirroring(new Plane(Point3d.Origin, Vector3d.XAxis)));
            Assert.True(line.Normal.IsEqualTo(Vector3d.ZAxis.Negate()), line.Normal.ToString());
        }

        [Theory]
        [InlineData(5)]
        [InlineData(175)]
        public void ACapAngleIsFromTenToHundredAndSeventyDegrees(double degrees)
        {
            var style = new MlineStyle();
            Exception refused = Assert.Throws<Exception>(() => style.StartAngle = degrees * Math.PI / 180);
            Assert.Equal(ErrorStatus.InvalidInput, refused.ErrorStatus);
        }

        // AutoCAD 2021 reads no DXF that holds a style with an angle of nought.
        [Fact]
        public void AStylePutIntoADrawingWithNoAngleSet_HasSquareEnds()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var styles = (DBDictionary)tr.GetObject(Db.MLStyleDictionaryId, OpenMode.ForWrite);
            var style = new MlineStyle();
            style.Elements.Add(
                new MlineStyleElement(
                    0,
                    OpenCAD2D.Colors.Color.FromColorIndex(OpenCAD2D.Colors.ColorMethod.ByAci, 1),
                    Db.ByLayerLinetype
                ),
                false
            );
            Assert.Equal(0.0, style.StartAngle);
            styles.SetAt("SQUARE", style);
            tr.AddNewlyCreatedDBObject(style, true);
            Assert.Equal(Math.PI / 2, style.StartAngle, 9);
            Assert.Equal(Math.PI / 2, style.EndAngle, 9);
            style.Set(new MlineStyle(), false);
            Assert.Equal(Math.PI / 2, style.StartAngle, 9);
        }

        // The header's extents take an INSERT in when they are next read: they are left out of what is compared.
        private string Saved()
        {
            string[] lines = StateButTheSeed().Split('\n');

            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Trim() is "$EXTMIN" or "$EXTMAX")
                {
                    lines[i + 2] = lines[i + 4] = lines[i + 6] = string.Empty;
                }
            }

            return string.Join("\n", lines);
        }

        // One change of an array, taken at random.
        private void Act(Random random, Transaction tr, ObjectId id)
        {
            AssocArray array = AssocArray.GetAssociativeArray(id);
            ItemLocator[] items = array.getItems(true);
            var at = new Point3d(random.Next(-50, 50), random.Next(-50, 50), 0);
            ItemLocator one = items.Length == 0 ? default : items[random.Next(items.Length)];

            switch (random.Next(9))
            {
                case 0:
                    Move(tr, id, Matrix3d.Displacement(at - Point3d.Origin));
                    break;
                case 1:
                    Move(tr, id, Matrix3d.Rotation(random.NextDouble() * 6, Vector3d.ZAxis, at));
                    break;
                case 2:
                    Move(tr, id, Matrix3d.Scaling(random.Next(1, 4) / 2.0, at));
                    break;
                case 3:
                    Move(tr, id, Matrix3d.Mirroring(new Plane(at, Vector3d.XAxis)));
                    break;
                case 4 when items.Length > 1:
                    array.DeleteItem(one, true);
                    break;
                case 5 when items.Length > 0:
                    array.TransformItemBy(one, Matrix3d.Displacement(at - Point3d.Origin));
                    break;
                case 6 when items.Length > 0:
                    array.ReplaceItems(
                        new[] { one },
                        new ObjectIdCollection { Segment(500, 500, 500, 507) },
                        new VertexRef(new Point3d(500, 500, 0))
                    );
                    break;
                case 7:
                    var parameters = (AssocArrayRectangularParameters)array.GetParameters();
                    parameters.ColumnCount = random.Next(1, 5);
                    parameters.RowSpacing = random.Next(5, 40);
                    parameters.Commit();
                    break;
                default:
                    array.ResetItems();
                    break;
            }
        }

        // A hundred lives of an array: changes kept and aborted, then taken back by U and brought again by REDO, the
        // drawing as it was to the byte.
        [Fact]
        public void AHundredRandomLivesOfAnArray_AreTakenBackAndBrought()
        {
            ObjectId source = Segment(0, 0, 3, 0);

            for (int life = 0; life < 100; life++)
            {
                var random = new Random(life);
                string empty = Saved();
                ObjectId id;

                using (Transaction tr = Db.TransactionManager.StartTransaction())
                {
                    id = Array(
                        new AssocArrayRectangularParameters(20, 30, 1, 3, 2, 1, 0, 90),
                        Point3d.Origin,
                        source
                    ).EntityId;
                    tr.Commit();
                }

                var states = new List<string> { empty, Saved() };

                for (int step = 0; step < 4; step++)
                {
                    bool keep = random.Next(3) != 0;

                    using (Transaction tr = Db.TransactionManager.StartTransaction())
                    {
                        Act(random, tr, id);
                        Act(random, tr, id);

                        if (keep)
                        {
                            tr.Commit();
                        }
                    }

                    if (!keep)
                    {
                        Assert.True(states[^1] == Saved(), $"life {life} step {step}: abort");
                    }
                    else if (states[^1] != Saved())
                    {
                        states.Add(Saved());
                    }
                }

                for (int back = states.Count - 2; back >= 0; back--)
                {
                    Assert.True(Document.Undo());
                    Assert.True(states[back] == Saved(), $"life {life}: U to {back}");
                }

                for (int forth = 1; forth < states.Count; forth++)
                {
                    Assert.True(Document.Redo());
                    Assert.True(states[forth] == Saved(), $"life {life}: REDO to {forth}");
                }

                for (int back = states.Count - 2; back >= 0; back--)
                {
                    Assert.True(Document.Undo());
                }
            }
        }
    }
}
