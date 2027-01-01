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
    /// are cloned out of, made once for every palette, gallery and dialog that draws the drawing, and the pictures drawn, kept
    /// up to 64 MB (a 72 by 56 picture takes 16 KB, so 4 000 of them), the oldest first let go. The drawing itself is read only
    /// by <see cref="Prepare"/>, on the thread that edits it (its text is taken there, as a save takes it); the copy is parsed
    /// from that text and the pictures are drawn from the copy, on whatever thread asks, so that an edit made while they are
    /// drawn is never met by a read of the drawing. A drawing edited since has a cache of its own, even where a palette that holds this one asks again after the copy was let go. The copy, which takes about as
    /// much memory as the drawing's text (a 46 MB DWG of a parking plan: 1 GB), is let go 20 seconds after the last use of it,
    /// and the cache with its drawing.
    /// </summary>
    internal sealed class BlockPictureCache
    {
        /// <summary>How long the copy of the drawing is kept after the last use of it; a test sets it short.</summary>
        internal static TimeSpan ReleaseAfter = TimeSpan.FromSeconds(20);

        private const long Budget = 64L * 1024L * 1024L;

        private static readonly ConditionalWeakTable<DxfDatabase, BlockPictureCache> Caches =
            new ConditionalWeakTable<DxfDatabase, BlockPictureCache>();

        // _gate lets one picture be drawn at a time (the INSERT of each is added to the copy); _state guards what a thread
        // that prepares and a thread that draws share, and is never held while a picture is drawn.
        private readonly object _gate = new object();
        private readonly object _state = new object();
        private readonly CadFonts _fonts;
        private readonly Dictionary<string, ImageSource> _pictures = new Dictionary<string, ImageSource>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly Queue<KeyValuePair<string, long>> _order = new Queue<KeyValuePair<string, long>>();
        private long _bytes;
        private int _edits = -1;
        private int _copies;
        private int _texts;
        private int _textThread;
        private string _text;
        private DxfDatabase _copy;
        private Timer _release;
        private long _lastUse;
        private volatile bool _retired;

        private BlockPictureCache(CadFonts fonts) => _fonts = fonts;

        /// <summary>Gets how many times the drawing was copied for this cache, so that a test can tell a copy kept from one made again.</summary>
        internal int Copies => Volatile.Read(ref _copies);

        /// <summary>Gets how many times the drawing's text was taken for this cache, so that a test can tell a text kept from one taken again.</summary>
        internal int Texts => Volatile.Read(ref _texts);

        /// <summary>Gets the managed id of the thread that last took the drawing's text.</summary>
        internal int TextThread => Volatile.Read(ref _textThread);

        /// <summary>Gets whether the drawing has been edited, or its fonts changed, since this cache was made, so that the next one is made afresh.</summary>
        internal bool IsRetired => _retired;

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
                lock (_state)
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
                    if (
                        !known._retired
                        && ReferenceEquals(known._fonts, fonts)
                        && (known._edits < 0 || known._edits == edits)
                    )
                    {
                        return known;
                    }

                    known._retired = true;
                    Caches.Remove(source);
                }

                var made = new BlockPictureCache(fonts);
                Caches.Add(source, made);
                return made;
            }
        }

        /// <summary>
        /// Takes the drawing's text where the cache holds neither it nor the copy made of it, and notes the state of the drawing
        /// it is the text of. This is the one place the drawing is read, so it is called on the thread that edits the drawing.
        /// The state is noted after the text is taken, which writes out what an edit left to be written and so counts as one.
        /// Where the cache holds no text or copy and the drawing was edited since the last text was taken, the pictures it keeps
        /// are of the drawing as it was: the cache is retired and nothing is taken. Where it holds the picture of
        /// <paramref name="key"/>, no text is taken either, so that a palette opened after the copy was let go does not hold
        /// the text of a big drawing for pictures it already has.
        /// </summary>
        /// <param name="source">The drawing, which the cache was made for.</param>
        /// <param name="key">The key of the picture about to be asked for, from <see cref="Key"/>; null where none is.</param>
        /// <returns>True where the cache can draw for the drawing as it is; false where it was retired because the drawing was edited, and a cache from <see cref="Of"/> is wanted.</returns>
        internal bool Prepare(DxfDatabase source, string key = null)
        {
            lock (_state)
            {
                if (_copy == null && _text == null)
                {
                    if (_edits >= 0 && CadDocument.EditCountOf(source) != _edits)
                    {
                        _retired = true;
                        return false;
                    }

                    if (key != null && _pictures.ContainsKey(key))
                    {
                        return true;
                    }

                    _text = source.ToText();
                    _textThread = Thread.CurrentThread.ManagedThreadId;
                    _edits = CadDocument.EditCountOf(source);
                    Interlocked.Increment(ref _texts);
                }

                Hold();
                return true;
            }
        }

        /// <summary>The key a picture is kept under: the name of the block, which is not told by its case, and the size of the picture.</summary>
        /// <param name="name">The name of the block.</param>
        /// <param name="width">The width of the picture, in pixels.</param>
        /// <param name="height">The height of the picture, in pixels.</param>
        /// <returns>The key.</returns>
        internal static string Key(string name, int width, int height) =>
            name
            + "\u0001"
            + width.ToString(CultureInfo.InvariantCulture)
            + "x"
            + height.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// The picture of a block, as <see cref="CadStylePreview.Block"/> draws it from the copy of the drawing; the one drawn
        /// before where there is one. The drawing is not read: the copy is parsed from the text <see cref="Prepare"/> took.
        /// </summary>
        /// <param name="name">The name of the block.</param>
        /// <param name="width">The width of the picture, in pixels.</param>
        /// <param name="height">The height of the picture, in pixels.</param>
        /// <returns>The picture.</returns>
        /// <exception cref="BlockPictureNotReadyException">Thrown when neither the copy nor the text is held: <see cref="Prepare"/> was not called, or the copy was let go since.</exception>
        internal ImageSource Draw(string name, int width, int height)
        {
            string key = Key(name, width, height);

            lock (_gate)
            {
                if (_pictures.TryGetValue(key, out ImageSource kept))
                {
                    return kept;
                }

                DxfDatabase copy;
                string text;

                lock (_state)
                {
                    copy = _copy;
                    text = _text;
                }

                if (copy == null)
                {
                    if (text == null)
                    {
                        throw new BlockPictureNotReadyException();
                    }

                    copy = DxfDatabase.Parse(text);

                    lock (_state)
                    {
                        _copy = copy;
                        _text = null;
                    }

                    Interlocked.Increment(ref _copies);
                }

                try
                {
                    ImageSource picture = CadStylePreview.Block(copy, name, _fonts, width, height);
                    Keep(key, picture, (long)width * height * 4L);
                    return picture;
                }
                finally
                {
                    lock (_state)
                    {
                        Hold();
                    }
                }
            }
        }

        private void Keep(string key, ImageSource picture, long bytes)
        {
            // _state too, as Prepare asks whether a picture is kept while it holds only _state.
            lock (_state)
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
        }

        /// <summary>Notes a use of the copy or the text and sets the time they are let go at; called with <c>_state</c> held.</summary>
        private void Hold()
        {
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

        /// <summary>Lets the copy and the text go where neither has been used for <see cref="ReleaseAfter"/>.</summary>
        private void Release()
        {
            lock (_state)
            {
                double idle = (Stopwatch.GetTimestamp() - _lastUse) / (double)Stopwatch.Frequency;

                if (idle >= ReleaseAfter.TotalSeconds * 0.9)
                {
                    _copy = null;
                    _text = null;
                }
            }
        }
    }

    /// <summary>A picture was asked for from a cache that holds no text of the drawing to copy: the window's thread did not prepare it, or it was let go since.</summary>
    internal sealed class BlockPictureNotReadyException : Exception
    {
        internal BlockPictureNotReadyException()
            : base(CadTexts.Get("ui.block-picture-cache.the-drawing-was-not-prepared-for")) { }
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
