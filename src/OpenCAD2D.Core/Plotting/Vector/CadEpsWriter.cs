using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// A writer of Encapsulated PostScript of its own, for PSOUT: a level 2 file (<c>%!PS-Adobe-3.0 EPSF-3.0</c>) of a
    /// <see cref="CadVectorPicture"/>, in vectors, of the size of the output box asked for, in points of 1/72 inch, its
    /// <c>%%BoundingBox</c> the box rounded outwards. A line is its own <c>moveto</c>, <c>lineto</c> and <c>stroke</c> with its
    /// colour, its line weight in points and its dashes; a fill is its rings closed and filled by <c>eofill</c>, the even-odd
    /// rule; a text is set in one of the base 13 fonts (Helvetica, Times or Courier, in the look of its bold and italic) at its
    /// height, angle, width factor and slant, aligned by <c>stringwidth</c>; a text the base fonts cannot set is the outlines of its
    /// face, each letter's defined once in the prolog and placed where it stands. Everything is clipped to the output box, and the items of
    /// a viewport of a layout to its frame or its outline as well, between a <c>gsave</c> and a <c>grestore</c> (<c>eoclip</c>). The file is
    /// 7-bit text with a line feed at the end of each line; a letter beyond ASCII is written as its octal code of Latin-1.
    /// </summary>
    internal static class CadEpsWriter
    {
        /// <summary>The points to the inch of PostScript.</summary>
        internal const double PointsPerInch = 72.0;

        /// <summary>Writes a picture as an Encapsulated PostScript file.</summary>
        /// <param name="picture">The picture.</param>
        /// <param name="area">The part of the picture's space that is drawn, in drawing units.</param>
        /// <param name="scale">The points to a drawing unit.</param>
        /// <param name="width">The width of the output box, in points.</param>
        /// <param name="height">The height of the output box, in points.</param>
        /// <param name="title">The title the file's comments give.</param>
        /// <returns>The bytes of the file.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the picture is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the area is empty, or the scale, the width or the height is not above nought.</exception>
        public static byte[] Write(
            CadVectorPicture picture,
            DisplayBox area,
            double scale,
            double width,
            double height,
            string title
        )
        {
            if (picture == null)
            {
                throw new ArgumentNullException(nameof(picture));
            }

            if (area.IsEmpty || !CadPlotPage.IsFiniteBox(area))
            {
                throw new ArgumentException("The area is empty or not finite.", nameof(area));
            }

            if (
                !(scale > 0.0)
                || !(width > 0.0)
                || !(height > 0.0)
                || !Guard.IsFinite(scale)
                || !Guard.IsFinite(width)
                || !Guard.IsFinite(height)
                || width > 1E15
                || height > 1E15
            )
            {
                throw new ArgumentException("The scale, the width and the height must be finite numbers above nought.");
            }

            // The area centred in the output box.
            double offsetX = (width - area.Width * scale) / 2.0 - area.MinX * scale;
            double offsetY = (height - area.Height * scale) / 2.0 - area.MinY * scale;

            if (!Guard.IsFinite(offsetX) || !Guard.IsFinite(offsetY))
            {
                throw new ArgumentException("The area overflows the output coordinates.", nameof(area));
            }
            var eps = new StringBuilder();
            eps.Append("%!PS-Adobe-3.0 EPSF-3.0\n");
            eps.Append("%%Creator: OpenCAD2D PSOUT\n"); // not translated: written into the file
            eps.Append("%%Title: ").Append(Comment(title)).Append('\n');
            eps.Append("%%BoundingBox: 0 0 ")
                .Append(((long)Math.Ceiling(width - 1E-9)).ToString(CultureInfo.InvariantCulture))
                .Append(' ')
                .Append(((long)Math.Ceiling(height - 1E-9)).ToString(CultureInfo.InvariantCulture))
                .Append('\n');
            eps.Append("%%HiResBoundingBox: 0 0 ").Append(N(width)).Append(' ').Append(N(height)).Append('\n');
            eps.Append("%%LanguageLevel: 2\n%%Pages: 1\n%%EndComments\n");
            eps.Append("%%BeginProlog\n");
            eps.Append("/m{moveto}bind def /l{lineto}bind def /c{closepath}bind def /s{stroke}bind def\n"); // not translated: written into the file
            eps.Append("/C{setrgbcolor}bind def /W{setlinewidth}bind def\n"); // not translated: written into the file

            List<string> latin1Fonts = Latin1Fonts(picture);

            if (latin1Fonts.Count > 0)
            {
                eps.Append(
                    "/L1{findfont dup length dict begin{1 index/FID ne{def}{pop pop}ifelse}forall/Encoding ISOLatin1Encoding def currentdict end definefont pop}bind def\n" // not translated: written into the file
                );

                foreach (string font in latin1Fonts)
                {
                    eps.Append('/').Append(font).Append("-Latin1 /").Append(font).Append(" L1\n");
                }
            }

            // The outlines of the letters that are drawn, defined once each, in the order first met.
            var glyphs = new Dictionary<(DxfTrueTypeFont, int), string>();
            var settings = new Dictionary<CadVectorText, (DisplayText2, CadTextOutlines.Setting)>();

            foreach (CadVectorItem item in picture.Items)
            {
                if (item is CadVectorText words && !settings.ContainsKey(words))
                {
                    DefineLetters(eps, words, glyphs, settings);
                }
            }

            eps.Append("%%EndProlog\n%%Page: 1 1\ngsave\n");
            eps.Append("newpath 0 0 m ")
                .Append(N(width))
                .Append(" 0 l ")
                .Append(N(width))
                .Append(' ')
                .Append(N(height))
                .Append(" l 0 ")
                .Append(N(height))
                .Append(" l c clip newpath\n1 setlinejoin\n"); // not translated: written into the file

            // The items of a viewport are drawn inside a gsave of the clip of its frame or its outline, left by a grestore.
            CadVectorClip open = null;

            foreach (CadVectorItem item in picture.Items)
            {
                if (!ReferenceEquals(item.Clip, open))
                {
                    if (open != null)
                    {
                        eps.Append("grestore\n");
                    }

                    open = item.Clip;

                    if (open != null)
                    {
                        WriteClip(eps, open, scale, offsetX, offsetY);
                    }
                }

                switch (item)
                {
                    case CadVectorStroke stroke:
                        WriteStroke(eps, stroke, scale, offsetX, offsetY);
                        break;
                    case CadVectorFill fill:
                        WriteFill(eps, fill, scale, offsetX, offsetY);
                        break;
                    case CadVectorText text:
                        if (settings.TryGetValue(text, out (DisplayText2 Line, CadTextOutlines.Setting Set) outlined))
                        {
                            WriteOutlines(eps, text, outlined.Line, outlined.Set, glyphs, scale, offsetX, offsetY);
                        }
                        else
                        {
                            WriteText(eps, text, scale, offsetX, offsetY);
                        }

                        break;
                }
            }

            if (open != null)
            {
                eps.Append("grestore\n");
            }

            eps.Append("grestore\nshowpage\n%%Trailer\n%%EOF\n");
            return Encoding.ASCII.GetBytes(eps.ToString());
        }

        /// <summary>A number with at most three decimals, nought for a number that rounds to it, never in the exponent form.</summary>
        private static string N(double value)
        {
            string text = Math.Round(value, 3).ToString("0.###", CultureInfo.InvariantCulture);
            return text == "-0" ? "0" : text;
        }

        /// <summary>A colour as its three parts, each between 0 and 1, to three decimals.</summary>
        private static string Rgb(int rgb) =>
            N(((rgb >> 16) & 0xFF) / 255.0) + " " + N(((rgb >> 8) & 0xFF) / 255.0) + " " + N((rgb & 0xFF) / 255.0);

        /// <summary>A title as a line of a comment: no line feed, nothing beyond ASCII.</summary>
        private static string Comment(string title)
        {
            var line = new StringBuilder();

            foreach (char letter in title ?? string.Empty)
            {
                line.Append(letter >= ' ' && letter < 127 ? letter : '?');
            }

            return line.ToString();
        }

        /// <summary>Saves the graphics state and cuts it to a clip: its rings as one path, the even-odd rule (<c>eoclip</c>), so that a ring inside another is a hole.</summary>
        private static void WriteClip(StringBuilder eps, CadVectorClip clip, double s, double ox, double oy)
        {
            eps.Append("gsave newpath\n"); // not translated: written into the file

            foreach (double[] ring in clip.Rings)
            {
                WriteRing(eps, ring, s, ox, oy);
            }

            eps.Append("eoclip newpath\n"); // not translated: written into the file
        }

        private static void WriteStroke(StringBuilder eps, CadVectorStroke stroke, double s, double ox, double oy)
        {
            eps.Append(Rgb(stroke.Rgb))
                .Append(" C ")
                .Append(N(stroke.Weight * CadPlotPage.PointsPerMillimetre))
                .Append(" W ");

            if (stroke.Dashes != null && stroke.Dashes.Length > 0)
            {
                eps.Append('[');

                for (int i = 0; i < stroke.Dashes.Length; i++)
                {
                    // A dot is a dash of nought; a hundredth of a point is as long as one can be seen.
                    eps.Append(i > 0 ? " " : string.Empty).Append(N(Math.Max(stroke.Dashes[i] * s, 0.01)));
                }

                eps.Append("] ").Append(N(stroke.DashPhase * s)).Append(" setdash ");
            }
            else
            {
                eps.Append("[] 0 setdash ");
            }

            for (int i = 0; i + 1 < stroke.Xy.Length; i += 2)
            {
                eps.Append(N(stroke.Xy[i] * s + ox))
                    .Append(' ')
                    .Append(N(stroke.Xy[i + 1] * s + oy))
                    .Append(i == 0 ? " m " : " l ");
            }

            eps.Append(stroke.Closed ? "c s\n" : "s\n");
        }

        private static void WriteFill(StringBuilder eps, CadVectorFill fill, double s, double ox, double oy)
        {
            eps.Append(Rgb(fill.Rgb)).Append(" C newpath\n");

            foreach (double[] ring in fill.Rings)
            {
                if (ring.Length < 6)
                {
                    continue;
                }

                WriteRing(eps, ring, s, ox, oy);
            }

            eps.Append("eofill\n");
        }

        private static void WriteText(StringBuilder eps, CadVectorText text, double s, double ox, double oy)
        {
            string words = BaseFontWords(text);

            // The letters are the base font's, not the face's, so its capital is what is the text's height.
            string font = FontOf(text.Face, text.Bold, text.Italic);
            double em = text.Height / CapitalOf(font) * s;
            double slant = em * Math.Tan(text.Oblique);
            eps.Append(Rgb(text.Rgb)).Append(" C gsave ");
            eps.Append(N(text.X * s + ox)).Append(' ').Append(N(text.Y * s + oy)).Append(" translate ");
            eps.Append(N(text.Rotation * 180.0 / Math.PI)).Append(" rotate ");
            eps.Append('/').Append(font).Append(HasLatin1(words) ? "-Latin1" : string.Empty).Append(" findfont [");
            eps.Append(N(em * text.WidthFactor)).Append(" 0 ").Append(N(slant)).Append(' ').Append(N(em));
            eps.Append(" 0 0] makefont setfont 0 0 m "); // not translated: written into the file
            eps.Append(Literal(words));
            eps.Append(
                text.Align == 1 ? " dup stringwidth pop -2 div 0 rmoveto" // not translated: written into the file
                : text.Align == 2 ? " dup stringwidth pop neg 0 rmoveto" // not translated: written into the file
                : string.Empty
            );
            eps.Append(" show grestore\n"); // not translated: written into the file
        }

        // What the base fonts lack is drawn as they have it where they can (the diameter sign as their slashed O). The prolog
        // and the text itself go by these words alike.
        private static string BaseFontWords(CadVectorText text) =>
            CadTextInk.DrawnDot(text.Text, letter => letter <= 0xFF);

        /// <summary>
        /// Whether the words cannot be set in a base font: a letter beyond Latin-1, as most of a Vietnamese text in Unicode
        /// has, or one beyond ASCII of a TCVN or VNI face, whose codes are other letters than Latin-1's.
        /// </summary>
        internal static bool NeedsOutlines(string words, string face)
        {
            bool encoded =
                face != null
                && (
                    face.StartsWith(".Vn", StringComparison.OrdinalIgnoreCase)
                    || face.StartsWith("VNI", StringComparison.OrdinalIgnoreCase)
                );
            int last = encoded ? 0x7F : 0xFF;

            foreach (char letter in words)
            {
                if (letter > last)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Sets a text the base fonts cannot set as the letters of its face, and defines in the prolog the outline of each letter
        /// not met before, as <c>/g1</c>; nothing where the face's file has none to read, which leaves the text to a base font.
        /// </summary>
        private static void DefineLetters(
            StringBuilder eps,
            CadVectorText text,
            Dictionary<(DxfTrueTypeFont, int), string> glyphs,
            Dictionary<CadVectorText, (DisplayText2, CadTextOutlines.Setting)> settings
        )
        {
            if (!NeedsOutlines(BaseFontWords(text), text.Face))
            {
                return;
            }

            var line = new DisplayText2(
                text.Text,
                text.X,
                text.Y,
                text.Height,
                text.Rotation,
                text.WidthFactor,
                text.Align,
                0,
                default,
                null,
                null,
                text.Face,
                text.Oblique
            )
            {
                IsBold = text.Bold,
                IsItalic = text.Italic,
            };
            CadTextOutlines.Setting setting = CadTextOutlines.Set(line);

            if (setting == null)
            {
                return;
            }

            settings.Add(text, (line, setting));

            foreach (CadTextOutlines.Letter letter in setting.Letters)
            {
                if (glyphs.ContainsKey((letter.Font, letter.Number)))
                {
                    continue;
                }

                if (glyphs.Count == 0)
                {
                    // A matrix and an outline: the outline is built through the matrix, the path kept when it is put back.
                    eps.Append("/G{matrix currentmatrix 3 1 roll exch concat exec setmatrix}bind def\n"); // not translated: written into the file
                }

                string name = "g" + (glyphs.Count + 1).ToString(CultureInfo.InvariantCulture);
                glyphs.Add((letter.Font, letter.Number), name);
                eps.Append('/').Append(name).Append("{\n");

                foreach (double[] ring in letter.Font.OutlineOf(letter.Number))
                {
                    WriteRing(eps, ring, 1.0, 0.0, 0.0);
                }

                eps.Append("}bind def\n"); // not translated: written into the file
            }
        }

        /// <summary>
        /// Draws a text as the filled outlines of its face, as AutoCAD 2021's PSOUT draws every text: each letter's definition
        /// through the matrix that puts it in its place.
        /// </summary>
        private static void WriteOutlines(
            StringBuilder eps,
            CadVectorText text,
            DisplayText2 line,
            CadTextOutlines.Setting setting,
            Dictionary<(DxfTrueTypeFont, int), string> glyphs,
            double s,
            double ox,
            double oy
        )
        {
            // Non-zero, not even-odd: a TrueType glyph's contours may overlap, a mark on its letter.
            eps.Append(Rgb(text.Rgb)).Append(" C newpath\n");

            foreach (CadTextOutlines.Letter letter in setting.Letters)
            {
                double[] m = setting.Matrix(line, letter);
                eps.Append('[')
                    .Append(Fine(m[0] * s))
                    .Append(' ')
                    .Append(Fine(m[1] * s))
                    .Append(' ')
                    .Append(Fine(m[2] * s))
                    .Append(' ')
                    .Append(Fine(m[3] * s))
                    .Append(' ')
                    .Append(N(m[4] * s + ox))
                    .Append(' ')
                    .Append(N(m[5] * s + oy))
                    .Append("] /")
                    .Append(glyphs[(letter.Font, letter.Number)])
                    .Append(" load G\n");
            }

            eps.Append("fill\n");
        }

        /// <summary>A part of a letter's matrix, to nine figures: it is multiplied by some thousand units of the font.</summary>
        private static string Fine(double value) =>
            value == 0.0
                ? "0"
                : value.ToString("0.##########E+0", CultureInfo.InvariantCulture).Replace("E+0", string.Empty);

        private static void WriteRing(StringBuilder eps, double[] ring, double s, double ox, double oy)
        {
            for (int i = 0; i + 1 < ring.Length; i += 2)
            {
                eps.Append(N(ring[i] * s + ox))
                    .Append(' ')
                    .Append(N(ring[i + 1] * s + oy))
                    .Append(i == 0 ? " m " : " l ");
            }

            eps.Append("c\n");
        }

        /// <summary>
        /// The base font a face is set in, in the look of bold and italic: Times for a face of Times, Georgia, Cambria, Garamond
        /// or Palatino, Courier for a face of Courier, Consolas or Lucida Console, Helvetica for any other.
        /// </summary>
        internal static string FontOf(string face, bool bold, bool italic)
        {
            string name = (face ?? string.Empty).ToLowerInvariant();
            bool times =
                name.Contains("times")
                || name.Contains("georgia")
                || name.Contains("cambria")
                || name.Contains("garamond")
                || name.Contains("palatino");
            bool courier = name.Contains("courier") || name.Contains("consolas") || name.Contains("lucida console");

            if (times)
            {
                return bold ? (italic ? "Times-BoldItalic" : "Times-Bold") : (italic ? "Times-Italic" : "Times-Roman");
            }

            string family = courier ? "Courier" : "Helvetica";
            return family + (bold ? (italic ? "-BoldOblique" : "-Bold") : (italic ? "-Oblique" : string.Empty));
        }

        /// <summary>The top of the capital A of a base font as a part of its em, as its AFM file gives it.</summary>
        private static double CapitalOf(string font)
        {
            if (font.StartsWith("Courier", StringComparison.Ordinal))
            {
                return 0.562;
            }

            switch (font)
            {
                case "Times-Roman":
                    return 0.674;
                case "Times-Bold":
                    return 0.690;
                case "Times-Italic":
                    return 0.668;
                case "Times-BoldItalic":
                    return 0.683;
                default:
                    return 0.718;
            }
        }

        /// <summary>A text as a PostScript string: in parentheses, a backslash, a parenthesis, a control or a letter beyond ASCII as its escape.</summary>
        private static string Literal(string text)
        {
            var literal = new StringBuilder("(");

            foreach (char letter in text)
            {
                if (letter == '\\' || letter == '(' || letter == ')')
                {
                    literal.Append('\\').Append(letter);
                }
                else if (letter >= ' ' && letter < 127)
                {
                    literal.Append(letter);
                }
                else
                {
                    int code = letter < 256 ? letter : '?';
                    literal.Append('\\').Append(Convert.ToString(code, 8).PadLeft(3, '0'));
                }
            }

            return literal.Append(')').ToString();
        }

        private static bool HasLatin1(string text)
        {
            if (text == null)
            {
                return false;
            }

            foreach (char letter in text)
            {
                if (letter >= 128 && letter < 256)
                {
                    return true;
                }
            }

            return false;
        }

        private static List<string> Latin1Fonts(CadVectorPicture picture)
        {
            var found = new SortedSet<string>(StringComparer.Ordinal);

            foreach (CadVectorItem item in picture.Items)
            {
                if (item is CadVectorText text && HasLatin1(BaseFontWords(text)))
                {
                    found.Add(FontOf(text.Face, text.Bold, text.Italic));
                }
            }

            return new List<string>(found);
        }
    }
}
