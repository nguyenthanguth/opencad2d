using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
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
            var spline = new DxfSpline();
            var definition = new DxfAttributeDefinition { Tag = "A" };
            space.AppendEntity(definition);
            space.AppendEntity(spline);

            using Transaction tr = drawing.TransactionManager.StartTransaction();
            ObjectId text = drawing.IdOf(definition);
            ObjectId curve = drawing.IdOf(spline);
            Assert.IsType<DBText>(tr.GetObject(text, OpenMode.ForRead));
            Assert.Equal(("AcDbAttributeDefinition", "ATTDEF"), (text.ObjectClass.Name, text.ObjectClass.DxfName));
            Assert.IsType<OtherEntity>(tr.GetObject(curve, OpenMode.ForRead));
            Assert.Equal(("AcDbSpline", "SPLINE"), (curve.ObjectClass.Name, curve.ObjectClass.DxfName));
            Assert.Equal("TABLE", drawing.BlockTableId.ObjectClass.DxfName);
        }
    }
}
