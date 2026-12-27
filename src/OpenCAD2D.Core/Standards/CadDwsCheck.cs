using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// A drawing checked against its CAD standards files (.dws), as AutoCAD 2021's CHECKSTANDARDS checks one: its layers,
    /// linetypes, text styles and dimension styles, each compared by name with those of the files associated with the drawing
    /// (<see cref="Files"/>). A name the files have not is a problem; so is a name they have with other properties. The first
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
            var files = new List<CadDwsFile>();

            foreach (string path in Paths(document.Database))
            {
                string full = Resolve(document, path);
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
        internal static string Resolve(CadDocument document, string path)
        {
            try
            {
                if (Path.IsPathRooted(path))
                {
                    return File.Exists(path) ? path : null;
                }

                if (document.FileName != null && Path.IsPathRooted(document.FileName))
                {
                    string beside = Path.GetFullPath(
                        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(document.FileName)), path)
                    );
                    return File.Exists(beside) ? beside : null;
                }

                return null;
            }
            catch (Exception exception) when (exception is ArgumentException || exception is NotSupportedException)
            {
                return null;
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
                    return CadEditResult.Refuse(path + " was not added because it is not a standards file.");
                }

                if (!names.Add(Path.GetFileName(path)))
                {
                    return CadEditResult.Refuse(
                        "Duplicate file name:  a standards file with the same name is already associated with the current drawing."
                    );
                }
            }

            if (paths.SequenceEqual(Paths(document.Database), StringComparer.Ordinal))
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            if (document.Database.NamedObjectsDictionary == null)
            {
                return CadEditResult.Refuse(
                    "A drawing of AutoCAD R12 keeps no standards files; save it as R2000 or later."
                );
            }

            var record = new CadEditRecord(CadEditRecordKind.TableChanged, null, "Standards files", null, null);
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
                case CadDwsKind.Layer:
                    return "Layer";
                case CadDwsKind.Linetype:
                    return "Linetype";
                case CadDwsKind.TextStyle:
                    return "Textstyle";
                default:
                    return "Dimstyle";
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
        /// layers, linetypes and text styles, each in the order of the drawing's table. A file that is not found or cannot be read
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
        private static IEnumerable<KeyValuePair<string, DxfSymbolTableRecord>> Named(
            DxfDatabase database,
            CadDwsKind kind
        )
        {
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
                .Select(r => new KeyValuePair<string, DxfSymbolTableRecord>(r.Name, r));
        }

        private static IEnumerable<CadDwsProblem> Problems(DxfDatabase drawing, CadDwsKind kind, Standards standards)
        {
            var offered = new List<CadDwsReplacement>();
            var byName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, DxfDatabase> file in standards.Databases)
            {
                foreach (KeyValuePair<string, DxfSymbolTableRecord> one in Named(file.Value, kind))
                {
                    if (!byName.ContainsKey(one.Key))
                    {
                        byName.Add(one.Key, offered.Count);
                        offered.Add(new CadDwsReplacement(one.Key, file.Key, one.Value, file.Value));
                    }
                }
            }

            foreach (KeyValuePair<string, DxfSymbolTableRecord> own in Named(drawing, kind))
            {
                DxfSymbolTableRecord record = own.Value;
                int same = byName.TryGetValue(own.Key, out int at) ? at : -1;
                List<Row> rows = null;

                if (same >= 0)
                {
                    rows = Rows(drawing, record, offered[same], kind);

                    if (rows.All(r => !r.Differs))
                    {
                        continue;
                    }
                }

                var problem = new CadDwsProblem(kind, own.Key, offered, same)
                {
                    Signature = Signature(drawing, record, kind),
                };
                problem.Compare = replacement =>
                    Differences(kind, own.Key, replacement, Rows(drawing, record, replacement, kind));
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

            list.AddRange(
                rows.Where(r => r.Differs || kind != CadDwsKind.DimensionStyle)
                    .Select(r => new CadDwsDifference(r.Property, r.Current, r.Standard, r.Differs))
            );
            return list;
        }

        /// <summary>A compared property: its name, its two values as AutoCAD writes them, whether they differ.</summary>
        private struct Row
        {
            public string Property;
            public string Current;
            public string Standard;
            public bool Differs;
        }

        private static Row Words(string property, string current, string standard, bool ignoreCase = false) =>
            new Row
            {
                Property = property,
                Current = current,
                Standard = standard,
                Differs = !string.Equals(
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
                Differs = Math.Abs(current - standard) > Values.EqualPoint,
            };

        private static List<Row> Rows(
            DxfDatabase drawing,
            DxfSymbolTableRecord own,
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
                default:
                    DimensionRows(rows, (DxfDimStyleTableRecord)own, (DxfDimStyleTableRecord)replacement.Record);
                    break;
            }

            return rows;
        }

        /// <summary>What a record holds of the compared properties, so that a later change of it can be seen.</summary>
        private static string Signature(DxfDatabase drawing, DxfSymbolTableRecord record, CadDwsKind kind) =>
            string.Join(
                "\u0001",
                Rows(drawing, record, new CadDwsReplacement(record.Name, string.Empty, record, drawing), kind)
                    .Select(r => r.Current)
            );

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
                    Words("Plot style", own.PlotStyleName ?? string.Empty, standard.PlotStyleName ?? string.Empty, true)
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
                    Differs = !same,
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

                if (textA != textB || shapeA != shapeB)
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
                rows.Add(Words("Paper Orientation", Orientation(own), Orientation(standard)));
            }

            rows.Add(FontRow("Font Name", own.FileName, standard.FileName));
            rows.Add(FontRow("Big Font", own.BigFontFileName, standard.BigFontFileName));
            rows.Add(Words("Font Style", Style(own), Style(standard)));
            rows.Add(Number("Fixed Height", own.TextSize, standard.TextSize, "0.0000"));
            rows.Add(Number("Width Factor", own.XScale, standard.XScale, "0.0000"));
            Row oblique = Number("Oblique Angle", own.ObliquingAngle, standard.ObliquingAngle, "R");
            oblique.Current = Degrees(own.ObliquingAngle);
            oblique.Standard = Degrees(standard.ObliquingAngle);
            rows.Add(oblique);
            rows.Add(Words("Backwards", YesNo((own.FlagBits & 2) != 0), YesNo((standard.FlagBits & 2) != 0)));
            rows.Add(Words("Upside Down", YesNo((own.FlagBits & 4) != 0), YesNo((standard.FlagBits & 4) != 0)));
            rows.Add(Words("Vertical", YesNo(own.IsVertical), YesNo(standard.IsVertical)));
        }

        // A font is the same whatever the case of its letters and whether its .shx is written, as AutoCAD compares it.
        private static Row FontRow(string property, string current, string standard)
        {
            Row row = Words(property, current ?? string.Empty, standard ?? string.Empty);
            row.Differs = !string.Equals(FontName(current), FontName(standard), StringComparison.OrdinalIgnoreCase);
            return row;
        }

        private static string FontName(string file)
        {
            string name = file ?? string.Empty;
            return name.EndsWith(".shx", StringComparison.OrdinalIgnoreCase)
                ? name.Substring(0, name.Length - 4)
                : name;
        }

        private static string Style(DxfTextStyleTableRecord record)
        {
            DxfFontDescriptor font = record.Font;
            return font.Bold
                ? font.Italic
                    ? "Bold Italic"
                    : "Bold"
                : font.Italic
                    ? "Italic"
                    : "Regular";
        }

        private static string Orientation(DxfTextStyleTableRecord record) =>
            record.Annotative != DxfAnnotativeStates.True
                ? "Disable"
                : YesNo(record.PaperOrientation == DxfPaperOrientationStates.True);

        private static string Degrees(double radians) =>
            Math.Round(radians * 180.0 / Math.PI).ToString(CultureInfo.InvariantCulture);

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
            Variable("Dimadec", "Angle Precision (DIMADEC)"),
            Variable("Dimalt", "Alternate units (DIMALT)"),
            Variable("Dimaltd", "Alt. precision (DIMALTD)"),
            Variable("Dimaltf", "Alt. scale factor (DIMALTF)"),
            Variable("Dimaltrnd", "Alt. roundoff (DIMALTRND)"),
            Variable("Dimalttd", "Alt. tol. precision (DIMALTTD)"),
            Variable("Dimalttz", "Alt. tol. zeroes (DIMALTTZ)"),
            Variable("Dimaltu", "Alt. units (DIMALTU)"),
            Variable("Dimaltz", "Alt. zeroes (DIMALTZ)"),
            Variable("Dimapost", "Alt. prefix and suffix (DIMAPOST)"),
            Variable("Dimasz", "Arrow size (DIMASZ)"),
            Variable("Dimatfit", "Fit: arrow and text (DIMATFIT)"),
            Variable("Dimaunit", "Angle format (DIMAUNIT)"),
            Variable("Dimazin", "Angle zero suppression (DIMAZIN)"),
            Variable("Dimblk", "Arrow (DIMBLK)"),
            Variable("Dimblk1", "Arrow 1 (DIMBLK1)"),
            Variable("Dimblk2", "Arrow 2 (DIMBLK2)"),
            Variable("Dimcen", "Center mark size (DIMCEN)"),
            Variable("Dimclrd", "Dim. line color (DIMCLRD)"),
            Variable("Dimclre", "Ext. line color (DIMCLRE)"),
            Variable("Dimclrt", "Text color (DIMCLRT)"),
            Variable("Dimdec", "Precision (DIMDEC)"),
            Variable("Dimdle", "Dim. line ext. (DIMDLE)"),
            Variable("Dimdli", "Dim. line spacing (DIMDLI)"),
            Variable("Dimdsep", "Decimal separator (DIMDSEP)"),
            Variable("Dimexe", "Ext. line extension (DIMEXE)"),
            Variable("Dimexo", "Ext. line offset (DIMEXO)"),
            Variable("Dimfrac", "Fraction format (DIMFRAC)"),
            Variable("Dimgap", "Text offset (DIMGAP)"),
            Variable("Dimjust", "Text pos. hor. (DIMJUST)"),
            Variable("Dimldrblk", "Leader arrow (DIMLDRBLK)"),
            Variable("Dimlfac", "Length scale (DIMLFAC)"),
            Variable("Dimlim", "Tol. limits (DIMLIM)"),
            Variable("Dimlunit", "Length units (DIMLUNIT)"),
            Variable("Dimlwd", "Dim. line LW (DIMLWD)"),
            Variable("Dimlwe", "Ext. line LW (DIMLWE)"),
            Variable("Dimpost", "Text prefix and suffix (DIMPOST)"),
            Variable("Dimrnd", "Roundoff (DIMRND)"),
            Variable("Dimsah", "Separate arrows (DIMSAH)"),
            Variable("Dimscale", "Overall scale (DIMSCALE)"),
            Variable("Dimsd1", "No dim. line 1 (DIMSD1)"),
            Variable("Dimsd2", "No dim. line 2 (DIMSD2)"),
            Variable("Dimse1", "No ext. line 1 (DIMSE1)"),
            Variable("Dimse2", "No ext. line 2 (DIMSE2)"),
            Variable("Dimsoxd", "No dim. lines outside (DIMSOXD)"),
            Variable("Dimtad", "Text pos. vert. (DIMTAD)"),
            Variable("Dimtdec", "Tol. precision (DIMTDEC)"),
            Variable("Dimtfac", "Tol. text scale factor (DIMTFAC)"),
            Variable("Dimtih", "Text inside align (DIMTIH)"),
            Variable("Dimtix", "Text inside (DIMTIX)"),
            Variable("Dimtm", "Tol. dev. lower (DIMTM)"),
            Variable("Dimtmove", "Fit: text movement (DIMTMOVE)"),
            Variable("Dimtofl", "Dim. line forced (DIMTOFL)"),
            Variable("Dimtoh", "Text outside align (DIMTOH)"),
            Variable("Dimtol", "Tol. deviation (DIMTOL)"),
            Variable("Dimtolj", "Tol. pos. vert. (DIMTOLJ)"),
            Variable("Dimtp", "Tol. dev. upper (DIMTP)"),
            Variable("Dimtsz", "Tick size (DIMTSZ)"),
            Variable("Dimtvp", "Text vertical position (DIMTVP)"),
            Variable("Dimtxsty", "Text Style (DIMTXSTY)"),
            Variable("Dimtxt", "Text height (DIMTXT)"),
            Variable("Dimtzin", "Tol. zero suppression (DIMTZIN)"),
            Variable("Dimupt", "User-positioned text (DIMUPT)"),
            Variable("Dimzin", "Zero suppression (DIMZIN)"),
        };

        private static KeyValuePair<string, string> Variable(string name, string words) =>
            new KeyValuePair<string, string>(name, words);

        private static void DimensionRows(List<Row> rows, DxfDimStyleTableRecord own, DxfDimStyleTableRecord standard)
        {
            bool mine = own.Annotative == DxfAnnotativeStates.True;
            bool theirs = standard.Annotative == DxfAnnotativeStates.True;

            if (mine || theirs)
            {
                rows.Add(Words("Annotative", YesNo(mine), YesNo(theirs)));
            }

            SortedDictionary<string, object> a = CadDimStyleEditor.Read(own);
            SortedDictionary<string, object> b = CadDimStyleEditor.Read(standard);

            foreach (KeyValuePair<string, string> variable in ComparedVariables)
            {
                if (!a.TryGetValue(variable.Key, out object x) || !b.TryGetValue(variable.Key, out object y))
                {
                    continue;
                }

                Row row = Words(variable.Value, DimensionText(x), DimensionText(y), true);

                if (x is double first && y is double second)
                {
                    row.Differs = !Close(first, second);
                }

                rows.Add(row);
            }
        }

        private static string DimensionText(object value)
        {
            switch (value)
            {
                case bool flag:
                    return flag ? "On" : "Off";
                case DxfColor color:
                    return ColorText(color);
                case DxfLineWeight weight:
                    return WeightText(weight);
                default:
                    return CadDimStyleEditor.Text(value);
            }
        }

        /// <summary>The ignore mark AutoCAD keeps on an object, in its extension dictionary.</summary>
        private static void Mark(DxfDatabase database, CadDwsProblem problem)
        {
            DxfSymbolTableRecord record = Record(database, problem.Kind, problem.Name);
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
        internal static DxfSymbolTableRecord Record(DxfDatabase database, CadDwsKind kind, string name)
        {
            switch (kind)
            {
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
