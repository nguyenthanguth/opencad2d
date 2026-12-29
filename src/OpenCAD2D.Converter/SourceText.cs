using System;
using System.IO;
using System.Linq;
using System.Text;

namespace OpenCAD2D.Converter
{
    /// <summary>
    /// The text of a source file, and how it is written back: the same byte order mark, the same encoding, the same line
    /// endings. A file that is neither marked nor valid UTF-8 (a code page such as Windows-1258) is read as Latin-1, which
    /// gives each byte a character of its own, so that every byte the converter does not change is written as it was.
    /// </summary>
    internal sealed class SourceText
    {
        private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);

        private readonly Encoding _encoding;
        private readonly byte[] _mark;

        private SourceText(string text, Encoding encoding, byte[] mark)
        {
            Text = text;
            _encoding = encoding;
            _mark = mark;
        }

        /// <summary>The characters, without the byte order mark.</summary>
        public string Text { get; }

        /// <summary>
        /// For a file read byte by byte, the code page of the machine, which the compiler reads it by; 0 otherwise.
        /// </summary>
        public int CodePage => _encoding == Encoding.Latin1 ? GetACP() : 0;

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern int GetACP();

        /// <summary>The line ending of the file: CR LF where it has one, LF otherwise.</summary>
        public string NewLine => Text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";

        /// <summary>Reads a file, or gives null for one that is not text (NUL characters and no byte order mark).</summary>
        public static SourceText Read(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            foreach (
                Encoding marked in new[] { Encoding.UTF8, Encoding.UTF32, Encoding.Unicode, Encoding.BigEndianUnicode }
            )
            {
                byte[] mark = marked.GetPreamble();
                if (bytes.AsSpan().StartsWith(mark))
                {
                    return new SourceText(
                        marked.GetString(bytes, mark.Length, bytes.Length - mark.Length),
                        marked,
                        mark
                    );
                }
            }

            if (bytes.Contains((byte)0))
            {
                return null;
            }

            try
            {
                return new SourceText(StrictUtf8.GetString(bytes), StrictUtf8, Array.Empty<byte>());
            }
            catch (DecoderFallbackException)
            {
                return new SourceText(Encoding.Latin1.GetString(bytes), Encoding.Latin1, Array.Empty<byte>());
            }
        }

        /// <summary>Writes a changed text as the file was written.</summary>
        public void Write(string path, string text)
        {
            byte[] body = _encoding.GetBytes(text);
            byte[] bytes = new byte[_mark.Length + body.Length];
            _mark.CopyTo(bytes, 0);
            body.CopyTo(bytes, _mark.Length);
            File.WriteAllBytes(path, bytes);
        }
    }
}
