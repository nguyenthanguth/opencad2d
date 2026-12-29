using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.Windows
{
    /// <summary>A menu, or an item that opens one: it holds items.</summary>
    public abstract class Menu
    {
        private readonly MenuItemCollection _items;

        /// <summary>Makes a menu with no items.</summary>
        protected Menu() => _items = new MenuItemCollection(this);

        /// <summary>Gets the items, in the order they are shown.</summary>
        public virtual MenuItemCollection MenuItems => _items;
    }

    /// <summary>
    /// An item of a right-click menu a tool adds: <c>var item = new MenuItem("Count blocks"); item.Click += Count;</c>.
    /// An item that holds items opens them as a menu of its own.
    /// </summary>
    public class MenuItem : Menu, IMenuItem
    {
        private readonly EventList _click = new EventList();

        /// <summary>Makes an item with words.</summary>
        /// <param name="value">The words.</param>
        public MenuItem(string value) => Text = value;

        /// <summary>Makes an item with words and a picture.</summary>
        /// <param name="value">The words.</param>
        /// <param name="icon">The picture.</param>
        public MenuItem(string value, Icon icon)
            : this(value) => Icon = icon;

        /// <summary>Gets or sets the words.</summary>
        public virtual string Text { get; set; }

        /// <summary>Gets or sets whether the item can be chosen: true.</summary>
        public virtual bool Enabled { get; set; } = true;

        /// <summary>Gets or sets whether the item is ticked.</summary>
        public virtual bool Checked { get; set; }

        /// <summary>Gets or sets whether the item is shown: true.</summary>
        public virtual bool Visible { get; set; } = true;

        /// <summary>Gets or sets the picture beside the words.</summary>
        public virtual Icon Icon { get; set; }

        /// <summary>Is told that the item was chosen.</summary>
        public virtual event EventHandler Click
        {
            add => _click.Add(value);
            remove => _click.Remove(value);
        }

        IEnumerable<IMenuItem> IMenuItem.Items => MenuItems;

        void IMenuItem.OnClicked(EventArgs eventArgs) =>
            _click.Invoke(handler => ((EventHandler)handler)(this, eventArgs ?? EventArgs.Empty));
    }

    /// <summary>The items of a menu, in order.</summary>
    public sealed class MenuItemCollection : IEnumerable<IMenuItem>, IList
    {
        private readonly List<MenuItem> _items = new List<MenuItem>();

        /// <summary>Makes the items of a menu.</summary>
        /// <param name="owner">The menu.</param>
        /// <exception cref="ArgumentNullException">Thrown when the menu is null.</exception>
        public MenuItemCollection(Menu owner)
        {
            if (owner == null)
            {
                throw new ArgumentNullException(nameof(owner));
            }
        }

        /// <summary>Gets how many there are.</summary>
        public int Count => _items.Count;

        /// <summary>Gets false: items can be added.</summary>
        public bool IsFixedSize => false;

        /// <summary>Gets false: items can be changed.</summary>
        public bool IsReadOnly => false;

        /// <summary>Gets or sets an item by its place.</summary>
        /// <param name="index">The place, from 0.</param>
        public MenuItem this[int index]
        {
            get => _items[index];
            set => _items[index] = Given(value);
        }

        /// <summary>Adds an item at the end.</summary>
        /// <param name="value">The item.</param>
        /// <returns>Its place.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the item is null.</exception>
        public int Add(MenuItem value)
        {
            _items.Add(Given(value));
            return _items.Count - 1;
        }

        /// <summary>Puts an item at a place.</summary>
        /// <param name="index">The place.</param>
        /// <param name="value">The item.</param>
        public void Insert(int index, MenuItem value) => _items.Insert(index, Given(value));

        /// <summary>Takes an item away; one that is not there changes nothing.</summary>
        /// <param name="value">The item.</param>
        public void Remove(MenuItem value) => _items.Remove(value);

        /// <summary>Takes away the item at a place.</summary>
        /// <param name="index">The place.</param>
        public void RemoveAt(int index) => _items.RemoveAt(index);

        /// <summary>Takes every item away.</summary>
        public void Clear() => _items.Clear();

        /// <summary>Gets whether an item is among them.</summary>
        /// <param name="value">The item.</param>
        /// <returns>True where it is.</returns>
        public bool Contains(MenuItem value) => _items.Contains(value);

        /// <summary>Gets the place of an item, -1 where it is not there.</summary>
        /// <param name="value">The item.</param>
        /// <returns>The place.</returns>
        public int IndexOf(MenuItem value) => _items.IndexOf(value);

        /// <summary>Copies the items into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">Where in it they start.</param>
        public void CopyTo(MenuItem[] array, int index) => _items.CopyTo(array, index);

        /// <summary>Gives the items in order.</summary>
        /// <returns>The items.</returns>
        public IEnumerator<IMenuItem> GetEnumerator() => _items.Cast<IMenuItem>().GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        object IList.this[int index]
        {
            get => _items[index];
            set => this[index] = (MenuItem)value;
        }

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => _items;

        int IList.Add(object value) => Add((MenuItem)value);

        bool IList.Contains(object value) => value is MenuItem item && Contains(item);

        int IList.IndexOf(object value) => value is MenuItem item ? IndexOf(item) : -1;

        void IList.Insert(int index, object value) => Insert(index, (MenuItem)value);

        void IList.Remove(object value) => Remove(value as MenuItem);

        void ICollection.CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);

        private static MenuItem Given(MenuItem value) => value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// The items a tool adds to a right-click menu, given to <c>Application.AddDefaultContextMenuExtension</c> (nothing
    /// selected) or <c>Application.AddObjectContextMenuExtension</c> (objects of a class selected).
    /// </summary>
    public class ContextMenuExtension : Menu, IDisposable
    {
        private readonly EventList _popup = new EventList();

        /// <summary>Makes a set of items.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public ContextMenuExtension() => Tool = Assembly.GetCallingAssembly();

        /// <summary>
        /// Gets or sets the title. In the menu of nothing selected the items of a titled set open from an item of this name;
        /// in the menu of selected objects they stand in the menu itself.
        /// </summary>
        public string Title { get; set; }

        /// <summary>Is told before the menu that holds these items is shown, so that they may be ticked, greyed or hidden.</summary>
        public event EventHandler Popup
        {
            add => _popup.Add(value);
            remove => _popup.Remove(value);
        }

        // The assembly that made the set, which takes it away as it ends.
        internal Assembly Tool { get; }

        internal void RaisePopup() => _popup.Invoke(handler => ((EventHandler)handler)(this, EventArgs.Empty));

        /// <summary>Takes the items out of every menu.</summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>Takes the items out of every menu.</summary>
        /// <param name="A_0">True where <see cref="Dispose()"/> was called.</param>
        protected virtual void Dispose(bool A_0)
        {
            if (A_0)
            {
                ToolMenus.Drop(this);
            }
        }
    }
}
