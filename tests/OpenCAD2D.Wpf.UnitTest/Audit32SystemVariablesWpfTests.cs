using System;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Audit32 parity tests against AutoCAD 2021 for WPF-registered system variables.
    /// </summary>
    public sealed class Audit32SystemVariablesWpfTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel IsolatedRoom()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            model.OpenDocument(CadDocument.From(TestFiles.Room(out _, out _), "room.dxf"));
            return model;
        }

        [Fact]
        public void H1_Polarang_IsAnAngleVariableInRadians_WrapsFullTurnAndAllowsZero()
        {
            MainViewModel model = IsolatedRoom();
            CadSystemVariable polarang = model.Session.Registry.FindVariable("POLARANG");
            Assert.NotNull(polarang);

            // Default 90 deg reads in radians via AutoLISP getvar.
            Assert.Equal(Math.PI / 2.0, (double)polarang.ValueForLisp(model.Session), 12);

            // Invalid text gets the angle refusal, not the distance refusal.
            model.Execute("SETVAR");
            model.Execute("POLARANG");
            model.Execute("abc");
            Assert.Equal("Requires valid numeric angle or two points.", model.History.Last());
            model.Execute("0");
            Assert.False(model.IsCommandRunning);
            Assert.Equal(0.0, (double)polarang.ValueForLisp(model.Session), 12);

            // Negative and >360 wrap into [0, 2*pi).
            model.Execute("SETVAR");
            model.Execute("POLARANG");
            model.Execute("-1");
            Assert.Equal(359.0 * Math.PI / 180.0, (double)polarang.ValueForLisp(model.Session), 12);

            model.Execute("SETVAR");
            model.Execute("POLARANG");
            model.Execute("360");
            Assert.Equal(0.0, (double)polarang.ValueForLisp(model.Session), 12);

            model.Execute("SETVAR");
            model.Execute("POLARANG");
            model.Execute("361");
            Assert.Equal(1.0 * Math.PI / 180.0, (double)polarang.ValueForLisp(model.Session), 12);
        }

        [Fact]
        public void M1_WpfIntegerBounds_AcceptAperture1AndPickbox0()
        {
            MainViewModel model = IsolatedRoom();

            model.Execute("SETVAR");
            model.Execute("APERTURE");
            model.Execute("1");
            Assert.False(model.IsCommandRunning);
            Assert.Equal(1, model.Settings.AperturePixels);

            model.Execute("SETVAR");
            model.Execute("PICKBOX");
            model.Execute("0");
            Assert.False(model.IsCommandRunning);
            Assert.Equal(0, model.Settings.PickboxPixels);
        }

        [Fact]
        public void M8_WpfRegistryVariables_ReportAppStorageAndPersistAcrossSessions()
        {
            string settingsFile = Path.Combine(_folder.FullPath, "m8-settings.json");
            var first = new MainViewModel { SettingsPath = settingsFile };
            first.OpenDocument(CadDocument.From(TestFiles.Room(out _, out _), "room.dxf"));

            foreach (string name in new[] { "AUTOSNAP", "QPMODE", "QPLOCATION", "LWDEFAULT", "LWUNITS" })
            {
                CadSystemVariable v = first.Session.Registry.FindVariable(name);
                Assert.NotNull(v);
                Assert.Equal(CadVariableStorage.App, v.Storage);
            }

            first.Execute("SETVAR");
            first.Execute("LWDEFAULT");
            first.Execute("50");
            first.Execute("SETVAR");
            first.Execute("LWUNITS");
            first.Execute("0");
            first.Execute("SETVAR");
            first.Execute("PICKADD");
            first.Execute("0");
            first.Execute("SETVAR");
            first.Execute("FILEDIA");
            first.Execute("0");
            first.Execute("SETVAR");
            first.Execute("AUTOSNAP");
            first.Execute("7");
            first.Execute("SETVAR");
            first.Execute("TRIMEXTENDMODE");
            first.Execute("0");
            first.Execute("SETVAR");
            first.Execute("PDFOSNAP");
            first.Execute("0");
            first.Execute("SETVAR");
            first.Execute("QPMODE");
            first.Execute("1");
            first.Execute("SETVAR");
            first.Execute("QPLOCATION");
            first.Execute("1");

            first.Settings.Save(settingsFile);

            var second = new MainViewModel { SettingsPath = settingsFile };
            second.ApplySettings(GlobalSettings.Load(settingsFile));
            second.OpenDocument(CadDocument.From(TestFiles.Room(out _, out _), "room2.dxf"));

            Assert.Equal(50, second.Settings.DefaultLineweight);
            Assert.Equal(50, second.Session.Registry.FindVariable("LWDEFAULT").ValueForLisp(second.Session));
            Assert.True(second.Settings.LineweightsInInches);
            Assert.Equal(0, second.Session.Registry.FindVariable("LWUNITS").ValueForLisp(second.Session));
            Assert.Equal(0, second.Session.Registry.FindVariable("PICKADD").ValueForLisp(second.Session));
            Assert.Equal(0, second.Session.Registry.FindVariable("FILEDIA").ValueForLisp(second.Session));
            Assert.Equal(7, second.Session.Registry.FindVariable("AUTOSNAP").ValueForLisp(second.Session));
            Assert.Equal(0, second.Session.Registry.FindVariable("TRIMEXTENDMODE").ValueForLisp(second.Session));
            Assert.Equal(0, second.Session.Registry.FindVariable("PDFOSNAP").ValueForLisp(second.Session));
            Assert.Equal(1, second.Session.Registry.FindVariable("QPMODE").ValueForLisp(second.Session));
            Assert.Equal(1, second.Session.Registry.FindVariable("QPLOCATION").ValueForLisp(second.Session));
        }

        [Fact]
        public void M9_WpfPlanarPointVariables_Refuse3DPoints()
        {
            MainViewModel model = IsolatedRoom();

            foreach (string name in new[] { "SNAPBASE", "SNAPUNIT", "GRIDUNIT" })
            {
                model.Execute("SETVAR");
                model.Execute(name);
                model.Execute("1,2,3");
                Assert.True(model.IsCommandRunning);
                Assert.Equal("Invalid 2D point.", model.History.Last());
                model.Execute("5,5");
                Assert.False(model.IsCommandRunning);
            }
        }

        [Fact]
        public void Round2_Lwdefault_RegeneratesOtherOpenDrawings()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "lw-regen.json") };
            CadDocument first = CadDocument.From(TestFiles.Room(out _, out _), "room1.dxf");
            CadDocument second = CadDocument.From(TestFiles.Room(out _, out _), "room2.dxf");
            model.OpenDocument(first);
            model.OpenDocument(second);

            // Warm the first drawing's display list and watch for a Regen notification.
            var before = first.GetDisplay(first.ModelSpace);
            bool regened = false;
            first.Changed += (_, e) =>
            {
                if (e.Kind == CadChangeKind.Regen)
                {
                    regened = true;
                }
            };

            // Change LWDEFAULT on the second (active) drawing.
            model.Execute("SETVAR");
            model.Execute("LWDEFAULT");
            model.Execute("50");
            Assert.False(model.IsCommandRunning);

            Assert.Equal(0.50, first.DefaultLineWeight, 6);
            Assert.True(regened);
            Assert.NotSame(before, first.GetDisplay(first.ModelSpace));
        }
    }
}
