using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenCAD2D.Plugins;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The customization files of tools, partial CUIX files of AutoCAD's: CUILOAD, MENULOAD, CUIUNLOAD and MENUUNLOAD, what is
    /// loaded again at the next start, and what a .bundle brings. Their tabs and menus are drawn as a tool's ribbon is.
    /// </summary>
    public sealed partial class MainViewModel : ICadPartialMenus
    {
        private CadCustomizations _customizations;
        private Func<CustomizationsViewModel, bool> _showCustomizations;

        /// <summary>Gets or sets how the window shows Load/Unload Customizations, until it is closed; null where none does.</summary>
        internal Func<CustomizationsViewModel, bool> ShowCustomizations
        {
            get => _showCustomizations;
            set => _showCustomizations = value;
        }

        /// <summary>Gets the customization groups loaded in this window.</summary>
        internal CadCustomizations Customizations
        {
            get
            {
                if (_customizations == null)
                {
                    // A CUIX is trusted as a plugin's .dll is.
                    _customizations = new CadCustomizations(path =>
                        _plugins?.IsTrusted(path) == true || _loadSecurity.MayLoad(path)
                    );
                    _customizations.Changed += (s, e) => FlushToolRibbon();
                }

                return _customizations;
            }
        }

        // Application.LoadPartialMenu: a file loaded already is loaded, as the answer says.
        bool ICadPartialMenus.Load(string file)
        {
            CadCustomizationResult result = LoadTyped(file ?? string.Empty, _current?.Document);

            foreach (string line in result.Lines)
            {
                Say(line);
            }

            return result.Succeeded;
        }

        bool ICadPartialMenus.Unload(string nameOrFile)
        {
            CadCustomizationResult result = UnloadCustomization(nameOrFile ?? string.Empty);

            foreach (string line in result.Lines)
            {
                Say(line);
            }

            return result.Succeeded;
        }

        private void AddCustomizationCommands(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("CUILOAD", LoadCustomizationPrompts));
            registry.Add(new CadCommand("MENULOAD", LoadCustomizationPrompts));
            registry.Add(new CadCommand("CUIUNLOAD", UnloadCustomizationPrompts));
            registry.Add(new CadCommand("MENUUNLOAD", UnloadCustomizationPrompts));
        }

        // With FILEDIA 1 at the screen the dialog; a script, AutoLISP and FILEDIA 0 are asked on the command line.
        private IEnumerable<CadPrompt> LoadCustomizationPrompts(CadCommandContext c)
        {
            if (c.Session.FileDialogs && ShowCustomizations != null)
            {
                ShowCustomizations(new CustomizationsViewModel(this));
                yield break;
            }

            yield return CadPrompt
                .ForString(CadTexts.Get("ui.main.enter-name-of-customization-file-to"))
                .AllowingSpaces();
            string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;

            if (typed.Length > 0)
            {
                foreach (string line in LoadTyped(typed, c.Document).Lines)
                {
                    c.Write(line);
                }
            }
        }

        private IEnumerable<CadPrompt> UnloadCustomizationPrompts(CadCommandContext c)
        {
            if (c.Session.FileDialogs && ShowCustomizations != null)
            {
                ShowCustomizations(new CustomizationsViewModel(this));
                yield break;
            }

            yield return CadPrompt
                .ForString(CadTexts.Get("ui.main.enter-name-of-customization-group-to"))
                .AllowingSpaces();
            string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;

            if (typed.Length > 0)
            {
                foreach (string line in UnloadCustomization(typed).Lines)
                {
                    c.Write(line);
                }
            }
        }

        // A name as typed: a full path, else looked for on the support path, and in the current and the drawing's folder
        // where LEGACYCODESEARCH lets code be taken from there; ".cuix" where no extension is given. Null where none of
        // those folders has it: the file of the current folder is not taken.
        internal string FindCustomizationFile(string typed, CadDocument document)
        {
            try
            {
                string name = Path.GetExtension(typed).Length == 0 ? typed + ".cuix" : typed;

                if (Path.IsPathRooted(name))
                {
                    return name;
                }

                IEnumerable<string> folders = Settings.SupportSearchFolders.Select(
                    Environment.ExpandEnvironmentVariables
                );

                if (_loadSecurity.LegacyCodeSearch)
                {
                    folders = new[] { Environment.CurrentDirectory, document?.DrawingFolder }.Concat(folders);
                }

                string folder = folders.FirstOrDefault(f =>
                    !string.IsNullOrEmpty(f) && File.Exists(Path.Combine(f, name))
                );
                return folder == null ? null : Path.Combine(folder, name);
            }
            catch (ArgumentException)
            {
                return typed;
            }
        }

        // Loads the file a name points at, or says that there is none.
        private CadCustomizationResult LoadTyped(string typed, CadDocument document)
        {
            string path = FindCustomizationFile(typed, document);
            return path == null
                ? new CadCustomizationResult(
                    false,
                    new[] { CadTexts.Format("ui.main.customization-file-was-not-found", typed) }
                )
                : LoadCustomization(path);
        }

        /// <summary>Loads a customization file as CUILOAD does, and keeps it for the next start.</summary>
        internal CadCustomizationResult LoadCustomization(string path)
        {
            // The tab shown stays shown where a newer file takes its group's place.
            string shown = (_selectedTab as CadToolRibbonTab)?.View.Title;
            CadCustomizationResult result = Customizations.Load(path);

            if (result.Succeeded)
            {
                List<string> kept = Settings.CustomizationFiles.ToList();
                int at = kept.FindIndex(f => SamePathText(f, result.Replaced ?? result.Group.Path));
                kept.RemoveAll(f => SamePathText(f, result.Group.Path) || SamePathText(f, result.Replaced));
                kept.Insert(at < 0 || at > kept.Count ? kept.Count : at, result.Group.Path);
                // not translated: the reason a log of the settings gives
                ChangeSettings(s => s.CustomizationFiles = kept, "a customization file was loaded");

                if (shown != null && _selectedTab == null)
                {
                    CadToolRibbonTab again = _toolTabs.FirstOrDefault(t => t.View.Title == shown);

                    if (again != null)
                    {
                        SelectedTab = again;
                    }
                }
            }

            return result;
        }

        /// <summary>Unloads a group as CUIUNLOAD does; a file that was kept and could not be loaded is forgotten.</summary>
        internal CadCustomizationResult UnloadCustomization(string nameOrPath)
        {
            CadCustomizationResult result = Customizations.Unload(nameOrPath);
            string gone = result.Group?.Path;

            if (!result.Succeeded && Customizations.Find(nameOrPath) == null)
            {
                gone = Settings.CustomizationFiles.FirstOrDefault(f =>
                    SamePathText(f, nameOrPath)
                    || string.Equals(Path.GetFileName(f), nameOrPath, StringComparison.OrdinalIgnoreCase)
                );

                if (gone != null)
                {
                    result = new CadCustomizationResult(
                        true,
                        new[] { CadTexts.Format("ui.main.will-not-be-loaded-again", gone) }
                    );
                }
            }

            if (result.Succeeded)
            {
                ChangeSettings(
                    // not translated: the reason a log of the settings gives
                    s => s.CustomizationFiles = s.CustomizationFiles.Where(f => !SamePathText(f, gone)).ToList(),
                    "a customization file was unloaded" // not translated: the reason a log of the settings gives
                );
            }

            return result;
        }

        private static bool SamePathText(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Loads the files kept from the last run; only what cannot be loaded is told. One group has one kept file: a file
        /// whose group a tool loaded before this from another file, or that a later kept file takes the place of, is kept no
        /// more, so that CUIUNLOAD of the group leaves nothing to come back.
        /// </summary>
        internal void LoadKeptCustomizations()
        {
            var first = new HashSet<string>(
                Customizations.Groups.Where(g => g.Bundle == null).Select(g => g.Name),
                StringComparer.OrdinalIgnoreCase
            );

            foreach (string path in Settings.CustomizationFiles.ToList())
            {
                // Taken off while a question before it waited; or loaded already, by a tool as it started
                // (Application.LoadPartialMenu) or by a .bundle.
                if (
                    !Settings.CustomizationFiles.Any(f => SamePathText(f, path))
                    || Customizations.Groups.Any(g => SamePathText(g.Path, path))
                )
                {
                    continue;
                }

                CadCustomizationResult result = Customizations.Load(path, standing: first);
                string stale = result.Stands ? path : result.Replaced;

                if (stale != null)
                {
                    // not translated: the reason a log of the settings gives
                    ChangeSettings(
                        s => s.CustomizationFiles = s.CustomizationFiles.Where(f => !SamePathText(f, stale)).ToList(),
                        "a customization group had two files" // not translated: the reason a log of the settings gives
                    );
                }

                if (!result.Succeeded && !result.Stands)
                {
                    foreach (string line in result.Lines)
                    {
                        Say(line);
                    }
                }
            }
        }

        // A menu part of a .bundle: loaded with the bundle, not kept by itself.
        private CadPluginResult LoadBundleMenu(string path, string bundleFolder)
        {
            CadCustomizationResult result = Customizations.Load(path, bundleFolder);
            return new CadPluginResult(result.Succeeded, string.Join(" ", result.Lines), null, null);
        }

        /// <summary>Gets the group of a ribbon tab that CUILOAD brought, which Unload of its right-click menu takes off; null for another tab.</summary>
        internal CadCustomization UnloadableCustomizationOf(CadWorkspaceExtension tab)
        {
            object source = (tab as CadToolRibbonTab)?.View.Source;
            CadCustomization group = source == null ? null : CustomizationRibbon.GroupOf(source);
            return group?.Bundle == null ? group : null;
        }

        /// <summary>Unload of a tab's right-click menu.</summary>
        internal void UnloadCustomizationFromTab(CadCustomization group)
        {
            foreach (string line in UnloadCustomization(group.Name).Lines)
            {
                Say(line);
            }
        }

        /// <summary>Runs the macro of a button or a menu item of a customization file.</summary>
        internal void RunCustomizationMacro(string group, string macro)
        {
            if (_current != null)
            {
                RunPluginMacro(group, _current.Session.ExpandMacroConditions(macro), mayRepeat: true);
            }
        }
    }
}
