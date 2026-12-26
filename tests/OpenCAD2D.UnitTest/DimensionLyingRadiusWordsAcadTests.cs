using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Words with a text angle on a radius that lies level: AutoCAD 2021 in accoreconsole stands them on the line, which stops
    /// where it meets their box, turned and grown by the gap (arial.ttf, ISO-25 sizes, a circle of 10).
    /// </summary>
    public class DimensionLyingRadiusWordsAcadTests
    {
        [Theory]
        [InlineData("30", "36,0", 36.0, 32.197)]
        [InlineData("90", "36,0", 36.0, 34.099)]
        [InlineData("180", "36,0", 36.0, 32.392)]
        [InlineData("90", "6,0", 3.099, 5.0)]
        public void TheWordsStandOnTheLine(string angle, string location, double x, double end)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "lying.dxf");
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);

            foreach (
                (string name, string value) in new[]
                {
                    ("DIMTXT", "2.5"),
                    ("DIMASZ", "2.5"),
                    ("DIMGAP", "0.625"),
                    ("DIMTAD", "1"),
                    ("DIMTIH", "0"),
                    ("DIMTOH", "0"),
                    ("DIMTOFL", "1"),
                    ("DIMCEN", "2.5"),
                    ("DIMZIN", "8"),
                }
            )
            {
                Run(session, name, value);
            }

            Run(session, "CIRCLE", "0,0", "10");
            Run(session, "DIMRADIUS", P(10, 0), "A", angle, location);
            DxfEntity[] parts = document
                .ModelSpace.Block.OfType<DxfDimension>()
                .Single()
                .DimBlock.Where(e => !e.IsErased)
                .ToArray();

            DxfMText words = parts.OfType<DxfMText>().Single();
            Assert.Equal(x, words.Location.X, 2);
            Assert.Equal(0.0, words.Location.Y, 2);
            // A level line of the radius stops at the words' box.
            Assert.Contains(parts.OfType<DxfLine>(), l =>
                System.Math.Abs(l.StartPoint.Y) < 0.01
                && System.Math.Abs(l.EndPoint.Y) < 0.01
                && (System.Math.Abs(l.StartPoint.X - end) < 0.01 || System.Math.Abs(l.EndPoint.X - end) < 0.01)
            );
        }
    }
}
