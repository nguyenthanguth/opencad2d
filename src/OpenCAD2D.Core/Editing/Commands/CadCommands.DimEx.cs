using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>DIMEX and DIMIM, the Express Tools commands: dimension styles written to a text file and read back.</summary>
    internal static partial class CadCommands
    {
        private const string DimFileHeader = "OpenCAD2D DIMSTYLE 1";

        /// <summary>
        /// DIMEX: the dimension styles named (* for all) and the text styles they use written to a .dim file, each as the
        /// pairs of group code and value a DIMSTYLE record has. The format is our own: AutoCAD 2021's .dim files are not read.
        /// </summary>
        private static IEnumerable<CadPrompt> DimEx(CadCommandContext c)
        {
            string offered = c.Document.HasFile ? Path.ChangeExtension(c.Document.FileName, ".dim") : "dimstyles.dim";
            yield return CadPrompt
                .ForString(CadTexts.Get("cmd.dim-ex.enter-export-file-name"), offered)
                .AllowingSpaces();
            string file = DimFileOf(c, offered);

            if (file == null)
            {
                yield break;
            }

            yield return CadPrompt
                .ForString(CadTexts.Get("cmd.dim-ex.enter-dimension-style-names-to-export"), "*")
                .AllowingSpaces();
            string typed = c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0 ? c.Input.Text : "*";
            List<DxfDimStyleTableRecord> styles = DimStylesNamed(c.Database, typed);

            if (styles.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.dim-ex.no-matching-dimension-styles"));
                yield break;
            }

            if (File.Exists(file))
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Format("cmd.dim-ex.exists-overwrite-it", file),
                    new[] { "Yes", "No" },
                    "No"
                );

                if (!c.Input.Is("Yes"))
                {
                    yield break;
                }
            }

            string failed = null;

            try
            {
                File.WriteAllText(file, DimStylesText(c.Database, styles), new UTF8Encoding(false));
            }
            catch (Exception e) when (IsFileFault(e))
            {
                failed = e.Message;
            }

            c.Write(failed ?? CadTexts.Format("cmd.dim-ex.dimension-style-s-exported-to", styles.Count, file));
        }

        /// <summary>
        /// DIMIM: the dimension styles of a .dim file that DIMEX wrote put into the drawing, one undo step. A style the
        /// drawing has is kept or overwritten as answered; its dimensions are drawn again where it is overwritten.
        /// </summary>
        private static IEnumerable<CadPrompt> DimIm(CadCommandContext c)
        {
            yield return CadPrompt.ForString(CadTexts.Get("cmd.dim-ex.enter-import-file-name")).AllowingSpaces();
            string file = DimFileOf(c, null);

            if (file == null)
            {
                yield break;
            }

            List<KeyValuePair<string, List<KeyValuePair<int, string>>>> records = null;
            string failed = File.Exists(file)
                ? CadTexts.Get("cmd.dim-ex.not-a-dimension-style-file-of")
                : CadTexts.Format("cmd.dim-ex.file-not-found", file);

            try
            {
                records = File.Exists(file) ? DimRecords(File.ReadAllLines(file)) : null;
            }
            catch (Exception e) when (IsFileFault(e))
            {
                failed = e.Message;
            }

            if (records == null)
            {
                c.Write(failed);
                yield break;
            }

            bool overwrite = false;

            if (records.Any(r => r.Key == "DIMSTYLE" && c.Database.DimStyleTable.Has(DimName(r.Value))))
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.dim-ex.dimension-styles-of-the-file-are"),
                    new[] { "Keep", "Overwrite" },
                    "Keep"
                );

                if (!c.Input.IsNone && !c.Input.Is("Keep") && !c.Input.Is("Overwrite"))
                {
                    yield break;
                }

                overwrite = c.Input.Is("Overwrite");
            }

            c.OpenUndoStep();
            ImportTextStyles(c, records.Where(r => r.Key == "STYLE").Select(r => r.Value).ToList());
            int imported = 0;

            foreach (KeyValuePair<string, List<KeyValuePair<int, string>>> record in records)
            {
                string name = record.Key == "DIMSTYLE" ? DimName(record.Value) : null;

                if (name == null || c.Database.DimStyleTable.Has(name) && !overwrite)
                {
                    continue;
                }

                Dictionary<string, object> values = DimValues(record.Value);
                CadEditResult result = c.Database.DimStyleTable.Has(name)
                    ? CadDimStyleEditor.Apply(c.Document, name, values)
                    : CadDimStyleEditor.AddNamed(c.Document, name, CadDimStyleEditor.Current(c.Database), values, true);

                if (result.Succeeded)
                {
                    imported++;
                }
                else
                {
                    c.Write(name + ": " + result.Message);
                }
            }

            c.Write(CadTexts.Format("cmd.dim-ex.dimension-style-s-imported", imported));
        }

        // What a file that cannot be read or written throws: a*b is not a name, a file may be held or refused.
        private static bool IsFileFault(Exception e) =>
            e is IOException
            || e is UnauthorizedAccessException
            || e is ArgumentException
            || e is NotSupportedException;

        // The file of the answer: the one offered for Enter, .dim given where there is no extension, beside the drawing
        // where it has no folder; null where there is none.
        private static string DimFileOf(CadCommandContext c, string offered)
        {
            string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;
            typed = typed.Length > 0 ? typed : offered ?? string.Empty;

            if (typed.Length == 0)
            {
                return null;
            }

            if (typed.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            {
                c.Write(CadTexts.Get("cmd.common.invalid-file-name"));
                return null;
            }

            typed = Path.HasExtension(typed) ? typed : typed + ".dim";

            if (!Path.IsPathRooted(typed) && c.Document.HasFile)
            {
                typed = Path.Combine(Path.GetDirectoryName(c.Document.FileName) ?? string.Empty, typed);
            }

            // Looked for and written only on a server that answers.
            return Unanswered(c, typed) ? null : typed;
        }

        private static List<DxfDimStyleTableRecord> DimStylesNamed(DxfDatabase database, string typed)
        {
            string[] names = typed.Split(',').Select(n => n.Trim()).Where(n => n.Length > 0).ToArray();
            return CadDimStyleEditor
                .Styles(database)
                .Where(s => names.Any(n => n == "*" || string.Equals(n, s.Name, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }

        private static string DimStylesText(DxfDatabase database, List<DxfDimStyleTableRecord> styles)
        {
            var text = new StringBuilder(DimFileHeader).Append('\n');

            void Pair(int code, string value) =>
                text.Append(code.ToString(CultureInfo.InvariantCulture)).Append('\n').Append(value).Append('\n');

            string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

            var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfDimStyleTableRecord style in styles)
            {
                if (
                    CadDimStyleEditor.Read(style).TryGetValue("Dimtxsty", out object used)
                    && used is string name
                    && database.TextStyleTable.Has(name)
                    && written.Add(name)
                )
                {
                    DxfTextStyleTableRecord words = database.TextStyleTable[name];
                    Pair(0, "STYLE");
                    Pair(2, words.Name);
                    Pair(3, words.FileName);
                    Pair(4, words.BigFontFileName);
                    Pair(40, Number(words.TextSize));
                    Pair(41, Number(words.XScale));
                    Pair(50, Number(words.ObliquingAngle));
                }
            }

            foreach (DxfDimStyleTableRecord style in styles)
            {
                SortedDictionary<string, object> values = CadDimStyleEditor.Read(style);
                Pair(0, "DIMSTYLE");
                Pair(2, style.Name);
                Pair(1070, style.Annotative == DxfAnnotativeStates.True ? "1" : "0");

                foreach (DxfDimVariable variable in DxfDimVariable.All.Concat(new[] { DxfDimVariable.Alignment }))
                {
                    if (!values.TryGetValue(variable.Name, out object value) || value == null)
                    {
                        continue;
                    }

                    Pair(variable.Code, variable.IsReference ? value.ToString() : variable.Write(value));
                }
            }

            return text.ToString();
        }

        // The records of the file, each its kind and its pairs; null for a file that is not one of ours.
        private static List<KeyValuePair<string, List<KeyValuePair<int, string>>>> DimRecords(string[] lines)
        {
            if (lines.Length == 0 || lines[0].Trim() != DimFileHeader)
            {
                return null;
            }

            var records = new List<KeyValuePair<string, List<KeyValuePair<int, string>>>>();

            for (int i = 1; i + 1 < lines.Length; i += 2)
            {
                if (!int.TryParse(lines[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int code))
                {
                    return null;
                }

                if (code == 0)
                {
                    records.Add(
                        new KeyValuePair<string, List<KeyValuePair<int, string>>>(
                            lines[i + 1].Trim(),
                            new List<KeyValuePair<int, string>>()
                        )
                    );
                }
                else if (records.Count > 0)
                {
                    records[records.Count - 1].Value.Add(new KeyValuePair<int, string>(code, lines[i + 1]));
                }
            }

            return records;
        }

        private static string DimName(List<KeyValuePair<int, string>> pairs) =>
            pairs.FirstOrDefault(p => p.Key == 2).Value ?? string.Empty;

        private static Dictionary<string, object> DimValues(List<KeyValuePair<int, string>> pairs)
        {
            var values = new Dictionary<string, object>(StringComparer.Ordinal);

            foreach (KeyValuePair<int, string> pair in pairs)
            {
                if (pair.Key == 1070)
                {
                    values[CadDimStyleEditor.AnnotativeKey] = pair.Value == "1";
                    continue;
                }

                DxfDimVariable variable = DxfDimVariable
                    .All.Concat(new[] { DxfDimVariable.Alignment })
                    .FirstOrDefault(v => v.Code == pair.Key);

                if (variable != null)
                {
                    values[variable.Name] = variable.IsReference ? pair.Value : variable.Read(pair.Value);
                }
            }

            return values;
        }

        // The text styles of the file the drawing has not, added; the drawing's own are kept.
        private static void ImportTextStyles(CadCommandContext c, List<List<KeyValuePair<int, string>>> styles)
        {
            List<List<KeyValuePair<int, string>>> missing = styles
                .Where(s => DimName(s).Length > 0 && !c.Database.TextStyleTable.Has(DimName(s)))
                .ToList();

            if (missing.Count == 0)
            {
                return;
            }

            c.Apply(
                missing
                    .Select(s => new CadEditRecord(
                        CadEditRecordKind.TableChanged,
                        null,
                        "New text style", // not translated: the name of an edit, read by programs
                        null,
                        DimName(s)
                    ))
                    .ToList(),
                scope =>
                {
                    foreach (List<KeyValuePair<int, string>> pairs in missing)
                    {
                        string Text(int code) => pairs.FirstOrDefault(p => p.Key == code).Value ?? string.Empty;

                        double Number(int code, double fallback) =>
                            double.TryParse(
                                Text(code),
                                NumberStyles.Float,
                                CultureInfo.InvariantCulture,
                                out double value
                            )
                                ? value
                                : fallback;

                        scope.Database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = DimName(pairs) });
                        DxfTextStyleTableRecord made = scope.Database.TextStyleTable[DimName(pairs)];
                        made.FileName = Text(3);
                        made.BigFontFileName = Text(4);
                        made.TextSize = Number(40, 0.0);
                        made.XScale = Number(41, 1.0);
                        made.ObliquingAngle = Number(50, 0.0);
                    }
                }
            );
        }
    }
}
