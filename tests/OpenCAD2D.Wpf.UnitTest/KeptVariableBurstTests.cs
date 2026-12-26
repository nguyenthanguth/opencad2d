using System;
using System.IO;
using GeometryHelper.Dxf;
using OpenCAD2D.UnitTest;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>Kept variables set one after another are all in the settings file when the app exits.</summary>
    public sealed class KeptVariableBurstTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private static void Set(MainViewModel model, string name, string value)
        {
            model.Execute("SETVAR");
            model.Execute(name);
            model.Execute(value);
        }

        private static string Kept(string file, string name) =>
            GlobalSettings.Load(file).SavedVariables.TryGetValue(name, out string value) ? value : null;

        [Fact]
        public void TheExitOfTheAppLeavesEveryLastSetInTheSettingsFile()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                string file = Path.Combine(_folder.FullPath, "settings.json");
                var model = new MainViewModel { SettingsPath = file, AskSaveAll = unsaved => CadSaveChoice.DontSave };
                model.OpenDocument(CadDocument.From(new DxfDatabase("AC1032"), "a.dxf"));

                for (int i = 0; i < 12; i++)
                {
                    Set(model, "XREFTYPE", i % 2 == 0 ? "1" : "0");
                }

                Set(model, "XLOADCTL", "0");

                Assert.True(model.ConfirmExit());

                Assert.Equal("0", Kept(file, "XREFTYPE"));
                Assert.Equal("0", Kept(file, "XLOADCTL"));
            });
        }
    }
}
