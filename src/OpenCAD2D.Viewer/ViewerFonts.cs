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
            !string.IsNullOrWhiteSpace(family) && Installed.Value.Contains(family.Trim());

        public static ViewerFace Face(string name, bool bold, bool italic) =>
            Faces.GetOrAdd((name ?? string.Empty, bold, italic), key => Find(key.Item1, key.Item2, key.Item3));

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

        private static ViewerFace Find(string name, bool bold, bool italic)
        {
            string trimmed = name.Trim();
            string extension = CadTrueTypeFonts.SafeExtension(trimmed);
            FontFamily family = null;

            if (trimmed.Length > 0 && extension != ".shx")
            {
                if (CadTrueTypeFonts.IsTrueTypeExtension(extension))
                {
                    string path = CadTrueTypeFonts.FaceFileOf(trimmed, bold, italic, out _);

                    if (path != null)
                    {
                        // A file is drawn as the family and the look it is of: arialbd.ttf is Arial bold.
                        if (CadTrueTypeFonts.TryFaceOf(path, out string of, out bool fileBold, out bool fileItalic))
                        {
                            family = new FontFamily(of);
                            bold |= fileBold;
                            italic |= fileItalic;
                        }
                        else
                        {
                            family = Fonts.GetFontFamilies(new Uri(Path.GetFullPath(path))).FirstOrDefault();
                        }
                    }
                }
                else if (HasFamily(trimmed))
                {
                    family = new FontFamily(trimmed);
                }
                else
                {
                    // A family only its files name (Calibri Light).
                    string path = CadTrueTypeFonts.FaceFileOf(trimmed, bold, italic, out _);

                    if (path != null)
                    {
                        family = Fonts.GetFontFamilies(new Uri(Path.GetFullPath(path))).FirstOrDefault();
                    }
                }
            }

            var typeface = new Typeface(
                family ?? new FontFamily(Default),
                italic ? FontStyles.Italic : FontStyles.Normal,
                bold ? FontWeights.Bold : FontWeights.Normal,
                FontStretches.Normal
            );
            return new ViewerFace(typeface);
        }
    }

    /// <summary>One face: its glyphs, and the letters of a line laid out in it.</summary>
    internal sealed class ViewerFace
    {
        private readonly Typeface _typeface;
        private readonly GlyphTypeface _glyphs;

        public ViewerFace(Typeface typeface)
        {
            _typeface = typeface;
            typeface.TryGetGlyphTypeface(out _glyphs);
            EmPerHeight = CadTextInk.UnreadEmPerHeight;

            if (_glyphs != null && _glyphs.CharacterToGlyphMap.TryGetValue('A', out ushort glyph))
            {
                double top = -_glyphs.GetGlyphOutline(glyph, ViewerFonts.Em, ViewerFonts.Em).Bounds.Top;

                if (top > 0.0)
                {
                    EmPerHeight = ViewerFonts.Em / top;
                }
            }
        }

        public double EmPerHeight { get; }

        /// <summary>The width of a line at an em of <see cref="ViewerFonts.Em"/>.</summary>
        public double Width(string line) =>
            TryGlyphs(line, out _, out double[] widths) ? widths.Sum() : Formatted(line, Brushes.Black).Item2;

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
                advances[i] = _glyphs.AdvanceWidths[glyph] * ViewerFonts.Em;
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
