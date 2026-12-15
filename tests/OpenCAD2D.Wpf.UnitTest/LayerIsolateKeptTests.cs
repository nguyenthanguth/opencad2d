using System;
using System.IO;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The LAYISO setting kept in the user settings (GlobalSettings) between drawings and sessions, as AutoCAD 2021 keeps it in
    /// the profile (its ISO_Vpfreeze value: 0 Off with Viewports=Off, 1 Off with Viewports=Vpfreeze, 2 Lock and fade). A profile
    /// that never set it shows Viewports=Vpfreeze (probe lay10), so that is the default.
    /// </summary>
    public sealed class LayerIsolateKeptTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private string SettingsFile => Path.Combine(_folder.FullPath, "settings.json");

        private static CadDocument DrawingWithLine(string title)
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            return CadDocument.From(db, title);
        }

        [Fact]
        public void GlobalSettings_LayerIsolate_DefaultsToOne_RoundTrips_Clones_AndValidatesRange()
        {
            var defaults = new GlobalSettings();
            Assert.Equal(1, defaults.LayerIsolate);

            defaults.LayerIsolate = 2;
            Assert.Equal(2, defaults.Clone().LayerIsolate);
            defaults.Save(SettingsFile);
            Assert.Equal(2, GlobalSettings.Load(SettingsFile).LayerIsolate);

            Assert.Throws<ArgumentOutOfRangeException>(() => defaults.LayerIsolate = -1);
            Assert.Throws<ArgumentOutOfRangeException>(() => defaults.LayerIsolate = 3);
        }

        [Fact]
        public void ADrawingOpenedWithNothingKept_ShowsVpfreeze_AndWritesNothingUntilChanged()
        {
            var model = new MainViewModel { SettingsPath = SettingsFile };
            model.OpenDocument(DrawingWithLine("first.dxf"));

            model.Execute("LAYISO");
            Assert.Contains("Current setting: Hide layers, Viewports=Vpfreeze", model.Session.History);
            model.Escape();

            Assert.False(File.Exists(SettingsFile));
        }

        [Fact]
        public void LockAndFadeSetInOneDrawing_ReachesOtherOpenDrawings_NewDrawings_AndAnotherSession()
        {
            var model = new MainViewModel { SettingsPath = SettingsFile };
            CadDocument first = DrawingWithLine("first.dxf");
            CadDocument second = DrawingWithLine("second.dxf");
            model.OpenDocument(first);
            model.OpenDocument(second);

            Assert.True(model.ShowDocument(first));
            model.Execute("LAYISO");
            model.Execute("Settings");
            model.Execute("Lock");
            model.Execute("40");
            model.Escape();

            Assert.Equal(2, model.Settings.LayerIsolate);
            Assert.Equal(2, GlobalSettings.Load(SettingsFile).LayerIsolate);

            Assert.True(model.ShowDocument(second));
            model.Execute("LAYISO");
            Assert.Contains(model.Session.History, s =>
                s.StartsWith("Current setting: Lock layers, Fade=", StringComparison.Ordinal)
            );
            model.Escape();

            model.OpenDocument(DrawingWithLine("third.dxf"));
            model.Execute("LAYISO");
            Assert.Contains(model.Session.History, s =>
                s.StartsWith("Current setting: Lock layers, Fade=", StringComparison.Ordinal)
            );
            model.Escape();

            var restarted = new MainViewModel { SettingsPath = SettingsFile };
            restarted.ApplySettings(GlobalSettings.Load(SettingsFile));
            restarted.OpenDocument(DrawingWithLine("fresh.dxf"));
            restarted.Execute("LAYISO");
            Assert.Contains(restarted.Session.History, s =>
                s.StartsWith("Current setting: Lock layers, Fade=", StringComparison.Ordinal)
            );
            restarted.Escape();
        }

        [Fact]
        public void OffWithViewportsOff_IsKept_AndShownOnAnotherSession()
        {
            var model = new MainViewModel { SettingsPath = SettingsFile };
            model.OpenDocument(DrawingWithLine("first.dxf"));

            model.Execute("LAYISO");
            model.Execute("Settings");
            model.Execute("Off");
            model.Execute("Off");
            model.Escape();

            Assert.Equal(0, GlobalSettings.Load(SettingsFile).LayerIsolate);

            var restarted = new MainViewModel { SettingsPath = SettingsFile };
            restarted.ApplySettings(GlobalSettings.Load(SettingsFile));
            restarted.OpenDocument(DrawingWithLine("fresh.dxf"));
            restarted.Execute("LAYISO");
            Assert.Contains("Current setting: Hide layers, Viewports=Off", restarted.Session.History);
            restarted.Escape();
        }
    }
}
