using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The pictures the External References palette made of the files it previewed, kept so that selecting a row again does not
    /// read the file and draw it again: the last 16, each for a file as it was when it was read (its path, the time it was written and
    /// its size), the kind of picture, its size and the fonts the drawing was drawn in. A file written since is another file to it.
    /// A picture that could not be made is not kept.
    /// </summary>
    internal static class XrefPreviewCache
    {
        private const int Capacity = 16;
        private static readonly List<KeyValuePair<Key, ImageSource>> Kept = new List<KeyValuePair<Key, ImageSource>>();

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
