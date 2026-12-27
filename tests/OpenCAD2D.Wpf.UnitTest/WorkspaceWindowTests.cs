using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The gear and its menu, the two dialogs' models, a switch with no drawing, and walks at random.</summary>
    public sealed class WorkspaceWindowTests
    {
        private const string Drafting = "Drafting & Annotation";

        private static void With(Action<CommandLineHost> test) =>
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var host = new CommandLineHost())
                {
                    try
                    {
                        test(host);
                    }
                    finally
                    {
                        Close(host.Model, host.Workspace);
                    }
                }
            });

        private static void Close(MainViewModel model, CadWorkspace workspace)
        {
            ToolPalettesWindow.ClosePalette();
            DesignCenterWindow.ClosePalette();
            ExternalReferencesWindow.ClosePalette();
            SheetSetManagerWindow.ClosePalette();
            BlocksPaletteWindow.ClosePalette();
            model.CloseLayerManager();
            workspace.DataContext = null;
        }

        private static List<string> Headers(CommandLineHost host) =>
            host
                .Model.WorkspaceMenu()
                .Select(i => i.IsSeparator ? "-" : (i.IsChecked ? "*" : string.Empty) + i.Header)
                .ToList();

        [Fact]
        public void TheGearMenuListsTheWorkspaces_TheCurrentOneTicked() =>
            With(host =>
            {
                host.Model.SaveWorkspace("Checking");

                Assert.Equal(
                    new[]
                    {
                        Drafting,
                        "*Checking",
                        "-",
                        "Save Current As...",
                        "Workspace Settings...",
                        "Customize...",
                        "-",
                        "Display Workspace Label",
                    },
                    Headers(host)
                );
                ContextMenu menu = host.Workspace.BuildWorkspaceMenu();
                Assert.Equal(8, menu.Items.Count);

                host.Model.WorkspaceMenu().Last().Command.Execute(null);
                host.Lay();

                Assert.True(host.Model.IsWorkspaceLabelShown);
                Assert.Equal("Checking", host.Named<TextBlock>("WorkspaceLabel").Text);
                Assert.True(host.Named<TextBlock>("WorkspaceLabel").ActualWidth > 0);
                Assert.Equal("*Display Workspace Label", Headers(host).Last());
            });

        [Fact]
        public void TheGearIsAStatusBarItemOfCustomization() =>
            With(host =>
            {
                List<string> names = MainViewModel.StatusBarCustomizationItems.ToList();
                Assert.Equal(names.IndexOf("Annotation Scale") + 1, names.IndexOf("Workspace Switching"));
                Assert.True(host.Named<Button>("WorkspaceButton").IsVisible || host.Model.IsWorkspaceStatusShown);

                host.Model.SaveWorkspace("With");
                host.Model.StatusBarCustomizationMenu()
                    .Single(i => i.Header == "Workspace Switching")
                    .Command.Execute(null);
                Assert.False(host.Model.IsWorkspaceStatusShown);
                host.Model.SaveWorkspace("Without");

                host.Model.SwitchWorkspace("With");
                Assert.True(host.Model.IsWorkspaceStatusShown);
                host.Model.SwitchWorkspace("Without");
                Assert.False(host.Model.IsWorkspaceStatusShown);
            });

        [Fact]
        public void WorkspaceSettingsOrdersHidesRenamesAndDeletes_OnOk() =>
            With(host =>
            {
                host.Model.SaveWorkspace("One");
                host.Model.SaveWorkspace("Two");
                var dialog = new WorkspaceSettingsViewModel(host.Model);

                Assert.Equal(Drafting, dialog.Mine.Name);
                dialog.Selected = dialog.Rows[0];
                Assert.Equal("Reset", dialog.DeleteText);
                Assert.False(dialog.CanRename);
                Assert.False(dialog.CanMoveUp);

                dialog.Selected = dialog.Rows.Single(r => r.Name == "Two");
                dialog.MoveUp();
                Assert.False(dialog.Rename("one"));
                Assert.False(dialog.Rename("a:b"));
                Assert.True(dialog.Rename("Second"));
                dialog.Mine = dialog.Selected;
                dialog.Selected = dialog.Rows.Single(r => r.Name == "One");
                Assert.Equal("Delete", dialog.DeleteText);
                dialog.Delete();
                dialog.Rows[0].InMenu = false;
                dialog.AutoSave = true;

                Assert.Equal(3, host.Model.SavedWorkspaces.Count);
                dialog.Apply();

                Assert.Equal(new[] { Drafting, "Second" }, host.Model.SavedWorkspaces.Select(w => w.Name));
                Assert.Equal("Second", host.Model.CurrentWorkspace);
                Assert.Equal("Second", host.Model.MyWorkspace);
                Assert.True(host.Model.WorkspacesAutoSave);
                Assert.Equal("*Second", Headers(host)[0]);
                Assert.Equal("-", Headers(host)[1]);
            });

        [Fact]
        public void MyWorkspaceShowsTheNameOfTheRow_RenamedToo() =>
            With(host =>
            {
                host.Model.SaveWorkspace("One");
                var dialog = new WorkspaceSettingsViewModel(host.Model);
                var window = new WorkspaceSettingsWindow(dialog);
                FrameworkElement body = window.Body;
                window.Content = null;
                var frame = new Border
                {
                    Child = body,
                    DataContext = dialog,
                    Width = window.Width,
                };
                frame.Resources = window.Resources;

                List<string> Shown()
                {
                    frame.Measure(new Size(window.Width, 1000));
                    frame.Arrange(new Rect(frame.DesiredSize));
                    frame.UpdateLayout();
                    CommandLineHost.Pump();
                    return Texts(Descendants<ComboBox>(frame).Single()).ToList();
                }

                dialog.Mine = dialog.Rows[1];
                Assert.Contains("One", Shown());
                dialog.Selected = dialog.Rows[1];
                Assert.True(dialog.Rename("Second"));
                Assert.Contains("Second", Shown());
            });

        private static IEnumerable<T> Descendants<T>(DependencyObject root)
            where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);

                if (child is T found)
                {
                    yield return found;
                }

                foreach (T deeper in Descendants<T>(child))
                {
                    yield return deeper;
                }
            }
        }

        private static IEnumerable<string> Texts(DependencyObject root) =>
            Descendants<TextBlock>(root).Select(t => t.Text);

        [Fact]
        public void ResetPutsDraftingBack() =>
            With(host =>
            {
                host.Run("RIBBONCLOSE");
                host.Model.SaveWorkspace(Drafting);
                var dialog = new WorkspaceSettingsViewModel(host.Model);
                dialog.Selected = dialog.Rows[0];
                dialog.Delete();
                dialog.Apply();
                host.Lay();

                Assert.True(host.Model.IsRibbonShown);
                Assert.Null(host.Model.SavedWorkspaces[0].Arrangement);
            });

        [Fact]
        public void SaveWorkspaceStartsAtTheCurrentName_AndReplacesAName() =>
            With(host =>
            {
                var dialog = new SaveWorkspaceViewModel(host.Model);
                Assert.Equal(Drafting, dialog.Name);
                dialog.Name = " ";
                Assert.False(dialog.CanSave);
                dialog.Name = "Mine";
                dialog.Save();
                host.Run("RIBBONCLOSE");
                dialog = new SaveWorkspaceViewModel(host.Model) { Name = "mine" };
                dialog.Save();

                Assert.Equal(new[] { Drafting, "Mine" }, host.Model.SavedWorkspaces.Select(w => w.Name));
                Assert.False(host.Model.SavedWorkspaces[1].Arrangement.RibbonShown);
            });

        [Fact]
        public void WithAutomaticallySaveAPaletteOpenedAndDockedAndAStatusItemFollow() =>
            With(host =>
            {
                host.Model.SaveWorkspace("Follow");
                host.Run("(setvar \"WSAUTOSAVE\" 1)");
                host.Run("TOOLPALETTES");
                host.Workspace.DockPalette("ToolPalettes", "Left");
                host.Lay();

                GlobalSettings kept = host.Model.SavedWorkspaces[1].Arrangement;
                Assert.Equal(new[] { "ToolPalettes" }, kept.OpenPalettes);
                Assert.Equal("Left", kept.PaletteState("ToolPalettes").Dock);

                host.Model.StatusBarCustomizationMenu().Single(i => i.Header == "Lock").Command.Execute(null);
                Assert.Contains("Lock", host.Model.SavedWorkspaces[1].Arrangement.StatusBarItems);

                ToolPalettesWindow.ClosePalette();
                host.Lay();
                Assert.Empty(host.Model.SavedWorkspaces[1].Arrangement.OpenPalettes);
            });

        [Fact]
        public void TheLayerManagerIsOpenedDockedAndClosedByASwitch() =>
            With(host =>
            {
                host.Run("LAYER");
                host.Model.SetLayerManagerDock("Left");
                host.Lay();
                host.Model.SaveWorkspace("Layers");
                host.Model.SwitchWorkspace(Drafting);
                host.Lay();
                Assert.False(host.Model.IsLayerManagerShown);

                host.Model.SwitchWorkspace("Layers");
                host.Lay();
                Assert.True(host.Model.IsLayerManagerShown);
                Assert.True(host.Model.IsLayerManagerDocked);
                Assert.Equal(
                    System.Windows.Visibility.Visible,
                    host.Named<System.Windows.FrameworkElement>("LayerManagerDock").Visibility
                );
            });

        [Fact]
        public void WithNoDrawingTheSwitchWaitsWithThePalettesUntilOneIsShown() =>
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    var settings = new GlobalSettings();
                    var tools = new GlobalSettings();
                    tools.OpenPalettes = new[] { "ToolPalettes" };
                    tools.RibbonShown = false;
                    settings.PutWorkspace("Tools", tools);
                    string path = Path.Combine(folder.FullPath, "settings.json");
                    settings.Save(path);
                    var model = new MainViewModel { SettingsPath = path };
                    model.ApplySettings(GlobalSettings.Load(path));
                    var workspace = new CadWorkspace
                    {
                        ShowPaletteWindow = w => new WindowInteropHelper(w).EnsureHandle(),
                        DataContext = model,
                    };

                    try
                    {
                        Assert.True(model.SwitchWorkspace("Tools"));
                        CommandLineHost.Pump();
                        Assert.False(model.IsRibbonShown);
                        Assert.Null(workspace.PaletteWhere("ToolPalettes"));
                        Assert.Equal(new[] { "ToolPalettes" }, model.CaptureArrangement().OpenPalettes);

                        model.NewDrawing();
                        CommandLineHost.Pump();

                        Assert.Equal("Float", workspace.PaletteWhere("ToolPalettes"));
                    }
                    finally
                    {
                        Close(model, workspace);
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });

        [Fact]
        public void ASwitchShowsNoWindowOfAPaletteThatStaysOpenOrEndsDocked() =>
            With(host =>
            {
                host.Run("TOOLPALETTES");
                host.Model.SaveWorkspace("Floating");
                host.Workspace.DockPalette("ToolPalettes", "Left");
                host.Run("ADCENTER");
                host.Workspace.DockPalette("DesignCenter", "Right");
                host.Lay();
                host.Model.SaveWorkspace("Docked");
                host.Model.SwitchWorkspace(Drafting);
                host.Lay();
                var shown = new List<string>();
                host.Workspace.ShowPaletteWindow = w =>
                {
                    shown.Add(w.GetType().Name);
                    new WindowInteropHelper(w).EnsureHandle();
                };

                host.Model.SwitchWorkspace("Docked");
                host.Lay();
                Assert.Empty(shown);
                Assert.Equal("Left", host.Workspace.PaletteWhere("ToolPalettes"));
                Assert.Equal("Right", host.Workspace.PaletteWhere("DesignCenter"));
            });

        [Fact]
        public void APlaceOutsideTheScreensComesInside() =>
            With(host =>
            {
                var far = new GlobalSettings
                {
                    ToolPalettesWindow = new CadWindowPlacement(900000, 900000, 300, 400, false, 1.0),
                };
                far.OpenPalettes = new[] { "ToolPalettes" };
                host.Model.Settings.PutWorkspace("Far", far);

                Assert.True(host.Model.SwitchWorkspace("Far"));
                host.Lay();

                var window = System.Windows.Window.GetWindow(host.Workspace.PaletteFrame("ToolPalettes"));
                Assert.InRange(window.Left, -20000.0, 20000.0);
                Assert.InRange(window.Top, -20000.0, 20000.0);
            });

        [Fact]
        public void ASwitchLosesNothingHalfTypedInProperties() =>
            With(host =>
            {
                host.Model.SaveWorkspace("Same");
                var box = new TextBox();
                var holder = (Panel)host.Workspace.PaletteFrame("Properties").Body;
                holder.Children.Add(box);
                box.Text = "12.";

                host.Workspace.DockPalette("Properties", "Left");
                host.Lay();
                host.Model.SwitchWorkspace("Same");
                host.Lay();

                Assert.Equal("Right", host.Workspace.PaletteWhere("Properties"));
                Assert.Equal("12.", box.Text);
            });

        [Fact]
        public void ASwitchInTheBlockEditorStaysInIt() =>
            With(host =>
            {
                host.Model.SaveWorkspace("Editing");
                host.Run("RIBBONCLOSE");
                host.Run("-BEDIT");
                host.Run("Box");
                Assert.True(host.Model.IsBlockEditing);

                Assert.True(host.Model.SwitchWorkspace("Editing"));
                host.Lay();

                Assert.True(host.Model.IsRibbonShown);
                Assert.True(host.Model.IsBlockEditing);
            });

        // ---- Round 1

        private static System.Windows.Window WindowOf(CommandLineHost host, string name) =>
            System.Windows.Window.GetWindow(host.Workspace.PaletteFrame(name));

        private static void Move(CommandLineHost host, string name, double left, double top)
        {
            System.Windows.Window window = WindowOf(host, name);
            // Where it fits: a place that does not is changed when the window is shown again, and a build machine's screen is 1024 x 768.
            System.Windows.Rect room = System.Windows.SystemParameters.WorkArea;
            window.Left = Math.Max(room.Left, Math.Min(left, room.Right - window.Width));
            window.Top = Math.Max(room.Top, Math.Min(top, room.Bottom - window.Height));
            host.Lay();
        }

        private static string Place(CadWindowPlacement place) => place == null ? "none" : place.Left + "," + place.Top;

        private static string Kept(CommandLineHost host, string workspace) =>
            Place(host.Model.SavedWorkspaces.First(w => w.Name == workspace).Arrangement.ToolPalettesWindow);

        [Fact]
        public void HidePalettesKeepsThePlaceOfAFloatingPaletteInTheWorkspace() =>
            With(host =>
            {
                host.Run("TOOLPALETTES");
                Move(host, "ToolPalettes", 133, 122);
                host.Model.SaveWorkspace("A");
                host.Run("(setvar \"WSAUTOSAVE\" 1)");
                Move(host, "ToolPalettes", 333, 222);
                string moved = Place(CadWindowPlacer.Capture(WindowOf(host, "ToolPalettes")));

                host.Run("HIDEPALETTES");
                Assert.Equal(moved, Kept(host, "A"));
                host.Run("(setvar \"MENUBAR\" 1)");
                Assert.Equal(moved, Kept(host, "A"));
                host.Model.SaveWorkspace("Hidden");
                Assert.Equal(moved, Kept(host, "Hidden"));

                host.Model.SwitchWorkspace(Drafting);
                host.Lay();
                host.Model.SwitchWorkspace("Hidden");
                host.Run("SHOWPALETTES");
                Assert.Equal(moved, Place(CadWindowPlacer.Capture(WindowOf(host, "ToolPalettes"))));
                Assert.Equal(moved, Kept(host, "Hidden"));
            });

        [Fact]
        public void APaletteDockedOrUnderCleanScreenKeepsItsFloatingPlaceInTheWorkspace() =>
            With(host =>
            {
                host.Run("TOOLPALETTES");
                Move(host, "ToolPalettes", 333, 222);
                string moved = Place(CadWindowPlacer.Capture(WindowOf(host, "ToolPalettes")));
                host.Workspace.DockPalette("ToolPalettes", "Left");
                host.Lay();
                host.Model.SaveWorkspace("Docked");
                Assert.Equal(moved, Kept(host, "Docked"));

                host.Run("CLEANSCREENON");
                host.Model.SaveWorkspace("Clean");
                Assert.Equal(moved, Kept(host, "Clean"));
            });

        [Theory]
        [InlineData("HIDEPALETTES", "Float", "SHOWPALETTES")]
        [InlineData("HIDEPALETTES", "Left", "SHOWPALETTES")]
        [InlineData("CLEANSCREENON", "Left", "CLEANSCREENOFF")]
        [InlineData("CLEANSCREENON", "Float", null)]
        public void APaletteWaitingForADrawingOpensAsHiddenAsTheOthers(string hide, string dock, string show) =>
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    var settings = new GlobalSettings();
                    var tools = new GlobalSettings();
                    tools.OpenPalettes = new[] { "ToolPalettes" };
                    tools.KeepPaletteState("ToolPalettes", new CadPaletteState(dock, "Left", 0, 1.0, true));
                    settings.PutWorkspace("Tools", tools);
                    string path = Path.Combine(folder.FullPath, "settings.json");
                    settings.Save(path);
                    var model = new MainViewModel { SettingsPath = path };
                    model.ApplySettings(GlobalSettings.Load(path));
                    var shown = new List<string>();
                    var workspace = new CadWorkspace
                    {
                        ShowPaletteWindow = w =>
                        {
                            shown.Add(w.GetType().Name);
                            new WindowInteropHelper(w).EnsureHandle();
                        },
                        DataContext = model,
                    };

                    try
                    {
                        model.Execute(hide);
                        Assert.True(model.SwitchWorkspace("Tools"));
                        CommandLineHost.Pump();
                        model.NewDrawing();
                        workspace.Measure(new Size(1400, 900));
                        workspace.Arrange(new Rect(0, 0, 1400, 900));
                        CommandLineHost.Pump();

                        if (show == null)
                        {
                            Assert.Equal(dock, workspace.PaletteWhere("ToolPalettes"));
                            return;
                        }

                        Assert.Null(workspace.PaletteWhere("ToolPalettes"));
                        Assert.DoesNotContain("ToolPalettesWindow", shown);
                        model.Execute(show);
                        CommandLineHost.Pump();
                        Assert.Equal(dock, workspace.PaletteWhere("ToolPalettes"));
                    }
                    finally
                    {
                        Close(model, workspace);
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });

        [Fact]
        public void TheLayerManagerWaitingForADrawingStaysHiddenUnderHidePalettes() =>
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    var settings = new GlobalSettings();
                    var layers = new GlobalSettings { LayerManagerOpen = true, LayerManagerDock = "Left" };
                    settings.PutWorkspace("Layers", layers);
                    string path = Path.Combine(folder.FullPath, "settings.json");
                    settings.Save(path);
                    var model = new MainViewModel { SettingsPath = path };
                    model.ApplySettings(GlobalSettings.Load(path));
                    var workspace = new CadWorkspace
                    {
                        ShowPaletteWindow = w => new WindowInteropHelper(w).EnsureHandle(),
                        DataContext = model,
                    };

                    try
                    {
                        model.Execute("HIDEPALETTES");
                        Assert.True(model.SwitchWorkspace("Layers"));
                        model.NewDrawing();
                        CommandLineHost.Pump();

                        Assert.True(model.IsLayerManagerShown);
                        Assert.False(model.IsLayerManagerDocked);
                        model.Execute("SHOWPALETTES");
                        Assert.True(model.IsLayerManagerDocked);
                    }
                    finally
                    {
                        Close(model, workspace);
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });

        [Fact]
        public void AFloatingLayerManagerIsNotShownByASwitchUnderHidePalettes() =>
            With(host =>
            {
                host.Run("LAYER");
                host.Model.SetLayerManagerDock("Float");
                host.Lay();
                host.Model.SaveWorkspace("Layers");
                host.Model.SwitchWorkspace(Drafting);
                host.Run("HIDEPALETTES");
                var shown = new List<string>();
                host.Workspace.ShowPaletteWindow = w => shown.Add(w.GetType().Name);

                host.Model.SwitchWorkspace("Layers");
                host.Lay();

                Assert.Empty(shown);
                Assert.True(host.Model.IsLayerManagerShown);
                host.Run("SHOWPALETTES");
                Assert.True(host.Model.IsLayerManagerFloating);
                Assert.Equal(new[] { "LayerManagerWindow" }, shown);
            });

        // Every palette of the product's own list, opened by a switch and taken back to where it was saved.
        [Fact]
        public void EveryPaletteIsOpenedPlacedSavedAndClosedByASwitch() =>
            With(host =>
            {
                int at = 0;

                foreach (string name in GlobalSettings.PaletteNames)
                {
                    at++;
                    var wanted = new GlobalSettings { PropertiesShown = name == "Properties" };
                    wanted.OpenPalettes = new[] { name };
                    wanted.KeepPaletteState(name, new CadPaletteState("Float", "Right", 0, 1.0, true));
                    host.Model.Settings.PutWorkspace("Open " + name, wanted);

                    Assert.True(host.Model.SwitchWorkspace("Open " + name));
                    host.Lay();
                    Assert.Equal("Float", host.Workspace.PaletteWhere(name));
                    Move(host, name, 100 + at * 30, 100 + at * 10);
                    string moved = Place(CadWindowPlacer.Capture(WindowOf(host, name)));
                    host.Model.SaveWorkspace("Placed " + name);
                    Move(host, name, 50, 60);

                    host.Model.SwitchWorkspace("Placed " + name);
                    host.Lay();
                    Assert.Equal(moved, Place(CadWindowPlacer.Capture(WindowOf(host, name))));

                    host.Model.SwitchWorkspace(Drafting);
                    host.Lay();

                    foreach (string other in GlobalSettings.PaletteNames.Where(n => n != "Properties"))
                    {
                        Assert.Null(host.Workspace.PaletteWhere(other));
                    }

                    host.Model.SwitchWorkspace("Placed " + name);
                    host.Lay();
                    Assert.Equal(moved, Place(CadWindowPlacer.Capture(WindowOf(host, name))));

                    foreach (string other in GlobalSettings.PaletteNames.Where(n => n != name && n != "Properties"))
                    {
                        Assert.Null(host.Workspace.PaletteWhere(other));
                    }

                    host.Model.SwitchWorkspace(Drafting);
                    host.Lay();
                }
            });

        [Fact]
        public void TheWindowClosedAsTheAppClosesItOpensAgainAsItWasLeft()
        {
            string json = null;
            With(host =>
            {
                CadAppHost.AttachSettingsPersistence(host.Model);
                host.Run("TOOLPALETTES");
                host.Workspace.DockPalette("ToolPalettes", "Left");
                host.Run("RIBBONCLOSE");
                host.Run("PROPERTIESCLOSE");
                host.Run("QVDRAWINGCLOSE");
                host.Run("COMMANDLINEHIDE");

                host.Workspace.OnHostWindowClosing(new System.ComponentModel.CancelEventArgs());
                ToolPalettesWindow.ClosePalette();
                host.Model.KeepLayerManagerWidth(host.Model.Settings.LayerManagerWidth);
                json = File.ReadAllText(host.SettingsFile);
            });

            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var host = new CommandLineHost(json: json))
                {
                    try
                    {
                        Assert.False(host.Model.IsRibbonShown);
                        Assert.False(host.Model.IsPropertiesPanelShown);
                        Assert.False(host.Model.IsFileListShown);
                        Assert.False(host.Model.IsCommandLineShown);
                        Assert.Equal("Left", host.Workspace.PaletteWhere("ToolPalettes"));
                    }
                    finally
                    {
                        Close(host.Model, host.Workspace);
                    }
                }
            });
        }

        [Fact]
        public void ASwitchArrangesThePalettesOnce() =>
            With(host =>
            {
                host.Run("TOOLPALETTES");
                host.Workspace.DockPalette("ToolPalettes", "Left");
                host.Run("ADCENTER");
                host.Lay();
                host.Model.SaveWorkspace("Two");
                host.Model.SwitchWorkspace(Drafting);
                host.Lay();
                int before = host.Workspace.PaletteArrangements;

                host.Model.SwitchWorkspace("Two");
                Assert.Equal(before + 1, host.Workspace.PaletteArrangements);
                host.Model.SwitchWorkspace(Drafting);
                Assert.Equal(before + 2, host.Workspace.PaletteArrangements);
            });

        [Fact]
        public void WithAutomaticallySaveOneDockingAndOneWidthAreOneWriteEach() =>
            With(host =>
            {
                CadAppHost.AttachSettingsPersistence(host.Model);
                host.Run("TOOLPALETTES");
                host.Model.SaveWorkspace("Follow");
                host.Run("(setvar \"WSAUTOSAVE\" 1)");
                int writes = 0;
                host.Model.SettingsChanged += (s, e) => writes++;

                host.Workspace.DockPalette("ToolPalettes", "Left");
                Assert.Equal(1, writes);
                Assert.Equal("Left", Read(host).PaletteState("ToolPalettes").Dock);

                host.Model.KeepPaletteWidth(false, 377);
                Assert.Equal(2, writes);
                Assert.Equal(377, Read(host).PaletteColumnWidth);
            });

        private static GlobalSettings Read(CommandLineHost host) =>
            GlobalSettings.Load(host.SettingsFile).FindWorkspace("Follow").Arrangement;

        [Fact]
        public void TheDialogsSayWhyANameIsRefused() =>
            With(host =>
            {
                host.Model.SaveWorkspace("One");
                host.Model.SaveWorkspace("Two");
                var save = new SaveWorkspaceViewModel(host.Model) { Name = " " };
                Assert.False(save.CanSave);
                save.Name = "a:b";
                Assert.True(save.CanSave);
                Assert.False(save.Save());
                Assert.Equal(
                    "\"a:b\" is an invalid workspace name.\nThe following characters are not valid in workspace names:  "
                        + "<>/\\\":;?*|,=`",
                    save.Error
                );
                var window = new SaveWorkspaceWindow(save);
                Assert.Contains(save.Error, Shown(window, window.Body, save));
                save.Name = "Fine";
                Assert.Equal(string.Empty, save.Error);
                Assert.True(save.Save());

                var settings = new WorkspaceSettingsViewModel(host.Model);
                settings.Selected = settings.Rows.Single(r => r.Name == "Two");
                ToolPaletteNameViewModel rename = settings.RenameDialog();
                rename.Name = "a/b";
                Assert.False(rename.Accept());
                Assert.StartsWith("\"a/b\" is an invalid workspace name.", rename.Error);
                rename.Name = "one";
                Assert.Equal(string.Empty, rename.Error);
                Assert.False(rename.Accept());
                Assert.Equal("\"One\" already exists.", rename.Error);
                var asked = new ToolPaletteNameWindow(rename);
                Assert.Contains(rename.Error, Shown(asked, asked.Body, rename));
                rename.Name = "Second";
                Assert.True(rename.Accept());
            });

        // The words the dialog's content shows, laid out with no window.
        private static List<string> Shown(System.Windows.Window window, FrameworkElement body, object model)
        {
            window.Content = null;
            var frame = new Border
            {
                Child = body,
                DataContext = model,
                Width = window.Width,
            };
            frame.Resources = window.Resources;
            frame.Measure(new Size(window.Width, 1000));
            frame.Arrange(new Rect(frame.DesiredSize));
            frame.UpdateLayout();
            CommandLineHost.Pump();
            return Descendants<TextBlock>(frame)
                .Where(t => t.IsVisible || t.ActualHeight > 0)
                .Select(t => t.Text)
                .ToList();
        }

        [Fact]
        public void WsCurrentTakesTheValueItHas_EmptyToo() =>
            With(host =>
            {
                host.Model.SaveWorkspace("Gone");
                host.Run("(setvar \"WSCURRENT\" (getvar \"WSCURRENT\"))");
                host.Run("(command \"WORKSPACE\" \"D\" \"Gone\" \"Y\")");
                Assert.Equal(string.Empty, host.Model.CurrentWorkspace);
                int at = host.Model.History.Count;

                host.Run("(setvar \"WSCURRENT\" (getvar \"WSCURRENT\"))");

                Assert.DoesNotContain(host.Model.History.Skip(at), l => l.Contains("rejected"));
                host.Run("(setvar \"WSCURRENT\" \"nosuch\")");
                Assert.Contains(host.Model.History.Skip(at), l => l.Contains("rejected"));
            });

        [Fact]
        public void WorkspaceLabelIsAVariable() =>
            With(host =>
            {
                host.Run("(setvar \"WORKSPACELABEL\" 1)");
                host.Lay();
                Assert.True(host.Model.IsWorkspaceLabelShown);
                Assert.True(host.Named<TextBlock>("WorkspaceLabel").ActualWidth > 0);
                Assert.Equal("*Display Workspace Label", Headers(host).Last());

                host.Model.WorkspaceMenu().Last().Command.Execute(null);
                int at = host.Model.History.Count;
                host.Run("(getvar \"WORKSPACELABEL\")");
                Assert.Contains("0", host.Model.History.Skip(at));
            });

        [Fact]
        public void AnImportedProfileKeepsTheWorkspaces_AndTheNoticeSaysWhatComesFromTheFile() =>
            With(host =>
            {
                using (var folder = new TestFolder())
                {
                    host.Model.SaveWorkspace("Here");
                    var there = new GlobalSettings { PropertiesWidth = 421 };
                    there.PutWorkspace("From home", new GlobalSettings());
                    there.RibbonShown = false;
                    there.OpenPalettes = new[] { "ToolPalettes" };
                    string file = Path.Combine(folder.FullPath, "profile.json");
                    File.WriteAllText(file, there.ToJson());
                    GlobalSettingsViewModel options = host.Model.CreateGlobalSettings();

                    Assert.True(options.ImportProfile(file));
                    Assert.Contains("The workspaces of this machine are kept", options.Notice);
                    Assert.Contains("are shown stays as it is now", options.Notice);
                    options.Apply();
                    host.Lay();

                    Assert.Equal(new[] { Drafting, "Here" }, host.Model.SavedWorkspaces.Select(w => w.Name));
                    Assert.Equal(421, host.Model.Settings.PropertiesWidth);
                    Assert.True(host.Model.IsRibbonShown);
                    Assert.True(host.Model.Settings.RibbonShown);
                    Assert.Null(host.Workspace.PaletteWhere("ToolPalettes"));
                    Assert.Empty(host.Model.Settings.OpenPalettes);
                }
            });

        // ---- Round 2

        [Fact]
        public void WithAutomaticallySaveADockingKeepsTheWorkspaceAnotherAppSaved() =>
            With(host =>
            {
                CadAppHost.AttachSettingsPersistence(host.Model);
                host.Run("TOOLPALETTES");
                host.Model.SaveWorkspace("Mine");
                host.Run("(setvar \"WSAUTOSAVE\" 1)");
                GlobalSettings other = GlobalSettings.Load(host.SettingsFile);
                other.PutWorkspace("Two screens", new GlobalSettings());
                other.SaveChanged(host.SettingsFile);

                host.Workspace.DockPalette("ToolPalettes", "Left");
                host.Run("RIBBONCLOSE");

                GlobalSettings read = GlobalSettings.Load(host.SettingsFile);
                Assert.Equal(new[] { Drafting, "Mine", "Two screens" }, read.Workspaces.Select(w => w.Name));
                Assert.False(read.FindWorkspace("Mine").Arrangement.RibbonShown);
            });

        [Fact]
        public void SaveWorkspaceSavesOnce() =>
            With(host =>
            {
                var window = new SaveWorkspaceWindow(new SaveWorkspaceViewModel(host.Model) { Name = "Once" });
                int saves = 0;
                host.Model.SettingsChanged += (s, e) => saves++;
                Button save = Logical<Button>(window.Body).Single(b => (b.Content as string) == "Save");

                // A window not shown as a dialog takes no DialogResult: the click has saved by then.
                Assert.Throws<InvalidOperationException>(() =>
                    save.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent))
                );

                Assert.Equal(1, saves);
            });

        private static IEnumerable<T> Logical<T>(DependencyObject root)
            where T : DependencyObject
        {
            foreach (object child in LogicalTreeHelper.GetChildren(root))
            {
                if (child is T found)
                {
                    yield return found;
                }

                if (child is DependencyObject branch)
                {
                    foreach (T deeper in Logical<T>(branch))
                    {
                        yield return deeper;
                    }
                }
            }
        }

        [Fact]
        public void WalksAtRandom_ASwitchAlwaysGivesTheWorkspacesArrangement()
        {
            for (int seed = 1; seed <= 12; seed++)
            {
                int walk = seed;
                With(host => Walk(host, walk, 60));
            }
        }

        private static void Walk(CommandLineHost host, int seed, int steps)
        {
            var random = new Random(seed);
            MainViewModel model = host.Model;
            string[] commands =
            {
                "RIBBON",
                "RIBBONCLOSE",
                "PROPERTIES",
                "PROPERTIESCLOSE",
                "COMMANDLINE",
                "COMMANDLINEHIDE",
                "CLEANSCREENON",
                "CLEANSCREENOFF",
                "HIDEPALETTES",
                "SHOWPALETTES",
                "TOOLPALETTES",
                "TOOLPALETTESCLOSE",
                "ADCENTER",
                "ADCCLOSE",
                "EXTERNALREFERENCES",
                "BLOCKSPALETTE",
                "BLOCKSPALETTECLOSE",
                "QVDRAWING",
                "QVDRAWINGCLOSE",
                "LAYER",
                "LAYERCLOSE",
            };
            string[] names = { Drafting, "A", "B", "C" };
            string[] palettes = { "Properties", "ToolPalettes", "DesignCenter", "ExternalReferences", "Blocks" };
            string[] docks = { "Left", "Right", "Float" };
            var said = new List<string>();

            for (int step = 0; step < steps; step++)
            {
                string name = names[random.Next(names.Length)];
                int kind = random.Next(10);
                string what;

                if (kind < 4)
                {
                    what = commands[random.Next(commands.Length)];
                    host.Run(what);
                }
                else if (kind == 4)
                {
                    string palette = palettes[random.Next(palettes.Length)];
                    string dock = docks[random.Next(docks.Length)];
                    what = "dock " + palette + " " + dock;

                    if (host.Workspace.PaletteWhere(palette) != null)
                    {
                        host.Workspace.DockPalette(palette, dock);
                        host.Lay();
                    }
                }
                else if (kind == 5)
                {
                    what = "save " + name;
                    model.SaveWorkspace(name);
                }
                else if (kind == 6 && random.Next(3) == 0)
                {
                    what = "autosave";
                    host.Run("(setvar \"WSAUTOSAVE\" " + random.Next(2) + ")");
                }
                else
                {
                    what = "switch " + name;
                    said.Add(what);
                    CadSavedWorkspace workspace = model.SavedWorkspaces.FirstOrDefault(w => w.Name == name);
                    bool follows = model.WorkspacesAutoSave && model.CurrentWorkspace == name;
                    Assert.Equal(workspace != null, model.SwitchWorkspace(name));
                    host.Lay();

                    if (workspace != null)
                    {
                        GlobalSettings target = follows
                            ? model.SavedWorkspaces.First(w => w.Name == name).Arrangement
                            : workspace.Arrangement;
                        string expected = (target ?? new GlobalSettings()).ArrangementJson();
                        // A workspace that keeps no place for a window leaves an open one where it stands.
                        GlobalSettings captured = model.CaptureArrangement();
                        captured.PropertiesPaletteWindow =
                            target?.PropertiesPaletteWindow == null ? null : captured.PropertiesPaletteWindow;
                        string actual = captured.ArrangementJson();
                        Assert.True(
                            expected == actual,
                            "seed " + seed + ": " + string.Join(", ", said) + "\n" + expected + "\n" + actual
                        );
                        AssertShown(host, "seed " + seed + ": " + string.Join(", ", said));
                    }

                    continue;
                }

                said.Add(what);
            }
        }

        // What the window shows is what the settings say, but for what Clean Screen and HIDEPALETTES hold back.
        private static void AssertShown(CommandLineHost host, string walk)
        {
            MainViewModel model = host.Model;
            GlobalSettings settings = model.Settings;

            foreach (string name in GlobalSettings.PaletteNames)
            {
                bool open = name == "Properties" ? settings.PropertiesShown : settings.OpenPalettes.Contains(name);
                bool hidden =
                    model.ArePalettesHidden || (model.IsCleanScreen && !settings.PaletteState(name).IsFloating);
                string where = host.Workspace.PaletteWhere(name);
                Assert.True(
                    (where != null) == (open && !hidden),
                    walk + ": " + name + " is " + (where ?? "not shown") + ", open " + open + ", hidden " + hidden
                );

                if (where != null)
                {
                    Assert.True(settings.PaletteState(name).Dock == where || where == "Float", walk + ": " + name);
                }
            }

            Assert.True(model.IsRibbonShown == (settings.RibbonShown && !model.IsCleanScreen), walk + ": ribbon");
        }
    }
}
