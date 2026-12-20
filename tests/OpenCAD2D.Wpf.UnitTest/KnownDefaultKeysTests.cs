using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A settings file keeps its own table of keys, so a key added to the defaults later is merged in once: when it is not
    /// among the default keys the file has already seen, its key is free and nothing is bound to its command yet.
    /// </summary>
    public class KnownDefaultKeysTests
    {
        private const string OldFile =
            "{ \"shortcuts\": { \"aliases\": { \"M\": \"MOVE\" }, \"keys\": { \"Ctrl+1\": \"PROPERTIES\", \"F3\": \"OSNAP\" } } }";

        private static GlobalSettings Load(TestFolder folder, string json) =>
            GlobalSettings.Load(folder.WriteText("settings.json", json));

        [Fact]
        public void AFileSavedBeforeCtrlTwo_GetsIt_AndKeepsTheKeysItClearedOnPurpose()
        {
            using (var folder = new TestFolder())
            {
                GlobalSettings settings = Load(folder, OldFile);

                Assert.Equal("ADCENTER", settings.Keys["Ctrl+2"]);
                Assert.Equal("PROPERTIES", settings.Keys["Ctrl+1"]);
                Assert.Equal("OSNAP", settings.Keys["F3"]);
                Assert.False(settings.Keys.ContainsKey("Ctrl+S"));
                Assert.False(settings.Keys.ContainsKey("F7"));
                Assert.Equal("MOVE", settings.Aliases["M"]);
            }
        }

        [Fact]
        public void ACtrlTwoClearedAfterTheMerge_StaysCleared_WhenTheFileIsSavedAndRead()
        {
            using (var folder = new TestFolder())
            {
                GlobalSettings settings = Load(folder, OldFile);
                settings.SetShortcuts(settings.Aliases, settings.Keys.Where(p => p.Key != "Ctrl+2"));
                string path = System.IO.Path.Combine(folder.FullPath, "saved.json");
                settings.Save(path);

                GlobalSettings read = GlobalSettings.Load(path);

                Assert.False(read.Keys.ContainsKey("Ctrl+2"));
                Assert.Equal("PROPERTIES", read.Keys["Ctrl+1"]);
            }
        }

        [Fact]
        public void ACtrlTwoKeptAndSaved_IsNotMergedTwice_AndAFileWithTheListIsTakenAsItIs()
        {
            using (var folder = new TestFolder())
            {
                string path = System.IO.Path.Combine(folder.FullPath, "saved.json");
                Load(folder, OldFile).Save(path);
                GlobalSettings read = GlobalSettings.Load(path);
                Assert.Equal("ADCENTER", read.Keys["Ctrl+2"]);

                string withList =
                    "{ \"shortcuts\": { \"keys\": { \"Ctrl+1\": \"PROPERTIES\" }, \"knownDefaultKeys\": [\"Ctrl+1\", \"Ctrl+2\"] } }";
                GlobalSettings cleared = Load(folder, withList);

                Assert.False(cleared.Keys.ContainsKey("Ctrl+2"));
            }
        }

        [Fact]
        public void ACtrlTwoTheUserGaveToAnotherCommand_IsNotTakenFromIt()
        {
            using (var folder = new TestFolder())
            {
                GlobalSettings settings = Load(
                    folder,
                    "{ \"shortcuts\": { \"keys\": { \"Ctrl+2\": \"MOVE\", \"Ctrl+1\": \"PROPERTIES\" } } }"
                );

                Assert.Equal("MOVE", settings.Keys["Ctrl+2"]);
                Assert.DoesNotContain(settings.Keys, p => p.Value == "ADCENTER");
            }
        }

        [Fact]
        public void AdcenterGivenAnotherKeyByTheUser_IsNotGivenCtrlTwoAsWell()
        {
            using (var folder = new TestFolder())
            {
                GlobalSettings settings = Load(
                    folder,
                    "{ \"shortcuts\": { \"keys\": { \"Ctrl+Shift+D\": \"ADCENTER\", \"Ctrl+1\": \"PROPERTIES\" } } }"
                );

                Assert.False(settings.Keys.ContainsKey("Ctrl+2"));
                Assert.Equal("ADCENTER", settings.Keys["Ctrl+Shift+D"]);
            }
        }

        [Fact]
        public void AFileThatKeptTheOldCtrlTwoAndThree_TakesAutoCadsOnce_AndAnyOtherCommandThereStays()
        {
            using (var folder = new TestFolder())
            {
                string old =
                    "{ \"shortcuts\": { \"keys\": { \"Ctrl+1\": \"PROPERTIES\", \"Ctrl+2\": \"DRAWINGS\", \"Ctrl+3\": \"RIBBON\" }, "
                    + "\"knownDefaultKeys\": [\"Ctrl+1\", \"Ctrl+2\", \"Ctrl+3\"] } }";
                GlobalSettings settings = Load(folder, old);

                Assert.Equal("ADCENTER", settings.Keys["Ctrl+2"]);
                Assert.Equal("TOOLPALETTES", settings.Keys["Ctrl+3"]);
                Assert.DoesNotContain(settings.Keys, p => p.Value == "DRAWINGS" || p.Value == "RIBBON");

                string path = System.IO.Path.Combine(folder.FullPath, "saved.json");
                settings.Save(path);
                GlobalSettings again = GlobalSettings.Load(path);
                Assert.Equal("ADCENTER", again.Keys["Ctrl+2"]);

                GlobalSettings own = Load(
                    folder,
                    "{ \"shortcuts\": { \"keys\": { \"Ctrl+2\": \"DRAWINGS\", \"Ctrl+3\": \"MOVE\" }, \"knownDefaultKeys\": [\"Ctrl+2\", \"Ctrl+3\"] } }"
                );
                Assert.Equal("ADCENTER", own.Keys["Ctrl+2"]);
                Assert.Equal("MOVE", own.Keys["Ctrl+3"]);

                GlobalSettings current = Load(
                    folder,
                    "{ \"shortcuts\": { \"keys\": { \"Ctrl+2\": \"DRAWINGS\" }, \"knownDefaultKeys\": [\"Ctrl+2\", \"Ctrl+4\"] } }"
                );
                Assert.Equal("DRAWINGS", current.Keys["Ctrl+2"]);
            }
        }

        [Fact]
        public void AFileThatGaveAdcenterAnotherKey_KeepsItsDrawingsOnCtrlTwo_AndLeavesItsKeysAlone()
        {
            using (var folder = new TestFolder())
            {
                GlobalSettings settings = Load(
                    folder,
                    "{ \"shortcuts\": { \"keys\": { \"Ctrl+1\": \"PROPERTIES\", \"Ctrl+2\": \"DRAWINGS\", \"Ctrl+3\": \"RIBBON\", \"Ctrl+Alt+2\": \"ADCENTER\" }, "
                        + "\"knownDefaultKeys\": [\"Ctrl+1\", \"Ctrl+2\", \"Ctrl+3\"] } }"
                );

                Assert.Equal("DRAWINGS", settings.Keys["Ctrl+2"]);
                Assert.Equal("ADCENTER", settings.Keys["Ctrl+Alt+2"]);
                Assert.Equal("TOOLPALETTES", settings.Keys["Ctrl+3"]);
                Assert.DoesNotContain(settings.Keys, p => p.Value == "RIBBON");

                GlobalSettings lower = Load(
                    folder,
                    "{ \"shortcuts\": { \"keys\": { \"Ctrl+2\": \"drawings\", \"Ctrl+Alt+3\": \"toolpalettes\" }, "
                        + "\"knownDefaultKeys\": [\"Ctrl+2\", \"Ctrl+3\"] } }"
                );

                Assert.Equal("ADCENTER", lower.Keys["Ctrl+2"]);
                Assert.Equal("TOOLPALETTES", lower.Keys["Ctrl+Alt+3"]);
                Assert.False(lower.Keys.ContainsKey("Ctrl+3"));
            }
        }

        [Fact]
        public void TheCtrlKeysOfTheTogglesAreAddedToAFileThatHasTheFunctionKeys_AndAUsersOwnIsNotTaken()
        {
            using (var folder = new TestFolder())
            {
                GlobalSettings settings = Load(
                    folder,
                    "{ \"shortcuts\": { \"keys\": { \"F8\": \"ORTHO\", \"F7\": \"GRID\", \"Ctrl+G\": \"MOVE\" }, \"knownDefaultKeys\": [\"F8\", \"F7\"] } }"
                );

                Assert.Equal("ORTHO", settings.Keys["F8"]);
                Assert.Equal("ORTHO", settings.Keys["Ctrl+L"]);
                Assert.Equal("MOVE", settings.Keys["Ctrl+G"]);
                Assert.Equal("SHEETSET", settings.Keys["Ctrl+4"]);
                Assert.Equal("QUICKCALC", settings.Keys["Ctrl+8"]);
                Assert.Equal("QUIT", settings.Keys["Ctrl+Q"]);
                Assert.Equal("HYPERLINK", settings.Keys["Ctrl+K"]);

                string path = System.IO.Path.Combine(folder.FullPath, "saved.json");
                settings.Save(path);
                Assert.Equal(settings.Keys.Count, GlobalSettings.Load(path).Keys.Count);
            }
        }

        [Fact]
        public void TheSettingsFileWritesTheDefaultKeysItHasSeen()
        {
            string json = new GlobalSettings().ToJson();

            Assert.Contains("\"knownDefaultKeys\": [", json);
            Assert.Contains(
                "\"Ctrl+2\"",
                json.Substring(json.IndexOf("knownDefaultKeys", System.StringComparison.Ordinal))
            );
        }
    }
}
