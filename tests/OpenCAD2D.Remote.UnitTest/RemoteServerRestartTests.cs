using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using GeometryHelper;
using GeometryHelper.Enums;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// A server stopped and started again under one name, as turning "Allow other programs to connect" off and on does in the app:
    /// the pipe of the first is gone when its <c>Stop</c> returns, so the second can make the first instance of that name.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class RemoteServerRestartTests
    {
        [Fact]
        public void AServerStoppedWithAClientOnItAndStartedAgainUnderOneName_AHundredTimes_NeverFindsItsPipeStillThere()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();

                for (int i = 0; i < 100; i++)
                {
                    var server = new CadRemoteServer(host, new InlineDispatcher(host.Gate), harness.Folder, "again");
                    server.Start();

                    // The client is still connected when the server stops, as the app's tools and programs are when it is turned off.
                    using (var app = new CadApplication(harness.Folder))
                    {
                        Assert.NotNull(app.Documents);
                        server.Stop();
                    }
                }
            }
        }

        [Fact]
        public void AServerStoppedWhileItsClientsThreadIsSurelyInARead_HasItsPipeNameFreeAtOnce_AndLogsNoFailure()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                var lines = new List<string>();
                Action<GeometryHelperLogLevel, string, Exception> before = GeometryHelperLog.Writer;

                try
                {
                    GeometryHelperLog.Writer = (level, text, exception) =>
                    {
                        lock (lines)
                        {
                            lines.Add(level + " " + text);
                        }
                    };

                    for (int i = 0; i < 5; i++)
                    {
                        var server = new CadRemoteServer(
                            host,
                            new InlineDispatcher(host.Gate),
                            harness.Folder,
                            "again2"
                        );
                        server.Start();

                        using (var app = new CadApplication(harness.Folder))
                        {
                            Assert.NotNull(app.Documents);

                            // The server's thread for this client has answered and is waiting for the next request.
                            Thread.Sleep(150);
                            server.Stop();

                            // The first instance of the name can be made at once, with the client still holding its end.
                            CadRemotePipe.Create(server.PipeName, true).Dispose();
                        }
                    }

                    // The threads of the clients end on their own after Stop: a read cancelled by it is the way they end, not a failure.
                    Thread.Sleep(300);
                }
                finally
                {
                    GeometryHelperLog.Writer = before;
                }

                lock (lines)
                {
                    Assert.DoesNotContain(lines, line => line.Contains("connection failed"));
                }
            }
        }

        [Fact]
        public void AServerStoppedAndStartedAgainUnderOneName_OnOneCoreWithTheTestAheadOfEveryClientThread_NeverFindsItsPipeStillThere()
        {
            // With one core and the test's thread ahead of all others, a client's thread that Stop has cancelled does not run until
            // the test's thread waits: a Stop that returns without waiting for it leaves the pipe in the thread's read, and the
            // next server cannot make the first instance of the name. Under load on a busy machine the same happens by chance.
            Process process = Process.GetCurrentProcess();
            IntPtr affinity = process.ProcessorAffinity;
            ThreadPriority priority = Thread.CurrentThread.Priority;

            try
            {
                long one = (long)affinity & -(long)affinity;
                process.ProcessorAffinity = new IntPtr(one);
                Thread.CurrentThread.Priority = ThreadPriority.Highest;

                using (var harness = new Harness())
                {
                    var host = new TestHost();

                    for (int i = 0; i < 100; i++)
                    {
                        var server = new CadRemoteServer(
                            host,
                            new InlineDispatcher(host.Gate),
                            harness.Folder,
                            "again3"
                        );
                        server.Start();

                        using (var app = new CadApplication(harness.Folder))
                        {
                            Assert.NotNull(app.Documents);
                            server.Stop();

                            // The first instance of the name can be made at once, with the client still holding its end.
                            CadRemotePipe.Create(server.PipeName, true).Dispose();
                        }
                    }
                }
            }
            finally
            {
                Thread.CurrentThread.Priority = priority;
                process.ProcessorAffinity = affinity;
            }
        }
    }
}
