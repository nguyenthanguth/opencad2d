using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The presenter's walks over the fields a field holds, on FIELD objects AutoCAD does not write but a file may hold: a
    /// ring, a chain 10 000 deep, 40 levels each naming the next twice, and 32 levels whose codes each name their one field
    /// twice.
    /// </summary>
    public class FieldGraphTests
    {
        private const string Author = "%<\\AcVar Author>%";

        public enum Shape
        {
            Ring,
            Chain,
            Wide,
            Twice,
        }

        private static CadFieldContext Context(CadDocument document) =>
            new CadFieldContext(document, CadFieldContexts.Demand) { Login = "Jane" };

        // A drawing with a TEXT of one field, that field given the fields of the shape under it, written into its text. Not
        // yet opened as a document, which updates its fields.
        private static DxfDatabase Make(Shape shape, out DxfDBText text)
        {
            var database = new DxfDatabase("AC1032");
            var made = new DxfDBText
            {
                TextString = "x",
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
            };
            database.ModelSpace.AppendEntity(made);
            Assert.True(CadFields.Set(made, Author, Context(CadDocument.From(database, "a.dxf"))));
            string top = made.GetField().GetChildren()[0].Handle;
            string saved = database.ToText();

            int levels =
                shape == Shape.Chain ? 10000
                : shape == Shape.Wide ? 40
                : shape == Shape.Twice ? 32
                : 2;
            Func<int, string> handle = i => i == 0 ? top : (0xF0000 + i).ToString("X", CultureInfo.InvariantCulture);
            Func<int, string> under = i =>
            {
                bool last = i == levels - 1;

                if (last && shape != Shape.Ring)
                {
                    return Code("\\AcExpr (1)");
                }

                string next = handle(last ? 0 : i + 1);
                string first = "%<\\_FldIdx 0>%";

                switch (shape)
                {
                    case Shape.Wide:
                        return Code("\\AcExpr (" + first + "+%<\\_FldIdx 1>%)", next, next);
                    case Shape.Twice:
                        return Code("\\AcExpr (" + first + "+" + first + ")", next);
                    default:
                        return Code("\\AcExpr (" + first + ")", next);
                }
            };

            var records = new StringBuilder();

            for (int i = 1; i < levels; i++)
            {
                string owner = handle(i - 1);
                records
                    .Append("  0\nFIELD\n  5\n")
                    .Append(handle(i))
                    .Append("\n102\n{ACAD_REACTORS\n330\n")
                    .Append(owner)
                    .Append("\n102\n}\n330\n")
                    .Append(owner)
                    .Append("\n100\nAcDbField\n  1\nAcExpr\n")
                    .Append(under(i))
                    .Append(" 97\n0\n 91\n63\n301\n1\n 98\n1\n");
            }

            int start = saved.IndexOf("  5\n" + top + "\n", StringComparison.Ordinal);
            int at = saved.IndexOf("  1\nAcVar\n", start, StringComparison.Ordinal);
            int end = saved.IndexOf(" 97\n", at, StringComparison.Ordinal);
            saved = saved.Substring(0, at) + "  1\nAcExpr\n" + under(0) + saved.Substring(end);
            int close = saved.LastIndexOf("  0\nENDSEC\n", StringComparison.Ordinal);
            saved = saved.Insert(close, records.ToString());

            DxfDatabase read = DxfDatabase.Parse(saved);
            text = read.ModelSpace.OfType<DxfDBText>().Single();
            return read;
        }

        private static string Code(string code, params string[] children) =>
            "  2\n"
            + code
            + "\n 90\n"
            + children.Length.ToString(CultureInfo.InvariantCulture)
            + "\n"
            + string.Concat(children.Select(c => "360\n" + c + "\n"));

        [Theory]
        [InlineData(Shape.Ring)]
        [InlineData(Shape.Chain)]
        [InlineData(Shape.Wide)]
        [InlineData(Shape.Twice)]
        public void TheCodesOfAText_End(Shape shape)
        {
            Make(shape, out DxfDBText text);

            string codes = CadFields.CodesOf(text);

            Assert.StartsWith("%<\\AcExpr (", codes);
            Assert.EndsWith(">%", codes);
            Assert.InRange(codes.Length, 30, 4000000);
            Assert.InRange(text.GetTextWithFieldCodes().Length, 30, 4000000);
            Assert.Single(CadFields.ShownOf(text));
        }

        [Theory]
        [InlineData(Shape.Ring)]
        [InlineData(Shape.Chain)]
        [InlineData(Shape.Wide)]
        [InlineData(Shape.Twice)]
        public void TheFieldsOfAText_AreUpdatedAndTakenBack(Shape shape)
        {
            CadDocument document = CadDocument.From(Make(shape, out _), "a.dxf");
            DxfDBText text = document.Database.ModelSpace.OfType<DxfDBText>().Single();
            var undo = new List<Action>();

            CadFields.UpdateAll(document, CadFieldContexts.Save, undo: undo);
            CadFields.Update(text, Context(document));
            undo.ForEach(back => back());

            Assert.True(CadFields.Has(text));
            Assert.NotEmpty(document.Database.ToText());
        }
    }
}
