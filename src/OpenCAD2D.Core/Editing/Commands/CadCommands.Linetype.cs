using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The linetype commands, in AutoCAD's words: LINETYPE (the Linetype Manager of the window, or -LINETYPE where there is
    /// none), -LINETYPE with ?, Create, Load and Set, CELTYPE, LTSCALE and CELTSCALE.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>LINETYPE: the window's Linetype Manager; with no window, the prompts of -LINETYPE.</summary>
        private static IEnumerable<CadPrompt> Linetype(CadCommandContext c) =>
            c.Session.Request("LINETYPE", c.Document) ? Array.Empty<CadPrompt>() : LinetypeTyped(c);

        /// <summary>
        /// -LINETYPE: "Enter an option [?/Create/Load/Set]:" until Enter. ? lists a file's linetypes; Create appends one typed
        /// to a file, as AutoCAD does, and does not load it; Load loads linetypes of a file by name, wildcards taken, as one undo
        /// step; Set makes a loaded one current ($CELTYPE).
        /// </summary>
        private static IEnumerable<CadPrompt> LinetypeTyped(CadCommandContext c)
        {
            c.Write(CadTexts.Format("cmd.linetype.current-line-type", c.Database.Celtype));

            while (true)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.common.enter-an-option"),
                    new[] { "?", "Create", "Load", "Set" }
                );
                IEnumerable<CadPrompt> option;

                if (c.Input.Is("?"))
                {
                    option = LinetypeList(c);
                }
                else if (c.Input.Is("Create"))
                {
                    option = LinetypeCreate(c);
                }
                else if (c.Input.Is("Load"))
                {
                    option = LinetypeLoad(c);
                }
                else if (c.Input.Is("Set"))
                {
                    option = LinetypeSet(
                        c,
                        CadTexts.Prompt("cmd.linetype.specify-linetype-name-or", "[?]", null),
                        fromCommand: true
                    );
                }
                else
                {
                    yield break;
                }

                foreach (CadPrompt prompt in option)
                {
                    yield return prompt;
                }
            }
        }

        /// <summary>-LINETYPE ?: the linetypes of a file listed, name and description.</summary>
        private static IEnumerable<CadPrompt> LinetypeList(CadCommandContext c)
        {
            string offered = CadSupportFiles.DefaultLinetypeFile(c.Document);
            yield return CadPrompt.ForString(
                CadTexts.Get("cmd.linetype.enter-name-of-linetype-file-to"),
                Path.GetFileName(offered)
            );
            IReadOnlyList<CadLinetypeDefinition> linetypes = LinetypeFile(
                c,
                c.Input.Kind == CadInputKind.Text ? c.Input.Text : offered,
                out string path
            );

            if (linetypes == null)
            {
                yield break;
            }

            c.Write(CadTexts.Format("cmd.linetype.linetypes-defined-in-file", path));
            c.Write(string.Empty);
            c.Write(CadTexts.Format("cmd.linetype.name-description", new string(' ', 6)));
            c.Write("---------------- -------------------");

            foreach (CadLinetypeDefinition linetype in linetypes)
            {
                WriteLinetypeTableRow(c, linetype.Name, linetype.Fault ?? linetype.Description);
            }
        }

        private static void WriteLinetypeTableRow(CadCommandContext c, string name, string description) =>
            c.Write(("\"" + name + "\"").PadRight(16) + " " + (description ?? string.Empty));

        /// <summary>
        /// -LINETYPE Create: a name, the file to create or append to, a description and the pattern (<c>A,6,-1.5</c> or
        /// <c>6,-1.5</c>), saved to the file as AutoCAD writes a .lin, "New linetype definition saved to file."; a name
        /// already in an existing file asks "Overwrite? &lt;N&gt;".
        /// </summary>
        private static IEnumerable<CadPrompt> LinetypeCreate(CadCommandContext c)
        {
            while (true)
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.linetype.enter-name-of-linetype-to-create"));
                string name = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

                if (name.Length == 0 || name.IndexOfAny("<>/\\\":;?*|,=`".ToCharArray()) >= 0)
                {
                    if (name.Length > 0)
                    {
                        c.Write(CadTexts.Get("cmd.common.invalid-linetype-name"));
                    }

                    yield break;
                }

                string folder = c.Document.DrawingFolder;
                string offered = folder == null ? null : Path.Combine(folder, "user.lin");
                yield return CadPrompt.ForString(
                    CadTexts.Get("cmd.linetype.enter-linetype-file-name-for-new"),
                    offered
                );
                string file = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : offered;

                if (string.IsNullOrEmpty(file))
                {
                    yield break;
                }

                if (!IsUsablePathText(file))
                {
                    c.Write(CadTexts.Format("cmd.linetype.cannot-read-linetype-file-invalid-file", file));
                    yield break;
                }

                file = WithDefaultExtension(file, ".lin", ".lin");
                string resolved = folder != null ? CadDataSource.Resolve(file, folder) : file;

                if (resolved == null || !TryFullPath(resolved, out _))
                {
                    c.Write(CadTexts.Format("cmd.linetype.cannot-read-linetype-file-invalid-file", file));
                    yield break;
                }

                file = resolved;

                if (Unanswered(c, file))
                {
                    yield break;
                }

                bool exists = File.Exists(file);
                bool overwrite = false;

                if (!exists)
                {
                    c.Write(CadTexts.Get("cmd.linetype.creating-new-file"));
                }
                else
                {
                    bool expertOverwrite = ExpertAtLeast(c, 3);

                    if (!expertOverwrite)
                    {
                        c.Write(CadTexts.Get("cmd.linetype.wait-checking-if-linetype-already-defined"));
                    }

                    IReadOnlyList<CadLinetypeDefinition> there = null;

                    try
                    {
                        there = CadLinetypeFile.Read(file);
                    }
                    catch (Exception e)
                        when (e is IOException
                            || e is UnauthorizedAccessException
                            || e is ArgumentException
                            || e is NotSupportedException
                        )
                    {
                        c.Write(CadTexts.Format("cmd.linetype.cannot-read-linetype-file", file, e.Message));
                    }

                    if (there == null)
                    {
                        yield break;
                    }

                    CadLinetypeDefinition existing = there.FirstOrDefault(l =>
                        string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)
                    );

                    if (existing != null)
                    {
                        if (expertOverwrite)
                        {
                            c.Write(CadTexts.Get("cmd.linetype.overwriting-existing-definition"));
                        }
                        else
                        {
                            c.Write(CadTexts.Format("cmd.linetype.already-exists-in-this-file-current", existing.Name));

                            foreach (string line in existing.ToString().Split('\n'))
                            {
                                c.Write("   " + line.TrimEnd('\r'));
                            }

                            yield return ConfirmYesNo(CadTexts.Get("cmd.linetype.overwrite"), "N");

                            if (!c.Input.Is("Yes"))
                            {
                                continue;
                            }
                        }

                        overwrite = true;
                    }
                }

                yield return CadPrompt.ForString(CadTexts.Get("cmd.linetype.descriptive-text")).AllowingSpaces();
                string description = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;
                yield return CadPrompt
                    .ForString(CadTexts.Get("cmd.linetype.enter-linetype-pattern-on-next-line"), "A,")
                    .AllowingSpaces();
                CadLinetypeDefinition linetype = CadLinetypeFile.ParsePattern(
                    name,
                    description,
                    c.Input.Kind == CadInputKind.Text ? c.Input.Text : string.Empty
                );

                if (linetype.Fault != null)
                {
                    c.Write(linetype.Fault);
                    yield break;
                }

                string written = null;
                string entry = linetype.ToString().Replace("\n", "\r\n") + "\r\n";

                try
                {
                    if (overwrite)
                    {
                        File.WriteAllText(
                            file,
                            ReplaceLinetypeEntry(File.ReadAllText(file), name, entry),
                            new UTF8Encoding(false)
                        );
                    }
                    else
                    {
                        string start =
                            exists
                            && new FileInfo(file).Length > 0
                            && !File.ReadAllText(file).EndsWith("\n", StringComparison.Ordinal)
                                ? "\r\n"
                                : string.Empty;
                        File.AppendAllText(file, start + entry, new UTF8Encoding(false));
                    }

                    written = file;
                }
                catch (Exception e)
                    when (e is IOException
                        || e is UnauthorizedAccessException
                        || e is ArgumentException
                        || e is NotSupportedException
                    )
                {
                    c.Write(CadTexts.Format("cmd.linetype.cannot-write-linetype-file", file, e.Message));
                }

                if (written != null)
                {
                    c.Write(CadTexts.Get("cmd.linetype.new-linetype-definition-saved-to-file"));
                }

                yield break;
            }
        }

        /// <summary>Replaces the existing <c>*NAME,...</c> header and its pattern line(s) in a .lin file's text.</summary>
        private static string ReplaceLinetypeEntry(string content, string name, string replacement)
        {
            string[] lines = content.Replace("\r\n", "\n").Split('\n');
            var output = new StringBuilder(content.Length + replacement.Length);
            bool skipping = false;
            bool replaced = false;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                string trimmed = line.TrimStart();

                if (trimmed.StartsWith("*", StringComparison.Ordinal))
                {
                    int comma = trimmed.IndexOf(',');
                    string entryName = (comma >= 0 ? trimmed.Substring(1, comma - 1) : trimmed.Substring(1)).Trim();

                    if (string.Equals(entryName, name, StringComparison.OrdinalIgnoreCase))
                    {
                        skipping = true;

                        if (!replaced)
                        {
                            output.Append(replacement);
                            replaced = true;
                        }

                        continue;
                    }

                    skipping = false;
                }
                else if (skipping)
                {
                    if (trimmed.StartsWith(";", StringComparison.Ordinal) || trimmed.Length == 0)
                    {
                        skipping = false;
                    }
                    else
                    {
                        continue;
                    }
                }

                if (i == lines.Length - 1 && line.Length == 0)
                {
                    continue;
                }

                output.Append(line).Append("\r\n");
            }

            if (!replaced)
            {
                output.Append(replacement);
            }

            return output.ToString();
        }

        /// <summary>-LINETYPE Load: names (parted by commas, wildcards taken) loaded or reloaded from a file as one undo step, each said.</summary>
        private static IEnumerable<CadPrompt> LinetypeLoad(CadCommandContext c)
        {
            yield return CadPrompt.ForString(CadTexts.Get("cmd.linetype.enter-linetype-s-to-load"));
            string names = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

            if (names.Length == 0)
            {
                yield break;
            }

            string offered = CadSupportFiles.DefaultLinetypeFile(c.Document);
            yield return CadPrompt.ForString(
                CadTexts.Get("cmd.linetype.enter-name-of-linetype-file-to-2"),
                Path.GetFileName(offered)
            );
            IReadOnlyList<CadLinetypeDefinition> linetypes = LinetypeFile(
                c,
                c.Input.Kind == CadInputKind.Text ? c.Input.Text : offered,
                out string path
            );

            if (linetypes == null)
            {
                yield break;
            }

            List<string> patterns = names.Split(',').Select(n => n.Trim()).Where(n => n.Length > 0).ToList();
            List<CadLinetypeDefinition> wanted = linetypes
                .Where(l => patterns.Any(p => CadWildcard.IsMatch(l.Name, p, true)))
                .ToList();

            if (wanted.Count == 0)
            {
                c.Write(CadTexts.Format("cmd.linetype.no-matching-linetypes-found-in-file", path));
                yield break;
            }

            var selected = new List<CadLinetypeDefinition>();
            var reloadNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (CadLinetypeDefinition linetype in wanted)
            {
                if (c.Database.LinetypeTable.Has(linetype.Name) && !CadLinetypes.IsKept(linetype.Name))
                {
                    if (ExpertAtLeast(c, 3))
                    {
                        reloadNames.Add(linetype.Name);
                        selected.Add(linetype);
                    }
                    else
                    {
                        yield return ConfirmYesNo(
                            CadTexts.Format("cmd.linetype.linetype-is-already-loaded-reload-it", linetype.Name),
                            "Y"
                        );

                        if (c.Input.Is("Yes") || c.Input.IsNone)
                        {
                            reloadNames.Add(linetype.Name);
                            selected.Add(linetype);
                        }
                    }
                }
                else
                {
                    selected.Add(linetype);
                }
            }

            if (selected.Count == 0)
            {
                yield break;
            }

            c.OpenUndoStep();
            CadLinetypeLoad load = CadLinetypes.LoadOrReload(
                c.Document,
                selected,
                path,
                reloadNames,
                c.Command.Name,
                out IReadOnlyList<string> reloaded
            );
            Say(c, load, reloaded);
        }

        /// <summary>
        /// -LINETYPE Set and CELTYPE: the linetype new objects take ($CELTYPE): ByLayer, ByBlock or one loaded, as one undo step;
        /// ? in -LINETYPE Set asks a wildcard pattern, lists loaded linetypes in AutoCAD's Name/Description table, and returns to
        /// the option prompt; one not loaded is refused with AutoCAD's two-line message.
        /// </summary>
        private static IEnumerable<CadPrompt> LinetypeSet(CadCommandContext c, string message, bool fromCommand = false)
        {
            while (true)
            {
                string old = c.Database.Celtype;
                yield return CadPrompt.ForString(message, old);

                if (c.Input.Kind != CadInputKind.Text)
                {
                    yield break;
                }

                string typed = c.Input.Text.Trim().Trim('"');

                if (typed == "?")
                {
                    if (!fromCommand)
                    {
                        c.Write(
                            CadTexts.Format(
                                "cmd.linetype.loaded-linetypes",
                                string.Join(", ", CadLinetypes.Names(c.Database))
                            )
                        );
                        continue;
                    }

                    yield return CadPrompt.ForString(CadTexts.Get("cmd.linetype.enter-linetype-name-s-to-list"), "*");
                    string pattern =
                        c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0 ? c.Input.Text.Trim() : "*";
                    c.Write(CadTexts.Get("cmd.linetype.bylayer-byblock-or-one-of-these"));
                    c.Write(string.Empty);
                    c.Write(CadTexts.Format("cmd.linetype.name-description", new string(' ', 6)));
                    c.Write("---------------- ------------------");

                    foreach (
                        DxfLinetypeTableRecord record in c
                            .Database.LinetypeTable.Where(l =>
                                !string.Equals(l.Name, "ByLayer", StringComparison.OrdinalIgnoreCase)
                                && !string.Equals(l.Name, "ByBlock", StringComparison.OrdinalIgnoreCase)
                                && CadWildcard.IsMatch(l.Name, pattern, true)
                            )
                            .OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase)
                            .ThenBy(l => l.Name, StringComparer.Ordinal)
                    )
                    {
                        string description =
                            string.IsNullOrEmpty(record.Comments)
                            && string.Equals(record.Name, "Continuous", StringComparison.OrdinalIgnoreCase)
                                ? CadTexts.Get("cmd.linetype.solid-line")
                                : (record.Comments ?? string.Empty);
                        WriteLinetypeTableRow(c, record.Name, description);
                    }

                    yield break;
                }

                string name =
                    string.Equals(typed, "ByLayer", StringComparison.OrdinalIgnoreCase) ? "ByLayer"
                    : string.Equals(typed, "ByBlock", StringComparison.OrdinalIgnoreCase) ? "ByBlock"
                    : c
                        .Database.LinetypeTable.Select(l => l.Name)
                        .FirstOrDefault(n => string.Equals(n, typed, StringComparison.OrdinalIgnoreCase));

                // -LINETYPE takes no name with a | typed; CELTYPE takes one of the drawing's own (AutoCAD 2021).
                bool refused =
                    name != null
                    && IsOfReference(name)
                    && (
                        fromCommand
                        || (c.Database.LinetypeTable.Has(name) && c.Database.LinetypeTable[name].IsDependent)
                    );

                if (refused)
                {
                    c.Write(
                        fromCommand
                            ? CadTexts.Get("cmd.common.invalid-linetype-name")
                            : CadTexts.Get("cmd.linetype.cannot-set-celtype-to-that-value")
                    );
                    yield break;
                }

                if (name == null && fromCommand)
                {
                    c.OpenUndoStep();
                    name = FindOrLoadLinetype(c, typed, reportMissing: false);
                }

                if (name == null)
                {
                    if (fromCommand)
                    {
                        string file = Path.GetFileName(CadSupportFiles.DefaultLinetypeFile(c.Document));
                        c.Write(CadTexts.Format("cmd.linetype.linetype-not-found-in", typed, file));
                        c.Write(CadTexts.Get("cmd.linetype.you-can-use-the-load-option"));
                    }
                    else
                    {
                        c.Write(CadTexts.Format("cmd.linetype.linetype-not-found-use-the-load", typed));
                    }

                    yield break;
                }

                c.Session.IsVariableGiven = string.Equals(name, old, StringComparison.OrdinalIgnoreCase);
                SetCurrentLinetype(c, name);
                yield break;
            }
        }

        /// <summary>CELTYPE: the linetype new objects take, asked as AutoCAD asks a variable.</summary>
        private static IEnumerable<CadPrompt> CurrentLinetype(CadCommandContext c) =>
            LinetypeSet(c, CadTexts.Get("cmd.linetype.enter-new-value-for-celtype"));

        /// <summary>LTSCALE: the scale of every linetype of the drawing ($LTSCALE), above nought; re-asks on invalid input; every space drawn again.</summary>
        private static IEnumerable<CadPrompt> LinetypeScale(CadCommandContext c)
        {
            double old = c.Database.Ltscale;

            while (true)
            {
                yield return CadPrompt
                    .ForDistance(CadTexts.Get("cmd.linetype.enter-new-linetype-scale-factor"), null, null, Length(old))
                    .Refusing(CadTexts.Get("cmd.common.requires-numeric-value"));

                if (c.Input.IsNone)
                {
                    yield break;
                }

                if (!ScaleTyped(c, old, out double scale))
                {
                    continue;
                }

                c.Session.IsVariableGiven = scale == old;

                if (scale != old)
                {
                    CadEditResult result = c.Apply(
                        new[]
                        {
                            new CadEditRecord(
                                CadEditRecordKind.SettingChanged,
                                null,
                                "$LTSCALE",
                                Values(old),
                                Values(scale)
                            ),
                        },
                        s => s.Database.Ltscale = scale
                    );

                    if (result.Succeeded)
                    {
                        c.Write(CadTexts.Get("cmd.common.regenerating"));
                    }
                }

                yield break;
            }
        }

        /// <summary>Makes a linetype current ($CELTYPE) as one undo step, where it is another than the current.</summary>
        internal static void SetCurrentLinetype(CadCommandContext c, string name)
        {
            string old = c.Database.Celtype;

            if (!string.Equals(old, name, StringComparison.Ordinal))
            {
                c.Apply(new[] { new CadEditRecord(CadEditRecordKind.SettingChanged, null, "$CELTYPE", old, name) }, s =>
                    s.Database.Celtype = name
                );
            }
        }

        /// <summary>A scale typed: Enter keeps the old one; one not above nought refused, "Value must be positive and nonzero.".</summary>
        private static bool ScaleTyped(CadCommandContext c, double old, out double scale)
        {
            scale = old;

            if (c.Input.Kind != CadInputKind.Number)
            {
                return false;
            }

            if (!(c.Input.Number > 0.0) || double.IsInfinity(c.Input.Number))
            {
                c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                return false;
            }

            scale = c.Input.Number;
            return true;
        }

        /// <summary>
        /// The linetypes of a file named on the command line: the presenter's own set, or a file found on the support path, or
        /// the set under the name of AutoCAD's acad.lin or acadiso.lin; null, said, where none is.
        /// </summary>
        private static IReadOnlyList<CadLinetypeDefinition> LinetypeFile(
            CadCommandContext c,
            string typed,
            out string path
        )
        {
            string name = (typed ?? string.Empty).Trim().Trim('"');
            path = null;

            // The presenter's own set by its name, with or without .lin.
            if (CadLinetypeFile.IsBuiltInName(name) || CadLinetypeFile.IsBuiltInName(name + ".lin"))
            {
                path = CadLinetypeFile.BuiltInName;
                return CadLinetypeFile.BuiltIn;
            }

            if (!IsUsablePathText(name))
            {
                c.Write(CadTexts.Format("cmd.common.file-not-found", name));
                return null;
            }

            path = CadSupportFiles.Find(c.Document, WithDefaultExtension(name, ".lin", ".lin"));

            if (path == null)
            {
                IReadOnlyList<CadLinetypeDefinition> standIn = CadLinetypeFile.StandInFor(name, out path);

                if (standIn == null)
                {
                    c.Write(CadTexts.Format("cmd.common.file-not-found", name));
                    string silent = CadShareProbe.Shared.Silence(
                        new[] { name }.Concat(c.Document.SupportFolders).Where(Path.IsPathRooted).ToArray()
                    );

                    if (silent != null)
                    {
                        c.Write(silent);
                    }
                }

                return standIn;
            }

            try
            {
                return CadLinetypeFile.Read(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                c.Write(CadTexts.Format("cmd.linetype.cannot-read-linetype-file", path, e.Message));
                return null;
            }
        }

        /// <summary>Says what a load came to, as AutoCAD says it: each loaded, each reloaded, each already loaded, each refused.</summary>
        private static void Say(CadCommandContext c, CadLinetypeLoad load, IReadOnlyList<string> reloaded = null)
        {
            foreach (string name in load.Loaded)
            {
                c.Write(CadTexts.Format("cmd.linetype.linetype-loaded", name));
            }

            if (reloaded != null)
            {
                foreach (string name in reloaded)
                {
                    c.Write(CadTexts.Format("cmd.linetype.linetype-reloaded", name));
                }
            }

            foreach (string name in load.Present)
            {
                c.Write(CadTexts.Format("cmd.linetype.linetype-is-already-loaded", name));
            }

            foreach (string fault in load.Refused)
            {
                c.Write(fault);
            }

            if (!load.Result.Succeeded && load.Result.Message != null)
            {
                c.Write(load.Result.Message);
            }
        }

        private static string Count(int count, string one, string many) =>
            count.ToString(CultureInfo.InvariantCulture) + " " + (count == 1 ? one : many);
    }
}
