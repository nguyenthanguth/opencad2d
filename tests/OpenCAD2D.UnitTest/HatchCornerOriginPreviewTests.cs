using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// With the hatch origin at a corner of the boundary's extents, the preview of HATCH under the cursor is phased from the
    /// extents of all the areas picked and the one under the cursor together, as the one hatch they make is.
    /// </summary>
    public class HatchCornerOriginPreviewTests
    {
        private static void Square(CadDocument document, double x, double y)
        {
            var square = new DxfPolyline { Closed = true };
            square.AddVertexAt(0, new GeoPoint2(x, y), 0, 0, 0);
            square.AddVertexAt(1, new GeoPoint2(x + 10, y), 0, 0, 0);
            square.AddVertexAt(2, new GeoPoint2(x + 10, y + 10), 0, 0, 0);
            square.AddVertexAt(3, new GeoPoint2(x, y + 10), 0, 0, 0);
            document.Database.ModelSpace.AppendEntity(square);
        }

        private static List<double> Ends(IEnumerable<DisplayItem2> items) =>
            items
                .OfType<DisplaySegments2>()
                .SelectMany(i => i.Xy)
                .Select(v => System.Math.Round(v, 4))
                .OrderBy(v => v)
                .ToList();

        [Fact]
        public void ThePreviewOfASecondAreaIsPhasedAsTheHatchMadeOfBoth()
        {
            CadDocument document = Blank();
            Square(document, 0, 0);
            Square(document, 23.7, 5.3);
            document.HatchSettings.PatternName = "ANSI31";
            document.HatchSettings.Type = CadHatchType.Pattern;
            document.HatchSettings.Scale = 1.0;
            document.HatchSettings.OriginMode = CadHatchOriginMode.BottomLeft;
            CadCommandSession session = Session(document);
            Run(session, "HATCH", P(5, 5));

            List<double> previewed = Ends(session.Prompt.Preview.Items(P(28, 10)));
            Run(session, P(28, 10), Enter);
            DxfHatch hatch = Assert.Single(document.Database.ModelSpace.OfType<DxfHatch>());
            List<double> made = Ends(
                document.GetDisplay(document.ModelSpace).Items.Where(i => i.Handle == hatch.Handle)
            );

            Assert.NotEmpty(made);
            Assert.Equal(made, previewed);
        }
    }
}
