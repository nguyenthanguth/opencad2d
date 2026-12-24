using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A colour hatch of open loops alone is filled with nothing, as AutoCAD 2021 plots it.</summary>
    public class HatchOpenLoopsAloneTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ASolidOrGradientFillOfOpenLoopsAlone_DrawsNothing_AndKeepsItsExtents(bool gradient)
        {
            CadDocument document = Blank();
            var hatch = new DxfHatch();

            if (gradient)
            {
                hatch.SetGradient(DxfGradientPatternType.PreDefinedGradient, "LINEAR");
            }
            else
            {
                hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            }

            // The L of (10, 10), (90, 10), (90, 90), and a second L, neither closed: a plot of AutoCAD 2021 holds no fill.
            var open = DxfHatchLoopTypes.External | DxfHatchLoopTypes.Polyline | DxfHatchLoopTypes.NotClosed;
            hatch.AppendLoop(open, new[] { new GeoPoint2(10, 10), new GeoPoint2(90, 10), new GeoPoint2(90, 90) }, null);
            hatch.AppendLoop(open, new[] { new GeoPoint2(10, 30), new GeoPoint2(10, 95), new GeoPoint2(50, 95) }, null);
            document.Database.ModelSpace.AppendEntity(hatch);

            var items = document.GetDisplay(document.ModelSpace).Items.Where(i => i.Handle == hatch.Handle).ToList();

            Assert.Empty(items.OfType<DisplayFill2>());
            Assert.Empty(items.OfType<DisplayGradient2>());
            Assert.Empty(items.OfType<DisplayPolyline2>());
            Assert.Equal(95.0, document.GetDisplay(document.ModelSpace).Bounds.MaxY, 6);
        }
    }
}
