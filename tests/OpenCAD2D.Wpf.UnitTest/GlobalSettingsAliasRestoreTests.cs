using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Removing a user override of a window or plugin shortcut restores the alias or key it replaced in every open drawing
    /// and in new ones (fix3/u56d review finding 1).
    /// </summary>
    public sealed class GlobalSettingsAliasRestoreTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel MakeModel() =>
            new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };

        private static string Without(IEnumerable<string> items, string drop) =>
            string.Join(", ", items.Where(i => !string.Equals(i, drop, StringComparison.OrdinalIgnoreCase)));

        [Fact]
        public void RemovingAUserOverrideOfAWindowAlias_RestoresItInEveryOpenDrawingAndNewOnes()
        {
            MainViewModel model = MakeModel();
            model.NewDrawing();
            CadCommandRegistry first = model.Session.Registry;
            model.NewDrawing();
            CadCommandRegistry second = model.Session.Registry;

            Assert.Equal("DSETTINGS", first.Find("DS")?.Name);
            Assert.Equal("DSETTINGS", second.Find("DS")?.Name);

            // Override window alias DS (DSETTINGS -> DIST) via Global settings > Shortcuts.
            GlobalSettingsViewModel overrideDialog = model.CreateGlobalSettings("Shortcuts");
            ShortcutRowViewModel dsettingsRow = overrideDialog.Shortcuts.Single(r => r.Command == "DSETTINGS");
            ShortcutRowViewModel distRow = overrideDialog.Shortcuts.Single(r => r.Command == "DIST");
            Assert.Contains("DS", dsettingsRow.AliasList);
            dsettingsRow.Aliases = Without(dsettingsRow.AliasList, "DS");
            distRow.Aliases = distRow.Aliases + ", DS";
            Assert.True(overrideDialog.Ok());

            Assert.Equal("DIST", first.Shortcuts.Aliases["DS"]);
            Assert.Equal("DIST", second.Shortcuts.Aliases["DS"]);

            // A drawing opened while the override is active takes DS -> DIST too.
            model.NewDrawing();
            CadCommandRegistry third = model.Session.Registry;
            Assert.Equal("DIST", third.Shortcuts.Aliases["DS"]);

            // Remove the user alias DS from DIST without manually re-entering it on DSETTINGS.
            GlobalSettingsViewModel removeDialog = model.CreateGlobalSettings("Shortcuts");
            ShortcutRowViewModel distRemove = removeDialog.Shortcuts.Single(r => r.Command == "DIST");
            Assert.Contains("DS", distRemove.AliasList);
            distRemove.Aliases = Without(distRemove.AliasList, "DS");
            Assert.True(removeDialog.Ok());

            Assert.Equal("DSETTINGS", first.Shortcuts.Aliases["DS"]);
            Assert.Equal("DSETTINGS", second.Shortcuts.Aliases["DS"]);
            Assert.Equal("DSETTINGS", third.Shortcuts.Aliases["DS"]);
            Assert.Equal("DSETTINGS", first.Find("DS")?.Name);
            Assert.Equal("DSETTINGS", second.Find("DS")?.Name);
            Assert.Equal("DSETTINGS", third.Find("DS")?.Name);

            // A drawing opened afterwards and a reopened Shortcuts page also show DS -> DSETTINGS.
            model.NewDrawing();
            Assert.Equal("DSETTINGS", model.Session.Registry.Shortcuts.Aliases["DS"]);

            GlobalSettingsViewModel reopened = model.CreateGlobalSettings("Shortcuts");
            Assert.Contains("DS", reopened.Shortcuts.Single(r => r.Command == "DSETTINGS").AliasList);
            Assert.DoesNotContain("DS", reopened.Shortcuts.Single(r => r.Command == "DIST").AliasList);

            // A fresh session loading the saved settings also maps DS -> DSETTINGS.
            MainViewModel reloaded = MakeModel();
            reloaded.ApplySettings(GlobalSettings.Load(model.SettingsPath));
            reloaded.NewDrawing();
            Assert.Equal("DSETTINGS", reloaded.Session.Registry.Shortcuts.Aliases["DS"]);
        }

        [Fact]
        public void ResetToAutoCadDefaults_RestoresOverriddenWindowAndPluginAliases_AndPluginKey()
        {
            MainViewModel model = MakeModel();
            model.NewDrawing();
            CadCommandRegistry registry = model.Session.Registry;
            registry.Add(new CadCommand("PLUGCMD", _ => Enumerable.Empty<CadPrompt>()));
            registry.Shortcuts = new CadShortcuts(
                registry.Shortcuts.Aliases.Concat(new[] { new KeyValuePair<string, string>("PLG1", "PLUGCMD") }),
                registry.Shortcuts.Keys.Concat(new[] { new KeyValuePair<string, string>("Ctrl+Alt+P", "PLUGCMD") })
            );

            GlobalSettingsViewModel edit = model.CreateGlobalSettings("Shortcuts");
            ShortcutRowViewModel dsettings = edit.Shortcuts.Single(r => r.Command == "DSETTINGS");
            ShortcutRowViewModel dist = edit.Shortcuts.Single(r => r.Command == "DIST");
            ShortcutRowViewModel plugin = edit.Shortcuts.Single(r => r.Command == "PLUGCMD");
            ShortcutRowViewModel line = edit.Shortcuts.Single(r => r.Command == "LINE");
            dsettings.Aliases = Without(dsettings.AliasList, "DS");
            dist.Aliases = dist.Aliases + ", DS";
            plugin.Aliases = string.Empty;
            plugin.Keys = string.Empty;
            line.Aliases = "L, PLG1";
            line.Keys = "Ctrl+Alt+P";
            Assert.True(edit.Ok());

            Assert.Equal("DIST", registry.Shortcuts.Aliases["DS"]);
            Assert.Equal("LINE", registry.Shortcuts.Aliases["PLG1"]);
            Assert.Equal("LINE", registry.Shortcuts.Keys["Ctrl+Alt+P"]);

            GlobalSettingsViewModel reset = model.CreateGlobalSettings("Shortcuts");
            reset.ResetShortcutsCommand.Execute(null);
            Assert.Contains("DS", reset.Shortcuts.Single(r => r.Command == "DSETTINGS").AliasList);
            Assert.DoesNotContain("DS", reset.Shortcuts.Single(r => r.Command == "DIST").AliasList);
            Assert.Equal("PLG1", reset.Shortcuts.Single(r => r.Command == "PLUGCMD").Aliases);
            Assert.Equal("Ctrl+Alt+P", reset.Shortcuts.Single(r => r.Command == "PLUGCMD").Keys);
            Assert.Equal("L", reset.Shortcuts.Single(r => r.Command == "LINE").Aliases);
            Assert.Equal(string.Empty, reset.Shortcuts.Single(r => r.Command == "LINE").Keys);

            Assert.True(reset.Ok());
            Assert.Equal("DSETTINGS", registry.Shortcuts.Aliases["DS"]);
            Assert.Equal("PLUGCMD", registry.Shortcuts.Aliases["PLG1"]);
            Assert.Equal("PLUGCMD", registry.Shortcuts.Keys["Ctrl+Alt+P"]);
        }

        [Fact]
        public void ReassigningAnOverriddenAliasTwice_ThenRemovingIt_StillRestoresTheOriginalTarget()
        {
            MainViewModel model = MakeModel();
            model.NewDrawing();
            CadCommandRegistry registry = model.Session.Registry;

            // First override: DS -> DIST.
            GlobalSettingsViewModel first = model.CreateGlobalSettings("Shortcuts");
            ShortcutRowViewModel dsettings = first.Shortcuts.Single(r => r.Command == "DSETTINGS");
            ShortcutRowViewModel dist = first.Shortcuts.Single(r => r.Command == "DIST");
            dsettings.Aliases = Without(dsettings.AliasList, "DS");
            dist.Aliases = dist.Aliases + ", DS";
            Assert.True(first.Ok());
            Assert.Equal("DIST", registry.Shortcuts.Aliases["DS"]);

            // Second override: DS -> CIRCLE.
            GlobalSettingsViewModel second = model.CreateGlobalSettings("Shortcuts");
            ShortcutRowViewModel dist2 = second.Shortcuts.Single(r => r.Command == "DIST");
            ShortcutRowViewModel circle2 = second.Shortcuts.Single(r => r.Command == "CIRCLE");
            dist2.Aliases = Without(dist2.AliasList, "DS");
            circle2.Aliases = circle2.Aliases + ", DS";
            Assert.True(second.Ok());
            Assert.Equal("CIRCLE", registry.Shortcuts.Aliases["DS"]);

            // An unchanged OK pass keeps remembering DSETTINGS as the replaced target.
            GlobalSettingsViewModel unchanged = model.CreateGlobalSettings("Shortcuts");
            Assert.True(unchanged.Ok());
            Assert.Equal("CIRCLE", registry.Shortcuts.Aliases["DS"]);

            // Removing DS restores DSETTINGS.
            GlobalSettingsViewModel remove = model.CreateGlobalSettings("Shortcuts");
            ShortcutRowViewModel circleRemove = remove.Shortcuts.Single(r => r.Command == "CIRCLE");
            circleRemove.Aliases = Without(circleRemove.AliasList, "DS");
            Assert.True(remove.Ok());
            Assert.Equal("DSETTINGS", registry.Shortcuts.Aliases["DS"]);
        }

        [Fact]
        public void OverridingAWindowAliasLoadedFromSavedSettings_RestoresOnResetWithoutOpenDrawingAndOnRemoveAfterOpening()
        {
            string path = Path.Combine(_folder.FullPath, "settings.json");
            var saved = new GlobalSettings();
            saved.SetShortcuts(
                saved.Aliases.Concat(new[] { new KeyValuePair<string, string>("DS", "DIST") }),
                saved.Keys
            );
            saved.Save(path);

            var model = new MainViewModel { SettingsPath = path };
            model.ApplySettings(GlobalSettings.Load(path));

            // Reset with no drawing open yet still restores DS onto DSETTINGS.
            GlobalSettingsViewModel beforeDrawing = model.CreateGlobalSettings("Shortcuts");
            beforeDrawing.ResetShortcutsCommand.Execute(null);
            Assert.Contains("DS", beforeDrawing.Shortcuts.Single(r => r.Command == "DSETTINGS").AliasList);
            Assert.DoesNotContain("DS", beforeDrawing.Shortcuts.Single(r => r.Command == "DIST").AliasList);

            // Opening a drawing applies DS -> DIST, and removing DS restores DS -> DSETTINGS.
            model.NewDrawing();
            Assert.Equal("DIST", model.Session.Registry.Shortcuts.Aliases["DS"]);

            GlobalSettingsViewModel remove = model.CreateGlobalSettings("Shortcuts");
            ShortcutRowViewModel dist = remove.Shortcuts.Single(r => r.Command == "DIST");
            dist.Aliases = Without(dist.AliasList, "DS");
            Assert.True(remove.Ok());
            Assert.Equal("DSETTINGS", model.Session.Registry.Shortcuts.Aliases["DS"]);
        }

        [Fact]
        public void RemovingAnOverrideOfAnUnloadedToolsAliasOrKey_DropsItInsteadOfRestoringAMissingCommand()
        {
            MainViewModel model = MakeModel();
            model.NewDrawing();
            CadCommandRegistry registry = model.Session.Registry;
            registry.Add(new CadCommand("PYCMD", _ => Enumerable.Empty<CadPrompt>()));
            registry.Shortcuts = new CadShortcuts(
                registry.Shortcuts.Aliases.Concat(new[] { new KeyValuePair<string, string>("PLG1", "PYCMD") }),
                registry.Shortcuts.Keys.Concat(new[] { new KeyValuePair<string, string>("Ctrl+Alt+P", "PYCMD") })
            );

            // Override PLG1 and Ctrl+Alt+P onto LINE.
            GlobalSettingsViewModel edit = model.CreateGlobalSettings("Shortcuts");
            ShortcutRowViewModel tool = edit.Shortcuts.Single(r => r.Command == "PYCMD");
            ShortcutRowViewModel line = edit.Shortcuts.Single(r => r.Command == "LINE");
            tool.Aliases = string.Empty;
            tool.Keys = string.Empty;
            line.Aliases = "L, PLG1";
            line.Keys = "Ctrl+Alt+P";
            Assert.True(edit.Ok());
            Assert.Equal("LINE", registry.Shortcuts.Aliases["PLG1"]);
            Assert.Equal("LINE", registry.Shortcuts.Keys["Ctrl+Alt+P"]);

            // Unload the tool as PythonToolFiles.RemoveFrom does: remove the command, leaving the overridden alias/key
            // in place because their values no longer match PYCMD.
            registry.Remove("PYCMD");
            Assert.Null(registry.Find("PYCMD"));
            Assert.Equal("LINE", registry.Shortcuts.Aliases["PLG1"]);

            // Clearing the user override drops PLG1 and Ctrl+Alt+P rather than restoring them to the missing command.
            GlobalSettingsViewModel remove = model.CreateGlobalSettings("Shortcuts");
            ShortcutRowViewModel lineRemove = remove.Shortcuts.Single(r => r.Command == "LINE");
            lineRemove.Aliases = "L";
            lineRemove.Keys = string.Empty;
            Assert.True(remove.Ok());

            Assert.False(registry.Shortcuts.Aliases.ContainsKey("PLG1"));
            Assert.False(registry.Shortcuts.Keys.ContainsKey("Ctrl+Alt+P"));

            // Reopening the page does not list PYCMD, and a second OK does not persist PLG1 or Ctrl+Alt+P.
            GlobalSettingsViewModel second = model.CreateGlobalSettings("Shortcuts");
            Assert.DoesNotContain(second.Shortcuts, r => r.Command == "PYCMD");
            Assert.True(second.Ok());

            GlobalSettings saved = GlobalSettings.Load(model.SettingsPath);
            Assert.False(saved.Aliases.ContainsKey("PLG1"));
            Assert.False(saved.Keys.ContainsKey("Ctrl+Alt+P"));
        }
    }
}
