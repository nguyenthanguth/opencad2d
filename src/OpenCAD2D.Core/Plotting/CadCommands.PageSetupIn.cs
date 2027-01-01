using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// PSETUPIN and -PSETUPIN, as AutoCAD 2021 asks and answers them: imports user-defined named page setups
    /// (<c>ACAD_PLOTSETTINGS</c>) from another DWG, DWT or DXF drawing, listing them on <c>?</c>, matching comma-separated
    /// wildcards (<c>*</c>, <c>ISO A4*</c>), and asking <c>Page setup "&lt;name&gt;" already exists. Redefine it? [Yes/No] &lt;N&gt;:</c>
    /// before replacing any taken name.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// PSETUPIN: hands the window a <c>PSETUPIN</c> request when <c>FILEDIA</c> is 1, falling back to
        /// <see cref="PageSetupInTyped"/> when <c>FILEDIA</c> is 0 or no window handles it.
        /// </summary>
        private static IEnumerable<CadPrompt> PageSetupInDialog(CadCommandContext c)
        {
            if (c.Session.FileDialogs && c.Session.Request("PSETUPIN", c.Document, null))
            {
                yield break;
            }

            foreach (CadPrompt prompt in PageSetupInTyped(c))
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// -PSETUPIN: <c>Enter file name:</c> (blank repeats with <c>Filename cannot be blank</c>; missing file writes
        /// <c>"&lt;leaf&gt;": Can't find file.</c> with default <c>.dwg</c> extension and ends), then
        /// <c>Enter user defined page setup(s) to import or [?]:</c> (<c>?</c> lists <c>User defined page setup(s) in drawing:</c>,
        /// comma-separated wildcards match case-insensitively, duplicates prompt <c>Redefine it? [Yes/No] &lt;N&gt;:</c> with
        /// <c>Yes or No, please.</c> on bad input), and writes the accepted setups via
        /// <see cref="CadPlotSettings.ImportPageSetups(CadDocument, DxfDatabase, IEnumerable{string}, bool)"/>.
        /// </summary>
        private static IEnumerable<CadPrompt> PageSetupInTyped(CadCommandContext c)
        {
            string file;

            while (true)
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.common.enter-file-name")).AllowingSpaces();
                string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;

                if (typed.Length == 0)
                {
                    c.Write(CadTexts.Get("cmd.page-setup-in.filename-cannot-be-blank"));
                    continue;
                }

                if (!IsUsablePathText(typed))
                {
                    c.Write(CadTexts.Format("cmd.page-setup-in.invalid-file-name", typed));
                    yield break;
                }

                file = ResolvePageSetupFile(c, typed);

                if (file == null)
                {
                    string leaf = SafeLeafName(WithDefaultExtension(typed, ".dwg", ".dwg", ".dwt", ".dxf"));
                    c.Write(CadTexts.Format("cmd.common.file-not-found", leaf));
                    yield break;
                }

                break;
            }

            DxfDatabase source;

            try
            {
                source = CadDrawingFile.Open(file);
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is FormatException
                    || exception is NotSupportedException
                )
            {
                c.Write(CadTexts.Format("cmd.common.cannot-read", file, exception.Message));
                yield break;
            }

            IReadOnlyList<string> available = CadPlotSettings.PageSetupNames(source);
            List<string> matched;

            while (true)
            {
                yield return CadPrompt
                    .ForString(CadTexts.Prompt("cmd.page-setup-in.enter-user-defined-page-setup-s", "[?]", null))
                    .AllowingSpaces();
                string names = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

                if (names.Length == 0)
                {
                    yield break;
                }

                if (names == "?")
                {
                    c.Write(CadTexts.Get("cmd.page-setup-in.user-defined-page-setup-s-in"));

                    foreach (string name in available)
                    {
                        c.Write(name);
                    }

                    continue;
                }

                matched = available.Where(name => CadWildcard.IsMatch(name, names, true)).ToList();

                if (matched.Count > 0)
                {
                    break;
                }

                c.Write(CadTexts.Line("cmd.page-setup-in.the-specified-page-setup-s-were", file));
            }

            var existing = new HashSet<string>(
                CadPlotSettings.PageSetupNames(c.Document),
                StringComparer.OrdinalIgnoreCase
            );
            var toImport = new List<string>(matched.Count);

            foreach (string name in matched)
            {
                if (existing.Contains(name))
                {
                    yield return CadPrompt
                        .ForKeyword(
                            CadTexts.Format("cmd.page-setup-in.page-setup-already-exists-redefine-it", name),
                            PlotYesNo,
                            "N"
                        )
                        .Refusing(CadTexts.Get("cmd.common.yes-or-no"));

                    if (!c.Input.Is("Yes"))
                    {
                        continue;
                    }
                }

                toImport.Add(name);
            }

            if (toImport.Count == 0)
            {
                yield break;
            }

            CadEditResult result = CadPlotSettings.ImportPageSetups(c.Document, source, toImport, true);

            if (!result.Succeeded)
            {
                c.Write(result.Message);
            }
        }

        /// <summary>
        /// Resolves a drawing path typed at <c>-PSETUPIN</c>: as typed, else relative to the drawing's folder, giving a
        /// bare name <c>.dwg</c> (matching AutoCAD 2021); null where no such file exists.
        /// </summary>
        private static string ResolvePageSetupFile(CadCommandContext c, string typed)
        {
            string name = WithDefaultExtension(typed, ".dwg", ".dwg", ".dwt", ".dxf");

            try
            {
                if (FileThere(c, name))
                {
                    return Path.GetFullPath(name);
                }

                string folder = c.Document.DrawingFolder;

                if (!Path.IsPathRooted(name) && !string.IsNullOrEmpty(folder))
                {
                    string inFolder = Path.Combine(folder, name);
                    return FileThere(c, inFolder) ? Path.GetFullPath(inFolder) : null;
                }
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                return null;
            }

            return null;
        }
    }
}
