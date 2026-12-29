using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Hosting;
using OpenCAD2D.Plugins;

namespace OpenCAD2D.UI
{
    /// <summary>The tabs of a ribbon, left to right: AutoCAD's <c>RibbonTabCollection</c>.</summary>
    public class RibbonTabCollection : ObservableCollection<RibbonTab>
    {
        private readonly RibbonControl _control;
        private EventList _changed;

        /// <summary>Makes a list of tabs of no ribbon.</summary>
        public RibbonTabCollection() { }

        internal RibbonTabCollection(RibbonControl control)
        {
            _control = control;

            foreach (CadAppTab app in CadAppTab.All)
            {
                base.InsertItem(Count, new RibbonTab(app) { RibbonControl = control });
            }
        }

        /// <summary>Raised after the list changed.</summary>
        public override event NotifyCollectionChangedEventHandler CollectionChanged
        {
            add => (_changed ?? (_changed = new EventList())).Add(value);
            remove => _changed?.Remove(value);
        }

        /// <inheritdoc/>
        protected override void MoveItem(int oldIndex, int newIndex)
        {
            Keep(oldIndex);
            Keep(newIndex);
            base.MoveItem(oldIndex, newIndex);
        }

        /// <inheritdoc/>
        protected override void InsertItem(int index, RibbonTab item)
        {
            Own(item);
            base.InsertItem(index, item);
        }

        /// <inheritdoc/>
        protected override void SetItem(int index, RibbonTab item)
        {
            Keep(index);
            RibbonTab old = this[index];
            Own(item);
            base.SetItem(index, item);
            Leave(old);
        }

        /// <inheritdoc/>
        protected override void RemoveItem(int index)
        {
            Keep(index);
            RibbonTab old = this[index];
            base.RemoveItem(index);
            Leave(old);
        }

        /// <inheritdoc/>
        protected override void ClearItems()
        {
            for (int i = 0; i < Count; i++)
            {
                Keep(i);
            }

            RibbonTab[] old = this.ToArray();
            base.ClearItems();

            foreach (RibbonTab tab in old)
            {
                Leave(tab);
            }
        }

        /// <inheritdoc/>
        protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
        {
            base.OnCollectionChanged(e);
            _changed?.Invoke(h => ((NotifyCollectionChangedEventHandler)h)(this, e));
            ToolRibbon.Changed();
        }

        // The ribbon's own list keeps the app's tabs where they are.
        private void Keep(int index)
        {
            if (_control != null && this[index].AppId != null)
            {
                throw AppParts.Refusal("The " + this[index].Title + " tab");
            }
        }

        private void Own(RibbonTab tab)
        {
            if (tab == null)
            {
                throw new ArgumentNullException("item");
            }

            tab.Owner = ToolOwner.Caller();

            if (_control != null)
            {
                tab.RibbonControl = _control;
            }
        }

        private void Leave(RibbonTab tab)
        {
            if (_control != null && !Contains(tab))
            {
                _control.Left(tab);
                tab.RibbonControl = null;
            }
        }
    }

    /// <summary>The panels of a ribbon tab, left to right: AutoCAD's <c>RibbonPanelCollection</c>.</summary>
    public class RibbonPanelCollection : ObservableCollection<RibbonPanel>
    {
        private readonly RibbonTab _tab;
        private EventList _changed;

        /// <summary>Makes a list of panels of no tab.</summary>
        public RibbonPanelCollection() { }

        internal RibbonPanelCollection(RibbonTab tab) => _tab = tab;

        /// <summary>Raised after the list changed.</summary>
        public override event NotifyCollectionChangedEventHandler CollectionChanged
        {
            add => (_changed ?? (_changed = new EventList())).Add(value);
            remove => _changed?.Remove(value);
        }

        // The app's panels stand first, so that the list says what is drawn.
        private int Kept => this.TakeWhile(p => p.IsApp).Count();

        internal void AddApp(RibbonPanel panel)
        {
            panel.Tab = _tab;
            base.InsertItem(Count, panel);
        }

        /// <inheritdoc/>
        protected override void InsertItem(int index, RibbonPanel item)
        {
            Own(item);
            base.InsertItem(Math.Max(index, Math.Min(Kept, Count)), item);
        }

        /// <inheritdoc/>
        protected override void MoveItem(int oldIndex, int newIndex)
        {
            Keep(oldIndex);
            Keep(newIndex);
            base.MoveItem(oldIndex, newIndex);
        }

        /// <inheritdoc/>
        protected override void SetItem(int index, RibbonPanel item)
        {
            Keep(index);
            RibbonPanel old = this[index];
            Own(item);
            base.SetItem(index, item);
            Leave(old);
        }

        /// <inheritdoc/>
        protected override void RemoveItem(int index)
        {
            Keep(index);
            RibbonPanel old = this[index];
            base.RemoveItem(index);
            Leave(old);
        }

        /// <inheritdoc/>
        protected override void ClearItems()
        {
            for (int i = 0; i < Count; i++)
            {
                Keep(i);
            }

            RibbonPanel[] old = this.ToArray();
            base.ClearItems();

            foreach (RibbonPanel panel in old)
            {
                Leave(panel);
            }
        }

        /// <inheritdoc/>
        protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
        {
            base.OnCollectionChanged(e);
            _changed?.Invoke(h => ((NotifyCollectionChangedEventHandler)h)(this, e));
            ToolRibbon.Changed();
        }

        private void Keep(int index)
        {
            if (this[index].IsApp)
            {
                throw AppParts.Refusal("The " + this[index].Source.Title + " panel");
            }
        }

        private void Own(RibbonPanel panel)
        {
            if (panel == null)
            {
                throw new ArgumentNullException("item");
            }

            if (panel.IsApp)
            {
                throw AppParts.Refusal("The " + panel.Source.Title + " panel");
            }

            panel.Owner = ToolOwner.Caller();

            if (_tab != null)
            {
                panel.Tab = _tab;
            }
        }

        private void Leave(RibbonPanel panel)
        {
            if (_tab != null && panel.Tab == _tab && !Contains(panel))
            {
                panel.Tab = null;
            }
        }
    }

    /// <summary>
    /// The items of a panel or a row panel, in their order: AutoCAD's <c>RibbonItemCollection</c>. A null item may be in the
    /// list and is not drawn.
    /// </summary>
    public class RibbonItemCollection : ObservableCollection<RibbonItem>
    {
        /// <summary>Makes a list of items of no panel.</summary>
        public RibbonItemCollection() { }

        // The title of the app's panel whose list this is, which takes no item; null for a tool's.
        internal string App { get; set; }

        // The list button or menu item whose list this is, which says what it takes; null for a panel's.
        internal object Holder { get; set; }

        /// <inheritdoc/>
        protected override void InsertItem(int index, RibbonItem item)
        {
            if (App != null)
            {
                throw AppParts.Refusal("The " + App + " panel");
            }

            Take(item);
            Own(item);
            base.InsertItem(index, item);
            Join(item);
        }

        /// <inheritdoc/>
        protected override void SetItem(int index, RibbonItem item)
        {
            Take(item);
            Own(item);
            RibbonItem old = this[index];
            base.SetItem(index, item);
            Leave(old);
            Join(item);
        }

        /// <inheritdoc/>
        protected override void RemoveItem(int index)
        {
            RibbonItem old = this[index];
            base.RemoveItem(index);
            Leave(old);
        }

        /// <inheritdoc/>
        protected override void ClearItems()
        {
            RibbonItem[] old = this.ToArray();
            base.ClearItems();

            foreach (RibbonItem item in old)
            {
                Leave(item);
            }
        }

        /// <inheritdoc/>
        protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
        {
            base.OnCollectionChanged(e);
            (Holder as RibbonListButton)?.ListChanged(e);
            (Holder as RibbonMenuItem)?.ListChanged();
            ToolRibbon.Changed();
        }

        // A list button and a menu take their own kinds of item only, and no null; no list takes what it is under.
        private void Take(RibbonItem item)
        {
            if (Holder is RibbonListButton list && !list.Takes(item))
            {
                throw new InvalidOperationException(list.Refusal);
            }

            if (Holder is RibbonMenuItem && !RibbonMenuItem.Takes(item))
            {
                throw new InvalidOperationException(
                    "Attempting to add invalid object in RibbonMenuItem.Items collection. Valid objects are RibbonMenuItem and RibbonSeparator."
                );
            }

            RibbonItemTree.Refuse(Holder as RibbonItem, item);
        }

        private void Join(RibbonItem item)
        {
            if (Holder is RibbonRadioButtonGroup group && item is RibbonToggleButton toggle)
            {
                toggle.Group = group;
            }
        }

        private void Leave(RibbonItem item)
        {
            if (
                item is RibbonToggleButton toggle
                && toggle.Group != null
                && toggle.Group == Holder
                && !Contains(toggle)
            )
            {
                toggle.Group = null;
            }
        }

        private static void Own(RibbonItem item)
        {
            if (item != null)
            {
                item.Owner = ToolOwner.Caller();
            }
        }
    }
}
