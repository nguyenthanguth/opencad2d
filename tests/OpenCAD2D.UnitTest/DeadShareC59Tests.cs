using System;
using System.IO;
using System.Linq;
using System.Threading;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Files the user names and fonts on a share that does not answer, and 50 references on it. The share is a folder of the
    /// test that the probe is told to take for a server, never a real one.
    /// </summary>
    // The probe is one for the whole process: the classes that stand in for its servers run one at a time.
    [Collection("Share probe")]
    public sealed class DeadShareC59Tests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c59s-" + Guid.NewGuid().ToString("N"));
        private readonly string _share;
        private readonly ManualResetEventSlim _answer = new ManualResetEventSlim(false);
        private readonly Func<string, string> _serverOf = CadShareProbe.Shared.ServerOf;
        private readonly Func<string, bool> _reach = CadShareProbe.Shared.Reach;
        private int _asked;

        public DeadShareC59Tests()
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
                path.StartsWith(_share, StringComparison.OrdinalIgnoreCase) ? _share : serverOf(path);
            CadShareProbe.Shared.Reach = server =>
            {
                if (server != _share)
                {
                    return reach(server);
                }

                Interlocked.Increment(ref _asked);
                _answer.Wait(60000);
                return true;
            };
        }

        [Theory]
        [InlineData("-INSERT", "door.dwg")]
        [InlineData("RECOVER", "door.dwg")]
        [InlineData("PSETUPIN", "door.dwg")]
        public void AFileNamedOnASilentShare_IsSaidNotAnswered(string command, string name)
        {
            string file = Path.Combine(_share, name);
            CadDocument.From(CadTemplate.CreateMetric(), "door").SaveAs(file);
            CadCommandSession session = Session(Blank());
            Silence();

            Run(session, command);
            Run(session, file);

            Assert.Contains(session.History, h =>
                h.ToString().Contains("The server " + _share + " has not answered yet.")
            );
            session.Escape();
        }

        [Fact]
        public void AFontOnASilentShare_IsNotWaitedFor_AndIsFoundOnceItAnswers()
        {
            string font = Path.Combine(_share, "office.shx");
            File.WriteAllText(font, "x");
            var fonts = new CadFonts(new[] { _share }, CadFonts.BuiltInName, null);
            Silence();

            Assert.Null(fonts.Locate("office", null));
            Assert.Null(fonts.Locate(font, null));
            Assert.Equal(1, _asked);

            // The server answers: the same question is asked again, not answered by what was not found before. The answer comes on a
            // thread of its own, a moment after it is given.
            _answer.Set();
            Assert.True(SpinWait.SpinUntil(() => fonts.Locate("office", null) == font, 10000));
            Assert.Equal(font, fonts.Locate(font, null));
        }

        [Fact]
        public void FiftyReferencesOnASilentShare_AreWaitedForOnce()
        {
            CadDocument document = Blank();
            Silence();

            for (int i = 0; i < 50; i++)
            {
                Assert.Null(document.Xrefs.Locate(Path.Combine(_share, "ref" + i + ".dwg"), null));
            }

            Assert.Equal(1, _asked);
        }
    }
}
