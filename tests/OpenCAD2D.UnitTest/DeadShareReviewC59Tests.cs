using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoLISP's file functions and the commands that take a file's name, on a share that does not answer: nil or nothing,
    /// the server said, and nothing looked into. The share is a folder of the test that the probe is told to take for a
    /// server, never a real one.
    /// </summary>
    // The probe is one for the whole process: the classes that stand in for its servers run one at a time.
    [Collection("Share probe")]
    public sealed class DeadShareReviewC59Tests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c59r-" + Guid.NewGuid().ToString("N"));
        private readonly string _share;
        private readonly ManualResetEventSlim _answer = new ManualResetEventSlim(false);
        private readonly Func<string, string> _serverOf = CadShareProbe.Shared.ServerOf;
        private readonly Func<string, bool> _reach = CadShareProbe.Shared.Reach;

        public DeadShareReviewC59Tests()
        {
            _share = Path.Combine(_folder, "share");
            Directory.CreateDirectory(_share);
        }

        public void Dispose()
        {
            _answer.Set();
            CadShareProbe.Shared.ServerOf = _serverOf;
            CadShareProbe.Shared.Reach = _reach;
            Directory.Delete(_folder, true);
        }

        private void Silence()
        {
            Func<string, string> serverOf = _serverOf;
            Func<string, bool> reach = _reach;
            CadShareProbe.Shared.ServerOf = path =>
                path.Replace('/', '\\').StartsWith(_share, StringComparison.OrdinalIgnoreCase)
                    ? _share
                    : serverOf(path);
            CadShareProbe.Shared.Reach = server =>
            {
                if (server != _share)
                {
                    return reach(server);
                }

                _answer.Wait(60000);
                return true;
            };
        }

        private bool Said(CadCommandSession session) =>
            session.History.Any(h => h.Contains("The server " + _share + " has not answered yet."));

        // The files are there, on the folder that stands for the share: what answers nil has not looked.
        [Theory]
        [InlineData("(findfile \"@/there.txt\")")]
        [InlineData("(open \"@/there.txt\" \"r\")")]
        [InlineData("(open \"@/made.txt\" \"w\")")]
        [InlineData("(vl-file-size \"@/there.txt\")")]
        [InlineData("(vl-file-systime \"@/there.txt\")")]
        [InlineData("(vl-file-directory-p \"@\")")]
        [InlineData("(vl-directory-files \"@\")")]
        [InlineData("(vl-file-copy \"@/there.txt\" \"@/made.txt\")")]
        [InlineData("(vl-file-rename \"@/there.txt\" \"@/made.txt\")")]
        [InlineData("(vl-file-delete \"@/there.txt\")")]
        [InlineData("(vl-mkdir \"@/made\")")]
        [InlineData("(load \"@/there.lsp\" \"not loaded\")")]
        public void AutoLisp_OnASilentShare_DoesNothingThere_AndSaysWhy(string expression)
        {
            string there = Path.Combine(_share, "there.txt");
            File.WriteAllText(there, "x");
            File.WriteAllText(Path.Combine(_share, "there.lsp"), "(princ \"ran\")");
            CadCommandSession session = Session(Blank());
            Silence();

            Run(session, expression.Replace("@", _share.Replace('\\', '/')));

            Assert.True(Said(session), string.Join("\n", session.History));
            Assert.True(File.Exists(there), "The file was touched.");
            Assert.False(File.Exists(Path.Combine(_share, "made.txt")), "A file was made.");
            Assert.False(Directory.Exists(Path.Combine(_share, "made")), "A folder was made.");
            Assert.DoesNotContain(session.History, h => h.Contains("ran"));
        }

        [Theory]
        [InlineData("DIMIM", "styles.dim")]
        [InlineData("DIMEX", "styles.dim")]
        [InlineData("WMFIN", "logo.wmf")]
        [InlineData("OPENSHEETSET", "set.dst")]
        [InlineData("-WBLOCK", "block.dwg")]
        [InlineData("SCRIPT", "run.scr")]
        public void ACommandGivenAFileOnASilentShare_SaysSo_AndWritesNothing(string command, string name)
        {
            string file = Path.Combine(_share, name);
            var inputs = new List<object> { command, file };

            if (command == "DIMEX")
            {
                inputs.Add(Enter);
            }
            else
            {
                File.WriteAllText(file, "x");
            }

            byte[] before = File.Exists(file) ? File.ReadAllBytes(file) : null;
            CadCommandSession session = Session(Blank());
            session.Remembered["filedia"] = 0.0;
            Silence();

            foreach (object input in inputs)
            {
                Run(session, input);
            }

            Assert.True(Said(session), string.Join("\n", session.History));
            Assert.Equal(before, File.Exists(file) ? File.ReadAllBytes(file) : null);
            session.Escape();
        }
    }

    /// <summary>How long a caller of the share probe waits for a server that was found silent.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class ShareProbeWaitC59Tests
    {
        // A font not found while its server was silent is looked for again by every text: none of them waits again for a
        // question already waited half a second for.
        [Fact]
        public void AServerFoundSilent_IsWaitedForHalfASecondOnlyTheNextTime_ByEveryCaller()
        {
            using var never = new ManualResetEventSlim(false);
            using var gone = new ManualResetEventSlim(false);
            int asked = 0;
            var probe = new CadShareProbe(TimeSpan.MaxValue) { ServerOf = path => "server" };
            probe.Reach = server =>
            {
                if (Interlocked.Increment(ref asked) == 1)
                {
                    // Gives up after the caller did, as Windows does of a server that is gone.
                    gone.Wait(700);
                    return false;
                }

                never.Wait(2000);
                return true;
            };

            Assert.False(probe.Answers("a", 600));
            Thread.Sleep(400);
            Assert.False(probe.Answers("a", CadShareProbe.CommandWait));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Assert.False(probe.Answers("a", CadShareProbe.CommandWait));
            Assert.True(clock.ElapsedMilliseconds < 1500, "Waited " + clock.ElapsedMilliseconds + " ms again.");
            Assert.Equal(2, asked);
        }
    }
}
