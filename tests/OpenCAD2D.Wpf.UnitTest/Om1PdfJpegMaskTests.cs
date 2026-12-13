using System;
using System.Linq;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The JPEG of a PDF picture whose soft mask is half clear is drawn half clear: the alpha laid beside it is laid on it when it is decoded.</summary>
    public sealed class Om1PdfJpegMaskTests
    {
        [Fact]
        public void AJpegWithItsAlphaBeside_IsDecodedClearOnTheLeftAndSolidOnTheRight()
        {
            byte[] jpeg;

            using (var bitmap = new SKBitmap(8, 8, SKColorType.Bgra8888, SKAlphaType.Opaque))
            {
                bitmap.Erase(new SKColor(0, 0, 255));

                using (SKImage image = SKImage.FromBitmap(bitmap))
                using (SKData data = image.Encode(SKEncodedImageFormat.Jpeg, 100))
                {
                    jpeg = data.ToArray();
                }
            }

            // The soft mask is 4 by 4: its left two columns clear, its right two solid.
            byte[] alpha = Enumerable.Range(0, 16).Select(i => (byte)(i % 4 < 2 ? 0 : 255)).ToArray();
            byte[] container = PdfImages.WithAlpha(jpeg, alpha, 4, 4);

            // The image belongs to the cache, which disposes it: not disposed here.
            SKImage decoded = CadImageCache.Get(
                PdfImages.AlphaKeyPrefix + Guid.NewGuid().ToString("N"),
                container,
                true
            );

            using (var pixels = new SKBitmap(decoded.Width, decoded.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul))
            {
                Assert.True(decoded.ReadPixels(pixels.Info, pixels.GetPixels(), pixels.RowBytes, 0, 0));
                Assert.Equal(8, pixels.Width);
                Assert.Equal(0, pixels.GetPixel(1, 3).Alpha);
                Assert.Equal(255, pixels.GetPixel(6, 3).Alpha);
                Assert.True(pixels.GetPixel(6, 3).Blue > 240 && pixels.GetPixel(6, 3).Red < 20);
            }
        }
    }
}
