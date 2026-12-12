using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// OLE frames whose picture is a metafile drawn as AutoCAD 2021 shows them: the presentation an Excel sheet keeps (a metafile
    /// of the standard form), a static metafile and a static enhanced metafile, each laid on the frame as a bitmap's picture is
    /// and played into a bitmap through GDI on Windows when it is drawn; an object with no picture, or one whose presentation
    /// is none, drawn as its frame with its kind written in it.
    /// </summary>
    public class OleMetafileDisplayTests
    {
        private static bool IsWindows => Environment.OSVersion.Platform == PlatformID.Win32NT;

        private static List<T> Items<T>(CadDocument document)
            where T : DisplayItem2 => document.GetDisplay(document.ModelSpace).Items.OfType<T>().ToList();

        private static byte[] Sheet(byte[] wmf, int width = 16000, int height = 8000) =>
            OleObjects.ExcelSheet(OleObjects.Presentation(wmf, width, height));

        /// <summary>The picture of an item as the renderer's cache decodes it, at once.</summary>
        private static SKBitmap Decoded(DisplayImage2 picture)
        {
            SKImage image = CadImageCache.Get(picture.PictureKey, picture.Picture, true);
            Assert.NotNull(image);
            return SKBitmap.FromImage(image);
        }

        [Fact]
        public void AnExcelSheetWithAMetafilePresentation_IsDrawnAsABitmapOfItsPicture()
        {
            if (!IsWindows)
            {
                return;
            }

            CadDocument document = OleObjects.Drawing(Sheet(OleObjects.RectangleMetafile(255, 0, 0)), out _);

            DisplayImage2 picture = Assert.Single(Items<DisplayImage2>(document));
            Assert.Empty(Items<DisplayText2>(document));
            Assert.Equal(10.0, picture.Bounds.MinX, 9);
            Assert.Equal(50.0, picture.Bounds.MaxX, 9);

            // The item holds the metafile, 160 by 80 millimetres, and the bitmap is made when it is drawn: 150 dots an inch.
            Assert.StartsWith("olemf:", picture.PictureKey, StringComparison.Ordinal);
            Assert.True(picture.Picture.Length < 200, "the metafile is " + picture.Picture.Length + " bytes");

            using (SKBitmap bitmap = Decoded(picture))
            {
                Assert.Equal(945, bitmap.Width);
                Assert.Equal(472, bitmap.Height);
                Assert.Equal(SKColors.Red, bitmap.GetPixel(472, 236));
            }
        }

        [Fact]
        public void AStaticMetafile_IsDrawnAsABitmapOfItsPicture()
        {
            if (!IsWindows)
            {
                return;
            }

            byte[] metafile = OleObjects.StaticMetafileObject(OleObjects.RectangleMetafile(0, 128, 0));
            CadDocument document = OleObjects.Drawing(metafile, out _);

            DisplayImage2 picture = Assert.Single(Items<DisplayImage2>(document));

            using (SKBitmap bitmap = Decoded(picture))
            {
                Assert.Equal(new SKColor(0, 128, 0), bitmap.GetPixel(100, 50));
            }
        }

        [Fact]
        public void AStaticEnhancedMetafile_IsDrawnAsABitmapOfItsPicture()
        {
            if (!IsWindows)
            {
                return;
            }

            byte[] emf = OleObjects.StaticEnhancedMetafileObject(OleObjects.RectangleEnhancedMetafile(0, 0, 255));
            CadDocument document = OleObjects.Drawing(emf, out _);

            DisplayImage2 picture = Assert.Single(Items<DisplayImage2>(document));

            using (SKBitmap bitmap = Decoded(picture))
            {
                Assert.Equal(SKColors.Blue, bitmap.GetPixel(100, 50));
            }
        }

        [Fact]
        public void ThePictureOfAMetafile_IsLaidOnTheFrameAndShowsInTheRenderedDrawing()
        {
            if (!IsWindows)
            {
                return;
            }

            CadDocument document = OleObjects.Drawing(Sheet(OleObjects.RectangleMetafile(255, 0, 0)), out _);
            var view = new CadView(200, 100);
            view.ZoomTo(new DisplayBox(10, 20, 50, 40));

            using (var bitmap = new SKBitmap(200, 100))
            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                renderer.Render(
                    canvas,
                    document,
                    document.ModelSpace,
                    view,
                    new CanvasOptions { Background = 0x203040 }
                );
                int x = (int)Math.Round(view.DrawingToScreen.X(30, 30));
                int y = (int)Math.Round(view.DrawingToScreen.Y(30, 30));
                Assert.Equal(SKColors.Red, bitmap.GetPixel(x, y));
            }
        }

        [Fact]
        public void TheTextOfAMetafile_ComesOutInKorean_AsGdiPicksTheFont()
        {
            if (!IsWindows)
            {
                return;
            }

            CadDocument document = OleObjects.Drawing(Sheet(OleObjects.KoreanMetafile(), 4000, 2000), out _);

            DisplayImage2 picture = Assert.Single(Items<DisplayImage2>(document));
            int dark = 0;

            using (SKBitmap bitmap = Decoded(picture))
            {
                for (int y = 0; y < bitmap.Height; y++)
                {
                    for (int x = 0; x < bitmap.Width; x++)
                    {
                        dark += bitmap.GetPixel(x, y).Red < 100 ? 1 : 0;
                    }
                }

                // Three syllables 60 units of 100 high are a good tenth of the picture in ink; a blank picture has none.
                Assert.True(dark > bitmap.Width * bitmap.Height / 40, "dark pixels " + dark);
            }
        }

        [Fact]
        public void TwoFramesOfOnePresentation_ShareOnePictureKey()
        {
            if (!IsWindows)
            {
                return;
            }

            CadDocument one = OleObjects.Drawing(Sheet(OleObjects.RectangleMetafile(255, 0, 0)), out _);
            CadDocument two = OleObjects.Drawing(Sheet(OleObjects.RectangleMetafile(255, 0, 0)), out _);
            CadDocument other = OleObjects.Drawing(Sheet(OleObjects.RectangleMetafile(0, 255, 0)), out _);

            string key = Assert.Single(Items<DisplayImage2>(one)).PictureKey;
            Assert.Equal(key, Assert.Single(Items<DisplayImage2>(two)).PictureKey);
            Assert.NotEqual(key, Assert.Single(Items<DisplayImage2>(other)).PictureKey);
        }

        [Fact]
        public void AnExcelSheetWithNoPresentation_IsDrawnAsItsFrameWithItsKindWritten()
        {
            CadDocument document = OleObjects.Drawing(OleObjects.ExcelSheet(null), out _);

            Assert.Empty(Items<DisplayImage2>(document));
            Assert.Single(Items<DisplayPolyline2>(document));
            Assert.Equal("Microsoft Excel Worksheet", Assert.Single(Items<DisplayText2>(document)).Text);
        }

        [Fact]
        public void APresentationOfNoPicture_IsDrawnAsItsFrameWithItsKindWritten()
        {
            byte[] noise = System.Text.Encoding.ASCII.GetBytes("this is no picture at all");
            CadDocument document = OleObjects.Drawing(
                OleObjects.ExcelSheet(OleObjects.Presentation(noise, 16000, 8000)),
                out _
            );

            Assert.Empty(Items<DisplayImage2>(document));
            Assert.Equal("Microsoft Excel Worksheet", Assert.Single(Items<DisplayText2>(document)).Text);
        }

        [Fact]
        public void AMetafileGdiDoesNotRead_GivesNoPixelsAndSaysWhy()
        {
            if (!IsWindows)
            {
                return;
            }

            Assert.Null(CadMetafileBitmap.ToPixels(new byte[200], null, out _, out _, out string why));
            Assert.False(string.IsNullOrEmpty(why));
            Assert.Null(CadMetafileBitmap.ToPixels(new byte[10], null, out _, out _, out string shortOne));
            Assert.False(string.IsNullOrEmpty(shortOne));
        }

        [Fact]
        public void AMetafileOfTwentyInches_IsDrawnAtNoMoreThan2048PixelsOnItsLongerSide()
        {
            if (!IsWindows)
            {
                return;
            }

            // 508 by 50.8 millimetres, 20 by 2 inches: 3 000 by 300 pixels at 150 dots an inch, held to 2 048 by 205.
            byte[] placeable = OleObjects.Placeable(OleObjects.RectangleMetafile(0, 0, 0));
            BitConverter.GetBytes((short)28800).CopyTo(placeable, 10);
            BitConverter.GetBytes((short)2880).CopyTo(placeable, 12);
            byte[] pixels = CadMetafileBitmap.ToPixels(placeable, null, out int width, out int height, out string why);

            Assert.NotNull(pixels);
            Assert.Null(why);
            Assert.Equal(2048, width);
            Assert.Equal(205, height);
            Assert.Equal(width * height * 4, pixels.Length);

            // An array long enough is drawn into, not left for a new one.
            byte[] again = CadMetafileBitmap.ToPixels(placeable, pixels, out _, out _, out _);
            Assert.Same(pixels, again);
        }

        [Fact]
        public void AnEnhancedMetafileOfTheMostExtremeFrame_DoesNotOverflowItsSize()
        {
            if (!IsWindows)
            {
                return;
            }

            // A frame from -2 000 000 000 to 2 000 000 000 hundredths of a millimetre: its width is over 2^31, and is no exception.
            byte[] emf = OleObjects.RectangleEnhancedMetafile(0, 0, 0);
            BitConverter.GetBytes(-2000000000).CopyTo(emf, 24);
            BitConverter.GetBytes(2000000000).CopyTo(emf, 32);

            byte[] pixels = CadMetafileBitmap.ToPixels(emf, null, out int width, out int height, out string why);

            Assert.True(pixels != null || !string.IsNullOrEmpty(why));
            Assert.True(width <= CadMetafileBitmap.LongestSide);
        }
    }
}
