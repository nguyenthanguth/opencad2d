using System;
using System.IO;
using Xunit;

namespace OpenCAD2D.Plugins.UnitTest
{
    /// <summary>The plugin startup list and trusted folders: a settings file that cannot be opened at start is not written over by the next change.</summary>
    public sealed class PluginSettingsNotOpenedTests : IDisposable
    {
        private readonly PluginFiles _files = new PluginFiles();

        public void Dispose() => _files.Dispose();

        [Fact]
        public void ASettingsFileHeldOpenAtStart_IsKeptAsItWasByTheNextChangeOfTheTrustedFolders()
        {
            string mineFolder = Path.Combine(_files.Root, "mine");
            string otherFolder = Path.Combine(_files.Root, "other");

            using (CadPluginManager first = _files.Manager())
            {
                Assert.True(first.AddTrustedFolder(mineFolder));
            }

            byte[] mine = File.ReadAllBytes(_files.SettingsPath);
            CadPluginManager manager;

            // Another program holds the file while the app starts, and lets it go before the user trusts another folder.
            using (new FileStream(_files.SettingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                manager = _files.Manager();
            }

            using (manager)
            {
                Assert.DoesNotContain(Path.GetFullPath(mineFolder), manager.TrustedFolders);
                Assert.True(manager.AddTrustedFolder(otherFolder));
            }

            Assert.Equal(mine, File.ReadAllBytes(_files.SettingsPath));
        }
    }
}
