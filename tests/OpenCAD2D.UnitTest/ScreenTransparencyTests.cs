using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>TRANSPARENCYDISPLAY: the screen's display lists carry the transparency of objects only where the drawing shows it.</summary>
    [Collection(ViewerSpeedCollection.Name)] // CadRender sets the canvas's measure, which other tests read as none.
    public sealed class ScreenTransparencyTests : IDisposable
    {
        private readonly Func<string, bool, bool, string, double> _measure = CadTrueTypeFonts.MeasureWidth;
        private readonly Func<string, bool, bool, int, string> _fallback = CadTrueTypeFonts.FallbackFamily;
        private readonly Func<string, bool, bool, double> _em = CadTextInk.CanvasEm;

        public void Dispose()
        {
            CadTrueTypeFonts.MeasureWidth = _measure;
            CadTrueTypeFonts.FallbackFamily = _fallback;
            CadTextInk.CanvasEm = _em;
        }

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

        // Red, transparency 50 by itself, by its layer, by its block, and on the objects that are not plain lines.
        private static CadDocument Kind(string kind, bool transparent)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var half = transparent ? new DxfTransparency(127) : DxfTransparency.ByLayer;
            var red = DxfColor.FromRgb(255, 0, 0);
            var square = new[]
            {
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 0, 0),
                new GeoPoint3(100, 50, 0),
                new GeoPoint3(0, 50, 0),
            };
            DxfEntity made;

            if (kind == "Layer")
            {
                var layer = new DxfLayerTableRecord { Name = "Faint", Color = red };

                if (transparent)
                {
                    layer.Transparency = new DxfTransparency(127);
                }

                database.LayerTable.Add(layer);
                made = new DxfLine(square[0], square[1]) { Layer = "Faint" };
            }
            else if (kind == "Block")
            {
                var block = new DxfBlockTableRecord { Name = "BLK" };
                database.BlockTable.Add(block);
                block.AppendEntity(
                    new DxfLine(square[0], square[1]) { Color = red, Transparency = DxfTransparency.ByBlock }
                );
                made = new DxfBlockReference(new GeoPoint3(0, 0, 0), block) { Transparency = half };
            }
            else if (kind == "Solid")
            {
                made = new DxfSolid(square[0], square[1], square[3], square[2]) { Color = red, Transparency = half };
            }
            else if (kind == "Text")
            {
                made = new DxfDBText
                {
                    TextString = "HHHH",
                    Height = 40,
                    Color = red,
                    Transparency = half,
                };
            }
            else
            {
                var hatch = new DxfHatch { Color = red, Transparency = half };
                hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
                hatch.AppendLoop(
                    DxfHatchLoopTypes.External | DxfHatchLoopTypes.Polyline,
                    new[] { new GeoPoint2(0, 0), new GeoPoint2(100, 0), new GeoPoint2(100, 50), new GeoPoint2(0, 50) },
                    new[] { 0.0, 0.0, 0.0, 0.0 }
                );

                if (kind == "Gradient")
                {
                    hatch.SetGradient(DxfGradientPatternType.PreDefinedGradient, "LINEAR");
                    hatch.SetGradientColors(new[] { new DxfGradientColor(red, 0f), new DxfGradientColor(red, 1f) });
                }

                made = hatch;
            }

            database.ModelSpace.AppendEntity(made);
            CadDocument document = CadDocument.From(database, "k.dxf");
            document.TransparencyDisplay = true;
            return document;
        }

        [Theory]
        [InlineData("Layer")]
        [InlineData("Block")]
        [InlineData("Solid")]
        [InlineData("Text")]
        [InlineData("Hatch")]
        [InlineData("Gradient")]
        public void EachKindOfObjectIsHalfAsBrightWhereItIsTransparent(string kind)
        {
            var options = new CadRenderOptions { Width = 200, Height = 100 };

            int bright = PeakRed(CadRender.Draw(Kind(kind, false), options));
            int faint = PeakRed(CadRender.Draw(Kind(kind, true), options));

            Assert.True(bright > 100, "opaque " + bright);
            Assert.InRange(faint, bright / 4, bright * 3 / 4);
        }

        private static int PeakRed(CadRenderImage image)
        {
            int peak = 0;

            for (int i = 0; i < image.Rgb.Length; i += 3)
            {
                peak = Math.Max(peak, image.Rgb[i]);
            }

            return peak;
        }
    }
}
