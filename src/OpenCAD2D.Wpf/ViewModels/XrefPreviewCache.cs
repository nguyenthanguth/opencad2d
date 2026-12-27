using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Threading;
using GeometryHelper;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The pictures the External References palette, DesignCenter and the tool palettes made of the drawing files they previewed,
    /// kept so that selecting a row again does not read the file and draw it again: the last 16, each for a file as it was when it
    /// was read (its path, the time it was written and its size), the kind of picture, its size and the fonts the drawing was
    /// drawn in. A file written since is another file to it. A picture that could not be made is not kept.
    /// </summary>
    internal static class XrefPreviewCache
    {
        private const int Capacity = 16;
        private static readonly List<KeyValuePair<Key, ImageSource>> Kept = new List<KeyValuePair<Key, ImageSource>>();

        // The files being read on another thread, each with the rows told when its picture is made, in the order asked.
        private static readonly List<Read> Reading = new List<Read>();

        // At most two files are read and drawn at once, the rest wait in a queue that holds no thread: a folder of 100 drawings in
        // DesignCenter does not read 100 files at the same time.
        private static readonly TaskScheduler Readers = new ConcurrentExclusiveSchedulerPair(
            TaskScheduler.Default,
            2
        ).ConcurrentScheduler;

        /// <summary>
        /// The key of the picture of a file as it is now, taken before the file is read so that a file written while it is read is
        /// not kept under the stamp of the later write; null where the file is not there or cannot be looked at, which has no
        /// stamp to keep a picture under.
        /// </summary>
        /// <param name="path">The file's full path.</param>
        /// <param name="kind">0 for a drawing, 1 for an image, 2 for a PDF.</param>
        /// <param name="fonts">The fonts the drawing is drawn in, compared by reference; null for an image.</param>
        /// <param name="width">The width of the picture in pixels.</param>
        /// <param name="height">The height of the picture in pixels.</param>
        internal static Key KeyOf(string path, int kind, object fonts, int width, int height)
        {
            try
            {
                var file = new FileInfo(path);
                return file.Exists
                    ? new Key(path, file.LastWriteTimeUtc.Ticks, file.Length, kind, fonts, width, height)
                    : null;
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                return null;
            }
        }

        /// <summary>The picture kept under a key, or null where there is none.</summary>
        internal static ImageSource Find(Key key)
        {
            if (key == null)
            {
                return null;
            }

            lock (Kept)
            {
                Kept.RemoveAll(e => !e.Key.IsLive);

                for (int i = 0; i < Kept.Count; i++)
                {
                    if (Kept[i].Key.Equals(key))
                    {
                        KeyValuePair<Key, ImageSource> found = Kept[i];
                        Kept.RemoveAt(i);
                        Kept.Add(found);
                        return found.Value;
                    }
                }
            }

            return null;
        }

        /// <summary>Keeps a picture under a key, the one used longest ago of 16 going out; a null key or picture keeps nothing.</summary>
        /// <param name="key">The key taken before the file was read.</param>
        /// <param name="picture">The picture, frozen so that any thread may use it.</param>
        /// <returns>The picture given.</returns>
        internal static ImageSource Add(Key key, ImageSource picture)
        {
            if (key == null || picture == null)
            {
                return picture;
            }

            lock (Kept)
            {
                Kept.RemoveAll(e => !e.Key.IsLive || e.Key.Equals(key));
                Kept.Add(new KeyValuePair<Key, ImageSource>(key, picture));

                if (Kept.Count > Capacity)
                {
                    Kept.RemoveAt(0);
                }
            }

            return picture;
        }

        /// <summary>
        /// The picture of a drawing file for a palette's row or tile: the one kept where the file was read before and has not been
        /// written since; else, in a window, null at once, the file read and drawn on another thread, and the picture kept and
        /// given to <paramref name="drawn"/> on the thread of the window when it is made (a null picture, where the file cannot be
        /// read, as well); else, with no window to hold (no application), the file read and drawn here and the picture given. The
        /// picture is the one <see cref="ExternalReferencesViewModel.PreviewOf"/> gives. Rows that ask for the same file at the same
        /// size from the same window while it is read share the one read, each told when it is made. At most two files are read at
        /// once; a read still waiting for its turn when every row that asked for it has said, through
        /// <paramref name="wanted"/>, that it no longer wants it, is not made.
        /// </summary>
        /// <param name="path">The drawing's full path.</param>
        /// <param name="fonts">The fonts the drawing is drawn in.</param>
        /// <param name="width">The width of the picture in pixels.</param>
        /// <param name="height">The height of the picture in pixels.</param>
        /// <param name="window">The dispatcher of the window that shows the picture; the application's where null.</param>
        /// <param name="drawn">Told, on the thread of the window, the picture of a file that had to be read; null to be told nothing.</param>
        /// <param name="wanted">Whether the row still wants the picture, asked on another thread, so that it reads only a field; null where it always does.</param>
        internal static ImageSource Drawing(
            string path,
            CadFonts fonts,
            int width,
            int height,
            Dispatcher window,
            Action<ImageSource> drawn,
            Func<bool> wanted = null
        )
        {
            Key key = KeyOf(path, 0, fonts, width, height);
            ImageSource kept = Find(key);

            if (kept != null)
            {
                return kept;
            }

            window = window ?? System.Windows.Application.Current?.Dispatcher;

            if (window == null || key == null)
            {
                return Add(key, ExternalReferencesViewModel.PreviewOf(path, false, fonts, width, height));
            }

            Read read;

            lock (Reading)
            {
                read = Reading.Find(r => ReferenceEquals(r.Window, window) && r.Key.Equals(key));

                if (read != null)
                {
                    read.Waiting.Add(new Waiter(drawn, wanted));
                    return null;
                }

                read = new Read(key, window);
                read.Waiting.Add(new Waiter(drawn, wanted));
                Reading.Add(read);
            }

            Task.Factory.StartNew(
                    () =>
                    {
                        lock (Reading)
                        {
                            if (!read.Waiting.Exists(w => w.Wants))
                            {
                                // Nobody is left to show it: a later ask starts a read of its own.
                                Reading.Remove(read);
                                return null;
                            }
                        }

                        return ExternalReferencesViewModel.PreviewOf(path, false, fonts, width, height);
                    },
                    System.Threading.CancellationToken.None,
                    TaskCreationOptions.None,
                    Readers
                )
                .ContinueWith(
                    done =>
                    {
                        // What PreviewOf does not catch leaves the row empty as well: it is said, as what it catches is.
                        if (done.IsFaulted)
                        {
                            GeometryHelperLog.Debug(
                                "XrefPreviewCache: no preview of " + path + ": " + done.Exception.GetBaseException()
                            );
                        }

                        ImageSource picture = done.Status == TaskStatus.RanToCompletion ? done.Result : null;
                        window.BeginInvoke(new Action(() => Made(read, picture)));
                    },
                    TaskScheduler.Default
                );
            return null;
        }

        /// <summary>Keeps the picture of a file read on another thread and tells the rows that waited for it.</summary>
        private static void Made(Read read, ImageSource picture)
        {
            Add(read.Key, picture);
            List<Waiter> waiting;

            lock (Reading)
            {
                Reading.Remove(read);
                waiting = new List<Waiter>(read.Waiting);
            }

            foreach (Waiter waiter in waiting)
            {
                waiter.Tell?.Invoke(picture);
            }
        }

        /// <summary>A file being read on another thread, for one window, with the rows waiting for its picture.</summary>
        private sealed class Read
        {
            internal Read(Key key, Dispatcher window)
            {
                Key = key;
                Window = window;
            }

            internal Key Key { get; }

            internal Dispatcher Window { get; }

            internal List<Waiter> Waiting { get; } = new List<Waiter>();
        }

        /// <summary>A row waiting for a picture: what tells it, and whether it still wants it.</summary>
        private sealed class Waiter
        {
            private readonly Func<bool> _wanted;

            internal Waiter(Action<ImageSource> tell, Func<bool> wanted)
            {
                Tell = tell;
                _wanted = wanted;
            }

            internal Action<ImageSource> Tell { get; }

            internal bool Wants => _wanted == null || _wanted();
        }

        /// <summary>A file as it was when it was read, with the kind and size of the picture made of it and the fonts it was drawn in.</summary>
        internal sealed class Key : IEquatable<Key>
        {
            private readonly string _path;
            private readonly long _written;
            private readonly long _length;
            private readonly int _kind;
            private readonly WeakReference _fonts;
            private readonly int _width;
            private readonly int _height;

            internal Key(string path, long written, long length, int kind, object fonts, int width, int height)
            {
                _path = path;
                _written = written;
                _length = length;
                _kind = kind;
                _fonts = fonts == null ? null : new WeakReference(fonts);
                _width = width;
                _height = height;
            }

            /// <summary>Whether the fonts are the same ones, or none in both; the fonts of a drawing closed since are none that any key names, so that a closed drawing's fonts are not held by the picture kept.</summary>
            private bool SameFonts(Key other)
            {
                if (_fonts == null || other._fonts == null)
                {
                    return _fonts == null && other._fonts == null;
                }

                object mine = _fonts.Target;
                return mine != null && ReferenceEquals(mine, other._fonts.Target);
            }

            /// <summary>Whether the fonts of the key are in use still, or the key names none.</summary>
            internal bool IsLive => _fonts == null || _fonts.IsAlive;

            /// <inheritdoc />
            public bool Equals(Key other) =>
                other != null
                && string.Equals(_path, other._path, StringComparison.OrdinalIgnoreCase)
                && _written == other._written
                && _length == other._length
                && _kind == other._kind
                && SameFonts(other)
                && _width == other._width
                && _height == other._height;

            /// <inheritdoc />
            public override bool Equals(object obj) => Equals(obj as Key);

            /// <inheritdoc />
            public override int GetHashCode() =>
                StringComparer.OrdinalIgnoreCase.GetHashCode(_path ?? string.Empty) ^ _kind;
        }
    }
}
