using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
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
        /// <see cref="DxfDatabase.Open(string)"/>. A DXF of R12 is brought to AutoCAD 2018, as AutoCAD 2021 brings one on
        /// opening it; the file is left as it is.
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
            DxfDatabase database = OpenAsStored(path, progress, stop, out isDwg);
            return isDwg ? database : CadR12.AsCurrent(database, stop);
        }

        /// <summary>
        /// Reads a drawing file in the version it is stored in, a DXF of R12 left of R12: what writes the drawing back to a
        /// file of its own, as REFCLOSE and eTransmit do, reads it so.
        /// </summary>
        internal static DxfDatabase OpenAsStored(string path) =>
            OpenAsStored(path, null, CancellationToken.None, out _);

        internal static DxfDatabase OpenAsStored(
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
            database = ForWriting(database, false);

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
            database = ForWriting(database, true);

            WriteAtomically(
                path,
                temporary =>
                {
                    if (dxfOptions != null && dxfOptions.NeedsProcessing)
                    {
                        using (var buffer = new MemoryStream())
                        {
                            if (version == null)
                            {
                                database.Save(buffer);
                                said = Completed(database);
                            }
                            else
                            {
                                said = database.Save(buffer, version);
                            }

                            // What was saved is looked through and written where it lies; a copy is made only to change it.
                            bool needsTransform =
                                dxfOptions.Binary
                                || dxfOptions.Precision < 16
                                || dxfOptions.SelectedHandles != null
                                || (
                                    !dxfOptions.Preview
                                    && Holds(buffer.GetBuffer(), (int)buffer.Length, "THUMBNAILIMAGE")
                                );

                            using (
                                var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None)
                            )
                            {
                                if (needsTransform)
                                {
                                    dxfOptions.WriteTransformed(buffer.ToArray(), version ?? database.Version, file);
                                }
                                else
                                {
                                    buffer.WriteTo(file);
                                }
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
                            said = Completed(database);
                        }
                        else
                        {
                            said = database.Save(file, version);
                        }
                    }
                },
                keepBackup
            );

            // Saved in its own version the library tells of nothing but in its log: the person is told here.
            if (version == null && database.UnreadEntities() is string unread)
            {
                said = new[] { unread };
            }

            return said;
        }

        // Whether the first bytes of an array, as many as given, hold the letters of a word of ASCII.
        private static bool Holds(byte[] bytes, int length, string word)
        {
            for (
                int at = Array.IndexOf(bytes, (byte)word[0], 0, length);
                at >= 0 && at + word.Length <= length;
                at = Array.IndexOf(bytes, (byte)word[0], at + 1, length - at - 1)
            )
            {
                int same = 1;

                while (same < word.Length && bytes[at + same] == word[same])
                {
                    same++;
                }

                if (same == word.Length)
                {
                    return true;
                }
            }

            return false;
        }

        // What a save of the drawing as it stands put in that AutoCAD needs: a save to a version says it in its result.
        private static IReadOnlyList<string> Completed(DxfDatabase saved) =>
            saved.CompletedBySave is string sentence ? new[] { sentence } : Array.Empty<string>();

        /// <summary>A copy of a drawing that holds what it holds, to be changed without changing the drawing.</summary>
        internal static DxfDatabase CopyOf(DxfDatabase database) => Held(StateOf(database), database);

        // The drawing read back from itself, as a step of an undo list is: with the objects kept as the DWG it was opened from
        // holds them, and the pointers to them, which its text alone does not have.
        internal static DxfDatabase StateOf(DxfDatabase database)
        {
            using (var state = new MemoryStream())
            {
                database.SaveState(state);
                state.Position = 0;
                DxfDatabase copy = DxfDatabase.Open(state);
                copy.CarryUnread(database);
                return copy;
            }
        }

        // The drawing read from a text of it, with what the program holds of it beside its text.
        private static DxfDatabase CopyOf(DxfDatabase database, string text)
        {
            DxfDatabase copy = DxfDatabase.Parse(text);
            copy.CarryUnread(database);
            return Held(copy, database);
        }

        private static DxfDatabase Held(DxfDatabase copy, DxfDatabase database)
        {
            copy.Filename = database.Filename;
            copy.FontSearchPath = database.FontSearchPath;
            copy.PatternSearchPath = database.PatternSearchPath;
            copy.File.CurrentTrueColor = database.File.CurrentTrueColor;
            return copy;
        }

        // A program may write a drawing with only some of the symbol tables, or none; the library adds no record to a table
        // that is not there, so the copy to be rid of the names is given the missing ones, empty.
        private static DxfDatabase WithTables(DxfDatabase database)
        {
            string text = database.ToText().Replace("\r\n", "\n");
            string[] missing = new[] { "LTYPE", "LAYER", "STYLE", "DIMSTYLE" }
                .Where(name => !Regex.IsMatch(text, @"\n *0\nTABLE\n *2\n" + name + @"\n"))
                .ToArray();

            if (missing.Length == 0)
            {
                return database;
            }

            bool handles = database.File.HasMarkers;
            long handle = Regex
                .Matches(text, @"\n *(?:5|105)\n([0-9A-Fa-f]{1,15})(?=\n)")
                .Cast<Match>()
                .Select(m => long.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture))
                .DefaultIfEmpty(0)
                .Max();
            string tables = string.Concat(
                missing.Select(name =>
                    "  0\nTABLE\n  2\n"
                    + name
                    + "\n"
                    + (handles ? "  5\n" + (++handle + 0x100).ToString("X") + "\n330\n0\n100\nAcDbSymbolTable\n" : "")
                    + " 70\n0\n"
                    + (handles && name == "DIMSTYLE" ? "100\nAcDbDimStyleTable\n" : "")
                    + "  0\nENDTAB\n"
                )
            );
            Match section = Regex.Match(text, @"\n *2\nTABLES\n");

            if (section.Success)
            {
                text = text.Insert(section.Index + section.Length, tables);
            }
            else
            {
                // Before the blocks or the objects, whichever the file starts with; after the header where it has one.
                Match next = Regex.Match(text, @"(?<=^|\n) *0\nSECTION\n *2\n(?:BLOCKS|ENTITIES|OBJECTS)\n");
                int at = next.Success ? next.Index : text.LastIndexOf("  0\nEOF", StringComparison.Ordinal);
                text = text.Insert(at, "  0\nSECTION\n  2\nTABLES\n" + tables + "  0\nENDSEC\n");
            }

            return CopyOf(database, text);
        }

        // What is written: the drawing itself, or, where it holds a name of an external reference or the picture of a dynamic
        // length that AutoCAD 2021 does not take, a copy rid of it. The drawing is not changed by being saved, as AutoCAD's is not.
        private static DxfDatabase ForWriting(DxfDatabase database, bool dxf)
        {
            DxfDatabase written = HoldsRefusedNames(database, dxf)
                ? WithoutRefusedNames(CopyOf(database), dxf)
                : database;
            HashSet<string> pictures = dxf ? PicturesInBlocks(written) : null;
            return pictures == null || pictures.Count == 0 ? written : WithPicturesFirst(written, pictures);
        }

        // The pictures (*D2) of the dynamic lengths that stand in blocks. AutoCAD 2021 discards a DXF that has one after the
        // block its length is in ("Invalid Block Name:*D2"), as it is where the block was made first.
        private static HashSet<string> PicturesInBlocks(DxfDatabase database) =>
            new HashSet<string>(
                database.LayerTable.Has(CadConstraintStore.DynamicLayer)
                    ? database
                        .BlockTable.Where(b => !b.IsLayout && !b.IsFromExternalReference)
                        .SelectMany(b => b.OfType<DxfDimension>())
                        .Where(d => d.Layer == CadConstraintStore.DynamicLayer && d.DimBlock != null)
                        .Select(d => d.DimBlock.Name)
                    : Enumerable.Empty<string>(),
                StringComparer.OrdinalIgnoreCase
            );

        // A copy whose BLOCKS section has the pictures given first, the other blocks in the order they had.
        private static DxfDatabase WithPicturesFirst(DxfDatabase database, HashSet<string> pictures)
        {
            string[] lines = database.ToText().Replace("\r\n", "\n").Split('\n');
            var before = new List<string>(lines.Length);
            var first = new List<string>();
            var rest = new List<string>();
            List<string> into = before;
            bool blocks = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                bool starts = lines[i].Trim() == "0";

                if (starts && lines[i + 1].Trim() == "SECTION")
                {
                    blocks = i + 3 < lines.Length && lines[i + 3].Trim() == "BLOCKS";
                }
                else if (starts && blocks && lines[i + 1].Trim() == "ENDSEC")
                {
                    before.AddRange(first);
                    before.AddRange(rest);
                    into = before;
                    blocks = false;
                }
                else if (starts && blocks && lines[i + 1].Trim() == "BLOCK")
                {
                    int name = i + 2;

                    while (name + 1 < lines.Length && lines[name].Trim() != "2" && lines[name].Trim() != "0")
                    {
                        name += 2;
                    }

                    into = pictures.Contains(lines[name + 1].Trim()) ? first : rest;
                }

                into.Add(lines[i]);
                into.Add(lines[i + 1]);
            }

            return CopyOf(database, string.Join("\n", before) + "\n");
        }

        // AutoCAD 2021 takes a record xr|NAME only where its flags say it is a reference's (16), and in a DXF no dimension
        // style of such a name at all.
        private static List<string> Refused(DxfSymbolTable table, bool dxf) =>
            table
                .Cast<DxfSymbolTableRecord>()
                .Where(r =>
                    CadCommands.IsOfReference(r.Name)
                    && ((FlagsOf(r) & 16) == 0 || (dxf && r is DxfDimStyleTableRecord))
                )
                .Select(r => r.Name)
                .ToList();

        private static int FlagsOf(DxfSymbolTableRecord record) =>
            int.TryParse(record.Item?.File.ValueOf(record.Item, 70)?.Trim(), out int flags) ? flags : 0;

        private static IEnumerable<DxfSymbolTable> NamedTables(DxfDatabase database) =>
            new DxfSymbolTable[]
            {
                database.LinetypeTable,
                database.TextStyleTable,
                database.LayerTable,
                database.DimStyleTable,
            };

        private static bool HoldsRefusedNames(DxfDatabase database, bool dxf) =>
            new[] { database.Celtype, database.Clayer, database.Dimstyle, database.Textstyle }.Any(n =>
                n != null && CadCommands.IsOfReference(n)
            )
            || NamedTables(database).Any(t => Refused(t, dxf).Count > 0)
            || database.LayerTable.Any(l =>
                !CadCommands.IsOfReference(l.Name) && CadCommands.IsOfReference(l.LinetypeName)
            )
            || NamingObjects(database).Any(e => NamesRefused(database, e));

        // The objects written that may name such a record. An object can name one the drawing has no record of, so no table
        // tells: the bytes of each are searched for the |, and only an object that has one is read.
        private static IEnumerable<DxfEntity> NamingObjects(DxfDatabase database)
        {
            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                // What an external reference holds is not written.
                if (block.IsFromExternalReference || CadCommands.IsOfReference(block.Name))
                {
                    continue;
                }

                foreach (DxfItem item in block.AllItems())
                {
                    if (HasBar(database.File, item))
                    {
                        yield return DxfEntity.Of(item);
                    }
                }
            }
        }

        private static bool HasBar(DxfFile file, DxfItem item)
        {
            // An entity of one record, nearly every one, is read where it stands: a list of its records for each would
            // make a save take more memory than the file it writes.
            if (item.Count == 1 && item.Parent == null && item.Type != "INSERT")
            {
                return HasBar(file.RecordAt(item, 0));
            }

            foreach (DxfFile.Rec record in file.RecordsOf(item))
            {
                if (HasBar(record))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasBar(DxfFile.Rec record) =>
            Array.IndexOf(record.Bytes, (byte)'|', record.Start, record.End - record.Start) >= 0;

        private static bool Lost(DxfSymbolTable table, string name) =>
            name != null && CadCommands.IsOfReference(name) && !table.Has(name);

        private static bool NamesRefused(DxfDatabase database, DxfEntity entity)
        {
            // A linetype of a reference is on no object AutoCAD reads, whether the drawing has its record or not.
            if (CadCommands.IsOfReference(entity.Linetype) || Lost(database.LayerTable, entity.Layer))
            {
                return true;
            }

            switch (entity)
            {
                case DxfDimension dimension:
                    return Lost(database.DimStyleTable, dimension.DimensionStyleName);
                case DxfLeader leader:
                    return Lost(database.DimStyleTable, leader.DimensionStyleName);
                case DxfTolerance tolerance:
                    return Lost(database.DimStyleTable, tolerance.DimensionStyleName);
                case DxfDBText text:
                    return Lost(database.TextStyleTable, text.TextStyleName);
                case DxfMText text:
                    return Lost(database.TextStyleTable, text.TextStyleName);
                case DxfBlockReference reference:
                    return reference
                        .AttributeCollection.Cast<DxfAttributeReference>()
                        .Any(a =>
                            CadCommands.IsOfReference(a.Linetype)
                            || Lost(database.LayerTable, a.Layer)
                            || Lost(database.TextStyleTable, a.TextStyleName)
                        );
                default:
                    return false;
            }
        }

        // Every refused record is bound, xr|XD becoming xr$0$XD with what names it, in use or not; a name that has no record,
        // or that may not be used, goes to the Standard of its kind.
        private static DxfDatabase WithoutRefusedNames(DxfDatabase database, bool dxf)
        {
            database = WithTables(database);

            // The current layer of the file is the one its record is bound to; one of a reference's own cannot be current.
            string current = database.Clayer;
            DxfLayerTableRecord own =
                current != null && database.LayerTable.Has(current) ? database.LayerTable[current] : null;
            bool ownOfReference = own != null && (FlagsOf(own) & 16) != 0;

            foreach (DxfSymbolTable table in NamedTables(database).ToList())
            {
                string kind =
                    table == database.LinetypeTable ? "LTYPE"
                    : table == database.TextStyleTable ? "STYLE"
                    : table == database.LayerTable ? "LAYER"
                    : "DIMSTYLE";
                database.BindDependentSymbols(kind, Refused(table, dxf));
            }

            if (CadCommands.IsOfReference(database.Celtype))
            {
                database.Celtype = "ByLayer";
            }

            // A layer 0 to go to, where the file has no layer of its own.
            if (!database.LayerTable.Has("0"))
            {
                AddContinuous(database);
                database.LayerTable.Add(new DxfLayerTableRecord { Name = "0" });
            }

            var legal = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (current != null && CadCommands.IsOfReference(current))
            {
                database.Clayer =
                    ownOfReference ? "0"
                    : own != null ? own.Name
                    : LegalLayer(database, current, legal);
            }

            foreach (DxfLayerTableRecord layer in database.LayerTable)
            {
                if (!CadCommands.IsOfReference(layer.Name) && CadCommands.IsOfReference(layer.LinetypeName))
                {
                    AddContinuous(database);
                    layer.LinetypeName = "Continuous";
                }
            }

            if (CadCommands.IsOfReference(database.Dimstyle))
            {
                database.Dimstyle = DimensionFallback(database);
            }

            if (CadCommands.IsOfReference(database.Textstyle))
            {
                database.Textstyle = TextFallback(database);
            }

            foreach (DxfEntity entity in NamingObjects(database).ToList())
            {
                LetGo(database, entity, legal);

                if (entity is DxfBlockReference reference)
                {
                    foreach (DxfAttributeReference attribute in reference.AttributeCollection)
                    {
                        LetGo(database, attribute, legal);
                    }
                }
            }

            return database;
        }

        // The layer the file gets for a name with a | that has no record: one of the legal name, numbered past those the
        // drawing has, as Bind names a layer of a reference, with _ for the other characters no layer can have.
        private static string LegalLayer(DxfDatabase database, string lost, Dictionary<string, string> made)
        {
            if (made.TryGetValue(lost, out string name))
            {
                return name;
            }

            int number = 0;
            var barred = new string(
                lost.Select(c =>
                        c != '|' && (char.IsControl(c) || CadLayerEditor.InvalidNameCharacters.Contains(c)) ? '_' : c
                    )
                    .ToArray()
            );

            do
            {
                name = barred.Replace("|", "$" + number++.ToString(CultureInfo.InvariantCulture) + "$");
            } while (database.LayerTable.Has(name));

            AddContinuous(database);
            database.LayerTable.Add(new DxfLayerTableRecord { Name = name });
            made.Add(lost, name);
            return name;
        }

        private static void LetGo(DxfDatabase database, DxfEntity entity, Dictionary<string, string> legal)
        {
            if (CadCommands.IsOfReference(entity.Linetype))
            {
                entity.Linetype = "ByLayer";
            }

            // AutoCAD 2021 makes a record for a layer the file has none of, and its audit then refuses the | of this one.
            if (Lost(database.LayerTable, entity.Layer))
            {
                entity.Layer = LegalLayer(database, entity.Layer, legal);
            }

            switch (entity)
            {
                case DxfDimension dimension when Lost(database.DimStyleTable, dimension.DimensionStyleName):
                    dimension.DimensionStyleName = DimensionFallback(database);
                    break;
                case DxfLeader leader when Lost(database.DimStyleTable, leader.DimensionStyleName):
                    leader.DimensionStyleName = DimensionFallback(database);
                    break;
                case DxfTolerance tolerance when Lost(database.DimStyleTable, tolerance.DimensionStyleName):
                    tolerance.DimensionStyleName = DimensionFallback(database);
                    break;
                case DxfDBText text when Lost(database.TextStyleTable, text.TextStyleName):
                    text.TextStyleName = TextFallback(database);
                    break;
                case DxfMText text when Lost(database.TextStyleTable, text.TextStyleName):
                    text.TextStyleName = TextFallback(database);
                    break;
            }
        }

        // Standard, else the first style that is no reference's, else AutoCAD's Standard, added.
        private static string Fallback(DxfSymbolTable table) =>
            table.Has("Standard")
                ? "Standard"
                : table
                    .Cast<DxfSymbolTableRecord>()
                    .Select(r => r.Name)
                    .FirstOrDefault(n => !string.IsNullOrEmpty(n) && !CadCommands.IsOfReference(n));

        private static string DimensionFallback(DxfDatabase database)
        {
            string name = Fallback(database.DimStyleTable);

            if (name == null)
            {
                DxfDimStyleTableRecord style = database.GetDimstyleData();
                style.Name = name = "Standard";
                database.DimStyleTable.Add(style);
            }

            return name;
        }

        private static string TextFallback(DxfDatabase database)
        {
            string name = Fallback(database.TextStyleTable);

            if (name == null)
            {
                name = "Standard";
                database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = name, FileName = "txt" });
            }

            return name;
        }

        internal static void AddContinuous(DxfDatabase database)
        {
            if (!database.LinetypeTable.Has("Continuous"))
            {
                database.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "Continuous" });
            }
        }

        /// <summary>
        /// What a save on this thread is told just before a finished file is put in the place of the one at a path, so that a
        /// drawing held is let go for that alone; what it gives is disposed once the file is there. Null for nothing.
        /// </summary>
        [ThreadStatic]
        internal static Func<string, CadDocument.LetGoFor> Replacing;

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

                using (CadDocument.LetGoFor letGo = Replacing?.Invoke(resolved))
                {
                    PutInPlace(temporary, target, keepBackup, replace, ref keepTemporary);

                    if (letGo != null)
                    {
                        letGo.Placed = true;
                    }
                }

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
