using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A diameter with its words on its line (DIMTAD 0) between the centre and the point picked, under DIMSD2: AutoCAD 2021
    /// in accoreconsole draws the line from the words and no arrowhead.
    /// </summary>
    public class DimensionDiameterSuppressedAcadTests
    {
        [Theory]
        [InlineData("0", "0,4.8", 0)]
        [InlineData("0", "0,2", 0)]
        [InlineData("1", "0,4.8", 1)]
        public void TheSecondArrowheadGoesWithItsLineUnderWordsOnIt(string tad, string location, int arrows)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "dia.dxf");
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);

            foreach (
                (string name, string value) in new[]
                {
                    ("DIMTXT", "2.5"),
                    ("DIMASZ", "2.5"),
                    ("DIMGAP", "0.625"),
                    ("DIMTIH", "0"),
                    ("DIMTOH", "0"),
                    ("DIMTOFL", "1"),
                    ("DIMEXE", "1.25"),
                    ("DIMTAD", tad),
                    ("DIMSD2", "1"),
                }
            )
            {
                Run(session, name, value);
            }

            Run(session, "CIRCLE", "0,0", "8");
            Run(session, "DIMDIAMETER", P(0, 8), location);
            DxfDimension dimension = document.ModelSpace.Block.OfType<DxfDimension>().Single();
            Run(session, "EXPLODE", new[] { dimension.Handle }, Enter);

            Assert.Equal(arrows, document.ModelSpace.Block.Where(e => !e.IsErased).OfType<DxfSolid>().Count());
        }
    }
}
