using System;
using System.IO;
using System.Linq;
using System.Threading;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// What the app had to say of a server that did not answer reaches the program with the answer of the request. The
    /// share is a folder of the test that the probe is told to take for a server, never a real one.
    /// </summary>
    public sealed class RemoteShareC59Tests : IDisposable
    {
        private readonly ManualResetEventSlim _answer = new ManualResetEventSlim(false);
        private readonly Func<string, string> _serverOf = CadShareProbe.Shared.ServerOf;
        private readonly Func<string, bool> _reach = CadShareProbe.Shared.Reach;

        public void Dispose()
        {
            _answer.Set();
            CadShareProbe.Shared.ServerOf = _serverOf;
            CadShareProbe.Shared.Reach = _reach;
        }

        [Fact]
        public void ACommandThatMeetsASilentShare_SaysSoInLastWarning_AndTheNextRequestDoesNot()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(CadDocument.From(CadTemplate.CreateMetric(), "a.dxf"));
                using var server = new CadRemoteServer(
                    host,
                    new InlineDispatcher(host.Gate),
                    harness.Folder,
                    Guid.NewGuid().ToString("N").Substring(0, 8)
                );
                server.Start();
                CadApplication app = harness.Connect();
                CadRemoteDocument drawing = app.Documents.Single();
                string share = Path.Combine(harness.Folder, "share");
                Directory.CreateDirectory(share);
                Func<string, string> serverOf = _serverOf;
                Func<string, bool> reach = _reach;
                CadShareProbe.Shared.ServerOf = path =>
                    path.StartsWith(share, StringComparison.OrdinalIgnoreCase) ? share : serverOf(path);
                CadShareProbe.Shared.Reach = at =>
                {
                    if (at != share)
                    {
                        return reach(at);
                    }

                    _answer.Wait(60000);
                    return true;
                };

                drawing.SendCommand("PSETUPIN\n" + Path.Combine(share, "sheets.dwg") + "\n");

                Assert.Equal("The server " + share + " has not answered yet.", app.LastWarning);

                _ = app.Documents.Single().Name;

                Assert.Null(app.LastWarning);
            }
        }
    }
}
