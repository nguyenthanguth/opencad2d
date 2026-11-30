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
    }
}
#endif
