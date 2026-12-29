using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Input;
using OpenCAD2D.Hosting;
using OpenCAD2D.Plugins;
using OpenCAD2D.Ribbon;
using OpenCAD2D.UI;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    // What a tool's ribbon objects answer, as AutoCAD 2021's AdWindows did in accoreconsole, with no window.
    [Collection(DrawingCollection.Name)]
    public sealed class RibbonTests : IDisposable
    {
        public RibbonTests()
        {
            MgdHost.Register();
            ToolRibbon.Reset();
        }

        public void Dispose() => ToolRibbon.Reset();

        private sealed class Window : ICadRibbonWindow
        {
            internal int Changes { get; private set; }

            internal object Asked { get; private set; }

            public void RibbonChanged() => Changes++;

            public void ShowRibbonTab(object source) => Asked = source;

            public bool IsRibbonTabShown(string id) => id != "ID_TabLayout";
        }

        private sealed class Handler : ICommand
        {
            internal List<object> Given { get; } = new List<object>();

            internal bool Can { get; set; } = true;

            public event EventHandler CanExecuteChanged
            {
                add { }
                remove { }
            }

            public bool CanExecute(object parameter) => Can;

            public void Execute(object parameter) => Given.Add(parameter);
        }

        private static RibbonPanel Panel(string id, params RibbonItem[] items)
        {
            var source = new RibbonPanelSource { Title = id, Id = id };

            foreach (RibbonItem item in items)
            {
                source.Items.Add(item);
            }

            return new RibbonPanel { Source = source };
        }

        private static string Names(IEnumerable<CadToolItem> items) => string.Join(",", items.Select(i => i.Text));

        private static IEnumerable<RibbonTab> Made => ToolRibbon.Instance.Control.Tabs.Where(t => t.AppId == null);

        private static RibbonTab Home => ToolRibbon.Instance.Control.FindTab("ID_TabHome");

        [Fact]
        public void The_apps_own_tabs_are_listed_by_AutoCADs_ids_and_their_panels_by_title()
        {
            RibbonControl ribbon = ToolRibbon.Instance.Control;

            // The ids of the default workspace of AutoCAD 2021's acad.CUIX; Express Tools, Settings and Layout are ours.
            Assert.Equal(
                new[]
                {
                    "ID_TabHome",
                    "ID_TabInsert",
                    "ID_TabAnnotate",
                    "ID_TabParametric",
                    "ID_TabView",
                    "ID_TabManage",
                    "ID_TabOutput",
                    "ID_TabExpressTools",
                    "ID_TabSettings",
                    "ID_TabLayout",
                },
                ribbon.Tabs.Select(t => t.Id)
            );
            Assert.Equal("Home", Home.Title);
            Assert.Equal("Draw", Home.Panels[0].Source.Title);
            Assert.Equal("View", Home.Panels[Home.Panels.Count - 1].Source.Title);
            Assert.Same(Home, Home.Panels[0].Tab);
            Assert.Same(ribbon, Home.RibbonControl);
            Assert.Empty(Home.Panels[0].Source.Items);

            // AutoCAD's Add-ins tab is not there: a tool makes its own.
            Assert.Null(ribbon.FindTab("ID_ADDINSTAB"));
            Assert.Null(ribbon.FindTab("RBN_00012112"));

            // Nothing of the app's own is drawn over again.
            Assert.Empty(ToolRibbon.Instance.Read());
        }

        private static void Refused(Action change)
        {
            InvalidOperationException refused = Assert.Throws<InvalidOperationException>(change);
            Assert.Contains("the app's own", refused.Message);
        }

        [Fact]
        public void What_the_app_made_is_read_only_for_a_tool()
        {
            RibbonControl ribbon = ToolRibbon.Instance.Control;
            RibbonTab home = Home;
            RibbonPanel draw = home.Panels[0];
            int tabs = ribbon.Tabs.Count;
            int panels = home.Panels.Count;
            var mine = new RibbonTab();
            ribbon.Tabs.Add(mine);

            Refused(() => ribbon.Tabs.Remove(home));
            Refused(() => ribbon.Tabs.RemoveAt(0));
            Refused(() => ribbon.Tabs.Clear());
            Refused(() => ribbon.Tabs[0] = new RibbonTab());
            Refused(() => ribbon.Tabs.Move(0, 1));
            Refused(() => ribbon.Tabs.Move(tabs, 0));
            Refused(() => home.Title = "Mine");
            Refused(() => home.Id = "Mine");
            Refused(() => home.Name = "Mine");
            Refused(() => home.Description = "Mine");
            Refused(() => home.Tag = this);
            Refused(() => home.IsVisible = false);
            Refused(() => home.IsEnabled = false);
            Refused(() => home.Panels.Remove(draw));
            Refused(() => home.Panels.Clear());
            Refused(() => home.Panels[0] = new RibbonPanel());
            Refused(() => home.Panels.Move(0, 1));
            Refused(() => mine.Panels.Add(draw));
            Refused(() => draw.Source = new RibbonPanelSource());
            Refused(() => draw.IsVisible = false);
            Refused(() => draw.IsEnabled = false);
            Refused(() => draw.Id = "Mine");
            Refused(() => draw.Source.Title = "Mine");
            Refused(() => draw.Source.Id = "Mine");
            Refused(() => draw.Source.Tag = this);
            Refused(() => draw.Source.DialogLauncher = new RibbonButton());
            Refused(() => draw.Source.Items.Add(new RibbonButton()));

            // The same value again changes nothing and is no fault.
            home.Title = "Home";
            home.IsVisible = true;

            Assert.Equal(tabs + 1, ribbon.Tabs.Count);
            Assert.Equal(panels, home.Panels.Count);
            Assert.Equal("Draw", draw.Source.Title);
            Assert.Same(home, draw.Tab);
            ribbon.Tabs.Remove(mine);
        }

        [Fact]
        public void A_panel_a_tool_adds_to_an_app_tab_stands_after_the_apps_own_and_goes_with_the_tool()
        {
            RibbonTab home = Home;
            int own = home.Panels.Count;
            RibbonPanel first = Panel("first", new RibbonButton { Text = "a" });
            RibbonPanel second = Panel("second", new RibbonButton { Text = "b" });

            home.Panels.Add(first);
            home.Panels.Insert(0, second);

            Assert.Equal("Draw", home.Panels[0].Source.Title);
            Assert.Same(second, home.Panels[own]);
            Assert.Same(first, home.Panels[own + 1]);
            Assert.Same(home, first.Tab);
            Assert.Equal(
                "a",
                ((RibbonButton)ToolRibbon.Instance.Control.FindTab("ID_TabHome").Panels[own + 1].Source.Items[0]).Text
            );
            Assert.Equal(
                new[] { "second", "first" },
                Assert.Single(ToolRibbon.Instance.Read()).Panels.Select(p => p.Title)
            );

            home.Panels.Move(own + 1, own);
            Assert.Same(first, home.Panels[own]);

            ToolRibbon.Instance.Forget(new[] { typeof(RibbonTests).Assembly });
            Assert.Equal(own, home.Panels.Count);
            Assert.Empty(ToolRibbon.Instance.Read());
        }

        [Fact]
        public void A_handler_on_an_app_tab_goes_with_the_tool_that_added_it()
        {
            int heard = 0;
            RibbonTab home = Home;
            home.Activated += (s, e) => heard++;
            home.Deactivated += (s, e) => heard++;
            home.PropertyChanged += (s, e) => heard++;
            home.Panels.CollectionChanged += (s, e) => heard++;
            ToolRibbon.Instance.Control.Tabs.CollectionChanged += (s, e) => heard++;

            ApplicationServices.EventList.Forget(new[] { typeof(RibbonTests).Assembly });
            home.Panels.Add(new RibbonPanel());
            ToolRibbon.Instance.Control.Tabs.Add(new RibbonTab());
            ToolRibbon.Instance.TabShown("ID_TabHome");
            ToolRibbon.Instance.TabShown(null);

            Assert.Equal(0, heard);
        }

        [Fact]
        public void A_new_button_and_the_other_items_start_as_AutoCADs_do()
        {
            var button = new RibbonButton();
            Assert.Equal(RibbonItemSize.Standard, button.Size);
            Assert.False(button.ShowText);
            Assert.True(button.ShowImage);
            Assert.True(button.IsEnabled);
            Assert.True(button.IsVisible);
            Assert.False(button.IsCheckable);
            Assert.False(button.IsChecked);
            Assert.True(button.IsToolTipEnabled);
            Assert.Equal(Orientation.Horizontal, button.Orientation);
            Assert.Equal(string.Empty, button.Id);
            Assert.True(double.IsNaN(button.Width));

            Assert.True(new RibbonLabel().ShowText);
            Assert.False(new RibbonLabel().IsToolTipEnabled);
            var box = new RibbonTextBox();
            Assert.False(box.ShowImage);
            Assert.Equal(200, box.Width);
            Assert.Equal(100, box.MinWidth);
            Assert.True(box.AcceptTextOnLostFocus);
            Assert.True(box.IsEmptyTextValid);
            Assert.False(box.InvokesCommand);
            Assert.Null(box.TextValue);
            Assert.True(new RibbonToggleButton().IsCheckable);
            Assert.False(new RibbonToggleButton().CheckState);
            Assert.False(new RibbonCheckBox().IsChecked);
            Assert.Equal(RibbonSeparatorStyle.Line, new RibbonSeparator().SeparatorStyle);

            var tab = new RibbonTab();
            Assert.Null(tab.Title);
            Assert.True(tab.IsEnabled);
            Assert.True(tab.IsVisible);
            Assert.False(tab.IsActive);
            Assert.Equal(string.Empty, new RibbonPanel().Id);
        }

        [Fact]
        public void Items_are_found_by_id_case_apart_and_row_panels_are_walked_through()
        {
            var first = new RibbonButton { Id = "B1" };
            var row = new RibbonRowPanel { Id = "R" };
            row.Items.Add(new RibbonButton { Id = "B2" });
            RibbonPanel panel = Panel("S1", first, row, new RibbonRowBreak(), null);
            var tab = new RibbonTab { Id = "T" };
            tab.Panels.Add(panel);

            Assert.Same(tab, panel.Tab);
            Assert.Same(first, tab.FindItem("B1"));
            Assert.Equal("B2", tab.FindItem("B2", false).Id);
            Assert.Null(tab.FindItem("b1"));
            Assert.Null(tab.FindItem("R"));
            Assert.Throws<ArgumentNullException>(() => tab.FindItem(null));
            Assert.Same(panel, tab.FindPanel("S1"));
            Assert.Null(tab.FindPanel("s1"));
            Assert.NotNull(tab.FindItem("B2", out RibbonPanel parent));
            Assert.Same(panel, parent);

            var walked = new List<string>();

            foreach (RibbonItem item in panel.Source.GetItemEnumerator())
            {
                walked.Add(item.GetType().Name);
            }

            Assert.Equal(new[] { "RibbonButton", "RibbonButton", "RibbonRowBreak" }, walked);

            var other = new RibbonTab();
            other.Panels.Add(panel);
            Assert.Same(other, panel.Tab);
            Assert.Single(tab.Panels);
            Assert.Throws<ArgumentNullException>(() => tab.Panels.Add(null));
        }

        [Fact]
        public void A_change_raises_PropertyChanged_once_and_the_same_value_none()
        {
            var names = new List<string>();
            var button = new RibbonButton();
            button.PropertyChanged += (s, e) => names.Add(e.PropertyName);

            button.Text = "a";
            button.Text = "a";
            button.ShowText = true;
            button.Size = RibbonItemSize.Large;
            button.IsChecked = true;
            button.CommandParameter = "p";
            Assert.Equal(new[] { "Text", "ShowText", "Size", "IsChecked", "CommandParameter" }, names);
            Assert.True(button.IsChecked);

            var toggle = new RibbonToggleButton();
            var told = new List<string>();
            toggle.PropertyChanged += (s, e) => told.Add(e.PropertyName);
            toggle.CheckStateChanged += (s, e) => told.Add("event " + ReferenceEquals(s, toggle));
            toggle.IsChecked = true;
            Assert.Equal(new[] { "IsChecked", "event True", "CheckState" }, told);
            Assert.Throws<ArgumentException>(() => toggle.CheckState = null);
            Assert.True(toggle.IsChecked);

            var box = new RibbonTextBox { TextValue = "abc" };
            Assert.Null(box.Value);
            box.Value = 12;
            Assert.Equal("12", box.TextValue);
            box.Value = null;
            Assert.Equal(string.Empty, box.TextValue);
        }

        [Fact]
        public void The_ribbon_is_there_once_a_window_is_and_the_event_tells_it()
        {
            var seen = new List<bool>();
            EventHandler<RibbonItemEventArgs> initialized = (s, e) => seen.Add(ComponentManager.Ribbon != null);
            ComponentManager.ItemInitialized += initialized;

            try
            {
                Assert.Null(ComponentManager.Ribbon);
                Assert.Null(RibbonServices.RibbonPaletteSet);

                ToolRibbon.Instance.Attach(new Window());

                Assert.Equal(new[] { true }, seen);
                Assert.Same(ComponentManager.Ribbon, RibbonServices.RibbonPaletteSet.RibbonControl);
                Assert.Empty(Made);
                Assert.Equal("ID_TabHome", ComponentManager.Ribbon.ActiveTab.Id);
            }
            finally
            {
                ComponentManager.ItemInitialized -= initialized;
            }
        }

        [Fact]
        public void Tabs_are_shown_hidden_found_and_activated()
        {
            var window = new Window();
            ToolRibbon.Instance.Attach(window);
            RibbonControl ribbon = ComponentManager.Ribbon;
            var first = new RibbonTab { Id = "A", Title = "first" };
            var second = new RibbonTab { Id = "C", Title = "second" };
            var third = new RibbonTab { Id = "A", Title = "third" };
            var active = new List<string>();
            var events = new List<string>();
            ribbon.PropertyChanged += (s, e) => active.Add(e.PropertyName + " " + ribbon.ActiveTab?.Title);
            second.Activated += (s, e) => events.Add("activated");
            second.Deactivated += (s, e) => events.Add("deactivated");

            second.IsActive = true;
            Assert.False(second.IsActive);

            ribbon.Tabs.Add(first);
            ribbon.Tabs.Add(second);
            ribbon.Tabs.Add(third);
            Assert.Same(ribbon, first.RibbonControl);
            Assert.Equal("Home", ribbon.ActiveTab.Title);
            Assert.Same(first, ribbon.FindTab("A"));
            Assert.Null(ribbon.FindTab("a"));
            Assert.Throws<ArgumentNullException>(() => ribbon.FindTab(null));

            second.IsActive = true;
            Assert.Same(second, ribbon.ActiveTab);
            Assert.Same(second, window.Asked);
            second.IsVisible = false;
            Assert.Equal("Home", ribbon.ActiveTab.Title);
            Assert.False(second.IsActive);
            second.IsActive = true;
            Assert.Equal("Home", ribbon.ActiveTab.Title);
            Assert.Equal(new[] { "activated", "deactivated" }, events);
            Assert.Equal(new[] { "ActiveTab second", "ActiveTab Home" }, active);
            Assert.Equal(new[] { "first", "third" }, ToolRibbon.Instance.Read().Select(t => t.Title));

            ribbon.Tabs.Remove(second);
            Assert.Null(second.RibbonControl);
            second.IsVisible = true;
            ribbon.Tabs.Add(second);
            ribbon.ActiveTab = third;
            ribbon.Tabs.Remove(third);
            Assert.Equal("Home", ribbon.ActiveTab.Title);
            Assert.Equal(new[] { "first", "second" }, ToolRibbon.Instance.Read().Select(t => t.Title));
        }

        [Fact]
        public void A_handler_that_throws_as_the_user_picks_a_tab_stops_nothing()
        {
            ToolRibbon.Instance.Attach(new Window());
            var tab = new RibbonTab();
            tab.Activated += (s, e) => throw new InvalidOperationException("boom");
            ComponentManager.Ribbon.Tabs.Add(tab);

            ToolRibbon.Instance.TabShown(tab);

            Assert.Same(tab, ComponentManager.Ribbon.ActiveTab);
            ToolRibbon.Instance.TabShown(null);
            Assert.Null(ComponentManager.Ribbon.ActiveTab);
        }

        [Fact]
        public void The_window_reads_rows_the_slide_out_the_launcher_and_what_is_visible()
        {
            var rows = new RibbonRowPanel();
            rows.Items.Add(new RibbonButton { Text = "a" });
            rows.Items.Add(new RibbonRowBreak());
            rows.Items.Add(new RibbonButton { Text = "b" });
            rows.Items.Add(new RibbonRowBreak());
            RibbonPanel panel = Panel(
                "P",
                new RibbonButton { Text = "big", Size = RibbonItemSize.Large },
                rows,
                new RibbonSeparator { SeparatorStyle = RibbonSeparatorStyle.Spacer },
                new RibbonButton { Text = "hidden", IsVisible = false },
                new RibbonPanelBreak(),
                new RibbonLabel { Text = "more" }
            );
            panel.Source.DialogLauncher = new RibbonButton { Text = "open" };
            var tab = new RibbonTab { Title = "T" };
            tab.Panels.Add(panel);
            tab.Panels.Add(new RibbonPanel());
            tab.Panels.Add(new RibbonPanel { Source = new RibbonPanelSource(), IsVisible = false });
            ToolRibbon.Instance.Control.Tabs.Add(tab);

            CadToolPanel read = Assert.Single(Assert.Single(ToolRibbon.Instance.Read()).Panels);

            IReadOnlyList<CadToolItem> row = Assert.Single(read.Rows);
            Assert.Equal(
                new[] { CadToolItemKind.Button, CadToolItemKind.Rows, CadToolItemKind.Space },
                row.Select(i => i.Kind)
            );
            Assert.True(row[0].IsLarge);
            Assert.Equal(2, row[1].Rows.Count);
            Assert.Equal("b", Names(row[1].Rows[1]));
            Assert.Equal("more", Names(Assert.Single(read.SlideOutRows)));
            Assert.Equal("open", read.Launcher.Text);
        }

        [Fact]
        public void A_click_gives_the_item_to_the_handler_and_turns_what_turns()
        {
            var handler = new Handler();
            var button = new RibbonButton { CommandHandler = handler, CommandParameter = "p" };
            var toggle = new RibbonToggleButton { CommandHandler = handler };
            var check = new RibbonCheckBox { CommandHandler = handler };
            var checkable = new RibbonButton { IsCheckable = true, CommandHandler = handler };
            var box = new RibbonTextBox { CommandHandler = handler, IsEmptyTextValid = false };
            var tab = new RibbonTab();
            tab.Panels.Add(Panel("P", button, toggle, check, checkable, box));
            ToolRibbon.Instance.Control.Tabs.Add(tab);
            IReadOnlyList<CadToolItem> read = ToolRibbon.Instance.Read()[0].Panels[0].Rows[0];

            foreach (CadToolItem item in read.Take(4))
            {
                item.Click();
            }

            Assert.Equal(new object[] { button, toggle, check, checkable }, handler.Given);
            Assert.True(toggle.IsChecked);
            Assert.True(check.IsChecked);
            Assert.True(checkable.IsChecked);
            Assert.False(button.IsChecked);

            read[4].Enter("12");
            Assert.Equal("12", box.TextValue);
            Assert.Equal("12", box.Value);
            Assert.Equal(4, handler.Given.Count);
            box.InvokesCommand = true;
            read[4].Enter(string.Empty);
            Assert.Equal("12", box.TextValue);
            read[4].Enter("13");
            Assert.Same(box, handler.Given[4]);

            handler.Can = false;
            read[0].Click();
            Assert.Equal(5, handler.Given.Count);
        }

        [Fact]
        public void Unloading_takes_what_the_tool_made_and_leaves_what_another_put_in()
        {
            var mine = new RibbonButton { Text = "mine" };
            RibbonPanel shared = Panel("Shared", mine);
            var tab = new RibbonTab { Title = "T" };
            tab.Panels.Add(shared);
            var alone = new RibbonTab { Title = "alone" };
            alone.Panels.Add(Panel("A", new RibbonButton()));
            ToolRibbon.Instance.Control.Tabs.Add(tab);
            ToolRibbon.Instance.Control.Tabs.Add(alone);
            Assert.Same(typeof(RibbonTests).Assembly, tab.Owner);

            var others = new RibbonButton { Text = "theirs" };
            shared.Source.Items.Add(others);
            others.Owner = typeof(SampleTool.Commands).Assembly;

            ToolRibbon.Instance.Forget(new[] { typeof(RibbonTests).Assembly });

            RibbonTab left = Assert.Single(Made);
            Assert.Same(tab, left);
            Assert.Same(others, Assert.Single(shared.Source.Items));

            ToolRibbon.Instance.Forget(new[] { typeof(SampleTool.Commands).Assembly });
            Assert.Empty(Made);
        }
    }
}
