using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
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
        private const double MostPixels = 16E6;

        // The pictures by file and time. Listed only to let the least recently used go, chosen by its number from the clock, never by order.
        private static readonly Dictionary<string, Entry> Entries = new Dictionary<string, Entry>(
            StringComparer.OrdinalIgnoreCase
        );
        private static readonly object Lock = new object();
        private static int _version;
        private static long _clock;
        private static long _pass;
        private static long _pressure;
        private static readonly ConditionalWeakTable<SKImage, Pressure> Pressures =
            new ConditionalWeakTable<SKImage, Pressure>();

        /// <summary>
        /// The most the decoded pictures kept may weigh, in bytes (four to a pixel): 512 MB, eight pictures of the largest size.
        /// When a picture is decoded and the cache is over this, the pictures least recently asked for are let go, except those of
        /// the scene (asked for in this pass or the one before, see <see cref="BeginPass"/>) and the new one: the cap is soft, and a
        /// scene of nine pictures of 64 MB holds all nine. A picture let go is not disposed, as the canvas may be drawing it: it is
        /// freed when nothing holds it, and decoded again if it is asked for.
        /// </summary>
        internal static long Capacity = 512L * 1024 * 1024;

        /// <summary>
        /// Starts a pass of drawing, a frame of the canvas or a plot: the pictures asked for in this pass and the one before are the
        /// scene, and are never let go, so that a scene of more pictures than <see cref="Capacity"/> holds goes over it (softly)
        /// rather than decoding and drawing again for ever. The count of passes is the cache's own, not one for each caller: a plot or a
        /// preview drawn between two frames of the canvas is a pass too, and a canvas scene of pictures over the cap is let go by the
        /// second of them; its pictures are then decoded again when the canvas next draws, which costs time and never correctness.
        /// </summary>
        internal static void BeginPass() => Interlocked.Increment(ref _pass);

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
        internal static int Version => _version;

        /// <summary>
        /// The picture of a file: decoded at once where <paramref name="wait"/> is true; else as decoded, null while it is being
        /// decoded on a worker thread. Null for a file that cannot be decoded.
        /// </summary>
        internal static SKImage Get(string path, long stamp, bool wait) =>
            Fetch(
                path + "|" + stamp.ToString(System.Globalization.CultureInfo.InvariantCulture),
                path,
                () => ReadFile(path),
                wait
            );

        /// <summary>
        /// Reads a picture file: PNG, JPEG, GIF and BMP by the platform's decoders, and any other (TGA, PCX, TIFF, a DIB or an
        /// RLE bitmap), or one the platform cannot read, by the presenter's own (<see cref="CadRasterReader"/>).
        /// </summary>
        private static SKBitmap ReadFile(string path)
        {
            if (CadRasterReader.IsDecodedByThePlatform(path))
            {
                SKBitmap bitmap = SKBitmap.Decode(path);

                if (bitmap != null)
                {
                    return bitmap;
                }
            }

            byte[] bytes = System.IO.File.ReadAllBytes(path);

            if (!CadRasterReader.TryRead(bytes, path, true, out CadRaster raster))
            {
                return null;
            }

            var made = new SKBitmap(
                new SKImageInfo(raster.KeptWidth, raster.KeptHeight, SKColorType.Rgba8888, SKAlphaType.Unpremul)
            );
            System.Runtime.InteropServices.Marshal.Copy(raster.Rgba, 0, made.GetPixels(), raster.Rgba.Length);
            return made;
        }

        /// <summary>
        /// The picture of the bytes of a bitmap file, an OLE frame's, under a key that tells it from any other: decoded at once
        /// where <paramref name="wait"/> is true; else as decoded, null while it is being decoded on a worker thread. Its alpha
        /// is ignored, as a bitmap of 32 bits with no alpha holds none. Null for bytes that cannot be decoded.
        /// </summary>
        internal static SKImage Get(string key, byte[] bytes, bool wait) =>
            Fetch(
                key,
                key,
                () =>
                {
                    using (var codec = SKCodec.Create(new SKMemoryStream(bytes)))
                    {
                        return codec == null
                            ? null
                            : SKBitmap.Decode(codec, codec.Info.WithAlphaType(SKAlphaType.Opaque));
                    }
                },
                wait
            );

        private static SKImage Fetch(string key, string name, Func<SKBitmap> read, bool wait)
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
                entry.Pass = _pass;
            }

            if (entry.Ready)
            {
                return entry.Image;
            }

            if (wait)
            {
                lock (entry)
                {
                    if (!entry.Ready)
                    {
                        Decode(name, read, entry);
                    }
                }

                return entry.Image;
            }

            if (start)
            {
                Task.Run(() =>
                {
                    lock (entry)
                    {
                        if (!entry.Ready)
                        {
                            Decode(name, read, entry);
                        }
                    }

                    System.Threading.Interlocked.Increment(ref _version);
                    Decoded?.Invoke(null, EventArgs.Empty);
                });
            }

            return null;
        }

        private static void Decode(string name, Func<SKBitmap> read, Entry entry)
        {
            try
            {
                using (SKBitmap bitmap = read())
                {
                    if (bitmap != null)
                    {
                        double pixels = (double)bitmap.Width * bitmap.Height;

                        if (pixels > MostPixels)
                        {
                            double shrink = Math.Sqrt(MostPixels / pixels);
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
                                entry.Image = smaller == null ? null : SKImage.FromBitmap(smaller);
                            }
                        }
                        else
                        {
                            entry.Image = SKImage.FromBitmap(bitmap);
                        }
                    }
                }
            }
            catch (Exception exception)
            {
                GeometryHelperLog.Warn("CadImageCache: the picture " + name + " cannot be read.", exception);
                entry.Image = null;
            }

            if (entry.Image != null)
            {
                Track(entry.Image);
            }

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
                            && entry.Pass < _pass - 1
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

            /// <summary>Gets or sets the pass (<see cref="BeginPass"/>) the picture was last asked for in.</summary>
            public long Pass { get; set; }

            public SKImage Image { get; set; }

            /// <summary>Gets what the picture weighs in memory: four bytes a pixel.</summary>
            public long Weight => Image == null ? 0 : (long)Image.Width * Image.Height * 4;
        }
    }
}
