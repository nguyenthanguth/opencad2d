using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// What the pictures of the blocks of one drawing are made from, kept for one state of it: the copy of the drawing the blocks
    /// are cloned out of, parsed once for every palette, gallery and dialog that draws the drawing, and the pictures drawn, kept
    /// up to 64 MB (a 72 by 56 picture takes 16 KB, so 4 000 of them), the oldest let go first. A drawing edited since has a cache
    /// of its own; the copy, which takes about as much memory as the drawing's text (a 46 MB DWG of a parking plan: 1 GB), is let
    /// go 20 seconds after the last picture was drawn from it and read again if one more is asked for, and the cache with its
    /// drawing.
    /// </summary>
    internal sealed class BlockPictureCache
    {
        /// <summary>How long the copy of the drawing is kept after the last picture drawn from it; a test sets it short.</summary>
        internal static TimeSpan ReleaseAfter = TimeSpan.FromSeconds(20);

        private const long Budget = 64L * 1024L * 1024L;

        private static readonly ConditionalWeakTable<DxfDatabase, BlockPictureCache> Caches =
            new ConditionalWeakTable<DxfDatabase, BlockPictureCache>();

        private readonly object _gate = new object();
        private readonly int _edits;
        private readonly CadFonts _fonts;
        private readonly Dictionary<string, ImageSource> _pictures = new Dictionary<string, ImageSource>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly Queue<KeyValuePair<string, long>> _order = new Queue<KeyValuePair<string, long>>();
        private long _bytes;
        private int _copies;
        private DxfDatabase _copy;
        private Timer _release;
        private long _lastUse;
        private bool _retired;

        private BlockPictureCache(int edits, CadFonts fonts)
        {
            _edits = edits;
            _fonts = fonts;
        }

        /// <summary>Gets how many times the drawing was copied for this cache, so that a test can tell a copy kept from one made again.</summary>
        internal int Copies
        {
            get
            {
                lock (_gate)
                {
                    return _copies;
                }
            }
        }

        /// <summary>Gets how many pictures the cache keeps.</summary>
        internal int PictureCount
        {
            get
            {
                lock (_gate)
                {
                    return _pictures.Count;
                }
            }
        }

        /// <summary>Gets whether the copy of the drawing is held.</summary>
        internal bool HoldsCopy
        {
            get
            {
                lock (_gate)
                {
                    return _copy != null;
                }
            }
        }

        /// <summary>The cache of a drawing in the state it is in and the fonts a picture is drawn in; made where the drawing was edited or has none.</summary>
        /// <param name="source">The drawing.</param>
        /// <param name="fonts">The fonts of the drawing.</param>
        /// <returns>The cache.</returns>
        internal static BlockPictureCache Of(DxfDatabase source, CadFonts fonts)
        {
            int edits = CadDocument.EditCountOf(source);

            lock (Caches)
            {
                if (Caches.TryGetValue(source, out BlockPictureCache known))
                {
                    if (known._edits == edits && ReferenceEquals(known._fonts, fonts))
                    {
                        return known;
                    }

                    known.Retire();
                    Caches.Remove(source);
                }

                var made = new BlockPictureCache(edits, fonts);
                Caches.Add(source, made);
                return made;
            }
        }

        /// <summary>The picture of a block, as <see cref="CadStylePreview.Block"/> draws it from a copy of the drawing; the one drawn before where there is one.</summary>
        /// <param name="source">The drawing, which the cache was made for.</param>
        /// <param name="name">The name of the block.</param>
        /// <param name="width">The width of the picture, in pixels.</param>
        /// <param name="height">The height of the picture, in pixels.</param>
        /// <returns>The picture.</returns>
        internal ImageSource Draw(DxfDatabase source, string name, int width, int height)
        {
            string key =
                name
                + "\u0001"
                + width.ToString(CultureInfo.InvariantCulture)
                + "x"
                + height.ToString(CultureInfo.InvariantCulture);

            lock (_gate)
            {
                if (_pictures.TryGetValue(key, out ImageSource kept))
                {
                    return kept;
                }

                try
                {
                    if (_copy == null)
                    {
                        _copy = DxfDatabase.Parse(source.ToText());
                        _copies++;
                    }

                    ImageSource picture = CadStylePreview.Block(_copy, name, _fonts, width, height);

                    // A drawing edited while its picture was drawn is drawn again for the state it is in: this picture, and the copy,
                    // are of a state no one asks for.
                    if (_retired || CadDocument.EditCountOf(source) != _edits)
                    {
                        _copy = null;
                        return picture;
                    }

                    Keep(key, picture, (long)width * height * 4L);
                    return picture;
                }
                finally
                {
                    Hold();
                }
            }
        }

        private void Keep(string key, ImageSource picture, long bytes)
        {
            _pictures[key] = picture;
            _order.Enqueue(new KeyValuePair<string, long>(key, bytes));
            _bytes += bytes;

            while (_bytes > Budget && _order.Count > 1)
            {
                KeyValuePair<string, long> oldest = _order.Dequeue();
                _pictures.Remove(oldest.Key);
                _bytes -= oldest.Value;
            }
        }

        /// <summary>Notes a use of the copy and sets the time it is let go at; with no copy, nothing to hold.</summary>
        private void Hold()
        {
            if (_copy == null)
            {
                return;
            }

            _lastUse = Stopwatch.GetTimestamp();

            if (_release == null)
            {
                _release = new Timer(_ => Release(), null, ReleaseAfter, Timeout.InfiniteTimeSpan);
            }
            else
            {
                _release.Change(ReleaseAfter, Timeout.InfiniteTimeSpan);
            }
        }

        /// <summary>Lets the copy go where no picture has been drawn from it for <see cref="ReleaseAfter"/>.</summary>
        private void Release()
        {
            lock (_gate)
            {
                double idle = (Stopwatch.GetTimestamp() - _lastUse) / (double)Stopwatch.Frequency;

                if (idle >= ReleaseAfter.TotalSeconds * 0.9)
                {
                    _copy = null;
                }
            }
        }

        /// <summary>Ends the cache of a state the drawing has left: its copy and pictures are let go, at once where no picture is being drawn, else as that one ends.</summary>
        private void Retire()
        {
            _retired = true;

            if (Monitor.TryEnter(_gate))
            {
                try
                {
                    _copy = null;
                    _pictures.Clear();
                    _order.Clear();
                    _bytes = 0;
                }
                finally
                {
                    Monitor.Exit(_gate);
                }
            }
        }
    }

    /// <summary>The pictures of the blocks drawn one after another off the window's thread, in the order they were asked for, which is the order the tiles are shown in.</summary>
    internal static class BlockPictureQueue
    {
        private static readonly TaskScheduler Serial = new ConcurrentExclusiveSchedulerPair().ExclusiveScheduler;

        /// <summary>Draws one picture after those asked for before it.</summary>
        /// <param name="work">What draws it.</param>
        internal static void Run(Action work) =>
            Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.DenyChildAttach, Serial);
    }
}
