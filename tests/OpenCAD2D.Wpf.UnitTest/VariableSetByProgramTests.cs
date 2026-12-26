using System.Diagnostics;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A variable the app keeps, set by a program as Remote sets it, is kept: no command ends after it. The writes of the settings
    /// file are merged, one a short while after the last change and at once when a drawing closes.
    /// </summary>
    public sealed class VariableSetByProgramTests
    {
        [Fact]
        public void AnAppVariableSetThroughTheEditor_IsKeptInTheSettings_AndTheWindowIsTold()
        {
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(new GeometryHelper.Dxf.DxfDatabase("AC1027"), "kept.dxf"));
            int told = 0;
            model.SettingsChanged += (s, e) => told++;

            new CadEditor(model.Session).SetVariable("PICKBOX", 9);
            new CadEditor(model.Session).SetVariable("AUTOSNAPSIZE", 12);

            Assert.Equal("12", model.Settings.SavedVariables["AUTOSNAPSIZE"]);
            Assert.True(told > 0);
        }

        [Theory]
        [InlineData("AUTOSNAPSIZE")]
        [InlineData("PICKBOX")]
        public void SetsInALoop_AreNotWrittenOneByOne_AndTheDrawingsCloseWritesTheLast(string name)
        {
            using var folder = new TestFolder();
            MainViewModel model = WithDrawing(folder, out string path);
            var editor = new CadEditor(model.Session);

            for (int i = 0; i < 20; i++)
            {
                editor.SetVariable(name, 6 + (i % 2));
            }

            Assert.Equal(5, Kept(GlobalSettings.Load(path), name));

            Assert.True(model.CloseDocument());

            Assert.Equal(7, Kept(GlobalSettings.Load(path), name));
        }

        [Fact]
        public void TheLastSetIsWritten_AShortWhileAfterIt()
        {
            using var folder = new TestFolder();
            MainViewModel model = WithDrawing(folder, out string path);

            new CadEditor(model.Session).SetVariable("AUTOSNAPSIZE", 12);
            var clock = Stopwatch.StartNew();

            while (Kept(GlobalSettings.Load(path), "AUTOSNAPSIZE") != 12 && clock.Elapsed.TotalSeconds < 10)
            {
                var frame = new DispatcherFrame();
                var timer = new DispatcherTimer(
                    System.TimeSpan.FromMilliseconds(100),
                    DispatcherPriority.Background,
                    (s, e) => frame.Continue = false,
                    Dispatcher.CurrentDispatcher
                );
                Dispatcher.PushFrame(frame);
                timer.Stop();
            }

            Assert.Equal(12, Kept(GlobalSettings.Load(path), "AUTOSNAPSIZE"));
        }

        private static MainViewModel WithDrawing(TestFolder folder, out string path)
        {
            path = System.IO.Path.Combine(folder.FullPath, "settings.json");
            var start = new GlobalSettings { PickboxPixels = 5 };
            start.SavedVariables["AUTOSNAPSIZE"] = "5";
            start.Save(path);
            var model = new MainViewModel { SettingsPath = path };
            model.ApplySettings(GlobalSettings.Load(path));
            CadAppHost.AttachSettingsPersistence(model);
            model.OpenDocument(CadDocument.From(new GeometryHelper.Dxf.DxfDatabase("AC1027"), "loop.dxf"));
            return model;
        }

        private static int Kept(GlobalSettings settings, string name) =>
            name == "PICKBOX" ? settings.PickboxPixels : int.Parse(settings.SavedVariables["AUTOSNAPSIZE"]);
    }
}
