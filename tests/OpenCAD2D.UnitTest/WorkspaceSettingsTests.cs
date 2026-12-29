using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>What the settings file keeps of the workspaces and of the window as it was left.</summary>
    public sealed class WorkspaceSettingsTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "ws-" + Guid.NewGuid().ToString("N"));

        public WorkspaceSettingsTests() => Directory.CreateDirectory(_folder);

        private string File_ => Path.Combine(_folder, "settings.json");

        public void Dispose() => Directory.Delete(_folder, true);

        private GlobalSettings Read(string json)
        {
            File.WriteAllText(File_, json);
            return GlobalSettings.Load(File_);
        }

        private static string Names(GlobalSettings settings) =>
            string.Join("|", settings.Workspaces.Select(w => w.Name));

        [Fact]
        public void TheDrawingsListIsClosed_ForANewProfileAndOnceForAFileOfBefore_ASavedWorkspaceKeepsWhatItSays()
        {
            Assert.False(new GlobalSettings().DrawingsShown);

            // "drawings" was written true by every run that never touched the list: it counts only in a saved workspace.
            GlobalSettings old = Read(
                "{ \"window\": { \"drawings\": true }, \"workspaces\": { \"list\": [ { \"name\": \"Mine\", "
                    + "\"arrangement\": { \"window\": { \"drawings\": true } } } ] } }"
            );
            Assert.False(old.DrawingsShown);
            Assert.True(old.FindWorkspace("Mine").Arrangement.DrawingsShown);
            Assert.Null(old.FindWorkspace("Drafting & Annotation").Arrangement);

            old.DrawingsShown = true;
            old.Save(File_);
            string written = File.ReadAllText(File_);
            Assert.DoesNotContain("\"drawings\"", written);
            GlobalSettings read = GlobalSettings.Load(File_);
            Assert.True(read.DrawingsShown);
            Assert.True(read.FindWorkspace("Mine").Arrangement.DrawingsShown);
        }

        [Fact]
        public void AFileOfBeforeWorkspaces_ReadsAsDraftingAndAnnotationAlone()
        {
            GlobalSettings settings = Read("{ \"panels\": { \"propertiesWidth\": 400 } }");

            Assert.Equal("Drafting & Annotation", Names(settings));
            Assert.Equal("Drafting & Annotation", settings.WorkspaceCurrent);
            Assert.True(settings.RibbonShown);
            Assert.Empty(settings.OpenPalettes);
        }

        [Fact]
        public void AnArrangementIsKeptAndReadBack()
        {
            var settings = new GlobalSettings { PropertiesWidth = 400, PropertiesOnLeft = true };
            settings.RibbonShown = false;
            settings.OpenPalettes = new[] { "DesignCenter", "ToolPalettes" };
            settings.KeepPaletteState("ToolPalettes", new CadPaletteState("Left", "Left", 1, 0.5, true));
            settings.ToolPalettesWindow = new CadWindowPlacement(10, 20, 300, 400, false, 1.0);
            settings.StatusBarItems = new[] { "Lock" };
            settings.PutWorkspace("Two screens", settings.ArrangementOnly());
            settings.WorkspaceCurrent = "Two screens";
            settings.WorkspaceAutoSave = true;
            settings.MenuBar = 1;
            settings.Save(File_);

            GlobalSettings read = GlobalSettings.Load(File_);
            GlobalSettings kept = read.FindWorkspace("TWO SCREENS").Arrangement;

            Assert.Equal("Drafting & Annotation|Two screens", Names(read));
            Assert.Equal("Two screens", read.WorkspaceCurrent);
            Assert.True(read.WorkspaceAutoSave);
            Assert.Equal(1, read.MenuBar);
            Assert.False(kept.RibbonShown);
            Assert.Equal(400, kept.PropertiesWidth);
            Assert.Equal(new[] { "ToolPalettes", "DesignCenter" }, kept.OpenPalettes);
            Assert.Equal("Left", kept.PaletteState("ToolPalettes").Dock);
            Assert.Equal(20, kept.ToolPalettesWindow.Top);
            Assert.Equal(new[] { "Lock" }, kept.StatusBarItems);
            Assert.Equal(settings.ArrangementJson(), kept.ArrangementJson());
            Assert.Equal(new[] { "ToolPalettes", "DesignCenter" }, read.OpenPalettes);
        }

        [Fact]
        public void ABrokenEntryIsLeftOut_TheOthersStay()
        {
            GlobalSettings settings = Read(
                "{ \"workspaces\": { \"list\": [ 7, { \"inMenu\": true }, { \"name\": \"a/b\", \"arrangement\": {} },"
                    + " { \"name\": \"No arrangement\" }, { \"name\": \"Bad\", \"arrangement\": 3 },"
                    + " { \"name\": \"Good\", \"inMenu\": false, \"arrangement\": { \"window\": { \"ribbon\": false } } },"
                    + " { \"name\": \"good\", \"arrangement\": {} } ] } }"
            );

            Assert.Equal("Drafting & Annotation|Good", Names(settings));
            Assert.False(settings.FindWorkspace("Good").InMenu);
            Assert.False(settings.FindWorkspace("Good").Arrangement.RibbonShown);
        }

        [Fact]
        public void ASwitchOfOneAppLeavesTheOtherAppsValues()
        {
            new GlobalSettings().Save(File_);
            GlobalSettings first = GlobalSettings.Load(File_);
            GlobalSettings second = GlobalSettings.Load(File_);

            second.PickboxPixels = 9;
            second.FileListWidth = 500;
            second.SaveChanged(File_);

            var arrangement = new GlobalSettings { PropertiesWidth = 420 };
            first.CopyArrangementFrom(arrangement);
            first.PutWorkspace("Mine", arrangement);
            first.SaveChanged(File_);

            GlobalSettings read = GlobalSettings.Load(File_);
            Assert.Equal(9, read.PickboxPixels);
            Assert.Equal(500, read.FileListWidth);
            Assert.Equal(420, read.PropertiesWidth);
            Assert.Equal("Drafting & Annotation|Mine", Names(read));
        }

        [Theory]
        [InlineData("menuBar")]
        [InlineData("label")]
        [InlineData("autoSave")]
        [InlineData("mine")]
        [InlineData("ribbon")]
        public void OneSmallChangeLeavesTheWorkspacesAndTheWindowTheOtherAppSaved(string changed)
        {
            new GlobalSettings().Save(File_);
            GlobalSettings here = GlobalSettings.Load(File_);
            GlobalSettings there = GlobalSettings.Load(File_);
            there.PutWorkspace("Two screens", new GlobalSettings());
            there.WorkspaceCurrent = "Two screens";
            there.OpenPalettes = new[] { "ToolPalettes" };
            there.DrawingsShown = false;
            there.SaveChanged(File_);

            switch (changed)
            {
                case "menuBar":
                    here.MenuBar = 1;
                    break;
                case "label":
                    here.WorkspaceLabel = true;
                    break;
                case "autoSave":
                    here.WorkspaceAutoSave = true;
                    break;
                case "mine":
                    here.WorkspaceMine = string.Empty;
                    break;
                default:
                    here.RibbonShown = false;
                    break;
            }

            here.SaveChanged(File_);
            GlobalSettings read = GlobalSettings.Load(File_);

            Assert.Equal("Drafting & Annotation|Two screens", Names(read));
            Assert.Equal("Two screens", read.WorkspaceCurrent);
            Assert.Equal(new[] { "ToolPalettes" }, read.OpenPalettes);
            Assert.False(read.DrawingsShown);
            Assert.Equal(changed == "menuBar" ? 1 : 0, read.MenuBar);
            Assert.Equal(changed == "label", read.WorkspaceLabel);
            Assert.Equal(changed != "ribbon", read.RibbonShown);
        }

        // ---- Two apps over one file: the workspaces are merged by name

        // Two running copies that both read a file of One and Mine.
        private void TwoApps(out GlobalSettings here, out GlobalSettings there)
        {
            var settings = new GlobalSettings();
            settings.PutWorkspace("One", new GlobalSettings());
            settings.PutWorkspace("Mine", new GlobalSettings());
            settings.WorkspaceCurrent = "Mine";
            settings.Save(File_);
            here = GlobalSettings.Load(File_);
            there = GlobalSettings.Load(File_);
        }

        private static GlobalSettings Wide(double width) => new GlobalSettings { PropertiesWidth = width };

        private double WidthOf(string name) =>
            GlobalSettings.Load(File_).FindWorkspace(name).Arrangement.PropertiesWidth;

        private string Saved() => Names(GlobalSettings.Load(File_));

        [Fact]
        public void AChangeToOneWorkspaceKeepsTheOneTheOtherAppSaved()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there);
            there.PutWorkspace("Two screens", Wide(500));
            there.SaveChanged(File_);

            here.PutWorkspace("Mine", Wide(410));
            here.SaveChanged(File_);

            Assert.Equal("Drafting & Annotation|One|Mine|Two screens", Saved());
            Assert.Equal(410, WidthOf("Mine"));
            Assert.Equal(500, WidthOf("Two screens"));

            // Saved again, and again after another change: what the file has of the other app is still not undone.
            here.MenuBar = 1;
            here.SaveChanged(File_);
            here.PutWorkspace("Mine", Wide(420));
            here.SaveChanged(File_);

            Assert.Equal("Drafting & Annotation|One|Mine|Two screens", Saved());
            Assert.Equal(420, WidthOf("Mine"));
        }

        [Fact]
        public void AnEntryTheOtherAppChangedAndThisOneDidNotStaysAsItIsThroughLaterSaves()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there);
            there.PutWorkspace("One", Wide(500));
            there.SaveChanged(File_);

            here.PutWorkspace("Mine", Wide(410));
            here.SaveChanged(File_);
            here.PutWorkspace("Mine", Wide(420));
            here.SaveChanged(File_);

            Assert.Equal(500, WidthOf("One"));
            Assert.Equal(420, WidthOf("Mine"));
        }

        [Fact]
        public void BothSavingUnderDifferentNamesKeepsBoth()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there);
            there.PutWorkspace("Two screens", Wide(500));
            there.SaveChanged(File_);

            here.PutWorkspace("Another", Wide(410));
            here.SaveChanged(File_);

            Assert.Equal("Drafting & Annotation|One|Mine|Another|Two screens", Saved());
        }

        [Fact]
        public void ADeletionHereRemovesThatOneAlone()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there);
            there.PutWorkspace("Two screens", Wide(500));
            there.SaveChanged(File_);

            here.RemoveWorkspace("Mine");
            here.SaveChanged(File_);

            Assert.Equal("Drafting & Annotation|One|Two screens", Saved());
        }

        [Fact]
        public void AnOrderChangedHereIsKept_TheOtherAppsEntriesLast()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there);
            there.PutWorkspace("Two screens", Wide(500));
            there.SaveChanged(File_);

            here.SetWorkspaces(here.Workspaces.Reverse().ToList());
            here.SaveChanged(File_);

            Assert.Equal("Mine|One|Drafting & Annotation|Two screens", Saved());
        }

        [Fact]
        public void BothChangingTheSameEntry_TheLastToSaveWinsForThatEntryAlone()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there);
            there.PutWorkspace("Mine", Wide(500));
            there.PutWorkspace("One", Wide(510));
            there.SaveChanged(File_);

            here.PutWorkspace("Mine", Wide(410));
            here.SaveChanged(File_);

            Assert.Equal(410, WidthOf("Mine"));
            Assert.Equal(510, WidthOf("One"));
        }

        [Theory]
        [InlineData(true, "Drafting & Annotation|One|Extra")]
        [InlineData(false, "Drafting & Annotation|One|Mine|Extra")]
        public void OneDeletesWhatTheOtherChanged_TheLastToSaveWins(bool deleterLast, string names)
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there);
            here.RemoveWorkspace("Mine");
            there.PutWorkspace("Mine", Wide(500));
            (deleterLast ? there : here).PutWorkspace("Extra", new GlobalSettings());

            (deleterLast ? there : here).SaveChanged(File_);
            (deleterLast ? here : there).SaveChanged(File_);

            Assert.Equal(names, Saved());
        }

        [Fact]
        public void BothAddingOneNameInOtherLettersLeavesOneEntry()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there);
            there.PutWorkspace("lead", Wide(500));
            there.PutWorkspace("Extra", new GlobalSettings());
            there.SaveChanged(File_);

            here.PutWorkspace("Lead", Wide(410));
            here.SaveChanged(File_);

            Assert.Equal("Drafting & Annotation|One|Mine|Lead|Extra", Saved());
            Assert.Equal(410, WidthOf("Lead"));
        }

        [Fact]
        public void ARenameHereKeepsItsPlaceAndTheOtherAppsEntries()
        {
            TwoApps(out GlobalSettings here, out GlobalSettings there);
            there.PutWorkspace("Two screens", Wide(500));
            there.SaveChanged(File_);

            here.RenameWorkspace("One", "Uno");
            here.SaveChanged(File_);

            Assert.Equal("Drafting & Annotation|Uno|Mine|Two screens", Saved());
        }

        [Fact]
        public void TheSettingsOfTheOptionsDialogKeepAWorkspaceSavedWhileItWasOpen()
        {
            var live = new GlobalSettings();
            live.PutWorkspace("Mine", new GlobalSettings());
            GlobalSettings edited = live.Clone();
            string opened = edited.ToJson();
            live.PutWorkspace("Meanwhile", new GlobalSettings());
            edited.PutWorkspace("Mine", Wide(410));

            Assert.Equal("Drafting & Annotation|Mine|Meanwhile", Names(edited.WithChangesAppliedTo(opened, live)));
        }

        [Fact]
        public void TransmittalSetupsAndContentTypesAreMergedByNameToo()
        {
            new GlobalSettings().Save(File_);
            GlobalSettings here = GlobalSettings.Load(File_);
            GlobalSettings there = GlobalSettings.Load(File_);
            there.TransmittalSetups.Put(new CadTransmittalSetup { Name = "For the site" });
            there.ContentTypes = there.ContentTypes.Select((t, i) => new GlobalContentType(t.Name, i != 0)).ToList();
            there.SaveChanged(File_);

            here.TransmittalSetups.Put(new CadTransmittalSetup { Name = "For the client" });
            here.ContentTypes = here.ContentTypes.Select((t, i) => new GlobalContentType(t.Name, i != 1)).ToList();
            here.SaveChanged(File_);
            GlobalSettings read = GlobalSettings.Load(File_);

            Assert.NotNull(read.TransmittalSetups.Find("For the site"));
            Assert.NotNull(read.TransmittalSetups.Find("For the client"));
            Assert.Equal(2, read.ContentTypes.Count(t => !t.IsSearched));
        }

        [Fact]
        public void NamesThatPointNowhereArePutRight()
        {
            GlobalSettings settings = Read(
                "{ \"workspaces\": { \"current\": \"Gone\", \"mine\": \"Gone too\", \"list\": ["
                    + " { \"name\": \" Lead \", \"arrangement\": {} } ] } }"
            );

            Assert.Equal("Drafting & Annotation|Lead", Names(settings));
            Assert.Equal(string.Empty, settings.WorkspaceCurrent);
            Assert.Equal("Drafting & Annotation", settings.WorkspaceMine);

            settings = Read(
                "{ \"workspaces\": { \"current\": \" LEAD\", \"mine\": \"lead \", \"list\": ["
                    + " { \"name\": \"Lead\", \"arrangement\": {} } ] } }"
            );

            Assert.Equal("Lead", settings.WorkspaceCurrent);
            Assert.Equal("Lead", settings.WorkspaceMine);
        }

        // Every value of the window, set away from its default, goes through the copy, the file and the reader. The values
        // are walked in the JSON and the placements by their type: a new one that is forgotten in a hand-written list fails.
        [Fact]
        public void EveryValueOfTheArrangementIsCopiedWrittenAndRead()
        {
            var full = new GlobalSettings
            {
                FileListWidth = 333,
                PropertiesWidth = 444,
                SidePanelWidth = 355,
                PaletteColumnWidth = 366,
                FileListOnRight = true,
                LayerManagerDock = "Left",
                LayerManagerWidth = 455,
                LayerManagerOpen = true,
                StatusBarItems = new[] { "Lock" },
                CommandLinePlace = new CadCommandLinePlace("Float", 7, 8, 500),
            };
            full.RibbonShown = false;
            full.PropertiesShown = false;
            full.DrawingsShown = true;
            full.CommandLineShown = false;
            full.OpenPalettes = GlobalSettings.PaletteNames.ToList();
            int order = 1;

            foreach (string name in GlobalSettings.PaletteNames)
            {
                full.KeepPaletteState(name, new CadPaletteState("Left", "Left", order++, 0.5, false));
            }

            var notArranged = new[] { "MainWindow", "SystemVariablesWindow", "QuickCalcWindow" };
            int left = 10;

            foreach (
                PropertyInfo property in typeof(GlobalSettings)
                    .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .Where(p => p.PropertyType == typeof(CadWindowPlacement) && !notArranged.Contains(p.Name))
                    .OrderBy(p => p.Name, StringComparer.Ordinal)
            )
            {
                property.SetValue(full, new CadWindowPlacement(left++, 20, 300, 400, false, 1.0));
            }

            Dictionary<string, string> set = Arranged(full);
            Dictionary<string, string> installed = Arranged(new GlobalSettings());

            Assert.Empty(
                set.Where(v => installed.TryGetValue(v.Key, out string was) && was == v.Value).Select(v => v.Key)
            );
            Assert.Equal(set, Arranged(full.ArrangementOnly()));

            var holder = new GlobalSettings();
            holder.PutWorkspace("All", full.ArrangementOnly());
            holder.Save(File_);

            Assert.Equal(set, Arranged(GlobalSettings.Load(File_).FindWorkspace("All").Arrangement));
        }

        // The values of the window in the settings file, without the options that stand in the same groups. The file is
        // indented by two: a group at two spaces, its values at four, the lines of a list or an object below them.
        private static Dictionary<string, string> Arranged(GlobalSettings settings)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            string group = null;
            string name = null;

            foreach (string line in settings.ToJson().Split('\n'))
            {
                int indent = line.Length - line.TrimStart().Length;
                string text = line.Trim().TrimEnd(',');
                string key = text.StartsWith("\"", StringComparison.Ordinal) ? text.Split('"')[1] : null;

                if (indent == 2 && key != null)
                {
                    group = IsOfTheWindow(key) && text.EndsWith("{", StringComparison.Ordinal) ? key : null;
                    name = null;
                }
                else if (group != null && indent == 4 && key != null)
                {
                    name = IsOption(key) ? null : group + "." + key;

                    if (name != null)
                    {
                        values.Add(name, text.Substring(key.Length + 3).Trim());
                    }
                }
                else if (name != null && indent >= 4)
                {
                    values[name] += text;
                }
            }

            return values;
        }

        private static bool IsOfTheWindow(string key) =>
            (
                key == "panels"
                || key == "window"
                || key == "commandLine"
                || key.StartsWith("palette", StringComparison.Ordinal)
                || key.EndsWith("Window", StringComparison.Ordinal)
                || key.EndsWith("Bounds", StringComparison.Ordinal)
            )
            && key != "mainWindow"
            && key != "systemVariablesWindow"
            && key != "quickCalcWindow";

        private static bool IsOption(string key) =>
            key == "drawingsShowOpenOnly"
            || key == "promptLines"
            || key == "transparency"
            || key.StartsWith("quickProperties", StringComparison.Ordinal)
            || key.StartsWith("selectionCycling", StringComparison.Ordinal);

        [Fact]
        public void ACopyAndTheDefaultsTakenBackKeepTheWorkspaces()
        {
            var settings = new GlobalSettings();
            settings.PutWorkspace("Mine", new GlobalSettings());

            GlobalSettings copy = settings.Clone();
            copy.RemoveWorkspace("Mine");
            var defaults = new GlobalSettings();
            defaults.CopyRecordsFrom(settings);

            Assert.Equal("Drafting & Annotation|Mine", Names(settings));
            Assert.Equal("Drafting & Annotation|Mine", Names(defaults));
        }
    }
}
