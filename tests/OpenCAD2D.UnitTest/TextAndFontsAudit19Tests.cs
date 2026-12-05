using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Regression tests for audit 19 findings in Text and Fonts.</summary>
    public sealed class TextAndFontsAudit19Tests : IDisposable
    {
        private readonly FontFolder _folder = new FontFolder();

        public void Dispose() => _folder.Dispose();

        private static CadMTextLayout LayoutOf(string contents, double height, double width = 0.0)
        {
            var db = new DxfDatabase("AC1032");
            db.TextStyleTable["Standard"].FileName = "opencad2d.shx";
            var mtext = new DxfMText
            {
                Contents = contents,
                TextHeight = height,
                Width = width,
                Location = new GeoPoint3(0, 0, 0),
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument document = CadDocument.From(db);
            document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            return document.LayoutOf((DxfMText)document.FindEntity(mtext.Handle));
        }

        // ---- HIGH rows (#5, #6, #7, #12, #13) ----

        [Fact]
        public void Row05_ShxTextStrokesTreatsHardSpaceAsBlankWithCadTextInkWidth()
        {
            var face = new CadFontFace(CadFonts.BuiltInName, CadFonts.BuiltIn, null, null);
            List<double[]> strokes = ShxText.Strokes(
                face,
                "A\u00A0B",
                0.0,
                0.0,
                10.0,
                0.0,
                1.0,
                0,
                0,
                0.0,
                false,
                3.0,
                out double width
            );

            // 'A' has 2 strokes, 'B' has 2 strokes; hard space adds no '?' strokes.
            Assert.Equal(4, strokes.Count);
            double expectedHardSpace = (569.0 / 1466.0) * 10.0;
            Assert.Equal(8.0 + expectedHardSpace + 7.0, width, 4);
        }

        [Fact]
        public void Row06_ShxTextJustificationIncludesArcReach()
        {
            var face = new CadFontFace(CadFonts.BuiltInName, CadFonts.BuiltIn, null, null);
            List<double[]> centered = ShxText.Strokes(
                face,
                "ABC123",
                0.0,
                0.0,
                10.0,
                0.0,
                1.0,
                1,
                0,
                0.0,
                false,
                3.0,
                out double centeredWidth
            );
            List<double[]> right = ShxText.Strokes(
                face,
                "ABC123",
                100.0,
                0.0,
                10.0,
                0.0,
                1.0,
                2,
                0,
                0.0,
                false,
                3.0,
                out _
            );

            // AutoCAD 2021 textbox for opencad2d.shx "ABC123" 10 high: x in [1.0000, 42.2488].
            Assert.Equal(41.2488, centeredWidth, 3);
            double firstStrokeMinXCentered = centered[0][0];
            Assert.Equal(1.0 - ((1.0 + 42.2488) / 2.0), firstStrokeMinXCentered, 3);
            double firstStrokeMinXRight = right[0][0];
            Assert.Equal(100.0 - 42.2488 + 1.0, firstStrokeMinXRight, 3);
        }

        [Fact]
        public void Row07_CadFontsResolvesSubstitutesAndClassifiesDottedShxNameWithoutExtension()
        {
            _folder.Write("my.1.shx", ShxFiles.Unifont());
            var fonts = new CadFonts(new[] { _folder.FullPath }, CadFonts.BuiltInName, null, f => false);

            Assert.NotNull(fonts.Locate("my.1", null));
            CadFontFace face = fonts.Resolve("my.1", null, null, null, out string report);
            Assert.Null(report);
            Assert.NotNull(face.Shx);
            Assert.Equal("my.1.shx", face.Name);

            _folder.Write("target.shx", ShxFiles.Unifont());
            var withSub = new CadFonts(
                new[] { _folder.FullPath },
                CadFonts.BuiltInName,
                new[] { new KeyValuePair<string, string>("other.1.shx", "target.shx") },
                f => false
            );
            CadFontFace subFace = withSub.Resolve("other.1", null, null, null, out string subReport);
            Assert.Null(subReport);
            Assert.NotNull(subFace.Shx);
            Assert.Equal("target.shx", subFace.Name);

            var db = new DxfDatabase("AC1032");
            db.TextStyleTable["Standard"].FileName = "missing.1";
            CadDocument doc = CadDocument.From(db);
            doc.Fonts = new CadFonts(new[] { _folder.FullPath }, CadFonts.BuiltInName, null, f => false);
            Assert.Contains(doc.FindMissingFonts(), m => m.Name == "missing.1");
            Assert.Empty(doc.FindMissingTrueTypeFonts());
        }

        [Fact]
        public void Row12_HugeObliqueAngleIsClampedAndDoesNotProduceInfinityOrNaN()
        {
            CadMTextLayout layout = LayoutOf(@"\Q1e308;A", 2.5);
            Assert.Single(layout.Pieces);
            Assert.False(double.IsNaN(layout.Pieces[0].Slant) || double.IsInfinity(layout.Pieces[0].Slant));
            Assert.All(layout.Box, v => Assert.False(double.IsNaN(v) || double.IsInfinity(v)));
            Assert.All(layout.Ink, v => Assert.False(double.IsNaN(v) || double.IsInfinity(v)));
            Assert.Equal(85.0 * Math.PI / 180.0, layout.Pieces[0].Slant, 6);

            CadMTextLayout neg = LayoutOf(@"\Q-100;A", 2.5);
            Assert.Equal(-85.0 * Math.PI / 180.0, neg.Pieces[0].Slant, 6);
        }

        [Fact]
        public void Row13_OverflowingParagraphIndentOrSpacingDoesNotProduceInfinityOrNaN()
        {
            CadMTextParagraphFormat fmt = CadMTextParagraphFormat.Read(null, @"\pxi-1e308,l1e308;", 2.5);
            Assert.False(double.IsNaN(fmt.FirstLineIndent) || double.IsInfinity(fmt.FirstLineIndent));
            Assert.False(double.IsNaN(fmt.HangingIndent) || double.IsInfinity(fmt.HangingIndent));
            string written = fmt.WriteAfter(null, 2.5);
            Assert.DoesNotContain("NaN", written);
            Assert.DoesNotContain("Infinity", written);

            CadMTextLayout layout = LayoutOf(@"\pxi-1e308,l1e308;A", 2.5);
            Assert.All(layout.Box, v => Assert.False(double.IsNaN(v) || double.IsInfinity(v)));
            Assert.All(layout.Ink, v => Assert.False(double.IsNaN(v) || double.IsInfinity(v)));
        }

        // ---- MEDIUM Text rows (#21, #22, #24, #25, #26, #27, #28) ----

        [Fact]
        public void Row21_RemoveParagraphBreakAtZeroHeightDoesNotThrow()
        {
            var ed = new CadMTextEditor("A\\PB\\PC", 0.0);
            ed.MoveTo(2);
            ed.Backspace();
            Assert.Equal("AB\\PC", ed.Contents);
        }

        [Fact]
        public void Row22_NestedFieldImmediatelyFollowedByLessThanParsesAsField()
        {
            CadMTextContent content = CadMTextContent.Parse(@"%<\AcExpr %<\_FldIdx 0>%<10>%", 2.5);
            CadMTextRun run = Assert.Single(content.Paragraphs[0].Runs);
            Assert.True(run.IsField);
            Assert.Equal(@"%<\AcExpr %<\_FldIdx 0>%<10>%", run.Code);
        }

        [Fact]
        public void Row24_EditorAndRtfNeverEmitEmptyFontNameWithBoldOrItalic()
        {
            // (1) RTF bold inserted into an SHX style
            var shxEd = new CadMTextEditor(string.Empty, 2.5, "romans", styleIsShx: true);
            shxEd.InsertContent(CadMTextImport.FromRtf(@"{\rtf1{\fonttbl{\f0 Arial;}}\b Bold}", 2.5));
            Assert.DoesNotContain(@"\f|", shxEd.Contents);

            // (1b) RTF bold with no fonttbl inserted into an SHX style
            var shxEd2 = new CadMTextEditor(string.Empty, 2.5, "romans", styleIsShx: true);
            shxEd2.InsertContent(CadMTextImport.FromRtf(@"{\rtf1\b Bold}", 2.5));
            Assert.DoesNotContain(@"\f|", shxEd2.Contents);
            Assert.Equal("Bold", shxEd2.Contents);

            // (2) SetFont(null, false) on bold run in a TrueType style
            var ttEd = new CadMTextEditor(@"{\fTimes New Roman|b1|i0|c0|p18;AB}", 2.5, "Arial", false);
            ttEd.SelectAll();
            ttEd.SetFont(null, false);
            Assert.DoesNotContain(@"\f|", ttEd.Contents);
            Assert.Contains(@"\fArial|b1", ttEd.Contents);

            // (3) SetBold(true) when StyleFont is null and StyleIsShx is false
            var noFontEd = new CadMTextEditor("AB", 2.5, null, false);
            noFontEd.SelectAll();
            noFontEd.SetBold(true);
            Assert.DoesNotContain(@"\f|", noFontEd.Contents);
            Assert.Equal("AB", noFontEd.Contents);
        }

        [Fact]
        public void Row25_MTextMaskApplyToClearsFillColorWhenByLayerNull()
        {
            var mtext = new DxfMText
            {
                BackgroundFill = true,
                UseBackgroundColor = false,
                BackgroundScaleFactor = 1.5,
                BackgroundFillColor = DxfColor.FromRgb(255, 0, 0),
            };
            new CadMTextMask(true, 1.5, false, null).ApplyTo(mtext);
            Assert.Equal(DxfColor.ByLayer, mtext.BackgroundFillColor);
        }

        [Fact]
        public void Row26_RtfFontTableDecodesHexEscapesWithTableFontCharset()
        {
            CadMTextContent content = CadMTextImport.FromRtf(
                @"{\rtf1\ansi\ansicpg1252\deff0{\fonttbl{\f0\fcharset0 Arial;}{\f1\fcharset128 \'82\'6c\'82\'72;}}\f1 Hello}",
                2.5
            );
            Assert.Equal("\uFF2D\uFF33", content.Paragraphs[0].Runs[0].Look.Font);
        }

        [Fact]
        public void Row27_WrappedMultiWordFieldPlacesCaretAfterFieldOnLastLineAndClicksOnSecondLine()
        {
            var db = new DxfDatabase("AC1032");
            db.TextStyleTable["Standard"].FileName = "opencad2d.shx";
            var mtext = new DxfMText
            {
                Contents = "AAA\\P%<\\AcVar Title>%",
                TextHeight = 10.0,
                Width = 55.0,
                Location = new GeoPoint3(0, 0, 0),
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument doc = CadDocument.From(db);
            doc.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            var editor = new CadMTextEditor(
                "AAA\\P%<\\AcVar Title>%",
                10.0,
                CadMTextFrame.Of(55.0),
                1.0,
                null,
                false,
                'l',
                new[] { "Hello World" }
            );
            var edit = new CadInPlaceEdit(
                CadInPlaceKind.MText,
                mtext.Handle,
                mtext.Contents,
                new GeoPoint2(0, 0),
                mtext.TextHeight,
                0.0,
                mtext.Width,
                mtext.TextStyleName,
                (int)mtext.Attachment
            );
            var layout = new CadMTextEditorLayout(doc, edit);
            layout.Update(editor, mtext.Width, (int)mtext.Attachment, mtext.LineSpacingFactor, 0, 0);

            Assert.Equal(3, layout.LineCount);
            Assert.Equal(1, layout.LineOfPlace(4));
            Assert.Equal(2, layout.LineOfPlace(5));
            Assert.True(layout.XOf(5) > 0.0);
            Assert.Equal(4, layout.PlaceOnLine(2, 0.0));
            Assert.Equal(5, layout.PlaceOnLine(2, 100.0));
        }

        [Fact]
        public void Row28_ConvertFieldToTextTurnsNewlinesIntoParagraphBreaksAndDropsControlChars()
        {
            var ed = new CadMTextEditor(string.Empty, 2.5);
            ed.InsertField("Line1\r\nLine2\u0007", @"%<\AcVar Comments>%");
            ed.ConvertFieldToText(0);
            Assert.Equal(2, ed.ParagraphCount);
            Assert.Equal("Line1\\PLine2", ed.Contents);
        }

        // ---- MEDIUM Fonts rows (#55, #56, #58, #59, #60) ----

        [Fact]
        public void Row55_CadFontsPrefersShxFileOverTrueTypeProxyForReplacementAndSubstitutions()
        {
            _folder.Write("simplex.shx", ShxFiles.Unifont());
            var fonts = new CadFonts(new[] { _folder.FullPath }, "simplex", null, f =>
                string.Equals(f, "Simplex", StringComparison.OrdinalIgnoreCase)
            );

            CadFontFace face = fonts.Resolve("missing.shx", null, null, null, out _);
            Assert.NotNull(face.Shx);
            Assert.Equal("simplex.shx", face.Name);

            var subFonts = new CadFonts(
                new[] { _folder.FullPath },
                null,
                new[] { new KeyValuePair<string, string>("missing.shx", "simplex") },
                f => string.Equals(f, "Simplex", StringComparison.OrdinalIgnoreCase)
            );
            CadFontFace subFace = subFonts.Resolve("missing.shx", null, null, null, out _);
            Assert.NotNull(subFace.Shx);
            Assert.Equal("simplex.shx", subFace.Name);
        }

        [Fact]
        public void Row56_CadFontFilesPicksUprightRegularOverItalicOrBoldForWeightedAndLocalizedFaces()
        {
            // (1) Weighted family name in ID 1 ("Roboto Light") with ID 2 "Regular" and ID 17 "Light".
            _folder.Write(
                "RobotoLight-Italic.ttf",
                MinimalTtf(
                    macStyle: 2,
                    (0x0409, 1, "Roboto Light"),
                    (0x0409, 2, "Italic"),
                    (0x0409, 16, "Roboto"),
                    (0x0409, 17, "Light Italic")
                )
            );
            _folder.Write(
                "RobotoLight-Regular.ttf",
                MinimalTtf(
                    macStyle: 0,
                    (0x0409, 1, "Roboto Light"),
                    (0x0409, 2, "Regular"),
                    (0x0409, 16, "Roboto"),
                    (0x0409, 17, "Light")
                )
            );

            string weighted = CadFontFiles.Find(new[] { _folder.FullPath }, "Roboto Light", false, false);
            Assert.Equal("RobotoLight-Regular.ttf", System.IO.Path.GetFileName(weighted));

            // (2) Localized subfamily only (German "Standard", macStyle 0) vs "Fett" (Bold, macStyle 1).
            _folder.Write("LocalFont-Fett.ttf", MinimalTtf(macStyle: 1, (0x0407, 1, "LocalFont"), (0x0407, 2, "Fett")));
            _folder.Write(
                "LocalFont-Standard.ttf",
                MinimalTtf(macStyle: 0, (0x0407, 1, "LocalFont"), (0x0407, 2, "Standard"))
            );

            string localized = CadFontFiles.Find(new[] { _folder.FullPath }, "LocalFont", false, false);
            Assert.Equal("LocalFont-Standard.ttf", System.IO.Path.GetFileName(localized));
        }

        [Fact]
        public void Row58_ShxFontOverflowingScaleInArcDoesNotLeakNaNOrInfinityIntoReach()
        {
            // Unifont glyph with 128x scale multiply (4, 255) -> pen.Scale near 1.5e308, then octant arc (10, 10, 0x02).
            var codes = new List<byte>();
            // A small valid stroke first so the glyph is inked.
            codes.Add(0x10);
            for (int i = 0; i < 128; i++)
            {
                codes.Add(4);
                codes.Add(255);
            }

            codes.Add(10);
            codes.Add(10);
            codes.Add(0x02);
            codes.Add(0);

            byte[] shx = BuildSingleGlyphUnifont(65, codes.ToArray());
            ShxFont font = ShxFont.Read(shx);
            Assert.NotNull(font);
            ShxGlyph glyph = font.GlyphOf(65);
            Assert.NotNull(glyph);
            Assert.False(double.IsNaN(glyph.Advance) || double.IsInfinity(glyph.Advance));
            Assert.All(glyph.Reach, v => Assert.False(double.IsNaN(v) || double.IsInfinity(v)));
        }

        [Fact]
        public void Row59_CadTextOutlinesHandlesTabAndNewline()
        {
            var style = new DisplayStyle(0, 0.0, null);
            var plain = new DisplayText2("AB", 0, 0, 10, 0, 1, 0, 0, style, "1", "0", "Arial", 0, false);
            var tabbed = new DisplayText2("A\tB", 0, 0, 10, 0, 1, 0, 0, style, "2", "0", "Arial", 0, false);
            var multiline = new DisplayText2("AB\nCD", 0, 0, 10, 0, 1, 0, 0, style, "3", "0", "Arial", 0, false);

            List<double[]> plainContours = CadTextOutlines.Contours(plain);
            List<double[]> tabContours = CadTextOutlines.Contours(tabbed);
            List<double[]> multiContours = CadTextOutlines.Contours(multiline);

            Assert.NotNull(plainContours);
            Assert.NotNull(tabContours);
            Assert.NotNull(multiContours);

            double maxXPlain = plainContours
                .SelectMany(c => Enumerable.Range(0, c.Length / 2).Select(i => c[i * 2]))
                .Max();
            double maxXTab = tabContours.SelectMany(c => Enumerable.Range(0, c.Length / 2).Select(i => c[i * 2])).Max();
            Assert.True(maxXTab > maxXPlain + 1.0, $"Expected tab to advance B past {maxXPlain}, got {maxXTab}.");

            double minYMulti = multiContours
                .SelectMany(c => Enumerable.Range(0, c.Length / 2).Select(i => c[i * 2 + 1]))
                .Min();
            Assert.True(minYMulti < -10.0, $"Expected second line below -10, got minY {minYMulti}.");
        }

        [Fact]
        public void Row60_ShxTextRightAlignedWidthIncludesNegativeBoxLeft()
        {
            var face = new CadFontFace(CadFonts.BuiltInName, CadFonts.BuiltIn, null, null);
            ShxText.Strokes(
                face,
                "A",
                0.0,
                0.0,
                10.0,
                0.0,
                1.0,
                2,
                0,
                0.0,
                false,
                3.0,
                out double width,
                new byte[] { 1 }
            );

            // Underline shifts left by 0.15 * 10 = 1.5; strokes run from -8.5 to 0, total width = 8.5.
            Assert.Equal(8.5, width, 4);
        }

        // ---- LOW rows (#61, #62, #71, #72, #73) ----

        [Fact]
        public void Row61_MTextFrameWithColumnsRejectsOverflowingTotalWidth()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                CadMTextFrame.Of(10.0).WithColumns(DxfColumnType.StaticColumns, 1e308, 0.0, 2, false)
            );
        }

        [Fact]
        public void Row62_RtfImportKeepsConsecutiveSurrogateUnicodeEscapesInSingleRun()
        {
            CadMTextContent content = CadMTextImport.FromRtf(@"{\rtf1 \u-10179?\u-8688?}", 2.5);
            CadMTextRun run = Assert.Single(content.Paragraphs[0].Runs);
            Assert.Equal("\uD83D\uDE10", run.Text);
        }

        [Fact]
        public void Row71_CadTextInkFallbackMeasureTranslatesTabToSpace()
        {
            string seen = null;
            Func<string, bool, bool, string, double> previous = CadTrueTypeFonts.MeasureWidth;

            try
            {
                CadTrueTypeFonts.MeasureWidth = (name, bold, italic, s) =>
                {
                    seen = s;
                    return 0.5;
                };
                CadTextInk ink = CadTextInk.Of(
                    new CadFontFace("NoSuchTrueTypeFontForAudit19", null, null, null),
                    false,
                    false
                );
                int i = 0;
                ink.Next("\t", ref i);
            }
            finally
            {
                CadTrueTypeFonts.MeasureWidth = previous;
            }

            Assert.Equal(" ", seen);
        }

        [Fact]
        public void Row72_CadTextOutlinesRejectsNonFiniteHeightAndSanitizesNonFiniteOblique()
        {
            var style = new DisplayStyle(0, 0.0, null);
            var infHeight = new DisplayText2(
                "A",
                0,
                0,
                double.PositiveInfinity,
                0,
                1,
                0,
                0,
                style,
                "1",
                "0",
                "Arial",
                0,
                false
            );
            Assert.Null(CadTextOutlines.Contours(infHeight));

            var nanOblique = new DisplayText2("A", 0, 0, 10, 0, 1, 0, 0, style, "2", "0", "Arial", double.NaN, false);
            List<double[]> contours = CadTextOutlines.Contours(nanOblique);
            Assert.NotNull(contours);
            Assert.NotEmpty(contours);
            Assert.All(contours, c => Assert.All(c, v => Assert.False(double.IsNaN(v) || double.IsInfinity(v))));
        }

        [Fact]
        public void Row73_CadFontsIsSetAsComparesRootsAndFamilyExists()
        {
            var a = new CadFonts(new[] { _folder.FullPath }, CadFonts.BuiltInName, null, null);
            var b = new CadFonts(new[] { _folder.FullPath }, CadFonts.BuiltInName, null, f => f == "Arial");
            Assert.False(a.IsSetAs(b));

            CadFonts c = a.WithRoots(new CadSupportFolders(_folder.FullPath));
            Assert.False(a.IsSetAs(c));
        }

        private static byte[] BuildSingleGlyphUnifont(ushort code, byte[] defBytes)
        {
            var data = new List<byte>();
            data.AddRange(System.Text.Encoding.ASCII.GetBytes("AutoCAD-86 unifont 1.0\r\n"));
            data.Add(0x1A);
            // 1 glyph + header (glyph 0)
            data.Add(2);
            data.Add(0);
            // Entry 0: code=0, len=headerLen
            byte[] hdr = System.Text.Encoding.ASCII.GetBytes("test\0");
            byte[] headerDef = hdr.Concat(new byte[] { 10, 2, 0, 0, 0, 0 }).ToArray();
            data.Add(0);
            data.Add(0);
            data.Add((byte)(headerDef.Length & 0xFF));
            data.Add((byte)(headerDef.Length >> 8));
            data.AddRange(headerDef);
            // Entry 1: code, len (name "n\0" + defBytes)
            byte[] record = new byte[] { (byte)'n', 0 }
                .Concat(defBytes)
                .ToArray();
            data.Add((byte)(code & 0xFF));
            data.Add((byte)(code >> 8));
            data.Add((byte)(record.Length & 0xFF));
            data.Add((byte)(record.Length >> 8));
            data.AddRange(record);
            return data.ToArray();
        }

        private static byte[] MinimalTtf(ushort macStyle, params (ushort Lang, ushort Id, string Text)[] records)
        {
            var strings = new List<byte>();
            var entries = new List<byte>();

            foreach ((ushort lang, ushort id, string text) in records)
            {
                byte[] encoded = System.Text.Encoding.BigEndianUnicode.GetBytes(text);
                int offset = strings.Count;
                strings.AddRange(encoded);
                entries.Add(0);
                entries.Add(3); // platformID = 3 (Windows)
                entries.Add(0);
                entries.Add(1); // encodingID = 1 (Unicode BMP)
                entries.Add((byte)(lang >> 8));
                entries.Add((byte)(lang & 0xFF));
                entries.Add((byte)(id >> 8));
                entries.Add((byte)(id & 0xFF));
                entries.Add((byte)(encoded.Length >> 8));
                entries.Add((byte)(encoded.Length & 0xFF));
                entries.Add((byte)(offset >> 8));
                entries.Add((byte)(offset & 0xFF));
            }

            int stringOffset = 6 + entries.Count;
            var nameTable = new List<byte>
            {
                0,
                0,
                (byte)(records.Length >> 8),
                (byte)(records.Length & 0xFF),
                (byte)(stringOffset >> 8),
                (byte)(stringOffset & 0xFF),
            };
            nameTable.AddRange(entries);
            nameTable.AddRange(strings);

            var headTable = new byte[54];
            headTable[44] = (byte)(macStyle >> 8);
            headTable[45] = (byte)(macStyle & 0xFF);

            int headOffset = 44;
            int nameOffset = headOffset + headTable.Length;
            var sfnt = new List<byte>
            {
                0,
                1,
                0,
                0, // version
                0,
                2, // numTables = 2
                0,
                32,
                0,
                1,
                0,
                0,
            };

            void AddDir(string tag, int offset, int len)
            {
                sfnt.AddRange(System.Text.Encoding.ASCII.GetBytes(tag));
                sfnt.AddRange(new byte[4]);
                sfnt.Add((byte)(offset >> 24));
                sfnt.Add((byte)(offset >> 16));
                sfnt.Add((byte)(offset >> 8));
                sfnt.Add((byte)(offset & 0xFF));
                sfnt.Add((byte)(len >> 24));
                sfnt.Add((byte)(len >> 16));
                sfnt.Add((byte)(len >> 8));
                sfnt.Add((byte)(len & 0xFF));
            }

            AddDir("head", headOffset, headTable.Length);
            AddDir("name", nameOffset, nameTable.Count);
            sfnt.AddRange(headTable);
            sfnt.AddRange(nameTable);
            return sfnt.ToArray();
        }
    }
}
