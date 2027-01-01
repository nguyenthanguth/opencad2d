using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The panels of a ribbon tab, left to right, shrunk as AutoCAD's are when the window narrows: the <see cref="Steps"/>
    /// are taken in turn until the panels fit the width the strip has, and given back in reverse as it widens. Home at 1 600
    /// pixels takes seven: View, Clipboard, Utilities and Groups collapsed, then Properties, Layers and Draw medium.
    /// </summary>
    public sealed class RibbonStrip : Panel
    {
        /// <summary>Identifies the <see cref="Steps"/> property.</summary>
        public static readonly DependencyProperty StepsProperty = DependencyProperty.Register(
            nameof(Steps),
            typeof(string),
            typeof(RibbonStrip),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure, (d, e) =>
                ((RibbonStrip)d)._steps = Parse((string)e.NewValue)
            )
        );

        /// <summary>Identifies the <see cref="ShrinksRightToLeft"/> property.</summary>
        public static readonly DependencyProperty ShrinksRightToLeftProperty = DependencyProperty.Register(
            nameof(ShrinksRightToLeft),
            typeof(bool),
            typeof(RibbonStrip),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure)
        );

        /// <summary>Identifies the <see cref="AddedPanels"/> property.</summary>
        public static readonly DependencyProperty AddedPanelsProperty = DependencyProperty.Register(
            nameof(AddedPanels),
            typeof(IEnumerable),
            typeof(RibbonStrip),
            new FrameworkPropertyMetadata(null, (d, e) => ((RibbonStrip)d).Take((IEnumerable)e.NewValue))
        );

        /// <summary>
        /// Identifies the attached <c>RibbonStrip.ContentRevision</c> property: a panel whose content changed, told by a new
        /// number, is measured again in every size, folded or not.
        /// </summary>
        public static readonly DependencyProperty ContentRevisionProperty = DependencyProperty.RegisterAttached(
            "ContentRevision",
            typeof(int),
            typeof(RibbonStrip),
            new PropertyMetadata(0, OnContentRevisionChanged)
        );

        /// <summary>Gets the revision of a panel's content.</summary>
        /// <param name="panel">The panel.</param>
        /// <returns>The number.</returns>
        public static int GetContentRevision(DependencyObject panel) => (int)panel.GetValue(ContentRevisionProperty);

        /// <summary>Sets the revision of a panel's content.</summary>
        /// <param name="panel">The panel.</param>
        /// <param name="value">The number.</param>
        public static void SetContentRevision(DependencyObject panel, int value) =>
            panel.SetValue(ContentRevisionProperty, value);

        private static void OnContentRevisionChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is RibbonPanel panel && VisualTreeHelper.GetParent(panel) is RibbonStrip strip)
            {
                strip._widths.Remove(panel);
                panel.InvalidateMeasure();
                strip.InvalidateMeasure();
            }
        }

        // The panels made for AddedPanels, in their order, after the strip's own; _made is looked up only.
        private readonly List<RibbonPanel> _added = new List<RibbonPanel>();
        private Dictionary<object, RibbonPanel> _made = new Dictionary<object, RibbonPanel>();

        // The widths of each panel at each size, measured at the strip's present width; looked up, never enumerated.
        private readonly Dictionary<RibbonPanel, double[]> _widths = new Dictionary<RibbonPanel, double[]>();
        private IReadOnlyList<KeyValuePair<string, RibbonPanelSize>> _steps = Array.Empty<
            KeyValuePair<string, RibbonPanelSize>
        >();
        private double _lastWidth = double.NaN;
        private double _lastHeight = double.NaN;

        /// <summary>Makes the strip, which measures its panels anew when the language changes.</summary>
        public RibbonStrip() => CadUiLanguage.LanguageChanged += OnLanguageChanged;

        // The widths kept are those of the words shown before; the panels are measured once their bindings have the new ones.
        private void OnLanguageChanged(object sender, EventArgs e)
        {
            _widths.Clear();

            foreach (UIElement element in InternalChildren)
            {
                element.InvalidateMeasure();
            }

            InvalidateMeasure();
        }

        /// <summary>
        /// Gets or sets the panel-size policy of the tab: the steps that shrink its panels, in the order they are taken, each a
        /// panel's title and the size it goes to, parted by semicolons, as "View:Collapsed; Properties:Medium". A panel named in
        /// no step never shrinks.
        /// </summary>
        public string Steps
        {
            get => (string)GetValue(StepsProperty);
            set => SetValue(StepsProperty, value);
        }

        /// <summary>
        /// Gets or sets whether the strip makes its own steps from the panels it holds, as AutoCAD shrinks the panels of an
        /// add-in: each panel goes medium from the right, then each collapsed from the right, and they widen back in the reverse
        /// order. Three panels take six steps at the most. <see cref="Steps"/> is not read while it is true. False, until set.
        /// </summary>
        public bool ShrinksRightToLeft
        {
            get => (bool)GetValue(ShrinksRightToLeftProperty);
            set => SetValue(ShrinksRightToLeftProperty, value);
        }

        /// <summary>
        /// Gets or sets the panels tools added to this tab (<c>MainViewModel.ToolPanels</c>). They stand after the strip's
        /// own, and go medium and then collapsed, from the right, before any of its own does.
        /// </summary>
        public IEnumerable AddedPanels
        {
            get => (IEnumerable)GetValue(AddedPanelsProperty);
            set => SetValue(AddedPanelsProperty, value);
        }

        /// <summary>Gets how many of the steps the last measure took: 0 where every panel is full.</summary>
        public int StepsTaken { get; private set; }

        /// <inheritdoc/>
        protected override Size MeasureOverride(Size availableSize)
        {
            var child = new Size(double.PositiveInfinity, availableSize.Height);
            var panels = new List<RibbonPanel>();

            foreach (UIElement element in InternalChildren)
            {
                if (element is RibbonPanel panel && !_added.Contains(panel))
                {
                    panels.Add(panel);
                }
            }

            // A new width closes the drop-downs, as AutoCAD's do when the window is resized, and measures each panel's sizes
            // anew; at the same width a size not shown keeps the width measured, so that the panels are not redrawn in every
            // size at each measure.
            if (!availableSize.Width.Equals(_lastWidth) || !availableSize.Height.Equals(_lastHeight))
            {
                foreach (RibbonPanel panel in panels.Concat(_added))
                {
                    panel.IsDropDownOpen = false;
                }

                _widths.Clear();
                _lastWidth = availableSize.Width;
                _lastHeight = availableSize.Height;
            }

            var sizes = new Dictionary<RibbonPanel, RibbonPanelSize>();
            int taken = 0;

            bool own = ShrinksRightToLeft;
            // The added panels give way first.
            int first = 2 * _added.Count;
            int count = first + (own ? 2 * panels.Count : _steps.Count);

            for (int k = 0; k <= count; k++)
            {
                if (k > first)
                {
                    int step = k - first;
                    RibbonPanel named = own
                        ? panels[panels.Count - 1 - ((step - 1) % panels.Count)]
                        : Find(panels, _steps[step - 1].Key);

                    if (named == null)
                    {
                        continue;
                    }

                    sizes[named] = own
                        ? (step <= panels.Count ? RibbonPanelSize.Medium : RibbonPanelSize.Collapsed)
                        : _steps[step - 1].Value;
                }
                else if (k > 0)
                {
                    sizes[_added[_added.Count - 1 - ((k - 1) % _added.Count)]] =
                        k <= _added.Count ? RibbonPanelSize.Medium : RibbonPanelSize.Collapsed;
                }

                taken = k;

                if (double.IsPositiveInfinity(availableSize.Width) || Total(sizes, child) <= availableSize.Width + 0.01)
                {
                    break;
                }
            }

            StepsTaken = taken;
            double width = 0.0;
            double height = 0.0;

            foreach (UIElement element in InternalChildren)
            {
                if (element is RibbonPanel panel)
                {
                    RibbonPanelSize size = sizes.TryGetValue(panel, out RibbonPanelSize s) ? s : RibbonPanelSize.Full;

                    if (panel.Size != size)
                    {
                        panel.IsDropDownOpen = false;
                        panel.Size = size;
                    }
                }

                element.Measure(child);
                width += element.DesiredSize.Width;
                height = Math.Max(height, element.DesiredSize.Height);
            }

            return new Size(width, height);
        }

        /// <inheritdoc/>
        protected override Size ArrangeOverride(Size finalSize)
        {
            double left = 0.0;

            foreach (UIElement element in InternalChildren)
            {
                element.Arrange(new Rect(left, 0.0, element.DesiredSize.Width, finalSize.Height));
                left += element.DesiredSize.Width;
            }

            return finalSize;
        }

        // Makes a panel for each of the views, keeping those made before, so that an open one stays open.
        private void Take(IEnumerable views)
        {
            var made = new Dictionary<object, RibbonPanel>();
            var order = new List<RibbonPanel>();

            foreach (
                ToolRibbonPanelViewModel view in views?.OfType<ToolRibbonPanelViewModel>()
                    ?? Enumerable.Empty<ToolRibbonPanelViewModel>()
            )
            {
                if (!_made.TryGetValue(view, out RibbonPanel panel))
                {
                    panel = new RibbonPanel { DataContext = view };
                }

                made[view] = panel;
                order.Add(panel);
            }

            foreach (RibbonPanel gone in _added.Except(order))
            {
                PluginPanelsControl.Empty(gone);
                _widths.Remove(gone);
            }

            foreach (RibbonPanel panel in _added)
            {
                Children.Remove(panel);
            }

            foreach (RibbonPanel panel in order)
            {
                Children.Add(panel);

                if (!_added.Contains(panel))
                {
                    PluginPanelsControl.Prepare(panel, (ToolRibbonPanelViewModel)panel.DataContext, this);
                }
            }

            _made = made;
            _added.Clear();
            _added.AddRange(order);
        }

        private static RibbonPanel Find(List<RibbonPanel> panels, string title)
        {
            foreach (RibbonPanel panel in panels)
            {
                if (string.Equals(panel.Title, title, StringComparison.OrdinalIgnoreCase))
                {
                    return panel;
                }
            }

            return null;
        }

        private static IReadOnlyList<KeyValuePair<string, RibbonPanelSize>> Parse(string steps)
        {
            var parsed = new List<KeyValuePair<string, RibbonPanelSize>>();

            foreach (string step in (steps ?? string.Empty).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int colon = step.LastIndexOf(':');

                if (colon <= 0 || !Enum.TryParse(step.Substring(colon + 1).Trim(), true, out RibbonPanelSize size))
                {
                    throw new FormatException(
                        // not translated: for programmers (D9)
                        "A step of a ribbon strip is a panel's title and a size, as \"View:Collapsed\": " + step.Trim()
                    );
                }

                parsed.Add(new KeyValuePair<string, RibbonPanelSize>(step.Substring(0, colon).Trim(), size));
            }

            return parsed;
        }

        /// <summary>The width of the panels at the sizes given, the others full and every other child as it is.</summary>
        private double Total(Dictionary<RibbonPanel, RibbonPanelSize> sizes, Size child)
        {
            double total = 0.0;

            foreach (UIElement element in InternalChildren)
            {
                if (element is RibbonPanel panel)
                {
                    RibbonPanelSize size = sizes.TryGetValue(panel, out RibbonPanelSize s) ? s : RibbonPanelSize.Full;
                    total += WidthOf(panel, size, child);
                }
                else
                {
                    element.Measure(child);
                    total += element.DesiredSize.Width;
                }
            }

            return total;
        }

        /// <summary>
        /// A panel's width at a size: measured where it is drawn at that size, else the width measured at it before at this
        /// width of the strip, else measured by drawing it at that size.
        /// </summary>
        private double WidthOf(RibbonPanel panel, RibbonPanelSize size, Size child)
        {
            if (!_widths.TryGetValue(panel, out double[] known))
            {
                known = new[] { double.NaN, double.NaN, double.NaN };
                _widths[panel] = known;
            }

            if (panel.Size != size && !double.IsNaN(known[(int)size]))
            {
                return known[(int)size];
            }

            panel.Size = size;
            panel.Measure(child);
            known[(int)size] = panel.DesiredSize.Width;
            return known[(int)size];
        }
    }
}
