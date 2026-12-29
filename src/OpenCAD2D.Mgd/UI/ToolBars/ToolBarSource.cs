using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Hosting;

namespace OpenCAD2D.UI.ToolBars
{
    /// <summary>The items of a toolbar, AutoCAD's <c>ValidatingRibbonItemCollection</c>: no null and no id twice.</summary>
    public class ValidatingRibbonItemCollection : RibbonItemCollection
    {
        private EventList _changed;

        /// <summary>Makes a list of items of no toolbar.</summary>
        public ValidatingRibbonItemCollection() { }

        /// <summary>Raised after the list changed.</summary>
        public override event NotifyCollectionChangedEventHandler CollectionChanged
        {
            add => (_changed ?? (_changed = new EventList())).Add(value);
            remove => _changed?.Remove(value);
        }

        /// <inheritdoc/>
        protected override void InsertItem(int index, RibbonItem item)
        {
            Check(item, -1);
            base.InsertItem(index, item);
        }

        /// <inheritdoc/>
        protected override void SetItem(int index, RibbonItem item)
        {
            Check(item, index);
            base.SetItem(index, item);
        }

        /// <inheritdoc/>
        protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
        {
            base.OnCollectionChanged(e);
            _changed?.Invoke(h => ((NotifyCollectionChangedEventHandler)h)(this, e));
        }

        // An item with an id is in the list once; one without may be there twice.
        private void Check(RibbonItem item, int replaced)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item), "A toolbar takes no null item.");
            }

            for (int i = 0; i < Count; i++)
            {
                if (i != replaced && !string.IsNullOrEmpty(item.Id) && this[i].Id == item.Id)
                {
                    throw new ArgumentException(
                        "An item with the Id [" + item.Id + "] already exists in the collection!"
                    );
                }
            }
        }
    }

    /// <summary>A toolbar, AutoCAD's <c>ToolBarSource</c>: its id and its items.</summary>
    public class ToolBarSource : INotifyPropertyChanged
    {
        /// <summary>The name of <see cref="Id"/>.</summary>
        public static readonly string IdPropertyName = "Id";

        private EventList _propertyChanged;
        private string _id = string.Empty;
        private ValidatingRibbonItemCollection _items = new ValidatingRibbonItemCollection();

        /// <summary>Makes a toolbar with no item.</summary>
        public ToolBarSource() { }

        /// <summary>Raised after a property changed.</summary>
        public event PropertyChangedEventHandler PropertyChanged
        {
            add => (_propertyChanged ?? (_propertyChanged = new EventList())).Add(value);
            remove => _propertyChanged?.Remove(value);
        }

        /// <summary>Gets or sets the toolbar's identity.</summary>
        public string Id
        {
            get => _id;
            set
            {
                if (_id != value)
                {
                    _id = value;
                    NotifyPropertyChanged(IdPropertyName);
                }
            }
        }

        /// <summary>Gets or sets the items, left to right.</summary>
        /// <exception cref="ArgumentNullException">Thrown when the list is null.</exception>
        public ValidatingRibbonItemCollection Items
        {
            get => _items;
            set
            {
                if (_items != value)
                {
                    _items = value ?? throw new ArgumentNullException(nameof(value));
                    NotifyPropertyChanged("Items");
                }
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
    }

    /// <summary>
    /// The quick access toolbar, AutoCAD's <c>QuickAccessToolBarSource</c>, from <c>ComponentManager.QuickAccessToolBar</c>:
    /// the buttons tools add are drawn in the title bar after Redo. The app's own buttons are not listed.
    /// </summary>
    public class QuickAccessToolBarSource : ToolBarSource
    {
        private readonly List<RibbonItem> _standard = new List<RibbonItem>();

        /// <summary>Makes a toolbar with no item.</summary>
        public QuickAccessToolBarSource() => Id = "QuickAccessToolBar";

        /// <summary>Adds a button as a standard item, at the end of <see cref="ToolBarSource.Items"/>.</summary>
        /// <param name="item">The item.</param>
        /// <exception cref="ArgumentNullException">Thrown when the item is null.</exception>
        /// <exception cref="ArgumentException">Thrown when an item of the toolbar has its id.</exception>
        public void AddStandardItem(RibbonItem item)
        {
            Items.Add(item);
            _standard.Add(item);
        }

        /// <summary>Takes out an item that <see cref="AddStandardItem"/> put there.</summary>
        /// <param name="item">The item.</param>
        /// <exception cref="ArgumentException">Thrown for an item that is no standard item.</exception>
        public void RemoveStandardItem(RibbonItem item)
        {
            if (!_standard.Remove(item))
            {
                throw new ArgumentException("Cannot find item in the standard item collection!", nameof(item));
            }

            Items.Remove(item);
        }

        // What a tool that is unloaded added goes.
        internal void Forget(Func<RibbonItem, bool> gone)
        {
            foreach (RibbonItem item in Items.Where(gone).ToList())
            {
                _standard.Remove(item);
                Items.Remove(item);
            }
        }
    }
}
