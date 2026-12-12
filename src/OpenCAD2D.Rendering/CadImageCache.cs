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
        /// The picture of the bytes of a bitmap file, or of a metafile where the key starts with <see cref="CadMetafileBitmap.KeyPrefix"/>
        /// (played into a bitmap first), an OLE frame's, under a key that tells it from any other: decoded at once
        /// where <paramref name="wait"/> is true; else as decoded, null while it is being decoded on a worker thread. Its alpha
        /// is ignored, as a bitmap of 32 bits with no alpha holds none. Null for bytes that cannot be decoded.
        /// </summary>
        internal static SKImage Get(string key, byte[] bytes, bool wait, Scene scene = null) =>
            Fetch(
                key,
                key,
                () =>
                {
                    // A metafile is played into pixels now that it is drawn, and not when the display was made.
                    if (key.StartsWith(CadMetafileBitmap.KeyPrefix, StringComparison.Ordinal))
                    {
                        return PlayMetafile(key, bytes);
                    }

                    using (var codec = SKCodec.Create(new SKMemoryStream(bytes)))
                    {
                        return DecodeCodec(codec, SKAlphaType.Opaque, key, out _);
                    }
                },
                wait,
                scene
            );

        // At most two metafiles are played at once: each holds its pixels (4 bytes each, up to 2 048 by 2 048) and the bitmap made of
        // them, and a view of hundreds of sheets of Excel asks for them all together.
        private static readonly SemaphoreSlim MetafileGate = new SemaphoreSlim(2, 2);

        // The arrays the two play into, kept for the next: each is 4 MB or more, and one made for each of 600 sheets is 2.4 GB of garbage.
        private static readonly Stack<byte[]> SparePixels = new Stack<byte[]>();

        /// <summary>A metafile played into a bitmap of the pixels GDI drew, with no file made of them between; null, said in the log at Debug, where it is not drawn.</summary>
        private static SKBitmap PlayMetafile(string key, byte[] metafile)
        {
            MetafileGate.Wait();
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
                    out string why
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

                MetafileGate.Release();
            }
        }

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
