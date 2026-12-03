using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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

        [Fact]
        [Trait("Category", "Timing")]
        public void AServerStoppedWhileAClientsThreadIsInADispatchThatNeverRuns_ReturnsAtOnce_AndHasItsPipeNameFree()
        {
            // A thread waiting for the drawings' thread, which is the one that stops the server (a pick or a command being polled, a
            // request in flight as the app closes), has nothing pending on its pipe: Stop must not wait for it.
            using (var harness = new Harness())
            {
                var host = new TestHost();
                var dispatcher = new StuckDispatcher();
                var server = new CadRemoteServer(host, dispatcher, harness.Folder, "again4");
                server.Start();
                var client = new Thread(() =>
                {
                    try
                    {
                        using (var app = new CadApplication(harness.Folder))
                        {
                            Assert.NotNull(app.Documents);
                        }
                    }
                    catch (CadRemoteException) { }
                    catch (IOException) { }
                })
                {
                    IsBackground = true,
                };
                client.Start();

                try
                {
                    Assert.True(dispatcher.Entered.Wait(10000), "No request reached the dispatcher.");

                    var watch = Stopwatch.StartNew();
                    server.Stop();
                    watch.Stop();

                    Assert.True(watch.ElapsedMilliseconds < 1000, "Stop took " + watch.ElapsedMilliseconds + " ms.");
                    CadRemotePipe.Create(server.PipeName, true).Dispose();
                }
                finally
                {
                    dispatcher.Release.Set();
                    client.Join(10000);
                }
            }
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void AServerStoppedAsSoonAsItsFirstClientIsServed_OnABusyMachine_DoesNotWaitToWakeItsListener()
        {
            // The listener makes the pipe for the next client after it has handed the first one to its thread. A Stop that comes
            // before that finds no instance of the name to connect to, and a wake-up connection that waits for one waits its whole
            // timeout: with every core busy this was the order in nearly every round (a Stop of 1000 ms against about 20 ms).
            long slowest = 0;
            bool done = false;

            try
            {
                for (int busy = 0; busy < Environment.ProcessorCount * 2; busy++)
                {
                    new Thread(() =>
                    {
                        while (!Volatile.Read(ref done)) { }
                    })
                    {
                        IsBackground = true,
                    }.Start();
                }

                using (var harness = new Harness())
                {
                    var host = new TestHost();

                    for (int i = 0; i < 20; i++)
                    {
                        var dispatcher = new StuckDispatcher();
                        var server = new CadRemoteServer(host, dispatcher, harness.Folder, "again5");
                        server.Start();
                        var client = new Thread(() =>
                        {
                            try
                            {
                                using (var app = new CadApplication(harness.Folder))
                                {
                                    Assert.NotNull(app.Documents);
                                }
                            }
                            catch (CadRemoteException) { }
                            catch (IOException) { }
                        })
                        {
                            IsBackground = true,
                        };
                        client.Start();

                        try
                        {
                            Assert.True(dispatcher.Entered.Wait(10000), "No request reached the dispatcher.");

                            var watch = Stopwatch.StartNew();
                            server.Stop();
                            watch.Stop();
                            slowest = Math.Max(slowest, watch.ElapsedMilliseconds);
                        }
                        finally
                        {
                            dispatcher.Release.Set();
                            client.Join(10000);
                        }
                    }
                }
            }
            finally
            {
                Volatile.Write(ref done, true);
            }

            Assert.True(slowest < 500, "The slowest Stop took " + slowest + " ms.");
        }

        /// <summary>A dispatcher whose drawings' thread is busy for good: it takes the work and never runs it, until released.</summary>
        private sealed class StuckDispatcher : ICadRemoteDispatcher
        {
            public ManualResetEventSlim Entered { get; } = new ManualResetEventSlim();

            public ManualResetEventSlim Release { get; } = new ManualResetEventSlim();

            public void Invoke(Action action)
            {
                Entered.Set();
                Release.Wait();
            }
        }
    }
}
