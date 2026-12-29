using System.ComponentModel;
using System.Reflection;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Hosting;

namespace OpenCAD2D.UI
{
    /// <summary>
    /// A panel of a ribbon tab, AutoCAD's <c>RibbonPanel</c>: what its <see cref="Source"/> holds, under the source's title.
    /// A panel with no source is not drawn.
    /// </summary>
    public class RibbonPanel : INotifyPropertyChanged
    {
        /// <summary>The name of <see cref="Source"/>.</summary>
        public static readonly string SourcePropertyName = "Source";

        /// <summary>The name of <see cref="IsVisible"/>.</summary>
        public static readonly string IsVisiblePropertyName = "IsVisible";

        /// <summary>The name of <see cref="IsEnabled"/>.</summary>
        public static readonly string IsEnabledPropertyName = "IsEnabled";

        private RibbonPanelSource _source;
        private string _id = string.Empty;
        private string _uid;
        private bool _isVisible = true;
        private bool _isEnabled = true;
        private EventList _propertyChanged;

        /// <summary>Makes a panel with no source.</summary>
        public RibbonPanel() { }

        // A panel of the app's own, told by its title; a tool reads it and nothing more.
        internal RibbonPanel(string title)
        {
            _source = new RibbonPanelSource(title);
            IsApp = true;
        }

        internal bool IsApp { get; }

        /// <summary>Raised after a property changed.</summary>
        public event PropertyChangedEventHandler PropertyChanged
        {
            add => (_propertyChanged ?? (_propertyChanged = new EventList())).Add(value);
            remove => _propertyChanged?.Remove(value);
        }

        /// <summary>Gets or sets what the panel holds and its title.</summary>
        public RibbonPanelSource Source
        {
            get => _source;
            set => Set(ref _source, value, SourcePropertyName);
        }

        /// <summary>Gets or sets the panel's identity.</summary>
        public string Id
        {
            get => _id;
            set => Set(ref _id, value, "Id");
        }

        /// <summary>Gets or sets the panel's unique identity, which the tool keeps.</summary>
        public string UID
        {
            get => _uid;
            set => Set(ref _uid, value, "UID");
        }

        /// <summary>Gets or sets whether the panel is drawn.</summary>
        public bool IsVisible
        {
            get => _isVisible;
            set => Set(ref _isVisible, value, IsVisiblePropertyName);
        }

        /// <summary>Gets or sets whether the buttons of the panel can be clicked.</summary>
        public bool IsEnabled
        {
            get => _isEnabled;
            set => Set(ref _isEnabled, value, IsEnabledPropertyName);
        }

        /// <summary>Gets the tab the panel was last added to; null for none.</summary>
        public RibbonTab Tab { get; internal set; }

        /// <summary>Gets the ribbon of the panel's tab; null for none.</summary>
        public RibbonControl RibbonControl => Tab?.RibbonControl;

        internal Assembly Owner { get; set; }

        /// <summary>Finds an item of the panel, those of row panels among them.</summary>
        /// <param name="id">The item's identity; case matters.</param>
        /// <returns>The item; null where there is none.</returns>
        /// <exception cref="System.ArgumentNullException">Thrown when the id is null.</exception>
        public RibbonItem FindItem(string id) => FindItem(id, false);

        /// <summary>Finds an item of the panel, those of row panels among them.</summary>
        /// <param name="id">The item's identity; case matters.</param>
        /// <param name="searchSubItems">Whether items under an item are looked through too.</param>
        /// <returns>The item; null where there is none.</returns>
        /// <exception cref="System.ArgumentNullException">Thrown when the id is null.</exception>
        public RibbonItem FindItem(string id, bool searchSubItems)
        {
            RibbonTab.Given(id);
            return Source?.FindItem(id, searchSubItems);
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

        private void Set<T>(ref T field, T value, string name)
        {
            if (!Equals(field, value))
            {
                if (IsApp)
                {
                    throw AppParts.Refusal("The " + _source.Title + " panel");
                }

                field = value;
                NotifyPropertyChanged(name);
            }
        }
    }
}
