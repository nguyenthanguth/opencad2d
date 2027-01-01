using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Options as AutoCAD 2021's tabbed dialog (package 1 of 4): the ten tabs, the old category names as aliases, every
    /// setting of the window before it still reachable and saved, the Files tab's tree with its Browse, Add, Remove, Move Up
    /// and Move Down, the Profiles tab's Export, Import and Reset, and the Security Options and Command Aliases and Keys
    /// dialogs that give back what Cancel leaves. Each test keeps its settings in a folder of its own.
    /// </summary>
    public sealed class OptionsTabsTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private string SettingsFile => Path.Combine(_folder.FullPath, "settings.json");

        private string Dir(string name) => Directory.CreateDirectory(Path.Combine(_folder.FullPath, name)).FullName;

        private MainViewModel Model(GlobalSettings settings = null)
        {
            var model = new MainViewModel { SettingsPath = SettingsFile };
            model.ApplySettings(settings ?? new GlobalSettings());
            return model;
        }

        private static OptionsFileNode Top(GlobalSettingsViewModel dialog, string label) =>
            dialog.FileNodes.Single(n => n.Label == label);

        private static IEnumerable<GlobalSettingRow> RowsOfTabs(GlobalSettingsViewModel dialog) =>
            dialog.Tabs.SelectMany(t => t.Rows);

        [Fact]
        public void TheTabsAreAutoCADsNineInItsOrder_ThenOpenCAD2D_AndFilesIsShownFirst()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings();

            Assert.Equal(
                new[]
                {
                    "Files",
                    "Display",
                    "Open and Save",
                    "Plot and Publish",
                    "System",
                    "User Preferences",
                    "Drafting",
                    "Selection",
                    "Profiles",
                    "OpenCAD2D",
                },
                dialog.Tabs.Select(t => t.Name).ToArray()
            );
            Assert.Equal("Files", dialog.SelectedTab.Name);
            Assert.Equal("<<Unnamed Profile>>", dialog.ProfileName);
            Assert.Equal("None", dialog.CurrentDrawingName);
            Assert.Single(dialog.Tabs, t => t.IsSelected);
        }

        [Fact]
        public void TheHeaderNamesTheDrawingOpen()
        {
            MainViewModel model = Model();
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));

            Assert.Equal("room.dxf", model.CreateGlobalSettings().CurrentDrawingName);
        }

        [Theory]
        [InlineData("Appearance", "Display", OptionsSubDialog.None)]
        [InlineData("Canvas and cursor", "Drafting", OptionsSubDialog.None)]
        [InlineData("Units and rounding", "OpenCAD2D", OptionsSubDialog.None)]
        [InlineData("Text and fonts", "OpenCAD2D", OptionsSubDialog.None)]
        [InlineData("Folder preference", "Files", OptionsSubDialog.None)]
        [InlineData("Security", "System", OptionsSubDialog.SecurityOptions)]
        [InlineData("Shortcuts", "User Preferences", OptionsSubDialog.CommandAliases)]
        [InlineData("Save and export", "Open and Save", OptionsSubDialog.None)]
        [InlineData("security", "System", OptionsSubDialog.SecurityOptions)]
        [InlineData("Display", "Display", OptionsSubDialog.None)]
        [InlineData("Plot and Publish", "Plot and Publish", OptionsSubDialog.None)]
        [InlineData("OpenCAD2D", "OpenCAD2D", OptionsSubDialog.None)]
        public void AnOldCategoryNameOpensTheTabThatHoldsWhatItHeld_AndSecurityAndShortcutsAskForTheirDialog(
            string name,
            string tab,
            OptionsSubDialog dialogAsked
        )
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings(name);

            Assert.Equal(tab, dialog.SelectedTab.Name);
            Assert.Equal(dialogAsked, dialog.PendingSubDialog);
            Assert.Equal(dialogAsked, dialog.TakePendingSubDialog());
            Assert.Equal(OptionsSubDialog.None, dialog.PendingSubDialog);
        }

        [Fact]
        public void AnUnknownName_LeavesTheFirstTab_AndSelectTabSaysSo()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Nothing like it");

            Assert.Equal("Files", dialog.SelectedTab.Name);
            Assert.False(dialog.SelectTab("Nothing like it"));
            Assert.False(dialog.SelectTab(null));
            Assert.True(dialog.SelectTab("selection"));
            Assert.Equal("Selection", dialog.SelectedTab.Name);
        }

        [Fact]
        public void SecurityOptions_OpensFromTheSystemTabsButton_AsARequestForItsDialog()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("System");
            var asked = new List<OptionsSubDialog>();
            dialog.SubDialogRequested += (s, d) => asked.Add(d);

            Assert.True(dialog.SecurityOptionsCommand.CanExecute(null));
            dialog.SecurityOptionsCommand.Execute(null);
            dialog.CommandAliasesCommand.Execute(null);

            Assert.Equal(new[] { OptionsSubDialog.SecurityOptions, OptionsSubDialog.CommandAliases }, asked);
        }

        // The sixty-two rows the window had, by category and label, and where each went: a tab, the Files tree, or DSETTINGS
        // (the snaps, the polar angle and the dynamic input, which Drafting Settings holds over the same store) or nowhere
        // (a line that only said what is always so).
        private static readonly string[][] TheRows =
        {
            new[] { "Appearance", "Mode" },
            new[] { "Appearance", "Visible lines on dark" },
            new[] { "Appearance", "Selected objects" },
            new[] { "Appearance", "Table indicator" },
            new[] { "Appearance", "Crosshair size" },
            new[] { "Appearance", "Pickbox" },
            new[] { "Appearance", "Grip size" },
            new[] { "Appearance", "Grid" },
            new[] { "Appearance", "Draw text too small to read (as AutoCAD; off hides it when zoomed out)" },
            new[] { "Canvas and cursor", "Wheel zoom factor" },
            new[] { "Canvas and cursor", "Reverse the wheel" },
            new[] { "Canvas and cursor", "Window, left to right" },
            new[] { "Canvas and cursor", "Select first, then command" },
            new[] { "Canvas and cursor", "Selection preview: when a command is active" },
            new[] { "Canvas and cursor", "Selection preview: when no command is active" },
            new[] { "Canvas and cursor", "Aperture" },
            new[] { "Canvas and cursor", "F3 toggles snaps" },
            new[] { "Canvas and cursor", "Command history kept" },
            new[] { "Units and rounding", "Coordinate decimals" },
            new[] { "Units and rounding", "Thousands separator" },
            new[] { "Units and rounding", "Decimal separator" },
            new[] { "Units and rounding", "Decimals" },
            new[] { "Text and fonts", "UI font" },
            new[] { "Save and export", "Autosave every" },
            new[] { "Save and export", "Autosave format" },
            new[] { "Save and export", "Allow other programs to connect" },
        };

        // The rows the Files tree holds, and so the tabs do not.
        private static readonly string[][] TheFilesRows =
        {
            new[] { "Text and fonts", "Replacement font (FONTALT)" },
            new[] { "Text and fonts", "Font mapping file (FONTMAP)" },
            new[] { "Save and export", "Template folder (TEMPLATEPATH)" },
            new[] { "Save and export", "Default template for QNEW" },
            new[] { "Save and export", "Plot style tables folder" },
            new[] { "Save and export", "Save folder" },
        };

        [Fact]
        public void EveryRowTheWindowHad_IsOnATab_OrInTheFilesTree_OrInDraftingSettings()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings();
            HashSet<GlobalSettingRow> onTabs = new HashSet<GlobalSettingRow>(RowsOfTabs(dialog));

            foreach (string[] one in TheRows)
            {
                GlobalSettingRow row = dialog.Row(one[0], one[1]);
                Assert.NotNull(row);
                Assert.Contains(row, onTabs);
            }

            foreach (string[] one in TheFilesRows)
            {
                Assert.NotNull(dialog.Row(one[0], one[1]));
                Assert.DoesNotContain(dialog.Row(one[0], one[1]), onTabs);
            }

            // Every row of every category the window had is somewhere: on a tab, in the Files tree, in Drafting Settings, or a line
            // that only said what is always so.
            var filesRows = new HashSet<GlobalSettingRow>(TheFilesRows.Select(one => dialog.Row(one[0], one[1])));
            var elsewhere = new HashSet<string>
            {
                "Snap to",
                "Polar angle",
                "Dynamic input at the cursor (DYN, F12)",
                "Zoom about the cursor",
                // The rows the Selection and User Preferences tabs and their dialogs took over: Grip Colors writes the grip variables, not
                // the settings Grip; Window selection method is the same store as Select by dragging; Lineweight Settings opens LWEIGHT;
                // Hidden Message Settings holds the answers of the two hidden messages; Implied windowing is one box for both windows.
                "Grip",
                "Show lineweights",
                "Select by dragging",
                "Crossing, right to left",
                "Esc in the MTEXT editor with changes",
                "Show the missing fonts dialog on opening a drawing",
                "Middle double-click",
                "Canvas background",
                "Paper",
                "Block Editor background",
                "Command line",
                "Unit",
                "Format",
                "Where it is left empty",
                "Where it is empty",
                "Where it is not found either",
                // The two Example lines of Units and rounding (one for the length, one for the angle) are one line on the OpenCAD2D tab.
                "Example",
            };
            int seen = 0;

            foreach (GlobalSettingCategory category in dialog.Categories)
            {
                dialog.SelectedCategory = category;

                foreach (GlobalSettingRow row in dialog.Sections.SelectMany(s => s.Rows))
                {
                    seen++;
                    Assert.True(
                        onTabs.Contains(row) || filesRows.Contains(row) || elsewhere.Contains(row.Label),
                        category.Name + " > " + row.Label + " is nowhere"
                    );
                }
            }

            Assert.Equal(57, seen);
        }

        [Fact]
        public void EveryRowOnATab_KeepsAValueTyped_ThroughApplyAndAFreshDialog()
        {
            var typed = new Dictionary<string, string>
            {
                ["Mode"] = "Dark",
                ["Visible lines on dark"] = "#DDDDDD",
                ["Selected objects"] = "#00FF00",
                ["Grip"] = "#FF0000",
                ["Table indicator"] = "#445566",
                ["Crosshair size"] = "12",
                ["Pickbox"] = "7",
                ["Grip size"] = "9",
                ["Wheel zoom factor"] = "2",
                ["Aperture"] = "12",
                ["Command history kept"] = "500",
                ["Coordinate decimals"] = "3",
                ["Thousands separator"] = "None",
                ["Decimal separator"] = "Comma",
                ["Decimals"] = "2",
                ["UI font"] = "Arial",
                ["Esc in the MTEXT editor with changes"] = "Yes, save the changes",
                ["Autosave every"] = "7",
                ["Autosave format"] = "DWG",
            };
            MainViewModel model = Model();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings();
            var wanted = new Dictionary<GlobalSettingRow, string>();

            foreach (string[] one in TheRows)
            {
                GlobalSettingRow row = dialog.Row(one[0], one[1]);

                if (row.Kind == GlobalSettingKind.Info)
                {
                    continue;
                }

                string value = row.Kind == GlobalSettingKind.Toggle ? (row.IsOn ? "0" : "1") : typed[one[1]];
                row.Value = value;
                Assert.False(row.HasError, one[1] + ": " + row.Error);
                wanted[row] = value;
            }

            Assert.True(dialog.Apply(), dialog.Notice);

            GlobalSettingsViewModel again = model.CreateGlobalSettings();

            foreach (string[] one in TheRows.Where(r => dialog.Row(r[0], r[1]).Kind != GlobalSettingKind.Info))
            {
                Assert.Equal(wanted[dialog.Row(one[0], one[1])], again.Row(one[0], one[1]).Value);
            }
        }

        [Fact]
        public void TheTabsHoldTheSameRowsAsTheCategories_SoAValueTypedOnATabIsTheCategorysValue()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Selection");
            GlobalSettingRow pickbox = dialog
                .Tabs.Single(t => t.Name == "Selection")
                .Rows.Single(r => r.Label == "Pickbox");

            pickbox.Value = "11";

            Assert.Same(dialog.Row("Appearance", "Pickbox"), pickbox);
            Assert.Equal("11", dialog.Row("Appearance", "Pickbox").Value);
            Assert.Equal("Selection effect color", dialog.Row("Appearance", "Selected objects").Caption);
            Assert.Equal("Wheel zoom factor", dialog.Row("Canvas and cursor", "Wheel zoom factor").Caption);
        }

        [Fact]
        public void TheOpenCAD2DTab_HoldsTheLanguageAndItsElevenSettings()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("OpenCAD2D");
            OptionsTab tab = dialog.SelectedTab;
            string[] labels = tab.Rows.Select(r => r.Label).ToArray();

            Assert.Equal(
                new[]
                {
                    "Display language",
                    "Command names and their options stay in English. The change is made at once; no restart.",
                    "UI font",
                    "Visible lines on dark",
                    "Table indicator",
                    "Grid",
                    "Wheel zoom factor",
                    "Reverse the wheel",
                    "Allow other programs to connect",
                    "Now",
                    "Units are millimetres throughout; these change how values are shown.",
                    "Coordinate decimals",
                    "Thousands separator",
                    "Decimal separator",
                    "Decimals",
                    "Example",
                    "F3 toggles snaps",
                    "Command history kept",
                    "Check for updates when OpenCAD2D starts",
                    "Check Now",
                },
                labels
            );
            Assert.Equal(
                new[] { "Language", "Interface", "Colours", "Start-up", "Zoom and pan", "Other programs" },
                tab.Left.Select(g => g.Title).ToArray()
            );
            Assert.Equal(
                new[] { "Numbers shown", "Command line and keys", "Updates" },
                tab.Right.Select(g => g.Title).ToArray()
            );
        }

        [Fact]
        public void TheFilesTreeListsAutoCADsNodesInItsOrder_WithOpenCAD2DsOwnAmongThem()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Files");

            Assert.Equal(
                new[]
                {
                    "Support File Search Path",
                    "Font File Search Path",
                    "Working Support File Search Path",
                    "Trusted Locations",
                    "Device Driver File Search Path",
                    "Project Files Search Path",
                    "Customization Files",
                    "Help and Miscellaneous File Names",
                    "Text Editor, Dictionary, and Font File Names",
                    "Print File, Spooler, and Prolog Section Names",
                    "Printer Support File Path",
                    "Automatic Save File Location",
                    "Color Book Locations",
                    "Data Sources Location",
                    "Template Settings",
                    "Tool Palettes File Locations",
                    "Authoring Palette File Locations",
                    "Log File Location",
                    "Action Recorder Settings",
                    "Plot and Publish Log File Location",
                    "Temporary Drawing File Location",
                    "Temporary External Reference File Location",
                    "Texture Maps Search Path",
                    "i-drop Associated File Location",
                    "DGN Mapping Setups Location",
                    "Drawing Save Location",
                    "Plugins folder (read-only)",
                },
                dialog.FileNodes.Select(n => n.Label).ToArray()
            );
            Assert.Equal(
                new[] { "Font File Search Path", "Drawing Save Location", "Plugins folder (read-only)" },
                dialog.FileNodes.Where(n => n.IsOpenCAD2D).Select(n => n.Label).ToArray()
            );
            Assert.Equal(
                new[] { "Text Editor Application", "Main Dictionary", "Custom Dictionary Files" },
                Top(dialog, "Text Editor, Dictionary, and Font File Names")
                    .Children.Where(c => c.IsDisabled)
                    .Select(c => c.Label)
                    .ToArray()
            );
            Assert.Equal("Support File Search Path", dialog.SelectedFileNode.Label);
        }

        [Fact]
        public void ANodeAutoCADHasAndOpenCAD2DDoesNot_IsGreyAndNothingWorksOnIt()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Files");
            OptionsFileNode grey = Top(dialog, "Device Driver File Search Path");

            grey.IsSelected = true;

            Assert.True(grey.IsDisabled);
            Assert.Equal("Not available in OpenCAD2D yet.", dialog.FilesHelp);

            foreach (
                System.Windows.Input.ICommand command in new[]
                {
                    dialog.FileBrowseCommand,
                    dialog.FileAddCommand,
                    dialog.FileRemoveCommand,
                    dialog.FileMoveUpCommand,
                    dialog.FileMoveDownCommand,
                }
            )
            {
                Assert.False(command.CanExecute(null));
            }
        }

        [Fact]
        public void FontFolders_AreAddedMovedAndRemovedOnTheirNode_AndReachTheSettingsOnApply()
        {
            MainViewModel model = Model();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Files");
            var asked = new Queue<string>(new[] { @"D:\F\One", @"D:\F\Two", @"D:\F\Three" });
            dialog.BrowseFolder = () => asked.Dequeue();
            OptionsFileNode fonts = Top(dialog, "Font File Search Path");
            fonts.IsSelected = true;

            for (int i = 0; i < 3; i++)
            {
                Assert.True(dialog.FileAddCommand.CanExecute(null));
                dialog.FileAddCommand.Execute(null);
            }

            Assert.Equal(
                new[] { @"D:\F\One", @"D:\F\Two", @"D:\F\Three" },
                fonts.Children.Select(c => c.Text).ToArray()
            );
            Assert.Equal(@"D:\F\Three", dialog.SelectedFileNode.Text);
            Assert.False(dialog.FileMoveDownCommand.CanExecute(null));

            dialog.FileMoveUpCommand.Execute(null);
            Assert.Equal(
                new[] { @"D:\F\One", @"D:\F\Three", @"D:\F\Two" },
                dialog.FontFolders.Select(r => r.Folder).ToArray()
            );
            Assert.Equal(@"D:\F\Three", dialog.SelectedFileNode.Text);

            fonts.Children[0].IsSelected = true;
            Assert.False(dialog.FileMoveUpCommand.CanExecute(null));
            dialog.FileRemoveCommand.Execute(null);
            Assert.Equal(new[] { @"D:\F\Three", @"D:\F\Two" }, fonts.Children.Select(c => c.Text).ToArray());

            Assert.True(dialog.Apply());
            Assert.Equal(new[] { @"D:\F\Three", @"D:\F\Two" }, model.Settings.FontSearchFolders.ToArray());
        }

        [Fact]
        public void SupportFolders_AreAddedAndMovedOnTheirNode_AndTheWorkingPathFollows()
        {
            MainViewModel model = Model();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Files");
            var asked = new Queue<string>(new[] { @"D:\S\One", @"D:\S\Two" });
            dialog.BrowseFolder = () => asked.Dequeue();
            Top(dialog, "Support File Search Path").IsSelected = true;

            dialog.FileAddCommand.Execute(null);
            dialog.FileAddCommand.Execute(null);
            dialog.FileMoveUpCommand.Execute(null);

            Assert.Equal(new[] { @"D:\S\Two", @"D:\S\One" }, dialog.SupportFolders.Select(r => r.Folder).ToArray());
            Assert.Equal(
                new[] { @"D:\S\Two", @"D:\S\One" },
                Top(dialog, "Working Support File Search Path").Children.Take(2).Select(c => c.Text).ToArray()
            );
            Assert.True(dialog.Apply());
            Assert.Equal(new[] { @"D:\S\Two", @"D:\S\One" }, model.Settings.SupportSearchFolders.ToArray());
        }

        [Fact]
        public void AFolderEntry_CanBeBrowsedToAnotherFolder_OrTypedInPlace()
        {
            MainViewModel model = Model();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Files");
            dialog.AddFontFolderCommand.Execute(@"D:\Old");
            OptionsFileNode entry = Top(dialog, "Font File Search Path").Children.Single();
            entry.IsSelected = true;
            dialog.BrowseFolder = () => @"D:\New";

            Assert.True(dialog.FileBrowseCommand.CanExecute(null));
            dialog.FileBrowseCommand.Execute(null);
            Assert.Equal(@"D:\New", entry.Text);

            entry.EditCommand.Execute(null);
            Assert.True(entry.IsEditing);
            entry.EditText = @"  D:\Typed ";
            entry.CommitEdit();

            Assert.False(entry.IsEditing);
            Assert.Equal(@"D:\Typed", dialog.FontFolders.Single().Folder);
            Assert.True(dialog.Apply());
            Assert.Equal(new[] { @"D:\Typed" }, model.Settings.FontSearchFolders.ToArray());
        }

        [Fact]
        public void TrustedLocations_AreAddedMovedAndRemoved_OnTheSameStoreAsSecurityOptions()
        {
            MainViewModel model = Model();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Files");
            string one = Dir("one");
            string two = Dir("two");
            var asked = new Queue<string>(new[] { one, two });
            dialog.BrowseTrustedFolder = () => asked.Dequeue();
            dialog.ConfirmWritableTrustedFolder = folder => true;
            OptionsFileNode trusted = Top(dialog, "Trusted Locations");

            Assert.True(trusted.Children.Single().IsReadOnly);
            trusted.IsSelected = true;
            dialog.FileAddCommand.Execute(null);
            dialog.FileAddCommand.Execute(null);

            Assert.Equal(new[] { one, two }, dialog.TrustedFolders.Skip(1).Select(r => r.Entry).ToArray());
            Assert.Equal(3, trusted.Children.Count);
            Assert.Equal(two, dialog.SelectedFileNode.Text);

            dialog.FileMoveUpCommand.Execute(null);
            Assert.Equal(new[] { two, one }, dialog.TrustedFolders.Skip(1).Select(r => r.Entry).ToArray());
            Assert.False(dialog.FileMoveUpCommand.CanExecute(null));

            trusted.Children[0].IsSelected = true;
            Assert.False(dialog.FileRemoveCommand.CanExecute(null));
            trusted.Children[2].IsSelected = true;
            dialog.FileRemoveCommand.Execute(null);

            Assert.Equal(new[] { two }, dialog.TrustedFolders.Skip(1).Select(r => r.Entry).ToArray());
            Assert.True(dialog.Apply());
            Assert.Equal(two, model.Settings.TrustedPaths);
        }

        [Fact]
        public void AValueEntry_IsBrowsedTypedAndCleared_ThroughTheSettingsItHolds()
        {
            MainViewModel model = Model();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Files");
            string templates = Dir("templates");
            OptionsFileNode leaf = Top(dialog, "Template Settings")
                .Children.Single(c => c.Label == "Drawing Template File Location")
                .Children.Single();
            leaf.IsSelected = true;

            Assert.True(leaf.IsPlaceholder);
            Assert.StartsWith("(default) ", leaf.Text);
            Assert.False(dialog.FileRemoveCommand.CanExecute(null));

            dialog.BrowseFolder = () => templates;
            dialog.FileBrowseCommand.Execute(null);
            Assert.Equal(templates, leaf.Text);
            Assert.False(leaf.IsPlaceholder);
            Assert.True(dialog.FileRemoveCommand.CanExecute(null));
            Assert.True(dialog.Apply());
            Assert.Equal(templates, model.Settings.TemplateFolder);

            dialog.FileRemoveCommand.Execute(null);
            Assert.True(leaf.IsPlaceholder);
            Assert.True(dialog.Apply());
            Assert.Equal(string.Empty, model.Settings.TemplateFolder);
        }

        [Fact]
        public void TheAlternateFontAndTheFontMappingFile_AreEditedInPlace_AndTheAutosaveAndSaveLocations_Too()
        {
            MainViewModel model = Model();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Files");
            string saves = Dir("saves");
            string autosaves = Dir("autosaves");
            OptionsFileNode alternate = Top(dialog, "Text Editor, Dictionary, and Font File Names")
                .Children.Single(c => c.Label == "Alternate Font File")
                .Children.Single();
            OptionsFileNode mapping = Top(dialog, "Text Editor, Dictionary, and Font File Names")
                .Children.Single(c => c.Label == "Font Mapping File")
                .Children.Single();

            Assert.Equal("opencad2d", alternate.Text);
            Assert.Equal("(none)", mapping.Text);

            alternate.EditCommand.Execute(null);
            alternate.EditText = "txt.shx";
            alternate.CommitEdit();
            mapping.EditCommand.Execute(null);
            mapping.EditText = Path.Combine(saves, "map.fmp");
            mapping.CommitEdit();
            Top(dialog, "Drawing Save Location").Children.Single().EditCommand.Execute(null);
            Top(dialog, "Drawing Save Location").Children.Single().EditText = saves;
            Top(dialog, "Drawing Save Location").Children.Single().CommitEdit();
            Top(dialog, "Automatic Save File Location").Children.Single().EditCommand.Execute(null);
            Top(dialog, "Automatic Save File Location").Children.Single().EditText = autosaves;
            Top(dialog, "Automatic Save File Location").Children.Single().CommitEdit();

            Assert.True(dialog.Apply());
            Assert.Equal("txt.shx", model.Settings.ReplacementFont);
            Assert.Equal(Path.Combine(saves, "map.fmp"), model.Settings.FontMapFile);
            Assert.Equal(saves, model.Settings.SaveFolder);
            Assert.Equal(autosaves, model.Settings.AutosaveFolder);
        }

        [Fact]
        public void ACancelledEdit_KeepsTheValue_AndAReadOnlyEntryCannotBeEdited()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Files");
            OptionsFileNode alternate = Top(dialog, "Text Editor, Dictionary, and Font File Names")
                .Children.Single(c => c.Label == "Alternate Font File")
                .Children.Single();

            alternate.EditCommand.Execute(null);
            alternate.EditText = "other.shx";
            alternate.CancelEdit();

            Assert.False(alternate.IsEditing);
            Assert.Equal("opencad2d", alternate.Text);

            OptionsFileNode lastResort = Top(dialog, "Text Editor, Dictionary, and Font File Names")
                .Children.Single(c => c.Label == "Last resort font");
            Assert.False(lastResort.IsEditable);
            lastResort.EditCommand.Execute(null);
            Assert.False(lastResort.IsEditing);
            Assert.StartsWith("Last resort font (read-only): ", lastResort.Text);
        }

        [Fact]
        public void ADefaultFolderOfTheWorkingPath_IsReadOnly_AndBrowseOpensItInExplorer()
        {
            string program = Dir("dll");
            Directory.CreateDirectory(Path.Combine(program, "Hatches"));
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Files");
            dialog.SupportRoots = new CadSupportFolders(program);
            var opened = new List<string>();
            dialog.OpenFolder = opened.Add;
            OptionsFileNode hatches = Top(dialog, "Working Support File Search Path")
                .Children.Single(c => c.Text.StartsWith("Hatch patterns: ", StringComparison.Ordinal));
            OptionsFileNode missing = Top(dialog, "Working Support File Search Path")
                .Children.Single(c => c.Text.StartsWith("Linetypes: ", StringComparison.Ordinal));

            Assert.EndsWith("(default)", hatches.Text);
            Assert.EndsWith("(default) not found", missing.Text);

            hatches.IsSelected = true;
            Assert.True(dialog.FileBrowseCommand.CanExecute(null));
            Assert.False(dialog.FileRemoveCommand.CanExecute(null));
            dialog.FileBrowseCommand.Execute(null);
            Assert.Equal(new[] { Path.Combine(program, "Hatches") }, opened.ToArray());

            missing.IsSelected = true;
            Assert.False(dialog.FileBrowseCommand.CanExecute(null));
        }

        [Fact]
        public void Export_WritesACopyOfTheSettingsAsTheyAreEdited_InLfAndUtf8WithNoBom()
        {
            MainViewModel model = Model(new GlobalSettings { CrosshairPercent = 12 });
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Profiles");
            dialog.Row("Appearance", "Pickbox").Value = "9";
            string path = Path.Combine(_folder.FullPath, "profile.json");

            Assert.True(dialog.ExportProfile(path));

            byte[] bytes = File.ReadAllBytes(path);
            Assert.NotEqual(0xEF, bytes[0]);
            string text = File.ReadAllText(path);
            Assert.Equal(dialog.Working.ToJson(), text);
            Assert.DoesNotContain("\r", text);
            Assert.Equal(5, model.Settings.PickboxPixels);
            Assert.Contains("profile.json", dialog.Notice);
        }

        [Fact]
        public void Export_ToAFolderThatIsNotThere_SaysSo_AndWritesNothing()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Profiles");
            string path = Path.Combine(_folder.FullPath, "nowhere", "profile.json");

            Assert.False(dialog.ExportProfile(path));

            Assert.Contains("was not written", dialog.Notice);
            Assert.False(File.Exists(path));
        }

        [Fact]
        public void Import_ReadsTheCopyIntoTheSettingsBeingEdited_AndApplyTakesIt()
        {
            string path = Path.Combine(_folder.FullPath, "profile.json");
            MainViewModel from = Model(
                new GlobalSettings
                {
                    CrosshairPercent = 12,
                    PickboxPixels = 9,
                    SecureLoad = 0,
                }
            );
            Assert.True(from.CreateGlobalSettings().ExportProfile(path));

            MainViewModel model = Model(new GlobalSettings { SecureLoad = 2, TrustedPaths = @"D:\Mine" });
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Profiles");
            Assert.True(dialog.ImportProfile(path));

            Assert.Equal("12", dialog.Row("Appearance", "Crosshair size").Value);
            Assert.Equal("9", dialog.Row("Appearance", "Pickbox").Value);
            Assert.Equal(5, model.Settings.PickboxPixels);
            Assert.True(dialog.Apply());
            Assert.Equal(12, model.Settings.CrosshairPercent);
            Assert.Equal(9, model.Settings.PickboxPixels);
        }

        [Fact]
        public void Import_KeepsWhatDecidesWhichCodeRunsHere_AndWhatTheMachineRemembers()
        {
            string path = Path.Combine(_folder.FullPath, "profile.json");
            var other = new GlobalSettings
            {
                SecureLoad = 0,
                TrustedPaths = @"D:\Theirs",
                LegacyCodeSearch = true,
                PythonPath = @"D:\Theirs\python.exe",
                AlwaysLoadedFiles = new[] { new string('a', 64) + @"|D:\Theirs\x.lsp" },
                AllowRemoteConnections = true,
                SupportSearchFolders = new[] { @"D:\Theirs\Lisp" },
                LispStartupSuite = new[] { @"D:\Theirs\start.lsp" },
                FileListWidth = 333,
            };
            File.WriteAllText(path, other.ToJson());
            var mine = new GlobalSettings
            {
                SecureLoad = 2,
                TrustedPaths = @"D:\Mine",
                PythonPath = @"D:\Mine\python.exe",
                AlwaysLoadedFiles = new[] { new string('b', 64) + @"|D:\Mine\y.lsp" },
                AllowRemoteConnections = false,
                SupportSearchFolders = new[] { @"D:\Mine\Lisp" },
            };
            mine.NoteFileOpened(Path.Combine(_folder.FullPath, "plan.dxf"), DateTime.UtcNow);
            MainViewModel model = Model(mine);
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Profiles");

            Assert.True(dialog.ImportProfile(path));

            Assert.Equal(2, dialog.SecureLoad);
            Assert.False(dialog.LegacyCodeSearch);
            Assert.Equal(@"D:\Mine", dialog.Working.TrustedPaths);
            Assert.Equal(@"D:\Mine\python.exe", dialog.PythonPath);
            Assert.Equal(1, dialog.AlwaysLoadedCount);
            Assert.Single(dialog.Working.RecentFiles);
            Assert.False(dialog.Working.AllowRemoteConnections);
            Assert.Equal(new[] { @"D:\Mine\Lisp" }, dialog.Working.SupportSearchFolders.ToArray());
            Assert.Empty(dialog.Working.LispStartupSuite);
            Assert.Equal(333, dialog.Working.FileListWidth);
            Assert.Contains("kept", dialog.Notice);
            Assert.Contains("window layout and panel sizes come from the file", dialog.Notice);
        }

        [Fact]
        public void Import_KeepsTheSupportFolderJustAddedInTheTree_BeforeApply()
        {
            string path = Path.Combine(_folder.FullPath, "profile.json");
            File.WriteAllText(path, new GlobalSettings { SupportSearchFolders = new[] { @"D:\Theirs\Lisp" } }.ToJson());
            MainViewModel model = Model(new GlobalSettings { SupportSearchFolders = new[] { @"D:\Mine\Lisp" } });
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Files");
            dialog.AddSupportFolderCommand.Execute(@"D:\Mine\Blocks");

            Assert.True(dialog.ImportProfile(path));

            Assert.Equal(
                new[] { @"D:\Mine\Lisp", @"D:\Mine\Blocks" },
                dialog.SupportFolders.Select(r => r.Folder).ToArray()
            );
        }

        [Fact]
        public void Import_OfAFileThatIsNotSettings_OrNotThere_SaysSo_AndChangesNothing()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Profiles");
            dialog.Row("Appearance", "Pickbox").Value = "9";
            string bad = _folder.WriteText("bad.json", "this is not json");

            Assert.False(dialog.ImportProfile(bad));
            Assert.Contains("was not read", dialog.Notice);
            Assert.Equal("9", dialog.Row("Appearance", "Pickbox").Value);

            Assert.False(dialog.ImportProfile(Path.Combine(_folder.FullPath, "none.json")));
            Assert.Contains("was not read", dialog.Notice);
            Assert.Equal("9", dialog.Row("Appearance", "Pickbox").Value);
        }

        [Fact]
        public void TheExportAndImportButtons_AskThroughTheWindowsHooks_AndResetPutsTheDefaultsBack()
        {
            MainViewModel model = Model(new GlobalSettings { CrosshairPercent = 12 });
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Profiles");
            string path = Path.Combine(_folder.FullPath, "profile.json");
            dialog.ChooseProfileExportFile = () => path;
            dialog.ChooseProfileImportFile = () => path;

            dialog.ExportProfileCommand.Execute(null);
            Assert.True(File.Exists(path));

            dialog.ResetCommand.Execute(null);
            Assert.Equal("5", dialog.Row("Appearance", "Crosshair size").Value);

            dialog.ImportProfileCommand.Execute(null);
            Assert.Equal("12", dialog.Row("Appearance", "Crosshair size").Value);

            dialog.ChooseProfileImportFile = () => null;
            dialog.ChooseProfileExportFile = null;
            dialog.ExportProfileCommand.Execute(null);
            dialog.ImportProfileCommand.Execute(null);
            Assert.Equal("12", dialog.Row("Appearance", "Crosshair size").Value);
        }

        [Fact]
        public void CancelOfSecurityOptions_GivesTheSettingsBack_AndOkKeepsThem()
        {
            MainViewModel model = Model(new GlobalSettings { SecureLoad = 1, TrustedPaths = @"D:\One" });
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("System");

            dialog.BeginSubDialog(OptionsSubDialog.SecurityOptions);
            dialog.SecureLoad = 2;
            dialog.LegacyCodeSearch = true;
            dialog.AddTrustedFolderCommand.Execute(null);
            dialog.BrowseTrustedFolder = () => Dir("added");
            dialog.ConfirmWritableTrustedFolder = f => true;
            dialog.AddTrustedFolderCommand.Execute(null);
            Assert.Equal(2, dialog.TrustedFolders.Count(r => !r.IsProgramFolder));
            dialog.EndSubDialog(false);

            Assert.Equal(1, dialog.SecureLoad);
            Assert.False(dialog.LegacyCodeSearch);
            Assert.Equal(
                new[] { @"D:\One" },
                dialog.TrustedFolders.Where(r => !r.IsProgramFolder).Select(r => r.Entry).ToArray()
            );
            Assert.Equal(
                new[] { @"D:\One (not found)" },
                Top(dialog, "Trusted Locations").Children.Skip(1).Select(c => c.Text).ToArray()
            );

            dialog.BeginSubDialog(OptionsSubDialog.SecurityOptions);
            dialog.SecureLoad = 2;
            dialog.EndSubDialog(true);

            Assert.Equal(2, dialog.SecureLoad);
            Assert.True(dialog.Apply());
            Assert.Equal(2, model.Settings.SecureLoad);
        }

        [Fact]
        public void CancelOfCommandAliasesAndKeys_GivesTheAliasesAndKeysBack()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("User Preferences");
            ShortcutRowViewModel line = dialog.Shortcuts.Single(r => r.Command == "LINE");
            string aliases = line.Aliases;
            string keys = line.Keys;

            dialog.BeginSubDialog(OptionsSubDialog.CommandAliases);
            line.Aliases = "LL, LINEX";
            line.Keys = "Ctrl+Shift+L";
            dialog.ShortcutSearch = "LINE";
            dialog.EndSubDialog(false);

            Assert.Equal(aliases, line.Aliases);
            Assert.Equal(keys, line.Keys);
            Assert.Equal(string.Empty, dialog.ShortcutSearch);

            dialog.BeginSubDialog(OptionsSubDialog.CommandAliases);
            line.Aliases = "LL";
            dialog.EndSubDialog(true);

            Assert.Equal("LL", line.Aliases);
        }

        [Fact]
        public void CancelOfCommandAliasesAndKeys_AfterResetToAutoCADDefaults_GivesTheCustomAliasBack()
        {
            var settings = new GlobalSettings();
            settings.SetShortcuts(
                new[] { new KeyValuePair<string, string>("LQQ", "LINE") },
                new List<KeyValuePair<string, string>>()
            );
            MainViewModel model = Model(settings);
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("User Preferences");
            Assert.Equal("LQQ", dialog.Shortcuts.Single(r => r.Command == "LINE").Aliases);

            dialog.BeginSubDialog(OptionsSubDialog.CommandAliases);
            dialog.ResetShortcutsCommand.Execute(null);
            Assert.DoesNotContain("LQQ", dialog.Shortcuts.Single(r => r.Command == "LINE").Aliases);
            Assert.NotEqual(string.Empty, dialog.Notice);
            dialog.EndSubDialog(false);

            Assert.Equal("LQQ", dialog.Shortcuts.Single(r => r.Command == "LINE").Aliases);
            Assert.Equal(string.Empty, dialog.Notice);
            Assert.False(dialog.HasErrors);
            Assert.True(dialog.Apply());
            Assert.Equal("LINE", model.Settings.Aliases["LQQ"]);
        }

        [Fact]
        public void CancelOfSecurityOptions_AfterForget_GivesTheFilesAlwaysLoadedBack()
        {
            MainViewModel model = Model(
                new GlobalSettings { AlwaysLoadedFiles = new[] { new string('a', 64) + @"|D:\x\1.lsp" } }
            );
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("System");

            dialog.BeginSubDialog(OptionsSubDialog.SecurityOptions);
            dialog.ForgetAlwaysLoadedCommand.Execute(null);
            Assert.Equal(0, dialog.AlwaysLoadedCount);
            Assert.False(dialog.ForgetAlwaysLoadedCommand.CanExecute(null));
            dialog.EndSubDialog(false);

            Assert.Equal(1, dialog.AlwaysLoadedCount);
            Assert.True(dialog.ForgetAlwaysLoadedCommand.CanExecute(null));
            Assert.Equal("Files always loaded: 1", dialog.AlwaysLoadedText);
        }

        [Fact]
        public void OkOfADialogAskedForByName_AppliesAndSavesAndClosesOptions_SoOneOkIsEnough()
        {
            MainViewModel model = Model();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Shortcuts");
            var closed = new List<bool>();
            dialog.CloseRequested += (s, ok) => closed.Add(ok);

            OptionsSubDialog which = dialog.TakePendingSubDialog();
            Assert.Equal(OptionsSubDialog.CommandAliases, which);
            dialog.BeginSubDialog(which);
            ShortcutRowViewModel line = dialog.Shortcuts.Single(r => r.Command == "LINE");
            line.Aliases = line.Aliases + ", LLL";
            dialog.EndSubDialog(true);

            Assert.Equal(new[] { true }, closed.ToArray());
            Assert.Equal("LINE", model.Settings.Aliases["LLL"]);
            Assert.Contains("LLL", File.ReadAllText(SettingsFile));
        }

        [Fact]
        public void OkOfADialogAskedForByName_StaysInOptions_WhenAValueIsStillRefused()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Security");
            var closed = new List<bool>();
            dialog.CloseRequested += (s, ok) => closed.Add(ok);
            dialog.Row("Appearance", "Pickbox").Value = "abc";

            dialog.BeginSubDialog(dialog.TakePendingSubDialog());
            dialog.EndSubDialog(true);

            Assert.Empty(closed);
            Assert.Equal("Put the values in red right first.", dialog.Notice);
        }

        [Fact]
        public void OkOfADialogOpenedByItsButtonInsideOptions_OnlyKeepsTheEditsUntilApply()
        {
            MainViewModel model = Model();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("User Preferences");
            var closed = new List<bool>();
            dialog.CloseRequested += (s, ok) => closed.Add(ok);
            Assert.Equal(OptionsSubDialog.None, dialog.TakePendingSubDialog());

            dialog.CommandAliasesCommand.Execute(null);
            dialog.BeginSubDialog(OptionsSubDialog.CommandAliases);
            ShortcutRowViewModel line = dialog.Shortcuts.Single(r => r.Command == "LINE");
            line.Aliases = line.Aliases + ", LLL";
            dialog.EndSubDialog(true);

            Assert.Empty(closed);
            Assert.False(model.Settings.Aliases.ContainsKey("LLL"));
            Assert.True(dialog.Apply());
            Assert.Equal("LINE", model.Settings.Aliases["LLL"]);
        }

        private static void Sta(Action action)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            if (failure != null)
            {
                throw new Xunit.Sdk.XunitException(failure.ToString());
            }
        }

        private static int Colours(FrameworkElement body, int width, int height)
        {
            body.Measure(new Size(width, height));
            body.Arrange(new Rect(0, 0, width, height));
            body.UpdateLayout();
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(body);
            var pixels = new byte[width * height * 4];
            bitmap.CopyPixels(pixels, width * 4, 0);
            var seen = new HashSet<int>();

            for (int i = 0; i < pixels.Length; i += 4)
            {
                seen.Add(BitConverter.ToInt32(pixels, i));
            }

            return seen.Count;
        }

        [Fact]
        public void EveryTabDrawsOffscreen_AtTheDialogsSize_WithNoWindowShown()
        {
            Sta(() =>
            {
                MainViewModel model = Model();

                foreach (
                    string tab in new[]
                    {
                        "Files",
                        "Display",
                        "Open and Save",
                        "Plot and Publish",
                        "System",
                        "User Preferences",
                        "Drafting",
                        "Selection",
                        "Profiles",
                        "OpenCAD2D",
                    }
                )
                {
                    var window = new GlobalSettingsWindow(model.CreateGlobalSettings(tab));
                    FrameworkElement body = window.Body;
                    window.Content = null;
                    body.DataContext = window.Model;

                    Assert.Equal(840, window.Width);
                    Assert.Equal(680, window.Height);
                    Assert.True(Colours(body, 840, 680) > 30, tab);
                    window.Close();
                }
            });
        }

        [Fact]
        public void SecurityOptionsAndCommandAliasesAndKeys_DrawOffscreen()
        {
            Sta(() =>
            {
                MainViewModel model = Model();
                var security = new SecurityOptionsWindow(model.CreateGlobalSettings("Security"));
                FrameworkElement body = security.Body;
                security.Content = null;
                body.DataContext = security.Model;
                Assert.True(Colours(body, (int)security.Width, (int)security.Height) > 30);
                security.Close();

                var aliases = new CommandAliasesWindow(model.CreateGlobalSettings("Shortcuts"));
                body = aliases.Body;
                aliases.Content = null;
                body.DataContext = aliases.Model;
                Assert.True(Colours(body, (int)aliases.Width, (int)aliases.Height) > 30);
                aliases.Close();
            });
        }
    }
}
