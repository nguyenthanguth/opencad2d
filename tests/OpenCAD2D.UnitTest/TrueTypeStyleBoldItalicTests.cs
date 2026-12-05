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
        public void TrueTypeStyle_WithNoBoldOrItalicFile_CarriesFlagsAndMeasuresWithoutError()
        {
            // Lucida Console (lucon.ttf) ships on Windows with a regular file only. AutoCAD 2021 draws Lucida Console
            // Bold differently from Regular (MTEXT W=102.126348 vs 103.055339), so DisplayText2 preserves IsBold/IsItalic
            // for the renderer's synthetic bold/italic while file-based core outline measuring falls back to lucon.ttf
            // without error.
            string regularPath = CadTrueTypeFonts.PathOf("Lucida Console", false, false);
            string boldPath = CadTrueTypeFonts.PathOf("Lucida Console", true, false);
            Assert.NotNull(regularPath);
            Assert.Equal(regularPath, boldPath, StringComparer.OrdinalIgnoreCase);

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
            Assert.True(textBold > 0.0);
            Assert.True(textBoldItalic > 0.0);
            Assert.Equal("Lucida Console", tr.FontName);
            Assert.False(tr.IsBold);
            Assert.False(tr.IsItalic);
            Assert.Equal("Lucida Console", tb.FontName);
            Assert.True(tb.IsBold);
            Assert.False(tb.IsItalic);
            Assert.Equal("Lucida Console", tbi.FontName);
            Assert.True(tbi.IsBold);
            Assert.True(tbi.IsItalic);

            double mtextBold = MeasureMTextWidth(
                "Lucida Console",
                "lucon.ttf",
                true,
                false,
                49,
                Sample,
                out _,
                out DisplayText2 mbPart
            );

            Assert.True(mtextBold > 0.0);
            Assert.True(mbPart.IsBold);
            Assert.False(mbPart.IsItalic);
        }

        [Fact]
        public void CadFontFiles_Find_IgnoresSemiBoldAndPicksExactBoldFace()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gk", "fontfiles-bold-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string regularFile = Path.Combine(folder, "SampleFam-Regular.ttf");
                string semiBoldFile = Path.Combine(folder, "SampleFam-SemiBold.ttf");
                string boldFile = Path.Combine(folder, "SampleFam-Bold.ttf");
                string boldItalicFile = Path.Combine(folder, "SampleFam-BoldItalic.ttf");

                File.WriteAllBytes(regularFile, MinimalNameHeadTtf("SampleFam", "Regular", 0));
                File.WriteAllBytes(semiBoldFile, MinimalNameHeadTtf("SampleFam", "SemiBold", 0));

                // Without an exact Bold face, SemiBold is not picked for a bold style: fall back to Regular.
                Assert.Equal(
                    Path.GetFullPath(regularFile),
                    CadFontFiles.Find(new[] { folder }, "SampleFam", bold: true)
                );

                File.WriteAllBytes(boldFile, MinimalNameHeadTtf("SampleFam", "Bold", 1));
                File.WriteAllBytes(boldItalicFile, MinimalNameHeadTtf("SampleFam", "Bold Italic", 3));

                Assert.Equal(Path.GetFullPath(boldFile), CadFontFiles.Find(new[] { folder }, "SampleFam", bold: true));
                Assert.Equal(
                    Path.GetFullPath(boldItalicFile),
                    CadFontFiles.Find(new[] { folder }, "SampleFam", bold: true, italic: true)
                );

                // A localized or unusual subfamily name (e.g. German "Fett" / abbreviated "Bd") with head.macStyle
                // bold bit set is still recognised as bold.
                string localizedFolder = Path.Combine(folder, "localized");
                Directory.CreateDirectory(localizedFolder);
                string locRegular = Path.Combine(localizedFolder, "LocFam-Regular.ttf");
                string locFett = Path.Combine(localizedFolder, "LocFam-Fett.ttf");
                File.WriteAllBytes(locRegular, MinimalNameHeadTtf("LocFam", "Regular", 0));
                File.WriteAllBytes(locFett, MinimalNameHeadTtf("LocFam", "Fett", 1));

                Assert.Equal(
                    Path.GetFullPath(locFett),
                    CadFontFiles.Find(new[] { localizedFolder }, "LocFam", bold: true)
                );
            }
            finally
            {
                try
                {
                    Directory.Delete(folder, true);
                }
                catch (IOException)
                {
                    // Best-effort cleanup of temp folder.
                }
            }
        }

        private static byte[] MinimalNameHeadTtf(string family, string subfamily, int macStyle)
        {
            byte[] famBytes = System.Text.Encoding.BigEndianUnicode.GetBytes(family);
            byte[] subBytes = System.Text.Encoding.BigEndianUnicode.GetBytes(subfamily);
            int stringOffset = 6 + (2 * 12);
            var nameTable = new System.Collections.Generic.List<byte>();
            AddU16(nameTable, 0);
            AddU16(nameTable, 2);
            AddU16(nameTable, stringOffset);
            AddU16(nameTable, 3);
            AddU16(nameTable, 1);
            AddU16(nameTable, 0x409);
            AddU16(nameTable, 1);
            AddU16(nameTable, famBytes.Length);
            AddU16(nameTable, 0);
            AddU16(nameTable, 3);
            AddU16(nameTable, 1);
            AddU16(nameTable, 0x409);
            AddU16(nameTable, 2);
            AddU16(nameTable, subBytes.Length);
            AddU16(nameTable, famBytes.Length);
            nameTable.AddRange(famBytes);
            nameTable.AddRange(subBytes);

            byte[] headTable = new byte[54];
            headTable[44] = (byte)(macStyle >> 8);
            headTable[45] = (byte)macStyle;

            int headOffset = 12 + (2 * 16);
            int nameOffset = headOffset + ((headTable.Length + 3) & ~3);
            var file = new System.Collections.Generic.List<byte>();
            AddU32(file, 0x00010000);
            AddU16(file, 2);
            AddU16(file, 0);
            AddU16(file, 0);
            AddU16(file, 0);

            file.AddRange(System.Text.Encoding.ASCII.GetBytes("head"));
            AddU32(file, 0);
            AddU32(file, (uint)headOffset);
            AddU32(file, (uint)headTable.Length);

            file.AddRange(System.Text.Encoding.ASCII.GetBytes("name"));
            AddU32(file, 0);
            AddU32(file, (uint)nameOffset);
            AddU32(file, (uint)nameTable.Count);

            file.AddRange(headTable);
            while (file.Count < nameOffset)
            {
                file.Add(0);
            }

            file.AddRange(nameTable);
            return file.ToArray();
        }

        private static void AddU16(System.Collections.Generic.List<byte> list, int value)
        {
            list.Add((byte)(value >> 8));
            list.Add((byte)value);
        }

        private static void AddU32(System.Collections.Generic.List<byte> list, uint value)
        {
            list.Add((byte)(value >> 24));
            list.Add((byte)(value >> 16));
            list.Add((byte)(value >> 8));
            list.Add((byte)value);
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
        public void Text_WithTrueTypeMarksOnBoldArialStyle_PreservesBoldFlagAndScalesUnderlineToBoldWidth()
        {
            DisplayText2 BuildMarked(bool bold)
            {
                CadDocument doc = MakeDocument(
                    "TT_STYLE",
                    "arial.ttf",
                    new DxfFontDescriptor("Arial", bold, false, 0, 34),
                    true,
                    db =>
                    {
                        db.ModelSpace.AppendEntity(
                            new DxfDBText
                            {
                                TextString = "%%u" + Sample + "%%u",
                                Position = new GeoPoint3(0, 0, 0),
                                Height = 10.0,
                                TextStyleName = "TT_STYLE",
                            }
                        );
                    }
                );
                return Assert.IsType<DisplayText2>(Assert.Single(doc.GetDisplay(doc.ModelSpace).Items));
            }

            DisplayText2 reg = BuildMarked(false);
            DisplayText2 bld = BuildMarked(true);

            Assert.False(reg.IsBold);
            Assert.True(bld.IsBold);
            Assert.NotNull(reg.Parts);
            Assert.NotNull(bld.Parts);

            DisplayText2 regInner = Assert.IsType<DisplayText2>(reg.Parts[0]);
            DisplayText2 bldInner = Assert.IsType<DisplayText2>(bld.Parts[0]);
            Assert.False(regInner.IsBold);
            Assert.True(bldInner.IsBold);

            DisplayPolyline2 regLine = Assert.Single(reg.Parts.OfType<DisplayPolyline2>());
            DisplayPolyline2 bldLine = Assert.Single(bld.Parts.OfType<DisplayPolyline2>());
            double regLen = regLine.Bounds.MaxX - regLine.Bounds.MinX;
            double bldLen = bldLine.Bounds.MaxX - bldLine.Bounds.MinX;
            Assert.True(bldLen > regLen + 1.0);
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
