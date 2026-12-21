using System;
using System.Collections.Generic;
using System.IO;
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
                _ => ReadFile(path),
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
                    SKBitmap bitmap = DecodeCodec(codec, null, path, out bool rejectedTooLarge);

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

            var made = new SKBitmap(
                new SKImageInfo(raster.KeptWidth, raster.KeptHeight, SKColorType.Rgba8888, SKAlphaType.Unpremul)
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
        /// exact path (so the caller's resize produces byte-identical pixels); larger pictures try codec-native downscaling
        /// where available (JPEG), fall back to a full decode up to <see cref="MaxDecodedPixels"/>, and refuse extreme
        /// header dimensions above that cap before allocating pixels.
        /// </summary>
        private static SKBitmap DecodeCodec(
            SKCodec codec,
            SKAlphaType? alphaType,
            string name,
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

            return alphaType.HasValue ? SKBitmap.Decode(codec, info) : SKBitmap.Decode(codec);
        }

        /// <summary>
        /// The picture of the bytes of a bitmap file, or of a JPEG with the alpha of its mask where the key starts with <see cref="PdfImages.AlphaKeyPrefix"/>,
        /// or of a metafile where the key starts with <see cref="CadMetafileBitmap.KeyPrefix"/>
        /// (played into a bitmap first), an OLE frame's, under a key that tells it from any other: decoded at once
        /// where <paramref name="wait"/> is true; else as decoded, null while it is being decoded on a worker thread. Its alpha
        /// is ignored, as a bitmap of 32 bits with no alpha holds none. Null for bytes that cannot be decoded.
        /// </summary>
        /// <param name="key">The picture's key.</param>
        /// <param name="bytes">The bytes of the bitmap file or the metafile.</param>
        /// <param name="wait">True to decode at once; false to decode on a worker thread.</param>
        /// <param name="scene">The caller's scene; null for the shared one.</param>
        /// <param name="target">For a metafile, the pixels its longer side is shown across, on the screen or in the plot; it is played
        /// at that rounded up to a power of two (64 at least, <see cref="CadMetafileBitmap.LongestSide"/> at most), and played again,
        /// larger, only when a later call asks for more than <see cref="ReplayRatio"/> times the size it was played at, so that zooming
        /// in sharpens and zooming out keeps the picture it has. Nought, the default, asks for the largest, the size <see cref="CadMetafileBitmap"/> plays
        /// at with no request. A bitmap file ignores it.</param>
        /// <param name="exact">True for a plot, a PDF or a raster: a metafile is played at exactly the side <paramref name="target"/> gives,
        /// 256 for 200, under a key of its own (the key, an at sign and the side), and kept apart from the canvas's picture, so that a plot
        /// neither enlarges what the canvas holds nor takes its size from it: two plots of one output are the same pixels whatever the
        /// canvas or an earlier plot held. A bitmap file ignores it.</param>
        internal static SKImage Get(
            string key,
            byte[] bytes,
            bool wait,
            Scene scene = null,
            int target = 0,
            bool exact = false
        )
        {
            // A JPEG of a PDF with the alpha of its soft mask beside it: decoded, and the alpha laid on it.
            if (key.StartsWith(PdfImages.AlphaKeyPrefix, StringComparison.Ordinal))
            {
                return Fetch(key, key, unused => DecodeWithAlpha(bytes, key), wait, scene);
            }

            // A metafile is played into pixels now that it is drawn, and not when the display was made.
            if (key.StartsWith(CadMetafileBitmap.KeyPrefix, StringComparison.Ordinal))
            {
                if (exact)
                {
                    int exactSide = SideFor(target);
                    string own = key + "@" + exactSide.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    return Fetch(
                        own,
                        key,
                        side => PlayMetafile(key, bytes, side, true),
                        wait,
                        scene,
                        exactSide,
                        MetafileGate
                    );
                }

                return Fetch(key, key, side => PlayMetafile(key, bytes, side), wait, scene, target, MetafileGate);
            }

            return Fetch(
                key,
                key,
                unused =>
                {
                    using (var codec = SKCodec.Create(new SKMemoryStream(bytes)))
                    {
                        return DecodeCodec(codec, SKAlphaType.Opaque, key, out _);
                    }
                },
                wait,
                scene
            );
        }

        /// <summary>A JPEG with the alpha plane of its mask (<see cref="PdfImages.WithAlpha"/>) as one bitmap; null where either cannot be read.</summary>
        private static SKBitmap DecodeWithAlpha(byte[] container, string key)
        {
            if (
                !PdfImages.TrySplit(
                    container,
                    out byte[] jpeg,
                    out byte[] alpha,
                    out int alphaWidth,
                    out int alphaHeight
                )
            )
            {
                return null;
            }

            using (var codec = SKCodec.Create(new SKMemoryStream(jpeg)))
            using (SKBitmap decoded = DecodeCodec(codec, SKAlphaType.Opaque, key, out _))
            {
                if (decoded == null)
                {
                    return null;
                }

                var made = new SKBitmap(
                    new SKImageInfo(decoded.Width, decoded.Height, SKColorType.Bgra8888, SKAlphaType.Premul)
                );

                try
                {
                    SKColor[] pixels = decoded.Pixels;

                    for (int y = 0; y < decoded.Height; y++)
                    {
                        int row = (int)Math.Min(alphaHeight - 1, (long)y * alphaHeight / decoded.Height) * alphaWidth;

                        for (int x = 0; x < decoded.Width; x++)
                        {
                            SKColor c = pixels[y * decoded.Width + x];
                            byte a = alpha[row + (int)Math.Min(alphaWidth - 1, (long)x * alphaWidth / decoded.Width)];
                            pixels[y * decoded.Width + x] = new SKColor(c.Red, c.Green, c.Blue, a);
                        }
                    }

                    made.Pixels = pixels;
                    return made;
                }
                catch
                {
                    made.Dispose();
                    throw;
                }
            }
        }

        /// <summary>
        /// How much more a view must need than the metafile has been played at for it to be played again: a picture played at 256
        /// pixels is played again when 385 are asked for, and not at 384.
        /// </summary>
        internal const double ReplayRatio = 1.5;

        // The most that is played at, at the least: a picture shown 20 pixels across is played at 64, as 64 is cheap.
        private const int LeastSide = 64;

        /// <summary>The side a metafile is played at for a view that shows it <paramref name="target"/> pixels across: the next power of two, 64 to 2 048.</summary>
        private static int SideFor(int target)
        {
            if (target <= 0)
            {
                return CadMetafileBitmap.LongestSide;
            }

            int side = LeastSide;

            while (side < target && side < CadMetafileBitmap.LongestSide)
            {
                side *= 2;
            }

            return Math.Min(side, CadMetafileBitmap.LongestSide);
        }

        /// <summary>Gets whether a picture played at the size it holds is too small for a view that shows it <paramref name="target"/> pixels across.</summary>
        private static bool NeedsMore(Entry entry, int target) =>
            entry.Side > 0
            && entry.Side < CadMetafileBitmap.LongestSide
            && (target <= 0 ? CadMetafileBitmap.LongestSide : Math.Min(target, CadMetafileBitmap.LongestSide))
                > entry.Side * ReplayRatio;

        /// <summary>
        /// The places to play a metafile in: two at once, as each holds its pixels (4 bytes each, up to 2 048 by 2 048) and the bitmap made of
        /// them, and a view of hundreds of sheets of Excel asks for them all together. A worker waits for one without holding a thread.
        /// </summary>
        internal static readonly SemaphoreSlim MetafileGate = new SemaphoreSlim(2, 2);

        // The arrays the two play into, kept for the next: each is 4 MB or more, and one made for each of 600 sheets is 2.4 GB of garbage.
        private static readonly Stack<byte[]> SparePixels = new Stack<byte[]>();

        /// <summary>A metafile played into a bitmap of the pixels GDI drew, its longer side no more than <paramref name="side"/> (exactly it where <paramref name="beyondNatural"/>, a plot's, whatever the metafile's own size), with no file made of them between; null, said in the log at Debug, where it is not drawn. The caller holds <see cref="MetafileGate"/>.</summary>
        private static SKBitmap PlayMetafile(string key, byte[] metafile, int side, bool beyondNatural = false)
        {
            byte[] spare;

            lock (SparePixels)
            {
                spare = SparePixels.Count > 0 ? SparePixels.Pop() : null;
            }

            try
            {
                byte[] pixels = CadMetafileBitmap.ToPixels(
                    metafile,
                    spare,
                    out int width,
                    out int height,
                    out string why,
                    side,
                    beyondNatural
                );

                if (pixels == null)
                {
                    GeometryHelperLog.Debug("CadImageCache: the metafile " + key + " is not drawn: " + why + ".");
                    return null;
                }

                spare = pixels;
                var made = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque));

                try
                {
                    Marshal.Copy(pixels, 0, made.GetPixels(), width * height * 4);
                    return made;
                }
                catch
                {
                    made.Dispose();
                    throw;
                }
            }
            finally
            {
                if (spare != null)
                {
                    lock (SparePixels)
                    {
                        SparePixels.Push(spare);
                    }
                }
            }
        }

        private static SKImage Fetch(
            string key,
            string name,
            Func<int, SKBitmap> read,
            bool wait,
            Scene scene,
            int target = 0,
            SemaphoreSlim gate = null
        )
        {
            Entry entry;
            bool start = false;
            bool replay = false;
            int side = gate == null ? 0 : SideFor(target);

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

                // A picture played smaller than the view needs is played again, larger; the one it holds is drawn meanwhile.
                replay =
                    !start && gate != null && entry.Ready && (wait || !entry.Replaying) && NeedsMore(entry, target);

                if (replay && !wait)
                {
                    entry.Replaying = true;
                }
            }

            if (entry.Ready)
            {
                if (replay)
                {
                    if (wait)
                    {
                        Announce(Run(name, read, entry, side, target, true, gate));
                    }
                    else
                    {
                        Start(name, read, entry, side, target, true, gate);
                    }
                }

                return entry.Image;
            }

            if (wait)
            {
                Announce(Run(name, read, entry, side, target, false, gate));

                // Another call may have played it smaller while this one waited: play it again where the view needs more.
                if (gate != null && NeedsMore(entry, target))
                {
                    Announce(Run(name, read, entry, side, target, true, gate));
                }

                return entry.Image;
            }

            if (start)
            {
                Start(name, read, entry, side, target, false, gate);
            }

            return null;
        }

        /// <summary>Tells the canvas a picture is ready, where <paramref name="decoded"/> says this call made it.</summary>
        private static void Announce(bool decoded)
        {
            if (decoded)
            {
                Interlocked.Increment(ref _version);
                Decoded?.Invoke(null, EventArgs.Empty);
            }
        }

        /// <summary>
        /// Decodes on a worker thread. A metafile waits for the gate without holding a thread, so that 600 asked for together are
        /// 600 waiting tasks and not 600 threads of the pool each blocked.
        /// </summary>
        private static void Start(
            string name,
            Func<int, SKBitmap> read,
            Entry entry,
            int side,
            int target,
            bool replay,
            SemaphoreSlim gate
        ) =>
            Task.Run(async () =>
            {
                bool decoded = false;

                try
                {
                    if (gate != null)
                    {
                        await gate.WaitAsync().ConfigureAwait(false);
                    }

                    try
                    {
                        decoded = DecodeOnce(name, read, entry, side, target, replay);
                    }
                    finally
                    {
                        gate?.Release();
                    }
                }
                finally
                {
                    if (replay)
                    {
                        entry.Replaying = false;
                    }
                }

                Announce(decoded);
            });

        /// <summary>Decodes on this thread, after the gate where there is one. True where this call made the picture.</summary>
        private static bool Run(
            string name,
            Func<int, SKBitmap> read,
            Entry entry,
            int side,
            int target,
            bool replay,
            SemaphoreSlim gate
        )
        {
            // The gate before the entry's lock, as the worker's task takes them, so that the two cannot wait on each other.
            gate?.Wait();

            try
            {
                return DecodeOnce(name, read, entry, side, target, replay);
            }
            finally
            {
                gate?.Release();
            }
        }

        /// <summary>Decodes unless another call has: a first decode where the picture is not ready, a replay where it is still too small. True where this call decoded.</summary>
        private static bool DecodeOnce(
            string name,
            Func<int, SKBitmap> read,
            Entry entry,
            int side,
            int target,
            bool replay
        )
        {
            lock (entry)
            {
                if (replay ? !NeedsMore(entry, target) : entry.Ready)
                {
                    return false;
                }

                Decode(name, read, entry, side);
                return true;
            }
        }

        private static void Decode(string name, Func<int, SKBitmap> read, Entry entry, int side)
        {
            SKImage decoded = null;
            int played = side;

            try
            {
                using (SKBitmap bitmap = read(side))
                {
                    // A picture smaller than the side asked for is at its own size, and no larger request makes it more; one that
                    // cannot be played at all is marked the same, so that no larger request tries again (a failed replay keeps the
                    // picture already held, see below).
                    if (side > 0 && (bitmap == null || Math.Max(bitmap.Width, bitmap.Height) < side))
                    {
                        played = CadMetafileBitmap.LongestSide;
                    }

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

            // A picture played again that cannot be keeps the one it has.
            if (decoded != null || !entry.Ready)
            {
                entry.Image = decoded;
            }

            entry.Side = played;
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

            /// <summary>Gets or sets whether a worker is playing the picture again, larger.</summary>
            public volatile bool Replaying;

            /// <summary>Gets or sets the longer side a metafile was played at (the size of the whole picture where it is smaller than that); nought for a picture that is not one.</summary>
            public volatile int Side;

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
