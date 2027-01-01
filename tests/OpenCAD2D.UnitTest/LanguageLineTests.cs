using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <see cref="CadTexts.Line"/>, for the lines of long listings: the words of <see cref="CadTexts.Format"/>, whose source
    /// is remembered only while the screen is in another language than English.
    /// </summary>
    // Alone: it asks where the words of a history line came from, which a thousand lines of another test push out.
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class LanguageLineTests
    {
        public LanguageLineTests() => LanguageTables.Add();

        [Fact]
        public void TheSetupOfAnUpdateSpeaksTheLanguageOfTheScreen()
        {
            try
            {
                CadTexts.Screen = CadLanguage.Find("vi");
                Assert.EndsWith(
                    " /RELAUNCH=1 /LANG=vietnamese",
                    OpenCAD2D.Updates.UpdateSetup.StartInfo("setup.exe").Arguments
                );
            }
            finally
            {
                CadTexts.Screen = CadLanguage.English;
            }
        }

        [Fact]
        public void InEnglishALineIsAPlainStringWithNumbersThatHaveAPoint()
        {
            string line = CadTexts.Line("test.number", 2.5);

            Assert.Equal("Length = 2.50", line);
            Assert.False(CadTexts.HasSource(line));
            Assert.Equal("Length = 2.50", CadTexts.Format("test.number", 2.5));
            Assert.Equal("Layer", CadTexts.Line("test.plain"));
        }

        [Fact]
        public void WithTheScreenInAnotherLanguageALineRemembersWhereItCameFrom()
        {
            CadLanguage vietnamese = CadLanguage.Find("vi");
            CadTexts.Screen = vietnamese;

            try
            {
                string line = CadTexts.Line("test.number", 2.5);

                Assert.Equal("Length = 2.50", line);
                Assert.Equal("Dài = 2.50", CadTexts.In(line, vietnamese));
            }
            finally
            {
                CadTexts.Screen = CadLanguage.English;
            }
        }

        [Fact]
        public void ArgumentsThatDoNotFitLeaveTheWordsAsTheyAre() =>
            Assert.Equal("{0} in {1}", CadTexts.Line("test.in", "one"));
    }
}
