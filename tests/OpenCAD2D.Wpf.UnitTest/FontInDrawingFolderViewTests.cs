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

        [Fact]
        public void AStyleOfAFontInTheDrawingsFolder_IsShownAsThere_AndTheEditorSetsWordsInItsFile()
        {
            string font = Path.Combine(_folder, "GHFolder8.ttf");
            File.WriteAllBytes(font, TrueTypeFile.Font(TrueTypeFile.Letters(), "GH Folder Eight"));
            var database = new DxfDatabase("AC1027");
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "F", FileName = "GHFolder8.ttf" });
            database.Textstyle = "F";
            string path = Path.Combine(_folder, "words.dxf");
            database.Save(path);
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.Open(path), path);

            Assert.True(new TextStyleViewModel(model.Document).SelectedFont.IsInstalled);
            Assert.Equal(font, model.TrueTypeFamilyOf("F"), StringComparer.OrdinalIgnoreCase);
        }
    }
}
