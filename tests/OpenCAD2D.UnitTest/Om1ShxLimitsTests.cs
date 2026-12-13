using System.Collections.Generic;
using System.Linq;
using System.Text;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A compiled font made to grow without end is held to a size: a big font whose entries overlap, and shapes whose lists call one another.</summary>
    public class Om1ShxLimitsTests
    {
        private static void U16(List<byte> bytes, int value)
        {
            bytes.Add((byte)(value & 0xFF));
            bytes.Add((byte)((value >> 8) & 0xFF));
        }

        [Fact]
        public void ABigFontWhoseEntriesAllPointAtTheSameSixtyThousandBytes_IsNoFont()
        {
            const int entries = 3000;
            const int length = 60000;
            var bytes = new List<byte>(Encoding.ASCII.GetBytes("AutoCAD-86 bigfont 1.0\r\n\x1A"));
            U16(bytes, 8);
            U16(bytes, entries);
            U16(bytes, 1);
            U16(bytes, 0x81);
            U16(bytes, 0xFE);
            int head = bytes.Count + (entries * 8);
            int body = head + 6;

            // Shape 0, the font's head, then 2 999 letters that are each the one 60 000-byte record at the same place.
            for (int i = 0; i < entries; i++)
            {
                int place = i == 0 ? head : body;
                U16(bytes, i == 0 ? 0 : 0x8100 + i);
                U16(bytes, i == 0 ? 6 : length);
                U16(bytes, place & 0xFFFF);
                U16(bytes, place >> 16);
            }

            bytes.AddRange(new byte[] { (byte)'n', 0, 0, 64, 0, 0 });
            bytes.AddRange(new byte[] { (byte)'n', 0 });
            bytes.AddRange(new byte[length - 2]);

            // 3 000 copies of 60 000 bytes (180 MB) from a file of 186 000.
            Assert.Null(ShxFont.Read(bytes.ToArray()));
        }

        [Fact]
        public void AShapeOfTwentyThousandMovesDrawnOneHundredTimes_IsStoppedAtTheCodesAGlyphMayHave()
        {
            const int moves = 20000;
            var list = new List<byte> { 9 };

            for (int i = 0; i < moves; i++)
            {
                list.Add(1);
                list.Add(0);
            }

            list.AddRange(new byte[] { 0, 0, 0 });

            // B draws A, a list of 20 000 moves, a hundred times: two million moves that 100 000 codes should cut short.
            var again = new List<byte>();

            for (int i = 0; i < 100; i++)
            {
                again.Add(7);
                again.Add((byte)'A');
            }

            again.Add(0);
            var shapes = new SortedDictionary<int, byte[]>
            {
                [0] = new byte[] { 6, 2, 0, 0 },
                ['A'] = list.ToArray(),
                ['B'] = again.ToArray(),
            };
            var bytes = new List<byte>(Encoding.ASCII.GetBytes("AutoCAD-86 shapes 1.0\r\n\x1A"));
            U16(bytes, shapes.Keys.First());
            U16(bytes, shapes.Keys.Last());
            U16(bytes, shapes.Count);
            var records = shapes.ToDictionary(
                s => s.Key,
                s =>
                    new byte[] { (byte)'n', 0 }
                        .Concat(s.Value)
                        .ToArray()
            );

            foreach (KeyValuePair<int, byte[]> record in records.OrderBy(r => r.Key))
            {
                U16(bytes, record.Key);
                U16(bytes, record.Value.Length);
            }

            foreach (KeyValuePair<int, byte[]> record in records.OrderBy(r => r.Key))
            {
                bytes.AddRange(record.Value);
            }

            ShxFont font = ShxFont.Read(bytes.ToArray());
            ShxGlyph glyph = font.GlyphOf('B');

            int points = glyph.Strokes.Sum(s => s.Length / 2);
            Assert.InRange(points, 1, 100001 + 1);
        }
    }
}
