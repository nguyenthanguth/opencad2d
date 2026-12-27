using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>TRANSPARENCYDISPLAY: the screen's display lists carry the transparency of objects only where the drawing shows it.</summary>
    public sealed class ScreenTransparencyTests
    {
        private static CadDocument LineOfTransparency50()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0))
            {
                Transparency = new DxfTransparency(127),
                Color = DxfColor.FromRgb(255, 0, 0),
            };
            database.ModelSpace.AppendEntity(line);
            return CadDocument.From(database, "t.dxf");
        }

        [Fact]
        public void ADocumentOnItsOwnDrawsEverythingOpaque()
        {
            CadDocument document = LineOfTransparency50();

            Assert.False(document.TransparencyDisplay);
            Assert.All(document.GetDisplay(document.ModelSpace).Items, i => Assert.Equal(255, i.Style.Alpha));
        }

        [Fact]
        public void ShownTransparencyIsInTheStylesAndGoesAgainWhenTurnedOff()
        {
            CadDocument document = LineOfTransparency50();
            document.GetDisplay(document.ModelSpace);

            document.TransparencyDisplay = true;
            byte shown = document.GetDisplay(document.ModelSpace).Items.Single().Style.Alpha;

            Assert.Equal(127, shown);
            document.TransparencyDisplay = false;
            Assert.Equal(255, document.GetDisplay(document.ModelSpace).Items.Single().Style.Alpha);
            Assert.False(document.IsModified);
        }

        [Fact]
        public void AnEditKeepsTheTransparencyShown()
        {
            CadDocument document = LineOfTransparency50();
            document.TransparencyDisplay = true;
            document.Regen();

            Assert.Equal(127, document.GetDisplay(document.ModelSpace).Items.Single().Style.Alpha);
        }

        [Fact]
        public void ThePictureOfATransparentLineIsHalfAsBright()
        {
            CadDocument opaque = LineOfTransparency50();
            CadDocument shown = LineOfTransparency50();
            shown.TransparencyDisplay = true;
            var options = new CadRenderOptions { Width = 200, Height = 100 };

            int bright = PeakRed(CadRender.Draw(opaque, options));
            int faint = PeakRed(CadRender.Draw(shown, options));

            Assert.True(bright > 100, "opaque " + bright);
            Assert.InRange(faint, bright / 4, bright * 3 / 4);
        }

        private static int PeakRed(CadRenderImage image)
        {
            int peak = 0;

            for (int i = 0; i < image.Rgb.Length; i += 3)
            {
                peak = System.Math.Max(peak, image.Rgb[i]);
            }

            return peak;
        }
    }
}
