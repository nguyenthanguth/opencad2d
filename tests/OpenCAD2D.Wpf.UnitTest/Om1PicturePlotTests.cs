using System;
using System.Collections.Generic;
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

        /// <summary>A 1-bit BMP of 8 by 8 pixels, every pixel black (index 0), which AutoCAD takes for a bitonal image.</summary>
        private static void WriteBitonal(string path)
        {
            var bytes = new List<byte>();
            void Int(int v) => bytes.AddRange(BitConverter.GetBytes(v));
            void Short(short v) => bytes.AddRange(BitConverter.GetBytes(v));
            const int offset = 14 + 40 + 8;
            bytes.AddRange(new byte[] { (byte)'B', (byte)'M' });
            Int(offset + 8 * 4);
            Int(0);
            Int(offset);
            Int(40);
            Int(8);
            Int(8);
            Short(1);
            Short(1);
            Int(0);
            Int(8 * 4);
            Int(2835);
            Int(2835);
            Int(2);
            Int(0);
            bytes.AddRange(new byte[] { 0, 0, 0, 0, 255, 255, 255, 0 });
            bytes.AddRange(new byte[8 * 4]);
            File.WriteAllBytes(path, bytes.ToArray());
        }

        private SKColor PlotCentre(bool transparency, bool bitonal = false)
        {
            string png = Path.Combine(_folder.FullPath, bitonal ? "scan.bmp" : "blue.png");

            if (bitonal)
            {
                WriteBitonal(png);
            }
            else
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
            db.LayerTable.Add(
                new DxfLayerTableRecord
                {
                    Name = "Half",
                    Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5),
                    Transparency = new DxfTransparency(127),
                }
            );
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
        public void ABitonalScanOnAHalfTransparentLayer_PlotsHalfTransparentOnce_NotTwice()
        {
            SKColor blended = PlotCentre(true, bitonal: true);

            // The scan's black is drawn in the layer's blue, half transparent over the red hatch: about (128, 0, 127), where an
            // alpha taken twice would give a quarter blue, (191, 0, 64).
            Assert.True(
                blended.Red >= 120 && blended.Red <= 136 && blended.Blue >= 120 && blended.Blue <= 136,
                "Expected about (128, 0, 127), got " + blended
            );
        }

        [Fact]
        public void ABitonalScanOnAHalfTransparentLayer_PlotsSolid_WhenPlotTransparencyIsOff()
        {
            SKColor solid = PlotCentre(false, bitonal: true);

            Assert.True(solid.Red < 10 && solid.Blue > 245, "Expected solid blue, got " + solid);
        }

        [Fact]
        public void APictureOnAHalfTransparentLayer_PlotsSolid_WhenPlotTransparencyIsOff()
        {
            SKColor solid = PlotCentre(false);

            Assert.True(solid.Red < 10 && solid.Blue > 245, "Expected solid blue, got " + solid);
        }
    }
}
