using System;
using System.Collections.Generic;
using System.Text;

namespace OpenCAD2D
{
    /// <summary>Why a PDF cannot be read: a file that is no PDF, an encrypted one, or one cut short beyond repair.</summary>
    internal sealed class PdfException : Exception
    {
        /// <summary>Makes the exception with the reason, in plain words.</summary>
        public PdfException(string message)
            : base(message) { }
    }

    /// <summary>A name object of a PDF, such as <c>/Page</c>, kept apart from a string.</summary>
    internal sealed class PdfName
    {
        public PdfName(string value)
        {
            Value = value;
        }

        public string Value { get; }

        public override string ToString() => "/" + Value;

        public override bool Equals(object obj) => obj is PdfName other && other.Value == Value;

        public override int GetHashCode() => Value.GetHashCode();
    }

    /// <summary>An operator of a content stream, or a keyword of the file (<c>obj</c>, <c>endobj</c>, <c>stream</c>, <c>true</c>).</summary>
    internal sealed class PdfKeyword
    {
        public PdfKeyword(string value)
        {
            Value = value;
        }

        public string Value { get; }

        public override string ToString() => Value;
    }

    /// <summary>An indirect reference, <c>12 0 R</c>.</summary>
    internal sealed class PdfRef
    {
        public PdfRef(int number, int generation)
        {
            Number = number;
            Generation = generation;
        }

        public int Number { get; }

        public int Generation { get; }

        public override string ToString() => Number + " " + Generation + " R";
    }

    /// <summary>A string object: its bytes as the file writes them, read as text where it is one.</summary>
    internal sealed class PdfString
    {
        // PDFDocEncoding (ISO 32000-1 Annex D.2): bytes 0x18..0x1F and 0x80..0xA0 differ from ISO-8859-1.
        private static readonly char[] DocControl =
        {
            '\u02D8',
            '\u02C7',
            '\u02C6',
            '\u02D9',
            '\u02DD',
            '\u02DB',
            '\u02DA',
            '\u02DC',
        };

        private static readonly char[] DocHigh =
        {
            '\u2022',
            '\u2020',
            '\u2021',
            '\u2026',
            '\u2014',
            '\u2013',
            '\u0192',
            '\u2044',
            '\u2039',
            '\u203A',
            '\u2212',
            '\u2030',
            '\u201E',
            '\u201C',
            '\u201D',
            '\u2018',
            '\u2019',
            '\u201A',
            '\u2122',
            '\uFB01',
            '\uFB02',
            '\u0141',
            '\u0152',
            '\u0160',
            '\u0178',
            '\u017D',
            '\u0131',
            '\u0142',
            '\u0153',
            '\u0161',
            '\u017E',
            '\uFFFD',
            '\u20AC',
        };

        public PdfString(byte[] bytes)
        {
            Bytes = bytes;
        }

        public byte[] Bytes { get; }

        /// <summary>The bytes read as text: UTF-16 or UTF-8 where they start with a byte order mark, else PDFDocEncoding.</summary>
        public string Text
        {
            get
            {
                if (Bytes.Length >= 2 && Bytes[0] == 0xFE && Bytes[1] == 0xFF)
                {
                    return Encoding.BigEndianUnicode.GetString(Bytes, 2, Bytes.Length - 2);
                }

                if (Bytes.Length >= 2 && Bytes[0] == 0xFF && Bytes[1] == 0xFE)
                {
                    return Encoding.Unicode.GetString(Bytes, 2, Bytes.Length - 2);
                }

                if (Bytes.Length >= 3 && Bytes[0] == 0xEF && Bytes[1] == 0xBB && Bytes[2] == 0xBF)
                {
                    return Encoding.UTF8.GetString(Bytes, 3, Bytes.Length - 3);
                }

                var chars = new char[Bytes.Length];

                for (int i = 0; i < Bytes.Length; i++)
                {
                    byte b = Bytes[i];
                    chars[i] =
                        b >= 0x18 && b <= 0x1F ? DocControl[b - 0x18]
                        : b >= 0x80 && b <= 0xA0 ? DocHigh[b - 0x80]
                        : (char)b;
                }

                return new string(chars);
            }
        }
    }

    /// <summary>A dictionary object: its keys without the slash.</summary>
    internal sealed class PdfDict : Dictionary<string, object>
    {
        public PdfDict()
            : base(StringComparer.Ordinal) { }
    }

    /// <summary>A stream object: its dictionary and where its bytes lie in the file, undecoded.</summary>
    internal sealed class PdfStream
    {
        public PdfStream(PdfDict dictionary, byte[] data, int offset, int length)
        {
            Dictionary = dictionary;
            Data = data;
            Offset = offset;
            Length = length;
        }

        public PdfDict Dictionary { get; }

        /// <summary>The bytes of the whole file the stream lies in.</summary>
        public byte[] Data { get; }

        public int Offset { get; }

        public int Length { get; }

        /// <summary>The raw bytes, still encoded by the stream's filters.</summary>
        public byte[] Raw()
        {
            var bytes = new byte[Math.Max(0, Math.Min(Length, Data.Length - Offset))];
            Buffer.BlockCopy(Data, Offset, bytes, 0, bytes.Length);
            return bytes;
        }

        /// <summary>A stream whose bytes are already decoded, as one taken from an object stream or made in code.</summary>
        public static PdfStream Decoded(PdfDict dictionary, byte[] bytes)
        {
            dictionary.Remove("Filter");
            dictionary.Remove("DecodeParms");
            return new PdfStream(dictionary, bytes, 0, bytes.Length);
        }
    }
}
