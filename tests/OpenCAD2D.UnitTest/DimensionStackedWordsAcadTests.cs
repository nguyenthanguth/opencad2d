using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Words with stacked tolerances under DIMTOLJ 1 and 2, where AutoCAD 2021 puts them in accoreconsole with arial.ttf and
    /// ISO-25 sizes.
    /// </summary>
    public class DimensionStackedWordsAcadTests
    {
        [Theory]
        [InlineData("1", "0.1", "2", "0,0", "6,0", "_H", "3,-8", 15.560, -4.180)]
        [InlineData("2", "1", "0.2", "0,0", "10.554463,-30", "_V", "13.277232,-15", 9.456, -15.0)]
        public void TheWordsStandByTheWholeStack(
            string tolj,
            string plus,
            string minus,
            string first,
            string second,
            string direction,
            string line,
            double x,
            double y
        )
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "tol.dxf");
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);

            foreach (
                (string name, string value) in new[]
                {
                    ("DIMTXT", "2.5"),
                    ("DIMASZ", "2.5"),
                    ("DIMGAP", "0.625"),
                    ("DIMEXO", "0.625"),
                    ("DIMEXE", "1.25"),
                    ("DIMTAD", "1"),
                    ("DIMTIH", "0"),
                    ("DIMTOH", "0"),
                    ("DIMTFAC", "1"),
                    ("DIMTDEC", "2"),
                    ("DIMTZIN", "8"),
                    ("DIMZIN", "8"),
                    ("DIMDEC", "2"),
                    ("DIMDSEP", ","),
                    ("DIMTOL", "1"),
                    ("DIMTP", plus),
                    ("DIMTM", minus),
                    ("DIMTOLJ", tolj),
                }
            )
            {
                Run(session, name, value);
            }

            Run(session, "DIMLINEAR", first, second, direction, line);
            DxfMText words = document
                .ModelSpace.Block.OfType<DxfDimension>()
                .Single()
                .DimBlock.OfType<DxfMText>()
                .Single();

            Assert.Equal(x, words.Location.X, 2);
            Assert.Equal(y, words.Location.Y, 2);
        }
    }
}
