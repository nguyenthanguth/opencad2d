using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.UnitTest.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit2 font-measuring findings (rows 45, 46, 56, 80, 90, 93): -STYLE dotted/invalid font
    /// names, TrueType family/path resolution for Bold/Italic files and .ttc faces after index 0, dimension word
    /// measurement for Bold/Italic styles, big-font ASCII lead bytes in CadTextInk, and font file cache recovery/staleness.
    /// </summary>
    public sealed partial class FontMeasuringAuditTests : IDisposable
    {
        private readonly FontFolder _folder = new FontFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void DashStyle_LocatedFontNameWithDot_StaysShxInsteadOfTrueType()
        {
            _folder.Write("my.1.shx", ShxFiles.Unifont());
            CadDocument document = Blank();
            document.Fonts = new CadFonts(new[] { _folder.FullPath }, string.Empty, null);
            CadCommandSession session = Session(document);

            Run(session, "-STYLE", "OC_DOT", "my.1", "0", "1", "0", "N", "N", "N");

            DxfTextStyleTableRecord style = document.Database.TextStyleTable["OC_DOT"];
            Assert.Equal("my.1.shx", style.FileName);
            Assert.Equal(string.Empty, style.Font.TypeFace);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void DashStyle_FontNameWithInvalidPathChars_RefusesCleanlyWithoutThrowing()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "-STYLE", "OC_BAD", "bad|name");

            Assert.False(document.Database.TextStyleTable.Has("OC_BAD"));
            Assert.False(session.IsRunning);
            Assert.Contains("Font not available.", session.History);
        }

        [Fact]
        public void CadTrueTypeFonts_FamilyOfAndPathOf_InvalidPathCharsReturnNull()
        {
            Assert.Null(CadTrueTypeFonts.FamilyOf("bad|name"));
            Assert.Null(CadTrueTypeFonts.FamilyOf("bad<font>.ttf"));
            Assert.Null(CadTrueTypeFonts.PathOf("bad|name", false, false));
            Assert.Null(CadTrueTypeFonts.PathOf("bad|name.ttf", true, false));
        }

        [Fact]
        public void CadTrueTypeFonts_FamilyOfAndPathOf_ResolveBoldAndItalicFilesToTheirFamily()
        {
            string fontsFolder = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);

            if (
                !File.Exists(Path.Combine(fontsFolder, "arialbd.ttf"))
                || !File.Exists(Path.Combine(fontsFolder, "ariali.ttf"))
                || !File.Exists(Path.Combine(fontsFolder, "arialbi.ttf"))
            )
            {
                return;
            }

            Assert.Equal("Arial", CadTrueTypeFonts.FamilyOf("arialbd.ttf"));
            Assert.Equal("Arial", CadTrueTypeFonts.FamilyOf("ariali.ttf"));
            Assert.Equal("Arial", CadTrueTypeFonts.FamilyOf("arialbi.ttf"));

            string boldItalic = CadTrueTypeFonts.PathOf("arialbd.ttf", true, true);
            Assert.NotNull(boldItalic);
            Assert.Equal("arialbi.ttf", Path.GetFileName(boldItalic), ignoreCase: true);

            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-STYLE", "OC_ARIALBD", "arialbd.ttf", "0", "1", "0", "N", "N");
            Run(session, "-STYLE", "OC_ARIALI", "ariali.ttf", "0", "1", "0", "N", "N");
            Run(session, "-STYLE", "OC_ARIALBI", "arialbi.ttf", "0", "1", "0", "N", "N");

            DxfTextStyleTableRecord styleBold = document.Database.TextStyleTable["OC_ARIALBD"];
            Assert.Equal("arialbd.ttf", styleBold.FileName);
            Assert.Equal("Arial", styleBold.Font.TypeFace);
            Assert.True(styleBold.Font.Bold);
            Assert.False(styleBold.Font.Italic);

            DxfTextStyleTableRecord styleItalic = document.Database.TextStyleTable["OC_ARIALI"];
            Assert.Equal("ariali.ttf", styleItalic.FileName);
            Assert.Equal("Arial", styleItalic.Font.TypeFace);
            Assert.False(styleItalic.Font.Bold);
            Assert.True(styleItalic.Font.Italic);

            DxfTextStyleTableRecord styleBoldItalic = document.Database.TextStyleTable["OC_ARIALBI"];
            Assert.Equal("arialbi.ttf", styleBoldItalic.FileName);
            Assert.Equal("Arial", styleBoldItalic.Font.TypeFace);
            Assert.True(styleBoldItalic.Font.Bold);
            Assert.True(styleBoldItalic.Font.Italic);

            // AutoCAD 2021 (-STYLE) writes 1071 = 33554466 (0x02000022) for arialbd.ttf and 50331682 (0x03000022) for arialbi.ttf.
            string dxf = document.Database.ToText();
            Assert.Contains("1001\nACAD\n1000\nArial\n1071\n33554466\n", dxf, StringComparison.Ordinal);
            Assert.Contains("1001\nACAD\n1000\nArial\n1071\n16777250\n", dxf, StringComparison.Ordinal);
            Assert.Contains("1001\nACAD\n1000\nArial\n1071\n50331682\n", dxf, StringComparison.Ordinal);
            AssertReopens(document);
        }

        [Fact]
        public void CadTrueTypeFonts_ListsAndFindsFacesAfterTheFirstInATtcCollection()
        {
            string fontsFolder = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);

            if (File.Exists(Path.Combine(fontsFolder, "msgothic.ttc")))
            {
                Assert.Contains("MS PGothic", CadTrueTypeFonts.Families, StringComparer.OrdinalIgnoreCase);
                Assert.Equal("MS PGothic.ttf", CadTrueTypeFonts.FileOf("MS PGothic"), ignoreCase: true);
                Assert.Null(CadTrueTypeFonts.PathOf("MS PGothic", false, false));
                Assert.True(CadTextInk.Of(new CadFontFace("MS PGothic", null, null, null), false, false).IsRead);

                // Face 0 of the same collection still resolves to msgothic.ttc.
                string face0Path = CadTrueTypeFonts.PathOf("MS Gothic", false, false);
                Assert.NotNull(face0Path);
                Assert.Equal("msgothic.ttc", Path.GetFileName(face0Path), ignoreCase: true);

                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                Run(session, "-STYLE", "OC_MSPG", "MS PGothic", "0", "1", "0", "N", "N");
                DxfTextStyleTableRecord style = document.Database.TextStyleTable["OC_MSPG"];
                Assert.Equal("MS PGothic.ttf", style.FileName);
                Assert.Equal("MS PGothic", style.Font.TypeFace);
                AssertReopens(document);
            }

            if (File.Exists(Path.Combine(fontsFolder, "simsun.ttc")))
            {
                Assert.Contains("NSimSun", CadTrueTypeFonts.Families, StringComparer.OrdinalIgnoreCase);
                Assert.Equal("NSimSun.ttf", CadTrueTypeFonts.FileOf("NSimSun"), ignoreCase: true);
                Assert.Null(CadTrueTypeFonts.PathOf("NSimSun", false, false));
            }

            if (File.Exists(Path.Combine(fontsFolder, "cambria.ttc")))
            {
                Assert.Contains("Cambria Math", CadTrueTypeFonts.Families, StringComparer.OrdinalIgnoreCase);
                Assert.Equal("Cambria Math.ttf", CadTrueTypeFonts.FileOf("Cambria Math"), ignoreCase: true);
                Assert.Null(CadTrueTypeFonts.PathOf("Cambria Math", false, false));

                // WMF import takes the metrics of the face named, the second of cambria.ttc (ascent 1247 for em 400), as
                // AutoCAD 2021 does: measured through its console, WMFIN of "Hi" in a font 400 units high makes a text
                // 9.1948 high in Arial, 9.6520 in Cambria, 31.6738 in Cambria Math (3.4447 times Arial) and 8.7376 in
                // MS PGothic. Here Arial's is 0.362 and Cambria Math's 1.247.
                CadDocument document = Blank();
                document.Database.Insunits = DxfUnits.Millimeters;
                string wmfPath = new WmfBytes()
                    .WindowExt(4000, 4000)
                    .Font(-400, 400, false, 0, "Cambria Math")
                    .Select(0)
                    .TextOut(500, 1000, "Hi")
                    .Save(_folder.FullPath, "cambria-math.wmf");
                CadCommandSession session = Session(document);
                Run(session, "FILEDIA", "0");
                Run(session, "WMFIN", wmfPath, P(0, 0), Enter, Enter, Enter);
                Assert.False(session.IsRunning);

                DxfDBText text = document.Database.BlockTable["WMF0"].OfType<DxfDBText>().Single();
                DxfTextStyleTableRecord wmfStyle = document.Database.TextStyleTable[text.TextStyleName];
                Assert.Equal("Cambria Math.ttf", wmfStyle.FileName);
                Assert.Equal(1.247, text.Height, 6);
                Assert.Equal(-1.25 - (1247.0 * 0.00125), text.Position.Y, 6);
            }
        }

        [Fact]
        public void CadTextInk_DegenerateFontWithZeroHeightA_IsRejectedWithoutNaN()
        {
            var letters = new List<TrueTypeFile.Letter>
            {
                new TrueTypeFile.Letter(0, 500, 50, 0, 450, 700),
                new TrueTypeFile.Letter(' ', 250),
                new TrueTypeFile.Letter('A', 600, 0, 0, 600, 0),
                new TrueTypeFile.Letter('V', 600, 0, 0, 600, 700),
                new TrueTypeFile.Letter('H', 700, 50, 0, 650, 720),
            };
            byte[] bytes = TrueTypeFile.Font(letters, "GH ZeroA");
            string path = _folder.Write("zero-a.ttf", bytes);
            var face = new CadFontFace(path, null, null, null);
            CadTextInk ink = CadTextInk.Of(face, false, false);

            Assert.False(ink.IsRead);

            int i = 0;
            CadTextInk.Letter letter = ink.Next("A", ref i);
            Assert.False(double.IsNaN(letter.Advance) || double.IsInfinity(letter.Advance));
            Assert.False(double.IsNaN(ink.DrawFactor) || double.IsInfinity(ink.DrawFactor));
        }

        [Fact]
        public void CadDimensionWords_DistinguishesRegularBoldAndItalicOfTheSameFamily()
        {
            string fontsFolder = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);

            if (
                !File.Exists(Path.Combine(fontsFolder, "arial.ttf"))
                || !File.Exists(Path.Combine(fontsFolder, "arialbd.ttf"))
                || !File.Exists(Path.Combine(fontsFolder, "ariali.ttf"))
            )
            {
                return;
            }

            CadDocument document = Blank();
            DxfTextStyleTableRecord regular = new DxfTextStyleTableRecord
            {
                Name = "OC_REG",
                FileName = "arial.ttf",
                Font = new DxfFontDescriptor("Arial", false, false, 0, 34),
            };
            DxfTextStyleTableRecord bold = new DxfTextStyleTableRecord
            {
                Name = "OC_BOLD",
                FileName = "arial.ttf",
                Font = new DxfFontDescriptor("Arial", true, false, 0, 34),
            };
            DxfTextStyleTableRecord italic = new DxfTextStyleTableRecord
            {
                Name = "OC_ITAL",
                FileName = "arial.ttf",
                Font = new DxfFontDescriptor("Arial", false, true, 0, 34),
            };
            document.Database.TextStyleTable.Add(regular);
            document.Database.TextStyleTable.Add(bold);
            document.Database.TextStyleTable.Add(italic);

            // AutoCAD 2021 measured for "100.0000" at height 2.5: Regular 14.0194, Bold 14.1183, Italic 14.0825.
            Assert.True(CadDimensionWords.TryMeasure(regular, "100.0000", 2.5, out double regWidth, out _));
            Assert.True(CadDimensionWords.TryMeasure(bold, "100.0000", 2.5, out double boldWidth, out _));
            Assert.True(CadDimensionWords.TryMeasure(italic, "100.0000", 2.5, out double italWidth, out _));
            Assert.True(CadDimensionWords.TryMeasure(regular, "100.0000", 2.5, out double regAgain, out _));

            Assert.Equal(regWidth, regAgain, 9);
            Assert.Equal(14.0194, regWidth, 4);
            Assert.Equal(14.1183, boldWidth, 4);
            Assert.Equal(14.0825, italWidth, 4);
        }

        [Fact]
        public void CadFontMetrics_Of_ReadsFacesAfterTheFirstInATtcCollection()
        {
            var firstLetters = TrueTypeFile.Letters();
            firstLetters[2] = new TrueTypeFile.Letter('A', 400, 0, 0, 400, 700);
            var secondLetters = TrueTypeFile.Letters();
            secondLetters[2] = new TrueTypeFile.Letter('A', 900, 0, 0, 900, 700);

            string path = _folder.Write(
                "pair.ttc",
                TwoFaceCollection(
                    TrueTypeFile.Font(firstLetters, "GH First"),
                    TrueTypeFile.Font(secondLetters, "GH Second")
                )
            );

            CadFontMetrics defaultFace = CadFontMetrics.Of(path);
            CadFontMetrics firstFace = CadFontMetrics.Of(path, "GH First");
            CadFontMetrics secondFace = CadFontMetrics.Of(path, "GH Second");

            Assert.NotNull(defaultFace);
            Assert.NotNull(firstFace);
            Assert.NotNull(secondFace);
            Assert.Equal(0.4, defaultFace.Width("A"), 6);
            Assert.Equal(0.4, firstFace.Width("A"), 6);
            Assert.Equal(0.9, secondFace.Width("A"), 6);
        }

        [Fact]
        public void CadTrueTypeFonts_TwoFaceCollection_SecondFaceDoesNotMeasureWithFirstFaceGlyphs()
        {
            var firstLetters = TrueTypeFile.Letters();
            firstLetters[2] = new TrueTypeFile.Letter('A', 400, 0, 0, 400, 700);
            var secondLetters = TrueTypeFile.Letters();
            secondLetters[2] = new TrueTypeFile.Letter('A', 900, 0, 0, 900, 700);

            string ttcPath = _folder.Write(
                "two-face.ttc",
                TwoFaceCollection(
                    TrueTypeFile.Font(firstLetters, "GH First"),
                    TrueTypeFile.Font(secondLetters, "GH Second")
                )
            );

            CadTrueTypeFonts.FontCatalog catalog = CadTrueTypeFonts.ScanFolders(new[] { _folder.FullPath });

            Assert.Equal("two-face.ttc", catalog.Files["GH First"], ignoreCase: true);
            Assert.Equal("GH Second.ttf", catalog.Files["GH Second"], ignoreCase: true);

            string firstPath = catalog.PathOf("GH First", false, false);
            string secondPath = catalog.PathOf("GH Second", false, false);
            Assert.Equal(ttcPath, firstPath);
            Assert.Null(secondPath);

            // GH First opens the collection path directly and reads face 0's advance (400/700);
            // GH Second has no file path (secondPath is null), so callers never open the collection for face 0's glyphs.
            CadTextInk firstInk = CadTextInk.Of(new CadFontFace(firstPath, null, null, null), false, false);
            int i = 0;
            double firstAdvance = firstInk.Next("A", ref i).Advance;
            Assert.True(firstInk.IsRead);
            Assert.Equal(400.0 / 700.0, firstAdvance, 6);
        }

        [Fact]
        public void CadTrueTypeFonts_ScanFolders_ResolvesAllTtcFacesAndMultipleFilesPerFamily()
        {
            string ttcPath = _folder.Write("pair.ttc", TrueTypeFile.Collection(TrueTypeFile.Letters()));
            string extraPath = _folder.Write("gh-extra-long.ttf", TrueTypeFile.Font(TrueTypeFile.Letters(), "GH Test"));

            CadTrueTypeFonts.FontCatalog catalog = CadTrueTypeFonts.ScanFolders(new[] { _folder.FullPath });

            Assert.Equal("GH Other.ttf", catalog.Files["GH Other"], ignoreCase: true);
            Assert.Null(catalog.PathOf("GH Other", false, false));
            Assert.Equal(ttcPath, catalog.PathOf("GH Test", false, false));
            Assert.Equal("GH Test", catalog.FamilyOf("pair.ttc"));
            Assert.Equal("GH Test", catalog.FamilyOf(Path.GetFileName(extraPath)));
        }

        [Fact]
        public void CadTextInk_CodePointAt_DecodesSurrogatePairAndBmp()
        {
            string text = "A\uD83D\uDE00B";
            Assert.Equal('A', CadTextInk.CodePointAt(text, 0, out int unitsA));
            Assert.Equal(1, unitsA);
            Assert.Equal(0x1F600, CadTextInk.CodePointAt(text, 1, out int unitsEmoji));
            Assert.Equal(2, unitsEmoji);
            Assert.Equal('B', CadTextInk.CodePointAt(text, 3, out int unitsB));
            Assert.Equal(1, unitsB);
        }

        [Fact]
        public void CadTextInk_BigFontWithAsciiLeadByte_DoesNotCacheSingleCharOrMisadvance()
        {
            ShxFont primary = ShxFont.Read(ShxFiles.Unifont());
            ShxFont big = ShxFont.Read(BigFontWithTildeLead());
            var face = new CadFontFace("test.shx", primary, big, Encoding.ASCII);
            CadTextInk ink = CadTextInk.Of(face, false, false);

            int i = 0;
            CadTextInk.Letter first = ink.Next("~A~B", ref i);
            Assert.Equal(2, i);

            CadTextInk.Letter second = ink.Next("~A~B", ref i);
            Assert.Equal(4, i);
            Assert.True(
                second.Advance > first.Advance + 0.5,
                $"Expected ~B advance ({second.Advance}) to differ from ~A advance ({first.Advance})."
            );

            double leftA = first.Left;
            double rightA = first.Right;
            ink.Lean("~A~B", 0, 0.25, ref leftA, ref rightA);

            double leftB = second.Left;
            double rightB = second.Right;
            ink.Lean("~A~B", 2, 0.25, ref leftB, ref rightB);

            Assert.True(
                rightB > rightA + 0.5,
                $"Expected leaned ~B right ({rightB}) to exceed leaned ~A right ({rightA})."
            );
        }

        [Fact]
        public void CadFontFiles_Find_RetriesAfterTransientIoException()
        {
            string path = _folder.Write(
                "gh-held-family.ttf",
                TrueTypeFile.Font(TrueTypeFile.Letters(), "GH Held Family")
            );

            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.Null(CadFontFiles.Find(new[] { _folder.FullPath }, "GH Held Family"));
            }

            Assert.Equal(path, CadFontFiles.Find(new[] { _folder.FullPath }, "GH Held Family"));
        }

        [Fact]
        public void CadTextInk_SeesUpdatedTrueTypeFileOnDisk()
        {
            var narrow = TrueTypeFile.Letters();
            narrow[2] = new TrueTypeFile.Letter('A', 400, 0, 0, 400, 700);
            string path = _folder.Write("gh-updated.ttf", TrueTypeFile.Font(narrow, "GH Updated"));

            CadTextInk firstInk = CadTextInk.Of(new CadFontFace(path, null, null, null), false, false);
            int i = 0;
            CadTextInk.Letter firstA = firstInk.Next("A", ref i);
            Assert.Equal(400.0 / 700.0, firstA.Advance, 6);

            var wide = TrueTypeFile.Letters();
            wide[2] = new TrueTypeFile.Letter('A', 900, 0, 0, 900, 700);
            _folder.Write("gh-updated.ttf", TrueTypeFile.Font(wide, "GH Updated"));
            File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddSeconds(5));

            CadTextInk secondInk = CadTextInk.Of(new CadFontFace(path, null, null, null), false, false);
            int j = 0;
            CadTextInk.Letter secondA = secondInk.Next("A", ref j);
            Assert.Equal(900.0 / 700.0, secondA.Advance, 6);
        }

        /// <summary>
        /// A big font (height 8) whose lead byte range contains ASCII '~' (0x7E):
        /// 0x7E41 (~A) draws a vertical stroke at x = 2 and moves the pen 4;
        /// 0x7E42 (~B) draws a horizontal stroke from x = 2 to x = 10 and moves the pen 12.
        /// </summary>
        private static byte[] BigFontWithTildeLead()
        {
            var shapes = new SortedDictionary<int, byte[]>
            {
                [0] = new byte[] { 0, 64, 0, 0 },
                [0x7E41] = new byte[] { 2, 0x20, 1, 0x84, 2, 0x8C, 0x20, 0 },
                [0x7E42] = new byte[] { 2, 0x20, 1, 0x80, 0x84, 2, 0x8C, 0x20, 0 },
            };
            var bytes = new List<byte>(Encoding.ASCII.GetBytes("AutoCAD-86 bigfont 1.0\r\n\x1A"));
            U16(bytes, 8);
            U16(bytes, shapes.Count);
            U16(bytes, 1);
            U16(bytes, 0x7E);
            U16(bytes, 0x7E);
            int place = bytes.Count + (shapes.Count * 8);
            var records = shapes
                .Select(s => new KeyValuePair<int, byte[]>(
                    s.Key,
                    Encoding.ASCII.GetBytes("n\0").Concat(s.Value).ToArray()
                ))
                .ToList();

            foreach (KeyValuePair<int, byte[]> record in records)
            {
                U16(bytes, record.Key);
                U16(bytes, record.Value.Length);
                U16(bytes, place & 0xFFFF);
                U16(bytes, place >> 16);
                place += record.Value.Length;
            }

            foreach (KeyValuePair<int, byte[]> record in records)
            {
                bytes.AddRange(record.Value);
            }

            return bytes.ToArray();
        }

        /// <summary>Builds a 2-face .ttc collection from two standalone single-face .ttf byte arrays by rebasing their table directory offsets.</summary>
        private static byte[] TwoFaceCollection(byte[] face0, byte[] face1)
        {
            int offset0 = 20;
            int offset1 = offset0 + face0.Length;
            byte[] rebased0 = RebaseTableOffsets(face0, offset0);
            byte[] rebased1 = RebaseTableOffsets(face1, offset1);
            var bytes = new List<byte>(offset1 + rebased1.Length);
            bytes.AddRange(Encoding.ASCII.GetBytes("ttcf"));
            Be32(bytes, 0x00010000);
            Be32(bytes, 2);
            Be32(bytes, (uint)offset0);
            Be32(bytes, (uint)offset1);
            bytes.AddRange(rebased0);
            bytes.AddRange(rebased1);
            return bytes.ToArray();
        }

        private static byte[] RebaseTableOffsets(byte[] ttf, int delta)
        {
            byte[] copy = (byte[])ttf.Clone();
            int tables = (copy[4] << 8) | copy[5];

            for (int i = 0; i < tables; i++)
            {
                int at = 12 + (16 * i) + 8;
                uint value =
                    ((uint)copy[at] << 24) | ((uint)copy[at + 1] << 16) | ((uint)copy[at + 2] << 8) | copy[at + 3];
                value += (uint)delta;
                copy[at] = (byte)(value >> 24);
                copy[at + 1] = (byte)(value >> 16);
                copy[at + 2] = (byte)(value >> 8);
                copy[at + 3] = (byte)value;
            }

            return copy;
        }

        private static void Be32(List<byte> bytes, uint value)
        {
            bytes.Add((byte)(value >> 24));
            bytes.Add((byte)(value >> 16));
            bytes.Add((byte)(value >> 8));
            bytes.Add((byte)value);
        }

        private static void U16(List<byte> bytes, int value)
        {
            bytes.Add((byte)(value & 0xFF));
            bytes.Add((byte)((value >> 8) & 0xFF));
        }
    }
}
