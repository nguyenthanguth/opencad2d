using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// What RECOVER, AUDIT and the window's opening of a damaged file share: the recovered drawing as a document of no file of
    /// its own, and the lines that tell a report on the command line.
    /// </summary>
    public static class CadRecovery
    {
        /// <summary>How many repairs the command line shows of a report; the rest are in the log.</summary>
        public const int Shown = 20;

        /// <summary>
        /// Opens a damaged DXF or DWG file, known by its first bytes, as
        /// <see cref="DxfDatabase.Recover(string, out DxfRepairReport)"/> and
        /// <see cref="GeometryHelper.Dwg.DwgReader.Recover(string, out DxfRepairReport)"/> recover it, as a document named
        /// after the file with " (recovered)" behind it and no file of its own, so that saving it asks where and never writes
        /// over the damaged file: <c>plan.dwg (recovered)</c>. A sound DWG comes as it is opened, with an empty report.
        /// </summary>
        /// <param name="path">The path of the file.</param>
        /// <param name="report">What was found and repaired; of a DWG, what was left out too, by handle and kind.</param>
        /// <returns>The document.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path is null.</exception>
        /// <exception cref="IOException">Thrown when the file cannot be read.</exception>
        /// <exception cref="FormatException">Thrown for a binary DXF, or a DWG of which not one object can be read.</exception>
        /// <exception cref="NotSupportedException">Thrown for a DWG of a version that is not read, or with a password.</exception>
        public static CadDocument Open(string path, out DxfRepairReport report) =>
            Open(path, null, CancellationToken.None, out report);

        /// <summary>
        /// <see cref="Open(string, out DxfRepairReport)"/>, telling <paramref name="progress"/> how far the library's
        /// recovery has got, from 0 to 1 and on any thread, and given up with an <see cref="OperationCanceledException"/>
        /// where <paramref name="stop"/> says so, as Esc stops the window's.
        /// </summary>
        internal static CadDocument Open(
            string path,
            IProgress<double> progress,
            CancellationToken stop,
            out DxfRepairReport report
        )
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            CadPaths.ThrowIfReservedDeviceForOpen(path);
            string openPath = CadSettingsFile.LongIfNeeded(path);
            DxfDatabase database;
            IReadOnlyList<string> lost = Array.Empty<string>();

            if (CadDrawingFile.IsDwg(path))
            {
                database = GeometryHelper.Dwg.DwgReader.Recover(
                    ReadShared(openPath),
                    "'" + CadSettingsFile.FileNameOf(path) + "'",
                    null,
                    progress,
                    stop,
                    out report
                );
                CadHookRepair.Apply(database, openPath);
                lost = CadReadLoss.Sentences(database, report);
            }
            else
            {
                database = DxfDatabase.Recover(openPath, progress, stop, out report);
                stop.ThrowIfCancellationRequested();
                database = CadDocument.AsAutoCadReads(database);
                lost = CadR12.Sentences(database).ToList();
            }

            // Making the document of a large drawing takes a while too: a stop is heard between its parts.
            stop.ThrowIfCancellationRequested();

            // As a file opened is: a drawing of R2007 or later with no list of scales is given the default list.
            CadAnnotationScale.EnsureList(database);
            CadDocument document = CadDocument.From(database, CadSettingsFile.FileNameOf(path) + " (recovered)");
            stop.ThrowIfCancellationRequested();
            document.ReadLosses = lost;
            document.RecoveredFrom = CadLoadSecurity.StripExtendedPrefix(CadSettingsFile.FullPath(path));
            return document;
        }

        // The bytes of a file, read also while another program has it open to write it.
        private static byte[] ReadShared(string openPath)
        {
            using (
                var stream = new FileStream(
                    openPath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete
                )
            )
            using (var copy = new MemoryStream())
            {
                stream.CopyTo(copy);
                return copy.ToArray();
            }
        }

        /// <summary>
        /// Why <paramref name="path"/> may not be written by a program: it is the damaged file the drawing was recovered
        /// from, or cannot be told apart from it. Null where it may. The window's Save As asks as for any file.
        /// </summary>
        internal static string RefusalToWriteOver(CadDocument document, string path) =>
            document?.RecoveredFrom != null
            && CadPaths.CompareFiles(document.RecoveredFrom, path) != CadFileComparison.Different
                ? "That is the damaged file the drawing was recovered from, "
                    + path
                    + ": it is not written over. Give another path."
                : null;

        /// <summary>What a program is told of a damaged file it did not ask to recover.</summary>
        internal static string NotAsked(string name) =>
            name + " is damaged and was not opened: ask for recover to open what can be read of it.";

        /// <summary>
        /// Gets whether nothing could be recovered of a file: not one record of a DXF was found in it, or what was repaired could
        /// not be read at all (<see cref="DxfRepairKind.Unreadable"/>, not fixed), so that the drawing is empty and is not worth
        /// opening: a letter saved as plan.dxf.
        /// </summary>
        /// <param name="report">The report of the recovery.</param>
        /// <returns>Whether nothing was recovered.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the report is null.</exception>
        public static bool NothingRecovered(DxfRepairReport report)
        {
            if (report == null)
            {
                throw new ArgumentNullException(nameof(report));
            }

            foreach (DxfRepair repair in report.Repairs)
            {
                if (repair.Kind == DxfRepairKind.Unreadable && !repair.IsFixed)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The repairs a report is told by: the first <see cref="Shown"/>, and after them what a damaged DWG lost, up to as
        /// many again, so that what was left out of the drawing is named.
        /// </summary>
        internal static List<DxfRepair> Told(DxfRepairReport report)
        {
            var told = report.Repairs.Take(Shown).ToList();
            told.AddRange(report.Repairs.Skip(Shown).Where(r => r.Kind == DxfRepairKind.LostData).Take(Shown));
            return told;
        }

        /// <summary>
        /// The lines that tell a report on the command line, as AutoCAD's audit ends: its summary first, then the first
        /// <see cref="Shown"/> repairs and, after them, what a damaged DWG lost, then how many more the log holds
        /// ("12 more in the log.").
        /// </summary>
        /// <param name="report">The report.</param>
        /// <returns>The lines.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the report is null.</exception>
        public static IReadOnlyList<string> Lines(DxfRepairReport report)
        {
            if (report == null)
            {
                throw new ArgumentNullException(nameof(report));
            }

            var lines = new List<string> { report.Summary };
            List<DxfRepair> told = Told(report);
            lines.AddRange(told.Select(r => r.Message));

            if (report.Count > told.Count)
            {
                lines.Add((report.Count - told.Count).ToString(CultureInfo.InvariantCulture) + " more in the log.");
            }

            return lines;
        }
    }
}
