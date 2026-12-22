using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Plugins;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Robustness fixes for the WPF presenter (review-robustness R10, R11b, R9, R8): recent document details read off the
    /// UI thread and cached with WIC COMException caught, <see cref="CadCrashLog.IsFatal"/> walking inner and aggregate
    /// exceptions, cancelled-and-faulted background opening tasks observed, and tool unload guarding control lines and
    /// unsubscribing <see cref="CadDocument.Changed"/>.
    /// </summary>
    public sealed class WpfRobustnessFixesTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        // ---- R10: RecentDocumentViewModel details off UI thread, cached, and WIC COMException caught

        [Fact]
        public void RecentDocument_ModifiedAndSize_AreReadOnceOffUiThreadCachedAndRaised()
        {
            string room = _folder.Write("room.dxf", TestFiles.Room(out _, out _));

            OnSta(() =>
            {
                var model = new MainViewModel();
                GlobalSettings settings = model.Settings.Clone();
                settings.NoteFileOpened(room, DateTime.UtcNow);
                model.ApplySettings(settings);

                RecentDocumentViewModel row = model.RecentDocuments[0];
                int callerThread = Thread.CurrentThread.ManagedThreadId;
                int readerThread = 0;
                int readCalls = 0;
                Func<string, (string Modified, string Size)> original = row.DetailsReader;
                row.DetailsReader = path =>
                {
                    Interlocked.Increment(ref readCalls);
                    Volatile.Write(ref readerThread, Thread.CurrentThread.ManagedThreadId);
                    return original(path);
                };

                var raised = new List<string>();
                row.PropertyChanged += (s, e) => raised.Add(e.PropertyName);

                // First access starts the background read and returns without blocking on disk I/O.
                _ = row.ModifiedText;
                _ = row.SizeText;
                row.WhenRead().GetAwaiter().GetResult();

                Assert.Equal(1, Volatile.Read(ref readCalls));
                Assert.NotEqual(0, Volatile.Read(ref readerThread));
                Assert.NotEqual(callerThread, Volatile.Read(ref readerThread));
                Assert.Contains(nameof(RecentDocumentViewModel.ModifiedText), raised);
                Assert.Contains(nameof(RecentDocumentViewModel.SizeText), raised);
                string modified = row.ModifiedText;
                string size = row.SizeText;
                Assert.NotNull(modified);
                Assert.NotEqual("not found", modified);
                Assert.EndsWith(" KB", size, StringComparison.Ordinal);

                // Once read, the row keeps its cached values without hitting the disk again.
                File.Delete(room);
                Assert.Equal(modified, row.ModifiedText);
                Assert.Equal(size, row.SizeText);
                Assert.Equal(1, Volatile.Read(ref readCalls));
            });
        }

        [Fact]
        public void RecentDocument_BrokenThumbnailThrowingComException_IsCaughtAndOtherDetailsStillLoad()
        {
            string room = WriteWithThumbnail("thumb.dxf");

            OnSta(() =>
            {
                var model = new MainViewModel();
                GlobalSettings settings = model.Settings.Clone();
                settings.NoteFileOpened(room, DateTime.UtcNow);
                model.ApplySettings(settings);

                RecentDocumentViewModel row = model.RecentDocuments[0];
                row.ThumbnailDecoder = _ => throw new COMException("WIC failed", unchecked((int)0x88982F60));

                row.WhenRead().GetAwaiter().GetResult();

                Assert.False(row.HasThumbnail);
                Assert.Null(row.Thumbnail);
                Assert.Equal("AutoCAD 2013 DXF (AC1027)", row.VersionText);
                Assert.NotEqual("not found", row.ModifiedText);
                Assert.EndsWith(" KB", row.SizeText, StringComparison.Ordinal);
            });
        }

        // ---- R11b: CadCrashLog.IsFatal walks InnerException and AggregateException.InnerExceptions

        [Fact]
        public void CrashLogIsFatal_WalksInnerAndAggregateExceptions()
        {
            Assert.False(CadCrashLog.IsFatal(null));
            Assert.True(CadCrashLog.IsFatal(new TargetInvocationException(new OutOfMemoryException("oom"))));
            Assert.True(
                CadCrashLog.IsFatal(
                    new InvalidOperationException(
                        "outer",
                        new InvalidOperationException("mid", new AccessViolationException())
                    )
                )
            );
            Assert.True(
                CadCrashLog.IsFatal(
                    new AggregateException(new InvalidOperationException("benign"), new SEHException("seh"))
                )
            );
            Assert.True(
                CadCrashLog.IsFatal(
                    new AggregateException(
                        new InvalidOperationException("first"),
                        new AggregateException(new ArgumentException("nested"), new OutOfMemoryException("deep"))
                    )
                )
            );
            Assert.False(
                CadCrashLog.IsFatal(
                    new AggregateException(new InvalidOperationException("a"), new ArgumentException("b"))
                )
            );

            string entry = CadCrashLog.Format(
                new TargetInvocationException(new OutOfMemoryException("oom")),
                "test",
                null,
                DateTime.Now
            );
            Assert.Contains("Fatal: yes", entry);
        }

        [Fact]
        public void CrashLogOnDispatcherException_TreatsWrappedOutOfMemoryAsFatalAndTriesAutosave_ButSkipsAutosaveOnNativeFault()
        {
            string path = Path.Combine(_folder.FullPath, "crash.log");
            int saves = 0;
            Func<IReadOnlyList<string>> autosave = () =>
            {
                saves++;
                return new[] { Path.Combine(_folder.FullPath, "plan.autosave.dxf") };
            };

            string shownOom = null;
            bool handledOom = CadCrashLog.OnDispatcherException(
                path,
                "T",
                new TargetInvocationException(new OutOfMemoryException("oom")),
                null,
                autosave,
                (text, title) => shownOom = text
            );

            Assert.False(handledOom);
            Assert.Equal(1, saves);
            Assert.Contains("will close", shownOom);
            Assert.Contains("autosave", shownOom);

            string shownNative = null;
            bool handledNative = CadCrashLog.OnDispatcherException(
                path,
                "T",
                new AggregateException(new OutOfMemoryException("oom"), new AccessViolationException("av")),
                null,
                autosave,
                (text, title) => shownNative = text
            );

            Assert.False(handledNative);
            Assert.Equal(1, saves);
            Assert.Contains("will close", shownNative);
            Assert.Contains("are not saved", shownNative);
        }

        // ---- R9: Faulted-and-cancelled background opening task is observed (no UnobservedTaskException)

        [Fact]
        public void BackgroundOpening_FaultedThenCancelledBeforeDispatcherRuns_ProducesNoUnobservedTaskException()
        {
            string broken = _folder.WriteText("broken.dwg", "this is not a valid dwg file");
            var unobserved = new List<Exception>();
            EventHandler<UnobservedTaskExceptionEventArgs> onUnobserved = (s, e) =>
            {
                lock (unobserved)
                {
                    unobserved.Add(e.Exception);
                }

                e.SetObserved();
            };

            TaskScheduler.UnobservedTaskException += onUnobserved;

            try
            {
                RunFaultedAndCancelledOpening(broken);

                for (int i = 0; i < 3; i++)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                }

                lock (unobserved)
                {
                    Assert.Empty(unobserved);
                }
            }
            finally
            {
                TaskScheduler.UnobservedTaskException -= onUnobserved;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RunFaultedAndCancelledOpening(string brokenPath)
        {
            OnSta(() =>
            {
                var model = new MainViewModel();
                Task<bool> opened = null;

                // Wait until the worker thread faults on the broken DWG and posts Read onto our unpumped STA dispatcher.
                WpfTestSync.WaitForBackgroundPost(() => opened = model.OpenAsync(brokenPath), "Faulted Read callback");
                Assert.True(model.CancelOpening());

                var frame = new DispatcherFrame();
                opened.ContinueWith(_ => frame.Continue = false, TaskContinuationOptions.ExecuteSynchronously);
                var timeout = new DispatcherTimer(
                    TimeSpan.FromSeconds(30),
                    DispatcherPriority.Normal,
                    (s, e) => frame.Continue = false,
                    Dispatcher.CurrentDispatcher
                );
                Dispatcher.PushFrame(frame);
                timeout.Stop();

                Assert.True(opened.IsCompleted, "The cancelled opening did not complete.");
                Assert.False(opened.Result);
                Assert.False(model.IsOpening);
            });
        }

        [Fact]
        public void BackgroundOpening_DisplayFaultedThenCancelledBeforeDispatcherRuns_ProducesNoUnobservedTaskException()
        {
            string room = _folder.Write("room.dxf", TestFiles.Room(out _, out _));
            var unobserved = new List<Exception>();
            EventHandler<UnobservedTaskExceptionEventArgs> onUnobserved = (s, e) =>
            {
                lock (unobserved)
                {
                    unobserved.Add(e.Exception);
                }

                e.SetObserved();
            };

            TaskScheduler.UnobservedTaskException += onUnobserved;

            try
            {
                RunDisplayFaultedAndCancelledOpening(room);

                for (int i = 0; i < 3; i++)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                }

                lock (unobserved)
                {
                    Assert.Empty(unobserved);
                }
            }
            finally
            {
                TaskScheduler.UnobservedTaskException -= onUnobserved;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RunDisplayFaultedAndCancelledOpening(string roomPath)
        {
            OnSta(() =>
            {
                var allowFault = new ManualResetEventSlim(false);
                var readFrame = new DispatcherFrame();
                var model = new MainViewModel
                {
                    PrepareOpeningDisplay = (doc, space, progress, stop) =>
                    {
                        allowFault.Wait(WpfTestSync.GenerousTimeout);
                        throw new InvalidOperationException("display fault");
                    },
                };
                model.AddExtension(
                    new OnOpenedExtension(() =>
                        Dispatcher.CurrentDispatcher.BeginInvoke(
                            DispatcherPriority.Normal,
                            new Action(() => readFrame.Continue = false)
                        )
                    )
                );

                Task<bool> opened = model.OpenAsync(roomPath);

                // Pump until Read has started PrepareOpeningDisplay, then stop pumping before Drawn can run.
                var readTimeout = new DispatcherTimer(
                    TimeSpan.FromSeconds(30),
                    DispatcherPriority.Normal,
                    (s, e) => readFrame.Continue = false,
                    Dispatcher.CurrentDispatcher
                );
                Dispatcher.PushFrame(readFrame);
                readTimeout.Stop();

                // Wait until PrepareOpeningDisplay throws and posts Drawn into our unpumped STA dispatcher queue, then cancel.
                WpfTestSync.WaitForBackgroundPost(() => allowFault.Set(), "Faulted Drawn callback");
                Assert.True(model.CancelOpening());

                var doneFrame = new DispatcherFrame();
                opened.ContinueWith(_ => doneFrame.Continue = false, TaskContinuationOptions.ExecuteSynchronously);
                var timeout = new DispatcherTimer(
                    TimeSpan.FromSeconds(30),
                    DispatcherPriority.Normal,
                    (s, e) => doneFrame.Continue = false,
                    Dispatcher.CurrentDispatcher
                );
                Dispatcher.PushFrame(doneFrame);
                timeout.Stop();

                Assert.True(opened.IsCompleted, "The cancelled display opening did not complete.");
                Assert.False(opened.Result);
                Assert.False(model.IsOpening);
            });
        }

        private sealed class OnOpenedExtension : CadWorkspaceExtension
        {
            private readonly Action _onOpened;

            public OnOpenedExtension(Action onOpened) => _onOpened = onOpened;

            public override void DocumentOpened(CadDocument document) => _onOpened();
        }

        // ---- R8: CadFolderTool.Control _unloaded guard and CadToolSnaps document.Changed unsubscribe

        [Fact]
        public void FolderToolControl_AfterUnload_IgnoresReadyButStillTakesEnded()
        {
            string toolFolder = Path.Combine(_folder.FullPath, "MyTool");
            Directory.CreateDirectory(toolFolder);
            var app = new ToolTestApp();
            var dispatcher = new CountingDispatcher();

            using (
                var host = new CadToolHost(
                    app,
                    dispatcher,
                    _folder.FullPath,
                    Guid.NewGuid().ToString("N").Substring(0, 8)
                )
            )
            {
                CadFolderTool tool = host.Add(toolFolder, "python.exe", new[] { "MYCMD" });
                tool.AddWatchForTest(1);
                tool.Unload();
                dispatcher.Invokes = 0;

                tool.HandleControl("{\"op\":\"ready\",\"pid\":42,\"commands\":[\"MYCMD\"],\"snaps\":[]}");

                Assert.Empty(tool.BoundCommands);
                Assert.Equal(0, tool.InterpreterId);
                Assert.True(tool.HasWatch(1));

                // A run's "ended" still clears its watch after unload, directly under _startLock without invoking
                // the UI dispatcher (avoiding the 3-way shutdown deadlock while CadToolHost.Dispose waits on the UI thread).
                tool.HandleControl("{\"op\":\"ended\",\"run\":1}");

                Assert.False(tool.HasWatch(1));
                Assert.Equal(0, dispatcher.Invokes);
            }
        }

        private sealed class CountingDispatcher : ICadRemoteDispatcher
        {
            public int Invokes { get; set; }

            public void Invoke(Action action)
            {
                Invokes++;
                action();
            }
        }

        private string WriteWithThumbnail(string name)
        {
            string path = _folder.Write(name, TestFiles.Room(out _, out _));
            string text = File.ReadAllText(path);
            int end = text.LastIndexOf("EOF", StringComparison.Ordinal);
            int zero = text.LastIndexOf("  0", end, StringComparison.Ordinal);
            // Minimal PNG signature (8 bytes) so CadFileHeader.AsFile hands it to ThumbnailDecoder.
            byte[] png = { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00 };
            string hex = BitConverter.ToString(png).Replace("-", string.Empty);
            string section =
                "  0\nSECTION\n  2\nTHUMBNAILIMAGE\n 90\n" + png.Length + "\n310\n" + hex + "\n  0\nENDSEC\n";
            File.WriteAllText(path, text.Substring(0, zero) + section + text.Substring(zero), new UTF8Encoding(false));
            return path;
        }

        [Fact]
        public void ToolSnapsClose_UnsubscribesDocumentChanged_SoUnloadedToolCanBeCollected()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 10);
            database.ModelSpace.AppendEntity(circle);
            CadDocument document = CadDocument.From(database, "stay.dxf");

            WeakReference weakSnaps = QueryAndCloseToolSnaps(document, circle);

            for (int i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }

            Assert.False(weakSnaps.IsAlive);
            GC.KeepAlive(document);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference QueryAndCloseToolSnaps(CadDocument document, DxfEntity entity)
        {
            var link = new FakeToolLink();
            CadCustomSnap snap = link.SnapOf(FakeToolLink.Entry());
            snap.Finder(new CadSnapRequest(document, entity, entity.Handle, default, 1.0, null));
            link.Snaps.Close();
            return new WeakReference(link.Snaps);
        }

        private static void OnSta(Action test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    test();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            if (failure != null)
            {
                throw new Xunit.Sdk.XunitException(failure.ToString());
            }
        }
    }
}
