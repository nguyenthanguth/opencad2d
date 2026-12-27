using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A TrueType font kept in a folder of the user's own and not installed in Windows: the text editors write in the file
    /// the canvas draws from, not in a fallback of its file name. The font is Consolas with its family renamed, so that no
    /// font of the machine answers to it.
    /// </summary>
    public sealed class CustomFolderFontTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private static readonly string Consolas = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Fonts),
            "consola.ttf"
        );

        /// <summary>Consolas with "Consolas" of its names turned to "Ghonsola", written into the test's folder as ghonsola.ttf.</summary>
        private string OwnFont()
        {
            byte[] bytes = File.ReadAllBytes(Consolas);
            Rename(bytes, Encoding.BigEndianUnicode, "Consolas", "Ghonsola");
            Rename(bytes, Encoding.ASCII, "Consolas", "Ghonsola");
            string path = Path.Combine(_folder.FullPath, "ghonsola.ttf");
            File.WriteAllBytes(path, bytes);
            return path;
        }

        private static void Rename(byte[] bytes, Encoding encoding, string from, string to)
        {
            byte[] old = encoding.GetBytes(from);
            byte[] replacement = encoding.GetBytes(to);

            for (int at = 0; at + old.Length <= bytes.Length; at++)
            {
                int same = 0;

                while (same < old.Length && bytes[at + same] == old[same])
                {
                    same++;
                }

                if (same == old.Length)
                {
                    Array.Copy(replacement, 0, bytes, at, replacement.Length);
                }
            }
        }

        private static string FileOf(FontFamily family)
        {
            Assert.True(
                new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal).TryGetGlyphTypeface(
                    out GlyphTypeface glyphs
                ),
                "No face for " + family.Source
            );
            return glyphs.FontUri.LocalPath;
        }

        [Fact]
        public void TheMTextEditor_WritesAFontOfAFolderInItsOwnFile()
        {
            string path = OwnFont();

            Assert.Equal(path, FileOf(CadMTextEditBox.FontFamilyOf(path)), ignoreCase: true);

            // A font of Windows, and a name, are taken by the name as before.
            Assert.Equal("Consolas", CadMTextEditBox.FontFamilyOf(Consolas).Source);
            Assert.Equal("Arial", CadMTextEditBox.FontFamilyOf("Arial").Source);
            Assert.Equal("Arial", CadMTextEditBox.FontFamilyOf(null).Source);
        }

        // A style of a TrueType family written with no extension, as old drawings of other programs write it, is drawn in it, and
        // the box writes in it too.
        [Fact]
        public void TheTextBox_OfAStyleWhoseFontIsABareFamilyName_WritesInThatFamily()
        {
            var database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Bare", FileName = "Tahoma" });
            var model = new MainViewModel();
            CadDocument document = CadDocument.From(database, "bare.dxf");
            model.OpenDocument(document);
            document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null, SkiaCanvasRenderer.HasFamily);

            Assert.Equal("Tahoma", model.TrueTypeFamilyOf("Bare"));
        }

        [Fact]
        public void TheTextStyleDialog_ListsABareFamilyNameAsThatFamily_AndKeepsTheNameAsStored()
        {
            var database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Bare", FileName = "Tahoma" });
            CadDocument document = CadDocument.From(database, "bare.dxf");
            document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null, SkiaCanvasRenderer.HasFamily);
            var dialog = new TextStyleViewModel(document);
            dialog.SelectedStyle = dialog.Styles.Single(s => s.Name == "Bare");

            Assert.Equal("Tahoma", dialog.FontName);
            Assert.True(dialog.IsTrueType);
            Assert.False(dialog.IsDirty);

            dialog.WidthFactor = "2";
            Assert.True(dialog.Apply());
            Assert.Equal("Tahoma", document.Database.TextStyleTable["Bare"].FileName);
        }

        // A file named by its file, which Windows has not installed, is drawn from the folder only with no replacement font.
        [Theory]
        [InlineData("ghonsola.ttf", "", "")]
        [InlineData("", "Ghonsola", CadFonts.BuiltInName)]
        public void TheTextBox_OfAStyleWhoseFontIsInAFolder_WritesInThatFile(
            string fileName,
            string typeface,
            string replacement
        )
        {
            string path = OwnFont();
            var database = CadTemplate.CreateMetric();
            var style = new DxfTextStyleTableRecord { Name = "Own", FileName = fileName };

            if (typeface.Length > 0)
            {
                style.FileName = "ghonsola.ttf";
                style.Font = new DxfFontDescriptor(typeface, false, false, 0, 34);
            }

            database.TextStyleTable.Add(style);
            var model = new MainViewModel();
            CadDocument document = CadDocument.From(database, "own.dxf");
            model.OpenDocument(document);
            document.Fonts = new CadFonts(
                new[] { Path.GetDirectoryName(path) },
                replacement,
                null,
                SkiaCanvasRenderer.HasFamily
            );

            string family = model.TrueTypeFamilyOf("Own");

            Assert.Equal(path, FileOf(CadMTextEditBox.FontFamilyOf(family)), ignoreCase: true);
        }

        // FONTALT "." (no replacement): the canvas draws the file beside the drawing, so the dialog has the font.
        [Fact]
        public void TheTextStyleDialog_HasAFileOfAFolder_WhereThereIsNoReplacementFont()
        {
            // Under a name that is not its family's, so that only the file is found.
            string path = Path.Combine(_folder.FullPath, "gh8.ttf");
            File.Copy(OwnFont(), path);
            File.Delete(Path.Combine(_folder.FullPath, "ghonsola.ttf"));
            var database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Own", FileName = "gh8.ttf" });
            CadDocument document = CadDocument.From(database, "own.dxf");
            document.Fonts = new CadFonts(
                new[] { Path.GetDirectoryName(path) },
                string.Empty,
                null,
                SkiaCanvasRenderer.HasFamily
            );
            var dialog = new TextStyleViewModel(document);

            dialog.SelectedStyle = dialog.Styles.Single(s => s.Name == "Own");

            Assert.Equal(string.Empty, dialog.SelectedFont.Hint);
            Assert.False(dialog.IsDirty);
        }

        // A family held by a file beside the drawing: the dialog's preview is drawn from the file, as the canvas draws the
        // drawing's words, not in the replacement font a drawing elsewhere gets.
        [Fact]
        public void ThePreviewOfTheTextStyleDialog_TakesAFontBesideTheDrawing()
        {
            string path = OwnFont();

            byte[] Preview(string drawing)
            {
                var database = CadTemplate.CreateMetric();
                database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Own", FileName = "Ghonsola" });
                CadDocument document = CadDocument.From(database, drawing, true);
                document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null, SkiaCanvasRenderer.HasFamily);
                var dialog = new TextStyleViewModel(document);
                dialog.SelectedStyle = dialog.Styles.Single(s => s.Name == "Own");
                var picture = (System.Windows.Media.Imaging.BitmapSource)dialog.Preview;
                var pixels = new byte[picture.PixelWidth * picture.PixelHeight * 4];
                picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
                return pixels;
            }

            byte[] beside = Preview(Path.Combine(Path.GetDirectoryName(path), "own.dxf"));
            byte[] elsewhere = Preview(Path.Combine(Path.GetDirectoryName(path), "none", "own.dxf"));

            Assert.False(beside.SequenceEqual(elsewhere));
        }
    }
}
