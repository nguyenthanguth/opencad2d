using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OpenCAD2D.Viewer
{
    /// <summary>The pixels of an image of a drawing as a frozen bitmap, with what AutoCAD does to them done.</summary>
    internal static class ViewerPictures
    {
        // The longer side a picture is kept at: a scan of 20 000 pixels is read smaller.
        private const int LongestSide = 4096;

        /// <summary>The bitmap of an image; null where it has none that can be read.</summary>
        /// <param name="picture">The image.</param>
        /// <param name="rgb">The colour of the image object, a bitonal picture's.</param>
        /// <param name="background">The ground, which fade takes the picture towards.</param>
        public static BitmapSource Read(DisplayImage2 picture, int rgb, int background)
        {
            try
            {
                BitmapSource read = Decode(picture);

                if (
                    read == null
                    || (!picture.IsBitonal && picture.Brightness == 50 && picture.Contrast == 50 && picture.Fade == 0)
                )
                {
                    return read;
                }

                return Toned(read, picture, rgb, background);
            }
            catch (Exception e)
                when (e is IOException
                    || e is UnauthorizedAccessException
                    || e is NotSupportedException
                    || e is FileFormatException
                    || e is ArgumentException
                    || e is OverflowException
                    || e is System.Runtime.InteropServices.COMException
                )
            {
                return null;
            }
        }

        private static BitmapSource Decode(DisplayImage2 picture)
        {
            byte[] bytes = picture.Picture;

            if (bytes == null)
            {
                if (string.IsNullOrEmpty(picture.FilePath) || !File.Exists(picture.FilePath))
                {
                    return null;
                }

                bytes = File.ReadAllBytes(picture.FilePath);
                return CadRasterReader.IsDecodedByThePlatform(picture.FilePath)
                    ? Platform(bytes) ?? Own(bytes, picture.FilePath)
                    : Own(bytes, picture.FilePath);
            }

            string key = picture.PictureKey ?? string.Empty;

            if (key.StartsWith(CadMetafileBitmap.KeyPrefix, StringComparison.Ordinal))
            {
                byte[] pixels = CadMetafileBitmap.ToPixels(
                    bytes,
                    null,
                    out int width,
                    out int height,
                    out _,
                    CadMetafileBitmap.LongestSide,
                    false
                );
                return pixels == null ? null : Frozen(width, height, PixelFormats.Bgr32, pixels);
            }

            if (key.StartsWith(PdfImages.AlphaKeyPrefix, StringComparison.Ordinal))
            {
                return PdfImages.TrySplit(bytes, out byte[] jpeg, out byte[] alpha, out int w, out int h)
                    ? Masked(Platform(jpeg), alpha, w, h)
                    : null;
            }

            return Platform(bytes);
        }

        private static BitmapSource Platform(byte[] bytes)
        {
            using (var stream = new MemoryStream(bytes, false))
            {
                BitmapFrame frame = BitmapDecoder
                    .Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None)
                    .Frames[0];
                int width = frame.PixelWidth;
                int height = frame.PixelHeight;
                stream.Position = 0;
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;

                if (Math.Max(width, height) > LongestSide)
                {
                    if (width >= height)
                    {
                        image.DecodePixelWidth = LongestSide;
                    }
                    else
                    {
                        image.DecodePixelHeight = LongestSide;
                    }
                }

                image.EndInit();
                image.Freeze();
                return image;
            }
        }

        // The formats Windows has no codec for (PCX, TGA), and the forms of BMP and TIFF it does not take.
        private static BitmapSource Own(byte[] bytes, string path)
        {
            if (!CadRasterReader.TryRead(bytes, path, true, out CadRaster raster))
            {
                return null;
            }

            byte[] pixels = raster.Rgba;

            for (int i = 0; i + 3 < pixels.Length; i += 4)
            {
                byte red = pixels[i];
                pixels[i] = pixels[i + 2];
                pixels[i + 2] = red;
            }

            return Frozen(raster.KeptWidth, raster.KeptHeight, PixelFormats.Bgra32, pixels);
        }

        private static BitmapSource Frozen(int width, int height, PixelFormat format, byte[] pixels)
        {
            BitmapSource image = BitmapSource.Create(width, height, 96, 96, format, null, pixels, width * 4);
            image.Freeze();
            return image;
        }

        private static byte[] PixelsOf(BitmapSource image)
        {
            BitmapSource bgra =
                image.Format == PixelFormats.Bgra32
                    ? image
                    : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0.0);
            var pixels = new byte[bgra.PixelWidth * bgra.PixelHeight * 4];
            bgra.CopyPixels(pixels, bgra.PixelWidth * 4, 0);
            return pixels;
        }

        // A picture of a PDF with the alpha of its soft mask, the mask laid over it by the nearest of its pixels.
        private static BitmapSource Masked(BitmapSource image, byte[] alpha, int alphaWidth, int alphaHeight)
        {
            if (image == null)
            {
                return null;
            }

            int width = image.PixelWidth;
            int height = image.PixelHeight;
            byte[] pixels = PixelsOf(image);

            for (int y = 0; y < height; y++)
            {
                int row = (int)Math.Min(alphaHeight - 1, (long)y * alphaHeight / height) * alphaWidth;

                for (int x = 0; x < width; x++)
                {
                    pixels[(y * width + x) * 4 + 3] = alpha[
                        row + (int)Math.Min(alphaWidth - 1, (long)x * alphaWidth / width)
                    ];
                }
            }

            return Frozen(width, height, PixelFormats.Bgra32, pixels);
        }

        // Brightness, contrast and fade; a bitonal picture's dark pixels in the object's colour and its light ones clear.
        private static BitmapSource Toned(BitmapSource image, DisplayImage2 picture, int rgb, int background)
        {
            byte[] pixels = PixelsOf(image);
            DisplayRules.PictureTone(picture, out float factor, out float shift, out float keep, out float fade);
            var channel = new byte[3][];

            // Blue, green, red, as the pixels lie.
            for (int c = 0; c < 3; c++)
            {
                float ground = ((background >> (8 * c)) & 0xFF) / 255f;
                channel[c] = new byte[256];

                for (int v = 0; v < 256; v++)
                {
                    float toned = keep * (factor * (v / 255f) + shift) + fade * ground;
                    channel[c][v] = (byte)Math.Round(255f * Math.Max(0f, Math.Min(1f, toned)));
                }
            }

            for (int i = 0; i + 3 < pixels.Length; i += 4)
            {
                if (picture.IsBitonal)
                {
                    double light = (0.2126 * pixels[i + 2] + 0.7152 * pixels[i + 1] + 0.0722 * pixels[i]) / 255.0;
                    pixels[i] = (byte)rgb;
                    pixels[i + 1] = (byte)(rgb >> 8);
                    pixels[i + 2] = (byte)(rgb >> 16);
                    pixels[i + 3] = (byte)Math.Round(255.0 * Math.Max(0.0, 1.0 - light));
                    continue;
                }

                pixels[i] = channel[0][pixels[i]];
                pixels[i + 1] = channel[1][pixels[i + 1]];
                pixels[i + 2] = channel[2][pixels[i + 2]];
            }

            return Frozen(image.PixelWidth, image.PixelHeight, PixelFormats.Bgra32, pixels);
        }
    }
}
