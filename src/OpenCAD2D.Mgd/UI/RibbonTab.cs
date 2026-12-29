using System;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Hosting;
using OpenCAD2D.Plugins;

namespace OpenCAD2D.UI
{
    /// <summary>
    /// A tab of the ribbon, AutoCAD's <c>RibbonTab</c>: panels side by side. Add one to
    /// <c>ComponentManager.Ribbon.Tabs</c>; it is drawn after the Plugins tab and before Settings, and looks as the app's own.
    /// The app's own tabs are in the list too, as <c>ID_TabHome</c>: a tool may add a panel to one, which is drawn after the
    /// app's panels and gives way first as the window narrows; what the app made there is read only.
    /// </summary>
    public class RibbonTab : INotifyPropertyChanged
    {
        /// <summary>The name of <see cref="Title"/>.</summary>
        public static readonly string TitlePropertyName = "Title";

        /// <summary>The name of <see cref="Id"/>.</summary>
        public static readonly string IdPropertyName = "Id";

        /// <summary>The name of <see cref="Name"/>.</summary>
        public static readonly string NamePropertyName = "Name";

        /// <summary>The name of <see cref="Description"/>.</summary>
        public static readonly string DescriptionPropertyName = "Description";

        /// <summary>The name of <see cref="IsActive"/>.</summary>
        public static readonly string IsActivePropertyName = "IsActive";

        /// <summary>The name of <see cref="IsEnabled"/>.</summary>
        public static readonly string IsEnabledPropertyName = "IsEnabled";

        /// <summary>The name of <see cref="IsVisible"/>.</summary>
        public static readonly string IsVisiblePropertyName = "IsVisible";

        /// <summary>The name of <see cref="Tag"/>.</summary>
        public static readonly string TagPropertyName = "Tag";

        /// <summary>The name of <see cref="IsContextualTab"/>.</summary>
        public static readonly string IsContextualTabPropertyName = "IsContextualTab";

        /// <summary>The name of <see cref="IsMergedContextualTab"/>.</summary>
        public static readonly string IsMergedContextualTabPropertyName = "IsMergedContextualTab";

        private string _title;
        private string _id;
        private string _name;
        private string _description;
        private object _tag;
        private bool _isEnabled = true;
        private bool _isVisible = true;
        private bool _contextual;
        private bool _merged;

        // The app's tabs live as long as the app: a tool's handlers are taken off them as it is unloaded.
        private EventList _propertyChanged;
        private EventList _activated;
        private EventList _deactivated;

        /// <summary>Makes a tab with no panel.</summary>
        public RibbonTab() => Panels = new RibbonPanelCollection(this);

        // A tab of the app's own, its panels told by their titles.
        internal RibbonTab(CadAppTab app)
            : this()
        {
            AppId = _id = app.Id;
            _title = app.Title;

            foreach (string title in app.Panels)
            {
                Panels.AddApp(new RibbonPanel(title));
            }
        }

        // The id of a tab of the app's own; null for a tool's.
        internal string AppId { get; }

        /// <summary>Raised after a property changed.</summary>
        public event PropertyChangedEventHandler PropertyChanged
        {
            add => (_propertyChanged ?? (_propertyChanged = new EventList())).Add(value);
            remove => _propertyChanged?.Remove(value);
        }

        /// <summary>Raised when the tab becomes the one shown.</summary>
        public event EventHandler Activated
        {
            add => (_activated ?? (_activated = new EventList())).Add(value);
            remove => _activated?.Remove(value);
        }

        /// <summary>Raised when another tab is shown in its place.</summary>
        public event EventHandler Deactivated
        {
            add => (_deactivated ?? (_deactivated = new EventList())).Add(value);
            remove => _deactivated?.Remove(value);
        }

        /// <summary>Gets or sets the words on the tab.</summary>
        public string Title
        {
            get => _title;
            set => Set(ref _title, value, TitlePropertyName);
        }

        /// <summary>Gets or sets the tab's identity, which <c>FindTab</c> looks for; two tabs may have one.</summary>
        public string Id
        {
            get => _id;
            set => Set(ref _id, value, IdPropertyName);
        }

        /// <summary>Gets or sets the tab's name.</summary>
        public string Name
        {
            get => _name;
            set => Set(ref _name, value, NamePropertyName);
        }

        /// <summary>Gets or sets what the tab is for.</summary>
        public string Description
        {
            get => _description;
            set => Set(ref _description, value, DescriptionPropertyName);
        }

        /// <summary>Gets or sets what the tool keeps with the tab.</summary>
        public object Tag
        {
            get => _tag;
            set => Set(ref _tag, value, TagPropertyName);
        }

        /// <summary>Gets or sets whether the buttons of the tab can be clicked.</summary>
        public bool IsEnabled
        {
            get => _isEnabled;
            set => Set(ref _isEnabled, value, IsEnabledPropertyName);
        }

        /// <summary>Gets or sets whether the tab is on the ribbon's row of tabs. One hidden while shown gives Home back.</summary>
        public bool IsVisible
        {
            get => AppId == null ? _isVisible : ToolRibbon.Instance.IsAppTabShown(AppId);
            set
            {
                if (AppId != null)
                {
                    if (value != IsVisible)
                    {
                        throw AppParts.Refusal("The " + _title + " tab");
                    }

                    return;
                }

                if (Set(ref _isVisible, value, IsVisiblePropertyName) && !value && IsActive)
                {
                    RibbonControl.ActiveTab = null;
                }
            }
        }

        /// <summary>
        /// Gets or sets whether the ribbon shows the tab. A tab that is on no ribbon stays inactive, as in AutoCAD 2021.
        /// </summary>
        public bool IsActive
        {
            get => RibbonControl?.ActiveTab == this;
            set
            {
                if (RibbonControl == null || value == IsActive)
                {
                    return;
                }

                RibbonControl.ActiveTab = value ? this : null;
            }
        }

        /// <summary>
        /// Gets or sets whether the tab is for a selection or a state: drawn in green after the other tabs while
        /// <see cref="IsVisible"/>. A tab added so is shown until it is hidden, as in AutoCAD 2021:
        /// <c>RibbonControl.HideContextualTab</c> hides it and <c>ShowContextualTab</c> shows it again.
        /// </summary>
        public bool IsContextualTab
        {
            get => _contextual;
            set => Set(ref _contextual, value, IsContextualTabPropertyName);
        }

        /// <summary>Gets or sets whether the contextual tab was shown merged; it is drawn as any contextual tab.</summary>
        public bool IsMergedContextualTab
        {
            get => _merged;
            set => Set(ref _merged, value, IsMergedContextualTabPropertyName);
        }

        /// <summary>Gets the panels, left to right.</summary>
        public RibbonPanelCollection Panels { get; }

        /// <summary>Gets the ribbon the tab is on; null for none.</summary>
        public RibbonControl RibbonControl { get; internal set; }

        internal Assembly Owner { get; set; }

        /// <summary>Finds the first panel whose <see cref="RibbonPanelSource.Id"/> is the given one; case matters.</summary>
        /// <param name="id">The identity.</param>
        /// <returns>The panel; null where there is none.</returns>
        public RibbonPanel FindPanel(string id)
        {
            Given(id);
            return Panels.FirstOrDefault(p => p.Source?.Id == id);
        }

        /// <summary>Finds an item of the tab's panels, those of row panels among them.</summary>
        /// <param name="id">The item's identity; case matters.</param>
        /// <returns>The item; null where there is none.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the id is null.</exception>
        public RibbonItem FindItem(string id) => FindItem(id, out _, false);

        /// <summary>Finds an item of the tab's panels, those of row panels among them.</summary>
        /// <param name="id">The item's identity; case matters.</param>
        /// <param name="searchSubItems">Whether items under an item are looked through too.</param>
        /// <returns>The item; null where there is none.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the id is null.</exception>
        public RibbonItem FindItem(string id, bool searchSubItems) => FindItem(id, out _, searchSubItems);

        /// <summary>Finds an item of the tab's panels and the panel it is in.</summary>
        /// <param name="id">The item's identity; case matters.</param>
        /// <param name="parentPanel">The panel of the item; null where there is none.</param>
        /// <returns>The item; null where there is none.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the id is null.</exception>
        public RibbonItem FindItem(string id, out RibbonPanel parentPanel) => FindItem(id, out parentPanel, false);

        /// <summary>Finds an item of the tab's panels and the panel it is in.</summary>
        /// <param name="id">The item's identity; case matters.</param>
        /// <param name="parentPanel">The panel of the item; null where there is none.</param>
        /// <param name="searchSubItems">Whether items under an item are looked through too.</param>
        /// <returns>The item; null where there is none.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the id is null.</exception>
        public RibbonItem FindItem(string id, out RibbonPanel parentPanel, bool searchSubItems)
        {
            Given(id);

            foreach (RibbonPanel panel in Panels)
            {
                RibbonItem item = panel.FindItem(id, searchSubItems);

                if (item != null)
                {
                    parentPanel = panel;
                    return item;
                }
            }

            parentPanel = null;
            return null;
        }

        /// <summary>Raises <see cref="PropertyChanged"/> and has the ribbon drawn again.</summary>
        /// <param name="propertyName">The property's name.</param>
        protected void NotifyPropertyChanged(string propertyName)
        {
            _propertyChanged?.Invoke(h =>
                ((PropertyChangedEventHandler)h)(this, new PropertyChangedEventArgs(propertyName))
            );
            ToolRibbon.Changed();
        }

        internal void Shown(bool shown)
        {
            NotifyPropertyChanged(IsActivePropertyName);
            (shown ? _activated : _deactivated)?.Invoke(h => ((EventHandler)h)(this, EventArgs.Empty));
        }

        internal static void Given(string id)
        {
            if (id == null)
            {
                throw new ArgumentNullException(nameof(id));
            }
        }

        private bool Set<T>(ref T field, T value, string name)
        {
            if (Equals(field, value))
            {
                return false;
            }

            if (AppId != null)
            {
                throw AppParts.Refusal("The " + _title + " tab");
            }

            field = value;
            NotifyPropertyChanged(name);
            return true;
        }
    }
}
