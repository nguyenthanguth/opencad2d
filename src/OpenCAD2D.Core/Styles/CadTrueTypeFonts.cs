using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>
    /// The TrueType fonts of the machine by their family, as AutoCAD's Text Style dialog lists them and writes a style of one:
    /// the file of its regular face (group 3, <c>arial.ttf</c>) beside the family (the style's extended data, Arial). Each
    /// font file of the Fonts folder of Windows and of the user's is read once, for its family and face in its name table,
    /// and for the other names the family has in other languages (<see cref="LocalNamesOf"/>).
    /// </summary>
    public static class CadTrueTypeFonts
    {
        private static readonly char[] InvalidPathChars = Path.GetInvalidPathChars();

        private static readonly Lazy<FontCatalog> Catalog = new Lazy<FontCatalog>(ScanCatalog);

        // Enough to have several files wait on the disk at once, without taking a large machine whole.
        private static readonly int ScanThreads = Math.Min(16, Environment.ProcessorCount);

        private static Func<string, bool, bool, string, double> _measureWidth;

        // What lists a font folder's files, the full path of each: put aside by the tests, which hide some of them so as to
        // see a drawing as a machine without them shows it.
        internal static Func<string, IEnumerable<string>> Listing = Directory.GetFiles;

        // Whether the canvases are to take a family Windows has as not there; null but in the tests that hide fonts.
        internal static Func<string, bool> Unlisted;

        /// <summary>
        /// Gets or sets how wide the canvas draws letters of a TrueType font one unit high at their own width: given the family
        /// (null for the canvas's own font), whether bold, whether italic and the letters, the width from the start of the first
        /// to the end of the last. The runs of an MTEXT in several looks are put one after another by it; where it is null, as in
        /// a test with no canvas, a letter is taken as 0.6 of the height wide, as a text's picking box takes it. The window sets
        /// it to the canvas's own measure.
        /// </summary>
        public static Func<string, bool, bool, string, double> MeasureWidth
        {
            get => Volatile.Read(ref _measureWidth);
            set => Volatile.Write(ref _measureWidth, value);
        }

        /// <summary>
        /// The family the canvas draws a letter from that the face of a font name lacks, given the name, bold, italic and the
        /// letter's code point; null where the canvas has none. Set with <see cref="MeasureWidth"/>, so that outlines of words
        /// (TXTEXP, the vector files) take the letter the words are measured with.
        /// </summary>
        internal static Func<string, bool, bool, int, string> FallbackFamily { get; set; }

        private static readonly Lazy<Task> Warming = new Lazy<Task>(() =>
            CadWarmUp.Run("the TrueType fonts", () => _ = Catalog.Value) // not translated: the names of font faces and of a warm-up
        );

        /// <summary>
        /// Reads the fonts of the machine ahead (the scan of the Fonts folders that the first of <see cref="Families"/>,
        /// <see cref="FileOf"/>, <see cref="FamilyOf"/> or <see cref="LocalNamesOf"/> makes, and the first
        /// <see cref="CadDocument.GetDisplay"/> of a drawing with a text), several files at once, at below normal priority, and
        /// gives back at once. A machine with 2 447 font files reads them in 0.1 s once Windows has them at hand; the first
        /// time on a machine can take far longer (13 s was reported for a first display). The app calls it after its
        /// window has drawn, so that the Text Style dialog and the MTEXT editor find the list read; a program that only shows
        /// drawings calls it as it starts. It may be called while another thread draws: a call that comes while the scan runs
        /// waits for it and does not repeat it, and the lists are the same whether or not this was called. Calling it again
        /// gives the same task.
        /// </summary>
        /// <returns>The task, complete when the fonts are read.</returns>
        public static Task WarmUp() => Warming.Value;

        /// <summary>Gets the families found, in ordinal order, letters of either case the same: Arial, Calibri, ...</summary>
        public static IReadOnlyList<string> Families => Catalog.Value.Files.Keys.ToList();

        /// <summary>
        /// Gets the file a style of a family is written with: the regular face's file name, as arial.ttf for Arial; for a face
        /// after the first in a TrueType collection (.ttc), <c>&lt;family&gt;.ttf</c> as AutoCAD 2021 writes it (MS PGothic.ttf);
        /// otherwise the family's name without spaces plus .ttf where no file of it is found.
        /// </summary>
        /// <param name="family">The family, as Arial.</param>
        /// <returns>The file name, without its folder.</returns>
        public static string FileOf(string family)
        {
            string name = (family ?? string.Empty).Trim();
            return Catalog.Value.Files.TryGetValue(name, out string file)
                ? file
                : name.Replace(" ", string.Empty).ToLowerInvariant() + ".ttf";
        }

        /// <summary>
        /// Gets the names a family has besides its English one, as its name table holds them (family name 1, and the typographic
        /// family name 16 where there is one), in every language: DotumChe has 돋움체, Malgun Gothic 맑은 고딕, MS Gothic
        /// ＭＳ ゴシック, Arial none. A name equal to the English one, or to another, letters of either case the same, is left
        /// out; the names come in the order of their language ids, so the same fonts give the same list on every read.
        /// </summary>
        /// <param name="family">The family by its English name, as <see cref="Families"/> lists it, letters of either case the same.</param>
        /// <returns>The other names; empty for a family with one name and for a name that is no family found.</returns>
        public static IReadOnlyList<string> LocalNamesOf(string family)
        {
            string name = (family ?? string.Empty).Trim();
            return name.Length > 0 && Catalog.Value.Others.TryGetValue(name, out string[] names)
                ? names
                : Array.Empty<string>();
        }

        /// <summary>Gets the family of a font file a style names (arial.ttf or arialbd.ttf gives Arial); null where none found has that file.</summary>
        /// <param name="fileName">The file, with or without its folder.</param>
        /// <returns>The family, or null.</returns>
        public static string FamilyOf(string fileName) => FamilyIn(Catalog.Value, fileName);

        /// <summary>Gets whether a path string contains characters forbidden by <see cref="Path"/> on .NET Framework.</summary>
        internal static bool HasInvalidPathChars(string path) =>
            !string.IsNullOrEmpty(path) && path.IndexOfAny(InvalidPathChars) >= 0;

        /// <summary>Gets the lower-case file extension of a path, or empty where the path is null, empty or has invalid path characters.</summary>
        internal static string SafeExtension(string path) =>
            string.IsNullOrEmpty(path) || HasInvalidPathChars(path)
                ? string.Empty
                : Path.GetExtension(path).ToLowerInvariant();

        /// <summary>Gets the file name of a path, or null where the path is null, empty or has invalid path characters.</summary>
        internal static string SafeFileName(string path) =>
            string.IsNullOrEmpty(path) || HasInvalidPathChars(path) ? null : Path.GetFileName(path);

        /// <summary>Gets the file name without extension of a path, or empty where the path is null, empty or has invalid path characters.</summary>
        internal static string SafeFileNameWithoutExtension(string path) =>
            string.IsNullOrEmpty(path) || HasInvalidPathChars(path)
                ? string.Empty
                : Path.GetFileNameWithoutExtension(path);

        /// <summary>Gets whether a lower-case extension names a TrueType or OpenType font file (.ttf, .ttc or .otf).</summary>
        internal static bool IsTrueTypeExtension(string extension) =>
            extension == ".ttf" || extension == ".ttc" || extension == ".otf";

        /// <summary>Gets whether a path or file name has a TrueType or OpenType font extension (.ttf, .ttc or .otf).</summary>
        internal static bool IsTrueTypePath(string path) => IsTrueTypeExtension(SafeExtension(path));

        /// <summary>
        /// Gets whether a name is a font file's: one that ends in .shx, .ttf, .ttc or .otf. A family may begin with a full
        /// stop, as .VnTimeH does, and what follows it is no extension.
        /// </summary>
        internal static bool IsFontFileName(string name) => SafeExtension(name) == ".shx" || IsTrueTypePath(name);

        /// <summary>
        /// Gets the path of the font file a face is read from, for measuring its letters: a file by its path, or in the Fonts
        /// folders by its name; a family by the file of its bold, italic or regular face as asked, the regular one where it has
        /// no such face; Arial for no name. Returns null where no file is found or where the family lives only at a face index
        /// after 0 in a TrueType collection (.ttc), which a path alone cannot name; see <see cref="FaceFileOf"/>.
        /// </summary>
        internal static string PathOf(string name, bool bold, bool italic) => PathIn(Catalog.Value, name, bold, italic);

        /// <summary>
        /// Gets the font file a face is read from and the place of the face in it, as <see cref="PathOf"/> does and also for a
        /// later face of a TrueType collection: MS PGothic is msgothic.ttc at 2, by its name or by "MS PGothic.ttf", the file
        /// AutoCAD 2021 writes in a style for it. A style that has its own file or face is taken before the regular one.
        /// </summary>
        /// <param name="name">The family, or a font file; Arial for none.</param>
        /// <param name="bold">Whether bold.</param>
        /// <param name="italic">Whether italic.</param>
        /// <param name="face">The place of the face in the file, counted from 0.</param>
        /// <returns>The file, or null.</returns>
        internal static string FaceFileOf(string name, bool bold, bool italic, out int face) =>
            FaceFileIn(Catalog.Value, name, bold, italic, out face);

        /// <summary>
        /// Gets the family and Bold/Italic style flags of a scanned TrueType font file (as <c>arialbd.ttf</c> gives Arial,
        /// bold, not italic); false where no scanned file matches <paramref name="fileName"/>.
        /// </summary>
        internal static bool TryFaceOf(string fileName, out string family, out bool bold, out bool italic) =>
            TryFaceIn(Catalog.Value, fileName, out family, out bold, out italic);

        /// <summary>
        /// Resolves a TrueType font name typed to <c>-STYLE</c> (such as <c>Arial</c>, <c>Arial Bold</c>,
        /// <c>Arial Italic</c> or <c>Arial Bold Italic</c>) to its canonical installed family, bold/italic flags and
        /// matching face file name (such as <c>arialbi.ttf</c>); false where no installed family matches.
        /// </summary>
        internal static bool TryResolveName(
            string typed,
            out string family,
            out bool bold,
            out bool italic,
            out string fileName
        )
        {
            string name = (typed ?? string.Empty).Trim();

            if (name.Length > 0)
            {
                FontCatalog catalog = Catalog.Value;

                if (TryCanonicalFamily(catalog, name, out family))
                {
                    bold = false;
                    italic = false;
                    fileName = catalog.Files[family];
                    return true;
                }

                (string suffix, bool b, bool i)[] suffixes =
                {
                    (" Bold Italic", true, true), // not translated: the names of font faces and of a warm-up
                    (" Bold", true, false),
                    (" Italic", false, true),
                };

                foreach ((string suffix, bool b, bool i) entry in suffixes)
                {
                    if (
                        name.Length > entry.suffix.Length
                        && name.EndsWith(entry.suffix, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        string baseName = name.Substring(0, name.Length - entry.suffix.Length).TrimEnd();

                        if (TryCanonicalFamily(catalog, baseName, out family))
                        {
                            bold = entry.b;
                            italic = entry.i;
                            string key = family + (bold ? "|1" : "|0") + (italic ? "1" : "0");
                            fileName = catalog.Paths.TryGetValue(key, out string facePath)
                                ? Path.GetFileName(facePath)
                                : catalog.Files[family];
                            return true;
                        }
                    }
                }
            }

            family = null;
            bold = false;
            italic = false;
            fileName = null;
            return false;
        }

        private static bool TryCanonicalFamily(FontCatalog catalog, string candidate, out string family)
        {
            if (catalog.Files.ContainsKey(candidate))
            {
                foreach (string key in catalog.Files.Keys)
                {
                    if (string.Equals(key, candidate, StringComparison.OrdinalIgnoreCase))
                    {
                        family = key;
                        return true;
                    }
                }
            }

            family = null;
            return false;
        }

        private static bool TryFaceIn(
            FontCatalog catalog,
            string fileName,
            out string family,
            out bool bold,
            out bool italic
        )
        {
            string file = SafeFileName(fileName);

            if (!string.IsNullOrEmpty(file) && catalog.FilesByName.TryGetValue(file, out FileFace face))
            {
                family = face.Family;
                bold = face.Bold;
                italic = face.Italic;
                return true;
            }

            family = null;
            bold = false;
            italic = false;
            return false;
        }

        private static string FamilyIn(FontCatalog catalog, string fileName) =>
            TryFaceIn(catalog, fileName, out string family, out _, out _) ? family : null;

        private static string PathIn(FontCatalog catalog, string name, bool bold, bool italic)
        {
            string family = string.IsNullOrWhiteSpace(name) ? "Arial" : name.Trim();

            if (HasInvalidPathChars(family))
            {
                return null;
            }

            string extension = SafeExtension(family);

            if (IsTrueTypeExtension(extension))
            {
                string styled = bold || italic ? FamilyIn(catalog, family) : null;

                if (
                    styled != null
                    && catalog.Paths.TryGetValue(styled + (bold ? "|1" : "|0") + (italic ? "1" : "0"), out string face)
                )
                {
                    return face;
                }

                if (Path.IsPathRooted(family) && File.Exists(family))
                {
                    return family;
                }

                string file = SafeFileName(family);
                return !string.IsNullOrEmpty(file) && catalog.Paths.TryGetValue("/" + file, out string byFile)
                    ? byFile
                    : null;
            }

            if (
                catalog.Paths.TryGetValue(family + (bold ? "|1" : "|0") + (italic ? "1" : "0"), out string found)
                || catalog.Paths.TryGetValue(family + "|00", out found)
            )
            {
                return found;
            }

            return
                catalog.PrimaryFamilies.Contains(family)
                && catalog.Files.TryGetValue(family, out string regular)
                && catalog.Paths.TryGetValue("/" + regular, out found)
                ? found
                : null;
        }

        private static string FaceFileIn(FontCatalog catalog, string name, bool bold, bool italic, out int face)
        {
            face = 0;
            string found = PathIn(catalog, name, bold, italic);
            string family = string.IsNullOrWhiteSpace(name) ? "Arial" : name.Trim();

            if (HasInvalidPathChars(family))
            {
                return found;
            }

            if (IsTrueTypeExtension(SafeExtension(family)))
            {
                if (found != null)
                {
                    return found;
                }

                family = SafeFileNameWithoutExtension(family);
            }

            string styled = family + (bold ? "|1" : "|0") + (italic ? "1" : "0");

            if (
                (
                    catalog.Later.TryGetValue(styled, out KeyValuePair<string, int> later)
                    && !catalog.Paths.ContainsKey(styled)
                ) || (found == null && catalog.Later.TryGetValue(family + "|00", out later))
            )
            {
                face = later.Value;
                return later.Key;
            }

            return found;
        }

        internal static SortedDictionary<string, string> Scan() => ScanCatalog().Files;

        /// <summary>The other names of each family from a fresh scan of the font folders, uncached (for tests).</summary>
        internal static Dictionary<string, string[]> ScanOthers() => ScanCatalog().Others;

        /// <summary>Scans the given folders into an isolated catalog (for tests).</summary>
        internal static FontCatalog ScanFolders(IEnumerable<string> folders) => ScanCatalog(folders);

        private static FontCatalog ScanCatalog() =>
            ScanCatalog(
                new[]
                {
                    Environment.GetFolderPath(Environment.SpecialFolder.Fonts),
                    Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "Microsoft",
                        "Windows",
                        "Fonts"
                    ),
                }
            );

        private static FontCatalog ScanCatalog(IEnumerable<string> folders)
        {
            // For each family the file of its regular face, else of the shortest name, ties by the name's letters.
            var best = new SortedDictionary<string, KeyValuePair<int, string>>(StringComparer.OrdinalIgnoreCase);
            var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var ranks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var later = new Dictionary<string, KeyValuePair<string, int>>(StringComparer.OrdinalIgnoreCase);
            var laterRanks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var filesByName = new Dictionary<string, FileFace>(StringComparer.OrdinalIgnoreCase);
            var primaryFamilies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var others = new Dictionary<string, List<KeyValuePair<int, string>>>(StringComparer.OrdinalIgnoreCase);

            var listedPaths = new List<string>();

            foreach (string folder in folders.Where(f => !string.IsNullOrEmpty(f) && Directory.Exists(f)))
            {
                string[] found;

                try
                {
                    found = Listing(folder).ToArray();
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    GeometryHelperLog.Warn(
                        "CadTrueTypeFonts: the folder " + folder + " could not be listed.",
                        exception
                    );
                    continue;
                }

                Array.Sort(found, (a, b) =>
                {
                    int cmp = StringComparer.OrdinalIgnoreCase.Compare(a, b);
                    return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(a, b);
                });

                listedPaths.AddRange(found.Where(IsTrueTypePath));
            }

            // The files are read several at once: the first look at a file waits on the disk and on the virus scanner, far
            // longer than its names take to read, and a machine has some thousands. What is kept is merged in the order of
            // the list, so that the catalog is the same as one file read after another.
            var read = new List<FaceInfo>[listedPaths.Count];
            ThreadPriority priority = Thread.CurrentThread.Priority;
            Parallel.For(
                0,
                read.Length,
                new ParallelOptions { MaxDegreeOfParallelism = ScanThreads },
                () =>
                {
                    // The pool's threads read at the caller's priority: below normal where WarmUp runs the scan.
                    ThreadPriority own = Thread.CurrentThread.Priority;
                    Thread.CurrentThread.Priority = priority;
                    return own;
                },
                (i, _, own) =>
                {
                    read[i] = ReadFaces(listedPaths[i]);
                    return own;
                },
                own => Thread.CurrentThread.Priority = own
            );

            for (int at = 0; at < read.Length; at++)
            {
                string path = listedPaths[at];
                List<FaceInfo> faces = read[at];

                if (faces.Count == 0)
                {
                    continue;
                }

                string file = Path.GetFileName(path);

                if (!paths.ContainsKey("/" + file))
                {
                    paths["/" + file] = path;
                }

                foreach (FaceInfo info in faces)
                {
                    string family = info.Family;
                    string face = info.Face;

                    if (!others.TryGetValue(family, out List<KeyValuePair<int, string>> listed))
                    {
                        others[family] = listed = new List<KeyValuePair<int, string>>();
                    }

                    listed.AddRange(info.Named);
                    string styleName = face ?? string.Empty;
                    bool bold = styleName.IndexOf("Bold", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool italic =
                        styleName.IndexOf("Italic", StringComparison.OrdinalIgnoreCase) >= 0
                        || styleName.IndexOf("Oblique", StringComparison.OrdinalIgnoreCase) >= 0;

                    if (info.Index == 0 && !filesByName.ContainsKey(file))
                    {
                        filesByName[file] = new FileFace(family, bold, italic);
                    }

                    string styled = family + (bold ? "|1" : "|0") + (italic ? "1" : "0");
                    bool plain =
                        styleName.Length == 0
                        || new[] { "Regular", "Bold", "Italic", "Bold Italic", "Oblique", "Bold Oblique" }.Contains( // not translated: the names of font faces and of a warm-up
                            styleName,
                            StringComparer.OrdinalIgnoreCase
                        );
                    int faceRank = (plain ? 0 : 1000) + file.Length;

                    if (info.Index == 0)
                    {
                        primaryFamilies.Add(family);

                        if (
                            !ranks.TryGetValue(styled, out int keptRank)
                            || faceRank < keptRank
                            || (faceRank == keptRank && string.CompareOrdinal(path, paths[styled]) < 0)
                        )
                        {
                            ranks[styled] = faceRank;
                            paths[styled] = path;
                        }
                    }
                    else if (
                        !laterRanks.TryGetValue(styled, out int laterRank)
                        || faceRank < laterRank
                        || (faceRank == laterRank && string.CompareOrdinal(path, later[styled].Key) < 0)
                    )
                    {
                        laterRanks[styled] = faceRank;
                        later[styled] = new KeyValuePair<string, int>(path, info.Index);
                    }

                    // AutoCAD 2021 writes "<family>.ttf" (e.g. "MS PGothic.ttf") for faces after index 0 in a .ttc.
                    string listedFile = info.Index == 0 ? file : family + ".ttf";
                    int rank =
                        (info.Index == 0 ? 0 : 10000)
                        + (string.Equals(face, "Regular", StringComparison.OrdinalIgnoreCase) ? 0 : 1000)
                        + listedFile.Length;

                    if (
                        !best.TryGetValue(family, out KeyValuePair<int, string> kept)
                        || rank < kept.Key
                        || (rank == kept.Key && string.CompareOrdinal(listedFile, kept.Value) < 0)
                    )
                    {
                        best[family] = new KeyValuePair<int, string>(rank, listedFile);
                    }
                }
            }

            var files = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, KeyValuePair<int, string>> pair in best)
            {
                files[pair.Key] = pair.Value.Value;
            }

            return new FontCatalog(files, paths, later, filesByName, primaryFamilies, OtherNames(others));
        }

        /// <summary>An immutable snapshot of the machine's TrueType families, face paths and local names, published once by <see cref="Catalog"/>.</summary>
        internal sealed class FontCatalog
        {
            internal FontCatalog(
                SortedDictionary<string, string> files,
                Dictionary<string, string> paths,
                Dictionary<string, KeyValuePair<string, int>> later,
                Dictionary<string, FileFace> filesByName,
                HashSet<string> primaryFamilies,
                Dictionary<string, string[]> others
            )
            {
                Files = files;
                Paths = paths;
                Later = later;
                FilesByName = filesByName;
                PrimaryFamilies = primaryFamilies;
                Others = others;
            }

            internal SortedDictionary<string, string> Files { get; }

            internal Dictionary<string, string> Paths { get; }

            // The file and place of the faces after the first of a collection, by family and style as Paths has them.
            internal Dictionary<string, KeyValuePair<string, int>> Later { get; }

            internal Dictionary<string, FileFace> FilesByName { get; }

            internal HashSet<string> PrimaryFamilies { get; }

            internal Dictionary<string, string[]> Others { get; }

            internal string FamilyOf(string fileName) => CadTrueTypeFonts.FamilyIn(this, fileName);

            internal string PathOf(string name, bool bold, bool italic) =>
                CadTrueTypeFonts.PathIn(this, name, bold, italic);

            internal bool TryFaceOf(string fileName, out string family, out bool bold, out bool italic) =>
                CadTrueTypeFonts.TryFaceIn(this, fileName, out family, out bold, out italic);
        }

        internal sealed class FileFace
        {
            internal FileFace(string family, bool bold, bool italic)
            {
                Family = family;
                Bold = bold;
                Italic = italic;
            }

            internal string Family { get; }

            internal bool Bold { get; }

            internal bool Italic { get; }
        }

        private sealed class FaceInfo
        {
            internal FaceInfo(int index, string family, string face, List<KeyValuePair<int, string>> named)
            {
                Index = index;
                Family = family;
                Face = face;
                Named = named;
            }

            internal int Index { get; }

            internal string Family { get; }

            internal string Face { get; }

            internal List<KeyValuePair<int, string>> Named { get; }
        }

        /// <summary>
        /// The other names of each family: those of every face it has, an English one (any English language) and a repeat
        /// left out, in the order of their language ids and then of their letters, so that the faces' file order never shows.
        /// </summary>
        private static Dictionary<string, string[]> OtherNames(
            Dictionary<string, List<KeyValuePair<int, string>>> named
        )
        {
            var result = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, List<KeyValuePair<int, string>>> pair in named)
            {
                var distinct = new List<string>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { pair.Key };

                foreach (
                    KeyValuePair<int, string> other in pair
                        .Value.Where(o => (o.Key & 0x3FF) != 9)
                        .OrderBy(o => o.Key)
                        .ThenBy(o => o.Value, StringComparer.Ordinal)
                )
                {
                    if (seen.Add(other.Value))
                    {
                        distinct.Add(other.Value);
                    }
                }

                if (distinct.Count > 0)
                {
                    result[pair.Key] = distinct.ToArray();
                }
            }

            return result;
        }

        /// <summary>
        /// Reads the family (name 1), the face (name 2) and all Windows family names (name 1 and 16) of every font face
        /// in a TrueType/OpenType file or .ttc collection.
        /// </summary>
        private static List<FaceInfo> ReadFaces(string path)
        {
            var faces = new List<FaceInfo>();

            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var reader = new BinaryReader(stream))
                {
                    long[] faceOffsets = ReadSfntFaceOffsets(stream, reader);

                    for (int i = 0; i < faceOffsets.Length; i++)
                    {
                        Dictionary<string, long[]> tables = ReadSfntTables(stream, reader, faceOffsets[i]);

                        if (
                            tables.TryGetValue("name", out long[] nameTable)
                            && TryReadSfntFaceNames(
                                stream,
                                reader,
                                nameTable[0],
                                out string family,
                                out string face,
                                out List<KeyValuePair<int, string>> named
                            )
                        )
                        {
                            faces.Add(new FaceInfo(i, family, face, named));
                        }
                    }
                }
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                return faces;
            }

            return faces;
        }

        /// <summary>
        /// Reads the face offsets of an SFNT file (single face at 0) or a TrueType Collection (<c>ttcf</c>, every face
        /// within the stream up to 256). Shared by <see cref="CadTrueTypeFonts"/> and <see cref="CadFontMetrics"/>.
        /// </summary>
        internal static long[] ReadSfntFaceOffsets(Stream stream, BinaryReader reader)
        {
            if (stream.Length < 12)
            {
                return Array.Empty<long>();
            }

            stream.Position = 0;

            if (ReadSfntTag(reader) != "ttcf")
            {
                return new[] { 0L };
            }

            stream.Position = 8;
            long count = ReadBig32(reader);

            if (count <= 0 || count > 256 || 12 + (4 * count) > stream.Length)
            {
                return Array.Empty<long>();
            }

            var offsets = new List<long>((int)count);

            for (int i = 0; i < count; i++)
            {
                long offset = ReadBig32(reader);

                if (offset >= 0 && offset + 12 <= stream.Length)
                {
                    offsets.Add(offset);
                }
            }

            return offsets.ToArray();
        }

        /// <summary>
        /// Reads the table directory of a single SFNT face at <paramref name="faceOffset"/> as a map from 4-byte ASCII tag
        /// to <c>[offset, length]</c>. Shared by <see cref="CadTrueTypeFonts"/> and <see cref="CadFontMetrics"/>.
        /// </summary>
        internal static Dictionary<string, long[]> ReadSfntTables(Stream stream, BinaryReader reader, long faceOffset)
        {
            var offsets = new Dictionary<string, long[]>(StringComparer.Ordinal);

            if (faceOffset < 0 || faceOffset + 12 > stream.Length)
            {
                return offsets;
            }

            stream.Position = faceOffset + 4;
            int tables = ReadBig16(reader);

            if (tables <= 0 || faceOffset + 12 + (16L * tables) > stream.Length)
            {
                return offsets;
            }

            for (int i = 0; i < tables; i++)
            {
                stream.Position = faceOffset + 12 + (16L * i);
                string tag = ReadSfntTag(reader);
                ReadBig32(reader);
                offsets[tag] = new[] { ReadBig32(reader), ReadBig32(reader) };
            }

            return offsets;
        }

        /// <summary>
        /// Reads the Windows platform (3) family (name 1), face (name 2) and all family names (name 1 and 16) from an SFNT
        /// <c>name</c> table, preferring US English (0x0409) for <paramref name="family"/> and <paramref name="face"/>.
        /// </summary>
        internal static bool TryReadSfntFaceNames(
            Stream stream,
            BinaryReader reader,
            long table,
            out string family,
            out string face,
            out List<KeyValuePair<int, string>> named
        )
        {
            family = null;
            face = null;
            named = new List<KeyValuePair<int, string>>();

            if (table < 0 || table + 6 > stream.Length)
            {
                return false;
            }

            stream.Position = table + 2;
            int count = ReadBig16(reader);
            long strings = table + ReadBig16(reader);
            var names = new Dictionary<int, string>();

            for (int i = 0; i < count; i++)
            {
                long record = table + 6 + (12L * i);

                if (record + 12 > stream.Length)
                {
                    break;
                }

                stream.Position = record;
                int platform = ReadBig16(reader);
                int encoding = ReadBig16(reader);
                int language = ReadBig16(reader);
                int id = ReadBig16(reader);
                int length = ReadBig16(reader);
                int offset = ReadBig16(reader);

                if (
                    platform != 3
                    || (encoding != 0 && encoding != 1 && encoding != 10)
                    || (id != 1 && id != 2 && id != 16)
                )
                {
                    continue;
                }

                bool keep = id != 16 && (!names.ContainsKey(id) || language == 0x409);

                if (!keep && id == 2)
                {
                    continue;
                }

                long start = strings + offset;

                if (length <= 0 || start < 0 || start + length > stream.Length)
                {
                    continue;
                }

                stream.Position = start;
                string text = Encoding.BigEndianUnicode.GetString(reader.ReadBytes(length)).Trim();

                if (text.Length == 0)
                {
                    continue;
                }

                if (keep)
                {
                    names[id] = text;
                }

                if (id != 2)
                {
                    named.Add(new KeyValuePair<int, string>(language, text));
                }
            }

            names.TryGetValue(1, out family);
            names.TryGetValue(2, out face);
            return !string.IsNullOrWhiteSpace(family);
        }

        internal static string ReadSfntTag(BinaryReader reader) => Encoding.ASCII.GetString(reader.ReadBytes(4));

        internal static int ReadBig16(BinaryReader reader)
        {
            byte[] b = reader.ReadBytes(2);
            return b.Length < 2 ? 0 : (b[0] << 8) | b[1];
        }

        internal static long ReadBig32(BinaryReader reader)
        {
            byte[] b = reader.ReadBytes(4);
            return b.Length < 4 ? 0 : ((long)b[0] << 24) | ((long)b[1] << 16) | ((long)b[2] << 8) | b[3];
        }
    }
}
