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
        public void AServerStoppedAsAClientsThreadLeaves_HasItsPipeNameFree()
        {
            using (var harness = new Harness())
            using (var left = new ManualResetEventSlim(false))
            using (var go = new ManualResetEventSlim(false))
            {
                var host = new TestHost();
                var server = new CadRemoteServer(host, new InlineDispatcher(host.Gate), harness.Folder, "again4");

                // The thread held where Stop no longer finds it: it has nothing left that may keep the name.
                server.ConnectionLeft = () =>
                {
                    left.Set();
                    go.Wait(RemoteChannelTests.WaitTimeoutMs);
                };
                server.Start();

                try
                {
                    using (var app = new CadApplication(harness.Folder))
                    {
                        Assert.NotNull(app.Documents);
                    }

                    Assert.True(left.Wait(RemoteChannelTests.WaitTimeoutMs), "The client's thread did not leave.");
                    server.Stop();
                    CadRemotePipe.Create(server.PipeName, true).Dispose();
                }
                finally
                {
                    server.ConnectionLeft = null;
                    go.Set();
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

                    var clientThreads = new List<Thread>();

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

                            // Wait until the server's thread for this client has answered and entered Receive.
                            Assert.True(
                                RemoteChannelTests.WaitUntil(server.HasClientInRead),
                                "The client thread did not enter Receive before Stop."
                            );
                            Thread[] threads = server.SnapshotClientThreads();
                            Assert.NotEmpty(threads);
                            clientThreads.AddRange(threads);
                            server.Stop();

                            // The first instance of the name can be made at once, with the client still holding its end.
                            CadRemotePipe.Create(server.PipeName, true).Dispose();
                        }
                    }

                    // Wait for every client thread to exit Serve so any failure log would already be written.
                    foreach (Thread thread in clientThreads)
                    {
                        Assert.True(
                            thread.Join(RemoteChannelTests.WaitTimeoutMs),
                            "A client thread did not exit after Stop."
                        );
                    }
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
                long took = StopWithAClientInAStuckDispatch(harness, new TestHost(), "again4");

                Assert.True(took < 1000, "Stop took " + took + " ms.");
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
                for (int busy = 0; busy < Environment.ProcessorCount; busy++)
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

                    for (int i = 0; i < 3; i++)
                    {
                        slowest = Math.Max(slowest, StopWithAClientInAStuckDispatch(harness, host, "again5"));
                    }
                }
            }
            finally
            {
                Volatile.Write(ref done, true);
            }

            Assert.True(slowest < 500, "The slowest Stop took " + slowest + " ms.");
        }

        /// <summary>
        /// Starts a server whose dispatcher never runs what it is given, has a client's thread send it a request, stops the server
        /// once the request is in the dispatcher and checks that the pipe name is free. Returns how long Stop took, in milliseconds.
        /// </summary>
        private static long StopWithAClientInAStuckDispatch(Harness harness, TestHost host, string name)
        {
            var dispatcher = new StuckDispatcher();
            var server = new CadRemoteServer(host, dispatcher, harness.Folder, name);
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

                CadRemotePipe.Create(server.PipeName, true).Dispose();
                return watch.ElapsedMilliseconds;
            }
            finally
            {
                dispatcher.Release.Set();
                client.Join(10000);
            }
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
