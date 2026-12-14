using System;
using System.IO;
using System.Threading.Tasks;
using OpenCAD2D.Tests;
using OpenCAD2D.Updates;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The setup an update leaves in the download folder (about 100 MB) is deleted at the next start of the app: a setup of the
    /// running version or an older one goes, one of a newer version (downloaded, waiting) and any other file stay. The folder is a
    /// temporary one, never the real one in the temporary folder of the user.
    /// </summary>
    public sealed class Om1UpdateTidyTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private string Update => Path.Combine(_folder.FullPath, "update");

        private string Put(string name)
        {
            Directory.CreateDirectory(Update);
            string path = Path.Combine(Update, name);
            File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
            return path;
        }

        [Fact]
        public async Task TheCheckAtStart_DeletesTheSetupsOfTheRunningVersionAndOlderOnes_AndKeepsTheRest()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            UpdateVersion.TryParse("3.2.0", out UpdateVersion running);
            model.UpdateCurrentVersion = running;
            model.UpdateFolder = Update;
            model.ApplySettings(new GlobalSettings { CheckForUpdates = false });
            string installed = Put("OpenCAD2D-Setup-3.2.0.exe");
            string older = Put("OpenCAD2D-Setup-3.1.5.exe");
            string waiting = Put("OpenCAD2D-Setup-3.3.0.exe");
            string other = Put("notes.txt");

            await model.CheckForUpdatesAtStartAsync();

            Assert.False(File.Exists(installed));
            Assert.False(File.Exists(older));
            Assert.True(File.Exists(waiting));
            Assert.True(File.Exists(other));
            Assert.Equal(2, Directory.GetFiles(Update).Length);
        }

        [Fact]
        public async Task TheCheckAtStart_WithNoDownloadFolder_DoesNothing()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            model.UpdateFolder = Update;
            model.ApplySettings(new GlobalSettings { CheckForUpdates = false });

            await model.CheckForUpdatesAtStartAsync();

            Assert.False(Directory.Exists(Update));
        }
    }
}
