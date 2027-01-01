using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The sentences of the commands in en.json leave a translator what another language needs: a form for one and for many
    /// where a number is counted, and a whole sentence where English puts one of its own words in.
    /// </summary>
    // Alone: it asks where the words of a history line came from, which a thousand lines of another test push out.
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class LanguageCommandTests
    {
        private static readonly object Gate = new object();
        private static bool _marked;

        private static Dictionary<string, string> English()
        {
            using Stream stream = typeof(CadTexts).Assembly.GetManifestResourceStream("OpenCAD2D.Languages.en.json");
            var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            return CadTexts.ReadTable(bytes.ToArray(), null);
        }

        // The commands' sentences with marks about their own words and none about what is put into them, as zh-CN: a word
        // of English that the code puts into a sentence then stands outside every mark.
        private static CadLanguage Marked()
        {
            lock (Gate)
            {
                if (!_marked)
                {
                    var json = new StringBuilder("{");

                    foreach (KeyValuePair<string, string> pair in English().Where(p => p.Key.StartsWith("cmd.")))
                    {
                        string text = "⟦" + Regex.Replace(pair.Value, @"\{(?:\d+|options|default)\}", "⟧$0⟦") + "⟧";
                        json.Append(json.Length > 1 ? "," : string.Empty)
                            .Append('"')
                            .Append(pair.Key)
                            .Append("\":\"")
                            .Append(text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n"))
                            .Append('"');
                    }

                    CadTexts.Add("zh-CN", LanguageTables.Bytes(json.Append('}').ToString()));
                    _marked = true;
                }
            }

            return CadLanguage.Find("zh-CN");
        }

        // What a line shows outside the marks: the values put into its sentences.
        internal static string Values(string line) => Regex.Replace(CadTexts.In(line, Marked()), "⟦[^⟦⟧]*⟧", " ");

        [Fact]
        public void ACountInASentenceOfACommandHasItsFormForOneAndForMany()
        {
            var counted = new Regex(
                @"\{\d\}\}?\)?( [A-Za-z-]+){0,2}\(s\)"
                    + @"|\{\d\} ((dimensional|associative|block) )?(objects|attributes|records|values|inserts|constraints|dimensions|found(?! (for|to))|disassociated|were|of inspection)\b"
                    + @"|^[01] (found|was (filtered|on)|object is)"
            );
            string[] without = English()
                .Where(p =>
                    p.Key.StartsWith("cmd.")
                    && !Regex.IsMatch(p.Key, @"\.(one|other)$")
                    // SSX names the type of object it collects there ("all CIRCLE objects"): no number.
                    && !p.Key.StartsWith("cmd.get-sel.collecting-all-objects")
                    && counted.IsMatch(p.Value)
                )
                .Select(p => p.Key + ": " + p.Value)
                .OrderBy(s => s, System.StringComparer.Ordinal)
                .ToArray();

            Assert.Empty(without);
        }

        [Fact]
        public void ThePromptsOfAWidthSayWhichWidthInTheSentenceItself()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "PLINE", P(0, 0), "Halfwidth");

            Assert.Equal("Specify starting half-width <0.0000>:", session.PromptText);
            Assert.DoesNotContain("width", Values(session.PromptText));

            Run(session, "1");

            Assert.Equal("Specify ending half-width <1.0000>:", session.PromptText);
            Assert.DoesNotContain("width", Values(session.PromptText));

            Run(session, Enter, Esc);
            Run(session, "PLINE", P(0, 0), "Width");

            Assert.StartsWith("Specify starting width <", session.PromptText);
            Assert.DoesNotContain("width", Values(session.PromptText));
        }

        [Fact]
        public void ThePromptsOfAValueSetSayWhatIsSetInTheSentenceItself()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "LINE", P(0, 0), P(100, 0), Enter);
            Run(session, "-BLOCK", "PANEL", P(0, 0), "ALL", Enter);
            Run(session, "-BEDIT", "PANEL");
            Run(session, "BPARAMETER", "Linear", "Value set", "Increment");
            var asked = new List<string>();

            foreach (string typed in new[] { "10", "50", "300" })
            {
                asked.Add(session.PromptText);
                Run(session, typed);
            }

            Assert.Equal(
                new[] { "Enter distance increment:", "Enter minimum distance:", "Enter maximum distance:" },
                asked
            );
            Assert.All(asked, line => Assert.DoesNotContain("distance", Values(line)));

            Run(session, Esc);
            Run(session, "BPARAMETER", "Linear", "Value set", "List");

            Assert.Equal("Enter list of distance values (separated by commas):", session.PromptText);
            Assert.DoesNotContain("distance", Values(session.PromptText));

            Run(session, "100", Esc);
            Run(session, "BPARAMETER", "Linear", "Description");

            Assert.Equal("Enter property description:", session.PromptText);
            Assert.DoesNotContain("description", Values(session.PromptText));
        }

        [Fact]
        public void ALineACommandSaysOnceSaysWhereItCameFromInEnglishToo()
        {
            // A line of a long listing alone is not remembered in English (CadTexts.Line): the history changes with the
            // language, and an answer of DIST, said once, changes with it.
            CadCommandSession session = Session(Blank());
            Run(session, "DIST", P(0, 0), P(30, 40));
            Run(session, "-LINETYPE", "Set", "NOSUCH", Enter, Esc);

            string[] said = session
                .History.Where(l =>
                    l.StartsWith("Distance = ") || l.StartsWith("Delta X = ") || l.Contains("NOSUCH\" not found")
                )
                .ToArray();

            Assert.Equal(3, said.Length);
            Assert.All(said, line => Assert.True(CadTexts.HasSource(line), line));
        }

        [Fact]
        public void ALineOfAListingIsWhatStringFormatMakesOfItsText()
        {
            // Line parts a text once and joins the parts; every text of the file gives what string.Format gives.
            object[] args = { "a", 12.5, null };

            foreach (KeyValuePair<string, string> pair in English().Where(p => p.Key.StartsWith("cmd.")))
            {
                string expected;

                try
                {
                    expected = string.Format(System.Globalization.CultureInfo.InvariantCulture, pair.Value, args);
                }
                catch (System.FormatException)
                {
                    continue;
                }

                Assert.Equal(expected, CadTexts.Line(pair.Key, args[0], args[1], args[2]));
            }
        }

        [Fact]
        public void ADimensionOfAModelIsCalledSoByAKeyOfItsOwn()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, -30));
            DxfRotatedDimension dimension = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            new CadOwnerTag("Test.Model", "VIEW-1").WriteTo(dimension);
            document.Owners.Register(new MoveOnlyOwner());

            Run(session, "EXPLODE", new[] { dimension.Handle }, Enter, Esc);

            string line = Assert.Single(session.History, l => l.Contains("belongs to the model"));
            Assert.Equal("This dimension belongs to the model and cannot be exploded here.", line);
            Assert.DoesNotContain("dimension", Values(line));
        }

        private sealed class MoveOnlyOwner : ICadEntityOwner
        {
            public string Name => "Test.Model";

            public CadEditRule GetEditRule(DxfEntity entity) => CadEditRule.MoveOnly;

            public bool TryApply(CadDocument document, CadEdit edit) => false;
        }
    }
}
