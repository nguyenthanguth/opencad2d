using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.UnitTest.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Text Style dialog and a family whose name begins with a full stop, as .VnTimeH of the TCVN fonts: it is no font
    /// file, though what follows the stop looks like an extension.
    /// </summary>
    public sealed class TextStyleDottedFamilyTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void AFamilyThatBeginsWithAFullStopIsTakenForAFamily_NotAFile()
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1027"), "styles.dxf");
            var dialog = new TextStyleViewModel(document);

            dialog.FontName = "GH Not Here";
            bool plain = dialog.IsTrueType;
            dialog.FontName = ".GH Not Here";

            Assert.Equal(plain, dialog.IsTrueType);
        }

        [Fact]
        public void AFamilyThatBeginsWithAFullStopIsFoundInTheFontFolders()
        {
            File.WriteAllBytes(
                Path.Combine(_folder.FullPath, "ghdot.ttf"),
                TrueTypeFile.Font(TrueTypeFile.Letters(), ".GH Dot")
            );
            var database = new DxfDatabase("AC1027");
            var style = new DxfTextStyleTableRecord { Name = "DOT" };
            style.Font = new DxfFontDescriptor(".GH Dot", false, false, 0, 34);
            database.TextStyleTable.Add(style);
            CadDocument document = CadDocument.From(database, "styles.dxf");
            document.Fonts = new CadFonts(
                new[] { _folder.FullPath },
                string.Empty,
                new KeyValuePair<string, string>[0]
            );
            var dialog = new TextStyleViewModel(document);

            dialog.SelectedStyle = dialog.Styles.Single(s => s.Name == "DOT");

            Assert.Equal(".GH Dot", dialog.FontName);
            Assert.True(dialog.SelectedFont.IsInstalled);
        }

        [Fact]
        public void ApplyOfBold_KeepsTheFileAndTheFamilyOfADottedStyle()
        {
            File.WriteAllBytes(
                Path.Combine(_folder.FullPath, "ghdot.ttf"),
                TrueTypeFile.Font(TrueTypeFile.Letters(), ".GH Dot")
            );
            var database = new DxfDatabase("AC1027");
            var style = new DxfTextStyleTableRecord { Name = "DOT", FileName = "ghdot.ttf" };
            style.Font = new DxfFontDescriptor(".GH Dot", false, false, 0, 34);
            database.TextStyleTable.Add(style);
            CadDocument document = CadDocument.From(database, "styles.dxf");
            document.Fonts = new CadFonts(
                new[] { _folder.FullPath },
                string.Empty,
                new KeyValuePair<string, string>[0]
            );
            var dialog = new TextStyleViewModel(document);
            dialog.SelectedStyle = dialog.Styles.Single(s => s.Name == "DOT");

            dialog.FontStyle = "Bold";
            Assert.True(dialog.Apply());

            DxfTextStyleTableRecord applied = document.Database.TextStyleTable["DOT"];
            Assert.Equal("ghdot.ttf", applied.FileName);
            Assert.Equal(".GH Dot", applied.Font.TypeFace);
            Assert.True(applied.Font.Bold);
        }

        [InstalledFontFact(".VnTimeH")]
        public void VnTimeHPickedAndApplied_ThenBold_KeepsItsFileAndItsFamily()
        {
            var database = new DxfDatabase("AC1027");
            var style = new DxfTextStyleTableRecord { Name = "VN", FileName = "arial.ttf" };
            style.Font = new DxfFontDescriptor("Arial", false, false, 0, 34);
            database.TextStyleTable.Add(style);
            CadDocument document = CadDocument.From(database, "styles.dxf");
            var dialog = new TextStyleViewModel(document);
            dialog.SelectedStyle = dialog.Styles.Single(s => s.Name == "VN");

            dialog.FontName = ".VnTimeH";
            Assert.True(dialog.Apply());

            DxfTextStyleTableRecord applied = document.Database.TextStyleTable["VN"];
            Assert.Equal("VHTIME.TTF", applied.FileName, ignoreCase: true);
            Assert.Equal(".VnTimeH", applied.Font.TypeFace);

            dialog.FontStyle = "Bold";
            Assert.True(dialog.Apply());

            applied = document.Database.TextStyleTable["VN"];
            Assert.Equal("VHTIME.TTF", applied.FileName, ignoreCase: true);
            Assert.Equal(".VnTimeH", applied.Font.TypeFace);
            Assert.True(applied.Font.Bold);
        }
    }
}
