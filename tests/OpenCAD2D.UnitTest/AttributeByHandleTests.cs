using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An attribute of a block reference asked for by its handle: its rows are the Properties palette's for that attribute
    /// alone, as AutoCAD 2021's for one picked with Ctrl, and a row typed changes it.
    /// </summary>
    public class AttributeByHandleTests
    {
        private static (CadDocument, DxfBlockReference, DxfAttributeReference) Drawing()
        {
            CadDocument document = Blank();
            var block = new DxfBlockTableRecord { Name = "AB" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(30, 0, 0)));
            var insert = new DxfBlockReference(new GeoPoint3(50, 50, 0), block);
            document.Database.ModelSpace.AppendEntity(insert);
            var attribute = new DxfAttributeReference
            {
                Tag = "TAG1",
                TextString = "val1",
                Position = new GeoPoint3(50, 55, 0),
                Height = 5.0,
            };
            insert.AttributeCollection.AppendAttribute(attribute);
            return (document, insert, attribute);
        }

        private static string Row(CadSelectionInfo info, string label) =>
            info.Groups.SelectMany(g => g.Rows).FirstOrDefault(r => r.Label == label)?.Value;

        [Fact]
        public void The_rows_of_an_attribute_are_told_by_its_handle()
        {
            var (document, _, attribute) = Drawing();

            CadSelectionInfo info = CadProperties.Describe(document, null, new[] { attribute.Handle });

            Assert.Equal("Attribute (1)", info.Label);
            Assert.Equal("TAG1", Row(info, "Tag"));
            Assert.Equal("val1", Row(info, "Value"));
            Assert.Null(Row(info, "Contents"));
            Assert.Equal("No", Row(info, "Invisible"));
            Assert.Equal("No", Row(info, "Lock position"));
            Assert.Equal("5.0000", Row(info, "Height"));
            Assert.Equal("Attribute (1)", CadProperties.Kinds(document, new[] { attribute.Handle }).Single().Label);
        }

        [Fact]
        public void A_value_typed_for_an_attribute_changes_it_and_undoes()
        {
            var (document, insert, attribute) = Drawing();
            string handle = attribute.Handle;

            Assert.True(CadPropertyEditor.Set(document, new[] { handle }, "Value", "val2").Succeeded);
            Assert.Equal("val2", insert.AttributeCollection.First().TextString);

            Assert.True(CadPropertyEditor.Set(document, new[] { handle }, "Height", "8").Succeeded);
            Assert.Equal(8.0, insert.AttributeCollection.First().Height);

            document.Undo();
            document.Undo();
            Assert.Equal(
                "val1",
                ((DxfBlockReference)document.FindEntity(insert.Handle)).AttributeCollection.First().TextString
            );

            document.Redo();
            Assert.Equal(
                "val2",
                ((DxfBlockReference)document.FindEntity(insert.Handle)).AttributeCollection.First().TextString
            );
            AssertReopens(document);
        }
    }
}
