using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// OLE objects of an Excel sheet, a metafile and an enhanced metafile built in code for the tests of OLE frames: a compound
    /// file of the structured storage (MS-CFB) written the plain way, every stream in sectors of 512 bytes and none in the mini
    /// stream (its header gives a cutoff of 0, which the library's reader keeps to), the presentation streams of MS-OLEDS, a
    /// metafile and an enhanced metafile that draw a rectangle of one colour and one that writes Korean, and a drawing whose
    /// frame holds the compound file given.
    /// </summary>
    internal static class OleObjects
    {
        internal static readonly Guid ExcelSheet12 = new Guid("00020830-0000-0000-C000-000000000046");
        internal static readonly Guid StaticMetafile = new Guid("00000315-0000-0000-C000-000000000046");
        internal static readonly Guid StaticEnhancedMetafile = new Guid("00000319-0000-0000-C000-000000000046");

        private const uint EndOfChain = 0xFFFFFFFE;
        private const uint Free = 0xFFFFFFFF;

        /// <summary>
        /// A compound file of version 3 whose root storage, of a class, holds the streams given: the FAT in one sector (so no more
        /// than 126 sectors of 512 bytes, 64 000 bytes, in all), the directory after it, then each stream; the entries of the
        /// directory joined by their right siblings.
        /// </summary>
        internal static byte[] Compound(Guid root, params KeyValuePair<string, byte[]>[] streams)
        {
            int entries = streams.Length + 1;
            int directorySectors = (entries + 3) / 4;
            var fat = new List<uint> { 0xFFFFFFFD };
            var placed = new List<byte[]>();
            var starts = new uint[streams.Length];
            var sizes = new int[streams.Length];

            for (int d = 0; d < directorySectors; d++)
            {
                fat.Add(d + 1 < directorySectors ? (uint)(fat.Count + 1) : EndOfChain);
            }

            for (int i = 0; i < streams.Length; i++)
            {
                byte[] data = streams[i].Value;
                int count = Math.Max(1, (data.Length + 511) / 512);
                sizes[i] = data.Length;
                starts[i] = (uint)fat.Count;

                for (int k = 0; k < count; k++)
                {
                    fat.Add(k + 1 < count ? (uint)(fat.Count + 1) : EndOfChain);
                }

                var padded = new byte[count * 512];
                data.CopyTo(padded, 0);
                placed.Add(padded);
            }

            if (fat.Count > 128)
            {
                throw new ArgumentException("The streams are too large for the one FAT sector of the test's writer.");
            }

            var file = new byte[512 * (1 + fat.Count)];
            byte[] signature = { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 };
            signature.CopyTo(file, 0);
            Put16(file, 0x18, 0x3E);
            Put16(file, 0x1A, 3);
            Put16(file, 0x1C, 0xFFFE);
            Put16(file, 0x1E, 9);
            Put16(file, 0x20, 6);
            Put32(file, 0x2C, 1);
            Put32(file, 0x30, 1);
            Put32(file, 0x38, 0);
            Put32(file, 0x3C, EndOfChain);
            Put32(file, 0x44, EndOfChain);

            for (int i = 0; i < 109; i++)
            {
                Put32(file, 0x4C + 4 * i, i == 0 ? 0u : Free);
            }

            for (int i = 0; i < 128; i++)
            {
                Put32(file, 512 + 4 * i, i < fat.Count ? fat[i] : Free);
            }

            for (int e = 0; e < entries; e++)
            {
                int at = 512 * 2 + 128 * e;
                string name = e == 0 ? "Root Entry" : streams[e - 1].Key;
                Encoding.Unicode.GetBytes(name).CopyTo(file, at);
                Put16(file, at + 64, (name.Length + 1) * 2);
                file[at + 66] = (byte)(e == 0 ? 5 : 2);
                file[at + 67] = 1;
                Put32(file, at + 68, Free);
                Put32(file, at + 72, e > 0 && e < entries - 1 ? (uint)(e + 1) : Free);
                Put32(file, at + 76, e == 0 && entries > 1 ? 1u : Free);

                if (e == 0)
                {
                    root.ToByteArray().CopyTo(file, at + 80);
                    Put32(file, at + 116, EndOfChain);
                }
                else
                {
                    Put32(file, at + 116, starts[e - 1]);
                    Put32(file, at + 120, (uint)sizes[e - 1]);
                }
            }

            for (int i = 0; i < streams.Length; i++)
            {
                placed[i].CopyTo(file, 512 * (1 + (int)starts[i]));
            }

            return file;
        }

        private static void Put16(byte[] b, int at, int value)
        {
            b[at] = (byte)value;
            b[at + 1] = (byte)(value >> 8);
        }

        private static void Put32(byte[] b, int at, uint value) => BitConverter.GetBytes(value).CopyTo(b, at);

        private static byte[] U32(uint value) => BitConverter.GetBytes(value);

        private static byte[] U16(int value) => new[] { (byte)value, (byte)(value >> 8) };

        internal static KeyValuePair<string, byte[]> Stream(string name, byte[] data) =>
            new KeyValuePair<string, byte[]>(name, data);

        /// <summary>The <c>\1Ole</c> stream of an object embedded or static (MS-OLEDS 2.3.3): 20 bytes, no moniker.</summary>
        internal static byte[] OleStream() => U32(0x02000001).Concat(new byte[16]).ToArray();

        /// <summary>The <c>\1CompObj</c> stream (MS-OLEDS 2.3.8) of a user type: no clipboard format, no ProgID, no Unicode names.</summary>
        internal static byte[] CompObj(string userType)
        {
            var b = new List<byte>();
            b.AddRange(U32(0xFFFE0001));
            b.AddRange(U32(0x00000A03));
            b.AddRange(U32(0xFFFFFFFF));
            b.AddRange(new byte[16]);
            b.AddRange(U32((uint)userType.Length + 1));
            b.AddRange(Encoding.ASCII.GetBytes(userType + "\0"));
            b.AddRange(U32(0));
            b.AddRange(U32(0));
            b.AddRange(U32(0x71B239F4));
            b.AddRange(U32(0));
            b.AddRange(new byte[8]);
            return b.ToArray();
        }

        /// <summary>
        /// A presentation stream (<c>\2OlePres000</c>, MS-OLEDS): the clipboard format 14, no target device, the aspect, index and
        /// flags, the size in hundredths of a millimetre, then the data and 18 reserved bytes.
        /// </summary>
        internal static byte[] Presentation(byte[] data, int width, int height)
        {
            var b = new List<byte>();
            b.AddRange(U32(0xFFFFFFFF));
            b.AddRange(U32(14));
            b.AddRange(U32(4));
            b.AddRange(U32(1));
            b.AddRange(U32(0xFFFFFFFF));
            b.AddRange(U32(0));
            b.AddRange(U32(0));
            b.AddRange(U32((uint)width));
            b.AddRange(U32((uint)height));
            b.AddRange(U32((uint)data.Length));
            b.AddRange(data);
            b.AddRange(new byte[18]);
            return b.ToArray();
        }

        /// <summary>The compound file of an Excel sheet: its Package (a zip's first bytes), and its presentation where one is given.</summary>
        internal static byte[] ExcelSheet(byte[] presentation, byte[] package = null)
        {
            var streams = new List<KeyValuePair<string, byte[]>>
            {
                Stream("\u0001Ole", OleStream()),
                Stream("\u0001CompObj", CompObj("Microsoft Excel Worksheet")),
                Stream("Package", package ?? Encoding.ASCII.GetBytes("PK\u0003\u0004 the sheet")),
            };

            if (presentation != null)
            {
                streams.Add(Stream("\u0002OlePres000", presentation));
            }

            return Compound(ExcelSheet12, streams.ToArray());
        }

        /// <summary>The compound file of a link to a file: of the class of a link, its <c>\1Ole</c> stream flagged linked, with the absolute moniker of the path.</summary>
        internal static byte[] LinkedSheet(string path)
        {
            byte[] ansi = Encoding.ASCII.GetBytes(path + "\0");
            var moniker = new List<byte>();
            moniker.AddRange(new Guid("00000303-0000-0000-C000-000000000046").ToByteArray());
            moniker.AddRange(U16(0));
            moniker.AddRange(U32((uint)ansi.Length));
            moniker.AddRange(ansi);
            moniker.AddRange(new byte[24]);
            moniker.AddRange(U32(0));
            var ole = new List<byte>();
            ole.AddRange(U32(0x02000001));
            ole.AddRange(U32(1));
            ole.AddRange(U32(1));
            ole.AddRange(U32(0));
            ole.AddRange(U32(0));
            ole.AddRange(U32(0));
            ole.AddRange(U32((uint)moniker.Count + 4));
            ole.AddRange(moniker);
            return Compound(
                new Guid("00000300-0000-0000-C000-000000000046"),
                Stream("\u0001Ole", ole.ToArray()),
                Stream("\u0001CompObj", CompObj("Microsoft Excel Worksheet"))
            );
        }

        /// <summary>
        /// A Windows metafile of the standard form, no placeable header: a window of 100 by 100, a solid brush of a colour, and
        /// a rectangle over the whole window, then the end record.
        /// </summary>
        internal static byte[] RectangleMetafile(byte red, byte green, byte blue)
        {
            var body = new List<byte>();
            body.AddRange(Record(0x020B, U16(0), U16(0)));
            body.AddRange(Record(0x020C, U16(100), U16(100)));
            body.AddRange(Record(0x02FC, U16(0), new[] { red, green, blue, (byte)0 }, U16(0)));
            body.AddRange(Record(0x012D, U16(0)));
            body.AddRange(Record(0x041B, U16(100), U16(100), U16(0), U16(0)));
            return Metafile(body, 1);
        }

        /// <summary>
        /// A metafile of the standard form that writes three Korean letters (Hangul, 가나다, in code page 949) in 맑은 고딕 of
        /// the character set 129, 60 units high, in a window of 200 by 100.
        /// </summary>
        internal static byte[] KoreanMetafile()
        {
            var body = new List<byte>();
            body.AddRange(Record(0x020B, U16(0), U16(0)));
            body.AddRange(Record(0x020C, U16(100), U16(200)));
            var font = new List<byte>();
            font.AddRange(U16(-60));
            font.AddRange(U16(0));
            font.AddRange(U16(0));
            font.AddRange(U16(0));
            font.AddRange(U16(400));
            font.AddRange(new byte[] { 0, 0, 0, 129, 0, 0, 0, 0 });
            byte[] face = Encoding.GetEncoding(949).GetBytes("맑은 고딕");
            font.AddRange(face);
            font.AddRange(new byte[32 - face.Length]);
            body.AddRange(Record(0x02FB, font.ToArray()));
            body.AddRange(Record(0x012D, U16(0)));
            body.AddRange(Record(0x0102, U16(1)));
            byte[] text = { 0xB0, 0xA1, 0xB3, 0xAA, 0xB4, 0xD9 };
            body.AddRange(Record(0x0A32, U16(70), U16(10), U16(text.Length), U16(0), text));
            return Metafile(body, 1);
        }

        private static byte[] Record(int function, params byte[][] parameters)
        {
            byte[] data = parameters.SelectMany(p => p).ToArray();
            int size = (6 + data.Length + 1) / 2;
            return U32((uint)size)
                .Concat(U16(function))
                .Concat(data)
                .Concat(new byte[size * 2 - 6 - data.Length])
                .ToArray();
        }

        private static byte[] Metafile(List<byte> body, int objects)
        {
            body.AddRange(Record(0x0000));
            byte[] bytes = body.ToArray();
            int largest = 0;

            for (int at = 0; at < bytes.Length; at += (int)BitConverter.ToUInt32(bytes, at) * 2)
            {
                largest = Math.Max(largest, (int)BitConverter.ToUInt32(bytes, at));
            }

            var wmf = new List<byte>();
            wmf.AddRange(U16(1));
            wmf.AddRange(U16(9));
            wmf.AddRange(U16(0x0300));
            wmf.AddRange(U32((uint)(9 + body.Count / 2)));
            wmf.AddRange(U16(objects));
            wmf.AddRange(U32((uint)largest));
            wmf.AddRange(U16(0));
            wmf.AddRange(body);
            return wmf.ToArray();
        }

        /// <summary>A placeable metafile of a standard one: its box 3 150 by 1 575 at 1 440 units an inch (80 by 40 millimetres).</summary>
        internal static byte[] Placeable(byte[] wmf)
        {
            var b = new List<byte>();
            b.AddRange(U32(0x9AC6CDD7));
            b.AddRange(U16(0));
            b.AddRange(U16(0));
            b.AddRange(U16(0));
            b.AddRange(U16(3150));
            b.AddRange(U16(1575));
            b.AddRange(U16(1440));
            b.AddRange(U32(0));
            int sum = 0;

            for (int i = 0; i < 20; i += 2)
            {
                sum ^= b[i] | (b[i + 1] << 8);
            }

            b.AddRange(U16(sum));
            b.AddRange(wmf);
            return b.ToArray();
        }

        /// <summary>
        /// An enhanced metafile, 80 by 40 millimetres, that fills a rectangle bigger than its frame with a colour: its header of
        /// 108 bytes, a brush, the selection of it, the rectangle and the end record.
        /// </summary>
        internal static byte[] RectangleEnhancedMetafile(byte red, byte green, byte blue)
        {
            var records = new List<byte>();
            records.AddRange(U32(39));
            records.AddRange(U32(24));
            records.AddRange(U32(1));
            records.AddRange(U32(0));
            records.AddRange(U32((uint)(red | (green << 8) | (blue << 16))));
            records.AddRange(U32(0));
            records.AddRange(U32(37));
            records.AddRange(U32(12));
            records.AddRange(U32(1));
            records.AddRange(U32(43));
            records.AddRange(U32(24));
            records.AddRange(I32s(-10, -10, 400, 300));
            records.AddRange(U32(14));
            records.AddRange(U32(20));
            records.AddRange(U32(0));
            records.AddRange(U32(16));
            records.AddRange(U32(20));

            var b = new List<byte>();
            b.AddRange(U32(1));
            b.AddRange(U32(108));
            b.AddRange(I32s(0, 0, 301, 150));
            b.AddRange(I32s(0, 0, 8000, 4000));
            b.AddRange(U32(0x464D4520));
            b.AddRange(U32(0x10000));
            b.AddRange(U32((uint)(108 + records.Count)));
            b.AddRange(U32(5));
            b.AddRange(U16(2));
            b.AddRange(U16(0));
            b.AddRange(U32(0));
            b.AddRange(U32(0));
            b.AddRange(U32(0));
            b.AddRange(I32s(1920, 1080, 508, 286));
            b.AddRange(U32(0));
            b.AddRange(U32(0));
            b.AddRange(U32(0));
            b.AddRange(I32s(508000, 285750));
            b.AddRange(records);
            return b.ToArray();
        }

        private static IEnumerable<byte> I32s(params int[] values) => values.SelectMany(v => BitConverter.GetBytes(v));

        /// <summary>The compound file of a static metafile (a placeable one of the standard metafile given) as OLE saves it.</summary>
        internal static byte[] StaticMetafileObject(byte[] wmf) =>
            Compound(
                StaticMetafile,
                Stream("\u0001Ole", OleStream()),
                Stream("\u0001CompObj", CompObj("Picture (Metafile)")),
                Stream("CONTENTS", Placeable(wmf))
            );

        /// <summary>The compound file of a static enhanced metafile: its CONTENTS the size of its header, a copy of it, then the metafile.</summary>
        internal static byte[] StaticEnhancedMetafileObject(byte[] emf) =>
            Compound(
                StaticEnhancedMetafile,
                Stream("\u0001Ole", OleStream()),
                Stream("\u0001CompObj", CompObj("Picture (Enhanced Metafile)")),
                Stream("CONTENTS", U32(108).Concat(emf.Take(108)).Concat(emf).ToArray())
            );

        /// <summary>
        /// The drawing text of a static picture's frame with its binary's compound file replaced by the one given, the head
        /// (AutoCAD's corners and the sizes) kept and its length counted again.
        /// </summary>
        internal static string WithCompound(string drawing, byte[] compound)
        {
            Match match = Regex.Match(drawing, "( 90\n)(\\d+)\n((?:310\n[0-9A-Fa-f]+\n)+)(  1\nOLE\n)");

            if (!match.Success)
            {
                throw new InvalidOperationException("The drawing holds no OLE2FRAME to put a compound file in.");
            }

            byte[] head = new byte[128];

            for (int i = 0; i < 128; i++)
            {
                head[i] = Convert.ToByte(
                    match
                        .Groups[3]
                        .Value.Replace("310\n", string.Empty)
                        .Replace("\n", string.Empty)
                        .Substring(2 * i, 2),
                    16
                );
            }

            BitConverter.GetBytes(compound.Length).CopyTo(head, 124);
            byte[] binary = head.Concat(compound).ToArray();
            var text = new StringBuilder();
            text.Append(" 90\n").Append(binary.Length).Append('\n');

            for (int at = 0; at < binary.Length; at += 32)
            {
                text.Append("310\n")
                    .Append(
                        BitConverter.ToString(binary, at, Math.Min(32, binary.Length - at)).Replace("-", string.Empty)
                    )
                    .Append('\n');
            }

            text.Append("  1\nOLE\n");
            return drawing.Substring(0, match.Index) + text + drawing.Substring(match.Index + match.Length);
        }

        /// <summary>
        /// A drawing of one OLE frame in model space, 40 wide and 20 high with its lower left corner at (10, 20), whose object is
        /// the compound file given; its handle as the file writes it where one is given (text of any kind: a file's handle is raw).
        /// </summary>
        internal static CadDocument Drawing(byte[] compound, out DxfOle2Frame frame, string handle = null)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfOle2Frame(OleFrameDisplayTests.RedAndBlueBitmap()));
            string text = WithCompound(database.ToText(), compound);

            if (handle != null)
            {
                text = System.Text.RegularExpressions.Regex.Replace(text, "(OLE2FRAME\n  5\n)[^\n]*\n", m =>
                    m.Groups[1].Value + handle + "\n"
                );
            }

            DxfDatabase read = DxfDatabase.Parse(text);
            frame = read.ModelSpace.OfType<DxfOle2Frame>().Single();
            frame.Position3d = new DxfRectangle3d(
                new GeoPoint3(10, 40, 0),
                new GeoPoint3(50, 40, 0),
                new GeoPoint3(10, 20, 0),
                new GeoPoint3(50, 20, 0)
            );
            return CadDocument.From(read, "ole.dxf");
        }
    }
}
