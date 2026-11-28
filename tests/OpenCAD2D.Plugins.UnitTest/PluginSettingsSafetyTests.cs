using System;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace OpenCAD2D.Plugins.UnitTest
{
    /// <summary>
    /// The plugin startup list and trusted folders are written in one piece, and a settings file that does not read is
    /// copied aside before the next change writes the empty list over it. Paths are in the tests' own folder.
    /// </summary>
    public sealed class PluginSettingsSafetyTests : IDisposable
    {
        private readonly PluginFiles _files = new PluginFiles();

        public void Dispose() => _files.Dispose();

        private string[] Files() =>
            Directory
                .GetFiles(_files.Root)
                .Where(f => !f.EndsWith(".lock"))
                .Select(Path.GetFileName)
                .OrderBy(n => n)
                .ToArray();

        [Fact]
        public void ACutOffSettingsFile_IsKeptAsBad_BeforeATrustedFolderIsAddedOverIt()
        {
            byte[] cut = Encoding.UTF8.GetBytes("{\"Startup\":[\"C:\\a.dll\"],\"Trusted\":[\"C:\\Tru\"");
            File.WriteAllBytes(_files.SettingsPath, cut);

            using (CadPluginManager manager = _files.Manager())
            {
                Assert.True(manager.AddTrustedFolder(Path.Combine(_files.Root, "trusted")));
            }

            Assert.Equal(cut, File.ReadAllBytes(_files.SettingsPath + ".bad"));
            Assert.Contains("trusted", File.ReadAllText(_files.SettingsPath), StringComparison.Ordinal);
            Assert.Equal(new[] { "plugins.json", "plugins.json.bad" }, Files());
        }

        [Fact]
        public void AWriteThatCannotReplaceTheFile_LeavesTheOldFileWhole_AndNoTemporaryFile()
        {
            string trusted = Path.Combine(_files.Root, "trusted");

            using (CadPluginManager manager = _files.Manager())
            {
                Assert.True(manager.AddTrustedFolder(trusted));
                byte[] before = File.ReadAllBytes(_files.SettingsPath);

                using (new FileStream(_files.SettingsPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    manager.AddTrustedFolder(Path.Combine(_files.Root, "other"));
                }

                Assert.Equal(before, File.ReadAllBytes(_files.SettingsPath));
            }

            Assert.Equal(new[] { "plugins.json" }, Files());
        }
    }
}
