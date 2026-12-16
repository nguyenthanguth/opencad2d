using System;
using System.Collections.Generic;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>
    /// The pictures of the OLE frames a drawing has drawn, found again by the content of their binary: an undo or a redo reads the
    /// drawing again, so every frame is a new object with the very bytes it had, and drawing them with no picture kept for the
    /// object decoded the 910 sheets of Excel of a drawing of 188 MB again (4.6 s of the display after an undo of a MOVE of them
    /// all, 0.56 s now). It holds at most a number of bytes of pictures, the one used longest ago let go first, so that a drawing of
    /// frames of every kind never grows it past that; a picture a frame holds stays with the frame whatever the store lets go.
    /// </summary>
    internal sealed class OlePictureStore
    {
        /// <summary>What an entry weighs besides its picture's bytes: its key, its node and the picture's own fields.</summary>
        private const int EntryWeight = 128;

        private readonly object _gate = new object();
        private readonly long _limit;
        private readonly Dictionary<string, LinkedListNode<Entry>> _byKey = new Dictionary<
            string,
            LinkedListNode<Entry>
        >(StringComparer.Ordinal);
        private readonly LinkedList<Entry> _byUse = new LinkedList<Entry>();
        private long _bytes;

        /// <summary>Makes an empty store.</summary>
        /// <param name="limit">The most bytes of pictures it holds, as <see cref="Bytes"/> counts them.</param>
        public OlePictureStore(long limit)
        {
            Guard.Argument(limit > 0, nameof(limit), "A store of pictures holds at least one byte.");
            _limit = limit;
        }

        /// <summary>Gets how many bytes the pictures held weigh: each one's bytes and a fixed weight for the entry.</summary>
        public long Bytes
        {
            get
            {
                lock (_gate)
                {
                    return _bytes;
                }
            }
        }

        /// <summary>Gets how many pictures are held.</summary>
        public int Count
        {
            get
            {
                lock (_gate)
                {
                    return _byKey.Count;
                }
            }
        }

        /// <summary>Finds the picture kept under a key, which is then the one used last.</summary>
        /// <param name="key">What the binary of a frame is named by (<see cref="DisplayBuilder.BinaryKeyOf"/>).</param>
        /// <param name="picture">The picture; null where none is kept under the key.</param>
        /// <returns>True where there is one.</returns>
        public bool TryGet(string key, out DisplayBuilder.OlePicture picture)
        {
            lock (_gate)
            {
                if (_byKey.TryGetValue(key, out LinkedListNode<Entry> node))
                {
                    _byUse.Remove(node);
                    _byUse.AddFirst(node);
                    picture = node.Value.Picture;
                    return true;
                }
            }

            picture = null;
            return false;
        }

        /// <summary>
        /// Keeps a picture under a key, as the one used last, and lets go the ones used longest ago while the store holds more
        /// than its limit. A picture that alone weighs more than the limit is not kept, nor one whose reading failed
        /// (<see cref="DisplayBuilder.OlePicture.Failed"/>), which the next frame of the binary reads again; one kept under the
        /// key already stays.
        /// </summary>
        /// <param name="key">What the binary of a frame is named by.</param>
        /// <param name="picture">The picture it gives.</param>
        public void Add(string key, DisplayBuilder.OlePicture picture)
        {
            long weight = EntryWeight + (picture.Bytes?.Length ?? 0);

            if (picture.Failed || weight > _limit)
            {
                return;
            }

            lock (_gate)
            {
                if (_byKey.TryGetValue(key, out LinkedListNode<Entry> node))
                {
                    _byUse.Remove(node);
                    _byUse.AddFirst(node);
                    return;
                }

                _byKey[key] = _byUse.AddFirst(new Entry(key, picture, weight));
                _bytes += weight;

                while (_bytes > _limit)
                {
                    Entry oldest = _byUse.Last.Value;
                    _byUse.RemoveLast();
                    _byKey.Remove(oldest.Key);
                    _bytes -= oldest.Weight;
                }
            }
        }

        private sealed class Entry
        {
            public Entry(string key, DisplayBuilder.OlePicture picture, long weight)
            {
                Key = key;
                Picture = picture;
                Weight = weight;
            }

            public string Key { get; }

            public DisplayBuilder.OlePicture Picture { get; }

            public long Weight { get; }
        }
    }
}
