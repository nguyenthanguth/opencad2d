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
                    RecoveryInitialWait = TimeSpan.FromSeconds(1),
                    RecoveryFolderTimeout = TimeSpan.FromSeconds(2),
                    BackupFolderReader = folder =>
                    {
                        readerThreads.Add(Thread.CurrentThread.ManagedThreadId);

                        if (string.Equals(folder, offlineFolder, StringComparison.OrdinalIgnoreCase))
                        {
                            blockGate.Wait(TimeSpan.FromSeconds(30));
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
                    RecoveryInitialWait = TimeSpan.FromSeconds(1),
                    RecoveryFolderTimeout = WpfTestSync.GenerousTimeout,
                    BackupFolderReader = folder =>
                    {
                        if (string.Equals(folder, slowFolder, StringComparison.OrdinalIgnoreCase))
                        {
                            slowStarted.Set();
                            releaseSlow.Wait(TimeSpan.FromSeconds(30));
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

                Assert.True(slowStarted.Wait(WpfTestSync.GenerousTimeout));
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
                    RecoveryFolderTimeout = TimeSpan.FromSeconds(2),
                    BackupFolderReader = folder =>
                    {
                        if (string.Equals(folder, offlineFolder, StringComparison.OrdinalIgnoreCase))
                        {
                            blockGate.Wait(TimeSpan.FromSeconds(30));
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
                    RecoveryInitialWait = TimeSpan.FromSeconds(1),
                    RecoveryFolderTimeout = WpfTestSync.GenerousTimeout,
                    BackupFolderReader = folder =>
                    {
                        if (string.Equals(folder, slowFolder, StringComparison.OrdinalIgnoreCase))
                        {
                            releaseSlow.Wait(TimeSpan.FromSeconds(30));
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

        [Fact]
        public async Task DrawingRecovery_FolderReads_RunOnDedicatedThreads_AndBlockedFoldersDoNotStarveReadyFolder()
        {
            string readyFolder = Path.Combine(_folder.FullPath, "z_ready");
            string autosave = Path.Combine(_folder.FullPath, "autosave");
            Directory.CreateDirectory(readyFolder);
            Directory.CreateDirectory(autosave);

            string plan = Path.Combine(readyFolder, "ready.dxf");
            TestFiles.Room(out _, out _).Save(plan);
            string readyCopy = Path.Combine(readyFolder, "ready.autosave.dxf");
            File.Copy(plan, readyCopy);

            var settings = new GlobalSettings { AutosaveFolder = autosave };
            var start = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
            var blockedFolders = new List<string>();

            // Name blocked folders ahead of z_ready alphabetically so they are queued first.
            for (int i = 0; i < 8; i++)
            {
                string blocked = Path.Combine(_folder.FullPath, "a_offline_" + i.ToString("D2"));
                Directory.CreateDirectory(blocked);
                blockedFolders.Add(blocked);
                settings.NoteFileOpened(Path.Combine(blocked, "hang.dxf"), start.AddMinutes(i));
            }

            settings.NoteFileOpened(plan, start.AddMinutes(20));

            var blockedSet = new HashSet<string>(blockedFolders, StringComparer.OrdinalIgnoreCase);
            var ranOnThreadPool = new ConcurrentBag<bool>();
            var blockGate = new ManualResetEventSlim(false);
            int offlineReturned = 0;

            try
            {
                var model = new MainViewModel
                {
                    RecoveryInitialWait = TimeSpan.FromSeconds(1),
                    RecoveryFolderTimeout = TimeSpan.FromSeconds(2),
                    BackupFolderReader = folder =>
                    {
                        ranOnThreadPool.Add(Thread.CurrentThread.IsThreadPoolThread);

                        if (blockedSet.Contains(folder))
                        {
                            blockGate.Wait(TimeSpan.FromSeconds(30));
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
                Assert.True(palette.IsScanning);
                Assert.Equal("ready.autosave.dxf", Assert.Single(palette.Copies).Name);
                Assert.DoesNotContain(true, ranOnThreadPool);

                await palette.ScanTask;

                Assert.Equal(0, Volatile.Read(ref offlineReturned));
                Assert.False(palette.IsScanning);
                Assert.Equal(blockedFolders.Count, palette.UnreadableFolders.Count);
                Assert.Equal("ready.autosave.dxf", Assert.Single(palette.Copies).Name);
            }
            finally
            {
                blockGate.Set();
            }
        }

        [Fact]
        public void DrawingRecovery_DefaultFolderReader_ReportsFastFailingUnreadablePath_AndSkipsMissingFolder()
        {
            string readyFolder = Path.Combine(_folder.FullPath, "ready");
            string missingFolder = Path.Combine(_folder.FullPath, "missing_local_folder");
            string unreadablePath = Path.Combine(_folder.FullPath, "not_a_directory");
            string autosave = Path.Combine(_folder.FullPath, "autosave");
            Directory.CreateDirectory(readyFolder);
            Directory.CreateDirectory(autosave);
            // A regular file where a folder is expected makes Directory.Exists return false while Directory.GetFiles
            // throws a non-DirectoryNotFoundException IOException, matching a share that fails fast with an I/O error.
            File.WriteAllText(unreadablePath, "not a directory");

            string plan = Path.Combine(readyFolder, "ready.dxf");
            TestFiles.Room(out _, out _).Save(plan);
            File.Copy(plan, Path.Combine(readyFolder, "ready.autosave.dxf"));

            var settings = new GlobalSettings { AutosaveFolder = autosave };
            var start = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
            settings.NoteFileOpened(Path.Combine(missingFolder, "gone.dxf"), start);
            settings.NoteFileOpened(Path.Combine(unreadablePath, "broken.dxf"), start.AddMinutes(1));
            settings.NoteFileOpened(plan, start.AddMinutes(2));

            // Use the default folder reader (BackupFolderReader == null).
            var paletteModel = new MainViewModel { RecoveryInitialWait = TimeSpan.FromSeconds(5) };
            paletteModel.ApplySettings(settings);
            DrawingRecoveryViewModel palette = null;
            paletteModel.ShowDrawingRecovery = vm => palette = vm;
            paletteModel.Execute("DRAWINGRECOVERY");

            Assert.NotNull(palette);
            Assert.False(palette.IsScanning);
            Assert.Equal("ready.autosave.dxf", Assert.Single(palette.Copies).Name);
            Assert.Equal(unreadablePath, Assert.Single(palette.UnreadableFolders));
            Assert.Contains(unreadablePath, palette.Message);
            Assert.DoesNotContain(missingFolder, palette.Message);

            var cliModel = new MainViewModel { RecoveryInitialWait = TimeSpan.FromSeconds(5) };
            cliModel.ApplySettings(settings);
            cliModel.Execute("DRAWINGRECOVERY");
            Assert.Contains(cliModel.History, l => l.Contains("Could not read backup folder: " + unreadablePath));
            Assert.DoesNotContain(cliModel.History, l => l.Contains(missingFolder));

            // Also verify DirectoryNotFoundException is skipped quietly while UnauthorizedAccessException is reported.
            string deniedShare = @"\\fileserver\denied\plans";
            string missingShare = @"\\fileserver\missing\plans";
            var shareSettings = new GlobalSettings { AutosaveFolder = autosave };
            shareSettings.NoteFileOpened(deniedShare + @"\a.dxf", start);
            shareSettings.NoteFileOpened(missingShare + @"\b.dxf", start.AddMinutes(1));
            shareSettings.NoteFileOpened(plan, start.AddMinutes(2));

            var shareModel = new MainViewModel
            {
                RecoveryInitialWait = TimeSpan.FromSeconds(5),
                BackupFolderReader = folder =>
                {
                    if (string.Equals(folder, deniedShare, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new UnauthorizedAccessException("Access is denied.");
                    }

                    if (string.Equals(folder, missingShare, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new DirectoryNotFoundException("Missing folder.");
                    }

                    if (string.Equals(folder, readyFolder, StringComparison.OrdinalIgnoreCase))
                    {
                        return Directory.GetFiles(folder, "*.autosave*");
                    }

                    return null;
                },
            };
            shareModel.ApplySettings(shareSettings);
            DrawingRecoveryViewModel sharePalette = null;
            shareModel.ShowDrawingRecovery = vm => sharePalette = vm;
            shareModel.Execute("DRAWINGRECOVERY");

            Assert.NotNull(sharePalette);
            Assert.Equal(deniedShare, Assert.Single(sharePalette.UnreadableFolders));
            Assert.Equal("ready.autosave.dxf", Assert.Single(sharePalette.Copies).Name);
        }

        [ShortPath83Fact]
        public async Task DrawingRecovery_UnreadableFolderBy83ShortAndLongName_ReportsLongSpellingDeterministically()
        {
            string tempRoot = FindShortNameTempRoot();
            Assert.NotNull(tempRoot);
            string baseDir = Path.Combine(
                tempRoot,
                "gk",
                "drawing",
                "wpf-tests",
                "rec83_err_" + Guid.NewGuid().ToString("N")
            );
            string longFolder = Path.Combine(baseDir, "LongRecoveryErrorFolder");
            string autosaveFolder = Path.Combine(baseDir, "autosave");
            Directory.CreateDirectory(longFolder);
            Directory.CreateDirectory(autosaveFolder);

            try
            {
                string shortFolder = ShortPath(longFolder);
                Assert.False(
                    string.Equals(shortFolder, longFolder, StringComparison.OrdinalIgnoreCase),
                    "Expected a distinct 8.3 short path for " + longFolder
                );

                // Even when only the 8.3 spelling is registered, or both 8.3 and long spellings race, the reported
                // unreadable folder is deterministically the canonical long spelling.
                var shortOnlySettings = new GlobalSettings { AutosaveFolder = autosaveFolder };
                var start = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
                shortOnlySettings.NoteFileOpened(Path.Combine(shortFolder, "removed.dxf"), start);

                var errModel = new MainViewModel
                {
                    RecoveryInitialWait = TimeSpan.FromSeconds(5),
                    BackupFolderReader = folder =>
                    {
                        if (string.Equals(folder, longFolder, StringComparison.OrdinalIgnoreCase))
                        {
                            throw new IOException("The network path was not found.");
                        }

                        return null;
                    },
                };
                errModel.ApplySettings(shortOnlySettings);
                DrawingRecoveryViewModel errPalette = null;
                errModel.ShowDrawingRecovery = vm => errPalette = vm;
                errModel.Execute("DRAWINGRECOVERY");

                Assert.NotNull(errPalette);
                Assert.Equal(longFolder, Assert.Single(errPalette.UnreadableFolders));

                // Same deterministic spelling when both spellings are present and the folder times out.
                var bothSettings = new GlobalSettings { AutosaveFolder = autosaveFolder };
                bothSettings.NoteFileOpened(Path.Combine(shortFolder, "removed.dxf"), start);
                bothSettings.NoteFileOpened(Path.Combine(longFolder, "plan.dxf"), start.AddMinutes(1));

                var blockGate = new ManualResetEventSlim(false);

                try
                {
                    var timeoutModel = new MainViewModel
                    {
                        RecoveryInitialWait = TimeSpan.FromSeconds(1),
                        RecoveryFolderTimeout = TimeSpan.FromSeconds(2),
                        BackupFolderReader = folder =>
                        {
                            if (string.Equals(folder, longFolder, StringComparison.OrdinalIgnoreCase))
                            {
                                blockGate.Wait(TimeSpan.FromSeconds(30));
                                return Array.Empty<string>();
                            }

                            return null;
                        },
                    };
                    timeoutModel.ApplySettings(bothSettings);
                    DrawingRecoveryViewModel timeoutPalette = null;
                    timeoutModel.ShowDrawingRecovery = vm => timeoutPalette = vm;
                    timeoutModel.Execute("DRAWINGRECOVERY");

                    Assert.NotNull(timeoutPalette);
                    await timeoutPalette.ScanTask;

                    Assert.Equal(longFolder, Assert.Single(timeoutPalette.UnreadableFolders));
                }
                finally
                {
                    blockGate.Set();
                }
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
        public void DrawingRecovery_MappedDriveResolver_IsCachedPerDriveLetterForOneScan_AndFreshOnNextScan()
        {
            string backing = Path.Combine(_folder.FullPath, "backing");
            string autosave = Path.Combine(_folder.FullPath, "autosave");
            Directory.CreateDirectory(backing);
            Directory.CreateDirectory(autosave);
            string planA = Path.Combine(backing, "alpha.dxf");
            string planB = Path.Combine(backing, "beta.dxf");
            TestFiles.Room(out _, out _).Save(planA);
            TestFiles.Room(out _, out _).Save(planB);
            string copyA = Path.Combine(backing, "alpha.autosave.dxf");
            string copyB = Path.Combine(backing, "beta.autosave.dxf");
            File.Copy(planA, copyA);
            File.Copy(planB, copyB);

            var settings = new GlobalSettings { AutosaveFolder = autosave };
            var start = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
            settings.NoteFileOpened(@"Z:\plans\alpha.dxf", start);
            settings.NoteFileOpened(@"Z:\plans\beta.dxf", start.AddMinutes(1));
            settings.NoteFileOpened(@"Z:\other\gamma.dxf", start.AddMinutes(2));
            settings.NoteFileOpened(@"Z:\more\delta.dxf", start.AddMinutes(3));
            settings.NoteFileOpened(@"\\fileserver\cadshare\plans\epsilon.dxf", start.AddMinutes(4));

            var driveCalls = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var model = new MainViewModel
            {
                RecoveryInitialWait = TimeSpan.FromSeconds(5),
                MappedDriveResolver = drive =>
                {
                    driveCalls.AddOrUpdate(drive, 1, (_, count) => count + 1);
                    return string.Equals(drive, "Z:", StringComparison.OrdinalIgnoreCase)
                        ? @"\\fileserver\cadshare"
                        : null;
                },
                BackupFolderReader = folder =>
                    string.Equals(folder, @"\\fileserver\cadshare\plans", StringComparison.OrdinalIgnoreCase)
                        ? new[] { copyA, copyB }
                        : null,
            };
            model.ApplySettings(settings);

            DrawingRecoveryViewModel palette = null;
            model.ShowDrawingRecovery = vm => palette = vm;
            model.Execute("DRAWINGRECOVERY");

            Assert.NotNull(palette);
            Assert.Equal(2, palette.Copies.Count);
            Assert.Equal(1, driveCalls["Z:"]);

            // A second DRAWINGRECOVERY starts a fresh per-scan cache so drive remappings are picked up.
            model.Execute("DRAWINGRECOVERY");
            Assert.Equal(2, driveCalls["Z:"]);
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
