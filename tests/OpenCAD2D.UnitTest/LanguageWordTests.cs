using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A word put into a sentence of the command line comes by a key, so that it is translated with the sentence: the kind
    /// of an object, the kind of a standard and the word a row of a block's property starts with.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class LanguageWordTests
    {
        [Fact]
        public void TheKindOfAnObjectSaidInASentenceHasAKey()
        {
            var entities = new DxfEntity[] { new DxfLine(), new DxfCircle(), new DxfDBText(), new DxfMText() };
            var english = new[] { "line", "circle", "dbtext", "mtext" };

            for (int i = 0; i < entities.Length; i++)
            {
                string kind = CadDocument.KindName(entities[i]);
                Assert.Equal(english[i], kind);
                Assert.True(CadTexts.HasSource(kind), kind);
            }
        }

        [Fact]
        public void TheKindOfAStandardSaidInASentenceHasAKey()
        {
            foreach (CadDwsKind kind in (CadDwsKind[])System.Enum.GetValues(typeof(CadDwsKind)))
            {
                string said = CadDwsCheck.KindName(kind);
                Assert.True(CadTexts.HasSource(said), said);
            }
        }

        [Theory]
        [InlineData("Horizontal")]
        [InlineData("Vertical")]
        [InlineData("Angle")]
        [InlineData("Distance")]
        [InlineData("Position")]
        [InlineData("Flip")]
        [InlineData("Visibility")]
        [InlineData("Lookup")]
        [InlineData("Dist")]
        [InlineData("Horz")]
        [InlineData("Vert")]
        public void TheWordARowOfABlockPropertyStartsWithHasAKey(string word)
        {
            string said = CadBlockAuthoring.WordSaid(word);

            Assert.Equal(word, said);
            Assert.True(CadTexts.HasSource(said), said);
        }

        [Theory]
        [InlineData("ARC", "0,0|10,0|20,0")]
        [InlineData("INSNAME", "a<b")]
        public void TheMarkOfARefusalHasAKey(string command, string answers)
        {
            var session = new CadCommandSession(Blank(), CadCommandRegistry.CreateDefault());
            session.Start(command);

            foreach (string answer in answers.Split('|'))
            {
                session.Feed(answer);
            }

            string[] said = session.History.Where(l => l.Contains("*Invalid*")).ToArray();

            Assert.NotEmpty(said);
            Assert.All(said, line => Assert.True(CadTexts.HasSource(line), line));
        }

        [Fact]
        public void TheSyntaxTheCalculatorAsksForHasAKey()
        {
            Exception refused = Assert.ThrowsAny<Exception>(() => CadCalculator.Evaluate("getvar"));

            Assert.Equal("Use GETVAR(AutoCAD_system_variable)", refused.Message);
            Assert.True(CadTexts.HasSource(refused.Message));
        }

        [Fact]
        public void WhatAParameterCannotBeWorkedOutForKeepsItsKeyAfterTheName()
        {
            var set = new CadConstraintSet();
            set.Parameters.Add(new CadParameter("d1", "nosuch*2", 1.0, false));

            Assert.False(CadConstraints.Evaluate(set, out string error));
            Assert.StartsWith("d1: ", error);
            Assert.True(CadTexts.HasSource(error), error);
        }

        [Theory]
        [InlineData("UCS", "NAmed|Restore|nosuch", "nosuch")]
        [InlineData("-PLOT", "Y||nosuch", "nosuch")]
        public void ARefusalSaidOnceSaysWhereItCameFromInEnglishToo(string command, string answers, string word)
        {
            var session = new CadCommandSession(Blank(), CadCommandRegistry.CreateDefault());
            session.Start(command);

            foreach (string answer in answers.Split('|'))
            {
                session.Feed(answer);
            }

            string said = session.History.Last(l => l.Contains(word) && !l.EndsWith(": " + word));

            Assert.True(CadTexts.HasSource(said), said);
        }

        [Fact]
        public void TheKeywordsOfAreaAreNoTextsOfTheLanguageFiles()
        {
            var session = new CadCommandSession(Blank(), CadCommandRegistry.CreateDefault());
            session.Start("AREA");
            session.Feed("Add area");

            Assert.All(session.Prompt.Keywords, keyword => Assert.False(CadTexts.HasSource(keyword), keyword));
        }

        [Fact]
        public void OneEnglishWordOfTwoMeaningsInPropertiesHasTwoKeys()
        {
            object Word(string name) =>
                typeof(CadProperties)
                    .GetNestedType("Word", System.Reflection.BindingFlags.NonPublic)
                    ?.GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                    ?.GetValue(null);

            foreach (
                (string one, string other) in new[]
                {
                    ("Line", "CentreLine"),
                    ("Fit", "FitJustify"),
                    ("Fit", "FitMethod"),
                    ("FitJustify", "FitMethod"),
                }
            )
            {
                Assert.NotNull(Word(other));
                Assert.Equal(Word(one) as string == "Line" ? "Line" : "Fit", Word(other));
                Assert.NotSame(Word(one), Word(other));
            }
        }
    }
}
