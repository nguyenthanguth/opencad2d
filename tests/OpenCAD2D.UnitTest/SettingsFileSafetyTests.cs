using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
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
        public void ASaveWhileAnotherProgramHoldsTheFileWithoutLettingItBeReplaced_StillWritesIt()
        {
            string path = Path.Combine(_folder, "settings.json");
            File.WriteAllText(path, "{\"old\":1}");

            // Open for reading by someone who shares writing but not deleting: the file cannot be replaced, so the finished
            // temporary file is written over it, as a plain write would.
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                new GlobalSettings().Save(path);
            }

            Assert.Equal(new GlobalSettings().ToJson(), File.ReadAllText(path));
            Assert.Equal(new[] { "settings.json" }, Files());
        }

        [Fact]
        public void AWriteThatFailsBeforeTheReplace_LeavesTheOldFileWhole_AndNoTemporaryFile()
        {
            string path = Path.Combine(_folder, "settings.json");
            File.WriteAllText(path, "{\"old\":1}");

            // A lone surrogate cannot be encoded by a strict UTF-8: the failure comes after the temporary file was started.
            Assert.ThrowsAny<ArgumentException>(() =>
                CadSettingsFile.Write(path, "{\"a\":\"\ud800\"}", new UTF8Encoding(false, true))
            );

            Assert.Equal("{\"old\":1}", File.ReadAllText(path));
            Assert.Equal(new[] { "settings.json" }, Files());
        }

        [Fact]
        public void ASettingsFileThatIsASymbolicLink_IsSavedWhereItLeads_AndTheLinkStays()
        {
            string real = Path.Combine(_folder, "real");
            Directory.CreateDirectory(real);
            string target = Path.Combine(real, "settings.json");
            File.WriteAllText(target, "{\"old\":1}");
            string link = Path.Combine(_folder, "settings.json");

            if (!MakeFileLink(link, target))
            {
                // No Developer Mode or privilege to make a link on this machine: nothing to check here.
                return;
            }

            new GlobalSettings().Save(link);

            Assert.Equal(new GlobalSettings().ToJson(), File.ReadAllText(target));
            Assert.NotEqual(0, (int)(File.GetAttributes(link) & FileAttributes.ReparsePoint));
            Assert.Equal(new[] { "settings.json" }, Directory.GetFiles(real).Select(Path.GetFileName).ToArray());
            Assert.Equal(new[] { "settings.json" }, Files());
        }

        [Fact]
        public void ASymbolicLinkIsResolvedToItsTargetAsAPlainPath_NotInTheLongForm()
        {
            string real = Path.Combine(_folder, "real");
            Directory.CreateDirectory(real);
            string target = Path.Combine(real, "settings.json");
            File.WriteAllText(target, "{\"old\":1}");
            string link = Path.Combine(_folder, "settings.json");

            if (!MakeFileLink(link, target))
            {
                // No Developer Mode or privilege to make a link on this machine: nothing to check here.
                return;
            }

            // The folder of the test may be given in its 8.3 form (a runner's TEMP is), which the final path spells long: the file is
            // the same one, and the path is plain.
            string resolved = CadSettingsFile.ResolveLink(link);

            Assert.False(resolved.StartsWith(@"\\?\", StringComparison.Ordinal), resolved);
            Assert.EndsWith(Path.Combine("real", "settings.json"), resolved, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("{\"old\":1}", File.ReadAllText(resolved));
        }

        /// <summary>Makes a symbolic link to a file; false where this account may not (no Developer Mode, no privilege).</summary>
        internal static bool MakeFileLink(string link, string target) =>
            CreateSymbolicLink(
                link,
                target,
                2 /* unprivileged create, a file */
            );

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool CreateSymbolicLink(string link, string target, int flags);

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
        public void AToolPalettesSaveWhileAnotherProgramHoldsTheFile_StillWritesIt()
        {
            string path = Path.Combine(_folder, "palettes.json");
            File.WriteAllText(path, "{\"old\":1}");

            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                CadToolPalettes.CreateStarter().Save(path);
            }

            Assert.Equal(CadToolPalettes.CreateStarter().ToJson(), File.ReadAllText(path));
            Assert.Equal(new[] { "palettes.json" }, Files());
        }

        [Theory]
        [InlineData("utf-16", false)]
        [InlineData("utf-16", true)]
        [InlineData("utf-16BE", false)]
        [InlineData("utf-16BE", true)]
        [InlineData("utf-8", false)]
        public void AWholeJsonText_IsWhole_InUtf8AndInUtf16WithOrWithoutABom_EvenWithAnEscapedQuoteInAString(
            string encodingName,
            bool bom
        )
        {
            // A UTF-16 character is two bytes, so the byte after a backslash is half of the quote it escapes.
            string json = "{\"font\":\"A\\\"B\",\"list\":[1,2]}";
            var encoding = Encoding.GetEncoding(encodingName);
            byte[] body = encoding.GetBytes(json);
            byte[] bytes = bom ? encoding.GetPreamble().Concat(body).ToArray() : body;

            Assert.True(CadSettingsFile.IsWhole(bytes));
        }

        [Theory]
        [InlineData("utf-16", false)]
        [InlineData("utf-16BE", false)]
        [InlineData("utf-16", true)]
        public void ACutOffJsonText_IsNotWhole_InUtf16Either(string encodingName, bool bom)
        {
            var encoding = Encoding.GetEncoding(encodingName);
            byte[] body = encoding.GetBytes("{\"font\":\"A\\\"B\",\"list\":[1,2");
            byte[] bytes = bom ? encoding.GetPreamble().Concat(body).ToArray() : body;

            Assert.False(CadSettingsFile.IsWhole(bytes));
        }

        [Fact]
        public void AUtf16SettingsFileWithoutABom_ThatHoldsAnEscapedQuote_ReadsAndIsNotKeptAsBad()
        {
            string path = Path.Combine(_folder, "settings.json");
            var settings = new GlobalSettings { UiFont = "Fancy\"Sans" };
            File.WriteAllBytes(path, new UnicodeEncoding(false, false).GetBytes(settings.ToJson()));

            GlobalSettings read = GlobalSettings.Load(path);

            Assert.Equal("Fancy\"Sans", read.UiFont);
            Assert.Equal(new[] { "settings.json" }, Files());
        }
    }
}
