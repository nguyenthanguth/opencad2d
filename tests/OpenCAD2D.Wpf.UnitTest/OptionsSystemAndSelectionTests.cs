using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Options as AutoCAD 2021's, package 3 of 4: the System, User Preferences, Drafting and Selection tabs and the dialogs they open
    /// (Hidden Message Settings, Right-Click Customization, Field Update Settings and Grip Colors). Every control of AutoCAD's is
    /// drawn, the ones OpenCAD2D does wired to the setting or variable they stand for and acting where they say, the ones it does not
    /// do drawn grey, and Cancel of a dialog giving back exactly what it changed.
    /// </summary>
    public sealed class OptionsSystemAndSelectionTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel Model(GlobalSettings settings = null)
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            model.ApplySettings(settings ?? new GlobalSettings());
            return model;
        }

        private MainViewModel ModelWithRoom(GlobalSettings settings = null)
        {
            MainViewModel model = Model(settings);
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            return model;
        }

        private static GlobalSettingRow Row(GlobalSettingsViewModel dialog, string tab, string label) =>
            dialog
                .Tabs.Single(t => t.Name == tab)
                .Rows.Single(r => r.Label == label || (r.Caption.Length > 0 && r.Caption == label));

        private static GlobalSettingCheck Radio(GlobalSettingRow row, string name) =>
            row.Checks.Single(c => c.Name == name);

        private static string Variable(MainViewModel model, string name) =>
            model.Session.Registry.FindVariable(name).GetValue(model.Session);

        private static string[] Titles(System.Collections.Generic.IEnumerable<GlobalSettingSection> groups) =>
            groups.Select(g => g.Title).ToArray();

        private static GlobalSettingButton Button(OptionsTab tab, string caption) =>
            tab.Rows.SelectMany(r => r.Buttons).Single(b => b.Caption == caption);

        // ---- The four tabs and their groups

        [Fact]
        public void TheSystemTab_HasAutoCADsGroups_InItsTwoColumns()
        {
            OptionsTab tab = Model().CreateGlobalSettings("System").SelectedTab;

            Assert.Equal(
                new[]
                {
                    "Hardware Acceleration",
                    "Current Pointing Device",
                    "Touch Experience",
                    "Layout Regen Options",
                },
                Titles(tab.Left)
            );
            Assert.Equal(
                new[] { "General Options", "Help", "InfoCenter", "Security", "dbConnect Options" },
                Titles(tab.Right)
            );
        }

        [Fact]
        public void TheUserPreferencesTab_HasAutoCADsGroups_InItsTwoColumns()
        {
            OptionsTab tab = Model().CreateGlobalSettings("User Preferences").SelectedTab;

            Assert.Equal(
                new[] { "Windows Standard Behavior", "Insertion scale", "Hyperlink", "Fields" },
                Titles(tab.Left)
            );
            Assert.Equal(
                new[] { "Priority for Coordinate Data Entry", "Associative Dimensioning", "Undo/Redo", string.Empty },
                Titles(tab.Right)
            );
            Assert.False(tab.Right.Last().HasTitle);
        }

        [Fact]
        public void TheDraftingTab_HasAutoCADsGroups_InItsTwoColumns()
        {
            OptionsTab tab = Model().CreateGlobalSettings("Drafting").SelectedTab;

            Assert.Equal(
                new[] { "AutoSnap Settings", "AutoSnap Marker Size", "Object Snap Options" },
                Titles(tab.Left)
            );
            Assert.Equal(
                new[] { "AutoTrack Settings", "Alignment Point Acquisition", "Aperture Size", string.Empty },
                Titles(tab.Right)
            );
        }

        [Fact]
        public void TheSelectionTab_HasAutoCADsGroups_InItsTwoColumns()
        {
            OptionsTab tab = Model().CreateGlobalSettings("Selection").SelectedTab;

            Assert.Equal(
                new[] { "Pickbox size", "Selection modes", "Selection effect color", "Ribbon options" },
                Titles(tab.Left)
            );
            Assert.Equal(new[] { "Grip size", "Grips", "Preview" }, Titles(tab.Right));
        }

        [Fact]
        public void TheControlsOpenCAD2DDoesNotDo_AreGrey_WithTheWordsUnderThePointer()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("System");
            string[] greyLabels =
            {
                "Automatically check for certification update",
                "Current pointing device",
                "Accept input from",
                "Display touch mode ribbon panel",
                "Display OLE Text Size Dialog",
                "Allow long symbol names",
                "Store Links index in drawing file",
                "Open tables in read-only mode",
            };

            foreach (string label in greyLabels)
            {
                GlobalSettingRow row = Row(dialog, "System", label);
                Assert.False(row.IsEnabled, label);
                Assert.Equal(GlobalSettingsViewModel.NotAvailable, row.ToolTip);
            }

            string[] greyButtons =
            {
                "Graphics Performance",
                "Balloon Notifications...",
                "Block Editor Settings...",
                "Drafting Tooltip Settings...",
                "Lights Glyph Settings...",
                "Cameras Glyph Settings...",
                "Contextual Tab States...",
                "Visual Effect Settings...",
            };

            foreach (string name in new[] { "System", "User Preferences", "Drafting", "Selection" })
            {
                foreach (
                    GlobalSettingButton button in dialog
                        .Tabs.Single(t => t.Name == name)
                        .Rows.SelectMany(r => r.Buttons)
                )
                {
                    Assert.Equal(greyButtons.Contains(button.Caption), !button.IsEnabled);
                }
            }

            Assert.True(Row(dialog, "System", "Allow long symbol names").InDrawing);
            Assert.True(Radio(Row(dialog, "System", "Accept input from"), "Digitizer and mouse").IsOn);
            Assert.False(Radio(Row(dialog, "System", "Accept input from"), "Digitizer only").IsOn);
        }

        // ---- System

        [Fact]
        public void LayoutRegen_IsTheDrawingsLAYOUTREGENCTL_HeldUntilApply_AndGreyWithNoDrawing()
        {
            Assert.False(Row(Model().CreateGlobalSettings("System"), "System", "Layout regen").IsEnabled);

            MainViewModel model = ModelWithRoom();
            Assert.Equal("2", Variable(model, "LAYOUTREGENCTL"));
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("System");
            GlobalSettingRow regen = Row(dialog, "System", "Layout regen");
            Assert.True(regen.IsEnabled);
            Assert.True(Radio(regen, "Cache model tab and all layouts").IsOn);

            Radio(regen, "Regen when switching layouts").IsOn = true;

            Assert.Equal("2", Variable(model, "LAYOUTREGENCTL"));
            Assert.True(dialog.Apply(), dialog.Notice);
            Assert.Equal("0", Variable(model, "LAYOUTREGENCTL"));
            Assert.True(
                Radio(
                    Row(model.CreateGlobalSettings("System"), "System", "Layout regen"),
                    "Regen when switching layouts"
                ).IsOn
            );
        }

        [Fact]
        public void BeepOnError_IsKept_AndTheWindowBeepsOnARefusedAnswerOnlyWhileItIsOn()
        {
            MainViewModel model = ModelWithRoom();
            int beeps = 0;
            model.Beep = () => beeps++;
            model.Session.Write("Invalid point.");
            Assert.Equal(0, beeps);

            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("System");
            GlobalSettingRow row = Row(dialog, "System", "Beep on error in user input");
            Assert.False(row.IsOn);
            row.IsOn = true;
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.True(model.Settings.BeepOnError);
            model.Session.Write("Requires numeric value.");
            model.Session.Write("Command: LINE");
            Assert.Equal(1, beeps);

            model.Session.Write("Specify first point:");
            Assert.Equal(1, beeps);
        }

        // ---- Hidden Message Settings

        [Fact]
        public void HiddenMessages_ListTheAppsFourMessages_TickedWhileAsked()
        {
            var settings = new GlobalSettings { MTextUnsavedChanges = "Yes", ShowMissingShxDialog = false };
            GlobalSettingsViewModel dialog = Model(settings).CreateGlobalSettings("System");
            dialog.BeginSubDialog(OptionsSubDialog.HiddenMessages);
            HiddenMessagesViewModel messages = dialog.HiddenMessages;

            Assert.Equal(
                new[] { "Command Line", "Fonts", "Layer", "Multiline Text" },
                messages.Groups.Select(g => g.Title).ToArray()
            );
            Assert.Equal(
                new[] { "Close Window", "Missing SHX files / Missing Fonts", "Current Layer Off", "Unsaved Changes" },
                messages.Messages.Select(m => m.Title).ToArray()
            );
            Assert.Equal(
                new bool?[] { true, false, true, false },
                messages.Messages.Select(m => m.IsChecked).ToArray()
            );
            Assert.Equal("hidden: always Yes", messages.Messages[3].Detail);
            Assert.Equal(string.Empty, messages.Messages[0].Detail);
            Assert.Equal(false, messages.Groups[3].IsChecked);
            Assert.Equal(true, messages.Groups[0].IsChecked);

            // The hidden message the dialog opens on is previewed, as the message itself shows its own box ticked.
            Assert.Same(messages.Messages[1], messages.Chosen);
            Assert.True(messages.PreviewCheckIsOn);
            Assert.Equal("Do not show again", messages.Chosen.PreviewCheck);
        }

        [Fact]
        public void HiddenMessages_TickingShowsAMessageAgain_AndAnAnswerKeptIsNotChosenInThisDialog()
        {
            var settings = new GlobalSettings { MTextUnsavedChanges = "No", ShowMissingShxDialog = false };
            settings.AskBeforeHidingCommandLine = true;
            GlobalSettingsViewModel dialog = Model(settings).CreateGlobalSettings("System");
            dialog.BeginSubDialog(OptionsSubDialog.HiddenMessages);
            HiddenMessagesViewModel messages = dialog.HiddenMessages;

            messages.Messages[1].IsChecked = true;
            messages.Messages[3].IsChecked = true;
            Assert.True(dialog.Working.ShowMissingShxDialog);
            Assert.Equal("Ask", dialog.Working.MTextUnsavedChanges);

            // A message asked has no answer to keep: its box cannot be cleared for the editor's message, which would be a choice of Yes or No.
            messages.Messages[3].IsChecked = false;
            Assert.Equal("Ask", dialog.Working.MTextUnsavedChanges);
            Assert.Equal(true, messages.Messages[3].IsChecked);

            // The other two are a plain choice of asking or not.
            messages.Messages[0].IsChecked = false;
            Assert.False(dialog.Working.AskBeforeHidingCommandLine);
            Assert.Equal("hidden: the command line closes without asking", messages.Messages[0].Detail);

            // A group is ticked by all its messages: set, it sets them.
            messages.Groups[0].IsChecked = true;
            Assert.True(dialog.Working.AskBeforeHidingCommandLine);
        }

        [Fact]
        public void HiddenMessages_SearchNarrowsTheTree_ToTheMessagesAndGroupsThatHaveTheWords()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("System");
            dialog.BeginSubDialog(OptionsSubDialog.HiddenMessages);
            HiddenMessagesViewModel messages = dialog.HiddenMessages;

            messages.Search = "shx";
            Assert.Equal(new[] { "Fonts" }, messages.Groups.Select(g => g.Title).ToArray());
            Assert.Equal(
                new[] { "Missing SHX files / Missing Fonts" },
                messages.Groups[0].ShownChildren.Select(m => m.Title).ToArray()
            );

            // A group that has the words keeps every message of it.
            messages.Search = "multiline";
            Assert.Equal(new[] { "Multiline Text" }, messages.Groups.Select(g => g.Title).ToArray());
            Assert.Single(messages.Groups[0].ShownChildren);

            messages.Search = "nothing of the kind";
            Assert.Empty(messages.Groups);
            Assert.True(messages.HasNoMatch);

            messages.Search = string.Empty;
            Assert.Equal(4, messages.Groups.Count);
            Assert.False(messages.HasNoMatch);
        }

        [Fact]
        public void HiddenMessages_ChoosingAMessage_ShowsItInThePreview()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("System");
            dialog.BeginSubDialog(OptionsSubDialog.HiddenMessages);
            HiddenMessagesViewModel messages = dialog.HiddenMessages;

            messages.Messages[3].IsSelected = true;

            Assert.Equal("Multiline Text - Unsaved Changes", messages.Chosen.PreviewTitle);
            Assert.Equal("Do you want to save your text changes?", messages.Chosen.PreviewInstruction);
            Assert.Equal(new[] { "Yes", "No", "Cancel" }, messages.Chosen.PreviewButtons.ToArray());
            Assert.Equal("Always perform my current choice", messages.Chosen.PreviewCheck);
            Assert.False(messages.PreviewCheckIsOn);
        }

        [Fact]
        public void CancelOfHiddenMessages_GivesBackTheThreeAnswersExactly_AndOKKeepsThemUntilApply()
        {
            var settings = new GlobalSettings { MTextUnsavedChanges = "Yes", ShowMissingShxDialog = false };
            MainViewModel model = Model(settings);
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("System");

            dialog.BeginSubDialog(OptionsSubDialog.HiddenMessages);
            dialog.HiddenMessages.Messages[0].IsChecked = false;
            dialog.HiddenMessages.Messages[1].IsChecked = true;
            dialog.HiddenMessages.Messages[3].IsChecked = true;
            dialog.EndSubDialog(false);

            Assert.True(dialog.Working.AskBeforeHidingCommandLine);
            Assert.False(dialog.Working.ShowMissingShxDialog);
            Assert.Equal("Yes", dialog.Working.MTextUnsavedChanges);
            Assert.Equal(
                "Yes, save the changes",
                dialog.Row("Text and fonts", "Esc in the MTEXT editor with changes").Value
            );

            dialog.BeginSubDialog(OptionsSubDialog.HiddenMessages);
            dialog.HiddenMessages.Messages[1].IsChecked = true;
            dialog.HiddenMessages.Messages[3].IsChecked = true;
            dialog.EndSubDialog(true);

            // Kept, not given to the app until Apply.
            Assert.False(model.Settings.ShowMissingShxDialog);
            Assert.True(dialog.Apply(), dialog.Notice);
            Assert.True(model.Settings.ShowMissingShxDialog);
            Assert.Equal("Ask", model.Settings.MTextUnsavedChanges);
        }

        // ---- User Preferences

        [Fact]
        public void TheShortcutMenusBox_IsSHORTCUTMENUZero_AndRemembersTheBitsItHad()
        {
            MainViewModel model = Model();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("User Preferences");
            GlobalSettingRow menus = Row(dialog, "User Preferences", "Shortcut menus in drawing area");
            GlobalSettingButton customize = Button(dialog.SelectedTab, "Right-click Customization...");
            Assert.True(menus.IsOn);

            menus.IsOn = false;
            Assert.Equal(0, dialog.Working.ShortcutMenu);
            Assert.False(Row(dialog, "User Preferences", "Right-click").IsEnabled);

            menus.IsOn = true;
            Assert.Equal(11, dialog.Working.ShortcutMenu);
            Assert.True(Row(dialog, "User Preferences", "Right-click").IsEnabled);

            dialog.Working.ShortcutMenu = 27;
            menus.IsOn = false;
            menus.IsOn = true;
            Assert.Equal(27, dialog.Working.ShortcutMenu);
            Assert.NotNull(customize.Command);
        }

        [Fact]
        public void RightClickCustomization_SetsTheBitsOfSHORTCUTMENU_AndTheDuration()
        {
            MainViewModel model = Model();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("User Preferences");
            Assert.Equal(11, dialog.Working.ShortcutMenu);
            dialog.BeginSubDialog(OptionsSubDialog.RightClickCustomization);
            RightClickViewModel right = dialog.RightClick;

            // 11: Default and Edit on the shortcut menu, Command on it where it has options; no time-sensitive click.
            Assert.False(right.TimeSensitive);
            Assert.False(right.IsDurationEnabled);
            Assert.True(right.DefaultIsMenu);
            Assert.True(right.EditIsMenu);
            Assert.True(right.CommandIsMenuWithOptions);
            Assert.False(right.CommandIsMenuAlways);
            Assert.False(right.CommandIsEnter);
            Assert.Equal("250", right.DurationText);

            right.TimeSensitive = true;
            right.DefaultIsRepeat = true;
            right.EditIsRepeat = true;
            right.CommandIsMenuAlways = true;

            Assert.Equal(16 | 4, dialog.Working.ShortcutMenu);
            Assert.True(right.IsDurationEnabled);

            right.CommandIsEnter = true;
            Assert.Equal(16, dialog.Working.ShortcutMenu);

            right.DurationText = "400";
            Assert.Equal(400, dialog.Working.ShortcutMenuDuration);
            Assert.False(right.HasError);

            right.DurationText = "99";
            Assert.True(right.HasError);
            Assert.False(right.IsValid);
            Assert.Equal(400, dialog.Working.ShortcutMenuDuration);

            right.DurationText = "10000";
            Assert.Equal(10000, dialog.Working.ShortcutMenuDuration);
            Assert.True(right.IsValid);
        }

        [Fact]
        public void CancelOfRightClickCustomization_GivesBackBothSettings_AndOKKeepsThemForApply()
        {
            MainViewModel model = Model();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("User Preferences");

            dialog.BeginSubDialog(OptionsSubDialog.RightClickCustomization);
            dialog.RightClick.TimeSensitive = true;
            dialog.RightClick.DurationText = "700";
            dialog.EndSubDialog(false);
            Assert.Equal(11, dialog.Working.ShortcutMenu);
            Assert.Equal(250, dialog.Working.ShortcutMenuDuration);

            dialog.BeginSubDialog(OptionsSubDialog.RightClickCustomization);
            dialog.RightClick.TimeSensitive = true;
            dialog.RightClick.DurationText = "700";
            dialog.EndSubDialog(true);
            Assert.Equal(250, model.Settings.ShortcutMenuDuration);
            Assert.True(dialog.Apply(), dialog.Notice);
            Assert.Equal(700, model.Settings.ShortcutMenuDuration);
            Assert.Equal(27, model.Settings.ShortcutMenu);
        }

        [Fact]
        public void TheShortcutMenuDuration_IsTheVariable_AndKeptInTheSettingsFile()
        {
            MainViewModel model = Model();

            Assert.Equal("250", model.Session == null ? "250" : Variable(model, "SHORTCUTMENUDURATION"));
            model = ModelWithRoom();
            Assert.Equal("250", Variable(model, "SHORTCUTMENUDURATION"));

            model.Execute("SHORTCUTMENUDURATION");
            model.Execute("600");

            Assert.Equal(600, model.Settings.ShortcutMenuDuration);
            model.Settings.Save(model.SettingsPath);
            Assert.Equal(600, GlobalSettings.Load(model.SettingsPath).ShortcutMenuDuration);
            Assert.Throws<ArgumentOutOfRangeException>(() => new GlobalSettings().ShortcutMenuDuration = 99);
            Assert.Throws<ArgumentOutOfRangeException>(() => new GlobalSettings().ShortcutMenuDuration = 10001);
        }

        [Fact]
        public void TheInsertionScaleLists_AreTheUnitsOfINSUNITSDEFSOURCEAndTARGET()
        {
            MainViewModel model = ModelWithRoom();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("User Preferences");
            GlobalSettingRow source = Row(dialog, "User Preferences", "Source content units");
            GlobalSettingRow target = Row(dialog, "User Preferences", "Target drawing units");

            Assert.Equal("Inches", source.Value);
            Assert.Equal("Inches", target.Value);
            Assert.Equal("Unitless", source.Options.First());
            Assert.Contains("Millimetres", source.Options);

            source.Value = "Millimetres";
            target.Value = "Metres";
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.Equal("4", Variable(model, "INSUNITSDEFSOURCE"));
            Assert.Equal("6", Variable(model, "INSUNITSDEFTARGET"));
            GlobalSettingsViewModel again = model.CreateGlobalSettings("User Preferences");
            Assert.Equal("Millimetres", Row(again, "User Preferences", "Source content units").Value);
        }

        [Fact]
        public void TheCoordinatePriorityRadios_AreOSNAPCOORD_AndAreKeptNowOnThisMachine()
        {
            MainViewModel model = ModelWithRoom();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("User Preferences");
            GlobalSettingRow priority = Row(dialog, "User Preferences", "Coordinate data entry");
            Assert.True(Radio(priority, "Keyboard entry except scripts").IsOn);

            Radio(priority, "Running object snap").IsOn = true;
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.Equal("0", Variable(model, "OSNAPCOORD"));
            Assert.Equal("0", model.Settings.SavedVariables["OSNAPCOORD"]);

            model.Execute("OSNAPCOORD");
            model.Execute("1");
            Assert.Equal("1", model.Settings.SavedVariables["OSNAPCOORD"]);
        }

        [Fact]
        public void AssociativeDimensioning_IsTheDrawingsDIMASSOC_HeldUntilApply_AndGreyWithNoDrawing()
        {
            GlobalSettingRow none = Row(
                Model().CreateGlobalSettings("User Preferences"),
                "User Preferences",
                "Make new dimensions associative"
            );
            Assert.False(none.IsEnabled);
            Assert.True(none.InDrawing);

            MainViewModel model = ModelWithRoom();
            Assert.Equal("2", Variable(model, "DIMASSOC"));
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("User Preferences");
            GlobalSettingRow row = Row(dialog, "User Preferences", "Make new dimensions associative");
            Assert.True(row.IsOn);

            row.IsOn = false;
            Assert.Equal("2", Variable(model, "DIMASSOC"));
            Assert.True(dialog.Apply(), dialog.Notice);
            Assert.Equal("1", Variable(model, "DIMASSOC"));
            Assert.False(
                Row(
                    model.CreateGlobalSettings("User Preferences"),
                    "User Preferences",
                    "Make new dimensions associative"
                ).IsOn
            );
        }

        [Fact]
        public void UndoRedoCombine_AreTheDrawingsUndoControlSettings_AppliedWithApply()
        {
            MainViewModel model = ModelWithRoom();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("User Preferences");
            GlobalSettingRow zoom = Row(dialog, "User Preferences", "Combine zoom and pan commands");
            GlobalSettingRow layer = Row(dialog, "User Preferences", "Combine layer property change");
            Assert.False(zoom.IsOn);
            Assert.False(layer.IsOn);
            int before = int.Parse(Variable(model, "UNDOCTL"), System.Globalization.CultureInfo.InvariantCulture);

            zoom.IsOn = true;
            layer.IsOn = true;
            Assert.Equal(
                before,
                int.Parse(Variable(model, "UNDOCTL"), System.Globalization.CultureInfo.InvariantCulture)
            );
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.Equal(
                before | 16 | 32,
                int.Parse(Variable(model, "UNDOCTL"), System.Globalization.CultureInfo.InvariantCulture)
            );
            GlobalSettingsViewModel again = model.CreateGlobalSettings("User Preferences");
            Assert.True(Row(again, "User Preferences", "Combine zoom and pan commands").IsOn);
            Assert.True(Row(again, "User Preferences", "Combine layer property change").IsOn);
        }

        [Fact]
        public void TheLineweightAndScaleListButtons_OpenTheirDialogsOverOptions_OffWithNoDrawing()
        {
            GlobalSettingsViewModel none = Model().CreateGlobalSettings("User Preferences");
            Assert.False(none.LineweightSettingsCommand.CanExecute(null));
            Assert.False(none.ScaleListCommand.CanExecute(null));

            MainViewModel model = ModelWithRoom();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("User Preferences");
            LineweightSettingsViewModel lineweights = null;
            ScaleListEditViewModel scales = null;
            Func<LineweightSettingsViewModel, bool> mainLineweights = d => false;
            model.ShowLineweightSettings = mainLineweights;
            dialog.ShowLineweightSettings = d =>
            {
                lineweights = d;
                return false;
            };
            dialog.ShowScaleList = d =>
            {
                scales = d;
                return false;
            };
            Assert.True(dialog.LineweightSettingsCommand.CanExecute(null));

            dialog.LineweightSettingsCommand.Execute(null);
            dialog.ScaleListCommand.Execute(null);

            Assert.NotNull(lineweights);
            Assert.NotNull(scales);
            Assert.Same(mainLineweights, model.ShowLineweightSettings);
        }

        [Fact]
        public void TheLineweightAndScaleListButtons_FeedNoCommandToARunningOne()
        {
            MainViewModel model = ModelWithRoom();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("User Preferences");
            int asked = 0;
            dialog.ShowLineweightSettings = d =>
            {
                asked++;
                return false;
            };
            dialog.ShowScaleList = d =>
            {
                asked++;
                return false;
            };
            model.StartCommand("LINE");
            string prompt = model.Session.Prompt.Text;
            int before = model.History.Count;

            dialog.LineweightSettingsCommand.Execute(null);
            dialog.ScaleListCommand.Execute(null);

            Assert.Equal(2, asked);
            Assert.True(model.IsCommandRunning);
            Assert.Equal("LINE", model.Session.Current.Name);
            Assert.Equal(prompt, model.Session.Prompt.Text);
            Assert.DoesNotContain(model.History.Skip(before), l =>
                l.Contains("*Cancel*") || l.Contains("LWEIGHT") || l.Contains("SCALELISTEDIT")
            );
        }

        [Fact]
        public void TheLineweightAndScaleListButtons_ThroughOPTIONS_WriteNoCancelAndStartNoCommand()
        {
            MainViewModel model = ModelWithRoom();
            int asked = 0;
            model.SettingsRequested += (s, category) =>
            {
                GlobalSettingsViewModel dialog = model.CreateGlobalSettings(category);
                dialog.ShowLineweightSettings = d =>
                {
                    asked++;
                    return false;
                };
                dialog.ShowScaleList = d =>
                {
                    asked++;
                    return false;
                };
                dialog.LineweightSettingsCommand.Execute(null);
                dialog.ScaleListCommand.Execute(null);
            };
            int before = model.History.Count;

            model.Execute("OPTIONS");

            Assert.Equal(2, asked);
            Assert.False(model.IsCommandRunning);
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*") || l.Contains("LWEIGHT"));
        }

        [Fact]
        public void OKOfTheScaleListDialogOverOptions_WritesTheListAsOneUndoStep_WithNoCommand()
        {
            MainViewModel model = ModelWithRoom();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("User Preferences");
            string[] names = CadCommands.ScaleNames(model.Document.Database).ToArray();
            Assert.True(names.Length > 2);
            dialog.ShowScaleList = d =>
            {
                d.Scales.Move(0, 1);
                d.Ok();
                return true;
            };

            dialog.ScaleListCommand.Execute(null);

            string[] now = CadCommands.ScaleNames(model.Document.Database).ToArray();
            Assert.Equal(names[1], now[0]);
            Assert.Equal(names[0], now[1]);
            Assert.False(model.IsCommandRunning);
            Assert.Equal("SCALELISTEDIT", model.Document.NextUndo.Name);
        }

        [Fact]
        public void TheHyperlinkBox_IsHYPERLINKOPTIONS_AndTurnsTheTipAndTheMenuOff()
        {
            MainViewModel model = ModelWithRoom();
            Assert.True(model.ShowsHyperlinks);
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("User Preferences");
            GlobalSettingRow row = Row(
                dialog,
                "User Preferences",
                "Display hyperlink cursor, tooltip, and shortcut menu"
            );
            Assert.True(row.IsOn);

            row.IsOn = false;
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.False(model.ShowsHyperlinks);
            Assert.Equal("0", Variable(model, "HYPERLINKOPTIONS"));
            Assert.Null(model.HyperlinkTooltip(model.Document.Database.ModelSpace.Cast<DxfEntity>().First().Handle));

            model.Execute("HYPERLINKOPTIONS");
            model.Execute("1");
            Assert.True(model.ShowsHyperlinks);
        }

        [Fact]
        public void FieldUpdateSettings_AreFIELDEVALBits_HeldUntilApply_AndGivenBackByCancel()
        {
            MainViewModel model = ModelWithRoom();
            Assert.Equal("31", Variable(model, "FIELDEVAL"));
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("User Preferences");

            dialog.BeginSubDialog(OptionsSubDialog.FieldUpdateSettings);
            FieldUpdateViewModel fields = dialog.FieldUpdate;
            Assert.True(fields.IsAvailable);
            Assert.True(fields.OnOpen && fields.OnSave && fields.OnPlot && fields.OnTransmit && fields.OnRegen);
            fields.OnTransmit = false;
            fields.OnRegen = false;
            dialog.EndSubDialog(false);

            // Cancel: nothing was typed before, so nothing is held now.
            Assert.Equal("31", Variable(model, "FIELDEVAL"));
            Assert.True(dialog.Apply(), dialog.Notice);
            Assert.Equal("31", Variable(model, "FIELDEVAL"));

            dialog.BeginSubDialog(OptionsSubDialog.FieldUpdateSettings);
            dialog.FieldUpdate.OnTransmit = false;
            dialog.FieldUpdate.OnRegen = false;
            dialog.FieldUpdate.OnOpen = false;
            dialog.EndSubDialog(true);
            Assert.Equal("31", Variable(model, "FIELDEVAL"));
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.Equal(
                (31 & ~8 & ~16 & ~1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                Variable(model, "FIELDEVAL")
            );
        }

        [Fact]
        public void FieldUpdateSettings_AreGreyWithNoDrawing()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("User Preferences");

            dialog.BeginSubDialog(OptionsSubDialog.FieldUpdateSettings);

            Assert.False(dialog.FieldUpdate.IsAvailable);
        }

        [Fact]
        public void TheFieldsBackgroundBox_IsFIELDDISPLAY()
        {
            MainViewModel model = ModelWithRoom();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("User Preferences");
            GlobalSettingRow row = Row(dialog, "User Preferences", "Display background of fields");
            Assert.True(row.IsOn);

            row.IsOn = false;
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.Equal("0", Variable(model, "FIELDDISPLAY"));
            Assert.False(model.Document.FieldDisplay);
        }

        // ---- Drafting

        [Fact]
        public void TheAutoSnapBoxes_AreTheBitsOfAUTOSNAP_ThatTheSnapsFollowOnApply()
        {
            MainViewModel model = ModelWithRoom();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Drafting");
            Assert.Equal("63", Variable(model, "AUTOSNAP"));
            Assert.True(Row(dialog, "Drafting", "Marker").IsOn);
            Assert.True(Row(dialog, "Drafting", "Magnet").IsOn);
            Assert.True(Row(dialog, "Drafting", "Display AutoSnap tooltip").IsOn);
            Assert.True(Row(dialog, "Drafting", "Display AutoTrack tooltip").IsOn);

            Row(dialog, "Drafting", "Marker").IsOn = false;
            Row(dialog, "Drafting", "Magnet").IsOn = false;
            Row(dialog, "Drafting", "Display AutoSnap tooltip").IsOn = false;
            Row(dialog, "Drafting", "Display AutoTrack tooltip").IsOn = false;
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.Equal("24", Variable(model, "AUTOSNAP"));
            Assert.False(model.Snap.ShowsMarker);
            Assert.False(model.Snap.Magnet);
            Assert.False(model.Snap.ShowsSnapTip);
            Assert.False(model.Snap.ShowsTrackingTip);
        }

        [Fact]
        public void TheDraftingSliders_RunOverTheirVariablesRanges()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Drafting");
            GlobalSettingRow marker = Row(dialog, "Drafting", "AutoSnap Marker Size");
            GlobalSettingRow aperture = Row(dialog, "Drafting", "Aperture");

            Assert.True(marker.IsSlider);
            Assert.Equal(1, marker.Minimum);
            Assert.Equal(20, marker.Maximum);
            Assert.Equal("5", marker.Value);
            Assert.True(aperture.IsSlider);
            Assert.Equal(1, aperture.Minimum);
            Assert.Equal(50, aperture.Maximum);
            Assert.Equal("10", aperture.Value);

            marker.Value = "12";
            Assert.False(marker.HasError);
            Assert.Equal("12", dialog.Working.SavedVariables["AUTOSNAPSIZE"]);

            marker.Value = "21";
            Assert.True(marker.HasError);
            Assert.Equal("12", dialog.Working.SavedVariables["AUTOSNAPSIZE"]);
        }

        [Fact]
        public void TheObjectSnapOptions_AreTheDrawingsOSOPTIONS_HeldUntilApply()
        {
            MainViewModel model = ModelWithRoom();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Drafting");
            int before = int.Parse(Variable(model, "OSOPTIONS"), System.Globalization.CultureInfo.InvariantCulture);
            GlobalSettingRow hatch = Row(dialog, "Drafting", "Ignore hatch objects");
            GlobalSettingRow extension = Row(dialog, "Drafting", "Ignore dimension extension lines");
            Assert.Equal((before & 1) != 0, hatch.IsOn);
            Assert.Equal((before & 4) != 0, extension.IsOn);

            hatch.IsOn = !hatch.IsOn;
            extension.IsOn = !extension.IsOn;
            Assert.Equal(
                before.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Variable(model, "OSOPTIONS")
            );
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.Equal(
                before ^ 1 ^ 4,
                int.Parse(Variable(model, "OSOPTIONS"), System.Globalization.CultureInfo.InvariantCulture)
            );
            Assert.False(Row(dialog, "Drafting", "Ignore negative Z object snaps for Dynamic UCS").IsEnabled);
            Assert.False(Row(dialog, "Drafting", "Replace Z value with current elevation").IsEnabled);
        }

        [Fact]
        public void TheAutoTrackBoxes_AreTheBitsOfTRACKPATH_AClearBitShowingTheVector()
        {
            MainViewModel model = ModelWithRoom();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Drafting");
            Assert.Equal("0", Variable(model, "TRACKPATH"));
            GlobalSettingRow polar = Row(dialog, "Drafting", "Display polar tracking vector");
            GlobalSettingRow full = Row(dialog, "Drafting", "Display full-screen tracking vector");
            Assert.True(polar.IsOn);
            Assert.True(full.IsOn);

            polar.IsOn = false;
            Assert.Equal("2", dialog.Working.SavedVariables["TRACKPATH"]);
            full.IsOn = false;
            Assert.Equal("3", dialog.Working.SavedVariables["TRACKPATH"]);
            polar.IsOn = true;
            Assert.Equal("1", dialog.Working.SavedVariables["TRACKPATH"]);
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.Equal("1", Variable(model, "TRACKPATH"));
        }

        [Fact]
        public void AlignmentPointAcquisition_IsPOLARMODEsEight_AndTheSnapsFollowIt()
        {
            MainViewModel model = ModelWithRoom();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Drafting");
            GlobalSettingRow acquisition = Row(dialog, "Drafting", "Alignment point acquisition");
            Assert.True(Radio(acquisition, "Automatic").IsOn);
            Assert.False(model.Snap.AcquiresWithShift);

            Radio(acquisition, "Shift to acquire").IsOn = true;
            Assert.False(model.Snap.AcquiresWithShift);
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.True(model.Snap.AcquiresWithShift);
            Assert.Equal(8, model.Settings.PolarMode & 8);
        }

        // ---- Selection

        [Fact]
        public void TheSelectionModesBoxes_AreThePICKVariables_WithShiftToAddMeaningPICKADDZero()
        {
            MainViewModel model = ModelWithRoom();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Selection");
            Assert.Equal("2", Variable(model, "PICKADD"));
            Assert.True(Row(dialog, "Selection", "Noun/verb selection").IsOn);
            Assert.False(Row(dialog, "Selection", "Use Shift to add to selection").IsOn);
            Assert.True(Row(dialog, "Selection", "Object grouping").IsOn);
            Assert.False(Row(dialog, "Selection", "Associative Hatch").IsOn);
            Assert.True(Row(dialog, "Selection", "Implied windowing").IsOn);
            Assert.False(Row(dialog, "Selection", "Allow press and drag on object").IsOn);
            Assert.True(Row(dialog, "Selection", "Allow press and drag for Lasso").IsOn);

            Row(dialog, "Selection", "Noun/verb selection").IsOn = false;
            Row(dialog, "Selection", "Use Shift to add to selection").IsOn = true;
            Row(dialog, "Selection", "Associative Hatch").IsOn = true;
            Row(dialog, "Selection", "Object grouping").IsOn = false;
            Row(dialog, "Selection", "Allow press and drag on object").IsOn = true;
            Row(dialog, "Selection", "Allow press and drag for Lasso").IsOn = false;
            Row(dialog, "Selection", "Implied windowing").IsOn = false;
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.Equal("0", Variable(model, "PICKFIRST"));
            Assert.Equal("0", Variable(model, "PICKADD"));
            Assert.Equal("2", Variable(model, "PICKSTYLE"));
            Assert.Equal("2", Variable(model, "PICKAUTO"));
            Assert.Equal(0, model.Document.PickFirst);
            Assert.Equal(0, model.Document.PickAdd);
            Assert.Equal(2, model.Document.PickStyle);

            Row(model.CreateGlobalSettings("Selection"), "Selection", "Use Shift to add to selection").IsOn = false;
            GlobalSettingsViewModel back = model.CreateGlobalSettings("Selection");
            Row(back, "Selection", "Use Shift to add to selection").IsOn = false;
            Assert.Equal("2", back.Working.SavedVariables["PICKADD"]);
        }

        [Fact]
        public void TheWindowSelectionMethod_IsPICKDRAG_AndTheOldSelectByDraggingIsTheSameStore()
        {
            MainViewModel model = ModelWithRoom();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Selection");
            GlobalSettingRow method = Row(dialog, "Selection", "Window selection method");
            Assert.Equal("Both - Automatic detection", method.Value);
            Assert.Equal(
                new[] { "Click and click", "Press and drag", "Both - Automatic detection" },
                method.Options.ToArray()
            );
            Assert.False(dialog.Working.SelectByDragging);

            method.Value = "Press and drag";
            Assert.True(dialog.Working.SelectByDragging);
            Assert.Equal("1", dialog.Working.SavedVariables["PICKDRAG"]);
            Assert.True(dialog.Apply(), dialog.Notice);
            Assert.Equal("1", Variable(model, "PICKDRAG"));
            Assert.True(model.Settings.SelectByDragging);

            dialog.Row("Canvas and cursor", "Select by dragging").Value = "1";
            dialog.Row("Canvas and cursor", "Select by dragging").Value = "0";
            Assert.Equal("2", dialog.Working.SavedVariables["PICKDRAG"]);

            method.Value = "Click and click";
            Assert.True(dialog.Apply(), dialog.Notice);
            Assert.Equal("0", Variable(model, "PICKDRAG"));
            Assert.False(model.Settings.SelectByDragging);
        }

        [Fact]
        public void AnOldSettingsFile_WithSelectByDraggingOn_ReadsAsPICKDRAGOne_AndIsSavedWithoutTheFlag()
        {
            string path = Path.Combine(_folder.FullPath, "old.json");
            File.WriteAllText(path, "{\n  \"canvas\": {\n    \"selectByDragging\": true\n  }\n}\n");

            GlobalSettings read = GlobalSettings.Load(path);

            Assert.True(read.SelectByDragging);
            Assert.Equal(1, read.SavedWhole("PICKDRAG", 2));
            string saved = Path.Combine(_folder.FullPath, "new.json");
            read.Save(saved);
            string text = File.ReadAllText(saved);
            Assert.DoesNotContain("selectByDragging", text);
            Assert.Contains("\"PICKDRAG\": \"1\"", text);
            Assert.True(GlobalSettings.Load(saved).SelectByDragging);

            File.WriteAllText(path, "{\n  \"canvas\": {\n    \"selectByDragging\": false\n  }\n}\n");
            Assert.False(GlobalSettings.Load(path).SelectByDragging);
            Assert.Equal(2, GlobalSettings.Load(path).SavedWhole("PICKDRAG", 2));

            // A file that keeps PICKDRAG as well keeps its PICKDRAG.
            File.WriteAllText(
                path,
                "{\n  \"canvas\": {\n    \"selectByDragging\": true\n  },\n  \"support\": {\n    \"systemVariables\": {\n      \"PICKDRAG\": \"0\"\n    }\n  }\n}\n"
            );
            Assert.False(GlobalSettings.Load(path).SelectByDragging);
            Assert.Equal(0, GlobalSettings.Load(path).SavedWhole("PICKDRAG", 2));
        }

        [Fact]
        public void TheSelectionSliders_RunOverTheirVariablesRanges_AndTheLimitsAreNumbers()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Selection");
            GlobalSettingRow pickbox = Row(dialog, "Selection", "Pickbox");
            GlobalSettingRow grip = Row(dialog, "Selection", "Grip size");

            Assert.True(pickbox.IsSlider);
            Assert.Equal(0, pickbox.Minimum);
            Assert.Equal(50, pickbox.Maximum);
            Assert.True(grip.IsSlider);
            Assert.Equal(1, grip.Minimum);
            Assert.Equal("25000", Row(dialog, "Selection", "Object limit for Properties palette").Value);
            Assert.Equal("100", Row(dialog, "Selection", "Object selection limit for display of grips").Value);

            Row(dialog, "Selection", "Object limit for Properties palette").Value = "30000";
            Assert.Equal("30000", dialog.Working.SavedVariables["PROPOBJLIMIT"]);
            Row(dialog, "Selection", "Object limit for Properties palette").Value = "32768";
            Assert.True(Row(dialog, "Selection", "Object limit for Properties palette").HasError);
            Row(dialog, "Selection", "Object selection limit for display of grips").Value = "250";
            Assert.Equal("250", dialog.Working.SavedVariables["GRIPOBJLIMIT"]);
        }

        [Fact]
        public void TheGripsBoxes_AreTheGripVariablesAndTheMultifunctionalBits()
        {
            MainViewModel model = ModelWithRoom();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Selection");
            Assert.True(Row(dialog, "Selection", "Show grips").IsOn);
            Assert.False(Row(dialog, "Selection", "Show grips within blocks").IsOn);
            Assert.True(Row(dialog, "Selection", "Show grip tips").IsOn);
            Assert.True(Row(dialog, "Selection", "Show dynamic grip menu").IsOn);
            Assert.True(Row(dialog, "Selection", "Allow Ctrl+cycling behavior").IsOn);
            Assert.False(Row(dialog, "Selection", "Show single grip on groups").IsEnabled);
            Assert.False(Row(dialog, "Selection", "Show bounding box on groups").IsEnabled);

            Row(dialog, "Selection", "Show grips").IsOn = false;
            Row(dialog, "Selection", "Show grips within blocks").IsOn = true;
            Row(dialog, "Selection", "Show grip tips").IsOn = false;
            Row(dialog, "Selection", "Show dynamic grip menu").IsOn = false;
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.Equal("0", Variable(model, "GRIPS"));
            Assert.Equal("1", Variable(model, "GRIPBLOCK"));
            Assert.Equal("0", Variable(model, "GRIPTIPS"));
            Assert.Equal(1, model.Settings.GripMultifunctional);
        }

        [Fact]
        public void GripColors_WriteTheFourVariablesOnly_AndSettingsGripStaysTheColourDrawnForIndex150()
        {
            MainViewModel model = ModelWithRoom();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Selection");
            int gripRgb = dialog.Working.Grip;
            dialog.BeginSubDialog(OptionsSubDialog.GripColors);
            GripColorsViewModel colors = dialog.GripColors;

            Assert.Equal(new[] { 150, 11, 12, 251 }, colors.Items.Select(c => c.Index).ToArray());
            Assert.Equal(
                new[] { "Unselected grip color", "Hover grip color", "Selected grip color", "Grip contour color" },
                colors.Items.Select(c => c.Label).ToArray()
            );
            Assert.Equal(
                new[] { "Color 150", "Color 11", "Color 12", "Color 251" },
                colors.Items.Select(c => c.ColorName).ToArray()
            );
            Assert.Equal(gripRgb, colors.Unselected.Rgb);
            Assert.Equal(0xFF7F7F, colors.Hover.Rgb);
            Assert.Equal(0xF85149, colors.Selected.Rgb);
            Assert.Equal(0x5A5A5A, colors.Contour.Rgb);

            colors.Unselected.ColorName = "Green";
            colors.Hover.Index = 40;
            colors.Selected.ColorName = "Color 7";
            colors.Contour.PickIndex = current => 9;
            colors.Contour.ColorName = GripColorItem.SelectColor;
            dialog.EndSubDialog(true);

            Assert.Equal(gripRgb, dialog.Working.Grip);
            Assert.True(dialog.Apply(), dialog.Notice);
            Assert.Equal("3", Variable(model, "GRIPCOLOR"));
            Assert.Equal("40", Variable(model, "GRIPHOVER"));
            Assert.Equal("7", Variable(model, "GRIPHOT"));
            Assert.Equal("9", Variable(model, "GRIPCONTOUR"));
            Assert.Equal(3, model.Document.GripColor);
            Assert.Throws<ArgumentOutOfRangeException>(() => colors.Hover.Index = 256);
            Assert.Equal(
                new[] { "Red", "Yellow", "Green", "Cyan", "Blue", "Magenta", "White", GripColorItem.SelectColor },
                colors.Unselected.ColorOptions.ToArray()
            );
        }

        [Fact]
        public void CancelOfGripColors_GivesBackTheFourVariables_AKeyNeverKeptIsNotKeptNow()
        {
            MainViewModel model = ModelWithRoom();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Selection");
            dialog.Working.SavedVariables["GRIPHOVER"] = "13";

            dialog.BeginSubDialog(OptionsSubDialog.GripColors);
            dialog.GripColors.Unselected.Index = 2;
            dialog.GripColors.Hover.Index = 4;
            dialog.GripColors.Selected.Index = 5;
            dialog.GripColors.Contour.Index = 6;
            Assert.Equal(4, dialog.Working.SavedWhole("GRIPHOVER", 11));
            dialog.EndSubDialog(false);

            Assert.False(dialog.Working.SavedVariables.ContainsKey("GRIPCOLOR"));
            Assert.False(dialog.Working.SavedVariables.ContainsKey("GRIPHOT"));
            Assert.False(dialog.Working.SavedVariables.ContainsKey("GRIPCONTOUR"));
            Assert.Equal("13", dialog.Working.SavedVariables["GRIPHOVER"]);
        }

        // ---- What reaches the canvas, the palette and the window at once

        private CadWorkspace Workspace(out MainViewModel model)
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            var workspace = new CadWorkspace { DataContext = model };
            workspace.Measure(new Size(1600, 960));
            workspace.Arrange(new Rect(0, 0, 1600, 960));
            workspace.UpdateLayout();
            model.ApplySettings(new GlobalSettings { ShowMissingShxDialog = false });
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            return workspace;
        }

        private static void Type(MainViewModel model, string variable, string value)
        {
            model.Execute(variable);
            model.Execute(value);
        }

        [Fact]
        public void TheSelectionVariables_TypedOnTheCommandLine_ReachTheCanvasAtOnce()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadWorkspace workspace = Workspace(out MainViewModel model);
                CadCanvas canvas = workspace.CanvasView;
                Assert.False(canvas.SelectByDragging);
                Assert.True(canvas.LassoSelection);
                Assert.True(canvas.ImpliedWindow);
                Assert.False(canvas.DragOnObject);

                Type(model, "PICKDRAG", "1");
                Assert.True(canvas.SelectByDragging);

                Type(model, "PICKDRAG", "0");
                Assert.False(canvas.SelectByDragging);
                Assert.False(canvas.LassoSelection);

                Type(model, "PICKDRAG", "2");
                Assert.True(canvas.LassoSelection);

                Type(model, "PICKAUTO", "0");
                Assert.False(canvas.LassoSelection);
                Assert.False(canvas.ImpliedWindow);
                Assert.False(canvas.DragOnObject);

                Type(model, "PICKAUTO", "7");
                Assert.True(canvas.LassoSelection);
                Assert.True(canvas.ImpliedWindow);
                Assert.True(canvas.DragOnObject);
            });
        }

        [Fact]
        public void TheDraftingAndPreferenceVariables_TypedOnTheCommandLine_ReachTheCanvasAtOnce()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadWorkspace workspace = Workspace(out MainViewModel model);
                CadCanvas canvas = workspace.CanvasView;
                Assert.False(canvas.ApertureBox);
                Assert.Equal(5, canvas.MarkerSize);
                Assert.Equal(0, canvas.TrackPath);
                Assert.True(canvas.DoubleClickEdit);
                Assert.Equal(250, canvas.ShortcutMenuDuration);

                Type(model, "APBOX", "1");
                Type(model, "AUTOSNAPSIZE", "12");
                Type(model, "TRACKPATH", "3");
                Type(model, "DBLCLKEDIT", "0");
                Type(model, "SHORTCUTMENUDURATION", "500");

                Assert.True(canvas.ApertureBox);
                Assert.Equal(12, canvas.MarkerSize);
                Assert.Equal(3, canvas.TrackPath);
                Assert.False(canvas.DoubleClickEdit);
                Assert.Equal(500, canvas.ShortcutMenuDuration);
            });
        }

        [Fact]
        public void TheDialogsApply_ReachTheCanvasAtOnce()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadWorkspace workspace = Workspace(out MainViewModel model);
                CadCanvas canvas = workspace.CanvasView;
                GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Selection");
                Row(dialog, "Selection", "Window selection method").Value = "Press and drag";
                Row(dialog, "Selection", "Implied windowing").IsOn = false;
                dialog.BeginSubDialog(OptionsSubDialog.GripColors);
                dialog.GripColors.Unselected.ColorName = "Red";
                dialog.EndSubDialog(true);
                Assert.True(dialog.Apply(), dialog.Notice);

                Assert.True(canvas.SelectByDragging);
                Assert.False(canvas.ImpliedWindow);
                Assert.Equal(0xFF0000, canvas.Options.GripColor);
            });
        }

        [Fact]
        public void TheShortcutMenuDuration_IsTheThresholdTheCanvasUses_NotAFixedQuarterSecond()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadWorkspace workspace = Workspace(out MainViewModel model);
                CadCanvas canvas = workspace.CanvasView;
                canvas.Measure(new Size(800, 600));
                canvas.Arrange(new Rect(0, 0, 800, 600));
                canvas.RenderNow();
                int asked = 0;
                canvas.ShortcutMenuRequested += (s, e) => asked++;
                model.Execute("SHORTCUTMENU");
                model.Execute("27");
                model.Execute("SHORTCUTMENUDURATION");
                model.Execute("600");
                Point at = CanvasMouseTests.At(canvas, 2000, 2200);

                // Held 300 milliseconds, a quarter of a second and more, is still a quick click for a duration of 600: Enter.
                RightClick(canvas, at, 300);
                Assert.Equal(0, asked);
                // The Enter repeated the last command, which asks for a value: leave it.
                model.Escape();

                RightClick(canvas, at, 700);
                Assert.Equal(1, asked);
            });
        }

        private static void RightClick(CadCanvas canvas, Point at, int held)
        {
            canvas.Pointer = _ => at;
            CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, at);
            canvas.RaiseEvent(
                new MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 1000, MouseButton.Right)
                {
                    RoutedEvent = UIElement.MouseDownEvent,
                }
            );
            canvas.RaiseEvent(
                new MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 1000 + held, MouseButton.Right)
                {
                    RoutedEvent = UIElement.MouseUpEvent,
                }
            );
        }

        [Fact]
        public void ADoubleClickEditsTheObject_OnlyWhileDBLCLKEDITIsOn()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadWorkspace workspace = Workspace(out MainViewModel model);
                CadCanvas canvas = workspace.CanvasView;
                canvas.Measure(new Size(800, 600));
                canvas.Arrange(new Rect(0, 0, 800, 600));
                canvas.RenderNow();
                int edited = 0;
                canvas.ObjectDoubleClicked += (s, e) => edited++;
                Point onTheLine = CanvasMouseTests.At(canvas, 1000, 0);

                CanvasViewportDoubleClickTests.DoubleClick(canvas, onTheLine);
                Assert.Equal(1, edited);

                Type(model, "DBLCLKEDIT", "0");
                model.ClearSelection();
                CanvasViewportDoubleClickTests.DoubleClick(canvas, onTheLine);
                Assert.Equal(1, edited);

                Type(model, "DBLCLKEDIT", "1");
                model.ClearSelection();
                CanvasViewportDoubleClickTests.DoubleClick(canvas, onTheLine);
                Assert.Equal(2, edited);
            });
        }

        [Fact]
        public void WithImpliedWindowingOff_AClickOnNothingStartsNoWindowAtSelectObjects_ButStillStartsOneAtTheCommandPrompt()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadWorkspace workspace = Workspace(out MainViewModel model);
                CadCanvas canvas = workspace.CanvasView;
                canvas.Measure(new Size(800, 600));
                canvas.Arrange(new Rect(0, 0, 800, 600));
                canvas.RenderNow();
                Point nothing = CanvasMouseTests.At(canvas, 3000, 1900);

                // PICKAUTO's 1 is AutoCAD's implied windowing at "Select objects:"; at the Command prompt a window starts whatever it says.
                Type(model, "PICKAUTO", "4");
                CanvasMouseTests.Click(canvas, nothing);
                Assert.True(model.Session.IsWindowing);
                model.Escape();
                model.ClearSelection();

                model.StartCommand("ERASE");
                Assert.True(model.IsCommandRunning);
                CanvasMouseTests.Click(canvas, nothing);
                Assert.False(model.Session.IsWindowing);
                model.Escape();

                Type(model, "PICKAUTO", "5");
                model.StartCommand("ERASE");
                CanvasMouseTests.Click(canvas, nothing);
                Assert.True(model.Session.IsWindowing);
            });
        }

        [Fact]
        public void ASingleEdgeSsget_ClickedOnNothing_EndsWithNilAtOnceAndOpensNoRubberBand()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadWorkspace workspace = Workspace(out MainViewModel model);
                CadCanvas canvas = workspace.CanvasView;
                canvas.Measure(new Size(800, 600));
                canvas.Arrange(new Rect(0, 0, 800, 600));
                canvas.RenderNow();
                Point nothing = CanvasMouseTests.At(canvas, 3000, 1900);

                // AutoCAD 2021 (fp3 a11, G6): ":E:S" gives nil at a pick on nothing, where ":S" starts a window (G5)
                model.Execute("(setq s (ssget \":E:S\"))");
                Assert.True(model.IsCommandRunning);
                CanvasMouseTests.Click(canvas, nothing);

                Assert.False(model.IsCommandRunning);
                Assert.False(model.Session.IsWindowing);

                model.Execute("(setq s (ssget \":S\"))");
                CanvasMouseTests.Click(canvas, nothing);

                Assert.True(model.IsCommandRunning);
                Assert.True(model.Session.IsWindowing);
                model.Escape();
            });
        }

        [Fact]
        public void AnEdgeSsget_ClickedOnNothing_SaysZeroFoundAndAsksAgain_AndOpensNoRubberBand()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadWorkspace workspace = Workspace(out MainViewModel model);
                CadCanvas canvas = workspace.CanvasView;
                canvas.Measure(new Size(800, 600));
                canvas.Arrange(new Rect(0, 0, 800, 600));
                canvas.RenderNow();
                Point nothing = CanvasMouseTests.At(canvas, 3000, 1900);

                // AutoCAD 2021 (ms1 m2, m2d): ":E" at a pick on nothing says "0 found" and asks again, with no window
                model.Execute("(setq s (ssget \":E\"))");
                Assert.True(model.IsCommandRunning);
                CanvasMouseTests.Click(canvas, nothing);

                Assert.True(model.IsCommandRunning);
                Assert.False(model.Session.IsWindowing);
                Assert.Equal("0 found", model.Session.History.Last().Trim());

                CanvasMouseTests.Click(canvas, nothing);
                Assert.True(model.IsCommandRunning);
                Assert.False(model.Session.IsWindowing);
                model.Escape();
            });
        }

        [Fact]
        public void APressAndDragOnNothingDrawsALasso_OnlyWhilePICKDRAGIsTwoAndPICKAUTOsFourIsOn()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadWorkspace workspace = Workspace(out MainViewModel model);
                CadCanvas canvas = workspace.CanvasView;
                canvas.Measure(new Size(800, 600));
                canvas.Arrange(new Rect(0, 0, 800, 600));
                canvas.RenderNow();
                Point[] loop =
                {
                    CanvasMouseTests.At(canvas, 1500, 900),
                    CanvasMouseTests.At(canvas, 2500, 900),
                    CanvasMouseTests.At(canvas, 2500, 2100),
                    CanvasMouseTests.At(canvas, 1500, 2100),
                    CanvasMouseTests.At(canvas, 1500, 900),
                };

                DragAround(canvas, loop);
                Assert.NotEmpty(model.Document.Selection.Handles);
                model.ClearSelection();

                Type(model, "PICKDRAG", "0");
                DragAround(canvas, loop);
                Assert.Empty(model.Document.Selection.Handles);
                model.Escape();

                Type(model, "PICKDRAG", "2");
                Type(model, "PICKAUTO", "1");
                DragAround(canvas, loop);
                Assert.Empty(model.Document.Selection.Handles);
                model.Escape();

                Type(model, "PICKAUTO", "5");
                DragAround(canvas, loop);
                Assert.NotEmpty(model.Document.Selection.Handles);
            });
        }

        private static void DragAround(CadCanvas canvas, Point[] path)
        {
            CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, path[0]);
            CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, path[0]);

            // Held past AutoCAD's half second: with PICKDRAG 2 a press let go sooner is the first click of a box (C66).
            for (int i = 1; i < path.Length; i++)
            {
                CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, path[i], time: 600);
            }

            CanvasMouseTests.Mouse(canvas, UIElement.MouseUpEvent, path[path.Length - 1], time: 700);
        }

        [Fact]
        public void ThePropertiesPalette_ShowsTheCountAndNoRowsForASelectionOverPROPOBJLIMIT()
        {
            MainViewModel model = ModelWithRoom();
            string none = string.Join("|", model.SelectionKinds);
            model.Document.Selection.Set(
                model.Document.Database.ModelSpace.Cast<DxfEntity>().Select(e => e.Handle).ToList()
            );
            string all = string.Join("|", model.SelectionKinds);
            int count = model.Document.Selection.Handles.Count;
            Assert.True(count >= 2);
            Assert.NotEqual(none, all);
            Assert.Contains("All (", all);

            Type(model, "PROPOBJLIMIT", (count - 1).ToString(System.Globalization.CultureInfo.InvariantCulture));

            // Over the limit: the count, the limit, and no row at all (not the rows of nothing selected, which set the defaults of
            // new objects), the objects not looked over.
            Assert.Equal(
                new[] { count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " objects selected" },
                model.SelectionKinds.ToArray()
            );
            Assert.Empty(model.PropertyGroups);
            Assert.Contains("PROPOBJLIMIT", model.PropertiesBanner);

            Type(model, "PROPOBJLIMIT", "0");
            Assert.Equal(all, string.Join("|", model.SelectionKinds));
            Assert.DoesNotContain("PROPOBJLIMIT", model.PropertiesBanner ?? string.Empty);

            Type(model, "PROPOBJLIMIT", count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(all, string.Join("|", model.SelectionKinds));
        }

        [Fact]
        public void TheObjectLimitOfOptions_ReachesTheDrawingPaletteOnApply()
        {
            MainViewModel model = ModelWithRoom();
            model.Document.Selection.Set(
                model.Document.Database.ModelSpace.Cast<DxfEntity>().Select(e => e.Handle).ToList()
            );
            string all = string.Join("|", model.SelectionKinds);
            int count = model.Document.Selection.Handles.Count;
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Selection");

            Row(dialog, "Selection", "Object limit for Properties palette").Value = (count - 1).ToString(
                System.Globalization.CultureInfo.InvariantCulture
            );
            Assert.Equal(all, string.Join("|", model.SelectionKinds));
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.Empty(model.PropertyGroups);
            Assert.Contains("PROPOBJLIMIT", model.PropertiesBanner);
        }

        [Fact]
        public void TheGripVariables_TypedOnTheCommandLine_ReachTheCanvasAtOnce()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadWorkspace workspace = Workspace(out MainViewModel model);
                CadCanvas canvas = workspace.CanvasView;
                int grip = canvas.Options.GripColor;

                Type(model, "GRIPCOLOR", "1");
                Assert.Equal(0xFF0000, canvas.Options.GripColor);
                Assert.NotEqual(grip, canvas.Options.GripColor);

                Type(model, "GRIPHOT", "5");
                Assert.Equal(0x0000FF, canvas.Options.GripHotColor);
            });
        }

        [Fact]
        public void TheNewVariables_AreKeptOnThisMachine_AndASessionStartsWithThem()
        {
            MainViewModel model = ModelWithRoom();
            Type(model, "APBOX", "1");
            Type(model, "TRACKPATH", "2");
            Type(model, "PROPOBJLIMIT", "500");

            GlobalSettings saved = GlobalSettings.Load(model.SettingsPath);
            Assert.Equal(1, saved.SavedWhole("APBOX", 0));
            Assert.Equal(2, saved.SavedWhole("TRACKPATH", 0));
            Assert.Equal(500, saved.SavedWhole("PROPOBJLIMIT", 25000));

            MainViewModel next = Model(saved);
            Assert.True(next.Open(_folder.Write("again.dxf", TestFiles.Room(out _, out _))));
            Assert.Equal("1", Variable(next, "APBOX"));
            Assert.Equal("2", Variable(next, "TRACKPATH"));
            Assert.Equal("500", Variable(next, "PROPOBJLIMIT"));
            Assert.Equal("5", Variable(next, "AUTOSNAPSIZE"));
            Assert.Equal("1", Variable(next, "DBLCLKEDIT"));
        }
    }
}
