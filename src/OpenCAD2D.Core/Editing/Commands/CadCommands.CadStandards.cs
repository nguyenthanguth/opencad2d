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
                c.Write(
                    "STANDARDS is the Configure Standards dialog of the window; -STANDARDS is its command line form."
                );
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
                c.Write(
                    "CHECKSTANDARDS is the Check Standards dialog of the window; -CHECKSTANDARDS is its command line form."
                );
            }
        }

        private static IEnumerable<CadPrompt> StandardsTyped(CadCommandContext c)
        {
            while (true)
            {
                yield return CadPrompt.ForKeyword("Enter an option", new[] { "?", "Add", "Remove", "Up", "Down" });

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
                    yield return CadPrompt.ForString("Enter path of standards file").AllowingSpaces();
                    string path = c.Input.Text?.Trim().Trim('"');

                    if (string.IsNullOrEmpty(path))
                    {
                        continue;
                    }

                    if (CadDrawingFile.IsStandardsName(path) && CadDwsCheck.Resolve(c.Document, path) == null)
                    {
                        c.Write(path + " (File not found)");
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
                    yield return CadPrompt.ForString("Enter number or name of standards file").AllowingSpaces();
                    int index = StandardsIndex(request.Paths, c.Input.Text);

                    if (index < 0)
                    {
                        c.Write("No standards file of that number or name is associated with the current drawing.");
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
                c.Write("There are no standards files associated with the current drawing.");
                return;
            }

            for (int i = 0; i < files.Count; i++)
            {
                c.Write(
                    (i + 1).ToString(CultureInfo.InvariantCulture)
                        + ". "
                        + files[i].Path
                        + (files[i].Found ? string.Empty : " (File not found)")
                );
            }
        }

        private static IEnumerable<CadPrompt> CheckStandardsTyped(CadCommandContext c)
        {
            yield return CadPrompt.ForKeyword("Enter an option", new[] { "Report", "Fix", "All", "Ignore" }, "Report");
            string option = c.Input.Kind == CadInputKind.Keyword ? c.Input.Text : "Report";

            if (CadDwsCheck.Paths(c.Document.Database).Count == 0)
            {
                c.Write("There are no standards files associated with the current drawing.");
                yield break;
            }

            c.OpenUndoStep();

            if (option == "Report")
            {
                yield return CadPrompt.ForKeyword("Enter report format", new[] { "Text", "Json" }, "Text");
                bool json = c.Input.Kind == CadInputKind.Keyword && c.Input.Text == "Json";
                yield return CadPrompt.ForString("Enter report file name or <screen>").AllowingSpaces();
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
                    count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " problem fixed." : " problems fixed.")
                );
                yield break;
            }

            CadDwsReport found = CadDwsCheck.Check(c.Document, new CadDwsOptions { ShowIgnored = option == "Ignore" });
            yield return CadPrompt.ForString("Enter problem number");

            if (
                !int.TryParse(c.Input.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int number)
                || number < 1
                || number > found.Problems.Count
            )
            {
                c.Write("There is no problem of that number.");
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
                    : problem.IsIgnored ? "Marked as ignored."
                    : "No longer ignored."
                );
                yield break;
            }

            string recommended = problem.Recommended?.Name;
            yield return CadPrompt
                .ForString("Enter replacement name" + (recommended == null ? string.Empty : " <" + recommended + ">"))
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
                        ? "There is no recommended replacement; give one of: "
                            + string.Join(", ", problem.Replacements.Select(r => r.Name))
                            + "."
                        : "No standard of that name: give one of "
                            + string.Join(", ", problem.Replacements.Select(r => r.Name))
                            + "."
                );
                yield break;
            }

            CadEditResult done = CadDwsCheck.Fix(c.Document, problem, replacement);
            c.Write(done.Succeeded ? "1 problem fixed." : done.Message);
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
                return "Report written to " + file + ".";
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                return "Cannot write " + file + ": " + exception.Message;
            }
        }
    }
}
