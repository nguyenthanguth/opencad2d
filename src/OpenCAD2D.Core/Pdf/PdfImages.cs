using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>
    /// The pictures of a PDF page turned into files the canvas decodes: a JPEG stays the JPEG it is (with the alpha of its soft or
    /// stencil mask beside it, in a container the renderer splits), any other picture (raw
    /// samples of 1, 2, 4, 8 or 16 bits, in any of the colour spaces the reader knows, with its soft mask or stencil mask) is
    /// written as a PNG of 8-bit red, green, blue and alpha. A picture of a kind the reader does not decode (JPEG 2000,
    /// JBIG2, CCITT fax, a JPEG in CMYK) gives null and the page notes it was left out.
    /// </summary>
    internal static class PdfImages
    {
        /// <summary>The most pixels a picture may have: a picture of more is left out rather than read into memory.</summary>
        private const long MostPixels = 40_000_000;

        /// <summary>
        /// The start of the picture key of a JPEG that carries a soft or stencil mask (<see cref="WithAlpha"/>): it tells the renderer's
        /// cache that the bytes are the container, to be split and its alpha laid on the decoded JPEG.
        /// </summary>
        internal const string AlphaKeyPrefix = "pdfmask:";

        private static readonly byte[] AlphaMagic = { (byte)'O', (byte)'C', (byte)'J', (byte)'A' };

        /// <summary>
        /// Makes the file of a picture.
        /// </summary>
        /// <param name="file">The PDF.</param>
        /// <param name="dictionary">The picture's dictionary (its stream's, or the inline picture's with the keys spelled out).</param>
        /// <param name="data">The picture's bytes with the filters up to a picture filter undone.</param>
        /// <param name="imageFilter">The picture filter the bytes are still in, or null.</param>
        /// <param name="resources">The resources colour spaces are looked up in.</param>
        /// <param name="fill">The colour a stencil mask paints, as 0xRRGGBB.</param>
        /// <param name="why">Why the picture was left out, where it was.</param>
        /// <returns>The file's bytes, or null.</returns>
        public static byte[] Make(
            PdfFile file,
            PdfDict dictionary,
            byte[] data,
            string imageFilter,
            PdfDict resources,
            int fill,
            out string why
        )
        {
            why = null;
            int width = (int)file.Number(Get(file, dictionary, "Width", "W"));
            int height = (int)file.Number(Get(file, dictionary, "Height", "H"));
            bool mask = Get(file, dictionary, "ImageMask", "IM") is bool m && m;

            if (width <= 0 || height <= 0 || (long)width * height > MostPixels)
            {
                why = CadTexts.Get("cmd.pdf-images.very-large-pictures");
                return null;
            }

            object spaceSpec = Get(file, dictionary, "ColorSpace", "CS");
            PdfColorSpace space =
                mask ? PdfColorSpace.Gray
                : spaceSpec == null ? PdfColorSpace.Gray
                : PdfColorSpace.Parse(file, spaceSpec, resources);

            if (imageFilter != null)
            {
                if ((imageFilter == "DCTDecode" || imageFilter == "DCT") && space.Components != 4 && !mask)
                {
                    byte[] alpha = MaskAlpha(file, dictionary, width, height, resources);
                    return alpha == null ? data : WithAlpha(data, alpha, width, height);
                }

                why =
                    imageFilter == "DCTDecode" || imageFilter == "DCT"
                        ? CadTexts.Get("cmd.pdf-images.cmyk-jpeg-pictures")
                    : imageFilter == "CCITTFaxDecode" || imageFilter == "CCF"
                        ? CadTexts.Get("cmd.pdf-images.fax-ccitt-pictures")
                    : imageFilter == "JPXDecode" ? "JPEG 2000 pictures"
                    : "JBIG2 pictures";
                return null;
            }

            int bits = mask ? 1 : (int)file.Number(Get(file, dictionary, "BitsPerComponent", "BPC"), 8);

            if (bits != 1 && bits != 2 && bits != 4 && bits != 8 && bits != 16)
            {
                why = CadTexts.Get("cmd.pdf-images.pictures-of-an-odd-depth");
                return null;
            }

            int n = space.Components;

            if (n <= 0)
            {
                why = CadTexts.Get("cmd.pdf-images.pictures-in-a-pattern-colour-space");
                return null;
            }

            double[] decode = file.Numbers(Get(file, dictionary, "Decode", "D"));
            double[] colorKey =
                !mask && file.Stream(file.Get(dictionary, "SMask")) == null
                    ? file.Numbers(file.Get(dictionary, "Mask"))
                    : null;

            if (colorKey != null && colorKey.Length < 2 * n)
            {
                colorKey = null;
            }

            var rgba = new byte[width * height * 4];
            long rowBytes = ((long)width * n * bits + 7) / 8;
            double max = Math.Pow(2.0, bits) - 1.0;
            bool indexed = space.IsIndexed;
            var sample = new double[n];
            var cache = new Dictionary<long, int>();

            for (int y = 0; y < height; y++)
            {
                long rowStart = y * rowBytes;

                for (int x = 0; x < width; x++)
                {
                    int at = (y * width + x) * 4;

                    if (mask)
                    {
                        int bit = BitAt(data, rowStart, x, 1);
                        bool paint =
                            decode != null && decode.Length >= 2 && decode[0] > decode[1] ? bit == 1 : bit == 0;

                        rgba[at] = (byte)(fill >> 16);
                        rgba[at + 1] = (byte)(fill >> 8);
                        rgba[at + 2] = (byte)fill;
                        rgba[at + 3] = paint ? (byte)255 : (byte)0;
                        continue;
                    }

                    long key = 0;
                    bool maskedOut = colorKey != null;

                    for (int c = 0; c < n; c++)
                    {
                        int raw = BitAt(data, rowStart, (long)x * n + c, bits);

                        if (maskedOut && (raw < colorKey[2 * c] || raw > colorKey[2 * c + 1]))
                        {
                            maskedOut = false;
                        }

                        key = (key << 16) ^ raw;
                        double d0;
                        double d1;

                        if (decode != null && 2 * c + 1 < decode.Length)
                        {
                            d0 = decode[2 * c];
                            d1 = decode[2 * c + 1];
                        }
                        else if (indexed)
                        {
                            d0 = 0.0;
                            d1 = max;
                        }
                        else
                        {
                            space.ComponentRange(c, out d0, out d1);
                        }

                        sample[c] = indexed ? d0 + raw * (d1 - d0) / max : d0 + raw / max * (d1 - d0);
                    }

                    int rgb;

                    if (n <= 3 && bits <= 8)
                    {
                        if (!cache.TryGetValue(key, out rgb))
                        {
                            rgb = space.ToRgb(sample);

                            if (cache.Count < 4096)
                            {
                                cache[key] = rgb;
                            }
                        }
                    }
                    else
                    {
                        rgb = space.ToRgb(sample);
                    }

                    rgba[at] = (byte)(rgb >> 16);
                    rgba[at + 1] = (byte)(rgb >> 8);
                    rgba[at + 2] = (byte)rgb;
                    rgba[at + 3] = maskedOut ? (byte)0 : (byte)255;
                }
            }

            ApplyMasks(file, dictionary, rgba, 4, 3, width, height, resources);
            return Png(rgba, width, height);
        }

        private static object Get(PdfFile file, PdfDict dictionary, string key, string shortKey) =>
            file.Get(dictionary, key) ?? file.Get(dictionary, shortKey);

        private static int BitAt(byte[] data, long rowStart, long index, int bits)
        {
            switch (bits)
            {
                case 8:
                    return rowStart + index < data.Length ? data[rowStart + index] : 0;
                case 16:
                    return rowStart + 2 * index + 1 < data.Length
                        ? (data[rowStart + 2 * index] << 8) | data[rowStart + 2 * index + 1]
                        : 0;
                default:
                    long bit = index * bits;
                    long at = rowStart + bit / 8;

                    if (at >= data.Length)
                    {
                        return 0;
                    }

                    int shift = 8 - bits - (int)(bit % 8);
                    return (data[at] >> shift) & ((1 << bits) - 1);
            }
        }

        /// <summary>
        /// The alpha a picture's soft mask or stencil mask gives, one byte for each pixel of <paramref name="width"/> by
        /// <paramref name="height"/>, for a picture that stays a JPEG (which this code does not decode).
        /// </summary>
        /// <returns>The alpha plane, the top row first; null where the picture has no mask, or the mask leaves every pixel whole.</returns>
        private static byte[] MaskAlpha(PdfFile file, PdfDict dictionary, int width, int height, PdfDict resources)
        {
            if (file.Stream(file.Get(dictionary, "SMask")) == null && file.Stream(file.Get(dictionary, "Mask")) == null)
            {
                return null;
            }

            var alpha = new byte[width * height];

            for (int i = 0; i < alpha.Length; i++)
            {
                alpha[i] = 255;
            }

            ApplyMasks(file, dictionary, alpha, 1, 0, width, height, resources);
            return Array.Exists(alpha, a => a != 255) ? alpha : null;
        }

        /// <summary>A JPEG and the alpha plane of its mask in one array: "OCJA", the width, the height and the length of the JPEG (each 4 bytes, little endian), the JPEG, then width times height bytes of alpha.</summary>
        /// <param name="jpeg">The JPEG file.</param>
        /// <param name="alpha">The alpha, a byte for each pixel, the top row first.</param>
        /// <param name="width">The pixels across the alpha.</param>
        /// <param name="height">The pixels down.</param>
        /// <returns>The container, which the renderer's image cache reads under a key that starts with <see cref="AlphaKeyPrefix"/>.</returns>
        internal static byte[] WithAlpha(byte[] jpeg, byte[] alpha, int width, int height)
        {
            var container = new byte[16 + jpeg.Length + alpha.Length];
            Buffer.BlockCopy(AlphaMagic, 0, container, 0, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(width), 0, container, 4, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(height), 0, container, 8, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(jpeg.Length), 0, container, 12, 4);
            Buffer.BlockCopy(jpeg, 0, container, 16, jpeg.Length);
            Buffer.BlockCopy(alpha, 0, container, 16 + jpeg.Length, alpha.Length);
            return container;
        }

        /// <summary>Whether the bytes are a container made by <see cref="WithAlpha"/>.</summary>
        internal static bool HasAlpha(byte[] bytes) =>
            bytes != null
            && bytes.Length >= 16
            && bytes[0] == AlphaMagic[0]
            && bytes[1] == AlphaMagic[1]
            && bytes[2] == AlphaMagic[2]
            && bytes[3] == AlphaMagic[3];

        /// <summary>Splits a container made by <see cref="WithAlpha"/>.</summary>
        /// <param name="container">The container.</param>
        /// <param name="jpeg">The JPEG file.</param>
        /// <param name="alpha">The alpha plane.</param>
        /// <param name="width">The pixels across the alpha.</param>
        /// <param name="height">The pixels down.</param>
        /// <returns>True where the bytes are a whole container.</returns>
        internal static bool TrySplit(
            byte[] container,
            out byte[] jpeg,
            out byte[] alpha,
            out int width,
            out int height
        )
        {
            jpeg = null;
            alpha = null;
            width = 0;
            height = 0;

            if (!HasAlpha(container))
            {
                return false;
            }

            width = BitConverter.ToInt32(container, 4);
            height = BitConverter.ToInt32(container, 8);
            int length = BitConverter.ToInt32(container, 12);

            if (width <= 0 || height <= 0 || length < 0 || 16L + length + (long)width * height != container.Length)
            {
                return false;
            }

            jpeg = new byte[length];
            alpha = new byte[width * height];
            Buffer.BlockCopy(container, 16, jpeg, 0, length);
            Buffer.BlockCopy(container, 16 + length, alpha, 0, alpha.Length);
            return true;
        }

        /// <summary>The soft mask or stencil mask of a picture, laid into its alpha: the byte at <c>offset</c> of every <c>stride</c> bytes (3 of 4 in red, green, blue and alpha; 0 of 1 in an alpha plane).</summary>
        private static void ApplyMasks(
            PdfFile file,
            PdfDict dictionary,
            byte[] rgba,
            int stride,
            int offset,
            int width,
            int height,
            PdfDict resources
        )
        {
            PdfStream soft = file.Stream(file.Get(dictionary, "SMask"));
            PdfStream stencil = soft == null ? file.Stream(file.Get(dictionary, "Mask")) : null;
            PdfStream source = soft ?? stencil;

            if (source == null)
            {
                return;
            }

            try
            {
                byte[] bytes = file.Decode(source, out string filter, out _);

                if (filter != null)
                {
                    return;
                }

                PdfDict d = source.Dictionary;
                int mw = (int)file.Number(file.Get(d, "Width"));
                int mh = (int)file.Number(file.Get(d, "Height"));
                int bits = soft != null ? (int)file.Number(file.Get(d, "BitsPerComponent"), 8) : 1;

                if (mw <= 0 || mh <= 0 || (bits != 1 && bits != 2 && bits != 4 && bits != 8 && bits != 16))
                {
                    return;
                }

                double[] decode = file.Numbers(file.Get(d, "Decode"));
                double d0 = decode != null && decode.Length >= 2 && Guard.IsFinite(decode[0]) ? decode[0] : 0.0;
                double d1 = decode != null && decode.Length >= 2 && Guard.IsFinite(decode[1]) ? decode[1] : 1.0;
                long rowBytes = ((long)mw * bits + 7) / 8;
                double max = Math.Pow(2.0, bits) - 1.0;

                for (int y = 0; y < height; y++)
                {
                    int my = (int)Math.Min(mh - 1, (long)y * mh / height);

                    for (int x = 0; x < width; x++)
                    {
                        int mx = (int)Math.Min(mw - 1, (long)x * mw / width);
                        int raw = BitAt(bytes, my * rowBytes, mx, bits);
                        double v = d0 + raw / max * (d1 - d0);
                        v = double.IsNaN(v) ? 0.0 : Math.Max(0.0, Math.Min(1.0, v));

                        // A stencil: 1 masks the sample out (transparent), 0 keeps it. A soft mask is the alpha itself.
                        double alpha = soft != null ? v : 1.0 - v;
                        int at = (y * width + x) * stride + offset;
                        rgba[at] = (byte)Math.Max(0, Math.Min(255, (int)(alpha * rgba[at] + 0.5)));
                    }
                }
            }
            catch (PdfException)
            {
                // A mask that cannot be read leaves the picture whole.
            }
        }

        /// <summary>Writes 8-bit red, green, blue and alpha as a PNG file.</summary>
        public static byte[] Png(byte[] rgba, int width, int height)
        {
            var raw = new byte[height * (width * 4 + 1)];

            for (int y = 0; y < height; y++)
            {
                Buffer.BlockCopy(rgba, y * width * 4, raw, y * (width * 4 + 1) + 1, width * 4);
            }

            byte[] zlib = CadPlotStyleSheet.Zlib(raw, CompressionLevel.Fastest);

            var png = new MemoryStream();
            png.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, 0, 8);
            var header = new byte[13];
            Put(header, 0, (uint)width);
            Put(header, 4, (uint)height);
            header[8] = 8;
            header[9] = 6;
            Chunk(png, "IHDR", header);
            Chunk(png, "IDAT", zlib);
            Chunk(png, "IEND", new byte[0]);
            return png.ToArray();
        }

        private static void Put(byte[] bytes, int at, uint value)
        {
            bytes[at] = (byte)(value >> 24);
            bytes[at + 1] = (byte)(value >> 16);
            bytes[at + 2] = (byte)(value >> 8);
            bytes[at + 3] = (byte)value;
        }

        private static void Chunk(Stream stream, string type, byte[] data)
        {
            var length = new byte[4];
            Put(length, 0, (uint)data.Length);
            stream.Write(length, 0, 4);
            var body = new byte[4 + data.Length];

            for (int i = 0; i < 4; i++)
            {
                body[i] = (byte)type[i];
            }

            Buffer.BlockCopy(data, 0, body, 4, data.Length);
            stream.Write(body, 0, body.Length);
            var crc = new byte[4];
            Put(crc, 0, Crc(body));
            stream.Write(crc, 0, 4);
        }

        private static uint[] _table;

        private static uint Crc(byte[] bytes)
        {
            if (_table == null)
            {
                var table = new uint[256];

                for (uint n = 0; n < 256; n++)
                {
                    uint c = n;

                    for (int k = 0; k < 8; k++)
                    {
                        c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                    }

                    table[n] = c;
                }

                _table = table;
            }

            uint crc = 0xFFFFFFFFu;

            foreach (byte v in bytes)
            {
                crc = _table[(crc ^ v) & 0xFF] ^ (crc >> 8);
            }

            return crc ^ 0xFFFFFFFFu;
        }
    }
}
