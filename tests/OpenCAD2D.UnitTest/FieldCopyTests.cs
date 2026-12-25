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

        /// <summary>
        /// A field that names an object copied with its text names the copy, as AutoCAD 2021's COPY, MIRROR and ARRAY give it
        /// (accoreconsole): a text copied alone goes on naming the object it named.
        /// </summary>
        [Theory]
        [InlineData("COPY")]
        [InlineData("MIRROR")]
        [InlineData("-ARRAY")]
        public void AFieldOfACopy_NamesTheObjectCopiedWithIt(string command)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "field.dxf");
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 10);
            document.ModelSpace.Block.AppendEntity(circle);
            var text = new DxfDBText { TextString = "x", Height = 2.5 };
            document.ModelSpace.Block.AppendEntity(text);
            CadFields.Set(text, Radius(circle), new CadFieldContext(document, CadFieldContexts.Demand));
            string[] both = { circle.Handle, text.Handle };
            CadCommandSession session = Session(document);

            if (command == "COPY")
            {
                Run(session, "COPY", both, Enter, P(0, 0), P(30, 0), Enter);
            }
            else if (command == "MIRROR")
            {
                Run(session, "MIRROR", both, Enter, P(20, 0), P(20, 10), "N");
            }
            else
            {
                Run(session, "-ARRAY", both, Enter, "R", "1", "2", "30");
            }

            DxfCircle made = document.ModelSpace.Block.OfType<DxfCircle>().Single(c => c.Handle != both[0]);
            DxfDBText copy = document.ModelSpace.Block.OfType<DxfDBText>().Single(t => t.Handle != both[1]);
            Assert.Equal(Radius(made), CadFields.CodesOf(copy));
            Assert.Equal(Radius(circle), CadFields.CodesOf(text));
            Assert.Equal(text.TextString, copy.TextString);

            Run(session, "COPY", new[] { text.Handle }, Enter, P(0, 0), P(0, 30), Enter);

            DxfDBText alone = document.ModelSpace.Block.OfType<DxfDBText>().Last();
            Assert.Equal(Radius(circle), CadFields.CodesOf(alone));
        }

        private static string Radius(DxfEntity circle) =>
            "R %<\\AcObjProp Object(%<\\_ObjId " + CadFields.Decimal(circle.Handle) + ">%).Radius>%";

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
