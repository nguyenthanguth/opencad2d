using System;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Plugins.UnitTest
{
    /// <summary>
    /// Two copies of the app and the trusted folders and plugins loaded at start they keep: what one adds stays when the other
    /// saves after it, and what one takes away does not come back.
    /// </summary>
    public sealed class TwoRunningCopiesPluginTests : IDisposable
    {
        private readonly PluginFiles _files = new PluginFiles();

        public void Dispose() => _files.Dispose();

        private string Folder(string name)
        {
            string folder = Path.Combine(_files.CacheFolder, name);
            Directory.CreateDirectory(folder);
            return folder;
        }

        [Fact]
        public void TheTrustedFoldersOfBoth_AreKept()
        {
            string a = Folder("a");
            string b = Folder("b");

            using (CadPluginManager first = _files.Manager(true))
            using (CadPluginManager second = _files.Manager(true))
            {
                Assert.True(first.AddTrustedFolder(a));
                Assert.True(second.AddTrustedFolder(b));
            }

            using (CadPluginManager read = _files.Manager(true))
            {
                Assert.Contains(read.TrustedFolders, f => f.TrimEnd('\\') == a);
                Assert.Contains(read.TrustedFolders, f => f.TrimEnd('\\') == b);
            }
        }

        [Fact]
        public void APluginTakenOffTheStartupListByOne_StaysOffWhenTheOtherSaves()
        {
            string path = _files.Sample();

            using (CadPluginManager first = _files.Manager(true))
            {
                string name = first.Load(path).Plugin.Name;
                Assert.True(first.SetLoadAtStartup(name, true));

                using (CadPluginManager second = _files.Manager(true))
                {
                    Assert.True(first.SetLoadAtStartup(name, false));
                    Assert.True(second.AddTrustedFolder(Folder("b")));
                }
            }

            using (CadPluginManager read = _files.Manager(true))
            {
                Assert.Empty(read.StartupList);
                Assert.Single(read.TrustedFolders, f => f.TrimEnd('\\').EndsWith("b", StringComparison.Ordinal));
            }
        }
    }
}
