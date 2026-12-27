using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The letters of a face measured for laying an MTEXT out as AutoCAD lays it: how far each moves the pen and the box of
    /// its ink, for a text one unit high at the font's own width. An SHX font by its strokes; a TrueType font by the outlines
    /// of its file, read as the library reads them (<see cref="DxfTrueTypeFont"/>), since AutoCAD sets a line by its ink and
    /// not by its advances; where no file is found, by the canvas's measure
    /// (<see cref="CadTrueTypeFonts.MeasureWidth"/>) or 0.6 of the height a letter, the ink taken as the whole advance.
    /// Arial's A is 0.9107 wide and inked from -0.0027 to 0.9134, up to 1.
    /// </summary>
    internal sealed class CadTextInk
    {
        /// <summary>How far a hard space moves the pen in an SHX font, which has none: AutoCAD draws it from Arial, 569 units of its 1466 (0.97033 at 2.5 high).</summary>
        private const double HardSpace = 569.0 / 1466.0;

        private const int MostFiles = 256;

        /// <summary>The em, in heights of the text, of a face whose file is not read: a capital taken as 0.72 of the
        /// em.</summary>
        internal const double UnreadEmPerHeight = 1.0 / 0.72;

        // By the name alone, one table for each of regular, bold, italic and both: asked for every text drawn, and on
        // .NET Framework a key of the three together costs several times a string's.
        private static readonly ConcurrentDictionary<string, double>[] Sizes =
        {
            new ConcurrentDictionary<string, double>(),
            new ConcurrentDictionary<string, double>(),
            new ConcurrentDictionary<string, double>(),
            new ConcurrentDictionary<string, double>(),
        };

        // The cells of the faces (Cell), by the name, regular, bold, italic and both as Sizes are kept: asked for every
        // TrueType text of a drawing when its extents are found, and finding a face's file costs more than its letters do.
        private static readonly ConcurrentDictionary<string, double[]>[] Cells =
        {
            new ConcurrentDictionary<string, double[]>(),
            new ConcurrentDictionary<string, double[]>(),
            new ConcurrentDictionary<string, double[]>(),
            new ConcurrentDictionary<string, double[]>(),
        };

        private static readonly ConditionalWeakTable<CadFontFace, CadTextInk[]> Kept =
            new ConditionalWeakTable<CadFontFace, CadTextInk[]>();
        private static readonly Dictionary<string, DxfTrueTypeFont> Files = new Dictionary<string, DxfTrueTypeFont>(
            StringComparer.OrdinalIgnoreCase
        );
        private static readonly Dictionary<string, byte[]> Contents = new Dictionary<string, byte[]>(
            StringComparer.OrdinalIgnoreCase
        );

        private readonly CadFontFace _face;
        private readonly bool _bold;
        private readonly bool _italic;
        private readonly bool _ofText;
        private readonly Func<string, bool, bool, string, double> _measure;
        private readonly DxfTrueTypeFont _file;
        private readonly bool _readFailed;
        private readonly string _path;
        private readonly int _index;
        private readonly Dictionary<int, Letter> _letters = new Dictionary<int, Letter>();
        private readonly Dictionary<double, Dictionary<int, double[]>> _leans =
            new Dictionary<double, Dictionary<int, double[]>>();
        private double _drawFactor = double.NaN;

        private CadTextInk(
            CadFontFace face,
            bool bold,
            bool italic,
            bool ofText,
            Func<string, bool, bool, string, double> measure
        )
        {
            _face = face;
            _ofText = ofText;
            _bold = bold;
            _italic = italic;
            _measure = face.Shx == null ? measure : null;

            if (face.Shx == null)
            {
                _path = CadTrueTypeFonts.FaceFileOf(face.Name, bold, italic, out _index);
                _file = FileOf(_path, _index, out _readFailed);
            }
        }

        /// <summary>Whether the face is an SHX font.</summary>
        internal bool IsShx => _face.Shx != null;

        /// <summary>Whether the face is the presenter's own font, <see cref="CadFonts.BuiltIn"/>, the one SHX font whose stack gap is measured against AutoCAD.</summary>
        internal bool IsBuiltIn => _face.Shx != null && CadFonts.IsBuiltIn(_face.Name);

        /// <summary>The TrueType file the letters are read from; null for an SHX font and where no file is found.</summary>
        internal DxfTrueTypeFont TrueType => _file;

        /// <summary>Whether the ink of the letters is read, from an SHX font or a TrueType file; false where only their widths are known.</summary>
        internal bool IsRead => _face.Shx != null || _file != null;

        /// <summary>
        /// The factor the canvas's letters are widened by to be as wide as the file's: the canvas sets a font by the
        /// same capital (<see cref="EmPerHeight"/>), so it is 1 but for how its measure rounds the advances; 1 for an
        /// SHX font, with no canvas measure or no file.
        /// </summary>
        internal double DrawFactor
        {
            get
            {
                lock (_letters)
                {
                    if (double.IsNaN(_drawFactor))
                    {
                        double factor = 1.0;
                        DxfFont.Glyph h = _file?.GlyphOf('H');

                        if (_measure != null && h != null)
                        {
                            double drawn = _measure(_face.Name, _bold, _italic, "H");
                            factor = drawn > 1E-9 ? h.Advance / _file.Above / drawn : 1.0;
                        }

                        _drawFactor = factor > 0.5 && factor < 2.0 ? factor : 1.0;
                    }

                    return _drawFactor;
                }
            }
        }

        /// <summary>
        /// The advance of a letter, in heights of the text, under the tracking of an MTEXT (<c>\T</c>), as AutoCAD 2021 sets it:
        /// in an SHX font times the factor, in a TrueType one with the factor's part above 1 of the average character width of
        /// the font (its OS/2 table) added, the same for every letter, so that "AA" of arial.ttf 10 high is 18.66 wide and
        /// 30.99 under <c>\T2;</c>. A face whose file is not read takes the factor.
        /// </summary>
        /// <param name="advance">The advance of the letter, not tracked.</param>
        /// <param name="track">The tracking factor, 1 for none.</param>
        internal double Tracked(double advance, double track)
        {
            if (track == 1.0 || _face.Shx != null || _file == null)
            {
                return advance * track;
            }

            double average = AverageWidth;
            return average > 0.0 ? advance + ((track - 1.0) * average) : advance * track;
        }

        // The average character width of the font's OS/2 table, in heights of the text; nought where it is not read.
        private double AverageWidth
        {
            get
            {
                if (_average < 0.0)
                {
                    CadFontMetrics metrics = CadFontMetrics.OfFace(_path, _index);
                    _average = metrics == null ? 0.0 : metrics.AverageWidth / (double)_file.Above;
                }

                return _average;
            }
        }

        private double _average = -1.0;

        /// <summary>
        /// The measure of a face in its regular, bold or italic cut, made once for the face and current canvas measure. A TEXT
        /// takes a letter its face has not from the font Windows links to the face, where the library measures it as AutoCAD
        /// 2021 does: "%%c" of tahoma.ttf 100 high is MS UI Gothic's, 68.77 wide, where an MTEXT's stays Tahoma's U+00D8.
        /// </summary>
        /// <param name="face">The face.</param>
        /// <param name="bold">Whether the bold cut.</param>
        /// <param name="italic">Whether the italic cut.</param>
        /// <param name="ofText">Whether the letters are a TEXT's.</param>
        internal static CadTextInk Of(CadFontFace face, bool bold, bool italic, bool ofText = false)
        {
            Func<string, bool, bool, string, double> measure = face.Shx != null ? null : CadTrueTypeFonts.MeasureWidth;
            CadTextInk[] cuts = Kept.GetValue(face, f => new CadTextInk[8]);
            int cut = face.Shx != null ? 0 : (bold ? 1 : 0) + (italic ? 2 : 0) + (ofText ? 4 : 0);

            lock (cuts)
            {
                CadTextInk ink = cuts[cut];

                if (ink == null || (face.Shx == null && !Equals(ink._measure, measure)))
                {
                    ink = new CadTextInk(face, (cut & 1) != 0, (cut & 2) != 0, (cut & 4) != 0, measure);

                    // A file that could not be read for a reason that may pass (it is held open, the disk is slow) is read again by the next
                    // call, not left unread for as long as the face lives.
                    if (!ink._readFailed)
                    {
                        cuts[cut] = ink;
                    }
                }

                return ink;
            }
        }

        /// <summary>The em the canvas sets a face at, for a face whose file is not read here; null without a
        /// canvas.</summary>
        internal static Func<string, bool, bool, double> CanvasEm { get; set; }

        /// <summary>
        /// The size every TrueType letter is set at, as AutoCAD 2021 sets it: the em, in heights of the text, that puts
        /// the top of the capital A of the face's file at the height. 2048 / 1466 = 1.397 for Arial, 2048 / 1387 =
        /// 1.477 for Times New Roman. A family or TrueType file the machine has not is drawn in Arial, and takes
        /// Arial's. A later face of a collection (MS PGothic in msgothic.ttc) is read at its place in the file, and a font
        /// of the symbol encoding (.VnTimeH) by its own codes. Where the file is not read here (a font of PostScript
        /// outlines, an .otf) it is the canvas's (<see cref="CanvasEm"/>), which reads the face it draws, and
        /// <see cref="UnreadEmPerHeight"/> with no canvas. Read once for a face. The vector pictures and the text
        /// editors take it from here; the canvas, the plot and the stamp read the same from the face they draw
        /// (<c>SkiaCanvasRenderer.EmPerHeightOf</c>).
        /// </summary>
        /// <param name="name">The family, or a font file; Arial for none.</param>
        /// <param name="bold">Whether bold.</param>
        /// <param name="italic">Whether italic.</param>
        internal static double EmPerHeight(string name, bool bold, bool italic)
        {
            Func<string, bool, bool, double> canvas = CanvasEm;
            ConcurrentDictionary<string, double> sizes = Sizes[(bold ? 1 : 0) + (italic ? 2 : 0)];
            string key = name ?? string.Empty;

            if (sizes.TryGetValue(key, out double kept))
            {
                return kept;
            }

            string path = CadTrueTypeFonts.FaceFileOf(name, bold, italic, out int index)
                ?? PathOfSubstitute(name, bold, italic);
            DxfTrueTypeFont file = FileOf(path, index, out bool readFailed);
            CadFontMetrics metrics = file == null ? null : CadFontMetrics.OfFace(path, index);
            double em =
                metrics != null ? metrics.UnitsPerEm / file.Above
                : canvas != null ? canvas(name, bold, italic)
                : UnreadEmPerHeight;

            // As in Of: what could not be read for a reason that may pass is read again by the next call.
            if (!readFailed && (metrics != null || (file == null && canvas != null)))
            {
                sizes[key] = em;
            }

            return em;
        }

        /// <summary>
        /// The cell of a TrueType face, in heights of the text: how far above and below the baseline its Windows ascent and
        /// descent reach, which is what AutoCAD 2021 takes for the extents of a text (arial.ttf: 1.2647 above and 0.2960
        /// below, so that a TEXT 10 high has EXTMAX 12.647 above its baseline and EXTMIN 2.960 below it, whatever its
        /// letters). The face the machine has not is Arial's, as it is drawn. False where no file of the face is read.
        /// </summary>
        /// <param name="name">The family, or a font file; Arial for none.</param>
        /// <param name="bold">Whether bold.</param>
        /// <param name="italic">Whether italic.</param>
        /// <param name="ascent">How far the cell reaches above the baseline.</param>
        /// <param name="descent">How far the cell reaches below the baseline.</param>
        internal static bool Cell(string name, bool bold, bool italic, out double ascent, out double descent)
        {
            ConcurrentDictionary<string, double[]> cells = Cells[(bold ? 1 : 0) + (italic ? 2 : 0)];
            string key = name ?? string.Empty;

            if (!cells.TryGetValue(key, out double[] cell))
            {
                string path = CadTrueTypeFonts.FaceFileOf(name, bold, italic, out int index)
                    ?? PathOfSubstitute(name, bold, italic);
                CadFontMetrics metrics = path == null ? null : CadFontMetrics.OfFace(path, index);

                // A file not read is asked for again by the next call, as in Of.
                if (metrics == null)
                {
                    ascent = 0.0;
                    descent = 0.0;
                    return false;
                }

                double em = EmPerHeight(name, bold, italic);
                cell = new[] { metrics.Ascent * em, metrics.Descent * em };
                cells[key] = cell;
            }

            ascent = cell[0];
            descent = cell[1];
            return true;
        }

        /// <summary>
        /// The file of the face the canvas draws where none is found by the name: the family of a TrueType file's name
        /// where the machine has it, else Arial. Null for an SHX font, and for a family the machine has whose face is
        /// not read.
        /// </summary>
        private static string PathOfSubstitute(string name, bool bold, bool italic)
        {
            if (CadTrueTypeFonts.SafeExtension(name) == ".shx")
            {
                return null;
            }

            string family = CadTrueTypeFonts.IsTrueTypePath(name)
                ? CadTrueTypeFonts.SafeFileNameWithoutExtension(name)
                : name?.Trim();

            if (!CadTrueTypeFonts.Families.Contains(family, StringComparer.OrdinalIgnoreCase))
            {
                return CadTrueTypeFonts.PathOf(null, bold, italic);
            }

            return CadTrueTypeFonts.PathOf(family, bold, italic);
        }

        /// <summary>The letters <see cref="DrawnDot"/> may draw as others.</summary>
        internal static readonly char[] Redrawn = { '\u00B7', '\u2205' };

        /// <summary>
        /// Some letters as a font draws them: the middle dot U+00B7 as the font's bullet operator U+2219, where the font has
        /// no U+00B7 and has U+2219. The TCVN fonts (.VnTimeH, .VnArialH) keep the glyph of the code B7, their ã, at U+2219
        /// alone, so "Mã" typed in them is M and U+00B7. And the diameter sign U+2205 of %%c as the font's U+00D8 (Ø), where
        /// the font has no U+2205 and has U+00D8, as AutoCAD 2021 draws and measures it (arial.ttf has no U+2205). A font
        /// that has the letter, or neither, keeps it. The result is as long as what was given, so that places in it stay.
        /// </summary>
        /// <param name="text">The letters.</param>
        /// <param name="has">Whether the font has a glyph of a code point.</param>
        internal static string DrawnDot(string text, Func<int, bool> has)
        {
            if (!has(0x00B7) && has(0x2219))
            {
                text = text.Replace('\u00B7', '\u2219');
            }

            return text.IndexOf('\u2205') >= 0 && !has(0x2205) && has(0x00D8) ? text.Replace('\u2205', '\u00D8') : text;
        }

        /// <summary>Reads the Unicode code point at <paramref name="index"/>, combining a valid UTF-16 surrogate pair into one code point (<paramref name="units"/> = 2).</summary>
        internal static int CodePointAt(string text, int index, out int units)
        {
            char first = text[index];

            if (char.IsHighSurrogate(first) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
            {
                units = 2;
                return char.ConvertToUtf32(first, text[index + 1]);
            }

            units = 1;
            return first;
        }

        private bool CanCache(int c) => _face.Big == null || (c < 0x80 && !_face.Big.Opens(c));

        /// <summary>The letter at a place of some letters, read on past it: two units of a surrogate pair, or the two bytes of a big font's letter, are one.</summary>
        internal Letter Next(string text, ref int i)
        {
            int c = CodePointAt(text, i, out int units);
            bool keeps = CanCache(c);

            lock (_letters)
            {
                if (keeps && _letters.TryGetValue(c, out Letter kept))
                {
                    i += units;
                    return kept;
                }

                Letter letter = _face.Shx != null ? OfStrokes(text, ref i, c) : OfOutline(text, ref i, c);

                if (keeps)
                {
                    _letters[c] = letter;
                }

                return letter;
            }
        }

        /// <summary>
        /// The left and right of a letter's ink when it leans: each point moved along the line by its height times the lean
        /// (the tangent of the oblique angle over the width factor). At 15 degrees opencad2d's t reaches 0.1376 of the height
        /// further right. Left as given where the letter's points are not known.
        /// </summary>
        internal void Lean(string text, int i, double lean, ref double left, ref double right)
        {
            int c = CodePointAt(text, i, out _);
            bool keeps = CanCache(c);

            lock (_letters)
            {
                if (!_leans.TryGetValue(lean, out Dictionary<int, double[]> ofLean))
                {
                    ofLean = new Dictionary<int, double[]>();
                    _leans[lean] = ofLean;
                }

                if (!keeps || !ofLean.TryGetValue(c, out double[] span))
                {
                    span = Leaning(text, i, c, lean);

                    if (keeps)
                    {
                        ofLean[c] = span;
                    }
                }

                if (span != null)
                {
                    left = span[0];
                    right = span[1];
                }
            }
        }

        private double[] Leaning(string text, int i, int c, double lean)
        {
            bool inked = false;
            double left = 0.0;
            double right = 0.0;

            if (_face.Shx != null)
            {
                ShxFont from = null;
                ShxGlyph glyph =
                    c == 0xA0 && !ShxText.HasOwnGlyph(_face.Shx, 0xA0)
                        ? null
                        : ShxText.Pick(_face, text, ref i, out from);

                if (glyph == null || from == null)
                {
                    return null;
                }

                double scale = 1.0 / from.Above;

                foreach (double[] stroke in glyph.Strokes)
                {
                    for (int p = 0; p + 1 < stroke.Length; p += 2)
                    {
                        double x = (stroke[p] + (stroke[p + 1] * lean)) * scale;
                        left = inked ? Math.Min(left, x) : x;
                        right = inked ? Math.Max(right, x) : x;
                        inked = true;
                    }
                }

                for (int p = 0; inked && p + 1 < glyph.Reach.Count; p += 2)
                {
                    double x = (glyph.Reach[p] + (glyph.Reach[p + 1] * lean)) * scale;
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                }
            }
            else
            {
                DxfFont.Glyph glyph = OwnGlyph(c) ?? (c == 0x2205 ? _file?.GlyphOf(0x00D8) : null);

                if (glyph == null || !glyph.HasInk)
                {
                    return null;
                }

                double scale = 1.0 / _file.Above;

                for (int k = 0; k < glyph.Xs.Length; k++)
                {
                    double x = (glyph.Xs[k] + (glyph.Ys[k] * lean)) * scale;
                    left = inked ? Math.Min(left, x) : x;
                    right = inked ? Math.Max(right, x) : x;
                    inked = true;
                }
            }

            return inked ? new[] { left, right } : null;
        }

        private Letter OfStrokes(string text, ref int i, int c)
        {
            if (c == 0xA0 && !ShxText.HasOwnGlyph(_face.Shx, 0xA0))
            {
                i++;
                return new Letter(HardSpace, 0.0, 0.0, 0.0, 0.0, false);
            }

            ShxGlyph glyph = ShxText.Pick(_face, text, ref i, out ShxFont from);

            if (glyph == null)
            {
                return new Letter(0.0, 0.0, 0.0, 0.0, 0.0, false);
            }

            double scale = 1.0 / from.Above;
            bool inked = false;
            double left = 0.0;
            double right = 0.0;
            double bottom = 0.0;
            double top = 0.0;

            foreach (double[] stroke in glyph.Strokes)
            {
                for (int p = 0; p + 1 < stroke.Length; p += 2)
                {
                    double x = stroke[p] * scale;
                    double y = stroke[p + 1] * scale;
                    left = inked ? Math.Min(left, x) : x;
                    right = inked ? Math.Max(right, x) : x;
                    bottom = inked ? Math.Min(bottom, y) : y;
                    top = inked ? Math.Max(top, y) : y;
                    inked = true;
                }
            }

            // An arc reaches further for AutoCAD's measure than its strokes go (ShxGlyph.Reach).
            for (int p = 0; inked && p + 1 < glyph.Reach.Count; p += 2)
            {
                left = Math.Min(left, glyph.Reach[p] * scale);
                right = Math.Max(right, glyph.Reach[p] * scale);
                bottom = Math.Min(bottom, glyph.Reach[p + 1] * scale);
                top = Math.Max(top, glyph.Reach[p + 1] * scale);
            }

            return new Letter(glyph.Advance * scale, left, right, bottom, top, inked);
        }

        /// <summary>How wide and how high (in heights of the text) AutoCAD 2021 sets a Han character or the empty set where the face has none; false for the others.</summary>
        private static bool Substitute(int c, out double wide, out double high)
        {
            bool han = (c >= 0x4E00 && c <= 0x9FFF) || (c >= 0x3400 && c <= 0x4DBF) || (c >= 0xF900 && c <= 0xFAFF);
            wide = han ? 2.7095 / 2.5 : 2.4454 / 2.5;
            high = han ? 3.2821 / 2.5 : 2.6927 / 2.5;
            return han || c == 0x2205;
        }

        /// <summary>The family of the linked font a letter of a TEXT of this face is taken from; null for one that is not.</summary>
        internal string LinkedFamilyOf(int c) =>
            _ofText && _file != null
                ? _linked.GetOrAdd(c, number => _file.LinkedTextFaceOf(number, out _)?.TypeFace)
                : null;

        // Asked for by the canvas at every frame; the library looks the letter up in the lists of linked fonts each time.
        private readonly ConcurrentDictionary<int, string> _linked = new ConcurrentDictionary<int, string>();

        // The letter of the face's file, and for a TEXT that of a font linked to it where the file has none.
        private DxfFont.Glyph OwnGlyph(int c) => _ofText ? _file?.TextGlyphOf(c) : _file?.GlyphOf(c);

        private Letter OfOutline(string text, ref int i, int c)
        {
            int from = i;
            i += c > 0xFFFF ? 2 : 1;
            bool blank = c == ' ' || c == 0xA0 || c == '\t';
            // AutoCAD 2021 substitutes U+00D8 (Ø) from the same TrueType font when U+2205 (∅) is absent (arial.ttf: ∅40, %%c40, Ø40 all measure 6.292633 x 2.692701 at height 2.5).
            DxfFont.Glyph glyph = OwnGlyph(c == '\t' ? ' ' : c) ?? (c == 0x2205 ? _file?.GlyphOf(0x00D8) : null);

            if (glyph == null)
            {
                // Without a measure from the canvas, a letter the face lacks is as wide and high as the font AutoCAD 2021 draws it
                // from instead (SimSun for a Han character, the symbol font of Windows for the empty set): U+4E2D of arial.ttf 2.5
                // high is 2.7095 wide and 3.2821 high, U+2205 2.4454 wide and 2.6927 high. With a canvas the width is the
                // canvas's, which draws the letter, and the height still AutoCAD's: a dimension stands as high above its line.
                double wide = 0.0;
                double high = 1.0;
                bool substituted = !blank && Substitute(c, out wide, out high);

                if (_measure == null && substituted)
                {
                    return new Letter(wide, 0.0, wide, 0.0, high, true);
                }

                double advance =
                    _measure != null
                        ? _measure(_face.Name, _bold, _italic, c == '\t' ? " " : text.Substring(from, i - from))
                        : 0.6;
                return new Letter(
                    advance,
                    0.0,
                    blank ? 0.0 : advance,
                    0.0,
                    blank ? 0.0
                        : substituted ? high
                        : 1.0,
                    !blank
                );
            }

            double scale = 1.0 / _file.Above;

            if (blank || !glyph.HasInk)
            {
                return new Letter(glyph.Advance * scale, 0.0, 0.0, 0.0, 0.0, false);
            }

            double left = glyph.Xs[0];
            double right = left;
            double bottom = glyph.Ys[0];
            double top = bottom;

            for (int k = 1; k < glyph.Xs.Length; k++)
            {
                left = Math.Min(left, glyph.Xs[k]);
                right = Math.Max(right, glyph.Xs[k]);
                bottom = Math.Min(bottom, glyph.Ys[k]);
                top = Math.Max(top, glyph.Ys[k]);
            }

            return new Letter(glyph.Advance * scale, left * scale, right * scale, bottom * scale, top * scale, true);
        }

        /// <summary>
        /// The font of a file, read once; null where there is none, or its outlines are not TrueType's (kept, as the file is no
        /// font). A file that cannot be read at all (an <see cref="IOException"/>, as one held open by another program gives, or
        /// a refused access) is null too, <paramref name="readFailed"/> set, and not kept: it is read again the next time.
        /// </summary>
        private static DxfTrueTypeFont FileOf(string path, int index, out bool readFailed)
        {
            readFailed = false;

            if (string.IsNullOrEmpty(path) || CadTrueTypeFonts.HasInvalidPathChars(path))
            {
                return null;
            }

            long length;
            long ticks;

            try
            {
                var info = new FileInfo(path);

                if (!info.Exists)
                {
                    readFailed = true;
                    return null;
                }

                length = info.Length;
                ticks = info.LastWriteTimeUtc.Ticks;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                GeometryHelperLog.Warn("CadTextInk: the font " + path + " could not be read.", exception);
                readFailed = true;
                return null;
            }
            catch (ArgumentException exception)
            {
                GeometryHelperLog.Warn("CadTextInk: the font " + path + " could not be read.", exception);
                return null;
            }

            string file = path + "|" + length + "|" + ticks;
            string key = file + "|" + index;

            lock (Files)
            {
                if (!Files.TryGetValue(key, out DxfTrueTypeFont font))
                {
                    try
                    {
                        // The faces of a collection share the file's bytes, which each font keeps: msgothic.ttc is 9 MB.
                        if (!Contents.TryGetValue(file, out byte[] contents))
                        {
                            contents = File.ReadAllBytes(path);
                            Contents[file] = contents;
                        }

                        font = DxfTrueTypeFont.Read(contents, index);
                    }
                    catch (Exception exception)
                        when (exception is IOException || exception is UnauthorizedAccessException)
                    {
                        GeometryHelperLog.Warn("CadTextInk: the font " + path + " could not be read.", exception);
                        readFailed = true;
                        return null;
                    }
                    catch (Exception exception)
                        when (exception is ArgumentException || exception is IndexOutOfRangeException)
                    {
                        GeometryHelperLog.Warn("CadTextInk: the font " + path + " could not be read.", exception);
                        font = null;
                    }

                    if (Files.Count >= MostFiles)
                    {
                        Files.Clear();
                        Contents.Clear();
                    }

                    Files[key] = font;
                }

                return font;
            }
        }

        /// <summary>A letter one unit high: how far it moves the pen, and the box of its ink from where the pen stood on the baseline.</summary>
        internal struct Letter
        {
            internal Letter(double advance, double left, double right, double bottom, double top, bool hasInk)
            {
                Advance = advance;
                Left = left;
                Right = right;
                Bottom = bottom;
                Top = top;
                HasInk = hasInk;
            }

            internal double Advance { get; }

            internal double Left { get; }

            internal double Right { get; }

            internal double Bottom { get; }

            internal double Top { get; }

            internal bool HasInk { get; }
        }
    }
}
