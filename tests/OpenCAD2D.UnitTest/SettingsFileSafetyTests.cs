using System;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The settings file and the tool palettes file are written in one piece (a failed write leaves the old file) and a file
    /// that does not read is copied aside before the defaults are used, so that the next save never writes them over what
    /// the user had. Every path is in a folder of the test's own; nothing touches the user's settings.
    /// </summary>
    public sealed class SettingsFileSafetyTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gh-settings-safety-" + Guid.NewGuid().ToString("N")
        );

        public SettingsFileSafetyTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
        }

        private string[] Files() => Directory.GetFiles(_folder).Select(Path.GetFileName).OrderBy(n => n).ToArray();

        [Theory]
        [InlineData("{\"units\":{\"decimal\":\"Point\"")]
        [InlineData("{\"units\":{\"decimal\":\"Point\"}")]
        [InlineData("{\"units\":{\"decimal\":\"Po")]
        [InlineData("{\"units\":{\"decimal\":")]
        public void ACutOffSettingsFile_IsKeptAsBad_BeforeTheNextSaveWritesTheDefaultsOverIt(string cutText)
        {
            string path = Path.Combine(_folder, "settings.json");
            byte[] cut = Encoding.UTF8.GetBytes(cutText);
            File.WriteAllBytes(path, cut);

            GlobalSettings settings = GlobalSettings.Load(path);
            settings.Save(path);

            Assert.Equal(cut, File.ReadAllBytes(path + ".bad"));
            Assert.Equal(settings.ToJson(), File.ReadAllText(path));
            Assert.Equal(new[] { "settings.json", "settings.json.bad" }, Files());
        }

        [Fact]
        public void AnEmptySettingsFile_ReadsAsTheDefaults_WithNothingToKeep()
        {
            string path = Path.Combine(_folder, "settings.json");
            File.WriteAllBytes(path, new byte[0]);

            GlobalSettings settings = GlobalSettings.Load(path);

            Assert.Equal(new GlobalSettings().ToJson(), settings.ToJson());
            Assert.Equal(new[] { "settings.json" }, Files());
        }

        [Fact]
        public void AnEmptyToolPalettesFile_ReadsAsTheStarterSet_WithNothingToKeep()
        {
            string path = Path.Combine(_folder, "palettes.json");
            File.WriteAllBytes(path, new byte[0]);

            CadToolPalettes set = CadToolPalettes.Load(path);

            Assert.Equal(CadToolPalettes.CreateStarter().ToJson(), set.ToJson());
            Assert.Equal(new[] { "palettes.json" }, Files());
        }

        [Fact]
        public void LoadingTheSameCutOffFileAgain_KeepsOneCopy_AndADifferentOneKeepsASecond()
        {
            string path = Path.Combine(_folder, "settings.json");
            File.WriteAllText(path, "{\"a\":");
            GlobalSettings.Load(path);
            GlobalSettings.Load(path);
            File.WriteAllText(path, "{\"b\":");
            GlobalSettings.Load(path);

            Assert.Equal(new[] { "settings.json", "settings.json.bad", "settings.json.bad2" }, Files());
            Assert.Equal("{\"a\":", File.ReadAllText(path + ".bad"));
            Assert.Equal("{\"b\":", File.ReadAllText(path + ".bad2"));
        }

        [Fact]
        public void AGoodSettingsFile_MakesNoCopy_AndASaveLeavesNoTemporaryFile()
        {
            string path = Path.Combine(_folder, "settings.json");
            new GlobalSettings().Save(path);
            GlobalSettings.Load(path).Save(path);

            Assert.Equal(new[] { "settings.json" }, Files());
        }

        [Fact]
        public void ASaveThatCannotReplaceTheFile_LeavesTheOldFileWhole_AndNoTemporaryFile()
        {
            string path = Path.Combine(_folder, "settings.json");
            new GlobalSettings().Save(path);
            byte[] before = File.ReadAllBytes(path);

            // Open for reading by someone who shares writing but not deleting: the old way truncated it and wrote on; the
            // new way writes beside it and cannot replace it.
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                Assert.Throws<IOException>(() => new GlobalSettings().Save(path));
            }

            Assert.Equal(before, File.ReadAllBytes(path));
            Assert.Equal(new[] { "settings.json" }, Files());
        }

        [Fact]
        public void ACutOffToolPalettesFile_IsKeptAsBad_BeforeTheNextSaveWritesTheStarterSetOverIt()
        {
            string path = Path.Combine(_folder, "palettes.json");
            byte[] cut = Encoding.UTF8.GetBytes(
                "{\"format\":\"OpenCAD2D.ToolPalettes\",\"palettes\":[{\"name\":\"Mine\""
            );
            File.WriteAllBytes(path, cut);

            CadToolPalettes set = CadToolPalettes.Load(path);
            set.Save(path);

            Assert.Equal(cut, File.ReadAllBytes(path + ".bad"));
            Assert.Equal(set.ToJson(), File.ReadAllText(path));
            Assert.Equal(new[] { "palettes.json", "palettes.json.bad" }, Files());
        }

        [Fact]
        public void AToolPalettesSaveThatCannotReplaceTheFile_LeavesTheOldFileWhole()
        {
            string path = Path.Combine(_folder, "palettes.json");
            CadToolPalettes.CreateStarter().Save(path);
            byte[] before = File.ReadAllBytes(path);

            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                Assert.Throws<IOException>(() => CadToolPalettes.CreateStarter().Save(path));
            }

            Assert.Equal(before, File.ReadAllBytes(path));
            Assert.Equal(new[] { "palettes.json" }, Files());
        }
    }
}
