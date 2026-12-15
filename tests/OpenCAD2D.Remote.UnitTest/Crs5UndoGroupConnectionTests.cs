using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// A group of undo steps a client opens over Remote ends when that client's connection goes away, however it goes: a program
    /// killed in the middle of its work must not leave every later edit of the drawing joined to its group, taken back by one U.
    /// A group is ended only by the connection that holds it: a group begun after it by another is not.
    /// </summary>
    public class Crs5UndoGroupConnectionTests
    {
        private sealed class Scene : IDisposable
        {
            private readonly Harness _harness = new Harness();
            public readonly TestHost Host = new TestHost();
            public readonly CadDocument Document;
            private readonly CadRemoteServer _server;

            public Scene()
            {
                var db = new DxfDatabase("AC1027");
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
                Document = Host.Add(CadDocument.From(db, "A-101.dxf"));
                _server = _harness.Serve(Host);
            }

            /// <summary>A new client of the app, and its view of the drawing.</summary>
            public (CadApplication App, CadRemoteDocument Remote) Client()
            {
                CadApplication app = _harness.Connect();
                return (app, app.Documents.Single());
            }

            public bool IsGroupOpen => Host.OnAppThread(() => Document.IsUndoGroupOpen);

            public int LineCount =>
                Host.OnAppThread(() => Document.Database.ModelSpace.OfType<DxfLine>().Count(l => !l.IsErased));

            /// <summary>Waits until the server has let go of every client but <paramref name="left"/>: it takes a connection off its list after it has ended what the client held.</summary>
            public void WaitForClients(int left)
            {
                WaitUntil(() => _server.ConnectionCount <= left);
                Assert.Equal(left, _server.ConnectionCount);
            }

            /// <summary>Waits for the server to see a connection leave: its thread ends the connection some moments after the client lets go.</summary>
            public void WaitUntil(Func<bool> done)
            {
                Stopwatch clock = Stopwatch.StartNew();

                while (!done() && clock.Elapsed < TimeSpan.FromSeconds(10))
                {
                    Thread.Sleep(20);
                }
            }

            public void Dispose() => _harness.Dispose();
        }

        private static void AddLine(CadRemoteDocument remote, double y)
        {
            remote.Insert(new DxfLine(new GeoPoint3(0, y, 0), new GeoPoint3(10, y, 0)));
            remote.CommitChanges();
        }

        [Fact]
        public void AGroupOfAClientThatDisconnects_IsClosed_AndTheNextEditIsItsOwnUndoStep()
        {
            using (var scene = new Scene())
            {
                var a = scene.Client();
                a.Remote.BeginUndoGroup();
                AddLine(a.Remote, 20);
                Assert.True(scene.IsGroupOpen);

                a.App.Dispose();
                scene.WaitUntil(() => !scene.IsGroupOpen);
                scene.WaitForClients(0);
                Assert.False(scene.IsGroupOpen);

                var b = scene.Client();
                AddLine(b.Remote, 30);
                Assert.Equal(3, scene.LineCount);

                // The edit of B is a step of its own: one U takes it back and leaves the line A made.
                Assert.True(b.Remote.Undo().Done);
                Assert.Equal(2, scene.LineCount);
            }
        }

        [Fact]
        public void AGroupTheClientEnds_IsNotEndedAgainWhenItDisconnects()
        {
            using (var scene = new Scene())
            {
                var a = scene.Client();
                a.Remote.BeginUndoGroup();
                AddLine(a.Remote, 20);
                a.Remote.EndUndoGroup();

                var b = scene.Client();
                b.Remote.BeginUndoGroup();

                a.App.Dispose();
                scene.WaitForClients(1);

                // The group of B is B's: A ended its own and holds nothing.
                Assert.True(scene.IsGroupOpen);
            }
        }

        [Fact]
        public void AGroupBegunByAnotherClientAfterOurs_IsNotClosedWhenOursDisconnects()
        {
            using (var scene = new Scene())
            {
                var a = scene.Client();
                a.Remote.BeginUndoGroup();
                var b = scene.Client();
                b.Remote.BeginUndoGroup();

                a.App.Dispose();
                scene.WaitForClients(1);

                // A begin closes the open group first, as UNDO BEgin does: the group open now is B's.
                Assert.True(scene.IsGroupOpen);

                b.App.Dispose();
                scene.WaitUntil(() => !scene.IsGroupOpen);
                Assert.False(scene.IsGroupOpen);
            }
        }
    }
}
