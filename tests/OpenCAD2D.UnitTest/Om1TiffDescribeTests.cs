using System;
using System.IO;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Describing a TIFF from a stream reads the header's values one by one, not a tag at a time into arrays.</summary>
    public class Om1TiffDescribeTests
    {
        /// <summary>A read-only stream of a given length: the bytes of a head, then zeros, with no memory held for the zeros.</summary>
        private sealed class Zeros : Stream
        {
            private readonly byte[] _head;
            private readonly long _length;

            public Zeros(byte[] head, long length)
            {
                _head = head;
                _length = length;
            }

            public override bool CanRead => true;
            public override bool CanSeek => true;
            public override bool CanWrite => false;
            public override long Length => _length;
            public override long Position { get; set; }

            public override int Read(byte[] buffer, int offset, int count)
            {
                int n = (int)Math.Max(0, Math.Min(count, _length - Position));

                for (int i = 0; i < n; i++)
                {
                    long at = Position + i;
                    buffer[offset + i] = at < _head.Length ? _head[at] : (byte)0;
                }

                Position += n;
                return n;
            }

            public override long Seek(long offset, SeekOrigin origin) =>
                Position =
                    origin == SeekOrigin.Begin ? offset
                    : origin == SeekOrigin.Current ? Position + offset
                    : _length + offset;

            public override void Flush() { }

            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }

        [Fact]
        public void SevenHeaderTagsOfSixtyFourMillionBytesEach_AreDescribedWithoutAnArrayForEach()
        {
            const int count = 1 << 26;
            int[] tags = { 256, 257, 259, 262, 277, 284, 317 };
            var head = new byte[8 + 2 + 12 * tags.Length + 4];
            head[0] = (byte)'I';
            head[1] = (byte)'I';
            head[2] = 42;
            head[4] = 8;
            head[8] = (byte)tags.Length;

            for (int i = 0; i < tags.Length; i++)
            {
                int at = 10 + 12 * i;
                head[at] = (byte)(tags[i] & 0xFF);
                head[at + 1] = (byte)(tags[i] >> 8);
                head[at + 2] = 1; // BYTE
                head[at + 4] = (byte)(count & 0xFF);
                head[at + 5] = (byte)((count >> 8) & 0xFF);
                head[at + 6] = (byte)((count >> 16) & 0xFF);
                head[at + 7] = (byte)((count >> 24) & 0xFF);
                head[at + 8] = 200; // the values start at byte 200 of the file
            }

            using (var stream = new Zeros(head, 200L + count + 16))
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                CadTiffFile.TryDescribe(stream, out _);
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

                // Seven arrays of 64 million longs would be 3.5 GB.
                Assert.True(allocated < 16L * 1024 * 1024, allocated + " bytes were allocated");
            }
        }
    }
}
