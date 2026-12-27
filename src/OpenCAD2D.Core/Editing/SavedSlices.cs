using System;
using System.IO;

namespace OpenCAD2D
{
    /// <summary>
    /// A drawing saved for undo without copying what the drawing already holds as bytes. The drawing saves itself as a few long
    /// runs of the bytes it was read from, which no edit changes (the arrays of a drawing are written once and then only
    /// replaced), and a record for each thing the edits wrote anew. A run of <see cref="Share"/> bytes or more is kept where it
    /// lies, as the array, the place and the length; what is shorter is copied into chunks. So a step of the maintainer's DWG
    /// (185 MB as text, 3 changed records) costs a few hundred bytes where a copy of the whole drawing, 185 MB allocated and
    /// written at every command, cost 90 to 190 ms and two collections in five. The bytes are the bytes the drawing saves as.
    /// </summary>
    /// <remarks>
    /// This rests on one thing the library does: the save never changes, pools or reuses an array it wrote from, and it writes a
    /// run of 64 KB or more only from an array it keeps as it is (checked in GeometryHelper 79b03d95: the bytes of a
    /// <c>DxfFile</c> are read-only, the bytes of a record are made new for each record, no <c>ArrayPool</c>, no buffer written
    /// to a stream and filled again). A write of <see cref="Share"/> bytes or more from a buffer that is filled again after
    /// would be kept as it lay and then changed under the undo list and the packed blocks, and undo would give back a drawing
    /// that never was. <c>UndoStepCostTests</c> keep every state across later edits of each kind, which is the check a library
    /// that begins to do so would fail.
    /// </remarks>
    internal sealed class SavedSlices : Stream
    {
        /// <summary>The length of a write from which it is kept where it lies: the arrays of an edited record are shorter, and a write that long is the drawing's bytes as they were read.</summary>
        internal const int Share = 64 * 1024;

        private const int FirstChunk = 4 * 1024;
        private const int LastChunk = 256 * 1024;

        private struct Slice
        {
            public byte[] Array;
            public int Start;
            public int Count;
            public long At;
            public bool Shared;
        }

        private Slice[] _slices = new Slice[8];
        private int _count;

        // The chunk the writes shorter than a share go into, how much of it is used, and how much of that is in slices already:
        // a long write kept where it lies ends a slice of the chunk and not the chunk, whose room the next short writes take.
        private byte[] _chunk;
        private int _used;
        private int _sliced;
        private int _chunkSize = FirstChunk;

        // How many bytes are written, and how many of them are in slices (the chunk in use is not yet).
        private long _length;
        private long _sealed;

        /// <summary>Makes an empty set of slices, to be saved into.</summary>
        public SavedSlices() { }

        /// <summary>Makes the slices of one array, which is kept as it is: its first <paramref name="length"/> bytes.</summary>
        /// <param name="bytes">The array, not to be changed after.</param>
        /// <param name="length">How many bytes of it are the drawing.</param>
        public SavedSlices(byte[] bytes, int length)
        {
            Add(bytes, 0, length, false);
            _length = length;
        }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        /// <summary>Gets how many bytes have been written.</summary>
        public override long Length => _length;

        public override long Position
        {
            get => _length;
            set => throw new NotSupportedException();
        }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (_length + count > int.MaxValue)
            {
                throw new IOException("A drawing of more than 2 GB as text is not kept for undo.");
            }

            if (count >= Share)
            {
                Complete();
                Add(buffer, offset, count, true);
                _length += count;
                return;
            }

            while (count > 0)
            {
                if (_chunk == null || _used == _chunk.Length)
                {
                    Complete();
                    _chunk = new byte[_chunkSize];
                    _used = 0;
                    _sliced = 0;
                    _chunkSize = Math.Min(LastChunk, _chunkSize * 2);
                }

                int take = Math.Min(count, _chunk.Length - _used);
                Buffer.BlockCopy(buffer, offset, _chunk, _used, take);
                _used += take;
                offset += take;
                count -= take;
                _length += take;
            }
        }

        /// <summary>Ends what the chunk in use holds as a slice of its own: called once the drawing is saved, before the slices are read, which is then done from many threads.</summary>
        internal void Complete()
        {
            if (_used > _sliced)
            {
                Add(_chunk, _sliced, _used - _sliced, false);
                _sliced = _used;
            }
        }

        private void Add(byte[] array, int start, int count, bool shared)
        {
            if (_count == _slices.Length)
            {
                Array.Resize(ref _slices, _count * 2);
            }

            _slices[_count++] = new Slice
            {
                Array = array,
                Start = start,
                Count = count,
                At = _sealed,
                Shared = shared,
            };
            _sealed += count;
        }

        /// <summary>Gets how many slices there are, once the drawing is saved (<see cref="Complete"/>).</summary>
        internal int SliceCount => _count;

        /// <summary>Gives a slice: where in its array it lies and how long it is, and whether it is a write kept where it lay (<see cref="Share"/>), not a copy.</summary>
        /// <param name="index">The slice, from 0 to <see cref="SliceCount"/> - 1, in the order of the bytes.</param>
        /// <param name="array">The array.</param>
        /// <param name="start">The first byte of the slice in the array.</param>
        /// <param name="count">How many bytes.</param>
        /// <returns>True for a write kept where it lay.</returns>
        internal bool Get(int index, out byte[] array, out int start, out int count)
        {
            Slice slice = _slices[index];
            array = slice.Array;
            start = slice.Start;
            count = slice.Count;
            return slice.Shared;
        }

        /// <summary>Writes the bytes from <paramref name="at"/> on, <paramref name="count"/> of them, to a stream: what packing a piece reads, from as many threads as pieces.</summary>
        /// <param name="to">The stream.</param>
        /// <param name="at">The first byte.</param>
        /// <param name="count">How many bytes.</param>
        internal void WriteTo(Stream to, int at, int count)
        {
            int low = 0;
            int high = _count - 1;

            // The last slice that begins at or before the first byte wanted.
            while (low < high)
            {
                int middle = (low + high + 1) / 2;

                if (_slices[middle].At <= at)
                {
                    low = middle;
                }
                else
                {
                    high = middle - 1;
                }
            }

            for (int i = low; i < _count && count > 0; i++)
            {
                Slice slice = _slices[i];
                int skip = (int)Math.Max(0, at - slice.At);
                int take = Math.Min(count, slice.Count - skip);
                to.Write(slice.Array, slice.Start + skip, take);
                at += take;
                count -= take;
            }
        }
    }
}
