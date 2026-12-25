using System;
using System.IO;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// OSMODE of a new profile is 4133, as AutoCAD's: Endpoint, Center, Intersection and Extension; a user who has settings
    /// keeps the snaps they were saved with.
    /// </summary>
    public sealed class NewProfileSnapsTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private static string Osmode(MainViewModel model)
        {
            model.OpenDocument(CadDocument.From(TestFiles.Room(out _, out _), "room.dxf"));
            model.Execute("SETVAR");
            model.Execute("OSMODE");
            string asked = model.Prompt;
            model.Escape();
            return asked;
        }

        [Fact]
        public void ANewProfile_StartsWithOsmode4133()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };

            Assert.Equal("Enter new value for OSMODE <4133>:", Osmode(model));
        }

        [Fact]
        public void TheSettingsOfAUser_KeepTheirSnaps()
        {
            string path = Path.Combine(_folder.FullPath, "settings.json");
            var old = new GlobalSettings { Snaps = CadSnapModes.All & ~CadSnapModes.Nearest };
            old.Save(path);
            var model = new MainViewModel { SettingsPath = path };
            model.ApplySettings(GlobalSettings.Load(path));

            Assert.Equal(CadSnapModes.All & ~CadSnapModes.Nearest, model.Settings.Snaps);
            Assert.NotEqual("Enter new value for OSMODE <4133>:", Osmode(model));
        }
    }
}
