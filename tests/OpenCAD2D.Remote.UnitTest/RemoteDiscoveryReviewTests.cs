using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>Finding the running apps when an instance file is stale, and when an app is busy.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class RemoteDiscoveryReviewTests
    {
        [Fact]
        public void TheFileOfAProcessWindowsDoesNotLetUsLookAt_IsNotListedAndDoesNotThrow()
        {
            using (var harness = new Harness())
            {
                // Process 4 is System: it is there on every Windows and cannot be opened by an ordinary user.
                string system = Path.Combine(harness.Folder, "4.json");
                File.WriteAllText(system, "{\"protocol\":1,\"processId\":4,\"pipe\":\"OpenCAD2D.4\"}");
                harness.Serve(new TestHost());

                CadRunningApp app = Assert.Single(CadApplication.GetRunning(harness.Folder));

                Assert.Equal(Process.GetCurrentProcess().Id, app.ProcessId);
                using (CadApplication connected = harness.Connect())
                {
                    Assert.Equal(app.ProcessId, connected.Running.ProcessId);
                }
            }
        }

        [Fact]
        public void TheFileOfAProcessIdAnotherProgramTookSince_IsIgnoredAndRemoved()
        {
            using (var harness = new Harness())
            {
                // This process stands for the program that has the id now: it started long after the file was written.
                int processId = Process.GetCurrentProcess().Id;
                string stale = Path.Combine(harness.Folder, processId + ".old.json");
                new RemoteInstance
                {
                    ProcessId = processId,
                    Title = "reused",
                    LastActivated = DateTime.UtcNow,
                    Pipe = "OpenCAD2D." + processId + ".old",
                    FilePath = stale,
                }.Write();
                File.SetLastWriteTimeUtc(stale, Process.GetCurrentProcess().StartTime.ToUniversalTime().AddDays(-3));
                harness.Serve(new TestHost());

                CadRunningApp app = Assert.Single(CadApplication.GetRunning(harness.Folder));

                Assert.NotEqual("reused", app.Title);
                Assert.False(File.Exists(stale));
            }
        }

        [Fact]
        public void TheFileThatSaysWhenItsProcessStarted_IsTakenForTheProcessOnlyIfItStartedThen()
        {
            using (var harness = new Harness())
            {
                // The file was written just now, so the write-time rule of an older file would take it for the app; it says the
                // process started a day before this one did, and so it is another program that has the id now.
                Process self = Process.GetCurrentProcess();
                string reused = Path.Combine(harness.Folder, self.Id + ".said.json");
                new RemoteInstance
                {
                    ProcessId = self.Id,
                    Title = "reused",
                    LastActivated = DateTime.UtcNow,
                    ProcessStarted = self.StartTime.ToUniversalTime().AddDays(-1),
                    Pipe = "OpenCAD2D." + self.Id + ".said",
                    FilePath = reused,
                }.Write();
                harness.Serve(new TestHost());

                CadRunningApp app = Assert.Single(CadApplication.GetRunning(harness.Folder));

                Assert.NotEqual("reused", app.Title);
                Assert.False(File.Exists(reused));
            }
        }

        [Fact]
        public void AServersFile_SaysWhenItsProcessStarted_AndIsListedForIt()
        {
            using (var harness = new Harness())
            {
                CadRemoteServer server = harness.Serve(new TestHost());

                RemoteInstance announced = Assert.Single(RemoteInstance.ReadAll(harness.Folder));

                Assert.NotEqual(DateTime.MinValue, announced.ProcessStarted);
                Assert.True(
                    Math.Abs(
                        (
                            announced.ProcessStarted - Process.GetCurrentProcess().StartTime.ToUniversalTime()
                        ).TotalSeconds
                    ) < 2
                );
                Assert.Equal(server.PipeName, announced.Pipe);
            }
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void AnAppBusyWithALongCommand_IsListedWithNoDrawingsWithinAboutTwoSeconds()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost { Title = "busy" };
                host.Add(CadDocumentOf("A-101.dxf"));
                harness.Serve(host);
                var held = new ManualResetEventSlim();
                var release = new ManualResetEventSlim();
                var window = new Thread(() =>
                {
                    host.OnAppThread(() =>
                    {
                        held.Set();
                        release.Wait(TimeSpan.FromSeconds(15));
                    });
                });
                window.Start();

                try
                {
                    Assert.True(held.Wait(TimeSpan.FromSeconds(10)));
                    var clock = Stopwatch.StartNew();

                    CadRunningApp app = Assert.Single(CadApplication.GetRunning(harness.Folder));

                    Assert.True(clock.Elapsed < TimeSpan.FromSeconds(4), "it waited " + clock.Elapsed);
                    Assert.Equal("busy", app.Title);
                    Assert.Empty(app.Drawings);
                }
                finally
                {
                    release.Set();
                    window.Join();
                }

                // Once the app is free again it is listed with its drawings.
                Assert.Equal(
                    "A-101.dxf",
                    Assert.Single(Assert.Single(CadApplication.GetRunning(harness.Folder)).Drawings)
                );
            }
        }

        private static CadDocument CadDocumentOf(string name) => CadDocument.From(new DxfDatabase("AC1027"), name);
    }
}
