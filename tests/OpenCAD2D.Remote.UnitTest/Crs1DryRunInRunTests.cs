using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// A dry run a tool begins inside its run (the request carries the run's number) ends with the run, whichever way the run
    /// ends: a tool that dies must not leave its drawing refusing every save for good. Each owner of a dry run ends only the
    /// levels it began, and a run's close and saves are refused while a dialog (the question "Save changes?") is up.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class Crs1DryRunInRunTests
    {
        /// <summary>A host that says whether a dialog is up, as the window's does while "Save changes?" is asked.</summary>
        private sealed class DialogHost : ICadRemoteHost, ICadRemoteDialogs
        {
            public readonly TestHost Inner = new TestHost();
            public volatile bool DialogUp;

            public bool IsDialogUp => DialogUp;

            public string Title => Inner.Title;

            public IReadOnlyList<CadDocument> Documents => Inner.Documents;

            public CadDocument ActiveDocument => Inner.ActiveDocument;

            public CadDocument Open(string path) => Inner.Open(path);

            public CadDocument New(string template) => Inner.New(template);

            public void Activate(CadDocument document) => Inner.Activate(document);

            public CadCommandSession SessionOf(CadDocument document) => Inner.SessionOf(document);

            public void Type(CadDocument document, string line) => Inner.Type(document, line);

            public void Save(CadDocument document) => Inner.Save(document);

            public void SaveAs(CadDocument document, string path, string version) =>
                Inner.SaveAs(document, path, version);

            public void Close(CadDocument document) => Inner.Close(document);
        }

        private static CadDocument Drawing(string name) =>
            CadDocument.From(new GeometryHelper.Dxf.DxfDatabase("AC1027"), name);

        private sealed class Scene : IDisposable
        {
            private readonly Harness _harness = new Harness();
            private readonly CadRemoteServer _tools;
            private readonly string _token;
            public readonly DialogHost Host = new DialogHost();
            public readonly CadDocument Document;
            public readonly CadCommandSession Session;
            public CadRemoteToolRun Run;
            public CadRemoteDocument Drawing;
            public CadRemoteRun Joined;
            public CadApplication Client;

            public Scene()
            {
                Document = Host.Inner.Add(Crs1DryRunInRunTests.Drawing("A-101.dxf"));
                Session = Host.SessionOf(Document);
                _tools = new CadRemoteServer(
                    Host,
                    new InlineDispatcher(Host.Inner.Gate),
                    Guid.NewGuid().ToString("N").Substring(0, 8),
                    true
                );
                _tools.Start();
                _token = _tools.IssueToken();
                CadCommand command = _tools.CreateRunCommand("STAIRSPY", false, _token, run => Run = run);
                Assert.True(Host.Inner.OnAppThread(() => Session.Begin(command)));
                Client = _harness.ConnectTool(_tools, _token);
                Joined = Client.JoinRun(Run.Id);
                Drawing = Client.Documents.First();
            }

            /// <summary>The drawing as a second connection of the tools channel sees it, one that is in no run.</summary>
            public CadRemoteDocument Plain() => _harness.ConnectTool(_tools, _token).Documents.First();

            public T OnApp<T>(Func<T> function) => Host.Inner.OnAppThread(function);

            public void OnApp(Action action) => Host.Inner.OnAppThread(action);

            /// <summary>Waits, up to ten seconds, for the server to finish what it does when a client goes away.</summary>
            public void WaitUntil(Func<bool> done)
            {
                DateTime end = DateTime.UtcNow.AddSeconds(10);

                while (!done() && DateTime.UtcNow < end)
                {
                    System.Threading.Thread.Sleep(20);
                }
            }

            public void Dispose()
            {
                _harness.Dispose();
                _tools.Dispose();
            }
        }

        [Fact]
        public void ADryRunBegunInsideARun_EndsWhenTheRunIsCancelled()
        {
            using (var scene = new Scene())
            {
                scene.Drawing.BeginDryRun();
                Assert.True(scene.OnApp(() => scene.Document.IsDryRun));

                scene.OnApp(() => scene.Run.Cancel());

                Assert.True(scene.Run.IsEnded);
                Assert.False(scene.OnApp(() => scene.Document.IsDryRun));
            }
        }

        [Fact]
        public void ADryRunBegunInsideARun_EndsWhenTheCommandEndsWithTheDryRunStillOpen()
        {
            using (var scene = new Scene())
            {
                scene.Drawing.BeginDryRun();
                scene.Drawing.BeginDryRun();
                Assert.True(scene.OnApp(() => scene.Document.IsDryRun));

                scene.OnApp(() => scene.Session.Escape());

                Assert.False(scene.OnApp(() => scene.Document.IsDryRun));
            }
        }

        [Fact]
        public void ADryRunTheToolEnds_IsNotEndedASecondTimeWithTheRun()
        {
            using (var scene = new Scene())
            {
                scene.OnApp(() => scene.Document.BeginDryRun());
                scene.Drawing.BeginDryRun();
                scene.Drawing.EndDryRun();

                scene.OnApp(() => scene.Run.Cancel());

                // The one an outer scope holds is still held: the run ended only its own.
                Assert.True(scene.OnApp(() => scene.Document.IsDryRun));
            }
        }

        [Fact]
        public void ADryRunBegunInsideARun_IsNotEndedByAnEndFromAConnectionOutsideIt()
        {
            using (var scene = new Scene())
            {
                scene.OnApp(() => scene.Document.BeginDryRun());
                scene.Drawing.BeginDryRun();
                scene.Plain().EndDryRun();

                scene.OnApp(() => scene.Run.Cancel());

                // The run ended its own level once; the connection that held none ended nothing; the outer holder's level stays.
                Assert.True(scene.OnApp(() => scene.Document.IsDryRun));
            }
        }

        [Fact]
        public void ADryRunBegunOnAConnection_IsNotEndedByAnEndFromInsideARun()
        {
            using (var scene = new Scene())
            {
                scene.Plain().BeginDryRun();
                Assert.True(scene.OnApp(() => scene.Document.IsDryRun));

                scene.Drawing.EndDryRun();

                Assert.True(scene.OnApp(() => scene.Document.IsDryRun));
            }
        }

        [Fact]
        public void ACloseAndTheSavesOfARun_AreRefusedWhileADialogIsUp_ButItsFeedsAndItsEndAreNot()
        {
            using (var scene = new Scene())
            {
                CadDocument other = scene.Host.Inner.Add(Drawing("B-102.dxf"));
                CadRemoteDocument shown = scene.Client.Documents.First(d => d.Name == "B-102.dxf");
                scene.Host.DialogUp = true;

                CadRemoteException closeRefused = Assert.Throws<CadRemoteException>(() => shown.Close());
                Assert.Contains("a dialog is open", closeRefused.Message);
                Assert.Contains(
                    "a dialog is open",
                    Assert.Throws<CadRemoteException>(() => scene.Drawing.Save()).Message
                );
                Assert.Contains(other, scene.Host.Documents);

                // A line the run writes is not refused, nor is its end.
                scene.Joined.Write("still working");
                scene.Joined.End();
                Assert.True(scene.Run.IsEnded);

                scene.Host.DialogUp = false;
                shown.Close();
                Assert.DoesNotContain(other, scene.Host.Documents);
            }
        }

        [Fact]
        public void OpeningMakingShowingAndCommitting_AreRefusedInARunWhileADialogIsUp_AndWorkAgainAfterIt()
        {
            using (var scene = new Scene())
            {
                CadDocument other = scene.Host.Inner.Add(Drawing("B-102.dxf"));
                scene.Host.Inner.Activate(scene.Document);
                CadRemoteDocument shown = scene.Client.Documents.First(d => d.Name == "B-102.dxf");
                scene.Host.DialogUp = true;
                int count = scene.Host.Documents.Count;
                scene.Drawing.Insert(new GeometryHelper.Dxf.DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));

                Assert.Contains(
                    "a dialog is open",
                    Assert.Throws<CadRemoteException>(() => scene.Client.Open("C-103.dxf")).Message
                );
                Assert.Contains(
                    "a dialog is open",
                    Assert.Throws<CadRemoteException>(() => scene.Client.New()).Message
                );
                Assert.Contains("a dialog is open", Assert.Throws<CadRemoteException>(() => shown.Activate()).Message);
                Assert.Contains(
                    "a dialog is open",
                    Assert.Throws<CadRemoteException>(() => scene.Drawing.CommitChanges()).Message
                );
                Assert.Equal(count, scene.Host.Documents.Count);
                Assert.False(ReferenceEquals(scene.Host.ActiveDocument, other));
                Assert.Empty(
                    scene.OnApp(() => scene.Document.Database.ModelSpace.OfType<GeometryHelper.Dxf.DxfLine>().ToList())
                );

                // The writes and the end of the run are not refused.
                scene.Joined.Write("still working");

                scene.Host.DialogUp = false;
                shown.Activate();
                scene.Drawing.Insert(new GeometryHelper.Dxf.DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
                Assert.True(ReferenceEquals(scene.Host.ActiveDocument, other));
                scene.Drawing.CommitChanges();
                Assert.Single(
                    scene.OnApp(() => scene.Document.Database.ModelSpace.OfType<GeometryHelper.Dxf.DxfLine>().ToList())
                );
            }
        }

        [Fact]
        public void AnUndoGroupBegunInsideARunOnAnotherDrawing_IsClosedWhenTheToolsConnectionGoesAway()
        {
            using (var scene = new Scene())
            {
                CadDocument other = scene.Host.Inner.Add(Drawing("B-102.dxf"));
                CadRemoteDocument shown = scene.Client.Documents.First(d => d.Name == "B-102.dxf");

                // The run's own drawing is busy with the run's command; another drawing is not.
                shown.BeginUndoGroup();
                Assert.True(scene.OnApp(() => other.IsUndoGroupOpen));

                scene.Client.Dispose();

                scene.WaitUntil(() => !scene.OnApp(() => other.IsUndoGroupOpen));
                Assert.False(scene.OnApp(() => other.IsUndoGroupOpen));
            }
        }
    }
}
