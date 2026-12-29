using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows.Controls;
using OpenCAD2D.Plugins;
using OpenCAD2D.UI;

namespace OpenCAD2D.Hosting
{
    // The ribbon tools make (OpenCAD2D.UI), one for the process as AutoCAD's: it keeps the RibbonControl, tells the window
    // when something changed, gives it a reading of what is shown, and takes away what a tool made as the tool is unloaded.
    internal sealed class ToolRibbon : ICadToolRibbon
    {
        private ICadRibbonWindow _window;
        private RibbonControl _control;

        internal static ToolRibbon Instance { get; private set; } = new ToolRibbon();

        internal RibbonControl Control => _control ?? (_control = new RibbonControl());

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

        // What a tool that is unloaded made goes; what another tool put into something of it stays, and keeps it there.
        internal void Forget(IReadOnlyList<Assembly> assemblies)
        {
            if (_control == null)
            {
                return;
            }

            var gone = new HashSet<Assembly>(assemblies);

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
            }
        }

        // A button whose handler is of an unloaded tool would hold the tool, and run code that was terminated.
        private static bool IsOf(RibbonItem item, HashSet<Assembly> gone)
        {
            object handler = (item as RibbonCommandItem)?.CommandHandler ?? (item as RibbonTextBox)?.CommandHandler;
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
