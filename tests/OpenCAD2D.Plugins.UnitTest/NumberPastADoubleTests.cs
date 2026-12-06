using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

#if NET8_0_OR_GREATER
namespace OpenCAD2D.Plugins.UnitTest
{
    /// <summary>
    /// A number written past a double in a field formula, on .NET 8 only: there <c>double.TryParse("1e400")</c> answers
    /// true with infinity, where .NET Framework answers false, so only here the formula reader has to refuse it itself.
    /// </summary>
    public sealed class NumberPastADoubleTests
    {
        [Theory]
        [InlineData("1/1e400")]
        [InlineData("1e400")]
        [InlineData("2*1e999")]
        [InlineData("-1e400")]
        public void AnMTextWithAnAcExprOfANumberPastADouble_ShowsTheErrorMark_AsAutoCAD2021DoesNotZero(string formula)
        {
            CadDocument document = PluginFiles.Circles();
            CadCommandSession session = PluginFiles.Session(document, CadCommandRegistry.CreateDefault());

            session.Feed("MTEXT");
            session.Feed("0,0");
            session.Feed("50,-10");
            session.Feed("%<\\AcExpr " + formula + ">%");

            DxfMText made = document.Database.ModelSpace.OfType<DxfMText>().Single();
            Assert.Equal("####", made.Contents);
        }

        [Fact]
        public void Properties_ObliqueSmallNegativeAngle_DoesNotDisplayNegativeZeroOnNet8()
        {
            var db = new DxfDatabase("AC1032") { Auprec = 0 };
            var text = new DxfDBText
            {
                TextString = "A",
                Height = 10.0,
                Oblique = -0.001,
            };
            db.ModelSpace.AppendEntity(text);
            CadDocument doc = CadDocument.From(db);

            string shown = CadProperties
                .Describe(doc, doc.ModelSpace, new[] { text.Handle })
                .Groups.SelectMany(g => g.Rows)
                .Single(r => r.Label == "Obliquing")
                .Value;
            Assert.Equal("0", shown);

            db.Auprec = 2;
            text.Oblique = -0.00001;
            string shown2 = CadProperties
                .Describe(doc, doc.ModelSpace, new[] { text.Handle })
                .Groups.SelectMany(g => g.Rows)
                .Single(r => r.Label == "Obliquing")
                .Value;
            Assert.Equal("0.00", shown2);
        }
    }
}
#endif
