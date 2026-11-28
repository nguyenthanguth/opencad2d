using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The lines of a tool's <c>requirements.txt</c>: the packages it names and nothing else. A tool names packages only, so a link or a path
    /// (<c>name @ https://...</c>, <c>git+https://...</c>, <c>./pkg</c>, <c>pkg.whl</c>: pip would fetch and build it, running its code) and an
    /// option line (<c>-r other.txt</c>, <c>--index-url ...</c>, <c>-e .</c>) is refused. A line that asks for a version or
    /// higher and nothing more, <c>numpy&gt;=1.26</c>, is installed as that version, <c>numpy==1.26</c>: it is quick, and the
    /// same on every computer. Where pip finds no wheel of <c>1.26</c> for the Python in use (a source archive does not count: pip would build it), the
    /// line is taken as written and pip picks (see <see cref="PythonEnvironments"/>).
    /// </summary>
    internal sealed class PythonRequirement
    {
        // name, optional [extras], >=, one version and nothing else but an optional environment marker.
        private static readonly Regex LowerBound = new Regex(
            @"^(?<name>[A-Za-z0-9][A-Za-z0-9._-]*)\s*(?<extras>\[[^\]]*\])?\s*>=\s*(?<version>[^\s,;<>=!~]+)\s*(?<marker>;.*)?$",
            RegexOptions.CultureInvariant
        );

        private PythonRequirement(string written, string pinned, string name)
        {
            Written = written;
            Pinned = pinned;
            Name = name;
            Text = pinned ?? written;
        }

        // The file endings pip takes for a wheel or a source archive on its own (its own list, "pip._internal.utils.filetypes").
        private static readonly string[] ArchiveSuffixes =
        {
            ".whl",
            ".zip",
            ".tar.gz",
            ".tgz",
            ".tar",
            ".tar.bz2",
            ".tbz",
            ".tar.xz",
            ".txz",
            ".tlz",
            ".tar.lz",
            ".tar.lzma",
        };

        // A line that names where a package is rather than which one: <c>name @ url</c>, <c>git+https://...</c>, a URL, a folder
        // (<c>./pkg</c>, <c>C:\pkg</c>), or a wheel or archive on its own. pip fetches and builds these, which runs the package's code.
        // The environment marker after a ';' is not looked at.
        private static bool IsLineBreakOrControl(char c) =>
            (c < ' ' && c != '\t') || c == '\u0085' || c == '\u2028' || c == '\u2029';

        private static bool IsDirectReference(string line)
        {
            string requirement = line.Split(';')[0].Trim();
            string lower = requirement.ToLowerInvariant();
            return requirement.IndexOfAny(new[] { '@', '/', '\\' }) >= 0
                || requirement.Contains(":")
                || requirement.StartsWith(".", StringComparison.Ordinal)
                || ArchiveSuffixes.Any(suffix => lower.EndsWith(suffix, StringComparison.Ordinal));
        }

        /// <summary>Gets the line as the file has it, with its comment and the space around it taken off.</summary>
        public string Written { get; }

        /// <summary>Gets the package's name where the line was a lower bound and nothing more; null for any other line.</summary>
        public string Name { get; }

        /// <summary>Gets the line as <c>name==version</c> where it was a lower bound and nothing more; null for any other line.</summary>
        public string Pinned { get; }

        /// <summary>Gets the line pip is given: <see cref="Pinned"/> where there is one, else <see cref="Written"/>. It goes back to <see cref="Written"/> where the pin cannot be installed.</summary>
        public string Text { get; private set; }

        /// <summary>Gets whether the line is given as a pinned version now.</summary>
        public bool IsPinned => Pinned != null && Text == Pinned;

        /// <summary>Gives pip the line as written, where the pin could not be installed.</summary>
        public void Unpin() => Text = Written;

        /// <summary>
        /// Reads the packages of a requirements file: a blank line and a comment (<c>#</c> at the start or after a space) are
        /// skipped, an option line, a link, a path and a line with a control character (a break pip would split the line at) are refused, every other line is a requirement for pip.
        /// </summary>
        /// <param name="text">The file's text.</param>
        /// <param name="error">The line to show where an option, a link or a path was found (<c>requirements.txt line 3: options are not taken</c>); null where all is well.</param>
        /// <returns>The requirements in the order of the file; empty where there are none or an error was found.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the text is null.</exception>
        public static IReadOnlyList<PythonRequirement> Read(string text, out string error)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            error = null;
            var requirements = new List<PythonRequirement>();
            string[] lines = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);

            for (int i = 0; i < lines.Length; i++)
            {
                // pip splits the file at more breaks than the two above (a lone \r, \f, \v, \x1c to \x1e, \x85, \u2028, \u2029), so a line
                // read here as one name can be two lines for pip, the second an option ("evil\f--no-binary evil"). Comments count too.
                if (lines[i].Any(IsLineBreakOrControl))
                {
                    error =
                        "requirements.txt line "
                        + (i + 1).ToString(CultureInfo.InvariantCulture)
                        + ": a control character is not taken";
                    return new PythonRequirement[0];
                }

                string line = Regex.Replace(lines[i], @"(^|\s)#.*$", string.Empty).Trim();

                if (line.Length == 0)
                {
                    continue;
                }

                if (line[0] == '-')
                {
                    error =
                        "requirements.txt line "
                        + (i + 1).ToString(CultureInfo.InvariantCulture)
                        + ": options are not taken";
                    return new PythonRequirement[0];
                }

                if (IsDirectReference(line))
                {
                    error =
                        "requirements.txt line "
                        + (i + 1).ToString(CultureInfo.InvariantCulture)
                        + ": a link or a path is not taken, only the names of packages";
                    return new PythonRequirement[0];
                }

                Match bound = LowerBound.Match(line);
                string pinned = bound.Success
                    ? bound.Groups["name"].Value
                        + bound.Groups["extras"].Value
                        + "=="
                        + bound.Groups["version"].Value
                        + (bound.Groups["marker"].Success ? " " + bound.Groups["marker"].Value : string.Empty)
                    : null;
                requirements.Add(
                    new PythonRequirement(line, pinned, bound.Success ? bound.Groups["name"].Value : null)
                );
            }

            return requirements;
        }
    }
}
