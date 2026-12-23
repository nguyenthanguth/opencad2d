using System;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The window and settings that would go astray: a trusted folder written with a variable stays as it was written, one
    /// folder spelled two ways is one row of the Security page, and a settings file that does not read is said.
    /// </summary>
    public sealed class SettingsAstrayWindowTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public SettingsAstrayWindowTests() => Environment.SetEnvironmentVariable("FS2_ROOT", _folder.FullPath);

        public void Dispose() => _folder.Dispose();

        private string SettingsFile => Path.Combine(_folder.FullPath, "settings.json");

        private MainViewModel Model(GlobalSettings settings)
        {
            var model = new MainViewModel { SettingsPath = SettingsFile };
            model.ApplySettings(settings);
            return model;
        }

        [Fact]
        public void AChangeToSecureLoad_LeavesTheTrustedFoldersAsTheyWereWritten()
        {
            new GlobalSettings { TrustedPaths = @"%FS2_ROOT%\a;D:/own" }.Save(SettingsFile);
            MainViewModel model = Model(GlobalSettings.Load(SettingsFile));
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));

            model.Session.LoadSecurity.SecureLoad = 2;

            Assert.Equal(@"%FS2_ROOT%\a;D:/own", model.Settings.TrustedPaths);
            Assert.Equal(@"%FS2_ROOT%\a;D:/own", GlobalSettings.Load(SettingsFile).TrustedPaths);
        }

        [Fact]
        public void AFolderWithAVariableRemovedByAnotherApp_StaysRemoved()
        {
            new GlobalSettings { TrustedPaths = @"%FS2_ROOT%\a;D:\own" }.Save(SettingsFile);
            MainViewModel model = Model(GlobalSettings.Load(SettingsFile));
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            GlobalSettings other = GlobalSettings.Load(SettingsFile);
            other.TrustedPaths = @"D:\own";
            other.SaveChanged(SettingsFile);

            model.Session.LoadSecurity.SecureLoad = 2;

            Assert.Equal(@"D:\own", GlobalSettings.Load(SettingsFile).TrustedPaths);
        }

        [Fact]
        public void AFolderAddedByTrustedPaths_KeepsTheOthersAsWritten()
        {
            MainViewModel model = Model(new GlobalSettings { TrustedPaths = @"%FS2_ROOT%\a" });
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));

            model.Session.LoadSecurity.TrustedPaths = model.Session.LoadSecurity.TrustedPaths + @";D:\more";

            Assert.Equal(@"%FS2_ROOT%\a;D:\more", model.Settings.TrustedPaths);
        }

        [Fact]
        public void TheSecurityPage_ShowsOneRowForOneFolder_AndFindsAVariableFolderThere()
        {
            Directory.CreateDirectory(Path.Combine(_folder.FullPath, "a"));
            MainViewModel model = Model(
                new GlobalSettings { TrustedPaths = @"%FS2_ROOT%\a;D:/fs2/share;D:\fs2\share\" }
            );
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Security");

            var rows = dialog.TrustedFolders.Where(r => !r.IsProgramFolder).ToList();

            Assert.Equal(new[] { @"%FS2_ROOT%\a", "D:/fs2/share" }, rows.Select(r => r.Entry));
            Assert.Equal(string.Empty, rows[0].MissingMark);

            dialog.BrowseTrustedFolder = () => Path.Combine(_folder.FullPath, "a");
            dialog.ConfirmWritableTrustedFolder = _ => true;
            dialog.AddTrustedFolderCommand.Execute(null);

            Assert.Equal(2, dialog.TrustedFolders.Count(r => !r.IsProgramFolder));
            Assert.Same(rows[0], dialog.SelectedTrustedFolder);
        }

        [Fact]
        public void AFileGoodAgainAfterTheStart_KeepsItsTrustWhenTheWindowSaves()
        {
            new GlobalSettings { TrustedPaths = @"D:\one;D:\two", SecureLoad = 2 }.Save(SettingsFile);
            byte[] whole = File.ReadAllBytes(SettingsFile);
            File.WriteAllText(SettingsFile, "{ \"security\": {", new UTF8Encoding(false));
            MainViewModel model = Model(GlobalSettings.Load(SettingsFile));
            File.WriteAllBytes(SettingsFile, whole);

            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            model.Session.LoadSecurity.TrustedPaths = @"D:\more";

            GlobalSettings saved = GlobalSettings.Load(SettingsFile);
            Assert.Equal(@"D:\more;D:\one;D:\two", saved.TrustedPaths);
            Assert.Equal(2, saved.SecureLoad);
        }

        [Fact]
        public void ASettingsFileThatDoesNotRead_IsSaidOnceWithItsCopy()
        {
            File.WriteAllText(SettingsFile, "{ \"security\": {", new UTF8Encoding(false));

            MainViewModel model = Model(GlobalSettings.Load(SettingsFile));
            model.ApplySettings(model.Settings);

            string said = Assert.Single(model.History, line => line.Contains("does not read"));
            Assert.Contains(SettingsFile + ".bad", said);
        }
    }
}
