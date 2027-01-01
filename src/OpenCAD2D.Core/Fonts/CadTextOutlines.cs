using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The outlines of a text drawn in a TrueType font, for the commands that turn words into lines (TXTEXP): the contours of
    /// each letter of the font's file (<see cref="DxfTrueTypeFont.OutlineOf"/>), set along the baseline by their advances at the
    /// text's height (the top of the font's A is one height up), the width factor across, each letter leaning by the slant from
    /// the baseline, the whole held at its alignment point as the display holds a text (left, centre or right by the advances
    /// of the words; baseline, bottom, middle or top by the height and the font's depth), turned over where drawn backwards, then
    /// turned and put in the drawing. An SHX font has its strokes already (<see cref="DisplayText2.Strokes"/>).
    /// </summary>
    internal static class CadTextOutlines
    {
        // The faces a letter the font lacks is looked for in, in this order: those of the canvas (CadGlyphFallback), then
        // the fonts of Windows the canvas is given for Chinese, Japanese and Korean, whose letters none of the four has.
        private static readonly CadFontFace[] Fallbacks = new[]
        {
            "Arial",
            "Segoe UI", // not translated: a font name
            "Tahoma",
            "Times New Roman", // not translated: a font name
            "Microsoft YaHei", // not translated: a font name
            "Malgun Gothic", // not translated: a font name
            "MS Gothic", // not translated: a font name
            "Microsoft JhengHei", // not translated: a font name
            "SimSun",
        }
            .Select(name => new CadFontFace(name, null, null, null))
            .ToArray();

        // The faces the canvas names, kept: what is read of a font's file is kept by the face it was read for.
        private static readonly ConcurrentDictionary<string, CadFontFace> Named = new ConcurrentDictionary<
            string,
            CadFontFace
        >(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The font the canvas draws a letter a face lacks from, where it has it (<see cref="CadTrueTypeFonts.FallbackFamily"/>),
        /// so that the outlines are those of the letters shown and measured; else the first of the fallback fonts, in the
        /// weight and slant asked, that has the letter; null where none has it. The canvas draws its font at the em of the
        /// text's, not as high in its capitals: <paramref name="em"/> is what the size by the capitals is multiplied by
        /// for that, 1 for a font of the list.
        /// </summary>
        private static DxfTrueTypeFont Fallback(string fontName, int number, bool bold, bool italic, out double em)
        {
            em = 1.0;
            string shown = CadTrueTypeFonts.FallbackFamily?.Invoke(fontName, bold, italic, number);

            if (shown != null)
            {
                CadFontFace face = Named.GetOrAdd(shown, name => new CadFontFace(name, null, null, null));

                if (Having(face, number, bold, italic) is DxfTrueTypeFont drawn)
                {
                    if (CadTextInk.CanvasEm != null)
                    {
                        em = CadTextInk.CanvasEm(fontName, bold, italic) / CadTextInk.CanvasEm(shown, bold, italic);
                    }

                    return drawn;
                }
            }

            foreach (CadFontFace face in Fallbacks)
            {
                if (Having(face, number, bold, italic) is DxfTrueTypeFont file)
                {
                    return file;
                }
            }

            return null;
        }

        private static DxfTrueTypeFont Having(CadFontFace face, int number, bool bold, bool italic)
        {
            DxfTrueTypeFont file = CadTextInk.Of(face, bold, italic).TrueType;
            return file != null && file.Above > 0.0 && file.GlyphOf(number) != null ? file : null;
        }

        /// <summary>The contours of a letter taken from a font of another size, as high as the font's own capitals; the contours themselves where the factor is 1.</summary>
        private static IReadOnlyList<double[]> Scaled(IReadOnlyList<double[]> outline, double factor)
        {
            if (factor == 1.0)
            {
                return outline;
            }

            return outline.Select(contour => contour.Select(v => v * factor).ToArray()).ToList();
        }

        /// <summary>A letter of a text as it is set: the font it is taken from and where it stands, before the turn of the text.</summary>
        internal readonly struct Letter
        {
            internal Letter(DxfTrueTypeFont font, int number, double unit, double pen, double start, double baseline)
            {
                Font = font;
                Number = number;
                Unit = unit;
                Pen = pen;
                Start = start;
                Baseline = baseline;
            }

            /// <summary>The font the outline is taken from, the text's own or the one that has the letter.</summary>
            internal DxfTrueTypeFont Font { get; }

            /// <summary>The code point.</summary>
            internal int Number { get; }

            /// <summary>What the outline of <see cref="Font"/> is scaled by to stand as high as the text's own font's.</summary>
            internal double Unit { get; }

            /// <summary>How far along its line the letter starts, in units of the text's own font.</summary>
            internal double Pen { get; }

            /// <summary>Where its line starts from the text's point, by the alignment, in the drawing's units.</summary>
            internal double Start { get; }

            /// <summary>The height of its baseline from the text's point.</summary>
            internal double Baseline { get; }
        }

        /// <summary>
        /// The letters of a text with ink, each in its place: a point <c>(u, v)</c> of a letter's outline, scaled by its
        /// <see cref="Letter.Unit"/>, lies <c>Start + (Pen + u) * Across + v * Scale * Slant</c> along the baseline and
        /// <c>v * Scale + Baseline</c> above it, then is turned over where drawn backwards, turned and put at the text's point.
        /// </summary>
        internal sealed class Setting
        {
            internal List<Letter> Letters { get; } = new List<Letter>();

            internal double Scale { get; set; }

            internal double Across { get; set; }

            internal double Slant { get; set; }

            internal double Cos { get; set; }

            internal double Sin { get; set; }

            /// <summary>The six numbers <c>a b c d tx ty</c> that put a point <c>(x, y)</c> of a letter's own outline at <c>(a x + c y + tx, b x + d y + ty)</c>.</summary>
            internal double[] Matrix(DisplayText2 text, Letter letter)
            {
                double way = text.IsBackward ? -1.0 : 1.0;
                double along = way * (letter.Start + (letter.Pen * Across));
                double wide = way * letter.Unit * Across;
                double lean = way * letter.Unit * Scale * Slant;
                double high = letter.Unit * Scale;
                return new[]
                {
                    wide * Cos,
                    wide * Sin,
                    (lean * Cos) - (high * Sin),
                    (lean * Sin) + (high * Cos),
                    text.X + (along * Cos) - (letter.Baseline * Sin),
                    text.Y + (along * Sin) + (letter.Baseline * Cos),
                };
            }
        }

        /// <summary>
        /// The closed contours a text of a TrueType font is made of, each as x, y, x, y in the drawing; null where the font's file
        /// is not found or has no outlines to read (an OpenType file of CFF outlines), an empty list for words of no ink.
        /// </summary>
        internal static List<double[]> Contours(DisplayText2 text)
        {
            Setting setting = Set(text);

            if (setting == null)
            {
                return null;
            }

            var contours = new List<double[]>();

            foreach (Letter letter in setting.Letters)
            {
                foreach (double[] contour in Scaled(letter.Font.OutlineOf(letter.Number), letter.Unit))
                {
                    var made = new double[contour.Length];

                    for (int p = 0; p < contour.Length; p += 2)
                    {
                        double high = contour[p + 1] * setting.Scale;
                        double along =
                            letter.Start + ((letter.Pen + contour[p]) * setting.Across) + (high * setting.Slant);

                        if (text.IsBackward)
                        {
                            along = -along;
                        }

                        double rise = high + letter.Baseline;
                        made[p] = text.X + (along * setting.Cos) - (rise * setting.Sin);
                        made[p + 1] = text.Y + (along * setting.Sin) + (rise * setting.Cos);
                    }

                    contours.Add(made);
                }
            }

            return contours;
        }

        /// <summary>The letters of a text of a TrueType font in their places; null where <see cref="Contours"/> is null.</summary>
        internal static Setting Set(DisplayText2 text)
        {
            var face = new CadFontFace(text.FontName, null, null, null);
            DxfTrueTypeFont file = CadTextInk.Of(face, text.IsBold, text.IsItalic).TrueType;

            if (
                file == null
                || !(file.Above > 0.0)
                || !(text.Height > 0.0)
                || double.IsInfinity(text.Height)
                || double.IsNaN(text.X)
                || double.IsInfinity(text.X)
                || double.IsNaN(text.Y)
                || double.IsInfinity(text.Y)
                || double.IsNaN(text.Rotation)
                || double.IsInfinity(text.Rotation)
            )
            {
                return null;
            }

            double scale = text.Height / file.Above;
            double wf = text.WidthFactor > 0.0 && !double.IsInfinity(text.WidthFactor) ? text.WidthFactor : 1.0;
            double across = scale * wf;
            double slant = double.IsNaN(text.Oblique) || double.IsInfinity(text.Oblique) ? 0.0 : Math.Tan(text.Oblique);

            if (double.IsNaN(slant) || double.IsInfinity(slant))
            {
                slant = 0.0;
            }

            string words = text.Text ?? string.Empty;
            string[] lines = words.Split('\n');
            double step = 1.25 * text.Height;
            double top = text.Height;
            double bottom = -(lines.Length - 1) * step;
            double below = double.IsNaN(file.Below) ? 0.0 : file.Below;
            double descent = text.Height * below / file.Above;
            double shift =
                text.Vertical == 0 ? 0.0
                : text.Vertical == 1 ? -(bottom - descent)
                : text.Vertical == 2 ? -(top + bottom) / 2.0
                : -top;
            var setting = new Setting
            {
                Scale = scale,
                Across = across,
                Slant = slant,
                Cos = Math.Cos(text.Rotation),
                Sin = Math.Sin(text.Rotation),
            };
            var letters = new List<Letter>();

            for (int l = 0; l < lines.Length; l++)
            {
                string line = lines[l];
                letters.Clear();
                double pen = 0.0;

                for (int i = 0; i < line.Length; i++)
                {
                    int number = CadTextInk.CodePointAt(line, i, out int units);
                    i += units - 1;

                    if (number == '\t')
                    {
                        number = ' ';
                    }

                    if (number < 32)
                    {
                        continue;
                    }

                    // A TEXT takes a letter its face lacks from the font Windows links to the face, where the library measures it.
                    double size = 1.0;
                    DxfTrueTypeFont linked = text.IsOfText ? file.LinkedTextFaceOf(number, out size) : null;

                    // The diameter sign a font lacks is its own U+00D8, as it is drawn (CadTextInk.DrawnDot).
                    if (
                        linked == null
                        && number == 0x2205
                        && file.GlyphOf(number) == null
                        && file.GlyphOf(0x00D8) != null
                    )
                    {
                        number = 0x00D8;
                    }

                    DxfTrueTypeFont from = linked ?? file;
                    DxfFont.Glyph glyph = from.GlyphOf(number);

                    // A letter the font lacks is taken from the font that has it, at the size the canvas draws it, else its
                    // capitals as high as the font's own.
                    double em = 1.0;

                    if (glyph == null && number >= 0x80 && !(number <= 0xFFFF && char.IsWhiteSpace((char)number)))
                    {
                        from = Fallback(text.FontName, number, text.IsBold, text.IsItalic, out em) ?? file;
                        glyph = from.GlyphOf(number);
                    }

                    double unit =
                        linked != null ? size
                        : ReferenceEquals(from, file) ? 1.0
                        : file.Above / from.Above * em;
                    IReadOnlyList<double[]> outline = from.OutlineOf(number);

                    if (outline != null && outline.Count > 0)
                    {
                        letters.Add(new Letter(from, number, unit, pen, 0.0, 0.0));
                    }

                    pen += glyph != null ? glyph.Advance * unit : file.Above / 2.0;
                }

                double start =
                    text.Horizontal == 1 ? -pen * across / 2.0
                    : text.Horizontal == 2 ? -pen * across
                    : 0.0;
                double baseline = shift - (l * step);

                foreach (Letter letter in letters)
                {
                    setting.Letters.Add(
                        new Letter(letter.Font, letter.Number, letter.Unit, letter.Pen, start, baseline)
                    );
                }
            }

            return setting;
        }
    }
}
