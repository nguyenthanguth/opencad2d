using System;
using System.Globalization;
using System.IO;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The language kept in the settings (app-languages.md): a first start takes the language of Windows, a file of an earlier
    /// version stays English, and a tag this version does not know shows English and stays in the file.
    /// </summary>
    public sealed class LanguageSettingTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        public LanguageSettingTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        private string Settings => Path.Combine(_folder, "settings.json");

        private static readonly CultureInfo Vietnam = CultureInfo.GetCultureInfo("vi-VN");

        private string Written(string json)
        {
            File.WriteAllText(Settings, json);
            return Settings;
        }

        [Fact]
        public void AFirstStartTakesTheLanguageOfWindows()
        {
            GlobalSettings settings = GlobalSettings.Load(Settings);
            Assert.True(settings.IsFirstStart);
            Assert.Null(settings.Language);
            Assert.Same(CadLanguage.English, settings.ShownLanguage);

            settings.ChooseFirstLanguage(Vietnam);

            Assert.Equal("vi", settings.Language);
            Assert.Equal("vi", settings.ShownLanguage.Tag);
            Assert.False(File.Exists(Settings)); // Nothing is written for it alone.

            settings.SaveChanged(Settings);
            GlobalSettings again = GlobalSettings.Load(Settings);
            Assert.False(again.IsFirstStart);
            Assert.Equal("vi", again.Language);
            Assert.Equal("vi", again.Clone().Language);
        }

        [Fact]
        public void AFirstStartUnderALanguageNotOfTheTenTakesEnglish()
        {
            GlobalSettings settings = GlobalSettings.Load(Settings);
            settings.ChooseFirstLanguage(CultureInfo.GetCultureInfo("it-IT"));

            Assert.Equal("en", settings.Language);
        }

        [Theory]
        [InlineData("{\"format\": 1}")]
        [InlineData("{\"format\": 1, \"canvas\": {}}")]
        [InlineData("not a settings file")]
        public void AFileOfAnEarlierVersionStaysEnglishWhateverWindowsSpeaks(string json)
        {
            GlobalSettings settings = GlobalSettings.Load(Written(json));
            settings.ChooseFirstLanguage(Vietnam);

            Assert.False(settings.IsFirstStart);
            Assert.Null(settings.Language);
            Assert.Same(CadLanguage.English, settings.ShownLanguage);
            Assert.DoesNotContain("\"language\"", settings.ToJson());
        }

        [Fact]
        public void ATagThisVersionDoesNotKnowShowsEnglishAndStaysInTheFile()
        {
            GlobalSettings settings = GlobalSettings.Load(Written("{\"format\": 1, \"language\": \"th\"}"));
            settings.ChooseFirstLanguage(Vietnam);

            Assert.Equal("th", settings.Language);
            Assert.Same(CadLanguage.English, settings.ShownLanguage);

            settings.PickboxPixels = 9;
            settings.SaveChanged(Settings);

            Assert.Contains("\"language\": \"th\"", File.ReadAllText(Settings));
        }

        [Fact]
        public void TheLanguageAnotherCopyChoseStaysWhenThisOneSavesSomethingElse()
        {
            GlobalSettings first = GlobalSettings.Load(Written("{\"format\": 1}"));
            GlobalSettings second = GlobalSettings.Load(Settings);
            second.Language = "ja";
            second.SaveChanged(Settings);

            first.PickboxPixels = 9;
            first.SaveChanged(Settings);

            Assert.Equal("ja", GlobalSettings.Load(Settings).Language);
        }

        [Fact]
        public void DefaultSettingsHoldNoLanguageAndShowEnglish()
        {
            var settings = new GlobalSettings();
            settings.ChooseFirstLanguage(Vietnam);

            Assert.Null(settings.Language);
            Assert.Same(CadLanguage.English, settings.ShownLanguage);
            Assert.DoesNotContain("\"language\"", settings.ToJson());
        }
    }
}
