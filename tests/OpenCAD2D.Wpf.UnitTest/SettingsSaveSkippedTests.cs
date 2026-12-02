using System;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// When the settings file could not be opened at load, subsequent saves leave that file untouched and tell the user once per
    /// session instead of skipping silently.
    /// </summary>
    public sealed class SettingsSaveSkippedTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void SettingsFileHeldOpenAtLoad_LeavesFileUntouched_AndTellsTheUserOnceAcrossMultipleSaves()
        {
            string settingsPath = Path.Combine(_folder.FullPath, "settings.json");
            byte[] original = Encoding.UTF8.GetBytes("{\"format\":1,\"units\":{\"decimalSeparator\":\"Comma\"}}");
            File.WriteAllBytes(settingsPath, original);

            GlobalSettings loaded;
            using (new FileStream(settingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                loaded = GlobalSettings.Load(settingsPath);
            }

            var model = new MainViewModel { SettingsPath = settingsPath };
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            model.ApplySettings(loaded);

            // First save via Global Settings dialog OK.
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings();
            dialog.Row("Canvas and cursor", "Wheel zoom factor").Value = "1.2";
            Assert.True(dialog.Ok());

            // Second and third saves via direct settings changes.
            model.ChangeSettings(s => s.GripSize = 8, "test change 1");
            model.ChangeSettings(s => s.AperturePixels = 12, "test change 2");

            Assert.Equal(original, File.ReadAllBytes(settingsPath));

            string[] notices = model
                .Session.History.Where(line => line.Contains("The settings were not saved:"))
                .ToArray();
            string notice = Assert.Single(notices);
            Assert.Contains(settingsPath, notice);
        }

        [Fact]
        public void SettingsFileHeldOpenAtLoad_WithNoDrawingOpenAndAfterReset_StillLeavesFileUntouchedAndTellsOnce()
        {
            string settingsPath = Path.Combine(_folder.FullPath, "settings.json");
            byte[] original = Encoding.UTF8.GetBytes("{\"format\":1,\"units\":{\"decimalSeparator\":\"Comma\"}}");
            File.WriteAllBytes(settingsPath, original);

            GlobalSettings loaded;
            using (new FileStream(settingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                loaded = GlobalSettings.Load(settingsPath);
            }

            var model = new MainViewModel { SettingsPath = settingsPath };
            model.ApplySettings(loaded);

            // Reset inside Global Settings must keep protecting the unread file.
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings();
            dialog.Reset();
            Assert.True(dialog.Ok());

            // A subsequent direct save must not repeat the notice.
            model.Settings.Save(settingsPath);

            Assert.Equal(original, File.ReadAllBytes(settingsPath));

            string[] notices = model.History.Where(line => line.Contains("The settings were not saved:")).ToArray();
            string notice = Assert.Single(notices);
            Assert.Contains(settingsPath, notice);
        }
    }
}
