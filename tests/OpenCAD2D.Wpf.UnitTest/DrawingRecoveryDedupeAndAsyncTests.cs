using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Marks a test that requires Windows 8.3 short names on a temporary folder volume; skips honestly with a reason where
    /// 8.3 name generation is disabled on the volume.
    /// </summary>
    internal sealed class ShortPath83FactAttribute : FactAttribute
    {
        public ShortPath83FactAttribute()
            : this(DrawingRecoveryDedupeAndAsyncTests.FindShortNameTempRoot) { }

        internal ShortPath83FactAttribute(Func<string> findRoot)
        {
            if (findRoot() == null)
            {
                Skip = "8.3 short names are disabled on the temporary folder volume.";
            }
        }
    }

    /// <summary>
    /// DRAWINGRECOVERY folder deduplication across path spellings (8.3 short name vs long name, mapped drive vs UNC) and
    /// non-blocking off-UI-thread folder scanning with per-folder timeout.
    /// </summary>
    public sealed class DrawingRecoveryDedupeAndAsyncTests : IDisposable
    {
        private static readonly Lazy<string> CachedShortNameRoot = new Lazy<string>(ProbeShortNameTempRoot);

        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetShortPathNameW")]
        private static extern uint GetShortPathName(string longPath, StringBuilder shortPath, uint size);

        internal static string FindShortNameTempRoot() => CachedShortNameRoot.Value;

        private static string ProbeShortNameTempRoot()
        {
            string[] candidates =
            {
                Path.GetTempPath(),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp"),
            };

            foreach (string root in candidates)
            {
                if (string.IsNullOrWhiteSpace(root))
                {
                    continue;
                }

                string probe = Path.Combine(
                    root,
                    "gk",
                    "drawing",
                    "wpf-tests",
                    "LongShortNameProbe_" + Guid.NewGuid().ToString("N")
                );

                try
                {
                    Directory.CreateDirectory(probe);
                    string shortPath = ShortPath(probe);

                    if (!string.Equals(shortPath, probe, StringComparison.OrdinalIgnoreCase))
                    {
                        return root;
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    // Skip unreadable temp candidates.
                }
                finally
                {
                    try
                    {
                        if (Directory.Exists(probe))
                        {
                            Directory.Delete(probe, true);
                        }
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }

            return null;
        }

        private static string ShortPath(string path)
        {
            var text = new StringBuilder(1024);
            uint n = GetShortPathName(path, text, (uint)text.Capacity);
            return n > 0 && n < text.Capacity ? text.ToString() : path;
        }

        [Fact]
        public void ShortPath83Fact_SkipsWhenVolumeHasNoShortNames_InsteadOfSilentReturn()
        {
            MethodInfo method = typeof(DrawingRecoveryDedupeAndAsyncTests).GetMethod(
                nameof(DrawingRecovery_OneFolderBy83ShortAndLongName_ListsEachBackupCopyOnce)
            );
            Assert.NotNull(method);
            FactAttribute attr = method.GetCustomAttribute<FactAttribute>(inherit: true);
            Assert.IsType<ShortPath83FactAttribute>(attr);

            var skipped = new ShortPath83FactAttribute(() => null);
            Assert.False(string.IsNullOrEmpty(skipped.Skip));

            var runnable = new ShortPath83FactAttribute(() => @"C:\temp");
            Assert.Null(runnable.Skip);
        }

        [ShortPath83Fact]
        public void DrawingRecovery_OneFolderBy83ShortAndLongName_ListsEachBackupCopyOnce()
        {
            string tempRoot = FindShortNameTempRoot();
            Assert.NotNull(tempRoot);
            string baseDir = Path.Combine(
                tempRoot,
                "gk",
                "drawing",
                "wpf-tests",
                "rec83_" + Guid.NewGuid().ToString("N")
            );
            string longFolder = Path.Combine(baseDir, "LongRecoveryFolderName");
            string autosaveFolder = Path.Combine(baseDir, "autosave");
            Directory.CreateDirectory(longFolder);
            Directory.CreateDirectory(autosaveFolder);

            try
            {
                string plan = Path.Combine(longFolder, "plan.dxf");
                TestFiles.Room(out _, out _).Save(plan);
                File.Copy(plan, Path.Combine(longFolder, "plan.autosave.dxf"));

                string shortFolder = ShortPath(longFolder);
                Assert.False(
                    string.Equals(shortFolder, longFolder, StringComparison.OrdinalIgnoreCase),
                    "Expected a distinct 8.3 short path for " + longFolder
                );

                var settings = new GlobalSettings { AutosaveFolder = autosaveFolder };
                var start = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
                // Use a non-existent drawing name in the 8.3 path: on .NET 8 Path.GetFullPath never expands 8.3 names,
                // and on .NET Framework 4.8 Path.GetFullPath leaves 8.3 unexpanded when the named file does not exist
                // (e.g. a removed/renamed recent drawing, or the synthetic "x" probe used for AutosaveFolder).
                settings.NoteFileOpened(Path.Combine(shortFolder, "removed.dxf"), start);
                settings.NoteFileOpened(Path.Combine(longFolder, "plan.dxf"), start.AddMinutes(1));

                var model = new MainViewModel();
                model.ApplySettings(settings);

                DrawingRecoveryViewModel palette = null;
                model.ShowDrawingRecovery = vm => palette = vm;
                model.Execute("DRAWINGRECOVERY");

                Assert.NotNull(palette);
                BackupFileRow row = Assert.Single(palette.Copies);
                Assert.Equal("plan.autosave.dxf", row.Name);

                // Command-line mode also lists the backup copy only once.
                var cliModel = new MainViewModel();
                cliModel.ApplySettings(settings);
                cliModel.Execute("DRAWINGRECOVERY");
                string[] listed = cliModel.History.Where(l => l.Contains(" KB  saved ")).ToArray();
                Assert.Single(listed);
                Assert.StartsWith("  1  plan.autosave.dxf  ", listed[0]);

                // Verify the folder is physically scanned once, not twice.
                int folderScans = 0;
                var countingModel = new MainViewModel
                {
                    BackupFolderReader = folder =>
                    {
                        if (string.Equals(folder, longFolder, StringComparison.OrdinalIgnoreCase))
                        {
                            Interlocked.Increment(ref folderScans);
                        }

                        return Directory.Exists(folder) ? Directory.GetFiles(folder, "*.autosave*") : null;
                    },
                };
                countingModel.ApplySettings(settings);
                DrawingRecoveryViewModel countedPalette = null;
                countingModel.ShowDrawingRecovery = vm => countedPalette = vm;
                countingModel.Execute("DRAWINGRECOVERY");
                Assert.Equal(1, folderScans);
                Assert.Single(countedPalette.Copies);
            }
            finally
            {
                try
                {
                    if (Directory.Exists(baseDir))
                    {
                        Directory.Delete(baseDir, true);
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        [Fact]
        public void DrawingRecovery_OneFolderByMappedDriveAndUncPath_ScansOnceAndListsEachCopyOnce()
        {
            string backing = Path.Combine(_folder.FullPath, "backing");
            string autosave = Path.Combine(_folder.FullPath, "autosave");
            Directory.CreateDirectory(backing);
            Directory.CreateDirectory(autosave);
            string plan = Path.Combine(backing, "plan.dxf");
            TestFiles.Room(out _, out _).Save(plan);
            string copy = Path.Combine(backing, "plan.autosave.dxf");
            File.Copy(plan, copy);

            var settings = new GlobalSettings { AutosaveFolder = autosave };
            var start = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
            settings.NoteFileOpened(@"Z:\plans\a.dxf", start);
            settings.NoteFileOpened(@"\\fileserver\cadshare\plans\b.dxf", start.AddMinutes(1));

            int shareScans = 0;
            var model = new MainViewModel
            {
                MappedDriveResolver = drive =>
                    string.Equals(drive, "Z:", StringComparison.OrdinalIgnoreCase) ? @"\\fileserver\cadshare" : null,
                BackupFolderReader = folder =>
                {
                    if (
                        string.Equals(folder, @"\\fileserver\cadshare\plans", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(folder, @"Z:\plans", StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        Interlocked.Increment(ref shareScans);
                        return new[] { copy };
                    }

                    return null;
                },
            };
            model.ApplySettings(settings);

            DrawingRecoveryViewModel palette = null;
            model.ShowDrawingRecovery = vm => palette = vm;
            model.Execute("DRAWINGRECOVERY");

            Assert.NotNull(palette);
            Assert.Equal(1, shareScans);
            BackupFileRow row = Assert.Single(palette.Copies);
            Assert.Equal("plan.autosave.dxf", row.Name);
        }

        [Fact]
        public async Task DrawingRecovery_BlockingFolderReader_ListsReadyFoldersImmediately_AndReportsUnreadableAfterTimeout()
        {
            string readyFolder = Path.Combine(_folder.FullPath, "ready");
            string offlineFolder = Path.Combine(_folder.FullPath, "offline");
            string autosave = Path.Combine(_folder.FullPath, "autosave");
            Directory.CreateDirectory(readyFolder);
            Directory.CreateDirectory(offlineFolder);
            Directory.CreateDirectory(autosave);

            string plan = Path.Combine(readyFolder, "ready.dxf");
            TestFiles.Room(out _, out _).Save(plan);
            string readyCopy = Path.Combine(readyFolder, "ready.autosave.dxf");
            File.Copy(plan, readyCopy);

            var settings = new GlobalSettings { AutosaveFolder = autosave };
            var start = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
            settings.NoteFileOpened(Path.Combine(offlineFolder, "blocked.dxf"), start);
            settings.NoteFileOpened(plan, start.AddMinutes(1));

            int uiThreadId = Thread.CurrentThread.ManagedThreadId;
            var readerThreads = new ConcurrentBag<int>();
            var blockGate = new ManualResetEventSlim(false);
            int offlineReturned = 0;

            try
            {
                var model = new MainViewModel
                {
                    RecoveryInitialWait = TimeSpan.FromMilliseconds(50),
                    RecoveryFolderTimeout = TimeSpan.FromMilliseconds(200),
                    BackupFolderReader = folder =>
                    {
                        readerThreads.Add(Thread.CurrentThread.ManagedThreadId);

                        if (string.Equals(folder, offlineFolder, StringComparison.OrdinalIgnoreCase))
                        {
                            blockGate.Wait(TimeSpan.FromSeconds(10));
                            Volatile.Write(ref offlineReturned, 1);
                            return Array.Empty<string>();
                        }

                        if (string.Equals(folder, readyFolder, StringComparison.OrdinalIgnoreCase))
                        {
                            return new[] { readyCopy };
                        }

                        return null;
                    },
                };
                model.ApplySettings(settings);

                DrawingRecoveryViewModel palette = null;
                model.ShowDrawingRecovery = vm => palette = vm;
                model.Execute("DRAWINGRECOVERY");

                Assert.NotNull(palette);
                Assert.Equal(0, Volatile.Read(ref offlineReturned));
                Assert.DoesNotContain(uiThreadId, readerThreads);
                Assert.True(palette.IsScanning);
                Assert.Contains("Scanning", palette.Message);
                BackupFileRow row = Assert.Single(palette.Copies);
                Assert.Equal("ready.autosave.dxf", row.Name);

                // Wait for the per-folder timeout to finish without ever unblocking blockGate.
                await palette.ScanTask;

                Assert.Equal(0, Volatile.Read(ref offlineReturned));
                Assert.False(palette.IsScanning);
                Assert.Single(palette.Copies);
                Assert.Equal(offlineFolder, Assert.Single(palette.UnreadableFolders));
                Assert.Contains(offlineFolder, palette.Message);
                Assert.Contains("Could not read", palette.Message);
            }
            finally
            {
                blockGate.Set();
            }
        }

        [Fact]
        public async Task DrawingRecovery_SlowFolderThatCompletesBeforeTimeout_IsAddedWhenItReturns_AndCanBeOpened()
        {
            string slowFolder = Path.Combine(_folder.FullPath, "a_slow");
            string fastFolder = Path.Combine(_folder.FullPath, "b_fast");
            string autosave = Path.Combine(_folder.FullPath, "autosave");
            Directory.CreateDirectory(slowFolder);
            Directory.CreateDirectory(fastFolder);
            Directory.CreateDirectory(autosave);

            string slowDrawing = Path.Combine(slowFolder, "alpha.dxf");
            string fastDrawing = Path.Combine(fastFolder, "beta.dxf");
            TestFiles.Room(out _, out _).Save(slowDrawing);
            TestFiles.Room(out _, out _).Save(fastDrawing);
            string slowCopy = Path.Combine(slowFolder, "alpha.autosave.dxf");
            string fastCopy = Path.Combine(fastFolder, "beta.autosave.dxf");
            File.Copy(slowDrawing, slowCopy);
            File.Copy(fastDrawing, fastCopy);

            var settings = new GlobalSettings { AutosaveFolder = autosave };
            var start = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
            settings.NoteFileOpened(slowDrawing, start);
            settings.NoteFileOpened(fastDrawing, start.AddMinutes(1));

            var releaseSlow = new ManualResetEventSlim(false);
            var slowStarted = new ManualResetEventSlim(false);

            try
            {
                var model = new MainViewModel
                {
                    RecoveryInitialWait = TimeSpan.FromMilliseconds(50),
                    RecoveryFolderTimeout = TimeSpan.FromSeconds(5),
                    BackupFolderReader = folder =>
                    {
                        if (string.Equals(folder, slowFolder, StringComparison.OrdinalIgnoreCase))
                        {
                            slowStarted.Set();
                            releaseSlow.Wait(TimeSpan.FromSeconds(10));
                            return new[] { slowCopy };
                        }

                        if (string.Equals(folder, fastFolder, StringComparison.OrdinalIgnoreCase))
                        {
                            return new[] { fastCopy };
                        }

                        return null;
                    },
                };
                model.ApplySettings(settings);

                DrawingRecoveryViewModel palette = null;
                model.ShowDrawingRecovery = vm => palette = vm;
                model.Execute("DRAWINGRECOVERY");

                Assert.NotNull(palette);
                Assert.True(palette.IsScanning);
                BackupFileRow initialRow = Assert.Single(palette.Copies);
                Assert.Equal("beta.autosave.dxf", initialRow.Name);
                Assert.Same(initialRow, palette.Selected);

                Assert.True(slowStarted.Wait(TimeSpan.FromSeconds(5)));
                releaseSlow.Set();
                await palette.ScanTask;

                Assert.False(palette.IsScanning);
                Assert.Empty(palette.UnreadableFolders);
                Assert.Equal(string.Empty, palette.Message);
                Assert.Equal(new[] { "alpha.autosave.dxf", "beta.autosave.dxf" }, palette.Copies.Select(c => c.Name));
                // Existing selection stays on beta while alpha is inserted ahead in sorted order.
                Assert.Equal("beta.autosave.dxf", palette.Selected.Name);

                // Picking the late-arriving copy opens it properly.
                palette.Selected = palette.Copies[0];
                Assert.True(palette.Open());
                Assert.Equal(Path.GetFullPath(slowCopy), Path.GetFullPath(model.Document.FileName));
            }
            finally
            {
                releaseSlow.Set();
            }
        }

        [Fact]
        public void DrawingRecovery_UnreadableFolderError_IsReportedInPaletteAndCommandLine_WhileOtherFoldersList()
        {
            string readyFolder = Path.Combine(_folder.FullPath, "ready");
            string brokenFolder = Path.Combine(_folder.FullPath, "broken");
            string autosave = Path.Combine(_folder.FullPath, "autosave");
            Directory.CreateDirectory(readyFolder);
            Directory.CreateDirectory(brokenFolder);
            Directory.CreateDirectory(autosave);

            string plan = Path.Combine(readyFolder, "ready.dxf");
            TestFiles.Room(out _, out _).Save(plan);
            string readyCopy = Path.Combine(readyFolder, "ready.autosave.dxf");
            File.Copy(plan, readyCopy);

            var settings = new GlobalSettings { AutosaveFolder = autosave };
            var start = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
            settings.NoteFileOpened(Path.Combine(brokenFolder, "bad.dxf"), start);
            settings.NoteFileOpened(plan, start.AddMinutes(1));

            Func<string, IReadOnlyList<string>> reader = folder =>
            {
                if (string.Equals(folder, brokenFolder, StringComparison.OrdinalIgnoreCase))
                {
                    throw new IOException("The network path was not found.");
                }

                if (string.Equals(folder, readyFolder, StringComparison.OrdinalIgnoreCase))
                {
                    return new[] { readyCopy };
                }

                return null;
            };

            var paletteModel = new MainViewModel { BackupFolderReader = reader };
            paletteModel.ApplySettings(settings);
            DrawingRecoveryViewModel palette = null;
            paletteModel.ShowDrawingRecovery = vm => palette = vm;
            paletteModel.Execute("DRAWINGRECOVERY");

            Assert.NotNull(palette);
            Assert.False(palette.IsScanning);
            Assert.Equal("ready.autosave.dxf", Assert.Single(palette.Copies).Name);
            Assert.Equal(brokenFolder, Assert.Single(palette.UnreadableFolders));
            Assert.Contains(brokenFolder, palette.Message);

            var cliModel = new MainViewModel { BackupFolderReader = reader };
            cliModel.ApplySettings(settings);
            cliModel.Execute("DRAWINGRECOVERY");

            Assert.Contains(cliModel.History, l => l.Contains("Could not read backup folder: " + brokenFolder));
            Assert.Contains(cliModel.History, l => l.StartsWith("  1  ready.autosave.dxf  ", StringComparison.Ordinal));
        }

        [Fact]
        public void DrawingRecovery_CommandLineMode_DoesNotWaitForBlockingFolder_AndReportsIt()
        {
            string readyFolder = Path.Combine(_folder.FullPath, "ready");
            string offlineFolder = Path.Combine(_folder.FullPath, "offline");
            string autosave = Path.Combine(_folder.FullPath, "autosave");
            Directory.CreateDirectory(readyFolder);
            Directory.CreateDirectory(offlineFolder);
            Directory.CreateDirectory(autosave);

            string plan = Path.Combine(readyFolder, "ready.dxf");
            TestFiles.Room(out _, out _).Save(plan);
            string readyCopy = Path.Combine(readyFolder, "ready.autosave.dxf");
            File.Copy(plan, readyCopy);

            var settings = new GlobalSettings { AutosaveFolder = autosave };
            var start = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
            settings.NoteFileOpened(Path.Combine(offlineFolder, "blocked.dxf"), start);
            settings.NoteFileOpened(plan, start.AddMinutes(1));

            var blockGate = new ManualResetEventSlim(false);
            int offlineReturned = 0;

            try
            {
                var model = new MainViewModel
                {
                    RecoveryFolderTimeout = TimeSpan.FromMilliseconds(150),
                    BackupFolderReader = folder =>
                    {
                        if (string.Equals(folder, offlineFolder, StringComparison.OrdinalIgnoreCase))
                        {
                            blockGate.Wait(TimeSpan.FromSeconds(10));
                            Volatile.Write(ref offlineReturned, 1);
                            return Array.Empty<string>();
                        }

                        if (string.Equals(folder, readyFolder, StringComparison.OrdinalIgnoreCase))
                        {
                            return new[] { readyCopy };
                        }

                        return null;
                    },
                };
                model.ApplySettings(settings);
                model.Execute("DRAWINGRECOVERY");

                Assert.Equal(0, Volatile.Read(ref offlineReturned));
                Assert.Contains(model.History, l => l.Contains("Could not read backup folder: " + offlineFolder));
                Assert.Contains(model.History, l =>
                    l.StartsWith("  1  ready.autosave.dxf  ", StringComparison.Ordinal)
                );
            }
            finally
            {
                blockGate.Set();
            }
        }

        [Fact]
        public async Task DrawingRecovery_ProgressiveUpdate_PostsToCapturedSynchronizationContext()
        {
            string slowFolder = Path.Combine(_folder.FullPath, "slow");
            string autosave = Path.Combine(_folder.FullPath, "autosave");
            Directory.CreateDirectory(slowFolder);
            Directory.CreateDirectory(autosave);

            string slowDrawing = Path.Combine(slowFolder, "plan.dxf");
            TestFiles.Room(out _, out _).Save(slowDrawing);
            string slowCopy = Path.Combine(slowFolder, "plan.autosave.dxf");
            File.Copy(slowDrawing, slowCopy);

            var settings = new GlobalSettings { AutosaveFolder = autosave };
            settings.NoteFileOpened(slowDrawing, new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc));

            var releaseSlow = new ManualResetEventSlim(false);
            var posted = new RecordingSynchronizationContext();
            SynchronizationContext previous = SynchronizationContext.Current;

            try
            {
                SynchronizationContext.SetSynchronizationContext(posted);
                var model = new MainViewModel
                {
                    RecoveryInitialWait = TimeSpan.FromMilliseconds(40),
                    RecoveryFolderTimeout = TimeSpan.FromSeconds(5),
                    BackupFolderReader = folder =>
                    {
                        if (string.Equals(folder, slowFolder, StringComparison.OrdinalIgnoreCase))
                        {
                            releaseSlow.Wait(TimeSpan.FromSeconds(10));
                            return new[] { slowCopy };
                        }

                        return null;
                    },
                };
                model.ApplySettings(settings);

                DrawingRecoveryViewModel palette = null;
                model.ShowDrawingRecovery = vm => palette = vm;
                model.Execute("DRAWINGRECOVERY");

                Assert.NotNull(palette);
                Assert.True(palette.IsScanning);
                Assert.Empty(palette.Copies);

                releaseSlow.Set();
                await palette.ScanTask;

                Assert.True(posted.PostCount >= 1);
                Assert.False(palette.IsScanning);
                Assert.Equal("plan.autosave.dxf", Assert.Single(palette.Copies).Name);
                Assert.NotNull(palette.Selected);
                Assert.True(palette.CanOpen);
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
                releaseSlow.Set();
            }
        }

        private sealed class RecordingSynchronizationContext : SynchronizationContext
        {
            private int _postCount;

            public int PostCount => Volatile.Read(ref _postCount);

            public override void Post(SendOrPostCallback d, object state)
            {
                Interlocked.Increment(ref _postCount);
                d(state);
            }
        }
    }
}
