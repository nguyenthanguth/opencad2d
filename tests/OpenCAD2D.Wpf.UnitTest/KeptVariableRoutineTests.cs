using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The sets a routine makes one after another to a variable the app keeps are written to the settings file once, at its end.
    /// </summary>
    public sealed class KeptVariableRoutineTests
    {
        [Theory]
        [InlineData("PICKBOX")]
        [InlineData("AUTOSNAPSIZE")]
        public void ARoutinesSets_AreWrittenOnceWhenItEnds(string name)
        {
            using var folder = new TestFolder();
            string path = System.IO.Path.Combine(folder.FullPath, "settings.json");
            var start = new GlobalSettings { PickboxPixels = 5 };
            start.SavedVariables["AUTOSNAPSIZE"] = "5";
            start.Save(path);
            var model = new MainViewModel { SettingsPath = path };
            model.ApplySettings(GlobalSettings.Load(path));
            CadAppHost.AttachSettingsPersistence(model);
            model.OpenDocument(CadDocument.From(new GeometryHelper.Dxf.DxfDatabase("AC1027"), "burst.dxf"));

            string during = System.IO.Path.Combine(folder.FullPath, "during.json");

            // The routine copies the settings file as it goes: nothing is written until it ends.
            model.Execute(
                "(progn (repeat 10 (setvar \""
                    + name
                    + "\" 6) (setvar \""
                    + name
                    + "\" 7)) (vl-file-copy \""
                    + path.Replace('\\', '/')
                    + "\" \""
                    + during.Replace('\\', '/')
                    + "\"))"
            );

            Assert.Equal(5, Kept(GlobalSettings.Load(during), name));
            Assert.Equal(7, Kept(GlobalSettings.Load(path), name));

            Assert.True(model.CloseDocument());

            Assert.Equal(7, Kept(GlobalSettings.Load(path), name));
        }

        private static int Kept(GlobalSettings settings, string name) =>
            name == "PICKBOX" ? settings.PickboxPixels : int.Parse(settings.SavedVariables["AUTOSNAPSIZE"]);
    }
}
