using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// What was left of the acad.pgp gap list in round 3, item R3.2, that is the window's own: OPEN typed, DRAWINGRECOVERY, and
    /// the quick views QVDRAWING and QVLAYOUT with their CLOSE, which show and hide the Drawings list and the Model and layout
    /// tabs, the presenter's own quick views; no thumbnails are drawn.
    /// </summary>
    public sealed partial class MainViewModel
    {
        private bool _startupRecoveryOffered;

        /// <summary>Optional folder reader used by tests in place of <see cref="Directory.GetFiles(string, string)"/>.</summary>
        internal Func<string, IReadOnlyList<string>> BackupFolderReader { get; set; }

        /// <summary>Optional mapped-drive-to-UNC resolver used by tests in place of Win32 <c>WNetGetConnectionW</c>.</summary>
        internal Func<string, string> MappedDriveResolver { get; set; }

        /// <summary>How long the palette waits for fast local folders before showing what is ready and continuing in the background.</summary>
        internal TimeSpan RecoveryInitialWait { get; set; } = TimeSpan.FromMilliseconds(200);

        /// <summary>Per-folder time limit before a slow or offline folder is reported unreadable rather than waited on.</summary>
        internal TimeSpan RecoveryFolderTimeout { get; set; } = TimeSpan.FromSeconds(3);

        /// <summary>
        /// Gets or sets whether the Model and layout tabs at the foot of the window are shown: LAYOUTTAB 1/0, QVLAYOUT and
        /// QVLAYOUTCLOSE show and hide them, persisted in <see cref="GlobalSettings.ShowLayoutTabs"/>.
        /// </summary>
        public bool AreSpaceTabsShown
        {
            get => _settings.ShowLayoutTabs;
            set => SetSpaceTabsShown(value);
        }

        /// <summary>
        /// Gets or sets how the workspace shows the Drawing Recovery Manager palette, which DRAWINGRECOVERY shows; with none,
        /// the copies are listed on the command line and one is asked by its number.
        /// </summary>
        public Action<DrawingRecoveryViewModel> ShowDrawingRecovery { get; set; }

        /// <summary>
        /// Opens the Drawing Recovery Manager palette once at start when a dead session left a stale lock marker in
        /// <see cref="AutosaveFolder"/> whose autosave copies still exist on disk, matching AutoCAD 2021. Skips live
        /// sessions' markers and scans nothing when no stale marker exists.
        /// </summary>
        internal bool OfferRecoveryAtStart()
        {
            if (_startupRecoveryOffered || ShowDrawingRecovery == null)
            {
                return false;
            }

            _startupRecoveryOffered = true;
            string autosaveFolder = AutosaveFolder;
            List<DeadSessionMarker> deadMarkers = ReadDeadSessionAutosaveMarkers(autosaveFolder);

            if (deadMarkers.Count == 0)
            {
                return false;
            }

            Func<string, string> resolveDrive = CreateDriveResolver();
            string autosaveKey = CanonicalFolderKey(
                Path.GetDirectoryName(Path.GetFullPath(Path.Combine(autosaveFolder, "x"))),
                resolveDrive
            );
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var copies = new List<BackupCopy>();
            var markersToDelete = new List<string>();
            var markersToRewrite = new List<(string MarkerPath, List<string> KeptPaths)>();

            foreach (DeadSessionMarker marker in deadMarkers)
            {
                var keptPaths = new List<string>();

                foreach (string rawPath in marker.Paths)
                {
                    string full = GlobalSettings.RootedFolder(rawPath);

                    if (full == null)
                    {
                        continue;
                    }

                    CadFileProbe probe = CadPaths.ProbeFile(full);

                    if (probe == CadFileProbe.Inaccessible)
                    {
                        keptPaths.Add(rawPath);
                        continue;
                    }

                    if (probe != CadFileProbe.Exists)
                    {
                        continue;
                    }

                    string canonicalFile = CanonicalFileKey(full, resolveDrive);

                    if (!seen.Add(canonicalFile))
                    {
                        continue;
                    }

                    try
                    {
                        if (TryMakeBackupCopy(full, autosaveKey, resolveDrive, out BackupCopy copy))
                        {
                            copies.Add(copy);
                        }
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        keptPaths.Add(rawPath);
                    }
                }

                if (keptPaths.Count == 0)
                {
                    markersToDelete.Add(marker.MarkerPath);
                }
                else if (keptPaths.Count < marker.Paths.Count)
                {
                    markersToRewrite.Add((marker.MarkerPath, keptPaths));
                }
            }

            if (copies.Count > 0)
            {
                ShowRecoveryPalette(SortBackupCopies(copies));
            }

            foreach (string marker in markersToDelete)
            {
                DeleteAutosaveFile(marker);
            }

            foreach ((string markerPath, List<string> kept) in markersToRewrite)
            {
                try
                {
                    CadSettingsFile.ReplacingText(markerPath, string.Join("\n", kept) + "\n", new UTF8Encoding(false));
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            }

            return copies.Count > 0;
        }

        /// <summary>The Drawing Recovery Manager over the copies autosave keeps, scanning folders off the UI thread with a per-folder timeout; false with no palette to show.</summary>
        private bool ShowRecoveryPalette()
        {
            if (ShowDrawingRecovery == null)
            {
                return false;
            }

            Func<string, string> resolveDrive = CreateDriveResolver();
            List<FolderCandidate> candidates = CollectBackupFolders(resolveDrive, out string autosaveNormalized);

            if (candidates.Count == 0)
            {
                return ShowRecoveryPalette(Array.Empty<BackupCopy>());
            }

            SynchronizationContext uiContext = SynchronizationContext.Current;
            Dispatcher uiDispatcher = System.Windows.Application.Current?.Dispatcher;
            var scanCts = new CancellationTokenSource();
            bool handedOff = false;

            try
            {
                Func<string, IReadOnlyList<string>> readFolder = BackupFolderReader ?? DefaultReadBackupFolder;
                TimeSpan folderTimeout = RecoveryFolderTimeout;
                Task<FolderScanResult>[] tasks = StartBackupFolderScans(
                    candidates,
                    autosaveNormalized,
                    resolveDrive,
                    readFolder,
                    buildRows: true,
                    folderTimeout,
                    scanCts.Token
                );

                Task allTasks = Task.WhenAll(tasks);
                TimeSpan initialWait = RecoveryInitialWait;

                if (initialWait > TimeSpan.Zero && !allTasks.IsCompleted)
                {
                    using (var initialCts = new CancellationTokenSource())
                    {
                        Task initialDelay = Task.Delay(initialWait, initialCts.Token);
                        Task first = Task.WhenAny(allTasks, initialDelay).GetAwaiter().GetResult();

                        if (first == allTasks)
                        {
                            initialCts.Cancel();
                        }
                    }
                }

                var stateLock = new object();
                var entriesByCanonical = new Dictionary<string, BackupEntry>(StringComparer.OrdinalIgnoreCase);
                var byPath = new Dictionary<string, BackupCopy>(StringComparer.OrdinalIgnoreCase);
                var unreadable = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
                var remaining = new List<Task<FolderScanResult>>();

                foreach (Task<FolderScanResult> task in tasks)
                {
                    if (task.IsCompleted)
                    {
                        MergeScanResult(task.GetAwaiter().GetResult(), entriesByCanonical, byPath, unreadable);
                    }
                    else
                    {
                        remaining.Add(task);
                    }
                }

                List<BackupFileRow> initialRows = SortedRowsOf(entriesByCanonical.Values);
                List<string> initialUnreadable = SortedUnreadableOf(unreadable);
                bool stillScanning = remaining.Count > 0;

                var palette = new DrawingRecoveryViewModel(
                    initialRows,
                    path =>
                    {
                        BackupCopy copy;

                        lock (stateLock)
                        {
                            byPath.TryGetValue(path, out copy);
                        }

                        if (copy != null)
                        {
                            OpenBackupCopy(copy);
                        }
                        else
                        {
                            Open(path);
                        }
                    },
                    isScanning: stillScanning,
                    unreadableFolders: initialUnreadable,
                    cancelScan: () =>
                    {
                        try
                        {
                            scanCts.Cancel();
                        }
                        catch (ObjectDisposedException) { }
                    }
                );

                ShowDrawingRecovery(palette);

                if (stillScanning)
                {
                    palette.ScanTask = ContinueRecoveryScanAsync(
                        remaining,
                        palette,
                        stateLock,
                        entriesByCanonical,
                        byPath,
                        unreadable,
                        uiContext,
                        uiDispatcher,
                        scanCts
                    );
                    handedOff = true;
                }
            }
            finally
            {
                if (!handedOff)
                {
                    try
                    {
                        scanCts.Cancel();
                    }
                    catch (ObjectDisposedException) { }

                    scanCts.Dispose();
                }
            }

            return true;
        }

        private static async Task ContinueRecoveryScanAsync(
            List<Task<FolderScanResult>> remaining,
            DrawingRecoveryViewModel palette,
            object stateLock,
            Dictionary<string, BackupEntry> entriesByCanonical,
            Dictionary<string, BackupCopy> byPath,
            SortedSet<string> unreadable,
            SynchronizationContext uiContext,
            Dispatcher uiDispatcher,
            CancellationTokenSource scanCts
        )
        {
            try
            {
                while (remaining.Count > 0 && !scanCts.IsCancellationRequested)
                {
                    Task<FolderScanResult> finished = await Task.WhenAny(remaining).ConfigureAwait(false);
                    remaining.Remove(finished);
                    FolderScanResult result = await finished.ConfigureAwait(false);

                    if (scanCts.IsCancellationRequested)
                    {
                        break;
                    }

                    List<BackupFileRow> rowsSnapshot;
                    List<string> unreadableSnapshot;
                    bool stillScanning = remaining.Count > 0;

                    lock (stateLock)
                    {
                        MergeScanResult(result, entriesByCanonical, byPath, unreadable);
                        rowsSnapshot = SortedRowsOf(entriesByCanonical.Values);
                        unreadableSnapshot = SortedUnreadableOf(unreadable);
                    }

                    await InvokeOnUi(uiContext, uiDispatcher, () =>
                        {
                            if (!scanCts.IsCancellationRequested)
                            {
                                palette.ApplyScanUpdate(rowsSnapshot, unreadableSnapshot, stillScanning);
                            }
                        })
                        .ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                // Palette closed or UI dispatcher shut down while scanning remaining folders.
            }
            finally
            {
                scanCts.Dispose();
            }
        }

        private static Task InvokeOnUi(SynchronizationContext uiContext, Dispatcher uiDispatcher, Action action)
        {
            if (uiContext != null)
            {
                var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                uiContext.Post(
                    _ =>
                    {
                        try
                        {
                            action();
                            tcs.TrySetResult(true);
                        }
                        catch (Exception ex)
                        {
                            tcs.TrySetException(ex);
                        }
                    },
                    null
                );
                return tcs.Task;
            }

            if (uiDispatcher != null && !uiDispatcher.HasShutdownStarted && !uiDispatcher.HasShutdownFinished)
            {
                return uiDispatcher.InvokeAsync(action).Task;
            }

            action();
            return Task.CompletedTask;
        }

        private bool ShowRecoveryPalette(IReadOnlyList<BackupCopy> copies)
        {
            if (ShowDrawingRecovery == null)
            {
                return false;
            }

            var byPath = new Dictionary<string, BackupCopy>(StringComparer.OrdinalIgnoreCase);

            foreach (BackupCopy copy in copies)
            {
                byPath[copy.Path] = copy;
            }

            IEnumerable<BackupFileRow> rows = copies.Select(b => new BackupFileRow(
                b.Path,
                Path.HasExtension(b.Original) ? b.Original : b.Original + ".dxf"
            ));
            ShowDrawingRecovery(new DrawingRecoveryViewModel(rows, path =>
                {
                    if (byPath.TryGetValue(path, out BackupCopy copy))
                    {
                        OpenBackupCopy(copy);
                    }
                    else
                    {
                        Open(path);
                    }
                }));
            return true;
        }

        /// <summary>
        /// Opens a copy chosen in Drawing Recovery: a named drawing's copy by its path, or an untitled drawing's copy from
        /// <see cref="AutosaveFolder"/> as an untitled drawing so Save asks Save As and Recent Documents is not polluted.
        /// </summary>
        private void OpenBackupCopy(BackupCopy copy)
        {
            if (!copy.IsUntitled)
            {
                Open(copy.Path);
                return;
            }

            OpenUntitledRecoveryCopy(copy);
        }

        private void OpenUntitledRecoveryCopy(BackupCopy copy)
        {
            string full = Path.GetFullPath(copy.Path);
            string title = Path.HasExtension(copy.Original)
                ? copy.Original
                : CadTexts.Format("ui.main.title.dxf", copy.Original);
            CadDocument untitled = ReadUntitledDocument(full, () => title, out Exception failure);

            if (untitled != null)
            {
                PresentRecovered(untitled, null);
            }
            else
            {
                OpenRecovered(full, failure, noteRecent: false);
            }
        }

        private void AddPgpR32WindowCommands(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("OPEN", OpenBody));
            registry.Add(new CadCommand("DRAWINGRECOVERY", DrawingRecoveryBody));
            registry.Add(new CadCommand("QVDRAWING", c => RunWindow(() => IsFileListShown = true)));
            registry.Add(new CadCommand("QVDRAWINGCLOSE", c => RunWindow(() => IsFileListShown = false)));
            registry.Add(new CadCommand("QVLAYOUT", c => RunWindow(() => AreSpaceTabsShown = true)));
            registry.Add(new CadCommand("QVLAYOUTCLOSE", c => RunWindow(() => AreSpaceTabsShown = false)));
            registry.Add(new CadCommand("FILETAB", c => RunWindow(() => IsFileTabsShown = true)));
            registry.Add(new CadCommand("FILETABCLOSE", c => RunWindow(() => IsFileTabsShown = false)));
        }

        /// <summary>
        /// The command name in capitals without AutoCAD's leading <c>_</c> (international) and <c>.</c> (built-in) prefixes:
        /// <c>_NEW</c>, <c>.NEW</c>, <c>_.NEW</c> and <c>._NEW</c> are <c>NEW</c>; a word of prefixes alone is empty.
        /// </summary>
        private static string WithoutCommandPrefixes(string word) =>
            (word ?? string.Empty).Trim().TrimStart('_', '.').ToUpperInvariant();

        /// <summary>
        /// Whether a button or menu command can run through <see cref="Execute"/> with no drawing open: MCPCONFIG, RECOVER,
        /// DRAWINGRECOVERY (DRM), NEWSHEETSET, OPENSHEETSET, SHEETSET, SHEETSETHIDE, ALIASEDIT, CHECKUPDATES, ABOUT and HELP.
        /// </summary>
        private static bool CanRunWithoutDocument(string word)
        {
            if (string.IsNullOrWhiteSpace(word))
            {
                return false;
            }

            switch (WithoutCommandPrefixes(word))
            {
                case McpConfigName:
                case "ALIASEDIT":
                case "CHECKUPDATES":
                case "ABOUT":
                case "HELP":
                case "RECOVER":
                case "DRAWINGRECOVERY":
                case "DRM":
                case "NEWSHEETSET":
                case "OPENSHEETSET":
                case "SHEETSET":
                case "SHEETSETHIDE":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Runs a command that needs no drawing, typed or as an alias, with none open: OPEN (and OPENURL and DXFIN),
        /// RECOVER, DRAWINGRECOVERY (DRM), NEWSHEETSET, OPENSHEETSET, SHEETSET, SHEETSETHIDE, FILETAB, FILETABCLOSE and the quick
        /// views.
        /// </summary>
        private bool RunPgpR32CommandWithoutDocument(string word)
        {
            switch (WithoutCommandPrefixes(word))
            {
                case "OPEN":
                case "OPENURL":
                case "DXFIN":
                    RequestOpenDialog();
                    return true;
                case "RECOVER":
                    RecoverWithoutDocument();
                    return true;
                case "NEWSHEETSET":
                    NewSheetSetWithoutDocument();
                    return true;
                case "OPENSHEETSET":
                    OpenSheetSetWithoutDocument();
                    return true;
                case "SHEETSET":
                    ShowSheetSetWithoutDocument();
                    return true;
                case "SHEETSETHIDE":
                    HideSheetSetWithoutDocument();
                    return true;
                case "QVDRAWING":
                case "QVD":
                    IsFileListShown = true;
                    return true;
                case "FILETAB":
                    IsFileTabsShown = true;
                    return true;
                case "QVDRAWINGCLOSE":
                case "QVDC":
                    IsFileListShown = false;
                    return true;
                case "FILETABCLOSE":
                    IsFileTabsShown = false;
                    return true;
                case "QVLAYOUT":
                case "QVL":
                    AreSpaceTabsShown = true;
                    return true;
                case "QVLAYOUTCLOSE":
                case "QVLC":
                    AreSpaceTabsShown = false;
                    return true;
                case "DRAWINGRECOVERY":
                case "DRM":
                    if (ShowRecoveryPalette())
                    {
                        return true;
                    }

                    IReadOnlyList<BackupCopy> foundCopies = BackupCopies(out IReadOnlyList<string> unreadableFolders);

                    foreach (string unreadableFolder in unreadableFolders)
                    {
                        Say(CadTexts.Line("ui.main.could-not-read-backup-folder", unreadableFolder));
                    }

                    IReadOnlyList<string> lines = BackupLines(foundCopies, out IReadOnlyList<BackupCopy> listed);

                    foreach (string line in lines)
                    {
                        Say(line);
                    }

                    if (listed.Count > 0)
                    {
                        Say(CadTexts.Get("ui.main.open-the-one-wanted-with-open"));
                    }

                    return true;
                default:
                    return false;
            }
        }

        /// <summary>The window's Open dialog; with no window to show it, a line that Ctrl+O does.</summary>
        private void RequestOpenDialog()
        {
            if (OpenRequested == null)
            {
                Say(CadTexts.Get("ui.main.open-is-shown-by-the-window"));
            }
            else
            {
                OpenRequested(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// OPEN: the window's Open dialog; with FILEDIA 0, "Enter name of drawing to open:" on the command line, the drawing
        /// opened once the command has ended. A name with no extension is looked for as .dwg and then as .dxf, and one with no
        /// folder in the folder of the drawing shown and then in the folder the app runs in; a file not found is told, "Cannot
        /// find the specified drawing file."
        /// </summary>
        private IEnumerable<CadPrompt> OpenBody(CadCommandContext c)
        {
            if (c.Session.FileDialogs)
            {
                _afterCommand = RequestOpenDialog;
                yield break;
            }

            yield return CadPrompt.ForString(CadTexts.Get("ui.main.enter-name-of-drawing-to-open"));
            string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;

            if (typed.Length == 0)
            {
                yield break;
            }

            string found = FindDrawing(c.Document, typed);

            if (found == null)
            {
                c.Write(CadTexts.Get("ui.main.cannot-find-the-specified-drawing-file"));
                yield break;
            }

            // Asked for on the command line, as a script or LISP does: a damaged DWG puts no question.
            _afterCommand = () =>
            {
                _openUnasked = true;

                try
                {
                    Open(found);
                }
                finally
                {
                    _openUnasked = false;
                }
            };
        }

        /// <summary>The file a name typed names: as it is, then with .dwg and with .dxf where it has no extension; null where there is none.</summary>
        private static string FindDrawing(CadDocument document, string typed)
        {
            var folders = new List<string>();
            string[] names;

            try
            {
                if (Path.IsPathRooted(typed))
                {
                    folders.Add(string.Empty);
                }
                else
                {
                    if (document.HasFile && !string.IsNullOrEmpty(document.FileName))
                    {
                        folders.Add(Path.GetDirectoryName(Path.GetFullPath(document.FileName)));
                    }

                    folders.Add(Directory.GetCurrentDirectory());
                }

                names = Path.HasExtension(typed) ? new[] { typed } : new[] { typed, typed + ".dwg", typed + ".dxf" };
            }
            catch (Exception ex)
                when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                return null;
            }

            foreach (string folder in folders)
            {
                foreach (string name in names)
                {
                    try
                    {
                        string path = folder.Length == 0 ? name : Path.Combine(folder, name);

                        if (File.Exists(path))
                        {
                            return Path.GetFullPath(path);
                        }
                    }
                    catch (Exception ex)
                        when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
                    {
                        // A name that is no path names no file.
                    }
                }
            }

            return null;
        }

        /// <summary>A copy autosave kept beside a drawing or in the autosave folder: its file, the drawing it is a copy of, its age (0 for the one copy autosave writes now, else the number older versions gave their copies), and whether it is a copy of an untitled drawing.</summary>
        internal sealed class BackupCopy
        {
            public BackupCopy(string path, string original, int age, bool isUntitled = false)
            {
                Path = path;
                Original = original;
                Age = age;
                IsUntitled = isUntitled;
            }

            public string Path { get; }

            public string Original { get; }

            public int Age { get; }

            public bool IsUntitled { get; }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetLongPathNameW", SetLastError = true)]
        private static extern uint GetLongPathName(string shortPath, StringBuilder longPath, uint size);

        [DllImport("mpr.dll", CharSet = CharSet.Unicode, EntryPoint = "WNetGetConnectionW")]
        private static extern int WNetGetConnection(string localName, StringBuilder remoteName, ref int length);

        private readonly struct FolderCandidate
        {
            public FolderCandidate(string folder, string cheapKey)
            {
                Folder = folder;
                CheapKey = cheapKey;
            }

            public string Folder { get; }

            public string CheapKey { get; }
        }

        private readonly struct BackupEntry
        {
            public BackupEntry(BackupCopy copy, BackupFileRow row, string canonicalPath)
            {
                Copy = copy;
                Row = row;
                CanonicalPath = canonicalPath;
            }

            public BackupCopy Copy { get; }

            public BackupFileRow Row { get; }

            public string CanonicalPath { get; }
        }

        private sealed class FolderScanResult
        {
            public static readonly FolderScanResult Empty = new FolderScanResult(Array.Empty<BackupEntry>(), null);

            public FolderScanResult(IReadOnlyList<BackupEntry> entries, string unreadableFolder)
            {
                Entries = entries;
                UnreadableFolder = unreadableFolder;
            }

            public IReadOnlyList<BackupEntry> Entries { get; }

            public string UnreadableFolder { get; }

            public static FolderScanResult Unreadable(string folder) =>
                new FolderScanResult(Array.Empty<BackupEntry>(), folder);
        }

        private static string TrimFolderPath(string full)
        {
            string trimmed = full.TrimEnd('\\', '/');

            if (trimmed.Length == 0)
            {
                return full;
            }

            // Keep a drive root like "C:\" intact ("C:" without a slash is drive-relative on Windows).
            if (trimmed.Length == 2 && trimmed[1] == ':')
            {
                return trimmed + "\\";
            }

            return trimmed;
        }

        private static string NormalizeFolderPath(string path) => TrimFolderPath(Path.GetFullPath(path));

        /// <summary>Creates a per-scan drive resolver that caches each drive letter once across the scan (thread-safe for parallel folder workers).</summary>
        private Func<string, string> CreateDriveResolver()
        {
            Func<string, string> inner = MappedDriveResolver ?? TryResolveMappedDrive;
            var cache = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            return drive => cache.GetOrAdd(drive, inner);
        }

        /// <summary>Looks up the UNC root of a mapped network drive (e.g. <c>Z:</c> -> <c>\\server\share</c>) from the local redirector table without contacting the server.</summary>
        private static string TryResolveMappedDrive(string driveColon)
        {
            const int NoError = 0;
            const int ErrorMoreData = 234;
            const int ErrorConnectionUnavail = 1201;

            try
            {
                if (new DriveInfo(driveColon).DriveType == DriveType.Fixed)
                {
                    return null;
                }
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException)
            {
                // Fall through to WNetGetConnectionW.
            }

            int length = 512;
            var remote = new StringBuilder(length);
            int code = WNetGetConnection(driveColon, remote, ref length);

            if (code == ErrorMoreData && length > remote.Capacity)
            {
                remote = new StringBuilder(length);
                code = WNetGetConnection(driveColon, remote, ref length);
            }

            if ((code == NoError || code == ErrorConnectionUnavail) && remote.Length > 0)
            {
                return remote.ToString().TrimEnd('\\', '/');
            }

            return null;
        }

        private static string ResolveMappedDrivePath(string normalizedPath, Func<string, string> resolveDrive)
        {
            if (
                string.IsNullOrEmpty(normalizedPath)
                || normalizedPath.Length < 2
                || normalizedPath[1] != ':'
                || !(
                    (normalizedPath[0] >= 'A' && normalizedPath[0] <= 'Z')
                    || (normalizedPath[0] >= 'a' && normalizedPath[0] <= 'z')
                )
            )
            {
                return normalizedPath;
            }

            string drive = char.ToUpperInvariant(normalizedPath[0]) + ":";
            string remote = resolveDrive(drive);

            if (string.IsNullOrEmpty(remote))
            {
                return normalizedPath;
            }

            string cleanRemote = remote.Replace('/', '\\').TrimEnd('\\');
            string rest = normalizedPath.Substring(2).TrimStart('\\', '/');
            return rest.Length == 0 ? cleanRemote : cleanRemote + "\\" + rest;
        }

        /// <summary>Expands 8.3 short path components using Win32 <c>GetLongPathNameW</c>; skips P/Invoke when no <c>~</c> is present.</summary>
        private static string ExpandLongPath(string full)
        {
            if (string.IsNullOrEmpty(full) || full.IndexOf('~') < 0)
            {
                return full;
            }

            var buffer = new StringBuilder(1024);
            uint length = GetLongPathName(full, buffer, (uint)buffer.Capacity);

            if (length >= buffer.Capacity)
            {
                buffer = new StringBuilder((int)length + 1);
                length = GetLongPathName(full, buffer, (uint)buffer.Capacity);
            }

            return length > 0 && length < buffer.Capacity ? buffer.ToString() : full;
        }

        /// <summary>Cheap canonical folder key with no filesystem or network I/O: full normalized path plus mapped-drive-to-UNC lookup.</summary>
        private static string CheapCanonicalFolderKey(string normalizedFolder, Func<string, string> resolveDrive) =>
            TrimFolderPath(ResolveMappedDrivePath(normalizedFolder, resolveDrive));

        /// <summary>Canonical folder key including mapped-drive-to-UNC and 8.3 long-path expansion.</summary>
        private static string CanonicalFolderKey(string folder, Func<string, string> resolveDrive)
        {
            if (string.IsNullOrEmpty(folder))
            {
                return string.Empty;
            }

            string normalized = NormalizeFolderPath(folder);
            string unmapped = ResolveMappedDrivePath(normalized, resolveDrive);
            return TrimFolderPath(ExpandLongPath(unmapped));
        }

        /// <summary>Canonical file key including mapped-drive-to-UNC and 8.3 long-path expansion.</summary>
        private static string CanonicalFileKey(string fullFilePath, Func<string, string> resolveDrive)
        {
            string full = Path.GetFullPath(fullFilePath);
            string unmapped = ResolveMappedDrivePath(full, resolveDrive);
            return ExpandLongPath(unmapped);
        }

        /// <summary>Adds the folder of a rooted drawing path to <paramref name="folders"/>, deduplicating cheap spellings (case, trailing slash, mapped drive vs UNC); empty, relative or malformed paths are skipped.</summary>
        private static void AddBackupFolder(
            IDictionary<string, FolderCandidate> folders,
            string path,
            Func<string, string> resolveDrive
        )
        {
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            try
            {
                if (!Path.IsPathRooted(path))
                {
                    return;
                }

                string rawFolder = Path.GetDirectoryName(Path.GetFullPath(path));

                if (string.IsNullOrEmpty(rawFolder))
                {
                    return;
                }

                string folder = TrimFolderPath(rawFolder);
                string cheapKey = CheapCanonicalFolderKey(folder, resolveDrive);

                if (!folders.TryGetValue(cheapKey, out FolderCandidate existing))
                {
                    folders[cheapKey] = new FolderCandidate(folder, cheapKey);
                }
                else if (
                    !string.Equals(existing.Folder, cheapKey, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(folder, cheapKey, StringComparison.OrdinalIgnoreCase)
                )
                {
                    // When both a mapped drive and its UNC path appear, prefer the canonical UNC spelling deterministically.
                    folders[cheapKey] = new FolderCandidate(folder, cheapKey);
                }
            }
            catch (Exception ex)
                when (ex is ArgumentException
                    || ex is NotSupportedException
                    || ex is PathTooLongException
                    || ex is System.Security.SecurityException
                )
            {
                // A malformed or unreadable path names no folder to scan.
            }
        }

        /// <summary>Parses one autosave file path into a <see cref="BackupCopy"/>, stripping untitled tokens inside <paramref name="autosaveKey"/>.</summary>
        private static bool TryMakeBackupCopy(
            string path,
            string autosaveKey,
            Func<string, string> resolveDrive,
            out BackupCopy copy
        )
        {
            copy = null;

            if (!TryParseAutosaveCopy(path, out string original, out int age))
            {
                return false;
            }

            string folder = Path.GetDirectoryName(path);
            string folderKey = CanonicalFolderKey(folder, resolveDrive);
            bool inAutosaveFolder =
                !string.IsNullOrEmpty(autosaveKey)
                && string.Equals(folderKey, autosaveKey, StringComparison.OrdinalIgnoreCase);
            bool isUntitled = false;

            if (inAutosaveFolder)
            {
                if (TryStripAutosaveToken(original, out string stripped))
                {
                    original = stripped;
                    isUntitled = true;
                }
                else
                {
                    string namedPath = Path.Combine(folder, Path.HasExtension(original) ? original : original + ".dxf");
                    isUntitled = !File.Exists(namedPath);
                }
            }

            copy = new BackupCopy(path, original, age, isUntitled);
            return true;
        }

        /// <summary>Orders backup copies deterministically by folder, original drawing name, age (newest first) and full path.</summary>
        private static IReadOnlyList<BackupCopy> SortBackupCopies(IEnumerable<BackupCopy> copies) =>
            OrderBackupCopies(copies, b => b).ToList();

        private static List<BackupFileRow> SortedRowsOf(IEnumerable<BackupEntry> entries) =>
            OrderBackupCopies(entries, e => e.Copy).Select(e => e.Row).ToList();

        private static IEnumerable<T> OrderBackupCopies<T>(IEnumerable<T> items, Func<T, BackupCopy> copyOf) =>
            items
                .OrderBy(i => Path.GetDirectoryName(copyOf(i).Path), StringComparer.OrdinalIgnoreCase)
                .ThenBy(i => Path.GetDirectoryName(copyOf(i).Path), StringComparer.Ordinal)
                .ThenBy(i => copyOf(i).Original, StringComparer.OrdinalIgnoreCase)
                .ThenBy(i => copyOf(i).Original, StringComparer.Ordinal)
                .ThenBy(i => copyOf(i).Age)
                .ThenBy(i => copyOf(i).Path, StringComparer.OrdinalIgnoreCase)
                .ThenBy(i => copyOf(i).Path, StringComparer.Ordinal);

        private static List<string> SortedUnreadableOf(IEnumerable<string> folders) =>
            folders.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ThenBy(f => f, StringComparer.Ordinal).ToList();

        private static IReadOnlyList<string> DefaultReadBackupFolder(string folder)
        {
            try
            {
                return Directory.GetFiles(folder, "*.autosave*");
            }
            catch (DirectoryNotFoundException)
            {
                return null;
            }
        }

        private List<FolderCandidate> CollectBackupFolders(
            Func<string, string> resolveDrive,
            out string autosaveNormalized
        )
        {
            var folders = new Dictionary<string, FolderCandidate>(StringComparer.OrdinalIgnoreCase);

            foreach (
                KnownFile file in _files
                    .Values.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(f => f.Path, StringComparer.Ordinal)
            )
            {
                AddBackupFolder(
                    folders,
                    file.Document != null && file.Document.HasFile ? file.Document.FileName : file.Path,
                    resolveDrive
                );
            }

            // The folders not listed yet, the DRAWINGS list being closed, are looked in as the listed ones are.
            foreach (string folder in _foldersToList)
            {
                AddBackupFolder(folders, Path.Combine(folder, "x"), resolveDrive);
            }

            foreach (GlobalRecentFile recent in _settings.RecentFiles)
            {
                AddBackupFolder(folders, recent.Path, resolveDrive);
            }

            string autosaveProbe = Path.Combine(AutosaveFolder, "x");
            AddBackupFolder(folders, autosaveProbe, resolveDrive);
            autosaveNormalized = TrimFolderPath(Path.GetDirectoryName(Path.GetFullPath(autosaveProbe)));

            return folders
                .Values.OrderBy(c => c.CheapKey, StringComparer.OrdinalIgnoreCase)
                .ThenBy(c => c.CheapKey, StringComparer.Ordinal)
                .ToList();
        }

        private static Task<FolderScanResult>[] StartBackupFolderScans(
            List<FolderCandidate> candidates,
            string autosaveNormalized,
            Func<string, string> resolveDrive,
            Func<string, IReadOnlyList<string>> readFolder,
            bool buildRows,
            TimeSpan timeout,
            CancellationToken cancellation
        )
        {
            var dedupLock = new object();
            var scannedCanonical = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var autosaveCanonical = new Lazy<string>(() => CanonicalFolderKey(autosaveNormalized, resolveDrive));
            var tasks = new Task<FolderScanResult>[candidates.Count];

            for (int i = 0; i < candidates.Count; i++)
            {
                FolderCandidate candidate = candidates[i];
                tasks[i] = ScanOneFolderWithTimeoutAsync(candidate, timeout, cancellation, reportCanonical =>
                    ScanFolderCandidate(
                        candidate,
                        autosaveCanonical,
                        resolveDrive,
                        readFolder,
                        buildRows,
                        dedupLock,
                        scannedCanonical,
                        reportCanonical
                    )
                );
            }

            return tasks;
        }

        private static FolderScanResult ScanFolderCandidate(
            FolderCandidate candidate,
            Lazy<string> autosaveCanonical,
            Func<string, string> resolveDrive,
            Func<string, IReadOnlyList<string>> readFolder,
            bool buildRows,
            object dedupLock,
            HashSet<string> scannedCanonical,
            Action<string> reportCanonical
        )
        {
            string expanded = TrimFolderPath(ExpandLongPath(candidate.Folder));
            string canonical = TrimFolderPath(ExpandLongPath(ResolveMappedDrivePath(expanded, resolveDrive)));
            reportCanonical(canonical);

            lock (dedupLock)
            {
                if (!scannedCanonical.Add(canonical))
                {
                    return FolderScanResult.Empty;
                }
            }

            string scanFolder = string.Equals(candidate.Folder, expanded, StringComparison.OrdinalIgnoreCase)
                ? candidate.Folder
                : expanded;

            IReadOnlyList<string> names;

            try
            {
                names = readFolder(scanFolder);
            }
            catch (DirectoryNotFoundException)
            {
                return FolderScanResult.Empty;
            }
            catch (Exception ex)
                when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
            {
                return FolderScanResult.Unreadable(canonical);
            }

            if (names == null || names.Count == 0)
            {
                return FolderScanResult.Empty;
            }

            string autosaveKey = autosaveCanonical.Value;
            var entries = new List<BackupEntry>(names.Count);

            foreach (string path in names)
            {
                try
                {
                    if (!TryMakeBackupCopy(path, autosaveKey, resolveDrive, out BackupCopy copy))
                    {
                        continue;
                    }

                    BackupFileRow row = buildRows
                        ? new BackupFileRow(
                            copy.Path,
                            Path.HasExtension(copy.Original) ? copy.Original : copy.Original + ".dxf"
                        )
                        : null;
                    string canonicalFile = CanonicalFileKey(copy.Path, resolveDrive);
                    entries.Add(new BackupEntry(copy, row, canonicalFile));
                }
                catch (Exception ex)
                    when (ex is IOException
                        || ex is UnauthorizedAccessException
                        || ex is ArgumentException
                        || ex is NotSupportedException
                        || ex is PathTooLongException
                        || ex is System.Security.SecurityException
                    )
                {
                    // Skip unreadable or malformed entry.
                }
            }

            return new FolderScanResult(entries, null);
        }

        private static async Task<FolderScanResult> ScanOneFolderWithTimeoutAsync(
            FolderCandidate candidate,
            TimeSpan timeout,
            CancellationToken cancellation,
            Func<Action<string>, FolderScanResult> scan
        )
        {
            if (cancellation.IsCancellationRequested)
            {
                return FolderScanResult.Empty;
            }

            TimeSpan effectiveTimeout = timeout < TimeSpan.Zero ? TimeSpan.Zero : timeout;
            string reportFolder = candidate.CheapKey;

            using (var delayCts = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
            {
                var delayStarted = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
                CancellationToken delayToken = delayCts.Token;

                Task<FolderScanResult> work = Task.Factory.StartNew(
                    () =>
                    {
                        if (delayToken.IsCancellationRequested)
                        {
                            delayStarted.TrySetResult(Task.CompletedTask);
                            return FolderScanResult.Empty;
                        }

                        delayStarted.TrySetResult(Task.Delay(effectiveTimeout, delayToken));
                        return scan(canonical => Volatile.Write(ref reportFolder, canonical));
                    },
                    CancellationToken.None,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default
                );

                Task<Task> delayReady = delayStarted.Task;
                Task first = await Task.WhenAny(work, delayReady).ConfigureAwait(false);

                if (first != work)
                {
                    Task delay = await delayReady.ConfigureAwait(false);
                    first = await Task.WhenAny(work, delay).ConfigureAwait(false);
                }

                if (first == work || work.IsCompleted)
                {
                    delayCts.Cancel();
                    return await work.ConfigureAwait(false);
                }

                // Observe any later exception on the abandoned I/O task so it never surfaces as unobserved.
                _ = work.ContinueWith(
                    t =>
                    {
                        _ = t.Exception;
                    },
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously
                );

                return cancellation.IsCancellationRequested
                    ? FolderScanResult.Empty
                    : FolderScanResult.Unreadable(Volatile.Read(ref reportFolder));
            }
        }

        private static void MergeScanResult(
            FolderScanResult result,
            Dictionary<string, BackupEntry> entriesByCanonical,
            Dictionary<string, BackupCopy> byPath,
            SortedSet<string> unreadable
        )
        {
            if (result == null)
            {
                return;
            }

            if (!string.IsNullOrEmpty(result.UnreadableFolder))
            {
                unreadable.Add(result.UnreadableFolder);
            }

            foreach (BackupEntry entry in result.Entries)
            {
                if (!entriesByCanonical.ContainsKey(entry.CanonicalPath))
                {
                    entriesByCanonical[entry.CanonicalPath] = entry;
                    byPath[entry.Copy.Path] = entry.Copy;
                }
            }
        }

        /// <summary>
        /// The copies autosave left beside the drawings listed and in <see cref="AutosaveFolder"/>, in the order of the folder,
        /// the drawing and the age, the newest first: plan.autosave.dxf or plan.autosave.dwg of plan.dxf,
        /// plan.dwg.autosave.dxf of plan.dwg, untitled copies (Drawing1.dwg_a1b2c3d4.autosave.dxf), and the numbered copies
        /// older versions wrote (plan.autosave1.dxf), in each folder of the Drawings list, of the drawings open, of the recent
        /// files and of the autosave folder.
        /// </summary>
        private IReadOnlyList<BackupCopy> BackupCopies(out IReadOnlyList<string> unreadableFolders)
        {
            Func<string, string> resolveDrive = CreateDriveResolver();
            List<FolderCandidate> candidates = CollectBackupFolders(resolveDrive, out string autosaveNormalized);

            if (candidates.Count == 0)
            {
                unreadableFolders = Array.Empty<string>();
                return Array.Empty<BackupCopy>();
            }

            Func<string, IReadOnlyList<string>> readFolder = BackupFolderReader ?? DefaultReadBackupFolder;
            Task<FolderScanResult>[] tasks = StartBackupFolderScans(
                candidates,
                autosaveNormalized,
                resolveDrive,
                readFolder,
                buildRows: false,
                RecoveryFolderTimeout,
                CancellationToken.None
            );
            FolderScanResult[] results = Task.WhenAll(tasks).GetAwaiter().GetResult();

            var entriesByCanonical = new Dictionary<string, BackupEntry>(StringComparer.OrdinalIgnoreCase);
            var byPath = new Dictionary<string, BackupCopy>(StringComparer.OrdinalIgnoreCase);
            var unreadable = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (FolderScanResult result in results)
            {
                MergeScanResult(result, entriesByCanonical, byPath, unreadable);
            }

            unreadableFolders = SortedUnreadableOf(unreadable);
            return SortBackupCopies(entriesByCanonical.Values.Select(e => e.Copy));
        }

        /// <summary>The lines that list the copies: "  1  plan.autosave.dxf  12 KB  saved 2026-11-13 08:12", or that there are none; copies removed or unreadable meanwhile are skipped.</summary>
        internal static IReadOnlyList<string> BackupLines(IReadOnlyList<BackupCopy> copies) =>
            BackupLines(copies, out _);

        /// <summary>The lines that list the copies, and the copies that could still be read in the order numbered.</summary>
        internal static IReadOnlyList<string> BackupLines(
            IReadOnlyList<BackupCopy> copies,
            out IReadOnlyList<BackupCopy> listed
        )
        {
            var kept = new List<BackupCopy>(copies.Count);
            var rows = new List<string>(copies.Count);

            foreach (BackupCopy copy in copies)
            {
                string name;
                long length;
                DateTime saved;

                try
                {
                    var info = new FileInfo(copy.Path);
                    name = info.Name;
                    length = info.Length;
                    saved = info.LastWriteTime;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    continue;
                }

                kept.Add(copy);
                rows.Add(
                    CadTexts.Format(
                        "ui.main.kb-saved",
                        kept.Count.ToString(CultureInfo.InvariantCulture).PadLeft(3),
                        name,
                        Math.Max(1L, (length + 1023L) / 1024L).ToString(CultureInfo.InvariantCulture),
                        saved.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                    )
                );
            }

            listed = kept;

            if (rows.Count == 0)
            {
                return new[] { CadTexts.Get("ui.main.no-backup-files-were-found-beside") };
            }

            var lines = new List<string>(rows.Count + 1) { CadTexts.Get("ui.main.backup-files") };
            lines.AddRange(rows);
            return lines;
        }

        /// <summary>
        /// DRAWINGRECOVERY (no palette is built, so on the command line): the copies autosave keeps beside the drawings listed
        /// are listed, "Enter number of the backup file to open &lt;none&gt;:", and the one chosen is opened once the command
        /// has ended; a number out of the list is told and asked again.
        /// </summary>
        private IEnumerable<CadPrompt> DrawingRecoveryBody(CadCommandContext c)
        {
            if (ShowRecoveryPalette())
            {
                yield break;
            }

            IReadOnlyList<BackupCopy> foundCopies = BackupCopies(out IReadOnlyList<string> unreadableFolders);

            foreach (string unreadableFolder in unreadableFolders)
            {
                c.Write(CadTexts.Line("ui.main.could-not-read-backup-folder", unreadableFolder));
            }

            IReadOnlyList<string> lines = BackupLines(foundCopies, out IReadOnlyList<BackupCopy> listed);

            foreach (string line in lines)
            {
                c.Write(line);
            }

            if (listed.Count == 0)
            {
                yield break;
            }

            while (true)
            {
                yield return CadPrompt.ForString(CadTexts.Get("ui.main.enter-number-of-the-backup-file"), "none");

                if (
                    c.Input.Kind != CadInputKind.Text
                    || c.Input.Text.Trim().Length == 0
                    || c.Input.Text.Trim().Equals("none", StringComparison.OrdinalIgnoreCase)
                )
                {
                    yield break;
                }

                if (
                    int.TryParse(c.Input.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int chosen)
                    && chosen >= 1
                    && chosen <= listed.Count
                )
                {
                    BackupCopy chosenCopy = listed[chosen - 1];
                    _afterCommand = () => OpenBackupCopy(chosenCopy);
                    yield break;
                }

                c.Write(
                    CadTexts.Line(
                        "ui.main.requires-a-number-from-1-to",
                        listed.Count.ToString(CultureInfo.InvariantCulture)
                    )
                );
            }
        }
    }
}
