using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows.Controls;
using System.Windows.Input;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Hosting;

namespace OpenCAD2D.UI
{
    /// <summary>What <c>CurrentChanged</c> of a list or a list button gives: AutoCAD's <c>RibbonPropertyChangedEventArgs</c>.</summary>
    public class RibbonPropertyChangedEventArgs : EventArgs
    {
        internal RibbonPropertyChangedEventArgs(object oldValue, object newValue)
        {
            OldValue = oldValue;
            NewValue = newValue;
        }

        /// <summary>Gets what there was.</summary>
        public object OldValue { get; }

        /// <summary>Gets what there is.</summary>
        public object NewValue { get; }
    }

    /// <summary>What a list gives before its current item changes: AutoCAD's <c>RibbonPropertyChangingEventArgs</c>.</summary>
    public class RibbonPropertyChangingEventArgs : EventArgs
    {
        internal RibbonPropertyChangingEventArgs(object newValue) => NewValue = newValue;

        /// <summary>Gets or sets what is about to be taken; a handler may give another.</summary>
        public object NewValue { get; set; }
    }

    /// <summary>
    /// A list to pick one thing from, AutoCAD's <c>RibbonList</c>: the base of the combo box and the gallery.
    /// <see cref="Current"/> is null until the window draws the list, which then takes its first item;
    /// <see cref="CurrentChanged"/> is raised from that moment on, as in AutoCAD 2021.
    /// </summary>
    public abstract class RibbonList : RibbonItem
    {
        /// <summary>The name of <see cref="Current"/>.</summary>
        public static readonly string CurrentPropertyName = "Current";

        /// <summary>The name of <see cref="DropDownWidth"/>.</summary>
        public static readonly string DropDownWidthPropertyName = "DropDownWidth";

        /// <summary>The name of <see cref="MaxDropDownHeight"/>.</summary>
        public static readonly string MaxDropDownHeightPropertyName = "MaxDropDownHeight";

        private readonly Entries _items;
        private EventList _currentChanging;
        private EventList _currentChanged;
        private EventList _opened;
        private EventList _closed;
        private object _current;
        private double _dropDownWidth = double.NaN;
        private double _maxDropDownHeight = 360;

        /// <summary>Makes a list with no item, 200 wide.</summary>
        protected RibbonList()
        {
            _items = new Entries(this);
            ShowImage = false;
            Width = 200;
            MinWidth = 100;
        }

        /// <summary>Raised before <see cref="Current"/> changes, once the list is drawn.</summary>
        public event EventHandler<RibbonPropertyChangingEventArgs> CurrentChanging
        {
            add => (_currentChanging ?? (_currentChanging = new EventList())).Add(value);
            remove => _currentChanging?.Remove(value);
        }

        /// <summary>Raised after <see cref="Current"/> changed, by the user or by code, once the list is drawn.</summary>
        public event EventHandler<RibbonPropertyChangedEventArgs> CurrentChanged
        {
            add => (_currentChanged ?? (_currentChanged = new EventList())).Add(value);
            remove => _currentChanged?.Remove(value);
        }

        /// <summary>Raised when the list drops.</summary>
        public event EventHandler<EventArgs> DropDownOpened
        {
            add => (_opened ?? (_opened = new EventList())).Add(value);
            remove => _opened?.Remove(value);
        }

        /// <summary>Raised when the list shuts.</summary>
        public event EventHandler<EventArgs> DropDownClosed
        {
            add => (_closed ?? (_closed = new EventList())).Add(value);
            remove => _closed?.Remove(value);
        }

        /// <summary>
        /// Gets the items, top to bottom: ribbon items, drawn by their picture and words, or anything, drawn as it writes
        /// itself.
        /// </summary>
        public ObservableCollection<object> Items => _items;

        /// <summary>
        /// Gets or sets the item picked, which may be one that is not in <see cref="Items"/>. An item taken out of a list
        /// that is drawn stops being current, and <c>Clear()</c> of its items leaves none whatever it was.
        /// </summary>
        public object Current
        {
            get => _current;
            set => SetCurrent(value);
        }

        /// <summary>Gets or sets how wide the dropped list is; NaN for the box's width.</summary>
        public double DropDownWidth
        {
            get => _dropDownWidth;
            set => Set(ref _dropDownWidth, value, DropDownWidthPropertyName);
        }

        /// <summary>Gets or sets how high the dropped list may be.</summary>
        public double MaxDropDownHeight
        {
            get => _maxDropDownHeight;
            set => Set(ref _maxDropDownHeight, value, MaxDropDownHeightPropertyName);
        }

        /// <summary>Raises <see cref="CurrentChanging"/>.</summary>
        /// <param name="args">What is about to be taken.</param>
        protected virtual void OnCurrentChanging(RibbonPropertyChangingEventArgs args) =>
            _currentChanging?.Invoke(h => ((EventHandler<RibbonPropertyChangingEventArgs>)h)(this, args));

        /// <summary>Raises <see cref="CurrentChanged"/>.</summary>
        /// <param name="args">What there was and what there is.</param>
        protected virtual void OnCurrentChanged(RibbonPropertyChangedEventArgs args) =>
            _currentChanged?.Invoke(h => ((EventHandler<RibbonPropertyChangedEventArgs>)h)(this, args));

        // The window drew the list: the first item is picked, with no event.
        internal override void Initialize()
        {
            if (IsInitialized)
            {
                return;
            }

            base.Initialize();

            if (_current == null)
            {
                foreach (object item in _items)
                {
                    if (item != null)
                    {
                        _current = item;
                        break;
                    }
                }
            }
        }

        internal void Dropped(bool open) =>
            (open ? _opened : _closed)?.Invoke(h => ((EventHandler<EventArgs>)h)(this, EventArgs.Empty));

        // What a tool that is unloaded put into the list, or picked of it, goes.
        internal void Forget(Func<object, bool> gone)
        {
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                if (_items[i] != null && gone(_items[i]))
                {
                    _items.RemoveAt(i);
                }
            }

            if (_current != null && gone(_current))
            {
                _current = null;
            }
        }

        // What a drawn list does when another is current, before it tells of it.
        internal virtual void Followed() { }

        // The words an entry is drawn with.
        internal static string Words(object entry) =>
            entry is RibbonItem item ? item.Text ?? string.Empty : entry.ToString();

        // The current item went from the list.
        internal virtual void Lost() => SetCurrent(null);

        private void SetCurrent(object value)
        {
            if (Equals(_current, value))
            {
                return;
            }

            if (IsInitialized)
            {
                var changing = new RibbonPropertyChangingEventArgs(value);
                OnCurrentChanging(changing);
                value = changing.NewValue;

                if (Equals(_current, value))
                {
                    return;
                }
            }

            object old = _current;
            _current = value;
            NotifyPropertyChanged(CurrentPropertyName);

            if (IsInitialized)
            {
                Followed();
                OnCurrentChanged(new RibbonPropertyChangedEventArgs(old, value));
            }
        }

        // The items, which tell the ribbon of a change and keep whose each ribbon item is.
        private sealed class Entries : ObservableCollection<object>
        {
            private readonly RibbonList _list;

            internal Entries(RibbonList list) => _list = list;

            protected override void InsertItem(int index, object item)
            {
                RibbonItemTree.Refuse(_list, item);
                Own(item);
                base.InsertItem(index, item);
            }

            protected override void SetItem(int index, object item)
            {
                RibbonItemTree.Refuse(_list, item);
                Own(item);
                base.SetItem(index, item);
            }

            protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
            {
                base.OnCollectionChanged(e);

                // Clear() takes the current item of a drawn list even where it was not in it, as in AutoCAD 2021.
                bool cleared = e.Action == NotifyCollectionChangedAction.Reset;
                bool removed =
                    e.Action != NotifyCollectionChangedAction.Move
                    && e.OldItems != null
                    && e.OldItems.Contains(_list._current)
                    && !Contains(_list._current);

                if (_list.IsInitialized && _list._current != null && (cleared || removed))
                {
                    _list.Lost();
                }

                ToolRibbon.Changed();
            }

            private static void Own(object item)
            {
                if (item is RibbonItem ribbon)
                {
                    ribbon.Owner = ToolOwner.Caller();
                }
            }
        }
    }

    /// <summary>
    /// A combo box of the ribbon, AutoCAD's <c>RibbonCombo</c>: pick one of the items, or, where
    /// <see cref="IsEditable"/>, type. A pick sets <see cref="RibbonList.Current"/> and runs nothing: handle
    /// <see cref="RibbonList.CurrentChanged"/>.
    /// </summary>
    public class RibbonCombo : RibbonList
    {
        /// <summary>The name of <see cref="CommandHandler"/>.</summary>
        public static readonly string CommandHandlerPropertyName = "CommandHandler";

        /// <summary>The name of <see cref="EditableText"/>.</summary>
        public static readonly string EditableTextPropertyName = "EditableText";

        /// <summary>The name of <see cref="IsEditable"/>.</summary>
        public static readonly string IsEditablePropertyName = "IsEditable";

        /// <summary>The name of <see cref="IsTextSearchEnabled"/>.</summary>
        public static readonly string IsTextSearchEnabledPropertyName = "IsTextSearchEnabled";

        private EventList _textChanging;
        private EventList _textChanged;
        private ICommand _handler;
        private string _editableText;
        private bool _isEditable;
        private bool _textSearch = true;

        /// <summary>Makes a combo box with no item, 200 wide.</summary>
        public RibbonCombo() { }

        /// <summary>Raised before <see cref="EditableText"/> changes.</summary>
        public event EventHandler<RibbonPropertyChangingEventArgs> EditableTextChanging
        {
            add => (_textChanging ?? (_textChanging = new EventList())).Add(value);
            remove => _textChanging?.Remove(value);
        }

        /// <summary>Raised after <see cref="EditableText"/> changed.</summary>
        public event EventHandler<RibbonPropertyChangedEventArgs> EditableTextChanged
        {
            add => (_textChanged ?? (_textChanged = new EventList())).Add(value);
            remove => _textChanged?.Remove(value);
        }

        /// <summary>Gets or sets what runs when text typed into an editable box is taken by Enter; null for nothing.</summary>
        public ICommand CommandHandler
        {
            get => _handler;
            set => Set(ref _handler, value, CommandHandlerPropertyName);
        }

        /// <summary>Gets or sets the text of an editable box. It does not change <see cref="RibbonList.Current"/>.</summary>
        public string EditableText
        {
            get => _editableText;
            set
            {
                if (_editableText == value)
                {
                    return;
                }

                var changing = new RibbonPropertyChangingEventArgs(value);
                OnEditableTextChanging(changing);
                value = changing.NewValue?.ToString();

                if (_editableText == value)
                {
                    return;
                }

                string old = _editableText;
                _editableText = value;
                OnEditableTextChanged(new RibbonPropertyChangedEventArgs(old, value));
                NotifyPropertyChanged(EditableTextPropertyName);
            }
        }

        /// <summary>Gets or sets whether the box takes typed text.</summary>
        public bool IsEditable
        {
            get => _isEditable;
            set => Set(ref _isEditable, value, IsEditablePropertyName);
        }

        /// <summary>Gets or sets whether typing in the dropped list goes to the item whose words begin so.</summary>
        public bool IsTextSearchEnabled
        {
            get => _textSearch;
            set => Set(ref _textSearch, value, IsTextSearchEnabledPropertyName);
        }

        /// <summary>Gets how the box runs: across.</summary>
        public Orientation Orientation => Orientation.Horizontal;

        /// <summary>Raises <see cref="EditableTextChanging"/>.</summary>
        /// <param name="args">What is about to be taken.</param>
        protected virtual void OnEditableTextChanging(RibbonPropertyChangingEventArgs args) =>
            _textChanging?.Invoke(h => ((EventHandler<RibbonPropertyChangingEventArgs>)h)(this, args));

        /// <summary>Raises <see cref="EditableTextChanged"/>.</summary>
        /// <param name="args">What there was and what there is.</param>
        protected virtual void OnEditableTextChanged(RibbonPropertyChangedEventArgs args) =>
            _textChanged?.Invoke(h => ((EventHandler<RibbonPropertyChangedEventArgs>)h)(this, args));

        // A drawn editable box shows the words of what code or a pick makes current, as AutoCAD 2021's.
        internal override void Followed()
        {
            if (IsEditable && Current != null)
            {
                EditableText = Words(Current);
            }
        }

        // The words of the item that went go with it; words typed over them stay.
        internal override void Lost()
        {
            if (IsEditable && EditableText == Words(Current))
            {
                EditableText = string.Empty;
            }

            base.Lost();
        }

        // Enter in an editable box.
        internal void Take(string typed)
        {
            EditableText = typed;
            RibbonCommandItem.Run(CommandHandler, this);
        }
    }

    /// <summary>
    /// Items shown as pictures to pick from, AutoCAD's <c>RibbonGallery</c>: in the panel itself, or behind a box or a
    /// button (<see cref="DisplayMode"/>). A click on an item makes it current and runs its command, or the gallery's where
    /// it has none, with the item as the parameter.
    /// </summary>
    public class RibbonGallery : RibbonCombo
    {
        /// <summary>The name of <see cref="DisplayMode"/>.</summary>
        public static readonly string DisplayModePropertyName = "DisplayMode";

        /// <summary>The name of <see cref="ItemHeight"/>.</summary>
        public static readonly string ItemHeightPropertyName = "ItemHeight";

        /// <summary>The name of <see cref="ItemWidth"/>.</summary>
        public static readonly string ItemWidthPropertyName = "ItemWidth";

        private GalleryDisplayMode _mode = GalleryDisplayMode.Window;
        private double _itemWidth = double.NaN;
        private double _itemHeight = double.NaN;
        private int _rows = 1;

        /// <summary>Makes a gallery with no item.</summary>
        public RibbonGallery() => MaxDropDownHeight = 320;

        /// <summary>Gets or sets where the items show: in the panel, or behind a box or a button.</summary>
        public GalleryDisplayMode DisplayMode
        {
            get => _mode;
            set => Set(ref _mode, value, DisplayModePropertyName);
        }

        /// <summary>Gets or sets how wide an item is in the panel; NaN for its own width.</summary>
        public double ItemWidth
        {
            get => _itemWidth;
            set => Set(ref _itemWidth, value, ItemWidthPropertyName);
        }

        /// <summary>Gets or sets how high an item is in the panel; NaN for its own height.</summary>
        public double ItemHeight
        {
            get => _itemHeight;
            set => Set(ref _itemHeight, value, ItemHeightPropertyName);
        }

        /// <summary>Gets or sets how many rows of items the panel shows, the others behind the arrow.</summary>
        public int RowsInWindowMode
        {
            get => _rows;
            set => Set(ref _rows, value, "RowsInWindowMode");
        }
    }
}
