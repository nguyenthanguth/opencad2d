using System;
using System.IO;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>A font file in the folder of the drawing is found by the window too: the STYLE dialog and the text editor.</summary>
    public sealed class FontInDrawingFolderViewTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "fontview-" + Guid.NewGuid().ToString("N"));

        public FontInDrawingFolderViewTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        // As the canvas draws it (FontInDrawingFolderTests): by the family's name in the file beside the drawing, by the name
        // of a file Windows has not installed not in it.
        [Theory]
        [InlineData("GH Folder Eight", true)]
        [InlineData("GHFolder8.ttf", false)]
        public void AStyleOfAFontInTheDrawingsFolder_IsShownAsTheCanvasDrawsIt_AndTheEditorSetsWordsAsTheCanvas(
            string name,
            bool inFile
        )
        {
            string font = Path.Combine(_folder, "GHFolder8.ttf");
            File.WriteAllBytes(font, TrueTypeFile.Font(TrueTypeFile.Letters(), "GH Folder Eight"));
            var database = new DxfDatabase("AC1027");
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "F", FileName = name });
            database.Textstyle = "F";
            string path = Path.Combine(_folder, "words.dxf");
            database.Save(path);
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.Open(path), path);

            FontItemViewModel shown = new TextStyleViewModel(model.Document).SelectedFont;
            Assert.Equal(name, shown.Name);
            Assert.True(shown.IsTrueType);
            Assert.Equal(inFile ? string.Empty : "(not installed)", shown.Hint);
            Assert.Equal(inFile ? font : "GHFolder8", model.TrueTypeFamilyOf("F"), StringComparer.OrdinalIgnoreCase);
        }
    }
}
