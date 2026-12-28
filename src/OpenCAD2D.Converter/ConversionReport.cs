using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D.Converter
{
    /// <summary>What a conversion is asked to do.</summary>
    public sealed class ConversionOptions
    {
        /// <summary>The tool: a <c>.sln</c>, <c>.slnx</c>, <c>.csproj</c>, a folder or one <c>.cs</c> file. It is never written to.</summary>
        public string Input { get; set; }

        /// <summary>The folder the copy is made in: one that is not there yet or is empty, and not inside the input.</summary>
        public string Output { get; set; }

        /// <summary>Whether the copy is built, which runs what its project files and packages say.</summary>
        public bool Build { get; set; } = true;

        /// <summary>
        /// The folder that holds OpenCAD2D.Mgd.dll; null to look beside the converter and where the app is installed.
        /// </summary>
        public string OpenCAD2DFolder { get; set; }
    }

    /// <summary>What a finding is about, which says who can cure it.</summary>
    public enum FindingKind
    {
        /// <summary>A name AutoCAD has and OpenCAD2D.Mgd does not have yet.</summary>
        Missing,

        /// <summary>Something outside what OpenCAD2D covers: 3D, Civil and the like, COM, AutoCAD's native libraries.</summary>
        OutsidePlan,

        /// <summary>Something .NET 8 no longer has, which a tool of .NET Framework used.</summary>
        Net8,

        /// <summary>An error of the source itself, or of a library that is not AutoCAD's.</summary>
        Source,

        /// <summary>A package, a reference or the SDK that could not be had.</summary>
        Setup,

        /// <summary>Told so that it is known; nothing is missing by it.</summary>
        Note,
    }

    /// <summary>One line of the report: what, where and what to do.</summary>
    public sealed class Finding
    {
        /// <summary>What the finding is about.</summary>
        public FindingKind Kind { get; set; }

        /// <summary>The compiler's code, such as <c>CS1061</c>; null for what the converter saw itself.</summary>
        public string Code { get; set; }

        /// <summary>The file, from the folder of the copy; null where it is about no file.</summary>
        public string File { get; set; }

        /// <summary>The line, from 1; 0 where there is none. It is the line of the original too.</summary>
        public int Line { get; set; }

        /// <summary>The column, from 1; 0 where there is none.</summary>
        public int Column { get; set; }

        /// <summary>The name that is wanted, such as <c>Line.GetClosestPointTo</c>; null where there is none.</summary>
        public string Name { get; set; }

        /// <summary>The compiler's message, or what was seen.</summary>
        public string Message { get; set; }

        /// <summary>One sentence on what to do.</summary>
        public string Advice { get; set; }
    }

    /// <summary>One project of the copy.</summary>
    public sealed class ProjectReport
    {
        /// <summary>The project file, from the folder of the copy.</summary>
        public string Path { get; set; }

        /// <summary>Whether the project was changed to build for OpenCAD2D; false for one that has nothing of AutoCAD.</summary>
        public bool Converted { get; set; }

        /// <summary>Whether it built; null where it was not built.</summary>
        public bool? Builds { get; set; }

        /// <summary>What was changed in its project file and the files it imports.</summary>
        public List<string> Changes { get; } = new List<string>();

        /// <summary>What was found, in the order of files and lines.</summary>
        public List<Finding> Findings { get; } = new List<Finding>();
    }

    /// <summary>A name that is wanted and not there, with how often.</summary>
    public sealed class WantedName
    {
        /// <summary>The name, such as <c>Editor.GetNestedEntity</c>.</summary>
        public string Name { get; set; }

        /// <summary>Why it is not there.</summary>
        public FindingKind Kind { get; set; }

        /// <summary>The number of places that ask for it.</summary>
        public int Count { get; set; }
    }

    /// <summary>What a conversion did and what is left to do.</summary>
    public sealed class ConversionReport
    {
        /// <summary>The tool that was converted.</summary>
        public string Input { get; set; }

        /// <summary>The folder of the copy.</summary>
        public string Output { get; set; }

        /// <summary>Why nothing was done; null where the copy was made.</summary>
        public string Refusal { get; set; }

        /// <summary>Why the copy was not built; null where it was.</summary>
        public string NotBuilt { get; set; }

        /// <summary>The projects of the copy, in the order of their paths.</summary>
        public List<ProjectReport> Projects { get; } = new List<ProjectReport>();

        /// <summary>What was found outside the projects' own lines, and notes about the whole copy.</summary>
        public List<Finding> Findings { get; } = new List<Finding>();

        /// <summary>The wanted names, the most wanted first.</summary>
        public IReadOnlyList<WantedName> Wanted =>
            AllFindings
                .Where(f => f.Name != null && f.Kind != FindingKind.Note)
                .GroupBy(f => (f.Name, f.Kind))
                .Select(g => new WantedName
                {
                    Name = g.Key.Name,
                    Kind = g.Key.Kind,
                    Count = g.Count(),
                })
                .OrderByDescending(w => w.Count)
                .ThenBy(w => w.Name, System.StringComparer.Ordinal)
                .ThenBy(w => w.Kind)
                .ToList();

        /// <summary>The findings of the whole copy and of every project.</summary>
        internal IEnumerable<Finding> AllFindings => Findings.Concat(Projects.SelectMany(p => p.Findings));

        /// <summary>
        /// The exit code of the command line: 0 where the copy builds (or was not asked to) and nothing is missing, 1 where
        /// it was made and something is missing or it could not be built, 2 where it was refused.
        /// </summary>
        public int ExitCode =>
            Refusal != null ? 2
            : Projects.Any(p => p.Builds == false) || AllFindings.Any(f => f.Kind != FindingKind.Note) || NotBuiltByLack
                ? 1
            : 0;

        /// <summary>Whether the copy was not built for a lack (of the SDK or of OpenCAD2D.Mgd) rather than by wish.</summary>
        internal bool NotBuiltByLack { get; set; }
    }
}
