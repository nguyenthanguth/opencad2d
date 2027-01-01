using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace OpenCAD2D.TextGuard
{
    /// <summary>Whether a text written in the code is for translating.</summary>
    public enum CadTextClass
    {
        /// <summary>A user reads it: it goes to the language files.</summary>
        Translate,

        /// <summary>It may be read by a user: a person decides.</summary>
        Unsure,

        /// <summary>It is not for translating, by the rule named.</summary>
        Keep,
    }

    /// <summary>
    /// What of a string is words, for the guards of the language files and for the tool that moves the texts into them
    /// (app-languages.md): the one set of rules both go by.
    /// </summary>
    public static class CadTextRules
    {
        /// <summary>The comment that says a line's text is not for translating: <c>// not translated: a layer name</c>.</summary>
        public const string Marker = "not translated";

        private static readonly Regex Word = new Regex(@"\p{L}{2}", RegexOptions.CultureInvariant);
        private static readonly Regex Hole = new Regex(@"\{[^{}]*\}", RegexOptions.CultureInvariant);

        // Two words with nothing but a space or punctuation between them, or beside a value.
        private static readonly Regex Two = new Regex(
            @"(\p{L}{2,}|\}|\b[Aa])[\]\)""'.,:;?!]* +[\[\(""'<]*(\p{L}{2,}|\{)",
            RegexOptions.CultureInvariant
        );

        private static readonly Regex Script = new Regex(
            @"^(_?\.?-?|')[A-Z][A-Z0-9_]{2,}(\s+([A-Z][A-Za-z]*|_[A-Za-z]+|;|\\|[0-9.,@<-]+|\^C|\{\d+\})){0,6}\s*$",
            RegexOptions.CultureInvariant
        );

        // "PDF Underlay", "CAD Standards", "UCS Icon": a title that starts like a command line and is none.
        private static readonly Regex Titled = new Regex(
            @"^((PDF|OLE|NURBS|DGN|DWF|DWG|DXF|STL|ISO|CAD|MIT|IPA|SVG|PNG)\s+\p{L}{2}|UCS\s+(Icon|Details)\b)[^;\\]*$",
            RegexOptions.CultureInvariant
        );

        private static readonly Regex Keywords = new Regex(
            @"\[(?<words>[^\[\]]*/[^\[\]]*|[A-Z][a-z][A-Za-z]*|\?|\.[^\[\]]*|\{\d+\}|\u0001)\]",
            RegexOptions.CultureInvariant
        );

        /// <summary>Gets whether the text has a word of two letters or more beside its placeholders.</summary>
        public static bool HasWords(string text) => text != null && Word.IsMatch(Hole.Replace(text, " "));

        /// <summary>Gets whether the text has two words or more, or a word beside a value: a sentence or a label.</summary>
        public static bool IsProse(string text) => HasWords(text) && Two.IsMatch(text);

        /// <summary>Gets whether brackets in the text hold keywords: <c>[Close/Undo]</c>, <c>[Undo]</c>, <c>[?]</c>.</summary>
        public static bool HasKeywords(string text) => text != null && Keywords.IsMatch(text);

        /// <summary>The first keywords in brackets of the text, null for none.</summary>
        public static Match FindKeywords(string text)
        {
            Match match = Keywords.Match(text);
            return match.Success ? match : null;
        }

        /// <summary>
        /// Gets the rule by which a text is not for translating whatever place it stands in, or null where its words may be.
        /// </summary>
        public static string NotWords(string text)
        {
            if (!HasWords(text))
            {
                return "no words";
            }

            string t = text.Trim();
            string bare = Hole.Replace(t, string.Empty);

            if (t.StartsWith("<?xml", StringComparison.Ordinal) || Regex.IsMatch(t, @"^</?[A-Za-z][^>]*>"))
            {
                return "markup";
            }

            if (Regex.IsMatch(t, @"^(https?|pack|file)://") || (!t.Contains(' ') && Regex.IsMatch(bare, @"[\\/]")))
            {
                return "a path or a link";
            }

            if (Regex.IsMatch(t, @"^\*\.\w+") || Regex.IsMatch(t, @"^\.\w{1,12}$"))
            {
                return "a file pattern";
            }

            if (Script.IsMatch(t) && t != "OK" && !Titled.IsMatch(t))
            {
                return "a command, a keyword or a variable";
            }

            if (Regex.IsMatch(t, @"^(\{[^{}]*\}\s*)+(mm|cm|km|deg|rad|px|pt|dpi|KB|MB|GB|ms)\.?$"))
            {
                return "a unit";
            }

            if (!t.Contains(' '))
            {
                // A name: a key with dots or underscores, a class, an identifier.
                if (Regex.IsMatch(bare, @"[\p{L}\d][._][\p{L}\d]|::|_|^[a-z]+[A-Z]|^[$*%#@]|="))
                {
                    return "a name or a key";
                }

                if (
                    Regex.IsMatch(bare, @"^[A-Z][a-z0-9]+[A-Z]|^[A-Za-z]*\d+[A-Za-z]|^[A-Z0-9-]{2,}$|^\p{L}+\d+$")
                    && bare != "OK"
                )
                {
                    return "a name or a key";
                }

                if (Regex.IsMatch(bare, @"^(mm|cm|km|in|ft|deg|rad|px|pt|dpi|KB|MB|GB|ms)\.?$"))
                {
                    return "a unit";
                }
            }

            return null;
        }

        /// <summary>
        /// Gets the words of a key for an English text: its first six words, lower case, joined by hyphens; "text" where it
        /// has none.
        /// </summary>
        public static string Slug(string text)
        {
            string plain = Hole.Replace(text, " ").Replace("'", string.Empty).Replace("’", string.Empty);
            var words = new List<string>(
                Regex
                    .Matches(plain, @"[A-Za-z0-9]+", RegexOptions.CultureInvariant)
                    .Cast<Match>()
                    .Select(m => m.Value.ToLowerInvariant())
                    .Take(6)
            );
            string slug = words.Count == 0 ? "text" : string.Join("-", words);
            return slug == "one" || slug == "few" || slug == "many" || slug == "other" ? slug + "-text" : slug;
        }

        /// <summary>The kebab-case of a name: <c>MTextEditor</c> gives <c>mtext-editor</c>.</summary>
        public static string Kebab(string name)
        {
            string spaced = Regex.Replace(name, @"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z]{2})(?=[A-Z][a-z])", "-");
            return spaced.Replace("MText", "Mtext").Replace("M-Text", "Mtext").Replace("_", "-").ToLowerInvariant();
        }

        /// <summary>
        /// Gets the area of a source file for its keys: its name without <c>Cad</c> before it and without what says the kind
        /// of the file after it.
        /// </summary>
        public static string Area(string path)
        {
            string file = path.Substring(path.LastIndexOf('/') + 1);
            string[] parts = file.Split('.');
            string name = parts[0];

            // The commands of one family stand in CadCommands.Family.cs.
            if ((name == "CadCommands" || name == "CadCommandSession") && parts.Length > 2)
            {
                name = parts[1];
            }

            name = Regex.Replace(name, @"^Cad(?=[A-Z])", string.Empty);
            name = Regex.Replace(name, @"(?<=.)(ViewModels?|Window|Dialog|View|Commands?)$", string.Empty);
            return Kebab(name);
        }

        /// <summary>
        /// Compares the texts still written in the files with the list of the files still to do, one line a file: the path,
        /// a space and how many. A file may neither have more, nor fewer than its line says, so that the list only shrinks.
        /// </summary>
        public static List<string> AgainstList(IReadOnlyDictionary<string, List<string>> found, string list)
        {
            var wanted = new Dictionary<string, int>(StringComparer.Ordinal);

            foreach (string line in list.Split('\n').Select(l => l.Trim()))
            {
                if (line.Length > 0 && line[0] != '#')
                {
                    int space = line.LastIndexOf(' ');
                    wanted[line.Substring(0, space)] = int.Parse(
                        line.Substring(space + 1),
                        System.Globalization.CultureInfo.InvariantCulture
                    );
                }
            }

            var problems = new List<string>();

            foreach (string file in found.Keys.Union(wanted.Keys).OrderBy(f => f, StringComparer.Ordinal))
            {
                int have = found.TryGetValue(file, out List<string> texts) ? texts.Count : 0;
                wanted.TryGetValue(file, out int listed);

                if (have > listed)
                {
                    problems.Add(
                        $"{file}: {have} texts written in the code, the list allows {listed}. Put a new text in "
                            + "src/OpenCAD2D.Core/Languages/en.json under a key of your own and ask for it by "
                            + "CadTexts.Get(\"area.words\") (Format for values, Plural for a count) or, in XAML, by "
                            + "{local:T area.words}. A text that is not for translating says so on its line or the line "
                            + $"above: '// {Marker}: why' or '<!-- {Marker}: why -->'. Texts only moved here from a "
                            + "renamed or split file take their number with them from that file's line of the list. The "
                            + "file's texts:\n    "
                            + string.Join("\n    ", texts)
                    );
                }
                else if (have < listed)
                {
                    problems.Add(
                        $"{file}: {have} texts left of {listed}: lower its line of the list to \"{file} {have}\", or remove "
                            + "it where the file has none or is gone (texts moved to another file take their number there)."
                    );
                }
            }

            return problems;
        }
    }
}
