using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// COPY of a text or an attribute definition keeps its field, and INSERT gives an attribute whose default is taken as it is
    /// the definition's field, as AutoCAD 2021 keeps them.
    /// </summary>
    public sealed class FieldCopyTests
    {
        private const string Code = "By %<\\AcVar Login>%";

        [Theory]
        [InlineData("TEXT")]
        [InlineData("ATTDEF")]
        public void ACopy_KeepsTheField(string kind)
        {
            CadDocument document = Drawing(kind, out DxfDBText original);

            Run(Session(document), "COPY", new[] { original.Handle }, Enter, P(0, 0), P(10, 0), Enter);

            DxfDBText copy = document.ModelSpace.Block.OfType<DxfDBText>().Single(t => t.Handle != original.Handle);
            Assert.True(CadFields.Has(copy));
            Assert.Equal(Code, CadFields.CodesOf(copy));
            Assert.Equal(Code, CadFields.CodesOf(original));
        }

        [Fact]
        public void AnInsertThatTakesTheDefault_HasTheField_AndOneGivenWordsHasNone()
        {
            CadDocument document = Drawing("ATTDEF", out DxfDBText definition);
            CadCommandSession session = Session(document);
            Run(session, "BLOCK", "B", P(0, 0), new[] { definition.Handle }, Enter);

            Run(session, "-INSERT", "B", P(0, 0), "1", "1", "0", Enter);
            Run(session, "-INSERT", "B", P(50, 0), "1", "1", "0", "Other");

            DxfAttributeReference[] made = document
                .ModelSpace.Block.OfType<DxfBlockReference>()
                .Select(i => i.AttributeCollection.Single())
                .OrderBy(a => a.Position.X)
                .ToArray();
            Assert.Equal(Code, CadFields.CodesOf(made[0]));
            Assert.False(CadFields.Has(made[1]));
            Assert.Equal("Other", made[1].TextString);
        }

        private static CadDocument Drawing(string kind, out DxfDBText text)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "field.dxf");
            text =
                kind == "ATTDEF"
                    ? new DxfAttributeDefinition(new GeoPoint3(0, 0, 0), "x", "AUTHOR", "Author", null)
                    : new DxfDBText { TextString = "x", Height = 2.5 };
            document.ModelSpace.Block.AppendEntity(text);
            var context = new CadFieldContext(document, CadFieldContexts.Demand) { Login = "Jane" };
            CadFields.Set(text, Code, context);
            return document;
        }
    }
}
