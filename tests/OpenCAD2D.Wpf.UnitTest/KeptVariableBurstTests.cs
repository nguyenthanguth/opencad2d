using System;
using System.IO;
using System.Threading;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using OpenCAD2D.UnitTest;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>Kept variables a program sets one after another do not write the settings file at each.</summary>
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

        // Ten sets, each written at once; what a program sets beyond them in the same span waits.
        private static void TenSets(MainViewModel model)
        {
            for (int i = 0; i < 10; i++)
            {
                Set(model, "XREFTYPE", i % 2 == 0 ? "1" : "0");
            }
        }

        [Fact]
        public void TenSetsAreWrittenAtOnce_AndThoseBeyondThemTogetherWhenTheSpanIsOver()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                string file = Path.Combine(_folder.FullPath, "settings.json");
                var model = new MainViewModel { SettingsPath = file };
                model.OpenDocument(CadDocument.From(new DxfDatabase("AC1032"), "a.dxf"));

                TenSets(model);
                Assert.Equal("0", Kept(file, "XREFTYPE"));

                Set(model, "XLOADCTL", "0");
                Set(model, "XREFTYPE", "1");
                Assert.Equal("0", Kept(file, "XREFTYPE"));
                Assert.Null(Kept(file, "XLOADCTL"));
                Assert.Equal("0", model.Settings.SavedVariables["XLOADCTL"]);

                DateTime end = DateTime.UtcNow + WpfTestSync.GenerousTimeout;

                while (Kept(file, "XLOADCTL") == null)
                {
                    Assert.True(DateTime.UtcNow < end, "The burst was not written.");
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    Thread.Sleep(20);
                }

                Assert.Equal("1", Kept(file, "XREFTYPE"));
            });
        }

        [Fact]
        public void TheCloseOfTheAppWritesWhatTheBurstHasNotYet()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                string file = Path.Combine(_folder.FullPath, "settings.json");
                var model = new MainViewModel { SettingsPath = file, AskSaveAll = unsaved => CadSaveChoice.DontSave };
                model.OpenDocument(CadDocument.From(new DxfDatabase("AC1032"), "a.dxf"));
                TenSets(model);
                Set(model, "XLOADCTL", "0");

                Assert.True(model.ConfirmExit());

                Assert.Equal("0", Kept(file, "XLOADCTL"));
            });
        }
    }
}
