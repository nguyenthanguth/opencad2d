using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// What was left of the acad.pgp gap list in round 3, item R3.2, that is the window's own: OPEN typed, DRAWINGRECOVERY, and
    /// the quick views QVDRAWING and QVLAYOUT with their CLOSE, which show and hide the Drawings list and the Model and layout
    /// tabs, the presenter's own quick views; no thumbnails are drawn.
    /// </summary>
    public sealed partial class MainViewModel
    {
        private bool _spaceTabsShown = true;
        private bool _startupRecoveryOffered;

        /// <summary>
        /// Gets whether the Model and layout tabs at the foot of the window are shown: QVLAYOUT shows them, QVLAYOUTCLOSE hides
        /// them. Not kept between runs.
        /// </summary>
        public bool AreSpaceTabsShown
        {
            get => _spaceTabsShown;
            private set => Set(ref _spaceTabsShown, value);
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
            IReadOnlyList<string> crashedPaths = TakeDeadSessionAutosavePaths(autosaveFolder);

            if (crashedPaths.Count == 0)
            {
                return false;
            }

            string autosaveKey = Path.GetDirectoryName(Path.GetFullPath(Path.Combine(autosaveFolder, "x")));
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var copies = new List<BackupCopy>();

            foreach (string rawPath in crashedPaths)
            {
                try
                {
                    if (!Path.IsPathRooted(rawPath))
                    {
                        continue;
                    }

                    string full = Path.GetFullPath(rawPath);

                    if (
                        seen.Add(full)
                        && File.Exists(full)
                        && TryMakeBackupCopy(full, autosaveKey, out BackupCopy copy)
                    )
                    {
                        copies.Add(copy);
                    }
                }
                catch (Exception ex)
                    when (ex is ArgumentException
                        || ex is NotSupportedException
                        || ex is PathTooLongException
                        || ex is IOException
                        || ex is UnauthorizedAccessException
                        || ex is System.Security.SecurityException
                    )
                {
                    // Skip unreadable or malformed entries from a stale marker.
                }
            }

            if (copies.Count == 0)
            {
                return false;
            }

            ShowRecoveryPalette(SortBackupCopies(copies));
            return true;
        }

        /// <summary>The Drawing Recovery Manager over the copies autosave keeps, Open opening one; false with no palette to show.</summary>
        private bool ShowRecoveryPalette() => ShowDrawingRecovery != null && ShowRecoveryPalette(BackupCopies());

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
            string title = Path.HasExtension(copy.Original) ? copy.Original : copy.Original + ".dxf";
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
        }

        /// <summary>
        /// The command name in capitals without AutoCAD's leading <c>_</c> (international) and <c>.</c> (built-in) prefixes:
        /// <c>_NEW</c>, <c>.NEW</c>, <c>_.NEW</c> and <c>._NEW</c> are <c>NEW</c>; a word of prefixes alone is empty.
        /// </summary>
        private static string WithoutCommandPrefixes(string word) =>
            (word ?? string.Empty).Trim().TrimStart('_', '.').ToUpperInvariant();

        /// <summary>
        /// Whether a button or menu command can run through <see cref="Execute"/> with no drawing open: MCPCONFIG, RECOVER,
        /// DRAWINGRECOVERY (DRM), NEWSHEETSET and OPENSHEETSET.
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
                case "RECOVER":
                case "DRAWINGRECOVERY":
                case "DRM":
                case "NEWSHEETSET":
                case "OPENSHEETSET":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Runs a command that needs no drawing, typed or as an alias, with none open: OPEN (and OPENURL and DXFIN),
        /// RECOVER, DRAWINGRECOVERY (DRM), NEWSHEETSET, OPENSHEETSET and the quick views.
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
                case "QVDRAWING":
                case "QVD":
                    IsFileListShown = true;
                    return true;
                case "QVDRAWINGCLOSE":
                case "QVDC":
                    IsFileListShown = false;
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

                    IReadOnlyList<string> lines = BackupLines(BackupCopies(), out IReadOnlyList<BackupCopy> listed);

                    foreach (string line in lines)
                    {
                        Say(line);
                    }

                    if (listed.Count > 0)
                    {
                        Say("Open the one wanted with OPEN.");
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
                Say("OPEN is shown by the window: Ctrl+O.");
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

            yield return CadPrompt.ForString("Enter name of drawing to open");
            string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;

            if (typed.Length == 0)
            {
                yield break;
            }

            string found = FindDrawing(c.Document, typed);

            if (found == null)
            {
                c.Write("Cannot find the specified drawing file.");
                yield break;
            }

            _afterCommand = () => Open(found);
        }

        /// <summary>The file a name typed names: as it is, then with .dwg and with .dxf where it has no extension; null where there is none.</summary>
        private static string FindDrawing(CadDocument document, string typed)
        {
            var folders = new List<string>();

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

            string[] names = Path.HasExtension(typed)
                ? new[] { typed }
                : new[] { typed, typed + ".dwg", typed + ".dxf" };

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

        /// <summary>Adds the folder of a rooted drawing path to <paramref name="folders"/>; empty, relative or malformed paths are skipped.</summary>
        private static void AddBackupFolder(ISet<string> folders, string path)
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

                string folder = Path.GetDirectoryName(Path.GetFullPath(path));

                if (!string.IsNullOrEmpty(folder))
                {
                    folders.Add(folder);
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
        private static bool TryMakeBackupCopy(string path, string autosaveKey, out BackupCopy copy)
        {
            copy = null;

            if (!TryParseAutosaveCopy(path, out string original, out int age))
            {
                return false;
            }

            string folder = Path.GetDirectoryName(path);
            bool inAutosaveFolder =
                !string.IsNullOrEmpty(autosaveKey)
                && string.Equals(folder, autosaveKey, StringComparison.OrdinalIgnoreCase);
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
            copies
                .OrderBy(b => Path.GetDirectoryName(b.Path), StringComparer.OrdinalIgnoreCase)
                .ThenBy(b => Path.GetDirectoryName(b.Path), StringComparer.Ordinal)
                .ThenBy(b => b.Original, StringComparer.OrdinalIgnoreCase)
                .ThenBy(b => b.Original, StringComparer.Ordinal)
                .ThenBy(b => b.Age)
                .ThenBy(b => b.Path, StringComparer.OrdinalIgnoreCase)
                .ThenBy(b => b.Path, StringComparer.Ordinal)
                .ToList();

        /// <summary>
        /// The copies autosave left beside the drawings listed and in <see cref="AutosaveFolder"/>, in the order of the folder,
        /// the drawing and the age, the newest first: plan.autosave.dxf or plan.autosave.dwg of plan.dxf,
        /// plan.dwg.autosave.dxf of plan.dwg, untitled copies (Drawing1.dwg_a1b2c3d4.autosave.dxf), and the numbered copies
        /// older versions wrote (plan.autosave1.dxf), in each folder of the Drawings list, of the drawings open, of the recent
        /// files and of the autosave folder.
        /// </summary>
        private IReadOnlyList<BackupCopy> BackupCopies()
        {
            var folders = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (
                KnownFile file in _files
                    .Values.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(f => f.Path, StringComparer.Ordinal)
            )
            {
                AddBackupFolder(
                    folders,
                    file.Document != null && file.Document.HasFile ? file.Document.FileName : file.Path
                );
            }

            foreach (GlobalRecentFile recent in _settings.RecentFiles)
            {
                AddBackupFolder(folders, recent.Path);
            }

            string autosaveProbe = Path.Combine(AutosaveFolder, "x");
            AddBackupFolder(folders, autosaveProbe);
            string autosaveKey = Path.GetDirectoryName(Path.GetFullPath(autosaveProbe));
            var copies = new List<BackupCopy>();

            foreach (string folder in folders)
            {
                string[] names;

                try
                {
                    names = Directory.Exists(folder)
                        ? Directory.GetFiles(folder, "*.autosave*")
                        : Array.Empty<string>();
                }
                catch (Exception ex)
                    when (ex is IOException
                        || ex is UnauthorizedAccessException
                        || ex is System.Security.SecurityException
                    )
                {
                    continue;
                }

                foreach (string path in names)
                {
                    if (TryMakeBackupCopy(path, autosaveKey, out BackupCopy copy))
                    {
                        copies.Add(copy);
                    }
                }
            }

            return SortBackupCopies(copies);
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
                    kept.Count.ToString(CultureInfo.InvariantCulture).PadLeft(3)
                        + "  "
                        + name
                        + "  "
                        + Math.Max(1L, (length + 1023L) / 1024L).ToString(CultureInfo.InvariantCulture)
                        + " KB  saved "
                        + saved.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                );
            }

            listed = kept;

            if (rows.Count == 0)
            {
                return new[] { "No backup files were found beside the drawings listed." };
            }

            var lines = new List<string>(rows.Count + 1) { "Backup files:" };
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

            IReadOnlyList<string> lines = BackupLines(BackupCopies(), out IReadOnlyList<BackupCopy> listed);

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
                yield return CadPrompt.ForString("Enter number of the backup file to open", "none");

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

                c.Write("Requires a number from 1 to " + listed.Count.ToString(CultureInfo.InvariantCulture) + ".");
            }
        }
    }
}
