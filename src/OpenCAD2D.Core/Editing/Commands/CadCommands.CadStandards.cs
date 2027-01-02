using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace OpenCAD2D
{
    /// <summary>
    /// STANDARDS and CHECKSTANDARDS, AutoCAD 2021's CAD standards: the standards files (.dws) a drawing is checked against, and
    /// the check with its fixes. Both are windows; -STANDARDS and -CHECKSTANDARDS are their command line forms, for scripts and
    /// AutoLISP, and for a session with no window.
    /// </summary>
    internal static partial class CadCommands
    {
        private static void AddCadStandardsTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("STANDARDS", Standards));
            registry.Add(new CadCommand("-STANDARDS", StandardsTyped));
            registry.Add(new CadCommand("CHECKSTANDARDS", CheckStandards));
            registry.Add(new CadCommand("-CHECKSTANDARDS", CheckStandardsTyped));
        }

        private static IEnumerable<CadPrompt> Standards(CadCommandContext c)
        {
            var request = new CadStandardsConfigureRequest(c.Document);
            c.OpenUndoStep();

            if (!c.Session.Request("STANDARDS", c.Document, request))
            {
                c.Write(CadTexts.Get("cmd.standards.standards-is-the-configure-standards-dialog"));
                yield break;
            }

            if (request.Action != CadDialogAction.Ok)
            {
                yield break;
            }

            CadEditResult result = request.Apply();

            if (!result.Succeeded)
            {
                c.Write(result.Message);
            }
            else if (request.CheckNext)
            {
                RunCheckStandards(c);
            }
        }

        private static IEnumerable<CadPrompt> CheckStandards(CadCommandContext c)
        {
            c.OpenUndoStep();
            RunCheckStandards(c);
            yield break;
        }

        private static void RunCheckStandards(CadCommandContext c)
        {
            var request = new CadCheckStandardsRequest(c.Document);

            if (!c.Session.Request("CHECKSTANDARDS", c.Document, request))
            {
                c.Write(CadTexts.Get("cmd.standards.checkstandards-is-the-check-standards-dialog"));
            }
        }

        private static IEnumerable<CadPrompt> StandardsTyped(CadCommandContext c)
        {
            while (true)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.common.enter-an-option"),
                    new[] { "?", "Add", "Remove", "Up", "Down" }
                );

                if (c.Input.Kind != CadInputKind.Keyword)
                {
                    yield break;
                }

                string option = c.Input.Text;
                var request = new CadStandardsConfigureRequest(c.Document);

                if (option == "?")
                {
                    ListStandards(c);
                    continue;
                }

                if (option == "Add")
                {
                    yield return CadPrompt
                        .ForString(CadTexts.Get("cmd.standards.enter-path-of-standards-file"))
                        .AllowingSpaces();
                    string path = c.Input.Text?.Trim().Trim('"');

                    if (string.IsNullOrEmpty(path))
                    {
                        continue;
                    }

                    if (CadDrawingFile.IsStandardsName(path) && CadDwsCheck.Resolve(c.Document, path) == null)
                    {
                        c.Write(CadTexts.Format("cmd.standards.file-not-found", path));
                        continue;
                    }

                    if (request.Add(new[] { path }) == 0)
                    {
                        c.Write(request.Message);
                        continue;
                    }
                }
                else
                {
                    yield return CadPrompt
                        .ForString(CadTexts.Get("cmd.standards.enter-number-or-name-of-standards"))
                        .AllowingSpaces();
                    int index = StandardsIndex(request.Paths, c.Input.Text);

                    if (index < 0)
                    {
                        c.Write(CadTexts.Get("cmd.standards.no-standards-file-of-that-number"));
                        continue;
                    }

                    if (option == "Remove")
                    {
                        request.Remove(index);
                    }
                    else
                    {
                        request.Move(index, option == "Up" ? -1 : 1);
                    }
                }

                CadEditResult result = request.Apply();

                if (!result.Succeeded)
                {
                    c.Write(result.Message);
                }
            }
        }

        // The file a typed number (from 1), name with or without its extension, or whole path names; -1 for none.
        private static int StandardsIndex(IReadOnlyList<string> paths, string text)
        {
            string typed = (text ?? string.Empty).Trim().Trim('"');

            if (int.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out int number))
            {
                return number >= 1 && number <= paths.Count ? number - 1 : -1;
            }

            for (int i = 0; i < paths.Count; i++)
            {
                if (
                    string.Equals(paths[i], typed, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(Path.GetFileName(paths[i]), typed, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(
                        Path.GetFileNameWithoutExtension(paths[i]),
                        typed,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    return i;
                }
            }

            return -1;
        }

        private static void ListStandards(CadCommandContext c)
        {
            IReadOnlyList<CadDwsFile> files = CadDwsCheck.Files(c.Document);

            if (files.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.standards.there-are-no-standards-files-associated"));
                return;
            }

            for (int i = 0; i < files.Count; i++)
            {
                string number = (i + 1).ToString(CultureInfo.InvariantCulture);
                c.Write(
                    files[i].Found
                        ? number + ". " + files[i].Path
                        : CadTexts.Format("cmd.cad-standards.file-not-found-item", number, files[i].Path)
                );
            }
        }

        private static IEnumerable<CadPrompt> CheckStandardsTyped(CadCommandContext c)
        {
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.common.enter-an-option"),
                new[] { "Report", "Fix", "All", "Ignore" },
                "Report"
            );
            string option = c.Input.Kind == CadInputKind.Keyword ? c.Input.Text : "Report";

            if (CadDwsCheck.Paths(c.Document.Database).Count == 0)
            {
                c.Write(CadTexts.Get("cmd.standards.there-are-no-standards-files-associated"));
                yield break;
            }

            c.OpenUndoStep();

            if (option == "Report")
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.standards.enter-report-format"),
                    new[] { "Text", "Json" },
                    "Text"
                );
                bool json = c.Input.Kind == CadInputKind.Keyword && c.Input.Text == "Json";
                yield return CadPrompt
                    .ForString(CadTexts.Prompt("cmd.standards.enter-report-file-name-or", null, "<screen>"))
                    .AllowingSpaces();
                string file = c.Input.Text?.Trim().Trim('"');
                CadDwsReport report = CadDwsCheck.Check(c.Document);
                string text = json ? report.ToJson() : report.ToText();

                if (string.IsNullOrEmpty(file))
                {
                    foreach (string line in text.TrimEnd('\n').Split('\n'))
                    {
                        c.Write(line);
                    }

                    yield break;
                }

                c.Write(WriteStandardsReport(c, file, text));
                yield break;
            }

            if (option == "All")
            {
                int count = CadDwsCheck.FixRecommended(c.Document, CadDwsCheck.Check(c.Document)).Count;
                c.Write(
                    CadTexts.Plural("cmd.standards.problems-fixed", count, count.ToString(CultureInfo.InvariantCulture))
                );
                yield break;
            }

            CadDwsReport found = CadDwsCheck.Check(c.Document, new CadDwsOptions { ShowIgnored = option == "Ignore" });
            yield return CadPrompt.ForString(CadTexts.Get("cmd.standards.enter-problem-number"));

            if (
                !int.TryParse(c.Input.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int number)
                || number < 1
                || number > found.Problems.Count
            )
            {
                c.Write(CadTexts.Get("cmd.standards.there-is-no-problem-of-that"));
                yield break;
            }

            CadDwsProblem problem = found.Problems[number - 1];
            c.Write(problem.Message);

            if (option == "Ignore")
            {
                CadEditResult marked = CadDwsCheck.Ignore(
                    c.Document,
                    problem,
                    !problem.IsIgnored,
                    Environment.UserName
                );
                c.Write(
                    !marked.Succeeded ? marked.Message
                    : problem.IsIgnored ? CadTexts.Get("cmd.standards.marked-as-ignored")
                    : CadTexts.Get("cmd.standards.no-longer-ignored")
                );
                yield break;
            }

            string recommended = problem.Recommended?.Name;
            yield return CadPrompt
                .ForString(
                    CadTexts.Format(
                        "cmd.standards.enter-replacement-name",
                        (recommended == null ? string.Empty : " <" + recommended + ">")
                    )
                )
                .AllowingSpaces();
            string name = c.Input.Text?.Trim();

            if (string.IsNullOrEmpty(name))
            {
                name = recommended;
            }

            CadDwsReplacement replacement =
                name == null
                    ? null
                    : problem.Replacements.FirstOrDefault(r =>
                        string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase)
                    );

            if (replacement == null)
            {
                c.Write(
                    name == null
                        ? CadTexts.Format(
                            "cmd.standards.there-is-no-recommended-replacement-give",
                            string.Join(", ", problem.Replacements.Select(r => r.Name))
                        )
                        : CadTexts.Format(
                            "cmd.standards.no-standard-of-that-name-give",
                            string.Join(", ", problem.Replacements.Select(r => r.Name))
                        )
                );
                yield break;
            }

            CadEditResult done = CadDwsCheck.Fix(c.Document, problem, replacement);
            c.Write(done.Succeeded ? CadTexts.Get("cmd.standards.1-problem-fixed") : done.Message);
        }

        private static string WriteStandardsReport(CadCommandContext c, string file, string text)
        {
            if (c.Document.RefuseIfDryRun(out string dryRun))
            {
                return dryRun;
            }

            try
            {
                File.WriteAllText(file, text);
                return CadTexts.Format("cmd.standards.report-written-to", file);
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                return CadTexts.Format("cmd.standards.cannot-write", file, exception.Message);
            }
        }
    }
}
