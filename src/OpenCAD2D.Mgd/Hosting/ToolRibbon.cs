using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows.Controls;
using System.Windows.Media;
using OpenCAD2D.Plugins;
using OpenCAD2D.UI;
using OpenCAD2D.UI.ToolBars;

namespace OpenCAD2D.Hosting
{
    // The ribbon tools make (OpenCAD2D.UI), one for the process as AutoCAD's: it keeps the RibbonControl, tells the window
    // when something changed, gives it a reading of what is shown, and takes away what a tool made as the tool is unloaded.
    internal sealed class ToolRibbon : ICadToolRibbon
    {
        private ICadRibbonWindow _window;
        private RibbonControl _control;
        private QuickAccessToolBarSource _quickAccess;

        internal static ToolRibbon Instance { get; private set; } = new ToolRibbon();

        internal RibbonControl Control => _control ?? (_control = new RibbonControl());

        // The buttons tools add to the title bar.
        internal QuickAccessToolBarSource QuickAccess =>
            _quickAccess ?? (_quickAccess = new QuickAccessToolBarSource());

        // The ribbon once a window draws it; null before and where there is none.
        internal RibbonControl Shown => _window == null ? null : Control;

        internal static void Changed() => Instance._window?.RibbonChanged();

        // For the tests: a ribbon with no tab and no window, as at the start of the app.
        internal static void Reset()
        {
            Instance = new ToolRibbon();
            CadCodeHost.ToolRibbon = Instance;
        }

        internal void Show(RibbonTab tab) => _window?.ShowRibbonTab(tab?.AppId ?? (object)tab);

        // Whether one of the app's own tabs is on the row now; before the window, all but Layout, which a layout brings.
        internal bool IsAppTabShown(string id) => _window?.IsRibbonTabShown(id) ?? id != CadAppTab.Layout;

        public void Attach(ICadRibbonWindow window)
        {
            bool first = _window == null;
            _window = window;
            window.RibbonChanged();

            if (Control.ActiveTab != null)
            {
                Show(Control.ActiveTab);
            }
            else if (first)
            {
                TabShown(CadAppTab.Home);
            }

            if (first)
            {
                Ribbon.RibbonServices.RaiseCreated();
                ComponentManager.RaiseItemInitialized();
            }
        }

        public void TabShown(object source)
        {
            try
            {
                Control.Activate(source is string id ? Control.Tabs.First(t => t.AppId == id) : source as RibbonTab);
            }
            catch (System.Exception exception)
            {
                // A handler of a tool's, run as the user picks a tab, stops neither the pick nor the app.
                ApplicationServices.EventList.Report(exception);
            }
        }

        public IReadOnlyList<CadToolTab> Read() =>
            Control
                .Tabs.Distinct()
                .Where(t => t.AppId == null ? t.IsVisible : t.Panels.Any(p => !p.IsApp))
                .Select(Read)
                .ToList();

        public IReadOnlyList<CadToolItem> ReadQuickAccess()
        {
            var read = new List<CadToolItem>();

            if (_quickAccess == null)
            {
                return read;
            }

            // The title bar draws buttons, toggles and lists; anything else is kept and not drawn.
            foreach (RibbonItem item in _quickAccess.Items.Distinct())
            {
                if (
                    item is RibbonCommandItem
                    && !(item is RibbonCheckBox || item is RibbonRadioButtonGroup)
                    && item.IsVisible
                )
                {
                    CadToolItem button = Read(item, _quickAccess.Items);
                    button.IsLarge = false;
                    button.ShowText = button.ShowText && button.Image == null;
                    read.Add(button);
                }
            }

            return read;
        }

        // What a tool that is unloaded made goes; what another tool put into something of it stays, and keeps it there.
        internal void Forget(IReadOnlyList<Assembly> assemblies)
        {
            var gone = new HashSet<Assembly>(assemblies);
            _quickAccess?.Forget(item => gone.Contains(item.Owner) || IsOf(item, gone));

            foreach (RibbonItem item in _quickAccess?.Items.ToList() ?? new List<RibbonItem>())
            {
                ForgetUnder(item, gone);
            }

            if (_control == null)
            {
                Changed();
                return;
            }

            for (int i = _control.Tabs.Count - 1; i >= 0; i--)
            {
                RibbonTab tab = _control.Tabs[i];
                Forget(tab.Panels, gone);

                if (!gone.Contains(tab.Owner))
                {
                    continue;
                }

                if (tab.Panels.Count == 0)
                {
                    _control.Tabs.RemoveAt(i);
                    // The window's binding holds a tab it has drawn for a while yet, which is not to hold the tool.
                    tab.Owner = null;
                }
                else
                {
                    // Another tool's now, so that it goes with that one.
                    tab.Owner = tab.Panels[0].Owner;
                }
            }
        }

        private static void Forget(RibbonPanelCollection panels, HashSet<Assembly> gone)
        {
            for (int i = panels.Count - 1; i >= 0; i--)
            {
                RibbonPanel panel = panels[i];
                RibbonPanelSource source = panel.Source;

                if (source != null)
                {
                    Forget(source.Items, gone);

                    if (IsOf(source.DialogLauncher, gone))
                    {
                        source.DialogLauncher = null;
                    }
                }

                if (!gone.Contains(panel.Owner))
                {
                    continue;
                }

                RibbonItem left = source?.Items.FirstOrDefault(item => !Empty(item));

                if (left == null)
                {
                    panels.RemoveAt(i);
                }
                else
                {
                    panel.Owner = left.Owner;
                }
            }
        }

        private static void Forget(RibbonItemCollection items, HashSet<Assembly> gone)
        {
            for (int i = items.Count - 1; i >= 0; i--)
            {
                RibbonItem item = items[i];

                if (item is RibbonRowPanel rows)
                {
                    Forget(rows.Items, gone);

                    if (gone.Contains(rows.Owner))
                    {
                        RibbonItem left = rows.Items.FirstOrDefault(inner => !Empty(inner));

                        if (left == null)
                        {
                            items.RemoveAt(i);
                        }
                        else
                        {
                            rows.Owner = left.Owner;
                        }
                    }
                }
                else if (item != null && (gone.Contains(item.Owner) || IsOf(item, gone)))
                {
                    items.RemoveAt(i);
                }
                else if (item != null)
                {
                    ForgetUnder(item, gone);
                }
            }
        }

        // What an unloaded tool put under an item of another's: items of a list, a menu or a combo box.
        private static void ForgetUnder(RibbonItem item, HashSet<Assembly> gone)
        {
            if (item is RibbonListButton button)
            {
                Forget(button.Items, gone);
                button.ForgetCurrent(current => gone.Contains(current.Owner) || IsOf(current, gone));
            }
            else if (item is RibbonMenuItem menu)
            {
                Forget(menu.Items, gone);
            }
            else if (item is RibbonList list)
            {
                list.Forget(entry =>
                    entry is RibbonItem ribbon
                        ? gone.Contains(ribbon.Owner) || IsOf(ribbon, gone)
                        : gone.Contains(entry.GetType().Assembly)
                );

                foreach (RibbonItem inner in list.Items.OfType<RibbonItem>())
                {
                    ForgetUnder(inner, gone);
                }
            }
        }

        // A button whose handler is of an unloaded tool would hold the tool, and run code that was terminated.
        private static bool IsOf(RibbonItem item, HashSet<Assembly> gone)
        {
            object handler = (item as RibbonCommandItem)?.CommandHandler
                ?? (item as RibbonTextBox)?.CommandHandler
                ?? (item as RibbonCombo)?.CommandHandler;
            return handler != null && gone.Contains(handler.GetType().Assembly);
        }

        // Breaks alone are nothing of anyone's.
        private static bool Empty(RibbonItem item) =>
            item == null || item is RibbonRowBreak || item is RibbonPanelBreak;

        private static CadToolTab Read(RibbonTab tab) =>
            new CadToolTab
            {
                Source = tab,
                AppId = tab.AppId,
                Id = tab.Id,
                Title = tab.Title ?? string.Empty,
                IsEnabled = tab.IsEnabled,
                IsContextual = tab.AppId == null && tab.IsContextualTab,
                Panels = tab
                    .Panels.Distinct()
                    .Where(p => !p.IsApp && p.IsVisible && p.Source != null)
                    .Select(Read)
                    .ToList(),
            };

        private static CadToolPanel Read(RibbonPanel panel)
        {
            RibbonPanelSource source = panel.Source;
            var rows = new List<List<CadToolItem>> { new List<CadToolItem>() };
            var slideOut = new List<List<CadToolItem>> { new List<CadToolItem>() };
            Lay(source.Items, rows, slideOut);
            RibbonCommandItem launcher = source.DialogLauncher;
            return new CadToolPanel
            {
                Source = panel,
                Title = source.Title ?? string.Empty,
                IsEnabled = panel.IsEnabled,
                Rows = Filled(rows),
                SlideOutRows = Filled(slideOut),
                Launcher = launcher == null || !launcher.IsVisible ? null : Read(launcher, source.Items),
            };
        }

        private static IReadOnlyList<IReadOnlyList<CadToolItem>> Filled(List<List<CadToolItem>> rows) =>
            rows.Where(r => r.Count > 0).ToList<IReadOnlyList<CadToolItem>>();

        // A row break starts a row; a panel break sends what follows to the slide-out, where there is one.
        private static void Lay(
            RibbonItemCollection items,
            List<List<CadToolItem>> rows,
            List<List<CadToolItem>> slideOut
        )
        {
            foreach (RibbonItem item in items)
            {
                if (item == null)
                {
                    continue;
                }

                if (item is RibbonPanelBreak)
                {
                    rows = slideOut ?? rows;
                }
                else if (item is RibbonRowBreak)
                {
                    rows.Add(new List<CadToolItem>());
                }
                else if (item.IsVisible)
                {
                    rows[rows.Count - 1].Add(Read(item, items));
                }
            }
        }

        private static CadToolItem Read(RibbonItem item, RibbonItemCollection within)
        {
            item.Initialize();
            bool large = item.Size == RibbonItemSize.Large;
            var read = new CadToolItem
            {
                Source = item,
                Kind = CadToolItemKind.Button,
                Tool = item.Owner?.GetName().Name,
                Text = item.Text ?? string.Empty,
                ShowText = item.ShowText,
                Image =
                    !item.ShowImage ? null
                    : large ? item.LargeImage ?? item.Image
                    : item.Image ?? item.LargeImage,
                IsLarge = large,
                IsVertical = (item as RibbonButton)?.Orientation == Orientation.Vertical,
                IsEnabled = item.IsEnabled,
                MinWidth = item.MinWidth,
                Width = double.NaN,
                ToolTip = ToolTipOf(item),
                ShowToolTipOnDisabled = item.ShowToolTipOnDisabled,
            };

            if (item is RibbonCommandItem command)
            {
                read.Click = command.Click;

                if (command is RibbonCheckBox box)
                {
                    read.Kind = CadToolItemKind.CheckBox;
                    read.IsChecked = box.IsChecked;
                    read.MinWidth = 0;
                }
                else if (command.IsCheckable || command is RibbonToggleButton)
                {
                    read.Kind = CadToolItemKind.Toggle;
                    read.IsChecked = command is RibbonToggleButton toggle ? toggle.CheckState : command.IsChecked;
                }
            }

            if (item is RibbonRadioButtonGroup group)
            {
                ReadGroup(read, group);
            }
            else if (item is RibbonListButton button)
            {
                ReadList(read, button);
            }
            else if (item is RibbonGallery gallery)
            {
                ReadGallery(read, gallery);
            }
            else if (item is RibbonCombo combo)
            {
                ReadCombo(read, combo);
            }
            else if (item is RibbonLabel)
            {
                read.Kind = CadToolItemKind.Label;
            }
            else if (item is RibbonTextBox text)
            {
                read.Kind = CadToolItemKind.TextBox;
                read.Value = text.TextValue ?? string.Empty;
                read.Prompt = text.Prompt ?? string.Empty;
                read.AcceptsOnLostFocus = text.AcceptTextOnLostFocus;
                read.SelectsOnFocus = text.SelectTextOnFocus;
                read.Width = text.Width;
                read.Enter = text.Take;
            }
            else if (item is RibbonSeparator separator)
            {
                read.Kind =
                    separator.SeparatorStyle == RibbonSeparatorStyle.Line
                        ? CadToolItemKind.Line
                        : CadToolItemKind.Space;
            }
            else if (item is RibbonRowPanel panel)
            {
                var rows = new List<List<CadToolItem>> { new List<CadToolItem>() };
                Lay(panel.Items, rows, null);
                read.Kind = CadToolItemKind.Rows;
                read.Rows = Filled(rows);
                read.MinWidth = 0;
                read.ToolTip = null;
            }

            return read;
        }

        // A radio group is one row of its toggle buttons, a click the group's.
        private static void ReadGroup(CadToolItem read, RibbonRadioButtonGroup group)
        {
            var row = new List<CadToolItem>();

            foreach (RibbonItem item in group.Items)
            {
                if (item.IsVisible)
                {
                    CadToolItem button = Read(item, group.Items);

                    if (item is RibbonToggleButton toggle)
                    {
                        button.Click = () => group.Press(toggle);
                    }

                    row.Add(button);
                }
            }

            read.Kind = CadToolItemKind.Rows;
            read.Rows = Filled(new List<List<CadToolItem>> { row });
            read.Click = null;
            read.MinWidth = 0;
            read.ToolTip = null;
        }

        // A list button shows its current item's picture and words where it keeps up with it.
        private static void ReadList(CadToolItem read, RibbonListButton button)
        {
            read.Kind = CadToolItemKind.DropDown;
            read.IsChecked = false;
            RibbonItem current = button.IsSynchronizedWithCurrentItem ? button.Current : null;

            if (current != null)
            {
                var option = button.SynchronizeOption;

                if (
                    (option & RibbonListButton.RibbonListButtonSynchronizeOption.Text) != 0
                    && !string.IsNullOrEmpty(current.Text)
                )
                {
                    read.Text = current.Text;
                }

                if ((option & RibbonListButton.RibbonListButtonSynchronizeOption.Image) != 0 && button.ShowImage)
                {
                    ImageSource image = read.IsLarge
                        ? current.LargeImage ?? current.Image
                        : current.Image ?? current.LargeImage;
                    read.Image = image ?? read.Image;
                }

                read.ToolTip = ToolTipOf(current) ?? read.ToolTip;
            }

            bool large = button is RibbonSplitButton split && split.ListImageSize == RibbonImageSize.Large;
            RibbonSplitButtonListStyle style = (button as RibbonSplitButton)?.ListStyle
                ?? RibbonSplitButtonListStyle.List;
            read.Choices = Choices(button.Items, button, large, style);
            read.IsSplit = button.IsSplit;
            read.Click = button.IsSplit ? button.ClickTop : (Action)null;
            read.DropDown = button.Dropped;
        }

        private static List<CadToolChoice> Choices(
            RibbonItemCollection items,
            RibbonListButton button,
            bool large,
            RibbonSplitButtonListStyle style
        )
        {
            var choices = new List<CadToolChoice>();

            foreach (RibbonItem item in items)
            {
                if (item == null || !item.IsVisible)
                {
                    continue;
                }

                if (item is RibbonSeparator)
                {
                    choices.Add(new CadToolChoice { Source = item, IsSeparator = true });
                    continue;
                }

                item.Initialize();
                var command = (RibbonCommandItem)item;
                CadToolChoice choice = Choice(item, large, style);
                choice.IsChecked = item is RibbonToggleButton toggle
                    ? toggle.CheckState == true
                    : command.IsCheckable && command.IsChecked;

                if (item is RibbonMenuItem menu && menu.HasItems)
                {
                    choice.Children = Choices(menu.Items, button, large, style);
                }
                else
                {
                    choice.Pick = () => button.Pick(command);
                }

                choices.Add(choice);
            }

            return choices;
        }

        private static CadToolChoice Choice(RibbonItem item, bool large, RibbonSplitButtonListStyle style) =>
            new CadToolChoice
            {
                Source = item,
                Text = item.Text ?? string.Empty,
                Description = style == RibbonSplitButtonListStyle.Descriptive ? item.Description : null,
                Image =
                    !item.ShowImage && !(item is RibbonMenuItem) ? null
                    : large ? item.LargeImage ?? item.Image
                    : item.Image ?? item.LargeImage,
                IsLarge = large,
                IsEnabled = item.IsEnabled,
                HidesText = style == RibbonSplitButtonListStyle.Icon,
            };

        private static void ReadCombo(CadToolItem read, RibbonCombo combo)
        {
            read.Kind = CadToolItemKind.Combo;
            var choices = new List<CadToolChoice>();
            read.Selected = -1;

            foreach (object entry in combo.Items)
            {
                if (entry == null || entry is RibbonItem hidden && !hidden.IsVisible)
                {
                    continue;
                }

                object picked = entry;

                if (Equals(entry, combo.Current))
                {
                    read.Selected = choices.Count;
                }

                CadToolChoice choice = entry is RibbonItem item
                    ? Choice(item, false, RibbonSplitButtonListStyle.List)
                    : new CadToolChoice
                    {
                        Source = entry,
                        Text = RibbonList.Words(entry),
                        IsEnabled = true,
                    };
                // Another item brings its words with it; the current one picked again takes the place of typed words.
                choice.Pick = () =>
                {
                    bool again = Equals(combo.Current, picked);
                    combo.Current = picked;

                    if (again && combo.IsEditable)
                    {
                        combo.EditableText = choice.Text;
                    }
                };
                choices.Add(choice);
            }

            read.Choices = choices;
            read.IsEditable = combo.IsEditable;
            // A box that takes no typing shows what is current, whatever its EditableText says.
            string picks = read.Selected < 0 ? string.Empty : choices[read.Selected].Text;
            read.Value = combo.IsEditable ? combo.EditableText ?? picks : picks;
            read.Enter = combo.IsEditable ? combo.Take : (Action<string>)null;
            read.Width = combo.Width;
            read.DropHeight = combo.MaxDropDownHeight;
            read.DropWidth = combo.DropDownWidth;
            read.DropDown = combo.Dropped;
        }

        // A gallery is in the panel, behind a box as a combo box, or behind a button.
        private static void ReadGallery(CadToolItem read, RibbonGallery gallery)
        {
            if (gallery.DisplayMode == GalleryDisplayMode.ComboBox)
            {
                ReadCombo(read, gallery);
                return;
            }

            bool window = gallery.DisplayMode == GalleryDisplayMode.Window;
            var choices = new List<CadToolChoice>();
            read.Selected = -1;

            foreach (object entry in gallery.Items)
            {
                if (!(entry is RibbonCommandItem item) || !item.IsVisible)
                {
                    continue;
                }

                item.Initialize();

                if (Equals(entry, gallery.Current))
                {
                    read.Selected = choices.Count;
                }

                CadToolChoice choice = Choice(item, true, RibbonSplitButtonListStyle.List);
                choice.IsChecked = Equals(entry, gallery.Current);
                choice.Pick = () =>
                {
                    gallery.Current = item;
                    item.Check();
                    RibbonCommandItem.Run(item.CommandHandler ?? gallery.CommandHandler, item);
                };
                choices.Add(choice);
            }

            read.Kind = window ? CadToolItemKind.Gallery : CadToolItemKind.DropDown;
            read.IsLarge = window || gallery.DisplayMode == GalleryDisplayMode.LargeButton;
            read.IsVertical = read.IsLarge;
            read.Choices = choices;
            // Three rows are as high as a panel.
            read.GalleryRows = Math.Min(3, Math.Max(1, gallery.RowsInWindowMode));
            read.ChoiceWidth = gallery.ItemWidth;
            read.ChoiceHeight = gallery.ItemHeight;
            read.DropHeight = gallery.MaxDropDownHeight;
            read.DropWidth = gallery.DropDownWidth;
            read.DropDown = gallery.Dropped;

            if (!window)
            {
                read.Image =
                    !gallery.ShowImage ? null
                    : read.IsLarge ? gallery.LargeImage ?? gallery.Image
                    : gallery.Image ?? gallery.LargeImage;
            }
        }

        private static CadToolToolTip ToolTipOf(RibbonItem item)
        {
            if (!item.IsToolTipEnabled)
            {
                return null;
            }

            var tip = new CadToolToolTip { Title = item.Text, Content = item.Description };

            if (item.ToolTip is RibbonToolTip own)
            {
                string title = own.Title ?? item.Text;
                string command = own.Command ?? own.Shortcut;
                tip.Title = command == null ? title : title + " (" + command + ")";
                tip.Content = own.Content ?? item.Description;
                tip.Image = own.Image;
                tip.Expanded = own.ExpandedContent;
                tip.ExpandedImage = own.ExpandedImage;
            }
            else if (item.ToolTip is string words)
            {
                tip.Title = words;
            }
            else if (item.ToolTip != null)
            {
                tip.Content = item.ToolTip;
            }

            return string.IsNullOrEmpty(tip.Title) && tip.Content == null && tip.Image == null ? null : tip;
        }
    }
}
