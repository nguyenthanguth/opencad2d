using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using OpenCAD2D.Hosting;
using OpenCAD2D.Plugins;
using OpenCAD2D.UI;
using OpenCAD2D.UI.ToolBars;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    // The lists, list buttons, contextual tabs and quick access toolbar of a tool's ribbon, as AutoCAD 2021's AdWindows
    // answered in accoreconsole: with no window, and, for what an item does once drawn, under a window never shown.
    [Collection(DrawingCollection.Name)]
    public sealed class RibbonListTests : IDisposable
    {
        public RibbonListTests()
        {
            MgdHost.Register();
            ToolRibbon.Reset();
        }

        public void Dispose() => ToolRibbon.Reset();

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

        private static RibbonButton Button(string text) => new RibbonButton { Text = text, Id = "id" + text };

        // Puts the items on a tab of a tool's own and has the ribbon read, as a window that draws it does.
        private static IReadOnlyList<CadToolItem> Drawn(params RibbonItem[] items)
        {
            var source = new RibbonPanelSource { Title = "P" };

            foreach (RibbonItem item in items)
            {
                source.Items.Add(item);
            }

            var tab = new RibbonTab { Title = "T" };
            tab.Panels.Add(new RibbonPanel { Source = source });
            ToolRibbon.Instance.Control.Tabs.Add(tab);
            return ToolRibbon.Instance.Read().Single(t => ReferenceEquals(t.Source, tab)).Panels[0].Rows[0];
        }

        private static List<string> Changes(Action<EventHandler<RibbonPropertyChangedEventArgs>> subscribe)
        {
            var seen = new List<string>();
            subscribe((s, e) => seen.Add(Text(e.OldValue) + ">" + Text(e.NewValue)));
            return seen;
        }

        private static string Text(object value) => value is RibbonItem item ? item.Text : value?.ToString() ?? "null";

        [Fact]
        public void A_new_list_button_has_the_defaults_AutoCAD_gives_it()
        {
            var split = new RibbonSplitButton();
            var menu = new RibbonMenuButton();
            var radio = new RibbonRadioButtonGroup();

            Assert.True(split.IsSplit);
            Assert.True(split.IsSynchronizedWithCurrentItem);
            Assert.Equal(RibbonImageSize.Large, split.ListImageSize);
            Assert.Equal(RibbonSplitButtonListStyle.List, split.ListStyle);
            Assert.Equal(RibbonListButton.RibbonListButtonSynchronizeOption.All, split.SynchronizeOption);
            Assert.Null(split.Current);
            Assert.False(menu.IsSplit);
            Assert.False(menu.IsSynchronizedWithCurrentItem);
            Assert.False(radio.IsSplit);
            Assert.True(radio.IsSynchronizedWithCurrentItem);

            var item = new RibbonMenuItem();
            Assert.Equal(200, item.Width);
            Assert.Equal(100, item.MinWidth);
            Assert.False(item.HasItems);

            var combo = new RibbonCombo();
            Assert.Equal(200, combo.Width);
            Assert.False(combo.ShowImage);
            Assert.False(combo.IsEditable);
            Assert.True(combo.IsTextSearchEnabled);
            Assert.Null(combo.EditableText);
            Assert.Equal(360, combo.MaxDropDownHeight);

            var gallery = new RibbonGallery();
            Assert.Equal(GalleryDisplayMode.Window, gallery.DisplayMode);
            Assert.Equal(320, gallery.MaxDropDownHeight);
            Assert.Equal(1, gallery.RowsInWindowMode);
            Assert.True(double.IsNaN(gallery.ItemWidth));
        }

        [Fact]
        public void Each_list_takes_its_own_kinds_of_item_and_no_other()
        {
            var split = new RibbonSplitButton();
            split.Items.Add(new RibbonSeparator());
            split.Items.Add(new RibbonToggleButton());
            split.Items.Add(new RibbonMenuItem());
            Assert.Throws<InvalidOperationException>(() => split.Items.Add(null));
            Assert.Throws<InvalidOperationException>(() => split.Items.Add(new RibbonLabel()));
            Assert.Throws<InvalidOperationException>(() => split.Items.Add(new RibbonTextBox()));

            var menu = new RibbonMenuButton();
            Assert.Throws<InvalidOperationException>(() => menu.Items.Add(new RibbonButton()));
            menu.Items.Add(new RibbonMenuItem());

            var item = new RibbonMenuItem();
            Assert.Throws<InvalidOperationException>(() => item.Items.Add(new RibbonButton()));
            item.Items.Add(new RibbonMenuItem());
            Assert.True(item.HasItems);

            var radio = new RibbonRadioButtonGroup();
            Assert.Throws<InvalidOperationException>(() => radio.Items.Add(new RibbonButton()));
            radio.Items.Add(new RibbonToggleButton());
            Assert.Single(radio.Items);
        }

        [Fact]
        public void A_split_buttons_current_item_is_one_of_its_items_and_stays_when_taken_out()
        {
            var split = new RibbonSplitButton { Text = "own" };
            List<string> changes = Changes(h => split.CurrentChanged += h);
            var names = new List<string>();
            split.PropertyChanged += (s, e) => names.Add(e.PropertyName);
            RibbonButton a = Button("a");
            RibbonButton b = Button("b");

            split.Items.Add(a);
            split.Items.Add(b);
            Assert.Null(split.Current);
            split.Current = b;
            Assert.Same(b, split.Current);
            Assert.Equal(new[] { string.Empty, "Current" }, names);
            split.Current = b;
            Assert.Equal(2, names.Count);
            split.Current = Button("c");
            Assert.Null(split.Current);
            split.Current = a;
            split.Items.Remove(a);
            Assert.Same(a, split.Current);
            split.Items.Insert(0, Button("c"));
            split.Items.Clear();
            Assert.Same(a, split.Current);

            // Not drawn yet: no event.
            Assert.Empty(changes);
            Assert.Equal("own", split.Text);
        }

        [Fact]
        public void A_list_button_not_synchronized_keeps_no_current_item()
        {
            var menu = new RibbonMenuButton();
            var item = new RibbonMenuItem();
            menu.Items.Add(item);
            menu.Current = item;
            Assert.Null(menu.Current);

            var split = new RibbonSplitButton { IsSynchronizedWithCurrentItem = false };
            RibbonButton a = Button("a");
            split.Items.Add(a);
            split.Current = a;
            Assert.Null(split.Current);
        }

        [Fact]
        public void Once_drawn_the_first_item_is_current_and_a_change_is_told()
        {
            var split = new RibbonSplitButton { Text = "own", ShowText = true };
            RibbonButton a = Button("a");
            RibbonButton b = Button("b");
            split.Items.Add(a);
            split.Items.Add(b);
            var combo = new RibbonCombo();
            combo.Items.Add("x");
            combo.Items.Add("y");
            var gallery = new RibbonGallery();
            gallery.Items.Add(Button("g"));
            var menu = new RibbonMenuButton();
            menu.Items.Add(new RibbonMenuItem());
            List<string> splits = Changes(h => split.CurrentChanged += h);
            List<string> combos = Changes(h => combo.CurrentChanged += h);

            IReadOnlyList<CadToolItem> read = Drawn(split, combo, gallery, menu);

            Assert.Same(a, split.Current);
            Assert.Equal("x", combo.Current);
            Assert.Same(gallery.Items[0], gallery.Current);
            Assert.Null(menu.Current);
            Assert.Empty(splits);
            Assert.Empty(combos);
            Assert.Equal("a", read[0].Text);
            Assert.Equal("own", split.Text);
            Assert.Equal(CadToolItemKind.DropDown, read[0].Kind);
            Assert.True(read[0].IsSplit);
            Assert.False(read[3].IsSplit);

            split.Current = b;
            combo.Current = "y";
            combo.Items.Remove("y");

            Assert.Equal(new[] { "a>b" }, splits);
            Assert.Equal(new[] { "x>y", "y>null" }, combos);
            Assert.Null(combo.Current);
            split.Items.Remove(b);
            Assert.Same(b, split.Current);
        }

        [Fact]
        public void A_combo_takes_what_is_not_in_its_items_and_its_typed_text_is_another_thing()
        {
            var combo = new RibbonCombo();
            var texts = new List<string>();
            combo.EditableTextChanged += (s, e) => texts.Add(Text(e.OldValue) + ">" + Text(e.NewValue));
            combo.Items.Add("a");
            combo.Current = "zz";
            Assert.Equal("zz", combo.Current);
            combo.EditableText = "q";
            Assert.Equal("zz", combo.Current);
            combo.Items.Clear();
            Assert.Equal("zz", combo.Current);
            Assert.Equal(new[] { "null>q" }, texts);
        }

        [Fact]
        public void A_click_on_a_split_button_runs_the_current_items_command_or_the_buttons()
        {
            var own = new Handler();
            var first = new Handler();
            var split = new RibbonSplitButton { CommandHandler = own };
            RibbonButton a = Button("a");
            a.CommandHandler = first;
            RibbonButton bare = Button("bare");
            split.Items.Add(a);
            split.Items.Add(bare);
            CadToolItem read = Drawn(split)[0];

            read.Click();
            Assert.Equal(new object[] { a }, first.Given);
            Assert.Empty(own.Given);

            split.Current = bare;
            read.Click();
            Assert.Equal(new object[] { bare }, own.Given);

            split.IsSynchronizedWithCurrentItem = false;
            read.Click();
            Assert.Equal(new object[] { bare, split }, own.Given);
        }

        [Fact]
        public void A_pick_in_the_list_makes_the_item_current_and_runs_it()
        {
            var own = new Handler();
            var second = new Handler();
            var split = new RibbonSplitButton { CommandHandler = own };
            RibbonButton a = Button("a");
            RibbonButton b = Button("b");
            b.CommandHandler = second;
            split.Items.Add(a);
            split.Items.Add(new RibbonSeparator());
            split.Items.Add(b);
            CadToolItem read = Drawn(split)[0];
            List<string> changes = Changes(h => split.CurrentChanged += h);

            Assert.True(read.Choices[1].IsSeparator);
            read.Choices[2].Pick();

            Assert.Same(b, split.Current);
            Assert.Equal(new object[] { b }, second.Given);
            Assert.Empty(own.Given);
            Assert.Equal(new[] { "a>b" }, changes);
        }

        [Fact]
        public void A_menu_button_lists_its_items_with_the_menus_under_them()
        {
            var handler = new Handler();
            var menu = new RibbonMenuButton
            {
                Text = "menu",
                ShowText = true,
                CommandHandler = handler,
            };
            var outer = new RibbonMenuItem { Text = "outer" };
            var inner = new RibbonMenuItem { Text = "inner", Id = "IN" };
            outer.Items.Add(inner);
            menu.Items.Add(outer);
            CadToolItem read = Drawn(menu)[0];

            Assert.Equal("menu", read.Text);
            Assert.Null(read.Click);
            Assert.Null(read.Choices[0].Pick);
            read.Choices[0].Children[0].Pick();
            Assert.Equal(new object[] { inner }, handler.Given);
        }

        [Fact]
        public void Of_a_radio_group_one_button_is_on_once_drawn()
        {
            var radio = new RibbonRadioButtonGroup();
            var a = new RibbonToggleButton { Text = "a" };
            var b = new RibbonToggleButton { Text = "b" };
            var c = new RibbonToggleButton { Text = "c" };
            radio.Items.Add(a);
            radio.Items.Add(b);
            radio.Items.Add(c);

            // Not drawn: setting the current one turns nothing, turning one on makes it current.
            radio.Current = b;
            Assert.False(b.IsChecked);
            a.IsChecked = true;
            Assert.Same(a, radio.Current);
            Assert.False(b.IsChecked);

            // Turning off the one that is on turns the first other on.
            b.IsChecked = true;
            Assert.False(a.IsChecked);
            b.IsChecked = false;
            Assert.Same(a, radio.Current);
            Assert.True(a.IsChecked);
            c.IsChecked = true;
            c.IsChecked = false;
            Assert.Same(a, radio.Current);
        }

        [Fact]
        public void A_drawn_radio_group_turns_its_buttons_with_its_current_one_and_a_click_runs_it()
        {
            var group = new Handler();
            var radio = new RibbonRadioButtonGroup { CommandHandler = group };
            var a = new RibbonToggleButton { Text = "a" };
            var b = new RibbonToggleButton { Text = "b" };
            radio.Items.Add(a);
            radio.Items.Add(b);
            List<string> changes = Changes(h => radio.CurrentChanged += h);
            CadToolItem read = Drawn(radio)[0];

            Assert.Equal(CadToolItemKind.Rows, read.Kind);
            Assert.True(a.IsChecked);
            radio.Current = b;
            Assert.False(a.IsChecked);
            Assert.True(b.IsChecked);

            // A click on the one that is on turns it off and the other on, as measured.
            read.Rows[0][1].Click();
            Assert.Same(a, radio.Current);
            Assert.Equal(new object[] { b }, group.Given);
            Assert.Equal(new[] { "a>b", "b>a" }, changes);
        }

        [Fact]
        public void A_gallery_click_makes_the_item_current_and_runs_it_or_the_gallery()
        {
            var own = new Handler();
            var second = new Handler();
            var gallery = new RibbonGallery { CommandHandler = own };
            RibbonButton a = Button("a");
            RibbonButton b = Button("b");
            b.CommandHandler = second;
            gallery.Items.Add(a);
            gallery.Items.Add(b);
            List<string> changes = Changes(h => gallery.CurrentChanged += h);
            CadToolItem read = Drawn(gallery)[0];

            Assert.Equal(CadToolItemKind.Gallery, read.Kind);
            read.Choices[0].Pick();
            Assert.Equal(new object[] { a }, own.Given);
            Assert.Empty(changes);
            read.Choices[1].Pick();
            Assert.Same(b, gallery.Current);
            Assert.Equal(new object[] { b }, second.Given);
            Assert.Equal(new[] { "a>b" }, changes);
        }

        [Fact]
        public void A_gallery_is_drawn_as_its_display_mode_says()
        {
            var box = new RibbonGallery { DisplayMode = GalleryDisplayMode.ComboBox };
            var large = new RibbonGallery { DisplayMode = GalleryDisplayMode.LargeButton };
            var small = new RibbonGallery { DisplayMode = GalleryDisplayMode.StandardButton };

            foreach (RibbonGallery gallery in new[] { box, large, small })
            {
                gallery.Items.Add(Button("a"));
            }

            IReadOnlyList<CadToolItem> read = Drawn(box, large, small);

            Assert.Equal(CadToolItemKind.Combo, read[0].Kind);
            Assert.Equal(CadToolItemKind.DropDown, read[1].Kind);
            Assert.True(read[1].IsLarge);
            Assert.False(read[2].IsLarge);
            Assert.Null(read[2].Click);
        }

        [Fact]
        public void A_combo_box_picks_its_current_item_and_runs_nothing()
        {
            var handler = new Handler();
            var combo = new RibbonCombo { CommandHandler = handler };
            RibbonButton a = Button("a");
            RibbonButton b = Button("b");
            b.CommandHandler = handler;
            combo.Items.Add(a);
            combo.Items.Add(b);
            CadToolItem read = Drawn(combo)[0];

            Assert.Equal(CadToolItemKind.Combo, read.Kind);
            Assert.Equal(0, read.Selected);
            Assert.Null(read.Enter);
            read.Choices[1].Pick();
            Assert.Same(b, combo.Current);
            Assert.Empty(handler.Given);
        }

        [Fact]
        public void Typed_words_of_an_editable_box_are_taken_and_run_its_command()
        {
            var handler = new Handler();
            var combo = new RibbonCombo { IsEditable = true, CommandHandler = handler };
            combo.Items.Add("a");
            CadToolItem read = Drawn(combo)[0];

            read.Enter("typed");

            Assert.Equal("typed", combo.EditableText);
            Assert.Equal(new object[] { combo }, handler.Given);
        }

        [Fact]
        public void Items_under_an_item_are_found_where_sub_items_are_asked_for()
        {
            var split = new RibbonSplitButton { Id = "SP" };
            split.Items.Add(new RibbonButton { Id = "SUB" });
            var combo = new RibbonCombo { Id = "CB" };
            combo.Items.Add(new RibbonButton { Id = "INCOMBO" });
            var menu = new RibbonMenuButton();
            var outer = new RibbonMenuItem();
            outer.Items.Add(new RibbonMenuItem { Id = "DEEP" });
            menu.Items.Add(outer);
            var rows = new RibbonRowPanel();
            rows.Items.Add(split);
            rows.Items.Add(combo);
            rows.Items.Add(menu);
            Drawn(rows);
            RibbonControl ribbon = ToolRibbon.Instance.Control;

            Assert.Null(ribbon.FindItem("SUB", false, false));
            Assert.Null(ribbon.FindItem("INCOMBO", false));
            Assert.Equal("SUB", ribbon.FindItem("SUB", false, true).Id);
            Assert.Equal("INCOMBO", ribbon.FindItem("INCOMBO", false, true).Id);
            Assert.Equal("DEEP", ribbon.FindItem("DEEP", false, true).Id);
            Assert.Same(split, ribbon.FindItem("SP", false, true));
            Assert.Equal(new RibbonItem[] { split, combo, menu }, rows.Items);
        }

        [Fact]
        public void A_contextual_tab_is_shown_from_when_it_is_added_and_hidden_and_shown_by_its_own_calls()
        {
            RibbonControl ribbon = ToolRibbon.Instance.Control;
            var tab = new RibbonTab { Title = "C", IsContextualTab = true };
            ribbon.Tabs.Add(tab);
            var names = new List<string>();
            tab.PropertyChanged += (s, e) => names.Add(e.PropertyName);
            ribbon.ActiveTab = ribbon.FindTab("ID_TabHome");

            Assert.True(tab.IsVisible);
            ribbon.ShowContextualTab(tab, false, false);
            Assert.NotSame(tab, ribbon.ActiveTab);
            ribbon.ShowContextualTab(tab, false, true);
            Assert.Same(tab, ribbon.ActiveTab);
            ribbon.HideContextualTab(tab);
            Assert.False(tab.IsVisible);
            Assert.Equal("ID_TabHome", ribbon.ActiveTab.Id);
            ribbon.ShowContextualTab(tab, true, true);
            Assert.True(tab.IsMergedContextualTab);
            Assert.True(tab.IsVisible);
            Assert.Same(tab, ribbon.ActiveTab);
            ribbon.HideContextualTab(tab);
            Assert.True(tab.IsMergedContextualTab);
            Assert.Contains("IsVisible", names);
        }

        [Fact]
        public void Showing_a_tab_adds_it_and_makes_it_contextual()
        {
            RibbonControl ribbon = ToolRibbon.Instance.Control;
            var tab = new RibbonTab { Title = "N" };
            int tabs = ribbon.Tabs.Count;

            ribbon.ShowContextualTab(tab, false, false);

            Assert.Equal(tabs + 1, ribbon.Tabs.Count);
            Assert.True(tab.IsContextualTab);
            Assert.True(tab.IsVisible);
            Assert.Same(ribbon, tab.RibbonControl);
            Assert.True(ToolRibbon.Instance.Read().Single().IsContextual);
            ribbon.HideContextualTab(tab);
            Assert.Empty(ToolRibbon.Instance.Read());
            Assert.Equal(tabs + 1, ribbon.Tabs.Count);
            Assert.Throws<ArgumentNullException>(() => ribbon.ShowContextualTab(null, false, false));
            Assert.Throws<ArgumentNullException>(() => ribbon.HideContextualTab(null));
            Assert.Throws<InvalidOperationException>(() =>
                ribbon.ShowContextualTab(ribbon.FindTab("ID_TabHome"), false, false)
            );
        }

        [Fact]
        public void The_quick_access_toolbar_takes_each_id_once_and_no_null()
        {
            QuickAccessToolBarSource bar = ComponentManager.QuickAccessToolBar;
            RibbonButton a = Button("a");

            Assert.Equal("QuickAccessToolBar", bar.Id);
            bar.Items.Add(a);
            Assert.Throws<ArgumentException>(() => bar.Items.Add(a));
            Assert.Throws<ArgumentException>(() => bar.AddStandardItem(a));
            Assert.Throws<ArgumentNullException>(() => bar.Items.Add(null));
            Assert.Throws<ArgumentException>(() => bar.RemoveStandardItem(a));
            var noid = new RibbonButton();
            bar.Items.Add(noid);
            bar.Items.Add(noid);
            RibbonButton b = Button("b");
            bar.AddStandardItem(b);
            Assert.Equal(4, bar.Items.Count);
            bar.RemoveStandardItem(b);
            Assert.Equal(3, bar.Items.Count);
        }

        [Fact]
        public void The_quick_access_toolbar_draws_its_buttons_and_lists()
        {
            var handler = new Handler();
            RibbonButton a = Button("a");
            a.CommandHandler = handler;
            QuickAccessToolBarSource bar = ComponentManager.QuickAccessToolBar;
            bar.Items.Add(a);
            bar.Items.Add(new RibbonLabel());
            var split = new RibbonSplitButton();
            split.Items.Add(Button("s"));
            bar.Items.Add(split);

            IReadOnlyList<CadToolItem> read = ToolRibbon.Instance.ReadQuickAccess();

            Assert.Equal(new[] { CadToolItemKind.Button, CadToolItemKind.DropDown }, read.Select(i => i.Kind));
            read[0].Click();
            Assert.Equal(new object[] { a }, handler.Given);
        }

        [Fact]
        public void Drawing_a_radio_group_runs_no_code_of_a_tool()
        {
            var radio = new RibbonRadioButtonGroup();
            var a = new RibbonToggleButton();
            radio.Items.Add(a);
            a.CheckStateChanged += (s, e) => throw new InvalidOperationException("boom");

            CadToolItem read = Drawn(radio)[0];

            Assert.True(a.IsChecked);
            Assert.Single(read.Rows[0]);
        }

        [Fact]
        public void Buttons_that_turn_each_other_off_end()
        {
            var radio = new RibbonRadioButtonGroup();
            var a = new RibbonToggleButton();
            var b = new RibbonToggleButton();
            radio.Items.Add(a);
            radio.Items.Add(b);

            foreach (RibbonToggleButton toggle in new[] { a, b })
            {
                toggle.CheckStateChanged += (s, e) => toggle.IsChecked = false;
            }

            a.IsChecked = true;

            Assert.False(a.IsChecked && b.IsChecked);
        }

        [Fact]
        public void A_change_of_a_list_is_told_to_the_window()
        {
            var combo = new RibbonCombo();
            var split = new RibbonSplitButton();
            split.Items.Add(Button("a"));
            split.Items.Add(Button("b"));
            Drawn(combo, split);
            var window = new Counting();
            ToolRibbon.Instance.Attach(window);
            int before = window.Changes;

            combo.Items.Add("x");
            Assert.True(window.Changes > before);
            before = window.Changes;
            split.Current = split.Items[1];
            Assert.True(window.Changes > before);
        }

        private sealed class Counting : ICadRibbonWindow
        {
            internal int Changes { get; private set; }

            public void RibbonChanged() => Changes++;

            public void ShowRibbonTab(object source) { }

            public bool IsRibbonTabShown(string id) => true;
        }

        [Fact]
        public void Clear_takes_the_current_item_of_a_drawn_list_and_a_refill_picks_none()
        {
            var combo = new RibbonCombo();
            RibbonButton a = Button("a");
            combo.Items.Add(a);
            combo.Items.Add(Button("b"));
            var other = new RibbonCombo();
            other.Items.Add(Button("x"));
            var gallery = new RibbonGallery();
            gallery.Items.Add(Button("g"));
            var split = new RibbonSplitButton();
            split.Items.Add(Button("s"));
            Drawn(combo, other, gallery, split);
            other.Current = "not in it";
            List<string> seen = Changes(h => combo.CurrentChanged += h);

            combo.Items.Clear();
            combo.Items.Add(a);

            Assert.Null(combo.Current);
            Assert.Equal(new[] { "a>null" }, seen);

            other.Items.Clear();
            gallery.Items.Clear();
            split.Items.Clear();

            Assert.Null(other.Current);
            Assert.Null(gallery.Current);
            Assert.Equal("s", split.Current.Text);
        }

        [Fact]
        public void No_current_button_of_a_radio_group_leaves_the_buttons_as_they_are()
        {
            var radio = new RibbonRadioButtonGroup();
            var left = new RibbonToggleButton { Text = "left" };
            var right = new RibbonToggleButton { Text = "right" };
            radio.Items.Add(left);
            radio.Items.Add(right);
            Drawn(radio);

            radio.Current = null;

            Assert.Null(radio.Current);
            Assert.True(left.IsChecked);
            Assert.False(right.IsChecked);
        }

        [Fact]
        public void A_drawn_editable_box_takes_the_words_of_what_is_made_current_before_it_tells_of_it()
        {
            var combo = new RibbonCombo { IsEditable = true };
            RibbonButton a = Button("a");
            RibbonButton b = Button("b");
            combo.Items.Add(a);
            combo.Items.Add(b);
            var plain = new RibbonCombo();
            plain.Items.Add(Button("p"));
            plain.Items.Add(Button("q"));
            Drawn(combo, plain);
            Assert.Null(combo.EditableText);
            var seen = new List<string>();
            combo.EditableTextChanged += (s, e) => seen.Add("text " + e.NewValue);
            combo.CurrentChanged += (s, e) => seen.Add("current " + Text(e.NewValue));

            combo.Current = b;

            Assert.Equal("b", combo.EditableText);
            Assert.Equal(new[] { "text b", "current b" }, seen);

            combo.Current = null;
            Assert.Equal("b", combo.EditableText);
            combo.Current = a;
            combo.EditableText = "typed";
            combo.Items.Remove(a);
            Assert.Equal("typed", combo.EditableText);
            combo.Current = b;
            combo.Items.Remove(b);
            Assert.Equal(string.Empty, combo.EditableText);

            plain.Current = plain.Items[1];
            Assert.Null(plain.EditableText);
        }

        [Fact]
        public void An_item_is_put_neither_into_its_own_list_nor_into_a_list_under_it()
        {
            var menu = new RibbonMenuItem { Text = "one" };
            var two = new RibbonMenuItem { Text = "two" };
            var three = new RibbonMenuItem { Text = "three" };
            menu.Items.Add(two);
            two.Items.Add(three);
            var split = new RibbonSplitButton();
            var inner = new RibbonSplitButton();
            split.Items.Add(inner);
            var combo = new RibbonCombo();
            var rows = new RibbonRowPanel();
            var button = new RibbonSplitButton();
            rows.Items.Add(button);
            combo.Items.Add(rows);

            foreach (
                Action add in new Action[]
                {
                    () => menu.Items.Add(menu),
                    () => three.Items.Add(menu),
                    () => three.Items.Insert(0, two),
                    () => split.Items.Add(split),
                    () => inner.Items.Add(split),
                    () => split.Items[0] = split,
                    () => combo.Items.Add(combo),
                    () => rows.Items.Add(rows),
                    () => button.Items.Add(button),
                }
            )
            {
                InvalidOperationException refused = Assert.Throws<InvalidOperationException>(add);
                Assert.Contains("its own list", refused.Message);
            }

            Assert.Empty(three.Items);
            Assert.Same(inner, split.Items.Single());
            Assert.Same(rows, combo.Items.Single());

            // One item in two lists is no ring.
            var both = new RibbonMenuItem();
            menu.Items.Add(both);
            two.Items.Add(both);
        }

        [Fact]
        public void Every_kind_of_list_is_made_and_changed_with_no_window_and_no_drawing()
        {
            var split = new RibbonSplitButton();
            split.Items.Add(Button("a"));
            split.Current = (RibbonItem)split.Items[0];
            var menu = new RibbonMenuButton();
            menu.Items.Add(new RibbonMenuItem { Text = "m" });
            var radio = new RibbonRadioButtonGroup();
            radio.Items.Add(new RibbonToggleButton { Text = "t", IsChecked = true });
            var combo = new RibbonCombo { IsEditable = true };
            combo.Items.Add("x");
            combo.Current = "x";
            var gallery = new RibbonGallery();
            gallery.Items.Add(Button("g"));
            var tab = new RibbonTab { Title = "None", Id = "NONE" };
            var source = new RibbonPanelSource { Title = "P" };

            foreach (RibbonItem item in new RibbonItem[] { split, menu, radio, combo, gallery })
            {
                source.Items.Add(item);
            }

            tab.Panels.Add(new RibbonPanel { Source = source });
            var ribbon = new RibbonControl();

            ribbon.ShowContextualTab(tab, false, true);
            ribbon.HideContextualTab(tab);
            ComponentManager.QuickAccessToolBar.AddStandardItem(new RibbonButton { Id = "Q" });
            split.Items.Clear();
            combo.Items.Clear();
            radio.Items.Clear();

            Assert.Null(ComponentManager.Ribbon);
        }

        [Fact]
        public void A_click_on_the_lit_button_of_three_turns_the_first_other_on_and_ends()
        {
            var ran = new Handler();
            var radio = new RibbonRadioButtonGroup { CommandHandler = ran };
            var first = new RibbonToggleButton { Text = "1", ShowText = true };
            var second = new RibbonToggleButton { Text = "2", ShowText = true };
            var third = new RibbonToggleButton { Text = "3", ShowText = true };
            radio.Items.Add(first);
            radio.Items.Add(second);
            radio.Items.Add(third);
            IReadOnlyList<CadToolItem> row = Drawn(radio)[0].Rows[0];
            List<string> seen = Changes(h => radio.CurrentChanged += h);

            row[0].Click();
            row[2].Click();
            row[2].Click();

            Assert.Same(first, radio.Current);
            Assert.Equal(new[] { "1>2", "2>3", "3>1" }, seen);
            Assert.Equal(new[] { true, false, false }, new[] { first.IsChecked, second.IsChecked, third.IsChecked });
            Assert.Equal(new object[] { first, third, third }, ran.Given);
        }

        [Fact]
        public void A_pick_of_an_item_that_left_the_list_while_it_was_dropped_runs_it_and_keeps_the_current_one()
        {
            var ran = new Handler();
            var split = new RibbonSplitButton { CommandHandler = ran };
            RibbonButton first = Button("first");
            RibbonButton second = Button("second");
            split.Items.Add(first);
            split.Items.Add(second);
            var other = new RibbonSplitButton();
            CadToolItem read = Drawn(split)[0];
            List<string> seen = Changes(h => split.CurrentChanged += h);

            // The menu is down; the tool moves the item to another button before it is clicked.
            split.Items.Remove(second);
            other.Items.Add(second);
            read.Choices[1].Pick();

            Assert.Same(first, split.Current);
            Assert.Empty(seen);
            Assert.Equal(new object[] { second }, ran.Given);
        }
    }
}
