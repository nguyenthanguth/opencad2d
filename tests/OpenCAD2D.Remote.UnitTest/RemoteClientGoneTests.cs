using System;
using System.IO.Pipes;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>A client that goes away while the app works for it stops the work.</summary>
    public class RemoteClientGoneTests
    {
        // Holds the work of the server until the test has closed its client.
        private sealed class HeldDispatcher : ICadRemoteDispatcher
        {
            private readonly InlineDispatcher _inner;

            public HeldDispatcher(object gate) => _inner = new InlineDispatcher(gate);

            public ManualResetEventSlim Gone { get; set; }

            public ManualResetEventSlim Asked { get; } = new ManualResetEventSlim();

            public ManualResetEventSlim Done { get; } = new ManualResetEventSlim();

            public void Invoke(Action action)
            {
                ManualResetEventSlim gone = Gone;

                if (gone == null)
                {
                    _inner.Invoke(action);
                    return;
                }

                Asked.Set();
                Assert.True(gone.Wait(TimeSpan.FromSeconds(30)));

                try
                {
                    _inner.Invoke(action);
                }
                finally
                {
                    Done.Set();
                }
            }
        }

        [Theory]
        [InlineData("audit", null)]
        [InlineData("command", "AUDIT Y\n")]
        public void TheWorkOfAClientThatWentAway_Stops(string op, string text)
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                var database = new DxfDatabase("AC1027");

                for (int i = 0; i < 2000; i++)
                {
                    database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0)));
                }

                CadDocument document = host.Add(CadDocument.From(database, "A-101.dxf"));
                var dispatcher = new HeldDispatcher(host.Gate);
                CadRemoteServer server = harness.Serve(host, dispatcher);
                long id = harness.Connect().Documents.Single().Id;
                CadCommandSession session = host.SessionOf(document);
                int now = 0;
                session.Progress.Clock = () => now += 100;
                int cancels = session.Progress.Cancels;
                var gone = new ManualResetEventSlim();

                using (var pipe = new NamedPipeClientStream(".", server.PipeName, PipeDirection.InOut))
                {
                    pipe.Connect(30000);
                    dispatcher.Gone = gone;
                    var request = new JsonObject().Set("id", 1L).Set("op", op).Set("doc", id);

                    if (text != null)
                    {
                        request.Set("text", text).Set("timeout", 0L);
                    }

                    RemoteFrames.Write(pipe, request);

                    // A client gone before the server took it is passed over, its request never read: no work to stop.
                    Assert.True(dispatcher.Asked.Wait(TimeSpan.FromSeconds(60)));
                }

                gone.Set();
                Assert.True(dispatcher.Done.Wait(TimeSpan.FromSeconds(60)));
                Assert.Equal(cancels + 1, session.Progress.Cancels);
                Assert.False(session.Progress.IsBusy);
                Assert.False(document.CanUndo);
            }
        }

        // Another client going changes nothing for one that is there, however long it waits for its answer.
        [Fact]
        public void TheWorkOfAClientThatIsThere_IsDone_ThoughItWaitsAndAnotherGoes()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                var database = new DxfDatabase("AC1027");

                for (int i = 0; i < 2000; i++)
                {
                    database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0)));
                }

                CadDocument document = host.Add(CadDocument.From(database, "A-101.dxf"));
                var dispatcher = new HeldDispatcher(host.Gate);
                CadRemoteServer server = harness.Serve(host, dispatcher);
                long id = harness.Connect().Documents.Single().Id;
                CadCommandSession session = host.SessionOf(document);
                int now = 0;
                session.Progress.Clock = () => now += 100;
                int cancels = session.Progress.Cancels;
                var release = new ManualResetEventSlim();

                using (var stays = new NamedPipeClientStream(".", server.PipeName, PipeDirection.InOut))
                {
                    stays.Connect(30000);
                    var goes = new NamedPipeClientStream(".", server.PipeName, PipeDirection.InOut);
                    goes.Connect(30000);
                    dispatcher.Gone = release;
                    RemoteFrames.Write(stays, new JsonObject().Set("id", 1L).Set("op", "audit").Set("doc", id));
                    RemoteFrames.Write(goes, new JsonObject().Set("id", 2L).Set("op", "documents"));
                    goes.Dispose();

                    // The client that stays is slow to read: the answer waits for it.
                    Thread.Sleep(200);
                    release.Set();
                    JsonObject answer = RemoteFrames.Read(stays);

                    Assert.True(answer.GetBool("ok"), answer.ToString());
                    Assert.Equal(cancels, session.Progress.Cancels);
                }
            }
        }
    }
}
