using System;
using System.IO;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for UI-07's <see cref="GlobalSettings.AskBeforeHidingCommandLine"/> setting: defaults to true,
    /// round-trips through the <c>input</c> section of the settings JSON file, and is preserved by <see cref="GlobalSettings.Clone"/>.
    /// </summary>
    public sealed class GlobalSettingsCommandLinePromptTests
    {
        [Fact]
        public void AskBeforeHidingCommandLine_DefaultsToTrue_AndRoundTripsUnderInputSection()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gk", "uicd-settings-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, "settings.json");

                var defaults = new GlobalSettings();
                Assert.True(defaults.AskBeforeHidingCommandLine);

                defaults.AskBeforeHidingCommandLine = false;
                Assert.False(defaults.Clone().AskBeforeHidingCommandLine);
                defaults.Save(path);

                string json = File.ReadAllText(path);
                Assert.Contains("\"askBeforeHidingCommandLine\": false", json);

                GlobalSettings reloaded = GlobalSettings.Load(path);
                Assert.False(reloaded.AskBeforeHidingCommandLine);

                reloaded.AskBeforeHidingCommandLine = true;
                reloaded.Save(path);
                Assert.True(GlobalSettings.Load(path).AskBeforeHidingCommandLine);
            }
            finally
            {
                try
                {
                    Directory.Delete(folder, true);
                }
                catch (IOException) { }
            }
        }
    }
}
