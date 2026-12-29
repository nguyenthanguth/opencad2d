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
    internal sealed class ToolRibbonTipViewModel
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

    /// <summary>An item of a tool's panel.</summary>
    internal sealed class ToolRibbonItemViewModel : ObservableObject
    {
        private readonly MainViewModel _model;
        private CadToolItem _read;
        private IReadOnlyList<ToolRibbonRowViewModel> _rows = Array.Empty<ToolRibbonRowViewModel>();
        private ToolRibbonTipViewModel _toolTip;
        private BitmapScalingMode _scaling;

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
        };

        public ToolRibbonItemViewModel(MainViewModel model)
        {
            _model = model;
            RunCommand = new DelegateCommand(_ => Run());
        }

        public CadToolItemKind Kind => _read.Kind;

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

        /// <summary>The text of a text box; setting it is Enter in the box.</summary>
        public string Typed
        {
            get => _read.Value ?? string.Empty;
            set
            {
                Action<string> enter = _read.Enter;
                _model.RunToolCallback(_read.Tool, () => enter?.Invoke(value));
                Raise(nameof(Typed));
                Raise(nameof(IsEmpty));
            }
        }

        public IReadOnlyList<ToolRibbonRowViewModel> Rows => _rows;

        public ICommand RunCommand { get; }

        public override string ToString() => Text;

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
            )
            {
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
    internal sealed class ToolRibbonRowViewModel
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

        public WpfGeometry IconGeometry { get; private set; }

        public BitmapSource IconImage { get; private set; }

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

            // The collapsed button shows the first picture of the panel, or the plugins' own icon where there is none.
            IconImage = Pictured(rows).Concat(Pictured(slideOut)).FirstOrDefault()?.Image as BitmapSource;

            if (IconImage == null)
            {
                PluginUi.Make(null, string.Empty, Title, out WpfGeometry geometry, out _);
                IconGeometry = geometry;
            }
            else
            {
                IconGeometry = null;
            }
        }

        public override string ToString() => Title;

        private static IEnumerable<ToolRibbonItemViewModel> Pictured(IReadOnlyList<ToolRibbonRowViewModel> rows) =>
            rows.SelectMany(r => r.Items)
                .SelectMany(i => i.Kind == CadToolItemKind.Rows ? Pictured(i.Rows) : new[] { i })
                .Where(i => i.HasImage);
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
            Panels = panels;
        }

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
