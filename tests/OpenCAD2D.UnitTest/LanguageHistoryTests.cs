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
            Assert.Equal("Chỉ điểm đầu or [Undo]:", CadTexts.In(session.PromptText, vi));
        }

        [Fact]
        public void APromptOfTheEngineOfTodayHasNoSource()
        {
            CadCommandSession session = Session();
            session.Start("LINE");
            session.Feed("0,0");

            Assert.False(CadTexts.HasSource(session.PromptText));
            Assert.All(session.History, line => Assert.False(CadTexts.HasSource(line)));
        }
    }
}
