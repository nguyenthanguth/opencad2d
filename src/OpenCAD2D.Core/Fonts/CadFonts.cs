using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The fonts a document's text is drawn in, found as AutoCAD finds them: a text style's SHX font (romans.shx, txt read as
    /// txt.shx) and big font in <see cref="Folders"/> in their order and then in the Fonts folder beside OpenCAD2D.Core.dll (<see cref="CadSupportFolders"/>), read once and
    /// kept; a TrueType typeface as the canvas has it, else a font file of that family in those folders, a file also in the Fonts folder of Windows; a font named in
    /// <see cref="Substitutions"/> looked for as the font it is given for, as AutoCAD's font mapping file does; and one not
    /// found replaced by <see cref="Replacement"/>, as AutoCAD's FONTALT replaces it (a TrueType font not found, by the
    /// canvas's drawing font, as AutoCAD maps it through Windows), said once a font through
    /// <see cref="CadDocument.FontMissing"/>. The one font carried is the presenter's own single-stroke font,
    /// <see cref="BuiltIn"/>; no folder of AutoCAD's is looked in unless the user lists it.
    /// </summary>
    /// <remarks>
    /// Fonts of no folders and no replacement are off: every style is drawn as before fonts were read, its TrueType typeface
    /// or file by the canvas and an SHX font in the canvas's own font, and nothing is said. A file found that is no SHX font,
    /// or cannot be read, is said once at Debug and taken as not found; nothing throws. The fonts read are kept for every
    /// document by their path, the size and time of their file, at most 48 at once, the one used longest ago let go first.
    /// </remarks>
    public sealed class CadFonts
    {
        /// <summary>
        /// The name the presenter's own font goes by, as a replacement or a style's font: opencad2d, with or without .shx. No
        /// file has it on disk; a file of that name in a folder looked in is passed over for it.
        /// </summary>
        public const string BuiltInName = "opencad2d";

        /// <summary>The title of the presenter's own font, as the line saying a font not found names it: OpenCAD2D ISO.</summary>
        public const string BuiltInTitle = "OpenCAD2D ISO";

        private const int MostFonts = 48;

        // The code page of each big font AutoCAD knows by its name, as the library's measuring reads them: 中 is D6D0 in
        // gbcbig.shx (GBK), A4A4 in chineset.shx (Big5) and 9286 in extfont.shx (Shift-JIS).
        private static readonly Dictionary<string, int> BigPages = new Dictionary<string, int>(
            StringComparer.OrdinalIgnoreCase
        )
        {
            { "bigfont", 932 },
            { "extfont", 932 },
            { "extfont2", 932 },
            { "@extfont2", 932 },
            { "gbcbig", 936 },
            { "whgdtxt", 949 },
            { "whgtxt", 949 },
            { "whtgtxt", 949 },
            { "whtmtxt", 949 },
            { "chineset", 950 },
        };

        private static readonly Dictionary<string, Kept> Loaded = new Dictionary<string, Kept>(
            StringComparer.OrdinalIgnoreCase
        );
        private static readonly HashSet<string> Unread = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Lazy<ShxFont> Own = new Lazy<ShxFont>(() =>
        {
            ShxFont font = ShxFont.Read(OpenCad2dIso.Unifont());
            font.ComposesMarks = true;
            return font;
        });
        private static long _clock;

        private readonly Func<string, bool> _familyExists;
        private readonly Dictionary<string, string> _families = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase
        );
        private CadSupportFolders _roots = CadSupportFolders.Default;
        private readonly Dictionary<string, string> _paths = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase
        );
        private readonly HashSet<string> _reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Makes the fonts of a document.</summary>
        /// <param name="folders">The folders fonts are looked for in, in order, before the Fonts folder beside the dll; null or empty for none.</param>
        /// <param name="replacement">The font a font not found is drawn in, as FONTALT: <see cref="BuiltInName"/>, an SHX file (simplex.shx), a TrueType file or a typeface, and after a comma the big font a big font not found is drawn in (simplex.shx,gbcbig.shx); null or empty for the canvas's own.</param>
        /// <param name="substitutions">Fonts drawn in others, each name to the name it is drawn in (romans.shx to isocp.shx); null for none.</param>
        /// <param name="familyExists">Whether the canvas has a TrueType typeface of a name; null to take every typeface as there.</param>
        public CadFonts(
            IEnumerable<string> folders,
            string replacement,
            IEnumerable<KeyValuePair<string, string>> substitutions,
            Func<string, bool> familyExists = null
        )
        {
            Folders = (folders ?? Enumerable.Empty<string>())
                .Where(f => !string.IsNullOrWhiteSpace(f))
                .Select(f => f.Trim())
                .ToList();
            Replacement = (replacement ?? string.Empty).Trim();
            var table = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (
                KeyValuePair<string, string> pair in substitutions ?? Enumerable.Empty<KeyValuePair<string, string>>()
            )
            {
                if (!string.IsNullOrWhiteSpace(pair.Key) && !string.IsNullOrWhiteSpace(pair.Value))
                {
                    table[pair.Key.Trim()] = pair.Value.Trim();
                }
            }

            Substitutions = table;
            _familyExists = familyExists;
        }

        /// <summary>
        /// Gets the folders a drawing's fonts start with: none. SHX fonts are read from the folders
        /// the user adds in Global settings' Folder preference, then from the Fonts folder beside OpenCAD2D.Core.dll and its subfolders; a TrueType file is looked for in the Fonts folder of Windows as
        /// well, last. The folder of the drawing is looked in before them all, as AutoCAD 2021 looks there first; AutoCAD's Fonts folders are not.
        /// </summary>
        public static IReadOnlyList<string> DefaultFolders { get; } = Array.Empty<string>();

        /// <summary>
        /// Gets the presenter's own single-stroke font, OpenCAD2D ISO (<see cref="BuiltInName"/>), drawn as an SHX font is:
        /// upright lettering in the proportions of ISO 3098 type B (TCVN 7284), ASCII 32 to 126 with the degree, plus-minus,
        /// square, diameter and dash signs and the Vietnamese letters, 242 letters. Its capitals reach <see cref="ShxFont.Above"/>
        /// 100 units above the baseline and its descenders 30 below: "ABC123" 10 high is 10 high and its advances add to 42.5
        /// (A 8, B 7, C 6.5, each digit 7); the compiled file is 8 685 bytes. AutoCAD 2021's textbox of TEXT "ABC123" in it,
        /// from the point the text starts at, is (1.0000, -0.6299) to (42.2488, 10.7063) at 10 high and (10.0000, -6.2992) to
        /// (422.4882, 107.0630) at 100 high: the arcs of the C, 2 and 3 reach past the baseline and the capitals' top.
        /// </summary>
        public static ShxFont BuiltIn => Own.Value;

        /// <summary>Gets the folders the user set, which fonts are looked for in, in order, before the Fonts folder beside the dll.</summary>
        public IReadOnlyList<string> Folders { get; }

        /// <summary>Gets the folders a font file is looked for in, in order: those the user set, then the Fonts folder beside the dll and its subfolders, where there is one.</summary>
        internal IReadOnlyList<string> FontFolders =>
            Folders.Concat(_roots.SearchFoldersOf(CadSupportKind.Fonts)).ToList();

        /// <summary>Gets the font a font not found is drawn in, and after a comma the big font a big font not found is drawn in; empty for the canvas's own.</summary>
        public string Replacement { get; }

        /// <summary>Gets the fonts drawn in others, each name to the name it is drawn in, in the order of their names.</summary>
        public IReadOnlyDictionary<string, string> Substitutions { get; }

        /// <summary>Gets whether fonts are off: no folders and no replacement.</summary>
        public bool IsOff => Folders.Count == 0 && Replacement.Length == 0;

        /// <summary>Gets whether these fonts are set as another's: the same folders, replacement and substitutions.</summary>
        /// <param name="other">The other fonts.</param>
        /// <returns>True where they are.</returns>
        public bool IsSetAs(CadFonts other) =>
            other != null
            && Folders.SequenceEqual(other.Folders, StringComparer.OrdinalIgnoreCase)
            && string.Equals(Replacement, other.Replacement, StringComparison.OrdinalIgnoreCase)
            && Substitutions.Count == other.Substitutions.Count
            && Substitutions.All(p =>
                other.Substitutions.TryGetValue(p.Key, out string v)
                && string.Equals(v, p.Value, StringComparison.OrdinalIgnoreCase)
            )
            && string.Equals(_roots.ProgramFolder, other._roots.ProgramFolder, StringComparison.OrdinalIgnoreCase)
            && Equals(_familyExists, other._familyExists);

        /// <summary>
        /// Gets these fonts with one more font drawn in another, as a font missing is given its own replacement: the same
        /// folders and replacement, the name added to <see cref="Substitutions"/> or its font changed.
        /// </summary>
        /// <param name="name">The font a style names: romans.shx.</param>
        /// <param name="drawnIn">The font it is drawn in: isocp.shx.</param>
        /// <returns>The fonts.</returns>
        /// <exception cref="ArgumentException">Thrown when either name is null or blank.</exception>
        public CadFonts WithSubstitution(string name, string drawnIn)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("A font's name is needed.", nameof(name));
            }

            if (string.IsNullOrWhiteSpace(drawnIn))
            {
                throw new ArgumentException("The font it is drawn in is needed.", nameof(drawnIn));
            }

            var table = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, string> pair in Substitutions)
            {
                table[pair.Key] = pair.Value;
            }

            table[name.Trim()] = drawnIn.Trim();
            return new CadFonts(Folders, Replacement, table, _familyExists) { _roots = _roots };
        }

        /// <summary>These fonts looking in other default folders than those beside OpenCAD2D.Core.dll, as a test puts them.</summary>
        internal CadFonts WithRoots(CadSupportFolders roots) =>
            new CadFonts(Folders, Replacement, Substitutions, _familyExists)
            {
                _roots = roots ?? throw new ArgumentNullException(nameof(roots)),
            };

        /// <summary>
        /// Reads a font mapping file as AutoCAD's FONTMAP reads acad.fmp: a line <c>oldfont;newfont</c> for each font drawn in
        /// another (romans.shx;isocp.shx), blank lines and lines of no semicolon or a blank half passed over, in the order of
        /// the file. A file that is not there or cannot be read gives none, said once at Debug; nothing throws.
        /// </summary>
        /// <param name="path">The path of the file.</param>
        /// <returns>The pairs, each name to the name it is drawn in.</returns>
        public static IReadOnlyList<KeyValuePair<string, string>> ReadFontMap(string path)
        {
            var pairs = new List<KeyValuePair<string, string>>();

            if (string.IsNullOrWhiteSpace(path))
            {
                return pairs;
            }

            string[] lines;

            try
            {
                lines = File.ReadAllLines(path.Trim());
            }
            catch (Exception e)
                when (e is IOException
                    || e is UnauthorizedAccessException
                    || e is ArgumentException
                    || e is NotSupportedException
                    || e is System.Security.SecurityException
                )
            {
                lock (Loaded)
                {
                    if (Unread.Add("fmp|" + path.Trim()))
                    {
                        GeometryHelperLog.Debug(
                            "CadFonts: the font mapping file "
                                + path
                                + " could not be read ("
                                + e.Message
                                + "); no font is mapped by it."
                        );
                    }
                }

                return pairs;
            }

            foreach (string line in lines)
            {
                int semicolon = line.IndexOf(';');

                if (
                    semicolon > 0
                    && line.Substring(0, semicolon).Trim().Length > 0
                    && line.Substring(semicolon + 1).Trim().Length > 0
                )
                {
                    pairs.Add(
                        new KeyValuePair<string, string>(
                            line.Substring(0, semicolon).Trim(),
                            line.Substring(semicolon + 1).Trim()
                        )
                    );
                }
            }

            return pairs;
        }

        /// <summary>
        /// The folders a drawing's font files are looked for in, in order: its own, where it has one, then
        /// <see cref="FontFolders"/>.
        /// </summary>
        internal IEnumerable<string> FoldersFor(string drawingFolder) =>
            string.IsNullOrWhiteSpace(drawingFolder) ? FontFolders : new[] { drawingFolder }.Concat(FontFolders);

        /// <summary>
        /// Finds a font's file: the path as written where it is a full path that is there, else its file name in the drawing's
        /// folder, then in <see cref="Folders"/> and then the Fonts folder beside the dll, <c>.shx</c> added to a name of no extension (txt is txt.shx); a TrueType
        /// file (.ttf, .ttc, .otf) last in the Fonts folder of Windows, as the system's fonts.
        /// </summary>
        /// <param name="name">The font's name or file.</param>
        /// <param name="drawingFolder">The drawing's folder, looked in first; null for a drawing not saved yet.</param>
        /// <returns>The full path, or null where no folder has it.</returns>
        public string Locate(string name, string drawingFolder)
        {
            string key = (drawingFolder ?? string.Empty) + "|" + (name ?? string.Empty).Trim();

            lock (_paths)
            {
                if (!_paths.TryGetValue(key, out string path))
                {
                    bool silent = false;
                    path = Search((name ?? string.Empty).Trim(), drawingFolder, ref silent);

                    // What was not found while a server said nothing is asked for again.
                    if (path != null || !silent)
                    {
                        _paths.Add(key, path);
                    }
                }

                return path;
            }
        }

        /// <summary>
        /// Reads the SHX font of a file, once for every document while its file is unchanged; null, said once at Debug, where
        /// it cannot be read or is no SHX font.
        /// </summary>
        /// <param name="path">The full path of the file.</param>
        /// <returns>The font, or null.</returns>
        public static ShxFont Load(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }

            string key;

            try
            {
                var file = new FileInfo(path);
                key = file.FullName + "|" + file.Length + "|" + file.LastWriteTimeUtc.Ticks;
            }
            catch (Exception e)
                when (e is IOException
                    || e is UnauthorizedAccessException
                    || e is ArgumentException
                    || e is NotSupportedException
                    || e is System.Security.SecurityException
                )
            {
                return null;
            }

            lock (Loaded)
            {
                if (Loaded.TryGetValue(key, out Kept kept))
                {
                    kept.Used = ++_clock;
                    return kept.Font;
                }
            }

            ShxFont font = null;
            string why = CadTexts.Get("cmd.fonts.is-no-shx-font-of-shapes");

            try
            {
                font = ShxFont.Read(File.ReadAllBytes(path));
            }
            catch (Exception e)
                when (e is IOException
                    || e is UnauthorizedAccessException
                    || e is NotSupportedException
                    || e is System.Security.SecurityException
                    || e is OutOfMemoryException
                )
            {
                why = CadTexts.Format("cmd.fonts.could-not-be-read", e.Message);
            }

            lock (Loaded)
            {
                if (font == null)
                {
                    if (Unread.Add(key))
                    {
                        GeometryHelperLog.Debug(
                            "CadFonts: the font " + path + " " + why + "; it is taken as not found."
                        );
                    }

                    return null;
                }

                if (Loaded.Count >= MostFonts)
                {
                    Loaded.Remove(Loaded.Aggregate((a, b) => a.Value.Used <= b.Value.Used ? a : b).Key);
                }

                Loaded[key] = new Kept(font, ++_clock);
            }

            return font;
        }

        /// <summary>
        /// The face a text style is drawn in, and the line to say where its font is not found and is replaced, given once a
        /// font; with fonts off, the style's typeface or file as the canvas takes it.
        /// </summary>
        internal CadFontFace Resolve(
            string fileName,
            string bigFontFileName,
            string typeface,
            string drawingFolder,
            out string report,
            bool bold = false,
            bool italic = false,
            string drawingCodePage = null
        )
        {
            CadFontFace face = Face(
                fileName,
                bigFontFileName,
                typeface,
                drawingFolder,
                out CadMissingFont missing,
                out CadMissingFont missingBig,
                bold,
                italic,
                drawingCodePage
            );
            report = null;

            lock (_reported)
            {
                foreach (CadMissingFont font in new[] { missing, missingBig })
                {
                    if (font != null && _reported.Add(font.Key))
                    {
                        report = report == null ? font.Line : report + " " + font.Line;
                    }
                }
            }

            if (report != null)
            {
                GeometryHelperLog.Debug("CadFonts: " + report);
            }

            return face;
        }

        /// <summary>
        /// The SHX fonts and big fonts the text styles of a drawing name that are not found, as AutoCAD lists its missing SHX
        /// files on opening a drawing, each with what it is drawn in, in the order of their names; a style of shapes and one of
        /// a TrueType font left out. With <paramref name="mark"/> each is taken as said, so that drawing it says it no more.
        /// </summary>
        internal IReadOnlyList<CadMissingFont> Missing(DxfDatabase database, string drawingFolder, bool mark)
        {
            var found = new List<CadMissingFont>();

            if (database == null || IsOff)
            {
                return found;
            }

            foreach (DxfTextStyleTableRecord style in database.TextStyleTable)
            {
                if (style.IsShapeFile)
                {
                    continue;
                }

                Face(
                    style.FileName,
                    style.BigFontFileName,
                    style.Font.TypeFace,
                    drawingFolder,
                    out CadMissingFont missing,
                    out CadMissingFont missingBig,
                    style.Font.Bold,
                    style.Font.Italic
                );

                foreach (CadMissingFont font in new[] { missing, missingBig })
                {
                    if (
                        font != null
                        && font.IsShx
                        && !found.Any(f => string.Equals(f.Key, font.Key, StringComparison.Ordinal))
                    )
                    {
                        found.Add(font);
                    }
                }
            }

            found = found
                .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(f => f.IsBigFont)
                .ThenBy(f => f.Name, StringComparer.Ordinal)
                .ToList();

            if (mark)
            {
                lock (_reported)
                {
                    foreach (CadMissingFont font in found)
                    {
                        _reported.Add(font.Key);
                    }
                }
            }

            return found;
        }

        /// <summary>
        /// The TrueType families and files the drawing names that are not found: those of its text styles, and those an MTEXT's
        /// font codes (<c>\fGulim|b0|i0|c129|p50;</c>) switch its words to, each looked for as <see cref="Resolve"/> looks for
        /// it. A name is listed once whatever its case, spelled as the first of its spellings in ordinal order, and the list
        /// is in the order of the names. The words of the MTEXTs of model space, the layouts and the blocks are read; those
        /// of dimensions, leaders and attributes are not.
        /// </summary>
        internal IReadOnlyList<string> MissingTrueType(DxfDatabase database, string drawingFolder)
        {
            if (database == null || IsOff)
            {
                return Array.Empty<string>();
            }

            var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            void Add(CadMissingFont missing)
            {
                if (
                    missing != null
                    && !missing.IsShx
                    && (
                        !found.TryGetValue(missing.Name, out string kept)
                        || string.CompareOrdinal(missing.Name, kept) < 0
                    )
                )
                {
                    found[missing.Name] = missing.Name;
                }
            }

            foreach (DxfTextStyleTableRecord style in database.TextStyleTable)
            {
                if (!style.IsShapeFile)
                {
                    Face(
                        style.FileName,
                        style.BigFontFileName,
                        style.Font.TypeFace,
                        drawingFolder,
                        out CadMissingFont missing,
                        out _,
                        style.Font.Bold,
                        style.Font.Italic
                    );
                    Add(missing);
                }
            }

            // Each font an MTEXT's codes name is asked once, as the display asks it: \f for a typeface, \F for a file.
            var asked = new HashSet<string>(StringComparer.Ordinal);

            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                foreach (DxfEntity entity in block)
                {
                    string contents = (entity as DxfMText)?.Contents;

                    if (
                        string.IsNullOrEmpty(contents)
                        || (
                            contents.IndexOf("\\f", StringComparison.Ordinal) < 0
                            && contents.IndexOf("\\F", StringComparison.Ordinal) < 0
                        )
                    )
                    {
                        continue;
                    }

                    foreach (CadMTextParagraph paragraph in CadMTextContent.Parse(contents, 1.0).Paragraphs)
                    {
                        foreach (CadMTextRun run in paragraph.Runs)
                        {
                            string font = run.Look.Font;
                            bool shx = run.Look.IsShx;

                            if (font != null && asked.Add((shx ? "F" : "f") + font))
                            {
                                Face(
                                    shx ? font : null,
                                    null,
                                    shx ? null : font,
                                    drawingFolder,
                                    out CadMissingFont missing,
                                    out _
                                );
                                Add(missing);
                            }
                        }
                    }
                }
            }

            return found
                .Values.OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ThenBy(n => n, StringComparer.Ordinal)
                .ToList();
        }

        /// <summary>The code page a drawing's header names (<c>$DWGCODEPAGE</c>, as <c>ANSI_949</c>), which a big font of no known name is read in; null where there is no drawing or it names none.</summary>
        /// <param name="database">The drawing; null for none.</param>
        internal static string DrawingCodePage(DxfDatabase database)
        {
            IReadOnlyList<DxfTypedValue> page = database?.GetHeader("$DWGCODEPAGE");
            return page != null && page.Count > 0 ? page[0].Value as string : null;
        }

        /// <summary>The face a text style is drawn in, found as <see cref="Resolve"/> finds it, a font not found left unsaid.</summary>
        internal CadFontFace FaceOf(
            string fileName,
            string bigFontFileName,
            string typeface,
            string drawingFolder,
            bool bold = false,
            bool italic = false,
            string drawingCodePage = null
        ) => Face(fileName, bigFontFileName, typeface, drawingFolder, out _, out _, bold, italic, drawingCodePage);

        /// <summary>
        /// The face a text style is drawn in, and its font and big font where they are not found: a font not found drawn in
        /// the first half of <see cref="Replacement"/> (a TrueType family or file not found is not drawn in an SHX replacement,
        /// but by the canvas in its drawing font, whose font linking draws the letters the font lacks), a big font not found in
        /// its half after the comma, else its letters as question marks. With fonts off, the style's typeface or file as the canvas takes it.
        /// </summary>
        private CadFontFace Face(
            string fileName,
            string bigFontFileName,
            string typeface,
            string drawingFolder,
            out CadMissingFont missing,
            out CadMissingFont missingBig,
            bool bold = false,
            bool italic = false,
            string drawingCodePage = null
        )
        {
            missing = null;
            missingBig = null;
            bool isFamily = !string.IsNullOrEmpty(typeface);
            bool styleBold = isFamily && bold;
            bool styleItalic = isFamily && italic;
            string raw = isFamily ? typeface : fileName;
            string named = (raw ?? string.Empty).Trim();

            if (IsOff || named.Length == 0)
            {
                return new CadFontFace(
                    string.IsNullOrEmpty(raw) ? null : raw,
                    null,
                    null,
                    null,
                    styleBold,
                    styleItalic
                );
            }

            string wanted = Substitute(named, !isFamily);
            bool substituted = !string.Equals(wanted, named, StringComparison.OrdinalIgnoreCase);
            CadFontFace face = Find(
                wanted,
                drawingFolder,
                isFamily || substituted,
                !substituted && !isFamily,
                styleBold,
                styleItalic,
                !isFamily || substituted,
                installedOnly: !isFamily && !substituted && Replacement.Length > 0
            );

            // A style's font of no extension with no SHX file of the name is the typeface of the name.
            if (face == null && !isFamily && !substituted && IsFamilyName(named))
            {
                face = new CadFontFace(named, null, null, null, styleBold, styleItalic);
            }

            // So is a typeface Windows has not where a font file in the folders gives it: AutoCAD 2021 draws "Qonsolas" from
            // the .ttf that holds that family, and the library measures the words in it.
            if (
                face == null
                && !isFamily
                && !substituted
                && ExtensionOf(named).Length == 0
                && !CadCommands.IsKnownAutoCadShx(named)
                && FamilyFile(named, drawingFolder, styleBold, styleItalic) is string file
            )
            {
                face = new CadFontFace(file, null, null, null, styleBold, styleItalic);
            }

            if (face == null)
            {
                string alternate = Half(0);
                CadFontFace replaced =
                    alternate.Length == 0
                        ? null
                        : Find(alternate, drawingFolder, true, false, styleBold, styleItalic, true);
                string extension = ExtensionOf(named);

                // A TrueType font not found is drawn in a TrueType font, the drawing font, as AutoCAD draws it through the font
                // mapping of Windows: an SHX replacement has no Korean, Chinese or Japanese letters, and draws a 돋움체 text as
                // question marks. The replacement is for a font that is an SHX font.
                if (replaced != null && replaced.Shx != null && (isFamily || IsTrueTypeFile(extension)))
                {
                    replaced = null;
                }

                string drawnIn =
                    replaced == null ? string.Empty
                    : IsBuiltIn(alternate) ? BuiltInTitle
                    : alternate;
                string what = substituted ? CadTexts.Format("cmd.fonts.substituted-as", named, wanted) : named;
                string line =
                    drawnIn.Length == 0
                        ? CadTexts.Format("cmd.fonts.font-not-found-using-the-drawing-font", what)
                        : CadTexts.Format("cmd.fonts.font-not-found-using", what, drawnIn);
                missing = new CadMissingFont(named, false, drawnIn, line, !isFamily && !IsTrueTypeFile(extension));
                face = replaced ?? new CadFontFace(named, null, null, null, styleBold, styleItalic);
            }

            if (face.Shx == null || string.IsNullOrWhiteSpace(bigFontFileName))
            {
                return face;
            }

            string big = bigFontFileName.Trim();
            string used = Substitute(big, true);
            ShxFont bigFont = LoadBig(used, drawingFolder);

            if (bigFont == null)
            {
                used = Half(1);
                bigFont = used.Length == 0 ? null : LoadBig(used, drawingFolder);
                string line =
                    bigFont == null
                        ? CadTexts.Format("cmd.fonts.big-font-not-found-question-marks", big)
                        : CadTexts.Format("cmd.fonts.big-font-not-found-using", big, used);
                missingBig = new CadMissingFont(big, true, bigFont == null ? string.Empty : used, line, true);

                if (bigFont == null)
                {
                    return face;
                }
            }

            return new CadFontFace(face.Name, face.Shx, bigFont, PageOf(used, drawingCodePage));
        }

        /// <summary>The big font of a name, found as a font is; null where none is found or the file is no big font.</summary>
        private ShxFont LoadBig(string name, string drawingFolder)
        {
            ShxFont font = Load(Locate(name, drawingFolder));
            return font != null && font.Kind == ShxFontKind.BigFont ? font : null;
        }

        /// <summary>A half of <see cref="Replacement"/>: 0 the font before the comma, 1 the big font after it; empty where it has none.</summary>
        private string Half(int which)
        {
            int comma = Replacement.IndexOf(',');
            return comma < 0
                ? (which == 0 ? Replacement : string.Empty)
                : (which == 0 ? Replacement.Substring(0, comma) : Replacement.Substring(comma + 1)).Trim();
        }

        /// <summary>
        /// Gets whether a font's name is that of the presenter's own font, as a text style, FONTALT or a font typed names it:
        /// opencad2d or opencad2d.shx, letters of either case the same, the spaces around it left out; no file on disk is
        /// looked for.
        /// </summary>
        /// <param name="name">The font's name or file; null for none.</param>
        /// <returns>True for <see cref="BuiltInName"/>, with or without .shx.</returns>
        public static bool IsBuiltIn(string name)
        {
            string trimmed = (name ?? string.Empty).Trim();
            return string.Equals(trimmed, BuiltInName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmed, BuiltInName + ".shx", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Gets whether a font's name is one of AutoCAD's known big fonts (with or without .shx), reusing <see cref="BigPages"/>.</summary>
        internal static bool IsKnownBigFont(string name)
        {
            string trimmed = (name ?? string.Empty).Trim();

            if (trimmed.Length == 0 || trimmed.IndexOfAny(new[] { '\\', '/', ':' }) >= 0)
            {
                return false;
            }

            string bare = trimmed.EndsWith(".shx", StringComparison.OrdinalIgnoreCase)
                ? trimmed.Substring(0, trimmed.Length - 4)
                : trimmed;
            return BigPages.ContainsKey(bare);
        }

        /// <summary>A name as <see cref="Substitutions"/> gives it, by its whole name, its name without the extension, or for an SHX name with .shx; the name itself where none is given.</summary>
        private string Substitute(string name, bool tryShx)
        {
            if (Substitutions.TryGetValue(name, out string to))
            {
                return to;
            }

            string bare = BareNameOf(name);

            if (bare.Length > 0 && Substitutions.TryGetValue(bare, out to))
            {
                return to;
            }

            string extension = ExtensionOf(name);
            return
                tryShx
                && extension != ".shx"
                && !IsTrueTypeFile(extension)
                && Substitutions.TryGetValue(name + ".shx", out to)
                ? to
                : name;
        }

        /// <summary>
        /// The face of a name found: an SHX file, a TrueType file, or with <paramref name="family"/> a typeface the canvas has;
        /// a name of no extension an SHX file first, then a typeface, but a style's own file name, which AutoCAD reads as SHX
        /// alone; <see cref="BuiltInName"/> the presenter's own font. Null where none is found.
        /// </summary>
        private CadFontFace Find(
            string name,
            string drawingFolder,
            bool family,
            bool shxOnly,
            bool bold,
            bool italic,
            bool shxFirst = true,
            bool installedOnly = false
        )
        {
            if (IsBuiltIn(name))
            {
                return new CadFontFace(BuiltInName, BuiltIn, null, null);
            }

            string extension = ExtensionOf(name);

            if (IsTrueTypeFile(extension))
            {
                string path = Locate(name, drawingFolder);
                string bare = BareNameOf(name);

                // AutoCAD 2021 draws a TrueType file Windows has not installed in its replacement, though it lies beside the
                // drawing, and the library measures it so: it is not drawn from the file, only in an installed family of its name.
                if (installedOnly && path != null && !IsInstalled(path))
                {
                    return _familyExists?.Invoke(bare) == true
                        ? new CadFontFace(name, null, null, null, bold, italic)
                        : null;
                }

                return path != null ? new CadFontFace(path, null, null, null, bold, italic)
                    : HasFamily(bare) ? new CadFontFace(name, null, null, null, bold, italic)
                    : null;
            }

            if (!shxFirst && family && extension != ".shx" && _familyExists != null && _familyExists(name))
            {
                return new CadFontFace(name, null, null, null, bold, italic);
            }

            ShxFont font = Load(Locate(name, drawingFolder));

            if (font != null && font.Kind != ShxFontKind.BigFont)
            {
                return new CadFontFace(extension == ".shx" ? name : name + ".shx", font, null, null);
            }

            if (!shxOnly && family && extension != ".shx" && _familyExists != null && _familyExists(name))
            {
                return new CadFontFace(name, null, null, null, bold, italic);
            }

            // A typeface Windows has not, but a font file in the folders does: drawn from that file.
            if (!shxOnly && family && extension != ".shx" && _familyExists != null)
            {
                string file = FamilyFile(name, drawingFolder, bold, italic);

                if (file != null)
                {
                    return new CadFontFace(file, null, null, null, bold, italic);
                }
            }

            return !shxOnly && family && extension != ".shx" && HasFamily(name)
                ? new CadFontFace(name, null, null, null, bold, italic)
                : null;
        }

        // Whether Windows has installed a font file, by its name alone: in its Fonts folder or the user's own. True where there
        // is no such folder, outside Windows.
        internal static bool IsInstalled(string path)
        {
            string machine = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            string user = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string file = Path.GetFileName(path);
            return machine.Length == 0
                || File.Exists(Path.Combine(machine, file))
                || (user.Length > 0 && File.Exists(Path.Combine(user, "Microsoft", "Windows", "Fonts", file)));
        }

        internal static bool IsTrueTypeFile(string extension) =>
            extension == ".ttf" || extension == ".ttc" || extension == ".otf";

        /// <summary>The lower-case extension of a font name without calling Path.GetExtension, which throws on illegal path characters on .NET Framework.</summary>
        private static string ExtensionOf(string name)
        {
            int slash = name.LastIndexOfAny(new[] { '\\', '/', ':' });
            int dot = name.LastIndexOf('.');
            return dot > slash && dot < name.Length - 1 ? name.Substring(dot).ToLowerInvariant() : string.Empty;
        }

        /// <summary>The file name without folder or extension, without throwing on illegal path characters on .NET Framework.</summary>
        private static string BareNameOf(string name)
        {
            int start = name.LastIndexOfAny(new[] { '\\', '/', ':' }) + 1;
            int dot = name.LastIndexOf('.');
            return dot >= start ? name.Substring(start, dot - start) : name.Substring(start);
        }

        /// <summary>The font file whose family is a name, in the drawing's folder, <see cref="Folders"/> and then the Fonts folder beside the dll and its subfolders; null where none is.</summary>
        private string FamilyFile(string family, string drawingFolder, bool bold, bool italic)
        {
            string key = family + (bold ? "|1" : "|0") + (italic ? "1" : "0") + "|" + drawingFolder;

            lock (_families)
            {
                if (!_families.TryGetValue(key, out string path))
                {
                    List<string> folders = FoldersFor(drawingFolder).ToList();
                    int asked = folders.Count;
                    folders.RemoveAll(f => !CadShareProbe.Shared.Answers(f, CadShareProbe.CommandWait));
                    path = CadFontFiles.Find(folders, family, bold, italic);

                    if (path != null || folders.Count == asked)
                    {
                        _families.Add(key, path);
                    }
                }

                return path;
            }
        }

        private bool HasFamily(string name) => _familyExists == null || _familyExists(name);

        /// <summary>
        /// Gets whether a style's font file name is a TrueType family the canvas has, written with no extension, as AutoCAD 2021
        /// draws "Tahoma" or "arial" where it finds no SHX file of the name, whatever FONTALT names; never one of AutoCAD's own
        /// SHX fonts ("txt" is txt.shx, not the TrueType Txt), and false with fonts off.
        /// </summary>
        internal bool IsFamilyName(string name) =>
            !IsOff
            && ExtensionOf(name).Length == 0
            && !CadCommands.IsKnownAutoCadShx(name)
            && _familyExists?.Invoke(name) == true;

        // Whether a font file is there; one on a server that does not answer is not, and the window is not held for it.
        private static bool There(string path, ref bool silent)
        {
            if (!CadShareProbe.Shared.Answers(path, CadShareProbe.CommandWait))
            {
                silent = true;
                return false;
            }

            return File.Exists(path);
        }

        private string Search(string name, string drawingFolder, ref bool silent)
        {
            if (name.Length == 0)
            {
                return null;
            }

            try
            {
                string extension = ExtensionOf(name);
                bool known = extension == ".shx" || IsTrueTypeFile(extension);

                if (Path.IsPathRooted(name))
                {
                    if (There(name, ref silent))
                    {
                        return Path.GetFullPath(name);
                    }

                    if (!known && There(name + ".shx", ref silent))
                    {
                        return Path.GetFullPath(name + ".shx");
                    }
                }

                string file = Path.GetFileName(name);
                file = known ? file : file + ".shx";
                bool trueType = IsTrueTypeFile(extension);
                string system = trueType ? Environment.GetFolderPath(Environment.SpecialFolder.Fonts) : null;

                foreach (string folder in FoldersFor(drawingFolder).Concat(new[] { system }))
                {
                    string path = string.IsNullOrWhiteSpace(folder) ? null : Path.Combine(folder, file);

                    if (path != null && There(path, ref silent))
                    {
                        return Path.GetFullPath(path);
                    }
                }
            }
            catch (Exception e)
                when (e is ArgumentException
                    || e is NotSupportedException
                    || e is IOException
                    || e is UnauthorizedAccessException
                    || e is System.Security.SecurityException
                )
            {
                return null;
            }

            return null;
        }

        // The double-byte pages: Shift-JIS, GBK, Wansung (Korean), Big5 and Johab. A big font's letters are two bytes of one of them.
        private static readonly int[] DoubleBytePages = { 932, 936, 949, 950, 1361 };

        /// <summary>
        /// The code page AutoCAD reads a big font's letters in: by its name with any folder before it taken off, for a name it
        /// knows (gbcbig, whgtxt, ...); else the page of the drawing, <c>$DWGCODEPAGE</c> as <c>ANSI_949</c>, where that is a
        /// double-byte page (a Korean drawing's ghs.shx is read as 949); null for any other, or a page the runtime has not.
        /// </summary>
        private static Encoding PageOf(string name, string drawingCodePage)
        {
            int cut = name.LastIndexOfAny(new[] { '\\', '/', ':' });
            string file = name.Substring(cut + 1);
            string bare = file.EndsWith(".shx", StringComparison.OrdinalIgnoreCase)
                ? file.Substring(0, file.Length - 4)
                : file;

            if (!BigPages.TryGetValue(bare, out int number))
            {
                if (
                    drawingCodePage == null
                    || !drawingCodePage.StartsWith("ANSI_", StringComparison.OrdinalIgnoreCase)
                    || !int.TryParse(
                        drawingCodePage.Substring(5),
                        System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out number
                    )
                    || Array.IndexOf(DoubleBytePages, number) < 0
                )
                {
                    return null;
                }
            }

            try
            {
                return Encoding.GetEncoding(
                    number,
                    new EncoderReplacementFallback(string.Empty),
                    DecoderFallback.ReplacementFallback
                );
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException)
            {
                return null;
            }
        }

        private sealed class Kept
        {
            public Kept(ShxFont font, long used)
            {
                Font = font;
                Used = used;
            }

            public ShxFont Font { get; }

            public long Used { get; set; }
        }
    }

    /// <summary>
    /// An SHX font or big font a text style names that is not found, as AutoCAD's list of missing SHX files gives it: romans.shx
    /// drawn in OpenCAD2D ISO, gbcbig.shx a big font whose letters are drawn as question marks.
    /// </summary>
    public sealed class CadMissingFont
    {
        internal CadMissingFont(string name, bool isBigFont, string drawnIn, string line, bool isShx)
        {
            Name = name;
            IsBigFont = isBigFont;
            DrawnIn = drawnIn;
            Line = line;
            IsShx = isShx;
        }

        /// <summary>Gets the font's name as the style writes it: romans.shx, or txt for txt.shx.</summary>
        public string Name { get; }

        /// <summary>Gets whether it is a style's big font.</summary>
        public bool IsBigFont { get; }

        /// <summary>
        /// Gets the font it is drawn in, as the replacement names it (OpenCAD2D ISO, simplex.shx, gbcbig.shx); empty
        /// where none is found, a font then drawn in the drawing font and a big font's letters as question marks.
        /// </summary>
        public string DrawnIn { get; }

        /// <summary>The line said where it is met as the text is drawn.</summary>
        internal string Line { get; }

        /// <summary>What it is said once by: an SHX font by its name without .shx, so that a style's isocp.shx and an MTEXT's \Fisocp are one; else its line.</summary>
        internal string Key =>
            IsShx
                ? (IsBigFont ? "big|" : "shx|")
                    + (
                        Name.EndsWith(".shx", StringComparison.OrdinalIgnoreCase)
                            ? Name.Substring(0, Name.Length - 4)
                            : Name
                    ).ToUpperInvariant()
                    + "|"
                    + DrawnIn
                : Line;

        /// <summary>Whether the style names it as an SHX file rather than a TrueType file or typeface.</summary>
        internal bool IsShx { get; }

        /// <summary>Gets the font as the list of missing SHX files gives it: "romans.shx drawn in OpenCAD2D ISO".</summary>
        /// <returns>The text.</returns>
        public override string ToString() =>
            Name
            + (IsBigFont ? " (big font)" : string.Empty)
            + (
                DrawnIn.Length > 0 ? " drawn in " + DrawnIn
                : IsBigFont ? " drawn as question marks"
                : " drawn in the drawing font"
            );
    }

    /// <summary>What a text style is drawn in: an SHX font with the big font beside it and its code page, or the name and bold/italic flags the canvas takes.</summary>
    internal sealed class CadFontFace
    {
        public CadFontFace(string name, ShxFont shx, ShxFont big, Encoding page, bool bold = false, bool italic = false)
        {
            Name = name;
            Shx = shx;
            Big = big;
            Page = page;
            Bold = shx == null && bold;
            Italic = shx == null && italic;
        }

        /// <summary>The font's name: the SHX file drawn, a TrueType file's path or a typeface; null for the canvas's own.</summary>
        public string Name { get; }

        public ShxFont Shx { get; }

        public ShxFont Big { get; }

        public Encoding Page { get; }

        public bool Bold { get; }

        public bool Italic { get; }
    }
}
