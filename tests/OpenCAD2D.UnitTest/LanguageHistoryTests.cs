using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The history of a command line whose prompts have words of the language files: a program reads English to the byte, and
    /// each line still says where its words came from.
    /// </summary>
    // Alone: it asks where the words of a history line came from, which a thousand lines of another test push out.
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class LanguageHistoryTests
    {
        public LanguageHistoryTests() => LanguageTables.Add();

        private static CadCommandSession Session()
        {
            var registry = CadCommandRegistry.CreateDefault();
            registry.Add(new CadCommand("LANGASK", Ask));
            return new CadCommandSession(Blank(), registry);
        }

        private static IEnumerable<CadPrompt> Ask(CadCommandContext context)
        {
            yield return CadPrompt.ForPoint(CadTexts.Get("test.first"));
            yield return CadPrompt.ForPoint(CadTexts.Get("test.first"), keywords: new[] { "Undo" });
        }

        [Fact]
        public void AnAnsweredPromptKeepsItsSourceAndReadsInEnglishToAProgram()
        {
            CadCommandSession session = Session();
            CadLanguage vi = CadLanguage.Find("vi");
            session.Start("LANGASK");

            Assert.Equal("Specify first point:", session.PromptText);
            Assert.Equal("Chỉ điểm đầu:", CadTexts.In(session.PromptText, vi));

            Assert.True(session.Feed("5,5"));
            string line = session.History[session.History.Count - 1];

            Assert.Equal("Specify first point: 5,5", line);
            Assert.Equal("Chỉ điểm đầu: 5,5", CadTexts.In(line, vi));
            Assert.Equal("Specify first point or [Undo]:", session.PromptText);
            string or = CadTexts.In(CadTexts.Get("cmd.common.or"), vi);
            Assert.Equal("Chỉ điểm đầu " + or + " [Undo]:", CadTexts.In(session.PromptText, vi));
        }

        [Fact]
        public void ThePromptsOfARoutinesCommandKeepTheirSourceInTheLinesTheyAreJoinedInto()
        {
            CadCommandSession session = Session();
            CadLanguage vi = CadLanguage.Find("vi");

            // The routine writes between the arguments, so each prompt's line is joined with what follows it.
            session.Feed(
                "(progn (command \"LANGASK\") (princ \"ab\") (command \"5,5\") (princ \"cd\") (command \"6,6\"))"
            );
            string[] asked = session.History.Where(l => l.Contains("Specify first point")).ToArray();

            Assert.Equal(2, asked.Length);
            Assert.All(asked, line => Assert.DoesNotContain("Specify first point", CadTexts.In(line, vi)));
        }

        [Fact]
        public void APromptOfLineIsTheEnglishOfAutoCadAndKnowsItsKey()
        {
            CadCommandSession session = Session();
            session.Start("LINE");

            Assert.Equal("Specify first point:", session.PromptText);
            Assert.True(CadTexts.HasSource(session.PromptText));

            session.Feed("0,0");

            Assert.Equal("Specify next point or [Undo]:", session.PromptText);
            Assert.True(CadTexts.HasSource(session.PromptText));
        }
    }
}
