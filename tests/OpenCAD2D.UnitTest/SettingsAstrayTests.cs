using System;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Settings that two running apps, or a file caught half written, would lose: a settings file read while it is being
    /// written, a trusted folder spelled two ways, and the widths of the columns of palettes with what is remembered about
    /// them. Every file is in a temporary folder.
    /// </summary>
    public sealed class SettingsAstrayTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "fs2-" + Guid.NewGuid().ToString("N"));

        public SettingsAstrayTests() => Directory.CreateDirectory(_folder);

        private string File_ => Path.Combine(_folder, "settings.json");

        public void Dispose() => Directory.Delete(_folder, true);

        private void TwoApps(out GlobalSettings here, out GlobalSettings there, Action<GlobalSettings> first = null)
        {
            var settings = new GlobalSettings();
            first?.Invoke(settings);
            settings.Save(File_);
            here = GlobalSettings.Load(File_);
            there = GlobalSettings.Load(File_);
        }

        private GlobalSettings Saved() => GlobalSettings.Load(File_);

        [Fact]
        public void AFileHalfWrittenWhenItIsFirstReadIsReadAgain()
        {
            new GlobalSettings { TrustedPaths = @"D:\one;D:\two" }.Save(File_);
            byte[] whole = File.ReadAllBytes(File_);
            File.WriteAllBytes(File_, whole.Take(whole.Length / 2).ToArray());

            GlobalSettings read = GlobalSettings.LoadWithRetry(File_, () => File.WriteAllBytes(File_, whole));

            Assert.Equal(@"D:\one;D:\two", read.TrustedPaths);
            Assert.False(read.DidNotParse);
            Assert.False(File.Exists(File_ + ".bad"));
        }

        [Fact]
        public void AFileStillBrokenAfterTheLastReadIsKeptAsideAndTheCopyNamed()
        {
            File.WriteAllText(File_, "{ \"security\": {", new UTF8Encoding(false));
            int pauses = 0;

            GlobalSettings read = GlobalSettings.LoadWithRetry(File_, () => pauses++);

            Assert.Equal(3, pauses);
            Assert.True(read.DidNotParse);
            Assert.Equal(File_ + ".bad", read.KeptAsidePath);
            Assert.True(File.Exists(read.KeptAsidePath));
        }

        private byte[] Locked()
        {
            new GlobalSettings { TrustedPaths = @"D:\one;D:\two", SecureLoad = 2 }.Save(File_);
            return File.ReadAllBytes(File_);
        }

        [Fact]
        public void AFileGoodAgainBeforeTheFirstSaveKeepsWhatItHolds()
        {
            byte[] whole = Locked();
            File.WriteAllBytes(File_, whole.Take(whole.Length / 2).ToArray());
            GlobalSettings read = GlobalSettings.Load(File_);
            File.WriteAllBytes(File_, whole);

            read.SaveChanged(File_);

            Assert.Equal(@"D:\one;D:\two", Saved().TrustedPaths);
            Assert.Equal(2, Saved().SecureLoad);
        }

        [Fact]
        public void AWriterThatFinishesAfterTheLastReadKeepsWhatItWrote_WithOurChangeOnTop()
        {
            byte[] whole = Locked();
            File.WriteAllBytes(File_, whole.Take(whole.Length / 2).ToArray());
            int pauses = 0;
            GlobalSettings read = GlobalSettings.LoadWithRetry(File_, () => pauses++);
            Assert.Equal(3, pauses);
            File.WriteAllBytes(File_, whole);

            read.TrustedPaths = @"D:\three";
            read.SaveChanged(File_);

            Assert.Equal(@"D:\three;D:\one;D:\two", Saved().TrustedPaths);
            Assert.Equal(2, Saved().SecureLoad);
        }

        [Fact]
        public void AFileThatStaysBrokenIsWrittenWhole()
        {
            File.WriteAllText(File_, "{ \"security\": {", new UTF8Encoding(false));
            GlobalSettings read = GlobalSettings.Load(File_);
            read.TrustedPaths = @"D:\three";

            read.SaveChanged(File_);

            Assert.False(Saved().DidNotParse);
            Assert.Equal(@"D:\three", Saved().TrustedPaths);
        }

        [Theory]
        [InlineData(@"D:/share", @"D:\share")]
        [InlineData(@"d:/share/", @"D:\Share")]
        [InlineData(@"%FS2_SHARE%\lisp", @"D:\variable\lisp")]
        public void ATrustedFolderSpelledTwoWaysIsOneInTheMerge(string one, string other)
        {
            Environment.SetEnvironmentVariable("FS2_SHARE", @"D:\variable");
            TwoApps(out GlobalSettings here, out GlobalSettings there, s => s.TrustedPaths = one + @";D:\own");
            here.TrustedPaths = @"D:\own";
            here.SaveChanged(File_);

            // The other app has the folder in the other spelling and adds one: the folder removed does not come back.
            there.TrustedPaths = other + @";D:\own;D:\new";
            there.SaveChanged(File_);

            Assert.Equal(@"D:\own;D:\new", Saved().TrustedPaths);
        }

        [Fact]
        public void AColumnDraggedByAnotherAppForgetsThatItWasWidened()
        {
            TwoApps(out GlobalSettings widens, out GlobalSettings drags);
            widens.PropertiesWidth = 500.0;
            widens.DesignCenterWidened = (312.0, true);
            widens.SaveChanged(File_);

            drags.PropertiesWidth = 350.0;
            drags.SaveChanged(File_);

            Assert.Equal(350.0, Saved().PropertiesWidth);
            Assert.Null(Saved().DesignCenterWidened);
        }

        [Fact]
        public void TheNoteOfAWidenedColumnStaysWhereAnotherAppDragsTheOtherColumn()
        {
            TwoApps(out GlobalSettings widens, out GlobalSettings drags);
            widens.PropertiesWidth = 500.0;
            widens.DesignCenterWidened = (312.0, true);
            widens.SaveChanged(File_);

            drags.PaletteColumnWidth = 350.0;
            drags.SaveChanged(File_);

            Assert.Equal((312.0, true), Saved().DesignCenterWidened);
        }

        [Fact]
        public void PuttingBackTheWidthOfOneColumnLeavesTheNoteOfTheOtherColumn()
        {
            TwoApps(out GlobalSettings widens, out GlobalSettings restores, s =>
            {
                s.PaletteColumnWidth = 480.0;
                s.DesignCenterWidened = (312.0, false);
            });
            widens.PropertiesWidth = 500.0;
            widens.DesignCenterWidened = (300.0, true);
            widens.SaveChanged(File_);

            restores.PaletteColumnWidth = 312.0;
            restores.DesignCenterWidened = null;
            restores.SaveChanged(File_);

            Assert.Equal((300.0, true), Saved().DesignCenterWidened);
            Assert.Equal(312.0, Saved().PaletteColumnWidth);
        }

        [Fact]
        public void TheWidthsTwoAppsGaveWithDesignCenterAreBothKept()
        {
            TwoApps(out GlobalSettings column, out GlobalSettings properties);
            column.PaletteColumnWidth = 400.0;
            column.PaletteColumnWidthSetWithDesignCenter = true;
            column.SaveChanged(File_);

            properties.PropertiesWidth = 420.0;
            properties.PropertiesWidthSetWithDesignCenter = true;
            properties.SaveChanged(File_);

            Assert.True(Saved().PaletteColumnWidthSetWithDesignCenter);
            Assert.True(Saved().PropertiesWidthSetWithDesignCenter);
        }

        [Fact]
        public void TheMarkOfAWidthGivenWithDesignCenterGoesWithTheWidth()
        {
            TwoApps(out GlobalSettings marks, out GlobalSettings drags);
            marks.PaletteColumnWidth = 400.0;
            marks.PaletteColumnWidthSetWithDesignCenter = true;
            marks.SaveChanged(File_);

            drags.PaletteColumnWidth = 350.0;
            drags.SaveChanged(File_);

            Assert.Equal(350.0, Saved().PaletteColumnWidth);
            Assert.False(Saved().PaletteColumnWidthSetWithDesignCenter);
        }

        [Fact]
        public void OnlyTheMarksThatHoldAreWritten()
        {
            var settings = new GlobalSettings { PaletteColumnWidthSetWithDesignCenter = true };

            string json = settings.ToJson();

            int at = json.IndexOf("\"designCenterWidthSet\"", StringComparison.Ordinal);
            Assert.True(at >= 0);
            string group = json.Substring(at, json.IndexOf('}', at) - at);
            Assert.DoesNotContain("false", group);
        }
    }
}
