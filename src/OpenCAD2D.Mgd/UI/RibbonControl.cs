using System;
using System.ComponentModel;
using System.Linq;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Hosting;

namespace OpenCAD2D.UI
{
    /// <summary>
    /// The ribbon as tools see it, AutoCAD's <c>RibbonControl</c>, from <c>ComponentManager.Ribbon</c>: the app's own tabs
    /// and the tabs tools made.
    /// </summary>
    public class RibbonControl : INotifyPropertyChanged
    {
        private readonly EventList _propertyChanged = new EventList();
        private RibbonTab _active;

        internal RibbonControl() => Tabs = new RibbonTabCollection(this);

        /// <summary>Raised after a property changed, as <see cref="ActiveTab"/>.</summary>
        public event PropertyChangedEventHandler PropertyChanged
        {
            add => _propertyChanged.Add(value);
            remove => _propertyChanged.Remove(value);
        }

        /// <summary>Gets the tabs, the app's own first and then those tools added, each list in its order.</summary>
        public RibbonTabCollection Tabs { get; }

        /// <summary>
        /// Gets or sets the tab the ribbon shows: one of the app's own or a tool's; setting null shows Home. It is null
        /// before the window is there, and while the window shows a contextual tab or the Plugins tab. A tab that is not in
        /// <see cref="Tabs"/> or is hidden is not taken.
        /// </summary>
        public RibbonTab ActiveTab
        {
            get => _active;
            set
            {
                value = value ?? Home;

                if (value == _active || (value != null && (!Tabs.Contains(value) || !value.IsVisible)))
                {
                    return;
                }

                Activate(value);
                ToolRibbon.Instance.Show(value);
            }
        }

        /// <summary>
        /// Shows a contextual tab: it is added to <see cref="Tabs"/> where it is not there, and made contextual and visible.
        /// </summary>
        /// <param name="tab">The tab.</param>
        /// <param name="mergedTab">Kept as the tab's <see cref="RibbonTab.IsMergedContextualTab"/>.</param>
        /// <param name="activate">Whether the ribbon shows the tab now.</param>
        /// <exception cref="ArgumentNullException">Thrown when the tab is null.</exception>
        /// <exception cref="InvalidOperationException">Thrown for a tab of the app's own.</exception>
        public void ShowContextualTab(RibbonTab tab, bool mergedTab, bool activate)
        {
            Contextual(tab);

            if (!Tabs.Contains(tab))
            {
                Tabs.Add(tab);
            }

            tab.IsContextualTab = true;
            tab.IsMergedContextualTab = mergedTab;
            tab.IsVisible = true;

            if (activate)
            {
                ActiveTab = tab;
            }
        }

        /// <summary>Hides a contextual tab, which stays in <see cref="Tabs"/>; one shown gives Home back.</summary>
        /// <param name="tab">The tab.</param>
        /// <exception cref="ArgumentNullException">Thrown when the tab is null.</exception>
        /// <exception cref="InvalidOperationException">Thrown for a tab of the app's own.</exception>
        public void HideContextualTab(RibbonTab tab)
        {
            Contextual(tab);

            if (Tabs.Contains(tab))
            {
                tab.IsVisible = false;
            }
        }

        private static void Contextual(RibbonTab tab)
        {
            if (tab == null)
            {
                throw new ArgumentNullException(nameof(tab));
            }

            if (tab.AppId != null)
            {
                throw AppParts.Refusal("The " + tab.Title + " tab");
            }
        }

        /// <summary>Finds the first tab of an identity; case matters.</summary>
        /// <param name="id">The identity.</param>
        /// <returns>The tab; null where there is none.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the id is null.</exception>
        public RibbonTab FindTab(string id)
        {
            RibbonTab.Given(id);
            return Tabs.FirstOrDefault(t => t.Id == id);
        }

        /// <summary>Finds the first panel whose source has an identity.</summary>
        /// <param name="id">The identity; case matters.</param>
        /// <param name="searchActiveTabOnly">Whether only the tab shown is looked through.</param>
        /// <returns>The panel; null where there is none.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the id is null.</exception>
        public RibbonPanel FindPanel(string id, bool searchActiveTabOnly)
        {
            RibbonTab.Given(id);
            return Searched(searchActiveTabOnly).Select(t => t.FindPanel(id)).FirstOrDefault(p => p != null);
        }

        /// <summary>Finds an item of the tabs.</summary>
        /// <param name="id">The item's identity; case matters.</param>
        /// <param name="searchActiveTabOnly">Whether only the tab shown is looked through.</param>
        /// <returns>The item; null where there is none.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the id is null.</exception>
        public RibbonItem FindItem(string id, bool searchActiveTabOnly) =>
            FindItem(id, searchActiveTabOnly, out _, out _, false);

        /// <summary>Finds an item of the tabs.</summary>
        /// <param name="id">The item's identity; case matters.</param>
        /// <param name="searchActiveTabOnly">Whether only the tab shown is looked through.</param>
        /// <param name="searchSubItems">Whether items under an item are looked through too.</param>
        /// <returns>The item; null where there is none.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the id is null.</exception>
        public RibbonItem FindItem(string id, bool searchActiveTabOnly, bool searchSubItems) =>
            FindItem(id, searchActiveTabOnly, out _, out _, searchSubItems);

        /// <summary>Finds an item of the tabs, its panel and its tab.</summary>
        /// <param name="id">The item's identity; case matters.</param>
        /// <param name="searchActiveTabOnly">Whether only the tab shown is looked through.</param>
        /// <param name="parentPanel">The panel of the item; null where there is none.</param>
        /// <param name="parentTab">The tab of the item; null where there is none.</param>
        /// <returns>The item; null where there is none.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the id is null.</exception>
        public RibbonItem FindItem(
            string id,
            bool searchActiveTabOnly,
            out RibbonPanel parentPanel,
            out RibbonTab parentTab
        ) => FindItem(id, searchActiveTabOnly, out parentPanel, out parentTab, false);

        /// <summary>Finds an item of the tabs, its panel and its tab.</summary>
        /// <param name="id">The item's identity; case matters.</param>
        /// <param name="searchActiveTabOnly">Whether only the tab shown is looked through.</param>
        /// <param name="parentPanel">The panel of the item; null where there is none.</param>
        /// <param name="parentTab">The tab of the item; null where there is none.</param>
        /// <param name="searchSubItems">Whether items under an item are looked through too.</param>
        /// <returns>The item; null where there is none.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the id is null.</exception>
        public RibbonItem FindItem(
            string id,
            bool searchActiveTabOnly,
            out RibbonPanel parentPanel,
            out RibbonTab parentTab,
            bool searchSubItems
        )
        {
            RibbonTab.Given(id);

            foreach (RibbonTab tab in Searched(searchActiveTabOnly))
            {
                RibbonItem item = tab.FindItem(id, out parentPanel, searchSubItems);

                if (item != null)
                {
                    parentTab = tab;
                    return item;
                }
            }

            parentPanel = null;
            parentTab = null;
            return null;
        }

        /// <summary>Finds the panel an item is in, a row panel's items among them.</summary>
        /// <param name="item">The item.</param>
        /// <param name="searchActiveTabOnly">Whether only the tab shown is looked through.</param>
        /// <param name="parentTab">The tab of the panel; null where there is none.</param>
        /// <returns>The panel; null where the item is on no panel.</returns>
        public RibbonPanel FindParent(RibbonItem item, bool searchActiveTabOnly, out RibbonTab parentTab)
        {
            foreach (RibbonTab tab in Searched(searchActiveTabOnly))
            {
                foreach (RibbonPanel panel in tab.Panels)
                {
                    if (panel.Source != null && RibbonItemEnumerator.Leaves(panel.Source.Items).Contains(item))
                    {
                        parentTab = tab;
                        return panel;
                    }
                }
            }

            parentTab = null;
            return null;
        }

        // The window showed another tab, or a tool asked for one.
        internal void Activate(RibbonTab tab)
        {
            RibbonTab old = _active;

            if (old == tab)
            {
                return;
            }

            _active = tab;
            old?.Shown(false);
            tab?.Shown(true);
            _propertyChanged.Invoke(h =>
                ((PropertyChangedEventHandler)h)(this, new PropertyChangedEventArgs(nameof(ActiveTab)))
            );
        }

        internal void Left(RibbonTab tab)
        {
            if (_active == tab)
            {
                Activate(Home);
            }
        }

        private RibbonTab Home => Tabs.FirstOrDefault(t => t.AppId == Plugins.CadAppTab.Home);

        private System.Collections.Generic.IEnumerable<RibbonTab> Searched(bool activeOnly) =>
            !activeOnly ? Tabs
            : _active == null ? Enumerable.Empty<RibbonTab>()
            : new[] { _active };
    }
}
