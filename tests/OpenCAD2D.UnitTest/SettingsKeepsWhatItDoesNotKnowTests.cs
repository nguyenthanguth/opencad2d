using System;
using System.IO;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What a save of the settings leaves where it is: the keys a newer version wrote, the ten copies of a file that did not
    /// read, and a trusted folder written as one <c>%NAME%</c> that holds several. Every file is in a temporary folder.
    /// </summary>
    public sealed class SettingsKeepsWhatItDoesNotKnowTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "sk-" + Guid.NewGuid().ToString("N"));

        public SettingsKeepsWhatItDoesNotKnowTests() => Directory.CreateDirectory(_folder);

        private string File_ => Path.Combine(_folder, "settings.json");

        public void Dispose() => Directory.Delete(_folder, true);

        [Fact]
        public void KeysOfANewerVersion_StayAfterAChangeIsSaved()
        {
            new GlobalSettings().Save(File_);
            string text = File.ReadAllText(File_);
            text = text.Replace("\"canvas\": {", "\"canvas\": {\n    \"rulers\": [1, \"two\"],");
            text = text.Replace("{\n  \"format\"", "{\n  \"later\": {\n    \"on\": true\n  },\n  \"format\"");
            File.WriteAllText(File_, text);

            GlobalSettings settings = GlobalSettings.Load(File_);
            settings.NoteRecentCommand("LINE");
            settings.SaveChanged(File_);
            settings.NoteRecentCommand("ARC");
            settings.SaveChanged(File_);

            string saved = File.ReadAllText(File_);
            Assert.Contains("\n  \"later\": {\n    \"on\": true\n  }", saved);
            Assert.Contains("\"rulers\": [\n      1,\n      \"two\"\n    ]", saved);
            Assert.Equal(new[] { "ARC", "LINE" }, GlobalSettings.Load(File_).RecentCommands);
        }

        [Fact]
        public void AKeyThisVersionReadsAsAnOlderOne_IsNotKeptBesideWhatItBecame()
        {
            new GlobalSettings().Save(File_);
            string text = File.ReadAllText(File_)
                .Replace("\"canvas\": {", "\"canvas\": {\n    \"selectByDragging\": true,");
            File.WriteAllText(File_, text);

            GlobalSettings settings = GlobalSettings.Load(File_);
            Assert.True(settings.SelectByDragging);
            settings.NoteRecentCommand("LINE");
            settings.SaveChanged(File_);

            Assert.DoesNotContain("selectByDragging", File.ReadAllText(File_));
            Assert.True(GlobalSettings.Load(File_).SelectByDragging);
        }

        [Fact]
        public void ASaveOfAFileWithNoStrangeKey_WritesWhatToJsonWrites()
        {
            new GlobalSettings().Save(File_);
            GlobalSettings settings = GlobalSettings.Load(File_);
            settings.NoteRecentCommand("LINE");

            settings.SaveChanged(File_);

            Assert.Equal(settings.ToJson(), File.ReadAllText(File_));
        }

        [Fact]
        public void WithAllTenCopiesTaken_TheOldestIsWrittenOver()
        {
            DateTime day = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

            for (int i = 1; i <= 9; i++)
            {
                string copy = File_ + (i == 1 ? ".bad" : ".bad" + i);
                File.WriteAllText(copy, "copy " + i);
                File.SetLastWriteTimeUtc(copy, day.AddDays(i == 4 ? 0 : i));
            }

            File.WriteAllText(File_, "{ cut");

            string aside = CadSettingsFile.KeepAside(File_);

            Assert.Equal(File_ + ".bad4", aside);
            Assert.Equal("{ cut", File.ReadAllText(File_ + ".bad4"));
            Assert.Equal("copy 9", File.ReadAllText(File_ + ".bad9"));
        }

        [Fact]
        public void AnEntryHoldingTwoFolders_StaysAsWritten()
        {
            Environment.SetEnvironmentVariable("OPENCAD2D_TWO", @"D:\first;D:\second");

            try
            {
                const string Written = @"%OPENCAD2D_TWO%;D:\third";

                Assert.Equal(Written, CadLoadSecurity.AsWritten(Written, @"D:\first;D:\second;D:\third"));
                Assert.Equal(
                    @"%OPENCAD2D_TWO%;D:\third;D:\fourth",
                    CadLoadSecurity.AsWritten(Written, @"D:\first;D:\second;D:\third;D:\fourth")
                );
                Assert.Equal(@"D:\second;D:\third", CadLoadSecurity.AsWritten(Written, @"D:\second;D:\third"));
            }
            finally
            {
                Environment.SetEnvironmentVariable("OPENCAD2D_TWO", null);
            }
        }
    }
}
