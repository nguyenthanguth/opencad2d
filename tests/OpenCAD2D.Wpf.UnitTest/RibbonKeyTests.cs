using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A key the user gives RIBBON (none at first: AutoCAD's Ctrl+3 is the Tool Palettes) shows or hides the whole ribbon (its
    /// tabs and panels) as Ctrl+1 does Properties; RIBBON and RIBBONCLOSE typed show and hide it, as AutoCAD's do; a settings file
    /// saved before AutoCAD's Ctrl+3 takes it once, in place of the RIBBON the old default gave it.
    /// </summary>
    public class RibbonKeyTests
    {
        private const string RibbonKey = "Ctrl+Shift+R";

        private static MainViewModel GivenTheRibbonKey(MainViewModel model)
        {
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Shortcuts");
            dialog.Shortcuts.Single(r => r.Command == "RIBBON").Keys = RibbonKey;
            Assert.True(dialog.Ok());
            return model;
        }

        [Fact]
        public void AKeyGivenRibbon_HidesTheRibbonWhenShown_AndShowsItWhenHidden_LeavingTheOtherPanelsAlone()
        {
            MainViewModel model = GivenTheRibbonKey(new MainViewModel { IsFileListShown = true });
            Assert.True(model.IsRibbonShown);

            Assert.True(model.RunKey(RibbonKey));
            Assert.False(model.IsRibbonShown);
            Assert.True(model.IsPropertiesPanelShown);
            Assert.True(model.IsFileListShown);

            Assert.True(model.RunKey(RibbonKey));
            Assert.True(model.IsRibbonShown);

            Assert.True(model.RunKey(RibbonKey));
            Assert.False(model.IsRibbonShown);
        }

        [Fact]
        public void AKeyGivenRibbon_WorksWithADrawingOpen_AndWithACommandRunning()
        {
            using (var folder = new TestFolder())
            {
                var model = new MainViewModel();
                Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out _, out _))));
                GivenTheRibbonKey(model);
                model.Execute("LINE");
                Assert.True(model.IsCommandRunning);

                Assert.True(model.RunKey(RibbonKey));

                Assert.False(model.IsRibbonShown);
                Assert.True(model.IsCommandRunning);
            }
        }

        [Fact]
        public void TheCommandsTyped_RibbonShowsIt_AndRibbonCloseHidesIt()
        {
            var model = new MainViewModel();

            model.Execute("RIBBONCLOSE");
            Assert.False(model.IsRibbonShown);
            model.Execute("RIBBONCLOSE");
            Assert.False(model.IsRibbonShown);

            model.Execute("RIBBON");
            Assert.True(model.IsRibbonShown);
            model.Execute("RIBBON");
            Assert.True(model.IsRibbonShown);
        }

        [Fact]
        public void TheCommandsTyped_WorkWithADrawingOpen()
        {
            var model = new MainViewModel();
            model.NewDrawing();

            model.Execute("RIBBONCLOSE");
            Assert.False(model.IsRibbonShown);
            Assert.False(model.IsCommandRunning);

            model.Execute("RIBBON");
            Assert.True(model.IsRibbonShown);
        }

        [Fact]
        public void TheDefaultKeys_GiveCtrlThreeTheToolPalettes_AndRibbonNoKey()
        {
            Assert.Equal("TOOLPALETTES", CadShortcuts.Default.Keys["Ctrl+3"]);
            Assert.Equal(
                1,
                CadShortcuts.Default.Keys.Count(p =>
                    string.Equals(p.Key, "Ctrl+3", System.StringComparison.OrdinalIgnoreCase)
                )
            );
            Assert.DoesNotContain(CadShortcuts.Default.Keys, p => p.Value == "RIBBON");
        }

        [Fact]
        public void AFileSavedBeforeCtrlThree_GetsAutoCadsCtrlThree_AndAFileWithTheListAndNoCtrlThreeToo()
        {
            using (var folder = new TestFolder())
            {
                GlobalSettings old = GlobalSettings.Load(
                    folder.WriteText(
                        "old.json",
                        "{ \"shortcuts\": { \"keys\": { \"Ctrl+1\": \"PROPERTIES\", \"Ctrl+2\": \"DRAWINGS\" } } }"
                    )
                );
                Assert.Equal("TOOLPALETTES", old.Keys["Ctrl+3"]);
                Assert.Equal("ADCENTER", old.Keys["Ctrl+2"]);

                GlobalSettings listed = GlobalSettings.Load(
                    folder.WriteText(
                        "listed.json",
                        "{ \"shortcuts\": { \"keys\": { \"Ctrl+1\": \"PROPERTIES\" }, \"knownDefaultKeys\": [\"Ctrl+1\", \"Ctrl+2\"] } }"
                    )
                );
                Assert.Equal("TOOLPALETTES", listed.Keys["Ctrl+3"]);
                Assert.False(listed.Keys.ContainsKey("Ctrl+2"));
            }
        }

        [Fact]
        public void ACtrlThreeTheUserClearedOrGaveAway_IsNotPutBack()
        {
            using (var folder = new TestFolder())
            {
                GlobalSettings cleared = GlobalSettings.Load(
                    folder.WriteText(
                        "cleared.json",
                        "{ \"shortcuts\": { \"keys\": { \"Ctrl+1\": \"PROPERTIES\" }, \"knownDefaultKeys\": [\"Ctrl+1\", \"Ctrl+2\", \"Ctrl+3\"] } }"
                    )
                );
                Assert.False(cleared.Keys.ContainsKey("Ctrl+3"));

                GlobalSettings given = GlobalSettings.Load(
                    folder.WriteText("given.json", "{ \"shortcuts\": { \"keys\": { \"Ctrl+3\": \"MOVE\" } } }")
                );
                Assert.Equal("MOVE", given.Keys["Ctrl+3"]);
                Assert.DoesNotContain(given.Keys, p => p.Value == "TOOLPALETTES");

                GlobalSettings moved = GlobalSettings.Load(
                    folder.WriteText(
                        "moved.json",
                        "{ \"shortcuts\": { \"keys\": { \"Ctrl+Shift+T\": \"TOOLPALETTES\" } } }"
                    )
                );
                Assert.False(moved.Keys.ContainsKey("Ctrl+3"));
                Assert.Equal("TOOLPALETTES", moved.Keys["Ctrl+Shift+T"]);
            }
        }

        [Fact]
        public void TheSettingsFileWritesCtrlThreeAmongTheDefaultKeysItHasSeen()
        {
            string json = new GlobalSettings().ToJson();

            Assert.Contains(
                "\"Ctrl+3\"",
                json.Substring(json.IndexOf("knownDefaultKeys", System.StringComparison.Ordinal))
            );
        }
    }
}
