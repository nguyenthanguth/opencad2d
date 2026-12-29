using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using GeometryHelper.Dxf;
using OpenCAD2D.Hosting;
using OpenCAD2D.Plugins;
using OpenCAD2D.UI;
using OpenCAD2D.UI.ToolBars;
using OpenCAD2D.Wpf;
using Xunit;
using Path = System.IO.Path;
using RibbonPanel = OpenCAD2D.UI.RibbonPanel;
using RibbonPanelSize = OpenCAD2D.Wpf.RibbonPanelSize;
using RibbonStrip = OpenCAD2D.Wpf.RibbonStrip;

namespace OpenCAD2D.Mgd.UnitTest
{
    // The lists, contextual tabs and quick access toolbar of a tool in the app's window, on a thread with a real dispatcher
    // and no window; no list is dropped, its menu is made and read.
    [Collection(DrawingCollection.Name)]
    public sealed class RibbonListWindowTests : IDisposable
    {
        private readonly BuiltTool _built = new BuiltTool();

        public RibbonListWindowTests() => ToolRibbon.Reset();

        public void Dispose()
        {
            CadCodeHost.ActiveSession = null;
            CadCodeHost.Documents = null;
            ToolRibbon.Reset();
            _built.Dispose();
        }

        private sealed class Handler : ICommand
        {
            internal List<object> Given { get; } = new List<object>();

            public event EventHandler CanExecuteChanged
            {
                add { }
                remove { }
            }

            public bool CanExecute(object parameter) => true;

            public void Execute(object parameter) => Given.Add(parameter);
        }

        private MainViewModel Model()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_built.Folder, "settings.json") };
            CadCodeHost.ActiveSession = () => model.Session;
            CadCodeHost.Documents = () => model.PluginDocuments;
            string file = _built.At("a.dxf");
            new DxfDatabase("AC1032").Save(file);
            model.Open(file);
            return model;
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

        private static CadToolRibbonTab TabOf(MainViewModel model, string title) =>
            model
                .PluginTabs.Concat(model.PluginContextTabs)
                .OfType<CadToolRibbonTab>()
                .Single(t => t.TabHeader == title);

        private static List<ToolRibbonItemViewModel> Items(CadToolRibbonTab tab) =>
            tab.View.Panels.SelectMany(p => p.Rows).SelectMany(r => r.Items).ToList();

        private static RibbonButton Button(string text, Handler handler = null) =>
            new RibbonButton
            {
                Text = text,
                ShowText = true,
                CommandHandler = handler,
            };

        private static RibbonTab Tab(string title, params RibbonItem[] items)
        {
            var source = new RibbonPanelSource { Title = title + " panel" };

            foreach (RibbonItem item in items)
            {
                source.Items.Add(item);
            }

            var tab = new RibbonTab { Title = title, Id = title };
            tab.Panels.Add(new RibbonPanel { Source = source });
            ComponentManager.Ribbon.Tabs.Add(tab);
            return tab;
        }

        [Fact]
        public void Lists_are_drawn_and_picking_in_them_runs_what_AutoCAD_runs()
        {
            var handler = new Handler();
            var split = new RibbonSplitButton
            {
                Text = "own",
                ShowText = true,
                CommandHandler = handler,
            };
            RibbonButton first = Button("first");
            RibbonButton second = Button("second");
            split.Items.Add(first);
            split.Items.Add(second);
            var combo = new RibbonCombo { Text = "Combo", ShowText = true };
            combo.Items.Add(Button("one"));
            combo.Items.Add(Button("two"));
            var typed = new RibbonCombo { IsEditable = true, CommandHandler = handler };
            typed.Items.Add("x");
            var gallery = new RibbonGallery { CommandHandler = handler };
            RibbonButton picture = Button("picture");
            gallery.Items.Add(picture);
            var radio = new RibbonRadioButtonGroup();
            var left = new RibbonToggleButton { Text = "left", ShowText = true };
            var right = new RibbonToggleButton { Text = "right", ShowText = true };
            radio.Items.Add(left);
            radio.Items.Add(right);
            var rows = new RibbonRowPanel();

            foreach (RibbonItem item in new RibbonItem[] { split, new RibbonRowBreak(), combo, new RibbonRowBreak() })
            {
                rows.Items.Add(item);
            }

            rows.Items.Add(typed);
            MainViewModel model = null;
            CadWorkspace workspace = null;

            WindowTests.InWindow(
                () =>
                {
                    model = Model();
                    workspace = new CadWorkspace { DataContext = model };
                    model.UsePlugins(_built.Manager(), false);
                    Tab("Lists", rows, gallery, radio);
                    model.FlushToolRibbon();
                },
                () =>
                {
                    model.SelectedTab = TabOf(model, "Lists");
                },
                () =>
                {
                    Layout(workspace, 1600);
                    List<Button> buttons = Below<Button>(workspace)
                        .Where(b => b.DataContext is ToolRibbonItemViewModel)
                        .ToList();
                    Button top = buttons.First(b => ((ToolRibbonItemViewModel)b.DataContext).Text == "first");
                    top.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Assert.Equal(new object[] { first }, handler.Given);

                    ToolRibbonItemViewModel drop = (ToolRibbonItemViewModel)top.DataContext;
                    ContextMenu menu = ToolMenus.Make(drop.Choices);
                    Assert.Equal(new[] { "first", "second" }, drop.Choices.Select(c => c.Text));
                    ((MenuItem)menu.Items[1]).Command.Execute(null);
                    Assert.Same(second, split.Current);
                    Assert.Equal(new object[] { first, second }, handler.Given);
                    Assert.Equal("second", drop.Text);

                    List<ComboBox> boxes = Below<ComboBox>(workspace)
                        .Where(c => c.DataContext is ToolRibbonItemViewModel)
                        .ToList();
                    Assert.Equal(2, boxes.Count);
                    Assert.Equal(0, boxes[0].SelectedIndex);
                    boxes[0].SelectedIndex = 1;
                    Assert.Equal("two", ((RibbonButton)combo.Current).Text);
                    Assert.Equal(2, handler.Given.Count);
                    Assert.True(boxes[1].IsEditable);

                    var words = (ToolRibbonItemViewModel)boxes[1].DataContext;
                    words.Typed = "words";
                    Assert.Equal("words", typed.EditableText);
                    Assert.Same(typed, handler.Given.Last());
                    words.Typed = "words";
                    Assert.Equal(3, handler.Given.Count);

                    Button shown = Below<Button>(workspace)
                        .Single(b => b.DataContext is ToolRibbonChoiceViewModel choice && choice.Text == "picture");
                    shown.Command.Execute(null);
                    Assert.Same(picture, handler.Given.Last());

                    ToggleButton off = Below<ToggleButton>(workspace)
                        .Single(b => b.DataContext is ToolRibbonItemViewModel item && item.Text == "right");
                    off.Command.Execute(null);
                    Assert.Same(right, radio.Current);
                    Assert.False(left.IsChecked);
                },
                () => workspace.DrawingCanvas.Dispose()
            );
        }

        [Fact]
        public void Handlers_that_throw_or_fill_the_list_anew_during_a_pick_stop_neither_the_app_nor_the_list()
        {
            var combo = new RibbonCombo();
            var split = new RibbonSplitButton();
            split.Items.Add(Button("s"));
            combo.Items.Add("a");
            combo.Items.Add("b");
            int picks = 0;
            combo.CurrentChanged += (s, e) =>
            {
                if (picks++ == 0)
                {
                    combo.Items.Clear();
                    combo.Items.Add("c");
                    combo.Items.Add("d");
                    combo.Current = "d";
                }
            };
            split.DropDownOpened += (s, e) => throw new InvalidOperationException("opened badly");
            MainViewModel model = null;
            CadWorkspace workspace = null;

            WindowTests.InWindow(
                () =>
                {
                    model = Model();
                    workspace = new CadWorkspace { DataContext = model };
                    model.UsePlugins(_built.Manager(), false);
                    Tab("Again", combo, split);
                    model.FlushToolRibbon();
                },
                () => model.SelectedTab = TabOf(model, "Again"),
                () =>
                {
                    Layout(workspace, 1600);
                    ComboBox box = Below<ComboBox>(workspace).Single(c => c.DataContext is ToolRibbonItemViewModel);
                    box.SelectedIndex = 1;
                    Layout(workspace, 1600);
                    Assert.Equal("d", combo.Current);
                    Assert.Equal(1, box.SelectedIndex);
                    Assert.Equal(2, box.Items.Count);
                    box.SelectedIndex = 0;
                    Assert.Equal("c", combo.Current);

                    ToolRibbonItemViewModel drop = Items(TabOf(model, "Again"))[1];
                    drop.IsOpen = true;
                    drop.IsOpen = false;
                    Assert.Contains("opened badly", string.Join("\n", model.Session.History));
                },
                () => workspace.DrawingCanvas.Dispose()
            );
        }

        // A tool with lists, a contextual tab and a button of the title bar, its handlers its own.
        private const string Lists =
            @"
using System;
using System.Windows.Input;
using OpenCAD2D.Runtime;
using OpenCAD2D.UI;

[assembly: ExtensionApplication(typeof(Lists.App))]

namespace Lists
{
    public class App : IExtensionApplication
    {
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
            ComponentManager.ItemInitialized -= On;
            Make();
        }

        private void Make()
        {
            var source = new RibbonPanelSource { Title = ""Lists"" };
            var split = new RibbonSplitButton { Text = ""split"" };
            split.CurrentChanged += Changed;
            split.Items.Add(new RibbonButton { Text = ""a"", CommandHandler = new Send() });
            source.Items.Add(split);
            var combo = new RibbonCombo { CommandHandler = new Send() };
            combo.CurrentChanged += Changed;
            combo.Items.Add(new Entry());
            source.Items.Add(combo);
            var tab = new RibbonTab { Title = ""Picked"", IsContextualTab = true };
            tab.Panels.Add(new RibbonPanel { Source = source });
            ComponentManager.Ribbon.ShowContextualTab(tab, false, true);
            ComponentManager.QuickAccessToolBar.CustomizeNothing();
        }

        private void Changed(object sender, RibbonPropertyChangedEventArgs e) { }
    }

    public class Entry
    {
        public override string ToString() => ""entry"";
    }

    public class Send : ICommand
    {
        public event EventHandler CanExecuteChanged { add { } remove { } }

        public bool CanExecute(object parameter) => true;

        public void Execute(object parameter) { }
    }
}
";

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference Owner() => new WeakReference(ComponentManager.Ribbon.Tabs.Last().Panels[0].Owner);

        // With no workspace: a window that has drawn holds an unloaded tool whatever the tool did, one that touches no
        // ribbon too, as the unload test of the plain ribbon has no workspace either.
        [Fact]
        public void Unloading_a_tool_takes_its_lists_its_contextual_tab_and_its_title_bar_button_and_lets_it_go()
        {
            string tool = _built.Dll(
                "Lists",
                Lists.Replace(
                    "ComponentManager.QuickAccessToolBar.CustomizeNothing();",
                    "ComponentManager.QuickAccessToolBar.AddStandardItem(new RibbonButton { Id = \"Q\", Text = \"q\", CommandHandler = new Send() });"
                )
            );
            MainViewModel model = null;
            WeakReference gone = null;
            using CadPluginManager manager = _built.Manager();

            WindowTests.InWindow(
                () =>
                {
                    model = Model();
                    model.UsePlugins(manager, false);
                    Assert.True(model.LoadPlugin(tool).Succeeded, string.Join("\n", model.Session.History));
                    model.FlushToolRibbon();
                },
                () =>
                {
                    Assert.Single(model.PluginContextTabs);
                    Assert.Single(model.ToolQuickAccess);
                    gone = Owner();
                },
                () =>
                {
                    Assert.True(model.UnloadPlugin("Lists").Succeeded);
                    model.FlushToolRibbon();
                },
                () =>
                {
                    Assert.Empty(model.PluginContextTabs);
                    Assert.Empty(model.ToolQuickAccess);
                    Assert.True(model.IsHomeTabSelected);

                    for (int i = 0; i < 20 && gone.IsAlive; i++)
                    {
                        GC.Collect();
                        GC.WaitForPendingFinalizers();
                    }

                    Assert.False(gone.IsAlive, "the unloaded tool is still held");
                }
            );
        }

        // A tool that puts its own into another's lists.
        private const string Into =
            @"
using System;
using System.Windows.Input;
using OpenCAD2D.Runtime;
using OpenCAD2D.UI;

[assembly: ExtensionApplication(typeof(Into.App))]

namespace Into
{
    public class App : IExtensionApplication
    {
        public void Initialize()
        {
            RibbonControl ribbon = ComponentManager.Ribbon;
            var split = (RibbonSplitButton)ribbon.FindItem(""SPLIT"", false);
            split.Items.Add(new RibbonButton { Text = ""theirs"", Id = ""THEIRS"", CommandHandler = new Send() });
            split.Current = (RibbonItem)ribbon.FindItem(""THEIRS"", false, true);
            var combo = (RibbonCombo)ribbon.FindItem(""COMBO"", false);
            combo.Items.Add(new Entry());
            combo.Current = combo.Items[combo.Items.Count - 1];
        }

        public void Terminate() { }
    }

    public class Entry
    {
        public override string ToString() => ""their entry"";
    }

    public class Send : ICommand
    {
        public event EventHandler CanExecuteChanged { add { } remove { } }

        public bool CanExecute(object parameter) => true;

        public void Execute(object parameter) { }
    }
}
";

        [Fact]
        public void Unloading_a_tool_takes_what_it_put_into_anothers_lists()
        {
            string tool = _built.Dll("Into", Into);
            var split = new RibbonSplitButton { Id = "SPLIT" };
            split.Items.Add(Button("mine"));
            var combo = new RibbonCombo { Id = "COMBO" };
            combo.Items.Add("a");
            MainViewModel model = null;
            using CadPluginManager manager = _built.Manager();

            WindowTests.InWindow(
                () =>
                {
                    model = Model();
                    model.UsePlugins(manager, false);
                    Tab("Mine", split, combo);
                    Assert.True(model.LoadPlugin(tool).Succeeded, string.Join("\n", model.Session.History));
                    model.FlushToolRibbon();
                },
                () =>
                {
                    Assert.Equal("theirs", Items(TabOf(model, "Mine"))[0].Text);
                    Assert.Equal(2, combo.Items.Count);
                    Assert.True(model.UnloadPlugin("Into").Succeeded);
                    model.FlushToolRibbon();
                },
                () =>
                {
                    Assert.Single(split.Items);
                    Assert.Null(split.Current);
                    Assert.Equal(new object[] { "a" }, combo.Items);
                    Assert.Null(combo.Current);
                }
            );
        }

        [Fact]
        public void A_contextual_tab_is_in_green_after_the_others_and_leaves_Home_behind_it()
        {
            MainViewModel model = null;
            CadWorkspace workspace = null;
            RibbonTab tab = null;
            var plain = new RibbonTab { Title = "Plain" };

            WindowTests.InWindow(
                () =>
                {
                    model = Model();
                    workspace = new CadWorkspace { DataContext = model };
                    model.UsePlugins(_built.Manager(), false);
                    ComponentManager.Ribbon.Tabs.Add(plain);
                    tab = Tab("Picked", Button("do"));
                    tab.IsContextualTab = true;
                    ComponentManager.Ribbon.HideContextualTab(tab);
                    model.FlushToolRibbon();
                },
                () =>
                {
                    Assert.Empty(model.PluginContextTabs);
                    Assert.Equal("Plain", Assert.Single(model.PluginTabs).TabHeader);
                    ComponentManager.Ribbon.ShowContextualTab(tab, false, true);
                    model.FlushToolRibbon();
                },
                () =>
                {
                    Layout(workspace, 1600);
                    Assert.Equal("Picked", Assert.Single(model.PluginContextTabs).TabHeader);
                    Assert.Equal("Plain", Assert.Single(model.PluginTabs).TabHeader);
                    Assert.Same(TabOf(model, "Picked"), model.SelectedTab);
                    Assert.True(model.IsPluginContextTabSelected);
                    Assert.Same(tab, ComponentManager.Ribbon.ActiveTab);
                    Assert.Contains(Below<ToggleButton>(workspace), b =>
                        Equals(b.Content, "Picked") && b.IsVisible == false || Equals(b.Content, "Picked")
                    );
                    ComponentManager.Ribbon.HideContextualTab(tab);
                    model.FlushToolRibbon();
                },
                () =>
                {
                    Assert.Empty(model.PluginContextTabs);
                    Assert.True(model.IsHomeTabSelected);
                    Assert.False(model.IsPluginContextTabSelected);
                },
                () => workspace.DrawingCanvas.Dispose()
            );
        }

        [Fact]
        public void A_tools_buttons_of_the_quick_access_toolbar_are_in_the_title_bar_and_go_with_it()
        {
            var handler = new Handler();
            MainViewModel model = null;
            CadWorkspace workspace = null;
            RibbonButton quick = Button("Quick", handler);
            QuickAccessToolBarSource bar = null;

            WindowTests.InWindow(
                () =>
                {
                    model = Model();
                    workspace = new CadWorkspace { DataContext = model };
                    model.UsePlugins(_built.Manager(), false);
                    bar = ComponentManager.QuickAccessToolBar;
                    bar.AddStandardItem(quick);
                    model.FlushToolRibbon();
                },
                () =>
                {
                    Layout(workspace, 1600);
                    Button drawn = Below<Button>(workspace)
                        .Single(b => b.DataContext is ToolRibbonItemViewModel item && item.Text == "Quick");
                    Assert.True(drawn.IsEnabled);
                    drawn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Assert.Equal(new object[] { quick }, handler.Given);
                    quick.IsEnabled = false;
                    model.FlushToolRibbon();
                    Layout(workspace, 1600);
                    Assert.False(drawn.IsEnabled);
                    bar.RemoveStandardItem(quick);
                    model.FlushToolRibbon();
                },
                () => Assert.Empty(model.ToolQuickAccess),
                () => workspace.DrawingCanvas.Dispose()
            );
        }

        [Fact]
        public void A_folded_panel_whose_words_a_tool_shortens_is_full_again_at_the_same_width()
        {
            MainViewModel model = null;
            CadWorkspace workspace = null;
            RibbonButton long_ = Button(new string('W', 120));
            RibbonTab tab = null;

            OpenCAD2D.Wpf.RibbonPanel Panel() =>
                Below<RibbonStrip>(workspace)
                    .SelectMany(s => s.Children.OfType<OpenCAD2D.Wpf.RibbonPanel>())
                    .Single(p => p.Title == "Words panel");

            WindowTests.InWindow(
                () =>
                {
                    model = Model();
                    workspace = new CadWorkspace { DataContext = model };
                    model.UsePlugins(_built.Manager(), false);
                    tab = Tab("Words", long_);
                    model.FlushToolRibbon();
                },
                () => model.SelectedTab = TabOf(model, "Words"),
                () =>
                {
                    Layout(workspace, 700);
                    Assert.Equal(RibbonPanelSize.Collapsed, Panel().Size);
                    long_.Text = "W";
                    model.FlushToolRibbon();
                },
                () =>
                {
                    Layout(workspace, 700);
                    Assert.Equal(RibbonPanelSize.Full, Panel().Size);
                },
                () => workspace.DrawingCanvas.Dispose()
            );
        }
    }
}
