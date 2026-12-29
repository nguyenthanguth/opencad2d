using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Workspaces, the arrangement of the window under a name, as AutoCAD 2021's Workspace Switching: WORKSPACE, -WSSAVE,
    /// WSCURRENT, WSAUTOSAVE, RIBBONSTATE and MENUBAR. No window is shown: a palette's window is given a handle only.
    /// </summary>
    public sealed class WorkspaceCommandTests
    {
        private const string Drafting = "Drafting & Annotation";

        private static void With(Action<CommandLineHost> test, string json = null) =>
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var host = new CommandLineHost(json: json))
                {
                    try
                    {
                        test(host);
                    }
                    finally
                    {
                        ToolPalettesWindow.ClosePalette();
                        DesignCenterWindow.ClosePalette();
                        ExternalReferencesWindow.ClosePalette();
                        SheetSetManagerWindow.ClosePalette();
                        BlocksPaletteWindow.ClosePalette();
                        host.Model.CloseLayerManager();
                        host.Workspace.DataContext = null;
                    }
                }
            });

        private static string Get(CommandLineHost host, string variable)
        {
            host.Run("(getvar \"" + variable + "\")");
            return host.Model.History.Last().Trim('"');
        }

        private static void Save(CommandLineHost host, string name)
        {
            host.Run("-WSSAVE");
            host.Run(name);
        }

        private static void Pick(CommandLineHost host, string name) =>
            host.Run("(setvar \"WSCURRENT\" \"" + name + "\")");

        [Fact]
        public void TheVariables_StartAsAutoCADsAndRibbonStateFollowsTheRibbon() =>
            With(host =>
            {
                Assert.Equal(Drafting, Get(host, "WSCURRENT"));
                Assert.Equal("0", Get(host, "WSAUTOSAVE"));
                Assert.Equal("1", Get(host, "RIBBONSTATE"));
                Assert.Equal("0", Get(host, "MENUBAR"));

                host.Run("RIBBONCLOSE");
                Assert.Equal("0", Get(host, "RIBBONSTATE"));

                host.Run("(setvar \"MENUBAR\" 1)");
                Assert.Equal("1", Get(host, "MENUBAR"));
                Assert.Contains("\"menuBar\": 1", File.ReadAllText(Saved(host)));
            });

        private static string Saved(CommandLineHost host)
        {
            host.Model.Settings.Save(host.SettingsFile);
            return host.SettingsFile;
        }

        [Fact]
        public void AnUnknownWorkspaceAndASecondMenuBarValueAreRefused() =>
            With(host =>
            {
                host.Run("SETVAR");
                host.Run("WSCURRENT");
                host.Run("nosuch");
                Assert.Contains("Cannot set WSCURRENT to that value.", host.Model.History);
                Assert.Equal(Drafting, Get(host, "WSCURRENT"));

                host.Run("SETVAR");
                host.Run("MENUBAR");
                host.Run("2");
                Assert.Contains("Requires 0 or 1 only.", host.Model.History);
                host.Model.CancelRunningCommand();
                Assert.Equal("0", Get(host, "MENUBAR"));
            });

        [Fact]
        public void PickingAWorkspaceBringsItsArrangementBack() =>
            With(host =>
            {
                host.Run("RIBBONCLOSE");
                host.Run("PROPERTIESCLOSE");
                host.Run("TOOLPALETTES");
                host.Workspace.DockPalette("ToolPalettes", "Left");
                host.Lay();
                Save(host, "Detailing, two screens".Replace(",", " -"));
                Assert.Equal("Detailing - two screens", Get(host, "WSCURRENT"));

                Pick(host, Drafting);

                Assert.True(host.Model.IsRibbonShown);
                Assert.True(host.Model.IsPropertiesPanelShown);
                Assert.Null(host.Workspace.PaletteWhere("ToolPalettes"));
                Assert.Equal("Right", host.Workspace.PaletteWhere("Properties"));

                Pick(host, "detailing - TWO screens");

                Assert.Equal("Detailing - two screens", Get(host, "WSCURRENT"));
                Assert.False(host.Model.IsRibbonShown);
                Assert.False(host.Model.IsPropertiesPanelShown);
                Assert.Equal("Left", host.Workspace.PaletteWhere("ToolPalettes"));
            });

        [Fact]
        public void TheWorkspaceCommandAsksAsAutoCAD() =>
            With(host =>
            {
                host.Run("WORKSPACE");
                Assert.Equal(
                    "Enter workspace option [setCurrent/SAveas/Edit/Rename/Delete/SEttings/?] <setCurrent>:",
                    host.Model.Prompt.TrimEnd()
                );
                host.Run("SA");
                Assert.Equal("Save Workspace as <" + Drafting + ">:", host.Model.Prompt.TrimEnd());
                host.Run("Checking");
                Assert.Equal("Checking", Get(host, "WSCURRENT"));

                host.Run("WORKSPACE");
                host.Run("?");
                Assert.Contains("Checking", host.Model.History);
                Assert.Contains(Drafting, host.Model.History);
                host.Model.CancelRunningCommand();

                host.Run("WORKSPACE");
                host.Run("C");
                Assert.Equal(
                    "Enter name of workspace to make current [?] <" + Drafting + ">:",
                    host.Model.Prompt.TrimEnd()
                );
                host.Run("nosuch");
                Assert.Contains("Workspace \"nosuch\" does not exist.", host.Model.History);
                host.Model.CancelRunningCommand();

                host.Run("WORKSPACE");
                host.Run("R");
                Assert.Equal("Enter workspace to rename [?] <Checking>:", host.Model.Prompt.TrimEnd());
                host.Run("Checking");
                Assert.Equal("Enter new workspace name <Checking>:", host.Model.Prompt.TrimEnd());
                host.Run("Looking");
                Assert.Contains("Workspace \"Checking\" renamed to \"Looking\".", host.Model.History);
                Assert.Equal("Looking", Get(host, "WSCURRENT"));

                host.Run("WORKSPACE");
                host.Run("R");
                host.Run(Drafting);
                Assert.Contains("Workspace \"" + Drafting + "\" is write protected.", host.Model.History);
                host.Model.CancelRunningCommand();

                host.Run("WORKSPACE");
                host.Run("D");
                Assert.Equal("Enter workspace to delete [?]:", host.Model.Prompt.TrimEnd());
                host.Run("Looking");
                Assert.StartsWith("Do you really want to delete the workspace \"Looking\"", host.Model.Prompt);
                host.Run("Y");
                Assert.Contains("Workspace \"Looking\" deleted.", host.Model.History);
                Assert.Equal(string.Empty, Get(host, "WSCURRENT"));
            });

        [Fact]
        public void ANameWithACharacterAutoCADRefusesIsNotTaken() =>
            With(host =>
            {
                Save(host, "a/b");
                Assert.Contains(host.Model.History, l => l.StartsWith("\"a/b\" is an invalid workspace name."));
                host.Model.CancelRunningCommand();
                Assert.Equal(Drafting, Get(host, "WSCURRENT"));
            });

        [Fact]
        public void WithoutAutomaticallySaveTheWorkspaceKeepsWhatWasSaved_WithItTheWorkspaceFollows() =>
            With(host =>
            {
                Save(host, "Plain");
                host.Run("RIBBONCLOSE");
                Pick(host, "Plain");
                Assert.True(host.Model.IsRibbonShown);

                host.Run("(setvar \"WSAUTOSAVE\" 1)");
                host.Run("RIBBONCLOSE");
                Pick(host, Drafting);
                Assert.True(host.Model.IsRibbonShown);
                Pick(host, "Plain");
                Assert.False(host.Model.IsRibbonShown);
            });

        [Fact]
        public void CleanScreenKeepsItsHiddenThings_AndASaveKeepsWhatWasShownBeforeIt() =>
            With(host =>
            {
                host.Model.IsFileListShown = true;
                host.Run("CLEANSCREENON");
                Save(host, "Full");
                host.Run("CLEANSCREENOFF");
                host.Run("RIBBONCLOSE");
                host.Run("PROPERTIESCLOSE");
                Save(host, "Bare");

                host.Run("CLEANSCREENON");
                Pick(host, "Full");
                Assert.True(host.Model.IsCleanScreen);
                Assert.False(host.Model.IsRibbonShown);
                Assert.False(host.Model.IsPropertiesPanelShown);
                host.Run("CLEANSCREENOFF");
                Assert.True(host.Model.IsRibbonShown);
                Assert.True(host.Model.IsPropertiesPanelShown);
                Assert.True(host.Model.IsFileListShown);
            });

        [Fact]
        public void HidePalettesStaysOn_AndShowPalettesShowsTheNewWorkspaces() =>
            With(host =>
            {
                host.Run("TOOLPALETTES");
                Save(host, "Tools");
                Pick(host, Drafting);

                host.Run("HIDEPALETTES");
                Pick(host, "Tools");
                Assert.Equal("Tools", Get(host, "WSCURRENT"));
                Assert.Null(host.Workspace.PaletteWhere("Properties"));
                Assert.False(host.Model.IsCommandLineShown);
                host.Run("SHOWPALETTES");
                Assert.Equal("Float", host.Workspace.PaletteWhere("ToolPalettes"));
                Assert.Equal("Right", host.Workspace.PaletteWhere("Properties"));
                Assert.True(host.Model.IsCommandLineShown);
            });

        [Fact]
        public void ARunningCommandGoesOn_AndNothingIsUndone() =>
            With(host =>
            {
                host.Run("RIBBONCLOSE");
                Save(host, "Bare");
                Pick(host, Drafting);
                Assert.True(host.Model.IsRibbonShown);
                host.Run("LINE");
                host.Run("0,0");
                string prompt = host.Model.Prompt;
                CadUndoStep last = host.Model.Document.LastStep;

                host.Run("'SETVAR");
                host.Run("WSCURRENT");
                host.Run("Bare");

                Assert.False(host.Model.IsRibbonShown);
                Assert.Equal(prompt, host.Model.Prompt);
                Assert.Same(last, host.Model.Document.LastStep);
            });

        [Fact]
        public void TheWindowOpensAsItWasLeft()
        {
            string json = null;
            With(host =>
            {
                host.Run("RIBBONCLOSE");
                host.Run("PROPERTIESCLOSE");
                host.Run("TOOLPALETTES");
                json = File.ReadAllText(Saved(host));
            });

            With(
                host =>
                {
                    Assert.False(host.Model.IsRibbonShown);
                    Assert.False(host.Model.IsPropertiesPanelShown);
                    Assert.Equal("Float", host.Workspace.PaletteWhere("ToolPalettes"));
                },
                json
            );
        }
    }
}
