using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Threading;
using GeometryHelper;
using OpenCAD2D.Plugins;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The ribbon tabs tools make with OpenCAD2D.Mgd, shown after the plugins' tabs. The tool's objects are read again, once,
    /// after they changed: on the window's thread, before it draws.
    /// </summary>
    public sealed partial class MainViewModel : ICadRibbonWindow
    {
        private readonly List<CadToolRibbonTab> _toolTabs = new List<CadToolRibbonTab>();
        private Dictionary<object, ToolRibbonItemViewModel> _toolItems = NewToolMap<ToolRibbonItemViewModel>();
        private Dictionary<object, ToolRibbonPanelViewModel> _toolPanels = NewToolMap<ToolRibbonPanelViewModel>();
        private Dictionary<object, ToolRibbonItemViewModel> _toolQuick = NewToolMap<ToolRibbonItemViewModel>();
        private IReadOnlyList<ToolRibbonItemViewModel> _toolQuickAccess = Array.Empty<ToolRibbonItemViewModel>();
        private string _toolContext = string.Empty;
        private IReadOnlyDictionary<string, IReadOnlyList<object>> _toolAppPanels = NoToolPanels();
        private ICadToolRibbon _toolRibbon;
        private Dispatcher _toolDispatcher;
        private object _toolWanted;
        private bool _toolWants;
        private int _toolPosted;
        private CuixRibbon _customizationRibbon;

        // The ribbon of the customization files loaded (CuixRibbon.cs).
        private CuixRibbon CustomizationRibbon =>
            _customizationRibbon
            ?? (
                _customizationRibbon = new CuixRibbon(RunCustomizationMacro, FlushToolRibbon, label =>
                    _current?.Session.ExpandMacroConditions("$M=" + label)
                )
            );

        /// <summary>
        /// Gets the panels tools added to the app's own ribbon tabs, by the tab's id as <c>ID_TabHome</c>; each tab's strip
        /// draws its list after its own panels.
        /// </summary>
        public IReadOnlyDictionary<string, IReadOnlyList<object>> ToolPanels => _toolAppPanels;

        /// <summary>Gets the buttons tools added to the quick access toolbar of the title bar, after Redo.</summary>
        public IReadOnlyList<object> ToolQuickAccess => _toolQuickAccess;

        bool ICadRibbonWindow.IsRibbonTabShown(string id) => id != CadAppTab.Layout || LayoutTab.IsTabVisible;

        void ICadRibbonWindow.RibbonChanged()
        {
            if (Interlocked.Exchange(ref _toolPosted, 1) == 0)
            {
                _toolDispatcher.BeginInvoke(DispatcherPriority.DataBind, new Action(FlushToolRibbon));
            }
        }

        void ICadRibbonWindow.ShowRibbonTab(object source)
        {
            _toolWanted = source;
            _toolWants = true;
            ((ICadRibbonWindow)this).RibbonChanged();
        }

        /// <summary>Draws the ribbon of the tools in this window, and tells the tools that a ribbon is there.</summary>
        private void AttachToolRibbon()
        {
            ICadToolRibbon ribbon = CadCodeHost.ToolRibbon;

            if (ribbon == null)
            {
                return;
            }

            _toolRibbon = ribbon;
            _toolDispatcher = Dispatcher.CurrentDispatcher;
            ribbon.Attach(this);
            FlushToolRibbon();
            ToolTabShown();
        }

        /// <summary>Reads the tools' ribbon now, where a change of it waits to be read.</summary>
        internal void FlushToolRibbon()
        {
            _toolPosted = 0;

            if (_toolRibbon == null && _customizations == null)
            {
                return;
            }

            IReadOnlyList<OpenCAD2D.Plugins.CadToolTab> reading = Array.Empty<OpenCAD2D.Plugins.CadToolTab>();
            IReadOnlyList<CadToolItem> quick = Array.Empty<CadToolItem>();

            try
            {
                if (_toolRibbon != null)
                {
                    reading = _toolRibbon.Read();
                    quick = _toolRibbon.ReadQuickAccess();
                }
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                // A tool that changes its ribbon from another thread, while it is read, tells of the change again after.
                GeometryHelperLog.Warn("ToolRibbon: the ribbon of the tools was not read.", exception);
                return;
            }

            // The tabs of the customization files come after the tools'.
            if (_customizations != null)
            {
                reading = reading.Concat(CustomizationRibbon.Read(_customizations.Groups)).ToList();
            }

            var items = NewToolMap<ToolRibbonItemViewModel>();
            var panels = NewToolMap<ToolRibbonPanelViewModel>();
            var kept = NewToolMap<CadToolRibbonTab>();
            var tabs = new List<CadToolRibbonTab>();

            foreach (CadToolRibbonTab tab in _toolTabs)
            {
                kept[tab.View.Source] = tab;
            }

            var app = new Dictionary<string, IReadOnlyList<object>>(StringComparer.Ordinal);

            foreach (OpenCAD2D.Plugins.CadToolTab read in reading)
            {
                if (read.AppId != null)
                {
                    app[read.AppId] = read.Panels.Select(p => (object)Panel(p, panels, items)).ToList();
                    continue;
                }

                if (!kept.TryGetValue(read.Source, out CadToolRibbonTab tab))
                {
                    tab = new CadToolRibbonTab(new ToolRibbonTabViewModel(read.Source));
                }

                List<ToolRibbonPanelViewModel> shown = read.Panels.Select(p => Panel(p, panels, items)).ToList();
                tab.View.Take(read, Same(tab.View.Panels, shown));
                tab.Retitle();
                tabs.Add(tab);
            }

            _toolItems = items;
            _toolPanels = panels;
            TakeAppPanels(app);
            TakeQuickAccess(quick);

            if (!tabs.SequenceEqual(_toolTabs))
            {
                foreach (CadToolRibbonTab gone in _toolTabs.Except(tabs))
                {
                    if (_selectedTab == gone)
                    {
                        SelectedTab = null;
                    }

                    _builtInTabs.Remove(gone);
                    gone.View.LetGo();
                }

                _builtInTabs.AddRange(tabs.Except(_toolTabs));
                _toolTabs.Clear();
                _toolTabs.AddRange(tabs);
                Raise(nameof(PluginTabs));
            }

            string context =
                string.Join(",", _toolTabs.Select(t => t.View.IsContextual ? "1" : "0"))
                + string.Join(",", _toolTabs.Select(t => t.GetHashCode()));

            if (context != _toolContext)
            {
                _toolContext = context;
                Raise(nameof(PluginTabs));
                Raise(nameof(PluginContextTabs));
                Raise(nameof(IsPluginContextTabSelected));
            }

            if (_toolWants)
            {
                _toolWants = false;
                CadToolRibbonTab wanted = _toolTabs.FirstOrDefault(t => ReferenceEquals(t.View.Source, _toolWanted));

                if (_toolWanted is string id)
                {
                    SelectedTab = AppTab(id);
                }
                else if (wanted != null)
                {
                    SelectedTab = wanted;
                }
                else if (_toolWanted == null && _selectedTab is CadToolRibbonTab)
                {
                    SelectedTab = null;
                }

                _toolWanted = null;

                // A tab the window could not take is told back.
                ToolTabShown();
            }
        }

        private void TakeQuickAccess(IReadOnlyList<CadToolItem> read)
        {
            var next = NewToolMap<ToolRibbonItemViewModel>();
            var shown = new List<ToolRibbonItemViewModel>();

            foreach (CadToolItem item in read)
            {
                if (!_toolQuick.TryGetValue(item.Source, out ToolRibbonItemViewModel view))
                {
                    view = new ToolRibbonItemViewModel(this);
                }

                next[item.Source] = view;
                view.Take(item, Array.Empty<ToolRibbonRowViewModel>());
                shown.Add(view);
            }

            _toolQuick = next;

            if (!shown.SequenceEqual(_toolQuickAccess))
            {
                _toolQuickAccess = shown;
                Raise(nameof(ToolQuickAccess));
            }
        }

        // Only the lists that differ are told of, so that a change of a tool's item redraws no strip.
        private void TakeAppPanels(Dictionary<string, IReadOnlyList<object>> read)
        {
            var next = new Dictionary<string, IReadOnlyList<object>>(StringComparer.Ordinal);
            bool changed = false;

            foreach (CadAppTab tab in CadAppTab.All)
            {
                IReadOnlyList<object> old = _toolAppPanels[tab.Id];
                bool same = !read.TryGetValue(tab.Id, out IReadOnlyList<object> made)
                    ? old.Count == 0
                    : old.SequenceEqual(made);
                next[tab.Id] = same ? old : made ?? Array.Empty<object>();
                changed |= !same;
            }

            if (changed)
            {
                _toolAppPanels = next;
                Raise(nameof(ToolPanels));
            }
        }

        private static IReadOnlyDictionary<string, IReadOnlyList<object>> NoToolPanels() =>
            CadAppTab.All.ToDictionary(
                t => t.Id,
                t => (IReadOnlyList<object>)Array.Empty<object>(),
                StringComparer.Ordinal
            );

        // The window's own tab of an id; null for Home.
        private CadWorkspaceExtension AppTab(string id)
        {
            switch (id)
            {
                case CadAppTab.Insert:
                    return InsertTab;
                case CadAppTab.Annotate:
                    return AnnotateTab;
                case CadAppTab.Parametric:
                    return ParametricTab;
                case CadAppTab.View:
                    return ViewTab;
                case CadAppTab.Manage:
                    return ManageTab;
                case CadAppTab.Output:
                    return OutputTab;
                case CadAppTab.ExpressTools:
                    return ExpressToolsTab;
                case CadAppTab.Settings:
                    return SettingsTab;
                case CadAppTab.Layout:
                    return LayoutTab;
                default:
                    return null;
            }
        }

        /// <summary>Runs a tool's click as a plugin button's callback runs: what it throws is told and the app goes on.</summary>
        internal void RunToolCallback(string tool, Action run)
        {
            try
            {
                run();
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Warn("ToolRibbon: a click of the tool " + tool + " threw.", exception);
                Say((tool == null ? string.Empty : tool + ": ") + exception.Message.Split('\n')[0].Trim());
            }

            // What the click changed is drawn before the next one.
            FlushToolRibbon();
        }

        private void ToolTabShown()
        {
            object shown =
                _selectedTab == null ? CadAppTab.Home
                : _selectedTab is CadToolRibbonTab tool ? tool.View.Source
                : _selectedTab is CadBuiltInTab app ? CadAppTab.All.FirstOrDefault(t => t.Title == app.TabHeader)?.Id
                : (object)null;
            _toolRibbon?.TabShown(shown);
        }

        private ToolRibbonPanelViewModel Panel(
            CadToolPanel read,
            Dictionary<object, ToolRibbonPanelViewModel> panels,
            Dictionary<object, ToolRibbonItemViewModel> items
        )
        {
            _toolPanels.TryGetValue(read.Source, out ToolRibbonPanelViewModel panel);
            ToolRibbonItemViewModel launcher = read.Launcher == null ? null : Item(read.Launcher, items);
            bool slideOut = read.SlideOutRows.Count > 0;

            if (panel == null || panel.HasSlideOut != slideOut || panel.Launcher != launcher)
            {
                panel = new ToolRibbonPanelViewModel(read.Source, slideOut, launcher);
            }

            panel.Take(read, Rows(panel.Rows, read.Rows, items), Rows(panel.SlideOutRows, read.SlideOutRows, items));
            panels[read.Source] = panel;
            return panel;
        }

        private ToolRibbonItemViewModel Item(CadToolItem read, Dictionary<object, ToolRibbonItemViewModel> items)
        {
            if (!_toolItems.TryGetValue(read.Source, out ToolRibbonItemViewModel item))
            {
                item = new ToolRibbonItemViewModel(this);
            }

            items[read.Source] = item;
            IReadOnlyList<ToolRibbonRowViewModel> rows = read.Rows == null ? null : Rows(item.Rows, read.Rows, items);
            item.Take(read, rows ?? Array.Empty<ToolRibbonRowViewModel>());
            return item;
        }

        // The rows as before where the same items stand in them, so that nothing is made again.
        private IReadOnlyList<ToolRibbonRowViewModel> Rows(
            IReadOnlyList<ToolRibbonRowViewModel> old,
            IReadOnlyList<IReadOnlyList<CadToolItem>> read,
            Dictionary<object, ToolRibbonItemViewModel> items
        )
        {
            List<List<ToolRibbonItemViewModel>> made = read.Select(r => r.Select(i => Item(i, items)).ToList())
                .ToList();
            // A row is made anew where an item's kind changed, so that its template is chosen again.
            bool same =
                old != null && old.Count == made.Count && old.Zip(made, (a, b) => a.Items.SequenceEqual(b)).All(x => x);
            same &= !made.SelectMany(r => r).Any(i => i.TakeKindChanged());
            return same ? old : made.Select(r => new ToolRibbonRowViewModel(r)).ToList();
        }

        private static IReadOnlyList<T> Same<T>(IReadOnlyList<T> old, List<T> made) =>
            old.SequenceEqual(made) ? old : made;

        private static Dictionary<object, T> NewToolMap<T>() => new Dictionary<object, T>(SameObject.Instance);

        // The tool's objects are told apart by themselves, whatever a tool's own class says is equal; looked up only.
        private sealed class SameObject : IEqualityComparer<object>
        {
            internal static readonly SameObject Instance = new SameObject();

            bool IEqualityComparer<object>.Equals(object x, object y) => ReferenceEquals(x, y);

            public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
        }
    }
}
