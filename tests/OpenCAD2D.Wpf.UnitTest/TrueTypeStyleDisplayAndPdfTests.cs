using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Display (Skia canvas outlines / rendering) and PDF output select the same bold / italic TrueType face for a text
    /// style carrying bold or italic flags, fall back cleanly when a family has no bold file, and leave SHX styles as strokes.
    /// </summary>
    public class TrueTypeStyleDisplayAndPdfTests
    {
        private const string Sample = "HELLO 12345";

        private static CadDocument MakeDocument(
            string family,
            string fileName,
            bool bold,
            bool italic,
            int pitchAndFamily,
            bool mtext
        )
        {
            var database = new DxfDatabase("AC1027");
            var style = new DxfTextStyleTableRecord { Name = "TT_STYLE", FileName = fileName };
            database.TextStyleTable.Add(style);
            style.Font = new DxfFontDescriptor(family, bold, italic, 0, pitchAndFamily);

            if (mtext)
            {
                database.ModelSpace.AppendEntity(
                    new DxfMText
                    {
                        Contents = Sample,
                        Location = new GeoPoint3(10, 20, 0),
                        TextHeight = 10.0,
                        Attachment = DxfAttachmentPoint.TopLeft,
                        TextStyleName = "TT_STYLE",
                    }
                );
            }
            else
            {
                database.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        TextString = Sample,
                        Position = new GeoPoint3(10, 20, 0),
                        Height = 10.0,
                        TextStyleName = "TT_STYLE",
                    }
                );
            }

            CadDocument document = CadDocument.From(database);
            document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null, SkiaCanvasRenderer.HasFamily);
            return document;
        }

        private static double RenderedOutlineWidth(CadDocument document)
        {
            DisplayText2 item = Assert.IsType<DisplayText2>(
                Assert.Single(document.GetDisplay(document.ModelSpace).Items)
            );
            DisplayText2 target = item.Parts != null ? Assert.IsType<DisplayText2>(Assert.Single(item.Parts)) : item;
            var options = new CanvasOptions();

            using (var renderer = new SkiaCanvasRenderer())
            {
                IReadOnlyList<double[]> rings = renderer.LetterRings(target, options);
                Assert.NotEmpty(rings);
                double minX = double.PositiveInfinity;
                double maxX = double.NegativeInfinity;

                foreach (double[] ring in rings)
                {
                    for (int i = 0; i + 1 < ring.Length; i += 2)
                    {
                        minX = Math.Min(minX, ring[i]);
                        maxX = Math.Max(maxX, ring[i]);
                    }
                }

                return maxX - minX;
            }
        }

        private static byte[] WritePdf(CadDocument document)
        {
            var settings = new CadPlotSettings
            {
                Area = CadPlotArea.Window,
                Window = new DisplayBox(0, 0, 150, 50),
                FitToPaper = true,
            };

            using (var memory = new MemoryStream())
            {
                CadPdfWriter.Write(memory, document, document.ModelSpace, settings, DisplayBox.Empty);
                return memory.ToArray();
            }
        }

        private static string[] BaseFonts(byte[] pdf)
        {
            string latin = Encoding.GetEncoding(28591).GetString(pdf);
            return Regex
                .Matches(latin, @"/BaseFont\s*/([^\s/\[\]<>()]+)")
                .Cast<Match>()
                .Select(m => m.Groups[1].Value)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToArray();
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void DisplayAndPdf_UseBoldItalicFacesForArialStyle(bool mtext)
        {
            CadDocument reg = MakeDocument("Arial", "arial.ttf", false, false, 34, mtext);
            CadDocument bld = MakeDocument("Arial", "arial.ttf", true, false, 34, mtext);
            CadDocument itl = MakeDocument("Arial", "arial.ttf", false, true, 34, mtext);
            CadDocument bi = MakeDocument("Arial", "arial.ttf", true, true, 34, mtext);

            double regWidth = RenderedOutlineWidth(reg);
            double boldWidth = RenderedOutlineWidth(bld);
            double italicWidth = RenderedOutlineWidth(itl);
            double biWidth = RenderedOutlineWidth(bi);

            Assert.True(boldWidth > regWidth + 1.0);
            Assert.True(italicWidth > regWidth + 0.5);
            Assert.True(biWidth > boldWidth + 0.5);

            byte[] regPdf = WritePdf(reg);
            byte[] boldPdf = WritePdf(bld);
            byte[] italicPdf = WritePdf(itl);
            byte[] biPdf = WritePdf(bi);

            Assert.Contains(Sample, Pdf.Text(regPdf).Replace("\n", string.Empty));
            Assert.Contains(Sample, Pdf.Text(boldPdf).Replace("\n", string.Empty));
            Assert.Contains(Sample, Pdf.Text(italicPdf).Replace("\n", string.Empty));
            Assert.Contains(Sample, Pdf.Text(biPdf).Replace("\n", string.Empty));

            string[] regFonts = BaseFonts(regPdf);
            string[] boldFonts = BaseFonts(boldPdf);
            string[] italicFonts = BaseFonts(italicPdf);
            string[] biFonts = BaseFonts(biPdf);

            Assert.Contains(boldFonts, f => f.IndexOf("Bold", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.Contains(italicFonts, f => f.IndexOf("Italic", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.Contains(biFonts, f =>
                f.IndexOf("Bold", StringComparison.OrdinalIgnoreCase) >= 0
                && f.IndexOf("Italic", StringComparison.OrdinalIgnoreCase) >= 0
            );
            Assert.DoesNotContain(regFonts, f => f.IndexOf("Bold", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.DoesNotContain(regFonts, f => f.IndexOf("Italic", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static bool HasType3Font(byte[] pdf) =>
            Encoding.GetEncoding(28591).GetString(pdf).IndexOf("/Subtype /Type3", StringComparison.Ordinal) >= 0;

        [Fact]
        public void DisplayAndPdf_LucidaConsoleBold_DrawsSyntheticBoldOnDisplayAndSearchableBoldInPdf()
        {
            // Lucida Console has no separate bold file on Windows: bold differs from regular (AutoCAD 2021 draws the
            // text 103.055 wide, and its MTEXT bold 101.928, narrower, where Windows' synthetic bold here is wider at
            // 103.5542), and PDF draws the same synthetic bold face (Type 3 with ToUnicode CMap) so text remains
            // searchable.
            CadDocument regular = MakeDocument("Lucida Console", "lucon.ttf", false, false, 49, false);
            CadDocument bold = MakeDocument("Lucida Console", "lucon.ttf", true, false, 49, false);

            double regWidth = RenderedOutlineWidth(regular);
            double boldWidth = RenderedOutlineWidth(bold);

            Assert.Equal(103.0553, regWidth, 4);
            Assert.Equal(103.5542, boldWidth, 4);
            Assert.True(boldWidth > regWidth + 0.4);

            byte[] regPdf = WritePdf(regular);
            byte[] boldPdf = WritePdf(bold);
            Assert.False(HasType3Font(regPdf));
            Assert.True(HasType3Font(boldPdf));
            Assert.Contains(Sample, Pdf.Text(regPdf).Replace("\n", string.Empty));
            Assert.Contains(Sample, Pdf.Text(boldPdf).Replace("\n", string.Empty));
            Pdf.AssertCrossReferencesPointAtTheirObjects(boldPdf);
        }

        // One fact for each: a Windows without the Korean or the Japanese fonts skips its own and says why.
        [InstalledFontFact("Gulim")]
        public void Pdf_GulimAndMsGothicBold_DrawBoldNotRegularAndKeepSearchableText_Gulim() =>
            DrawsBoldNotRegularAndKeepsSearchableText("Gulim", "gulim.ttc", 49);

        [InstalledFontFact("MS Gothic")]
        public void Pdf_GulimAndMsGothicBold_DrawBoldNotRegularAndKeepSearchableText_MsGothic() =>
            DrawsBoldNotRegularAndKeepsSearchableText("MS Gothic", "msgothic.ttc", 49);

        private static void DrawsBoldNotRegularAndKeepsSearchableText(
            string family,
            string fileName,
            int pitchAndFamily
        )
        {
            // Both inline MTEXT \f...|b1; codes and a Bold text style must draw bold in PDF (Type 3 synthetic bold,
            // matching screen display and base) rather than falling back to the regular TrueType font, while keeping
            // searchable text via the Type 3 ToUnicode CMap.
            CadDocument regularDoc = MakeDocument(family, fileName, false, false, pitchAndFamily, false);
            CadDocument styleBoldDoc = MakeDocument(family, fileName, true, false, pitchAndFamily, false);

            var inlineDb = new DxfDatabase("AC1027");
            inlineDb.ModelSpace.AppendEntity(
                new DxfMText
                {
                    Contents = @"{\f" + family + "|b1|i0;" + Sample + "}",
                    Location = new GeoPoint3(10, 20, 0),
                    TextHeight = 10.0,
                    Attachment = DxfAttachmentPoint.TopLeft,
                }
            );
            CadDocument inlineBoldDoc = CadDocument.From(inlineDb);
            inlineBoldDoc.Fonts = new CadFonts(null, CadFonts.BuiltInName, null, SkiaCanvasRenderer.HasFamily);

            byte[] regPdf = WritePdf(regularDoc);
            byte[] styleBoldPdf = WritePdf(styleBoldDoc);
            byte[] inlineBoldPdf = WritePdf(inlineBoldDoc);

            Assert.False(HasType3Font(regPdf));
            Assert.True(HasType3Font(styleBoldPdf));
            Assert.True(HasType3Font(inlineBoldPdf));
            Assert.Empty(BaseFonts(styleBoldPdf));
            Assert.Empty(BaseFonts(inlineBoldPdf));
            Assert.Contains(Sample, Pdf.Text(styleBoldPdf).Replace("\n", string.Empty));
            Assert.Contains(Sample, Pdf.Text(inlineBoldPdf).Replace("\n", string.Empty));
            Pdf.AssertCrossReferencesPointAtTheirObjects(styleBoldPdf);
            Pdf.AssertCrossReferencesPointAtTheirObjects(inlineBoldPdf);
        }

        [Theory]
        [InlineData("Lucida Console", "lucon.ttf", 49, 103.0553, 103.5542)]
        [InlineData("Gulim", "gulim.ttc", 49, 85.3662, 85.7923)]
        [InlineData("MS Gothic", "msgothic.ttc", 49, 70.1015, 70.5076)]
        [InlineData("Bahnschrift", "bahnschrift.ttf", 34, 79.8212, 80.0963)]
        [InlineData("Arial", "arial.ttf", 34, 86.8622, 88.6221)]
        public void Display_LetterRings_PreservesBaseBoldWidthsForSyntheticAndVariableFamilies(
            string family,
            string fileName,
            int pitchAndFamily,
            double expectedRegular,
            double expectedBold
        )
        {
            // Both a Bold text style and an inline MTEXT \f...|b1; code must preserve the base renderer's synthetic /
            // variable bold face on screen (never falling back to regular on display).
            CadDocument styleReg = MakeDocument(family, fileName, false, false, pitchAndFamily, false);
            CadDocument styleBold = MakeDocument(family, fileName, true, false, pitchAndFamily, false);

            Assert.Equal(expectedRegular, RenderedOutlineWidth(styleReg), 4);
            Assert.Equal(expectedBold, RenderedOutlineWidth(styleBold), 4);

            // Inline MTEXT \fFamily|b1|i0; code on a regular style produces the same bold display outlines.
            Func<string, bool, bool, string, double> savedMeasure = CadTrueTypeFonts.MeasureWidth;

            try
            {
                CadTrueTypeFonts.MeasureWidth = null;
                var database = new DxfDatabase("AC1027");
                database.ModelSpace.AppendEntity(
                    new DxfMText
                    {
                        Contents = @"{\f" + family + "|b1|i0;" + Sample + "}",
                        Location = new GeoPoint3(10, 20, 0),
                        TextHeight = 10.0,
                        Attachment = DxfAttachmentPoint.TopLeft,
                    }
                );
                CadDocument inlineDoc = CadDocument.From(database);
                inlineDoc.Fonts = new CadFonts(null, CadFonts.BuiltInName, null, SkiaCanvasRenderer.HasFamily);
                Assert.Equal(expectedBold, RenderedOutlineWidth(inlineDoc), 4);
            }
            finally
            {
                CadTrueTypeFonts.MeasureWidth = savedMeasure;
            }
        }

        [Fact]
        public void DisplayAndPdf_TahomaBoldItalic_DrawsBoldItalicOnScreenAndSearchableInPdf()
        {
            // Tahoma ships with tahoma.ttf and tahomabd.ttf (no italic file). Both screen and PDF use DirectWrite's
            // bold-italic face (synthetic italic over Tahoma Bold), keeping searchable text in PDF.
            CadDocument regular = MakeDocument("Tahoma", "tahoma.ttf", false, false, 34, false);
            CadDocument boldItalic = MakeDocument("Tahoma", "tahoma.ttf", true, true, 34, false);

            Assert.True(RenderedOutlineWidth(boldItalic) > RenderedOutlineWidth(regular) + 1.0);

            byte[] pdf = WritePdf(boldItalic);
            Assert.True(HasType3Font(pdf));
            Assert.Contains(Sample, Pdf.Text(pdf).Replace("\n", string.Empty));
            Pdf.AssertCrossReferencesPointAtTheirObjects(pdf);
        }
    }
}
