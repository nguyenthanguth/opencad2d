using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Runtime;
using Forms = System.Windows.Forms;

namespace OpenCAD2D.Windows
{
    /// <summary>A press of the mouse on a pane or a tray item.</summary>
    public sealed class StatusBarMouseDownEventArgs : EventArgs
    {
        internal StatusBarMouseDownEventArgs(Forms.MouseButtons button, bool doubleClick, int x, int y)
        {
            Button = button;
            DoubleClick = doubleClick;
            X = x;
            Y = y;
        }

        /// <summary>Gets the button.</summary>
        public Forms.MouseButtons Button { get; }

        /// <summary>Gets whether it is the second press of a double click.</summary>
        public bool DoubleClick { get; }

        /// <summary>Gets where it was, from the left of the status bar.</summary>
        public int X { get; }

        /// <summary>Gets where it was, from the top of the status bar.</summary>
        public int Y { get; }
    }

    /// <summary>Told of a press on a pane or a tray item.</summary>
    /// <param name="sender">The pane or the tray item.</param>
    /// <param name="e">The press.</param>
    public delegate void StatusBarMouseDownEventHandler(object sender, StatusBarMouseDownEventArgs e);

    /// <summary>A pane or a tray item of the status bar.</summary>
    public class StatusBarItem : DisposableWrapper
    {
        private readonly EventList _deleted = new EventList();
        private readonly EventList _mouseDown = new EventList();
        private Icon _icon;
        private bool _enabled = true;
        private bool _visible = true;
        private string _toolTip = string.Empty;

        /// <summary>Makes an item that is on no bar yet.</summary>
        protected StatusBarItem() { }

        /// <summary>Raised once the item is taken off the status bar, or disposed of while it is on it.</summary>
        public event EventHandler Deleted
        {
            add => _deleted.Add(value);
            remove => _deleted.Remove(value);
        }

        /// <summary>Raised as the mouse is pressed on the item.</summary>
        public event StatusBarMouseDownEventHandler MouseDown
        {
            add
            {
                _mouseDown.Add(value);
                Changed();
            }
            remove
            {
                _mouseDown.Remove(value);
                Changed();
            }
        }

        /// <summary>Gets or sets whether the item takes a press: true. One that does not is drawn dim.</summary>
        public bool Enabled
        {
            get => _enabled;
            set => Set(ref _enabled, value);
        }

        /// <summary>Gets or sets whether the item is shown: true.</summary>
        public bool Visible
        {
            get => _visible;
            set => Set(ref _visible, value);
        }

        /// <summary>Gets or sets the picture, drawn 16 pixels across.</summary>
        public Icon Icon
        {
            get => _icon;
            set => Set(ref _icon, value);
        }

        /// <summary>Gets or sets the words shown while the mouse is over the item.</summary>
        public string ToolTipText
        {
            get => _toolTip;
            set => Set(ref _toolTip, value ?? string.Empty);
        }

        // The assembly that made the item, which takes it off the bar as it ends.
        internal Assembly Tool { get; set; }

        internal bool OnBar { get; set; }

        /// <summary>Gives the screen point of a point of the status bar, as <c>MouseDown</c> gives them.</summary>
        /// <param name="p">The point.</param>
        /// <returns>The screen point.</returns>
        public Point PointToScreen(Point p)
        {
            (int x, int y) = Origin();
            return new Point(p.X + x, p.Y + y);
        }

        /// <summary>Gives the point of the status bar of a screen point.</summary>
        /// <param name="p">The screen point.</param>
        /// <returns>The point.</returns>
        public Point PointToClient(Point p)
        {
            (int x, int y) = Origin();
            return new Point(p.X - x, p.Y - y);
        }

        // What asks the window is done on the drawing's thread: a command on a thread of its own, which the window's waits
        // for, would otherwise wait for the window for ever.
        internal static T OnWindow<T>(Func<T> work)
        {
            CadCodeRun run = CadCodeRun.Current;
            return run == null ? work() : run.OnOwner(work);
        }

        private static (int X, int Y) Origin() => OnWindow(() => CadCodeHost.StatusOrigin?.Invoke() ?? default);

        internal void Set<T>(ref T field, T value)
        {
            if (!EqualityComparer<T>.Default.Equals(field, value))
            {
                field = value;
                Changed();
            }
        }

        internal void Changed()
        {
            if (OnBar)
            {
                CadCodeHost.StatusChanged?.Invoke();
            }
        }

        internal void TakenOff()
        {
            OnBar = false;
            _deleted.Invoke(h => ((EventHandler)h)(this, EventArgs.Empty));
        }

        internal virtual CadStatusItem Shown() =>
            new CadStatusItem
            {
                ToolTip = _toolTip,
                Icon = ToolMenus.Png(_icon),
                IsEnabled = _enabled,
                Source = this,
                Pressed = _mouseDown.IsEmpty
                    ? null
                    : (button, twice, x, y) =>
                    {
                        var args = new StatusBarMouseDownEventArgs(
                            button == 0 ? Forms.MouseButtons.Left
                                : button == 1 ? Forms.MouseButtons.Right
                                : Forms.MouseButtons.Middle,
                            twice,
                            x,
                            y
                        );
                        _mouseDown.Invoke(h => ((StatusBarMouseDownEventHandler)h)(this, args));
                    },
            };

        /// <summary>Takes the item off the bar.</summary>
        /// <param name="A_0">True when <see cref="DisposableWrapper.Dispose()"/> was called.</param>
        protected override void Dispose(bool A_0)
        {
            if (A_0)
            {
                ToolStatus.Bar.Drop(this);
            }

            base.Dispose(A_0);
        }
    }

    /// <summary>
    /// A pane of the status bar: <c>var pane = new Pane { Text = "Grid A", ToolTipText = "The grid" };</c>
    /// <c>Application.StatusBar.Panes.Add(pane);</c>.
    /// </summary>
    public sealed class Pane : StatusBarItem
    {
        private string _text = string.Empty;
        private int _minimum;
        private int _maximum;
        private PaneStyles _style = PaneStyles.Normal;

        /// <summary>Makes a pane.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public Pane() => Tool = Assembly.GetCallingAssembly();

        /// <summary>Gets or sets the words.</summary>
        public string Text
        {
            get => _text;
            set => Set(ref _text, value ?? string.Empty);
        }

        /// <summary>Gets or sets the least width in pixels; 0 for none.</summary>
        public int MinimumWidth
        {
            get => _minimum;
            set => Set(ref _minimum, Math.Max(0, value));
        }

        /// <summary>
        /// Gets or sets the greatest width in pixels, past which the words are cut short and end in dots; with 0 the window
        /// stops the pane at 300.
        /// </summary>
        public int MaximumWidth
        {
            get => _maximum;
            set => Set(ref _maximum, Math.Max(0, value));
        }

        /// <summary>
        /// Gets or sets how the pane is drawn: <see cref="PaneStyles.NoBorders"/> with no border,
        /// <see cref="PaneStyles.PopOut"/> pressed in. The other flags draw as <see cref="PaneStyles.Normal"/> does.
        /// </summary>
        public PaneStyles Style
        {
            get => _style;
            set => Set(ref _style, value);
        }

        internal override CadStatusItem Shown()
        {
            CadStatusItem shown = base.Shown();
            shown.Text = _text;
            shown.MinimumWidth = _minimum;
            shown.MaximumWidth = _maximum;
            shown.HasBorder = (_style & PaneStyles.NoBorders) == 0;
            shown.IsPoppedOut = (_style & PaneStyles.PopOut) != 0;
            return shown;
        }
    }

    /// <summary>A picture at the right of the status bar, which can show a bubble above it.</summary>
    public sealed class TrayItem : StatusBarItem
    {
        /// <summary>Makes a tray item.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public TrayItem() => Tool = Assembly.GetCallingAssembly();

        /// <summary>
        /// Shows a bubble above the item, which goes after ten seconds, or as it is closed. Where it cannot be shown (the
        /// item is on no bar, or there is no window) <c>Closed</c> is raised at once with
        /// <see cref="TrayItemBubbleWindowCloseReason.FailedToCreate"/>.
        /// </summary>
        /// <param name="bubble">The bubble.</param>
        /// <exception cref="ArgumentNullException">Thrown when the bubble is null.</exception>
        public void ShowBubbleWindow(TrayItemBubbleWindow bubble)
        {
            if (bubble == null)
            {
                throw new ArgumentNullException(nameof(bubble));
            }

            bool shown =
                OnBar && Visible && OnWindow(() => CadCodeHost.ShowBubble?.Invoke(bubble.Shown(this)) ?? false);

            if (!shown)
            {
                bubble.Closes(TrayItemBubbleWindowCloseReason.FailedToCreate);
            }
        }

        /// <summary>Closes the item's bubbles.</summary>
        public void CloseBubbleWindows() => CadCodeHost.CloseBubbles?.Invoke(this);

        internal override CadStatusItem Shown()
        {
            CadStatusItem shown = base.Shown();
            shown.IsTray = true;
            return shown;
        }
    }

    /// <summary>A bubble of words above a tray item.</summary>
    public sealed class TrayItemBubbleWindow : DisposableWrapper
    {
        private readonly EventList _closed = new EventList();

        /// <summary>Makes a bubble.</summary>
        public TrayItemBubbleWindow() { }

        /// <summary>Raised once the bubble has gone, with why.</summary>
        public event TrayItemBubbleWindowClosedEventHandler Closed
        {
            add => _closed.Add(value);
            remove => _closed.Remove(value);
        }

        /// <summary>Gets or sets the title.</summary>
        public string Title { get; set; } = string.Empty;

        /// <summary>Gets or sets the words.</summary>
        public string Text { get; set; } = string.Empty;

        /// <summary>Gets or sets the words under the link.</summary>
        public string Text2 { get; set; } = string.Empty;

        /// <summary>Gets or sets the words of the link.</summary>
        public string HyperText { get; set; } = string.Empty;

        /// <summary>Gets or sets where the link goes: a web page is opened in the browser as the user clicks it.</summary>
        public string HyperLink { get; set; } = string.Empty;

        /// <summary>Gets or sets the sign beside the title.</summary>
        public IconType IconType { get; set; }

        internal CadStatusBubble Shown(object source) =>
            new CadStatusBubble
            {
                Title = Title ?? string.Empty,
                Text = Text ?? string.Empty,
                Text2 = Text2 ?? string.Empty,
                HyperText = HyperText ?? string.Empty,
                HyperLink = HyperLink ?? string.Empty,
                IconType = (int)IconType,
                Source = source,
                Closed = reason => Closes((TrayItemBubbleWindowCloseReason)reason),
            };

        internal void Closes(TrayItemBubbleWindowCloseReason reason)
        {
            var args = new TrayItemBubbleWindowClosedEventArgs(reason);
            _closed.Invoke(h => ((TrayItemBubbleWindowClosedEventHandler)h)(this, args));
        }
    }

    /// <summary>Why a bubble went.</summary>
    public sealed class TrayItemBubbleWindowClosedEventArgs : EventArgs
    {
        internal TrayItemBubbleWindowClosedEventArgs(TrayItemBubbleWindowCloseReason reason) => CloseReason = reason;

        /// <summary>Gets why.</summary>
        public TrayItemBubbleWindowCloseReason CloseReason { get; }
    }

    /// <summary>Told that a bubble has gone.</summary>
    /// <param name="sender">The bubble.</param>
    /// <param name="e">Why.</param>
    public delegate void TrayItemBubbleWindowClosedEventHandler(object sender, TrayItemBubbleWindowClosedEventArgs e);

    // The panes or the tray items of the bar, in the order they stand in.
    internal sealed class StatusItems<T> : IEnumerable
        where T : StatusBarItem
    {
        internal List<T> All { get; } = new List<T>();

        // A thread of a tool may change the bar while the window reads it: the list is changed and copied under its lock,
        // and nothing of a tool's or of the window's is called under it.
        internal List<T> Copy()
        {
            lock (All)
            {
                return All.ToList();
            }
        }

        internal void Insert(int index, T item)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            if (item.IsDisposed)
            {
                throw new ObjectDisposedException(item.GetType().Name);
            }

            lock (All)
            {
                // An item stands on the bar once.
                if (All.Contains(item))
                {
                    return;
                }

                All.Insert(index, item);
                item.OnBar = true;
            }

            item.Changed();
        }

        internal void RemoveAt(int index)
        {
            T item;

            lock (All)
            {
                item = All[index];
                All.RemoveAt(index);
            }

            item.TakenOff();
            CadCodeHost.StatusChanged?.Invoke();
        }

        internal void Remove(T item)
        {
            int at = All.IndexOf(item);

            if (at >= 0)
            {
                RemoveAt(at);
            }
        }

        internal void Clear()
        {
            while (All.Count > 0)
            {
                RemoveAt(All.Count - 1);
            }
        }

        internal void Replace(int index, T item)
        {
            if (All[index] != item)
            {
                RemoveAt(index);
                Insert(index, item);
            }
        }

        public IEnumerator GetEnumerator() => Copy().GetEnumerator();
    }

    /// <summary>The panes of the status bar, in their order, left to right.</summary>
    public sealed class PaneCollection : IList
    {
        private readonly StatusItems<Pane> _items;

        internal PaneCollection(StatusItems<Pane> items) => _items = items;

        /// <summary>Gets how many there are.</summary>
        public int Count => _items.All.Count;

        /// <summary>Gets false: panes can be added.</summary>
        public bool IsFixedSize => false;

        /// <summary>Gets false: panes can be changed.</summary>
        public bool IsReadOnly => false;

        /// <summary>Gets or sets a pane by its place.</summary>
        /// <param name="index">The place, from 0.</param>
        public Pane this[int index]
        {
            get => _items.All[index];
            set => _items.Replace(index, value);
        }

        /// <summary>Puts a pane at the end of the tools' panes; one that is there stays where it is.</summary>
        /// <param name="value">The pane.</param>
        /// <returns>Its place.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the pane is null.</exception>
        public int Add(Pane value)
        {
            _items.Insert(Count, value);
            return IndexOf(value);
        }

        /// <summary>Puts a pane at a place.</summary>
        /// <param name="index">The place.</param>
        /// <param name="value">The pane.</param>
        public void Insert(int index, Pane value) => _items.Insert(index, value);

        /// <summary>Takes a pane off the bar; one that is not on it changes nothing.</summary>
        /// <param name="value">The pane.</param>
        public void Remove(Pane value) => _items.Remove(value);

        /// <summary>Takes off the pane at a place.</summary>
        /// <param name="index">The place.</param>
        public void RemoveAt(int index) => _items.RemoveAt(index);

        /// <summary>Takes every pane of the tools off the bar.</summary>
        public void Clear() => _items.Clear();

        /// <summary>Gets whether a pane is on the bar.</summary>
        /// <param name="value">The pane.</param>
        /// <returns>True where it is.</returns>
        public bool Contains(Pane value) => _items.All.Contains(value);

        /// <summary>Gets the place of a pane, -1 where it is not there.</summary>
        /// <param name="value">The pane.</param>
        /// <returns>The place.</returns>
        public int IndexOf(Pane value) => _items.All.IndexOf(value);

        /// <summary>Copies the panes into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">Where in it they start.</param>
        public void CopyTo(Pane[] array, int index) => _items.Copy().CopyTo(array, index);

        /// <summary>Gives the panes in order.</summary>
        /// <returns>The panes.</returns>
        public IEnumerator GetEnumerator() => _items.GetEnumerator();

        object IList.this[int index]
        {
            get => this[index];
            set => this[index] = (Pane)value;
        }

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => _items;

        int IList.Add(object value) => Add((Pane)value);

        bool IList.Contains(object value) => value is Pane item && Contains(item);

        int IList.IndexOf(object value) => value is Pane item ? IndexOf(item) : -1;

        void IList.Insert(int index, object value) => Insert(index, (Pane)value);

        void IList.Remove(object value) => Remove(value as Pane);

        void ICollection.CopyTo(Array array, int index) => ((ICollection)_items.All).CopyTo(array, index);
    }

    /// <summary>The tray items of the status bar, in their order, left to right.</summary>
    public sealed class TrayItemCollection : IList
    {
        private readonly StatusItems<TrayItem> _items;

        internal TrayItemCollection(StatusItems<TrayItem> items) => _items = items;

        /// <summary>Gets how many there are.</summary>
        public int Count => _items.All.Count;

        /// <summary>Gets false: items can be added.</summary>
        public bool IsFixedSize => false;

        /// <summary>Gets false: items can be changed.</summary>
        public bool IsReadOnly => false;

        /// <summary>Gets or sets a tray item by its place.</summary>
        /// <param name="index">The place, from 0.</param>
        public TrayItem this[int index]
        {
            get => _items.All[index];
            set => _items.Replace(index, value);
        }

        /// <summary>Puts a tray item at the end; one that is there stays where it is.</summary>
        /// <param name="value">The item.</param>
        /// <returns>Its place.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the item is null.</exception>
        public int Add(TrayItem value)
        {
            _items.Insert(Count, value);
            return IndexOf(value);
        }

        /// <summary>Puts a tray item at a place.</summary>
        /// <param name="index">The place.</param>
        /// <param name="value">The item.</param>
        public void Insert(int index, TrayItem value) => _items.Insert(index, value);

        /// <summary>Takes a tray item off the bar; one that is not on it changes nothing.</summary>
        /// <param name="value">The item.</param>
        public void Remove(TrayItem value) => _items.Remove(value);

        /// <summary>Takes off the item at a place.</summary>
        /// <param name="index">The place.</param>
        public void RemoveAt(int index) => _items.RemoveAt(index);

        /// <summary>Takes every tray item of the tools off the bar.</summary>
        public void Clear() => _items.Clear();

        /// <summary>Gets whether an item is on the bar.</summary>
        /// <param name="value">The item.</param>
        /// <returns>True where it is.</returns>
        public bool Contains(TrayItem value) => _items.All.Contains(value);

        /// <summary>Gets the place of an item, -1 where it is not there.</summary>
        /// <param name="value">The item.</param>
        /// <returns>The place.</returns>
        public int IndexOf(TrayItem value) => _items.All.IndexOf(value);

        /// <summary>Copies the items into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">Where in it they start.</param>
        public void CopyTo(TrayItem[] array, int index) => _items.Copy().CopyTo(array, index);

        /// <summary>Gives the items in order.</summary>
        /// <returns>The items.</returns>
        public IEnumerator GetEnumerator() => _items.GetEnumerator();

        object IList.this[int index]
        {
            get => this[index];
            set => this[index] = (TrayItem)value;
        }

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => _items;

        int IList.Add(object value) => Add((TrayItem)value);

        bool IList.Contains(object value) => value is TrayItem item && Contains(item);

        int IList.IndexOf(object value) => value is TrayItem item ? IndexOf(item) : -1;

        void IList.Insert(int index, object value) => Insert(index, (TrayItem)value);

        void IList.Remove(object value) => Remove(value as TrayItem);

        void ICollection.CopyTo(Array array, int index) => ((ICollection)_items.All).CopyTo(array, index);
    }

    /// <summary>
    /// The status bar of the app's window, <c>Application.StatusBar</c>: the panes and tray items of the tools stand in it
    /// beside the app's own. Where there is no window they are kept and not shown.
    /// </summary>
    public sealed class StatusBar
    {
        private readonly StatusItems<Pane> _panes = new StatusItems<Pane>();
        private readonly StatusItems<TrayItem> _tray = new StatusItems<TrayItem>();

        internal StatusBar()
        {
            Panes = new PaneCollection(_panes);
            TrayItems = new TrayItemCollection(_tray);
        }

        /// <summary>Gets the panes of the tools.</summary>
        public PaneCollection Panes { get; }

        /// <summary>Gets the tray items of the tools.</summary>
        public TrayItemCollection TrayItems { get; }

        /// <summary>Draws the bar again.</summary>
        public void Update() => CadCodeHost.StatusChanged?.Invoke();

        /// <summary>Closes every bubble.</summary>
        public void CloseBubbleWindows() => CadCodeHost.CloseBubbles?.Invoke(null);

        internal IReadOnlyList<CadStatusItem> Shown() =>
            _panes
                .Copy()
                .Cast<StatusBarItem>()
                .Concat(_tray.Copy())
                .Where(item => item.Visible)
                .Select(item => item.Shown())
                .ToList();

        internal void Drop(StatusBarItem item)
        {
            if (item is Pane pane)
            {
                _panes.Remove(pane);
            }
            else if (item is TrayItem tray)
            {
                _tray.Remove(tray);
            }
        }

        // A plugin that ends takes its panes and tray items with it.
        internal void Forget(IReadOnlyList<Assembly> assemblies)
        {
            foreach (StatusBarItem item in _panes.Copy().Cast<StatusBarItem>().Concat(_tray.Copy()))
            {
                if (assemblies.Contains(item.Tool))
                {
                    Drop(item);
                }
            }
        }
    }

    internal static class ToolStatus
    {
        internal static StatusBar Bar { get; } = new StatusBar();
    }
}
