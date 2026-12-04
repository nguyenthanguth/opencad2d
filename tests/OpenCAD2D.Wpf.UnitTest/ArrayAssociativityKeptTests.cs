using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// ARRAYASSOCIATIVITY kept in the user settings (GlobalSettings), shared across open drawings and across sessions,
    /// matching AutoCAD 2021's Profiles storage (probe p1/p2: "ARRAYASSOCIATIVITY"="0" in Profiles, fresh drawing reads 0).
    /// </summary>
    public sealed class ArrayAssociativityKeptTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private string SettingsFile => Path.Combine(_folder.FullPath, "settings.json");

        private static CadDocument DrawingWithLine(string title, out string handle)
        {
            var db = new DxfDatabase("AC1027");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            db.ModelSpace.AppendEntity(line);
            handle = line.Handle;
            return CadDocument.From(db, title);
        }

        [Fact]
        public void SettingArrayAssociativityToZeroInOneDrawing_UpdatesOtherOpenDrawings_NewDrawings_AndReloadedSettings()
        {
            var model = new MainViewModel { SettingsPath = SettingsFile };
            CadDocument first = DrawingWithLine("first.dxf", out _);
            CadDocument second = DrawingWithLine("second.dxf", out _);
            model.OpenDocument(first);
            model.OpenDocument(second);

            // Switch back to first drawing and set ARRAYASSOCIATIVITY to 0.
            Assert.True(model.ShowDocument(first));
            model.Execute("ARRAYASSOCIATIVITY");
            model.Execute("0");

            // Another already-open drawing sees 0 and creates separate objects, not an associative array.
            Assert.True(model.ShowDocument(second));
            Assert.Equal("0", model.Session.Registry.FindVariable("ARRAYASSOCIATIVITY").GetValue(model.Session));
            model.Execute("ARRAYRECT");
            model.Execute("ALL");
            model.Execute("");
            model.Execute("X");
            Assert.Contains("Type = Rectangular  Associative = No", model.Session.History);
            Assert.Empty(second.Database.ModelSpace.OfType<DxfBlockReference>());
            Assert.Equal(12, second.Database.ModelSpace.OfType<DxfLine>().Count());

            // Running another command in second drawing does not revert the kept setting.
            model.Execute("LINE");
            model.Escape();

            // A newly opened drawing in the same app sees 0.
            CadDocument third = DrawingWithLine("third.dxf", out _);
            model.OpenDocument(third);
            Assert.Equal("0", model.Session.Registry.FindVariable("ARRAYASSOCIATIVITY").GetValue(model.Session));

            // A new app instance loading the saved settings file sees 0.
            Assert.True(File.Exists(SettingsFile));
            Assert.Equal(0, model.Settings.ArrayAssociativity);
            GlobalSettings reloaded = GlobalSettings.Load(SettingsFile);
            Assert.Equal(0, reloaded.ArrayAssociativity);
            var restarted = new MainViewModel { SettingsPath = SettingsFile };
            restarted.ApplySettings(reloaded);
            CadDocument fresh = DrawingWithLine("fresh.dxf", out _);
            restarted.OpenDocument(fresh);
            Assert.Equal(
                "0",
                restarted.Session.Registry.FindVariable("ARRAYASSOCIATIVITY").GetValue(restarted.Session)
            );
        }

        [Fact]
        public void AssociativeOptionInsideArrayRect_PersistsToSettingsAndOtherOpenDrawings()
        {
            var model = new MainViewModel { SettingsPath = SettingsFile };
            CadDocument first = DrawingWithLine("first.dxf", out _);
            CadDocument second = DrawingWithLine("second.dxf", out _);
            model.OpenDocument(first);
            model.OpenDocument(second);

            Assert.True(model.ShowDocument(first));
            model.Execute("ARRAYRECT");
            model.Execute("ALL");
            model.Execute("");
            model.Execute("AS");
            model.Execute("N");
            model.Escape();

            Assert.Equal(0, model.Settings.ArrayAssociativity);
            Assert.Equal(0, GlobalSettings.Load(SettingsFile).ArrayAssociativity);
            Assert.True(model.ShowDocument(second));
            Assert.Equal("0", model.Session.Registry.FindVariable("ARRAYASSOCIATIVITY").GetValue(model.Session));
        }

        [Fact]
        public void GlobalSettings_ArrayAssociativity_DefaultsToOne_RoundTrips_Clones_AndValidatesRange()
        {
            var defaults = new GlobalSettings();
            Assert.Equal(1, defaults.ArrayAssociativity);

            defaults.ArrayAssociativity = 0;
            Assert.Equal(0, defaults.Clone().ArrayAssociativity);
            defaults.Save(SettingsFile);
            Assert.Equal(0, GlobalSettings.Load(SettingsFile).ArrayAssociativity);

            Assert.Throws<ArgumentOutOfRangeException>(() => defaults.ArrayAssociativity = -1);
            Assert.Throws<ArgumentOutOfRangeException>(() => defaults.ArrayAssociativity = 2);
        }

        [Fact]
        public void DefaultArrayAssociativity_StartsAtOne_AndWritesNothingUntilChanged()
        {
            var model = new MainViewModel { SettingsPath = SettingsFile };
            CadDocument doc = DrawingWithLine("default.dxf", out _);
            model.OpenDocument(doc);

            Assert.Equal("1", model.Session.Registry.FindVariable("ARRAYASSOCIATIVITY").GetValue(model.Session));
            model.Execute("LINE");
            model.Escape();

            Assert.False(File.Exists(SettingsFile));
        }
    }
}
