using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OpenCAD2D.Plugins;
using WpfGeometry = System.Windows.Media.Geometry;

namespace OpenCAD2D.Wpf
{
    // The view models of the ribbon tabs tools make (OpenCAD2D.Mgd, CadToolRibbon): one for each object of the tool's, kept
    // while the tool keeps the object, so that a change of one property redraws that alone, and a box being typed into or a
    // slide-out held open stays as it is.

    /// <summary>A tooltip of a tool's item.</summary>
    internal sealed class ToolRibbonTipViewModel : ObservableObject
    {
        public ToolRibbonTipViewModel(CadToolToolTip source, string plugin)
        {
            Title = source.Title ?? string.Empty;
            Content = source.Content is string text && text.Length == 0 ? null : source.Content;
            Image = source.Image as ImageSource;
            Expanded = source.Expanded;
            ExpandedImage = source.ExpandedImage as ImageSource;
            Plugin = plugin ?? string.Empty;
        }

        public string Title { get; }

        public object Content { get; }

        public ImageSource Image { get; }

        public object Expanded { get; }

        public ImageSource ExpandedImage { get; }

        public string Plugin { get; }

        public override string ToString() => Title;
    }

    /// <summary>A choice of a list of a tool's item: a button of its menu, an entry of its combo box, a picture of its gallery.</summary>
    internal sealed class ToolRibbonChoiceViewModel : ObservableObject
    {
        private readonly MainViewModel _model;
        private readonly string _tool;
        private CadToolChoice _read;

        public ToolRibbonChoiceViewModel(MainViewModel model, string tool, CadToolChoice read)
        {
            _model = model;
            _tool = tool;
            _read = read;
            Children = read.Children?.Select(c => new ToolRibbonChoiceViewModel(model, tool, c)).ToList();
            RunCommand = new DelegateCommand(_ => Run());
        }

        public bool IsSeparator => _read.IsSeparator;

        public string Text => _read.Text ?? string.Empty;

        public string Description => _read.Description;

        public ImageSource Image => _read.Image as ImageSource;

        public double ImageSlot => _read.IsLarge ? 32.0 : 16.0;

        public bool IsEnabled => _read.IsEnabled;

        public bool IsChecked => _read.IsChecked;

        public bool ShowsText => !_read.HidesText || Image == null;

        /// <summary>The menu under the choice; null for none.</summary>
        public IReadOnlyList<ToolRibbonChoiceViewModel> Children { get; }

        public ICommand RunCommand { get; }

        public override string ToString() => Text;

        public void Run()
        {
            Action pick = _read.Pick;

            if (pick != null && _read.IsEnabled)
            {
                _model.RunToolCallback(_tool, pick);
            }

            Raise(nameof(IsChecked));
        }

        /// <summary>Takes a newer reading that draws the same.</summary>
        public void Keep(CadToolChoice read)
        {
            _read = read;

            for (int i = 0; Children != null && i < Children.Count; i++)
            {
                Children[i].Keep(read.Children[i]);
            }
        }

        /// <summary>Whether a reading draws as this one does.</summary>
        public bool DrawsAs(CadToolChoice other) =>
            ReferenceEquals(_read.Source, other.Source)
            && _read.IsSeparator == other.IsSeparator
            && _read.Text == other.Text
            && _read.Description == other.Description
            && ReferenceEquals(_read.Image, other.Image)
            && _read.IsLarge == other.IsLarge
            && _read.IsEnabled == other.IsEnabled
            && _read.IsChecked == other.IsChecked
            && _read.HidesText == other.HidesText
            && (Children == null) == (other.Children == null)
            && (
                Children == null
                || Children.Count == other.Children.Count
                    && Children.Zip(other.Children, (a, b) => a.DrawsAs(b)).All(x => x)
            );
    }

    /// <summary>An item of a tool's panel.</summary>
    internal sealed class ToolRibbonItemViewModel : ObservableObject
    {
        private readonly MainViewModel _model;
        private CadToolItem _read;
        private IReadOnlyList<ToolRibbonRowViewModel> _rows = Array.Empty<ToolRibbonRowViewModel>();
        private ToolRibbonTipViewModel _toolTip;
        private BitmapScalingMode _scaling;
        private IReadOnlyList<ToolRibbonChoiceViewModel> _choices = Array.Empty<ToolRibbonChoiceViewModel>();
        private bool _isOpen;

        // What the templates bind to, the words of a box apart.
        private static readonly string[] Drawn =
        {
            nameof(Kind),
            nameof(IsLarge),
            nameof(IsVertical),
            nameof(Text),
            nameof(ShowText),
            nameof(Image),
            nameof(HasImage),
            nameof(ImageSlot),
            nameof(ImageScaling),
            nameof(IsEnabled),
            nameof(IsChecked),
            nameof(Width),
            nameof(MinWidth),
            nameof(Rows),
            nameof(Prompt),
            nameof(AcceptsOnLostFocus),
            nameof(SelectsOnFocus),
            nameof(ShowToolTipOnDisabled),
            nameof(ToolTipInfo),
            nameof(HasToolTip),
            nameof(IsSplit),
            nameof(Choices),
            nameof(GalleryShown),
            nameof(HasMore),
            nameof(SelectedIndex),
            nameof(IsEditable),
            nameof(ChoiceWidth),
            nameof(CellHeight),
            nameof(CellImage),
            nameof(CellWords),
        };

        public ToolRibbonItemViewModel(MainViewModel model)
        {
            _model = model;
            RunCommand = new DelegateCommand(_ => Run());
        }

        public CadToolItemKind Kind => _read.Kind;

        private bool _kindChanged;

        /// <summary>Whether the kind changed since last asked.</summary>
        public bool TakeKindChanged()
        {
            bool changed = _kindChanged;
            _kindChanged = false;
            return changed;
        }

        public bool IsLarge => _read.IsLarge;

        public bool IsVertical => _read.IsVertical;

        public string Text => _read.Text;

        public bool ShowText => _read.ShowText && _read.Text.Length > 0;

        public ImageSource Image => _read.Image as ImageSource;

        public bool HasImage => _read.Image is ImageSource;

        public double ImageSlot => IsLarge ? 32.0 : 16.0;

        public BitmapScalingMode ImageScaling => _scaling;

        public bool IsEnabled => _read.IsEnabled;

        public bool? IsChecked => _read.IsChecked;

        public double Width => _read.Width;

        // A large button is at least as wide as the app's own.
        public double MinWidth => IsLarge ? Math.Max(38.0, _read.MinWidth) : _read.MinWidth;

        public ToolRibbonTipViewModel ToolTipInfo => _toolTip;

        public bool HasToolTip => _toolTip != null;

        public bool ShowToolTipOnDisabled => _read.ShowToolTipOnDisabled;

        public string Prompt => _read.Prompt;

        public bool AcceptsOnLostFocus => _read.AcceptsOnLostFocus;

        public bool SelectsOnFocus => _read.SelectsOnFocus;

        public bool IsEmpty => Typed.Length == 0;

        public bool IsSplit => _read.IsSplit;

        public bool IsEditable => _read.IsEditable;

        public IReadOnlyList<ToolRibbonChoiceViewModel> Choices => _choices;

        // How high and wide the tool wants its list; 0 and NaN where it does not say.
        public double DropHeight => _read.DropHeight;

        public double DropWidth => _read.DropWidth;

        // The rows of a gallery share the height of the panel; more than one, the pictures are small and without words.
        public double CellHeight =>
            !double.IsNaN(_read.ChoiceHeight) ? _read.ChoiceHeight : 72.0 / Math.Max(1, _read.GalleryRows);

        public double CellImage => _read.GalleryRows > 1 ? 16.0 : 32.0;

        public bool CellWords => _read.GalleryRows <= 1;

        // A gallery in the panel shows four to a row; the others are in the list of its arrow.
        public IReadOnlyList<ToolRibbonChoiceViewModel> GalleryShown =>
            _choices.Take(4 * Math.Max(1, _read.GalleryRows)).ToList();

        public bool HasMore => _choices.Count > 4 * Math.Max(1, _read.GalleryRows);

        public double ChoiceWidth =>
            double.IsNaN(_read.ChoiceWidth) || _read.ChoiceWidth <= 0 ? 44.0 : _read.ChoiceWidth;

        /// <summary>The one picked in a combo box; setting another picks it.</summary>
        public int SelectedIndex
        {
            get => _read.Selected;
            set
            {
                if (value >= 0 && value < _choices.Count && value != _read.Selected)
                {
                    _choices[value].Run();
                    Raise(nameof(SelectedIndex));
                }
            }
        }

        /// <summary>Whether the list is dropped, which the tool is told.</summary>
        public bool IsOpen
        {
            get => _isOpen;
            set
            {
                if (_isOpen != value)
                {
                    _isOpen = value;
                    Action<bool> told = _read.DropDown;

                    if (told != null)
                    {
                        _model.RunToolCallback(_read.Tool, () => told(value));
                    }
                }
            }
        }

        /// <summary>The text of a text box; setting it is Enter in the box.</summary>
        public string Typed
        {
            get => _read.Value ?? string.Empty;
            set
            {
                // A combo box takes its words where they changed: leaving it types nothing.
                if (Kind == CadToolItemKind.Combo && value == Typed)
                {
                    return;
                }

                Action<string> enter = _read.Enter;
                _model.RunToolCallback(_read.Tool, () => enter?.Invoke(value));
                Raise(nameof(Typed));
                Raise(nameof(IsEmpty));
            }
        }

        public IReadOnlyList<ToolRibbonRowViewModel> Rows => _rows;

        public ICommand RunCommand { get; }

        public override string ToString() => Text;

        /// <summary>Counts the readings that draw otherwise, so that a panel knows when its width may have changed.</summary>
        public int Version { get; private set; }

        // The choices as before where the newer reading draws the same, so that an open list stays.
        private bool TakeChoices(CadToolItem read)
        {
            IReadOnlyList<CadToolChoice> choices = read.Choices ?? Array.Empty<CadToolChoice>();

            if (_choices.Count == choices.Count && _choices.Zip(choices, (a, b) => a.DrawsAs(b)).All(x => x))
            {
                for (int i = 0; i < choices.Count; i++)
                {
                    _choices[i].Keep(choices[i]);
                }

                return false;
            }

            _choices = choices.Select(c => new ToolRibbonChoiceViewModel(_model, read.Tool, c)).ToList();
            return true;
        }

        /// <summary>Takes a new reading of the item; the properties are told where something is drawn otherwise.</summary>
        public void Take(CadToolItem read, IReadOnlyList<ToolRibbonRowViewModel> rows)
        {
            CadToolItem old = _read;
            _read = read;
            _toolTip = read.ToolTip == null ? null : new ToolRibbonTipViewModel(read.ToolTip, read.Tool);
            _scaling = PluginUi.ScalesUp(read.Image as BitmapSource, ImageSlot)
                ? BitmapScalingMode.NearestNeighbor
                : BitmapScalingMode.Fant;
            bool rowsChanged = !ReferenceEquals(_rows, rows);
            _rows = rows;
            bool choicesChanged = TakeChoices(read);
            _kindChanged |= old != null && old.Kind != read.Kind;

            if (old == null)
            {
                return;
            }

            if (
                old.Kind != read.Kind
                || old.IsLarge != read.IsLarge
                || old.IsVertical != read.IsVertical
                || old.Text != read.Text
                || old.ShowText != read.ShowText
                || !ReferenceEquals(old.Image, read.Image)
                || old.IsEnabled != read.IsEnabled
                || old.IsChecked != read.IsChecked
                || !old.Width.Equals(read.Width)
                || !old.MinWidth.Equals(read.MinWidth)
                || old.Value != read.Value
                || old.Prompt != read.Prompt
                || old.AcceptsOnLostFocus != read.AcceptsOnLostFocus
                || old.ShowToolTipOnDisabled != read.ShowToolTipOnDisabled
                || rowsChanged
                || choicesChanged
                || old.IsSplit != read.IsSplit
                || old.Selected != read.Selected
                || old.IsEditable != read.IsEditable
                || old.GalleryRows != read.GalleryRows
                || !old.ChoiceWidth.Equals(read.ChoiceWidth)
                || !old.ChoiceHeight.Equals(read.ChoiceHeight)
            )
            {
                Version++;

                foreach (string name in Drawn)
                {
                    Raise(name);
                }

                // The words of a box only where the tool's changed, so that what is being typed stays.
                if (old.Value != read.Value || old.Kind != read.Kind)
                {
                    Raise(nameof(Typed));
                    Raise(nameof(IsEmpty));
                }
            }
            else
            {
                // The tooltip is read as it opens.
                Raise(nameof(ToolTipInfo));
                Raise(nameof(HasToolTip));
            }
        }

        private void Run()
        {
            Action click = _read.Click;

            if (click != null && _read.IsEnabled)
            {
                _model.RunToolCallback(_read.Tool, click);
            }

            // A toggle the click turned on the screen is drawn as the tool's object stands.
            Raise(nameof(IsChecked));
        }
    }

    /// <summary>One row of a panel or a row panel.</summary>
    // Observable, though nothing of it changes, as the tip: WPF holds what is bound to and cannot tell of a change in a
    // static table, and with it the items and the tool that made them.
    internal sealed class ToolRibbonRowViewModel : ObservableObject
    {
        public ToolRibbonRowViewModel(IReadOnlyList<ToolRibbonItemViewModel> items) => Items = items;

        public IReadOnlyList<ToolRibbonItemViewModel> Items { get; }
    }

    /// <summary>A panel of a tool's tab.</summary>
    internal sealed class ToolRibbonPanelViewModel : ObservableObject
    {
        private string _title;
        private bool _isEnabled;
        private IReadOnlyList<ToolRibbonRowViewModel> _rows;
        private IReadOnlyList<ToolRibbonRowViewModel> _slideOutRows;

        public ToolRibbonPanelViewModel(object source, bool hasSlideOut, ToolRibbonItemViewModel launcher)
        {
            Source = source;
            HasSlideOut = hasSlideOut;
            Launcher = launcher;
        }

        public object Source { get; }

        // A panel that gains or loses one of these is made anew.
        public bool HasSlideOut { get; }

        public ToolRibbonItemViewModel Launcher { get; }

        public string Title
        {
            get => _title;
            private set
            {
                if (Set(ref _title, value))
                {
                    Raise(nameof(SlideOutHeader));
                }
            }
        }

        public string SlideOutHeader => Title + " ▾";

        public bool IsEnabled
        {
            get => _isEnabled;
            private set => Set(ref _isEnabled, value);
        }

        public IReadOnlyList<ToolRibbonRowViewModel> Rows
        {
            get => _rows;
            private set => Set(ref _rows, value);
        }

        public IReadOnlyList<ToolRibbonRowViewModel> SlideOutRows
        {
            get => _slideOutRows;
            private set => Set(ref _slideOutRows, value);
        }

        private (object, object, string, int) _drawn;

        /// <summary>Changes when what the panel draws does, so that its strip measures it again, folded or not.</summary>
        public int Revision { get; private set; }

        public WpfGeometry IconGeometry { get; private set; }

        public ImageSource IconImage { get; private set; }

        public void Take(
            CadToolPanel read,
            IReadOnlyList<ToolRibbonRowViewModel> rows,
            IReadOnlyList<ToolRibbonRowViewModel> slideOut
        )
        {
            Title = read.Title;
            IsEnabled = read.IsEnabled;
            Rows = rows;
            SlideOutRows = slideOut;

            var drawn = ((object)rows, (object)slideOut, read.Title, Versions(rows) + Versions(slideOut));

            if (!drawn.Equals(_drawn))
            {
                _drawn = drawn;
                Revision++;
                Raise(nameof(Revision));
            }

            // The collapsed button shows the first picture of the panel, a bitmap or a vector one, or the plugins' own icon
            // where there is none.
            ImageSource was = IconImage;
            IconImage = Pictured(rows)
                .Concat(Pictured(slideOut))
                .Select(i => i.Image ?? i.Choices.Select(c => c.Image).FirstOrDefault(x => x != null))
                .FirstOrDefault(x => x != null);

            if (IconImage == null)
            {
                PluginUi.Make(null, string.Empty, Title, out WpfGeometry geometry, out _);
                IconGeometry = geometry;
            }
            else
            {
                IconGeometry = null;
            }

            if (was != IconImage)
            {
                Raise(nameof(IconImage));
                Raise(nameof(IconGeometry));
            }
        }

        public override string ToString() => Title;

        private static int Versions(IReadOnlyList<ToolRibbonRowViewModel> rows) =>
            rows.SelectMany(r => r.Items).Sum(i => i.Version + (i.Kind == CadToolItemKind.Rows ? Versions(i.Rows) : 0));

        private static IEnumerable<ToolRibbonItemViewModel> Pictured(IReadOnlyList<ToolRibbonRowViewModel> rows) =>
            rows.SelectMany(r => r.Items)
                .SelectMany(i => i.Kind == CadToolItemKind.Rows ? Pictured(i.Rows) : new[] { i })
                .Where(i => i.HasImage || i.Choices.Count > 0);
    }

    /// <summary>A tab a tool made: its panels.</summary>
    internal sealed class ToolRibbonTabViewModel : ObservableObject
    {
        private bool _isEnabled;
        private IReadOnlyList<ToolRibbonPanelViewModel> _panels = Array.Empty<ToolRibbonPanelViewModel>();

        public ToolRibbonTabViewModel(object source) => Source = source;

        public object Source { get; }

        public string Id { get; private set; }

        public string Title { get; private set; }

        public bool IsEnabled
        {
            get => _isEnabled;
            private set => Set(ref _isEnabled, value);
        }

        public bool IsContextual { get; private set; }

        public IReadOnlyList<ToolRibbonPanelViewModel> Panels
        {
            get => _panels;
            private set => Set(ref _panels, value);
        }

        public void Take(OpenCAD2D.Plugins.CadToolTab read, IReadOnlyList<ToolRibbonPanelViewModel> panels)
        {
            Id = read.Id;
            Title = read.Title;
            IsEnabled = read.IsEnabled;
            IsContextual = read.IsContextual;
            Panels = panels;
        }

        /// <summary>
        /// Drops the panels of a tab that is shown no longer: WPF holds a tab it has listed for a while yet, and through its
        /// panels would hold the tool that made them.
        /// </summary>
        public void LetGo() => Panels = Array.Empty<ToolRibbonPanelViewModel>();

        public override string ToString() => Title;
    }

    /// <summary>The ribbon tab of a tool in the row of tabs.</summary>
    internal sealed class CadToolRibbonTab : CadWorkspaceExtension
    {
        private string _header;

        public CadToolRibbonTab(ToolRibbonTabViewModel view)
        {
            View = view;
            TabContent = view;
            IsTabVisible = true;
        }

        public ToolRibbonTabViewModel View { get; }

        public override string TabHeader => _header;

        public void Retitle()
        {
            if (_header != View.Title)
            {
                _header = View.Title;
                Raise(nameof(TabHeader));
            }
        }
    }
}
