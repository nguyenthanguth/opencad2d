using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>
    /// A font of a PDF page, reduced to what a drawing of it needs: which characters the codes of a string are, how far each
    /// moves the pen, and the outline of each where the font embeds a TrueType program. A font that embeds none, or one of
    /// another kind (CFF, Type 1), has no outlines and its text is drawn in the font of that name on the machine.
    /// </summary>
    internal sealed class PdfFont
    {
        private static readonly int[] WinAnsiHigh =
        {
            0x20AC,
            0x2022,
            0x201A,
            0x0192,
            0x201E,
            0x2026,
            0x2020,
            0x2021,
            0x02C6,
            0x2030,
            0x0160,
            0x2039,
            0x0152,
            0x2022,
            0x017D,
            0x2022,
            0x2022,
            0x2018,
            0x2019,
            0x201C,
            0x201D,
            0x2022,
            0x2013,
            0x2014,
            0x02DC,
            0x2122,
            0x0161,
            0x203A,
            0x0153,
            0x2022,
            0x017E,
            0x0178,
        };

        private static readonly int[] MacRomanHigh =
        {
            0xC4,
            0xC5,
            0xC7,
            0xC9,
            0xD1,
            0xD6,
            0xDC,
            0xE1,
            0xE0,
            0xE2,
            0xE4,
            0xE3,
            0xE5,
            0xE7,
            0xE9,
            0xE8,
            0xEA,
            0xEB,
            0xED,
            0xEC,
            0xEE,
            0xEF,
            0xF1,
            0xF3,
            0xF2,
            0xF4,
            0xF6,
            0xF5,
            0xFA,
            0xF9,
            0xFB,
            0xFC,
            0x2020,
            0xB0,
            0xA2,
            0xA3,
            0xA7,
            0x2022,
            0xB6,
            0xDF,
            0xAE,
            0xA9,
            0x2122,
            0xB4,
            0xA8,
            0x2260,
            0xC6,
            0xD8,
            0x221E,
            0xB1,
            0x2264,
            0x2265,
            0xA5,
            0xB5,
            0x2202,
            0x2211,
            0x220F,
            0x3C0,
            0x222B,
            0xAA,
            0xBA,
            0x3A9,
            0xE6,
            0xF8,
            0xBF,
            0xA1,
            0xAC,
            0x221A,
            0x192,
            0x2248,
            0x2206,
            0xAB,
            0xBB,
            0x2026,
            0xA0,
            0xC0,
            0xC3,
            0xD5,
            0x152,
            0x153,
            0x2013,
            0x2014,
            0x201C,
            0x201D,
            0x2018,
            0x2019,
            0xF7,
            0x25CA,
            0xFF,
            0x178,
            0x2044,
            0x20AC,
            0x2039,
            0x203A,
            0xFB01,
            0xFB02,
            0x2021,
            0xB7,
            0x201A,
            0x201E,
            0x2030,
            0xC2,
            0xCA,
            0xC1,
            0xCB,
            0xC8,
            0xCD,
            0xCE,
            0xCF,
            0xCC,
            0xD3,
            0xD4,
            0xF8FF,
            0xD2,
            0xDA,
            0xDB,
            0xD9,
            0x131,
            0x2C6,
            0x2DC,
            0xAF,
            0x2D8,
            0x2D9,
            0x2DA,
            0xB8,
            0x2DD,
            0x2DB,
            0x2C7,
        };

        // Adobe StandardEncoding for bytes 0xA0..0xFF (ISO 32000-1 Annex D.2); 0 marks unencoded slots.
        private static readonly int[] StandardHigh =
        {
            0,
            0x00A1,
            0x00A2,
            0x00A3,
            0x2044,
            0x00A5,
            0x0192,
            0x00A7,
            0x00A4,
            0x0027,
            0x201C,
            0x00AB,
            0x2039,
            0x203A,
            0xFB01,
            0xFB02,
            0,
            0x2013,
            0x2020,
            0x2021,
            0x00B7,
            0,
            0x00B6,
            0x2022,
            0x201A,
            0x201E,
            0x201D,
            0x00BB,
            0x2026,
            0x2030,
            0,
            0x00BF,
            0,
            0x0060,
            0x00B4,
            0x02C6,
            0x02DC,
            0x00AF,
            0x02D8,
            0x02D9,
            0x00A8,
            0,
            0x02DA,
            0x00B8,
            0,
            0x02DD,
            0x02DB,
            0x02C7,
            0x2014,
            0,
            0,
            0,
            0,
            0,
            0,
            0,
            0,
            0,
            0,
            0,
            0,
            0,
            0,
            0,
            0,
            0x00C6,
            0,
            0x00AA,
            0,
            0,
            0,
            0,
            0x0141,
            0x00D8,
            0x0152,
            0x00BA,
            0,
            0,
            0,
            0,
            0,
            0x00E6,
            0,
            0,
            0,
            0x0131,
            0,
            0,
            0x0142,
            0x00F8,
            0x0153,
            0x00DF,
            0,
            0,
            0,
            0,
        };

        private static readonly Dictionary<string, int> GlyphNames = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["space"] = 32,
            ["exclam"] = 33,
            ["quotedbl"] = 34,
            ["numbersign"] = 35,
            ["dollar"] = 36,
            ["percent"] = 37,
            ["ampersand"] = 38,
            ["quotesingle"] = 39,
            ["parenleft"] = 40,
            ["parenright"] = 41,
            ["asterisk"] = 42,
            ["plus"] = 43,
            ["comma"] = 44,
            ["hyphen"] = 45,
            ["minus"] = 0x2212,
            ["period"] = 46,
            ["slash"] = 47,
            ["colon"] = 58,
            ["semicolon"] = 59,
            ["less"] = 60,
            ["equal"] = 61,
            ["greater"] = 62,
            ["question"] = 63,
            ["at"] = 64,
            ["bracketleft"] = 91,
            ["backslash"] = 92,
            ["bracketright"] = 93,
            ["asciicircum"] = 94,
            ["underscore"] = 95,
            ["grave"] = 96,
            ["braceleft"] = 123,
            ["bar"] = 124,
            ["braceright"] = 125,
            ["asciitilde"] = 126,
            ["bullet"] = 0x2022,
            ["endash"] = 0x2013,
            ["emdash"] = 0x2014,
            ["quoteleft"] = 0x2018,
            ["quoteright"] = 0x2019,
            ["quotedblleft"] = 0x201C,
            ["quotedblright"] = 0x201D,
            ["degree"] = 0xB0,
            ["plusminus"] = 0xB1,
            ["multiply"] = 0xD7,
            ["divide"] = 0xF7,
            ["section"] = 0xA7,
            ["copyright"] = 0xA9,
            ["registered"] = 0xAE,
            ["Euro"] = 0x20AC,
            ["fi"] = 0xFB01,
            ["fl"] = 0xFB02,
            ["ellipsis"] = 0x2026,
            ["zero"] = 48,
            ["one"] = 49,
            ["two"] = 50,
            ["three"] = 51,
            ["four"] = 52,
            ["five"] = 53,
            ["six"] = 54,
            ["seven"] = 55,
            ["eight"] = 56,
            ["nine"] = 57,
            ["mu"] = 0xB5,
            ["Omega"] = 0x3A9,
            ["Delta"] = 0x394,
            ["pi"] = 0x3C0,
            ["alpha"] = 0x3B1,
            ["beta"] = 0x3B2,
            ["diameter"] = 0xF8,
            // The Latin-1 letters and signs (U+00A0 to U+00FF) and the rest of WinAnsi, by the names of the Adobe Glyph List.
            ["nbspace"] = 0xA0,
            ["exclamdown"] = 0xA1,
            ["cent"] = 0xA2,
            ["sterling"] = 0xA3,
            ["currency"] = 0xA4,
            ["yen"] = 0xA5,
            ["brokenbar"] = 0xA6,
            ["dieresis"] = 0xA8,
            ["ordfeminine"] = 0xAA,
            ["guillemotleft"] = 0xAB,
            ["logicalnot"] = 0xAC,
            ["sfthyphen"] = 0xAD,
            ["macron"] = 0xAF,
            ["twosuperior"] = 0xB2,
            ["threesuperior"] = 0xB3,
            ["acute"] = 0xB4,
            ["paragraph"] = 0xB6,
            ["periodcentered"] = 0xB7,
            ["cedilla"] = 0xB8,
            ["onesuperior"] = 0xB9,
            ["ordmasculine"] = 0xBA,
            ["guillemotright"] = 0xBB,
            ["onequarter"] = 0xBC,
            ["onehalf"] = 0xBD,
            ["threequarters"] = 0xBE,
            ["questiondown"] = 0xBF,
            ["Agrave"] = 0xC0,
            ["Aacute"] = 0xC1,
            ["Acircumflex"] = 0xC2,
            ["Atilde"] = 0xC3,
            ["Adieresis"] = 0xC4,
            ["Aring"] = 0xC5,
            ["AE"] = 0xC6,
            ["Ccedilla"] = 0xC7,
            ["Egrave"] = 0xC8,
            ["Eacute"] = 0xC9,
            ["Ecircumflex"] = 0xCA,
            ["Edieresis"] = 0xCB,
            ["Igrave"] = 0xCC,
            ["Iacute"] = 0xCD,
            ["Icircumflex"] = 0xCE,
            ["Idieresis"] = 0xCF,
            ["Eth"] = 0xD0,
            ["Ntilde"] = 0xD1,
            ["Ograve"] = 0xD2,
            ["Oacute"] = 0xD3,
            ["Ocircumflex"] = 0xD4,
            ["Otilde"] = 0xD5,
            ["Odieresis"] = 0xD6,
            ["Oslash"] = 0xD8,
            ["Ugrave"] = 0xD9,
            ["Uacute"] = 0xDA,
            ["Ucircumflex"] = 0xDB,
            ["Udieresis"] = 0xDC,
            ["Yacute"] = 0xDD,
            ["Thorn"] = 0xDE,
            ["germandbls"] = 0xDF,
            ["agrave"] = 0xE0,
            ["aacute"] = 0xE1,
            ["acircumflex"] = 0xE2,
            ["atilde"] = 0xE3,
            ["adieresis"] = 0xE4,
            ["aring"] = 0xE5,
            ["ae"] = 0xE6,
            ["ccedilla"] = 0xE7,
            ["egrave"] = 0xE8,
            ["eacute"] = 0xE9,
            ["ecircumflex"] = 0xEA,
            ["edieresis"] = 0xEB,
            ["igrave"] = 0xEC,
            ["iacute"] = 0xED,
            ["icircumflex"] = 0xEE,
            ["idieresis"] = 0xEF,
            ["eth"] = 0xF0,
            ["ntilde"] = 0xF1,
            ["ograve"] = 0xF2,
            ["oacute"] = 0xF3,
            ["ocircumflex"] = 0xF4,
            ["otilde"] = 0xF5,
            ["odieresis"] = 0xF6,
            ["oslash"] = 0xF8,
            ["ugrave"] = 0xF9,
            ["uacute"] = 0xFA,
            ["ucircumflex"] = 0xFB,
            ["udieresis"] = 0xFC,
            ["yacute"] = 0xFD,
            ["thorn"] = 0xFE,
            ["ydieresis"] = 0xFF,
            ["OE"] = 0x152,
            ["oe"] = 0x153,
            ["Scaron"] = 0x160,
            ["scaron"] = 0x161,
            ["Ydieresis"] = 0x178,
            ["Zcaron"] = 0x17D,
            ["zcaron"] = 0x17E,
            ["florin"] = 0x192,
            ["circumflex"] = 0x2C6,
            ["tilde"] = 0x2DC,
            ["quotesinglbase"] = 0x201A,
            ["quotedblbase"] = 0x201E,
            ["dagger"] = 0x2020,
            ["daggerdbl"] = 0x2021,
            ["perthousand"] = 0x2030,
            ["guilsinglleft"] = 0x2039,
            ["guilsinglright"] = 0x203A,
            ["trademark"] = 0x2122,
        };

        private const int MostFontTableWrites = 131072;

        private readonly PdfFile _file;
        private readonly int[] _unicode = new int[256];
        private readonly double[] _widths = new double[256];
        private readonly Dictionary<int, double> _cidWidths = new Dictionary<int, double>();
        private readonly Dictionary<int, string> _toUnicode = new Dictionary<int, string>();
        private PdfTrueType _program;
        private byte[] _cidToGid;
        private double _defaultWidth = 1000.0;
        private bool _symbolic;
        private bool _unicodeCodes;

        private PdfFont(PdfFile file)
        {
            _file = file;
        }

        /// <summary>Gets the font's name as the PDF gives it, without the six letters and the plus of a subset.</summary>
        public string BaseFont { get; private set; } = string.Empty;

        /// <summary>Gets the name of a font of the machine that stands in for the font where it has no outlines.</summary>
        public string Family { get; private set; } = "Arial";

        /// <summary>Gets whether the codes of a string are two bytes each (a Type 0 font).</summary>
        public bool IsTwoByte { get; private set; }

        /// <summary>Gets whether the font has outlines to draw: an embedded TrueType program.</summary>
        public bool HasOutlines => _program != null;

        // A simple font that gives no widths, as only one of the fourteen standard fonts may.
        private bool _noWidths;

        /// <summary>
        /// Takes the widths of a font that gives none from the Windows font of its family, which has the measures of the standard
        /// font (Arial those of Helvetica): PDFIMPORT's words stand by them. The underlay keeps its own.
        /// </summary>
        public void TakeStandardWidths()
        {
            if (!_noWidths)
            {
                return;
            }

            _noWidths = false;
            bool bold = BaseFont.IndexOf("Bold", StringComparison.OrdinalIgnoreCase) >= 0;
            bool italic =
                BaseFont.IndexOf("Italic", StringComparison.OrdinalIgnoreCase) >= 0
                || BaseFont.IndexOf("Oblique", StringComparison.OrdinalIgnoreCase) >= 0;
            string path = CadTrueTypeFonts.PathOf(Family, bold, italic);

            if (path == null || !path.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            PdfTrueType face;

            try
            {
                face = PdfTrueType.Read(System.IO.File.ReadAllBytes(path));
            }
            catch (Exception exception)
                when (exception is System.IO.IOException || exception is UnauthorizedAccessException)
            {
                GeometryHelperLog.Warn("PdfFont: " + path + " could not be read.", exception);
                return;
            }

            for (int code = 0; face != null && face.UnitsPerEm > 0 && code < 256; code++)
            {
                string text = TextOf(code);
                int glyph = text.Length == 1 ? face.GlyphOfUnicode(text[0]) : 0;

                if (glyph > 0)
                {
                    _widths[code] = face.Advance(glyph) * 1000.0 / face.UnitsPerEm;
                }
            }
        }

        /// <summary>Gets whether the characters its codes stand for are known: a ToUnicode map, or an encoding that names them.</summary>
        public bool SaysCharacters => _toUnicode.Count > 0 || (IsTwoByte ? _unicodeCodes : !_symbolic);

        /// <summary>Gets the size of an em in the units of <see cref="Outline"/>.</summary>
        public double UnitsPerEm => _program == null ? 1000.0 : _program.UnitsPerEm;

        /// <summary>Gets whether the font is a Type 3 font, whose glyphs are small content streams: not drawn.</summary>
        public bool IsType3 { get; private set; }

        /// <summary>Reads a font dictionary; a font that cannot be read gives a plain one that draws its text in Arial.</summary>
        public static PdfFont Load(PdfFile file, PdfDict dictionary)
        {
            var font = new PdfFont(file);

            try
            {
                font.Read(dictionary);
            }
            catch (PdfException)
            {
                // A font that cannot be read draws as the default.
            }

            return font;
        }

        private void Read(PdfDict dictionary)
        {
            string subtype = _file.Name(_file.Get(dictionary, "Subtype"));
            string baseFont = _file.Name(_file.Get(dictionary, "BaseFont")) ?? string.Empty;
            IsType3 = subtype == "Type3";

            for (int i = 0; i < 256; i++)
            {
                _unicode[i] = i;
            }

            if (subtype == "Type0")
            {
                ReadType0(dictionary, baseFont);
                return;
            }

            SetName(baseFont);
            PdfDict descriptor = _file.Dict(_file.Get(dictionary, "FontDescriptor"));
            int flags = (int)_file.Number(_file.Get(descriptor, "Flags"));
            _symbolic = (flags & 4) != 0 && (flags & 32) == 0;
            double missing = _file.Number(_file.Get(descriptor, "MissingWidth"), 0.0);
            int first = (int)_file.Number(_file.Get(dictionary, "FirstChar"));
            List<object> widths = _file.Array(_file.Get(dictionary, "Widths"));
            double fallback =
                baseFont.IndexOf("Courier", StringComparison.OrdinalIgnoreCase) >= 0 ? 600.0
                : widths == null ? 556.0
                : missing;

            for (int i = 0; i < 256; i++)
            {
                _widths[i] = fallback;
            }

            if (widths != null)
            {
                for (int i = 0; i < widths.Count && first + i < 256; i++)
                {
                    if (first + i >= 0)
                    {
                        _widths[first + i] = _file.Number(widths[i], missing);
                    }
                }
            }

            _noWidths = widths == null;
            ReadEncoding(_file.Get(dictionary, "Encoding"));
            ReadToUnicode(dictionary);
            LoadProgram(descriptor);
        }

        private void ReadType0(PdfDict dictionary, string baseFont)
        {
            IsTwoByte = true;

            // The codes of an Identity encoding are glyph numbers, which say no character; those of a Unicode CMap (UniJIS-UCS2-H) are the characters.
            string encoding = _file.Name(_file.Get(dictionary, "Encoding"));
            _unicodeCodes = encoding != null && !encoding.StartsWith("Identity", StringComparison.Ordinal);
            SetName(baseFont);
            List<object> descendants = _file.Array(_file.Get(dictionary, "DescendantFonts"));
            PdfDict cid = descendants != null && descendants.Count > 0 ? _file.Dict(descendants[0]) : null;

            if (cid == null)
            {
                return;
            }

            if (baseFont.Length == 0)
            {
                SetName(_file.Name(_file.Get(cid, "BaseFont")) ?? string.Empty);
            }

            PdfDict descriptor = _file.Dict(_file.Get(cid, "FontDescriptor"));
            _defaultWidth = _file.Number(_file.Get(cid, "DW"), 1000.0);
            List<object> w = _file.Array(_file.Get(cid, "W"));
            int written = 0;

            for (int i = 0; w != null && i < w.Count && written < MostFontTableWrites; )
            {
                long rawStart = (long)_file.Number(w[i]);

                if (i + 1 < w.Count && _file.Resolve(w[i + 1]) is List<object> run)
                {
                    for (int k = 0; k < run.Count && written < MostFontTableWrites; k++)
                    {
                        long code = rawStart + k;

                        if (code >= 0 && code <= 0xFFFF)
                        {
                            _cidWidths[(int)code] = _file.Number(run[k]);
                            written++;
                        }
                    }

                    i += 2;
                }
                else if (i + 2 < w.Count)
                {
                    long rawEnd = (long)_file.Number(w[i + 1]);
                    long from = Math.Max(0L, rawStart);
                    long to = Math.Min(0xFFFFL, rawEnd);
                    double width = _file.Number(w[i + 2]);

                    for (long c = from; c <= to && written < MostFontTableWrites; c++)
                    {
                        _cidWidths[(int)c] = width;
                        written++;
                    }

                    i += 3;
                }
                else
                {
                    break;
                }
            }

            object map = _file.Resolve(_file.Get(cid, "CIDToGIDMap"));

            if (map is PdfStream stream)
            {
                _cidToGid = _file.Decode(stream);
            }

            ReadToUnicode(dictionary);
            LoadProgram(descriptor);
        }

        private void SetName(string baseFont)
        {
            string name = baseFont;
            int plus = name.IndexOf('+');

            if (plus == 6)
            {
                name = name.Substring(7);
            }

            BaseFont = name;
            string family = name;

            foreach (char stop in new[] { '-', ',' })
            {
                int at = family.IndexOf(stop);

                if (at > 0)
                {
                    family = family.Substring(0, at);
                }
            }

            string lower = family.ToLowerInvariant();
            Family =
                lower.StartsWith("arial", StringComparison.Ordinal)
                || lower.StartsWith("helvetica", StringComparison.Ordinal)
                    ? "Arial"
                : lower.StartsWith("timesnewroman", StringComparison.Ordinal)
                || lower.StartsWith("times", StringComparison.Ordinal)
                    ? "Times New Roman" // not translated: a name written into the drawing, or of an edit
                : lower.StartsWith("courier", StringComparison.Ordinal) ? "Courier New" // not translated: a name written into the drawing, or of an edit
                : lower.StartsWith("symbol", StringComparison.Ordinal) ? "Symbol"
                : family.Length == 0 ? "Arial"
                : family;
        }

        private void LoadProgram(PdfDict descriptor)
        {
            PdfStream stream = _file.Stream(_file.Get(descriptor, "FontFile2"));

            if (stream == null)
            {
                return;
            }

            try
            {
                _program = PdfTrueType.Read(_file.Decode(stream));
            }
            catch (PdfException)
            {
                _program = null;
            }
        }

        private void ReadEncoding(object spec)
        {
            object resolved = _file.Resolve(spec);
            string name = (resolved as PdfName)?.Value;
            PdfDict dictionary = resolved as PdfDict;

            if (dictionary != null)
            {
                name = _file.Name(_file.Get(dictionary, "BaseEncoding"));
            }

            if (name == "MacRomanEncoding")
            {
                for (int i = 0x80; i < 256; i++)
                {
                    _unicode[i] = MacRomanHigh[i - 0x80];
                }
            }
            else if (name == "StandardEncoding")
            {
                _unicode[0x27] = 0x2019;
                _unicode[0x60] = 0x2018;

                for (int i = 0x80; i < 0xA0; i++)
                {
                    _unicode[i] = 0;
                }

                for (int i = 0xA0; i < 256; i++)
                {
                    _unicode[i] = StandardHigh[i - 0xA0];
                }
            }
            else if (name == "WinAnsiEncoding" || (name == null && !_symbolic) || name == "MacExpertEncoding")
            {
                for (int i = 0x80; i < 0xA0; i++)
                {
                    _unicode[i] = WinAnsiHigh[i - 0x80];
                }
            }

            List<object> differences = dictionary == null ? null : _file.Array(_file.Get(dictionary, "Differences"));

            if (differences == null)
            {
                return;
            }

            int code = 0;

            foreach (object item in differences)
            {
                object value = _file.Resolve(item);

                if (value is double number)
                {
                    code = (int)number;
                }
                else if (value is PdfName glyph)
                {
                    if (code >= 0 && code < 256)
                    {
                        _unicode[code] = UnicodeOfGlyph(glyph.Value, _unicode[code]);
                    }

                    code++;
                }
            }
        }

        private static int UnicodeOfGlyph(string name, int fallback)
        {
            if (name.Length == 1)
            {
                return name[0];
            }

            if (GlyphNames.TryGetValue(name, out int known))
            {
                return known;
            }

            if (
                name.Length == 7
                && name.StartsWith("uni", StringComparison.Ordinal)
                && int.TryParse(name.Substring(3), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int hex)
            )
            {
                return hex;
            }

            if (
                name.Length >= 2
                && name[0] == 'u'
                && int.TryParse(name.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int plain)
                && name.Length <= 7
            )
            {
                return plain;
            }

            return fallback;
        }

        private void ReadToUnicode(PdfDict dictionary)
        {
            PdfStream stream = _file.Stream(_file.Get(dictionary, "ToUnicode"));

            if (stream == null)
            {
                return;
            }

            byte[] bytes;

            try
            {
                bytes = _file.Decode(stream);
            }
            catch (PdfException)
            {
                return;
            }

            var parser = new PdfParser(bytes, 0, bytes.Length, false);
            var items = new List<object>();
            string mode = null;
            long maxCode = IsTwoByte ? 0xFFFFL : 0xFFL;
            int written = 0;

            while (!parser.AtEnd && written < MostFontTableWrites)
            {
                object item = parser.Read();

                if (item is PdfKeyword keyword)
                {
                    switch (keyword.Value)
                    {
                        case "beginbfchar":
                            mode = "char";
                            items.Clear();
                            continue;
                        case "beginbfrange":
                            mode = "range";
                            items.Clear();
                            continue;
                        case "endbfchar":
                        case "endbfrange":
                            mode = null;
                            continue;
                    }
                }

                if (mode == null)
                {
                    continue;
                }

                items.Add(item);

                if (mode == "char" && items.Count == 2)
                {
                    if (items[0] is PdfString src && items[1] is PdfString dst)
                    {
                        long code = Code(src.Bytes);

                        if (code >= 0 && code <= maxCode)
                        {
                            _toUnicode[(int)code] = Utf16(dst.Bytes);
                            written++;
                        }
                    }

                    items.Clear();
                }
                else if (mode == "range" && items.Count == 3)
                {
                    if (items[0] is PdfString lo && items[1] is PdfString hi)
                    {
                        long from = Code(lo.Bytes);
                        long hiCode = Code(hi.Bytes);

                        if (from >= 0 && hiCode >= from && from <= maxCode)
                        {
                            long to = Math.Min(hiCode, maxCode);

                            if (items[2] is PdfString start)
                            {
                                string text = Utf16(start.Bytes);

                                for (long c = from; c <= to && text.Length > 0 && written < MostFontTableWrites; c++)
                                {
                                    _toUnicode[(int)c] =
                                        text.Substring(0, text.Length - 1) + (char)(text[text.Length - 1] + (c - from));
                                    written++;
                                }
                            }
                            else if (items[2] is List<object> list)
                            {
                                for (
                                    long c = from;
                                    c <= to && c - from < list.Count && written < MostFontTableWrites;
                                    c++
                                )
                                {
                                    if (list[(int)(c - from)] is PdfString each)
                                    {
                                        _toUnicode[(int)c] = Utf16(each.Bytes);
                                        written++;
                                    }
                                }
                            }
                        }
                    }

                    items.Clear();
                }
            }
        }

        private static long Code(byte[] bytes)
        {
            if (bytes.Length == 0)
            {
                return -1;
            }

            long code = 0;

            foreach (byte b in bytes)
            {
                code = (code << 8) | b;

                if (code > 0xFFFFL)
                {
                    return -1;
                }
            }

            return code;
        }

        private static string Utf16(byte[] bytes) =>
            bytes.Length < 2
                ? (bytes.Length == 1 ? ((char)bytes[0]).ToString() : string.Empty)
                : Encoding.BigEndianUnicode.GetString(bytes);

        /// <summary>Splits the bytes of a string shown into the codes of the font: one byte each, or two for a Type 0 font.</summary>
        public IEnumerable<int> Codes(byte[] bytes)
        {
            if (!IsTwoByte)
            {
                foreach (byte b in bytes)
                {
                    yield return b;
                }

                yield break;
            }

            for (int i = 0; i + 1 < bytes.Length; i += 2)
            {
                yield return (bytes[i] << 8) | bytes[i + 1];
            }
        }

        /// <summary>Gets the advance of a code in thousandths of an em.</summary>
        public double Width(int code)
        {
            if (IsTwoByte)
            {
                return _cidWidths.TryGetValue(code, out double w) ? w : _defaultWidth;
            }

            double width = code >= 0 && code < 256 ? _widths[code] : 0.0;

            if (width <= 0.0 && _program != null)
            {
                int glyph = GlyphOf(code);
                double advance = _program.Advance(glyph);

                if (advance > 0.0)
                {
                    return advance * 1000.0 / _program.UnitsPerEm;
                }
            }

            return width;
        }

        /// <summary>Gets the text a code stands for: its ToUnicode entry, else its character by the encoding.</summary>
        public string TextOf(int code)
        {
            if (_toUnicode.TryGetValue(code, out string text))
            {
                return text;
            }

            if (IsTwoByte)
            {
                return _unicodeCodes && code >= 32 && code <= 0xFFFF && (code < 0xD800 || code > 0xDFFF)
                    ? ((char)code).ToString()
                    : string.Empty;
            }

            int u = code >= 0 && code < 256 ? _unicode[code] : 0;
            return u > 0 && u < 0x10000 ? ((char)u).ToString() : string.Empty;
        }

        private int GlyphOf(int code)
        {
            if (_program == null)
            {
                return 0;
            }

            if (IsTwoByte)
            {
                if (_cidToGid != null)
                {
                    return 2 * code + 1 < _cidToGid.Length ? (_cidToGid[2 * code] << 8) | _cidToGid[2 * code + 1] : 0;
                }

                return code;
            }

            int glyph = 0;

            // A font that is not symbolic reads its codes by Unicode, with or without an Encoding (without one, as WinAnsi: 0x80 is the euro).
            if (!_symbolic)
            {
                glyph = _program.GlyphOfUnicode(code < 256 ? _unicode[code] : code);
            }

            if (glyph == 0)
            {
                glyph = _program.GlyphOfCode(code);
            }

            if (glyph == 0 && _program.GlyphOfUnicode(code) is int byUnicode && byUnicode > 0)
            {
                glyph = byUnicode;
            }

            return glyph;
        }

        /// <summary>Gives the outline of the glyph of a code in the font's units, each contour as x and y in turn, y up; null where the font has none.</summary>
        public IReadOnlyList<double[]> Outline(int code) => _program?.Outline(GlyphOf(code));
    }
}
