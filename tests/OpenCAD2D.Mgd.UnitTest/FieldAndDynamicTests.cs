using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;
using Point3d = OpenCAD2D.Geometry.Point3d;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Fields and the properties of dynamic blocks.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class FieldAndDynamicTests : Drawings
    {
        [Fact]
        public void AFieldGivenToAText_IsWorkedOut_AndAgainWhenItsObjectChanges()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            BlockTableRecord space = Space(tr, Db, OpenMode.ForWrite);
            var line = new Line(Point3d.Origin, new Point3d(12.5, 0, 0));
            space.AppendEntity(line);
            tr.AddNewlyCreatedDBObject(line, true);
            var text = new MText { TextHeight = 2 };
            space.AppendEntity(text);
            tr.AddNewlyCreatedDBObject(text, true);
            string code =
                "%<\\AcObjProp Object(%<\\_ObjId " + line.ObjectId.OldIdPtr.ToInt64() + ">%).Length \\f \"%lu2%pr2\">%";
            var field = new Field(code);
            ObjectId id = text.SetField("TEXT", field);
            tr.AddNewlyCreatedDBObject(field, true);

            Assert.True(text.HasFields);
            Assert.Equal(id, text.GetField("TEXT"));
            Assert.Equal("12.50", text.Text);
            line.EndPoint = new Point3d(20, 0, 0);
            FieldEvaluationResult result = Db.EvaluateFields();
            Assert.Equal(1, result.Found);
            Assert.Equal("20.00", text.Text);
            Assert.Equal(
                Runtime.ErrorStatus.KeyNotFound,
                Assert.Throws<Exception>(() => text.GetField("NOPE")).ErrorStatus
            );
            text.ConvertFieldToText();
            Assert.False(text.HasFields);
            Assert.Equal("20.00", text.Contents);
        }

        [Fact]
        public void TheCodeOfATextField_NamesItsFields()
        {
            var field = new Field("Area %<\\AcVar Insunits>% and %<\\AcDiesel $(+,1,2)>%");

            Assert.Equal("Area \\AcVar Insunits and \\AcDiesel $(+,1,2)", field.GetFieldCode());
            Assert.Equal("_text", field.EvaluatorId);
            Assert.Equal("####", field.GetStringValue());
            Assert.Equal(2, field.GetChildren().Length);
        }

        // A block of a rectangle 100 by 20 that stretches to a width.
        private ObjectId Dynamic()
        {
            var drawing = Document.Database;
            var block = new DxfBlockTableRecord { Name = "PLATE" };
            drawing.BlockTable.Add(block);
            var bottom = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var right = new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 20, 0));
            block.AppendEntity(bottom);
            block.AppendEntity(right);
            var width = block.AddLinearParameter(
                "Width",
                string.Empty,
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 0, 0),
                -10,
                null
            );
            block.AddStretchAction(
                width,
                new GeoPoint2(90, -5),
                new GeoPoint2(110, 25),
                new DxfEntity[] { bottom, right }
            );
            drawing.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            return Db.GetObjectId(false, new Handle(Convert.ToInt64(drawing.ModelSpace.Last().Handle, 16)), 0);
        }

        [Fact]
        public void APropertyOfADynamicBlock_IsReadSetAndTakenBack()
        {
            ObjectId id = Dynamic();
            string before = StateButTheSeed();

            Command(() =>
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                var insert = (BlockReference)tr.GetObject(id, OpenMode.ForWrite);
                Assert.True(insert.IsDynamicBlock);
                DynamicBlockReferenceProperty width = insert
                    .DynamicBlockReferencePropertyCollection.Cast<DynamicBlockReferenceProperty>()
                    .Single(p => p.PropertyName == "Width");
                Assert.Equal(100.0, width.Value);
                Assert.Equal(1, width.PropertyTypeCode);
                Assert.Equal(DynamicBlockReferencePropertyUnitsType.Distance, width.UnitsType);

                foreach (object refused in new object[] { "no such", 1, DateTime.Now })
                {
                    Assert.Equal(
                        Runtime.ErrorStatus.InvalidInput,
                        Assert.Throws<Exception>(() => width.Value = refused).ErrorStatus
                    );
                }

                Assert.Throws<NullReferenceException>(() => width.Value = null);
                width.Value = 150.0;
                Assert.Equal(150.0, (double)width.Value, 9);
                Assert.False(insert.AnonymousBlockTableRecord.IsNull);
                Assert.Equal(150.0, insert.GeometricExtents.MaxPoint.X, 6);
                Assert.Equal(
                    "PLATE",
                    ((BlockTableRecord)tr.GetObject(insert.DynamicBlockTableRecord, OpenMode.ForRead)).Name
                );
                tr.Commit();
            });

            Assert.True(Document.Undo());
            Assert.True(Document.Redo());

            using (Transaction again = Db.TransactionManager.StartTransaction())
            {
                var redone = (BlockReference)again.GetObject(id, OpenMode.ForRead);
                Assert.Equal(150.0, redone.GeometricExtents.MaxPoint.X, 6);
            }

            Assert.True(Document.Undo());
            using Transaction after = Db.TransactionManager.StartTransaction();
            var back = (BlockReference)after.GetObject(id, OpenMode.ForRead);
            Assert.Equal("PLATE", back.Name);
            Assert.Equal(100.0, back.GeometricExtents.MaxPoint.X, 6);
        }
    }
}
