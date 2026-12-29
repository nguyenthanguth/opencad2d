using System;
using OpenCAD2D.EditorInput;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// What M16 measured in AutoCAD 2021 of the questions M01 began: defaults, limits, refusals and keyword lists
    /// (accoreconsole, one source built twice).
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class PromptMeasuredTests
    {
        private static string Ask(Action<Editor> question, params string[] lines) => CommandRun.Say(question, lines);

        [Fact]
        public void APointQuestionChecksTheLimits_AndAnIntegerQuestionHasNoLimits_Unless_Set()
        {
            Assert.True(new PromptPointOptions("m").LimitsChecked);
            Assert.True(new PromptCornerOptions("m", default).LimitsChecked);
            Assert.Equal(int.MinValue, new PromptIntegerOptions("m").LowerLimit);
            Assert.Equal(int.MaxValue, new PromptIntegerOptions("m").UpperLimit);
        }

        [Fact]
        public void ADefaultValueNeverSetCannotBeRead_AndSettingOneUsesIt()
        {
            Assert.Throws<NullReferenceException>(() => new PromptIntegerOptions("m").DefaultValue);
            Assert.Throws<NullReferenceException>(() => new PromptDoubleOptions("m").DefaultValue);
            Assert.Throws<NullReferenceException>(() => new PromptStringOptions("m").DefaultValue);
            var options = new PromptIntegerOptions("m") { DefaultValue = 3 };
            Assert.True(options.UseDefaultValue);
        }

        [Theory]
        [InlineData(true, true, "Requires an integer value.")]
        [InlineData(false, true, "Requires a positive integer.")]
        [InlineData(true, false, "Requires a nonzero integer.")]
        [InlineData(false, false, "Requires a positive nonzero integer.")]
        public void AWordAtAnInteger_SaysWhatIsWanted(bool negative, bool zero, string words)
        {
            var options = new PromptIntegerOptions("\nI") { AllowNegative = negative, AllowZero = zero };

            string said = Ask(ed => ed.GetInteger(options), "abc", "5");

            Assert.Equal("I: abc\n" + words + "\nI: 5", said);
        }

        [Fact]
        public void LimitsAreSaidRaisedToWhatTheFlagsLeave()
        {
            var options = new PromptIntegerOptions("\nI")
            {
                AllowZero = false,
                AllowNegative = false,
                LowerLimit = -10,
                UpperLimit = 10,
            };

            string said = Ask(ed => ed.GetInteger(options), "0", "2");

            Assert.Equal("I: 0\nRequires an integer between 1 and 10.\nI: 2", said);
        }

        [Fact]
        public void MinusNought_IsRefusedAsOutOf16Bits()
        {
            string said = Ask(ed => ed.GetInteger("\nI"), "-0", "0");

            Assert.Equal("I: -0\nRequires an integer between -32768 and 32767.\nI: 0", said);
        }

        [Fact]
        public void ANumberOutOf16Bits_IsAKeywordWhereAnyTextAnswers()
        {
            PromptIntegerResult result = null;
            var options = new PromptIntegerOptions("\nI") { AllowArbitraryInput = true };

            Ask(ed => result = ed.GetInteger(options), "40000");

            Assert.Equal(PromptStatus.Keyword, result.Status);
            Assert.Equal("40000", result.StringResult);
        }

        [Fact]
        public void TheDefaultKeyword_IsSetByItsGlobalNameAlone()
        {
            var options = new PromptKeywordOptions("\nK");
            options.Keywords.Add("Alpha");
            options.Keywords.Add("Two", "Deux");
            options.Keywords.Add("Off", "Off", "Off", true, false);

            options.Keywords.Default = "Two";

            foreach (string wrong in new[] { "two", "Deux", "zz", "", "Off" })
            {
                Assert.Throws<ArgumentException>(() => options.Keywords.Default = wrong);
            }

            Assert.Equal("Two", options.Keywords.Default);
        }

        [Fact]
        public void KeywordListsOfTwoLengths_AreRefused_AndAListThatShowsNothingIsEmpty()
        {
            Assert.Throws<ArgumentException>(() => new PromptKeywordOptions("Go [Yes/No]", "Y"));
            Assert.Throws<ArgumentException>(() => new PromptKeywordOptions("Go [Yes]", "Y N"));
            var none = new KeywordCollection();
            none.Add("A", "A", "A", true, false);
            Assert.Equal("", none.GetDisplayString(false));
        }

        [Fact]
        public void AnswersAreWrittenAsAutoCadWritesThem()
        {
            PromptResult word = null;
            PromptPointResult point = null;
            PromptIntegerResult number = null;

            Ask(
                ed =>
                {
                    word = ed.GetString("\nS");
                    point = ed.GetPoint("\nP");
                    number = ed.GetInteger("\nI");
                },
                "abc",
                "1,2,3",
                "7"
            );

            Assert.Equal("(OK,abc)", word.ToString());
            Assert.Equal("((OK,),(1,2,3))", point.ToString());
            Assert.Equal("((OK,),7)", number.ToString());
        }

        [Fact]
        public void ANullMessageIsAnArgumentException()
        {
            Ask(ed =>
            {
                Assert.Throws<ArgumentException>(() => ed.GetPoint((string)null));
                Assert.Throws<ArgumentException>(() => ed.WriteMessage(null, 1));
            });
        }
    }
}
