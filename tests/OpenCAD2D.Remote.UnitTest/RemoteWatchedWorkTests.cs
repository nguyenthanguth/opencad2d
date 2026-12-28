using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// A call watched by a second connection: the app's percent comes back while it does the work, and a cancel stops it.
    /// The work is slowed by the host's look for Esc, so that it is still going when it is asked about.
    /// </summary>
    public class RemoteWatchedWorkTests
    {
        private sealed class Heard : IProgress<double>
        {
            private readonly Action<double> _told;

            public Heard(Action<double> told) => _told = told;

            public void Report(double value) => _told(value);
        }

        private static (CadDocument, CadCommandSession) Lines(TestHost host)
        {
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < 20000; i++)
            {
                database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0)));
            }

            CadDocument document = host.Add(CadDocument.From(database, "A-101.dxf"));
            CadCommandSession session = host.SessionOf(document);
            int now = 0;
            int looks = 0;
            session.Progress.Clock = () => now += 100;
            session.Progress.CancelPoll = () =>
            {
                if (Interlocked.Increment(ref looks) <= 20)
                {
                    Thread.Sleep(100);
                }

                return false;
            };
            return (document, session);
        }

        [Fact]
        public void AnAuditCommandCancelled_IsStoppedInTheApp_AndMakesNoStep()
        {
            using (var harness = new Harness())
            using (var cancel = new CancellationTokenSource())
            {
                var host = new TestHost();
                (CadDocument document, _) = Lines(host);
                harness.Serve(host);
                CadApplication app = harness.Connect();
                CadRemoteDocument drawing = app.Documents.Single();
                var told = new List<double>();

                Assert.ThrowsAny<OperationCanceledException>(() =>
                    app.Watched(
                        () => drawing.SendCommand("AUDIT\nY\n"),
                        new Heard(v =>
                        {
                            told.Add(v);
                            cancel.Cancel();
                        }),
                        cancel.Token
                    )
                );

                Assert.NotEmpty(told);
                Assert.All(told, v => Assert.InRange(v, 0.0, 1.0));
                Assert.False(document.IsModified);
                Assert.Null(document.NextUndo);

                // The next call is no part of the work stopped.
                Assert.Equal(20000, document.Database.ModelSpace.Count());
                Assert.True(drawing.SendCommand("LINE 0,0 1,1\n\n").Completed);
            }
        }

        [Fact]
        public void AnAuditCancelled_IsStoppedInTheApp()
        {
            using (var harness = new Harness())
            using (var cancel = new CancellationTokenSource())
            {
                var host = new TestHost();
                Lines(host);
                harness.Serve(host);
                CadApplication app = harness.Connect();
                CadRemoteDocument drawing = app.Documents.Single();

                Assert.ThrowsAny<OperationCanceledException>(() =>
                    app.Watched(() => drawing.Audit(), new Heard(_ => cancel.Cancel()), cancel.Token)
                );

                Assert.Equal(0, app.Watched(() => drawing.Audit(), null, CancellationToken.None).Found);
            }
        }
    }
}
