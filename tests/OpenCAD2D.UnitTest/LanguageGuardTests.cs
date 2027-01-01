using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using OpenCAD2D.TextGuard;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    // Reading all the source takes memory by the hundred megabytes, which a test that measures what the process holds, run
    // beside it, would count as its own: the guard runs by itself.
    [CollectionDefinition(Name, DisableParallelization = true)]
    public sealed class LanguageGuardCollection
    {
        public const string Name = "LanguageGuard";
    }

    /// <summary>
    /// What keeps the language files whole (app-languages.md): no key missing or left over, no translation that does not fit
    /// its English, and no new text written straight into C#. The XAML files are guarded in the Wpf tests.
    /// </summary>
    [Collection(LanguageGuardCollection.Name)]
    public sealed class LanguageGuardTests
    {
        // Whether a language's file is to be complete. Turned on, one by one, as the translations are finished: until then a
        // missing key shows English and is no fault.
        private static readonly Dictionary<string, bool> Whole = new Dictionary<string, bool>(StringComparer.Ordinal)
        {
            ["zh-CN"] = false,
            ["es"] = false,
            ["pt-BR"] = false,
            ["fr"] = false,
            ["de"] = false,
            ["ja"] = false,
            ["ko"] = false,
            ["ru"] = false,
            ["vi"] = false,
        };

        // Keys en.json has before the code that asks for them; taken out of this list once it does.
        private static readonly string[] Awaited = Array.Empty<string>();

        private static readonly Regex InCode = new Regex(
            "CadTexts\\s*\\.\\s*(?<how>Get|Format|Line|Plural|Prompt)\\(\\s*\"(?<key>[^\"]+)\"",
            RegexOptions.CultureInvariant
        );

        private static readonly Regex InXaml = new Regex(
            "(?:\\{\\w+:(?:T|En)\\s+(?:Key=)?|\\bFormatKey=)(?<key>[^},\\s]+)",
            RegexOptions.CultureInvariant
        );

        [Fact]
        public void EveryKeyAskedForIsInEnglishAndEveryEnglishKeyIsAskedFor() =>
            Assert.Empty(KeyProblems(CadSource.Files(".cs").Concat(CadSource.Files(".xaml")), English(), Awaited));

        // A dialog of Windows is handed a string and shows it as it is, so its title and filter are asked for in the screen's
        // language there: no walk of the app's own windows reaches them.
        private static readonly Regex EnglishFileDialog = new Regex(
            "new (?:Microsoft\\.Win32\\.)?\\w*(?:File|Folder)Dialog\\b[^;]*?\\b(?:Title|Filter)\\s*=\\s*(?:CadTexts|CadQuestionTexts)\\.",
            RegexOptions.CultureInvariant
        );

        [Fact]
        public void TheTitleAndFilterOfAFileDialogOfWindowsAreShownInTheLanguage() =>
            Assert.Empty(
                CadSource
                    .Files(".cs")
                    .SelectMany(f =>
                        EnglishFileDialog.Matches(f.Value).Cast<Match>().Select(m => f.Key + " at " + m.Index)
                    )
            );

        // The words of a message box of Windows, the same: what is handed to it is a literal or asked for in the screen's
        // language right there. AutoLISP's alerts are the script's own words, the crash log asks where it makes its call, and
        // the windows of publishing and sheet sets are walked with their own.
        private static readonly string[] OwnMessages =
        {
            "CadCrashLog.cs",
            "CadWorkspace.xaml.cs",
            "PublishWindow.xaml.cs",
            "SheetSetManagerWindow.xaml.cs",
        };

        [Fact]
        public void TheWordsOfAMessageBoxOfWindowsAreShownInTheLanguage() =>
            Assert.Empty(
                CadSource
                    .Files(".cs")
                    .Where(f => f.Key.Contains("OpenCAD2D.Wpf") && !OwnMessages.Any(f.Key.EndsWith))
                    .SelectMany(f =>
                        CSharpSyntaxTree
                            .ParseText(f.Value)
                            .GetRoot()
                            .DescendantNodes()
                            .OfType<InvocationExpressionSyntax>()
                            .Where(call => call.Expression.ToString() == "MessageBox.Show")
                            .SelectMany(call => call.ArgumentList.Arguments.Select(a => a.Expression))
                            .Where(a =>
                                (
                                    a is IdentifierNameSyntax name
                                    && name.Identifier.Text.IndexOfAny(new[] { 't', 'q' }) == 0
                                )
                                || (a is MemberAccessExpressionSyntax member && member.Name.Identifier.Text == "Title")
                                || a.ToString().StartsWith("CadQuestionTexts.", StringComparison.Ordinal)
                                || a.ToString().StartsWith("CadTexts.", StringComparison.Ordinal)
                            )
                            .Select(a => f.Key + ": " + a)
                    )
            );

        [Fact]
        public void AKeyTheFileLacksAndAKeyNothingAsksForAreFound()
        {
            var english = new Dictionary<string, string>
            {
                ["a.used"] = "Used",
                ["a.left"] = "Left over",
                ["a.item.one"] = "{0} item",
                ["a.item.other"] = "{0} items",
            };
            var source = new KeyValuePair<string, string>(
                "X.cs",
                "CadTexts.Get(\"a.used\"); CadTexts.Line(\"a.missing\", 1); CadTexts.Plural(\"a.item\", 2);"
            );

            Assert.Equal(
                new[] { "a.left: nothing asks for it", "a.missing: en.json lacks it" },
                KeyProblems(new[] { source }, english, Array.Empty<string>())
            );
            Assert.Contains(
                "a.used: asked for now, take it out of the awaited keys",
                KeyProblems(new[] { source }, english, new[] { "a.used" })
            );
        }

        [Fact]
        public void EveryLanguageFileFitsEnglish()
        {
            Dictionary<string, string> english = English();
            var problems = new List<string>(Keywords("en", english));

            foreach (CadLanguage language in CadLanguage.All.Where(l => l != CadLanguage.English))
            {
                string path = Path.Combine(LanguageFolder(), language.Tag + ".json");
                bool whole = Whole[language.Tag];

                if (File.Exists(path))
                {
                    problems.AddRange(FileProblems(language, File.ReadAllBytes(path), english, whole));
                }
                else if (whole)
                {
                    problems.Add(language.Tag + ": said to be whole and has no file");
                }
            }

            Assert.Empty(problems);
        }

        [Fact]
        public void AWrongTranslationIsFound()
        {
            var english = new Dictionary<string, string>
            {
                ["a.in"] = "{0} in {1}",
                ["a.plain"] = "Layer",
                ["a.other-one"] = "Colour",
                ["a.item.one"] = "{0} item",
                ["a.item.other"] = "{0} items",
            };
            byte[] file = Encoding.UTF8.GetBytes(
                "{\"a.in\":\"{0} nur\",\"a.extra\":\"Mehr\",\"a.plain\":\"Слой [Да/Нет]\","
                    + "\"a.item.one\":\"{0} объект\",\"a.item.many\":\"{0} объектов\"}"
            );

            Assert.Equal(
                new[]
                {
                    "ru a.extra: English has no such key",
                    "ru a.in: its placeholders are not those of the English text",
                    "ru a.item.few: the form its plural rule needs is missing",
                    "ru a.plain: keywords in brackets, which are never translated",
                },
                FileProblems(CadLanguage.Find("ru"), file, english, whole: false)
            );
            Assert.Contains(
                "ru a.other-one: missing",
                FileProblems(CadLanguage.Find("ru"), file, english, whole: true)
            );
        }

        // A text of the command line held in a static field or made once with ??= is forgotten after some hundreds of others,
        // unless it goes through CadTexts.Lasting. A Get is held for ever, and so is a text of a window (ui.*, prop.*).
        private static readonly Regex Held = new Regex(
            "(\\bstatic\\s+(readonly\\s+)?string(\\[\\])?\\s+\\w+\\s*=|\\?\\?=)\\s*(new[^;{]*\\{[^;]*?)?"
                + "CadTexts\\s*\\.\\s*(Join\\(|(Format|Plural|Prompt)\\(\\s*\"(cmd|error)\\.)",
            RegexOptions.CultureInvariant
        );

        [Fact]
        public void NoTextOfTheCommandLineIsHeldWithoutBeingMadeLasting() =>
            Assert.Empty(CadSource.Files(".cs").Where(file => Held.IsMatch(file.Value)).Select(file => file.Key));

        [Fact]
        public void ATextOfTheCommandLineHeldWithoutBeingMadeLastingIsFound()
        {
            Assert.Matches(Held, "static readonly string A = CadTexts.Format(\"cmd.a\", 1);");
            Assert.Matches(Held, "static string[] A = new[] { CadTexts.Plural(\n \"error.a\", 1) };");
            Assert.Matches(Held, "_a ??= CadTexts.Join(b, c);");
            Assert.DoesNotMatch(Held, "static readonly string A = CadTexts.Lasting(CadTexts.Format(\"cmd.a\", 1));");
            Assert.DoesNotMatch(Held, "static readonly string A = CadTexts.Format(\"ui.a\", 1);");
            Assert.DoesNotMatch(Held, "static readonly string A = CadTexts.Get(\"cmd.a\");");
        }

        [Fact]
        public void NoTextStandsTwiceInEnglishUnderOneArea() => Assert.Empty(Twice(English()));

        [Fact]
        public void ATextTwiceUnderOneAreaIsFound() =>
            Assert.Equal(
                new[] { "a.c: the text of a.b again" },
                Twice(
                    new Dictionary<string, string>
                    {
                        ["a.b"] = "Open",
                        ["a.c"] = "Open",
                        ["a.tip.b"] = "Open",
                        ["b.b"] = "Open",
                        ["a.item.one"] = "Open",
                        ["a.item.other"] = "Open",
                    }
                )
            );

        [Fact]
        public void NoNewTextIsWrittenStraightIntoCSharp()
        {
            var trees = CadSource
                .Files(".cs")
                .AsParallel()
                .AsOrdered()
                .Select(f => new KeyValuePair<string, SyntaxTree>(f.Key, CadTextScan.Parse(f.Value, f.Key)))
                .ToList();

            Assert.Empty(CadTextRules.AgainstList(Guarded(trees), CadSource.Shared("LanguageToDoCode.txt")));
        }

        [Fact]
        public void ATextWrittenStraightIntoCSharpIsFound()
        {
            const string path = "src/OpenCAD2D.Core/Editing/CadWrong.cs";
            const string code =
                @"namespace OpenCAD2D
{
    internal class CadWrong
    {
        private static string Row(string label) => new CadPropertyRow(label, """", true).Label;

        private void Run(CadCommandContext c, int n)
        {
            c.Write(""Nothing was found."");
            c.Write($""{n} object{(n == 1 ? """" : ""s"")} found."");
            Row(""Layer"");
            Keep(""A sentence in a place nobody has judged."");
            Keep(""Another one, said to be kept.""); // not translated: a test
            c.Write(CadTexts.Get(""cmd.wrong.nothing""));
            GeometryHelperLog.Warn(""This is a log line."");
            throw new System.ArgumentException(""The name is no name."");
        }
    }
}";
            var trees = new[] { new KeyValuePair<string, SyntaxTree>(path, CadTextScan.Parse(code, path)) };

            Dictionary<string, List<string>> found = Guarded(trees);

            Assert.Equal(
                new[]
                {
                    "line 9 [written] \"Nothing was found.\"",
                    "line 10 [written] \"{0} objects found.\"",
                    "line 11 [row] \"Layer\"",
                    "line 12 [unsure] \"A sentence in a place nobody has judged.\"",
                },
                found[path]
            );
            Assert.Single(CadTextRules.AgainstList(found, "# none yet\n"));
            Assert.Single(CadTextRules.AgainstList(found, path + " 3\n"));
            Assert.Single(CadTextRules.AgainstList(found, path + " 5\n"));
            Assert.Empty(CadTextRules.AgainstList(found, path + " 4\n"));
        }

        [Theory]
        // Words chosen in a hole, with no other words in the sentence.
        [InlineData("void R(bool on) { c.Write($\"{(on ? \"Layer is locked\" : \"Layer is open\")}\"); }")]
        [InlineData("void R(string n, bool on) { c.Write($\"{n}: {(on ? \"On\" : \"Off\")}\"); }")]
        // A marker at the end of a line says nothing of the line after it.
        [InlineData(
            "void R() {\n Keep(\"DEFPOINTS\"); // not translated: a layer\n c.Write(\"A new sentence here.\"); }"
        )]
        // Padded, changed or put in as a value before it is shown.
        [InlineData("void R() { c.Write(\"Total length\".PadRight(20)); }")]
        [InlineData("void R() { c.Write(\"Nothing was found\".ToUpperInvariant()); }")]
        [InlineData("void R(string t) { c.Write(t.Replace(\"%n\", \"no name given\")); }")]
        [InlineData("void R() { c.Write(CadTexts.Format(\"k\", \"the current layer\")); }")]
        // Two words with "a" between them are a sentence.
        [InlineData("void R() { Tell(\"Draws a circle\"); }")]
        // Acronyms before a word are a title, no command line.
        [InlineData("object R() => new CadPropertyRow(\"PDF Underlay\", \"\", true);")]
        public void AHiddenTextIsFound(string body) => Assert.NotEmpty(Guarded(Wrapped(body)));

        [Theory]
        [InlineData("string R(double v) => v + \" mm\";")]
        [InlineData(
            "object R() => CadPrompt.ForKeyword(\"k\".Trim(), new[] { \"Use current origin\", \"Set new origin\" });"
        )]
        [InlineData("void R() { string[] choices = { \"Use current origin\", \"Set new origin\" }; }")]
        [InlineData("object R() => InchSheet(\"ANSI full bleed D\", 22.0, 34.0);")]
        [InlineData("void R() {\n // not translated: read by a script\n c.Write(\"A sentence here.\"); }")]
        [InlineData("void R() { s.Run(\"ARRAYEDIT Source\"); }")]
        public void ATextThatIsNotForTranslatingIsLetBe(string body) => Assert.Empty(Guarded(Wrapped(body)));

        [Fact]
        public void TheDescriptionOfAVariableAndALineOfAListingAreForTranslating()
        {
            const string code =
                "namespace OpenCAD2D { internal class A { object T = new D { [\"MIRRTEXT\"] = \"Mirror text with the object\" };"
                + " System.Collections.Generic.IEnumerable<string> R() { yield return \"type: angular\"; } } }";
            const string path = "src/OpenCAD2D.Core/Editing/Commands/CadCommands.Inquiry.cs";
            var trees = new[] { new KeyValuePair<string, SyntaxTree>(path, CadTextScan.Parse(code, path)) };

            Assert.Equal(
                new[] { CadTextClass.Translate, CadTextClass.Translate },
                CadTextScan.Scan(trees).Where(t => t.Text.Contains(' ')).Select(t => t.Class)
            );
        }

        [Fact]
        public void TheMessageOfTheGuardSaysWhereATextGoesAndWhatToDoAboutAMovedFile()
        {
            var found = new Dictionary<string, List<string>> { ["B.cs"] = new List<string> { "line 1" } };
            string said = string.Join("\n", CadTextRules.AgainstList(found, "A.cs 1\n"));

            Assert.Contains("src/OpenCAD2D.Core/Languages/en.json", said);
            Assert.Contains("CadTexts.Get(", said);
            Assert.Contains("{local:T ", said);
            Assert.Contains("moved", said);
            Assert.DoesNotContain("c86", said);
        }

        private const string Wrong = "src/OpenCAD2D.Core/Editing/CadWrong.cs";

        private static KeyValuePair<string, SyntaxTree>[] Wrapped(string body)
        {
            string code = "namespace OpenCAD2D { internal class CadWrong {\n" + body + "\n} }";
            return new[] { new KeyValuePair<string, SyntaxTree>(Wrong, CadTextScan.Parse(code, Wrong)) };
        }

        private static Dictionary<string, List<string>> Guarded(
            IReadOnlyList<KeyValuePair<string, SyntaxTree>> trees
        ) =>
            CadTextScan
                .Scan(trees)
                .Where(t => t.Guarded)
                .GroupBy(t => t.Path)
                .ToDictionary(g => g.Key, g => g.Select(t => t.ToString()).ToList(), StringComparer.Ordinal);

        private static string LanguageFolder() => Path.Combine(CadSource.Root(), "src", "OpenCAD2D.Core", "Languages");

        private static Dictionary<string, string> English() =>
            CadTexts.ReadTable(File.ReadAllBytes(Path.Combine(LanguageFolder(), "en.json")), null);

        private static bool IsCounted(IReadOnlyDictionary<string, string> english, string stem) =>
            english.ContainsKey(stem + ".one") && english.ContainsKey(stem + ".other");

        private static string Stem(string key) => key.Substring(0, Math.Max(0, key.LastIndexOf('.')));

        private static List<string> KeyProblems(
            IEnumerable<KeyValuePair<string, string>> sources,
            IReadOnlyDictionary<string, string> english,
            IReadOnlyList<string> awaited
        )
        {
            var asked = new HashSet<string>(StringComparer.Ordinal);
            var problems = new List<string>();

            foreach (KeyValuePair<string, string> source in sources)
            {
                Regex find = source.Key.EndsWith(".xaml", StringComparison.Ordinal) ? InXaml : InCode;

                foreach (Match match in find.Matches(source.Value))
                {
                    string key = match.Groups["key"].Value;

                    // The XML documentation of CadTexts' own kin names keys that are examples.
                    if (match.Groups["how"].Value == "Plural")
                    {
                        asked.Add(key + ".one");
                        key += ".other";
                    }

                    asked.Add(key);
                }
            }

            problems.AddRange(asked.Where(k => !english.ContainsKey(k)).Select(k => k + ": en.json lacks it"));
            problems.AddRange(
                english
                    .Keys.Where(k => !asked.Contains(k) && !awaited.Contains(k))
                    .Select(k => k + ": nothing asks for it")
            );
            problems.AddRange(
                awaited.Where(asked.Contains).Select(k => k + ": asked for now, take it out of the awaited keys")
            );
            problems.Sort(StringComparer.Ordinal);
            return problems;
        }

        // Keywords are typed as they are in every language: they come in by {options}, never with the words.
        private static IEnumerable<string> Keywords(string tag, IReadOnlyDictionary<string, string> table) =>
            table
                .Where(p => CadTextRules.HasKeywords(p.Value))
                .Select(p => $"{tag} {p.Key}: keywords in brackets, which are never translated");

        private static List<string> FileProblems(
            CadLanguage language,
            byte[] file,
            IReadOnlyDictionary<string, string> english,
            bool whole
        )
        {
            Dictionary<string, string> written = CadTexts.ReadTable(file, null);
            Dictionary<string, string> fitting = CadTexts.ReadTable(file, english);
            var problems = new List<string>(Keywords(language.Tag, written));

            foreach (string key in written.Keys)
            {
                if (!english.ContainsKey(key) && !IsCounted(english, Stem(key)))
                {
                    problems.Add($"{language.Tag} {key}: English has no such key");
                }
                else if (!fitting.ContainsKey(key))
                {
                    problems.Add($"{language.Tag} {key}: its placeholders are not those of the English text");
                }
            }

            // The forms the language's rule gives for 0 to 1000; .many of whole millions may be left to .other.
            List<string> forms = Enumerable.Range(0, 1001).Select(n => language.PluralForm(n)).Distinct().ToList();

            foreach (string stem in english.Keys.Select(Stem).Distinct().Where(s => IsCounted(english, s)))
            {
                if (whole || written.Keys.Any(k => Stem(k) == stem))
                {
                    problems.AddRange(
                        forms
                            .Where(f => !written.ContainsKey(stem + "." + f))
                            .Select(f => $"{language.Tag} {stem}.{f}: the form its plural rule needs is missing")
                    );
                }
            }

            if (whole)
            {
                problems.AddRange(
                    english
                        .Keys.Where(k => !IsCounted(english, Stem(k)) && !written.ContainsKey(k))
                        .Select(k => $"{language.Tag} {k}: missing")
                );
            }

            problems.Sort(StringComparer.Ordinal);
            return problems;
        }

        // The forms of a counted text may well read alike; everything else under one area is one key a text.
        private static List<string> Twice(IReadOnlyDictionary<string, string> english) =>
            english
                .Where(p => !IsCounted(english, Stem(p.Key)))
                .GroupBy(p => (Stem(p.Key), p.Value))
                .Where(g => g.Count() > 1)
                .Select(g =>
                {
                    List<string> keys = g.Select(p => p.Key).OrderBy(k => k, StringComparer.Ordinal).ToList();
                    return $"{keys[1]}: the text of {keys[0]} again";
                })
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToList();
    }
}
