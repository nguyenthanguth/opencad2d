using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Hosting;

namespace OpenCAD2D.UI
{
    /// <summary>
    /// What a ribbon panel holds, AutoCAD's <c>RibbonPanelSource</c>: a title, items left to right, and the small arrow by
    /// the title. A <see cref="RibbonRowBreak"/> among the items starts a row under them, a <see cref="RibbonPanelBreak"/>
    /// puts what follows into the panel's slide-out.
    /// </summary>
    public class RibbonPanelSource : INotifyPropertyChanged
    {
        /// <summary>The name of <see cref="Title"/>.</summary>
        public static readonly string TitlePropertyName = "Title";

        /// <summary>The name of <see cref="Id"/>.</summary>
        public static readonly string IdPropertyName = "Id";

        /// <summary>The name of <see cref="Name"/>.</summary>
        public static readonly string NamePropertyName = "Name";

        /// <summary>The name of <see cref="Description"/>.</summary>
        public static readonly string DescriptionPropertyName = "Description";

        /// <summary>The name of <see cref="Tag"/>.</summary>
        public static readonly string TagPropertyName = "Tag";

        /// <summary>The name of <see cref="DialogLauncher"/>.</summary>
        public static readonly string DialogLauncherPropertyName = "DialogLauncher";

        private string _title;
        private string _id;
        private string _name;
        private string _description;
        private string _uid;
        private object _tag;
        private RibbonCommandItem _launcher;
        private EventList _propertyChanged;

        /// <summary>Makes a source with no item.</summary>
        public RibbonPanelSource() { }

        internal RibbonPanelSource(string title)
        {
            _title = title;
            Items.App = title;
        }

        /// <summary>Raised after a property changed.</summary>
        public event PropertyChangedEventHandler PropertyChanged
        {
            add => (_propertyChanged ?? (_propertyChanged = new EventList())).Add(value);
            remove => _propertyChanged?.Remove(value);
        }

        /// <summary>Gets or sets the panel's name, drawn under its items.</summary>
        public string Title
        {
            get => _title;
            set => Set(ref _title, value, TitlePropertyName);
        }

        /// <summary>Gets or sets the identity <c>FindPanel</c> looks for.</summary>
        public string Id
        {
            get => _id;
            set => Set(ref _id, value, IdPropertyName);
        }

        /// <summary>Gets or sets the source's name.</summary>
        public string Name
        {
            get => _name;
            set => Set(ref _name, value, NamePropertyName);
        }

        /// <summary>Gets or sets what the panel is for.</summary>
        public string Description
        {
            get => _description;
            set => Set(ref _description, value, DescriptionPropertyName);
        }

        /// <summary>Gets or sets the unique identity, which the tool keeps.</summary>
        public string UID
        {
            get => _uid;
            set => Set(ref _uid, value, "UID");
        }

        /// <summary>Gets or sets what the tool keeps with the source.</summary>
        public object Tag
        {
            get => _tag;
            set => Set(ref _tag, value, TagPropertyName);
        }

        /// <summary>Gets or sets the button the small arrow by the title runs; null for no arrow.</summary>
        public RibbonCommandItem DialogLauncher
        {
            get => _launcher;
            set => Set(ref _launcher, value, DialogLauncherPropertyName);
        }

        /// <summary>Gets the items, left to right.</summary>
        public RibbonItemCollection Items { get; } = new RibbonItemCollection();

        /// <summary>Gets the items one by one, those of row panels in place of the row panels.</summary>
        /// <returns>The items.</returns>
        public RibbonItemEnumerator GetItemEnumerator() => new RibbonItemEnumerator(Items);

        /// <summary>Finds an item, those of row panels among them.</summary>
        /// <param name="id">The item's identity; case matters.</param>
        /// <returns>The item; null where there is none.</returns>
        /// <exception cref="System.ArgumentNullException">Thrown when the id is null.</exception>
        public RibbonItem FindItem(string id) => FindItem(id, false);

        /// <summary>Finds an item, those of row panels among them.</summary>
        /// <param name="id">The item's identity; case matters.</param>
        /// <param name="searchSubItems">Whether items under an item are looked through too.</param>
        /// <returns>The item; null where there is none.</returns>
        /// <exception cref="System.ArgumentNullException">Thrown when the id is null.</exception>
        public RibbonItem FindItem(string id, bool searchSubItems)
        {
            RibbonTab.Given(id);
            IEnumerable<RibbonItem> leaves = RibbonItemEnumerator.Leaves(Items);
            return (searchSubItems ? leaves.SelectMany(WithSubItems) : leaves).FirstOrDefault(i => i.Id == id);
        }

        // An item, then what is under it: the list of a list button, a menu item or a combo box.
        private static IEnumerable<RibbonItem> WithSubItems(RibbonItem item)
        {
            yield return item;

            IEnumerable<object> under =
                item is RibbonListButton button ? button.Items
                : item is RibbonMenuItem menu ? menu.Items
                : item is RibbonList list ? (IEnumerable<object>)list.Items
                : Enumerable.Empty<object>();

            foreach (RibbonItem inner in under.OfType<RibbonItem>().SelectMany(WithSubItems))
            {
                yield return inner;
            }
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
                if (Items.App != null)
                {
                    throw AppParts.Refusal("The " + Items.App + " panel");
                }

                field = value;
                NotifyPropertyChanged(name);
            }
        }
    }
}
