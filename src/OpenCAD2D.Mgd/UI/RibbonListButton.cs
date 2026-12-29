using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Hosting;

namespace OpenCAD2D.UI
{
    /// <summary>
    /// A button with a list under it, AutoCAD's <c>RibbonListButton</c>: the base of the split button, the menu button and
    /// the radio group. A click on an item of the list makes it current where <see cref="IsSynchronizedWithCurrentItem"/>
    /// and runs its command, or the button's where it has none, with the item as the parameter.
    /// <see cref="Current"/> is null until the window draws the button; <see cref="CurrentChanged"/> is raised from then on.
    /// </summary>
    public abstract partial class RibbonListButton : RibbonButton
    {
        /// <summary>The name of <see cref="Current"/>.</summary>
        public static readonly string CurrentPropertyName = "Current";

        /// <summary>The name of <see cref="IsSplit"/>.</summary>
        public static readonly string IsSplitPropertyName = "IsSplit";

        /// <summary>The name of <see cref="IsSynchronizedWithCurrentItem"/>.</summary>
        public static readonly string IsSynchronizedWithCurrentItemPropertyName = "IsSynchronizedWithCurrentItem";

        /// <summary>The name of <see cref="SynchronizeOption"/>.</summary>
        public static readonly string SynchronizeOptionPropertyName = "SynchronizeOption";

        private EventList _currentChanged;
        private EventList _opened;
        private EventList _closed;
        private RibbonItem _current;
        private bool _isSplit;
        private bool _synchronized;
        private RibbonListButtonSynchronizeOption _option = RibbonListButtonSynchronizeOption.All;

        /// <summary>Makes a button with no item.</summary>
        protected RibbonListButton()
        {
            Items.Holder = this;
        }

        /// <summary>Raised after <see cref="Current"/> changed, by the user or by code, once the button is drawn.</summary>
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

        /// <summary>Gets the items of the list, top to bottom; each kind of button takes its own kinds of item.</summary>
        public RibbonItemCollection Items { get; } = new RibbonItemCollection();

        /// <summary>
        /// Gets or sets the item the button shows and runs. It is null where the button is not synchronized with it, or for
        /// an item that is not in <see cref="Items"/>; an item taken out stays current, as in AutoCAD 2021.
        /// </summary>
        public RibbonItem Current
        {
            get => _current;
            set => SetCurrent(value);
        }

        /// <summary>
        /// Gets or sets whether the button is two: the upper part runs the current item and the arrow drops the list. Where
        /// it is one, a click drops the list.
        /// </summary>
        public bool IsSplit
        {
            get => _isSplit;
            set => Set(ref _isSplit, value, IsSplitPropertyName);
        }

        /// <summary>Gets or sets whether the button shows the item picked last and runs it.</summary>
        public bool IsSynchronizedWithCurrentItem
        {
            get => _synchronized;
            set => Set(ref _synchronized, value, IsSynchronizedWithCurrentItemPropertyName);
        }

        /// <summary>Gets or sets what of the current item the button shows: its picture, its words or both.</summary>
        public RibbonListButtonSynchronizeOption SynchronizeOption
        {
            get => _option;
            set => Set(ref _option, value, SynchronizeOptionPropertyName);
        }

        /// <summary>Raised before <see cref="Current"/> changes, once the button is drawn.</summary>
        /// <param name="args">What is about to be taken.</param>
        protected virtual void OnCurrentChanging(RibbonPropertyChangingEventArgs args) { }

        /// <summary>Raises <see cref="CurrentChanged"/>.</summary>
        /// <param name="args">What there was and what there is.</param>
        protected virtual void OnCurrentChanged(RibbonPropertyChangedEventArgs args) =>
            _currentChanged?.Invoke(h => ((EventHandler<RibbonPropertyChangedEventArgs>)h)(this, args));

        // Whether this kind of button takes an item in its list.
        internal abstract bool Takes(RibbonItem item);

        internal abstract string Refusal { get; }

        // The first of the list that can be current.
        internal virtual RibbonItem First()
        {
            foreach (RibbonItem item in Items)
            {
                if (item is RibbonCommandItem)
                {
                    return item;
                }
            }

            return null;
        }

        // The window drew the button: the first item is current, with no event.
        internal override void Initialize()
        {
            if (IsInitialized)
            {
                return;
            }

            base.Initialize();

            if (IsSynchronizedWithCurrentItem && _current == null)
            {
                _current = First();
            }
        }

        internal virtual void ListChanged(NotifyCollectionChangedEventArgs e) { }

        internal void Dropped(bool open) =>
            (open ? _opened : _closed)?.Invoke(h => ((EventHandler<EventArgs>)h)(this, EventArgs.Empty));

        // The upper part of a split button: the current item's command, or the button's where it has none.
        internal void ClickTop()
        {
            if (IsSynchronizedWithCurrentItem && Current is RibbonCommandItem current)
            {
                if (current.IsEnabled)
                {
                    current.Check();
                    Run(current.CommandHandler ?? CommandHandler, current);
                }
            }
            else
            {
                Click();
            }
        }

        // An item of the list clicked. One the tool took out while the menu was down runs, and leaves the current one.
        internal void Pick(RibbonCommandItem item)
        {
            if (IsSynchronizedWithCurrentItem && Items.Contains(item))
            {
                Current = item;
            }

            item.Check();
            Run(item.CommandHandler ?? CommandHandler, item);
        }

        // What a tool that is unloaded made is no longer shown.
        internal void ForgetCurrent(Func<RibbonItem, bool> gone)
        {
            if (_current != null && gone(_current))
            {
                _current = null;
            }
        }

        private void SetCurrent(RibbonItem value)
        {
            if (!IsSynchronizedWithCurrentItem || !Items.Contains(value))
            {
                value = null;
            }

            if (_current == value)
            {
                return;
            }

            if (IsInitialized)
            {
                OnCurrentChanging(new RibbonPropertyChangingEventArgs(value));
            }

            RibbonItem old = _current;
            _current = value;
            NotifyPropertyChanged(string.Empty);
            NotifyPropertyChanged(CurrentPropertyName);

            if (IsInitialized)
            {
                Followed();
                OnCurrentChanged(new RibbonPropertyChangedEventArgs(old, value));
            }
        }

        // What the items do when another is current.
        internal virtual void Followed() { }
    }

    /// <summary>
    /// A button that runs the item picked last and, by its arrow, drops the others, AutoCAD's <c>RibbonSplitButton</c>. It
    /// takes buttons, menu items and separators.
    /// </summary>
    public class RibbonSplitButton : RibbonListButton
    {
        /// <summary>The name of <see cref="ListImageSize"/>.</summary>
        public static readonly string ListImageSizePropertyName = "ListImageSize";

        /// <summary>The name of <see cref="ListStyle"/>.</summary>
        public static readonly string ListStylePropertyName = "ListStyle";

        private RibbonImageSize _imageSize = RibbonImageSize.Large;
        private RibbonSplitButtonListStyle _listStyle = RibbonSplitButtonListStyle.List;

        /// <summary>Makes a split button with no item.</summary>
        public RibbonSplitButton()
        {
            IsSplit = true;
            IsSynchronizedWithCurrentItem = true;
        }

        /// <summary>Gets or sets the size of the pictures in the list: 32 wide, or 16.</summary>
        public RibbonImageSize ListImageSize
        {
            get => _imageSize;
            set => Set(ref _imageSize, value, ListImageSizePropertyName);
        }

        /// <summary>Gets or sets how the list shows an item: its picture and words, the picture alone, or with its description.</summary>
        public RibbonSplitButtonListStyle ListStyle
        {
            get => _listStyle;
            set => Set(ref _listStyle, value, ListStylePropertyName);
        }

        internal override bool Takes(RibbonItem item) => item is RibbonCommandItem || item is RibbonSeparator;

        internal override string Refusal =>
            "Attempting to add invalid object in RibbonSplitButton.Items collection. Valid objects are RibbonCommandItem and RibbonSeparator.";
    }

    /// <summary>A button that drops a menu, AutoCAD's <c>RibbonMenuButton</c>. It takes menu items and separators.</summary>
    public class RibbonMenuButton : RibbonListButton
    {
        /// <summary>Makes a menu button with no item.</summary>
        public RibbonMenuButton() { }

        internal override bool Takes(RibbonItem item) => item is RibbonMenuItem || item is RibbonSeparator;

        internal override string Refusal =>
            "Attempting to add invalid object in RibbonMenuButton.Items collection. Valid objects are RibbonMenuItem and RibbonSeparator.";
    }

    /// <summary>An item of a menu, AutoCAD's <c>RibbonMenuItem</c>, which may have a menu of its own.</summary>
    public class RibbonMenuItem : RibbonCommandItem
    {
        /// <summary>Makes a menu item with no menu of its own.</summary>
        public RibbonMenuItem()
        {
            Items.Holder = this;
            Width = 200;
            MinWidth = 100;
        }

        /// <summary>Gets the items of the menu under this one; menu items and separators.</summary>
        public RibbonItemCollection Items { get; } = new RibbonItemCollection();

        /// <summary>Gets whether there is a menu under this one.</summary>
        public bool HasItems => Items.Count > 0;

        internal static bool Takes(RibbonItem item) => item is RibbonMenuItem || item is RibbonSeparator;

        internal void ListChanged() => NotifyPropertyChanged("HasItems");
    }

    /// <summary>
    /// Buttons of which one is on, AutoCAD's <c>RibbonRadioButtonGroup</c>. It takes toggle buttons and separators; the
    /// first is on once the group is drawn, and turning the one that is on off turns the first other on.
    /// </summary>
    public class RibbonRadioButtonGroup : RibbonListButton
    {
        /// <summary>Makes a group with no button.</summary>
        public RibbonRadioButtonGroup() => IsSynchronizedWithCurrentItem = true;

        internal override bool Takes(RibbonItem item) => item is RibbonToggleButton || item is RibbonSeparator;

        internal override string Refusal =>
            "Attempting to add invalid object in RibbonRadioButtonGroup.Items collection. Valid objects are RibbonToggleButton and RibbonSeparator.";

        internal override RibbonItem First()
        {
            foreach (RibbonItem item in Items)
            {
                if (item is RibbonToggleButton)
                {
                    return item;
                }
            }

            return null;
        }

        internal override void Initialize()
        {
            if (IsInitialized)
            {
                return;
            }

            base.Initialize();

            foreach (RibbonItem item in Items)
            {
                if (item is RibbonToggleButton toggle)
                {
                    toggle.Settle(toggle == Current);
                }
            }
        }

        // The one that is current is on, the others off. No current one leaves them as they are, as AutoCAD 2021 does.
        internal override void Followed()
        {
            if (Current == null)
            {
                return;
            }

            foreach (RibbonItem item in Items)
            {
                if (item is RibbonToggleButton toggle)
                {
                    toggle.IsChecked = toggle == Current;
                }
            }
        }

        // How deep the buttons turn one another: a tool that turns each off again as it is turned on ends here, not in a
        // stack overflow.
        private int _turning;

        // A button of the group was turned on or off.
        internal void Turned(RibbonToggleButton toggle)
        {
            if (_turning > 8)
            {
                return;
            }

            _turning++;

            try
            {
                Follow(toggle);
            }
            finally
            {
                _turning--;
            }
        }

        private void Follow(RibbonToggleButton toggle)
        {
            if (toggle.IsChecked)
            {
                Current = toggle;

                foreach (RibbonItem item in Items)
                {
                    if (item is RibbonToggleButton other && other != toggle)
                    {
                        other.IsChecked = false;
                    }
                }
            }
            else if (Current == toggle)
            {
                foreach (RibbonItem item in Items)
                {
                    if (item is RibbonToggleButton other && other != toggle)
                    {
                        other.IsChecked = true;
                        return;
                    }
                }
            }
        }

        // A click on a button of the group: it turns, and runs its command or the group's.
        internal void Press(RibbonToggleButton toggle)
        {
            toggle.Check();
            Run(toggle.CommandHandler ?? CommandHandler, toggle);
        }
    }
}
