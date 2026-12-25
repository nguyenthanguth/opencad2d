using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>QAFLAGS is kept by the app for the next run, as AutoCAD 2021 keeps it in the registry (accoreconsole).</summary>
    public class QaflagsKeptTests
    {
        [Fact]
        public void QaflagsSet_IsInTheSettingsAndInADrawingOpenedLater()
        {
            using (var folder = new TestFolder())
            {
                var settings = new GlobalSettings();
                var model = new MainViewModel
                {
                    SettingsPath = System.IO.Path.Combine(folder.FullPath, "settings.json"),
                };
                model.ApplySettings(settings);
                model.NewDrawing();

                model.Execute("QAFLAGS");
                model.Execute("1");

                var next = new MainViewModel { SettingsPath = model.SettingsPath };
                next.ApplySettings(GlobalSettings.Load(model.SettingsPath));
                next.NewDrawing();
                next.Execute("QAFLAGS");
                Assert.Contains("<1>", next.Prompt);
            }
        }
    }
}
