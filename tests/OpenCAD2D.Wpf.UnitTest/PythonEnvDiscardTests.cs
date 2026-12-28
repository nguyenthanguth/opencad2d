using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A venv that was not kept is deleted, and a delete that fails for a moment (a virus scanner or the indexer holding a file of
    /// the pip run that has just ended) is tried again, so that a failed install leaves no half-made venv behind.
    /// </summary>
    public sealed class PythonEnvDiscardTests : IDisposable
    {
        private readonly string _root = Path.Combine(
            Path.GetTempPath(),
            "OpenCAD2D.PythonEnvDiscardTests",
            Guid.NewGuid().ToString("N")
        );

        public PythonEnvDiscardTests()
        {
            Directory.CreateDirectory(Path.Combine(_root, "venv", "Lib"));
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

        /// <summary>Holds a file open, with no sharing, for a time; returns once it is open.</summary>
        private Task Hold(string file, int milliseconds)
        {
            var open = new ManualResetEventSlim();
            Task held = OwnThread.Run(() =>
            {
                using (new FileStream(file, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                {
                    open.Set();
                    Thread.Sleep(milliseconds);
                }
            });
            Assert.True(open.Wait(10000));
            return held;
        }

        [Fact]
        public async Task AFolderWhoseFileIsHeldForAMoment_IsDeletedOnceItIsLetGo()
        {
            string venv = Path.Combine(_root, "venv");
            Task held = Hold(Path.Combine(venv, "Lib", "site.pyc"), 300);

            PythonEnvironments.Discard(venv);

            Assert.False(Directory.Exists(venv));
            await held;
        }

        [Fact]
        public async Task AFolderWhoseFileIsHeldForGood_StaysAndNothingIsThrown()
        {
            string venv = Path.Combine(_root, "venv");
            Task held = Hold(Path.Combine(venv, "Lib", "site.pyc"), 4000);

            PythonEnvironments.Discard(venv);

            Assert.True(Directory.Exists(venv));
            await held;
        }

        [Fact]
        public void AFolderThatIsNotThere_IsLeftAlone()
        {
            PythonEnvironments.Discard(Path.Combine(_root, "none"));

            Assert.True(Directory.Exists(_root));
        }
    }
}
