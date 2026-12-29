using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenCAD2D.Converter
{
    /// <summary>One thing seen in a source file that is worth a line of the report.</summary>
    internal readonly struct CodeNote
    {
        public CodeNote(CodeNoteKind kind, int line, string text)
        {
            Kind = kind;
            Line = line;
            Text = text;
        }

        public CodeNoteKind Kind { get; }

        public int Line { get; }

        public string Text { get; }
    }

    internal enum CodeNoteKind
    {
        /// <summary>A string that is the name of a type or namespace of AutoCAD, and was changed.</summary>
        StringChanged,

        /// <summary>A string that names Autodesk and was left as it is.</summary>
        StringLeft,

        /// <summary>A name of Autodesk's in code that has no name here (Autodesk.Civil, the COM Interop, ...).</summary>
        NameLeft,

        /// <summary>A function called in a native library of AutoCAD.</summary>
        Native,

        /// <summary>AutoCAD reached through COM by its program id.</summary>
        Com,

        /// <summary>AutoCAD's program looked for or started.</summary>
        AcadProgram,

        /// <summary>A call that compiles for .NET 8 and fails when it runs.</summary>
        FailsOnNet8,
    }

    /// <summary>A word or a sign of the code, outside comments; a literal is the sign of a quote.</summary>
    internal readonly record struct CodeToken(string Text, int Start, int End, int Line);

    /// <summary>The result of rewriting one source file.</summary>
    internal sealed class Rewritten
    {
        public string Text { get; init; }

        public int Changes { get; init; }

        public List<CodeNote> Notes { get; init; }
    }

    /// <summary>
    /// Changes the namespaces of AutoCAD to those of OpenCAD2D.Mgd in C# and XAML: <c>Autodesk.AutoCAD</c> is
    /// <c>OpenCAD2D</c>, and <c>Autodesk.Windows</c> is <c>OpenCAD2D.UI</c>. The text is scanned as C# is, so that comments
    /// stay as they are and code in a branch of the preprocessor that is not built is changed as the rest. Of the strings,
    /// only one that is wholly a name of AutoCAD's ("Autodesk.AutoCAD.DatabaseServices.Line, acdbmgd") is changed, since
    /// reflection would look for it; every other string that names Autodesk is left and noted.
    /// </summary>
    internal sealed class CodeRewriter
    {
        private static readonly Regex TypeName = new Regex(
            @"^Autodesk\.(AutoCAD(?!\.Interop)|Windows)(\.[A-Za-z_]\w*)*\.?(\+[A-Za-z_]\w*)*(\s*,\s*(acdbmgd|acmgd|accoremgd|AdWindows|AcWindows)(\s*,.*)?)?$",
            RegexOptions.IgnoreCase
        );

        private static readonly Regex NativeLibrary = new Regex(
            @"^(acad(\.exe)?|accore(\.dll)?|(acdb|acge|acui|acutil|acax)\d+(\.dll)?|.+\.(arx|dbx|crx))$",
            RegexOptions.IgnoreCase
        );

        private static readonly Regex ProgramId = new Regex(@"^AutoCAD\.Application(\.\d+)*$", RegexOptions.IgnoreCase);

        private readonly string _text;
        private readonly StringBuilder _out = new StringBuilder();
        private readonly List<CodeNote> _notes = new List<CodeNote>();
        private readonly bool _imports;
        private readonly int _codePage;
        private List<CodeToken> _tokens;
        private List<CodeToken> _crefs;
        private int _copied;
        private int _changes;
        private int _lineAt;
        private int _line = 1;

        private CodeRewriter(string text, int codePage)
        {
            _text = text;
            _codePage = codePage;
            _imports = Regex.IsMatch(text, @"\b(DllImport|LibraryImport)\b");
        }

        /// <summary>
        /// Rewrites a C# file. For a text read byte by byte, <paramref name="codePage"/> is the code page its bytes are in:
        /// in a double-byte one the second byte of a character may look like a backslash or a brace (932 writes one
        /// Japanese character as the bytes 95 5C).
        /// </summary>
        public static Rewritten CSharp(string text, int codePage = 0)
        {
            var rewriter = new CodeRewriter(text, codePage);
            rewriter.Code(0, false);
            return rewriter.Result();
        }

        /// <summary>
        /// The words and signs of a C# file, read as <see cref="CSharp"/> reads it. What a <c>cref</c> of a documentation
        /// comment names goes to <paramref name="crefs"/>, each word with a dot before it where it has one.
        /// </summary>
        public static List<CodeToken> Tokens(string text, int codePage = 0, List<CodeToken> crefs = null)
        {
            var rewriter = new CodeRewriter(text, codePage) { _tokens = new List<CodeToken>(), _crefs = crefs };
            rewriter.Code(0, false);
            return rewriter._tokens;
        }

        /// <summary>Rewrites a XAML file: the <c>clr-namespace</c> declarations and their assemblies.</summary>
        public static Rewritten Xaml(string text)
        {
            var notes = new List<CodeNote>();
            int changes = 0;
            string result = Regex.Replace(
                text,
                @"clr-namespace:Autodesk\.(?<root>AutoCAD(?!\.Interop)|Windows)(?<rest>[\w.]*)(?<asm>\s*;\s*assembly\s*=\s*[\w.]+)?",
                match =>
                {
                    changes++;
                    string root = match.Groups["root"].Value == "Windows" ? "OpenCAD2D.UI" : "OpenCAD2D";
                    string assembly = match.Groups["asm"].Success ? ";assembly=OpenCAD2D.Mgd" : string.Empty;
                    return "clr-namespace:" + root + match.Groups["rest"].Value + assembly;
                }
            );
            foreach (
                Match left in Regex.Matches(
                    result,
                    @"clr-namespace:Autodesk[\w.]*|pack://[^""]*?/(AdWindows|AcWindows|acmgd);[^""]*"
                )
            )
            {
                int line = 1;
                for (int i = 0; i < left.Index; i++)
                {
                    line += result[i] == '\n' ? 1 : 0;
                }

                notes.Add(new CodeNote(CodeNoteKind.NameLeft, line, left.Value));
            }

            return new Rewritten
            {
                Text = result,
                Changes = changes,
                Notes = notes,
            };
        }

        private Rewritten Result()
        {
            _out.Append(_text, _copied, _text.Length - _copied);
            return new Rewritten
            {
                Text = _out.ToString(),
                Changes = _changes,
                Notes = _notes,
            };
        }

        private int LineOf(int index)
        {
            // Asked in the order of the text, save for an earlier name, which is counted from the start again.
            if (index < _lineAt)
            {
                _lineAt = 0;
                _line = 1;
            }

            for (; _lineAt < index; _lineAt++)
            {
                _line += _text[_lineAt] == '\n' ? 1 : 0;
            }

            return _line;
        }

        private void Replace(int start, int end, string with)
        {
            _out.Append(_text, _copied, start - _copied);
            _out.Append(with);

            // A name split over lines keeps its lines, so that the compiler's line numbers are those of the original.
            for (int i = start; i < end; i++)
            {
                if (_text[i] == '\n')
                {
                    _out.Append(i > 0 && _text[i - 1] == '\r' ? "\r\n" : "\n");
                }
            }

            _copied = end;
            _changes++;
        }

        private char At(int index) => index < _text.Length ? _text[index] : '\0';

        private void Token(string text, int start, int end) =>
            _tokens?.Add(new CodeToken(text, start, end, LineOf(start)));

        /// <summary>
        /// Scans code from a position. In a hole of an interpolated string (<paramref name="hole"/>) it returns at the brace
        /// that closes the hole.
        /// </summary>
        private int Code(int i, bool hole)
        {
            int braces = 0;
            int parentheses = 0;
            char previous = '\0';
            while (i < _text.Length)
            {
                char c = _text[i];
                if (char.IsWhiteSpace(c))
                {
                    i++;
                    continue;
                }

                if (c == '/' && (At(i + 1) == '/' || At(i + 1) == '*'))
                {
                    int after = At(i + 1) == '/' ? LineComment(i) : BlockComment(i);
                    if (At(i + 2) == At(i + 1))
                    {
                        Crefs(i, after);
                    }

                    i = after;
                    continue;
                }

                if (c == '#' && !hole && FirstOfItsLine(i))
                {
                    i = EndOfLine(i);
                    continue;
                }

                if (c == '"' || c == '$' || (c == '@' && (At(i + 1) == '"' || At(i + 1) == '$')))
                {
                    Token("\"", i, i + 1);
                    i = Literal(i);
                    previous = '"';
                    continue;
                }

                if (c == '\'')
                {
                    i = Character(i);
                    previous = '\'';
                    continue;
                }

                if (char.IsLetter(c) || c == '_' || c == '@')
                {
                    int end = Identifier(i);
                    if (_tokens != null)
                    {
                        Token(_text.Substring(c == '@' ? i + 1 : i, end - (c == '@' ? i + 1 : i)), i, end);
                    }

                    if (
                        previous != '.'
                        && _text.AsSpan(c == '@' ? i + 1 : i, end - (c == '@' ? i + 1 : i)).SequenceEqual("Autodesk")
                    )
                    {
                        end = Name(i, end);
                    }
                    else if (_text.AsSpan(i, end - i).SequenceEqual("AppDomain") && Next(end, out _) == "CreateDomain")
                    {
                        _notes.Add(new CodeNote(CodeNoteKind.FailsOnNet8, LineOf(i), "AppDomain.CreateDomain"));
                    }

                    previous = 'a';
                    i = end;
                    continue;
                }

                if (c == ':' && At(i + 1) == ':')
                {
                    Token("::", i, i + 2);
                    previous = ':';
                    i += 2;
                    continue;
                }

                if (hole)
                {
                    if (c == '(' || c == '[')
                    {
                        parentheses++;
                    }
                    else if (c == ')' || c == ']')
                    {
                        parentheses--;
                    }
                    else if (c == '{')
                    {
                        braces++;
                    }
                    else if (c == '}')
                    {
                        if (braces == 0)
                        {
                            return i;
                        }

                        braces--;
                    }
                    else if (c == ':' && braces == 0 && parentheses == 0)
                    {
                        // The format of the hole is text, up to the brace.
                        while (i < _text.Length && _text[i] != '}' && _text[i] != '\n')
                        {
                            i++;
                        }

                        return i;
                    }
                }

                if (_tokens != null)
                {
                    Token(c.ToString(), i, i + 1);
                }

                previous = c;
                i++;
            }

            return i;
        }

        private bool FirstOfItsLine(int i)
        {
            while (i > 0 && (_text[i - 1] == ' ' || _text[i - 1] == '\t'))
            {
                i--;
            }

            return i == 0 || _text[i - 1] == '\n';
        }

        private int EndOfLine(int i)
        {
            int end = _text.IndexOf('\n', i);
            return end < 0 ? _text.Length : end;
        }

        private int Identifier(int i)
        {
            i++;
            while (i < _text.Length && (char.IsLetterOrDigit(_text[i]) || _text[i] == '_'))
            {
                i++;
            }

            return i;
        }

        private int Trivia(int i)
        {
            while (i < _text.Length)
            {
                if (char.IsWhiteSpace(_text[i]))
                {
                    i++;
                }
                else if (_text[i] == '/' && At(i + 1) == '*')
                {
                    i = BlockComment(i);
                }
                else if (_text[i] == '/' && At(i + 1) == '/')
                {
                    i = EndOfLine(i);
                }
                else
                {
                    break;
                }
            }

            return i;
        }

        /// <summary>The identifier after a dot that follows <paramref name="i"/>, and where it ends; null where there is none.</summary>
        private string Next(int i, out int end)
        {
            end = i;
            int dot = Trivia(i);
            if (At(dot) != '.')
            {
                return null;
            }

            int start = Trivia(dot + 1);
            if (start >= _text.Length || !(char.IsLetter(_text[start]) || _text[start] == '_'))
            {
                return null;
            }

            end = Identifier(start);
            return _text.Substring(start, end - start);
        }

        private int Name(int start, int afterAutodesk)
        {
            string second = Next(afterAutodesk, out int end);
            if (second == "Windows")
            {
                Replace(start, end, "OpenCAD2D.UI");
                return end;
            }

            if (second == "AutoCAD" && Next(end, out int afterThird) != "Interop")
            {
                Replace(start, end, "OpenCAD2D");
                return end;
            }

            var name = new StringBuilder("Autodesk");
            int at = afterAutodesk;
            for (string part = Next(at, out int next); part != null; part = Next(at, out next))
            {
                name.Append('.').Append(part);
                at = next;
            }

            _notes.Add(new CodeNote(CodeNoteKind.NameLeft, LineOf(start), name.ToString()));
            return at;
        }

        private int LineComment(int i)
        {
            int end = EndOfLine(i);
            if (At(i + 2) == '/')
            {
                // A documentation comment: what cref names is code.
                foreach (
                    Match match in Regex.Matches(
                        _text.Substring(i, end - i),
                        @"cref\s*=\s*""([A-Z]:)?(global::)?Autodesk\.(AutoCAD(?!\.Interop)|Windows)"
                    )
                )
                {
                    Group root = match.Groups[3];
                    int from = i + root.Index - "Autodesk.".Length;
                    Replace(from, i + root.Index + root.Length, root.Value == "Windows" ? "OpenCAD2D.UI" : "OpenCAD2D");
                }
            }

            return end;
        }

        // The words of the crefs of a documentation comment: the compiler binds them where it writes the documentation. One
        // with a prefix ("T:...") is taken as it stands and binds nothing.
        private void Crefs(int start, int end)
        {
            if (_crefs == null)
            {
                return;
            }

            foreach (
                Match cref in Regex.Matches(
                    _text.Substring(start, end - start),
                    @"cref\s*=\s*(?<quote>[""'])(?![A-Za-z]:)(?<value>.*?)\k<quote>"
                )
            )
            {
                Group value = cref.Groups["value"];
                foreach (Match word in Regex.Matches(value.Value, @"(?<dot>\.\s*)?(?<![\w])(?<name>[^\W\d]\w*)"))
                {
                    int at = start + value.Index + word.Groups["name"].Index;
                    int line = LineOf(at);
                    if (word.Groups["dot"].Success)
                    {
                        _crefs.Add(new CodeToken(".", at, at, line));
                    }

                    _crefs.Add(new CodeToken(word.Groups["name"].Value, at, at + word.Groups["name"].Length, line));
                }
            }
        }

        private int BlockComment(int i)
        {
            int end = _text.IndexOf("*/", i + 2, StringComparison.Ordinal);
            return end < 0 ? _text.Length : end + 2;
        }

        // Whether a character is the first byte of two.
        private bool Leads(char c) =>
            _codePage switch
            {
                932 => c is >= '\x81' and <= '\x9F' or >= '\xE0' and <= '\xFC',
                936 or 949 or 950 => c is >= '\x81' and <= '\xFE',
                _ => false,
            };

        private int Character(int i)
        {
            if (Leads(At(i + 1)) && At(i + 3) == '\'')
            {
                return i + 4;
            }

            if (At(i + 1) == '\\')
            {
                for (int j = i + 3; j < Math.Min(i + 13, _text.Length); j++)
                {
                    if (_text[j] == '\'')
                    {
                        return j + 1;
                    }
                }
            }

            return At(i + 2) == '\'' ? i + 3 : i + 1;
        }

        private int Literal(int i)
        {
            int dollars = 0;
            bool verbatim = false;
            int at = i;
            while (At(at) == '$' || At(at) == '@')
            {
                dollars += At(at) == '$' ? 1 : 0;
                verbatim |= At(at) == '@';
                at++;
            }

            if (At(at) != '"')
            {
                return i + 1;
            }

            int quotes = 0;
            while (At(at + quotes) == '"')
            {
                quotes++;
            }

            bool raw = quotes >= 3 && !verbatim;
            if (!raw)
            {
                quotes = 1;
            }

            int body = at + quotes;
            int j = body;
            while (j < _text.Length)
            {
                char c = _text[j];
                if (Leads(c))
                {
                    j += 2;
                    continue;
                }

                if (c == '"')
                {
                    if (raw)
                    {
                        int run = 1;
                        while (At(j + run) == '"')
                        {
                            run++;
                        }

                        if (run >= quotes)
                        {
                            break;
                        }

                        j += run;
                        continue;
                    }

                    if (verbatim && At(j + 1) == '"')
                    {
                        j += 2;
                        continue;
                    }

                    break;
                }

                if (c == '\\' && !verbatim && !raw)
                {
                    j += 2;
                    continue;
                }

                // A string of one line that is not closed, as in text of a branch that is not built, ends with its line.
                if (c == '\n' && !verbatim && !raw)
                {
                    return j;
                }

                if (c == '{' && dollars > 0)
                {
                    int run = 1;
                    while (At(j + run) == '{')
                    {
                        run++;
                    }

                    if (raw ? run >= dollars : run % 2 == 1)
                    {
                        j = Code(j + run, true);
                        j += raw ? dollars : 1;
                        continue;
                    }

                    j += run;
                    continue;
                }

                j++;
            }

            int close = Math.Min(j, _text.Length);
            if (dollars == 0)
            {
                StringLiteral(body, close);
            }

            return Math.Min(close + quotes, _text.Length);
        }

        private void StringLiteral(int start, int end)
        {
            string value = _text.Substring(start, end - start);
            if (TypeName.IsMatch(value))
            {
                string changed = Regex.Replace(value, @"^Autodesk\.AutoCAD", "OpenCAD2D", RegexOptions.IgnoreCase);
                changed = Regex.Replace(changed, @"^Autodesk\.Windows", "OpenCAD2D.UI", RegexOptions.IgnoreCase);
                changed = Regex.Replace(changed, @"\s*,.*$", ", OpenCAD2D.Mgd");
                _notes.Add(new CodeNote(CodeNoteKind.StringChanged, LineOf(start), value));
                Replace(start, end, changed);
                return;
            }

            string name = value.Substring(value.LastIndexOfAny(new[] { '\\', '/' }) + 1);
            if (
                NativeLibrary.IsMatch(name) && (_imports || name.Equals("acad.exe", StringComparison.OrdinalIgnoreCase))
            )
            {
                _notes.Add(
                    new CodeNote(_imports ? CodeNoteKind.Native : CodeNoteKind.AcadProgram, LineOf(start), value)
                );
            }
            else if (ProgramId.IsMatch(value))
            {
                _notes.Add(new CodeNote(CodeNoteKind.Com, LineOf(start), value));
            }
            else if (value.Contains("Autodesk", StringComparison.OrdinalIgnoreCase))
            {
                _notes.Add(new CodeNote(CodeNoteKind.StringLeft, LineOf(start), value));
            }
        }
    }
}
