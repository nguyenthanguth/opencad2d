using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// TrueType text styles carrying bold or italic flags in DXF STYLE extended data (ACAD group 1071) are resolved,
    /// measured and displayed with the matching bold / italic face for TEXT, MTEXT and dimension words, falling back to
    /// the regular face where a family has no bold or italic file, while leaving SHX styles untouched.
    /// </summary>
    public class TrueTypeStyleBoldItalicTests
    {
        private const string Sample = "HELLO 12345";

        private static CadDocument MakeDocument(
            string styleName,
            string fileName,
            DxfFontDescriptor font,
            bool fontsOn,
            Action<DxfDatabase> addEntities
        )
        {
            var database = new DxfDatabase("AC1027");
            var style = new DxfTextStyleTableRecord { Name = styleName, FileName = fileName };
            database.TextStyleTable.Add(style);
            style.Font = font;
            addEntities(database);
            CadDocument document = CadDocument.From(database);

            if (fontsOn)
            {
                document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            }

            return document;
        }

        private static double MeasureTextInkWidth(
            string family,
            string fileName,
            bool bold,
            bool italic,
            int pitchAndFamily,
            bool fontsOn,
            out DisplayText2 shown
        )
        {
            DxfDBText entity = null;
            CadDocument document = MakeDocument(
                "TT_STYLE",
                fileName,
                new DxfFontDescriptor(family, bold, italic, 0, pitchAndFamily),
                fontsOn,
                db =>
                {
                    entity = new DxfDBText
                    {
                        TextString = Sample,
                        Position = new GeoPoint3(0, 0, 0),
                        Height = 10.0,
                        TextStyleName = "TT_STYLE",
                    };
                    db.ModelSpace.AppendEntity(entity);
                }
            );
            shown = Assert.IsType<DisplayText2>(Assert.Single(document.GetDisplay(document.ModelSpace).Items));
            Assert.True(document.TextInk(entity, out _, out double left, out double right));
            return right - left;
        }

        private static double MeasureMTextWidth(
            string family,
            string fileName,
            bool bold,
            bool italic,
            int pitchAndFamily,
            string contents,
            out DisplayText2 whole,
            out DisplayText2 part
        )
        {
            DxfMText entity = null;
            CadDocument document = MakeDocument(
                "TT_STYLE",
                fileName,
                new DxfFontDescriptor(family, bold, italic, 0, pitchAndFamily),
                true,
                db =>
                {
                    entity = new DxfMText
                    {
                        Contents = contents,
                        Location = new GeoPoint3(0, 0, 0),
                        TextHeight = 10.0,
                        Attachment = DxfAttachmentPoint.TopLeft,
                        TextStyleName = "TT_STYLE",
                    };
                    db.ModelSpace.AppendEntity(entity);
                }
            );
            whole = Assert.IsType<DisplayText2>(Assert.Single(document.GetDisplay(document.ModelSpace).Items));
            part = Assert.IsType<DisplayText2>(Assert.Single(whole.Parts));
            return document.LayoutOf(entity).ActualWidth;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Text_OfBoldAndItalicArialStyles_MeasuresWithMatchingFaceAndCarriesFlags(bool fontsOn)
        {
            double regular = MeasureTextInkWidth("Arial", "arial.ttf", false, false, 34, fontsOn, out DisplayText2 r);
            double bold = MeasureTextInkWidth("Arial", "arial.ttf", true, false, 34, fontsOn, out DisplayText2 b);
            double italic = MeasureTextInkWidth("Arial", "arial.ttf", false, true, 34, fontsOn, out DisplayText2 i);
            double boldItalic = MeasureTextInkWidth("Arial", "arial.ttf", true, true, 34, fontsOn, out DisplayText2 bi);

            Assert.Equal("Arial", r.FontName);
            Assert.False(r.IsBold);
            Assert.False(r.IsItalic);

            Assert.Equal("Arial", b.FontName);
            Assert.True(b.IsBold);
            Assert.False(b.IsItalic);

            Assert.Equal("Arial", i.FontName);
            Assert.False(i.IsBold);
            Assert.True(i.IsItalic);

            Assert.Equal("Arial", bi.FontName);
            Assert.True(bi.IsBold);
            Assert.True(bi.IsItalic);

            // AutoCAD 2021 textbox ink widths of "HELLO 12345" at height 10:
            // regular 86.8622, bold 88.6221, italic 88.1787, bold italic 89.7612.
            Assert.Equal(86.8622, regular, 3);
            Assert.Equal(88.6221, bold, 3);
            Assert.Equal(88.1787, italic, 3);
            Assert.Equal(89.7612, boldItalic, 3);
            Assert.NotEqual(regular, bold);
            Assert.NotEqual(regular, italic);
            Assert.NotEqual(regular, boldItalic);
            Assert.NotEqual(bold, boldItalic);
        }

        [Fact]
        public void Text_OfBoldTimesNewRomanStyle_MeasuresWithBoldFaceAfterDxfRoundTrip()
        {
            var database = new DxfDatabase("AC1027");
            var regularStyle = new DxfTextStyleTableRecord { Name = "TNR_REG", FileName = "times.ttf" };
            database.TextStyleTable.Add(regularStyle);
            regularStyle.Font = new DxfFontDescriptor("Times New Roman", false, false, 0, 18);

            var boldStyle = new DxfTextStyleTableRecord { Name = "TNR_BOLD", FileName = "times.ttf" };
            database.TextStyleTable.Add(boldStyle);
            boldStyle.Font = new DxfFontDescriptor("Times New Roman", true, false, 0, 18);

            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = Sample,
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 10.0,
                    TextStyleName = "TNR_REG",
                }
            );
            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = Sample,
                    Position = new GeoPoint3(0, 30, 0),
                    Height = 10.0,
                    TextStyleName = "TNR_BOLD",
                }
            );

            // Round-trip through DXF so the STYLE 1071 flags are read back from extended data.
            byte[] dxfBytes;

            using (var memory = new MemoryStream())
            {
                database.Save(memory);
                dxfBytes = memory.ToArray();
            }

            DxfDatabase reopened;

            using (var memory = new MemoryStream(dxfBytes))
            {
                reopened = DxfDatabase.Open(memory);
            }

            CadDocument document = CadDocument.From(reopened);
            document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            DxfDBText[] texts = reopened.ModelSpace.OfType<DxfDBText>().ToArray();
            Assert.Equal(2, texts.Length);
            Assert.True(document.TextInk(texts[0], out _, out double regLeft, out double regRight));
            Assert.True(document.TextInk(texts[1], out _, out double boldLeft, out double boldRight));

            // AutoCAD 2021 textbox ink widths of "HELLO 12345" at height 10 in Times New Roman:
            // regular 87.7650, bold 92.4566.
            Assert.Equal(87.7650, regRight - regLeft, 3);
            Assert.Equal(92.4566, boldRight - boldLeft, 3);
            Assert.True(boldRight - boldLeft > regRight - regLeft + 4.0);
        }

        [Fact]
        public void MText_OfBoldAndItalicArialStyles_MeasuresAndDrawsWithMatchingFaceAndHonoursInlineOverride()
        {
            double regular = MeasureMTextWidth(
                "Arial",
                "arial.ttf",
                false,
                false,
                34,
                Sample,
                out _,
                out DisplayText2 r
            );
            double bold = MeasureMTextWidth("Arial", "arial.ttf", true, false, 34, Sample, out _, out DisplayText2 b);
            double italic = MeasureMTextWidth("Arial", "arial.ttf", false, true, 34, Sample, out _, out DisplayText2 i);
            double boldItalic = MeasureMTextWidth(
                "Arial",
                "arial.ttf",
                true,
                true,
                34,
                Sample,
                out _,
                out DisplayText2 bi
            );

            Assert.False(r.IsBold);
            Assert.False(r.IsItalic);
            Assert.True(b.IsBold);
            Assert.False(b.IsItalic);
            Assert.False(i.IsBold);
            Assert.True(i.IsItalic);
            Assert.True(bi.IsBold);
            Assert.True(bi.IsItalic);

            // AutoCAD 2021 MTEXT ActualWidth (group 42) of "HELLO 12345" at height 10:
            // regular 86.862210, bold 88.622101, italic 88.178718, bold italic 89.761255.
            Assert.Equal(86.8622, regular, 3);
            Assert.Equal(88.6221, bold, 3);
            Assert.Equal(88.1787, italic, 3);
            Assert.Equal(89.7613, boldItalic, 3);

            // Color-only inline override inherits the style's bold flag; explicit \f...|b0|i0; turns it off.
            double boldColor = MeasureMTextWidth(
                "Arial",
                "arial.ttf",
                true,
                false,
                34,
                @"{\C1;" + Sample + "}",
                out _,
                out DisplayText2 bc
            );
            double boldOff = MeasureMTextWidth(
                "Arial",
                "arial.ttf",
                true,
                false,
                34,
                @"{\fArial|b0|i0|c0|p34;" + Sample + "}",
                out _,
                out DisplayText2 bo
            );

            Assert.True(bc.IsBold);
            Assert.Equal(bold, boldColor, 4);
            Assert.False(bo.IsBold);
            Assert.Equal(regular, boldOff, 4);
        }

        [Fact]
        public void TrueTypeStyle_WithNoBoldOrItalicFile_FallsBackToRegularFaceWithoutError()
        {
            // Lucida Console (lucon.ttf) ships on Windows with a regular file only (no bold or italic file).
            double textRegular = MeasureTextInkWidth(
                "Lucida Console",
                "lucon.ttf",
                false,
                false,
                49,
                true,
                out DisplayText2 tr
            );
            double textBold = MeasureTextInkWidth(
                "Lucida Console",
                "lucon.ttf",
                true,
                false,
                49,
                true,
                out DisplayText2 tb
            );
            double textBoldItalic = MeasureTextInkWidth(
                "Lucida Console",
                "lucon.ttf",
                true,
                true,
                49,
                true,
                out DisplayText2 tbi
            );

            Assert.True(textRegular > 0.0);
            Assert.Equal(textRegular, textBold, 6);
            Assert.Equal(textRegular, textBoldItalic, 6);
            Assert.Equal("Lucida Console", tr.FontName);
            Assert.Equal("Lucida Console", tb.FontName);
            Assert.Equal("Lucida Console", tbi.FontName);

            double mtextRegular = MeasureMTextWidth(
                "Lucida Console",
                "lucon.ttf",
                false,
                false,
                49,
                Sample,
                out _,
                out _
            );
            double mtextBold = MeasureMTextWidth("Lucida Console", "lucon.ttf", true, false, 49, Sample, out _, out _);

            Assert.True(mtextRegular > 0.0);
            Assert.Equal(mtextRegular, mtextBold, 6);
        }

        [Fact]
        public void DimensionWords_OfBoldAndItalicArialStyles_MeasureWithMatchingFace()
        {
            var database = new DxfDatabase("AC1027");
            var reg = new DxfTextStyleTableRecord { Name = "AR_R", FileName = "arial.ttf" };
            var bld = new DxfTextStyleTableRecord { Name = "AR_B", FileName = "arial.ttf" };
            var itl = new DxfTextStyleTableRecord { Name = "AR_I", FileName = "arial.ttf" };
            database.TextStyleTable.Add(reg);
            database.TextStyleTable.Add(bld);
            database.TextStyleTable.Add(itl);
            reg.Font = new DxfFontDescriptor("Arial", false, false, 0, 34);
            bld.Font = new DxfFontDescriptor("Arial", true, false, 0, 34);
            itl.Font = new DxfFontDescriptor("Arial", false, true, 0, 34);

            Assert.True(CadDimensionWords.TryMeasure(reg, Sample, 10.0, out double rw, out _));
            Assert.True(CadDimensionWords.TryMeasure(bld, Sample, 10.0, out double bw, out _));
            Assert.True(CadDimensionWords.TryMeasure(itl, Sample, 10.0, out double iw, out _));

            Assert.Equal(86.8622, rw, 3);
            Assert.Equal(88.6221, bw, 3);
            Assert.Equal(88.1787, iw, 3);
        }

        [Fact]
        public void MText_RegenAfterStyleBecomesBold_RecomputesLayoutWidth()
        {
            DxfMText mtext = null;
            CadDocument document = MakeDocument(
                "TT_STYLE",
                "arial.ttf",
                new DxfFontDescriptor("Arial", false, false, 0, 34),
                true,
                db =>
                {
                    mtext = new DxfMText
                    {
                        Contents = Sample,
                        Location = new GeoPoint3(0, 0, 0),
                        TextHeight = 10.0,
                        Attachment = DxfAttachmentPoint.TopLeft,
                        TextStyleName = "TT_STYLE",
                    };
                    db.ModelSpace.AppendEntity(mtext);
                }
            );

            double before = document.LayoutOf(mtext).ActualWidth;
            Assert.Equal(86.8622, before, 3);

            document.Database.TextStyleTable["TT_STYLE"].Font = new DxfFontDescriptor("Arial", true, false, 0, 34);
            document.Regen();

            double after = document.LayoutOf(mtext).ActualWidth;
            Assert.Equal(88.6221, after, 3);
            DisplayText2 whole = Assert.IsType<DisplayText2>(
                Assert.Single(document.GetDisplay(document.ModelSpace).Items)
            );
            Assert.True(Assert.IsType<DisplayText2>(Assert.Single(whole.Parts)).IsBold);
        }

        [Fact]
        public void TextOutlines_OfBoldArialStyle_UseBoldFace()
        {
            MeasureTextInkWidth("Arial", "arial.ttf", false, false, 34, true, out DisplayText2 reg);
            MeasureTextInkWidth("Arial", "arial.ttf", true, false, 34, true, out DisplayText2 bold);

            double Span(DisplayText2 item)
            {
                System.Collections.Generic.List<double[]> contours = CadTextOutlines.Contours(item);
                Assert.NotNull(contours);
                Assert.NotEmpty(contours);
                double minX = double.PositiveInfinity;
                double maxX = double.NegativeInfinity;

                foreach (double[] ring in contours)
                {
                    for (int i = 0; i + 1 < ring.Length; i += 2)
                    {
                        minX = Math.Min(minX, ring[i]);
                        maxX = Math.Max(maxX, ring[i]);
                    }
                }

                return maxX - minX;
            }

            double regSpan = Span(reg);
            double boldSpan = Span(bold);
            Assert.Equal(86.8622, regSpan, 3);
            Assert.Equal(88.6221, boldSpan, 3);
        }

        [Fact]
        public void ShxStyle_DoesNotBecomeBoldOrItalicAndDrawsSameStrokes()
        {
            var database = new DxfDatabase("AC1027");
            var plainStyle = new DxfTextStyleTableRecord
            {
                Name = "SHX_PLAIN",
                FileName = CadFonts.BuiltInName + ".shx",
            };
            var flaggedStyle = new DxfTextStyleTableRecord
            {
                Name = "SHX_FLAG",
                FileName = CadFonts.BuiltInName + ".shx",
            };
            database.TextStyleTable.Add(plainStyle);
            database.TextStyleTable.Add(flaggedStyle);
            flaggedStyle.Font = new DxfFontDescriptor(string.Empty, true, true, 0, 0);

            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = Sample,
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 10.0,
                    TextStyleName = "SHX_PLAIN",
                }
            );
            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = Sample,
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 10.0,
                    TextStyleName = "SHX_FLAG",
                }
            );

            CadDocument document = CadDocument.From(database);
            document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            DisplayText2[] shown = document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>().ToArray();

            Assert.Equal(2, shown.Length);
            Assert.False(shown[0].IsBold);
            Assert.False(shown[0].IsItalic);
            Assert.False(shown[1].IsBold);
            Assert.False(shown[1].IsItalic);
            Assert.NotNull(shown[0].Strokes);
            Assert.NotNull(shown[1].Strokes);
            Assert.Equal(shown[0].Strokes.Count, shown[1].Strokes.Count);
            Assert.Equal(shown[0].EstimatedWidth, shown[1].EstimatedWidth, 9);
        }
    }
}
