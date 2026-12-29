using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using OpenCAD2D.Hosting;
using OpenCAD2D.Plugins;
using OpenCAD2D.UI;
using OpenCAD2D.Wpf;
using Xunit;
using Path = System.IO.Path;
using RibbonPanel = OpenCAD2D.UI.RibbonPanel;
using RibbonPanelSize = OpenCAD2D.Wpf.RibbonPanelSize;
using RibbonStrip = OpenCAD2D.Wpf.RibbonStrip;

namespace OpenCAD2D.Mgd.UnitTest
{
    // Tools' ribbon tabs in the app's window: tools built from source and loaded as plugins, on a thread with a real
    // dispatcher and no window.
    [Collection(DrawingCollection.Name)]
    public sealed class RibbonWindowTests : IDisposable
    {
        private readonly BuiltTool _built = new BuiltTool();

        public RibbonWindowTests() => ToolRibbon.Reset();

        public void Dispose()
        {
            CadCodeHost.ActiveSession = null;
            CadCodeHost.Documents = null;
            ToolRibbon.Reset();
            _built.Dispose();
        }

        // A tool as AutoCAD's are written: a tab made once the ribbon is there, in the tab of its id where one is there.
        private static string Source(string name, string body) =>
            @"
using System;
using System.Windows.Input;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Runtime;
using OpenCAD2D.UI;
using Application = OpenCAD2D.ApplicationServices.Core.Application;

[assembly: ExtensionApplication(typeof(__NAME__.App))]

namespace __NAME__
{
    public class App : IExtensionApplication
    {
        public static bool SawNoRibbon;

        public void Initialize()
        {
            if (ComponentManager.Ribbon == null)
            {
                SawNoRibbon = true;
                ComponentManager.ItemInitialized += On;
            }
            else
            {
                Make();
            }
        }

        public void Terminate() { }

        private void On(object sender, RibbonItemEventArgs e)
        {
            if (ComponentManager.Ribbon != null)
            {
                ComponentManager.ItemInitialized -= On;
                Make();
            }
        }

        private static void Make()
        {
            RibbonControl ribbon = ComponentManager.Ribbon;
            RibbonTab tab = ribbon.FindTab(""SHARED"");

            if (tab == null)
            {
                tab = new RibbonTab { Id = ""SHARED"", Title = ""__NAME__"" };
                ribbon.Tabs.Add(tab);
            }

            var source = new RibbonPanelSource { Title = ""__NAME__ panel"" };
            tab.Panels.Add(new RibbonPanel { Source = source });
            __BODY__
        }
    }

    public class Send : ICommand
    {
        public event EventHandler CanExecuteChanged { add { } remove { } }

        public bool CanExecute(object parameter) => true;

        public void Execute(object parameter)
        {
            var item = (RibbonCommandItem)parameter;

            if ((string)item.CommandParameter == ""throw"")
            {
                throw new InvalidOperationException(""boom"");
            }

            Application.DocumentManager.MdiActiveDocument.SendStringToExecute((string)item.CommandParameter, true, false, true);
        }
    }
}
".Replace("__NAME__", name).Replace("__BODY__", body);

        private const string Buttons =
            @"
            foreach (string text in new[] { ""Line"", ""throw"", ""Cancel"" })
            {
                source.Items.Add(new RibbonButton
                {
                    Text = text,
                    ShowText = true,
                    CommandHandler = new Send(),
                    CommandParameter = text == ""Line"" ? ""_.LINE 0,0 10,0  ""
                        : text == ""Cancel"" ? ""\x03\x03_.LINE 0,5 10,5  ""
                        : ""throw"",
                });
            }";

        private MainViewModel Model()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_built.Folder, "settings.json") };
            CadCodeHost.ActiveSession = () => model.Session;
            CadCodeHost.Documents = () => model.PluginDocuments;
            return model;
        }

        private string Drawing()
        {
            string file = _built.At("a.dxf");
            new DxfDatabase("AC1032").Save(file);
            return file;
        }

        private static CadToolRibbonTab TabOf(MainViewModel model, string title) =>
            model.PluginTabs.OfType<CadToolRibbonTab>().Single(t => t.TabHeader == title);

        private static ToolRibbonItemViewModel ItemOf(MainViewModel model, string tab, string text) =>
            TabOf(model, tab).View.Panels.SelectMany(p => p.Rows).SelectMany(r => r.Items).Single(i => i.Text == text);

        private static int Lines(MainViewModel model) =>
            model.Session.Document.Database.ModelSpace.OfType<DxfLine>().Count(l => !l.IsErased);

        private static string Said(MainViewModel model) => string.Join("\n", model.Session.History);

        [Fact]
        public void A_tool_at_start_gets_the_ribbon_by_the_event_and_its_clicks_run()
        {
            _built.Dll("RibbonA", Source("RibbonA", Buttons), "Plugins");
            string from = _built.At("out", "Plugins", "RibbonA.dll");
            System.IO.File.Copy(from, _built.At("Plugins", "RibbonA.dll"));
            MainViewModel model = null;
            using CadPluginManager manager = _built.Manager();

            WindowTests.InWindow(
                () =>
                {
                    model = Model();
                    model.Open(Drawing());
                    model.UsePlugins(manager, true);
                    model.FlushToolRibbon();
                },
                () =>
                {
                    Assert.Equal("RibbonA", Assert.Single(model.PluginTabs).TabHeader);
                    ItemOf(model, "RibbonA", "Line").RunCommand.Execute(null);
                },
                () =>
                {
                    Assert.Equal(1, Lines(model));
                    ItemOf(model, "RibbonA", "throw").RunCommand.Execute(null);
                    Assert.Contains("RibbonA: boom", Said(model));

                    // A command that waits for a point takes what is sent, unless it is cancelled first.
                    model.Session.Feed("CIRCLE");
                    ItemOf(model, "RibbonA", "Cancel").RunCommand.Execute(null);
                },
                () =>
                {
                    Assert.Equal(2, Lines(model));
                    Assert.False(model.IsCommandRunning);

                    model.SelectedTab = TabOf(model, "RibbonA");
                    Assert.Equal("RibbonA", ComponentManager.Ribbon.ActiveTab.Title);
                    model.SelectedTab = null;
                    Assert.Equal("ID_TabHome", ComponentManager.Ribbon.ActiveTab.Id);

                    RibbonTab tab = ComponentManager.Ribbon.FindTab("SHARED");
                    tab.IsActive = true;
                    model.FlushToolRibbon();
                    Assert.Same(TabOf(model, "RibbonA"), model.SelectedTab);

                    tab.Title = "Renamed";
                    model.FlushToolRibbon();
                    Assert.Equal("Renamed", model.SelectedTab.TabHeader);
                    tab.IsVisible = false;
                    model.FlushToolRibbon();
                    Assert.Empty(model.PluginTabs);
                    Assert.True(model.IsHomeTabSelected);
                }
            );
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference Owner(int panel) =>
            new WeakReference(ComponentManager.Ribbon.FindTab("SHARED").Panels[panel].Owner);

        [Fact]
        public void Two_tools_share_a_tab_and_unloading_one_takes_its_own_and_lets_it_go()
        {
            string first = _built.Dll("RibbonOne", Source("RibbonOne", Buttons));
            string second = _built.Dll("RibbonTwo", Source("RibbonTwo", Buttons));
            MainViewModel model = null;
            WeakReference gone = null;
            using CadPluginManager manager = _built.Manager();

            WindowTests.InWindow(
                () =>
                {
                    model = Model();
                    model.Open(Drawing());
                    model.UsePlugins(manager, false);
                    Assert.True(model.LoadPlugin(first).Succeeded);
                    Assert.True(model.LoadPlugin(second).Succeeded);
                    model.FlushToolRibbon();
                },
                () =>
                {
                    CadToolRibbonTab tab = TabOf(model, "RibbonOne");
                    Assert.Equal(new[] { "RibbonOne panel", "RibbonTwo panel" }, tab.View.Panels.Select(p => p.Title));
                    gone = Owner(0);
                    model.SelectedTab = tab;
                    Assert.True(model.UnloadPlugin("RibbonOne").Succeeded);
                    model.FlushToolRibbon();
                },
                () =>
                {
                    CadToolRibbonTab tab = TabOf(model, "RibbonOne");
                    Assert.Equal(new[] { "RibbonTwo panel" }, tab.View.Panels.Select(p => p.Title));

                    for (int i = 0; i < 20 && gone.IsAlive; i++)
                    {
                        GC.Collect();
                        GC.WaitForPendingFinalizers();
                    }

                    Assert.False(gone.IsAlive, "the unloaded tool is still held");
                    Assert.True(model.UnloadPlugin("RibbonTwo").Succeeded);
                    model.FlushToolRibbon();
                    Assert.Empty(model.PluginTabs);
                    Assert.True(model.IsHomeTabSelected);
                    Assert.DoesNotContain(ComponentManager.Ribbon.Tabs, t => t.Panels.Any(p => !p.IsApp));
                    Assert.Equal(10, ComponentManager.Ribbon.Tabs.Count);
                }
            );
        }

        private static IEnumerable<T> Below<T>(DependencyObject root)
            where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);

                if (child is T found)
                {
                    yield return found;
                }

                foreach (T deeper in Below<T>(child))
                {
                    yield return deeper;
                }
            }
        }

        private static void Layout(FrameworkElement element, double width)
        {
            element.Measure(new Size(width, 800));
            element.Arrange(new Rect(0, 0, width, 800));
            element.UpdateLayout();
        }

        private static ImageSource Square(int size, Color color)
        {
            var pixels = Enumerable
                .Range(0, size * size)
                .SelectMany(_ => new[] { color.B, color.G, color.R, color.A })
                .ToArray();
            return BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, pixels, size * 4);
        }

        private static List<OpenCAD2D.Wpf.RibbonPanel> Panels(CadWorkspace workspace, string holding) =>
            Below<RibbonStrip>(workspace)
                .Select(s => s.Children.OfType<OpenCAD2D.Wpf.RibbonPanel>().ToList())
                .Single(p => p.Count > 0 && p[0].Title == holding);

        private static CadWorkspaceExtension[] AppTabs(MainViewModel model) =>
            new[]
            {
                null,
                model.InsertTab,
                model.AnnotateTab,
                model.ParametricTab,
                model.ViewTab,
                model.ManageTab,
                model.OutputTab,
                model.ExpressToolsTab,
                model.SettingsTab,
            };

        [Fact]
        public void The_apps_tabs_told_to_a_tool_have_the_panels_the_window_draws()
        {
            MainViewModel model = null;
            CadWorkspace workspace = null;
            var steps = new List<Action>
            {
                () =>
                {
                    model = Model();
                    model.Open(Drawing());
                    model.Session.Feed("LAYOUT");
                    model.Session.Feed("S");
                    model.Session.Feed("Layout1");
                    workspace = new CadWorkspace { DataContext = model };
                    WindowHooks.Silence(model);
                    model.UsePlugins(_built.Manager(), false);
                },
            };

            for (int i = 0; i < 10; i++)
            {
                int tab = i;
                steps.Add(() => model.SelectedTab = tab < 9 ? AppTabs(model)[tab] : model.LayoutTab);
                steps.Add(() =>
                {
                    Layout(workspace, 1920);
                    RibbonTab told = ComponentManager.Ribbon.Tabs[tab];
                    Assert.Same(told, ComponentManager.Ribbon.ActiveTab);
                    Assert.True(told.IsActive);
                    string[] names = told.Panels.Select(p => p.Source.Title).ToArray();
                    Assert.Equal(names, Panels(workspace, names[0]).Select(p => p.Title));
                });
            }

            steps.Add(() => workspace.DrawingCanvas.Dispose());
            WindowTests.InWindow(steps.ToArray());
        }

        [Fact]
        public void A_panel_added_to_an_app_tab_is_drawn_last_folds_first_and_the_tab_is_taken_and_told()
        {
            MainViewModel model = null;
            CadWorkspace workspace = null;
            RibbonPanel home = null;
            RibbonPanel insert = null;
            RibbonTab tab = null;
            int full = 0;

            WindowTests.InWindow(
                () =>
                {
                    model = Model();
                    model.Open(Drawing());
                    workspace = new CadWorkspace { DataContext = model };
                    WindowHooks.Silence(model);
                    model.UsePlugins(_built.Manager(), false);

                    RibbonPanel Made(string title)
                    {
                        var source = new RibbonPanelSource { Title = title };

                        for (int i = 0; i < 3; i++)
                        {
                            source.Items.Add(
                                new RibbonButton
                                {
                                    Text = title + " button " + i,
                                    ShowText = true,
                                    Size = RibbonItemSize.Large,
                                }
                            );
                        }

                        return new RibbonPanel { Source = source };
                    }

                    home = Made("Mine");
                    insert = Made("Block");
                    ComponentManager.Ribbon.FindTab("ID_TabHome").Panels.Add(home);
                    ComponentManager.Ribbon.FindTab("ID_TabInsert").Panels.Add(insert);
                    model.FlushToolRibbon();
                },
                () =>
                {
                    Layout(workspace, 3000);
                    List<OpenCAD2D.Wpf.RibbonPanel> drawn = Panels(workspace, "Draw");
                    Assert.Equal("Mine", drawn.Last().Title);
                    Assert.Equal("View", drawn[drawn.Count - 2].Title);
                    Assert.All(drawn, p => Assert.Equal(RibbonPanelSize.Full, p.Size));
                    full = (int)drawn.Sum(p => p.DesiredSize.Width);
                },
                () =>
                {
                    // A little too narrow: the tool's panel gives way, the app's own stay as they were.
                    Layout(workspace, full - 20);
                    List<OpenCAD2D.Wpf.RibbonPanel> drawn = Panels(workspace, "Draw");
                    Assert.NotEqual(RibbonPanelSize.Full, drawn.Last().Size);
                    Assert.All(drawn.Take(drawn.Count - 1), p => Assert.Equal(RibbonPanelSize.Full, p.Size));

                    tab = ComponentManager.Ribbon.FindTab("ID_TabInsert");
                    ComponentManager.Ribbon.ActiveTab = tab;
                    model.FlushToolRibbon();
                },
                () =>
                {
                    Layout(workspace, 3000);
                    Assert.Same(model.InsertTab, model.SelectedTab);
                    Assert.Equal(2, Panels(workspace, "Block").Count(p => p.Title == "Block"));
                    Assert.Equal("Block", Panels(workspace, "Block").Last().Title);

                    model.SelectedTab = model.AnnotateTab;
                    Assert.Equal("ID_TabAnnotate", ComponentManager.Ribbon.ActiveTab.Id);
                    Assert.False(tab.IsActive);
                    ComponentManager.Ribbon.ActiveTab = null;
                    model.FlushToolRibbon();
                    Assert.True(model.IsHomeTabSelected);
                    Assert.Equal("ID_TabHome", ComponentManager.Ribbon.ActiveTab.Id);

                    // The Layout tab is there on a layout only.
                    RibbonTab layout = ComponentManager.Ribbon.FindTab("ID_TabLayout");
                    Assert.False(layout.IsVisible);
                    ComponentManager.Ribbon.ActiveTab = layout;
                    Assert.Equal("ID_TabHome", ComponentManager.Ribbon.ActiveTab.Id);
                    home.Source.Title = "Renamed";
                    model.FlushToolRibbon();
                },
                () =>
                {
                    Layout(workspace, 3000);
                    Assert.Equal("Renamed", Panels(workspace, "Draw").Last().Title);
                    Assert.Single(ComponentManager.Ribbon.FindTab("ID_TabHome").Panels, p => p == home);
                    ComponentManager.Ribbon.FindTab("ID_TabHome").Panels.Remove(home);
                    model.FlushToolRibbon();
                    Layout(workspace, 3000);
                    Assert.Equal("View", Panels(workspace, "Draw").Last().Title);
                    workspace.DrawingCanvas.Dispose();
                }
            );
        }

        // A key event of no window, for a box of the workspace.
        private sealed class NoSource : PresentationSource
        {
            public override Visual RootVisual { get; set; }

            public override bool IsDisposed => false;

            protected override CompositionTarget GetCompositionTargetCore() => null;
        }

        private static void Enter(TextBox box) =>
            box.RaiseEvent(
                new KeyEventArgs(Keyboard.PrimaryDevice, new NoSource(), 0, Key.Enter)
                {
                    RoutedEvent = Keyboard.PreviewKeyDownEvent,
                }
            );

        [Fact]
        public void A_box_keeps_what_is_typed_while_the_tool_changes_it_and_Enter_gives_the_keyboard_back()
        {
            MainViewModel model = null;
            CadWorkspace workspace = null;
            RibbonTextBox box = null;
            var handler = new List<string>();

            TextBox Drawn() => Below<TextBox>(workspace).Single(t => t.DataContext is ToolRibbonItemViewModel);

            // The keyboard itself needs a window; what asks for its return is seen.
            object Queued() =>
                typeof(CadWorkspace)
                    .GetField(
                        "_ribbonFocusQueued",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
                    )
                    .GetValue(workspace);

            WindowTests.InWindow(
                () =>
                {
                    model = Model();
                    model.Open(Drawing());
                    workspace = new CadWorkspace { DataContext = model };
                    WindowHooks.Silence(model);
                    model.UsePlugins(_built.Manager(), false);
                    box = new RibbonTextBox { TextValue = "old", Width = 80 };
                    var source = new RibbonPanelSource { Title = "P" };
                    source.Items.Add(box);
                    var tab = new RibbonTab { Title = "Typed" };
                    tab.Panels.Add(new RibbonPanel { Source = source });
                    ComponentManager.Ribbon.Tabs.Add(tab);
                    model.FlushToolRibbon();
                    model.SelectedTab = TabOf(model, "Typed");
                },
                () =>
                {
                    Layout(workspace, 1600);
                    TextBox drawn = Drawn();
                    drawn.SelectAll();
                    drawn.SelectedText = "half typ";

                    box.Text = "Name";
                    box.Width = 90;
                    box.Prompt = "a name";
                    model.FlushToolRibbon();
                    Layout(workspace, 1600);
                    Assert.Equal("half typ", drawn.Text);
                    Assert.Equal(90, drawn.Width);

                    Assert.Equal(false, Queued());
                    Enter(drawn);
                    Assert.Equal("half typ", box.TextValue);
                    Assert.Equal(true, Queued());

                    // A new text of the tool's own is shown.
                    box.TextValue = "new";
                    model.FlushToolRibbon();
                    Assert.Equal("new", drawn.Text);
                    workspace.DrawingCanvas.Dispose();
                }
            );
        }

        // A tool whose every change of the ribbon is the last thing its method does: the runtime then leaves no frame of the
        // tool on the stack, and what it added must still be known as its own.
        private const string Last =
            @"
using System;
using System.Windows.Input;
using OpenCAD2D.Runtime;
using OpenCAD2D.UI;

[assembly: ExtensionApplication(typeof(Last.App))]

namespace Last
{
    public class App : IExtensionApplication
    {
        public static RibbonPanelSource Source;

        public void Initialize()
        {
            if (ComponentManager.Ribbon == null)
            {
                ComponentManager.ItemInitialized += On;
            }
            else
            {
                Make();
            }
        }

        public void Terminate() { }

        private void On(object sender, RibbonItemEventArgs e)
        {
            Make();
        }

        private void Make()
        {
            var tab = new RibbonTab { Id = ""LAST"", Title = ""Last"" };
            Source = new RibbonPanelSource { Title = ""Last panel"" };
            Source.Items.Add(new RibbonButton { Text = ""more"", ShowText = true, CommandHandler = new More() });
            tab.Panels.Add(new RibbonPanel { Source = Source });
            ComponentManager.Ribbon.Tabs.Add(tab);
        }
    }

    public class More : ICommand
    {
        public event EventHandler CanExecuteChanged { add { } remove { } }

        public bool CanExecute(object parameter) => true;

        public void Execute(object parameter)
        {
            var source = new RibbonPanelSource { Title = ""clicked"" };
            source.Items.Add(new RibbonLabel { Text = ""label"" });
            ComponentManager.Ribbon.FindTab(""ID_TabHome"").Panels.Add(new RibbonPanel { Source = source });
        }
    }
}
";

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void What_a_tool_added_last_in_a_method_goes_with_it(bool atStart)
        {
            string dll = _built.Dll("Last", Last);
            MainViewModel model = null;
            using CadPluginManager manager = _built.Manager();

            WindowTests.InWindow(
                () =>
                {
                    model = Model();
                    model.Open(Drawing());

                    // Loaded before the window has its ribbon, the tool is told by the event; after, it makes its tab at once.
                    if (atStart)
                    {
                        Assert.True(manager.Load(dll).Succeeded);
                    }

                    model.UsePlugins(manager, false);

                    if (!atStart)
                    {
                        Assert.True(model.LoadPlugin(dll).Succeeded);
                    }

                    model.FlushToolRibbon();
                },
                () =>
                {
                    ItemOf(model, "Last", "more").RunCommand.Execute(null);
                    Assert.Single(ComponentManager.Ribbon.FindTab("ID_TabHome").Panels, p => !p.IsApp);
                    Assert.True(model.UnloadPlugin("Last").Succeeded);
                    model.FlushToolRibbon();

                    Assert.Null(ComponentManager.Ribbon.FindTab("LAST"));
                    Assert.DoesNotContain(ComponentManager.Ribbon.FindTab("ID_TabHome").Panels, p => !p.IsApp);
                    Assert.Empty(model.PluginTabs);
                }
            );
        }

        [Fact]
        public void The_tab_is_drawn_as_the_apps_own_and_a_change_is_drawn_without_making_the_rest_again()
        {
            MainViewModel model = null;
            CadWorkspace workspace = null;
            RibbonButton small = null;
            RibbonTextBox box = null;
            RibbonPanel panel = null;
            Button before = null;

            Button Drawn(string name) =>
                Below<Button>(workspace).Single(b => b.DataContext is ToolRibbonItemViewModel i && i.Text == name);

            WindowTests.InWindow(
                () =>
                {
                    model = Model();
                    model.Open(Drawing());
                    workspace = new CadWorkspace { DataContext = model };
                    WindowHooks.Silence(model);
                    model.UsePlugins(_built.Manager(), false);

                    var source = new RibbonPanelSource { Title = "Draw" };
                    var large = new RibbonButton
                    {
                        Text = "Large",
                        ShowText = true,
                        Size = RibbonItemSize.Large,
                        Orientation = Orientation.Vertical,
                        LargeImage = Square(32, System.Windows.Media.Colors.Red),
                    };
                    small = new RibbonButton
                    {
                        Text = "Small",
                        ShowText = true,
                        Image = Square(16, System.Windows.Media.Colors.Green),
                    };
                    var rows = new RibbonRowPanel();
                    rows.Items.Add(small);
                    rows.Items.Add(new RibbonRowBreak());
                    rows.Items.Add(new RibbonToggleButton { Text = "Toggle", ShowText = true });
                    rows.Items.Add(new RibbonRowBreak());
                    box = new RibbonTextBox { TextValue = "abc", Width = 80 };
                    rows.Items.Add(box);
                    source.Items.Add(large);
                    source.Items.Add(rows);
                    source.Items.Add(new RibbonSeparator());
                    source.Items.Add(new RibbonButton { Text = "Plain", ShowText = true });
                    source.Items.Add(new RibbonCheckBox { Text = "Check" });
                    source.Items.Add(new RibbonLabel { Text = "Label" });
                    panel = new RibbonPanel { Source = source };
                    var tab = new RibbonTab { Title = "Drawn" };
                    tab.Panels.Add(panel);
                    ComponentManager.Ribbon.Tabs.Add(tab);
                    model.FlushToolRibbon();
                    model.SelectedTab = TabOf(model, "Drawn");
                },
                () =>
                {
                    Layout(workspace, 1920);
                    Assert.Equal(72, Drawn("Large").ActualHeight);
                    before = Drawn("Small");
                    Assert.Equal(22, before.ActualHeight);
                    Assert.Equal("abc", Below<TextBox>(workspace).Single(t => t.Text == "abc").Text);
                    Assert.Single(Below<CheckBox>(workspace), c => Equals(c.Content, "Check"));
                    Assert.Single(Below<ToggleButton>(workspace), t =>
                        t.DataContext is ToolRibbonItemViewModel i && i.Text == "Toggle"
                    );

                    // A medium panel makes a tile of a small item with a picture only: a large one and words alone keep theirs.
                    Button large = Drawn("Large");
                    Button words = Drawn("Plain");

                    foreach (Button button in new[] { before, large, words })
                    {
                        OpenCAD2D.Wpf.RibbonPanel.SetIsMedium(button, true);
                    }

                    Layout(workspace, 1920);
                    Assert.Equal(24, before.ActualWidth);
                    Assert.True(large.ActualWidth >= 38, "large " + large.ActualWidth);
                    Assert.True(words.ActualWidth > 24, "words " + words.ActualWidth);

                    small.Text = "Smaller";
                    small.IsEnabled = false;
                    box.TextValue = "xyz";
                    model.FlushToolRibbon();
                    Layout(workspace, 1920);
                    Assert.Same(before, Drawn("Smaller"));
                    Assert.False(before.IsEnabled);
                    Assert.Contains(Below<TextBox>(workspace), t => t.Text == "xyz");

                    panel.IsVisible = false;
                    model.FlushToolRibbon();
                    Layout(workspace, 1920);
                    Assert.DoesNotContain(Below<Button>(workspace), b => b.DataContext is ToolRibbonItemViewModel);
                    workspace.DrawingCanvas.Dispose();
                }
            );
        }
    }
}
