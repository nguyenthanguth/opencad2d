using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using OpenCAD2D.TextGuard;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A window's code-behind must not decide by words that XAML shows in the language chosen: <c>radio.Content</c> as the
    /// name of a tab is "General" in English and another word in every other language, and the tab no longer opens. The name
    /// goes into <c>Tag="{local:En some.key}"</c>, or the element is told by which one it is.
    /// </summary>
    public sealed class LanguageReadBackGuardTests
    {
        private const string Who = @"(?<who>\(\s*\(\s*[\w.]+\s*\)\s*sender\s*\)|\b\w+)";
        private const string Words = @"(?<what>Content|Header|ToolTip|Title|Text|Tag)\b";

        // A control's words read as a string: cast, "as string", "is string s", "is "General"" or written out.
        private static readonly Regex Read = new Regex(
            @"\(\s*string\s*\)\s*"
                + Who
                + @"\."
                + Words
                + "|"
                + Who
                + @"\."
                + Words
                + @"\s*(?:as\s+string\b|is\s+string\b|is\s+""|\??\.ToString\(\))",
            RegexOptions.CultureInvariant
        );

        private static readonly Regex Method = new Regex(
            @"\b(?:private|internal|public|protected)\b[^;{}()=]*?\b(?<name>\w+)\s*\(",
            RegexOptions.CultureInvariant
        );

        // The reads of words that the XAML of the window fills from the language files: of the element named, or else of the
        // elements whose events the method that reads answers.
        private static IEnumerable<string> ReadBack(string code, string xaml)
        {
            List<XElement> elements = XDocument.Parse(xaml).Descendants().ToList();
            List<Match> methods = Method.Matches(code).Cast<Match>().ToList();

            foreach (Match read in Read.Matches(code))
            {
                string who = read.Groups["who"].Value;
                string what = read.Groups["what"].Value;
                string method = methods.LastOrDefault(m => m.Index < read.Index)?.Groups["name"].Value;
                List<XElement> asked = elements
                    .Where(e => e.Attributes().Any(a => a.Name.LocalName == "Name" && a.Value == who))
                    .ToList();

                if (asked.Count == 0)
                {
                    asked = elements.Where(e => e.Attributes().Any(a => a.Value == method)).ToList();
                }

                foreach (XElement element in asked)
                {
                    string value = element.Attributes().FirstOrDefault(a => a.Name.LocalName == what)?.Value;

                    if (
                        value != null
                        && (
                            value.StartsWith("{local:T ", StringComparison.Ordinal)
                            || value.StartsWith("{local:Shown", StringComparison.Ordinal)
                        )
                    )
                    {
                        yield return method + ": " + read.Value + " is " + value;
                    }
                }
            }
        }

        [Fact]
        public void NoCodeBehindDecidesByWordsThatAreTranslated()
        {
            Dictionary<string, string> xaml = CadSource.Files(".xaml").ToDictionary(f => f.Key, f => f.Value);

            List<string> all = CadSource
                .Files(".xaml.cs")
                .SelectMany(f =>
                    xaml.TryGetValue(f.Key.Substring(0, f.Key.Length - 3), out string window)
                        ? ReadBack(f.Value, window).Select(found => f.Key + " " + found)
                        : Enumerable.Empty<string>()
                )
                .ToList();

            Assert.True(all.Count == 0, all.Count + "\n" + string.Join("\n", all));
        }

        [Theory]
        [InlineData("Model.Tab = (string)((RadioButton)sender).Content;", 1)]
        [InlineData("Model.Tab = ((RadioButton)sender).Content as string;", 1)]
        [InlineData("if (sender is RadioButton radio && radio.Content is string tab) { Model.Tab = tab; }", 1)]
        [InlineData("if (First.Content.ToString() == \"General\") { }", 1)]
        [InlineData("Model.Tab = (string)((RadioButton)sender).Tag;", 0)]
        public void AReadOfTranslatedWordsIsFound(string body, int found)
        {
            const string Xaml =
                "<Window xmlns:x=\"x\"><RadioButton x:Name=\"First\" Content=\"{local:T a.general}\" "
                + "Tag=\"{local:En a.general}\" Checked=\"OnTab\" /></Window>";

            Assert.Equal(
                found,
                ReadBack("private void OnTab(object sender, RoutedEventArgs e) { " + body + " }", Xaml).Count()
            );
        }

        // A call whose argument a command takes as typed, or a view model as the name of what it does.
        private static readonly Regex Sent = new Regex(
            @"(?<!\bCadWarmUp\.)\b(?:Execute|Feed|FeedPromptAnswer|Run|RunHatchEdit|StartCommand|RequestSettings)\(",
            RegexOptions.CultureInvariant
        );

        private static readonly Regex Text = new Regex(
            @"\G(?:CadTexts\.(?:Get|Format|Plural|Join)|CadUiLanguage\.Show)\(",
            RegexOptions.CultureInvariant
        );

        // The calls given a text of the language files as an argument of their own: a keyword is a literal, which a better
        // wording of the English cannot change.
        private static IEnumerable<string> Keywords(string code)
        {
            foreach (Match call in Sent.Matches(code))
            {
                int depth = 1;

                for (int i = call.Index + call.Length; i < code.Length && depth > 0; i++)
                {
                    char c = code[i];

                    if (c == '"')
                    {
                        for (i++; i < code.Length && code[i] != '"' && code[i] != '\n'; i++)
                        {
                            i += code[i] == '\\' ? 1 : 0;
                        }
                    }
                    else if (c == '(' || c == '{' || c == '[')
                    {
                        depth++;
                    }
                    else if (c == ')' || c == '}' || c == ']')
                    {
                        depth--;
                    }
                    else if (depth == 1 && c == 'C' && Text.Match(code, i).Success)
                    {
                        int end = code.IndexOf('\n', i);
                        yield return code.Substring(call.Index, (end < 0 ? code.Length : end) - call.Index).Trim();
                        break;
                    }
                }
            }
        }

        [Fact]
        public void NoKeywordOfACommandComesFromTheLanguageFiles()
        {
            List<string> all = CadSource
                .Files(".cs")
                .SelectMany(f => Keywords(f.Value).Select(found => f.Key + " " + found))
                .ToList();

            Assert.True(all.Count == 0, all.Count + "\n" + string.Join("\n", all));
        }

        [Theory]
        [InlineData("Execute(CadTexts.Get(\"a.restore\"));", 1)]
        [InlineData("session.Feed(CadTexts.Get(\"a.save\"));", 1)]
        [InlineData("Run(\"O\", how == \"U\" ? \"U\" : CadTexts.Get(\"a.set\"));", 1)]
        [InlineData("_model.ToggleCommand.Execute(\n    CadTexts.Get(\"a.bold\")\n);", 1)]
        [InlineData("Execute(\"Restore\"); // not translated: a keyword of the command", 0)]
        [InlineData("Task.Run(() => Say(CadTexts.Get(\"a.busy\")));", 0)]
        public void AKeywordFromTheFilesIsFound(string code, int found) => Assert.Equal(found, Keywords(code).Count());
    }
}
