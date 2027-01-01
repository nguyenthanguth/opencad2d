using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>What a check of a drawing against its standards files found, as a window, a script and Remote read it.</summary>
    public sealed class CadDwsReport
    {
        private readonly string _drawing;

        internal CadDwsReport(
            CadDocument document,
            IReadOnlyList<CadDwsFile> files,
            IReadOnlyList<string> unread,
            IReadOnlyList<CadDwsProblem> problems,
            int ignored
        )
        {
            _drawing = document.FileName ?? string.Empty;
            Files = files;
            UnreadFiles = unread;
            Problems = problems;
            Ignored = ignored;
        }

        /// <summary>Gets the standards files associated with the drawing, in order.</summary>
        public IReadOnlyList<CadDwsFile> Files { get; }

        /// <summary>Gets the files that are there and could not be read.</summary>
        public IReadOnlyList<string> UnreadFiles { get; }

        /// <summary>Gets the problems, numbered from 1.</summary>
        public IReadOnlyList<CadDwsProblem> Problems { get; }

        /// <summary>Gets how many problems are marked to be ignored, listed or not.</summary>
        public int Ignored { get; }

        /// <summary>
        /// Gets the report as lines of text: the files, then each problem with its recommended replacement and the properties
        /// that differ from it, and the totals.
        /// </summary>
        /// <returns>The text, its lines ending in LF.</returns>
        public string ToText()
        {
            var text = new StringBuilder();

            foreach (CadDwsFile file in Files)
            {
                text.Append("Standards file: ") // not translated: written into the report file
                    .Append(file.Path)
                    .Append(
                        !file.Found ? " (File not found)" // not translated: written into the report file
                        : UnreadFiles.Contains(file.FullPath) ? " (not read)" // not translated: written into the report file
                        : string.Empty
                    )
                    .Append('\n');
            }

            if (Files.Count == 0)
            {
                text.Append("There are no standards files associated with the current drawing.\n"); // not translated: written into the report file
            }

            foreach (CadDwsProblem problem in Problems)
            {
                CadDwsReplacement recommended = problem.Recommended;
                text.Append(problem.Number.ToString(CultureInfo.InvariantCulture)).Append(". ").Append(problem.Message);

                if (problem.IsIgnored)
                {
                    text.Append(" (Ignored by: ").Append(problem.IgnoredBy).Append(')'); // not translated: written into the report file
                }

                text.Append('\n');
                text.Append("   Recommended: ")
                    .Append(recommended == null ? "none" : recommended.Name + " (" + recommended.FileTitle + ")")
                    .Append('\n');

                if (recommended != null)
                {
                    foreach (CadDwsDifference difference in problem.Differences(recommended).Where(d => d.Differs))
                    {
                        text.Append("   ")
                            .Append(difference.Property)
                            .Append(": ")
                            .Append(difference.Current)
                            .Append(", standard ")
                            .Append(difference.Standard)
                            .Append('\n');
                    }
                }
            }

            text.Append(Problems.Count.ToString(CultureInfo.InvariantCulture))
                .Append(Problems.Count == 1 ? " problem found, " : " problems found, ") // not translated: written into the report file
                .Append(Ignored.ToString(CultureInfo.InvariantCulture))
                .Append(" ignored.\n");
            return text.ToString();
        }

        /// <summary>
        /// Gets the report as JSON: the drawing, the files with whether each was found, the number ignored and the problems, each
        /// with its number, type (<c>dimstyle</c>, <c>layer</c>, <c>linetype</c>, <c>mleaderstyle</c>, <c>textstyle</c>), name, problem (<c>name</c> or
        /// <c>properties</c>), message, recommended replacement (null for none), replacements and the differences from the
        /// recommended one.
        /// </summary>
        /// <returns>The JSON.</returns>
        public string ToJson() => RemoteJson.Write(Json());

        internal JsonObject Json()
        {
            var files = new JsonArray();

            foreach (CadDwsFile file in Files)
            {
                files.Add(
                    new JsonObject()
                        .Set("path", file.Path)
                        .Set("found", file.Found)
                        .Set("read", file.Found && !UnreadFiles.Contains(file.FullPath))
                );
            }

            var problems = new JsonArray();

            foreach (CadDwsProblem problem in Problems)
            {
                CadDwsReplacement recommended = problem.Recommended;
                var replacements = new JsonArray();

                foreach (CadDwsReplacement each in problem.Replacements)
                {
                    replacements.Add(new JsonObject().Set("name", each.Name).Set("file", each.File));
                }

                var differences = new JsonArray();

                if (recommended != null)
                {
                    foreach (CadDwsDifference each in problem.Differences(recommended).Where(d => d.Differs))
                    {
                        differences.Add(
                            new JsonObject()
                                .Set("property", each.Property)
                                .Set("current", each.Current)
                                .Set("standard", each.Standard)
                        );
                    }
                }

                problems.Add(
                    new JsonObject()
                        .Set("number", (long)problem.Number)
                        .Set(
                            "type",
                            problem.Kind == CadDwsKind.MultileaderStyle
                                ? "mleaderstyle"
                                : CadDwsCheck.KindName(problem.Kind).ToLowerInvariant()
                        )
                        .Set("name", problem.Name)
                        .Set("problem", problem.IsNameProblem ? "name" : "properties")
                        .Set("message", problem.Message)
                        .Set("ignored", problem.IsIgnored)
                        .Set("recommended", recommended?.Name)
                        .Set("replacements", replacements)
                        .Set("differences", differences)
                );
            }

            return new JsonObject()
                .Set("drawing", _drawing)
                .Set("files", files)
                .Set("ignored", (long)Ignored)
                .Set("problems", problems);
        }
    }
}
