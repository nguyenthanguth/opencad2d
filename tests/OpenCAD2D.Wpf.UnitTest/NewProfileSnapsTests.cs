using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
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

        /// <summary>
        /// A line of text, as Remote and the MCP server send one, is a point typed and takes no running snap; a point of
        /// <c>(command)</c> takes them, as AutoCAD 2021 does.
        /// </summary>
        [Fact]
        public void APointAHairFromAnEnd_IsKeptAsTyped_AndIsSnappedFromLisp()
        {
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            model.OpenDocument(CadDocument.From(database, "line.dxf"));

            Assert.True(model.Session.FeedLine("LINE 0.01,0.01 50,20"));
            model.Session.FeedLine(string.Empty);
            Assert.False(model.Session.IsRunning);

            DxfLine typed = model.Document.ModelSpace.Block.OfType<DxfLine>().Last();
            Assert.Equal(0.01, typed.StartPoint.X, 9);
            Assert.Equal(0.01, typed.StartPoint.Y, 9);

            model.Execute("(command \"_LINE\" '(100.01 0.01) '(50 20) \"\")");

            DxfLine scripted = model.Document.ModelSpace.Block.OfType<DxfLine>().Last();
            Assert.Equal(100.0, scripted.StartPoint.X, 9);
            Assert.Equal(0.0, scripted.StartPoint.Y, 9);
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
