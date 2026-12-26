using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The arrowheads of the two ends under DIMSAH, against AutoCAD 2021's (probe c8 ds in accoreconsole).</summary>
    public class DimensionArrowEndsTests
    {
        [Theory]
        [InlineData(".", ".", "_ARCHTICK", "_ARCHTICK")]
        [InlineData(".", "_DOT", "_ARCHTICK", "_DOT")]
        [InlineData("_DOT", ".", "_DOT", "_ARCHTICK")]
        public void AnEndThatNamesNoArrowhead_TakesDimblks(string one, string two, string first, string second)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DIMSAH", "1");
            Run(session, "DIMBLK", "_ARCHTICK");
            Run(session, "DIMBLK1", one);
            Run(session, "DIMBLK2", two);
            Run(session, "DIMLINEAR", P(0, 0), P(40, 0), P(20, 10));

            DxfDimension made = Assert.Single(All<DxfDimension>(document.ModelSpace));
            string[] ends = made
                .DimBlock.OfType<DxfBlockReference>()
                .OrderBy(insert => insert.Position.X)
                .Select(insert => insert.Name.ToUpperInvariant())
                .ToArray();

            Assert.Equal(new[] { first, second }, ends);
        }
    }
}
