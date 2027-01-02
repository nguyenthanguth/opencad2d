using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Cuts the TrueType fonts of a PDF as SkiaSharp writes it down to the glyphs its pages show. SkiaSharp embeds each font
    /// whole, so a plot of 100 lines and one text in Arial was 543 KB, and one with Chinese text in Microsoft YaHei 20 MB; it
    /// already names the font as a subset (<c>/AAAAAA+ArialMT</c>) but does not cut it. The same plots are now about 10 KB.
    /// </summary>
    /// <remarks>
    /// The glyphs keep their numbers, so that the pages, the widths and the map to letters stay as SkiaSharp wrote them and
    /// the text is found and copied as before: a glyph the pages do not show is an empty outline, and the font is cut short
    /// after the last glyph that is kept. Of the tables only those a PDF needs are kept (head, hhea, maxp, loca, glyf, hmtx,
    /// cvt, fpgm, prep). Each font is given a tag of six capitals of its own, made from the glyphs it keeps. A font whose OS/2
    /// table forbids subsetting (fsType bit 8), one of CFF outlines, or any laid out otherwise than as expected stays whole.
    /// A font of a collection (.ttc: MS Gothic, SimSun, Microsoft YaHei) is cut from the face whose PostScript name the PDF's
    /// font carries, and written as a font of its own; where no face, or two, have the name it stays whole.
    /// A PDF not laid out as SkiaSharp writes one is given back as it is.
    /// The file is read as bytes: of each object only its dictionary is made text, and the content of a page is read as it is
    /// inflated, a megabyte at a time, so that a plot whose one page is 144 MB takes 135 MB of memory to subset where it took 2 GB.
    /// </remarks>
    internal static class CadPdfFontSubset
    {
        private static readonly Encoding Latin = Encoding.GetEncoding(28591);

        /// <summary>The bytes of a page's content read at a time.</summary>
        private const int BlockSize = 1 << 20;

        /// <summary>One entry of the cross-reference table: the object it is for and where its line and its object lie.</summary>
        private sealed class Entry
        {
            public int Number;
            public int Line;
            public int Offset;
            public int End;
        }

        /// <summary>The objects that make up one font of the file: its Type0 font, its CID font, its descriptor and its file.</summary>
        private sealed class Face
        {
            public int Type0;
            public int CidFont;
            public int Descriptor;
            public int File;
            public int ToUnicode;
            public string Tag;
            public readonly SortedSet<int> Glyphs = new SortedSet<int> { 0 };
        }

        /// <summary>
        /// The PDF with each TrueType font cut to the glyphs the pages show, the cross-reference table made again for the bytes
        /// that moved.
        /// </summary>
        /// <param name="pdf">The PDF, with a classic cross-reference table, as SkiaSharp writes one.</param>
        /// <returns>The PDF as it is now; <paramref name="pdf"/> itself where there is no font to cut or the file is not laid out as expected.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the PDF is null.</exception>
        internal static byte[] Apply(byte[] pdf)
        {
            if (pdf == null)
            {
                throw new ArgumentNullException(nameof(pdf));
            }

            try
            {
                return Cut(pdf) ?? pdf;
            }
            catch (InvalidDataException)
            {
                return pdf;
            }
        }

        private static byte[] Cut(byte[] pdf)
        {
            int startxref = LastIndexOf(pdf, "startxref");

            if (
                startxref < 0
                || !Table(
                    pdf,
                    startxref,
                    out string text,
                    out int xref,
                    out startxref,
                    out List<Entry> entries,
                    out int numberEnd
                )
            )
            {
                return null;
            }

            var bodies = new Dictionary<int, string>();
            var byNumber = new Dictionary<int, Entry>();

            foreach (Entry entry in entries)
            {
                bodies[entry.Number] = Head(pdf, entry);
                byNumber[entry.Number] = entry;
            }

            List<Face> faces = Faces(bodies);

            if (faces.Count == 0)
            {
                return null;
            }

            Dictionary<string, int> names = FontNames(bodies);

            if (names == null)
            {
                return null;
            }

            foreach (Face face in faces)
            {
                if (face.ToUnicode != 0 && Stream(bodies, face.ToUnicode, pdf, byNumber) is byte[] cmap)
                {
                    foreach (int code in Codes(Latin.GetString(cmap)))
                    {
                        face.Glyphs.Add(code);
                    }
                }
            }

            if (!Shown(bodies, entries, pdf, faces, names))
            {
                return null;
            }

            var cidUse = new Dictionary<int, int>();
            var descUse = new Dictionary<int, int>();
            var fileUse = new Dictionary<int, int>();

            foreach (Face face in faces)
            {
                cidUse[face.CidFont] = cidUse.TryGetValue(face.CidFont, out int c) ? c + 1 : 1;
                descUse[face.Descriptor] = descUse.TryGetValue(face.Descriptor, out int d) ? d + 1 : 1;
                fileUse[face.File] = fileUse.TryGetValue(face.File, out int f) ? f + 1 : 1;
            }

            // Also detect a FontFile2 stream referenced by any other object (such as a non-Type0 FontDescriptor).
            var fileRefs = new Dictionary<int, int>();

            foreach (KeyValuePair<int, string> body in bodies)
            {
                int streamAt = CadPdfOutline.FindStreamKeyword(body.Value);
                string dict = streamAt < 0 ? body.Value : body.Value.Substring(0, streamAt);

                foreach (Match refMatch in Regex.Matches(dict, @"/FontFile2\s+(\d+)\s+0\s+R"))
                {
                    if (
                        int.TryParse(
                            refMatch.Groups[1].Value,
                            NumberStyles.None,
                            CultureInfo.InvariantCulture,
                            out int fileObj
                        )
                    )
                    {
                        fileRefs[fileObj] = fileRefs.TryGetValue(fileObj, out int count) ? count + 1 : 1;
                    }
                }
            }

            var replaced = new Dictionary<int, byte[]>();
            var tags = new HashSet<string>(StringComparer.Ordinal);

            foreach (Face face in faces)
            {
                if (
                    cidUse[face.CidFont] > 1
                    || descUse[face.Descriptor] > 1
                    || fileUse[face.File] > 1
                    || (fileRefs.TryGetValue(face.File, out int refs) && refs > 1)
                    || replaced.ContainsKey(face.Type0)
                    || replaced.ContainsKey(face.CidFont)
                    || replaced.ContainsKey(face.Descriptor)
                    || replaced.ContainsKey(face.File)
                )
                {
                    continue;
                }

                byte[] file = Stream(bodies, face.File, pdf, byNumber);
                Match name = Regex.Match(bodies[face.Descriptor], @"/FontName\s+/([A-Z]{6})\+([^\s/<>\[\](){}%]+)");

                if (!name.Success)
                {
                    continue;
                }

                byte[] part =
                    file == null ? null : TrueType(file, face.Glyphs.Select(g => (ushort)g), name.Groups[2].Value);

                if (part == null)
                {
                    continue;
                }

                face.Tag = TagOf(part, tags);
                Match was = name;

                foreach (int number in new[] { face.Type0, face.CidFont, face.Descriptor })
                {
                    Entry entry = byNumber[number];
                    replaced[number] = Latin.GetBytes(
                        Latin
                            .GetString(pdf, entry.Offset, entry.End - entry.Offset)
                            .Replace("/" + was.Groups[1].Value + "+", "/" + face.Tag + "+")
                    );
                }

                replaced[face.File] = FontObject(bodies[face.File], part);

                // A TCVN font's ã is typed as U+00B7 and drawn by the font's U+2219 (CadTextInk.DrawnDot): searching and
                // copying give the code typed. A destination ends its line in the map; a glyph's number does not.
                if (
                    face.ToUnicode != 0
                    && Stream(bodies, face.ToUnicode, pdf, byNumber) is byte[] map
                    && DotsByBullet(file)
                )
                {
                    string typed = Regex.Replace(Latin.GetString(map), @"<2219>(?=\r?\n)", "<00B7>");
                    replaced[face.ToUnicode] = FontObject(bodies[face.ToUnicode], Latin.GetBytes(typed));
                }
            }

            if (replaced.Count == 0)
            {
                return null;
            }

            return Rebuilt(pdf, text, xref, startxref, numberEnd, entries, replaced);
        }

        /// <summary>Whether a font file is one of TCVN codes, which has the glyph of U+00B7 at U+2219 alone.</summary>
        private static bool DotsByBullet(byte[] file)
        {
            using (var data = SKData.CreateCopy(file))
            using (SKTypeface face = SKTypeface.FromData(data))
            {
                if (face == null)
                {
                    return false;
                }

                using (var font = new SKFont(face))
                {
                    return CadTextInk.DrawnDot("\u00B7", font.ContainsGlyph) == "\u2219";
                }
            }
        }

        /// <summary>The PDF with the objects in <paramref name="replaced"/> written as they are given, and the table of the offsets made again.</summary>
        private static byte[] Rebuilt(
            byte[] pdf,
            string text,
            int xref,
            int startxref,
            int numberEnd,
            List<Entry> entries,
            Dictionary<int, byte[]> replaced
        )
        {
            var table = new StringBuilder(text.Substring(xref, startxref - xref));
            var offsets = new Dictionary<int, int>();
            int at = entries[0].Offset;

            foreach (Entry entry in entries)
            {
                offsets[entry.Number] = at;
                at += replaced.TryGetValue(entry.Number, out byte[] bytes) ? bytes.Length : entry.End - entry.Offset;
            }

            foreach (Entry entry in entries)
            {
                table
                    .Remove(entry.Line - xref, 10)
                    .Insert(entry.Line - xref, offsets[entry.Number].ToString("D10", CultureInfo.InvariantCulture));
            }

            byte[] tail = Latin.GetBytes(
                table.ToString() + "startxref\n" + at.ToString(CultureInfo.InvariantCulture) + text.Substring(numberEnd)
            );
            var output = new byte[at + tail.Length];
            Array.Copy(pdf, output, entries[0].Offset);
            at = entries[0].Offset;

            foreach (Entry entry in entries)
            {
                if (replaced.TryGetValue(entry.Number, out byte[] bytes))
                {
                    Array.Copy(bytes, 0, output, at, bytes.Length);
                    at += bytes.Length;
                }
                else
                {
                    Array.Copy(pdf, entry.Offset, output, at, entry.End - entry.Offset);
                    at += entry.End - entry.Offset;
                }
            }

            Array.Copy(tail, 0, output, at, tail.Length);
            return output;
        }

        /// <summary>The place of the last <paramref name="word"/> (ASCII) in the bytes; -1 where there is none.</summary>
        private static int LastIndexOf(byte[] data, string word)
        {
            for (int at = data.Length - word.Length; at >= 0; at--)
            {
                if (StartsWith(data, at, word))
                {
                    return at;
                }
            }

            return -1;
        }

        /// <summary>Whether the bytes at <paramref name="at"/> are the <paramref name="word"/> (ASCII).</summary>
        private static bool StartsWith(byte[] data, int at, string word)
        {
            if (at < 0 || at > data.Length - word.Length)
            {
                return false;
            }

            for (int i = 0; i < word.Length; i++)
            {
                if (data[at + i] != word[i])
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// The object as far as its dictionary and the <c>stream</c> that follows it (with the line end after it), as text; the
        /// whole object where it has no stream. The data of a stream is not made text: a plot of 288 000 items has one of 144 MB.
        /// </summary>
        private static string Head(byte[] pdf, Entry entry)
        {
            int length = entry.End - entry.Offset;

            for (int window = 512; ; window *= 2)
            {
                int take = Math.Min(window, length);
                string text = Latin.GetString(pdf, entry.Offset, take);
                int stream = CadPdfOutline.FindStreamKeyword(text);

                if (stream >= 0)
                {
                    return text.Substring(0, Math.Min(text.Length, stream + "stream".Length + 2));
                }

                if (take == length)
                {
                    return text;
                }
            }
        }

        /// <summary>
        /// Reads the cross-reference table that <c>startxref</c> points at: one section, as SkiaSharp writes it, each entry 20
        /// bytes. The entries returned are those in use, in the order their objects lie in the file, each object ending where the
        /// next begins. Only the end of the file from the table on is made text, one byte before it so that the table is not at
        /// nought: <paramref name="text"/> is that, and <paramref name="xref"/>, <paramref name="startxref"/>, <paramref name="numberEnd"/>
        /// and the <see cref="Entry.Line"/> of the entries are places in it.
        /// </summary>
        private static bool Table(
            byte[] pdf,
            int startxrefAt,
            out string text,
            out int xref,
            out int startxref,
            out List<Entry> entries,
            out int numberEnd
        )
        {
            entries = new List<Entry>();
            text = null;
            xref = 0;
            startxref = 0;
            numberEnd = 0;
            int numberStart = startxrefAt + "startxref".Length;
            int end = numberStart;

            while (end < pdf.Length && char.IsWhiteSpace((char)pdf[end]))
            {
                end++;
            }

            while (end < pdf.Length && pdf[end] >= (byte)'0' && pdf[end] <= (byte)'9')
            {
                end++;
            }

            if (
                !int.TryParse(
                    Latin.GetString(pdf, numberStart, end - numberStart).Trim(),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out int table
                )
                || table <= 0
                || table >= startxrefAt
            )
            {
                return false;
            }

            int shift = table - 1;
            text = Latin.GetString(pdf, shift, pdf.Length - shift);
            xref = 1;
            startxref = startxrefAt - shift;
            numberEnd = end - shift;
            var raw = new List<CadPdfOutline.XrefEntry>();

            if (!CadPdfOutline.TryReadXref(text, xref, startxref, raw, singleSection: true))
            {
                return false;
            }

            foreach (CadPdfOutline.XrefEntry item in raw)
            {
                if (item.InUse)
                {
                    entries.Add(
                        new Entry
                        {
                            Number = item.Number,
                            Line = item.Line,
                            Offset = item.Offset,
                        }
                    );
                }
            }

            if (entries.Count == 0)
            {
                return false;
            }

            entries.Sort(
                (a, b) =>
                {
                    int c = a.Offset.CompareTo(b.Offset);
                    return c != 0 ? c : a.Number.CompareTo(b.Number);
                }
            );

            for (int i = 0; i < entries.Count; i++)
            {
                entries[i].End = i + 1 < entries.Count ? entries[i + 1].Offset : table;

                string opening = entries[i].Number.ToString(CultureInfo.InvariantCulture) + " 0 obj";

                if (
                    entries[i].Offset <= 0
                    || entries[i].End <= entries[i].Offset
                    || entries[i].End > table
                    || !StartsWith(pdf, entries[i].Offset, opening)
                )
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>The TrueType fonts of the file, each as the four objects SkiaSharp writes for it.</summary>
        private static List<Face> Faces(Dictionary<int, string> bodies)
        {
            var faces = new List<Face>();
            var descriptors = new Dictionary<int, int>();
            var cids = new Dictionary<int, int>();

            foreach (KeyValuePair<int, string> body in bodies.OrderBy(b => b.Key))
            {
                string text = body.Value;
                Match file = Regex.Match(text, @"/Type /FontDescriptor[^>]*?/FontFile2 (\d+) 0 R");

                if (
                    file.Success
                    && Regex.IsMatch(text, @"/FontName\s+/[A-Z]{6}\+")
                    && int.TryParse(
                        file.Groups[1].Value,
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out int fileObj
                    )
                )
                {
                    descriptors[body.Key] = fileObj;
                }

                Match cid = Regex.Match(text, @"/FontDescriptor (\d+) 0 R");

                if (
                    cid.Success
                    && text.Contains("/Subtype /CIDFontType2")
                    && text.Contains("/CIDToGIDMap /Identity")
                    && text.Contains("/BaseFont /")
                    && int.TryParse(
                        cid.Groups[1].Value,
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out int descObj
                    )
                )
                {
                    cids[body.Key] = descObj;
                }
            }

            foreach (KeyValuePair<int, string> body in bodies.OrderBy(b => b.Key))
            {
                Match type0 = Regex.Match(body.Value, @"/DescendantFonts \[(\d+) 0 R\]");

                if (
                    !type0.Success
                    || !body.Value.Contains("/Subtype /Type0")
                    || !body.Value.Contains("/Encoding /Identity-H")
                    || !int.TryParse(
                        type0.Groups[1].Value,
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out int cidObj
                    )
                    || !cids.TryGetValue(cidObj, out int d)
                    || !descriptors.TryGetValue(d, out int file)
                    || !bodies.ContainsKey(file)
                )
                {
                    continue;
                }

                Match unicode = Regex.Match(body.Value, @"/ToUnicode (\d+) 0 R");
                int toUnicode = 0;

                if (
                    unicode.Success
                    && !int.TryParse(
                        unicode.Groups[1].Value,
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out toUnicode
                    )
                )
                {
                    toUnicode = 0;
                }

                faces.Add(
                    new Face
                    {
                        Type0 = body.Key,
                        CidFont = cidObj,
                        Descriptor = d,
                        File = file,
                        ToUnicode = toUnicode,
                    }
                );
            }

            return faces;
        }

        private const byte WhiteSpace = 1;
        private const byte Delimiter = 2;

        /// <summary>What each byte is to the reading of a PDF: a white space, a delimiter, or neither (part of a word).</summary>
        private static readonly byte[] Classes = ClassesOfBytes();

        private static byte[] ClassesOfBytes()
        {
            var classes = new byte[256];

            foreach (char ch in " \t\r\n\f\0")
            {
                classes[ch] = WhiteSpace;
            }

            foreach (char ch in "()<>[]{}/%")
            {
                classes[ch] = Delimiter;
            }

            return classes;
        }

        private static bool IsPdfWhitespace(byte ch) => Classes[ch] == WhiteSpace;

        private static bool IsPdfDelimiter(byte ch) => Classes[ch] == Delimiter;

        private static bool IsDigit(byte ch) => ch >= '0' && ch <= '9';

        private static void SkipComment(byte[] text, int end, ref int i)
        {
            while (i < end && text[i] != '\n' && text[i] != '\r')
            {
                i++;
            }
        }

        private static void SkipWhitespaceAndComments(byte[] text, int end, ref int i)
        {
            while (i < end)
            {
                if (IsPdfWhitespace(text[i]))
                {
                    i++;
                }
                else if (text[i] == '%')
                {
                    SkipComment(text, end, ref i);
                }
                else
                {
                    break;
                }
            }
        }

        private static void SkipLiteralString(byte[] text, int end, ref int i)
        {
            int parens = 1;
            i++;

            while (i < end && parens > 0)
            {
                if (text[i] == '\\')
                {
                    i += 2;
                    continue;
                }

                if (text[i] == '(')
                {
                    parens++;
                }
                else if (text[i] == ')')
                {
                    parens--;
                }

                i++;
            }
        }

        private static void SkipHexString(byte[] text, int end, ref int i)
        {
            i++;

            while (i < end && text[i] != '>')
            {
                i++;
            }

            if (i < end)
            {
                i++;
            }
        }

        private static void SkipBalancedDictionary(byte[] text, int end, ref int i)
        {
            int depth = 1;
            i += 2;

            while (i < end && depth > 0)
            {
                byte ch = text[i];

                if (ch == '(')
                {
                    SkipLiteralString(text, end, ref i);
                }
                else if (ch == '%')
                {
                    SkipComment(text, end, ref i);
                }
                else if (ch == '<' && i + 1 < end && text[i + 1] == '<')
                {
                    depth++;
                    i += 2;
                }
                else if (ch == '>' && i + 1 < end && text[i + 1] == '>')
                {
                    depth--;
                    i += 2;
                }
                else if (ch == '<')
                {
                    SkipHexString(text, end, ref i);
                }
                else
                {
                    i++;
                }
            }
        }

        /// <summary>Moves past the bytes of a name or a word, up to a white space or a delimiter; the place they began.</summary>
        private static int SkipRegular(byte[] text, int end, ref int i)
        {
            int start = i;

            while (i < end && Classes[text[i]] == 0)
            {
                i++;
            }

            return start;
        }

        private static string ReadPdfName(byte[] text, int end, ref int i)
        {
            i++;
            int start = SkipRegular(text, end, ref i);
            return Latin.GetString(text, start, i - start);
        }

        private static string ReadRegularToken(byte[] text, int end, ref int i)
        {
            int start = SkipRegular(text, end, ref i);
            return Latin.GetString(text, start, i - start);
        }

        private static bool TryReadIndirectRef(byte[] text, int end, ref int i, out int number)
        {
            int saved = i;
            number = 0;
            SkipWhitespaceAndComments(text, end, ref i);

            if (i >= end || !IsDigit(text[i]))
            {
                i = saved;
                return false;
            }

            string first = ReadRegularToken(text, end, ref i);
            SkipWhitespaceAndComments(text, end, ref i);

            if (i >= end || !IsDigit(text[i]))
            {
                i = saved;
                return false;
            }

            string generation = ReadRegularToken(text, end, ref i);
            SkipWhitespaceAndComments(text, end, ref i);

            if (
                i >= end
                || text[i] != 'R'
                || (i + 1 < end && !IsPdfWhitespace(text[i + 1]) && !IsPdfDelimiter(text[i + 1]))
                || generation != "0"
                || !int.TryParse(first, NumberStyles.None, CultureInfo.InvariantCulture, out number)
            )
            {
                i = saved;
                return false;
            }

            i++;
            return true;
        }

        /// <summary>Reads top-level <c>/Name N 0 R</c> entries from a balanced PDF <c>&lt;&lt; ... &gt;&gt;</c> font dictionary.</summary>
        private static bool ReadFontDictionary(byte[] text, int end, ref int i, Dictionary<string, int> names)
        {
            if (i + 1 >= end || text[i] != '<' || text[i + 1] != '<')
            {
                return false;
            }

            i += 2;

            while (i < end)
            {
                SkipWhitespaceAndComments(text, end, ref i);

                if (i >= end)
                {
                    return false;
                }

                if (text[i] == '>' && i + 1 < end && text[i + 1] == '>')
                {
                    i += 2;
                    return true;
                }

                if (text[i] != '/')
                {
                    return false;
                }

                string key = ReadPdfName(text, end, ref i);
                SkipWhitespaceAndComments(text, end, ref i);

                if (TryReadIndirectRef(text, end, ref i, out int number))
                {
                    if (names.TryGetValue(key, out int was) && was != number)
                    {
                        return false;
                    }

                    names[key] = number;
                }
                else if (i + 1 < end && text[i] == '<' && text[i + 1] == '<')
                {
                    SkipBalancedDictionary(text, end, ref i);
                }
                else if (i < end && text[i] == '(')
                {
                    SkipLiteralString(text, end, ref i);
                }
                else if (i < end && text[i] == '<')
                {
                    SkipHexString(text, end, ref i);
                }
                else if (i < end && text[i] == '[')
                {
                    int depth = 1;
                    i++;

                    while (i < end && depth > 0)
                    {
                        if (text[i] == '(')
                        {
                            SkipLiteralString(text, end, ref i);
                        }
                        else if (text[i] == '%')
                        {
                            SkipComment(text, end, ref i);
                        }
                        else if (text[i] == '[')
                        {
                            depth++;
                            i++;
                        }
                        else if (text[i] == ']')
                        {
                            depth--;
                            i++;
                        }
                        else
                        {
                            i++;
                        }
                    }
                }
                else if (i < end && text[i] == '/')
                {
                    ReadPdfName(text, end, ref i);
                }
                else if (i < end)
                {
                    ReadRegularToken(text, end, ref i);
                }
            }

            return false;
        }

        /// <summary>The object each font resource name of the file stands for; null where one name stands for two objects or an indirect font dictionary cannot be read.</summary>
        private static Dictionary<string, int> FontNames(Dictionary<int, string> bodies)
        {
            var names = new Dictionary<string, int>(StringComparer.Ordinal);

            foreach (KeyValuePair<int, string> body in bodies.OrderBy(b => b.Key))
            {
                byte[] dict = Latin.GetBytes(dictionaryOf(body.Value));
                int i = 0;
                bool afterType = false;

                while (i < dict.Length)
                {
                    SkipWhitespaceAndComments(dict, dict.Length, ref i);

                    if (i >= dict.Length)
                    {
                        break;
                    }

                    byte ch = dict[i];

                    if (ch == '(')
                    {
                        SkipLiteralString(dict, dict.Length, ref i);
                        afterType = false;
                        continue;
                    }

                    if (ch == '<')
                    {
                        if (i + 1 < dict.Length && dict[i + 1] == '<')
                        {
                            i += 2;
                        }
                        else
                        {
                            SkipHexString(dict, dict.Length, ref i);
                        }

                        afterType = false;
                        continue;
                    }

                    if (ch == '/')
                    {
                        string key = ReadPdfName(dict, dict.Length, ref i);

                        if (!afterType && key == "Font")
                        {
                            SkipWhitespaceAndComments(dict, dict.Length, ref i);

                            if (i + 1 < dict.Length && dict[i] == '<' && dict[i + 1] == '<')
                            {
                                if (!ReadFontDictionary(dict, dict.Length, ref i, names))
                                {
                                    return null;
                                }
                            }
                            else if (TryReadIndirectRef(dict, dict.Length, ref i, out int fontDictObj))
                            {
                                if (!bodies.TryGetValue(fontDictObj, out string refBody))
                                {
                                    return null;
                                }

                                string refText = dictionaryOf(refBody);
                                int dictAt = refText.IndexOf("<<", StringComparison.Ordinal);
                                byte[] refDict = Latin.GetBytes(refText);

                                if (dictAt < 0 || !ReadFontDictionary(refDict, refDict.Length, ref dictAt, names))
                                {
                                    return null;
                                }
                            }

                            afterType = false;
                            continue;
                        }

                        afterType = key == "Type";
                        continue;
                    }

                    if (IsPdfDelimiter(ch))
                    {
                        i++;
                    }
                    else
                    {
                        ReadRegularToken(dict, dict.Length, ref i);
                    }

                    afterType = false;
                }
            }

            return names;

            string dictionaryOf(string body)
            {
                int stream = CadPdfOutline.FindStreamKeyword(body);
                return stream < 0 ? body : body.Substring(0, stream);
            }
        }

        private enum TokenKind
        {
            Other,
            Name,
            Number,
            Hex,
            Literal,
            Array,
        }

        /// <summary>One operand of the content: its kind and, for a name or a hex string, where its bytes lie in the block; for an array, which of the ranges of the reading are its hex strings.</summary>
        private struct ContentOperand
        {
            public TokenKind Kind;
            public int Start;
            public int End;
            public int FirstRange;
            public int LastRange;
            public bool HasLiteral;
        }

        private static bool IsPdfNumber(byte[] token, int start, int end)
        {
            if (start >= end)
            {
                return false;
            }

            int first = token[start] == '+' || token[start] == '-' ? start + 1 : start;

            if (first >= end)
            {
                return false;
            }

            bool hasDigit = false;
            bool hasDot = false;

            for (int i = first; i < end; i++)
            {
                byte ch = token[i];

                if (ch >= '0' && ch <= '9')
                {
                    hasDigit = true;
                }
                else if (ch == '.' && !hasDot)
                {
                    hasDot = true;
                }
                else
                {
                    return false;
                }
            }

            return hasDigit;
        }

        /// <summary>Whether the bytes from <paramref name="start"/> up to <paramref name="end"/> are the <paramref name="word"/> (ASCII).</summary>
        private static bool Is(byte[] token, int start, int end, string word)
        {
            if (end - start != word.Length)
            {
                return false;
            }

            for (int i = 0; i < word.Length; i++)
            {
                if (token[start + i] != word[i])
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// An array of the content: whether it holds a string in brackets, and where its hex strings lie, put at the end of
        /// <paramref name="ranges"/> as the first and the last byte of each.
        /// </summary>
        private static ContentOperand ReadArrayOperand(byte[] content, int end, ref int i, List<int> ranges)
        {
            int first = ranges.Count;
            bool hasLiteral = false;
            int depth = 1;
            i++;

            while (i < end && depth > 0)
            {
                byte ch = content[i];

                if (ch == '(')
                {
                    if (depth == 1)
                    {
                        hasLiteral = true;
                    }

                    SkipLiteralString(content, end, ref i);
                }
                else if (ch == '%')
                {
                    SkipComment(content, end, ref i);
                }
                else if (ch == '<')
                {
                    if (i + 1 < end && content[i + 1] == '<')
                    {
                        SkipBalancedDictionary(content, end, ref i);
                    }
                    else
                    {
                        int start = i + 1;
                        SkipHexString(content, end, ref i);
                        int stop = i > start && content[i - 1] == '>' ? i - 1 : i;

                        if (depth == 1)
                        {
                            ranges.Add(start);
                            ranges.Add(stop);
                        }
                    }
                }
                else if (ch == '[')
                {
                    depth++;
                    i++;
                }
                else if (ch == ']')
                {
                    depth--;
                    i++;
                }
                else
                {
                    i++;
                }
            }

            return new ContentOperand
            {
                Kind = TokenKind.Array,
                FirstRange = first,
                LastRange = ranges.Count,
                HasLiteral = hasLiteral,
            };
        }

        private static int HexValue(byte ch) => ch <= '9' ? ch - '0' : (ch | 0x20) - 'a' + 10;

        /// <summary>
        /// The glyphs of a hex string of two-byte codes, white space among its digits left out, added to the face it is shown
        /// in, or to every face where no font was set. False where a character is no hex digit or the digits are not of whole
        /// codes.
        /// </summary>
        private static bool AddHexGlyphs(byte[] content, int start, int end, bool set, Face current, List<Face> faces)
        {
            int digits = 0;

            for (int i = start; i < end; i++)
            {
                byte ch = content[i];

                if (IsPdfWhitespace(ch))
                {
                    continue;
                }

                if ((ch >= '0' && ch <= '9') || (ch >= 'A' && ch <= 'F') || (ch >= 'a' && ch <= 'f'))
                {
                    digits++;
                }
                else
                {
                    return false;
                }
            }

            if (digits % 4 != 0)
            {
                return false;
            }

            int glyph = 0;
            int count = 0;

            for (int i = start; i < end; i++)
            {
                byte ch = content[i];

                if (IsPdfWhitespace(ch))
                {
                    continue;
                }

                glyph = (glyph << 4) | HexValue(ch);

                if (++count < 4)
                {
                    continue;
                }

                if (!set)
                {
                    foreach (Face every in faces)
                    {
                        every.Glyphs.Add(glyph);
                    }
                }
                else
                {
                    current.Glyphs.Add(glyph);
                }

                glyph = 0;
                count = 0;
            }

            return true;
        }

        /// <summary>
        /// The reading of the content of one page, a block of it at a time: adds to each face the glyphs the content shows in
        /// it, as <see cref="Shown"/> says.
        /// </summary>
        private sealed class ContentScan
        {
            private readonly Dictionary<string, int> _names;
            private readonly Dictionary<int, Face> _byType0;
            private readonly List<Face> _faces;
            private readonly Stack<(bool Set, Face Current)> _saved = new Stack<(bool Set, Face Current)>();
            private readonly List<int> _ranges = new List<int>();
            private ContentOperand _before;
            private ContentOperand _after;
            private int _operands;
            private Face _current;
            private bool _set;

            public ContentScan(Dictionary<string, int> names, Dictionary<int, Face> byType0, List<Face> faces)
            {
                _names = names;
                _byType0 = byType0;
                _faces = faces;
            }

            /// <summary>Takes an operand; of those before an operator only the last two are ever looked at.</summary>
            private void Push(ContentOperand operand)
            {
                _before = _after;
                _after = operand;
                _operands++;
            }

            private void Clear()
            {
                _operands = 0;
                _ranges.Clear();
            }

            /// <summary>
            /// Reads the operators of a block. A word that ends where the block does, and the operands before the operator not
            /// yet read, are left for the next block, which begins at <paramref name="consumed"/>; at the last block all is read.
            /// </summary>
            /// <param name="content">The block.</param>
            /// <param name="length">The bytes of it that are content.</param>
            /// <param name="last">Whether no more content follows.</param>
            /// <param name="consumed">The bytes of the block whose operators are done.</param>
            /// <returns>False where a string is not of two-byte codes or a font name is not resolved.</returns>
            public bool Feed(byte[] content, int length, bool last, out int consumed)
            {
                consumed = 0;
                Clear();
                int i = 0;

                while (i < length)
                {
                    SkipWhitespaceAndComments(content, length, ref i);

                    if (i >= length)
                    {
                        break;
                    }

                    byte ch = content[i];

                    if (ch == '(')
                    {
                        SkipLiteralString(content, length, ref i);
                        Push(new ContentOperand { Kind = TokenKind.Literal });
                        continue;
                    }

                    if (ch == '<')
                    {
                        if (i + 1 < length && content[i + 1] == '<')
                        {
                            SkipBalancedDictionary(content, length, ref i);
                            Push(new ContentOperand { Kind = TokenKind.Other });
                        }
                        else
                        {
                            int start = i + 1;
                            SkipHexString(content, length, ref i);
                            int stop = i > start && content[i - 1] == '>' ? i - 1 : i;
                            Push(
                                new ContentOperand
                                {
                                    Kind = TokenKind.Hex,
                                    Start = start,
                                    End = stop,
                                }
                            );
                        }

                        continue;
                    }

                    if (ch == '[')
                    {
                        Push(ReadArrayOperand(content, length, ref i, _ranges));
                        continue;
                    }

                    if (ch == '/')
                    {
                        i++;
                        int start = SkipRegular(content, length, ref i);
                        Push(
                            new ContentOperand
                            {
                                Kind = TokenKind.Name,
                                Start = start,
                                End = i,
                            }
                        );
                        continue;
                    }

                    if (IsPdfDelimiter(ch))
                    {
                        i++;
                        Clear();
                        continue;
                    }

                    int from = SkipRegular(content, length, ref i);
                    byte first = content[from];

                    // A number begins with a digit, a sign or a point; the words true, false and null with their own letter.
                    if (
                        (IsDigit(first) || first == '+' || first == '-' || first == '.')
                        && IsPdfNumber(content, from, i)
                    )
                    {
                        Push(new ContentOperand { Kind = TokenKind.Number });
                        continue;
                    }

                    if (
                        (first == 't' && Is(content, from, i, "true"))
                        || (first == 'f' && Is(content, from, i, "false"))
                        || (first == 'n' && Is(content, from, i, "null"))
                    )
                    {
                        Push(new ContentOperand { Kind = TokenKind.Other });
                        continue;
                    }

                    if (i >= length && !last)
                    {
                        // The word may go on in the next block.
                        break;
                    }

                    if (!Operator(content, from, i))
                    {
                        return false;
                    }

                    Clear();
                    consumed = i;
                }

                if (last)
                {
                    consumed = length;
                }

                return true;
            }

            private bool Operator(byte[] content, int from, int to)
            {
                if (to - from > 2)
                {
                    return true;
                }

                if (Is(content, from, to, "q"))
                {
                    _saved.Push((_set, _current));
                }
                else if (Is(content, from, to, "Q"))
                {
                    if (_saved.Count > 0)
                    {
                        (_set, _current) = _saved.Pop();
                    }
                }
                else if (Is(content, from, to, "Tf"))
                {
                    if (_operands < 2 || _before.Kind != TokenKind.Name || _after.Kind != TokenKind.Number)
                    {
                        return false;
                    }

                    ContentOperand name = _before;
                    string fontName = Latin.GetString(content, name.Start, name.End - name.Start);

                    if (!_names.TryGetValue(fontName, out int number))
                    {
                        return false;
                    }

                    _set = true;
                    _current = _byType0.TryGetValue(number, out Face face) ? face : null;
                }
                else if (Is(content, from, to, "Tj") || Is(content, from, to, "'") || Is(content, from, to, "\""))
                {
                    if (!(_set && _current == null) && _operands >= 1)
                    {
                        ContentOperand shown = _after;

                        if (shown.Kind == TokenKind.Hex)
                        {
                            return AddHexGlyphs(content, shown.Start, shown.End, _set, _current, _faces);
                        }

                        if (shown.Kind == TokenKind.Literal)
                        {
                            return false;
                        }
                    }
                }
                else if (Is(content, from, to, "TJ"))
                {
                    if (!(_set && _current == null) && _operands >= 1)
                    {
                        ContentOperand shown = _after;

                        if (shown.Kind == TokenKind.Array)
                        {
                            if (shown.HasLiteral)
                            {
                                return false;
                            }

                            for (int r = shown.FirstRange; r < shown.LastRange; r += 2)
                            {
                                if (!AddHexGlyphs(content, _ranges[r], _ranges[r + 1], _set, _current, _faces))
                                {
                                    return false;
                                }
                            }
                        }
                    }
                }

                return true;
            }
        }

        /// <summary>
        /// Adds to each face the glyphs the content of the file shows in it: the strings of <c>Tj</c> and <c>TJ</c>, each of
        /// two-byte codes, shown in the font the last <c>Tf</c> before it sets. A string shown before any font is set is added to
        /// every face. False where a stream cannot be read, a font name is not resolved, or a string is not of two-byte codes.
        /// The content is read as it is inflated, a megabyte at a time, so that a page of 144 MB is never held whole.
        /// </summary>
        private static bool Shown(
            Dictionary<int, string> bodies,
            List<Entry> entries,
            byte[] pdf,
            List<Face> faces,
            Dictionary<string, int> names
        )
        {
            var byType0 = faces.ToDictionary(f => f.Type0);
            byte[] block = null;

            foreach (Entry entry in entries)
            {
                string head = bodies[entry.Number];
                int streamAt = CadPdfOutline.FindStreamKeyword(head);

                if (streamAt < 0)
                {
                    continue;
                }

                string dict = head.Substring(0, streamAt);

                if (dict.Contains("/Length1") || dict.Contains("/Subtype /Image"))
                {
                    continue;
                }

                if (!dict.Contains("/FlateDecode") && dict.Contains("/Filter"))
                {
                    return false;
                }

                if (!Locate(head, entry, pdf, out int start, out int size, out bool flate))
                {
                    return false;
                }

                block = block ?? new byte[BlockSize];
                var scan = new ContentScan(names, byType0, faces);
                int have = 0;
                bool last = false;

                try
                {
                    using (
                        Stream source = flate
                            ? new DeflateStream(
                                new MemoryStream(pdf, entry.Offset + start + 2, size - 2, false),
                                CompressionMode.Decompress
                            )
                            : new MemoryStream(pdf, entry.Offset + start, size, false)
                    )
                    {
                        while (!last)
                        {
                            while (have < block.Length)
                            {
                                int read = source.Read(block, have, block.Length - have);

                                if (read <= 0)
                                {
                                    last = true;
                                    break;
                                }

                                have += read;
                            }

                            if (!scan.Feed(block, have, last, out int consumed))
                            {
                                return false;
                            }

                            if (!last)
                            {
                                // What is not done begins the next block; the block is made twice as long where that is half of it.
                                have -= consumed;
                                Buffer.BlockCopy(block, consumed, block, 0, have);

                                if (have > block.Length / 2)
                                {
                                    Array.Resize(ref block, block.Length * 2);
                                }
                            }
                        }
                    }
                }
                catch (InvalidDataException)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>The codes a ToUnicode map reads: the sources of its <c>bfchar</c> pairs and the whole of its <c>bfrange</c> ranges.</summary>
        private static IEnumerable<int> Codes(string cmap)
        {
            foreach (Match section in Regex.Matches(cmap, @"beginbfchar(.*?)endbfchar", RegexOptions.Singleline))
            {
                foreach (Match pair in Regex.Matches(section.Groups[1].Value, @"<([0-9A-Fa-f]+)>\s*<[0-9A-Fa-f]+>"))
                {
                    if (
                        !int.TryParse(
                            pair.Groups[1].Value,
                            NumberStyles.AllowHexSpecifier,
                            CultureInfo.InvariantCulture,
                            out int code
                        )
                        || code < 0
                        || code > 0xFFFF
                    )
                    {
                        throw new InvalidDataException("A bfchar code lies outside the 16-bit glyph range."); // not translated: a name written into the drawing, or of an edit
                    }

                    yield return code;
                }
            }

            foreach (Match section in Regex.Matches(cmap, @"beginbfrange(.*?)endbfrange", RegexOptions.Singleline))
            {
                foreach (
                    Match range in Regex.Matches(
                        section.Groups[1].Value,
                        @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*(?:<[0-9A-Fa-f]+>|\[[^\]]*\])"
                    )
                )
                {
                    if (
                        !int.TryParse(
                            range.Groups[1].Value,
                            NumberStyles.AllowHexSpecifier,
                            CultureInfo.InvariantCulture,
                            out int low
                        )
                        || !int.TryParse(
                            range.Groups[2].Value,
                            NumberStyles.AllowHexSpecifier,
                            CultureInfo.InvariantCulture,
                            out int high
                        )
                        || low < 0
                        || high < low
                        || low > 0xFFFF
                    )
                    {
                        throw new InvalidDataException("A bfrange lies outside the 16-bit glyph range."); // not translated: a name written into the drawing, or of an edit
                    }

                    high = Math.Min(high, 0xFFFF);

                    for (int code = low; code <= high; code++)
                    {
                        yield return code;
                    }
                }
            }
        }

        /// <summary>
        /// Where the data of the stream of an object lies in the file, and whether it is deflated; false where it cannot be read:
        /// no length, a length that runs past the object, a filter other than FlateDecode, or a deflate header that is not one.
        /// </summary>
        /// <param name="head">The object as far as <see cref="Head"/> reads it.</param>
        /// <param name="entry">The object.</param>
        /// <param name="pdf">The file.</param>
        /// <param name="start">The first byte of the data, from the start of the object.</param>
        /// <param name="size">The bytes of the data as the file holds them.</param>
        /// <param name="flate">Whether the data is deflated.</param>
        private static bool Locate(string head, Entry entry, byte[] pdf, out int start, out int size, out bool flate)
        {
            start = 0;
            size = 0;
            flate = false;
            int marker = CadPdfOutline.FindStreamKeyword(head);

            if (marker < 0)
            {
                return false;
            }

            string dict = head.Substring(0, marker);
            Match length = Regex.Match(dict, @"/Length\s+(\d+)(?!\s+\d+\s+R)");

            if (
                !length.Success
                || !int.TryParse(length.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out size)
                || size < 0
            )
            {
                return false;
            }

            start = marker + "stream".Length;

            if (start >= head.Length)
            {
                return false;
            }

            if (head[start] == '\r')
            {
                if (start + 1 >= head.Length || head[start + 1] != '\n')
                {
                    return false;
                }

                start += 2;
            }
            else if (head[start] == '\n')
            {
                start += 1;
            }
            else
            {
                return false;
            }

            if (size > entry.End - entry.Offset - start || entry.Offset + start > pdf.Length - size)
            {
                return false;
            }

            flate = dict.Contains("/FlateDecode");

            if (!flate)
            {
                return !dict.Contains("/Filter");
            }

            return size >= 3 && (pdf[entry.Offset + start] & 0x0F) == 8;
        }

        /// <summary>The data of the stream of an object, inflated where its filter is FlateDecode; null where it cannot be read.</summary>
        private static byte[] Stream(
            Dictionary<int, string> bodies,
            int number,
            byte[] pdf,
            Dictionary<int, Entry> byNumber
        )
        {
            if (!bodies.TryGetValue(number, out string head))
            {
                return null;
            }

            Entry entry = byNumber[number];

            if (!Locate(head, entry, pdf, out int start, out int size, out bool flate))
            {
                return null;
            }

            if (!flate)
            {
                byte[] data = new byte[size];
                Array.Copy(pdf, entry.Offset + start, data, 0, size);
                return data;
            }

            using (var input = new MemoryStream(pdf, entry.Offset + start + 2, size - 2, false))
            using (var inflate = new DeflateStream(input, CompressionMode.Decompress))
            using (var output = new MemoryStream())
            {
                try
                {
                    inflate.CopyTo(output);
                }
                catch (InvalidDataException)
                {
                    return null;
                }

                return output.ToArray();
            }
        }

        /// <summary>The object of a font file with the data given, in the layout SkiaSharp writes it, the data deflated.</summary>
        private static byte[] FontObject(string was, byte[] font)
        {
            int marker = CadPdfOutline.FindStreamKeyword(was);

            if (marker < 0)
            {
                throw new InvalidDataException("A font file object has no stream."); // not translated: a name written into the drawing, or of an edit
            }

            byte[] packed = Deflated(font);
            string head = Regex.Replace(
                Regex.Replace(
                    was.Substring(0, marker),
                    @"/Length1\s+\d+",
                    "/Length1 " + font.Length.ToString(CultureInfo.InvariantCulture)
                ),
                @"/Length\s+\d+",
                "/Length " + packed.Length.ToString(CultureInfo.InvariantCulture) // not translated: a name written into the drawing, or of an edit
            );

            if (!head.Contains("/FlateDecode"))
            {
                int close = head.LastIndexOf(">>", StringComparison.Ordinal);

                if (close < 0)
                {
                    throw new InvalidDataException("A font file object has no dictionary."); // not translated: a name written into the drawing, or of an edit
                }

                head = head.Insert(close, " /Filter /FlateDecode ");
            }

            using (var output = new MemoryStream())
            {
                byte[] first = Latin.GetBytes(head + "stream\n");
                output.Write(first, 0, first.Length);
                output.Write(packed, 0, packed.Length);
                byte[] last = Latin.GetBytes("\nendstream\nendobj\n");
                output.Write(last, 0, last.Length);
                return output.ToArray();
            }
        }

        /// <summary>The data as a zlib stream: its two-byte header, the deflated bytes, and the Adler-32 sum.</summary>
        private static byte[] Deflated(byte[] data)
        {
            using (var output = new MemoryStream())
            {
                output.WriteByte(0x78);
                output.WriteByte(0xDA);

                using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, true))
                {
                    deflate.Write(data, 0, data.Length);
                }

                uint a = 1;
                uint b = 0;

                foreach (byte value in data)
                {
                    a = (a + value) % 65521;
                    b = (b + a) % 65521;
                }

                uint adler = (b << 16) | a;
                output.WriteByte((byte)(adler >> 24));
                output.WriteByte((byte)(adler >> 16));
                output.WriteByte((byte)(adler >> 8));
                output.WriteByte((byte)adler);
                return output.ToArray();
            }
        }

        /// <summary>
        /// Six capitals made from the font that is kept, the tag of a subset; one not yet in <paramref name="taken"/>, which
        /// records it.
        /// </summary>
        private static string TagOf(byte[] font, HashSet<string> taken)
        {
            uint hash = 2166136261;

            foreach (byte value in font)
            {
                hash = (hash ^ value) * 16777619;
            }

            while (true)
            {
                var tag = new char[6];
                uint rest = hash % 308915776u;

                for (int i = 5; i >= 0; i--)
                {
                    tag[i] = (char)('A' + rest % 26);
                    rest /= 26;
                }

                string text = new string(tag);

                if (taken.Add(text))
                {
                    return text;
                }

                hash++;
            }
        }

        /// <summary>
        /// A TrueType font cut to the glyphs given, with those that the composite glyphs among them are made of. The glyphs keep
        /// their numbers: the others are empty, and the font ends after the last that is kept. Of a collection (a .ttc, as
        /// SkiaSharp embeds the faces of MS Gothic, SimSun and Microsoft YaHei) the face named is cut and written as a font of
        /// its own.
        /// </summary>
        /// <param name="font">The font file, of glyf outlines (<c>0x00010000</c> or <c>true</c>), or a collection of them (<c>ttcf</c>).</param>
        /// <param name="glyphs">The numbers of the glyphs to keep; glyph 0 is always kept, a number the font has not is ignored.</param>
        /// <param name="name">The PostScript name of the face to cut from a collection (<c>MicrosoftYaHei</c>); not looked at for a font that is not one.</param>
        /// <returns>The font cut; null where it is not a TrueType font of outlines, its OS/2 table forbids subsetting (fsType bit 8), it is a collection without exactly one face of the name, or it is malformed.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the font or the glyphs are null.</exception>
        internal static byte[] TrueType(byte[] font, IEnumerable<ushort> glyphs, string name = null)
        {
            if (font == null)
            {
                throw new ArgumentNullException(nameof(font));
            }

            if (glyphs == null)
            {
                throw new ArgumentNullException(nameof(glyphs));
            }

            try
            {
                return Cut(font, glyphs, name);
            }
            catch (InvalidDataException)
            {
                return null;
            }
        }

        /// <summary>The place of the table directory of the face a collection holds under a PostScript name; -1 where no face or more than one has it.</summary>
        private static int FaceOf(byte[] font, string name)
        {
            int found = -1;

            if (string.IsNullOrEmpty(name) || font.Length < 16)
            {
                return -1;
            }

            uint faces = U32(font, 8);

            for (int i = 0; i < faces && i < 64; i++)
            {
                long faceOffset = U32(font, 12 + 4 * i);

                if (faceOffset > font.Length - 12)
                {
                    throw new InvalidDataException("A face directory lies beyond the font."); // not translated: a name written into the drawing, or of an edit
                }

                int face = (int)faceOffset;
                int count = U16(font, face + 4);

                if (faceOffset + 12 + 16L * count > font.Length)
                {
                    throw new InvalidDataException("A face table list lies beyond the font."); // not translated: a name written into the drawing, or of an edit
                }

                for (int t = 0; t < count; t++)
                {
                    int record = face + 12 + 16 * t;

                    if (Latin.GetString(font, record, 4) != "name")
                    {
                        continue;
                    }

                    long tableOffset = U32(font, record + 8);

                    if (tableOffset > font.Length - 6)
                    {
                        throw new InvalidDataException("A name table lies beyond the font."); // not translated: a name written into the drawing, or of an edit
                    }

                    int table = (int)tableOffset;
                    int records = U16(font, table + 2);
                    long strings = tableOffset + U16(font, table + 4);

                    if (strings > font.Length || tableOffset + 6 + 12L * records > font.Length)
                    {
                        throw new InvalidDataException("A name table directory lies beyond the font."); // not translated: a name written into the drawing, or of an edit
                    }

                    for (int r = 0; r < records; r++)
                    {
                        int at = table + 6 + 12 * r;

                        if (U16(font, at + 6) != 6)
                        {
                            continue;
                        }

                        int length = U16(font, at + 8);
                        long from = strings + U16(font, at + 10);

                        if (from < 0 || from + length > font.Length)
                        {
                            throw new InvalidDataException("A name lies beyond the font."); // not translated: a name written into the drawing, or of an edit
                        }

                        string text = (U16(font, at) == 1 ? Latin : Encoding.BigEndianUnicode).GetString(
                            font,
                            (int)from,
                            length
                        );

                        if (text.Replace(" ", string.Empty) == name)
                        {
                            if (found >= 0 && found != face)
                            {
                                return -1;
                            }

                            found = face;
                        }
                    }
                }
            }

            return found;
        }

        private static byte[] Cut(byte[] font, IEnumerable<ushort> wanted, string name)
        {
            if (font.Length < 12)
            {
                return null;
            }

            int directory = 0;

            if (U32(font, 0) == 0x74746366)
            {
                directory = FaceOf(font, name);

                if (directory < 0)
                {
                    return null;
                }
            }
            else if (U32(font, 0) != 0x00010000 && U32(font, 0) != 0x74727565)
            {
                return null;
            }

            var tables = new Dictionary<string, int[]>(StringComparer.Ordinal);
            int count = U16(font, directory + 4);

            if ((long)directory + 12 + 16L * count > font.Length)
            {
                throw new InvalidDataException("The font table directory lies beyond the font."); // not translated: a name written into the drawing, or of an edit
            }

            for (int i = 0; i < count; i++)
            {
                int record = directory + 12 + 16 * i;
                long offset = U32(font, record + 8);
                long length = U32(font, record + 12);

                if (offset + length > font.Length)
                {
                    throw new InvalidDataException("A table lies beyond the font."); // not translated: a name written into the drawing, or of an edit
                }

                tables[Latin.GetString(font, record, 4)] = new[] { (int)offset, (int)length };
            }

            foreach (string required in new[] { "head", "hhea", "maxp", "loca", "glyf", "hmtx" })
            {
                if (!tables.ContainsKey(required))
                {
                    return null;
                }
            }

            if (tables.TryGetValue("OS/2", out int[] os2) && os2[1] >= 10 && (U16(font, os2[0] + 8) & 0x0100) != 0)
            {
                return null;
            }

            int[] head = tables["head"];
            int[] hhea = tables["hhea"];
            int[] maxp = tables["maxp"];
            int[] loca = tables["loca"];
            int[] glyf = tables["glyf"];
            int[] hmtx = tables["hmtx"];

            if (head[1] < 54 || hhea[1] < 36 || maxp[1] < 6)
            {
                throw new InvalidDataException("A table is short."); // not translated: a name written into the drawing, or of an edit
            }

            int format = U16(font, head[0] + 50);
            int numGlyphs = U16(font, maxp[0] + 4);
            int metrics = U16(font, hhea[0] + 34);

            if (
                format > 1
                || numGlyphs == 0
                || metrics == 0
                || metrics > numGlyphs
                || loca[1] < (numGlyphs + 1) * (format == 0 ? 2 : 4)
                || hmtx[1] < metrics * 4 + (numGlyphs - metrics) * 2
            )
            {
                throw new InvalidDataException("The font's tables do not agree."); // not translated: a name written into the drawing, or of an edit
            }

            long Place(int glyph) => format == 0 ? U16(font, loca[0] + 2 * glyph) * 2L : U32(font, loca[0] + 4 * glyph);

            void Bounds(int glyph, out int start, out int end)
            {
                long from = Place(glyph);
                long to = Place(glyph + 1);

                if (from > to || to > glyf[1])
                {
                    throw new InvalidDataException("A glyph lies beyond the glyf table."); // not translated: a name written into the drawing, or of an edit
                }

                start = (int)from;
                end = (int)to;
            }

            // The glyphs kept: those asked for, and the parts of each composite among them.
            var kept = new bool[numGlyphs];
            var pending = new Stack<int>();
            kept[0] = true;
            pending.Push(0);

            foreach (ushort glyph in wanted)
            {
                if (glyph < numGlyphs && !kept[glyph])
                {
                    kept[glyph] = true;
                    pending.Push(glyph);
                }
            }

            while (pending.Count > 0)
            {
                Bounds(pending.Pop(), out int start, out int end);

                if (end == start)
                {
                    continue;
                }

                if (end - start < 10)
                {
                    throw new InvalidDataException("A glyph is short."); // not translated: a name written into the drawing, or of an edit
                }

                if ((short)U16(font, glyf[0] + start) >= 0)
                {
                    continue;
                }

                int at = start + 10;
                int flags;

                do
                {
                    if (at + 4 > end)
                    {
                        throw new InvalidDataException("A composite glyph ends early."); // not translated: a name written into the drawing, or of an edit
                    }

                    flags = U16(font, glyf[0] + at);
                    int part = U16(font, glyf[0] + at + 2);

                    if (part >= numGlyphs)
                    {
                        throw new InvalidDataException("A composite glyph names a glyph the font has not."); // not translated: a name written into the drawing, or of an edit
                    }

                    if (!kept[part])
                    {
                        kept[part] = true;
                        pending.Push(part);
                    }

                    at += 4 + ((flags & 0x0001) != 0 ? 4 : 2);
                    at +=
                        (flags & 0x0008) != 0 ? 2
                        : (flags & 0x0040) != 0 ? 4
                        : (flags & 0x0080) != 0 ? 8
                        : 0;
                } while ((flags & 0x0020) != 0);
            }

            int last = Array.LastIndexOf(kept, true);
            int newCount = last + 1;

            // glyf and loca (long form) of the glyphs kept, each on a four-byte boundary.
            var newGlyf = new MemoryStream();
            var newLoca = new byte[(newCount + 1) * 4];

            for (int g = 0; g < newCount; g++)
            {
                Put32(newLoca, 4 * g, (uint)newGlyf.Length);

                if (kept[g])
                {
                    Bounds(g, out int start, out int end);
                    newGlyf.Write(font, glyf[0] + start, end - start);

                    while (newGlyf.Length % 4 != 0)
                    {
                        newGlyf.WriteByte(0);
                    }
                }
            }

            Put32(newLoca, 4 * newCount, (uint)newGlyf.Length);

            // hmtx: the metrics of the glyphs kept, the others zero, the last long metric whole where glyphs follow it that
            // share its advance.
            int newMetrics = Math.Min(metrics, newCount);
            var newHmtx = new byte[newMetrics * 4 + (newCount - newMetrics) * 2];

            for (int g = 0; g < newMetrics; g++)
            {
                if (kept[g] || (g == newMetrics - 1 && newCount > newMetrics))
                {
                    Array.Copy(font, hmtx[0] + 4 * g, newHmtx, 4 * g, 4);
                }
            }

            for (int g = newMetrics; g < newCount; g++)
            {
                if (kept[g])
                {
                    Array.Copy(
                        font,
                        hmtx[0] + metrics * 4 + (g - metrics) * 2,
                        newHmtx,
                        newMetrics * 4 + (g - newMetrics) * 2,
                        2
                    );
                }
            }

            byte[] Copy(int[] table)
            {
                var copy = new byte[table[1]];
                Array.Copy(font, table[0], copy, 0, table[1]);
                return copy;
            }

            byte[] newHead = Copy(head);
            newHead[8] = newHead[9] = newHead[10] = newHead[11] = 0;
            newHead[50] = 0;
            newHead[51] = 1;
            byte[] newHhea = Copy(hhea);
            newHhea[34] = (byte)(newMetrics >> 8);
            newHhea[35] = (byte)newMetrics;
            byte[] newMaxp = Copy(maxp);
            newMaxp[4] = (byte)(newCount >> 8);
            newMaxp[5] = (byte)newCount;

            var parts = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["glyf"] = newGlyf.ToArray(),
                ["head"] = newHead,
                ["hhea"] = newHhea,
                ["hmtx"] = newHmtx,
                ["loca"] = newLoca,
                ["maxp"] = newMaxp,
            };

            foreach (string optional in new[] { "cvt ", "fpgm", "prep" })
            {
                if (tables.TryGetValue(optional, out int[] table))
                {
                    parts[optional] = Copy(table);
                }
            }

            return Assembled(parts);
        }

        /// <summary>A font file of the tables given: the directory, each table on a four-byte boundary, the checksums, the file's own in the head table.</summary>
        private static byte[] Assembled(SortedDictionary<string, byte[]> parts)
        {
            int n = parts.Count;
            int power = 1;
            int selector = 0;

            while (power * 2 <= n)
            {
                power *= 2;
                selector++;
            }

            int size = 12 + 16 * n;

            foreach (byte[] data in parts.Values)
            {
                size += (data.Length + 3) & ~3;
            }

            var file = new byte[size];
            Put32(file, 0, 0x00010000);
            file[4] = (byte)(n >> 8);
            file[5] = (byte)n;
            file[6] = (byte)((power * 16) >> 8);
            file[7] = (byte)(power * 16);
            file[8] = (byte)(selector >> 8);
            file[9] = (byte)selector;
            file[10] = (byte)((n * 16 - power * 16) >> 8);
            file[11] = (byte)(n * 16 - power * 16);

            int record = 12;
            int at = 12 + 16 * n;
            int headAt = 0;

            foreach (KeyValuePair<string, byte[]> part in parts)
            {
                Latin.GetBytes(part.Key).CopyTo(file, record);
                Put32(file, record + 4, Sum(part.Value));
                Put32(file, record + 8, (uint)at);
                Put32(file, record + 12, (uint)part.Value.Length);
                part.Value.CopyTo(file, at);

                if (part.Key == "head")
                {
                    headAt = at;
                }

                record += 16;
                at += (part.Value.Length + 3) & ~3;
            }

            Put32(file, headAt + 8, 0xB1B0AFBA - Sum(file));
            return file;
        }

        private static uint Sum(byte[] data)
        {
            uint sum = 0;

            for (int i = 0; i < data.Length; i += 4)
            {
                uint word = 0;

                for (int k = 0; k < 4; k++)
                {
                    word = (word << 8) | (i + k < data.Length ? data[i + k] : (uint)0);
                }

                sum += word;
            }

            return sum;
        }

        private static int U16(byte[] data, int at)
        {
            if (at < 0 || at + 2 > data.Length)
            {
                throw new InvalidDataException("A read lies beyond the font."); // not translated: a name written into the drawing, or of an edit
            }

            return (data[at] << 8) | data[at + 1];
        }

        private static uint U32(byte[] data, int at)
        {
            if (at < 0 || at + 4 > data.Length)
            {
                throw new InvalidDataException("A read lies beyond the font."); // not translated: a name written into the drawing, or of an edit
            }

            return ((uint)data[at] << 24) | ((uint)data[at + 1] << 16) | ((uint)data[at + 2] << 8) | data[at + 3];
        }

        private static void Put32(byte[] data, int at, uint value)
        {
            data[at] = (byte)(value >> 24);
            data[at + 1] = (byte)(value >> 16);
            data[at + 2] = (byte)(value >> 8);
            data[at + 3] = (byte)value;
        }
    }
}
