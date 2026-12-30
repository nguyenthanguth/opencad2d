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
        private static readonly string[] Guides =
        {
            "editing",
            "plot",
            "sheet-sets",
            "sheet-sets-dialogs",
            "lisp",
            "python",
            "app",
        };

        // The commands whose page no heading names: where the Help button of the command's own window goes, or the chapter
        // that tells about it. These win over the headings and the table.
        private static readonly Dictionary<string, string> ByHand = new Dictionary<string, string>(
            StringComparer.Ordinal
        )
        {
            { "GRIP_MIRROR", "editing.html#grip-modes" },
            { "GRIP_MOVE", "editing.html#grip-modes" },
            { "GRIP_ROTATE", "editing.html#grip-modes" },
            { "GRIP_SCALE", "editing.html#grip-modes" },
            { "GRIP_STRETCH", "editing.html#grip-modes" },
            { "-OPENSHEETSET", "sheet-sets.html#opening-and-making-sets-from-the-command-line" },
            { "-OSNAP", "editing.html#object-snaps" },
            { "CLOSE", "app.html#closing-a-drawing" },
            { "CLOSEALL", "app.html#closing-a-drawing" },
            { "CUILOAD", "app.html#the-menus-and-ribbon-of-a-tools-cuix" },
            { "CUIUNLOAD", "app.html#the-menus-and-ribbon-of-a-tools-cuix" },
            { "DSETTINGS", "app.html#the-drafting-tab" },
            { "INTERSECT", "editing.html#solids-surfaces-and-regions" },
            { "MENULOAD", "app.html#the-menus-and-ribbon-of-a-tools-cuix" },
            { "MENUUNLOAD", "app.html#the-menus-and-ribbon-of-a-tools-cuix" },
            { "NEW", "app.html#drawing-templates" },
            { "NEWSHEETSET", "sheet-sets.html#the-create-sheet-set-wizard" },
            { "OPEN", "app.html#opening-a-drawing" },
            { "OPENSHEETSET", "sheet-sets.html#opening-and-making-sets-from-the-command-line" },
            { "OPTIONS", "app.html#global-settings" },
            { "OSNAP", "editing.html#object-snaps" },
            { "PAGESETUP", "plot.html#named-page-setups" },
            { "PLAN", "editing.html#user-coordinate-systems" },
            { "PLOT", "plot.html#the-page-setup" },
            { "PLOTSTYLE", "plot.html#the-plot-style-of-new-objects" },
            { "-PLOTSTYLE", "plot.html#the-plot-style-of-new-objects" },
            { "QNEW", "app.html#drawing-templates" },
            { "SHEETSET", "sheet-sets.html#the-sheet-set-manager" },
            { "SHEETSETHIDE", "sheet-sets.html#the-sheet-set-manager" },
            { "STYLESMANAGER", "plot.html#plot-style-tables" },
            { "SUBTRACT", "editing.html#solids-surfaces-and-regions" },
            { "UCS", "editing.html#user-coordinate-systems" },
            { "UCSICON", "editing.html#user-coordinate-systems" },
            { "UCSMAN", "editing.html#user-coordinate-systems" },
            { "UNION", "editing.html#solids-surfaces-and-regions" },
        };

        private static readonly Regex Word = new Regex(
            @"(?<![A-Za-z0-9_])-?(?:[0-9]+[A-Z]|[A-Z])[A-Z0-9]*(?![A-Za-z0-9_])",
            RegexOptions.CultureInvariant
        );

        private static string Repository()
        {
            string folder = AppContext.BaseDirectory;

            while (folder != null && !File.Exists(Path.Combine(folder, "docs", "presenter", "editing.md")))
            {
                folder = Path.GetDirectoryName(folder);
            }

            Assert.NotNull(folder);
            return folder;
        }

        private static string Presenter() => Path.Combine(Repository(), "docs", "presenter");

        /// <summary>The source files of the window, where its commands and the Help buttons of its dialogs are.</summary>
        private static IEnumerable<string> WindowSources() =>
            Directory
                .EnumerateFiles(Path.Combine(Repository(), "src", "OpenCAD2D.Wpf"), "*.cs", SearchOption.AllDirectories)
                .OrderBy(f => f, StringComparer.Ordinal)
                .Select(f => File.ReadAllText(f, Encoding.UTF8));

        /// <summary>The names of the commands the window adds to the registry, as far as they are written as text.</summary>
        private static IEnumerable<string> WindowCommands() =>
            WindowSources()
                .SelectMany(s => Regex.Matches(s, "new CadCommand\\(\"([-A-Z0-9_]+)\"").Cast<Match>())
                .Select(m => m.Groups[1].Value);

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
                CadCommandRegistry.CreateDefault().Commands.Select(c => c.Name).Concat(WindowCommands()),
                StringComparer.Ordinal
            );
            names.Remove("HELP");

            foreach (KeyValuePair<string, string> page in ByHand)
            {
                Assert.Contains(page.Key, names);
                pages[page.Key] = page.Value;
            }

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

            var window = new HashSet<string>(WindowCommands(), StringComparer.Ordinal);

            foreach (string name in CadHelp.Pages.Keys)
            {
                Assert.True(window.Contains(name) || registry.Find(name) != null, name + " is no command.");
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
        public void EveryCommand_HasAPage_OrGoesToTheListOfCommands()
        {
            const string list = CadHelp.Guide + "editing.html#the-commands";
            Assert.Equal(list, CadHelp.Index);
            Assert.Equal(list, CadHelp.AddressFor(null));
            Assert.Equal(list, CadHelp.AddressFor("NOSUCHCOMMAND"));
            Assert.Equal(CadHelp.Guide + "editing.html#user-coordinate-systems", CadHelp.AddressFor("UCS"));
            Assert.Equal(CadHelp.Guide + "app.html#opening-a-drawing", CadHelp.AddressFor("OPEN"));
            Assert.Equal(CadHelp.Guide + "lisp.html#appload", CadHelp.AddressFor("APPLOAD"));

            foreach (
                string name in CadCommandRegistry.CreateDefault().Commands.Select(c => c.Name).Concat(WindowCommands())
            )
            {
                Assert.StartsWith(CadHelp.Guide, CadHelp.AddressFor(name), StringComparison.Ordinal);
                Assert.Contains("#", CadHelp.AddressFor(name), StringComparison.Ordinal);
            }
        }

        [Fact]
        public void EveryCommandOfTheTable_IsInTheListOfCommands_OrHasAPage()
        {
            var listed = new HashSet<string>(
                CommandTableCells().SelectMany(c => Names(c, true)),
                StringComparer.Ordinal
            );

            string[] missing = CadCommandRegistry
                .CreateDefault()
                .Commands.Select(c => c.Name)
                .Concat(WindowCommands())
                .Where(name => !listed.Contains(name) && !CadHelp.Pages.ContainsKey(name))
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();
            Assert.True(missing.Length == 0, "In no list and with no page: " + string.Join(" ", missing));
        }

        [Fact]
        public void EveryHelpButtonOfTheWindow_OpensAHeadingOfTheUsersGuide()
        {
            var addresses = new List<string>();

            foreach (string source in WindowSources())
            {
                // An address written whole, or a page named once and the headings added to it.
                string page = Regex
                    .Match(source, "const string Page = \"[^\"]*/presenter/([-a-z]+)\\.html\"")
                    .Groups[1]
                    .Value;
                addresses.AddRange(
                    Regex
                        .Matches(source, "\"https://[^\"]*/guides/presenter/([-a-z]+\\.html(#[^\"]*)?)\"")
                        .Cast<Match>()
                        .Where(m => !source.Contains("const string Page = " + m.Value))
                        .Select(m => m.Groups[1].Value)
                );

                if (page.Length > 0)
                {
                    addresses.AddRange(
                        Regex
                            .Matches(source, "Page \\+ \"(#[^\"]+)\"")
                            .Cast<Match>()
                            .Select(m => page + ".html" + m.Groups[1].Value)
                    );
                }
            }

            Assert.NotEmpty(addresses);

            foreach (string address in addresses)
            {
                Assert.NotEqual("index.html", address);
                Assert.NotEqual("editing.html", address);
                string[] parts = address.Split('#');

                if (parts.Length == 2)
                {
                    string guide = parts[0].Substring(0, parts[0].Length - ".html".Length);
                    Assert.True(
                        Headings(guide).Any(h => h.Value == parts[1]),
                        address + " is no heading of " + guide + ".md."
                    );
                }
            }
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
