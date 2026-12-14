using System;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// A dry run a tool begins inside its run (the request carries the run's number) ends with the run, whichever way the run
    /// ends: a tool that dies must not leave its drawing refusing every save for good.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class Crs1DryRunInRunTests
    {
        private sealed class Scene : IDisposable
        {
            private readonly Harness _harness = new Harness();
            public readonly TestHost Host = new TestHost();
            public readonly CadDocument Document;
            public readonly CadCommandSession Session;
            public CadRemoteToolRun Run;
            public CadRemoteDocument Drawing;

            public Scene()
            {
                Document = Host.Add(CadDocument.From(new GeometryHelper.Dxf.DxfDatabase("AC1027"), "A-101.dxf"));
                Session = Host.SessionOf(Document);
                CadRemoteServer tools = _harness.ServeTools(Host);
                string token = tools.IssueToken();
                CadCommand command = tools.CreateRunCommand("STAIRSPY", false, token, run => Run = run);
                Assert.True(Host.OnAppThread(() => Session.Begin(command)));
                CadApplication client = _harness.ConnectTool(tools, token);
                client.JoinRun(Run.Id);
                Drawing = System.Linq.Enumerable.First(client.Documents);
            }

            public void Dispose() => _harness.Dispose();
        }

        [Fact]
        public void ADryRunBegunInsideARun_EndsWhenTheRunIsCancelled()
        {
            using (var scene = new Scene())
            {
                scene.Drawing.BeginDryRun();
                Assert.True(scene.Host.OnAppThread(() => scene.Document.IsDryRun));

                scene.Host.OnAppThread(() => scene.Run.Cancel());

                Assert.True(scene.Run.IsEnded);
                Assert.False(scene.Host.OnAppThread(() => scene.Document.IsDryRun));
            }
        }

        [Fact]
        public void ADryRunBegunInsideARun_EndsWhenTheToolEndsTheRunWithoutEndingIt()
        {
            using (var scene = new Scene())
            {
                scene.Drawing.BeginDryRun();
                scene.Drawing.BeginDryRun();
                Assert.True(scene.Host.OnAppThread(() => scene.Document.IsDryRun));

                scene.Host.OnAppThread(() => scene.Session.Escape());

                Assert.False(scene.Host.OnAppThread(() => scene.Document.IsDryRun));
            }
        }

        [Fact]
        public void ADryRunTheToolEnds_IsNotEndedASecondTimeWithTheRun()
        {
            using (var scene = new Scene())
            {
                scene.Host.OnAppThread(() => scene.Document.BeginDryRun());
                scene.Drawing.BeginDryRun();
                scene.Drawing.EndDryRun();

                scene.Host.OnAppThread(() => scene.Run.Cancel());

                // The one an outer scope holds is still held: the run ended only its own.
                Assert.True(scene.Host.OnAppThread(() => scene.Document.IsDryRun));
            }
        }
    }
}
