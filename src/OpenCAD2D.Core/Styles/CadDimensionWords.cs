using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The words of a dimension's picture measured as AutoCAD 2021 measures them to lay the picture out: as wide as their
    /// MTEXT's <c>ActualWidth</c> and as high as its <c>ActualHeight</c>, laid out as the canvas lays out an MTEXT
    /// (<see cref="CadMTextLayout"/>) in the font of the dimension's text style, its letters measured by their ink
    /// (<see cref="CadTextInk"/>). "R20" of arial.ttf 2.5 high is 5.965 wide and 2.553 high, as AutoCAD's own picture has it,
    /// its digits reaching past the top of the A a text's height stands for.
    /// </summary>
    /// <remarks>
    /// The style's font is found as the canvas finds it to draw the words: an SHX font, and its big font, where the fonts of
    /// the document showing the style's drawing (<see cref="CadDocument.Fonts"/>) find it, the folder of that document's
    /// drawing first, the canvas's own opencad2d wherever fonts are on; a TrueType font from the Fonts folders of Windows. A
    /// style of a drawing no document shows is measured with the fonts off. The style's width factor and
    /// oblique angle are measured too. Words of a face whose letters are not read (an SHX font with the fonts off or not
    /// found, a TrueType font with no file), or that the layout gives no ink at all, as words of spaces alone, are not
    /// measured: the picture then takes a letter as 0.7 of the height wide, as before. Words whose ink has no width are
    /// measured nought wide, as AutoCAD measures them: "I" of isocp.shx, a single upright stroke. The measurements are kept
    /// by font, words and height, at most 4096 at once.
    /// </remarks>
    internal static class CadDimensionWords
    {
        private const int MostKept = 4096;

        private static readonly CadFonts Off = new CadFonts(null, null, null);

        // The measurements kept for each set of fonts, which go with the fonts: a document given other fonts starts afresh.
        private static readonly ConditionalWeakTable<CadFonts, KeptCache> KeptByFonts =
            new ConditionalWeakTable<CadFonts, KeptCache>();

        /// <summary>
        /// Measures words of a text style as AutoCAD lays out a dimension's MTEXT of them: their width and their height; false,
        /// and nothing measured, where the style is null or the layout gives the words no ink. Words inked in a line up and
        /// down alone are measured nought wide.
        /// </summary>
        internal static bool TryMeasure(
            DxfTextStyleTableRecord style,
            string words,
            double height,
            out double width,
            out double tall
        ) => TryMeasure(style, words, height, out width, out tall, out _);

        /// <summary>
        /// Measures words as <see cref="TryMeasure(DxfTextStyleTableRecord, string, double, out double, out double)"/> does, and
        /// how far the ink of their first line hangs below its baseline too (<paramref name="depth"/>): 0.00307 for "HELLO" of
        /// arial.ttf 0.18 high, whose O reaches below it, 0.0529 for "gjpqy", nought for "B-12".
        /// </summary>
        internal static bool TryMeasure(
            DxfTextStyleTableRecord style,
            string words,
            double height,
            out double width,
            out double tall,
            out double depth
        ) => TryMeasure(style, words, height, out width, out tall, out depth, out _);

        /// <summary>
        /// Measures words as <see cref="TryMeasure(DxfTextStyleTableRecord, string, double, out double, out double, out double)"/>
        /// does, and also returns how far the ink of their last line hangs below its baseline (<paramref name="lastDepth"/>).
        /// </summary>
        internal static bool TryMeasure(
            DxfTextStyleTableRecord style,
            string words,
            double height,
            out double width,
            out double tall,
            out double depth,
            out double lastDepth
        )
        {
            width = 0.0;
            tall = 0.0;
            depth = 0.0;
            lastDepth = 0.0;

            if (style == null || string.IsNullOrWhiteSpace(words) || !(height > 0.0) || double.IsInfinity(height))
            {
                return false;
            }

            string file;
            string bigFile;
            DxfFontDescriptor font;
            double xscale;
            double oblique;

            try
            {
                file = (style.FileName ?? string.Empty).Trim();
                bigFile = (style.BigFontFileName ?? string.Empty).Trim();
                font = style.Font;
                xscale = style.XScale;
                oblique = style.ObliquingAngle;
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is ArgumentException)
            {
                return false;
            }

            // The fonts of the document that shows the style's drawing: another document's fonts are none of its business.
            DxfDatabase database = style.IsResident ? style.Item.File.Database : null;
            CadDocument document = database == null ? null : CadDocument.Showing(database);
            CadFonts fonts = document?.Fonts ?? Off;
            string folder = document?.FontFolder;
            string codePage = CadFonts.DrawingCodePage(database);
            string key =
                (folder ?? string.Empty)
                + "|"
                + (codePage ?? string.Empty)
                + "|"
                + file
                + "|"
                + bigFile
                + "|"
                + font.TypeFace
                + "|"
                + (font.Bold ? "1" : "0")
                + (font.Italic ? "1" : "0")
                + "|"
                + xscale.ToString("R", CultureInfo.InvariantCulture)
                + "|"
                + oblique.ToString("R", CultureInfo.InvariantCulture)
                + "|"
                + height.ToString("R", CultureInfo.InvariantCulture)
                + "|"
                + words;

            KeptCache kept = KeptByFonts.GetValue(fonts, f => new KeptCache());

            lock (kept)
            {
                Func<string, bool, bool, string, double> measure = CadTrueTypeFonts.MeasureWidth;

                if (!Equals(kept.Measure, measure))
                {
                    kept.Items.Clear();
                    kept.Measure = measure;
                }

                if (kept.Items.TryGetValue(key, out Measurement known))
                {
                    width = known.Width;
                    tall = known.Tall;
                    depth = known.Depth;
                    lastDepth = known.LastDepth;
                    return tall > 0.0;
                }

                Measure(
                    fonts,
                    folder,
                    codePage,
                    file,
                    bigFile,
                    font.TypeFace,
                    font.Bold,
                    font.Italic,
                    xscale,
                    oblique,
                    words,
                    height,
                    out width,
                    out tall,
                    out depth,
                    out lastDepth
                );

                if (Equals(CadTrueTypeFonts.MeasureWidth, measure))
                {
                    if (kept.Items.Count >= MostKept)
                    {
                        kept.Items.Clear();
                    }

                    kept.Items[key] = new Measurement(width, tall, depth, lastDepth);
                }

                return tall > 0.0;
            }
        }

        /// <summary>The cached measurements of one <see cref="CadFonts"/> and the canvas measure they were computed under.</summary>
        private sealed class KeptCache
        {
            internal Func<string, bool, bool, string, double> Measure;
            internal readonly Dictionary<string, Measurement> Items = new Dictionary<string, Measurement>(
                StringComparer.Ordinal
            );
        }

        /// <summary>What was measured of some words: their width, their height and the baseline depths of their first and last lines.</summary>
        private readonly struct Measurement
        {
            internal Measurement(double width, double tall, double depth, double lastDepth)
            {
                Width = width;
                Tall = tall;
                Depth = depth;
                LastDepth = lastDepth;
            }

            internal double Width { get; }

            internal double Tall { get; }

            internal double Depth { get; }

            internal double LastDepth { get; }
        }

        private static void Measure(
            CadFonts fonts,
            string folder,
            string codePage,
            string file,
            string bigFile,
            string typeface,
            bool fontBold,
            bool fontItalic,
            double xscale,
            double oblique,
            string words,
            double height,
            out double width,
            out double tall,
            out double depth,
            out double lastDepth
        )
        {
            width = 0.0;
            tall = 0.0;
            depth = 0.0;
            lastDepth = 0.0;
            double factor = xscale > 0.0 && !double.IsInfinity(xscale) ? xscale : 1.0;
            double safeOblique = !double.IsNaN(oblique) && !double.IsInfinity(oblique) ? oblique : 0.0;

            try
            {
                CadFontFace face = fonts.FaceOf(file, bigFile, typeface, folder, fontBold, fontItalic, codePage);

                // A face whose letters are not read (an SHX font not found, though another is drawn for it, a TrueType font with no
                // file) is left to the estimate.
                bool trueType = CadTrueTypeFonts.IsTrueTypePath(file) || (file.Length == 0 && typeface.Length > 0);
                bool bold = face.Shx == null && fontBold;
                bool italic = face.Shx == null && fontItalic;

                if (
                    (
                        !trueType
                        && (face.Shx == null || (!CadFonts.IsBuiltIn(file) && fonts.Locate(file, folder) == null))
                    ) || !CadTextInk.Of(face, bold, italic).IsRead
                )
                {
                    return;
                }

                var text = new DxfMText
                {
                    Location = new GeoPoint3(0.0, 0.0, 0.0),
                    TextHeight = height,
                    Attachment = DxfAttachmentPoint.MiddleCenter,
                    Contents = words,
                };
                CadMTextContent content = CadMTextContent.Parse(words, height, factor);

                if (bold || italic)
                {
                    content = WithStyleWeight(content, bold, italic);
                }

                CadMTextLayout layout = CadMTextLayout.Of(
                    text,
                    content,
                    look =>
                        look.Font == null ? face
                        : look.IsShx ? fonts.FaceOf(look.Font, null, null, folder)
                        : fonts.FaceOf(null, null, look.Font, folder),
                    factor,
                    safeOblique
                );
                double measured = layout.ActualWidth;
                double high = layout.ActualHeight;

                if (measured >= 0.0 && high > 0.0 && !double.IsInfinity(measured) && !double.IsInfinity(high))
                {
                    width = measured;
                    tall = high;
                    depth = layout.FirstLineDepth;
                    lastDepth = layout.LastLineDepth;
                }
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is ArgumentException)
            {
                GeometryHelperLog.Debug(
                    "CadDimensionWords: the words "
                        + words
                        + " of "
                        + (file.Length > 0 ? file : typeface)
                        + " were not measured ("
                        + exception.Message
                        + ")."
                );
            }
        }

        private static CadMTextContent WithStyleWeight(CadMTextContent content, bool bold, bool italic)
        {
            var paragraphs = new List<CadMTextParagraph>(content.Paragraphs.Count);

            foreach (CadMTextParagraph paragraph in content.Paragraphs)
            {
                var runs = new List<CadMTextRun>(paragraph.Runs.Count);

                foreach (CadMTextRun run in paragraph.Runs)
                {
                    CadMTextLook look = run.Look.Font == null ? run.Look.WithTrueType(null, bold, italic) : run.Look;
                    runs.Add(new CadMTextRun(run.Text, look, run.Code));
                }

                paragraphs.Add(
                    new CadMTextParagraph(runs, paragraph.Alignment, paragraph.Codes)
                    {
                        StartsColumn = paragraph.StartsColumn,
                    }
                );
            }

            return CadMTextContent.Of(paragraphs);
        }
    }
}
