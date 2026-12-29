using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace OpenCAD2D.Converter
{
    /// <summary>What is done with a "using" of something OpenCAD2D.Mgd does not have.</summary>
    internal enum UsingVerdict
    {
        /// <summary>Nothing of it is used: it is taken out.</summary>
        Unused,

        /// <summary>Something of it is used: it is left.</summary>
        Used,

        /// <summary>No library of AutoCAD's that names it is at hand, so it cannot be told: it is left.</summary>
        Unknown,
    }

    /// <summary>One "using" of something OpenCAD2D.Mgd does not have, and where it is used if it is.</summary>
    internal sealed record MissingUsing(
        UsingVerdict Verdict,
        string Directive,
        string File,
        int Line,
        string Name = null,
        string UsedIn = null,
        int UsedAt = 0
    );

    /// <summary>One "using" directive of a file, or one <c>Using</c> item of a project.</summary>
    internal sealed record UsingDirective(string Alias, string Target, bool Static, bool Global)
    {
        public int Start { get; init; }

        public int End { get; init; }

        public int Line { get; init; }

        public int First { get; init; }

        public int Last { get; init; }

        public string Words =>
            (Global ? "global " : string.Empty)
            + "using "
            + (Static ? "static " : string.Empty)
            + (Alias == null ? string.Empty : Alias + " = ")
            + Target
            + ";";
    }

    /// <summary>A type a tool declares: its name, its namespace, and the type it is nested in (null for none).</summary>
    internal sealed record DeclaredType(string Name, string Space, string Outer);

    /// <summary>A C# file as the check of its usings reads it.</summary>
    internal sealed class SourceFile
    {
        private static readonly string[] TypeWords = { "class", "struct", "interface", "enum", "record" };

        private SourceFile(string path, string text, List<CodeToken> tokens)
        {
            Path = path;
            Text = text;
            Tokens = tokens;
        }

        public string Path { get; }

        public string Text { get; }

        public List<CodeToken> Tokens { get; }

        /// <summary>The words the <c>cref</c>s of its documentation comments name.</summary>
        public List<CodeToken> Crefs { get; private init; }

        public List<UsingDirective> Usings { get; } = new List<UsingDirective>();

        public List<string> Namespaces { get; } = new List<string>();

        public List<DeclaredType> Types { get; } = new List<DeclaredType>();

        public static SourceFile Read(string path, string text, int codePage)
        {
            var crefs = new List<CodeToken>();
            var file = new SourceFile(path, text, CodeRewriter.Tokens(text, codePage, crefs)) { Crefs = crefs };
            List<CodeToken> tokens = file.Tokens;

            // What each open brace belongs to: a namespace, a type, or neither.
            var open = new List<(string Space, string Type)>();
            (string Space, string Type) next = default;
            string fileSpace = null;
            string Space() => string.Join(".", open.Select(o => o.Space).Prepend(fileSpace).Where(n => n != null));
            for (int i = 0; i < tokens.Count; i++)
            {
                string word = tokens[i].Text;
                if (word == "using")
                {
                    file.ReadUsing(i);
                }
                else if (word == "namespace" && file.Name(i + 1, out int last) is string space)
                {
                    if (file.At(last + 1) == ";")
                    {
                        fileSpace = space;
                        file.Namespaces.Add(space);
                    }
                    else
                    {
                        next.Space = space;
                        file.Namespaces.Add(Space().Length == 0 ? space : Space() + "." + space);
                    }
                }
                else if (TypeWords.Contains(word) && IsWord(file.At(i + 1)) && !TypeWords.Contains(file.At(i + 1)))
                {
                    next.Type = file.At(i + 1);
                    file.Types.Add(new DeclaredType(next.Type, Space(), open.LastOrDefault(o => o.Type != null).Type));
                }
                else if (word == "{")
                {
                    open.Add(next);
                    next = default;
                }
                else if (word == "}" && open.Count > 0)
                {
                    open.RemoveAt(open.Count - 1);
                }
                else if (word == ";")
                {
                    // A record without a body.
                    next = default;
                }
            }

            return file;
        }

        public static bool IsWord(string token) => token.Length > 0 && (char.IsLetter(token[0]) || token[0] == '_');

        private string At(int i) => i >= 0 && i < Tokens.Count ? Tokens[i].Text : string.Empty;

        // A name of parts joined by dots, "global::" left off; null where there is none.
        private string Name(int i, out int last)
        {
            if (At(i) == "global" && At(i + 1) == "::")
            {
                i += 2;
            }

            last = i;
            if (!IsWord(At(i)))
            {
                return null;
            }

            string name = At(i);
            while (At(last + 1) is "." or "::" && IsWord(At(last + 2)))
            {
                last += 2;
                name += "." + At(last);
            }

            return name;
        }

        private void ReadUsing(int i)
        {
            string before = At(i - 1);
            if (before is not ("" or ";" or "{" or "}" or "]" or "global"))
            {
                return;
            }

            bool global = before == "global";
            int at = i + 1;
            bool isStatic = At(at) == "static";
            at += isStatic ? 1 : 0;
            at += At(at) == "unsafe" ? 1 : 0;
            string alias = null;
            if (IsWord(At(at)) && At(at + 1) == "=")
            {
                alias = At(at);
                at += 2;
            }

            // Anything else (a "using" statement, an alias of a generic type) has more before its end.
            if (Name(at, out int last) is not string target || At(last + 1) != ";")
            {
                return;
            }

            int first = global ? i - 1 : i;
            Usings.Add(
                new UsingDirective(alias, target, isStatic, global)
                {
                    Start = Tokens[first].Start,
                    End = Tokens[last + 1].End,
                    Line = Tokens[first].Line,
                    First = first,
                    Last = last + 1,
                }
            );
        }
    }

    /// <summary>
    /// Finds the "using" directives of namespaces and types of AutoCAD that OpenCAD2D.Mgd does not have, and says whether
    /// anything of them is used: <c>using Autodesk.AutoCAD.Windows.Data;</c> in a file that names nothing of that
    /// namespace is taken out, and the file builds. What a namespace holds is read from AutoCAD's libraries; a name after
    /// a dot is not taken for a type, and a type the tool declares where the file sees it, or a name another of its usings
    /// brings, is not counted.
    /// </summary>
    internal sealed class MissingUsings
    {
        private readonly LibraryNames _ours;
        private readonly LibraryNames _acad;
        private readonly HashSet<string> _namespaces = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<DeclaredType> _types = new List<DeclaredType>();

        public MissingUsings(LibraryNames ours, LibraryNames acad, IEnumerable<SourceFile> sources)
        {
            _ours = ours;
            _acad = acad;
            foreach (SourceFile source in sources)
            {
                _namespaces.UnionWith(source.Namespaces);
                _types.AddRange(source.Types);
            }
        }

        /// <summary>
        /// What to do with a directive; null where what it names is there, or is not of AutoCAD's. <paramref name="file"/>
        /// is where it stands (null for a project's), <paramref name="scope"/> the files it counts for.
        /// </summary>
        public MissingUsing Judge(UsingDirective directive, SourceFile file, IReadOnlyList<SourceFile> scope)
        {
            string target = directive.Target;
            if (
                !(target == "OpenCAD2D" || target.StartsWith("OpenCAD2D.", StringComparison.Ordinal))
                || _namespaces.Any(n => n == target || n.StartsWith(target + ".", StringComparison.Ordinal))
                || (directive.Static ? _ours.HasFullType(target) : _ours.HasNamespace(target))
                || (directive.Alias != null && _ours.HasFullType(target))
            )
            {
                return null;
            }

            var result = new MissingUsing(UsingVerdict.Unused, directive.Words, file?.Path, directive.Line);
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (directive.Alias != null)
            {
                // Only the alias itself brings anything.
                names.Add(directive.Alias);
            }
            else if (directive.Static)
            {
                if (!_acad.HasFullType(target))
                {
                    return result with { Verdict = UsingVerdict.Unknown };
                }

                names.UnionWith(_acad.Members(target.Substring(target.LastIndexOf('.') + 1)));
                names.UnionWith(_acad.Brought(target));
                names.UnionWith(_acad.Nested(target));
            }
            else
            {
                if (!_acad.HasNamespace(target))
                {
                    return result with { Verdict = UsingVerdict.Unknown };
                }

                names.UnionWith(_acad.Brought(target));
            }

            foreach (SourceFile source in scope)
            {
                HashSet<string> seen =
                    directive.Alias == null ? Seen(source, scope, target) : new HashSet<string>(StringComparer.Ordinal);

                int skip = 0;
                List<CodeToken> tokens = source.Tokens;
                for (int i = 0; i < tokens.Count; i++)
                {
                    while (skip < source.Usings.Count && source.Usings[skip].Last < i)
                    {
                        skip++;
                    }

                    // A name in a using directive is no use of it, save an alias another alias is made of.
                    if (
                        skip < source.Usings.Count
                        && i >= source.Usings[skip].First
                        && (directive.Alias == null || (source == file && source.Usings[skip].First == directive.First))
                    )
                    {
                        continue;
                    }

                    if (Uses(tokens, i, names, seen))
                    {
                        return Used(result, tokens[i], source);
                    }
                }

                for (int i = 0; i < source.Crefs.Count; i++)
                {
                    if (Uses(source.Crefs, i, names, seen))
                    {
                        return Used(result, source.Crefs[i], source);
                    }
                }
            }

            return result;
        }

        private static bool Uses(List<CodeToken> tokens, int i, HashSet<string> names, HashSet<string> seen)
        {
            string word = tokens[i].Text;
            bool dotted = i > 0 && tokens[i - 1].Text is "." or "::";
            return SourceFile.IsWord(word)
                && (dotted ? names.Contains("." + word) : names.Contains(word) && !seen.Contains(word));
        }

        private static MissingUsing Used(MissingUsing result, CodeToken at, SourceFile source) =>
            result with
            {
                Verdict = UsingVerdict.Used,
                Name = at.Text,
                UsedIn = source.Path,
                UsedAt = at.Line,
            };

        // The names that mean something else to a file than what the namespace "target" brings: the tool's own types it sees,
        // its aliases, and what its other usings bring.
        private HashSet<string> Seen(SourceFile source, IReadOnlyList<SourceFile> scope, string target)
        {
            var spaces = new HashSet<string>(Imports(source, scope), StringComparer.Ordinal);
            var declared = new HashSet<string>(source.Types.Select(t => t.Name), StringComparer.Ordinal);
            var seen = new HashSet<string>(
                _types
                    .Where(t =>
                        t.Outer == null ? t.Space.Length == 0 || spaces.Contains(t.Space) : declared.Contains(t.Outer)
                    )
                    .Select(t => t.Name),
                StringComparer.Ordinal
            );
            seen.UnionWith(
                source
                    .Usings.Concat(scope.SelectMany(s => s.Usings.Where(u => u.Global)))
                    .Where(u => u.Alias != null)
                    .Select(u => u.Alias)
            );
            foreach (string space in spaces.Where(s => s != target).OrderBy(s => s, StringComparer.Ordinal))
            {
                seen.UnionWith(_ours.Brought(space));
                seen.UnionWith(_acad.Brought(space));
            }

            return seen;
        }

        // The namespaces whose types a file sees: its usings, the global ones, and its own with those around them.
        private static IEnumerable<string> Imports(SourceFile source, IReadOnlyList<SourceFile> scope)
        {
            foreach (
                UsingDirective directive in source.Usings.Concat(scope.SelectMany(s => s.Usings.Where(u => u.Global)))
            )
            {
                if (directive.Alias == null && !directive.Static)
                {
                    yield return directive.Target;
                }
            }

            foreach (string space in source.Namespaces)
            {
                for (string at = space; at.Length > 0; at = at.Substring(0, Math.Max(at.LastIndexOf('.'), 0)))
                {
                    yield return at;
                }
            }
        }

        /// <summary>
        /// The text with a directive made a comment, its lines kept: the compiler's line numbers stay those of the
        /// original.
        /// </summary>
        public static string TakeOut(string text, UsingDirective directive)
        {
            string span = text.Substring(directive.Start, directive.End - directive.Start);
            string lines = new string('\n', span.Count(c => c == '\n'));
            if (span.Contains("\r\n", StringComparison.Ordinal))
            {
                lines = lines.Replace("\n", "\r\n");
            }

            string kept =
                lines.Length == 0 && !span.Contains("*/", StringComparison.Ordinal) ? " " + span : string.Empty;
            return text.Substring(0, directive.Start)
                + "/* taken out by the OpenCAD2D converter, nothing of it is used:"
                + kept
                + " */"
                + lines
                + text.Substring(directive.End);
        }

        /// <summary>
        /// Takes the <c>xmlns</c> of namespaces OpenCAD2D.Mgd does not have out of a XAML file where its prefix is not
        /// used, and tells of each.
        /// </summary>
        public string Xaml(string text, string path, List<MissingUsing> found)
        {
            // What a comment holds is no use of a prefix.
            string shown = Regex.Replace(
                text,
                "<!--.*?-->",
                m => Regex.Replace(m.Value, "[^\n]", " "),
                RegexOptions.Singleline
            );
            var declaration = new Regex(
                @"\s+xmlns:(?<prefix>[\w.]+)\s*=\s*""clr-namespace:(?<space>OpenCAD2D[\w.]*)(\s*;\s*assembly=OpenCAD2D\.Mgd)?"""
            );
            foreach (Match match in declaration.Matches(text).Reverse())
            {
                string space = match.Groups["space"].Value;
                if (
                    _ours.HasNamespace(space)
                    || _namespaces.Any(n => n == space || n.StartsWith(space + ".", StringComparison.Ordinal))
                )
                {
                    continue;
                }

                string prefix = match.Groups["prefix"].Value;
                int line = 1 + text.Take(match.Index + match.Value.IndexOf('x')).Count(c => c == '\n');
                Match use = Regex.Match(shown, @"(?<![\w.:])" + Regex.Escape(prefix) + @":(?<name>[\w.]+)");
                var result = new MissingUsing(UsingVerdict.Unused, "xmlns:" + prefix + " (" + space + ")", path, line);
                if (use.Success)
                {
                    found.Add(
                        result with
                        {
                            Verdict = UsingVerdict.Used,
                            Name = use.Value,
                            UsedIn = path,
                            UsedAt = 1 + shown.Take(use.Index).Count(c => c == '\n'),
                        }
                    );
                    continue;
                }

                string breaks = string.Concat(Regex.Matches(match.Value, "\r?\n").Select(m => m.Value));
                text = text.Substring(0, match.Index) + breaks + text.Substring(match.Index + match.Length);
                found.Add(result);
            }

            return text;
        }
    }
}
