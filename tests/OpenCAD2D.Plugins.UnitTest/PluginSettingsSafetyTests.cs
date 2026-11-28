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

        // The file as the manager writes it: the members are "startup" and "trusted".
        [Theory]
        [InlineData("{\"startup\":[\"C:/a.dll\"],\"trusted\":[\"C:/Tru\"")]
        [InlineData("{\"startup\":[\"C:/a.dll\"],\"trusted\":[\"C:/Tru\"]")]
        [InlineData("{\"startup\":[\"C:/a.dll\"],\"trusted\":[\"C:/Tr")]
        public void ACutOffSettingsFile_IsKeptAsBad_BeforeATrustedFolderIsAddedOverIt(string cutText)
        {
            byte[] cut = Encoding.UTF8.GetBytes(cutText);
            File.WriteAllBytes(_files.SettingsPath, cut);

            using (CadPluginManager manager = _files.Manager())
            {
                Assert.Empty(manager.StartupList);
                Assert.True(manager.AddTrustedFolder(Path.Combine(_files.Root, "trusted")));
            }

            Assert.Equal(cut, File.ReadAllBytes(_files.SettingsPath + ".bad"));
            Assert.Contains("trusted", File.ReadAllText(_files.SettingsPath), StringComparison.Ordinal);
            Assert.Equal(new[] { "plugins.json", "plugins.json.bad" }, Files());
        }

        [Fact]
        public void AWriteWhileAnotherProgramHoldsTheFileWithoutLettingItBeReplaced_StillWritesIt()
        {
            using (CadPluginManager manager = _files.Manager())
            {
                Assert.True(manager.AddTrustedFolder(Path.Combine(_files.Root, "trusted")));

                using (new FileStream(_files.SettingsPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    Assert.True(manager.AddTrustedFolder(Path.Combine(_files.Root, "other")));
                }
            }

            Assert.Contains("other", File.ReadAllText(_files.SettingsPath), StringComparison.Ordinal);
            Assert.Equal(new[] { "plugins.json" }, Files());
        }
    }
}
