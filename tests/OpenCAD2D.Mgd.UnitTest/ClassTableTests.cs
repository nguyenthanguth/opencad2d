using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The wrapper and the RXClass of every kind of object, from Tables/Classes.tsv.</summary>
    public sealed class ClassTableTests
    {
        // As RXObject.GetClass of AutoCAD 2021 names them.
        [Theory]
        [InlineData(typeof(DxfLine), "AcDbLine", "AcDbCurve")]
        [InlineData(typeof(DxfArc), "AcDbArc", "AcDbCurve")]
        [InlineData(typeof(DxfSpline), "AcDbSpline", "AcDbCurve")]
        [InlineData(typeof(DxfPolyline), "AcDbPolyline", "AcDbCurve")]
        [InlineData(typeof(DxfBlockReference), "AcDbBlockReference", "AcDbEntity")]
        [InlineData(typeof(DxfMInsertBlock), "AcDbMInsertBlock", "AcDbBlockReference")]
        [InlineData(typeof(DxfAttributeDefinition), "AcDbAttributeDefinition", "AcDbText")]
        [InlineData(typeof(DxfAttributeReference), "AcDbAttribute", "AcDbText")]
        [InlineData(typeof(DxfLineAngularDimension2), "AcDb2LineAngularDimension", "AcDbDimension")]
        [InlineData(typeof(DxfBlockTable), "AcDbBlockTable", "AcDbSymbolTable")]
        [InlineData(typeof(DxfTextStyleTableRecord), "AcDbTextStyleTableRecord", "AcDbSymbolTableRecord")]
        [InlineData(typeof(DxfDBDictionary), "AcDbDictionary", "AcDbObject")]
        public void AKind_HasAutoCadsName(Type type, string name, string parent)
        {
            ObjectClass line = ObjectClasses.Of(type);

            Assert.Equal((name, parent), (line.Name, line.Parent));
        }

        // A bundle that meets a new class of the library adds its line.
        [Fact]
        public void EveryPublicClassOfTheLibrary_HasALineOfItsOwn()
        {
            IEnumerable<Type> kinds = typeof(DxfDBObject)
                .Assembly.GetExportedTypes()
                .Where(t => typeof(DxfDBObject).IsAssignableFrom(t) && !t.IsAbstract && t != typeof(DxfUnknownEntity));

            Assert.Empty(kinds.Where(t => ObjectClasses.Of(t) == ObjectClasses.Of(t.BaseType)).Select(t => t.Name));
        }

        [Fact]
        public void AnObjectInADrawing_IsWrappedAsTheNearestClassMade_AndNamedAsItIs()
        {
            using var drawing = new Database(true, true);
            DxfBlockTableRecord space = drawing.Drawing.ModelSpace;
            var table = new DxfTable(GeoPoint3.Origin, 2, 2, 9.0, 30.0);
            var definition = new DxfAttributeDefinition { Tag = "A" };
            space.AppendEntity(definition);
            space.AppendEntity(table);

            using Transaction tr = drawing.TransactionManager.StartTransaction();
            ObjectId text = drawing.IdOf(definition);
            ObjectId other = drawing.IdOf(table);
            Assert.IsType<AttributeDefinition>(tr.GetObject(text, OpenMode.ForRead));
            Assert.Equal(("AcDbAttributeDefinition", "ATTDEF"), (text.ObjectClass.Name, text.ObjectClass.DxfName));
            Assert.IsType<OtherEntity>(tr.GetObject(other, OpenMode.ForRead));
            Assert.Equal(("AcDbTable", "ACAD_TABLE"), (other.ObjectClass.Name, other.ObjectClass.DxfName));
            Assert.Equal("TABLE", drawing.BlockTableId.ObjectClass.DxfName);
        }
    }
}
