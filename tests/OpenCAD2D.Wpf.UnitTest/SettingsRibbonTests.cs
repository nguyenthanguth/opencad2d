using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.RibbonTabHarness;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Settings tab of the ribbon (C67): the panel Options, a button for each tab of the Options dialog by its name and in
    /// its order, and the panel Tools with Units, Text Style, Shortcuts and Security.
    /// </summary>
    public sealed class SettingsRibbonTests
    {
        // Label, tooltip, and the command parameter of the panel Tools.
        private static readonly string[][] Tools =
        {
            new[] { "Units", "Drawing Units (UNITS)", "UNITS" },
            new[] { "Text Style", "Text Style (STYLE)", "STYLE" },
            new[] { "Shortcuts", "Options › User Preferences › Command Aliases and Keys", "Shortcuts" },
            new[] { "Security", "Options › System › Security Options", "Security" },
        };

        private static string[] TabNames(MainViewModel model) =>
            model.CreateGlobalSettings().Tabs.Select(t => t.Name).ToArray();

        [Fact]
        public void TheSettingsTab_HasAButtonForEveryTabOfOptions_InItsOrder_ThenTheTools()
        {
            OnSettingsTab(
                (model, workspace, buttons) =>
                {
                    string[] tabs = TabNames(model);
                    Assert.Equal(10, tabs.Length);
                    Assert.Equal(tabs.Concat(Tools.Select(t => t[0])), buttons.Select(b => (string)b.Content));
                    Assert.Equal(tabs.Concat(Tools.Select(t => t[2])), buttons.Select(b => (string)b.CommandParameter));
                    Assert.Equal(
                        tabs.Select(t => "Options › " + t).Concat(Tools.Select(t => t[1])),
                        buttons.Select(b => (string)b.ToolTip)
                    );
                    Assert.All(buttons, b => Assert.True(b.IsEnabled, (string)b.Content));
                    Assert.All(buttons, b => Assert.Equal(72, b.ActualHeight));
                    Assert.Equal(new[] { "Options", "Tools" }, Panels(workspace).Select(p => p.Title).ToArray());
                }
            );
        }

        [Fact]
        public void TheTabButtons_OpenOptionsOnTheirTab_UnitsAndTextStyleRunTheirCommands_TheLauncherTheTabShownLast()
        {
            OnSettingsTab(
                (model, workspace, buttons) =>
                {
                    // A button is never pressed here: the window the workspace gives the model would show the dialog.
                    var tab = (SettingsRibbonViewModel)model.SettingsTab.TabContent;
                    string[] tabs = TabNames(model);

                    foreach (ButtonBase button in buttons)
                    {
                        bool runs = (string)button.Content == "Units" || (string)button.Content == "Text Style";
                        Assert.Same(runs ? model.StartCommandCommand : tab.OpenCommand, button.Command);
                    }

                    foreach (string name in tabs)
                    {
                        Assert.Equal(name, model.CreateGlobalSettings(name).SelectedTab.Name);
                    }

                    // With no name, as the launcher and OPTIONS ask: the tab shown last.
                    model.CreateGlobalSettings().SelectedTab = model.CreateGlobalSettings().Tabs[4];
                    Assert.Equal("Files", tabs[0]);
                    GlobalSettingsViewModel dialog = model.CreateGlobalSettings();
                    dialog.SelectTab("Plot and Publish");
                    Assert.Equal("Plot and Publish", model.CreateGlobalSettings().SelectedTab.Name);
                    Assert.Same(tab.LauncherCommand, Panels(workspace)[0].Launcher);
                    Assert.Equal("Options (OPTIONS)", Panels(workspace)[0].LauncherToolTip);
                }
            );
        }

        [Fact]
        public void TheOpenCommandAndTheLauncher_AskForTheDialogOnTheParameter_AndForNoPageWhereTheyHaveNone()
        {
            // A model with no window: the request is caught here, and nothing is shown.
            var model = new MainViewModel();
            var asked = new List<string>();
            model.SettingsRequested += (sender, category) => asked.Add(category);
            var tab = (SettingsRibbonViewModel)model.SettingsTab.TabContent;

            tab.OpenCommand.Execute("Display");
            tab.OpenCommand.Execute("Security");
            tab.LauncherCommand.Execute(null);

            Assert.Equal(new[] { "Display", "Security", null }, asked);
        }

        [Fact]
        public void EveryButtonDrawsAnIconOfItsOwn_AndUnitsAndTextStyleAreGreyWithNoDrawing()
        {
            OnSettingsTab(
                (model, workspace, buttons) =>
                {
                    Assert.All(buttons, b => Assert.Single(Descendants(b).OfType<IconView>()));
                    Assert.All(buttons, b => Assert.NotNull(Descendants(b).OfType<IconView>().Single().Icon));
                    Assert.Equal(
                        buttons.Count,
                        buttons.Select(b => Descendants(b).OfType<IconView>().Single().Icon).Distinct().Count()
                    );

                    Assert.True(model.CloseDocument(model.Document));
                    Pump(workspace);
                    Assert.Equal(
                        new[] { "Units", "Text Style" },
                        buttons.Where(b => !b.IsEnabled).Select(b => (string)b.Content).ToArray()
                    );
                }
            );
        }

        [Fact]
        public void NarrowedToolsThenOptionsGoSmall_ThenToolsThenOptionsBecomeOneButton()
        {
            foreach (
                var (width, options, tools) in new[]
                {
                    (1600.0, RibbonPanelSize.Full, RibbonPanelSize.Full),
                    (700.0, RibbonPanelSize.Full, RibbonPanelSize.Medium),
                    (620.0, RibbonPanelSize.Medium, RibbonPanelSize.Medium),
                    (500.0, RibbonPanelSize.Medium, RibbonPanelSize.Collapsed),
                    (200.0, RibbonPanelSize.Collapsed, RibbonPanelSize.Collapsed),
                }
            )
            {
                OnTab(
                    m => m.SettingsTab,
                    width,
                    (model, workspace, strip) =>
                    {
                        RibbonPanel[] panels = strip.Children.OfType<RibbonPanel>().ToArray();
                        Assert.Equal((width, options, tools), (width, panels[0].Size, panels[1].Size));

                        if (options == RibbonPanelSize.Medium)
                        {
                            ButtonBase[] small = Descendants(panels[0])
                                .OfType<Button>()
                                .Cast<ButtonBase>()
                                .Where(b => b.CommandParameter != null)
                                .ToArray<ButtonBase>();
                            Assert.Equal(TabNames(model), small.Select(b => (string)b.Content).ToArray());
                            Assert.All(small, b => Assert.Equal(22, b.ActualHeight));
                            Assert.All(small, b => Assert.Single(Descendants(b).OfType<TextBlock>()));
                            Assert.Equal(3, small.Select(b => Math.Round(Top(b, workspace))).Distinct().Count());
                        }
                    }
                );
            }
        }

        // The design's picture of a narrow window: in one 700 pixels wide both panels are small buttons with their labels.
        [Fact]
        public void InAWindow700Wide_BothPanelsAreSmallButtons()
        {
            OnSettingsTab(
                (model, workspace, buttons) =>
                {
                    Layout(workspace, 700);
                    Pump(workspace);
                    Assert.Equal(
                        new[] { RibbonPanelSize.Medium, RibbonPanelSize.Medium },
                        Panels(workspace).Select(p => p.Size).ToArray()
                    );
                }
            );
        }

        // As AutoCAD 2021, which keeps ActiveTab of the Options dialog in the profile.
        [Fact]
        public void TheTabOfOptionsShownLast_IsTheOneShownInTheNextRun_FilesInANewProfile()
        {
            using (var folder = new TestFolder())
            {
                string path = System.IO.Path.Combine(folder.FullPath, "settings.json");

                MainViewModel Run()
                {
                    var model = new MainViewModel { SettingsPath = path };
                    CadAppHost.AttachSettingsPersistence(model);
                    model.ApplySettings(GlobalSettings.Load(path));
                    return model;
                }

                MainViewModel first = Run();
                Assert.Equal("Files", first.CreateGlobalSettings().SelectedTab.Name);
                first.CreateGlobalSettings().SelectTab("Selection");

                Assert.Equal("Selection", Run().CreateGlobalSettings().SelectedTab.Name);
            }
        }

        private static RibbonPanel[] Panels(CadWorkspace workspace) =>
            Descendants(workspace).OfType<RibbonPanel>().Where(p => p.DataContext is SettingsRibbonViewModel).ToArray();

        private static bool InSettings(DependencyObject element)
        {
            for (; element != null; element = VisualTreeHelper.GetParent(element))
            {
                if (element is RibbonPanel panel)
                {
                    return panel.DataContext is SettingsRibbonViewModel;
                }
            }

            return false;
        }

        // The Settings tab shown in the window drawn offscreen, its buttons from left to right.
        private static void OnSettingsTab(Action<MainViewModel, CadWorkspace, List<ButtonBase>> check)
        {
            using (var folder = new TestFolder())
            {
                Exception failure = null;
                var thread = WpfTestSync.NewThread(() =>
                {
                    try
                    {
                        // Registers the pack scheme, which the XAML of the controls is loaded through, with no Application running.
                        _ = PackUriHelper.UriSchemePack;
                        var model = new MainViewModel();
                        Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out _, out _))));
                        var workspace = new CadWorkspace { DataContext = model };
                        LetGoOfTheWindow(model);
                        model.SelectedTab = model.SettingsTab;

                        try
                        {
                            Layout(workspace, 1600);
                            Pump(workspace);
                            var buttons = Descendants(workspace)
                                .OfType<ButtonBase>()
                                .OfType<Button>()
                                .Cast<ButtonBase>()
                                .Where(b => ((Button)b).CommandParameter != null && InSettings(b))
                                .OrderBy(b => Left(b, workspace))
                                .ToList();
                            check(model, workspace, buttons);
                        }
                        finally
                        {
                            workspace.DrawingCanvas.Dispose();
                        }
                    }
                    catch (Exception ex)
                    {
                        failure = ex;
                    }
                });
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                WpfTestSync.JoinOrFail(thread);
                Assert.Null(failure);
            }
        }
    }
}
