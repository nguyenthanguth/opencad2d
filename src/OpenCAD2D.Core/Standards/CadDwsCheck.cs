using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// A drawing checked against its CAD standards files (.dws), as AutoCAD 2021's CHECKSTANDARDS checks one: its layers,
    /// linetypes, multileader styles, text styles and dimension styles, each compared by name with those of the files associated with the drawing
    /// (<see cref="Files(CadDocument)"/>). A name the files have not is a problem; so is a name they have with other properties. The first
    /// file that has a name decides. A layer WALLS1 is told as <c>Layer 'WALLS1' Name is non-standard</c>. Layer Defpoints and
    /// what belongs to an external reference are not checked. <see cref="CadStandards.Check"/> is another thing: it scores a
    /// drawing against OpenCAD2D's own rules in JSON.
    /// </summary>
    public static partial class CadDwsCheck
    {
        /// <summary>The entry of the named objects dictionary that keeps the associated files, as AutoCAD names it.</summary>
        internal const string DictionaryKey = "AcStStandard";

        private const string FlagsKey = "AcStFlags";

        // What two real numbers may differ by and be the same property. AutoCAD tells a text height of 2.5000001 against 2.5,
        // so the step is well below that; the noise of a number written and read back is below it.
        private static readonly Tolerance Values = new Tolerance(1e-8, 1e-8);

        /// <summary>Gets the standards files associated with a drawing, in order, the first winning where two differ.</summary>
        /// <param name="document">The drawing.</param>
        /// <returns>The files; empty where none is associated.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        public static IReadOnlyList<CadDwsFile> Files(CadDocument document)
        {
            Guard(document);
            return Files(document, true);
        }

        /// <summary>
        /// <see cref="Files(CadDocument)"/>; without <paramref name="wait"/> a file of a network share that does not answer at
        /// once is told as not found, as the window that watches a drawing cannot wait for it.
        /// </summary>
        internal static IReadOnlyList<CadDwsFile> Files(CadDocument document, bool wait)
        {
            var files = new List<CadDwsFile>();

            foreach (string path in Paths(document.Database))
            {
                string full = Resolve(document, path, wait);
                files.Add(new CadDwsFile(path, full ?? path, full != null));
            }

            return files;
        }

        /// <summary>The paths the drawing keeps, in order: the XRECORDs "0", "1", ... of its AcStStandard dictionary.</summary>
        internal static List<string> Paths(DxfDatabase database)
        {
            var paths = new List<string>();
            DxfDBDictionary root = database.NamedObjectsDictionary;

            if (root == null || !root.Contains(DictionaryKey))
            {
                return paths;
            }

            if (!(root.GetAt(DictionaryKey) is DxfDBDictionary held))
            {
                return paths;
            }

            // By the number of the entry, then by its name, so that the order never follows the file's.
            foreach (
                DxfDBDictionaryEntry entry in held.OrderBy(e =>
                        int.TryParse(e.Key, NumberStyles.None, CultureInfo.InvariantCulture, out int number)
                            ? number
                            : int.MaxValue
                    )
                    .ThenBy(e => e.Key, StringComparer.Ordinal)
            )
            {
                if (
                    entry.Value is DxfXrecord record
                    && record.Data.FirstOrDefault(v => v.TypeCode == 1).Value is string path
                    && path.Length > 0
                )
                {
                    paths.Add(path);
                }
            }

            return paths;
        }

        /// <summary>The file a kept path names: itself where absolute, else one beside the drawing; null where there is none.</summary>
        internal static string Resolve(CadDocument document, string path, bool wait = true)
        {
            try
            {
                if (Path.IsPathRooted(path))
                {
                    return Exists(path, wait) ? path : null;
                }

                if (document.FileName != null && Path.IsPathRooted(document.FileName))
                {
                    string beside = Path.GetFullPath(
                        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(document.FileName)), path)
                    );
                    return Exists(beside, wait) ? beside : null;
                }

                return null;
            }
            catch (Exception exception) when (exception is ArgumentException || exception is NotSupportedException)
            {
                return null;
            }
        }

        // The last question asked of each file on a network share, and when.
        private static readonly ConcurrentDictionary<string, KeyValuePair<DateTime, Task<bool>>> Shares =
            new ConcurrentDictionary<string, KeyValuePair<DateTime, Task<bool>>>(StringComparer.OrdinalIgnoreCase);

        // Windows takes some 20 seconds to say that a computer which is gone has no file. Where the caller does not wait, the
        // share is asked on another thread and given 200 ms; a later call takes its answer, and asks again after half a minute.
        private static bool Exists(string path, bool wait)
        {
            // A command waits for a server that answers, but not for one that does not.
            if (wait && !CadShareProbe.Shared.Answers(path, CadShareProbe.CommandWait))
            {
                return false;
            }

            if (wait || !IsOnNetwork(path))
            {
                return File.Exists(path);
            }

            KeyValuePair<DateTime, Task<bool>> asked = Shares.AddOrUpdate(
                path,
                p => new KeyValuePair<DateTime, Task<bool>>(DateTime.UtcNow, Task.Run(() => File.Exists(p))),
                (p, before) =>
                    before.Value.IsCompleted && (DateTime.UtcNow - before.Key).TotalSeconds > 30.0
                        ? new KeyValuePair<DateTime, Task<bool>>(DateTime.UtcNow, Task.Run(() => File.Exists(p)))
                        : before
            );

            // Only a question just asked is waited for: one that has had its time is not waited for again.
            int left = 200 - (int)(DateTime.UtcNow - asked.Key).TotalMilliseconds;
            return asked.Value.Wait(Math.Max(left, 0)) && asked.Value.Result;
        }

        private static bool IsOnNetwork(string path)
        {
            if (path.StartsWith("\\\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
            {
                return true;
            }

            try
            {
                return new DriveInfo(Path.GetPathRoot(path)).DriveType == DriveType.Network;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        /// <summary>
        /// Associates standards files with a drawing, in the order given, in place of those it has: the drawing keeps each path as
        /// given. One undo step; none where the list is the one the drawing has.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="paths">The .dws files; empty for none.</param>
        /// <returns>What came of it; refused for a file that is not a .dws, two files of one name, or a drawing of R12.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing or the list is null.</exception>
        public static CadEditResult SetFiles(CadDocument document, IReadOnlyList<string> paths)
        {
            Guard(document);

            if (paths == null)
            {
                throw new ArgumentNullException(nameof(paths));
            }

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string path in paths)
            {
                if (string.IsNullOrWhiteSpace(path) || !CadDrawingFile.IsStandardsName(path))
                {
                    return CadEditResult.Refuse(CadTexts.Format("error.dws-check.was-not-added-because-it-is", path));
                }

                if (!names.Add(Path.GetFileName(path)))
                {
                    return CadEditResult.Refuse(CadTexts.Get("error.dws-check.duplicate-file-name-a-standards-file"));
                }
            }

            if (paths.SequenceEqual(Paths(document.Database), StringComparer.Ordinal))
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            if (document.Database.NamedObjectsDictionary == null)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.dws-check.a-drawing-of-autocad-r12-keeps"));
            }

            var record = new CadEditRecord(CadEditRecordKind.TableChanged, null, "Standards files", null, null); // not translated: the name of an edit, read by programs
            return document.ApplyEdit("STANDARDS", new[] { record }, s =>
            {
                DxfDBDictionary root = s.Database.NamedObjectsDictionary;

                if (!root.Contains(DictionaryKey))
                {
                    root.SetAt(DictionaryKey, new DxfDBDictionary());
                }

                var held = (DxfDBDictionary)root.GetAt(DictionaryKey);

                foreach (string key in held.Select(e => e.Key).ToList())
                {
                    held.GetAt(key)?.Erase();
                }

                for (int i = 0; i < paths.Count; i++)
                {
                    var entry = new DxfXrecord();
                    held.SetAt(i.ToString(CultureInfo.InvariantCulture), entry);
                    entry = (DxfXrecord)held.GetAt(i.ToString(CultureInfo.InvariantCulture));
                    entry.Data = new[] { new DxfTypedValue(1, paths[i]) };
                }
            });
        }

        /// <summary>The words of a kind, as AutoCAD's plug-ins name their objects.</summary>
        internal static string KindName(CadDwsKind kind)
        {
            switch (kind)
            {
                case CadDwsKind.MultileaderStyle:
                    return CadTexts.Get("cmd.dws-types.kind-multileader-style"); // the name AutoCAD calls the kind
                case CadDwsKind.Layer:
                    return CadTexts.Get("cmd.dws-types.kind-layer"); // the name AutoCAD calls the kind
                case CadDwsKind.Linetype:
                    return CadTexts.Get("cmd.dws-types.kind-linetype"); // the name AutoCAD calls the kind
                case CadDwsKind.TextStyle:
                    return CadTexts.Get("cmd.dws-types.kind-textstyle"); // the name AutoCAD calls the kind
                default:
                    return CadTexts.Get("cmd.dws-types.kind-dimstyle"); // the name AutoCAD calls the kind
            }
        }

        private static void Guard(CadDocument document)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }
        }

        /// <summary>
        /// Checks a drawing against the standards files associated with it: the problems found, dimension styles first, then
        /// layers, linetypes, multileader styles and text styles, each in the order of the drawing's table. A file that is not found or cannot be read
        /// is left out and named in the report.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="options">What is asked; null for every kind, the ignored problems left out.</param>
        /// <returns>The report; with no problems where the drawing has no standards file that can be read.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        public static CadDwsReport Check(CadDocument document, CadDwsOptions options = null)
        {
            Guard(document);
            return Check(document, options ?? new CadDwsOptions(), Load(Files(document), null));
        }

        /// <summary>The standards files read, those that could be; <paramref name="cache"/> keeps what was read by path and time.</summary>
        internal static Standards Load(
            IReadOnlyList<CadDwsFile> files,
            Dictionary<string, KeyValuePair<DateTime, DxfDatabase>> cache
        )
        {
            var standards = new Standards { Files = files };

            foreach (CadDwsFile file in files)
            {
                if (!file.Found)
                {
                    continue;
                }

                try
                {
                    DateTime time = File.GetLastWriteTimeUtc(file.FullPath);
                    DxfDatabase database;

                    if (
                        cache != null
                        && cache.TryGetValue(file.FullPath, out KeyValuePair<DateTime, DxfDatabase> kept)
                        && kept.Key == time
                    )
                    {
                        database = kept.Value;
                    }
                    else
                    {
                        database = CadDrawingFile.Open(file.FullPath);

                        if (cache != null)
                        {
                            cache[file.FullPath] = new KeyValuePair<DateTime, DxfDatabase>(time, database);
                        }
                    }

                    standards.Databases.Add(new KeyValuePair<string, DxfDatabase>(file.FullPath, database));
                }
                catch (Exception exception)
                    when (exception is IOException
                        || exception is UnauthorizedAccessException
                        || exception is ArgumentException
                        || exception is NotSupportedException
                        || exception is FormatException
                        || exception is InvalidDataException
                    )
                {
                    GeometryHelperLog.Warn(
                        "CadDwsCheck: the standards file " + file.FullPath + " was not read.",
                        exception
                    );
                    standards.Unread.Add(file.FullPath);
                }
            }

            return standards;
        }

        internal sealed class Standards
        {
            public IReadOnlyList<CadDwsFile> Files;

            public readonly List<KeyValuePair<string, DxfDatabase>> Databases =
                new List<KeyValuePair<string, DxfDatabase>>();

            public readonly List<string> Unread = new List<string>();
        }

        internal static CadDwsReport Check(CadDocument document, CadDwsOptions options, Standards standards)
        {
            var problems = new List<CadDwsProblem>();
            int ignored = 0;

            if (standards.Databases.Count > 0)
            {
                foreach (
                    CadDwsKind kind in new[]
                    {
                        CadDwsKind.DimensionStyle,
                        CadDwsKind.Layer,
                        CadDwsKind.Linetype,
                        CadDwsKind.MultileaderStyle,
                        CadDwsKind.TextStyle,
                    }
                )
                {
                    if (options.Kinds != null && !options.Kinds.Contains(kind))
                    {
                        continue;
                    }

                    foreach (CadDwsProblem problem in Problems(document.Database, kind, standards))
                    {
                        Mark(document.Database, problem);

                        if (problem.IsIgnored)
                        {
                            ignored++;

                            if (!options.ShowIgnored)
                            {
                                continue;
                            }
                        }

                        problem.Number = problems.Count + 1;
                        problems.Add(problem);
                    }
                }
            }

            return new CadDwsReport(document, standards.Files, standards.Unread, problems, ignored);
        }

        /// <summary>The named objects of a kind that are checked, or that a standards file offers, in the order of the table.</summary>
        private static IEnumerable<KeyValuePair<string, DxfDBObject>> Named(DxfDatabase database, CadDwsKind kind)
        {
            if (kind == CadDwsKind.MultileaderStyle)
            {
                // Those of a dictionary have no order of their own: by name, as AutoCAD lists them.
                return (database.MLeaderStyleDictionary ?? Enumerable.Empty<DxfDBDictionaryEntry>())
                    .Where(e => e.Value is DxfMLeaderStyle && e.Key.IndexOf('|') < 0 && e.Key[0] != '*')
                    .OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(e => e.Key, StringComparer.Ordinal)
                    .Select(e => new KeyValuePair<string, DxfDBObject>(e.Key, e.Value))
                    .ToList();
            }

            IEnumerable<DxfSymbolTableRecord> records;

            switch (kind)
            {
                case CadDwsKind.Layer:
                    records = database.LayerTable.Where(l =>
                        !string.Equals(l.Name, "Defpoints", StringComparison.OrdinalIgnoreCase)
                    );
                    break;
                case CadDwsKind.Linetype:
                    records = database.LinetypeTable.Where(l =>
                        !string.Equals(l.Name, "ByLayer", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(l.Name, "ByBlock", StringComparison.OrdinalIgnoreCase)
                    );
                    break;
                case CadDwsKind.TextStyle:
                    records = database.TextStyleTable.Where(s => !s.IsShapeFile);
                    break;
                default:
                    records = CadDimStyleEditor.Styles(database);
                    break;
            }

            return records
                .Where(r => !string.IsNullOrEmpty(r.Name) && !r.IsDependent && r.Name[0] != '*')
                .Select(r => new KeyValuePair<string, DxfDBObject>(r.Name, r));
        }

        private static IEnumerable<CadDwsProblem> Problems(DxfDatabase drawing, CadDwsKind kind, Standards standards)
        {
            var offered = new List<CadDwsReplacement>();
            var byName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, DxfDatabase> file in standards.Databases)
            {
                foreach (KeyValuePair<string, DxfDBObject> one in Named(file.Value, kind))
                {
                    if (!byName.ContainsKey(one.Key))
                    {
                        byName.Add(one.Key, offered.Count);
                        offered.Add(new CadDwsReplacement(one.Key, file.Key, one.Value, file.Value));
                    }
                }
            }

            if (kind == CadDwsKind.MultileaderStyle)
            {
                offered = offered
                    .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(r => r.Name, StringComparer.Ordinal)
                    .ToList();

                for (int i = 0; i < offered.Count; i++)
                {
                    byName[offered[i].Name] = i;
                }
            }

            List<DxfDatabase> databases = standards.Databases.Select(f => f.Value).ToList();

            bool families = kind == CadDwsKind.DimensionStyle;
            List<Dictionary<string, DxfDimStyleTableRecord>> children = families
                ? databases.Select(ChildStylesOf).ToList()
                : null;
            Dictionary<string, DxfDimStyleTableRecord> mine = families ? ChildStylesOf(drawing) : null;

            foreach (CadDwsReplacement replacement in offered)
            {
                replacement.Standards = databases;
                replacement.Children = children;
            }

            foreach (KeyValuePair<string, DxfDBObject> own in Named(drawing, kind))
            {
                DxfDBObject record = own.Value;
                int same = byName.TryGetValue(own.Key, out int at) ? at : -1;
                List<Row> rows = null;

                if (same >= 0)
                {
                    rows = Rows(drawing, mine, own.Key, record, offered[same], kind);

                    if (rows.All(r => !r.Changed))
                    {
                        continue;
                    }
                }

                // AutoCAD offers layer 0 and the multileader style Standard no other name.
                bool alone =
                    (kind == CadDwsKind.Layer && own.Key == "0")
                    || (kind == CadDwsKind.MultileaderStyle && Is(own.Key, "Standard"));
                var problem = new CadDwsProblem(
                    kind,
                    own.Key,
                    !alone ? offered
                        : same < 0 ? new List<CadDwsReplacement>()
                        : new List<CadDwsReplacement> { offered[same] },
                    alone && same >= 0 ? 0 : same
                )
                {
                    Signature = () => Signature(drawing, mine, own.Key, record, kind),
                };
                problem.Compare = replacement =>
                    Differences(kind, own.Key, replacement, Rows(drawing, mine, own.Key, record, replacement, kind));
                yield return problem;
            }
        }

        private static IReadOnlyList<CadDwsDifference> Differences(
            CadDwsKind kind,
            string name,
            CadDwsReplacement replacement,
            List<Row> rows
        )
        {
            var list = new List<CadDwsDifference>();

            if (!string.Equals(name, replacement.Name, StringComparison.OrdinalIgnoreCase))
            {
                list.Add(new CadDwsDifference("Name", name, replacement.Name, true));
            }

            // By the words of the property, as AutoCAD lists them; those of a dimension style come so, child by child.
            IEnumerable<Row> shown =
                kind == CadDwsKind.DimensionStyle
                    ? rows.Where(r => r.Property != null && r.Differs)
                    : rows.OrderBy(r => r.Property, StringComparer.Ordinal);
            list.AddRange(shown.Select(r => new CadDwsDifference(r.Property, r.Current, r.Standard, r.Differs)));
            return list;
        }

        /// <summary>
        /// A compared property: its name and its two values as AutoCAD writes them. A problem is told where a value differs
        /// (<see cref="Changed"/>: a height of 2.5000001 against 2.5), and a difference is shown where the words do
        /// (<see cref="Differs"/>: not for those heights, both written 2.5000). One of no name is a difference of no row.
        /// </summary>
        private struct Row
        {
            public string Property;
            public string Current;
            public string Standard;
            public bool Changed;

            // A font's name in other letters of the same case-blind spelling is no difference to show.
            public bool AnyCase;

            public bool Differs =>
                !string.Equals(
                    Current,
                    Standard,
                    AnyCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal
                );
        }

        private static Row Words(string property, string current, string standard, bool ignoreCase = false) =>
            new Row
            {
                Property = property,
                Current = current,
                Standard = standard,
                Changed = !string.Equals(
                    current,
                    standard,
                    ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal
                ),
            };

        private static Row Number(string property, double current, double standard, string format) =>
            new Row
            {
                Property = property,
                Current = current.ToString(format, CultureInfo.InvariantCulture),
                Standard = standard.ToString(format, CultureInfo.InvariantCulture),
                Changed = Math.Abs(current - standard) > Values.EqualPoint,
            };

        private static List<Row> Rows(
            DxfDatabase drawing,
            Dictionary<string, DxfDimStyleTableRecord> children,
            string name,
            DxfDBObject own,
            CadDwsReplacement replacement,
            CadDwsKind kind
        )
        {
            var rows = new List<Row>();

            switch (kind)
            {
                case CadDwsKind.Layer:
                    LayerRows(rows, drawing, (DxfLayerTableRecord)own, replacement);
                    break;
                case CadDwsKind.Linetype:
                    LinetypeRows(rows, (DxfLinetypeTableRecord)own, (DxfLinetypeTableRecord)replacement.Record);
                    break;
                case CadDwsKind.TextStyle:
                    TextRows(rows, (DxfTextStyleTableRecord)own, (DxfTextStyleTableRecord)replacement.Record);
                    break;
                case CadDwsKind.MultileaderStyle:
                    MultileaderRows(rows, (DxfMLeaderStyle)own, (DxfMLeaderStyle)replacement.Record);
                    break;
                default:
                    FamilyRows(rows, children, name, (DxfDimStyleTableRecord)own, replacement);
                    break;
            }

            return rows;
        }

        /// <summary>What a record holds of the compared properties, so that a later change of it can be seen.</summary>
        private static string Signature(
            DxfDatabase drawing,
            Dictionary<string, DxfDimStyleTableRecord> children,
            string name,
            DxfDBObject record,
            CadDwsKind kind
        )
        {
            var self = new CadDwsReplacement(name, string.Empty, record, drawing)
            {
                Standards = new[] { drawing },
                Children = new[] { children },
            };
            return string.Join("\u0001", Rows(drawing, children, name, record, self, kind).Select(r => r.Current));
        }

        private static void LayerRows(
            List<Row> rows,
            DxfDatabase drawing,
            DxfLayerTableRecord own,
            CadDwsReplacement replacement
        )
        {
            var standard = (DxfLayerTableRecord)replacement.Record;
            rows.Add(Words("Color", ColorText(own.Color), ColorText(standard.Color)));
            rows.Add(Words("Linetype", own.LinetypeName, standard.LinetypeName, true));
            rows.Add(Words("Lineweight", WeightText(own.LineWeight), WeightText(standard.LineWeight)));

            // AutoCAD compares plot styles only where both drawings name them; colour dependent ones follow the colour.
            if (!drawing.PlotStyleMode && !replacement.Source.PlotStyleMode)
            {
                rows.Add(
                    Words(
                        CadTexts.Get("cmd.dws-check.plot-style"),
                        own.PlotStyleName ?? string.Empty,
                        standard.PlotStyleName ?? string.Empty,
                        true
                    )
                );
            }
        }

        private static void LinetypeRows(List<Row> rows, DxfLinetypeTableRecord own, DxfLinetypeTableRecord standard)
        {
            rows.Add(
                Words("Description", own.AsciiDescription ?? string.Empty, standard.AsciiDescription ?? string.Empty)
            );
            bool same = SamePattern(own, standard);
            rows.Add(
                new Row
                {
                    Property = "Implementation",
                    Current = same ? "Standard" : "Non-standard",
                    Standard = "Standard",
                    Changed = !same,
                }
            );
        }

        private static bool SamePattern(DxfLinetypeTableRecord a, DxfLinetypeTableRecord b)
        {
            if (a.NumDashes != b.NumDashes)
            {
                return false;
            }

            for (int i = 0; i < a.NumDashes; i++)
            {
                if (!Close(a.DashLengthAt(i), b.DashLengthAt(i)))
                {
                    return false;
                }

                string textA = a.TextAt(i) ?? string.Empty;
                string textB = b.TextAt(i) ?? string.Empty;
                int shapeA = a.ShapeNumberAt(i);
                int shapeB = b.ShapeNumberAt(i);

                if (!string.Equals(textA, textB, StringComparison.OrdinalIgnoreCase) || shapeA != shapeB)
                {
                    return false;
                }

                if (textA.Length == 0 && shapeA == 0)
                {
                    continue;
                }

                if (
                    !string.Equals(a.ShapeStyleAt(i)?.Name, b.ShapeStyleAt(i)?.Name, StringComparison.OrdinalIgnoreCase)
                    || !Close(a.ShapeScaleAt(i), b.ShapeScaleAt(i))
                    || !Close(a.ShapeRotationAt(i), b.ShapeRotationAt(i))
                    || !Close(a.ShapeOffsetAt(i).X, b.ShapeOffsetAt(i).X)
                    || !Close(a.ShapeOffsetAt(i).Y, b.ShapeOffsetAt(i).Y)
                    || a.ShapeIsUcsOrientedAt(i) != b.ShapeIsUcsOrientedAt(i)
                    || a.ShapeIsUprightAt(i) != b.ShapeIsUprightAt(i)
                )
                {
                    return false;
                }
            }

            return true;
        }

        private static bool Close(double a, double b) => Math.Abs(a - b) <= Values.EqualPoint;

        private static void TextRows(List<Row> rows, DxfTextStyleTableRecord own, DxfTextStyleTableRecord standard)
        {
            if (own.Annotative == DxfAnnotativeStates.True || standard.Annotative == DxfAnnotativeStates.True)
            {
                rows.Add(
                    Words(
                        "Annotative",
                        YesNo(own.Annotative == DxfAnnotativeStates.True),
                        YesNo(standard.Annotative == DxfAnnotativeStates.True)
                    )
                );
                rows.Add(
                    Words(CadTexts.Get("cmd.dws-check.paper-orientation"), Orientation(own), Orientation(standard))
                );
            }

            rows.Add(TypefaceRow(own, standard));
            rows.Add(FontRow(CadTexts.Get("cmd.dws-check.big-font"), own.BigFontFileName, standard.BigFontFileName));
            rows.Add(Words(CadTexts.Get("cmd.dws-check.font-style"), Style(own), Style(standard)));
            rows.Add(Number(CadTexts.Get("cmd.dws-check.fixed-height"), own.TextSize, standard.TextSize, "0.0000"));
            rows.Add(Number(CadTexts.Get("cmd.dws-check.width-factor"), own.XScale, standard.XScale, "0.0000"));
            Row oblique = Number(
                CadTexts.Get("cmd.dws-check.oblique-angle"),
                own.ObliquingAngle,
                standard.ObliquingAngle,
                "R"
            );
            oblique.Current = Degrees(own.ObliquingAngle);
            oblique.Standard = Degrees(standard.ObliquingAngle);
            oblique.Changed =
                Math.Abs(Math.IEEERemainder(own.ObliquingAngle - standard.ObliquingAngle, 2.0 * Math.PI))
                > Values.EqualPoint;
            rows.Add(oblique);
            rows.Add(Words("Backwards", YesNo((own.FlagBits & 2) != 0), YesNo((standard.FlagBits & 2) != 0)));
            rows.Add(
                Words(
                    CadTexts.Get("cmd.dws-check.upside-down"),
                    YesNo((own.FlagBits & 4) != 0),
                    YesNo((standard.FlagBits & 4) != 0)
                )
            );
            rows.Add(Words("Vertical", YesNo(own.IsVertical), YesNo(standard.IsVertical)));
        }

        // A font is the same whatever the case of its letters and whether its .shx is written, as AutoCAD compares it.
        private static Row FontRow(string property, string current, string standard)
        {
            Row row = Words(property, current ?? string.Empty, standard ?? string.Empty);
            row.Changed = !string.Equals(FontName(current), FontName(standard), StringComparison.OrdinalIgnoreCase);
            row.AnyCase = true;
            return row;
        }

        private static string FontName(string file)
        {
            string name = file ?? string.Empty;
            return name.EndsWith(".shx", StringComparison.OrdinalIgnoreCase)
                ? name.Substring(0, name.Length - 4)
                : name;
        }

        // A TrueType style is told by its typeface, Arial, as AutoCAD words it; the others by their font files.
        private static Row TypefaceRow(DxfTextStyleTableRecord own, DxfTextStyleTableRecord standard)
        {
            string mine = own.Font.TypeFace;
            string theirs = standard.Font.TypeFace;

            if (mine.Length > 0 && theirs.Length > 0)
            {
                Row typeface = Words(CadTexts.Get("cmd.dws-check.font-name"), mine, theirs, true);
                typeface.AnyCase = true;
                return typeface;
            }

            Row row = FontRow(CadTexts.Get("cmd.dws-check.font-name"), own.FileName, standard.FileName);
            row.Current = mine.Length > 0 ? mine : row.Current;
            row.Standard = theirs.Length > 0 ? theirs : row.Standard;
            return row;
        }

        // Nothing for a shape font (.shx), which has no bold or italic.
        private static string Style(DxfTextStyleTableRecord record)
        {
            DxfFontDescriptor font = record.Font;
            string file = record.FileName ?? string.Empty;

            if (
                font.TypeFace.Length == 0
                && !file.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)
                && !file.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase)
                && !file.EndsWith(".otf", StringComparison.OrdinalIgnoreCase)
            )
            {
                return string.Empty;
            }

            return font.Bold
                ? font.Italic
                    ? CadTexts.Get("cmd.dws-check.bold-italic")
                    : "Bold"
                : font.Italic
                    ? "Italic"
                    : "Regular";
        }

        private static string Orientation(DxfTextStyleTableRecord record) =>
            record.Annotative != DxfAnnotativeStates.True
                ? "Disable"
                : YesNo(record.PaperOrientation == DxfPaperOrientationStates.True);

        // From 0 to 360, as AutoCAD writes it: -11 degrees is 349.
        private static string Degrees(double radians) =>
            (((Math.Round(radians * 180.0 / Math.PI) % 360.0) + 360.0) % 360.0).ToString(CultureInfo.InvariantCulture);

        private static string YesNo(bool value) => value ? "Yes" : "No";

        private static readonly string[] ColorNames = { "red", "yellow", "green", "cyan", "blue", "magenta", "white" };

        private static string ColorText(DxfColor color)
        {
            if (color.IsByBlock)
            {
                return "BYBLOCK";
            }

            if (color.IsByLayer)
            {
                return "BYLAYER";
            }

            if (color.IsByColor)
            {
                return color.Red + "," + color.Green + "," + color.Blue;
            }

            return color.ColorIndex >= 1 && color.ColorIndex <= 7
                ? ColorNames[color.ColorIndex - 1]
                : color.ColorIndex.ToString(CultureInfo.InvariantCulture);
        }

        private static string WeightText(DxfLineWeight weight)
        {
            switch (weight)
            {
                case DxfLineWeight.ByLineWeightDefault:
                    return "Default";
                case DxfLineWeight.ByLayer:
                    return "ByLayer";
                case DxfLineWeight.ByBlock:
                    return "ByBlock";
                default:
                    return ((int)weight / 100.0).ToString("0.00", CultureInfo.InvariantCulture) + " mm";
            }
        }

        /// <summary>
        /// The dimension variables AutoCAD's plug-in compares, by the library's names, in the order of the DIM names, each with the
        /// words AutoCAD gives it. DIMTFILL, DIMFXL, DIMARCSYM, DIMJOGANG, DIMLTYPE and DIMTXTDIRECTION are not among them.
        /// </summary>
        internal static readonly IReadOnlyList<KeyValuePair<string, string>> ComparedVariables = new[]
        {
            Variable("Dimadec", CadTexts.Get("cmd.dws-check.angle-precision-dimadec")),
            Variable("Dimalt", CadTexts.Get("cmd.dws-check.alternate-units-dimalt")),
            Variable("Dimaltd", CadTexts.Get("cmd.dws-check.alt-precision-dimaltd")),
            Variable("Dimaltf", CadTexts.Get("cmd.dws-check.alt-scale-factor-dimaltf")),
            Variable("Dimaltrnd", CadTexts.Get("cmd.dws-check.alt-roundoff-dimaltrnd")),
            Variable("Dimalttd", CadTexts.Get("cmd.dws-check.alt-tol-precision-dimalttd")),
            Variable("Dimalttz", CadTexts.Get("cmd.dws-check.alt-tol-zeroes-dimalttz")),
            Variable("Dimaltu", CadTexts.Get("cmd.dws-check.alt-units-dimaltu")),
            Variable("Dimaltz", CadTexts.Get("cmd.dws-check.alt-zeroes-dimaltz")),
            Variable("Dimapost", CadTexts.Get("cmd.dws-check.alt-prefix-and-suffix-dimapost")),
            Variable("Dimasz", CadTexts.Get("cmd.dws-check.arrow-size-dimasz")),
            Variable("Dimatfit", CadTexts.Get("cmd.dws-check.fit-arrow-and-text-dimatfit")),
            Variable("Dimaunit", CadTexts.Get("cmd.dws-check.angle-format-dimaunit")),
            Variable("Dimazin", CadTexts.Get("cmd.dws-check.angle-zero-suppression-dimazin")),
            Variable("Dimblk", CadTexts.Get("cmd.dws-check.arrow-dimblk")),
            Variable("Dimblk1", "Arrow 1 (DIMBLK1)"),
            Variable("Dimblk2", "Arrow 2 (DIMBLK2)"),
            Variable("Dimcen", CadTexts.Get("cmd.dws-check.center-mark-size-dimcen")),
            Variable("Dimclrd", CadTexts.Get("cmd.dws-check.dim-line-color-dimclrd")),
            Variable("Dimclre", CadTexts.Get("cmd.dws-check.ext-line-color-dimclre")),
            Variable("Dimclrt", CadTexts.Get("cmd.dws-check.text-color-dimclrt")),
            Variable("Dimdec", CadTexts.Get("cmd.dws-check.precision-dimdec")),
            Variable("Dimdle", CadTexts.Get("cmd.dws-check.dim-line-ext-dimdle")),
            Variable("Dimdli", CadTexts.Get("cmd.dws-check.dim-line-spacing-dimdli")),
            Variable("Dimdsep", CadTexts.Get("cmd.dws-check.decimal-separator-dimdsep")),
            Variable("Dimexe", CadTexts.Get("cmd.dws-check.ext-line-extension-dimexe")),
            Variable("Dimexo", CadTexts.Get("cmd.dws-check.ext-line-offset-dimexo")),
            Variable("Dimfrac", CadTexts.Get("cmd.dws-check.fraction-format-dimfrac")),
            Variable("Dimgap", CadTexts.Get("cmd.dws-check.text-offset-dimgap")),
            Variable("Dimjust", CadTexts.Get("cmd.dws-check.text-pos-hor-dimjust")),
            Variable("Dimldrblk", CadTexts.Get("cmd.dws-check.leader-arrow-dimldrblk")),
            Variable("Dimlfac", CadTexts.Get("cmd.dws-check.length-scale-dimlfac")),
            Variable("Dimlim", CadTexts.Get("cmd.dws-check.tol-limits-dimlim")),
            Variable("Dimlunit", CadTexts.Get("cmd.dws-check.length-units-dimlunit")),
            Variable("Dimlwd", CadTexts.Get("cmd.dws-check.dim-line-lw-dimlwd")),
            Variable("Dimlwe", CadTexts.Get("cmd.dws-check.ext-line-lw-dimlwe")),
            Variable("Dimpost", CadTexts.Get("cmd.dws-check.text-prefix-and-suffix-dimpost")),
            Variable("Dimrnd", CadTexts.Get("cmd.dws-check.roundoff-dimrnd")),
            Variable("Dimsah", CadTexts.Get("cmd.dws-check.separate-arrows-dimsah")),
            Variable("Dimscale", CadTexts.Get("cmd.dws-check.overall-scale-dimscale")),
            Variable("Dimsd1", CadTexts.Get("cmd.dws-check.no-dim-line-1-dimsd1")),
            Variable("Dimsd2", CadTexts.Get("cmd.dws-check.no-dim-line-2-dimsd2")),
            Variable("Dimse1", CadTexts.Get("cmd.dws-check.no-ext-line-1-dimse1")),
            Variable("Dimse2", CadTexts.Get("cmd.dws-check.no-ext-line-2-dimse2")),
            Variable("Dimsoxd", CadTexts.Get("cmd.dws-check.no-dim-lines-outside-dimsoxd")),
            Variable("Dimtad", CadTexts.Get("cmd.dws-check.text-pos-vert-dimtad")),
            Variable("Dimtdec", CadTexts.Get("cmd.dws-check.tol-precision-dimtdec")),
            Variable("Dimtfac", CadTexts.Get("cmd.dws-check.tol-text-scale-factor-dimtfac")),
            Variable("Dimtih", CadTexts.Get("cmd.dws-check.text-inside-align-dimtih")),
            Variable("Dimtix", CadTexts.Get("cmd.dws-check.text-inside-dimtix")),
            Variable("Dimtm", CadTexts.Get("cmd.dws-check.tol-dev-lower-dimtm")),
            Variable("Dimtmove", CadTexts.Get("cmd.dws-check.fit-text-movement-dimtmove")),
            Variable("Dimtofl", CadTexts.Get("cmd.dws-check.dim-line-forced-dimtofl")),
            Variable("Dimtoh", CadTexts.Get("cmd.dws-check.text-outside-align-dimtoh")),
            Variable("Dimtol", CadTexts.Get("cmd.dws-check.tol-deviation-dimtol")),
            Variable("Dimtolj", CadTexts.Get("cmd.dws-check.tol-pos-vert-dimtolj")),
            Variable("Dimtp", CadTexts.Get("cmd.dws-check.tol-dev-upper-dimtp")),
            Variable("Dimtsz", CadTexts.Get("cmd.dws-check.tick-size-dimtsz")),
            Variable("Dimtvp", CadTexts.Get("cmd.dws-check.text-vertical-position-dimtvp")),
            Variable("Dimtxsty", CadTexts.Get("cmd.dws-check.text-style-dimtxsty")),
            Variable("Dimtxt", CadTexts.Get("cmd.dws-check.text-height-dimtxt")),
            Variable("Dimtzin", CadTexts.Get("cmd.dws-check.tol-zero-suppression-dimtzin")),
            Variable("Dimupt", CadTexts.Get("cmd.dws-check.user-positioned-text-dimupt")),
            Variable("Dimzin", CadTexts.Get("cmd.dws-check.zero-suppression-dimzin")),
        };

        private static KeyValuePair<string, string> Variable(string name, string words) =>
            new KeyValuePair<string, string>(name, words);

        // The kinds of dimension a child style is kept for (ISO-25$0 of ISO-25), as AutoCAD words them, in the order of the words.
        private static readonly KeyValuePair<string, CadDimStyleKind>[] Children =
        {
            new KeyValuePair<string, CadDimStyleKind>("Angular ", CadDimStyleKind.Angular),
            new KeyValuePair<string, CadDimStyleKind>("Diameter ", CadDimStyleKind.Diameter),
            new KeyValuePair<string, CadDimStyleKind>("Leader ", CadDimStyleKind.Leader),
            new KeyValuePair<string, CadDimStyleKind>("Linear ", CadDimStyleKind.Linear),
            new KeyValuePair<string, CadDimStyleKind>("Ordinate ", CadDimStyleKind.Ordinate),
            new KeyValuePair<string, CadDimStyleKind>("Radial ", CadDimStyleKind.Radius),
        };

        private static string ChildName(string parent, CadDimStyleKind kind) =>
            parent + "$" + ((int)kind).ToString(CultureInfo.InvariantCulture);

        private static DxfDimStyleTableRecord Child(DxfDatabase database, string parent, CadDimStyleKind kind)
        {
            string name = ChildName(parent, kind);
            return database.DimStyleTable.Has(name) ? database.DimStyleTable[name] : null;
        }

        // The children of a drawing's dimension styles by their names, read once: a table looked through for each of the six
        // kinds of each style took 544 ms for 100 styles and three files, and 119 so.
        private static Dictionary<string, DxfDimStyleTableRecord> ChildStylesOf(DxfDatabase database)
        {
            var children = new Dictionary<string, DxfDimStyleTableRecord>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfDimStyleTableRecord style in database.DimStyleTable)
            {
                if (CadDimStyleEditor.ParentStyleName(style.Name) != null)
                {
                    children[style.Name] = style;
                }
            }

            return children;
        }

        // The standard's child of a kind: that of the first file which has one of the name, its parent's file or not.
        private static KeyValuePair<DxfDatabase, DxfDimStyleTableRecord> StandardChild(
            CadDwsReplacement replacement,
            CadDimStyleKind kind
        )
        {
            string name = ChildName(replacement.Name, kind);

            for (int i = 0; i < replacement.Standards.Count; i++)
            {
                if (replacement.Children[i].TryGetValue(name, out DxfDimStyleTableRecord child))
                {
                    return new KeyValuePair<DxfDatabase, DxfDimStyleTableRecord>(replacement.Standards[i], child);
                }
            }

            return default;
        }

        // A style and its children are one object, as AutoCAD compares them: a child one side alone has is a difference too.
        private static void FamilyRows(
            List<Row> rows,
            Dictionary<string, DxfDimStyleTableRecord> children,
            string name,
            DxfDimStyleTableRecord own,
            CadDwsReplacement replacement
        )
        {
            var standard = (DxfDimStyleTableRecord)replacement.Record;
            DimensionRows(rows, own, standard, string.Empty);

            foreach (KeyValuePair<string, CadDimStyleKind> kind in Children)
            {
                children.TryGetValue(ChildName(name, kind.Value), out DxfDimStyleTableRecord mine);
                DxfDimStyleTableRecord theirs = StandardChild(replacement, kind.Value).Value;

                if (mine != null && theirs != null)
                {
                    DimensionRows(rows, mine, theirs, kind.Key + " ");
                }
                else if (mine != null || theirs != null)
                {
                    rows.Add(
                        new Row
                        {
                            Current = kind.Key,
                            Standard = kind.Key,
                            Changed = true,
                        }
                    );
                }
            }
        }

        private static void DimensionRows(
            List<Row> rows,
            DxfDimStyleTableRecord own,
            DxfDimStyleTableRecord standard,
            string prefix
        )
        {
            var found = new List<Row>();
            bool mine = own.Annotative == DxfAnnotativeStates.True;
            bool theirs = standard.Annotative == DxfAnnotativeStates.True;

            if (mine || theirs)
            {
                found.Add(Words("Annotative", YesNo(mine), YesNo(theirs)));
            }

            SortedDictionary<string, object> a = CadDimStyleEditor.Read(own);
            SortedDictionary<string, object> b = CadDimStyleEditor.Read(standard);

            foreach (KeyValuePair<string, string> variable in ComparedVariables)
            {
                if (!a.TryGetValue(variable.Key, out object x) || !b.TryGetValue(variable.Key, out object y))
                {
                    continue;
                }

                // The values decide, not their words: DIMZIN 1 and 5 read alike and differ.
                bool differs =
                    x is double first && y is double second
                        ? !Close(first, second)
                        : !string.Equals(
                            CadDimStyleEditor.Text(x),
                            CadDimStyleEditor.Text(y),
                            StringComparison.OrdinalIgnoreCase
                        );
                found.Add(
                    new Row
                    {
                        Property = variable.Value,
                        Current = DimensionText(variable.Key, x, a),
                        Standard = DimensionText(variable.Key, y, b),
                        Changed = differs,
                    }
                );
            }

            foreach (Row row in found.OrderBy(r => r.Property, StringComparer.Ordinal))
            {
                Row kept = row;
                kept.Property = prefix + row.Property;
                rows.Add(kept);
            }
        }

        /// <summary>The ignore mark AutoCAD keeps on an object, in its extension dictionary.</summary>
        private static void Mark(DxfDatabase database, CadDwsProblem problem)
        {
            DxfDBObject record = Record(database, problem.Kind, problem.Name);
            DxfDBDictionary held =
                record?.ExtensionDictionary != null && record.ExtensionDictionary.Contains(DictionaryKey)
                    ? record.ExtensionDictionary.GetAt(DictionaryKey) as DxfDBDictionary
                    : null;

            if (held == null || !held.Contains(FlagsKey) || !(held.GetAt(FlagsKey) is DxfXrecord flags))
            {
                return;
            }

            DxfTypedValue bits = flags.Data.FirstOrDefault(v => v.TypeCode == 90);

            // Bit 1 is a user's mark, bit 2 an application's; either hides the problem.
            int set = bits.Value == null ? 0 : Convert.ToInt32(bits.Value, CultureInfo.InvariantCulture);

            if ((set & 3) == 0)
            {
                return;
            }

            problem.IsIgnored = true;
            problem.IgnoredBy =
                flags.Data.FirstOrDefault(v => v.TypeCode == ((set & 1) != 0 ? 300 : 301)).Value as string
                ?? string.Empty;
        }

        /// <summary>The record of a name of a kind; null where the drawing has none.</summary>
        internal static DxfDBObject Record(DxfDatabase database, CadDwsKind kind, string name)
        {
            switch (kind)
            {
                case CadDwsKind.MultileaderStyle:
                    return database.MLeaderStyleDictionary?.Contains(name) == true
                        ? database.MLeaderStyleDictionary.GetAt(name)
                        : null;
                case CadDwsKind.Layer:
                    return database.LayerTable.Has(name) ? database.LayerTable[name] : null;
                case CadDwsKind.Linetype:
                    return database.LinetypeTable.Has(name) ? database.LinetypeTable[name] : null;
                case CadDwsKind.TextStyle:
                    return database.TextStyleTable.Has(name) ? database.TextStyleTable[name] : null;
                default:
                    return database.DimStyleTable.Has(name) ? database.DimStyleTable[name] : null;
            }
        }
    }
}
