using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A font file in the folder of the drawing is found, as AutoCAD 2021 finds it: words of a style of zz7.ttf there are
    /// 516.14 wide in its console where they are 600 without the file.
    /// </summary>
    public sealed class FontInDrawingFolderTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "fonts-" + Guid.NewGuid().ToString("N"));

        public FontInDrawingFolderTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        // A drawing with a TEXT "AAAA" 70 high of a style of the font file named, opened from the folder given.
        private CadDocument Words(string folder, string font)
        {
            Directory.CreateDirectory(folder);
            var database = new DxfDatabase("AC1027");
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "F", FileName = font });
            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "AAAA",
                    Height = 70.0,
                    TextStyleName = "F",
                }
            );
            string path = Path.Combine(folder, "words.dxf");
            database.Save(path);
            CadDocument document = CadDocument.Open(path);
            document.Fonts = new CadFonts(null, "opencad2d", null, family => false);
            return document;
        }

        private static string Box(CadDocument document)
        {
            CadCommandSession session = Session(document);
            session.Feed("(textbox (entget (entlast)))");
            return session.History.Last();
        }

        [Theory]
        // AutoCAD 2021 (accoreconsole, 2026-12-27): a style that names the family of a .ttf in the drawing's folder is drawn in
        // it (516.14 wide, 600 without the file); one that names the file, not installed in Windows, in the replacement font.
        [InlineData("GHFolder7.ttf", false)]
        [InlineData("GH Folder Seven", true)]
        public void AStyleOfAFontInTheDrawingsFolderIsDrawnInItByItsFamilyAndNotByItsFile(string font, bool drawn)
        {
            string with = Path.Combine(_folder, "with");
            Directory.CreateDirectory(with);
            File.WriteAllBytes(
                Path.Combine(with, "GHFolder7.ttf"),
                TrueTypeFile.Font(TrueTypeFile.Letters(), "GH Folder Seven")
            );

            string without = Box(Words(Path.Combine(_folder, "without"), font));
            CadDocument document = Words(with, font);

            Assert.NotNull(document.Fonts.Locate("GHFolder7.ttf", with));
            Assert.Equal(drawn, without != Box(document));
        }
    }
}
