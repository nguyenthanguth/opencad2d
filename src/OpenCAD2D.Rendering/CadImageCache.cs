using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper;
using SkiaSharp;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The pictures of the images and OLE frames drawn, decoded once each, an image by its file and its time on disk, so that
    /// a picture changed is read again, an OLE frame by its bytes: off the window's thread for the canvas, which draws the
    /// frame alone until the picture is ready and is told by <see cref="Decoded"/>; at once for a plot, a test or a
    /// screenshot. A picture of more than 16 million pixels is kept at that size, as the screen shows no more.
    /// </summary>
    internal static class CadImageCache
    {
        // Reject extreme header sizes (> 2 billion pixels, > 8 GB raw RGBA) that cannot fit in memory before decoding.
        private const double MaxDecodedPixels = 2E9;

        // The pictures by file and time. Listed only to let the least recently used go, chosen by its number from the clock, never by order.
        private static readonly Dictionary<string, Entry> Entries = new Dictionary<string, Entry>(
            StringComparer.OrdinalIgnoreCase
        );
        private static readonly object Lock = new object();
        private static int _version;
        private static long _clock;
        private static readonly Scene Shared = new Scene();
        private static long _pressure;
        private static readonly ConditionalWeakTable<SKImage, Pressure> Pressures =
            new ConditionalWeakTable<SKImage, Pressure>();

        /// <summary>
        /// The most the decoded pictures kept may weigh, in bytes (four to a pixel): 512 MB, eight pictures of the largest size.
        /// When a picture is decoded and the cache is over this, the pictures least recently asked for are let go, except those of
        /// a scene (asked for in a pass of a <see cref="Scene"/> or the one before, see <see cref="BeginPass"/>) and the new one: the cap is soft, and a
        /// scene of nine pictures of 64 MB holds all nine. A picture let go is not disposed, as the canvas may be drawing it: it is
        /// freed when nothing holds it, and decoded again if it is asked for.
        /// </summary>
        internal static long Capacity = 512L * 1024 * 1024;

        /// <summary>
        /// The passes of one caller that draws, a canvas, a preview or a plot: a renderer makes one, and gives it to every call of
        /// the cache it makes. The pictures a scene asked for in its last pass and the one before are its own, kept while it lives, so
        /// that a plot or a preview drawn between two frames of the canvas does not count as a pass of the canvas's. The cache holds a
        /// scene weakly, so one nobody disposes of keeps nothing once it is collected.
        /// </summary>
        internal sealed class Scene : IDisposable
        {
            private long _pass;

            /// <summary>Gets the number of the scene's latest pass.</summary>
            internal long Pass => Interlocked.Read(ref _pass);

            /// <summary>Gets whether the caller is gone, and the pictures it asked for are kept for no one.</summary>
            internal volatile bool Released;

            internal void Begin() => Interlocked.Increment(ref _pass);

            /// <summary>Says the caller is gone: what it asked for is let go as the cache needs the room.</summary>
            public void Dispose() => Released = true;
        }

        /// <summary>
        /// Starts a pass of drawing for a scene, a frame of the canvas or a plot: the pictures it asks for in this pass and the one
        /// before are its scene, and are never let go while it lives, so that a scene of more pictures than <see cref="Capacity"/>
        /// holds goes over it (softly) rather than decoding and drawing again for ever. Each caller has a scene of its own: a plot or
        /// a preview drawn between two frames of the canvas is not a pass of the canvas's, and its pictures do not let go of the
        /// canvas's. A pass of no scene given is one of a scene the cache shares, as a test or a call of no renderer makes.
        /// </summary>
        /// <param name="scene">The caller's scene; null for the shared one.</param>
        internal static void BeginPass(Scene scene = null) => (scene ?? Shared).Begin();

        /// <summary>Gets how many bytes of decoded pictures the garbage collector has been told of and not yet told are freed.</summary>
        internal static long PressureBytes => Interlocked.Read(ref _pressure);

        /// <summary>Gets how many pictures are kept, those being decoded included.</summary>
        internal static int Count
        {
            get
            {
                lock (Lock)
                {
                    return Entries.Count;
                }
            }
        }

        /// <summary>Raised on a worker thread when a picture decoded off the window's thread is ready.</summary>
        internal static event EventHandler Decoded;

        /// <summary>Gets a number that grows each time a picture is ready, so that a picture kept of the drawing is drawn again.</summary>
        internal static int Version => Volatile.Read(ref _version);

        /// <summary>
        /// The picture of a file: decoded at once where <paramref name="wait"/> is true; else as decoded, null while it is being
        /// decoded on a worker thread. Null for a file that cannot be decoded.
        /// </summary>
        internal static SKImage Get(string path, long stamp, bool wait, Scene scene = null) =>
            Fetch(
                path + "|" + stamp.ToString(System.Globalization.CultureInfo.InvariantCulture),
                path,
                () => ReadFile(path),
                wait,
                scene
            );

        /// <summary>
        /// Reads a picture file: PNG, JPEG, GIF and BMP by the platform's decoders, and any other (TGA, PCX, TIFF, a DIB or an
        /// RLE bitmap), or one the platform cannot read, by the presenter's own (<see cref="CadRasterReader"/>).
        /// </summary>
        private static SKBitmap ReadFile(string path)
        {
            if (CadRasterReader.IsDecodedByThePlatform(path))
            {
                using (var stream = File.OpenRead(path))
                using (var codec = SKCodec.Create(stream))
                {
                    SKBitmap bitmap = DecodeCodec(
                        codec,
                        null,
                        path,
                        () => File.OpenRead(path),
                        out bool rejectedTooLarge
                    );

                    if (bitmap != null || rejectedTooLarge)
                    {
                        return bitmap;
                    }
                }
            }

            byte[] bytes = File.ReadAllBytes(path);

            if (!CadRasterReader.TryRead(bytes, path, true, out CadRaster raster))
            {
                return null;
            }

            return CopyRasterToBitmap(raster, SKAlphaType.Unpremul, null);
        }

        private static SKBitmap CopyRasterToBitmap(CadRaster raster, SKAlphaType alphaType, SKColorSpace colorSpace)
        {
            var made = new SKBitmap(
                new SKImageInfo(raster.KeptWidth, raster.KeptHeight, SKColorType.Rgba8888, alphaType, colorSpace)
            );

            try
            {
                IntPtr target = made.GetPixels();

                if (target == IntPtr.Zero)
                {
                    made.Dispose();
                    return null;
                }

                Marshal.Copy(raster.Rgba, 0, target, raster.Rgba.Length);
                return made;
            }
            catch
            {
                made.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Decodes a codec's picture: pictures up to <see cref="CadRasterReader.MostRawPixels"/> decode with the platform's
        /// exact path (so the caller's resize produces byte-identical pixels); larger pictures try codec-native downscaling,
        /// then streaming scanline downsampling into <see cref="CadRasterSink"/> without allocating a full-size bitmap,
        /// while rejecting extreme header dimensions above <see cref="MaxDecodedPixels"/> before allocating pixels.
        /// </summary>
        private static SKBitmap DecodeCodec(
            SKCodec codec,
            SKAlphaType? alphaType,
            string name,
            Func<Stream> reopen,
            out bool rejectedTooLarge
        )
        {
            rejectedTooLarge = false;

            if (codec == null)
            {
                return null;
            }

            SKImageInfo info = codec.Info;

            if (info.Width <= 0 || info.Height <= 0)
            {
                return null;
            }

            if (alphaType.HasValue)
            {
                info = info.WithAlphaType(alphaType.Value);
            }
            else if (info.AlphaType == SKAlphaType.Unpremul)
            {
                info = info.WithAlphaType(SKAlphaType.Premul);
            }

            double pixels = (double)info.Width * info.Height;

            if (pixels <= CadRasterReader.MostRawPixels)
            {
                return alphaType.HasValue ? SKBitmap.Decode(codec, info) : SKBitmap.Decode(codec);
            }

            float scale = (float)Math.Sqrt(CadRasterSink.MostPixels / pixels);
            SKSizeI scaled = codec.GetScaledDimensions(scale);

            if (
                scaled.Width > 0
                && scaled.Height > 0
                && (scaled.Width < info.Width || scaled.Height < info.Height)
                && (double)scaled.Width * scaled.Height <= CadRasterReader.MostRawPixels
            )
            {
                SKBitmap decoded = SKBitmap.Decode(codec, info.WithSize(scaled.Width, scaled.Height));

                if (decoded != null)
                {
                    return decoded;
                }
            }

            if (pixels > MaxDecodedPixels || (long)info.Width * 4L > 64L * 1024 * 1024)
            {
                rejectedTooLarge = true;
                GeometryHelperLog.Warn(
                    "CadImageCache: the picture "
                        + name
                        + " ("
                        + info.Width
                        + " by "
                        + info.Height
                        + " pixels) exceeds the maximum decoded size."
                );
                return null;
            }

            SKBitmap streamed = TryDecodeScanlines(codec, info);

            if (streamed != null)
            {
                return streamed;
            }

            if (codec.EncodedFormat == SKEncodedImageFormat.Png && reopen != null)
            {
                SKBitmap streamedPng = TryDecodePngScanlines(reopen, info);

                if (streamedPng != null)
                {
                    return streamedPng;
                }
            }

            return alphaType.HasValue ? SKBitmap.Decode(codec, info) : SKBitmap.Decode(codec);
        }

        private static SKBitmap TryDecodeScanlines(SKCodec codec, SKImageInfo info)
        {
            if (codec.ScanlineOrder != SKCodecScanlineOrder.TopDown)
            {
                return null;
            }

            SKAlphaType rowAlpha = info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul;
            var rowInfo = new SKImageInfo(info.Width, info.Height, SKColorType.Rgba8888, rowAlpha, info.ColorSpace);

            if (codec.StartScanlineDecode(rowInfo) != SKCodecResult.Success)
            {
                return null;
            }

            int rowBytes = info.Width * 4;
            var rowBuffer = new byte[rowBytes];
            var raster = new CadRaster { Width = info.Width, Height = info.Height };
            var sink = new CadRasterSink(raster);
            GCHandle pin = GCHandle.Alloc(rowBuffer, GCHandleType.Pinned);

            try
            {
                IntPtr rowPtr = pin.AddrOfPinnedObject();

                for (int y = 0; y < info.Height; y++)
                {
                    if (codec.GetScanlines(rowPtr, 1, rowBytes) <= 0)
                    {
                        break;
                    }

                    sink.Add(rowBuffer, 0);
                }
            }
            finally
            {
                pin.Free();
            }

            sink.Finish();
            return CopyRasterToBitmap(raster, rowAlpha, info.ColorSpace);
        }

        /// <summary>
        /// Streams a non-interlaced PNG row by row directly into <see cref="CadRasterSink"/> so very large PNGs (above
        /// <see cref="CadRasterReader.MostRawPixels"/>) downsample without allocating a full-size pixel buffer, because
        /// SkiaSharp's PNG codec does not implement <see cref="SKCodec.StartScanlineDecode(SKImageInfo)"/>.
        /// </summary>
        private static SKBitmap TryDecodePngScanlines(Func<Stream> reopen, SKImageInfo info)
        {
            using (Stream stream = reopen())
            {
                var sig = new byte[8];

                if (
                    !ReadExact(stream, sig, 0, 8)
                    || sig[0] != 137
                    || sig[1] != 80
                    || sig[2] != 78
                    || sig[3] != 71
                    || sig[4] != 13
                    || sig[5] != 10
                    || sig[6] != 26
                    || sig[7] != 10
                )
                {
                    return null;
                }

                int width = 0;
                int height = 0;
                byte bitDepth = 0;
                byte colorType = 0;
                byte[] palette = null;
                byte[] trns = null;
                int firstIdatLength = -1;
                var head = new byte[8];

                while (ReadExact(stream, head, 0, 8))
                {
                    int len = (head[0] << 24) | (head[1] << 16) | (head[2] << 8) | head[3];

                    if (len < 0)
                    {
                        return null;
                    }

                    string type = new string(new[] { (char)head[4], (char)head[5], (char)head[6], (char)head[7] });

                    if (type == "IHDR")
                    {
                        if (len != 13)
                        {
                            return null;
                        }

                        var ihdr = new byte[13];

                        if (!ReadExact(stream, ihdr, 0, 13) || !SkipBytes(stream, 4))
                        {
                            return null;
                        }

                        width = (ihdr[0] << 24) | (ihdr[1] << 16) | (ihdr[2] << 8) | ihdr[3];
                        height = (ihdr[4] << 24) | (ihdr[5] << 16) | (ihdr[6] << 8) | ihdr[7];
                        bitDepth = ihdr[8];
                        colorType = ihdr[9];

                        if (
                            width != info.Width
                            || height != info.Height
                            || ihdr[10] != 0
                            || ihdr[11] != 0
                            || ihdr[12] != 0
                        )
                        {
                            return null;
                        }
                    }
                    else if (type == "PLTE")
                    {
                        if (len > 768 || len % 3 != 0)
                        {
                            return null;
                        }

                        palette = new byte[len];

                        if (!ReadExact(stream, palette, 0, len) || !SkipBytes(stream, 4))
                        {
                            return null;
                        }
                    }
                    else if (type == "tRNS")
                    {
                        if (len > 256)
                        {
                            return null;
                        }

                        trns = new byte[len];

                        if (!ReadExact(stream, trns, 0, len) || !SkipBytes(stream, 4))
                        {
                            return null;
                        }
                    }
                    else if (type == "IDAT")
                    {
                        firstIdatLength = len;
                        break;
                    }
                    else if (type == "IEND")
                    {
                        return null;
                    }
                    else if (!SkipBytes(stream, len + 4L))
                    {
                        return null;
                    }
                }

                if (firstIdatLength < 0 || width <= 0 || height <= 0)
                {
                    return null;
                }

                int bpp;
                int rawRowBytes;

                if (bitDepth == 1 && colorType == 0)
                {
                    bpp = 1;
                    rawRowBytes = (width + 7) / 8;
                }
                else if (bitDepth == 8)
                {
                    switch (colorType)
                    {
                        case 0:
                            bpp = 1;
                            break;
                        case 2:
                            bpp = 3;
                            break;
                        case 3:
                            if (palette == null)
                            {
                                return null;
                            }

                            bpp = 1;
                            break;
                        case 4:
                            bpp = 2;
                            break;
                        case 6:
                            bpp = 4;
                            break;
                        default:
                            return null;
                    }

                    rawRowBytes = width * bpp;
                }
                else
                {
                    return null;
                }

                using (var idat = new PngIdatStream(stream, firstIdatLength))
                {
                    int cmf = idat.ReadByte();
                    int flg = idat.ReadByte();

                    if (cmf < 0 || flg < 0 || (cmf & 0x0F) != 8 || (flg & 0x20) != 0)
                    {
                        return null;
                    }

                    using (var deflate = new DeflateStream(idat, CompressionMode.Decompress, leaveOpen: true))
                    {
                        SKAlphaType rowAlpha =
                            info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul;
                        bool premul = rowAlpha == SKAlphaType.Premul;
                        var prevRow = new byte[rawRowBytes];
                        var currRow = new byte[rawRowBytes];
                        var rgbaRow = new byte[width * 4];
                        var raster = new CadRaster { Width = width, Height = height };
                        var sink = new CadRasterSink(raster);
                        int rowsDecoded = 0;

                        for (int y = 0; y < height; y++)
                        {
                            int filter = deflate.ReadByte();

                            if (filter < 0 || !ReadExact(deflate, currRow, 0, rawRowBytes))
                            {
                                break;
                            }

                            if (!UnfilterPngRow(filter, currRow, prevRow, bpp))
                            {
                                return null;
                            }

                            ExpandPngRow(currRow, rgbaRow, width, bitDepth, colorType, palette, trns, premul);
                            sink.Add(rgbaRow, 0);
                            rowsDecoded++;
                            byte[] swap = prevRow;
                            prevRow = currRow;
                            currRow = swap;
                        }

                        if (rowsDecoded == 0)
                        {
                            return null;
                        }

                        sink.Finish();
                        return CopyRasterToBitmap(raster, rowAlpha, info.ColorSpace);
                    }
                }
            }
        }

        private static bool UnfilterPngRow(int filter, byte[] curr, byte[] prev, int bpp)
        {
            switch (filter)
            {
                case 0:
                    return true;
                case 1:
                    for (int i = bpp; i < curr.Length; i++)
                    {
                        curr[i] = (byte)(curr[i] + curr[i - bpp]);
                    }

                    return true;
                case 2:
                    for (int i = 0; i < curr.Length; i++)
                    {
                        curr[i] = (byte)(curr[i] + prev[i]);
                    }

                    return true;
                case 3:
                    for (int i = 0; i < curr.Length; i++)
                    {
                        int left = i >= bpp ? curr[i - bpp] : 0;
                        curr[i] = (byte)(curr[i] + ((left + prev[i]) >> 1));
                    }

                    return true;
                case 4:
                    for (int i = 0; i < curr.Length; i++)
                    {
                        int a = i >= bpp ? curr[i - bpp] : 0;
                        int b = prev[i];
                        int c = i >= bpp ? prev[i - bpp] : 0;
                        int p = a + b - c;
                        int pa = Math.Abs(p - a);
                        int pb = Math.Abs(p - b);
                        int pc = Math.Abs(p - c);
                        int predictor =
                            pa <= pb && pa <= pc ? a
                            : pb <= pc ? b
                            : c;
                        curr[i] = (byte)(curr[i] + predictor);
                    }

                    return true;
                default:
                    return false;
            }
        }

        private static void ExpandPngRow(
            byte[] src,
            byte[] rgba,
            int width,
            byte bitDepth,
            byte colorType,
            byte[] palette,
            byte[] trns,
            bool premul
        )
        {
            if (bitDepth == 1 && colorType == 0)
            {
                for (int x = 0; x < width; x++)
                {
                    byte v = ((src[x >> 3] >> (7 - (x & 7))) & 1) != 0 ? (byte)255 : (byte)0;
                    int to = x * 4;
                    rgba[to] = v;
                    rgba[to + 1] = v;
                    rgba[to + 2] = v;
                    rgba[to + 3] = 255;
                }

                return;
            }

            switch (colorType)
            {
                case 0:
                    for (int x = 0; x < width; x++)
                    {
                        byte v = src[x];
                        int to = x * 4;
                        rgba[to] = v;
                        rgba[to + 1] = v;
                        rgba[to + 2] = v;
                        rgba[to + 3] = 255;
                    }

                    break;
                case 2:
                    for (int x = 0; x < width; x++)
                    {
                        int from = x * 3;
                        int to = x * 4;
                        rgba[to] = src[from];
                        rgba[to + 1] = src[from + 1];
                        rgba[to + 2] = src[from + 2];
                        rgba[to + 3] = 255;
                    }

                    break;
                case 3:
                    int entries = palette.Length / 3;

                    for (int x = 0; x < width; x++)
                    {
                        int idx = src[x];
                        int to = x * 4;

                        if (idx < entries)
                        {
                            byte r = palette[idx * 3];
                            byte g = palette[idx * 3 + 1];
                            byte b = palette[idx * 3 + 2];
                            byte a = trns != null && idx < trns.Length ? trns[idx] : (byte)255;

                            if (premul && a < 255)
                            {
                                r = (byte)((r * a + 127) / 255);
                                g = (byte)((g * a + 127) / 255);
                                b = (byte)((b * a + 127) / 255);
                            }

                            rgba[to] = r;
                            rgba[to + 1] = g;
                            rgba[to + 2] = b;
                            rgba[to + 3] = a;
                        }
                        else
                        {
                            rgba[to] = 0;
                            rgba[to + 1] = 0;
                            rgba[to + 2] = 0;
                            rgba[to + 3] = 255;
                        }
                    }

                    break;
                case 4:
                    for (int x = 0; x < width; x++)
                    {
                        byte v = src[x * 2];
                        byte a = src[x * 2 + 1];

                        if (premul && a < 255)
                        {
                            v = (byte)((v * a + 127) / 255);
                        }

                        int to = x * 4;
                        rgba[to] = v;
                        rgba[to + 1] = v;
                        rgba[to + 2] = v;
                        rgba[to + 3] = a;
                    }

                    break;
                case 6:
                    for (int x = 0; x < width; x++)
                    {
                        int from = x * 4;
                        byte r = src[from];
                        byte g = src[from + 1];
                        byte b = src[from + 2];
                        byte a = src[from + 3];

                        if (premul && a < 255)
                        {
                            r = (byte)((r * a + 127) / 255);
                            g = (byte)((g * a + 127) / 255);
                            b = (byte)((b * a + 127) / 255);
                        }

                        rgba[from] = r;
                        rgba[from + 1] = g;
                        rgba[from + 2] = b;
                        rgba[from + 3] = a;
                    }

                    break;
            }
        }

        private static bool ReadExact(Stream stream, byte[] buffer, int offset, int count)
        {
            int total = 0;

            while (total < count)
            {
                int read = stream.Read(buffer, offset + total, count - total);

                if (read <= 0)
                {
                    return false;
                }

                total += read;
            }

            return true;
        }

        private static bool SkipBytes(Stream stream, long count)
        {
            if (stream.CanSeek)
            {
                if (stream.Position + count > stream.Length)
                {
                    return false;
                }

                stream.Position += count;
                return true;
            }

            var scratch = new byte[Math.Min(count, 4096)];
            long left = count;

            while (left > 0)
            {
                int take = (int)Math.Min(left, scratch.Length);
                int read = stream.Read(scratch, 0, take);

                if (read <= 0)
                {
                    return false;
                }

                left -= read;
            }

            return true;
        }

        /// <summary>Presents consecutive PNG <c>IDAT</c> chunks as one contiguous stream for <see cref="DeflateStream"/>.</summary>
        private sealed class PngIdatStream : Stream
        {
            private readonly Stream _source;
            private readonly byte[] _head = new byte[8];
            private int _remaining;
            private bool _done;

            public PngIdatStream(Stream source, int firstChunkLength)
            {
                _source = source;
                _remaining = firstChunkLength;
            }

            public override bool CanRead => true;

            public override bool CanSeek => false;

            public override bool CanWrite => false;

            public override long Length => throw new NotSupportedException();

            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                while (_remaining == 0)
                {
                    if (_done || !SkipBytes(_source, 4) || !ReadExact(_source, _head, 0, 8))
                    {
                        _done = true;
                        return 0;
                    }

                    int len = (_head[0] << 24) | (_head[1] << 16) | (_head[2] << 8) | _head[3];

                    if (len < 0)
                    {
                        _done = true;
                        return 0;
                    }

                    if (_head[4] == 'I' && _head[5] == 'D' && _head[6] == 'A' && _head[7] == 'T')
                    {
                        _remaining = len;
                        break;
                    }

                    if (_head[4] == 'I' && _head[5] == 'E' && _head[6] == 'N' && _head[7] == 'D')
                    {
                        _done = true;
                        return 0;
                    }

                    if (!SkipBytes(_source, len))
                    {
                        _done = true;
                        return 0;
                    }
                }

                int take = Math.Min(count, _remaining);
                int read = _source.Read(buffer, offset, take);

                if (read <= 0)
                {
                    _done = true;
                    return 0;
                }

                _remaining -= read;
                return read;
            }

            public override void Flush() { }

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }

        /// <summary>
        /// The picture of the bytes of a bitmap file, an OLE frame's, under a key that tells it from any other: decoded at once
        /// where <paramref name="wait"/> is true; else as decoded, null while it is being decoded on a worker thread. Its alpha
        /// is ignored, as a bitmap of 32 bits with no alpha holds none. Null for bytes that cannot be decoded.
        /// </summary>
        internal static SKImage Get(string key, byte[] bytes, bool wait, Scene scene = null) =>
            Fetch(
                key,
                key,
                () =>
                {
                    using (var codec = SKCodec.Create(new SKMemoryStream(bytes)))
                    {
                        return DecodeCodec(
                            codec,
                            SKAlphaType.Opaque,
                            key,
                            () => new MemoryStream(bytes, writable: false),
                            out _
                        );
                    }
                },
                wait,
                scene
            );

        private static SKImage Fetch(string key, string name, Func<SKBitmap> read, bool wait, Scene scene)
        {
            Entry entry;
            bool start = false;

            lock (Lock)
            {
                if (!Entries.TryGetValue(key, out entry))
                {
                    entry = new Entry { Key = key };
                    Entries[key] = entry;
                    start = true;
                }

                entry.Used = ++_clock;
                entry.Pin(scene ?? Shared);
            }

            if (entry.Ready)
            {
                return entry.Image;
            }

            if (wait)
            {
                bool decoded = false;

                lock (entry)
                {
                    if (!entry.Ready)
                    {
                        Decode(name, read, entry);
                        decoded = true;
                    }
                }

                if (decoded)
                {
                    Interlocked.Increment(ref _version);
                    Decoded?.Invoke(null, EventArgs.Empty);
                }

                return entry.Image;
            }

            if (start)
            {
                Task.Run(() =>
                {
                    bool decoded = false;

                    lock (entry)
                    {
                        if (!entry.Ready)
                        {
                            Decode(name, read, entry);
                            decoded = true;
                        }
                    }

                    if (decoded)
                    {
                        Interlocked.Increment(ref _version);
                        Decoded?.Invoke(null, EventArgs.Empty);
                    }
                });
            }

            return null;
        }

        private static void Decode(string name, Func<SKBitmap> read, Entry entry)
        {
            SKImage decoded = null;

            try
            {
                using (SKBitmap bitmap = read())
                {
                    if (bitmap != null)
                    {
                        double pixels = (double)bitmap.Width * bitmap.Height;

                        if (pixels > CadRasterSink.MostPixels)
                        {
                            double shrink = Math.Sqrt(CadRasterSink.MostPixels / pixels);
                            var info = new SKImageInfo(
                                Math.Max(1, (int)(bitmap.Width * shrink)),
                                Math.Max(1, (int)(bitmap.Height * shrink)),
                                SKColorType.Rgba8888,
                                SKAlphaType.Premul
                            );

                            using (
                                SKBitmap smaller = bitmap.Resize(
                                    info,
                                    new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None)
                                )
                            )
                            {
                                decoded = smaller == null ? null : SKImage.FromBitmap(smaller);
                            }
                        }
                        else
                        {
                            decoded = SKImage.FromBitmap(bitmap);
                        }
                    }
                }

                if (decoded != null)
                {
                    Track(decoded);
                }
            }
            catch (Exception exception)
            {
                GeometryHelperLog.Warn("CadImageCache: the picture " + name + " cannot be read.", exception);
                decoded?.Dispose();
                decoded = null;
            }

            entry.Image = decoded;
            entry.Ready = true;
            Trim(entry);
        }

        /// <summary>Lets the pictures least recently asked for go while the cache weighs more than <see cref="Capacity"/>; the one just decoded stays.</summary>
        private static void Trim(Entry keep)
        {
            lock (Lock)
            {
                long total = 0;

                foreach (Entry entry in Entries.Values)
                {
                    total += entry.Weight;
                }

                while (total > Capacity)
                {
                    Entry oldest = null;

                    // The clock never gives two entries one number, so the oldest is never a tie.
                    foreach (Entry entry in Entries.Values)
                    {
                        if (
                            entry.Ready
                            && !ReferenceEquals(entry, keep)
                            && !entry.IsPinned()
                            && (oldest == null || entry.Used < oldest.Used)
                        )
                        {
                            oldest = entry;
                        }
                    }

                    if (oldest == null)
                    {
                        return;
                    }

                    Entries.Remove(oldest.Key);
                    total -= oldest.Weight;
                }
            }
        }

        /// <summary>
        /// Tells the garbage collector what a decoded picture weighs outside its heap, as the picture is made, and that it is gone
        /// when the picture is collected: the memory is the picture's own and can be freed only then, which a collector that sees
        /// a small object would not hurry to.
        /// </summary>
        private static void Track(SKImage image)
        {
            long bytes = (long)image.Width * image.Height * 4;
            GC.AddMemoryPressure(bytes);
            Interlocked.Add(ref _pressure, bytes);
            Pressures.Add(image, new Pressure(bytes));
        }

        /// <summary>The memory pressure of one picture, taken off when the picture is collected and this object is finalized.</summary>
        private sealed class Pressure
        {
            private readonly long _bytes;

            public Pressure(long bytes)
            {
                _bytes = bytes;
            }

            ~Pressure()
            {
                GC.RemoveMemoryPressure(_bytes);
                Interlocked.Add(ref _pressure, -_bytes);
            }
        }

        private sealed class Entry
        {
            public volatile bool Ready;

            public string Key { get; set; }

            /// <summary>Gets or sets the number of the last time the picture was asked for, from a clock that only goes up.</summary>
            public long Used { get; set; }

            // The scenes that asked for the picture, each with the pass it asked in. A scene is held weakly: one that nobody holds
            // any more, as a renderer never disposed, pins nothing, and is dropped as one is added.
            private readonly List<KeyValuePair<WeakReference<Scene>, long>> _pins =
                new List<KeyValuePair<WeakReference<Scene>, long>>();

            /// <summary>Notes that a scene asks for the picture in its present pass. Called with the cache's lock held.</summary>
            public void Pin(Scene scene)
            {
                // The scene's own pin keeps its WeakReference and takes the new pass, as a frame asks for every picture and a
                // WeakReference is a finalizable object: one is made only for a scene new to the picture.
                WeakReference<Scene> own = null;
                _pins.RemoveAll(pin =>
                {
                    if (!pin.Key.TryGetTarget(out Scene held) || held.Released)
                    {
                        return true;
                    }

                    if (ReferenceEquals(held, scene))
                    {
                        own = pin.Key;
                        return true;
                    }

                    return false;
                });
                _pins.Add(
                    new KeyValuePair<WeakReference<Scene>, long>(own ?? new WeakReference<Scene>(scene), scene.Pass)
                );
            }

            /// <summary>Gets whether a scene that lives asked for the picture in its latest pass or the one before. Called with the cache's lock held.</summary>
            public bool IsPinned() =>
                _pins.Exists(pin =>
                    pin.Key.TryGetTarget(out Scene held) && !held.Released && held.Pass - pin.Value <= 1
                );

            public SKImage Image { get; set; }

            /// <summary>Gets what the picture weighs in memory: four bytes a pixel once ready, zero while still decoding.</summary>
            public long Weight
            {
                get
                {
                    if (!Ready)
                    {
                        return 0;
                    }

                    SKImage image = Image;
                    return image == null ? 0 : (long)image.Width * image.Height * 4;
                }
            }
        }
    }
}
