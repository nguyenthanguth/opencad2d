using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace OpenCAD2D.Viewer
{
    /// <summary>
    /// The fonts the words are measured and drawn with: the faces of Windows, found by the names and files a drawing's styles
    /// give. Shared by all threads: what is kept is read only once made.
    /// </summary>
    internal static class ViewerFonts
    {
        /// <summary>The size in units the letters are laid out at, and scaled from.</summary>
        public const double Em = 100.0;

        private const string Default = "Arial";

        private static readonly ConcurrentDictionary<(string, bool, bool), ViewerFace> Faces =
            new ConcurrentDictionary<(string, bool, bool), ViewerFace>();

        private static readonly Lazy<HashSet<string>> Installed = new Lazy<HashSet<string>>(() =>
            new HashSet<string>(
                Fonts.SystemFontFamilies.SelectMany(f => f.FamilyNames.Values),
                StringComparer.OrdinalIgnoreCase
            )
        );

        public static bool HasFamily(string family) =>
            !string.IsNullOrWhiteSpace(family)
            && Installed.Value.Contains(family.Trim())
            && CadTrueTypeFonts.Unlisted?.Invoke(family) != true;

        public static ViewerFace Face(string name, bool bold, bool italic) =>
            Faces.GetOrAdd((name ?? string.Empty, bold, italic), key => Find(key.Item1, key.Item2, key.Item3));

        /// <summary>
        /// A line of a TEXT as the runs of the faces that draw it, in order: a letter <paramref name="linked"/> gives a family
        /// for, which the face lacks, in that family, as the canvas draws it; the line alone in the face where there is none.
        /// </summary>
        public static List<(ViewerFace Face, string Letters)> Runs(
            ViewerFace face,
            string line,
            Func<int, string> linked,
            bool bold,
            bool italic
        )
        {
            var runs = new List<(ViewerFace, string)>();
            int from = 0;

            for (int i = 0; linked != null && i < line.Length; i++)
            {
                string family = face.Has(line[i]) ? null : linked(line[i]);

                if (family == null || !HasFamily(family))
                {
                    continue;
                }

                if (i > from)
                {
                    runs.Add((face, line.Substring(from, i - from)));
                }

                runs.Add((Face(family, bold, italic), line.Substring(i, 1)));
                from = i + 1;
            }

            if (from < line.Length || runs.Count == 0)
            {
                runs.Add((face, line.Substring(from)));
            }

            return runs;
        }

        /// <summary>
        /// The size TrueType letters are set at, in heights of the text: what puts the top of the capital A at the height, as
        /// AutoCAD sets it (1.397 for Arial). An SHX font's name keeps <see cref="CadTextInk.UnreadEmPerHeight"/>.
        /// </summary>
        public static double EmPerHeight(string name, bool bold, bool italic) =>
            name != null && name.EndsWith(".shx", StringComparison.OrdinalIgnoreCase)
                ? CadTextInk.UnreadEmPerHeight
                : Face(name, bold, italic).EmPerHeight;

        /// <summary>The width of letters one unit high, for <see cref="CadTrueTypeFonts.MeasureWidth"/>.</summary>
        public static double MeasureWidth(string family, bool bold, bool italic, string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0.0;
            }

            return Face(family, bold, italic).Width(text) * EmPerHeight(family, bold, italic) / Em;
        }

        // A font file is drawn from that file, and so is a family Windows lists only inside another (Calibri Light) or not at
        // all; Arial stands in where there is none.
        private static ViewerFace Find(string name, bool bold, bool italic)
        {
            string trimmed = name.Trim();
            string extension = CadTrueTypeFonts.SafeExtension(trimmed);
            string family = Default;
            GlyphTypeface file = null;

            if (trimmed.Length > 0 && extension != ".shx")
            {
                if (!CadTrueTypeFonts.IsTrueTypeExtension(extension) && HasFamily(trimmed))
                {
                    family = trimmed;
                }
                else
                {
                    file = Load(CadTrueTypeFonts.FaceFileOf(trimmed, bold, italic, out int face), face);
                }
            }

            // Letters the file lacks are drawn with its own family where Windows lists it.
            var typeface = new Typeface(
                new FontFamily(file?.Win32FamilyNames.Values.FirstOrDefault(HasFamily) ?? family),
                file?.Style ?? (italic ? FontStyles.Italic : FontStyles.Normal),
                file?.Weight ?? (bold ? FontWeights.Bold : FontWeights.Normal),
                FontStretches.Normal
            );

            if (file == null)
            {
                typeface.TryGetGlyphTypeface(out file);
            }

            return new ViewerFace(typeface, Looked(file, bold, italic));
        }

        // The face made bold or slanted where it is neither and is asked to be, as AutoCAD draws a file or a family that
        // has no face of that look: a style in bold of calibril.ttf, the letters of Calibri Light made thicker.
        private static GlyphTypeface Looked(GlyphTypeface face, bool bold, bool italic)
        {
            if (face == null)
            {
                return null;
            }

            StyleSimulations made = face.StyleSimulations;

            if (bold && face.Weight.ToOpenTypeWeight() < FontWeights.SemiBold.ToOpenTypeWeight())
            {
                made |= StyleSimulations.BoldSimulation;
            }

            if (italic && face.Style == FontStyles.Normal)
            {
                made |= StyleSimulations.ItalicSimulation;
            }

            return made == face.StyleSimulations ? face : new GlyphTypeface(face.FontUri, made);
        }

        // One face of a file, never a family: Fonts.GetFontFamilies of a file lists the families of its whole folder.
        private static GlyphTypeface Load(string path, int face)
        {
            if (path == null)
            {
                return null;
            }

            try
            {
                var uri = new Uri(Path.GetFullPath(path));
                return new GlyphTypeface(face == 0 ? uri : new UriBuilder(uri) { Fragment = face.ToString() }.Uri);
            }
            catch (Exception e)
                when (e is IOException
                    || e is UnauthorizedAccessException
                    || e is NotSupportedException
                    || e is FileFormatException
                    || e is ArgumentException
                )
            {
                return null;
            }
        }
    }

    /// <summary>One face: its glyphs, and the letters of a line laid out in it.</summary>
    internal sealed class ViewerFace
    {
        private readonly Typeface _typeface;
        private readonly GlyphTypeface _glyphs;

        // The face the advances are read from: the glyphs' own, or where those are made bold by the system, which widens
        // them by 4 %, the face they are made of, as AutoCAD keeps the regular advances under a bold it makes.
        private readonly GlyphTypeface _advances;

        // The glyphs are those of the face found; the typeface draws what they lack.
        public ViewerFace(Typeface typeface, GlyphTypeface glyphs)
        {
            _typeface = typeface;
            _glyphs = glyphs;
            _advances =
                glyphs == null || (glyphs.StyleSimulations & StyleSimulations.BoldSimulation) == 0
                    ? glyphs
                    : new GlyphTypeface(glyphs.FontUri, glyphs.StyleSimulations & ~StyleSimulations.BoldSimulation);

            EmPerHeight = CadTextInk.UnreadEmPerHeight;

            // The capital is that of the face not made bold, which the made one is taller than.
            if (_advances != null && _advances.CharacterToGlyphMap.TryGetValue('A', out ushort glyph))
            {
                double top = -_advances.GetGlyphOutline(glyph, ViewerFonts.Em, ViewerFonts.Em).Bounds.Top;

                if (top > 0.0)
                {
                    EmPerHeight = ViewerFonts.Em / top;
                }
            }
        }

        public double EmPerHeight { get; }

        /// <summary>Whether the face has a letter of its own.</summary>
        public bool Has(char c) => _glyphs == null || _glyphs.CharacterToGlyphMap.ContainsKey(c);

        /// <summary>The width of a line at an em of <see cref="ViewerFonts.Em"/>.</summary>
        public double Width(string line)
        {
            line = Redrawn(line);
            return TryGlyphs(line, out _, out double[] widths) ? widths.Sum() : Formatted(line, Brushes.Black).Item2;
        }

        // %%c and the middle dot as the canvas and AutoCAD draw them in a face that lacks the letter.
        private string Redrawn(string line) =>
            _glyphs == null || line.IndexOfAny(CadTextInk.Redrawn) < 0
                ? line
                : CadTextInk.DrawnDot(line, _glyphs.CharacterToGlyphMap.ContainsKey);

        /// <summary>
        /// Draws a line with its baseline from (0, 0), at an em of <see cref="ViewerFonts.Em"/>: by its glyphs where the face
        /// has them all, else as WPF lays it out, with the faces it falls back to.
        /// </summary>
        public void Draw(DrawingContext context, string line, Brush brush)
        {
            if (line.Length == 0)
            {
                return;
            }

            line = Redrawn(line);

            if (TryGlyphs(line, out ushort[] glyphs, out double[] widths))
            {
                context.DrawGlyphRun(
                    brush,
                    new GlyphRun(
                        _glyphs,
                        0,
                        false,
                        ViewerFonts.Em,
                        1f,
                        glyphs,
                        new Point(0.0, 0.0),
                        widths,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null
                    )
                );
                return;
            }

            (FormattedText text, _) = Formatted(line, brush);
            context.DrawText(text, new Point(0.0, -text.Baseline));
        }

        private bool TryGlyphs(string line, out ushort[] glyphs, out double[] widths)
        {
            glyphs = null;
            widths = null;

            if (_glyphs == null)
            {
                return false;
            }

            var found = new ushort[line.Length];
            var advances = new double[line.Length];

            for (int i = 0; i < line.Length; i++)
            {
                if (!_glyphs.CharacterToGlyphMap.TryGetValue(line[i], out ushort glyph))
                {
                    return false;
                }

                found[i] = glyph;
                advances[i] = _advances.AdvanceWidths[glyph] * ViewerFonts.Em;
            }

            glyphs = found;
            widths = advances;
            return true;
        }

        private (FormattedText, double) Formatted(string line, Brush brush)
        {
            var text = new FormattedText(
                line,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                _typeface,
                ViewerFonts.Em,
                brush,
                null,
                TextFormattingMode.Ideal,
                1.0
            );
            return (text, text.WidthIncludingTrailingWhitespace);
        }
    }
}
