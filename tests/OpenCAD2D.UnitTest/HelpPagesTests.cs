using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The page of the guide each command is given by HELP (<see cref="CadHelp.Pages"/>, the file <c>help-pages.txt</c> built
    /// into the assembly) is what the guides say: the same rules are run here over <c>docs/presenter</c>, and a heading renamed
    /// or a command moved in the guides fails the test with the file that should replace it.
    /// </summary>
    public sealed class HelpPagesTests
    {
        // The guides that tell about commands, in the order that decides which of two headings that name a command wins.
        private static readonly string[] Guides = { "editing", "plot", "sheet-sets", "sheet-sets-dialogs" };

        private static readonly Regex Word = new Regex(
            @"(?<![A-Za-z0-9_])-?(?:[0-9]+[A-Z]|[A-Z])[A-Z0-9]*(?![A-Za-z0-9_])",
            RegexOptions.CultureInvariant
        );

        private static string Presenter()
        {
            string folder = AppContext.BaseDirectory;

            while (folder != null && !File.Exists(Path.Combine(folder, "docs", "presenter", "editing.md")))
            {
                folder = Path.GetDirectoryName(folder);
            }

            Assert.NotNull(folder);
            return Path.Combine(folder, "docs", "presenter");
        }

        /// <summary>The anchor docfx gives a heading before any number for a repeat: lower case, spaces as hyphens, any other mark but - and _ dropped (a dot too, as in "The .NET names", the-net-names).</summary>
        internal static string Anchor(string heading)
        {
            var anchor = new StringBuilder();

            foreach (char c in heading.ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_')
                {
                    anchor.Append(c);
                }
                else if (c == ' ')
                {
                    anchor.Append('-');
                }
            }

            return anchor.ToString();
        }

        /// <summary>The headings of a guide, each with the anchor docfx gives it: lower case, spaces as hyphens, any other mark but - and _ dropped, a repeat numbered -1, -2.</summary>
        private static List<KeyValuePair<string, string>> Headings(string guide)
        {
            var headings = new List<KeyValuePair<string, string>>();
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            bool fenced = false;

            foreach (string line in File.ReadAllLines(Path.Combine(Presenter(), guide + ".md"), Encoding.UTF8))
            {
                if (line.StartsWith("```", StringComparison.Ordinal))
                {
                    fenced = !fenced;
                }

                Match match = fenced ? null : Regex.Match(line, "^#{1,6} (.*)$");

                if (match == null || !match.Success)
                {
                    continue;
                }

                string text = Regex
                    .Replace(match.Groups[1].Value.Trim(), @"\[([^\]]*)\]\([^)]*\)", "$1")
                    .Replace("`", "");
                string key = Anchor(text);
                seen.TryGetValue(key, out int times);
                seen[key] = times + 1;
                headings.Add(
                    new KeyValuePair<string, string>(
                        text,
                        times == 0
                            ? key
                            : key + "-" + times.ToString("D", System.Globalization.CultureInfo.InvariantCulture)
                    )
                );
            }

            return headings;
        }

        /// <summary>The names in capitals of a text, outside parentheses where asked.</summary>
        private static IEnumerable<string> Names(string text, bool outsideParentheses)
        {
            var kept = new StringBuilder();
            int depth = 0;

            foreach (char c in text)
            {
                if (c == '(' && outsideParentheses)
                {
                    depth++;
                }
                else if (c == ')' && outsideParentheses)
                {
                    depth = Math.Max(0, depth - 1);
                }
                else if (depth == 0)
                {
                    kept.Append(c);
                }
            }

            return Word.Matches(kept.ToString()).Cast<Match>().Select(m => m.Value);
        }

        /// <summary>The rows of the table of "The commands" of editing.md: the second cell of each, which names the commands of a group.</summary>
        private static IEnumerable<string> CommandTableCells()
        {
            string[] lines = File.ReadAllLines(Path.Combine(Presenter(), "editing.md"), Encoding.UTF8);
            int at = Array.IndexOf(lines, "### The commands");
            Assert.True(at >= 0);

            while (!lines[at].StartsWith("|", StringComparison.Ordinal))
            {
                at++;
            }

            for (; at < lines.Length && lines[at].StartsWith("|", StringComparison.Ordinal); at++)
            {
                string[] cells = lines[at].Split('|');
                yield return cells[2];
            }
        }

        /// <summary>What <c>help-pages.txt</c> should say: each command of the registry, then its page, from the first heading of the guides that names it, else from the table of the commands.</summary>
        private static string Expected()
        {
            var pages = new SortedDictionary<string, string>(StringComparer.Ordinal);

            // HELP has no page of its own: typed at the Command prompt it opens the index, and 'HELP inside a command opens that
            // command's page.
            var names = new HashSet<string>(
                CadCommandRegistry.CreateDefault().Commands.Select(c => c.Name).Where(n => n != "HELP"),
                StringComparer.Ordinal
            );

            foreach (string guide in Guides)
            {
                foreach (KeyValuePair<string, string> heading in Headings(guide))
                {
                    foreach (string name in Names(heading.Key, false).Where(names.Contains))
                    {
                        if (!pages.ContainsKey(name))
                        {
                            pages[name] = guide + ".html#" + heading.Value;
                        }
                    }
                }
            }

            foreach (string cell in CommandTableCells())
            {
                foreach (string name in Names(cell, true).Where(names.Contains))
                {
                    if (!pages.ContainsKey(name))
                    {
                        pages[name] = "editing.html#the-commands";
                    }
                }
            }

            return string.Concat(pages.Select(p => p.Key + " " + p.Value + "\n"));
        }

        [Fact]
        public void TheFileOfPages_IsWhatTheGuidesSay()
        {
            string expected = Expected();
            string actual = string.Concat(
                CadHelp.Pages.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + " " + p.Value + "\n")
            );

            // To mend a failure: put the text below in src/OpenCAD2D.Core/Editing/help-pages.txt.
            Assert.True(expected == actual, "help-pages.txt should be:\n" + expected);
        }

        [Fact]
        public void EveryAnchorOfTheMap_IsAHeadingOfItsGuide()
        {
            Assert.NotEmpty(CadHelp.Pages);

            foreach (KeyValuePair<string, string> page in CadHelp.Pages)
            {
                string[] parts = page.Value.Split('#');
                Assert.Equal(2, parts.Length);
                Assert.EndsWith(".html", parts[0], StringComparison.Ordinal);
                string guide = parts[0].Substring(0, parts[0].Length - ".html".Length);

                Assert.True(
                    Headings(guide).Any(h => h.Value == parts[1]),
                    page.Key + " goes to " + page.Value + ", which no heading of " + guide + ".md has."
                );
            }
        }

        [Fact]
        public void EveryCommandOfTheMap_IsARegisteredCommand_AndTheCommonOnesHaveAPage()
        {
            CadCommandRegistry registry = CadCommandRegistry.CreateDefault();

            foreach (string name in CadHelp.Pages.Keys)
            {
                Assert.NotNull(registry.Find(name));
            }

            foreach (
                string name in new[]
                {
                    "LINE",
                    "MOVE",
                    "TRIM",
                    "PLINE",
                    "3DPOLY",
                    "CIRCLE",
                    "HATCH",
                    "PLOT",
                    "LAYER",
                    "TEXT",
                }
            )
            {
                Assert.True(CadHelp.Pages.ContainsKey(name), name + " has no page.");
            }

            Assert.Equal("editing.html#the-commands", CadHelp.Pages["3DPOLY"]);
        }

        [Fact]
        public void TheAnchorOfAHeading_DropsADot_AsDocfxDoes()
        {
            Assert.Equal("the-net-names", Anchor("The .NET names"));
            Assert.Equal("opencad2dlisp", Anchor("OpenCAD2D.Lisp"));
            Assert.Equal("publish-and--publish", Anchor("PUBLISH and -PUBLISH"));
            Assert.Equal("copys-options-selectsimilar", Anchor("COPY's options, SELECTSIMILAR"));
        }
    }
}
