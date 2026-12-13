using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The PDF reader keeps the tables the file gave it when an object is a valid indirect null, and is not led into endless work by the sizes a file claims.</summary>
    public class Om1PdfReaderTests
    {
        private static byte[] Latin1(string text) => Encoding.GetEncoding("iso-8859-1").GetBytes(text);

        [Fact]
        public void AnIndirectNullObject_DoesNotMakeTheReaderRebuildTheTables()
        {
            var builder = new PdfTestFile();
            builder.Page("0 0 10 10 re f", string.Empty, out int root);
            int real = builder.Add("<< /Real true >>");
            int nothing = builder.Add("null");

            // A later stream whose bytes hold the words of an object: a rebuild by scanning the file would take it for object real.
            builder.AddStream(string.Empty, real + " 0 obj\n<< /Fake true >>\nendobj\n");
            PdfFile file = PdfFile.Open(builder.Build(root));

            Assert.Null(file.Resolve(new PdfRef(nothing, 0)));

            PdfDict kept = file.Dict(new PdfRef(real, 0));
            Assert.True(kept.ContainsKey("Real"));
            Assert.False(kept.ContainsKey("Fake"));
        }

        [Fact]
        public void ThreeHundredObjectsOfAnObjectStreamAllAtOffsetZero_ReadTheObjectAtZeroOnce()
        {
            const int members = 300;
            var head = new StringBuilder();

            for (int k = 0; k < members; k++)
            {
                head.Append(10 + k).Append(" 0 ");
            }

            var array = new StringBuilder("[");

            for (int k = 0; k < 20000; k++)
            {
                array.Append(k).Append(' ');
            }

            array.Append(']');
            string stream = head + array.ToString();

            var output = new MemoryStream();
            void Write(string s)
            {
                byte[] b = Latin1(s);
                output.Write(b, 0, b.Length);
            }

            Write("%PDF-1.5\n");
            long objStmAt = output.Position;
            Write(
                "2 0 obj\n<< /Type /ObjStm /N "
                    + members
                    + " /First "
                    + head.Length
                    + " /Length "
                    + stream.Length
                    + " >>\nstream\n"
                    + stream
                    + "\nendstream\nendobj\n"
            );
            long pageAt = output.Position;
            Write("3 0 obj\n<< /Type /Page /Parent 4 0 R /MediaBox [0 0 100 100] >>\nendobj\n");
            long pagesAt = output.Position;
            Write("4 0 obj\n<< /Type /Pages /Count 1 /Kids [3 0 R] >>\nendobj\n");
            long rootAt = output.Position;
            Write("5 0 obj\n<< /Type /Catalog /Pages 4 0 R >>\nendobj\n");
            long xrefAt = output.Position;
            var entries = new List<byte>();
            void Entry(int t, long a, int b) =>
                entries.AddRange(
                    new[]
                    {
                        (byte)t,
                        (byte)(a >> 24),
                        (byte)(a >> 16),
                        (byte)(a >> 8),
                        (byte)a,
                        (byte)(b >> 8),
                        (byte)b,
                    }
                );
            Entry(0, 0, 65535);
            Entry(0, 0, 0);
            Entry(1, objStmAt, 0);
            Entry(1, pageAt, 0);
            Entry(1, pagesAt, 0);
            Entry(1, rootAt, 0);
            Entry(1, xrefAt, 0);

            for (int n = 7; n < 10 + members; n++)
            {
                if (n < 10)
                {
                    Entry(0, 0, 0);
                }
                else
                {
                    Entry(2, 2, n - 10);
                }
            }

            Write(
                "6 0 obj\n<< /Type /XRef /Size "
                    + (10 + members)
                    + " /W [1 4 2] /Root 5 0 R /Length "
                    + entries.Count
                    + " >>\nstream\n"
            );
            output.Write(entries.ToArray(), 0, entries.Count);
            Write("\nendstream\nendobj\nstartxref\n" + xrefAt + "\n%%EOF\n");

            PdfFile file = PdfFile.Open(output.ToArray());
            long before = GC.GetAllocatedBytesForCurrentThread();
            object last = file.Resolve(new PdfRef(10 + members - 1, 0));
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.NotNull(last);

            // Read three hundred times the 20 000 numbers are about 300 MB; once, a megabyte or so.
            Assert.True(allocated < 20L * 1024 * 1024, allocated + " bytes were allocated");
        }

        [Fact]
        public void AJpegWithASoftMask_KeepsItsAlphaBesideIt_AndOneWithoutIsKeptAsItIs()
        {
            var file = new PdfTestFile();
            byte[] jpeg = { 0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4, 0xFF, 0xD9 };
            int mask = file.AddStream(
                "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8",
                new byte[] { 0, 255, 128, 255 }
            );
            int masked = file.AddStream(
                "/Type /XObject /Subtype /Image /Width 8 /Height 8 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /SMask "
                    + mask
                    + " 0 R",
                jpeg
            );
            int plain = file.AddStream(
                "/Type /XObject /Subtype /Image /Width 8 /Height 8 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode",
                jpeg
            );
            file.Page("/Im0 Do /Im1 Do", "/XObject << /Im0 " + masked + " 0 R /Im1 " + plain + " 0 R >>", out int root);
            PdfScene scene = PdfDocument.Open(file.Build(root)).Scene(1);

            Assert.Equal(2, scene.Items.Count);
            var first = Assert.IsType<PdfPicture>(scene.Items[0]);
            Assert.True(
                PdfImages.TrySplit(first.Bytes, out byte[] kept, out byte[] alpha, out int width, out int height)
            );
            Assert.Equal(jpeg, kept);
            // The mask of 2 by 2 stretched over the 8 by 8 pixels: its four corners are its four values.
            Assert.Equal(new byte[] { 0, 255, 128, 255 }, new[] { alpha[0], alpha[7], alpha[56], alpha[63] });
            Assert.Equal(8, width);
            Assert.Equal(8, height);
            Assert.Equal(jpeg, Assert.IsType<PdfPicture>(scene.Items[1]).Bytes);
        }

        [Fact]
        public void AnAscii85StreamOfZeros_IsRefusedPastTheBytesItIsAllowed()
        {
            byte[] zeros = Encoding.ASCII.GetBytes(new string('z', 250));

            Assert.Equal(1000, PdfFilters.Ascii85(zeros, 1000).Length);
            Assert.Throws<PdfException>(() => PdfFilters.Ascii85(zeros, 999));
        }
    }
}
