using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using OpenCAD2D.Share;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The clean of an install's leftovers runs on the window's thread, so it never waits for the folder lock of a tool that
    /// an install owns at that moment: it leaves the old version for the next clean.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class ShareCleanLeftoversSpeedTests : IDisposable
    {
        private readonly string _root = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "share-clean-" + Guid.NewGuid().ToString("N")
        );

        public ShareCleanLeftoversSpeedTests()
        {
            Directory.CreateDirectory(_root);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_root, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        [Fact]
        [Trait("Category", "Timing")]
        public async Task ACleanOfLeftovers_ReturnsAtOnceWhileTheFolderLockIsHeld_AndLeavesTheWorkFolder()
        {
            string staging = Path.Combine(_root, ".share-tmp");
            string tool = Path.Combine(_root, "Lisps", "stairs");
            string cut = Path.Combine(staging, "aaaa");
            Directory.CreateDirectory(Path.Combine(cut, "old"));
            File.WriteAllText(Path.Combine(cut, "old", "stairs.lsp"), "the old version");
            File.WriteAllText(Path.Combine(cut, "target.txt"), tool);

            using (await ShareInstaller.AcquireFolderLockAsync(tool, CancellationToken.None))
            {
                var watch = Stopwatch.StartNew();
                ShareInstaller.CleanLeftovers(staging);
                watch.Stop();

                Assert.True(watch.ElapsedMilliseconds < 200, "the clean took " + watch.ElapsedMilliseconds + " ms");
                Assert.True(Directory.Exists(Path.Combine(cut, "old")));
                Assert.False(Directory.Exists(tool));
            }

            ShareInstaller.CleanLeftovers(staging);

            Assert.Equal("the old version", File.ReadAllText(Path.Combine(tool, "stairs.lsp")));
            Assert.Empty(Directory.GetDirectories(staging));
        }
    }
}
