using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The slices a drawing is saved in for undo (fault und1): what is kept of the writes, and what a range of it is.</summary>
    public class SavedSlicesTests
    {
        [Fact]
        public void TheSlicesOfAWrite_AreKeptWhereTheyLieWhenLong_AndCopiedWhenShort()
        {
            var big = new byte[SavedSlices.Share * 3];
            new Random(5).NextBytes(big);
            var small = new byte[100];
            new Random(6).NextBytes(small);
            var saved = new SavedSlices();

            saved.Write(small, 0, 100);
            saved.Write(big, 10, big.Length - 20);
            saved.Write(small, 50, 50);
            saved.Write(new byte[0], 0, 0);
            saved.Complete();

            var expected = new List<byte>();
            expected.AddRange(small);
            expected.AddRange(big.Skip(10).Take(big.Length - 20));
            expected.AddRange(small.Skip(50));
            Assert.Equal(expected.Count, saved.Length);

            // A short write is copied: the array it came from is changed after, and the slices are not.
            small[0] ^= 0xFF;
            small[60] ^= 0xFF;
            var written = new MemoryStream();
            saved.WriteTo(written, 0, (int)saved.Length);
            Assert.True(expected.SequenceEqual(written.ToArray()), "the slices are not the bytes written");

            // A long write is the array itself, which is why a drawing's arrays are written once and never changed after.
            big[SavedSlices.Share] ^= 0xFF;
            var again = new MemoryStream();
            saved.WriteTo(again, 0, (int)saved.Length);
            Assert.False(expected.SequenceEqual(again.ToArray()));
        }

        [Theory]
        [InlineData(0, 100)]
        [InlineData(99, 3)]
        [InlineData(100, 7)]
        [InlineData(65536, 100000)]
        [InlineData(250000, 123456)]
        [InlineData(399999, 1)]
        public void ARangeOfTheSlices_IsTheBytesOfThatRange_WhereverItBeginsAndEnds(int at, int count)
        {
            var random = new Random(7);
            var all = new List<byte>();
            var saved = new SavedSlices();

            foreach (int length in new[] { 50, 50, 70000, 30, 200000, 5000, 4096, 4096, 100000 })
            {
                var piece = new byte[length];
                random.NextBytes(piece);
                saved.Write(piece, 0, length);
                all.AddRange(piece);
            }

            saved.Complete();
            count = Math.Min(count, all.Count - at);
            var written = new MemoryStream();
            saved.WriteTo(written, at, count);

            Assert.Equal(all.Count, saved.Length);
            Assert.True(all.Skip(at).Take(count).SequenceEqual(written.ToArray()));
        }

        [Fact]
        public void ASavedDrawingOfManySlices_IsPackedAndUnpackedAsTheBytesWritten()
        {
            var random = new Random(8);
            var all = new List<byte>();
            var saved = new SavedSlices();

            // Over two pieces of 4 MB, a long run across the join of the pieces, and short writes between.
            foreach (int length in new[] { 1000, 3000000, 20, 3000000, 4097, 100000, 77 })
            {
                var piece = new byte[length];

                for (int i = 0; i < length; i++)
                {
                    piece[i] = (byte)(random.Next(4) + (i >> 9));
                }

                saved.Write(piece, 0, length);
                all.AddRange(piece);
            }

            saved.Complete();
            PackedDrawing packed = PackedDrawing.Pack(saved, false);

            Assert.True(all.SequenceEqual(packed.Unpack()));
            Assert.True(all.SequenceEqual(PackedDrawing.Pack(saved, true).Unpack(true)));
            Assert.True(packed.PackedLength < all.Count);
        }

        [Fact]
        public void TwoDrawingsThatShareARunOfAnArray_ShareItsPackedBlocks_AndEachIsItsOwnBytes()
        {
            // 9 MB that pack: three blocks of 4 MB, the last short; one array the two drawings both hold most of.
            var array = new byte[9 * 1024 * 1024 + 321];
            var random = new Random(9);

            for (int i = 0; i < array.Length; i++)
            {
                array[i] = (byte)(random.Next(3) + (i >> 10));
            }

            var firstBytes = new List<byte>();
            var secondBytes = new List<byte>();
            var first = new SavedSlices();
            first.Write(array, 0, array.Length);
            firstBytes.AddRange(array);
            first.Complete();

            // The second has a record written anew where the first has the bytes 5 000 000 to 5 000 040, and a short one at its end.
            var second = new SavedSlices();
            second.Write(array, 0, 5000000);
            second.Write(new byte[] { 1, 2, 3 }, 0, 3);
            second.Write(array, 5000040, array.Length - 5000040);
            second.Write(new byte[] { 4, 5 }, 0, 2);
            second.Complete();
            secondBytes.AddRange(array.Take(5000000));
            secondBytes.AddRange(new byte[] { 1, 2, 3 });
            secondBytes.AddRange(array.Skip(5000040));
            secondBytes.AddRange(new byte[] { 4, 5 });

            PackedDrawing one = PackedDrawing.Pack(first, false);
            PackedDrawing two = PackedDrawing.Pack(second, false);

            Assert.True(firstBytes.SequenceEqual(one.Unpack()));
            Assert.True(secondBytes.SequenceEqual(two.Unpack(true)));

            // Both are the blocks of the one array: the first refers to its 3, the second to 4 parts of them (block 1 is cut at the
            // record, so that both its halves are parts) and to two parts of its own, the 3 and the 2 short bytes.
            Assert.Equal(3, one.BlocksSharedWith(two));
            Assert.Equal(4, two.BlocksSharedWith(one));
        }

        [Fact]
        public void AWriteKeptWhereItLies_LeavesTheRestOfTheChunkToTheShortWritesAfterIt()
        {
            byte[] one = Enumerable.Repeat((byte)1, 10).ToArray();
            byte[] kept = Enumerable.Repeat((byte)2, SavedSlices.Share).ToArray();
            byte[] two = Enumerable.Repeat((byte)3, 10).ToArray();
            var saved = new SavedSlices();

            saved.Write(one, 0, one.Length);
            saved.Write(kept, 0, kept.Length);
            saved.Write(two, 0, two.Length);
            saved.Complete();

            Assert.Equal(3, saved.SliceCount);
            saved.Get(0, out byte[] first, out _, out _);
            saved.Get(2, out byte[] last, out int start, out int count);
            Assert.Same(first, last);
            Assert.Equal(10, start);
            Assert.Equal(10, count);
            var back = new MemoryStream();
            saved.WriteTo(back, 0, (int)saved.Length);
            Assert.Equal(one.Concat(kept).Concat(two), back.ToArray());
        }
    }
}
