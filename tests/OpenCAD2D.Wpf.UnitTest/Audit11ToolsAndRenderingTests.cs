using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Plugins;
using OpenCAD2D.Remote;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for audit11 Tools and Rendering findings (#7, #8, #23, #34, #37, #60).
    /// </summary>
    public sealed class Audit11ToolsAndRenderingTests : IDisposable
    {
        private readonly string _root;

        public Audit11ToolsAndRenderingTests()
        {
            _root = Path.Combine(Path.GetTempPath(), "OpenCAD2D.Audit11", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_root, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // ---- #8: CadToolSnaps queue race and dropped unsent lines

        [Fact]
        public void ToolSnaps_ProcessStartedRacingWithFailedSend_StillDeliversQuestion()
        {
            var delivered = new List<string>();
            var posted = new Queue<Action>();
            int starts = 0;
            bool firstSend = true;
            CadToolSnaps snaps = null;

            snaps = new CadToolSnaps(
                "Circles",
                line =>
                {
                    if (firstSend)
                    {
                        firstSend = false;
                        // Simulates Make() finishing and calling ProcessStarted() right after SendToProcess saw _live == null.
                        snaps.ProcessStarted();
                        return false;
                    }

                    delivered.Add(line);
                    return true;
                },
                posted.Enqueue,
                () => starts++,
                _ => { }
            );

            var database = new DxfDatabase("AC1027");
            var circle = new DxfCircle(new GeoPoint3(100, 100, 0), GeoVector3.ZAxis, 25);
            database.ModelSpace.AppendEntity(circle);
            CadDocument document = CadDocument.From(database, "race.dxf");
            CadPluginSnapEntry entry = FakeToolLink.Entry();
            var custom = new CadCustomSnap(entry.Name, entry.Keyword, snaps.FinderOf(entry)) { IsOnByDefault = true };

            custom.Finder(new CadSnapRequest(document, circle, circle.Handle, new GeoPoint2(100, 125), 10.0, null));

            while (posted.Count > 0)
            {
                posted.Dequeue()();
            }

            Assert.Single(delivered);
        }

        [Fact]
        public void ToolSnaps_ProcessStartedFailingOnFirstLine_KeepsRemainingUnsentLines()
        {
            var delivered = new List<string>();
            var posted = new Queue<Action>();
            bool connected = false;
            var snaps = new CadToolSnaps(
                "Circles",
                line =>
                {
                    if (!connected)
                    {
                        return false;
                    }

                    delivered.Add(line);
                    return true;
                },
                posted.Enqueue,
                () => { },
                _ => { }
            );

            var database = new DxfDatabase("AC1027");
            var first = new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 10);
            var second = new DxfCircle(new GeoPoint3(100, 0, 0), GeoVector3.ZAxis, 10);
            database.ModelSpace.AppendEntity(first);
            database.ModelSpace.AppendEntity(second);
            CadDocument document = CadDocument.From(database, "queue.dxf");
            CadPluginSnapEntry entry = FakeToolLink.Entry();
            var custom = new CadCustomSnap(entry.Name, entry.Keyword, snaps.FinderOf(entry)) { IsOnByDefault = true };

            // Two separate flushed batches queued while the process is not connected.
            custom.Finder(new CadSnapRequest(document, first, first.Handle, new GeoPoint2(0, 10), 5.0, null));
            while (posted.Count > 0)
            {
                posted.Dequeue()();
            }

            custom.Finder(new CadSnapRequest(document, second, second.Handle, new GeoPoint2(100, 10), 5.0, null));
            while (posted.Count > 0)
            {
                posted.Dequeue()();
            }

            // First ProcessStarted fails on the first line (process died mid-start).
            snaps.ProcessStarted();
            Assert.Empty(delivered);

            // Next ProcessStarted succeeds: both queued batches must be delivered in order.
            connected = true;
            snaps.ProcessStarted();

            Assert.Equal(2, delivered.Count);
            Assert.Contains(first.Handle, delivered[0]);
            Assert.Contains(second.Handle, delivered[1]);
        }

        // ---- #23: PythonToolFiles._registries and CadToolHost._tools leaks

        [Fact]
        public void PythonToolFiles_DoesNotPinClosedDrawingRegistries()
        {
            string envs = Path.Combine(_root, "envs");
            var environments = new PythonEnvironments(envs, envs, envs, envs);
            var settings = new CadPluginSettingStore(() => new GlobalSettings());
            using (
                var files = new PythonToolFiles(
                    () => throw new InvalidOperationException("Host should not be created."),
                    environments,
                    () => string.Empty,
                    _ => null,
                    a => a(),
                    settings,
                    () => Array.Empty<string>()
                )
            )
            {
                WeakReference weak = AttachTemporaryRegistry(files);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();

                Assert.False(weak.IsAlive);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference AttachTemporaryRegistry(PythonToolFiles files)
        {
            var registry = new CadCommandRegistry();
            files.AddCommandsTo(registry);
            return new WeakReference(registry);
        }

        [Fact]
        public void ToolHost_RemovesUnloadedScriptToolsFromList()
        {
            string lib = Path.Combine(_root, "lib");
            Directory.CreateDirectory(lib);
            string script = Path.Combine(_root, "one.py");
            File.WriteAllText(script, "print('hi')\n", new UTF8Encoding(false));
            var app = new ToolTestApp();

            using (var host = new CadToolHost(app, app, lib, Guid.NewGuid().ToString("N").Substring(0, 8)))
            {
                CadFolderTool tool = host.AddScript(script, (run, swap) => PythonEnvironment.Failed(script, "no"));
                Assert.Single(host.Tools);

                tool.Unload();

                Assert.Empty(host.Tools);
            }
        }

        // ---- #34: CadPrintWriter.DotsPerInch on huge sheets

        [Fact]
        public void PrintWriter_HugeSheetArea_ReturnsPositiveDpiAndValidPage()
        {
            Assert.Equal(0.0, CadPrintWriter.DotsPerInch(double.MaxValue, double.MaxValue));

            double dpi = CadPrintWriter.DotsPerInch(200000.0, 200000.0);

            Assert.True(dpi > 0.0 && !double.IsNaN(dpi) && !double.IsInfinity(dpi), "dpi was " + dpi);
            double pixels = 200000.0 / 25.4 * dpi * (200000.0 / 25.4 * dpi);
            Assert.InRange(pixels, 1.0, CadPrintWriter.MaxPixels * 1.01);

            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var database = new DxfDatabase("AC1027");
                    database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 100, 0)));
                    CadDocument document = CadDocument.From(database, "huge.dxf");
                    var settings = new CadPlotSettings
                    {
                        Paper = new CadPaper("Huge", 200000.0, 200000.0, 0.0, 0.0, 0.0, 0.0),
                        Area = CadPlotArea.Extents,
                        FitToPaper = true,
                    };

                    DrawingVisual visual = CadPrintWriter.CreatePage(
                        document,
                        document.ModelSpace,
                        settings,
                        DisplayBox.Empty,
                        out _
                    );

                    Assert.NotNull(visual.Drawing);
                    Assert.False(visual.Drawing.Bounds.IsEmpty);
                    Assert.False(double.IsInfinity(visual.Drawing.Bounds.Width));
                    Assert.False(double.IsNaN(visual.Drawing.Bounds.Width));
                    Assert.True(visual.Drawing.Bounds.Width > 0.0);
                    Assert.True(visual.Drawing.Bounds.Height > 0.0);
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            if (failure != null)
            {
                throw failure;
            }
        }

        // ---- #37: PYRUN invalid path characters on command line

        [Fact]
        public void PythonRunCommand_InvalidPathCharacters_WritesErrorInsteadOfThrowing()
        {
            string envs = Path.Combine(_root, "envs");
            var environments = new PythonEnvironments(envs, envs, envs, envs);
            var settings = new CadPluginSettingStore(() => new GlobalSettings());
            var posted = new Queue<Action>();

            using (
                var files = new PythonToolFiles(
                    () => throw new InvalidOperationException("Host should not be created."),
                    environments,
                    () => string.Empty,
                    _ => null,
                    posted.Enqueue,
                    settings,
                    () => Array.Empty<string>()
                )
            )
            {
                var database = new DxfDatabase("AC1027");
                CadDocument document = CadDocument.From(database, "pyrun.dxf");
                var registry = CadCommandRegistry.CreateDefault();
                files.AddCommandsTo(registry);
                var session = new CadCommandSession(document, registry);
                session.Feed("FILEDIA");
                session.Feed("0");

                session.Feed("PYRUN");
                session.Feed("bad|name");

                while (posted.Count > 0)
                {
                    posted.Dequeue()();
                }

                Assert.False(session.IsRunning);
                Assert.Contains(session.History, line => line.Contains("Cannot find Python file \"bad|name\"."));
            }
        }
    }

    /// <summary>
    /// Regression tests for audit11 <see cref="CadFolderTool"/> process lifecycle race (#7).
    /// </summary>
    public sealed class Audit11FolderToolTests : IClassFixture<ToolPython>
    {
        private readonly ToolPython _python;

        public Audit11FolderToolTests(ToolPython python)
        {
            _python = python;
        }

        private static void RunWhileBlockedOnStartLock(Action action, ManualResetEventSlim allowStart)
        {
            using (var entered = new ManualResetEventSlim(false))
            {
                Exception failure = null;
                var caller = new Thread(() =>
                {
                    try
                    {
                        entered.Set();
                        action();
                    }
                    catch (Exception ex)
                    {
                        failure = ex;
                    }
                })
                {
                    IsBackground = true,
                };
                caller.Start();
                Assert.True(entered.Wait(WpfTestSync.GenerousTimeout), "Caller thread did not start.");

                // Wait until the caller blocks on _startLock (or exits early if synchronization is broken).
                Assert.True(
                    WpfTestSync.WaitUntil(
                        () => !caller.IsAlive || (caller.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0,
                        WpfTestSync.GenerousTimeout
                    ),
                    "Caller thread did not reach _startLock."
                );

                allowStart.Set();
                Assert.True(caller.Join(WpfTestSync.GenerousTimeout), "Caller thread did not finish.");
                Assert.Null(failure);
            }
        }

        [Fact]
        public void FolderTool_StopWhileEnsureStartedQuietlyIsInMake_DoesNotLeaveOrphanProcess()
        {
            var app = new ToolTestApp();
            CadDocument document = app.Add(CadDocument.From(new DxfDatabase("AC1027"), "race-stop.dxf"));
            var enteredMake = new ManualResetEventSlim(false);
            var allowStart = new ManualResetEventSlim(false);

            using (var host = new CadToolHost(app, app, _python.Library, Guid.NewGuid().ToString("N").Substring(0, 8)))
            {
                string folder = _python.Tool(
                    "QuietStopRace",
                    "from opencad2d.cad import snap\n@snap('CTOP')\ndef top(r): return []\n"
                );
                CadFolderTool tool = host.Add(folder, _python.Python, new string[0], null);
                tool.OnMakeStarting = () =>
                {
                    enteredMake.Set();
                    allowStart.Wait(WpfTestSync.GenerousTimeout);
                };

                try
                {
                    // Trigger EnsureStartedQuietly via a snap miss.
                    CadPluginSnapEntry entry = FakeToolLink.Entry();
                    var circle = new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 10);
                    document.Database.ModelSpace.AppendEntity(circle);
                    tool.Snaps.FinderOf(entry)(
                        new CadSnapRequest(document, circle, circle.Handle, new GeoPoint2(0, 10), 5.0, null)
                    );

                    Assert.True(
                        enteredMake.Wait(WpfTestSync.GenerousTimeout),
                        "EnsureStartedQuietly did not enter Make."
                    );

                    // Call Stop() while EnsureStartedQuietly is inside Make().
                    RunWhileBlockedOnStartLock(() => tool.Stop(), allowStart);

                    Assert.True(
                        WpfTestSync.WaitUntil(() => !tool.IsStartingQuietly, WpfTestSync.GenerousTimeout),
                        "EnsureStartedQuietly worker did not finish."
                    );

                    Assert.False(
                        tool.IsRunning,
                        "Stop() left an orphaned process running (PID " + tool.ProcessId + ")."
                    );
                    Assert.Equal(0, tool.ProcessId);
                }
                finally
                {
                    allowStart.Set();
                    int pid = tool.ProcessId;

                    if (pid != 0)
                    {
                        try
                        {
                            using (Process p = Process.GetProcessById(pid))
                            {
                                p.Kill();
                            }
                        }
                        catch (ArgumentException) { }
                        catch (InvalidOperationException) { }
                    }
                }
            }
        }

        [Fact]
        public void FolderTool_UnloadWhileEnsureStartedQuietlyIsInMake_UnloadsAndEndsStartedProcess()
        {
            var app = new ToolTestApp();
            CadDocument document = app.Add(CadDocument.From(new DxfDatabase("AC1027"), "race-unload.dxf"));
            var enteredMake = new ManualResetEventSlim(false);
            var allowStart = new ManualResetEventSlim(false);

            using (var host = new CadToolHost(app, app, _python.Library, Guid.NewGuid().ToString("N").Substring(0, 8)))
            {
                string folder = _python.Tool(
                    "QuietUnloadRace",
                    "from opencad2d.cad import snap\n@snap('CTOP')\ndef top(r): return []\n"
                );
                CadFolderTool tool = host.Add(folder, _python.Python, new string[0], null);
                tool.OnMakeStarting = () =>
                {
                    enteredMake.Set();
                    allowStart.Wait(WpfTestSync.GenerousTimeout);
                };

                try
                {
                    CadPluginSnapEntry entry = FakeToolLink.Entry();
                    var circle = new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 10);
                    document.Database.ModelSpace.AppendEntity(circle);
                    tool.Snaps.FinderOf(entry)(
                        new CadSnapRequest(document, circle, circle.Handle, new GeoPoint2(0, 10), 5.0, null)
                    );

                    Assert.True(
                        enteredMake.Wait(WpfTestSync.GenerousTimeout),
                        "EnsureStartedQuietly did not enter Make."
                    );

                    RunWhileBlockedOnStartLock(() => tool.Unload(), allowStart);

                    Assert.True(
                        WpfTestSync.WaitUntil(() => !tool.IsStartingQuietly, WpfTestSync.GenerousTimeout),
                        "EnsureStartedQuietly worker did not finish."
                    );

                    // If Unload() properly synchronized with Make(), the process received "op":"unload" and exits cleanly.
                    WpfTestSync.WaitUntil(() => !tool.IsRunning, WpfTestSync.GenerousTimeout);

                    Assert.False(
                        tool.IsRunning,
                        "Unload() missed the process started by Make() (PID " + tool.ProcessId + ")."
                    );
                }
                finally
                {
                    allowStart.Set();
                    tool.Stop();
                }
            }
        }
    }
}
