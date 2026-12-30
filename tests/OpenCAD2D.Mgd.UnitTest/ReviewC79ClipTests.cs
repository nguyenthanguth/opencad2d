using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// The clips of nested inserts through a tool's calls, as AutoCAD 2021 measured them: kept by ExplodeToOwnerSpace,
    /// DeepCloneObjects and an associative array, and not by what Explode gives in no drawing.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ReviewC79ClipTests : Drawings
    {
        // A block OUTER holding a clipped insert of a line's block, turned inside out, and one insert of OUTER.
        private (ObjectId Outer, ObjectId Inner) Nested()
        {
            var database = Document.Database;
            var line = new DxfBlockTableRecord { Name = "B" };
            database.BlockTable.Add(line);
            line.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 800, 0)));
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            database.BlockTable.Add(outer);
            var inner = new DxfBlockReference(new GeoPoint3(100, 50, 0), line);
            outer.AppendEntity(inner);
            inner.ClipTo(new[] { new GeoPoint2(300, 200), new GeoPoint2(600, 500) }, GeoTransform3.Identity);
            CadSpatialClips.Invert(inner.SpatialFilter, true, Document);
            var placed = new DxfBlockReference(new GeoPoint3(0, 0, 0), outer);
            database.ModelSpace.AppendEntity(placed);
            return (
                Db.GetObjectId(
                    false,
                    new Handle(long.Parse(placed.Handle, System.Globalization.NumberStyles.HexNumber)),
                    0
                ),
                Db.GetObjectId(
                    false,
                    new Handle(long.Parse(inner.Handle, System.Globalization.NumberStyles.HexNumber)),
                    0
                )
            );
        }

        // Of the live references to B in the model space, whether each has its clip turned inside out.
        private bool[] Inverted() =>
            Document
                .ModelSpace.Block.OfType<DxfBlockReference>()
                .Where(r => !r.IsErased && r.Name == "B")
                .Select(r => r.SpatialFilter?.IsInverted == true)
                .ToArray();

        [Fact]
        public void ExplodeToOwnerSpace_KeepsTheClips_AndOneUndoTakesThePiecesBack()
        {
            (ObjectId outer, _) = Nested();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                ((BlockReference)tr.GetObject(outer, OpenMode.ForWrite)).ExplodeToOwnerSpace();
                tr.Commit();
            }

            Assert.Equal(new[] { true }, Inverted());
            Assert.True(Document.Undo());
            Assert.Empty(Inverted());
            Assert.True(Document.Redo());
            Assert.Equal(new[] { true }, Inverted());
        }

        [Fact]
        public void DeepCloneObjects_KeepsTheClip()
        {
            (_, ObjectId inner) = Nested();
            var map = new IdMapping();

            Db.DeepCloneObjects(new ObjectIdCollection(new[] { inner }), Db.CurrentSpaceId, map, false);

            Assert.Equal(new[] { true }, Inverted());
        }

        [Fact]
        public void AnArrayAToolMakesAndExplodes_KeepsTheClips()
        {
            (_, ObjectId inner) = Nested();
            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var map = new IdMapping();
                Db.DeepCloneObjects(new ObjectIdCollection(new[] { inner }), Db.CurrentSpaceId, map, false);
                tr.Commit();
            }

            ObjectId one = Db.GetObjectId(
                false,
                new Handle(
                    long.Parse(
                        Document.ModelSpace.Block.OfType<DxfBlockReference>().Last().Handle,
                        System.Globalization.NumberStyles.HexNumber
                    )
                ),
                0
            );
            AssocArray array = AssocArray.CreateArray(
                new ObjectIdCollection(new[] { one }),
                new VertexRef(Point3d.Origin),
                new AssocArrayRectangularParameters(2000, 2000, 1, 2, 1, 1, 0, 90)
            );
            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                ((Entity)tr.GetObject(one, OpenMode.ForWrite)).Erase();
                tr.Commit();
            }

            AssocArray.Explode(array.EntityId);

            Assert.Equal(new[] { true, true }, Inverted());
        }
    }
}
