using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    // What Remote and MCP ask of CAD standards, in one place.
    public static partial class CadDwsCheck
    {
        /// <summary>
        /// Does what a program asks of a drawing's CAD standards and answers with the report as it is afterwards: <c>report</c>;
        /// <c>associate</c> (the files in place of those the drawing has); <c>fix</c> (a problem of the report by its number, with
        /// the replacement of a name, or the recommended one); <c>fix_all</c> (every recommended fix); <c>ignore</c> and
        /// <c>unignore</c> (a problem by its number, the ignored ones listed). The answer adds <c>fixed</c>, how many were.
        /// </summary>
        /// <exception cref="ArgumentException">Thrown when the action, the number or the name is not one there is, or the change is refused.</exception>
        internal static JsonObject Act(
            CadDocument document,
            string action,
            IReadOnlyList<string> files,
            int number,
            string replacement,
            string user
        )
        {
            long done = 0;
            bool showIgnored = action == "ignore" || action == "unignore";
            var options = new CadDwsOptions { ShowIgnored = showIgnored };

            switch (action)
            {
                case "report":
                    break;
                case "associate":
                    Refused(SetFiles(document, files ?? Array.Empty<string>()));
                    break;
                case "fix":
                    CadDwsProblem problem = Numbered(Check(document, options), number);
                    CadDwsReplacement with = string.IsNullOrEmpty(replacement)
                        ? problem.Recommended
                        : problem.Replacements.FirstOrDefault(r =>
                            string.Equals(r.Name, replacement, StringComparison.OrdinalIgnoreCase)
                        );

                    if (with == null)
                    {
                        throw new ArgumentException(
                            (
                                string.IsNullOrEmpty(replacement)
                                    ? "There is no recommended replacement; give one of: "
                                    : "No standard of that name; give one of: "
                            )
                                + string.Join(", ", problem.Replacements.Select(r => r.Name))
                                + "."
                        );
                    }

                    Refused(Fix(document, problem, with));
                    done = 1;
                    break;
                case "fix_all":
                    done = FixRecommended(document, Check(document, options)).Count;
                    break;
                case "ignore":
                case "unignore":
                    Refused(Ignore(document, Numbered(Check(document, options), number), action == "ignore", user));
                    break;
                default:
                    throw new ArgumentException("The action is report, associate, fix, fix_all, ignore or unignore.");
            }

            return Check(document, options).Json().Set("fixed", done);
        }

        /// <summary><see cref="Act"/>, its answer written as JSON text.</summary>
        internal static string ActText(
            CadDocument document,
            string action,
            IReadOnlyList<string> files,
            int number,
            string replacement,
            string user
        ) => RemoteJson.Write(Act(document, action, files, number, replacement, user));

        private static CadDwsProblem Numbered(CadDwsReport report, int number) =>
            number >= 1 && number <= report.Problems.Count
                ? report.Problems[number - 1]
                : throw new ArgumentException("There is no problem of that number.");

        private static void Refused(CadEditResult result)
        {
            if (!result.Succeeded)
            {
                throw new ArgumentException(result.Message);
            }
        }
    }
}
