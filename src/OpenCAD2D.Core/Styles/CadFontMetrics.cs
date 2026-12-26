using System;
using System.Collections.Generic;
using System.IO;

namespace OpenCAD2D
{
    /// <summary>
    /// What WMFIN takes from a TrueType font file to place a text as AutoCAD does: the ascent of the font's cell, the height of
    /// its capitals, the depth under the baseline, and the advance of each letter, all as parts of the em. Read once per file
    /// from the head, hhea, OS/2, hmtx and cmap tables (the Windows Unicode map of format 4); a file that cannot be read gives none.
    /// </summary>
    internal sealed class CadFontMetrics
    {
        private const int MaxCacheEntries = 256;

        private static readonly Dictionary<string, CadFontMetrics> Cache = new Dictionary<string, CadFontMetrics>(
            StringComparer.OrdinalIgnoreCase
        );

        private readonly int _units;
        private readonly int[] _advances;
        private readonly int[] _starts;
        private readonly int[] _ends;
        private readonly int[] _deltas;
        private readonly int[] _offsets;
        private readonly byte[] _glyphs;

        private CadFontMetrics(
            int units,
            int[] advances,
            int[] starts,
            int[] ends,
            int[] deltas,
            int[] offsets,
            byte[] glyphs
        )
        {
            _units = units;
            _advances = advances;
            _starts = starts;
            _ends = ends;
            _deltas = deltas;
            _offsets = offsets;
            _glyphs = glyphs;
        }

        /// <summary>The units of the font to its em: 2048 for Arial.</summary>
        public int UnitsPerEm => _units;

        /// <summary>The ascent of the font's cell (the Windows ascent) as a part of the em: 0.905 for Arial.</summary>
        public double Ascent { get; private set; }

        /// <summary>The depth of the font's cell under the baseline (the Windows descent) as a part of the em: 0.212 for Arial.</summary>
        public double Descent { get; private set; }

        /// <summary>The height of the capitals as a part of the em, 0 where the font does not give it: 0.716 for Arial.</summary>
        public double CapHeight { get; private set; }

        /// <summary>The average character width of the font (xAvgCharWidth of its OS/2 table), in units of its em: 904 for Arial.</summary>
        public int AverageWidth { get; private set; }

        /// <summary>The top of the glyph of a letter the font lacks (<c>.notdef</c>, glyph 0) as a part of the em, 0 where
        /// the font keeps none: 0.625 for Arial.</summary>
        public double NotdefTop { get; private set; }

        /// <summary>The advance of the glyph of a letter the font lacks (glyph 0) as a part of the em: 0.75 for Arial.</summary>
        public double NotdefAdvance => Advance(0) / (double)_units;

        /// <summary>
        /// Gets the metrics of a font file, null where the file is none, or is no TrueType font (kept, as the file is no font). A
        /// file that cannot be read at all (an <see cref="IOException"/>, as one held open by another program gives, or a refused
        /// access) gives null too, and is read again by the next call.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <returns>The metrics, or null.</returns>
        public static CadFontMetrics Of(string path) => Of(path, null);

        /// <summary>
        /// Gets the metrics of a font file, selecting the matching family face when <paramref name="path"/> is a TrueType
        /// collection (.ttc) and <paramref name="family"/> is given; falls back to the first face otherwise.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <param name="family">The optional family name to pick within a .ttc collection.</param>
        /// <returns>The metrics, or null.</returns>
        internal static CadFontMetrics Of(string path, string family) => Of(path, family, 0);

        /// <summary>
        /// Gets the metrics of one face of a font file, counted from 0 in the order of a TrueType collection (.ttc): msgothic.ttc
        /// holds MS Gothic at 0 and MS PGothic at 2.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <param name="face">The place of the face in the file.</param>
        /// <returns>The metrics, or null.</returns>
        internal static CadFontMetrics OfFace(string path, int face) => Of(path, null, face);

        /// <summary>Gets whether the font has a glyph of a code point.</summary>
        /// <param name="code">The code point.</param>
        internal bool Maps(int code) => Glyph(code) != 0;

        private static CadFontMetrics Of(string path, string family, int face)
        {
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }

            string wanted = string.IsNullOrWhiteSpace(family) ? null : family.Trim();
            string key =
                wanted != null ? path + "|" + wanted
                : face != 0 ? path + "|#" + face
                : path;

            lock (Cache)
            {
                if (!Cache.TryGetValue(key, out CadFontMetrics metrics))
                {
                    metrics = Read(path, wanted, face, out bool readFailed);

                    if (!readFailed)
                    {
                        if (Cache.Count >= MaxCacheEntries)
                        {
                            Cache.Clear();
                        }

                        Cache[key] = metrics;
                    }
                }

                return metrics;
            }
        }

        /// <summary>Gets the width of a text in the font, the advances of its letters added, as a part of the em; 0.5 an em for a letter the font has no glyph of.</summary>
        /// <param name="text">The text.</param>
        /// <returns>The width.</returns>
        public double Width(string text)
        {
            double width = 0.0;

            foreach (char letter in text ?? string.Empty)
            {
                width += Advance(Glyph(letter)) / (double)_units;
            }

            return width;
        }

        private int Advance(int glyph) =>
            _advances.Length == 0 ? _units / 2 : _advances[Math.Min(glyph, _advances.Length - 1)];

        private int Glyph(int code)
        {
            for (int i = 0; i < _ends.Length; i++)
            {
                if (code > _ends[i])
                {
                    continue;
                }

                if (code < _starts[i])
                {
                    return 0;
                }

                if (_offsets[i] == 0)
                {
                    return (code + _deltas[i]) & 0xFFFF;
                }

                int at = _offsets[i] - (_ends.Length - i) * 2 + (code - _starts[i]) * 2;

                if (at < 0 || at + 1 >= _glyphs.Length)
                {
                    return 0;
                }

                int glyph = (_glyphs[at] << 8) | _glyphs[at + 1];
                return glyph == 0 ? 0 : (glyph + _deltas[i]) & 0xFFFF;
            }

            return 0;
        }

        private static CadFontMetrics Read(string path, string family, int face, out bool readFailed)
        {
            readFailed = false;

            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var reader = new BinaryReader(stream))
                {
                    long[] faceOffsets = CadTrueTypeFonts.ReadSfntFaceOffsets(stream, reader);

                    if (face >= faceOffsets.Length)
                    {
                        return null;
                    }

                    Dictionary<string, long[]> offsets = null;

                    if (family != null && faceOffsets.Length > 1)
                    {
                        foreach (long candidate in faceOffsets)
                        {
                            Dictionary<string, long[]> tables = CadTrueTypeFonts.ReadSfntTables(
                                stream,
                                reader,
                                candidate
                            );

                            if (
                                tables.TryGetValue("name", out long[] nameTable)
                                && CadTrueTypeFonts.TryReadSfntFaceNames(
                                    stream,
                                    reader,
                                    nameTable[0],
                                    out string faceFamily,
                                    out _,
                                    out List<KeyValuePair<int, string>> named
                                )
                                && (
                                    string.Equals(faceFamily, family, StringComparison.OrdinalIgnoreCase)
                                    || named.Exists(n =>
                                        string.Equals(n.Value, family, StringComparison.OrdinalIgnoreCase)
                                    )
                                )
                            )
                            {
                                offsets = tables;
                                break;
                            }
                        }
                    }

                    offsets = offsets ?? CadTrueTypeFonts.ReadSfntTables(stream, reader, faceOffsets[face]);

                    if (
                        !offsets.TryGetValue("head", out long[] head)
                        || !offsets.TryGetValue("hhea", out long[] hhea)
                        || !offsets.TryGetValue("OS/2", out long[] os2)
                    )
                    {
                        return null;
                    }

                    stream.Position = head[0] + 18;
                    int units = CadTrueTypeFonts.ReadBig16(reader);

                    if (units <= 0)
                    {
                        return null;
                    }

                    stream.Position = hhea[0] + 34;
                    int hMetrics = CadTrueTypeFonts.ReadBig16(reader);
                    stream.Position = os2[0];
                    int version = CadTrueTypeFonts.ReadBig16(reader);
                    stream.Position = os2[0] + 74;
                    int winAscent = CadTrueTypeFonts.ReadBig16(reader);
                    int winDescent = CadTrueTypeFonts.ReadBig16(reader);
                    stream.Position = os2[0] + 2;
                    int average = (short)CadTrueTypeFonts.ReadBig16(reader);
                    int cap = 0;

                    if (version >= 2 && os2[1] >= 90)
                    {
                        stream.Position = os2[0] + 88;
                        int rawCap = (short)CadTrueTypeFonts.ReadBig16(reader);
                        cap = rawCap > 0 ? rawCap : 0;
                    }

                    var advances = new int[0];

                    if (offsets.TryGetValue("hmtx", out long[] hmtx))
                    {
                        advances = new int[hMetrics];
                        stream.Position = hmtx[0];

                        for (int i = 0; i < hMetrics; i++)
                        {
                            advances[i] = CadTrueTypeFonts.ReadBig16(reader);
                            CadTrueTypeFonts.ReadBig16(reader);
                        }
                    }

                    int[] starts = new int[0];
                    int[] ends = starts;
                    int[] deltas = starts;
                    int[] rangeOffsets = starts;
                    byte[] glyphs = new byte[0];

                    if (offsets.TryGetValue("cmap", out long[] cmap))
                    {
                        stream.Position = cmap[0] + 2;
                        int count = CadTrueTypeFonts.ReadBig16(reader);
                        long subtable = -1;
                        int subtablePriority = -1;

                        for (int i = 0; i < count; i++)
                        {
                            stream.Position = cmap[0] + 4 + 8 * i;
                            int platform = CadTrueTypeFonts.ReadBig16(reader);
                            int encoding = CadTrueTypeFonts.ReadBig16(reader);
                            long offset = CadTrueTypeFonts.ReadBig32(reader);
                            int priority =
                                platform == 3 && encoding == 1 ? 4
                                : platform == 3 ? 3
                                : platform == 0 && encoding == 3 ? 2
                                : platform == 0 ? 1
                                : -1;

                            if (priority > subtablePriority)
                            {
                                subtablePriority = priority;
                                subtable = cmap[0] + offset;
                            }
                        }

                        if (subtable >= 0)
                        {
                            stream.Position = subtable;

                            if (CadTrueTypeFonts.ReadBig16(reader) == 4)
                            {
                                int length = CadTrueTypeFonts.ReadBig16(reader);
                                CadTrueTypeFonts.ReadBig16(reader);
                                int segments = CadTrueTypeFonts.ReadBig16(reader) / 2;
                                stream.Position = subtable + 14;
                                ends = ReadWords(reader, segments);
                                CadTrueTypeFonts.ReadBig16(reader);
                                starts = ReadWords(reader, segments);
                                deltas = ReadWords(reader, segments);
                                rangeOffsets = ReadWords(reader, segments);
                                long rest = subtable + length - stream.Position;
                                glyphs = rest > 0 ? reader.ReadBytes((int)rest) : new byte[0];
                            }
                        }
                    }

                    int notdefTop = 0;

                    if (offsets.TryGetValue("loca", out long[] loca) && offsets.TryGetValue("glyf", out long[] glyf))
                    {
                        stream.Position = head[0] + 50;
                        bool longOffsets = CadTrueTypeFonts.ReadBig16(reader) != 0;
                        stream.Position = loca[0];
                        long first = longOffsets
                            ? CadTrueTypeFonts.ReadBig32(reader)
                            : 2L * CadTrueTypeFonts.ReadBig16(reader);
                        long next = longOffsets
                            ? CadTrueTypeFonts.ReadBig32(reader)
                            : 2L * CadTrueTypeFonts.ReadBig16(reader);

                        // The glyph's header: the count of its contours, then xMin, yMin, xMax and yMax.
                        if (next > first && first + 10 <= glyf[1])
                        {
                            stream.Position = glyf[0] + first + 8;
                            notdefTop = (short)CadTrueTypeFonts.ReadBig16(reader);
                        }
                    }

                    return new CadFontMetrics(units, advances, starts, ends, deltas, rangeOffsets, glyphs)
                    {
                        NotdefTop = notdefTop / (double)units,
                        AverageWidth = average,
                        Ascent = winAscent / (double)units,
                        Descent = winDescent / (double)units,
                        CapHeight = cap / (double)units,
                    };
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                readFailed = true;
                return null;
            }
            catch (Exception exception) when (exception is ArgumentException || exception is NotSupportedException)
            {
                return null;
            }
        }

        private static int[] ReadWords(BinaryReader reader, int count)
        {
            var words = new int[count];

            for (int i = 0; i < count; i++)
            {
                words[i] = CadTrueTypeFonts.ReadBig16(reader);
            }

            return words;
        }
    }
}
