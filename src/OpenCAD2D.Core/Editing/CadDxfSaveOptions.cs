using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// Command-line DXF save options shared by SAVEAS (DXF) and DXFOUT: decimal places of accuracy (0..16), ASCII vs
    /// AutoCAD Binary DXF, thumbnail preview retention, and optional entity-handle selection for partial DXF export.
    /// </summary>
    internal sealed class CadDxfSaveOptions
    {
        /// <summary>Gets or sets the decimal places of accuracy for ASCII DXF output (0 to 16; 16 = full precision).</summary>
        internal int Precision { get; set; } = 16;

        /// <summary>Gets or sets whether to write AutoCAD Binary DXF instead of ASCII DXF.</summary>
        internal bool Binary { get; set; }

        /// <summary>Gets or sets whether to keep any <c>THUMBNAILIMAGE</c> section in the written DXF.</summary>
        internal bool Preview { get; set; }

        /// <summary>Gets or sets the entity handles to keep in the <c>ENTITIES</c> section; null writes the whole drawing.</summary>
        internal IReadOnlyList<string> SelectedHandles { get; set; }

        /// <summary>Whether any transformation is required beyond writing the raw ASCII DXF bytes.</summary>
        internal bool NeedsProcessing => Binary || Precision < 16 || SelectedHandles != null || !Preview;

        /// <summary>
        /// Transforms raw ASCII DXF bytes according to <see cref="SelectedHandles"/>, <see cref="Preview"/>,
        /// <see cref="Precision"/> and <see cref="Binary"/>, writing the final bytes to <paramref name="output"/>.
        /// Pre-R2007 versions (R12, 2000, 2004) are decoded and re-encoded in their header <c>$DWGCODEPAGE</c> via
        /// <see cref="DxfReader.TextDecoding"/> rather than UTF-8.
        /// </summary>
        internal void WriteTransformed(byte[] asciiBytes, string version, Stream output)
        {
            string resolvedVersion = ResolveTextDecoding(
                asciiBytes,
                version,
                out DxfReader.TextDecoding decode,
                out DxfReader.TextDecoding encode
            );
            List<DxfPair> pairs = ParsePairs(asciiBytes, decode);
            pairs = FilterPairs(pairs, SelectedHandles, Preview);

            if (Binary)
            {
                WriteBinary(pairs, resolvedVersion, encode, output);
                return;
            }

            if (Precision < 16)
            {
                RoundPrecision(pairs, Precision);
            }

            WriteAscii(pairs, encode, output);
        }

        private readonly struct DxfPair
        {
            internal DxfPair(int code, string value)
            {
                Code = code;
                Value = value;
            }

            internal int Code { get; }

            internal string Value { get; }
        }

        private static string ResolveTextDecoding(
            byte[] asciiBytes,
            string version,
            out DxfReader.TextDecoding decode,
            out DxfReader.TextDecoding encode
        )
        {
            ReadHeaderEncodingInfo(asciiBytes, out string headerVersion, out string headerCodePage);
            string resolvedVersion = !string.IsNullOrEmpty(headerVersion) ? headerVersion : version;
            bool markedUtf8 =
                asciiBytes.Length >= 3 && asciiBytes[0] == 0xEF && asciiBytes[1] == 0xBB && asciiBytes[2] == 0xBF;
            bool isUtf8 = markedUtf8 || string.CompareOrdinal(resolvedVersion ?? string.Empty, "AC1021") >= 0;

            if (isUtf8)
            {
                decode = DxfReader.TextDecoding.Of(asciiBytes, asciiBytes.Length, new List<string>());
                encode = DxfReader.TextDecoding.OfPage("ANSI_1252").WithLetters("AC1021", null);
                return resolvedVersion;
            }

            CadCodePages.EnsureRegistered();
            decode = DxfReader.TextDecoding.OfPage(headerCodePage ?? "ANSI_1252");
            encode = decode;
            return resolvedVersion;
        }

        /// <summary>
        /// Reads <c>$ACADVER</c> and <c>$DWGCODEPAGE</c> from the ASCII HEADER section using Latin-1 byte-to-char mapping
        /// (preserving all ASCII group codes and values) before full text decoding.
        /// </summary>
        private static void ReadHeaderEncodingInfo(byte[] asciiBytes, out string version, out string codePage)
        {
            version = null;
            codePage = null;
            int start =
                asciiBytes.Length >= 3 && asciiBytes[0] == 0xEF && asciiBytes[1] == 0xBB && asciiBytes[2] == 0xBF
                    ? 3
                    : 0;
            bool inHeader = false;
            string variable = null;
            int pos = start;

            while (pos < asciiBytes.Length)
            {
                string codeLine = ReadAsciiLine(asciiBytes, ref pos);

                if (codeLine == null)
                {
                    break;
                }

                string valueLine = ReadAsciiLine(asciiBytes, ref pos);

                if (valueLine == null)
                {
                    break;
                }

                if (!int.TryParse(codeLine.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int code))
                {
                    continue;
                }

                if (code == 0)
                {
                    string tag = valueLine.Trim();

                    if (inHeader)
                    {
                        return;
                    }

                    if (string.Equals(tag, "SECTION", StringComparison.OrdinalIgnoreCase))
                    {
                        string nextCode = ReadAsciiLine(asciiBytes, ref pos);
                        string nextValue = ReadAsciiLine(asciiBytes, ref pos);

                        if (
                            nextCode != null
                            && nextValue != null
                            && int.TryParse(
                                nextCode.Trim(),
                                NumberStyles.Integer,
                                CultureInfo.InvariantCulture,
                                out int secCode
                            )
                            && secCode == 2
                        )
                        {
                            inHeader = string.Equals(nextValue.Trim(), "HEADER", StringComparison.OrdinalIgnoreCase);

                            if (!inHeader)
                            {
                                return;
                            }
                        }
                    }

                    continue;
                }

                if (!inHeader)
                {
                    continue;
                }

                if (code == 9)
                {
                    variable = valueLine.Trim();
                }
                else if (code == 1 && string.Equals(variable, "$ACADVER", StringComparison.OrdinalIgnoreCase))
                {
                    version = valueLine.Trim();
                }
                else if (code == 3 && string.Equals(variable, "$DWGCODEPAGE", StringComparison.OrdinalIgnoreCase))
                {
                    codePage = valueLine.Trim();
                }

                if (version != null && codePage != null)
                {
                    return;
                }
            }
        }

        private static string ReadAsciiLine(byte[] bytes, ref int pos)
        {
            if (pos >= bytes.Length)
            {
                return null;
            }

            int start = pos;

            while (pos < bytes.Length && bytes[pos] != (byte)'\n')
            {
                pos++;
            }

            int end = pos;

            if (pos < bytes.Length && bytes[pos] == (byte)'\n')
            {
                pos++;
            }

            if (end > start && bytes[end - 1] == (byte)'\r')
            {
                end--;
            }

            return Encoding.ASCII.GetString(bytes, start, end - start);
        }

        private static List<DxfPair> ParsePairs(byte[] asciiBytes, DxfReader.TextDecoding decoding)
        {
            var pairs = new List<DxfPair>();
            string text = decoding.GetString(asciiBytes, decoding.Start, asciiBytes.Length - decoding.Start);

            using (var reader = new StringReader(text))
            {
                while (true)
                {
                    string codeLine = reader.ReadLine();

                    if (codeLine == null)
                    {
                        break;
                    }

                    string valueLine = reader.ReadLine();

                    if (valueLine == null)
                    {
                        break;
                    }

                    if (int.TryParse(codeLine.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int code))
                    {
                        pairs.Add(new DxfPair(code, valueLine));
                    }
                }
            }

            return pairs;
        }

        private static List<DxfPair> FilterPairs(
            List<DxfPair> pairs,
            IReadOnlyList<string> selectedHandles,
            bool keepPreview
        )
        {
            if (selectedHandles == null && keepPreview)
            {
                return pairs;
            }

            HashSet<string> selected =
                selectedHandles != null ? new HashSet<string>(selectedHandles, StringComparer.OrdinalIgnoreCase) : null;

            var result = new List<DxfPair>(pairs.Count);
            int i = 0;

            while (i < pairs.Count)
            {
                if (
                    pairs[i].Code == 0
                    && string.Equals(pairs[i].Value.Trim(), "SECTION", StringComparison.OrdinalIgnoreCase)
                    && i + 1 < pairs.Count
                    && pairs[i + 1].Code == 2
                )
                {
                    string sectionName = pairs[i + 1].Value.Trim();

                    if (
                        !keepPreview && string.Equals(sectionName, "THUMBNAILIMAGE", StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        i = SkipToEndSec(pairs, i + 2);
                        continue;
                    }

                    if (selected != null && string.Equals(sectionName, "ENTITIES", StringComparison.OrdinalIgnoreCase))
                    {
                        result.Add(pairs[i]);
                        result.Add(pairs[i + 1]);
                        i = CopySelectedEntities(pairs, i + 2, selected, result);
                        continue;
                    }
                }

                result.Add(pairs[i]);
                i++;
            }

            return result;
        }

        private static int SkipToEndSec(List<DxfPair> pairs, int index)
        {
            while (index < pairs.Count)
            {
                if (
                    pairs[index].Code == 0
                    && string.Equals(pairs[index].Value.Trim(), "ENDSEC", StringComparison.OrdinalIgnoreCase)
                )
                {
                    return index + 1;
                }

                index++;
            }

            return pairs.Count;
        }

        private static int CopySelectedEntities(
            List<DxfPair> pairs,
            int index,
            HashSet<string> selected,
            List<DxfPair> result
        )
        {
            bool keepCompound = false;

            while (index < pairs.Count)
            {
                if (pairs[index].Code != 0)
                {
                    index++;
                    continue;
                }

                string type = pairs[index].Value.Trim();

                if (string.Equals(type, "ENDSEC", StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(pairs[index]);
                    return index + 1;
                }

                int end = index + 1;
                string handle = null;
                bool entitiesFollow = false;

                while (end < pairs.Count && pairs[end].Code != 0)
                {
                    if (pairs[end].Code == 5 && handle == null)
                    {
                        handle = pairs[end].Value.Trim();
                    }
                    else if (pairs[end].Code == 66 && pairs[end].Value.Trim() == "1")
                    {
                        entitiesFollow = true;
                    }

                    end++;
                }

                bool isSubEntity =
                    string.Equals(type, "VERTEX", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(type, "ATTRIB", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(type, "SEQEND", StringComparison.OrdinalIgnoreCase);

                bool keep;

                if (isSubEntity)
                {
                    keep = keepCompound;

                    if (string.Equals(type, "SEQEND", StringComparison.OrdinalIgnoreCase))
                    {
                        keepCompound = false;
                    }
                }
                else
                {
                    keep = handle != null && selected.Contains(handle);
                    keepCompound =
                        keep && (entitiesFollow || string.Equals(type, "POLYLINE", StringComparison.OrdinalIgnoreCase));
                }

                if (keep)
                {
                    for (int k = index; k < end; k++)
                    {
                        result.Add(pairs[k]);
                    }
                }

                index = end;
            }

            return pairs.Count;
        }

        private static void RoundPrecision(List<DxfPair> pairs, int precision)
        {
            bool inHeader = false;
            string headerVariable = null;
            string entityType = null;

            for (int i = 0; i < pairs.Count; i++)
            {
                int code = pairs[i].Code;
                string value = pairs[i].Value;

                if (code == 0)
                {
                    string tag = value.Trim();

                    if (
                        string.Equals(tag, "SECTION", StringComparison.OrdinalIgnoreCase)
                        && i + 1 < pairs.Count
                        && pairs[i + 1].Code == 2
                    )
                    {
                        inHeader = string.Equals(
                            pairs[i + 1].Value.Trim(),
                            "HEADER",
                            StringComparison.OrdinalIgnoreCase
                        );
                        headerVariable = null;
                        entityType = null;
                    }
                    else if (string.Equals(tag, "ENDSEC", StringComparison.OrdinalIgnoreCase))
                    {
                        inHeader = false;
                        headerVariable = null;
                        entityType = null;
                    }
                    else if (!inHeader)
                    {
                        entityType = tag;
                    }

                    continue;
                }

                if (inHeader && code == 9)
                {
                    headerVariable = value.Trim();
                    continue;
                }

                if (!IsDoubleCode(code))
                {
                    continue;
                }

                if (inHeader ? IsTimestampHeaderVariable(headerVariable) : IsUnroundedDouble(entityType, code))
                {
                    continue;
                }

                if (
                    double.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                    && !double.IsNaN(number)
                    && !double.IsInfinity(number)
                )
                {
                    pairs[i] = new DxfPair(code, FormatDouble(number, precision));
                }
            }
        }

        /// <summary>
        /// Whether AutoCAD 2021 leaves <paramref name="code"/> on <paramref name="entityType"/> at full precision even
        /// when DXF decimal places are reduced (measured at precision 0 across entity kinds): extrusion normals (210..239),
        /// CIRCLE/ARC radii (40), ELLIPSE major axis/ratio/parameters (11/21/31/40/41/42), RAY/XLINE direction (11/21/31),
        /// SPLINE geometry (all non-XDATA doubles except 39/48), and MLINE geometry (all non-XDATA doubles except 39/40/48).
        /// </summary>
        private static bool IsUnroundedDouble(string entityType, int code)
        {
            if (code >= 210 && code <= 239)
            {
                return true;
            }

            if (entityType == null)
            {
                return false;
            }

            if (
                string.Equals(entityType, "CIRCLE", StringComparison.OrdinalIgnoreCase)
                || string.Equals(entityType, "ARC", StringComparison.OrdinalIgnoreCase)
            )
            {
                return code == 40;
            }

            if (string.Equals(entityType, "ELLIPSE", StringComparison.OrdinalIgnoreCase))
            {
                return code == 11 || code == 21 || code == 31 || code == 40 || code == 41 || code == 42;
            }

            if (
                string.Equals(entityType, "RAY", StringComparison.OrdinalIgnoreCase)
                || string.Equals(entityType, "XLINE", StringComparison.OrdinalIgnoreCase)
            )
            {
                return code == 11 || code == 21 || code == 31;
            }

            if (string.Equals(entityType, "SPLINE", StringComparison.OrdinalIgnoreCase))
            {
                return code < 1000 && code != 39 && code != 48;
            }

            if (string.Equals(entityType, "MLINE", StringComparison.OrdinalIgnoreCase))
            {
                return code < 1000 && code != 39 && code != 40 && code != 48;
            }

            return false;
        }

        private static bool IsTimestampHeaderVariable(string name) =>
            string.Equals(name, "$TDCREATE", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "$TDUCREATE", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "$TDUPDATE", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "$TDUUPDATE", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "$TDINDWG", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "$TDUSRTIMER", StringComparison.OrdinalIgnoreCase);

        private static string FormatDouble(double number, int precision)
        {
            if (Math.Abs(number) >= 1e15)
            {
                return number.ToString("G" + Math.Max(1, precision), CultureInfo.InvariantCulture);
            }

            if (precision <= 0)
            {
                double rounded = Math.Round(number, 0, MidpointRounding.AwayFromZero);
                return rounded == 0.0 ? "0" : rounded.ToString("0", CultureInfo.InvariantCulture);
            }

            double scaled = Math.Round(number, precision, MidpointRounding.AwayFromZero);

            if (scaled == 0.0)
            {
                return "0.0";
            }

            string text = scaled.ToString("F" + precision, CultureInfo.InvariantCulture).TrimEnd('0');
            return text.EndsWith(".", StringComparison.Ordinal) ? text + "0" : text;
        }

        private static void WriteAscii(List<DxfPair> pairs, DxfReader.TextDecoding encoding, Stream output)
        {
            using (var buffer = new MemoryStream(65536))
            {
                foreach (DxfPair pair in pairs)
                {
                    byte[] codeBytes = Encoding.ASCII.GetBytes(
                        pair.Code.ToString(CultureInfo.InvariantCulture).PadLeft(3)
                    );
                    buffer.Write(codeBytes, 0, codeBytes.Length);
                    buffer.WriteByte((byte)'\n');
                    byte[] valueBytes = encoding.Encode(pair.Value);
                    buffer.Write(valueBytes, 0, valueBytes.Length);
                    buffer.WriteByte((byte)'\n');

                    if (buffer.Length >= 32768)
                    {
                        buffer.WriteTo(output);
                        buffer.SetLength(0);
                    }
                }

                if (buffer.Length > 0)
                {
                    buffer.WriteTo(output);
                }
            }
        }

        private static void WriteBinary(
            List<DxfPair> pairs,
            string version,
            DxfReader.TextDecoding encoding,
            Stream output
        )
        {
            bool isR12 = string.Equals(version, "AC1009", StringComparison.OrdinalIgnoreCase);

            using (var writer = new BinaryWriter(output, new UTF8Encoding(false), leaveOpen: true))
            {
                writer.Write(Encoding.ASCII.GetBytes("AutoCAD Binary DXF\r\n\x1A\0"));

                foreach (DxfPair pair in pairs)
                {
                    int code = pair.Code;

                    if (isR12)
                    {
                        if (code >= 0 && code < 255)
                        {
                            writer.Write((byte)code);
                        }
                        else
                        {
                            writer.Write((byte)255);
                            writer.Write((short)code);
                        }
                    }
                    else
                    {
                        writer.Write((short)code);
                    }

                    string raw = pair.Value;

                    if (IsDoubleCode(code))
                    {
                        double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d);
                        writer.Write(d);
                    }
                    else if (IsInt16Code(code))
                    {
                        short.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out short s);
                        writer.Write(s);
                    }
                    else if (IsInt32Code(code))
                    {
                        int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n);
                        writer.Write(n);
                    }
                    else if (IsInt64Code(code))
                    {
                        long.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long l);
                        writer.Write(l);
                    }
                    else if (IsBoolCode(code))
                    {
                        int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int b);
                        writer.Write((byte)(b != 0 ? 1 : 0));
                    }
                    else if (IsBinaryChunkCode(code))
                    {
                        byte[] chunk = ParseHexChunk(raw.Trim());
                        writer.Write((byte)chunk.Length);
                        writer.Write(chunk);
                    }
                    else
                    {
                        byte[] textBytes = encoding.Encode(raw);
                        writer.Write(textBytes);
                        writer.Write((byte)0);
                    }
                }
            }
        }

        private static byte[] ParseHexChunk(string hex)
        {
            int count = Math.Min(255, hex.Length / 2);
            var bytes = new byte[count];

            for (int i = 0; i < count; i++)
            {
                byte.TryParse(
                    hex.Substring(i * 2, 2),
                    NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture,
                    out bytes[i]
                );
            }

            return bytes;
        }

        private static bool IsDoubleCode(int code) =>
            (code >= 10 && code <= 59)
            || (code >= 110 && code <= 149)
            || (code >= 210 && code <= 239)
            || (code >= 460 && code <= 469)
            || (code >= 1010 && code <= 1059);

        private static bool IsInt16Code(int code) =>
            (code >= 60 && code <= 79)
            || (code >= 170 && code <= 179)
            || (code >= 270 && code <= 289)
            || (code >= 370 && code <= 389)
            || (code >= 400 && code <= 409)
            || (code >= 1060 && code <= 1070);

        private static bool IsInt32Code(int code) =>
            (code >= 90 && code <= 99) || (code >= 420 && code <= 429) || (code >= 440 && code <= 459) || code == 1071;

        private static bool IsInt64Code(int code) => code >= 160 && code <= 169;

        private static bool IsBoolCode(int code) => code >= 290 && code <= 299;

        private static bool IsBinaryChunkCode(int code) => (code >= 310 && code <= 319) || code == 1004;
    }
}
