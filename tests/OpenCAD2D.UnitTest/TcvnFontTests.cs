using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The TCVN fonts of Vietnamese drawings (.VnTimeH), read from their files, and the faces of a collection after the
    /// first (MS PGothic). The TCVN byte 0xB7 is ã: the fonts hold its letter at U+2219 alone, and AutoCAD 2021 draws U+00B7
    /// by it.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)] // Sets the canvas's measure, which other tests read as none.
    public class TcvnFontTests : IDisposable
    {
        private readonly Func<string, bool, bool, string, double> _measure = CadTrueTypeFonts.MeasureWidth;

        private readonly Func<string, bool, bool, double> _em = CadTextInk.CanvasEm;

        public void Dispose()
        {
            CadTrueTypeFonts.MeasureWidth = _measure;
            CadTextInk.CanvasEm = _em;
        }

        private static CadDocument Drawing(string file, string family, params DxfEntity[] entities)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var style = new DxfTextStyleTableRecord { Name = "GH", FileName = file };
            database.TextStyleTable.Add(style);
            style.Font = new DxfFontDescriptor(family, false, false, 0, 34);

            foreach (DxfEntity entity in entities)
            {
                database.ModelSpace.AppendEntity(entity);
            }

            return CadDocument.From(database);
        }

        private static DxfDBText Text(string words) =>
            new DxfDBText
            {
                TextString = words,
                Height = 10.0,
                Position = new GeoPoint3(0, 0, 0),
                TextStyleName = "GH",
            };

        private static DisplayText2 Shown(CadDocument document) =>
            document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>().Single();

        private static byte[] Picture(string file, string family, string words)
        {
            CadDocument document = Drawing(file, family, Text(words));
            CadRender.Prepare(document);
            return CadRender
                .Draw(
                    document,
                    new CadRenderOptions
                    {
                        Box = new DisplayBox(-5, -5, 45, 20),
                        Width = 500,
                        Height = 250,
                    }
                )
                .Rgb;
        }

        private static string Svg(string file, string family, string words)
        {
            CadDocument document = Drawing(file, family, Text(words));
            CadRender.Prepare(document);
            return Encoding.UTF8.GetString(
                CadSvgWriter.Write(CadVectorPicture.Of(document, document.ModelSpace, null, DisplayBox.Empty))
            );
        }

        [InstalledFontTheory(".VnTimeH", ".VnArialH")]
        [InlineData("VHTIME.TTF", ".VnTimeH")]
        [InlineData("VHARIAL.TTF", ".VnArialH")]
        public void TheCanvasDrawsTheMiddleDotByTheFontsOwnBulletOperator(string file, string family)
        {
            Assert.Equal(Picture(file, family, "M\u2219"), Picture(file, family, "M\u00B7"));
            Assert.Equal(
                SkiaCanvasRenderer.MeasureWidth(family, false, false, "M\u2219"),
                SkiaCanvasRenderer.MeasureWidth(family, false, false, "M\u00B7")
            );
            Assert.Equal(Rings(family, "M\u2219"), Rings(family, "M\u00B7"));
        }

        // The ToUnicode maps of a PDF of the text, inflated: what searching and copying in it read.
        private static string Maps(string file, string family, string words)
        {
            // A line along the bottom and one along the top, so that the plot of the extents holds the letters whole.
            CadDocument document = Drawing(
                file,
                family,
                Text(words),
                new DxfLine { StartPoint = new GeoPoint3(-5, -5, 0), EndPoint = new GeoPoint3(50, -5, 0) },
                new DxfLine { StartPoint = new GeoPoint3(-5, 20, 0), EndPoint = new GeoPoint3(50, 20, 0) }
            );
            CadRender.Prepare(document);
            CadPlotSettings settings = CadPlotSettings.Read(document, document.ModelSpace);
            var written = new MemoryStream();
            CadPdfWriter.Write(written, document, document.ModelSpace, settings, DisplayBox.Empty);
            byte[] pdf = written.ToArray();
            string latin = Encoding.GetEncoding(28591).GetString(pdf);
            var maps = new StringBuilder();

            foreach (Match stream in Regex.Matches(latin, "stream\r?\n"))
            {
                int from = stream.Index + stream.Length;
                int length = latin.IndexOf("endstream", from, StringComparison.Ordinal) - from;

                if (length < 3 || pdf[from] != 0x78)
                {
                    continue;
                }

                using (var packed = new MemoryStream(pdf, from + 2, length - 2))
                using (var inflate = new DeflateStream(packed, CompressionMode.Decompress))
                using (var reader = new StreamReader(inflate, Encoding.GetEncoding(28591)))
                {
                    string content = reader.ReadToEnd();

                    if (content.Contains("beginbf"))
                    {
                        maps.Append(content);
                    }
                }
            }

            return maps.ToString();
        }

        [InstalledFontTheory(".VnTimeH", ".VnArialH")]
        [InlineData("VHTIME.TTF", ".VnTimeH")]
        [InlineData("VHARIAL.TTF", ".VnArialH")]
        public void APdfReadsTheMiddleDotOfATcvnFontAsTheCodeTyped(string file, string family)
        {
            string maps = Maps(file, family, "M\u00B7");

            Assert.Contains("<00B7>", maps);
            Assert.DoesNotContain("<2219>", maps);
        }

        [Fact]
        public void APdfReadsArialsBulletOperatorAsItIs() =>
            Assert.Contains("<2219>", Maps("arial.ttf", "Arial", "M\u2219"));

        private static List<double[]> Rings(string family, string words)
        {
            using (var renderer = new SkiaCanvasRenderer())
            {
                var text = new DisplayText2(words, 0, 0, 100, 0, 1, 0, 0, null, null, null, family, 0);
                return renderer.LetterRings(text, new CanvasOptions()).ToList();
            }
        }

        [InstalledFontFact(".VnTimeH")]
        public void TheSvgWritesTheMiddleDotAsTheBulletOperatorTheFontHas_AndArialKeepsItsOwn()
        {
            Assert.Contains(">M\u2219<", Svg("VHTIME.TTF", ".VnTimeH", "M\u00B7"));
            Assert.Contains(">M\u00B7<", Svg("arial.ttf", "Arial", "M\u00B7"));
        }

        [InstalledFontFact(".VnTimeH")]
        public void ATextsPickBoxIsAsWideAsItsLetters()
        {
            DisplayText2 shown = Shown(Drawing("VHTIME.TTF", ".VnTimeH", Text("Handgloves")));

            DisplayBox box = CadSpatialIndex.Measured(shown).VisibleBounds;

            // AutoCAD 2021's textbox: 0.252 to 100.101. It was 60, 0.6 of the height a letter.
            Assert.InRange(box.MaxX - box.MinX, 99.0, 101.0);
        }

        [InstalledFontFact(".VnTimeH")]
        public void AnMTextIsWrappedAndMeasuredAsAutoCadDoes()
        {
            var mtext = new DxfMText
            {
                Contents = "MAT CAT A-A abc def \u00B5\u00C8 ghi jkl",
                TextHeight = 1000.0,
                Width = 15000.0,
                Attachment = DxfAttachmentPoint.TopLeft,
                TextStyleName = "GH",
            };
            CadDocument document = Drawing("VHTIME.TTF", ".VnTimeH", mtext);

            CadMTextLayout layout = document.LayoutOf((DxfMText)document.FindEntity(mtext.Handle));

            // AutoCAD 2021 (accoreconsole): ActualWidth 12926.4600, ActualHeight 3257.1497.
            Assert.Equal(12926.46, layout.ActualWidth, 1.0);
            Assert.Equal(3257.15, layout.ActualHeight, 1.0);
        }

        [InstalledFontTheory("MS PGothic", "Cambria Math")]
        [InlineData("MS PGothic")]
        [InlineData("Cambria Math")]
        public void AFaceAfterTheFirstOfACollectionIsReadFromItsFile(string family)
        {
            CadTextInk ink = CadTextInk.Of(new CadFontFace(family, null, null, null), false, false);

            Assert.NotNull(ink.TrueType);

            // The face read is the one the canvas draws, not the first of the file: its H is as wide.
            int at = 0;
            double canvas = SkiaCanvasRenderer.MeasureWidth(family, false, false, "H");
            Assert.Equal(canvas, ink.Next("H", ref at).Advance, 2);
        }

        // Sitka Banner is the sixth face of Sitka.ttc. Its width is not held to the canvas's: Windows may draw that name
        // from the variable SitkaVF.ttf, another file.
        [InstalledFontFact("Sitka Banner")]
        public void TheSixthFaceOfACollectionIsRead() =>
            Assert.NotNull(CadTextInk.Of(new CadFontFace("Sitka Banner", null, null, null), false, false).TrueType);

        [InstalledFontTheory("MS PGothic")]
        [InlineData("MS PGothic")]
        [InlineData("MS PGothic.ttf")]
        public void ATextOfALaterFaceHasAPickBoxAsWideAsTheCanvasDrawsIt(string font)
        {
            var shown = new DisplayText2("Handgloves", 0, 0, 10, 0, 1, 0, 0, null, null, null, font, 0);

            DisplayBox box = CadSpatialIndex.Measured(shown).VisibleBounds;

            Assert.Equal(
                10.0 * SkiaCanvasRenderer.MeasureWidth("MS PGothic", false, false, "Handgloves"),
                box.MaxX - box.MinX,
                0.5
            );
        }
    }
}
