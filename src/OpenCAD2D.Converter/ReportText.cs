using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenCAD2D.Converter
{
    /// <summary>A report as text (Markdown) and as JSON.</summary>
    public static class ReportText
    {
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Converters = { new JsonStringEnumConverter() },
        };

        /// <summary>The report as JSON.</summary>
        /// <param name="report">The report.</param>
        public static string ToJson(ConversionReport report) =>
            JsonSerializer.Serialize(Guard.NotNull(report, nameof(report)), Json).Replace("\r\n", "\n") + "\n";

        /// <summary>The report as Markdown: the projects, the wanted names and every finding by file and line.</summary>
        /// <param name="report">The report.</param>
        /// <param name="whole">False for the short form the command line prints: the counts and the 30 most wanted names.</param>
        public static string ToMarkdown(ConversionReport report, bool whole = true)
        {
            Guard.NotNull(report, nameof(report));
            var text = new StringBuilder();
            void Line(string line = "") => text.Append(line).Append('\n');

            if (report.Refusal != null)
            {
                Line("Not converted: " + report.Refusal);
                return text.ToString();
            }

            Line("# Conversion for OpenCAD2D");
            Line();
            Line("Copy: " + report.Output);
            if (report.NotBuilt != null)
            {
                Line(report.NotBuilt);
            }

            int converted = report.Projects.Count(p => p.Converted);
            Line();
            Line(
                $"{report.Projects.Count} projects, {converted} converted"
                    + (
                        report.NotBuilt == null
                            ? $", {report.Projects.Count(p => p.Builds == true)} build, {report.Projects.Count(p => p.Builds == false)} do not."
                            : "."
                    )
            );
            Line();
            Line("| Project | Converted | Builds | Missing | Outside the plan | .NET 8 | Source | Setup |");
            Line("|---|---|---|---:|---:|---:|---:|---:|");
            foreach (ProjectReport project in report.Projects)
            {
                int Count(FindingKind kind) => project.Findings.Count(f => f.Kind == kind);
                string builds =
                    project.Builds == null ? "-"
                    : project.Builds.Value ? "yes"
                    : "no";
                Line(
                    $"| {project.Path} | {(project.Converted ? "yes" : "no")} | {builds} | {Count(FindingKind.Missing)} | {Count(FindingKind.OutsidePlan)} | {Count(FindingKind.Net8)} | {Count(FindingKind.Source)} | {Count(FindingKind.Setup)} |"
                );
            }

            IReadOnlyList<WantedName> wanted = report.Wanted;
            if (wanted.Count > 0)
            {
                Line();
                Line("## Wanted names");
                Line();
                Line("| Name | Why | Places |");
                Line("|---|---|---:|");
                foreach (WantedName name in whole ? wanted : wanted.Take(30))
                {
                    Line($"| `{name.Name}` | {Why(name.Kind)} | {name.Count} |");
                }

                if (!whole && wanted.Count > 30)
                {
                    Line($"| ... {wanted.Count - 30} more names, in conversion-report.md | | |");
                }
            }

            if (!whole)
            {
                return text.ToString();
            }

            void Section(string title, List<Finding> findings, List<string> changes)
            {
                if (findings.Count == 0 && (changes == null || changes.Count == 0))
                {
                    return;
                }

                Line();
                Line("## " + title);
                if (changes != null && changes.Count > 0)
                {
                    Line();
                    foreach (string change in changes)
                    {
                        Line("- " + change);
                    }
                }

                // One sentence of advice for all the places of a kind, then the places.
                foreach (
                    var group in findings
                        .GroupBy(f => (f.Kind, f.Advice))
                        .OrderBy(g => g.Key.Kind)
                        .ThenBy(g => g.Key.Advice, System.StringComparer.Ordinal)
                )
                {
                    Line();
                    Line(
                        $"### {Why(group.Key.Kind)}"
                            + (group.Key.Advice == null ? string.Empty : ": " + group.Key.Advice)
                    );
                    Line();
                    foreach (Finding finding in group)
                    {
                        string place =
                            finding.File == null ? string.Empty
                            : finding.Line > 0 ? $"`{finding.File}({finding.Line},{finding.Column})` "
                            : $"`{finding.File}` ";
                        string name = finding.Name == null ? string.Empty : $"`{finding.Name}` ";
                        Line(
                            $"- {place}{name}{(finding.Code == null ? string.Empty : finding.Code + ": ")}{finding.Message}"
                        );
                    }
                }
            }

            Section("The whole copy", report.Findings, null);
            foreach (ProjectReport project in report.Projects)
            {
                Section(project.Path, project.Findings, project.Changes);
            }

            return text.ToString();
        }

        private static string Why(FindingKind kind) =>
            kind switch
            {
                FindingKind.Missing => "not in OpenCAD2D.Mgd yet",
                FindingKind.OutsidePlan => "outside the plan",
                FindingKind.Net8 => "gone in .NET 8",
                FindingKind.Source => "of the source",
                FindingKind.Setup => "not had",
                _ => "note",
            };
    }
}
