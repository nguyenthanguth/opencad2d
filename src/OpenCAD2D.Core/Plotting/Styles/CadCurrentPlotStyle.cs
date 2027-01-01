using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The plot style new objects take (CPLOTSTYLE), as AutoCAD 2021 keeps it in a drawing of named plot styles
    /// (<c>$PSTYLEMODE</c> 0): ByLayer, ByBlock, Normal or a style of the plot style table the current layout names. The header
    /// holds it as <c>$CEPSNTYPE</c> (0 ByLayer, 1 ByBlock, 3 a style) and, for a style, <c>$CEPSNID</c>, the handle of its
    /// entry in ACAD_PLOTSTYLENAME, which is what AutoCAD writes for Normal too. A drawing that plots by colour has no current
    /// plot style of its own: it reads ByColor and takes no other.
    /// </summary>
    internal static class CadCurrentPlotStyle
    {
        /// <summary>What was read of each table (a folder and a file name), so that a refresh of the Plot Style box or the palette does not read the file, search the folder or warn of a file that does not read again.</summary>
        private static readonly Dictionary<string, TableStyles> Tables = new Dictionary<string, TableStyles>(
            StringComparer.OrdinalIgnoreCase
        );

        /// <summary>The word a drawing plotted by colour gives for its plot style: the colour of an object is its style.</summary>
        internal const string ByColor = "ByColor";

        /// <summary>The first of the words every named-style drawing offers, <c>$CEPSNTYPE</c> 0.</summary>
        internal const string ByLayer = "ByLayer";

        /// <summary>The second of the words every named-style drawing offers, <c>$CEPSNTYPE</c> 1.</summary>
        internal const string ByBlock = "ByBlock";

        /// <summary>The names a table gave when it was read, with the file and the time it was written then.</summary>
        private sealed class TableStyles
        {
            private readonly string _path;
            private readonly DateTime _stamp;

            internal TableStyles(string path, DateTime stamp, IReadOnlyList<string> styles)
            {
                _path = path;
                _stamp = stamp;
                Styles = styles;
            }

            internal IReadOnlyList<string> Styles { get; }

            /// <summary>Whether what was read still stands: the file written at the same time, or, for a table that was no file (a built-in one, or none found), still no file at <paramref name="path"/>.</summary>
            internal bool IsCurrent(string path) =>
                _path != null
                    ? !CadShareProbe.Shared.Answers(_path, CadShareProbe.CommandWait)
                        || File.GetLastWriteTimeUtc(_path) == _stamp
                    : path == null
                        || !CadShareProbe.Shared.Answers(path, CadShareProbe.CommandWait)
                        || !File.Exists(path);
        }

        /// <summary>What CPLOTSTYLE reads: ByColor in a drawing plotted by colour, else ByLayer, ByBlock or the name of the style the header points to.</summary>
        /// <param name="database">The drawing.</param>
        /// <returns>The text; ByLayer where the header gives none, or a handle the drawing's plot style names do not hold.</returns>
        internal static string Text(DxfDatabase database)
        {
            if (database.PlotStyleMode)
            {
                return ByColor;
            }

            string type = HeaderValue(database, "$CEPSNTYPE");

            if (type == "1")
            {
                return ByBlock;
            }

            if (type == "2")
            {
                return CadPlotStyleSheet.NormalName;
            }

            return type == "3" ? NameOf(database, HeaderValue(database, "$CEPSNID")) ?? ByLayer : ByLayer;
        }

        /// <summary>
        /// The names a document may give CPLOTSTYLE, in the order AutoCAD lists them: ByLayer, ByBlock, Normal, then the styles of
        /// the plot style table the current layout names. Where that table cannot be read here (or is not a named one) the names
        /// the drawing's ACAD_PLOTSTYLENAME already holds stand in for it; where the layout names none, there are no others.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <returns>The names, each once, letters of either case the same.</returns>
        internal static IReadOnlyList<string> Names(CadDocument document) => Names(document, TableName(document));

        /// <summary><see cref="Names(CadDocument)"/> as it would be with the current layout naming <paramref name="table"/>, for the dialog that changes the table and lists its styles before OK.</summary>
        /// <param name="document">The document.</param>
        /// <param name="table">The table's file name; empty for none.</param>
        /// <returns>The names, each once, letters of either case the same.</returns>
        internal static IReadOnlyList<string> Names(CadDocument document, string table)
        {
            var names = new List<string> { ByLayer, ByBlock };
            DxfDBDictionary dictionary = document.Database.PlotStyleNameDictionary;

            if (dictionary == null)
            {
                return names;
            }

            names.Add(CadPlotStyleSheet.NormalName);
            IEnumerable<string> others =
                table.Length == 0
                    ? Enumerable.Empty<string>()
                    : StylesOf(CadPlotStyleFolder.FolderHolding(document, table), table)
                        ?? dictionary.Select(e => e.Key);

            foreach (string name in others)
            {
                if (!names.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    names.Add(name);
                }
            }

            return names;
        }

        /// <summary>The styles of a table a document's folder holds, read once for each file and again when it is written to; null where the table cannot be read or is not a named one.</summary>
        private static IReadOnlyList<string> StylesOf(string folder, string table)
        {
            string path = null;

            try
            {
                path = string.IsNullOrWhiteSpace(folder) ? null : Path.Combine(folder, table);
            }
            catch (Exception exception) when (exception is ArgumentException || exception is NotSupportedException)
            {
                // A name with letters no file has: the folder reads none, and says nothing here.
            }

            string key = (folder ?? string.Empty) + "|" + table;

            lock (Tables)
            {
                if (Tables.TryGetValue(key, out TableStyles held) && held.IsCurrent(path))
                {
                    return held.Styles;
                }

                bool exists =
                    path != null && CadShareProbe.Shared.Answers(path, CadShareProbe.CommandWait) && File.Exists(path);
                DateTime stamp = exists ? File.GetLastWriteTimeUtc(path) : default(DateTime);
                CadPlotStyleSheet sheet = CadPlotStyleFolder.Load(folder, table);
                IReadOnlyList<string> styles =
                    sheet != null && sheet.IsNamed
                        ? sheet.Styles.Select(s => CadCommands.StyleDisplayName(s, s.Name)).ToList()
                        : null;
                Tables[key] = new TableStyles(exists ? path : null, stamp, styles);
                return styles;
            }
        }

        /// <summary>The file name of the plot style table the current layout names; empty where it names none.</summary>
        /// <param name="document">The document.</param>
        /// <returns>The name, as <c>monochrome.stb</c>.</returns>
        internal static string TableName(CadDocument document) =>
            (CadPlotSettings.LayoutOf(document, document.CurrentSpace)?.CurrentStyleSheet ?? string.Empty).Trim();

        /// <summary>Finds a name typed among <see cref="Names(CadDocument)"/>, letters of either case the same.</summary>
        /// <param name="document">The document.</param>
        /// <param name="typed">The name typed.</param>
        /// <param name="name">The name as the list spells it.</param>
        /// <returns>True when the document may give CPLOTSTYLE the name.</returns>
        internal static bool Find(CadDocument document, string typed, out string name)
        {
            string wanted = (typed ?? string.Empty).Trim();
            name = Names(document).FirstOrDefault(n => string.Equals(n, wanted, StringComparison.OrdinalIgnoreCase));
            return name != null;
        }

        /// <summary>The record of a change of CPLOTSTYLE to a name <see cref="Find"/> gave, for the edit that writes it.</summary>
        internal static CadEditRecord Record(DxfDatabase database, string name) =>
            new CadEditRecord(CadEditRecordKind.SettingChanged, null, "$CEPSNTYPE", Text(database), name);

        /// <summary>
        /// Writes CPLOTSTYLE into the header: <c>$CEPSNTYPE</c> 0 or 1, or 3 with <c>$CEPSNID</c>, the handle of the style's entry
        /// in ACAD_PLOTSTYLENAME, which a style of the table that has none yet is given (an empty placeholder, as AutoCAD adds one).
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <param name="name">A name <see cref="Find"/> gave.</param>
        internal static void Write(DxfDatabase database, string name)
        {
            if (string.Equals(name, ByLayer, StringComparison.OrdinalIgnoreCase))
            {
                database.SetHeader("$CEPSNTYPE", new DxfTypedValue(380, "0"));
                return;
            }

            if (string.Equals(name, ByBlock, StringComparison.OrdinalIgnoreCase))
            {
                database.SetHeader("$CEPSNTYPE", new DxfTypedValue(380, "1"));
                return;
            }

            // The type first, as AutoCAD writes them: a header that lacks both gets them in that order.
            string handle = HandleOf(database, name);
            database.SetHeader("$CEPSNTYPE", new DxfTypedValue(380, "3"));
            database.SetHeader("$CEPSNID", new DxfTypedValue(390, handle));
        }

        /// <summary>The handle of the entry of ACAD_PLOTSTYLENAME a style is kept by, the entry made (an empty placeholder, as AutoCAD adds one) where the dictionary has none.</summary>
        /// <param name="database">The drawing.</param>
        /// <param name="name">A name <see cref="Find"/> gave, not ByLayer or ByBlock.</param>
        /// <returns>The handle.</returns>
        internal static string HandleOf(DxfDatabase database, string name)
        {
            CadCommands.EnsurePlotStylePlaceholder(database, database.PlotStyleNameDictionary, name, out string handle);
            return handle;
        }

        /// <summary>
        /// Sets CPLOTSTYLE as the Properties palette and the Plot Style box of the ribbon do, one undo step.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="typed">The name typed or chosen.</param>
        /// <returns>What came of it; refused in a drawing plotted by colour and for a name that is not in <see cref="Names(CadDocument)"/>.</returns>
        internal static CadEditResult Set(CadDocument document, string typed)
        {
            DxfDatabase database = document.Database;

            if (database.PlotStyleMode)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.current-plot-style.plot-style-is-bycolor-in-a"));
            }

            if (!Find(document, typed, out string name))
            {
                return CadEditResult.Refuse(CadTexts.Get("cmd.common.unknown-plot-style"));
            }

            return document.ApplyEdit("Properties", new[] { Record(database, name) }, s => Write(s.Database, name));
        }

        /// <summary>
        /// Gives a new entity the plot style CPLOTSTYLE names, as AutoCAD's <c>SetDatabaseDefaults</c> does: group 380 of 1 for
        /// ByBlock, group 390 with the handle of the style's entry in ACAD_PLOTSTYLENAME for a style; ByLayer, and a drawing
        /// plotted by colour, leave the entity as it is.
        /// </summary>
        /// <param name="entity">The entity, in the drawing or made for it.</param>
        /// <param name="database">The drawing whose CPLOTSTYLE it takes.</param>
        internal static void Give(DxfEntity entity, DxfDatabase database)
        {
            if (database.PlotStyleMode)
            {
                return;
            }

            string type = HeaderValue(database, "$CEPSNTYPE");

            if (type == "1")
            {
                CadPropertyEditor.WritePlotStyle(entity, "1", null);
            }
            else if (type == "2" || type == "3")
            {
                string handle =
                    type == "3"
                        ? HeaderValue(database, "$CEPSNID")
                        : database.PlotStyleNameDictionary?.GetAt(CadPlotStyleSheet.NormalName)?.Handle;

                if (NameOf(database, handle) != null)
                {
                    CadPropertyEditor.WritePlotStyle(entity, null, handle);
                }
            }
        }

        private static string HeaderValue(DxfDatabase database, string name)
        {
            IReadOnlyList<DxfTypedValue> groups = database.GetHeader(name);
            return groups != null && groups.Count > 0 ? groups[0].Value?.Trim() : null;
        }

        /// <summary>The name of the entry of ACAD_PLOTSTYLENAME with a handle; null where there is none, or no handle.</summary>
        private static string NameOf(DxfDatabase database, string handle)
        {
            if (string.IsNullOrEmpty(handle) || database.PlotStyleNameDictionary == null)
            {
                return null;
            }

            return database
                .PlotStyleNameDictionary.Where(e =>
                    string.Equals(e.Value?.Handle, handle, StringComparison.OrdinalIgnoreCase)
                )
                .Select(e => e.Key)
                .FirstOrDefault();
        }
    }
}
