using System;
using System.IO;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The pictures kept for drawing are bounded by what they weigh: the ones asked for longest ago are let go.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class CadImageCacheCapacityTests
    {
        private static string Picture(string folder, int number)
        {
            string path = Path.Combine(folder, "p" + number + ".png");

            using (var bitmap = new SKBitmap(1000, 1000))
            {
                bitmap.Erase(new SKColor((byte)(number * 20), 10, 10));

                using (SKImage image = SKImage.FromBitmap(bitmap))
                using (SKData data = image.Encode(SKEncodedImageFormat.Png, 100))
                {
                    File.WriteAllBytes(path, data.ToArray());
                }
            }

            return path;
        }

        [Fact]
        public void SixPicturesOfFourMegabytes_UnderACapOfTenMegabytes_KeepTheLastTwo()
        {
            string folder = Path.Combine(Path.GetTempPath(), "cache-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            long was = CadImageCache.Capacity;

            try
            {
                CadImageCache.Capacity = 10L * 1000 * 1000;
                int before = CadImageCache.Count;
                SKImage[] first = new SKImage[6];

                for (int i = 0; i < 6; i++)
                {
                    first[i] = CadImageCache.Get(Picture(folder, i), 77, true);
                    Assert.NotNull(first[i]);
                }

                Assert.True(CadImageCache.Count - before <= 2, "kept " + (CadImageCache.Count - before));

                // The last two are still the same pictures; the first was let go and is decoded again, as another picture.
                Assert.Same(first[5], CadImageCache.Get(Path.Combine(folder, "p5.png"), 77, true));
                Assert.Same(first[4], CadImageCache.Get(Path.Combine(folder, "p4.png"), 77, true));
                Assert.NotSame(first[0], CadImageCache.Get(Path.Combine(folder, "p0.png"), 77, true));

                // A picture let go is still good for whoever held it.
                Assert.Equal(1000, first[1].Width);
            }
            finally
            {
                CadImageCache.Capacity = was;
                Directory.Delete(folder, true);
            }
        }
    }
}
