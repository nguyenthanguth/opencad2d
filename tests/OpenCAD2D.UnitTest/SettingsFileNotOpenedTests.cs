using System;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A settings file that cannot be OPENED when it is read (another program holds it, a share is away) is not a file that does not
    /// read: no copy of it can be made either, so the defaults the app starts with must not be written over it by the next save.
    /// Every path is in a folder of the test's own; nothing touches the user's settings.
    /// </summary>
    public sealed class SettingsFileNotOpenedTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gh-settings-notopened-" + Guid.NewGuid().ToString("N")
        );

        public SettingsFileNotOpenedTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
        }

        private string[] Files() => Directory.GetFiles(_folder).Select(Path.GetFileName).OrderBy(n => n).ToArray();

        [Fact]
        public void ASettingsFileHeldOpenAtLoad_IsKeptAsItWasByTheNextSave_AndWrittenAgainOnceItIsGone()
        {
            string path = Path.Combine(_folder, "settings.json");
            byte[] mine = Encoding.UTF8.GetBytes("{\"format\":1,\"units\":{\"decimal\":\"Comma\"}}");
            File.WriteAllBytes(path, mine);
            GlobalSettings settings;

            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                settings = GlobalSettings.Load(path);
            }

            Assert.Equal(path, settings.UnreadPath);
            Assert.False(settings.LastSaveSkipped);
            string skippedPath = null;
            int skippedCount = 0;
            settings.SaveSkipped += (s, p) =>
            {
                skippedCount++;
                skippedPath = p;
            };

            settings.Save(path);

            Assert.True(settings.LastSaveSkipped);
            Assert.Equal(1, skippedCount);
            Assert.Equal(path, skippedPath);
            Assert.Equal(mine, File.ReadAllBytes(path));
            Assert.Equal(new[] { "settings.json" }, Files());

            // The loaded settings are copied by the host before they are saved: the copy leaves the file alone as well,
            // and does not inherit the original's SaveSkipped subscribers.
            GlobalSettings clone = settings.Clone();
            Assert.Equal(path, clone.UnreadPath);
            Assert.False(clone.LastSaveSkipped);
            clone.Save(path);
            Assert.True(clone.LastSaveSkipped);
            Assert.Equal(1, skippedCount);
            Assert.Equal(mine, File.ReadAllBytes(path));

            // Settings saved to a file of their own are written as ever.
            string other = Path.Combine(_folder, "other.json");
            settings.Save(other);
            Assert.False(settings.LastSaveSkipped);
            Assert.Equal(1, skippedCount);
            Assert.Equal(settings.ToJson(), File.ReadAllText(other));

            File.Delete(path);
            settings.Save(path);
            Assert.False(settings.LastSaveSkipped);
            Assert.Null(settings.UnreadPath);
            Assert.Equal(settings.ToJson(), File.ReadAllText(path));
        }

        [Fact]
        public void ASettingsFileHeldForAMomentAtLoad_IsReadOnceItIsLetGo_AndTheNextSaveIsWritten()
        {
            string path = Path.Combine(_folder, "settings.json");
            File.WriteAllBytes(
                path,
                Encoding.UTF8.GetBytes("{\"format\":1,\"units\":{\"decimalSeparator\":\"Comma\"}}")
            );
            var holder = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            // A thread of its own at a high priority lets go of the file after 100 ms, well inside the 450 ms the reads wait:
            // a pool timer could be late by more than that on a loaded machine (a full check), and the test then read the
            // defaults.
            var release = new System.Threading.Thread(() =>
            {
                System.Threading.Thread.Sleep(100);
                holder.Dispose();
            })
            {
                IsBackground = true,
                Priority = System.Threading.ThreadPriority.Highest,
            };
            release.Start();

            GlobalSettings settings = GlobalSettings.Load(path);
            release.Join();
            holder.Dispose();

            Assert.Equal("Comma", settings.DecimalSeparator);

            // Read at the next try, so nothing was left unread: a save is written.
            settings.CoordinateDecimals = 5;
            settings.Save(path);
            Assert.Equal(5, GlobalSettings.Load(path).CoordinateDecimals);
        }

        [Fact]
        public void AToolPalettesFileHeldOpenAtLoad_IsKeptAsItWasByTheNextSave()
        {
            string path = Path.Combine(_folder, "toolpalettes.json");
            byte[] mine = Encoding.UTF8.GetBytes(CadToolPalettes.CreateStarter().ToJson() + " ");
            File.WriteAllBytes(path, mine);
            CadToolPalettes set;

            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                set = CadToolPalettes.Load(path);
            }

            set.Save(path);

            Assert.Equal(mine, File.ReadAllBytes(path));
            Assert.Equal(new[] { "toolpalettes.json" }, Files());
        }
    }
}
