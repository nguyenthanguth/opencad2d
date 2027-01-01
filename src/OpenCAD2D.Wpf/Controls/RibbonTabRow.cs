using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The row of the ribbon's tab names. While the names fit there are 10 on each side of each; in a narrower window the
    /// sides shrink together down to 4, so that nine tabs give up 108 before anything goes; narrower still the row scrolls,
    /// with an arrow 18 wide at each end, greyed where the row is at that end. An arrow moves by one tab and repeats while
    /// held, the wheel over the row scrolls it and changes no tab, and the current tab is brought into view when it becomes
    /// current or the room changes.
    /// </summary>
    internal sealed class RibbonTabRow : Panel
    {
        private const double FullSide = 10.0;
        private const double LeastSide = 4.0;
        private const double ArrowWidth = 18.0;
        private const double Slack = 0.5;

        private readonly RepeatButton _left;
        private readonly RepeatButton _right;
        private double _offset;
        private double _extent;
        private double _viewport;

        // What was in view when the row was last arranged: the current tab is brought into view where one of these changed,
        // so that a row scrolled by hand stays where it was put.
        private ToggleButton _current;
        private Rect _currentAt;
        private double _viewportThen;
        private ToggleButton _wanted;

        /// <summary>Makes the row; the tabs are its child given after.</summary>
        public RibbonTabRow()
        {
            _left = Arrow(CadTexts.Get("ui.ribbon-tab-row.tip.scroll-tabs-left"), "GhTabArrowLeft", () => Step(-1));
            _right = Arrow(CadTexts.Get("ui.ribbon-tab-row.tip.scroll-tabs-right"), "GhTabArrowRight", () => Step(1));
            AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler((s, e) => InvalidateArrange()));
            AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnTabClicked));
        }

        private RepeatButton Arrow(string name, string style, Action step)
        {
            var arrow = new RepeatButton
            {
                Focusable = false,
                IsTabStop = false,
                Visibility = Visibility.Collapsed,
            };
            arrow.SetResourceReference(StyleProperty, style);
            CadUiLanguage.Say(arrow, AutomationProperties.NameProperty, name);
            CadUiLanguage.Say(arrow, FrameworkElement.ToolTipProperty, name);
            arrow.Click += (s, e) =>
            {
                step();
                e.Handled = true;
            };
            Children.Add(arrow);
            return arrow;
        }

        // The child that is not an arrow: what holds the tabs.
        private UIElement Tabs
        {
            get
            {
                foreach (UIElement child in Children)
                {
                    if (child != _left && child != _right)
                    {
                        return child;
                    }
                }

                return null;
            }
        }

        private void OnTabClicked(object sender, RoutedEventArgs e)
        {
            // A click on the current tab half out of view brings it in: no check changes then.
            if (e.OriginalSource is ToggleButton tab)
            {
                _wanted = tab;
                InvalidateArrange();
            }
        }

        /// <inheritdoc/>
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (_extent > _viewport)
            {
                Step(e.Delta > 0 ? -1 : 1);
            }

            e.Handled = true;
        }

        private void Step(int direction)
        {
            double at = _offset;

            // The nearest offset that shows one more tab wholly at that end.
            foreach (ToggleButton tab in ShownTabs())
            {
                Rect rect = RectOf(tab);

                if (direction < 0 && rect.Left < _offset - 0.5)
                {
                    at = rect.Left;
                }
                else if (direction > 0 && rect.Right > _offset + _viewport + 0.5)
                {
                    at = rect.Right - _viewport;
                    break;
                }
            }

            _offset = at;
            InvalidateArrange();
        }

        private List<ToggleButton> ShownTabs()
        {
            var tabs = new List<ToggleButton>();

            if (Tabs != null)
            {
                Collect(Tabs, tabs);
            }

            return tabs;
        }

        private static void Collect(DependencyObject element, List<ToggleButton> tabs)
        {
            if (element is UIElement shown && shown.Visibility != Visibility.Visible)
            {
                return;
            }

            if (element is ToggleButton tab)
            {
                tabs.Add(tab);
                return;
            }

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
            {
                Collect(VisualTreeHelper.GetChild(element, i), tabs);
            }
        }

        private Rect RectOf(ToggleButton tab) =>
            new Rect(tab.TranslatePoint(new Point(0.0, 0.0), Tabs), tab.RenderSize);

        // The names are laid out without layout rounding: rounded one by one, at 125 or 150 per cent a smaller side
        // takes off one name more than another, and the row's width could not be told before it is measured.
        /// <inheritdoc/>
        protected override void OnVisualChildrenChanged(DependencyObject visualAdded, DependencyObject visualRemoved)
        {
            base.OnVisualChildrenChanged(visualAdded, visualRemoved);

            if (visualAdded is StackPanel tabs)
            {
                tabs.UseLayoutRounding = false;
            }
        }

        // The side every name has in this width: ten while they all fit, else less by whole device pixels down to four.
        // It comes from what the row would be with ten on each side, so it follows the width alone, whatever the tabs
        // had before.
        private double SideFor(List<ToggleButton> shown, double desired, double available)
        {
            double full = desired;

            foreach (ToggleButton tab in shown)
            {
                full += (2.0 * FullSide) - tab.Padding.Left - tab.Padding.Right;
            }

            double over = full - (available + Slack);

            if (over <= 0.0)
            {
                return FullSide;
            }

            // Down to a half device pixel, the two sides of a name a whole one, so the names stay on the pixels.
            double steps = 2.0 * VisualTreeHelper.GetDpi(this).DpiScaleX;
            double less = Math.Ceiling((over * steps / (2.0 * shown.Count)) - 1e-6);
            return Math.Max(LeastSide, FullSide - (less / steps));
        }

        // Gives every shown tab the side, those that come back with an old one too, and measures the tabs again.
        private void Give(List<ToggleButton> shown, double side, Size free)
        {
            bool changed = false;

            foreach (ToggleButton tab in shown)
            {
                if (Math.Abs(tab.Padding.Left - side) > 0.01 || Math.Abs(tab.Padding.Right - side) > 0.01)
                {
                    tab.Padding = new Thickness(side, tab.Padding.Top, side, tab.Padding.Bottom);
                    changed = true;

                    // The panels above the tab have not been told yet: they would answer with their old widths.
                    for (DependencyObject d = tab; d != null && d != this; d = VisualTreeHelper.GetParent(d))
                    {
                        (d as UIElement)?.InvalidateMeasure();
                    }
                }
            }

            if (changed)
            {
                Tabs.Measure(free);
            }
        }

        /// <inheritdoc/>
        protected override Size MeasureOverride(Size availableSize)
        {
            _left.Measure(availableSize);
            _right.Measure(availableSize);
            UIElement tabs = Tabs;

            if (tabs == null)
            {
                return default;
            }

            var free = new Size(double.PositiveInfinity, availableSize.Height);
            tabs.Measure(free);
            List<ToggleButton> shown = ShownTabs();

            if (shown.Count > 0 && !double.IsInfinity(availableSize.Width))
            {
                double side = SideFor(shown, tabs.DesiredSize.Width, availableSize.Width);
                Give(shown, side, free);

                // Should something besides the sides have changed a width, four is the last try before the arrows.
                if (side > LeastSide && tabs.DesiredSize.Width > availableSize.Width + Slack)
                {
                    Give(shown, LeastSide, free);
                }
            }

            _extent = tabs.DesiredSize.Width;
            bool over = _extent > availableSize.Width + Slack;
            _left.Visibility = _right.Visibility = over ? Visibility.Visible : Visibility.Collapsed;

            if (over)
            {
                _left.Measure(availableSize);
                _right.Measure(availableSize);
            }

            return new Size(Math.Min(_extent, availableSize.Width), tabs.DesiredSize.Height);
        }

        /// <inheritdoc/>
        protected override Size ArrangeOverride(Size finalSize)
        {
            UIElement tabs = Tabs;

            if (tabs == null)
            {
                return finalSize;
            }

            bool over = _left.Visibility == Visibility.Visible;
            double inset = over ? ArrowWidth : 0.0;
            _viewport = Math.Max(0.0, finalSize.Width - (2.0 * inset));
            double width = Math.Max(_extent, tabs.DesiredSize.Width);
            _offset = over ? Math.Max(0.0, Math.Min(_offset, width - _viewport)) : 0.0;
            tabs.Arrange(new Rect(inset - _offset, 0.0, width, finalSize.Height));

            if (over && BringIntoViewWanted())
            {
                _offset = Math.Max(0.0, Math.Min(_offset, width - _viewport));
                tabs.Arrange(new Rect(inset - _offset, 0.0, width, finalSize.Height));
            }

            tabs.Clip = over ? new RectangleGeometry(new Rect(_offset, 0.0, _viewport, finalSize.Height)) : null;

            if (over)
            {
                _left.Arrange(new Rect(0.0, 0.0, ArrowWidth, finalSize.Height));
                _right.Arrange(new Rect(finalSize.Width - ArrowWidth, 0.0, ArrowWidth, finalSize.Height));
                _left.IsEnabled = _offset > 0.5;
                _right.IsEnabled = _offset < width - _viewport - 0.5;
            }
            else
            {
                _current = null;
            }

            return finalSize;
        }

        // Moves the offset so that the current tab is wholly in view, where the tab, its place or the room changed.
        private bool BringIntoViewWanted()
        {
            ToggleButton current = null;

            foreach (ToggleButton tab in ShownTabs())
            {
                if (tab.IsChecked == true)
                {
                    current = tab;
                }
            }

            ToggleButton wanted = _wanted;
            _wanted = null;

            if (wanted == null && current != null)
            {
                Rect now = RectOf(current);

                if (current != _current || now != _currentAt || Math.Abs(_viewport - _viewportThen) > 0.5)
                {
                    wanted = current;
                }
            }

            _current = current;
            _currentAt = current == null ? Rect.Empty : RectOf(current);
            _viewportThen = _viewport;

            if (wanted == null || !wanted.IsDescendantOf(Tabs))
            {
                return false;
            }

            Rect rect = RectOf(wanted);
            double before = _offset;

            if (rect.Left < _offset)
            {
                _offset = rect.Left;
            }
            else if (rect.Right > _offset + _viewport)
            {
                _offset = rect.Right - _viewport;
            }

            return Math.Abs(before - _offset) > 0.01;
        }
    }
}
