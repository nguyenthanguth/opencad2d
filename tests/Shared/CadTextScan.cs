using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace OpenCAD2D.TextGuard
{
    /// <summary>A part of a text written in the code: words, a value put among them, or words chosen by a count.</summary>
    public sealed class CadTextPiece
    {
        /// <summary>The words, null where the part is a value or a count's choice.</summary>
        public string Words;

        /// <summary>The value, and for a count's choice the count.</summary>
        public ExpressionSyntax Value;

        /// <summary>The alignment of the value with its comma, and its format with its colon; empty for none.</summary>
        public string Alignment = string.Empty,
            Format = string.Empty;

        /// <summary>The parts said for one and for any other number, null where the part is no choice.</summary>
        public List<CadTextPiece> One,
            Other;

        /// <summary>Why the part cannot be put into a sentence with placeholders, null where it can.</summary>
        public string Fault;
    }

    /// <summary>A text written in a C# file.</summary>
    public sealed class CadText
    {
        /// <summary>The file, from the root of the repository, with forward slashes.</summary>
        public string Path;

        /// <summary>The line, from 1.</summary>
        public int Line;

        /// <summary>Whether it is for translating.</summary>
        public CadTextClass Class;

        /// <summary>What it is: a line written, a prompt, a refusal, a label and so on.</summary>
        public string Kind;

        /// <summary>The rule or the place that says its class.</summary>
        public string Rule;

        /// <summary>The words with their placeholders, as en.json would have them.</summary>
        public string Text;

        /// <summary>The expression the text is.</summary>
        public ExpressionSyntax Node;

        /// <summary>The parts of the text.</summary>
        public List<CadTextPiece> Pieces;

        /// <summary>Whether the guard counts it: for translating, or a sentence in a place nobody has judged.</summary>
        public bool Guarded =>
            Class == CadTextClass.Translate || (Class == CadTextClass.Unsure && CadTextRules.IsProse(Text));

        /// <inheritdoc />
        public override string ToString() => $"line {Line} [{Kind}] \"{Text.Replace("\n", "\\n")}\"";
    }

    /// <summary>
    /// Finds the texts written straight into C# files and says of each whether a user reads it, by the syntax alone: where
    /// it goes to says what it is. A method or a constructor that hands one of its strings on to such a place is such a
    /// place itself. The guard of the language files and the tool that moves the texts into them both go by this.
    /// </summary>
    public sealed class CadTextScan
    {
        private const string UiNames =
            @"(?i)(refusal|refused|error|problem|warning|message|notice|question|headline|caption|title|header|tooltip|"
            + @"heading|hint|note|status|label)$";

        private static readonly string[] ProgrammerExceptions =
        {
            "ArgumentException",
            "ArgumentNullException",
            "ArgumentOutOfRangeException",
            "InvalidEnumArgumentException",
            "ObjectDisposedException",
            "NotImplementedException",
        };

        private static readonly string[] StringOperations =
        {
            "StartsWith",
            "EndsWith",
            "Contains",
            "IndexOf",
            "LastIndexOf",
            "Equals",
            "Replace",
            "Split",
            "Trim",
            "TrimStart",
            "TrimEnd",
            "Compare",
            "CompareOrdinal",
            "IsMatch",
            "Match",
            "Matches",
            "Parse",
            "TryParse",
            "ParseExact",
            "TryParseExact",
            "ToString",
            "ContainsKey",
            "TryGetValue",
            "GetManifestResourceStream",
        };

        // What makes another string of a text before it is used.
        private static readonly string[] Changes =
        {
            "PadLeft",
            "PadRight",
            "ToUpper",
            "ToUpperInvariant",
            "ToLower",
            "ToLowerInvariant",
            "Trim",
            "TrimStart",
            "TrimEnd",
            "Insert",
        };

        private static readonly string[] MessageLists =
        {
            "said",
            "problems",
            "notes",
            "warnings",
            "reasons",
            "errors",
            "messages",
            "lines",
        };

        private sealed class Sink
        {
            public int Fewest,
                Most;
            public string Kind;
        }

        // The methods and constructors that hand a string on to a user: class, method (".ctor") and the string's place.
        private readonly Dictionary<string, Sink> _sinks = new Dictionary<string, Sink>(StringComparer.Ordinal);
        private readonly Dictionary<string, List<string>> _bases = new Dictionary<string, List<string>>(
            StringComparer.Ordinal
        );

        /// <summary>The texts of the files, in the order of the files given and of their lines.</summary>
        public static List<CadText> Scan(IReadOnlyList<KeyValuePair<string, SyntaxTree>> files)
        {
            var scan = new CadTextScan();
            scan.Learn(files);
            var found = new List<CadText>();

            foreach (KeyValuePair<string, SyntaxTree> file in files)
            {
                found.AddRange(scan.Read(file.Key, file.Value));
            }

            return found;
        }

        /// <summary>A file's tree as the scan reads it.</summary>
        public static SyntaxTree Parse(string text, string path) =>
            CSharpSyntaxTree.ParseText(
                text,
                new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: new[] { "NET8_0_OR_GREATER" }),
                path
            );

        // Which methods hand a string on, found over and over until nothing more is found.
        private void Learn(IReadOnlyList<KeyValuePair<string, SyntaxTree>> files)
        {
            var methods = new List<(string Class, string Name, ParameterListSyntax Parameters, SyntaxNode Body)>();

            foreach (KeyValuePair<string, SyntaxTree> file in files)
            {
                foreach (SyntaxNode node in file.Value.GetRoot().DescendantNodes())
                {
                    switch (node)
                    {
                        case TypeDeclarationSyntax type when type.BaseList != null:
                            if (!_bases.TryGetValue(type.Identifier.Text, out List<string> bases))
                            {
                                _bases[type.Identifier.Text] = bases = new List<string>();
                            }

                            bases.AddRange(type.BaseList.Types.Select(t => SimpleName(t.Type)));
                            break;
                        case MethodDeclarationSyntax method:
                            methods.Add(
                                (ClassOf(method), method.Identifier.Text, method.ParameterList, (SyntaxNode)method)
                            );
                            break;
                        case ConstructorDeclarationSyntax constructor:
                            methods.Add((ClassOf(constructor), ".ctor", constructor.ParameterList, constructor));
                            break;
                        case LocalFunctionStatementSyntax local:
                            methods.Add((ClassOf(local), local.Identifier.Text, local.ParameterList, local));
                            break;
                    }
                }
            }

            foreach (
                string name in new[]
                {
                    "ForPoint",
                    "ForDistance",
                    "ForAngle",
                    "ForSelection",
                    "ForEntity",
                    "ForKeyword",
                    "ForKeywordOrText",
                    "ForString",
                    "ForInPlaceEdit",
                    "ForWaiting",
                    "ForInteger",
                }
            )
            {
                _sinks["CadPrompt." + name + "#0"] = new Sink { Most = 99, Kind = "prompt" };
            }

            Known("CadCommandContext", "Write", "written");
            Known("CadCommandSession", "Write", "written");
            Known("CadCommandContext", "LongWork", "progress");
            Known("CadCommandSession", "LongWork", "progress");
            Known("CadEditResult", "Refuse", "refusal");
            Known("CadPropertyRow", ".ctor", "row");
            Known("CadPropertyGroup", ".ctor", "row");

            for (int round = 0; round < 6; round++)
            {
                bool more = false;

                foreach (var method in methods)
                {
                    more |= Learn(method.Class, method.Name, method.Parameters, method.Body);
                }

                if (!more)
                {
                    break;
                }
            }
        }

        private void Known(string type, string method, string kind) =>
            _sinks[type + "." + method + "#0"] = new Sink { Most = 99, Kind = kind };

        private bool Learn(string type, string name, ParameterListSyntax parameters, SyntaxNode method)
        {
            var strings = new Dictionary<string, int>(StringComparer.Ordinal);

            for (int i = 0; i < parameters.Parameters.Count; i++)
            {
                ParameterSyntax parameter = parameters.Parameters[i];

                if (parameter.Type?.ToString().TrimEnd('?') == "string")
                {
                    strings[parameter.Identifier.Text] = i;
                }
            }

            if (strings.Count == 0)
            {
                return false;
            }

            bool more = false;

            foreach (IdentifierNameSyntax use in method.DescendantNodes().OfType<IdentifierNameSyntax>())
            {
                if (!strings.TryGetValue(use.Identifier.Text, out int index))
                {
                    continue;
                }

                var said = Place(Climb(use));

                if (said.Class != CadTextClass.Translate)
                {
                    continue;
                }

                int fewest = parameters.Parameters.Count(p => p.Default == null);
                int most = parameters.Parameters.Count;
                string key = type + "." + name + "#" + index;

                if (!_sinks.TryGetValue(key, out Sink sink))
                {
                    _sinks[key] = new Sink
                    {
                        Fewest = fewest,
                        Most = most,
                        Kind = said.Kind,
                    };
                    more = true;
                }
                else if (fewest < sink.Fewest || most > sink.Most)
                {
                    sink.Fewest = Math.Min(sink.Fewest, fewest);
                    sink.Most = Math.Max(sink.Most, most);
                    more = true;
                }
            }

            return more;
        }

        private static string ClassOf(SyntaxNode node) =>
            node.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.Text ?? string.Empty;

        private static string SimpleName(SyntaxNode type)
        {
            switch (type)
            {
                case QualifiedNameSyntax qualified:
                    return qualified.Right.Identifier.Text;
                case SimpleNameSyntax simple:
                    return simple.Identifier.Text;
                case NullableTypeSyntax nullable:
                    return SimpleName(nullable.ElementType);
                default:
                    return type.ToString();
            }
        }

        // The whole expression a string is a part of, up to where it is handed on.
        private static ExpressionSyntax Climb(ExpressionSyntax node)
        {
            while (true)
            {
                switch (node.Parent)
                {
                    case ParenthesizedExpressionSyntax parenthesized:
                        node = parenthesized;
                        continue;
                    case BinaryExpressionSyntax binary
                        when binary.IsKind(SyntaxKind.AddExpression) || binary.IsKind(SyntaxKind.CoalesceExpression):
                        node = binary;
                        continue;
                    case ConditionalExpressionSyntax conditional when conditional.Condition != node:
                        node = conditional;
                        continue;
                    case SwitchExpressionArmSyntax arm when arm.Expression == node:
                        node = (ExpressionSyntax)arm.Parent;
                        continue;
                    default:
                        return node;
                }
            }
        }

        private List<CadText> Read(string path, SyntaxTree tree)
        {
            var found = new List<CadText>();
            var seen = new HashSet<SyntaxNode>();
            var text = tree.GetText();
            SyntaxNode root = tree.GetRoot();

            foreach (SyntaxNode node in root.DescendantNodes())
            {
                bool literal = node.IsKind(SyntaxKind.StringLiteralExpression);

                if (!literal && !(node is InterpolatedStringExpressionSyntax))
                {
                    continue;
                }

                // Words inside a hole belong to the sentence around them.
                if (node.Ancestors().Any(a => a is InterpolationSyntax))
                {
                    continue;
                }

                ExpressionSyntax whole = Climb((ExpressionSyntax)node);

                if (!seen.Add(whole))
                {
                    continue;
                }

                (CadTextClass Class, string Kind, string Rule) place = Place(whole);

                foreach (ExpressionSyntax unit in Units(whole))
                {
                    List<CadTextPiece> pieces = Pieces(unit);
                    string said = Template(pieces);
                    var item = new CadText
                    {
                        Path = path,
                        Line = text.Lines.GetLineFromPosition(unit.SpanStart).LineNumber + 1,
                        Node = unit,
                        Pieces = pieces,
                        Text = said,
                        Class = place.Class,
                        Kind = place.Kind,
                        Rule = place.Rule,
                    };

                    string words = CadTextRules.HasKeywords(said)
                        ? Regex.Replace(said, @"\[[^\]]*\]", " ", RegexOptions.CultureInvariant)
                        : said;
                    // Words chosen in a hole are words of the sentence, whatever stands around the hole.
                    string no = pieces.Any(p => p.Fault != null)
                        ? null
                        : CadTextRules.NotWords(words)
                            ?? (pieces.Any(p => p.Words?.Length > 0 || p.One != null) ? null : "no words");

                    if (no == null && !HasOwnWords(pieces))
                    {
                        no = "no words";
                    }

                    if (no != null)
                    {
                        item.Class = CadTextClass.Keep;
                        item.Rule = no;
                    }
                    else if (item.Class != CadTextClass.Keep && Marked(text, unit))
                    {
                        item.Class = CadTextClass.Keep;
                        item.Rule = "said so on its line";
                    }

                    found.Add(item);
                }
            }

            return found;
        }

        private static bool HasOwnWords(List<CadTextPiece> pieces) =>
            pieces.Any(p =>
                (p.Words != null && CadTextRules.HasWords(p.Words))
                || (p.One != null && (HasOwnWords(p.One) || HasOwnWords(p.Other)))
                || p.Fault != null
            );

        private static bool Marked(Microsoft.CodeAnalysis.Text.SourceText text, SyntaxNode node)
        {
            int line = text.Lines.GetLineFromPosition(node.SpanStart).LineNumber;

            return text.Lines[line].ToString().IndexOf("// " + CadTextRules.Marker, StringComparison.Ordinal) >= 0
                || line > 0
                    && text.Lines[line - 1]
                        .ToString()
                        .TrimStart()
                        .StartsWith("// " + CadTextRules.Marker, StringComparison.Ordinal);
        }

        // The texts of an expression: a choice between two sentences is two, unless a count chooses between them.
        private static IEnumerable<ExpressionSyntax> Units(ExpressionSyntax node)
        {
            switch (node)
            {
                case ParenthesizedExpressionSyntax parenthesized:
                    return Units(parenthesized.Expression);
                case ConditionalExpressionSyntax conditional when CountedSentences(conditional) != null:
                    return new[] { node };
                case ConditionalExpressionSyntax conditional:
                    return Units(conditional.WhenTrue).Concat(Units(conditional.WhenFalse));
                case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.CoalesceExpression):
                    return Units(binary.Left).Concat(Units(binary.Right));
                case SwitchExpressionSyntax choice:
                    return choice.Arms.SelectMany(a => Units(a.Expression));
                default:
                    return HasString(node) ? new[] { node } : Enumerable.Empty<ExpressionSyntax>();
            }
        }

        private static bool HasString(SyntaxNode node) =>
            node.DescendantNodesAndSelf()
                .Any(n => n.IsKind(SyntaxKind.StringLiteralExpression) || n is InterpolatedStringExpressionSyntax);

        // "n == 1" or "n != 1": the count, and whether one is the first branch.
        private static ExpressionSyntax CountOf(ExpressionSyntax condition, out bool first)
        {
            first = false;

            if (condition is ParenthesizedExpressionSyntax parenthesized)
            {
                return CountOf(parenthesized.Expression, out first);
            }

            if (
                !(condition is BinaryExpressionSyntax binary)
                || !(binary.IsKind(SyntaxKind.EqualsExpression) || binary.IsKind(SyntaxKind.NotEqualsExpression))
            )
            {
                return null;
            }

            first = binary.IsKind(SyntaxKind.EqualsExpression);

            if (binary.Right.ToString() == "1")
            {
                return binary.Left;
            }

            return binary.Left.ToString() == "1" ? binary.Right : null;
        }

        private static bool IsText(ExpressionSyntax node)
        {
            switch (node)
            {
                case ParenthesizedExpressionSyntax parenthesized:
                    return IsText(parenthesized.Expression);
                case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AddExpression):
                    return HasString(binary);
                default:
                    return node.IsKind(SyntaxKind.StringLiteralExpression)
                        || node is InterpolatedStringExpressionSyntax;
            }
        }

        // "n == 1 ? "1 object" : $"{n} objects"": one sentence in two forms, known by the count standing in one of them.
        private static CadTextPiece CountedSentences(ConditionalExpressionSyntax node)
        {
            ExpressionSyntax count = CountOf(node.Condition, out bool first);

            if (count == null || !IsText(node.WhenTrue) || !IsText(node.WhenFalse))
            {
                return null;
            }

            var choice = new CadTextPiece
            {
                Value = count,
                One = Pieces(first ? node.WhenTrue : node.WhenFalse),
                Other = Pieces(first ? node.WhenFalse : node.WhenTrue),
            };
            return choice.Other.Any(p => p.Value?.ToString() == count.ToString()) ? choice : null;
        }

        /// <summary>The parts of a text: what is joined by <c>+</c>, and the holes of an interpolation.</summary>
        public static List<CadTextPiece> Pieces(ExpressionSyntax node)
        {
            var pieces = new List<CadTextPiece>();
            Add(node, pieces);
            return pieces;
        }

        private static void Add(ExpressionSyntax node, List<CadTextPiece> pieces)
        {
            switch (node)
            {
                case ParenthesizedExpressionSyntax parenthesized when IsText(parenthesized.Expression):
                    Add(parenthesized.Expression, pieces);
                    return;
                case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AddExpression) && HasString(binary):
                    Add(binary.Left, pieces);
                    Add(binary.Right, pieces);
                    return;
                case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression):
                    pieces.Add(new CadTextPiece { Words = literal.Token.ValueText });
                    return;
                case InterpolatedStringExpressionSyntax interpolated:
                    foreach (InterpolatedStringContentSyntax content in interpolated.Contents)
                    {
                        if (content is InterpolatedStringTextSyntax words)
                        {
                            // A doubled brace of an interpolation is one brace of the words.
                            string value = words.TextToken.ValueText.Replace("{{", "{").Replace("}}", "}");
                            pieces.Add(new CadTextPiece { Words = value });
                            continue;
                        }

                        var hole = (InterpolationSyntax)content;
                        CadTextPiece piece = Value(hole.Expression);
                        piece.Alignment = hole.AlignmentClause?.ToString() ?? string.Empty;
                        piece.Format = hole.FormatClause?.ToString() ?? string.Empty;
                        pieces.Add(piece);
                    }

                    return;
                case ConditionalExpressionSyntax conditional when CountedSentences(conditional) is CadTextPiece counted:
                    pieces.Add(counted);
                    return;
                default:
                    pieces.Add(Value(node));
                    return;
            }
        }

        // A value among the words: the choice of a count, or anything that has no words of its own.
        private static CadTextPiece Value(ExpressionSyntax node)
        {
            ExpressionSyntax bare = node;

            while (bare is ParenthesizedExpressionSyntax parenthesized)
            {
                bare = parenthesized.Expression;
            }

            if (
                bare is ConditionalExpressionSyntax conditional
                && CountOf(conditional.Condition, out bool first) is ExpressionSyntax count
                && conditional.WhenTrue.IsKind(SyntaxKind.StringLiteralExpression)
                && conditional.WhenFalse.IsKind(SyntaxKind.StringLiteralExpression)
            )
            {
                return new CadTextPiece
                {
                    Value = count,
                    One = Pieces(first ? conditional.WhenTrue : conditional.WhenFalse),
                    Other = Pieces(first ? conditional.WhenFalse : conditional.WhenTrue),
                };
            }

            bool words = bare.DescendantNodesAndSelf().Any(IsWordsInAValue);
            return new CadTextPiece { Value = node, Fault = words ? "words chosen or made inside a sentence" : null };
        }

        private static bool IsWordsInAValue(SyntaxNode node)
        {
            string value;

            if (node is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
            {
                value = literal.Token.ValueText;
            }
            else if (node is InterpolatedStringTextSyntax words)
            {
                value = words.TextToken.ValueText;
            }
            else
            {
                return false;
            }

            // A format of a number or a date is no word.
            var call = node.Parent?.Parent?.Parent as InvocationExpressionSyntax;
            return CadTextRules.NotWords(value) == null
                && !(call != null && call.Expression.ToString().EndsWith("ToString", StringComparison.Ordinal));
        }

        /// <summary>The words with the placeholders they would have in en.json, the forms of a count's other number.</summary>
        public static string Template(List<CadTextPiece> pieces) => Template(pieces, false);

        /// <summary>The words with placeholders, of the form for one or for any other number.</summary>
        public static string Template(List<CadTextPiece> pieces, bool one)
        {
            string count = Flat(pieces, one).FirstOrDefault(p => p.One != null)?.Value.ToString();
            int next = count == null ? 0 : 1;
            var built = new StringBuilder();

            foreach (CadTextPiece piece in Flat(pieces, one))
            {
                if (piece.Words != null)
                {
                    built.Append(piece.Words);
                }
                else if (piece.One == null)
                {
                    int index = piece.Value.ToString() == count ? 0 : next++;
                    built
                        .Append('{')
                        .Append(index.ToString(CultureInfo.InvariantCulture))
                        .Append(piece.Alignment)
                        .Append(piece.Format)
                        .Append('}');
                }
            }

            return built.ToString();
        }

        // The parts in the order they are said, a count's choice opened for one form, the count named once before it.
        private static IEnumerable<CadTextPiece> Flat(List<CadTextPiece> pieces, bool one)
        {
            foreach (CadTextPiece piece in pieces)
            {
                if (piece.One == null)
                {
                    yield return piece;
                    continue;
                }

                yield return new CadTextPiece
                {
                    Value = piece.Value,
                    One = piece.One,
                    Other = piece.Other,
                };

                foreach (CadTextPiece inner in Flat(one ? piece.One : piece.Other, one))
                {
                    yield return inner;
                }
            }
        }

        private static (CadTextClass, string, string) Keep(string rule) => (CadTextClass.Keep, "kept", rule);

        private static (CadTextClass, string, string) Doubt(string rule) => (CadTextClass.Unsure, "unsure", rule);

        private static (CadTextClass, string, string) Say(string kind, string rule) =>
            (CadTextClass.Translate, kind, rule);

        // What the place an expression stands in says of its words.
        private (CadTextClass Class, string Kind, string Rule) Place(ExpressionSyntax node)
        {
            string path = node.SyntaxTree.FilePath.Replace('\\', '/');

            if (path.Contains("/OpenCAD2D.Core/Lisp/"))
            {
                return Keep("read by AutoLISP");
            }

            if (path.Contains("/OpenCAD2D.Core/Remote/"))
            {
                return Keep("read by Remote");
            }

            SyntaxNode parent = node.Parent;

            if (node.Ancestors().Any(a => a is AttributeSyntax))
            {
                return Keep("an attribute");
            }

            switch (parent)
            {
                case ArgumentSyntax argument:
                    return Argument(argument);
                case AssignmentExpressionSyntax assignment when assignment.Right == node:
                    return Assignment(assignment, path);
                case AssignmentExpressionSyntax _:
                    return Keep("compared with or stored by");
                case EqualsValueClauseSyntax value:
                    return Initial(value);
                case ReturnStatementSyntax _:
                case ArrowExpressionClauseSyntax _:
                case LambdaExpressionSyntax _:
                    return Returned(node);
                case BinaryExpressionSyntax _:
                case CaseSwitchLabelSyntax _:
                case ConstantPatternSyntax _:
                case PatternSyntax _:
                    return Keep("compared with");
                case MemberAccessExpressionSyntax member
                    when member.Parent is InvocationExpressionSyntax && Changes.Contains(member.Name.Identifier.Text):
                    return Doubt("changed before it is used");
                case MemberAccessExpressionSyntax _:
                case ElementAccessExpressionSyntax _:
                    return Keep("an operand of a string operation");
                case InitializerExpressionSyntax list:
                    return Keywords(list, path) ? Keep("a keyword of a prompt") : Doubt("an item of a list or a table");
                case YieldStatementSyntax _ when path.EndsWith("/CadCommands.Inquiry.cs", StringComparison.Ordinal):
                    return Say("written", "a line of a listing");
                case ThrowExpressionSyntax _:
                    return Doubt("thrown");
                default:
                    return Doubt("a place not known: " + parent?.Kind());
            }
        }

        // A list given to a prompt, or one a command keeps under a name that says it holds its keywords.
        private static bool Keywords(InitializerExpressionSyntax list, string path)
        {
            SyntaxNode node = list.Parent;

            while (node is ConditionalExpressionSyntax || node?.Parent is ConditionalExpressionSyntax)
            {
                node = node.Parent;
            }

            if (
                node.Parent is ArgumentSyntax argument
                && argument.Parent.Parent is InvocationExpressionSyntax call
                && call.Expression is MemberAccessExpressionSyntax member
                && member.Expression.ToString().EndsWith("CadPrompt", StringComparison.Ordinal)
            )
            {
                return true;
            }

            var variable = list.Ancestors().OfType<VariableDeclaratorSyntax>().FirstOrDefault();
            return variable != null
                && path.Contains("/OpenCAD2D.Core/Editing/")
                && Regex.IsMatch(variable.Identifier.Text, @"(?i)(keywords?|choices|yesNo|answers)$");
        }

        private (CadTextClass, string, string) Returned(ExpressionSyntax node)
        {
            string member = null;

            foreach (SyntaxNode outer in node.Ancestors())
            {
                if (outer is MethodDeclarationSyntax method)
                {
                    member = method.Identifier.Text;
                }
                else if (outer is PropertyDeclarationSyntax property)
                {
                    member = property.Identifier.Text;
                }
                else if (outer is LocalFunctionStatementSyntax local)
                {
                    member = local.Identifier.Text;
                }

                if (member != null)
                {
                    break;
                }
            }

            if (
                member != null
                && (Regex.IsMatch(member, UiNames) || member.StartsWith("Why", StringComparison.Ordinal))
            )
            {
                return Say(KindOfName(member), "returned by " + member);
            }

            return Doubt("returned by a method");
        }

        private static string KindOfName(string name)
        {
            string lower = name.ToLowerInvariant();

            if (lower.EndsWith("tooltip", StringComparison.Ordinal))
            {
                return "tooltip";
            }

            if (lower.EndsWith("title", StringComparison.Ordinal))
            {
                return "title";
            }

            if (
                lower.EndsWith("error", StringComparison.Ordinal)
                || lower.EndsWith("refusal", StringComparison.Ordinal)
                || lower.EndsWith("refused", StringComparison.Ordinal)
                || lower.EndsWith("problem", StringComparison.Ordinal)
                || lower.StartsWith("why", StringComparison.Ordinal)
            )
            {
                return "refusal";
            }

            return "label";
        }

        private (CadTextClass, string, string) Initial(EqualsValueClauseSyntax value)
        {
            if (value.Parent is ParameterSyntax)
            {
                return Doubt("a default of a parameter");
            }

            if (value.Parent is VariableDeclaratorSyntax variable)
            {
                if (
                    variable.Parent?.Parent is FieldDeclarationSyntax field
                        && field.Modifiers.Any(SyntaxKind.ConstKeyword)
                    || variable.Parent?.Parent is LocalDeclarationStatementSyntax local && local.IsConst
                )
                {
                    return Doubt("a const");
                }

                string name = variable.Identifier.Text;

                if (Regex.IsMatch(name, UiNames))
                {
                    return Say(KindOfName(name), "kept in " + name);
                }
            }

            return Doubt("kept in a variable");
        }

        private (CadTextClass, string, string) Assignment(AssignmentExpressionSyntax assignment, string path)
        {
            if (!assignment.IsKind(SyntaxKind.SimpleAssignmentExpression))
            {
                return Doubt("added to a text");
            }

            if (
                assignment.Parent is InitializerExpressionSyntax initializer
                && initializer.Parent is ObjectCreationExpressionSyntax creation
                && SimpleName(creation.Type).StartsWith("Dxf", StringComparison.Ordinal)
            )
            {
                return Keep("written into the drawing");
            }

            string name =
                assignment.Left is MemberAccessExpressionSyntax member ? member.Name.Identifier.Text
                : assignment.Left is IdentifierNameSyntax identifier ? identifier.Identifier.Text
                : null;

            if (name == null)
            {
                return Described(assignment)
                    ? Say("label", "the description of a variable")
                    : Doubt("an item of a table");
            }

            bool window = path.Contains("/OpenCAD2D.Wpf/");

            if (Regex.IsMatch(name, UiNames) || (window && Regex.IsMatch(name, @"^(Content|Label|Text|Description)$")))
            {
                return Say(KindOfName(name), "set to " + name);
            }

            return Doubt("set to " + name);
        }

        // ["MIRRTEXT"] = "Mirror text with the object", ["Dimtad"] = "...": what a system variable does, which its
        // editor shows.
        private static bool Described(AssignmentExpressionSyntax assignment) =>
            assignment.Left is ImplicitElementAccessSyntax element
            && element.ArgumentList.Arguments.Count == 1
            && element.ArgumentList.Arguments[0].Expression is LiteralExpressionSyntax name
            && Regex.IsMatch(name.Token.ValueText, @"^(\$?[A-Z][A-Z0-9_]{2,}|Dim[a-z0-9]+)$")
            && assignment.Right is LiteralExpressionSyntax value
            && CadTextRules.IsProse(value.Token.ValueText);

        private (CadTextClass, string, string) Argument(ArgumentSyntax argument)
        {
            var list = argument.Parent as BaseArgumentListSyntax;

            if (list == null)
            {
                return Doubt("a part of a tuple");
            }

            int index = list.Arguments.IndexOf(argument);

            switch (list.Parent)
            {
                case ElementAccessExpressionSyntax _:
                case ElementBindingExpressionSyntax _:
                    return Keep("a key of a table");
                case InvocationExpressionSyntax call:
                    return Call(call, index, list.Arguments.Count);
                case ObjectCreationExpressionSyntax creation:
                    return Made(SimpleName(creation.Type), index, list.Arguments.Count);
                case ConstructorInitializerSyntax initializer:
                    string own = ClassOf(initializer);

                    if (
                        initializer.IsKind(SyntaxKind.BaseConstructorInitializer)
                        && _bases.TryGetValue(own, out List<string> bases)
                    )
                    {
                        own = bases[0];
                    }

                    return own.EndsWith("Exception", StringComparison.Ordinal)
                        ? Doubt("an exception")
                        : Made(own, index, list.Arguments.Count);
                default:
                    return Doubt("given to a constructor whose type is not written");
            }
        }

        private (CadTextClass, string, string) Made(string type, int index, int count)
        {
            if (ProgrammerExceptions.Contains(type))
            {
                return Keep("an exception for programmers (D9)");
            }

            if (type == "LispException")
            {
                return Keep("read by AutoLISP");
            }

            if (type == "Refusal")
            {
                return Keep("read by Remote");
            }

            if (type.StartsWith("Dxf", StringComparison.Ordinal))
            {
                return Keep("written into the drawing");
            }

            if (type == "XElement" || type == "XAttribute" || type == "Regex")
            {
                return Keep("a file or a pattern");
            }

            if (type == "CadCalcException")
            {
                return Say("refusal", type);
            }

            if (
                _sinks.TryGetValue(type + "..ctor#" + index, out Sink sink)
                && count >= sink.Fewest
                && count <= sink.Most
            )
            {
                return Say(sink.Kind, "new " + type);
            }

            return type.EndsWith("Exception", StringComparison.Ordinal)
                ? Doubt("an exception, shown to the user or not")
                : Doubt("given to new " + type);
        }

        private (CadTextClass, string, string) Call(InvocationExpressionSyntax call, int index, int count)
        {
            string name = null;
            string receiver = null;

            switch (call.Expression)
            {
                case MemberAccessExpressionSyntax member:
                    name = member.Name.Identifier.Text;
                    receiver = member.Expression.ToString();
                    break;
                case MemberBindingExpressionSyntax binding:
                    name = binding.Name.Identifier.Text;
                    receiver = string.Empty;
                    break;
                case SimpleNameSyntax simple:
                    name = simple.Identifier.Text;
                    break;
                default:
                    return Doubt("given to a delegate");
            }

            string last = receiver?.Substring(receiver.LastIndexOf('.') + 1);

            if (last == "CadTexts")
            {
                // The key, and a prompt's keywords and default; Join's parts and every value are texts.
                bool key = name != "Join" && (index == 0 || name == "Prompt" && index <= 2);
                return key ? Keep("a key or a keyword of CadTexts") : Doubt("a value of a text");
            }

            // "ANSI D", "ISO full bleed A1": a paper's name is written into the page setup.
            if (name == "InchSheet" || name == "MmSheet")
            {
                return Keep("a paper's name");
            }

            if (name == "nameof")
            {
                return Keep("a name");
            }

            if (
                last == "GeometryHelperLog"
                || last == "CadCrashLog"
                || last == "Debug"
                || last == "Trace"
                || (receiver != null && receiver.StartsWith("Console", StringComparison.Ordinal))
            )
            {
                return Keep("a log");
            }

            if (last == "Guard")
            {
                return Keep("an exception for programmers (D9)");
            }

            // A format is the text its own call hands on.
            if (name == "Format" && (last == "string" || last == "String"))
            {
                return index <= 1 ? Place(Climb(call)) : Doubt("a value of a format");
            }

            if (name == "Is" && count == 1)
            {
                return Keep("a keyword compared with");
            }

            if (name == "Replace" && index > 0 && index == count - 1)
            {
                return Doubt("put into a text");
            }

            if (StringOperations.Contains(name) || last == "Path" || last == "File" || last == "Directory")
            {
                return Keep("an operand of a string operation, a format or a path");
            }

            if (name == "Refusing")
            {
                return Say("refusal", "Refusing");
            }

            if (last == "MessageBox" && name == "Show")
            {
                return Say("message", "MessageBox.Show");
            }

            if (name == "Add" && MessageLists.Contains(last?.TrimStart('_')))
            {
                return Say("message", "added to " + last);
            }

            foreach (string type in Receivers(call, last))
            {
                if (_sinks.TryGetValue(type + "." + name + "#" + index, out Sink sink))
                {
                    if (count >= sink.Fewest && count <= sink.Most)
                    {
                        return Say(sink.Kind, type + "." + name);
                    }
                }
            }

            if (last == "CadPrompt" && index > 0)
            {
                return Keep("a keyword or a default of a prompt");
            }

            return Doubt("given to " + name);
        }

        // The classes a call may be of: the ones around it and their bases for a bare name, else the one named.
        private IEnumerable<string> Receivers(InvocationExpressionSyntax call, string receiver)
        {
            switch (receiver)
            {
                case null:
                case "this":
                case "base":
                    var seen = new List<string>(
                        call.Ancestors().OfType<TypeDeclarationSyntax>().Select(t => t.Identifier.Text)
                    );

                    for (int i = 0; i < seen.Count && i < 16; i++)
                    {
                        if (_bases.TryGetValue(seen[i], out List<string> bases))
                        {
                            seen.AddRange(bases.Where(b => !seen.Contains(b)));
                        }
                    }

                    return seen;
                case "c":
                case "context":
                case "Context":
                    return new[] { "CadCommandContext" };
                case "session":
                case "Session":
                case "_session":
                    return new[] { "CadCommandSession" };
                case "main":
                case "_main":
                    return new[] { "MainViewModel" };
                default:
                    return new[] { receiver };
            }
        }
    }
}
