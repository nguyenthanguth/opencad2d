using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows.Forms.Integration;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Hosting;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;
using Wpf = System.Windows;

namespace OpenCAD2D.Windows
{
    /// <summary>A palette of a <see cref="Windows.PaletteSet"/>: a tab with a control of the tool.</summary>
    public sealed class Palette
    {
        private readonly Forms.Control _control;
        private readonly Wpf.UIElement _visual;
        private readonly bool _resize;
        private WindowsFormsHost _host;
        private System.Windows.Controls.Border _holder;

        internal Palette(PaletteSet set, string name, Forms.Control control, Wpf.UIElement visual, bool resize)
        {
            PaletteSet = set;
            _control = control;
            _visual = visual;
            _resize = resize;
            Tab = new CadToolPaletteTab(name, View);
        }

        /// <summary>Gets or sets the words of its tab.</summary>
        public string Name
        {
            get => Tab.Name;
            set
            {
                Tab.Name = value ?? string.Empty;
                PaletteSet.Refresh();
            }
        }

        /// <summary>Gets the set it is a palette of.</summary>
        public PaletteSet PaletteSet { get; }

        internal CadToolPaletteTab Tab { get; }

        internal Forms.Control Control => _control;

        // On the window's thread: what hosts the control is made once.
        private object View()
        {
            if (_control != null)
            {
                return _host ??= Host(_control);
            }

            if (_holder == null)
            {
                if (!_visual.CheckAccess())
                {
                    throw new InvalidOperationException(
                        "A palette's visual has to be made on the thread of OpenCAD2D's window."
                    );
                }

                if (_resize && _visual is Wpf.FrameworkElement element)
                {
                    element.ClearValue(Wpf.FrameworkElement.WidthProperty);
                    element.ClearValue(Wpf.FrameworkElement.HeightProperty);
                }

                _holder = new System.Windows.Controls.Border { Child = _visual };
            }

            return _holder;
        }

        // The host would give the control the frame's dark colours and font: a tool's black words would not be read on
        // them. The control looks as the tool made it, as in AutoCAD.
        private static WindowsFormsHost Host(Forms.Control control)
        {
            var host = new WindowsFormsHost();

            foreach (
                string property in new[]
                {
                    "Background",
                    "Foreground",
                    "FontFamily",
                    "FontSize",
                    "FontStyle",
                    "FontWeight",
                }
            )
            {
                host.PropertyMap.Remove(property);
            }

            host.Child = control;
            return host;
        }

        // Lets go of what hosts the control; the control itself is disposed of where its set ends.
        internal void Release(bool dispose)
        {
            if (_host != null)
            {
                _host.Child = null;
                _host.Dispose();
                _host = null;
            }

            if (_holder != null)
            {
                _holder.Child = null;
                _holder = null;
            }

            if (dispose)
            {
                _control?.Dispose();
            }
        }
    }

    // The sets that have been shown, until they are disposed of or their tool is unloaded: a set stays on the screen when
    // its tool keeps no reference to it.
    internal static class PaletteSets
    {
        private static readonly List<PaletteSet> All = new List<PaletteSet>();

        internal static void Add(PaletteSet set)
        {
            lock (All)
            {
                if (!All.Contains(set))
                {
                    All.Add(set);
                }
            }
        }

        internal static void Remove(PaletteSet set)
        {
            lock (All)
            {
                All.Remove(set);
            }
        }

        private static List<PaletteSet> Now()
        {
            lock (All)
            {
                return All.ToList();
            }
        }

        internal static IReadOnlyList<CadToolPaletteSet> Models() => Now().Select(s => s.Model).ToList();

        // A second set of a Guid takes the place of the first, which a tool has let go of.
        internal static void Displace(PaletteSet set)
        {
            foreach (PaletteSet other in Now().Where(o => o != set && o.Model.Key == set.Model.Key))
            {
                other.Visible = false;
                Remove(other);
            }
        }

        internal static void Quitting(bool starts)
        {
            foreach (PaletteSet set in Now())
            {
                if (starts)
                {
                    set.SaveSettings();
                }
                else
                {
                    set.Unsaved();
                }
            }
        }

        // A plugin that ends takes its sets with it, and the controls in them.
        internal static void Forget(IReadOnlyList<Assembly> assemblies)
        {
            foreach (PaletteSet set in Now().Where(s => assemblies.Contains(s.Tool)))
            {
                try
                {
                    set.End(stays: true);
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    EventList.Report(exception, set.Tool);
                }
            }
        }
    }

    /// <summary>
    /// A set of palettes of a tool, as AutoCAD's: here one of the app's own palettes, which floats or docks left or right,
    /// its palettes the tabs along its edge from the second on. With a Guid it opens where it was left.
    /// </summary>
    public partial class PaletteSet : Window, ICollection
    {
        private const double DefaultWidth = 334;
        private const double DefaultHeight = 600;

        private readonly EventList _stateChanged = new EventList();
        private readonly EventList _activated = new EventList();
        private readonly EventList _sizeChanged = new EventList();
        private readonly EventList _moved = new EventList();
        private readonly EventList _hostMoved = new EventList();
        private readonly EventList _load = new EventList();
        private readonly EventList _save = new EventList();
        private readonly EventList _saving = new EventList();
        private readonly EventList _focused = new EventList();
        private readonly EventList _destroy = new EventList();
        private readonly EventList _help = new EventList();
        private readonly EventList _addContextMenu = new EventList();
        private readonly EventList _titleSide = new EventList();
        private readonly EventList _sizeMove = new EventList();
        private readonly List<Palette> _palettes = new List<Palette>();

        private bool _loaded;
        private bool _saved;
        private bool _toldShown;
        private bool _saidNoWindow;
        private int _calling;
        private (double Width, double Height)? _toldSize;
        private (double Left, double Top)? _toldPlace;
        private string _toldSide;

        /// <summary>Makes a set of palettes, whose place is not kept across runs.</summary>
        /// <param name="name">The words of its title.</param>
        public PaletteSet(string name)
            : this(name, string.Empty, Guid.Empty) { }

        /// <summary>Makes a set of palettes that opens where it was left.</summary>
        /// <param name="name">The words of its title.</param>
        /// <param name="toolID">What the set is known by from run to run.</param>
        public PaletteSet(string name, Guid toolID)
            : this(name, string.Empty, toolID) { }

        /// <summary>
        /// Makes a set of palettes that opens where it was left, shown again by its command at the start of the app where it
        /// was left open.
        /// </summary>
        /// <param name="name">The words of its title.</param>
        /// <param name="cmd">The command that shows it.</param>
        /// <param name="toolID">What the set is known by from run to run.</param>
        public PaletteSet(string name, string cmd, Guid toolID)
            : base(IntPtr.Zero)
        {
            Model = new CadToolPaletteSet(name, toolID, cmd) { Owner = new Told(this) };
            Tool = ToolOwner.Caller();
        }

        internal CadToolPaletteSet Model { get; }

        internal Assembly Tool { get; }

        /// <summary>Raised as the set is shown or hidden.</summary>
        public event PaletteSetStateEventHandler StateChanged
        {
            add => _stateChanged.Add(value);
            remove => _stateChanged.Remove(value);
        }

        /// <summary>Raised as another of its palettes is shown.</summary>
        public event PaletteActivatedEventHandler PaletteActivated
        {
            add => _activated.Add(value);
            remove => _activated.Remove(value);
        }

        /// <summary>Raised as it gets another size, and as it is first shown.</summary>
        public event PaletteSetSizeEventHandler SizeChanged
        {
            add => _sizeChanged.Add(value);
            remove => _sizeChanged.Remove(value);
        }

        /// <summary>Raised as it is moved while it floats.</summary>
        public event PaletteSetMoveEventHandler PaletteSetMoved
        {
            add => _moved.Add(value);
            remove => _moved.Remove(value);
        }

        /// <summary>Raised as the app's window is moved.</summary>
        public event PaletteSetMoveEventHandler PaletteSetHostMoved
        {
            add => _hostMoved.Add(value);
            remove => _hostMoved.Remove(value);
        }

        /// <summary>Raised as it is first shown, where settings were saved for its Guid.</summary>
        public event PalettePersistEventHandler Load
        {
            add => _load.Add(value);
            remove => _load.Remove(value);
        }

        /// <summary>Raised as the app ends and as the set ends, for the tool to write its settings.</summary>
        public event PalettePersistEventHandler Save
        {
            add => _save.Add(value);
            remove => _save.Remove(value);
        }

        /// <summary>Raised just before <see cref="Save"/>, over the same section.</summary>
        public event PalettePersistEventHandler Saving
        {
            add => _saving.Add(value);
            remove => _saving.Remove(value);
        }

        /// <summary>Raised as the keyboard comes into it.</summary>
        public event PaletteSetFocusedEventHandler Focused
        {
            add => _focused.Add(value);
            remove => _focused.Remove(value);
        }

        /// <summary>Raised as the set ends: it is disposed of or its tool unloaded.</summary>
        public event PaletteSetDestroyEventHandler PaletteSetDestroy
        {
            add => _destroy.Add(value);
            remove => _destroy.Remove(value);
        }

        /// <summary>Raised by F1 in it.</summary>
        public event PaletteSetHelpEventHandler Help
        {
            add => _help.Add(value);
            remove => _help.Remove(value);
        }

        /// <summary>Raised as its menu is about to open, for a tool to add items.</summary>
        public event PaletteAddContextMenuEventHandler PaletteAddContextMenu
        {
            add => _addContextMenu.Add(value);
            remove => _addContextMenu.Remove(value);
        }

        /// <summary>Raised as the title strip of the floating set changes side.</summary>
        public event PaletteSetTitleBarLocationChangeEventHandler PaletteSetTitleBarLocationChange
        {
            add => _titleSide.Add(value);
            remove => _titleSide.Remove(value);
        }

        /// <summary>Raised as a drag of its title begins and ends.</summary>
        public event PaletteEnterSizeMoveEventHandler PaletteSetEnterSizeMove
        {
            add => _sizeMove.Add(value);
            remove => _sizeMove.Remove(value);
        }

        /// <summary>Gets how many palettes it has.</summary>
        public virtual int Count => _palettes.Count;

        /// <summary>Gets a palette by its place.</summary>
        /// <param name="index">The place, from 0.</param>
        public Palette this[int index] => _palettes[index];

        /// <summary>Gets or sets the words of its title.</summary>
        public string Name
        {
            get => Model.Name;
            set
            {
                Model.Name = value ?? string.Empty;
                Refresh();
            }
        }

        /// <summary>Gets or sets the words of its title, as <see cref="Name"/>.</summary>
        public override string Text
        {
            get => Name;
            set => Name = value;
        }

        /// <summary>
        /// Gets or sets whether it is shown. CLEANSCREEN and HIDEPALETTES hide it, and it then reads false; setting true
        /// shows it again.
        /// </summary>
        /// <exception cref="ObjectDisposedException">Thrown where the set is disposed of.</exception>
        public override bool Visible
        {
            get => Model.Open && (Read()?.Shown ?? true);
            set => Show(value);
        }

        /// <summary>Gets or sets whether the keyboard stays in it after a button of it has drawn.</summary>
        public virtual bool KeepFocus
        {
            get => Model.KeepFocus;
            set => Model.KeepFocus = value;
        }

        /// <summary>Gets or sets the size of the floating set in pixels, its title with it.</summary>
        public Drawing.Size Size
        {
            get
            {
                Wpf.Size size = DeviceIndependentSize;
                return Pixels(size.Width, size.Height);
            }
            set => DeviceIndependentSize = new Wpf.Size(value.Width / Scale, value.Height / Scale);
        }

        /// <summary>Gets or sets the size in device-independent units.</summary>
        public override Wpf.Size DeviceIndependentSize
        {
            get
            {
                CadToolPalettePlace at = Read();
                return at != null
                    ? new Wpf.Size(at.Width, at.Height)
                    : new Wpf.Size(Model.Width ?? DefaultWidth, Model.Height ?? DefaultHeight);
            }
            set
            {
                Model.Width = Math.Max(1, value.Width);
                Model.Height = Math.Max(1, value.Height);
                Place(dock: false, move: false, size: true);
            }
        }

        /// <summary>Gets or sets the least size the floating set is sized to, in pixels.</summary>
        public Drawing.Size MinimumSize
        {
            get => Pixels(Model.MinWidth, Model.MinHeight);
            set
            {
                Model.MinWidth = value.Width / Scale;
                Model.MinHeight = value.Height / Scale;
                Refresh();
            }
        }

        /// <summary>Gets or sets the least size in device-independent units.</summary>
        public Drawing.Size DeviceIndependentMinimumSize
        {
            get => new Drawing.Size((int)Math.Round(Model.MinWidth), (int)Math.Round(Model.MinHeight));
            set
            {
                Model.MinWidth = value.Width;
                Model.MinHeight = value.Height;
                Refresh();
            }
        }

        /// <summary>Gets the size of what a palette shows in, without the title and the tabs.</summary>
        public Wpf.Size PaletteSize
        {
            get
            {
                CadToolPalettePlace at = Read();
                return at != null ? new Wpf.Size(at.ContentWidth, at.ContentHeight) : DeviceIndependentSize;
            }
        }

        /// <summary>Gets or sets where the floating set's top left corner is, in pixels.</summary>
        public Drawing.Point Location
        {
            get
            {
                Wpf.Point at = DeviceIndependentLocation;
                return new Drawing.Point((int)Math.Round(at.X * Scale), (int)Math.Round(at.Y * Scale));
            }
            set => DeviceIndependentLocation = new Wpf.Point(value.X / Scale, value.Y / Scale);
        }

        /// <summary>Gets or sets where it is in device-independent units.</summary>
        public override Wpf.Point DeviceIndependentLocation
        {
            get
            {
                CadToolPalettePlace at = Read();
                return at != null ? new Wpf.Point(at.Left, at.Top) : new Wpf.Point(Model.Left ?? 0, Model.Top ?? 0);
            }
            set
            {
                Model.Left = value.X;
                Model.Top = value.Y;
                Place(dock: false, move: true, size: false);
            }
        }

        /// <summary>
        /// Gets or sets the side it is docked at: Left, Right, or None while it floats. Top and Bottom leave it floating, as
        /// the app's palettes dock at the sides.
        /// </summary>
        public DockSides Dock
        {
            get
            {
                string where = Read()?.Where ?? Model.Dock;
                return where == CadPaletteState.Left ? DockSides.Left
                    : where == CadPaletteState.Right ? DockSides.Right
                    : DockSides.None;
            }
            set
            {
                Model.Dock =
                    value == DockSides.Left ? CadPaletteState.Left
                    : value == DockSides.Right ? CadPaletteState.Right
                    : CadPaletteState.Float;
                Place(dock: true, move: false, size: false);
            }
        }

        /// <summary>Gets or sets the sides the user may drag it to.</summary>
        public DockSides DockEnabled
        {
            get => _dockEnabled;
            set
            {
                _dockEnabled = value;
                Model.DocksLeft = (value & DockSides.Left) != 0;
                Model.DocksRight = (value & DockSides.Right) != 0;
                Refresh();
            }
        }

        private DockSides _dockEnabled = DockSides.Left | DockSides.Right | DockSides.Top | DockSides.Bottom;

        /// <summary>Gets or sets the flags of its look, which are kept; the app's frame looks as its own palettes.</summary>
        public PaletteSetStyles Style { get; set; } =
            PaletteSetStyles.ShowPropertiesMenu
            | PaletteSetStyles.ShowAutoHideButton
            | PaletteSetStyles.ShowCloseButton;

        /// <summary>Gets or sets the side of the floating title strip.</summary>
        public PaletteSetTitleBarLocation TitleBarLocation
        {
            get =>
                (Read()?.TitleSide ?? _titleBar) == CadPaletteState.Right
                    ? PaletteSetTitleBarLocation.Right
                    : PaletteSetTitleBarLocation.Left;
            set
            {
                _titleBar = value == PaletteSetTitleBarLocation.Right ? CadPaletteState.Right : CadPaletteState.Left;
                Model.TitleSide = _titleBar;
                Refresh();
            }
        }

        private string _titleBar = CadPaletteState.Left;

        /// <summary>Gets or sets an icon, which is kept and not drawn.</summary>
        public Drawing.Icon Icon { get; set; }

        /// <summary>Gets or sets the icon of the light theme, kept and not drawn.</summary>
        public Drawing.Icon LightThemedIcon { get; set; }

        /// <summary>Gets or sets the icon of the dark theme, kept and not drawn.</summary>
        public Drawing.Icon DarkThemedIcon { get; set; }

        /// <summary>Gets or sets the large icon of the light theme, kept and not drawn.</summary>
        public Drawing.Icon LargeLightThemedIcon { get; set; }

        /// <summary>Gets or sets the large icon of the dark theme, kept and not drawn.</summary>
        public Drawing.Icon LargeDarkThemedIcon { get; set; }

        /// <summary>Gets or sets how opaque it is, 0 to 100: kept, and the set is drawn opaque.</summary>
        public int Opacity { get; set; } = 100;

        /// <summary>Gets false: no palette is anchored.</summary>
        public bool Anchored => false;

        /// <summary>Gets or sets whether it rolls up by itself: kept, and it does not.</summary>
        public bool AutoRollUp { get; set; }

        /// <summary>Gets or sets whether it is rolled up: kept, and it is not.</summary>
        public bool RolledUp { get; set; }

        /// <summary>Gets the handle of the window it is shown in; 0 while it is not shown.</summary>
        public override IntPtr Handle => Read()?.Handle ?? IntPtr.Zero;

        /// <summary>Gets Normal: a palette is not minimised or maximised, and setting it changes nothing.</summary>
        public override State WindowState
        {
            get => State.Normal;
            set { }
        }

        /// <summary>Gives the icon of the dark theme, which the app has.</summary>
        /// <param name="bBigIcon">True for the large one.</param>
        /// <returns>The icon given, else <see cref="Icon"/>.</returns>
        public Drawing.Icon GetThemedIcon(bool bBigIcon) => (bBigIcon ? LargeDarkThemedIcon : DarkThemedIcon) ?? Icon;

        /// <summary>Asks for transparency, which the app's palettes have not.</summary>
        /// <param name="value">Whether it is asked for.</param>
        /// <returns>False: it is not made transparent.</returns>
        public bool EnableTransparency(bool value) => false;

        /// <summary>Adds a palette with a Windows Forms control.</summary>
        /// <param name="name">The words of its tab.</param>
        /// <param name="control">The control.</param>
        /// <returns>The palette.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the control is null.</exception>
        /// <exception cref="ArgumentException">Thrown for a form that is a window of its own.</exception>
        public Palette Add(string name, Forms.Control control)
        {
            if (control == null)
            {
                throw new ArgumentNullException(nameof(control));
            }

            if (control is Forms.Form form && form.TopLevel)
            {
                throw new ArgumentException("A form that is a window of its own is no palette.", nameof(control));
            }

            // A handler of the control that throws is written on the command line.
            Dialogs.Guard();
            // WPF is told of no focus in a window of its own inside the frame: the control says so.
            control.Enter += OnControlEntered;
            return Added(new Palette(this, name, control, null, false));
        }

        /// <summary>Adds a palette with a WPF element.</summary>
        /// <param name="name">The words of its tab.</param>
        /// <param name="control">The element, a UIElement.</param>
        /// <returns>The palette.</returns>
        public Palette AddVisual(string name, System.Windows.Media.Visual control) => AddVisual(name, control, false);

        /// <summary>Adds a palette with a WPF element.</summary>
        /// <param name="name">The words of its tab.</param>
        /// <param name="control">The element, a UIElement.</param>
        /// <param name="bResizeContentToPaletteSize">True takes the element's own width and height off, so that it fills.</param>
        /// <returns>The palette.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the element is null.</exception>
        /// <exception cref="ArgumentException">Thrown for a window, or a visual that is no element.</exception>
        public Palette AddVisual(string name, System.Windows.Media.Visual control, bool bResizeContentToPaletteSize)
        {
            if (control == null)
            {
                throw new ArgumentNullException(nameof(control));
            }

            if (!(control is Wpf.UIElement element) || control is Wpf.Window)
            {
                throw new ArgumentException("A palette shows a UIElement that is no window.", nameof(control));
            }

            return Added(new Palette(this, name, null, element, bResizeContentToPaletteSize));
        }

        /// <summary>Takes a palette away; its control stays the tool's.</summary>
        /// <param name="index">The place, from 0.</param>
        public void Remove(int index)
        {
            Palette palette = _palettes[index];
            _palettes.RemoveAt(index);
            Model.Tabs.RemoveAt(index);

            if (index < Model.Active || Model.Active >= _palettes.Count)
            {
                Model.Active--;
            }

            if (palette.Control != null)
            {
                palette.Control.Enter -= OnControlEntered;
            }

            Refresh();
            Call(() => palette.Release(dispose: false));
        }

        /// <summary>Shows a palette of it.</summary>
        /// <param name="index">The place, from 0.</param>
        /// <exception cref="ArgumentOutOfRangeException">Thrown where there is no palette there.</exception>
        public void Activate(int index)
        {
            if (index < 0 || index >= _palettes.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            int was = Model.Active;

            if (was != index)
            {
                Model.Active = index;
                Refresh();
                RaiseActivated(was, index);
            }
        }

        /// <summary>Floats it with its top left corner at a point of the screen.</summary>
        /// <param name="pointOnScreen">The point, in device-independent units.</param>
        public void FloatControl(Wpf.Point pointOnScreen)
        {
            Model.Left = pointOnScreen.X;
            Model.Top = pointOnScreen.Y;
            Model.Dock = CadPaletteState.Float;
            Place(dock: true, move: true, size: false);
        }

        /// <summary>Floats it in a rectangle of the screen.</summary>
        /// <param name="value">The rectangle, in device-independent units.</param>
        public void FloatControl(Wpf.Rect value)
        {
            Model.Left = value.X;
            Model.Top = value.Y;
            Model.Width = Math.Max(1, value.Width);
            Model.Height = Math.Max(1, value.Height);
            Model.Dock = CadPaletteState.Float;
            Place(dock: true, move: true, size: true);
        }

        /// <summary>Sets where it floats, docked or not; a set shown where the user left it is not moved.</summary>
        /// <param name="value">The rectangle, in device-independent units.</param>
        public void InitializeFloatingPosition(Wpf.Rect value)
        {
            Model.Left = value.X;
            Model.Top = value.Y;
            Model.Width = Math.Max(1, value.Width);
            Model.Height = Math.Max(1, value.Height);
        }

        /// <summary>Lays the palettes of the window out again.</summary>
        public void RecalculateDockSiteLayout() => Call(() => CadCodeHost.Palettes?.Arrange());

        /// <summary>Copies the palettes into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">Where to begin in it.</param>
        public void CopyTo(Palette[] array, int index) => _palettes.CopyTo(array, index);

        /// <summary>Gives the palettes in order.</summary>
        /// <returns>The enumerator.</returns>
        public IEnumerator GetEnumerator() => _palettes.GetEnumerator();

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => this;

        void ICollection.CopyTo(Array array, int index) => ((ICollection)_palettes).CopyTo(array, index);

        /// <inheritdoc/>
        protected override void Dispose(bool A_0)
        {
            if (A_0)
            {
                End(stays: false);
            }

            base.Dispose(A_0);
        }

        private protected override void Shut() => Show(false);

        // ---- Within

        internal void Refresh()
        {
            if (Model.Open)
            {
                Call(() => CadCodeHost.Palettes?.Refresh(Model));
                Tell();
            }
        }

        // The settings of the set are written once for each end of the app.
        internal void SaveSettings()
        {
            if (_saved || !Model.IsKept || (_save.IsEmpty && _saving.IsEmpty))
            {
                return;
            }

            _saved = true;

            using (IConfigurationSection section = UserConfigurationManager.SectionAt(Settings))
            {
                var e = new PalettePersistEventArgs(section);
                _saving.Invoke(handler => ((PalettePersistEventHandler)handler)(this, e));
                _save.Invoke(handler => ((PalettePersistEventHandler)handler)(this, e));
            }
        }

        internal void Unsaved() => _saved = false;

        // Saved, taken off the window and destroyed. A set that stays is shown again by its command at the next start.
        internal void End(bool stays)
        {
            if (IsDisposed)
            {
                return;
            }

            IsDisposed = true;
            SaveSettings();
            bool open = Model.Open;
            Model.Open = false;
            PaletteSets.Remove(this);

            Call(() =>
            {
                if (open)
                {
                    CadCodeHost.Palettes?.Close(Model, stays);
                }

                foreach (Palette palette in _palettes)
                {
                    palette.Release(dispose: true);
                }
            });

            _destroy.Invoke(handler => ((PaletteSetDestroyEventHandler)handler)(this, EventArgs.Empty));
            _palettes.Clear();
            Model.Tabs.Clear();
        }

        private string[] Settings => new[] { "PaletteSets", Model.Id.ToString("D") };

        private static double Scale => GetDeviceIndependentScale(CadCodeHost.MainWindow).X;

        private static Drawing.Size Pixels(double width, double height) =>
            new Drawing.Size((int)Math.Round(width * Scale), (int)Math.Round(height * Scale));

        private void OnControlEntered(object sender, EventArgs e) => ((ICadToolPaletteOwner)Model.Owner).Focused();

        private Palette Added(Palette palette)
        {
            if (IsDisposed)
            {
                throw new ObjectDisposedException(nameof(PaletteSet));
            }

            _palettes.Add(palette);
            Model.Tabs.Add(palette.Tab);

            if (Model.Active < 0)
            {
                Model.Active = 0;
            }

            Refresh();
            return palette;
        }

        private void Show(bool value)
        {
            if (IsDisposed)
            {
                throw new ObjectDisposedException(nameof(PaletteSet));
            }

            if (!value)
            {
                if (Model.Open)
                {
                    Model.Open = false;
                    Call(() => CadCodeHost.Palettes?.Close(Model, stays: false));
                    Tell();
                }

                return;
            }

            if (!_loaded)
            {
                _loaded = true;

                if (Model.IsKept && !_load.IsEmpty && ToolSettings.Exists(Settings))
                {
                    using (IConfigurationSection section = UserConfigurationManager.SectionAt(Settings))
                    {
                        var e = new PalettePersistEventArgs(section);
                        _load.Invoke(handler => ((PalettePersistEventHandler)handler)(this, e));
                    }
                }
            }

            if (!Model.Open)
            {
                PaletteSets.Displace(this);
                Model.Open = true;
                PaletteSets.Add(this);
            }

            if (CadCodeHost.Palettes == null)
            {
                SayNoWindow();
            }
            else
            {
                Call(() => CadCodeHost.Palettes?.Open(Model));
            }

            Tell();
        }

        private void SayNoWindow()
        {
            if (!_saidNoWindow)
            {
                _saidNoWindow = true;
                HostApplicationServices
                    .Here()
                    ?.WriteCode("\n; A tool's palette needs the window of OpenCAD2D: it is not shown here.\n");
            }
        }

        private void Place(bool dock, bool move, bool size)
        {
            if (Model.Open)
            {
                Call(() => CadCodeHost.Palettes?.Place(Model, dock, move, size));
                Tell();
            }
        }

        private CadToolPalettePlace Read() =>
            Model.Open ? StatusBarItem.OnWindow(() => CadCodeHost.Palettes?.Read(Model)) : null;

        // What asks the window is done on the drawing's thread. What the window tells meanwhile is read once it is back, so
        // that the tool's handlers run on the tool's thread.
        private void Call(Action work)
        {
            _calling++;

            try
            {
                StatusBarItem.OnWindow(() =>
                {
                    work();
                    return true;
                });
            }
            finally
            {
                _calling--;
            }
        }

        // Raises what differs from what was told last.
        private void Tell()
        {
            CadToolPalettePlace at = Read();
            // Where no window has it yet, what the tool said holds.
            bool shown = Model.Open && (at?.Shown ?? true);

            if (shown != _toldShown)
            {
                _toldShown = shown;
                var state = new PaletteSetStateEventArgs(shown ? StateEventIndex.Show : StateEventIndex.Hide);
                _stateChanged.Invoke(handler => ((PaletteSetStateEventHandler)handler)(this, state));
            }

            if (at == null || !at.Shown)
            {
                return;
            }

            if (Differs(_toldSize, at.Width, at.Height))
            {
                _toldSize = (at.Width, at.Height);
                Drawing.Size pixels = Pixels(at.Width, at.Height);
                var size = new PaletteSetSizeEventArgs(pixels.Width, pixels.Height, at.Width, at.Height);
                _sizeChanged.Invoke(handler => ((PaletteSetSizeEventHandler)handler)(this, size));
            }

            if (at.Where != CadPaletteState.Float)
            {
                return;
            }

            bool moved = _toldPlace != null && Differs(_toldPlace, at.Left, at.Top);
            _toldPlace = (at.Left, at.Top);

            if (moved)
            {
                var place = Moved(at);
                _moved.Invoke(handler => ((PaletteSetMoveEventHandler)handler)(this, place));
            }

            bool turned = _toldSide != null && _toldSide != at.TitleSide;
            _toldSide = at.TitleSide;

            if (turned)
            {
                _titleSide.Invoke(handler =>
                    ((PaletteSetTitleBarLocationChangeEventHandler)handler)(this, EventArgs.Empty)
                );
            }
        }

        private static bool Differs((double, double)? told, double a, double b) =>
            told is not (double x, double y) || Math.Abs(x - a) >= 0.5 || Math.Abs(y - b) >= 0.5;

        private static PaletteSetMoveEventArgs Moved(CadToolPalettePlace at) =>
            new PaletteSetMoveEventArgs((int)Math.Round(at.Left * Scale), (int)Math.Round(at.Top * Scale));

        private void RaiseActivated(int was, int now)
        {
            var e = new PaletteActivatedEventArgs(_palettes[now], was >= 0 ? _palettes[was] : null);
            _activated.Invoke(handler => ((PaletteActivatedEventHandler)handler)(this, e));
        }

        private IReadOnlyList<CadToolMenuItem> MenuItems()
        {
            if (_addContextMenu.IsEmpty)
            {
                return Array.Empty<CadToolMenuItem>();
            }

            var items = new List<MenuItem>();
            var e = new PaletteAddContextMenuEventArgs(items, new List<int>(), 0, Model.Active);
            _addContextMenu.Invoke(handler => ((PaletteAddContextMenuEventHandler)handler)(this, e));
            return ToolMenus.Made(items);
        }

        // What the window tells, through the model, so that no public member names a type of the engine.
        private sealed class Told : ICadToolPaletteOwner
        {
            private readonly PaletteSet _set;

            internal Told(PaletteSet set) => _set = set;

            public void Show(bool open) => _set.Show(open);

            public void Closed()
            {
                _set.Model.Open = false;
                _set.Tell();
            }

            public void Activated(int index)
            {
                int was = _set.Model.Active;

                if (was != index && index >= 0 && index < _set._palettes.Count)
                {
                    _set.Model.Active = index;
                    _set.RaiseActivated(was, index);
                }
            }

            public void Changed()
            {
                if (_set._calling == 0 && _set.Model.Open)
                {
                    _set.Tell();
                }
            }

            public void Focused()
            {
                var e = new PaletteSetFocusedEventArgs();
                _set._focused.Invoke(handler => ((PaletteSetFocusedEventHandler)handler)(_set, e));
            }

            public bool Help()
            {
                if (_set._help.IsEmpty)
                {
                    return false;
                }

                var e = new PaletteSetHelpEventArgs();
                _set._help.Invoke(handler => ((PaletteSetHelpEventHandler)handler)(_set, e));
                return true;
            }

            public void Moving(bool begins)
            {
                var e = new PaletteEnterSizeMoveEventArgs(begins);
                _set._sizeMove.Invoke(handler => ((PaletteEnterSizeMoveEventHandler)handler)(_set, e));
            }

            public void HostMoved()
            {
                CadToolPalettePlace at = _set.Read();

                if (at != null)
                {
                    PaletteSetMoveEventArgs e = Moved(at);
                    _set._hostMoved.Invoke(handler => ((PaletteSetMoveEventHandler)handler)(_set, e));
                }
            }

            public IReadOnlyList<CadToolMenuItem> MenuItems() => _set.MenuItems();
        }
    }
}
