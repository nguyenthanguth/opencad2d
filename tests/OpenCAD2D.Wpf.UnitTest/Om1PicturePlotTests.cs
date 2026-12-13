using System;
using System.IO;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A raster image on a layer 50 per cent transparent plots as the layer says when the plot's transparency is on: a solid blue
    /// picture over a red hatch comes out purple, as a hatch on that layer does, and stays solid blue with the transparency off.
    /// </summary>
    public sealed class Om1PicturePlotTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private SKColor PlotCentre(bool transparency)
        {
            string png = Path.Combine(_folder.FullPath, "blue.png");

            using (var bitmap = new SKBitmap(8, 8, SKColorType.Bgra8888, SKAlphaType.Premul))
            {
                bitmap.Erase(new SKColor(0, 0, 255, 255));

                using (SKImage image = SKImage.FromBitmap(bitmap))
                using (SKData data = image.Encode(SKEncodedImageFormat.Png, 100))
                using (FileStream stream = File.Create(png))
                {
                    data.SaveTo(stream);
                }
            }

            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Half", Transparency = new DxfTransparency(127) });
            var red = new DxfHatch { Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1) };
            db.ModelSpace.AppendEntity(red);
            red.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            red.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(100, 0), new GeoPoint2(100, 100), new GeoPoint2(0, 100) },
                null
            );
            DxfDBDictionary dictionary = DxfRasterImageDef.CreateImageDictionary(db);
            var definition = new DxfRasterImageDef(png, new GeoVector2(8, 8));
            dictionary.SetAt("blue", definition);
            var picture = new DxfRasterImage(definition) { Layer = "Half" };
            picture.SetOrientation(new GeoPoint3(20, 20, 0), new GeoVector3(60, 0, 0), new GeoVector3(0, 60, 0));
            db.ModelSpace.AppendEntity(picture);
            CadDocument document = CadDocument.From(db, Path.Combine(_folder.FullPath, "picture.dxf"));

            var settings = new CadPlotSettings
            {
                Area = CadPlotArea.Window,
                Window = new DisplayBox(0, 0, 100, 100),
                Centered = false,
                FitToPaper = true,
                PlotTransparency = transparency,
            };
            settings.UseDevice(CadPlotSettings.PngDevice);
            settings.Paper = CadPaper.Pixels(200, 200);
            settings.StyleTable = CadPlotStyleTable.None;
            string output = Path.Combine(_folder.FullPath, "plot.png");
            CadRasterWriter.WritePlot(output, document, document.ModelSpace, settings, DisplayBox.Empty);

            using (SKBitmap plotted = SKBitmap.Decode(output))
            {
                return plotted.GetPixel(plotted.Width / 2, plotted.Height / 2);
            }
        }

        [Fact]
        public void APictureOnAHalfTransparentLayer_PlotsBlendedOverTheHatch_WhenPlotTransparencyIsOn()
        {
            SKColor blended = PlotCentre(true);

            // 50 per cent blue over red: about (128, 0, 127).
            Assert.True(
                blended.Red >= 120 && blended.Red <= 136 && blended.Blue >= 120 && blended.Blue <= 136,
                "Expected about (128, 0, 127), got " + blended
            );
        }

        [Fact]
        public void APictureOnAHalfTransparentLayer_PlotsSolid_WhenPlotTransparencyIsOff()
        {
            SKColor solid = PlotCentre(false);

            Assert.True(solid.Red < 10 && solid.Blue > 245, "Expected solid blue, got " + solid);
        }
    }
}
