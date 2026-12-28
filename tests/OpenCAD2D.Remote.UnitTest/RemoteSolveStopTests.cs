using System;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>A program's edit whose constraints take a solve: stopped by Esc in the app, or cancelled, nothing is changed.</summary>
    public class RemoteSolveStopTests
    {
        private static CadDocument Chain(TestHost host)
        {
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < 60; i++)
            {
                double x = 10.0 * ((i + 1) / 2);
                double y = 10.0 * (i / 2);
                var to = i % 2 == 0 ? new GeoPoint3(x + 10, y, 0) : new GeoPoint3(x, y + 10, 0);
                database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), to));
            }

            CadDocument document = host.Add(CadDocument.From(database, "A-101.dxf"));
            CadCommandSession session = host.SessionOf(document);
            session.Feed("AUTOCONSTRAIN");
            session.Feed("ALL");
            session.Enter();
            Assert.False(session.IsRunning);
            return document;
        }

        private static string Ends(CadDocument document) =>
            string.Join(";", document.ModelSpace.Block.OfType<DxfLine>().Select(l => l.StartPoint + " " + l.EndPoint));

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AMoveStoppedInItsSolve_ChangesNothing(bool cancelled)
        {
            using (var harness = new Harness())
            using (var cancel = new CancellationTokenSource())
            {
                var host = new TestHost();
                CadDocument document = Chain(host);
                harness.Serve(host);
                CadApplication app = harness.Connect();
                CadRemoteDocument drawing = app.Documents.Single();
                CadCommandSession session = host.SessionOf(document);
                string before = Ends(document);
                string undo = document.NextUndo?.Name;
                int now = 0;
                bool solving = false;
                session.Progress.Clock = () => now += 100;
                session.Progress.CancelPoll = () =>
                {
                    solving |= session.Progress.Shown?.Label == "Solving constraints";

                    if (!cancelled)
                    {
                        return true;
                    }

                    // The app's thread cancels the client while it solves, and gives the stop time to reach it.
                    if (!cancel.IsCancellationRequested)
                    {
                        cancel.Cancel();
                        Thread.Sleep(1000);
                    }

                    return false;
                };

                CadRemoteCommandResult Move() => drawing.SendCommand("MOVE\nL\n\n0,0\n3,4\n");

                if (cancelled)
                {
                    Assert.ThrowsAny<OperationCanceledException>(() => app.Watched(Move, null, cancel.Token));
                }
                else
                {
                    Assert.Contains(Move().Output, l => l.EndsWith("*Cancel*", StringComparison.Ordinal));
                }

                Assert.True(solving);
                Assert.Equal(before, Ends(document));
                Assert.Equal(undo, document.NextUndo?.Name);

                session.Progress.CancelPoll = null;
                Move();
                Assert.NotEqual(before, Ends(document));
            }
        }
    }
}
