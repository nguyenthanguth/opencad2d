using System;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>Polar tracking switched off by F10 or the status bar stays off at the next start, with no command run.</summary>
    public sealed class PolarToggleKeptTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private string SettingsFile => Path.Combine(_folder.FullPath, "settings.json");

        private MainViewModel Start()
        {
            var model = new MainViewModel { SettingsPath = SettingsFile };

            if (File.Exists(SettingsFile))
            {
                model.ApplySettings(GlobalSettings.Load(SettingsFile));
            }

            model.OpenDocument(CadDocument.From(CadTemplate.CreateMetric(), "polar.dxf"));
            return model;
        }

        private static StatusToggleViewModel Toggle(MainViewModel model, string name) =>
            model.Toggles.First(t => t.Name == name);

        [Theory]
        [InlineData("POLAR", false)]
        [InlineData("OTRACK", false)]
        public void ASwitchOfTheStatusBar_IsKeptForTheNextStart(string name, bool on)
        {
            Toggle(Start(), name).IsOn = on;

            Assert.Equal(on, Toggle(Start(), name).IsOn);
        }

        [Fact]
        public void PolarUntickedInDraftingSettings_IsKeptForTheNextStart()
        {
            DraftingSettingsViewModel dialog = Start().CreateDraftingSettings();
            dialog.IsPolarOn = false;
            Assert.True(dialog.Apply());

            Assert.False(Toggle(Start(), "POLAR").IsOn);
        }

        [Fact]
        public void OrthoTurnedOn_TurnsPolarOff_ForTheNextStartToo()
        {
            Toggle(Start(), "ORTHO").IsOn = true;

            Assert.False(Toggle(Start(), "POLAR").IsOn);
        }
    }
}
