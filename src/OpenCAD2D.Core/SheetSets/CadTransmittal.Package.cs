using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using IoFile = System.IO.File;
using IoPath = System.IO.Path;

namespace OpenCAD2D.SheetSets
{
    /// <summary>
    /// ETRANSMIT's transmittal of one drawing by a transmittal setup: the same gathering as a sheet set's, with the app's
    /// own search rules for references and fonts, the setup's layout, actions and package type, and AutoCAD's report.
    /// Everything done to a drawing is done to a copy read from its file.
    /// </summary>
    public sealed partial class CadTransmittal
    {
        private readonly List<string> _senderFiles = new List<string>();
        private readonly List<string> _supplied = new List<string>();
        private Func<string, string, string> _locate;
        private CadFonts _fonts;
        private IReadOnlyList<string> _supportFolders;
        private bool _overlayOmitted;

        /// <summary>Makes the transmittal of a drawing that has a file, by a transmittal setup.</summary>
        /// <param name="document">The drawing; its search rules find the references and fonts, and nothing of it is changed.</param>
        /// <param name="setup">The setup; it is copied.</param>
        /// <param name="plotStyleFolder">The plot style folder; null for the drawing's <see cref="CadDocument.PlotStyleFolder"/>.</param>
        /// <returns>The transmittal.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing or the setup is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the drawing has no file.</exception>
        public static CadTransmittal ForDrawing(
            CadDocument document,
            CadTransmittalSetup setup,
            string plotStyleFolder = null
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (setup == null)
            {
                throw new ArgumentNullException(nameof(setup));
            }

            Guard.Argument(document.HasFile, nameof(document), "A transmittal needs a drawing that is saved.");
            var transmittal = new CadTransmittal(
                document.FileName,
                plotStyleFolder ?? document.PlotStyleFolder,
                document.SupportFolders
            )
            {
                Setup = setup.Clone(),
            };
            transmittal._locate = document.Xrefs.Locate;
            transmittal._fonts = document.Fonts;
            transmittal._supportFolders = document.SupportFolders;
            return transmittal;
        }

        /// <summary>Gets the setup of an ETRANSMIT transmittal; null for the eTransmit of the Sheet Set Manager.</summary>
        public CadTransmittalSetup Setup { get; private set; }

        /// <summary>The folder the copies of a package are made under: the user's temporary folder; a test gives its own.</summary>
        internal string WorkFolder { get; set; } = IoPath.GetTempPath();

        /// <summary>Told each file a folder package has put into a folder that was there; a test holds one.</summary>
        internal Action<string> Placed { get; set; }

        /// <summary>Gets the name of the package the setup makes, <c>Ground floor - Standard</c>, without an extension.</summary>
        public string PackageName =>
            CadSheetSetDrawings.AsFileName(
                IoPath.GetFileNameWithoutExtension(_drawingPath)
                    + " - "
                    + (Setup?.Name ?? CadTransmittalSetup.StandardName)
            );

        /// <summary>Gets the folder the package is written in: the setup's, else the drawing's.</summary>
        public string PackageFolder =>
            string.IsNullOrEmpty(Setup?.Folder)
                ? _rootFolder
                : IoPath.GetFullPath(IoPath.Combine(_rootFolder, Setup.Folder));

        /// <summary>
        /// Gets the path the package is offered or written under: the zip, or the folder of a set of files, of
        /// <see cref="PackageName"/> in <see cref="PackageFolder"/>. Where the setup increments the name and one is there,
        /// the first of <c>name1</c>, <c>name2</c> and on that is not.
        /// </summary>
        /// <returns>The full path.</returns>
        public string PackagePath()
        {
            string extension =
                Setup == null || Setup.PackageType == CadTransmittalPackageType.Zip ? ".zip" : string.Empty;
            string name = PackageName;
            string path = IoPath.Combine(PackageFolder, name + extension);

            for (int n = 1; Setup?.NameRule == CadTransmittalNameRule.Increment && IsThere(path); n++)
            {
                path = IoPath.Combine(PackageFolder, name + n.ToString(CultureInfo.InvariantCulture) + extension);
            }

            return path;
        }

        /// <summary>
        /// The folder a set of files goes into where <paramref name="picked"/> was picked for it: the drawing's own folder,
        /// where the folder picker starts and where the package would write over the drawing, takes a folder of
        /// <see cref="PackageName"/> in it; any other folder is taken as it is.
        /// </summary>
        internal string FolderPicked(string picked) =>
            CadSheetSetDrawings.Same(PackageFullPath(picked), IoPath.GetDirectoryName(_drawingPath))
                ? IoPath.Combine(PackageFullPath(picked), PackageName)
                : picked;

        /// <summary>The path of the report written by itself: the package's, a .txt in place of its .zip.</summary>
        internal string ReportPath() => Stem(PackagePath()) + ".txt";

        /// <summary>A path without the extension of a drawing or a zip; the dots of a name such as <c>Rev 1.2</c> stay.</summary>
        private static string Stem(string path)
        {
            foreach (string extension in new[] { ".dwg", ".dxf", ".zip" })
            {
                if (path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                {
                    return path.Substring(0, path.Length - extension.Length);
                }
            }

            return path;
        }

        /// <summary>A package's full path with no closing slash, but for a drive's root, which is nothing without it.</summary>
        internal static string PackageFullPath(string path)
        {
            string full = CadLoadSecurity.StripExtendedPrefix(CadSettingsFile.FullPath(path));
            string trimmed = full.TrimEnd('\\', '/');
            return trimmed.Length == 2 && trimmed[1] == ':' ? trimmed + "\\" : trimmed;
        }

        /// <summary>The name of the report inside the package, which no file sent has.</summary>
        private string PackageReportName(string full, IReadOnlyList<CadTransmittalFile> files)
        {
            string stem = IoPath.GetFileName(Stem(full));
            return UniqueName(
                (stem.Length == 0 ? PackageName : stem) + ".txt",
                files.Where(f => f.IsIncluded).ToList()
            );
        }

        /// <summary>
        /// The files that are where writing the package would put one: the zip, or each file of the folder and its report.
        /// The package is refused where one of them is a file it is made of, by whatever spelling or link it is reached.
        /// </summary>
        /// <exception cref="IOException">Thrown where a file of the package would be written over.</exception>
        internal IReadOnlyList<Target> ExistingTargets(IReadOnlyList<CadTransmittalFile> files, string path)
        {
            string full = PackageFullPath(path);
            var targets = new List<KeyValuePair<string, string>>();

            if (Setup.PackageType == CadTransmittalPackageType.Zip)
            {
                targets.Add(new KeyValuePair<string, string>(full, null));
            }
            else
            {
                foreach (CadTransmittalFile file in files.Where(f => f.IsIncluded).OrderBy(f => f.Entry, ByEntry))
                {
                    targets.Add(new KeyValuePair<string, string>(IoPath.Combine(full, file.PathInZip), file.Source));
                }

                targets.Add(
                    new KeyValuePair<string, string>(IoPath.Combine(full, PackageReportName(full, files)), null)
                );
            }

            var existing = new List<Target>();

            foreach (KeyValuePair<string, string> target in targets)
            {
                RefuseSource(files, target.Key);
                string at = CadSettingsFile.LongIfNeeded(target.Key);

                if (IoFile.Exists(at))
                {
                    bool readOnly = (IoFile.GetAttributes(at) & FileAttributes.ReadOnly) != 0;
                    existing.Add(new Target(target.Key, target.Value, readOnly));
                }
            }

            return existing;
        }

        /// <summary>Refuses a path to be written that is one of the files listed, ticked or not, or the drawing.</summary>
        internal void RefuseSource(IReadOnlyList<CadTransmittalFile> files, string target)
        {
            // A link is written through: what is overwritten is the file it leads to, whatever its own name.
            target = CadSettingsFile.ResolveLink(CadSettingsFile.FullPath(target));
            string name = IoPath.GetFileName(target);

            foreach (string source in files.Where(f => f.IsFound).Select(f => f.Source).Concat(new[] { _drawingPath }))
            {
                // A junction, a share or a second drive letter keeps the file's name, and an 8.3 name has a ~.
                bool alias =
                    string.Equals(IoPath.GetFileName(source), name, StringComparison.OrdinalIgnoreCase)
                    || name.IndexOf('~') >= 0;

                if (
                    CadSheetSetDrawings.Same(source, target)
                    || (alias && CadPaths.CompareFiles(source, target) != CadFileComparison.Different)
                )
                {
                    throw new IOException(
                        CadTexts.Format("cmd.transmittal.the-package-would-overwrite-a-file", source)
                    );
                }
            }
        }

        /// <summary>The files there already that writing the package leaves as they are.</summary>
        internal ICollection<string> Kept { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The read-only files that writing the package may replace, since the user has said so.</summary>
        internal ICollection<string> ReadOnlyReplaced { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>A file that is where the package would put one.</summary>
        internal sealed class Target
        {
            internal Target(string path, string source, bool isReadOnly)
            {
                Path = path;
                Source = source;
                IsReadOnly = isReadOnly;
            }

            /// <summary>The file that is there.</summary>
            internal string Path { get; }

            /// <summary>The file that would take its place; null for the zip and the report.</summary>
            internal string Source { get; }

            /// <summary>Whether the file that is there is read-only.</summary>
            internal bool IsReadOnly { get; }
        }

        private static readonly IComparer<string> ByEntry = Comparer<string>.Create(
            (a, b) =>
            {
                int by = string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
                return by != 0 ? by : string.CompareOrdinal(a, b);
            }
        );

        /// <summary>Why no package is made of these files: the drawing is not among those sent; null where it is.</summary>
        internal string WithoutDrawing(IReadOnlyList<CadTransmittalFile> files)
        {
            if (files.Any(f => f.IsIncluded && CadSheetSetDrawings.Same(f.Source, _drawingPath)))
            {
                return null;
            }

            return IoFile.Exists(CadSettingsFile.LongIfNeeded(_drawingPath))
                ? CadTexts.Format("cmd.transmittal.the-drawing-itself-is-not-ticked", _drawingPath)
                : CadTexts.Format("cmd.transmittal.not-found", _drawingPath);
        }

        /// <summary>Adds a file of the sender's to what <see cref="Gather"/> lists (Add File...).</summary>
        /// <param name="path">The file.</param>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        public void AddFile(string path)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            _senderFiles.Add(IoPath.GetFullPath(path));
        }

        /// <summary>
        /// Writes the package as <see cref="Write(IReadOnlyList{CadTransmittalFile}, string)"/> does, telling how far it has
        /// got and stopping where it is asked to, with nothing of it left behind.
        /// </summary>
        /// <param name="files">The files of <see cref="Gather"/>, with the boxes ticked or not.</param>
        /// <param name="path">The zip, or the folder.</param>
        /// <param name="progress">Told the share done, 0 to 1; null for none.</param>
        /// <param name="cancel">Stops the writing.</param>
        /// <returns>What was written.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the files or the path are null.</exception>
        /// <exception cref="OperationCanceledException">Thrown when it was stopped.</exception>
        /// <exception cref="IOException">Thrown when a file cannot be read or the package cannot be written.</exception>
        public CadTransmittalResult Write(
            IReadOnlyList<CadTransmittalFile> files,
            string path,
            IProgress<double> progress,
            CancellationToken cancel
        )
        {
            Check(files, path);
            return Setup != null ? WritePackage(files, path, progress, cancel) : Write(files, path);
        }

        private static bool IsThere(string path) =>
            IoFile.Exists(CadSettingsFile.LongIfNeeded(path))
            || Directory.Exists(CadSettingsFile.LongDirectoryIfNeeded(path));

        // ----- gathering -----

        private string LayoutRoot() =>
            string.IsNullOrEmpty(Setup.RootFolder) || Setup.PathOption != CadTransmittalPathOption.OrganizedFolders
                ? _rootFolder
                : IoPath.GetFullPath(IoPath.Combine(_rootFolder, Setup.RootFolder));

        private void AddSenderFiles(Gathering gathering)
        {
            foreach (string path in _senderFiles)
            {
                bool there = IoFile.Exists(CadSettingsFile.LongIfNeeded(path));
                gathering.Add(CadTransmittalFileKind.Other, there ? path : null, path, null);
            }
        }

        private CadTransmittalScan ScanForPackage(DxfDatabase database) =>
            CadTransmittalScan.Of(database, Setup.IncludeUnloaded, true);

        /// <summary>The paths in a package of files in one folder, the drawing sent first keeping its name, or of files kept with every folder.</summary>
        private static void LayOut(
            List<CadTransmittalFile> found,
            CadTransmittalPathOption layout,
            string first,
            HashSet<string> taken
        )
        {
            foreach (
                CadTransmittalFile file in found
                    .OrderBy(f => CadSheetSetDrawings.Same(f.Source, first) ? 0 : 1)
                    .ToList()
            )
            {
                if (layout == CadTransmittalPathOption.OneFolder)
                {
                    file.PathInZip = Numbered(string.Empty, file.Name, taken.Contains);
                }
                else
                {
                    // D:\a\b is D\a\b, and \\server\share\a is server\share\a.
                    file.PathInZip = IoPath.GetFullPath(file.Source).Replace(":", string.Empty).TrimStart('\\', '?');
                }

                taken.Add(file.PathInZip);
            }
        }

        /// <summary>The fonts the styles name: found as the program finds them, those of Windows' own Fonts folder left out, the others not found listed.</summary>
        private void AddPackageFonts(Gathering gathering, IReadOnlyList<string> fonts, string folder, string user)
        {
            if (!Setup.IncludeFonts)
            {
                return;
            }

            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Fonts).TrimEnd('\\') + "\\";

            foreach (string font in fonts)
            {
                string found = FindFont(font, folder) ?? _fonts?.Locate(font, folder);

                if (found == null && IsSuppliedByAutoCad(font))
                {
                    if (!_supplied.Contains(font, StringComparer.OrdinalIgnoreCase))
                    {
                        _supplied.Add(font);
                    }
                }
                else if (found == null)
                {
                    gathering.Add(CadTransmittalFileKind.Font, null, font, user);
                }
                else if (!found.StartsWith(windows, StringComparison.OrdinalIgnoreCase))
                {
                    gathering.Add(CadTransmittalFileKind.Font, found, font, user);
                }
            }
        }

        private static bool IsSuppliedByAutoCad(string font) =>
            font.EndsWith(".shx", StringComparison.OrdinalIgnoreCase)
            && CadCommands.IsKnownAutoCadShx(font.Substring(0, font.Length - 4));

        // ----- writing -----

        /// <summary>What a package is made of once its copies are written.</summary>
        private sealed class Prepared
        {
            /// <summary>Each file sent with the file its bytes are read from, in the order of their paths in the package.</summary>
            internal List<KeyValuePair<CadTransmittalFile, string>> Files { get; } =
                new List<KeyValuePair<CadTransmittalFile, string>>();

            internal List<string> Changes { get; } = new List<string>();
        }

        private CadTransmittalResult WritePackage(
            IReadOnlyList<CadTransmittalFile> files,
            string path,
            IProgress<double> progress,
            CancellationToken cancel
        )
        {
            string full = PackageFullPath(path);
            bool zip = Setup.PackageType == CadTransmittalPackageType.Zip;
            string without = WithoutDrawing(files);

            if (without != null)
            {
                throw new IOException(without);
            }

            Target locked = ExistingTargets(files, full)
                .FirstOrDefault(t => t.IsReadOnly && !Kept.Contains(t.Path) && !ReadOnlyReplaced.Contains(t.Path));

            if (locked != null)
            {
                throw new IOException(CadTexts.Format("cmd.transmittal.the-file-is-read-only-and", locked.Path));
            }

            string work = IoPath.Combine(WorkFolder, "OpenCAD2D-transmittal-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            var made = new List<string>();

            try
            {
                cancel.ThrowIfCancellationRequested();
                Prepared prepared = PreparePackage(files, work, progress, cancel);
                List<CadTransmittalFile> listed = files.Where(f => !f.IsBoundAway).ToList();
                DateTime now = NowUtc();
                string reportName = PackageReportName(full, files);

                if (!zip)
                {
                    foreach (
                        KeyValuePair<CadTransmittalFile, string> item in prepared
                            .Files.Where(p => Kept.Contains(IoPath.Combine(full, p.Key.PathInZip)))
                            .ToList()
                    )
                    {
                        prepared.Files.Remove(item);
                        prepared.Changes.Add(item.Key.Name + ": not written, the file already there was kept."); // not translated: written into the transmittal report
                    }

                    if (Kept.Contains(IoPath.Combine(full, reportName)))
                    {
                        prepared.Changes.Add(reportName + ": not written, the file already there was kept."); // not translated: written into the transmittal report
                        reportName = null;
                    }
                }

                string report = PackageReport(listed, full, now, prepared.Changes);
                byte[] reportBytes = new UTF8Encoding(false).GetBytes(report);

                for (
                    string missing = CadSettingsFile.DirectoryOf(full);
                    !string.IsNullOrEmpty(missing)
                        && !Directory.Exists(CadSettingsFile.LongDirectoryIfNeeded(missing))
                        && !made.Contains(missing);
                    missing = CadSettingsFile.DirectoryOf(missing)
                )
                {
                    made.Add(missing);
                }

                if (made.Count > 0)
                {
                    CadSettingsFile.EnsureDirectory(made[0]);
                }

                FileAttributes? old = null;

                if (zip && ReadOnlyReplaced.Contains(full) && IoFile.Exists(CadSettingsFile.LongIfNeeded(full)))
                {
                    old = IoFile.GetAttributes(CadSettingsFile.LongIfNeeded(full));
                    IoFile.SetAttributes(CadSettingsFile.LongIfNeeded(full), old.Value & ~FileAttributes.ReadOnly);
                }

                long size;

                try
                {
                    if (zip)
                    {
                        // A zip is written whole beside its name and takes its place at once: two runs cannot mix.
                        size = WriteZip(full, prepared.Files, reportName, reportBytes, now, progress, cancel);
                    }
                    else
                    {
                        using (HoldFolder(full))
                        {
                            size = WriteFolder(full, prepared.Files, reportName, reportBytes, progress, cancel);
                        }
                    }

                    old = null;
                }
                finally
                {
                    if (old != null)
                    {
                        Quietly(() => IoFile.SetAttributes(CadSettingsFile.LongIfNeeded(full), old.Value));
                    }
                }

                made.Clear();
                progress?.Report(1.0);
                return new CadTransmittalResult(full, prepared.Files.Count, size, prepared.Changes, report);
            }
            finally
            {
                // The folders made for a package that was not written, the deepest first.
                foreach (string folder in made)
                {
                    Quietly(() => Directory.Delete(CadSettingsFile.LongDirectoryIfNeeded(folder), false));
                }

                DeleteTree(work);
            }
        }

        private static void Quietly(Action delete)
        {
            try
            {
                delete();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // What cannot be deleted is left for the system to clear.
            }
        }

        private static void DeleteTree(string folder)
        {
            string at = CadSettingsFile.LongDirectoryIfNeeded(folder);

            Quietly(() =>
            {
                if (!Directory.Exists(at))
                {
                    return;
                }

                foreach (string item in Directory.GetFiles(at, "*", SearchOption.AllDirectories))
                {
                    IoFile.SetAttributes(item, FileAttributes.Normal);
                }

                Directory.Delete(at, true);
            });
        }

        /// <summary>Writes the copies: the drawing first, since what Bind takes into it need not be sent.</summary>
        private Prepared PreparePackage(
            IReadOnlyList<CadTransmittalFile> files,
            string work,
            IProgress<double> progress,
            CancellationToken cancel
        )
        {
            var byPath = ByPath(files);
            var included = files
                .Where(f => f.IsIncluded)
                .OrderBy(f => CadSheetSetDrawings.Same(f.Source, _drawingPath) ? 0 : 1)
                .ThenBy(f => f.Entry, StringComparer.OrdinalIgnoreCase)
                .ThenBy(f => f.Entry, StringComparer.Ordinal)
                .ToList();
            var prepared = new Prepared();

            foreach (CadTransmittalFile file in files)
            {
                file.IsBoundAway = false;
            }

            for (int i = 0; i < included.Count; i++)
            {
                cancel.ThrowIfCancellationRequested();
                CadTransmittalFile file = included[i];

                if (!file.IsBoundAway)
                {
                    string from = IsDrawingToCopy(file)
                        ? PrepareCopy(file, files, byPath, prepared.Changes, work, i)
                        : file.Source;
                    prepared.Files.Add(new KeyValuePair<CadTransmittalFile, string>(file, from));
                }

                progress?.Report(0.5 * (i + 1) / included.Count);
            }

            prepared.Files.Sort(
                (a, b) =>
                {
                    int by = string.Compare(a.Key.Entry, b.Key.Entry, StringComparison.OrdinalIgnoreCase);
                    return by != 0 ? by : string.CompareOrdinal(a.Key.Entry, b.Key.Entry);
                }
            );
            return prepared;
        }

        /// <summary>
        /// The file a drawing of the package is read from: a copy with the setup's actions done, its fields updated and its
        /// paths made to fit the package, or the drawing itself where nothing of it has to change.
        /// </summary>
        private string PrepareCopy(
            CadTransmittalFile file,
            IReadOnlyList<CadTransmittalFile> files,
            Dictionary<string, CadTransmittalFile> byPath,
            List<string> changes,
            string work,
            int number
        )
        {
            string folder = IoPath.GetDirectoryName(file.Source);
            var done = new List<string>();
            var boundAway = new List<CadTransmittalFile>();

            // The drawing's own pictures and underlays, and the paths a bound reference's were given in place of theirs.
            var drawn = new HashSet<DxfDBObject>();
            var written = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string copy = IoPath.Combine(
                work,
                number.ToString(CultureInfo.InvariantCulture) + IoPath.GetExtension(file.Source)
            );
            string left;

            try
            {
                // Where the copy keeps the file's version, or takes R12, a drawing of R12 is worked on as it is stored: brought
                // to a later version and written back as R12, its names would be cut to what R12 holds.
                CadDocument document =
                    Setup.FileVersion.Length == 0
                    || string.Equals(Setup.FileVersion, "AC1009", StringComparison.OrdinalIgnoreCase)
                        ? CadDocument.OpenAsStored(file.Source)
                        : CadDocument.Open(file.Source);
                document.SupportFolders = _supportFolders;
                const int transmittalEval = CadFieldContexts.Open | CadFieldContexts.Save | CadFieldContexts.Etransmit;

                if (
                    UpdateFields
                    && CadFields.CanHold(document.Database)
                    && (CadFields.Eval(document.Database) & transmittalEval) != 0
                    && (CadFields.TextsWithFields(document).Count > 0 || CadFields.TablesWithFields(document).Count > 0)
                )
                {
                    document.UpdateFields(CadFieldContexts.Etransmit);
                    done.Add("its fields were updated"); // not translated: written into the transmittal report
                }

                // Where the references of the drawing are looked for from: its folder, then those of what was bound into it.
                var folders = new List<string> { folder };

                if (Setup.BindExternalReferences && CadSheetSetDrawings.Same(file.Source, _drawingPath))
                {
                    drawn.UnionWith(Pictures(document.Database).Select(p => p.Definition));
                    boundAway = Bind(document, files, byPath, folders, written, done);
                }

                if (Setup.Purge)
                {
                    bool purged = false;
                    CadCommands.PurgeUnusedNames(document, (records, apply) =>
                    {
                        purged = true;
                        return document.ApplyEdit("ETRANSMIT", records, apply);
                    });

                    if (purged)
                    {
                        done.Add("purged");
                    }
                }

                if (Setup.PlotterNone)
                {
                    List<DxfLayout> layouts = document
                        .Database.Layouts.Where(l =>
                            !string.Equals(
                                l.PlotConfigurationName,
                                CadPlotSettings.NoneDevice,
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                        .ToList();

                    foreach (DxfLayout layout in layouts)
                    {
                        layout.PlotConfigurationName = CadPlotSettings.NoneDevice;
                    }

                    if (layouts.Count > 0)
                    {
                        done.Add("the default plotter is None"); // not translated: written into the transmittal report
                    }
                }

                string zipFolder = IoPath.GetDirectoryName(Virtual(file.PathInZip));
                var repoints = new List<Repoint>();

                foreach (CadTransmittalScan.Reference reference in ScanForPackage(document.Database).References)
                {
                    if (reference.Kind == CadTransmittalFileKind.DataLink)
                    {
                        continue;
                    }

                    // A path a bound reference wrote is from that reference's folder.
                    string from = folders.FirstOrDefault(f => IsFileAt(f, reference.Text)) ?? folder;
                    Repoint repoint = RepointFor(reference, Locate(reference.Text, from), folder, zipFolder, byPath);

                    if (repoint != null)
                    {
                        repoints.Add(repoint);
                    }
                }

                bool versioned = Setup.FileVersion.Length > 0;

                if (!versioned && done.Count == 0 && repoints.Count == 0)
                {
                    return file.Source;
                }

                Apply(document.Database, repoints);
                RestoreUnsent(document.Database, drawn, written, folder, zipFolder, byPath);

                if (versioned)
                {
                    try
                    {
                        document.SaveAs(copy, Setup.FileVersion, null);
                        done.Add("saved in the version " + Setup.FileVersion); // not translated: written into the transmittal report
                    }
                    catch (Exception e) when (e is NotSupportedException || e is ArgumentException)
                    {
                        changes.Add(
                            file.Name + ": not saved in the version " + Setup.FileVersion + " (" + e.Message + ")." // not translated: written into the transmittal report
                        );
                        versioned = false;

                        if (done.Count == 0 && repoints.Count == 0)
                        {
                            return file.Source;
                        }
                    }
                }

                if (!versioned)
                {
                    // A drawing keeps the version of its file: a DXF saved as it is does, and a DWG is told it.
                    if (!CadDrawingFile.IsDwgName(file.Source))
                    {
                        document.SaveAs(copy);
                    }
                    else if (CadDrawingFile.ReadDwgVersion(file.Source) is string own)
                    {
                        document.SaveAs(copy, own, null);
                    }
                    else
                    {
                        changes.Add(file.Name + ": left as it is, its version cannot be written."); // not translated: written into the transmittal report
                        return file.Source;
                    }
                }

                left = document.LeftOutOfDwg;
                done.AddRange(repoints.Select(r => "the path " + r.Reference.Text + " is now " + r.Path)); // not translated: written into the transmittal report
            }
            catch (Exception e) when (CadTransmittalScan.IsReadFailure(e))
            {
                GeometryHelperLog.Warn("CadTransmittal: " + file.Source + " was not written again.", e);
                changes.Add(file.Name + ": left as it is, it could not be changed (" + e.Message + ")."); // not translated: written into the transmittal report
                return file.Source;
            }

            if (!string.IsNullOrEmpty(left))
            {
                changes.Add(file.Name + ": left as it is, a changed copy would have lost " + left + "."); // not translated: written into the transmittal report
                return file.Source;
            }

            foreach (CadTransmittalFile bound in boundAway)
            {
                bound.IsBoundAway = true;
            }

            changes.AddRange(done.Select(d => file.Name + ": " + d + "."));
            return copy;
        }

        private static bool IsFileAt(string folder, string text)
        {
            try
            {
                return IoFile.Exists(CadSettingsFile.LongIfNeeded(IoPath.GetFullPath(IoPath.Combine(folder, text))));
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException)
            {
                return false;
            }
        }

        /// <summary>
        /// Binds the external references of the drawing's copy by -XREF Bind, each in turn so that one that cannot be bound
        /// keeps no other from it; one that is unloaded, not found or left out of the package is not bound. Gives the files of
        /// the drawings that are now part of the copy and that nothing references any more.
        /// </summary>
        private List<CadTransmittalFile> Bind(
            CadDocument document,
            IReadOnlyList<CadTransmittalFile> files,
            Dictionary<string, CadTransmittalFile> byPath,
            List<string> folders,
            Dictionary<string, string> written,
            List<string> done
        )
        {
            DxfBlockTable table = document.Database.BlockTable;
            string folder = folders[0];
            var names = new List<string>();

            foreach (DxfBlockTableRecord block in table)
            {
                if (
                    block.IsFromExternalReference
                    && !block.IsLayout
                    && block.GetBlockReferences(true).Count > 0
                    && !CadXrefLayers.IsBlockUnloaded(document.Database, block.Name)
                )
                {
                    string found = Locate(block.PathName, folder);

                    if (found != null && byPath.TryGetValue(found, out CadTransmittalFile sent) && sent.IsIncluded)
                    {
                        names.Add(block.Name);
                    }
                }
            }

            names.Sort(CadXrefManager.ByName);

            foreach (string name in names)
            {
                FullPaths(
                    document.Xrefs,
                    table[name].PathName,
                    folder,
                    new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                    written
                );
            }

            var session = new CadCommandSession(document);
            session.Remembered["bindtype"] = Setup.BindAsInsert ? 1.0 : 0.0;
            bool any = false;

            foreach (string name in names)
            {
                if (!table.Has(name) || !table[name].IsFromExternalReference)
                {
                    continue;
                }

                session.Start("-XREF");
                session.Feed("Bind");
                session.Feed(Literal(name));
                session.Escape();

                if (table.Has(name) && table[name].IsFromExternalReference)
                {
                    done.Add("the external reference " + name + " could not be bound"); // not translated: written into the transmittal report
                }
                else
                {
                    any = true;
                    done.Add("the external reference " + name + " was bound"); // not translated: written into the transmittal report
                }
            }

            var bound = new List<CadTransmittalFile>();

            if (!any)
            {
                return bound;
            }

            // What the copy still references, and what those drawings reference in turn, is sent; the rest is in the copy.
            var kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var next = new Stack<KeyValuePair<CadTransmittalScan, string>>();
            next.Push(new KeyValuePair<CadTransmittalScan, string>(ScanForPackage(document.Database), folder));

            while (next.Count > 0)
            {
                KeyValuePair<CadTransmittalScan, string> at = next.Pop();

                foreach (CadTransmittalScan.Reference reference in at.Key.References)
                {
                    if (reference.Kind != CadTransmittalFileKind.ExternalReference)
                    {
                        continue;
                    }

                    string found = Locate(reference.Text, at.Value);

                    if (
                        found != null
                        && kept.Add(found)
                        && _scans.TryGetValue(found, out ScanResult result)
                        && result.Scan != null
                    )
                    {
                        next.Push(
                            new KeyValuePair<CadTransmittalScan, string>(result.Scan, IoPath.GetDirectoryName(found))
                        );
                    }
                }
            }

            foreach (
                CadTransmittalFile file in files.Where(f =>
                    f.IsFound && f.Kind == CadTransmittalFileKind.ExternalReference
                )
            )
            {
                folders.Add(IoPath.GetDirectoryName(file.Source));

                if (!kept.Contains(file.Source))
                {
                    bound.Add(file);
                }
            }

            return bound;
        }

        /// <summary>
        /// Gives each picture and underlay of a reference about to be bound, and of those it places, the full path of the
        /// file it shows, in memory only: bound, two drawings' <c>logo.png</c> would else be one path for two files.
        /// </summary>
        private static void FullPaths(
            CadXrefManager xrefs,
            string path,
            string folder,
            HashSet<string> seen,
            Dictionary<string, string> written
        )
        {
            string found = xrefs.Locate(path, folder);

            if (found == null || !seen.Add(found) || !(xrefs.Read(found).Database is DxfDatabase database))
            {
                return;
            }

            string own = IoPath.GetDirectoryName(found);

            foreach ((DxfDBObject definition, string text) in Pictures(database))
            {
                if (xrefs.Locate(text, own) is string shown)
                {
                    SetPicturePath(definition, shown);

                    if (!written.ContainsKey(shown))
                    {
                        written.Add(shown, text);
                    }
                }
            }

            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                if (block.IsFromExternalReference && !block.IsLayout && !block.IsFromOverlayReference)
                {
                    FullPaths(xrefs, block.PathName, own, seen, written);
                }
            }
        }

        /// <summary>
        /// Gives a bound reference's picture or underlay that the package does not carry the path it had again, as the
        /// drawing's own keep theirs: the full path of the sender's disk is not to travel. Where that path would find
        /// another file of the package from the copy, it is named so that nothing is found.
        /// </summary>
        private void RestoreUnsent(
            DxfDatabase database,
            HashSet<DxfDBObject> drawn,
            Dictionary<string, string> written,
            string folder,
            string zipFolder,
            Dictionary<string, CadTransmittalFile> byPath
        )
        {
            var sentAs = new HashSet<string>(
                byPath.Values.Where(f => f.IsIncluded).Select(f => Virtual(f.PathInZip)),
                StringComparer.OrdinalIgnoreCase
            );

            foreach ((DxfDBObject definition, string text) in Pictures(database).ToList())
            {
                if (
                    !drawn.Contains(definition)
                    && written.TryGetValue(text, out string before)
                    && !(
                        Locate(text, folder) is string found
                        && byPath.TryGetValue(found, out CadTransmittalFile sent)
                        && sent.IsIncluded
                    )
                )
                {
                    SetPicturePath(definition, UnsentPath(before, text, zipFolder, sentAs));
                }
            }
        }

        // The path a file left out keeps: the one it had, unless a program opening the copy would find another file of
        // the package by it, as written or by its name beside the drawing. Then its folder and name, "Model\logo.png",
        // and where the name alone still finds one, "Model\logo (not sent).png".
        private static string UnsentPath(string before, string full, string zipFolder, HashSet<string> sentAs)
        {
            bool Finds(string path) =>
                (!IoPath.IsPathRooted(path) && sentAs.Contains(IoPath.GetFullPath(IoPath.Combine(zipFolder, path))))
                || sentAs.Contains(IoPath.Combine(zipFolder, IoPath.GetFileName(path)));

            if (!Finds(before))
            {
                return before;
            }

            string folder = IoPath.GetFileName(IoPath.GetDirectoryName(full));
            string told = IoPath.Combine(folder, IoPath.GetFileName(full));
            return Finds(told)
                ? IoPath.Combine(
                    folder,
                    IoPath.GetFileNameWithoutExtension(full) + " (not sent)" + IoPath.GetExtension(full) // not translated: written into the transmittal report
                )
                : told;
        }

        /// <summary>The picture and underlay definitions of a drawing, each with the path it has.</summary>
        private static IEnumerable<(DxfDBObject Definition, string Path)> Pictures(DxfDatabase database)
        {
            foreach (DxfDBDictionaryEntry entry in Entries(CadXrefManager.Images(database)))
            {
                if (entry.Value is DxfRasterImageDef image)
                {
                    yield return (image, image.SourceFileName);
                }
            }

            foreach (DxfDBDictionaryEntry entry in Entries(CadXrefManager.Pdfs(database)))
            {
                if (entry.Value is DxfPdfDefinition pdf)
                {
                    yield return (pdf, pdf.SourceFileName);
                }
            }
        }

        private static void SetPicturePath(DxfDBObject definition, string path)
        {
            if (definition is DxfRasterImageDef image)
            {
                image.SourceFileName = path;
            }
            else
            {
                ((DxfPdfDefinition)definition).SourceFileName = path;
            }
        }

        private static IEnumerable<DxfDBDictionaryEntry> Entries(DxfDBDictionary dictionary) =>
            dictionary == null ? Enumerable.Empty<DxfDBDictionaryEntry>() : dictionary.Cast<DxfDBDictionaryEntry>();

        /// <summary>A name as a wildcard pattern that matches it alone, each character a pattern reads quoted.</summary>
        private static string Literal(string name)
        {
            var text = new StringBuilder();

            foreach (char c in name)
            {
                if ("#@.*?~[]-,`".IndexOf(c) >= 0)
                {
                    text.Append('`');
                }

                text.Append(c);
            }

            return text.ToString();
        }

        private static void Copy(string from, Stream target, CancellationToken cancel)
        {
            using (
                var source = new FileStream(
                    CadSettingsFile.LongIfNeeded(from),
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete
                )
            )
            {
                var buffer = new byte[81920];
                int read;

                while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    cancel.ThrowIfCancellationRequested();
                    target.Write(buffer, 0, read);
                }
            }
        }

        private long WriteZip(
            string full,
            List<KeyValuePair<CadTransmittalFile, string>> files,
            string reportName,
            byte[] report,
            DateTime now,
            IProgress<double> progress,
            CancellationToken cancel
        )
        {
            long length = 0;

            CadSettingsFile.Replacing(full, temp =>
            {
                using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
                    {
                        for (int i = 0; i < files.Count; i++)
                        {
                            cancel.ThrowIfCancellationRequested();
                            ZipArchiveEntry entry = zip.CreateEntry(files[i].Key.Entry, CompressionLevel.Optimal);
                            entry.LastWriteTime = EntryTime(
                                IoFile.GetLastWriteTime(CadSettingsFile.LongIfNeeded(files[i].Key.Source))
                            );

                            using (Stream target = entry.Open())
                            {
                                Copy(files[i].Value, target, cancel);
                            }

                            progress?.Report(0.5 + 0.5 * (i + 1) / files.Count);
                        }

                        ZipArchiveEntry reportEntry = zip.CreateEntry(reportName, CompressionLevel.Optimal);
                        reportEntry.LastWriteTime = EntryTime(now.ToLocalTime());

                        using (Stream target = reportEntry.Open())
                        {
                            target.Write(report, 0, report.Length);
                        }
                    }

                    stream.Flush(true);
                    length = stream.Length;
                }
            });

            return length;
        }

        /// <summary>
        /// Holds the folder of a set of files for one run, by a file <c>folder.~lock</c> beside it that goes with the run, since
        /// two runs writing into one folder would leave the files of both in it.
        /// </summary>
        /// <exception cref="IOException">Thrown where another run holds it.</exception>
        private static IDisposable HoldFolder(string full)
        {
            try
            {
                return new FileStream(
                    CadSettingsFile.LongIfNeeded(full + ".~lock"),
                    FileMode.OpenOrCreate,
                    FileAccess.ReadWrite,
                    FileShare.None,
                    1,
                    FileOptions.DeleteOnClose
                );
            }
            // A sharing violation: another run holds the file. Anything else says what it is itself.
            catch (IOException e) when ((e.HResult & 0xFFFF) == 0x20)
            {
                throw new IOException(
                    CadTexts.Format("cmd.transmittal.another-transmittal-is-being-written-into", full),
                    e
                );
            }
        }

        /// <summary>
        /// Writes the folder of a set of files beside its name and puts it in its place once whole. Where the folder is there
        /// already, each file takes the place of the one of its name, the others staying, and an error puts back what was.
        /// </summary>
        private long WriteFolder(
            string full,
            List<KeyValuePair<CadTransmittalFile, string>> files,
            string reportName,
            byte[] report,
            IProgress<double> progress,
            CancellationToken cancel
        )
        {
            string tag = Guid.NewGuid().ToString("N").Substring(0, 8);
            string temp = full + ".~new" + tag;
            string old = full + ".~old" + tag;
            var names = files.Select(f => f.Key.PathInZip).ToList();

            if (reportName != null)
            {
                names.Add(reportName);
            }

            long size = 0;
            bool keepOld = false;

            try
            {
                for (int i = 0; i < names.Count; i++)
                {
                    cancel.ThrowIfCancellationRequested();
                    string to = IoPath.Combine(temp, names[i]);
                    CadSettingsFile.EnsureDirectory(CadSettingsFile.DirectoryOf(to));

                    using (var target = new FileStream(CadSettingsFile.LongIfNeeded(to), FileMode.CreateNew))
                    {
                        if (i < files.Count)
                        {
                            Copy(files[i].Value, target, cancel);
                        }
                        else
                        {
                            target.Write(report, 0, report.Length);
                        }

                        size += target.Length;
                    }

                    if (i < files.Count)
                    {
                        IoFile.SetLastWriteTime(
                            CadSettingsFile.LongIfNeeded(to),
                            IoFile.GetLastWriteTime(CadSettingsFile.LongIfNeeded(files[i].Key.Source))
                        );
                    }

                    progress?.Report(0.5 + 0.5 * (i + 1) / names.Count);
                }

                if (!IsThere(full))
                {
                    Directory.Move(
                        CadSettingsFile.LongDirectoryIfNeeded(temp),
                        CadSettingsFile.LongDirectoryIfNeeded(full)
                    );
                }
                else
                {
                    MoveInto(temp, old, full, names, ref keepOld);
                }

                return size;
            }
            finally
            {
                DeleteTree(temp);

                if (!keepOld)
                {
                    DeleteTree(old);
                }
            }
        }

        /// <summary>
        /// Moves each file into a folder that is there, those it replaces put aside first; an error puts back what was.
        /// <paramref name="keepOld"/> is left true where not every file could be put back, so that none of them is lost.
        /// </summary>
        private void MoveInto(string temp, string old, string full, List<string> names, ref bool keepOld)
        {
            var placed = new List<string>();
            var replaced = new List<string>();

            try
            {
                foreach (string name in names)
                {
                    string to = IoPath.Combine(full, name);
                    CadSettingsFile.EnsureDirectory(CadSettingsFile.DirectoryOf(to));

                    if (IoFile.Exists(CadSettingsFile.LongIfNeeded(to)))
                    {
                        string aside = IoPath.Combine(old, name);
                        CadSettingsFile.EnsureDirectory(CadSettingsFile.DirectoryOf(aside));
                        keepOld = true;
                        IoFile.Move(CadSettingsFile.LongIfNeeded(to), CadSettingsFile.LongIfNeeded(aside));
                        replaced.Add(name);
                    }

                    IoFile.Move(
                        CadSettingsFile.LongIfNeeded(IoPath.Combine(temp, name)),
                        CadSettingsFile.LongIfNeeded(to)
                    );
                    placed.Add(name);
                    Placed?.Invoke(name);
                }

                keepOld = false;
            }
            catch (Exception e)
            {
                foreach (string name in placed)
                {
                    Quietly(() => IoFile.Delete(CadSettingsFile.LongIfNeeded(IoPath.Combine(full, name))));
                }

                bool all = true;

                foreach (string name in replaced)
                {
                    bool back = false;
                    Quietly(() =>
                    {
                        IoFile.Move(
                            CadSettingsFile.LongIfNeeded(IoPath.Combine(old, name)),
                            CadSettingsFile.LongIfNeeded(IoPath.Combine(full, name))
                        );
                        back = true;
                    });
                    all &= back;
                }

                keepOld = !all;

                if (keepOld)
                {
                    throw new IOException(
                        CadTexts.Format("cmd.transmittal.not-every-file-that-was-there", e.Message, old),
                        e
                    );
                }

                throw;
            }
        }

        // ----- the report -----

        /// <summary>The report of an ETRANSMIT package, in the words of AutoCAD 2021's eTransmit.</summary>
        private string PackageReport(
            IReadOnlyList<CadTransmittalFile> files,
            string path,
            DateTime now,
            IReadOnlyList<string> changes
        )
        {
            var text = new StringBuilder();
            void Line(string line = "") => text.Append(line).Append("\r\n");

            Line("Transmittal Report:"); // not translated: written into the transmittal report
            Line(IoPath.GetFileName(path));
            Line("Date: " + now.ToLocalTime().ToString("MMMM dd',' yyyy", CultureInfo.InvariantCulture)); // not translated: written into the transmittal report
            Line();
            Line("Created by OpenCAD2D eTransmit."); // not translated: written into the transmittal report
            Line();
            Line("Drawing:");
            Line("This is a transmittal based on " + IoPath.GetFileName(_drawingPath) + "."); // not translated: written into the transmittal report
            Line();

            if (!string.IsNullOrWhiteSpace(Notes))
            {
                Line("Notes:");
                Line(Notes.Trim().Replace("\r\n", "\n").Replace("\n", "\r\n"));
                Line();
            }

            List<CadTransmittalFile> sent = files.Where(f => f.IsIncluded).ToList();

            void Section(string heading, IEnumerable<CadTransmittalFile> of, Func<CadTransmittalFile, string> say)
            {
                List<CadTransmittalFile> list = of.OrderBy(say, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(say, StringComparer.Ordinal)
                    .ToList();

                if (list.Count == 0)
                {
                    return;
                }

                Line(heading);

                foreach (CadTransmittalFile file in list)
                {
                    Line("  " + say(file));
                }

                Line();
            }

            void Sent(string heading, Func<CadTransmittalFile, bool> which) =>
                Section(heading, sent.Where(which), f => ".\\" + f.PathInZip);

            bool IsRoot(CadTransmittalFile f) => f.IsFound && CadSheetSetDrawings.Same(f.Source, _drawingPath);
            bool IsFont(CadTransmittalFile f) => f.Kind == CadTransmittalFileKind.Font;
            bool IsShx(CadTransmittalFile f) =>
                IsFont(f) && f.Name.EndsWith(".shx", StringComparison.OrdinalIgnoreCase);

            Line("Files:");
            Line();
            Sent("Root Drawing:", IsRoot); // not translated: written into the transmittal report
            Sent("OpenCAD2D Drawing (External) References:", f => // not translated: written into the transmittal report
                f.Kind == CadTransmittalFileKind.ExternalReference && !IsRoot(f)
            );
            Sent("Raster image files:", f => f.Kind == CadTransmittalFileKind.Image); // not translated: written into the transmittal report
            Sent("PDF Underlay files:", f => f.Kind == CadTransmittalFileKind.PdfUnderlay); // not translated: written into the transmittal report
            Sent("Data link files:", f => f.Kind == CadTransmittalFileKind.DataLink); // not translated: written into the transmittal report
            Sent(".SHX fonts:", IsShx); // not translated: written into the transmittal report
            Sent(".TTF fonts:", f => IsFont(f) && !IsShx(f)); // not translated: written into the transmittal report
            Sent(".CTB/.STB plot style tables:", f => f.Kind == CadTransmittalFileKind.PlotStyleTable); // not translated: written into the transmittal report
            Sent("The transmitter added the following files:", f => f.Kind == CadTransmittalFileKind.Other); // not translated: written into the transmittal report
            Section(
                "The following files were excluded from the transmittal:", // not translated: written into the transmittal report
                files.Where(f => f.IsFound && !f.IsIncluded),
                f => f.Source
            );
            Section("The following files could not be located:", files.Where(f => !f.IsFound), f => f.Reference); // not translated: written into the transmittal report

            if (_supplied.Count > 0)
            {
                Line("Not sent, supplied with AutoCAD: " + string.Join(", ", _supplied.OrderBy(n => n, ByEntry))); // not translated: written into the transmittal report
                Line();
            }

            if (changes != null && changes.Count > 0)
            {
                Line("Changes made in the copies:"); // not translated: written into the transmittal report

                foreach (string change in changes)
                {
                    Line("  " + change);
                }

                Line();
            }

            Line("Notes for distribution:"); // not translated: written into the transmittal report
            Line();

            if (_overlayOmitted)
            {
                Line(
                    "eTransmit does not include files required by xrefs unless they are also required by the root" // not translated: written into the transmittal report
                        + " drawing.  In particular, plot style tables and overlay xrefs that are not used by the root"
                        + " drawing are omitted"
                );
                Line();
            }

            bool bare = Setup.PathOption == CadTransmittalPathOption.OneFolder;

            void Paths(CadTransmittalFileKind kind, string removed, string present)
            {
                if (sent.Any(f => f.Kind == kind))
                {
                    Line(bare ? removed : present);
                    Line();
                }
            }

            Paths(
                CadTransmittalFileKind.ExternalReference,
                "External reference (xref) paths were removed, so all xref paths must be placed on the OpenCAD2D search" // not translated: written into the transmittal report
                    + " path, a project search path or in the same directory as the root drawing.",
                "External reference (xref) paths may be present.  Make sure these paths work or that the root drawing" // not translated: written into the transmittal report
                    + " is using the correct references."
            );
            Paths(
                CadTransmittalFileKind.Image,
                "Image paths were removed, so all image files must be placed on the OpenCAD2D search path, a project" // not translated: written into the transmittal report
                    + " search path or in the same directory as the root drawing.",
                "Paths may be present on references to raster images.  Make sure these paths work or that the root" // not translated: written into the transmittal report
                    + " drawing is using the correct references."
            );
            Paths(
                CadTransmittalFileKind.PdfUnderlay,
                "PDF Underlay paths were removed, so all underlay files must be placed on the OpenCAD2D search path or" // not translated: written into the transmittal report
                    + " in the same directory as the root drawing.",
                "Paths may be present on references to PDF underlay files.  Make sure these paths work or that the root" // not translated: written into the transmittal report
                    + " drawing is using the correct references."
            );

            if (sent.Any(IsShx))
            {
                Line(
                    "Please copy these fonts to the OpenCAD2D Fonts directory and check with the font manufacturer about" // not translated: written into the transmittal report
                        + " distribution rights."
                );
                Line();
            }

            if (sent.Any(f => IsFont(f) && !IsShx(f)))
            {
                Line("TTF fonts must be registered with the Operating System.  To register,"); // not translated: written into the transmittal report
                Line("On Windows:"); // not translated: written into the transmittal report
                Line("Copy these files to the system fonts folder or use the fonts application in the Control Panel."); // not translated: written into the transmittal report
                Line("Check with the font manufacturer about distribution rights."); // not translated: written into the transmittal report
                Line();
            }

            if (sent.Any(f => f.Kind == CadTransmittalFileKind.PlotStyleTable))
            {
                Line("Please copy these files to the OpenCAD2D Plot Style Table Search Path directory."); // not translated: written into the transmittal report
            }

            return text.ToString();
        }
    }
}
