using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using GeometryHelper;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The drawing files the presenter opens, attaches and inserts: a DWG, read by <see cref="DwgReader"/>, of AutoCAD 2000
    /// to 2018, and a DXF. A file is read as a DWG where its first bytes say so ("AC1032" for AutoCAD 2018), whatever its
    /// name; a drawing saved to a name ending in .dwg is written by <see cref="DwgWriter"/> as a DWG of AutoCAD 2018, or
    /// of the older version asked for (2013, 2010, 2007, 2004 or 2000), any other name as a DXF.
    /// </summary>
    public static class CadDrawingFile
    {
        /// <summary>
        /// The filter of the file dialogs that pick a drawing, DWG first as in AutoCAD 2021's Select File: Drawing (*.dwg),
        /// DXF (*.dxf), All files (*.*).
        /// </summary>
        public const string OpenFilter = "Drawing (*.dwg)|*.dwg|DXF (*.dxf)|*.dxf|All files (*.*)|*.*";

        /// <summary>Gets whether a file's name ends in .dwg or .dxf, of either case: plan.dwg and PLAN.DXF, not plan.dwt.</summary>
        /// <param name="path">The name or path of the file; null is none.</param>
        /// <returns>Whether it names a drawing.</returns>
        public static bool IsDrawingName(string path) => IsDwgName(path) || HasExtension(path, ".dxf");

        /// <summary>
        /// Gets whether a file is a DWG: its first six bytes AC1 and three more digits, as "AC1015" of AutoCAD 2000 and
        /// "AC1032" of AutoCAD 2018 are. A DXF, of text or binary, never starts so.
        /// </summary>
        /// <param name="path">The path of the file.</param>
        /// <returns>Whether the file is a DWG; false for a file shorter than six bytes.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the path uses a Windows reserved device name.</exception>
        /// <exception cref="IOException">Thrown when the file cannot be read.</exception>
        public static bool IsDwg(string path) => ReadDwgHeader(path) != null;

        /// <summary>
        /// Reads the first six bytes of a file in one open (supporting paths over 260 characters and rejecting Windows
        /// reserved device names) and returns the six-character DWG header (such as <c>"AC1032"</c>) when valid, or null.
        /// </summary>
        internal static string ReadDwgHeader(string path)
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            CadPaths.ThrowIfReservedDeviceForOpen(path);

            var start = new byte[6];
            int read = 0;

            using (
                var stream = new FileStream(
                    CadSettingsFile.LongIfNeeded(path),
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete
                )
            )
            {
                while (read < start.Length)
                {
                    int got = stream.Read(start, read, start.Length - read);

                    if (got == 0)
                    {
                        return null;
                    }

                    read += got;
                }
            }

            if (
                start[0] == 'A'
                && start[1] == 'C'
                && start[2] == '1'
                && char.IsDigit((char)start[3])
                && char.IsDigit((char)start[4])
                && char.IsDigit((char)start[5])
            )
            {
                return Encoding.ASCII.GetString(start, 0, start.Length);
            }

            return null;
        }

        /// <summary>
        /// Reads a file's DWG version tag in one open when it is a DWG version the writer supports, or null otherwise.
        /// </summary>
        internal static string ReadDwgVersion(string path)
        {
            string header = ReadDwgHeader(path);
            return header != null && IsDwgVersion(header) ? header : null;
        }

        /// <summary>
        /// Reads a drawing file as a database: a DWG by <see cref="DwgReader.Open(string)"/>, any other file by
        /// <see cref="DxfDatabase.Open(string)"/>.
        /// </summary>
        /// <param name="path">The path of the file.</param>
        /// <returns>The drawing.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="IOException">Thrown when the file cannot be read.</exception>
        /// <exception cref="FormatException">Thrown when the file is a DWG that cannot be read.</exception>
        /// <exception cref="NotSupportedException">Thrown when the file is a DWG of a version that is not read, R14 among them; the message names it.</exception>
        public static DxfDatabase Open(string path) => Open(path, null);

        /// <summary>
        /// Reads a drawing file as a database, as <see cref="Open(string)"/> does, telling how far it has got as a share from
        /// 0 to 1: in thousandths, never going back, 0 first and 1 once read. A DWG of 100 000 lines tells it some 1 000 times
        /// as its objects are read and its DXF made; a DXF, read at once from its bytes, tells 0 and 1.
        /// </summary>
        /// <param name="path">The path of the file.</param>
        /// <param name="progress">What is told how far it has got, on the thread that reads; null for nothing.</param>
        /// <returns>The drawing.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="IOException">Thrown when the file cannot be read.</exception>
        /// <exception cref="FormatException">Thrown when the file is a DWG that cannot be read.</exception>
        /// <exception cref="NotSupportedException">Thrown when the file is a DWG of a version that is not read, R14 among them; the message names it.</exception>
        public static DxfDatabase Open(string path, IProgress<double> progress) =>
            Open(path, progress, CancellationToken.None);

        /// <summary>
        /// Reads a drawing file as <see cref="Open(string, IProgress{double})"/> does, a DXF given up when a token says so:
        /// its walk over the records looks at the token every 4 096 records, so that a stop is answered within a few
        /// milliseconds even for a file of a million entities. A DWG is looked at before each page of it is unpacked, before
        /// each object is read and before each entity and object is written as DXF, and then as that DXF is walked, so
        /// that a stop is answered as fast as a DXF's, and not at the end of the reading.
        /// </summary>
        /// <exception cref="OperationCanceledException">Thrown when the token is stopped before the file is read.</exception>
        internal static DxfDatabase Open(string path, IProgress<double> progress, CancellationToken stop) =>
            Open(path, progress, stop, out _);

        /// <summary>As <see cref="Open(string, IProgress{double}, CancellationToken)"/>, also reporting whether the file was read as a DWG.</summary>
        internal static DxfDatabase Open(
            string path,
            IProgress<double> progress,
            CancellationToken stop,
            out bool isDwg
        )
        {
            isDwg = IsDwg(path);

            try
            {
                return Read(path, isDwg, progress, stop);
            }
            catch (IOException ex) when (CadDrawingLock.IsHeld(ex))
            {
                // Another program has the file open to write it, as AutoCAD has a drawing it edits: it is read as it lets it be.
                return ReadShared(path, isDwg, progress, stop);
            }
        }

        private static DxfDatabase ReadShared(
            string path,
            bool isDwg,
            IProgress<double> progress,
            CancellationToken stop
        )
        {
            byte[] bytes;

            using (
                var stream = new FileStream(
                    CadSettingsFile.LongIfNeeded(path),
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete
                )
            )
            using (var copy = new MemoryStream())
            {
                stream.CopyTo(copy);
                bytes = copy.ToArray();
            }

            if (!isDwg)
            {
                DxfDatabase database = DxfDatabase.Open(bytes, bytes.Length, stop);
                database.Filename = CadLoadSecurity.StripExtendedPrefix(CadSettingsFile.FullPath(path));
                progress?.Report(1.0);
                return database;
            }

            // The library tells the progress of a DWG and stops it only when it reads a path.
            string temporary = System.IO.Path.GetTempFileName();

            try
            {
                File.WriteAllBytes(temporary, bytes);
                return DwgReader.Open(temporary, null, progress, stop);
            }
            finally
            {
                File.Delete(temporary);
            }
        }

        private static DxfDatabase Read(string path, bool isDwg, IProgress<double> progress, CancellationToken stop)
        {
            string openPath = CadSettingsFile.LongIfNeeded(path);
            bool extended = openPath.StartsWith(@"\\?\", StringComparison.Ordinal);

            if (isDwg)
            {
                stop.ThrowIfCancellationRequested();
                return DwgReader.Open(openPath, null, progress, stop);
            }

            progress?.Report(0.0);
            DxfDatabase database;

            if (extended)
            {
                byte[] bytes = File.ReadAllBytes(openPath);
                database = DxfDatabase.Open(bytes, bytes.Length, stop);
                database.Filename = CadLoadSecurity.StripExtendedPrefix(CadSettingsFile.FullPath(path));
            }
            else
            {
                database = DxfDatabase.Open(openPath, stop);
            }

            progress?.Report(1.0);
            return database;
        }

        /// <summary>Whether a name ends in .dwg, of either case.</summary>
        internal static bool IsDwgName(string path) => HasExtension(path, ".dwg");

        /// <summary>Whether a name ends in .dwt, of either case: the drawing template, a DWG with that extension.</summary>
        internal static bool IsTemplateName(string path) => HasExtension(path, ".dwt");

        /// <summary>Whether a name ends in .dws, of either case: the standards file of the Layer Translator, a DWG with that extension.</summary>
        internal static bool IsStandardsName(string path) => HasExtension(path, ".dws");

        /// <summary>Whether the DWG writer writes the version, as AC1024: those <see cref="CadExportJob.DwgSaveTypes"/> lists.</summary>
        internal static bool IsDwgVersion(string version) => CadExportJob.DwgTypeOfVersion(version) != null;

        /// <summary>
        /// Saves a database to a path, replacing whatever is there: as a DWG of AutoCAD 2018 where the name ends in .dwg, else
        /// as its DXF. Gives what the DWG left out, as "IMAGE 1, MULTILEADER 2", the types in ordinal order; empty where nothing
        /// was or the file is a DXF. A drawing the DWG writer fails on is refused with a <see cref="NotSupportedException"/>
        /// that says why, as the save commands catch it, and the file is not touched.
        /// </summary>
        internal static string Save(DxfDatabase database, string path) => Save(database, path, null, null, null);

        /// <summary>
        /// Saves a database as <see cref="Save(DxfDatabase, string)"/> does, telling how far it has got as a share from 0 to 1:
        /// in thousandths, never going back, 0 first and 1 at the end. A DWG tells it as its text is taken apart and its objects
        /// written; a DXF, written at once from its bytes, tells 0 and 1. A DXF is written in the version given, as
        /// <see cref="DxfDatabase.Save(string, string)"/> writes it, what could not be written there told in <paramref name="told"/>;
        /// in its own version where none is given. A DWG is written as AutoCAD 2018 where no version is given, else as the version,
        /// one of those <see cref="CadExportJob.DwgSaveTypes"/> lists.
        /// </summary>
        /// <exception cref="NotSupportedException">Thrown when a version is given for a DWG that the DWG writer does not write.</exception>
        internal static string Save(
            DxfDatabase database,
            string path,
            string version,
            IList<string> told,
            IProgress<double> progress
        ) => Save(database, path, version, told, progress, null);

        /// <summary>
        /// Saves a database as <see cref="Save(DxfDatabase, string, string, IList{string}, IProgress{double})"/> does; a name
        /// ending in .dwt is written as a DWG too, the drawing template of AutoCAD, with <paramref name="templateDescription"/>
        /// in its template section (null or empty for none); a name ending in .dws is written as a DWG, the standards file of
        /// the Layer Translator.
        /// </summary>
        internal static string Save(
            DxfDatabase database,
            string path,
            string version,
            IList<string> told,
            IProgress<double> progress,
            string templateDescription
        ) => Save(database, path, version, told, progress, templateDescription, false);

        /// <summary>
        /// Saves a database as <see cref="Save(DxfDatabase, string, string, IList{string}, IProgress{double}, string)"/> does,
        /// the old file kept as the .bak of the same name beside it where <paramref name="keepBackup"/> is set, as AutoCAD's
        /// ISAVEBAK 1 keeps <c>plan.bak</c>. The file is written to a temporary file first and put in the place of the old one
        /// only when it is whole (<see cref="WriteAtomically"/>), so that a save that fails part way leaves the old file as it was.
        /// </summary>
        internal static string Save(
            DxfDatabase database,
            string path,
            string version,
            IList<string> told,
            IProgress<double> progress,
            string templateDescription,
            bool keepBackup,
            CadDxfSaveOptions dxfOptions = null
        )
        {
            CadPaths.ThrowIfReservedDeviceName(path);
            progress?.Report(0.0);

            if (!IsDwgName(path) && !IsTemplateName(path) && !IsStandardsName(path))
            {
                foreach (string sentence in WriteDxf(database, path, version, keepBackup, dxfOptions))
                {
                    told?.Add(sentence);
                }

                progress?.Report(1.0);
                return string.Empty;
            }

            if (version != null && !IsDwgVersion(version))
            {
                throw new NotSupportedException(
                    "A DWG is written as AutoCAD 2018 ("
                        + DwgWriter.DefaultVersion
                        + "), 2013 (AC1027), 2010 (AC1024), 2007 (AC1021), 2004 (AC1018) or 2000 (AC1015) only, not as "
                        + version
                        + "."
                );
            }

            byte[] bytes = EncodeDwg(database, version, progress, templateDescription, out string leftOut);
            WriteAtomically(path, temporary => File.WriteAllBytes(temporary, bytes), keepBackup);
            return leftOut;
        }

        /// <summary>
        /// Encodes a database as DWG bytes without touching disk, returning what the writer left out (e.g.
        /// <c>"IMAGE 1, MULTILEADER 2"</c>; empty where nothing was). Refuses any writer failure with a
        /// <see cref="NotSupportedException"/>.
        /// </summary>
        internal static byte[] EncodeDwg(
            DxfDatabase database,
            string version,
            IProgress<double> progress,
            string templateDescription,
            out string leftOut
        )
        {
            byte[] bytes;
            IDictionary<string, int> left;

            try
            {
                bytes = DwgWriter.ToDwg(
                    database,
                    version ?? DwgWriter.DefaultVersion,
                    out left,
                    progress,
                    templateDescription
                );
            }
            catch (Exception exception)
                when (!(exception is OutOfMemoryException || exception is NotSupportedException))
            {
                GeometryHelperLog.Warn("CadDrawingFile: the drawing could not be written as a DWG.", exception);
                throw new NotSupportedException(
                    "The drawing cannot be written as a DWG: " + exception.Message,
                    exception
                );
            }

            var said = new StringBuilder();

            foreach (KeyValuePair<string, int> pair in left)
            {
                said.Append(said.Length == 0 ? string.Empty : ", ")
                    .Append(pair.Key)
                    .Append(' ')
                    .Append(pair.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            leftOut = said.ToString();
            return bytes;
        }

        /// <summary>
        /// Writes a database as a DXF straight to a temporary file beside <paramref name="path"/> and puts it in place
        /// atomically (<see cref="WriteAtomically"/>), leaving <see cref="DxfDatabase.Filename"/> untouched.
        /// </summary>
        internal static IReadOnlyList<string> WriteDxf(
            DxfDatabase database,
            string path,
            string version,
            bool keepBackup,
            CadDxfSaveOptions dxfOptions = null
        )
        {
            IReadOnlyList<string> said = Array.Empty<string>();

            WriteAtomically(
                path,
                temporary =>
                {
                    if (dxfOptions != null && dxfOptions.NeedsProcessing)
                    {
                        byte[] raw;

                        using (var buffer = new MemoryStream())
                        {
                            if (version == null)
                            {
                                database.Save(buffer);
                            }
                            else
                            {
                                said = database.Save(buffer, version);
                            }

                            raw = buffer.ToArray();
                        }

                        bool needsTransform =
                            dxfOptions.Binary
                            || dxfOptions.Precision < 16
                            || dxfOptions.SelectedHandles != null
                            || (
                                !dxfOptions.Preview
                                && Encoding.ASCII.GetString(raw).IndexOf("THUMBNAILIMAGE", StringComparison.Ordinal)
                                    >= 0
                            );

                        using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            if (needsTransform)
                            {
                                dxfOptions.WriteTransformed(raw, version ?? database.Version, file);
                            }
                            else
                            {
                                file.Write(raw, 0, raw.Length);
                            }
                        }

                        return;
                    }

                    // Written through a stream, so that Filename of the database is not left naming the temporary file.
                    using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        if (version == null)
                        {
                            database.Save(file);
                        }
                        else
                        {
                            said = database.Save(file, version);
                        }
                    }
                },
                keepBackup
            );

            return said;
        }

        /// <summary>
        /// Writes a file so that it is never half written: <paramref name="write"/> writes it to a temporary file beside it (a
        /// GUID in its name, ending in .tmp), which is flushed to the disk, then put in the place of the file at the path, as
        /// <see cref="CadSettingsFile"/> puts the app's own files: a file that is a symbolic link is written where the link
        /// leads, and where the replace is refused the finished file is copied over the old one, as a plain write would, so that a
        /// save never fails where the old way worked. A read-only target is refused before any temporary file is written or any
        /// .bak is touched, and in every other case an existing .bak is set aside until the new backup is in place, so a failed
        /// save restores any older .bak unchanged and leaves the target unchanged unless a copy-over fails part way after changing
        /// the target (in which case the staged copy of the previous file is kept beside it and named in the exception). With <paramref name="keepBackup"/> the old file is
        /// kept as the .bak of the same name beside it (<c>plan.bak</c> for <c>plan.dxf</c> and for <c>plan.dwg</c>, as AutoCAD
        /// keeps it, and a .bak that is read-only is cleared first); where a backup cannot be made (a .bak another program holds)
        /// the save is made without one and the log says so. A write that fails leaves the old file untouched and the temporary
        /// file deleted. If the old file is gone and the new one could not be put in its place (the replace failed half way, which
        /// a share can do), the finished temporary file is kept and named in the exception: it is the only copy. Once the file is
        /// in place the shell is told that its folder changed (see <see cref="ShellNotice"/>), so that an Explorer window beside
        /// the drawing shows the new .dwg and the .bak at once and not after F5.
        /// </summary>
        /// <param name="path">The path of the file.</param>
        /// <param name="write">Writes the whole file to the path it is given, replacing what is there.</param>
        /// <param name="keepBackup">Whether the old file is kept as the .bak beside it.</param>
        internal static void WriteAtomically(string path, Action<string> write, bool keepBackup) =>
            WriteAtomicallyWithReplace(path, write, keepBackup, CadSettingsFile.Replace);

        /// <summary>As <see cref="WriteAtomically"/>, with the fallback replace operation supplied for testing.</summary>
        internal static void WriteAtomicallyWithReplace(
            string path,
            Action<string> write,
            bool keepBackup,
            Action<string, string> replace
        )
        {
            CadPaths.ThrowIfReservedDeviceName(path);
            string resolved = CadSettingsFile.ResolveLink(CadSettingsFile.FullPath(path));
            string target = CadSettingsFile.LongIfNeeded(resolved);
            string temporary = CadSettingsFile.TempName(resolved);
            bool existed = File.Exists(target);
            bool finished = false;
            bool keepTemporary = false;

            if (existed && CadSettingsFile.IsReadOnly(target))
            {
                // Refuse a write-protected target before writing a temporary file or touching the .bak, matching AutoCAD.
                throw new UnauthorizedAccessException("Access to the path '" + target + "' is denied.");
            }

            try
            {
                write(temporary);

                // The bytes are on the disk before the old file goes, so that a crash in between loses neither.
                using (var written = new FileStream(temporary, FileMode.Open, FileAccess.Write, FileShare.None))
                {
                    written.Flush(true);
                }

                finished = true;
                PutInPlace(temporary, target, keepBackup, replace, ref keepTemporary);

                // Explorer can miss the notices of the replace and show the old names until it is refreshed.
                ShellNotice.FolderChanged(CadSettingsFile.DirectoryOf(target));
            }
            catch (Exception exception)
                when ((exception is IOException || exception is UnauthorizedAccessException)
                    && existed
                    && finished
                    && !keepTemporary
                    && !File.Exists(target)
                )
            {
                keepTemporary = true;
                throw new IOException(
                    exception.Message + " The old file is gone and the finished one is kept as " + temporary + ".",
                    exception
                );
            }
            finally
            {
                // Never while the old file is gone or damaged and the new one is not in its place: that copy is all there is of the save.
                if (!keepTemporary && !(existed && finished && !File.Exists(target)))
                {
                    CadSettingsFile.Discard(temporary);
                }
            }
        }

        /// <summary>Puts a finished temporary file in the place of the file at the target, the old one kept as the .bak where asked and possible.</summary>
        private static void PutInPlace(
            string temporary,
            string target,
            bool keepBackup,
            Action<string, string> replace,
            ref bool keepTemporary
        )
        {
            string backup = keepBackup ? CadSettingsFile.ChangeExtension(target, ".bak") : null;

            if (string.Equals(backup, target, StringComparison.OrdinalIgnoreCase) || !File.Exists(target))
            {
                backup = null;
            }

            string aside = backup != null && File.Exists(backup) ? SetAside(backup) : null;
            string stagedBackup = null;
            bool keepStagedBackup = false;
            bool backupReplaced = false;

            try
            {
                if (backup != null)
                {
                    for (int attempt = 0; attempt < 2; attempt++)
                    {
                        try
                        {
                            ClearReadOnly(backup);
                            File.Replace(temporary, target, backup);
                            backupReplaced = true;
                            return;
                        }
                        catch (Exception exception)
                            when (exception is IOException || exception is UnauthorizedAccessException)
                        {
                            GeometryHelperLog.Warn(
                                "CadDrawingFile: " + target + " could not be replaced with " + backup + " kept.",
                                exception
                            );
                            RestoreFromBackup(target, backup);

                            // The old .bak is deleted and the replace tried again only where the .bak itself is the trouble
                            // (for example, SetAside could not move it because another program held it).
                            if (
                                attempt != 0
                                || !File.Exists(target)
                                || !File.Exists(backup)
                                || CanWrite(backup, FileShare.None)
                            )
                            {
                                break;
                            }

                            CadSettingsFile.Discard(backup);
                        }
                    }
                }

                if (!File.Exists(target))
                {
                    File.Move(temporary, target);
                    return;
                }

                // Fast path when no backup is kept and using default replace: try atomic File.Replace once so normal
                // saves pay no hashing overhead before falling back to retry/copy-over.
                if (backup == null && replace == (Action<string, string>)CadSettingsFile.Replace)
                {
                    try
                    {
                        File.Replace(temporary, target, null);
                        return;
                    }
                    catch (Exception exception)
                        when (exception is IOException || exception is UnauthorizedAccessException)
                    {
                        // Fall through to staged/fingerprinted copy-over fallback below.
                    }
                }

                // Stage a copy-over backup only when the target can be opened for writing with write sharing.
                bool targetWasWritable = CadSettingsFile.CanOpenForWrite(target);

                if (backup != null && targetWasWritable)
                {
                    stagedBackup = StageCopy(target, backup);
                }

                string beforeHash =
                    stagedBackup == null && targetWasWritable ? CadSettingsFile.TrySha256(target) : null;

                try
                {
                    // Replaced, or, where that is refused, copied over; the old file and any older .bak stay where this throws.
                    replace(temporary, target);
                }
                catch (Exception exception)
                    when ((exception is IOException || exception is UnauthorizedAccessException)
                        && stagedBackup != null
                        && !CadSettingsFile.FilesEqual(target, stagedBackup)
                    )
                {
                    // The copy-over damaged or removed the target before failing: keep the staged copy so the old version survives.
                    keepStagedBackup = true;
                    throw new IOException(
                        exception.Message + " The previous file is kept as " + stagedBackup + ".",
                        exception
                    );
                }
                catch (Exception exception)
                    when ((exception is IOException || exception is UnauthorizedAccessException)
                        && stagedBackup == null
                        && File.Exists(temporary)
                        && (
                            CadSettingsFile.IsKept(temporary)
                            || !CadSettingsFile.IsTargetProvenUnchanged(target, true, beforeHash, targetWasWritable)
                        )
                    )
                {
                    // Copy-over failed without proving the target unchanged: keep the finished temporary file
                    // so neither the old file nor the new save is lost.
                    if (CadSettingsFile.IsKept(temporary))
                    {
                        throw;
                    }

                    keepTemporary = true;
                    throw new IOException(
                        exception.Message
                            + " The target file may be damaged and the finished save is kept as "
                            + temporary
                            + ".",
                        exception
                    );
                }

                if (stagedBackup != null)
                {
                    backupReplaced = CommitBackup(stagedBackup, backup);
                }
            }
            finally
            {
                if (aside != null)
                {
                    if (backupReplaced)
                    {
                        CadSettingsFile.Discard(aside);
                    }
                    else
                    {
                        RestoreAside(aside, backup);
                    }
                }

                if (stagedBackup != null && !keepStagedBackup)
                {
                    CadSettingsFile.Discard(stagedBackup);
                }
            }
        }

        /// <summary>Whether a file can be opened for writing with the given sharing mode.</summary>
        private static bool CanWrite(string path, FileShare share)
        {
            try
            {
                using (new FileStream(path, FileMode.Open, FileAccess.Write, share)) { }

                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return false;
            }
        }

        /// <summary>Moves an existing .bak aside under a temporary name so a failed save can put it back untouched; null when it cannot be moved.</summary>
        private static string SetAside(string backup)
        {
            string aside = CadSettingsFile.TempName(backup);

            try
            {
                File.Move(backup, aside);
                return aside;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return null;
            }
        }

        /// <summary>Puts a .bak set aside by <see cref="SetAside"/> back where it was when the save did not replace the target.</summary>
        private static void RestoreAside(string aside, string backup)
        {
            try
            {
                if (File.Exists(aside) && !File.Exists(backup))
                {
                    File.Move(aside, backup);
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                GeometryHelperLog.Warn(
                    "CadDrawingFile: " + aside + " could not be put back as " + backup + ".",
                    exception
                );
            }
        }

        /// <summary>
        /// Copies the old file to a temporary file beside the .bak, where the replace that would have kept it was refused and the
        /// new file is to be copied over the old: the existing .bak is left untouched until the overwrite succeeds, and a save never
        /// fails for the backup.
        /// </summary>
        private static string StageCopy(string target, string backup)
        {
            string staged = CadSettingsFile.TempName(backup);

            try
            {
                File.Copy(target, staged, true);
                ClearReadOnly(staged);
                return staged;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                GeometryHelperLog.Warn(
                    "CadDrawingFile: " + target + " could not be copied to " + backup + ".",
                    exception
                );
                CadSettingsFile.Discard(staged);
                return null;
            }
        }

        /// <summary>Puts a staged copy of the old file in the place of the .bak after the target has been replaced; returns whether the new .bak is in place, and a save never fails for it.</summary>
        private static bool CommitBackup(string staged, string backup)
        {
            try
            {
                ClearReadOnly(backup);
                CadSettingsFile.Replace(staged, backup);
                return true;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                GeometryHelperLog.Warn(
                    "CadDrawingFile: " + staged + " could not be put in the place of " + backup + ".",
                    exception
                );
                return false;
            }
        }

        /// <summary>Puts the .bak back as the file where a replace that failed half way left the file missing and the .bak holding it.</summary>
        private static void RestoreFromBackup(string target, string backup)
        {
            try
            {
                if (!File.Exists(target) && File.Exists(backup))
                {
                    File.Move(backup, target);
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                GeometryHelperLog.Warn(
                    "CadDrawingFile: " + backup + " could not be put back as " + target + ".",
                    exception
                );
            }
        }

        /// <summary>Clears the read-only mark of a file where it has one, preserving any other attributes such as Hidden.</summary>
        private static void ClearReadOnly(string path)
        {
            if (CadSettingsFile.IsReadOnly(path))
            {
                FileAttributes cleared = File.GetAttributes(path) & ~FileAttributes.ReadOnly;
                File.SetAttributes(path, cleared == 0 ? FileAttributes.Normal : cleared);
            }
        }

        private static bool HasExtension(string path, string extension) =>
            path != null && path.EndsWith(extension, StringComparison.OrdinalIgnoreCase);
    }
}
