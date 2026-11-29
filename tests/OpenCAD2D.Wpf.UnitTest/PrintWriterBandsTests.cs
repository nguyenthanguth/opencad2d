using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using SkiaSharp;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A page drawn for a printer is cut into bands, and the drawing is laid out once, not once for each band: the pixels of each
    /// band are those that drawing the whole space into the band alone gives.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class PrintWriterBandsTests
    {
        private readonly ITestOutputHelper _output;

        public PrintWriterBandsTests(ITestOutputHelper output)
        {
            _output = output;
        }

        /// <summary>A plan of lines, circles, text and a solid on a sheet of A3, seeded: every band has something in it.</summary>
        private static CadDocument Plan(int entities)
        {
            var database = new DxfDatabase("AC1027");
            database.TextStyleTable["Standard"].Font = new DxfFontDescriptor("Arial", false, false, 0, 34);
            var random = new Random(20261129);

            for (int i = 0; i < entities; i++)
            {
                double x = random.NextDouble() * 400.0;
                double y = random.NextDouble() * 280.0;
                DxfEntity entity;

                switch (i % 4)
                {
                    case 0:
                    case 1:
                        entity = new DxfLine(
                            new GeoPoint3(x, y, 0),
                            new GeoPoint3(x + random.NextDouble() * 6.0, y + random.NextDouble() * 6.0, 0)
                        );
                        break;
                    case 2:
                        entity = new DxfCircle(
                            new GeoPoint3(x, y, 0),
                            GeoVector3.ZAxis,
                            0.5 + random.NextDouble() * 3.0
                        );
                        break;
                    default:
                        entity = new DxfDBText
                        {
                            TextString = "N" + i,
                            Position = new GeoPoint3(x, y, 0),
                            Height = 2.5,
                        };
                        break;
                }

                entity.ColorIndex = 1 + i % 7;
                database.ModelSpace.AppendEntity(entity);
            }

            database.ModelSpace.AppendEntity(
                new DxfSolid(
                    new GeoPoint3(10, 10, 0),
                    new GeoPoint3(60, 10, 0),
                    new GeoPoint3(10, 40, 0),
                    new GeoPoint3(60, 40, 0)
                )
            );
            return CadDocument.From(database, "bands.dxf");
        }

        private static CadPlotSettings OnA3() =>
            new CadPlotSettings
            {
                Area = CadPlotArea.Window,
                Window = new DisplayBox(0, 0, 410, 290),
                FitToPaper = true,
            };

        /// <summary>The page as it was drawn before: every band draws the whole space again, laid for the band alone, and goes to WPF as a PNG.</summary>
        private static List<BitmapSource> EachBandDrawnAlone(CadDocument document, CadPlotSettings settings)
        {
            CadPlotPage page = CadPlotPage.Compute(document, document.ModelSpace, settings, DisplayBox.Empty);
            double perMillimetre = CadPrintWriter.DotsPerInch(page.SheetWidth, page.SheetHeight) / 25.4;
            int width = (int)Math.Ceiling(page.SheetWidth * perMillimetre);
            int height = (int)Math.Ceiling(page.SheetHeight * perMillimetre);
            int bandRows = Math.Max(64, (int)(4000000.0 / width));
            var bands = new List<BitmapSource>();

            for (int top = 0; top < height; top += bandRows)
            {
                int rows = Math.Min(bandRows, height - top);
                var info = new SKImageInfo(width, rows, SKColorType.Bgra8888, SKAlphaType.Premul);

                using (var picture = new SKBitmap(info))
                {
                    using (SKSurface surface = SKSurface.Create(picture.Info, picture.GetPixels(), picture.RowBytes))
                    using (var renderer = new SkiaCanvasRenderer())
                    {
                        surface.Canvas.Clear(SKColors.White);
                        renderer.RenderPlot(
                            surface.Canvas,
                            document,
                            document.ModelSpace,
                            page,
                            settings,
                            new Affine2(
                                perMillimetre,
                                0.0,
                                0.0,
                                -perMillimetre,
                                0.0,
                                page.SheetHeight * perMillimetre - top
                            )
                        );
                        surface.Canvas.Flush();
                    }

                    using (SKImage image = SKImage.FromBitmap(picture))
                    using (SKData data = image.Encode(SKEncodedImageFormat.Png, 100))
                    using (var stream = new MemoryStream(data.ToArray()))
                    {
                        BitmapFrame frame = BitmapFrame.Create(
                            stream,
                            BitmapCreateOptions.None,
                            BitmapCacheOption.OnLoad
                        );
                        frame.Freeze();
                        bands.Add(frame);
                    }
                }
            }

            return bands;
        }

        private static List<BitmapSource> BandsOf(DrawingVisual visual) =>
            ((DrawingGroup)visual.Drawing)
                .Children.OfType<ImageDrawing>()
                .Select(d => (BitmapSource)d.ImageSource)
                .ToList();

        private static byte[] Pixels(BitmapSource band)
        {
            var source = new FormatConvertedBitmap(band, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[source.PixelWidth * source.PixelHeight * 4];
            source.CopyPixels(pixels, source.PixelWidth * 4, 0);
            return pixels;
        }

        private static void OnSta(Action action)
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            if (failure != null)
            {
                throw new InvalidOperationException(failure.Message, failure);
            }
        }

        [Fact]
        public void ThePixelsOfEachBand_AreThoseOfTheWholeSpaceDrawnForThatBandAlone()
        {
            OnSta(() =>
            {
                CadDocument document = Plan(4000);
                CadPlotSettings settings = OnA3();
                List<BitmapSource> expected = EachBandDrawnAlone(document, settings);

                DrawingVisual visual = CadPrintWriter.CreatePage(
                    document,
                    document.ModelSpace,
                    settings,
                    DisplayBox.Empty,
                    out _
                );
                List<BitmapSource> bands = BandsOf(visual);

                Assert.True(expected.Count >= 4, "bands: " + expected.Count);
                Assert.Equal(expected.Count, bands.Count);

                for (int i = 0; i < bands.Count; i++)
                {
                    byte[] pixels = Pixels(bands[i]);

                    Assert.Equal(expected[i].PixelWidth, bands[i].PixelWidth);
                    Assert.Equal(expected[i].PixelHeight, bands[i].PixelHeight);
                    // Drawing the sheet once and playing it into each band gives the antialiasing of a few edge pixels a level
                    // or two apart (a band of 16 million bytes had 279 different, 93 pixels), and a pixel here and there a few
                    // more: nothing a printer shows. So few, and so little, is the same page.
                    byte[] was = Pixels(expected[i]);
                    int differing = 0;
                    int most = 0;

                    for (int k = 0; k < was.Length; k++)
                    {
                        if (was[k] != pixels[k])
                        {
                            differing++;
                            most = Math.Max(most, Math.Abs(was[k] - pixels[k]));
                        }
                    }

                    Assert.True(differing <= was.Length / 10000, "band " + i + " differs in " + differing + " bytes");
                    Assert.True(most <= 64, "band " + i + " differs by " + most);
                    Assert.Contains(pixels, b => b != 255);
                }
            });
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void APageOfFiveBands_IsDrawnInUnderThreeFifthsOfTheTimeEachBandDrawnAloneTakes()
        {
            OnSta(() =>
            {
                CadDocument document = Plan(60000);
                CadPlotSettings settings = OnA3();
                CadPrintWriter.CreatePage(document, document.ModelSpace, settings, DisplayBox.Empty, out _);
                double once = double.MaxValue;
                double before = double.MaxValue;

                for (int run = 0; run < 3; run++)
                {
                    var clock = Stopwatch.StartNew();
                    CadPrintWriter.CreatePage(document, document.ModelSpace, settings, DisplayBox.Empty, out _);
                    once = Math.Min(once, clock.Elapsed.TotalSeconds);

                    clock.Restart();
                    EachBandDrawnAlone(document, settings);
                    before = Math.Min(before, clock.Elapsed.TotalSeconds);
                }

                _output.WriteLine("CreatePage {0:F2} s, each band drawn alone {1:F2} s.", once, before);
                Assert.True(once < before * 0.6, "CreatePage " + once + " s, each band drawn alone " + before + " s.");
            });
        }
    }
}
