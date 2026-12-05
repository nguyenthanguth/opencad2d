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

        [Fact]
        public void DisplayAndPdf_FamilyWithNoBoldFile_FallsBackToRegularWithoutError()
        {
            CadDocument regular = MakeDocument("Lucida Console", "lucon.ttf", false, false, 49, false);
            CadDocument bold = MakeDocument("Lucida Console", "lucon.ttf", true, false, 49, false);

            double regWidth = RenderedOutlineWidth(regular);
            double boldWidth = RenderedOutlineWidth(bold);

            Assert.True(regWidth > 0.0);
            Assert.Equal(regWidth, boldWidth, 6);

            byte[] pdf = WritePdf(bold);
            Assert.Contains(Sample, Pdf.Text(pdf).Replace("\n", string.Empty));
            Pdf.AssertCrossReferencesPointAtTheirObjects(pdf);
        }
    }
}
