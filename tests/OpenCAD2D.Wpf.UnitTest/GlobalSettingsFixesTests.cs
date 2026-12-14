using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Global settings fixes (u56d): removing a custom shortcut drops it from the registry and Reset to AutoCAD defaults
    /// (U56-02), changing a colour row's hex value notifies NamedColour (U56-11), and Snap to check boxes carry their snap
    /// name as CheckBox Content and automation name (U56-12).
    /// </summary>
    public sealed class GlobalSettingsFixesTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel MakeModel() =>
            new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };

        [Fact]
        public void RemovingACustomAliasOrKey_DropsItFromTheRegistryAndReopenedPage_AndTypingItIsUnknown()
        {
            MainViewModel model = MakeModel();
            model.NewDrawing();

            GlobalSettingsViewModel add = model.CreateGlobalSettings("Shortcuts");
            ShortcutRowViewModel lineAdd = add.Shortcuts.Single(r => r.Command == "LINE");
            lineAdd.Aliases = "L, MYLINE";
            lineAdd.Keys = "Ctrl+Shift+L";
            Assert.True(add.Ok());
            Assert.True(model.Session.Registry.Shortcuts.Aliases.ContainsKey("MYLINE"));
            Assert.True(model.Session.Registry.Shortcuts.Keys.ContainsKey("Ctrl+Shift+L"));

            GlobalSettingsViewModel remove = model.CreateGlobalSettings("Shortcuts");
            ShortcutRowViewModel lineRemove = remove.Shortcuts.Single(r => r.Command == "LINE");
            lineRemove.Aliases = "L";
            lineRemove.Keys = string.Empty;
            Assert.True(remove.Ok());

            Assert.False(model.Settings.Aliases.ContainsKey("MYLINE"));
            Assert.False(model.Settings.Keys.ContainsKey("Ctrl+Shift+L"));
            Assert.False(model.Session.Registry.Shortcuts.Aliases.ContainsKey("MYLINE"));
            Assert.False(model.Session.Registry.Shortcuts.Keys.ContainsKey("Ctrl+Shift+L"));
            Assert.Null(model.Session.Registry.Find("MYLINE"));
            Assert.False(model.RunKey("Ctrl+Shift+L"));

            int before = model.History.Count;
            model.Execute("MYLINE");
            Assert.False(model.IsCommandRunning);
            Assert.Contains(model.History.Skip(before), h =>
                h.IndexOf("Unknown command", StringComparison.OrdinalIgnoreCase) >= 0
            );

            GlobalSettingsViewModel reopened = model.CreateGlobalSettings("Shortcuts");
            ShortcutRowViewModel lineReopened = reopened.Shortcuts.Single(r => r.Command == "LINE");
            Assert.Equal("L", lineReopened.Aliases);
            Assert.Equal(string.Empty, lineReopened.Keys);

            Assert.True(reopened.Ok());
            Assert.False(model.Settings.Aliases.ContainsKey("MYLINE"));
            Assert.False(model.Settings.Keys.ContainsKey("Ctrl+Shift+L"));
            Assert.False(GlobalSettings.Load(model.SettingsPath).Aliases.ContainsKey("MYLINE"));
            Assert.False(GlobalSettings.Load(model.SettingsPath).Keys.ContainsKey("Ctrl+Shift+L"));
        }

        [Fact]
        public void ResetToAutoCadDefaults_DropsCustomAliasAndKey_SoLineListsLAlone()
        {
            MainViewModel model = MakeModel();
            model.NewDrawing();

            GlobalSettingsViewModel add = model.CreateGlobalSettings("Shortcuts");
            ShortcutRowViewModel lineAdd = add.Shortcuts.Single(r => r.Command == "LINE");
            lineAdd.Aliases = "L, MYLINE";
            lineAdd.Keys = "Ctrl+Shift+L";
            Assert.True(add.Ok());

            GlobalSettingsViewModel reset = model.CreateGlobalSettings("Shortcuts");
            reset.ResetShortcutsCommand.Execute(null);
            ShortcutRowViewModel lineReset = reset.Shortcuts.Single(r => r.Command == "LINE");
            Assert.Equal("L", lineReset.Aliases);
            Assert.Equal(string.Empty, lineReset.Keys);

            Assert.True(reset.Ok());
            Assert.False(model.Settings.Aliases.ContainsKey("MYLINE"));
            Assert.False(model.Settings.Keys.ContainsKey("Ctrl+Shift+L"));
            Assert.False(model.Session.Registry.Shortcuts.Aliases.ContainsKey("MYLINE"));
            Assert.False(model.Session.Registry.Shortcuts.Keys.ContainsKey("Ctrl+Shift+L"));
            Assert.False(GlobalSettings.Load(model.SettingsPath).Aliases.ContainsKey("MYLINE"));
        }

        [Fact]
        public void APluginAliasAddedStraightToTheRegistry_SurvivesSettingsOkAndReset()
        {
            MainViewModel model = MakeModel();
            model.NewDrawing();

            CadCommandRegistry registry = model.Session.Registry;
            registry.Add(new CadCommand("PLUGCMD", _ => Enumerable.Empty<CadPrompt>()));
            registry.Shortcuts = new CadShortcuts(
                registry.Shortcuts.Aliases.Concat(new[] { new KeyValuePair<string, string>("PLG1", "PLUGCMD") }),
                registry.Shortcuts.Keys
            );

            GlobalSettingsViewModel add = model.CreateGlobalSettings("Shortcuts");
            add.Shortcuts.Single(r => r.Command == "LINE").Aliases = "L, MYLINE";
            Assert.True(add.Ok());

            Assert.Equal("PLUGCMD", registry.Shortcuts.Aliases["PLG1"]);
            Assert.Equal("LINE", registry.Shortcuts.Aliases["MYLINE"]);

            GlobalSettingsViewModel reset = model.CreateGlobalSettings("Shortcuts");
            reset.ResetShortcutsCommand.Execute(null);
            Assert.Equal("L", reset.Shortcuts.Single(r => r.Command == "LINE").Aliases);
            Assert.Equal("PLG1", reset.Shortcuts.Single(r => r.Command == "PLUGCMD").Aliases);

            Assert.True(reset.Ok());
            Assert.Equal("PLUGCMD", registry.Shortcuts.Aliases["PLG1"]);
            Assert.False(registry.Shortcuts.Aliases.ContainsKey("MYLINE"));

            model.ApplySettings(new GlobalSettings());
            Assert.Equal("PLUGCMD", registry.Shortcuts.Aliases["PLG1"]);
        }

        [Fact]
        public void ACustomAliasLoadedFromSettingsBeforeNewDrawing_IsDroppedOnRemoveAndReset()
        {
            string path = Path.Combine(_folder.FullPath, "settings.json");
            var saved = new GlobalSettings();
            saved.SetShortcuts(
                saved.Aliases.Concat(new[] { new KeyValuePair<string, string>("MYLINE", "LINE") }),
                saved.Keys.Concat(new[] { new KeyValuePair<string, string>("Ctrl+Shift+L", "LINE") })
            );
            saved.Save(path);

            var model = new MainViewModel { SettingsPath = path };
            model.ApplySettings(GlobalSettings.Load(path));

            // Reset with no drawing open yet drops MYLINE and Ctrl+Shift+L.
            GlobalSettingsViewModel beforeDrawing = model.CreateGlobalSettings("Shortcuts");
            beforeDrawing.ResetShortcutsCommand.Execute(null);
            Assert.Equal("L", beforeDrawing.Shortcuts.Single(r => r.Command == "LINE").Aliases);
            Assert.Equal(string.Empty, beforeDrawing.Shortcuts.Single(r => r.Command == "LINE").Keys);

            // Opening a drawing loads MYLINE, and removing it drops it from that drawing's registry.
            model.NewDrawing();
            Assert.True(model.Session.Registry.Shortcuts.Aliases.ContainsKey("MYLINE"));
            Assert.True(model.Session.Registry.Shortcuts.Keys.ContainsKey("Ctrl+Shift+L"));

            GlobalSettingsViewModel remove = model.CreateGlobalSettings("Shortcuts");
            ShortcutRowViewModel line = remove.Shortcuts.Single(r => r.Command == "LINE");
            line.Aliases = "L";
            line.Keys = string.Empty;
            Assert.True(remove.Ok());

            Assert.False(model.Session.Registry.Shortcuts.Aliases.ContainsKey("MYLINE"));
            Assert.False(model.Session.Registry.Shortcuts.Keys.ContainsKey("Ctrl+Shift+L"));
            Assert.False(GlobalSettings.Load(path).Aliases.ContainsKey("MYLINE"));
        }

        [Fact]
        public void ChangingAColourRowValue_RaisesNamedColour_AndUpdatesTheNamedColourCombo()
        {
            MainViewModel model = MakeModel();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Appearance");
            GlobalSettingRow row = dialog.Row("Appearance", "Canvas background");

            Assert.Equal("#000000", row.Value);
            Assert.Equal("Black #000000", row.NamedColour);

            var raised = new List<string>();
            row.PropertyChanged += (s, e) => raised.Add(e.PropertyName);

            row.Value = "#FFFFFF";
            Assert.Contains(nameof(GlobalSettingRow.NamedColour), raised);
            Assert.Equal("White #FFFFFF", row.NamedColour);

            raised.Clear();
            row.Value = "#123456";
            Assert.Contains(nameof(GlobalSettingRow.NamedColour), raised);
            Assert.Equal("Custom #123456", row.NamedColour);

            PythonWindowKit.OnWindowThread(() =>
            {
                // The colour rows of the window are on the OpenCAD2D tab (the canvas colours are in Drawing Window Colors now).
                GlobalSettingsViewModel uiDialog = MakeModel().CreateGlobalSettings("OpenCAD2D");
                GlobalSettingRow bg = uiDialog.Row("Appearance", "Visible lines on dark");
                var window = new GlobalSettingsWindow(uiDialog);
                FrameworkElement body = window.Body;
                window.Content = null;
                body.DataContext = uiDialog;
                PythonWindowKit.Layout(body, 840, 600);

                ComboBox combo = PythonWindowKit
                    .Descendants(body)
                    .OfType<ComboBox>()
                    .First(c => c.DataContext == bg && c.Visibility == Visibility.Visible);
                Assert.Equal("White #FFFFFF", combo.SelectedItem);

                bg.Value = "#000000";
                Assert.Equal("Black #000000", combo.SelectedItem);

                window.Close();
            });
        }

        [Fact]
        public void TheSnapCheckBoxesOfDraftingSettings_AreNamedAfterTheirSnap_ForAutomation()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                DraftingSettingsViewModel dialog = MakeModel()
                    .CreateDraftingSettings(DraftingSettingsViewModel.ObjectSnapTab);
                string[] expected = dialog.Modes.Select(m => m.Name).ToArray();
                Assert.Equal(14, expected.Length);

                var window = new DraftingSettingsWindow(dialog);
                var body = (FrameworkElement)window.Content;
                window.Content = null;
                body.DataContext = dialog;
                PythonWindowKit.Layout(body, window.Width, window.Height);

                List<CheckBox> boxes = PythonWindowKit
                    .Descendants(body)
                    .OfType<CheckBox>()
                    .Where(b => b.DataContext is SnapModeRowViewModel)
                    .ToList();

                Assert.Equal(expected.Length, boxes.Count);
                Assert.Equal(expected, boxes.Select(b => new CheckBoxAutomationPeer(b).GetName()).ToArray());

                window.Close();
            });
        }
    }
}
