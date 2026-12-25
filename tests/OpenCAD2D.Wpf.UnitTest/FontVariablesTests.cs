using System;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// FONTALT and FONTMAP as AutoCAD 2021's: the Replacement font and the Font mapping file of Options, kept with the
    /// settings, given to the open drawings, refused where the font or the file is not found; U puts FONTALT back and
    /// leaves FONTMAP, as AutoCAD's console does.
    /// </summary>
    public sealed class FontVariablesTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel Room()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            model.OpenDocument(CadDocument.From(TestFiles.Room(out _, out _), "room.dxf"));
            return model;
        }

        private static string Value(MainViewModel model, string name)
        {
            CadSystemVariable variable = model.Session.Registry.FindVariable(name);
            Assert.NotNull(variable);
            Assert.Equal(CadVariableStorage.App, variable.Storage);
            return (string)variable.ValueForLisp(model.Session);
        }

        private static void Set(MainViewModel model, string name, string value)
        {
            model.Execute("SETVAR");
            model.Execute(name);
            model.Execute(value);
        }

        [Fact]
        public void Fontalt_IsTheReplacementFont_GivenToTheDrawing_AndUndone()
        {
            MainViewModel model = Room();
            Assert.Equal(CadFonts.BuiltInName, Value(model, "FONTALT"));

            Set(model, "FONTALT", "arial.ttf");

            Assert.Equal("arial.ttf", Value(model, "FONTALT"));
            Assert.Equal("arial.ttf", model.Settings.ReplacementFont);
            Assert.Equal("arial.ttf", model.Document.Fonts.Replacement);

            model.Execute("U");

            Assert.Equal(CadFonts.BuiltInName, Value(model, "FONTALT"));
            Assert.Equal(CadFonts.BuiltInName, model.Document.Fonts.Replacement);

            Set(model, "FONTALT", ".");
            Assert.Equal(string.Empty, Value(model, "FONTALT"));
        }

        [Fact]
        public void Fontalt_AFontThatIsNotFound_IsRefused()
        {
            MainViewModel model = Room();

            Set(model, "FONTALT", "nofontatall.shx");

            Assert.Equal("Cannot set FONTALT to that value.", model.History.Last());
            Assert.Equal(CadFonts.BuiltInName, Value(model, "FONTALT"));
        }

        [Fact]
        public void Fontmap_IsTheMappingFile_ReadForTheDrawing_AndNotUndone()
        {
            MainViewModel model = Room();
            Assert.Equal(string.Empty, Value(model, "FONTMAP"));
            string map = _folder.WriteText("my fonts.fmp", "romans.shx;arial.ttf\n");

            Set(model, "FONTMAP", map);

            Assert.Equal(map, Value(model, "FONTMAP"));
            Assert.Equal("arial.ttf", model.Document.Fonts.Substitutions["romans.shx"]);

            model.Execute("U");
            Assert.Equal(map, Value(model, "FONTMAP"));

            Set(model, "FONTMAP", Path.Combine(_folder.FullPath, "none.fmp"));
            Assert.Equal("Cannot set FONTMAP to that value.", model.History.Last());
            Assert.Equal(map, Value(model, "FONTMAP"));
        }

        [Theory]
        [InlineData("FONTALT", "a|b")]
        [InlineData("FONTALT", "a<b>.shx")]
        [InlineData("FONTMAP", "a|b.fmp")]
        [InlineData("FONTMAP", "a<b>.fmp")]
        public void ANameNoFileCanHave_IsRefused_AsAFileThatIsNotThere(string name, string value)
        {
            MainViewModel model = Room();
            string before = Value(model, name);

            Set(model, name, value);

            Assert.Equal("Cannot set " + name + " to that value.", model.History.Last());
            Assert.Equal(before, Value(model, name));
        }

        [Fact]
        public void AFontmapAndAFontaltThatAreGoneAtTheNextStart_DoNotStopADrawingFromOpening()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            model.ApplySettings(
                new GlobalSettings
                {
                    FontMapFile = Path.Combine(_folder.FullPath, "gone", "none.fmp"),
                    ReplacementFont = "gone.shx",
                }
            );

            model.OpenDocument(CadDocument.From(TestFiles.Room(out _, out _), "room.dxf"));

            Assert.Empty(model.Document.Fonts.Substitutions);
            Assert.Equal("gone.shx", Value(model, "FONTALT"));
        }

        [Fact]
        public void Dwgcodepage_IsReadOnly_AndSaysTheSystemsCodePage()
        {
            MainViewModel model = Room();

            model.Execute("SETVAR");
            model.Execute("DWGCODEPAGE");

            Assert.False(model.IsCommandRunning);
            Assert.Matches("^DWGCODEPAGE = \"ANSI_[0-9]+\" \\(read only\\)$", model.History.Last());
        }
    }
}
