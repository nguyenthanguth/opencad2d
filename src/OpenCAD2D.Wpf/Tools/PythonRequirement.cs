using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The lines of a tool's <c>requirements.txt</c>: the packages it names and nothing else. A line is kept only where all of it
    /// is a package requirement in plain ASCII: a name, optional <c>[extras]</c>, optional version clauses
    /// (<c>numpy&gt;=1.26,&lt;2</c>, <c>pkg==1.0.*</c>, <c>pkg~=1.4</c>) and an optional <c>; marker</c> of letters, digits, spaces,
    /// quotes, dots, brackets and comparison signs. Everything else is refused, because pip reads a line more than one way: a
    /// word that starts with <c>-</c> turns the rest of the line into pip's options (<c>evil --no-binary evil</c> lets pip build),
    /// <c>${NAME}</c> is replaced by a variable's value, a link, a path or an archive name is fetched and built, and a line break pip
    /// splits at (a form feed, <c>U+2028</c>) or a byte order mark in the middle makes a second line. A line that asks for a version
    /// or higher and nothing more, <c>numpy&gt;=1.26</c>, is installed as that version, <c>numpy==1.26</c>: it is quick, and the
    /// same on every computer. Where pip finds no wheel of <c>1.26</c> for the Python in use (a source archive does not count: pip would build it), the
    /// line is taken as written and pip picks (see <see cref="PythonEnvironments"/>).
    /// </summary>
    internal sealed class PythonRequirement
    {
        private const string NamePattern = @"[A-Za-z0-9](?:[A-Za-z0-9._-]*[A-Za-z0-9])?";

        // A version starts with a letter, digit or *, never with '-': a word that starts with '-' is an option for pip.
        private const string ClausePattern = @"(?:===|==|!=|<=|>=|~=|<|>)[ \t]*[A-Za-z0-9*][A-Za-z0-9.*+!_-]*";

        private static readonly string NotARequirement = CadTexts.Get(
            "ui.python-requirement.not-a-package-requirement"
        );

        // The longest marker, with its ;, and the deepest brackets in it.
        private const int MarkerCharacters = 1000;
        private const int MarkerDepth = 32;

        private static readonly string LinkOrPath = CadTexts.Get("ui.python-requirement.a-link-or-a-path");

        // name, optional [extras], optional version clauses, optional ; marker: the whole line, in ASCII.
        private static readonly Regex Allowed = new Regex(
            "^(?<name>"
                + NamePattern
                + @")[ \t]*(?:\[[ \t]*"
                + NamePattern
                + @"(?:[ \t]*,[ \t]*"
                + NamePattern
                + @")*[ \t]*\])?[ \t]*(?:"
                + ClausePattern
                + @"(?:[ \t]*,[ \t]*"
                + ClausePattern
                + @")*)?[ \t]*(?:;[A-Za-z0-9 \t.'""()<>=!~_,*+-]*)?$",
            RegexOptions.CultureInvariant
        );

        // name, optional [extras], >=, one version and nothing else but an optional environment marker.
        private static readonly Regex LowerBound = new Regex(
            @"^(?<name>[A-Za-z0-9][A-Za-z0-9._-]*)\s*(?<extras>\[[^\]]*\])?\s*>=\s*(?<version>[^\s,;<>=!~]+)\s*(?<marker>;.*)?$",
            RegexOptions.CultureInvariant
        );

        // A comment is a # at the start or after a space or tab, as pip reads it; only ASCII spaces count, so a line with any other
        // space before a # has it in the requirement part, where it is refused.
        private static readonly Regex Comment = new Regex(@"(^|[ \t]+)#.*$", RegexOptions.CultureInvariant);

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

        private PythonRequirement(string written, string pinned, string name)
        {
            Written = written;
            Pinned = pinned;
            Name = name;
            Text = pinned ?? written;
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
        /// Reads the packages of a requirements file: a byte order mark at the very start is dropped, a blank line and a comment
        /// (<c>#</c> at the start or after a space) are skipped, and every other line must be a package requirement in ASCII (see
        /// the class remarks), else it is refused with its number.
        /// </summary>
        /// <param name="text">The file's text.</param>
        /// <param name="error">The line to show where a line was refused (<c>requirements.txt line 3: options are not taken</c>); null where all is well.</param>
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

            if (text.Length > 0 && text[0] == (char)0xFEFF)
            {
                text = text.Substring(1);
            }

            string[] lines = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);

            for (int i = 0; i < lines.Length; i++)
            {
                // pip splits the file at more breaks than the two above (a lone \r, \f, \v, \x1c to \x1e, \x85, U+2028, U+2029), so a
                // line read here as one name can be two lines for pip, the second an option ("evil\f--no-binary evil"). Comments count too.
                string refused =
                    lines[i].Any(IsLineBreakOrControl)
                        ? CadTexts.Get("ui.python-requirement.a-control-character-is-not-taken")
                    : lines[i].TrimEnd(' ', '\t').EndsWith("\\", StringComparison.Ordinal)
                        ? CadTexts.Get("ui.python-requirement.a-line-that-ends-in-a")
                    : null;
                string line = Comment.Replace(lines[i], string.Empty).Trim(' ', '\t');

                if (refused == null && line.Length > 0)
                {
                    refused = Refuse(line);
                }

                if (refused != null)
                {
                    error = CadTexts.Format(
                        "ui.python-requirement.requirements-txt-line",
                        (i + 1).ToString(CultureInfo.InvariantCulture),
                        refused
                    );
                    return new PythonRequirement[0];
                }

                if (line.Length == 0)
                {
                    continue;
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

        private static bool TooMuchMarker(string marker)
        {
            int depth = 0;
            int deepest = 0;

            foreach (char c in marker)
            {
                depth +=
                    c == '(' ? 1
                    : c == ')' ? -1
                    : 0;
                deepest = Math.Max(deepest, depth);
            }

            return marker.Length > MarkerCharacters || deepest > MarkerDepth;
        }

        private static bool IsLineBreakOrControl(char c) =>
            (c < ' ' && c != '\t') || c == (char)0x85 || c == (char)0x2028 || c == (char)0x2029;

        // Why a line (its comment already taken off) is not a package requirement; null where it is one.
        private static string Refuse(string line)
        {
            // pip reads the words of a line up to the first that starts with '-' as the requirement, and the rest as its options.
            if (line.Split(new[] { ' ', '\t' }).Any(word => word.StartsWith("-", StringComparison.Ordinal)))
            {
                return CadTexts.Get("ui.python-requirement.options-are-not-taken");
            }

            if (line.IndexOfAny(new[] { '$', '{', '}' }) >= 0)
            {
                return CadTexts.Get("ui.python-requirement.a-is-not-taken");
            }

            if (line.Any(c => c > 127))
            {
                return CadTexts.Get("ui.python-requirement.only-ascii-characters-are-taken");
            }

            string requirement = line.Split(';')[0].Trim();

            if (
                requirement.IndexOfAny(new[] { '@', '/', '\\', ':' }) >= 0
                || requirement.StartsWith(".", StringComparison.Ordinal)
            )
            {
                return LinkOrPath;
            }

            Match allowed = Allowed.Match(line);

            if (!allowed.Success)
            {
                return NotARequirement;
            }

            // pip takes a requirement that ends like an archive for the file: the name (extras and all) and the whole of what comes
            // before the marker ("evil==1.0.tar.gz", "evil[x]==1.whl").
            string name = allowed.Groups["name"].Value.ToLowerInvariant();
            string lower = requirement.ToLowerInvariant();

            if (
                ArchiveSuffixes.Any(suffix =>
                    name.EndsWith(suffix, StringComparison.Ordinal) || lower.EndsWith(suffix, StringComparison.Ordinal)
                )
            )
            {
                return LinkOrPath;
            }

            // pip's marker parser recurses once for each open bracket and fails on a few thousand of them.
            int semicolon = line.IndexOf(';');
            return semicolon >= 0 && TooMuchMarker(line.Substring(semicolon)) ? NotARequirement : null;
        }
    }
}
