using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Ctrl+1 shows Properties when it is hidden and hides it when it is shown, as AutoCAD's does, and a key the user gives the
    /// Drawings list (none at first, Ctrl+2 being AutoCAD's DesignCenter) does the same for it; the commands typed keep their meaning.
    /// </summary>
    public class PanelKeyTests
    {
        private const string DrawingsKey = "Ctrl+Shift+D";

        private static MainViewModel GivenTheDrawingsKey(MainViewModel model)
        {
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Shortcuts");
            dialog.Shortcuts.Single(r => r.Command == "DRAWINGS").Keys = DrawingsKey;
            Assert.True(dialog.Ok());
            return model;
        }

        private static MainViewModel Open(TestFolder folder)
        {
            var model = new MainViewModel { IsFileListShown = true };
            Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            return model;
        }

        [Fact]
        public void CtrlOne_HidesPropertiesWhenShown_AndShowsItWhenHidden()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);
                int requested = 0;
                model.PropertiesRequested += (s, e) => requested++;
                Assert.True(model.IsPropertiesPanelShown);

                Assert.True(model.RunKey("Ctrl+1"));
                Assert.False(model.IsPropertiesPanelShown);
                Assert.Equal(0, requested);

                Assert.True(model.RunKey("Ctrl+1"));
                Assert.True(model.IsPropertiesPanelShown);
                Assert.Equal(1, requested);

                Assert.True(model.RunKey("Ctrl+1"));
                Assert.False(model.IsPropertiesPanelShown);
            }
        }

        [Fact]
        public void AKeyGivenDrawings_HidesTheListWhenShown_AndShowsItWhenHidden()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = GivenTheDrawingsKey(Open(folder));
                Assert.True(model.IsFileListShown);

                Assert.True(model.RunKey(DrawingsKey));
                Assert.False(model.IsFileListShown);
                Assert.True(model.IsPropertiesPanelShown);

                Assert.True(model.RunKey(DrawingsKey));
                Assert.True(model.IsFileListShown);

                Assert.True(model.RunKey(DrawingsKey));
                Assert.False(model.IsFileListShown);
            }
        }

        [Fact]
        public void WithNoDrawingOpen_TheDrawingsKeyTogglesDrawings_WhileCtrlOneLeavesPropertiesAsItWas()
        {
            MainViewModel model = GivenTheDrawingsKey(new MainViewModel { IsFileListShown = true });
            int requested = 0;
            model.PropertiesRequested += (s, e) => requested++;
            Assert.True(model.IsPropertiesPanelShown);
            Assert.True(model.IsFileListShown);

            Assert.True(model.RunKey("Ctrl+1"));
            Assert.True(model.IsPropertiesPanelShown);
            Assert.Equal(0, requested);
            Assert.True(model.IsFileListShown);

            Assert.True(model.RunKey(DrawingsKey));
            Assert.False(model.IsFileListShown);
            Assert.True(model.IsPropertiesPanelShown);

            Assert.True(model.RunKey(DrawingsKey));
            Assert.True(model.IsFileListShown);
        }

        [Fact]
        public void TheCommandsTyped_KeepTheirMeaning_PropertiesOpensAndPropertiesCloseCloses()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder);

                model.Execute("PROPERTIES");
                Assert.True(model.IsPropertiesPanelShown);

                model.Execute("PROPERTIESCLOSE");
                Assert.False(model.IsPropertiesPanelShown);
                model.Execute("PROPERTIESCLOSE");
                Assert.False(model.IsPropertiesPanelShown);

                model.Execute("PROPERTIES");
                Assert.True(model.IsPropertiesPanelShown);
                model.Execute("PROPERTIES");
                Assert.True(model.IsPropertiesPanelShown);
            }
        }

        [Fact]
        public void TheDefaultKeys_GiveCtrlOneProperties_AndCtrlTwoDesignCenter_AndDrawingsKeepsItsRowWithNoKey()
        {
            Assert.Equal("PROPERTIES", CadShortcuts.Default.Keys["Ctrl+1"]);
            Assert.Equal("ADCENTER", CadShortcuts.Default.Keys["Ctrl+2"]);
            Assert.DoesNotContain(CadShortcuts.Default.Keys, p => p.Value == "DRAWINGS");

            var model = new MainViewModel();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Shortcuts");
            ShortcutRowViewModel drawings = dialog.Shortcuts.Single(r => r.Command == "DRAWINGS");

            Assert.Equal(string.Empty, drawings.Keys);
            Assert.Equal("Show or hide the Drawings list", drawings.Description);
            Assert.Equal("Ctrl+2", dialog.Shortcuts.Single(r => r.Command == "ADCENTER").Keys);
            Assert.DoesNotContain(dialog.Shortcuts, r => r.HasConflict);
        }

        [Fact]
        public void AKeyGivenToDrawingsInTheShortcuts_TogglesTheList_AndCtrlTwoStaysDesignCenters()
        {
            var model = new MainViewModel { IsFileListShown = true };
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Shortcuts");
            dialog.Shortcuts.Single(r => r.Command == "DRAWINGS").Keys = "Ctrl+Shift+D";
            Assert.False(dialog.HasErrors);
            dialog.OkCommand.Execute(null);

            Assert.True(model.IsFileListShown);
            Assert.True(model.RunKey("Ctrl+Shift+D"));
            Assert.False(model.IsFileListShown);
            Assert.False(model.RunKey("Ctrl+2"));
            Assert.False(model.IsFileListShown);
            Assert.Equal("ADCENTER", model.Settings.Keys["Ctrl+2"]);
        }
    }
}
