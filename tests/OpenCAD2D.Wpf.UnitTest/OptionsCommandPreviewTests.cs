using System;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The Command preview box of Options, Selection tab, is COMMANDPREVIEW: ticked for 1, and unticked it is 0.</summary>
    public sealed class OptionsCommandPreviewTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void TheCommandPreviewBox_IsCOMMANDPREVIEW()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            model.ApplySettings(new GlobalSettings());
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Selection");
            GlobalSettingRow box = dialog
                .Tabs.Single(t => t.Name == "Selection")
                .Rows.Single(r => r.Label == "Command preview");
            Assert.True(box.IsOn);
            Assert.Equal("1", model.Session.Registry.FindVariable("COMMANDPREVIEW").GetValue(model.Session));

            box.IsOn = false;
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.Equal("0", model.Session.Registry.FindVariable("COMMANDPREVIEW").GetValue(model.Session));
            Assert.False(model.Session.PreviewsResults);
            Assert.False(
                model
                    .CreateGlobalSettings("Selection")
                    .Tabs.Single(t => t.Name == "Selection")
                    .Rows.Single(r => r.Label == "Command preview")
                    .IsOn
            );
        }
    }
}
