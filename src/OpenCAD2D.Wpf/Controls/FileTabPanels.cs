using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The tabs of the file tabs strip: none shrinks; those that do not fit leave whole, Start stays, and the current one is
    /// always among those shown.
    /// </summary>
    internal sealed class FileTabPanel : Panel
    {
        /// <summary>The gap between two tabs, and between the last and the + button.</summary>
        internal const double Gap = 2.0;

        /// <summary>Set on the container of the tab shown, so that the panel places its tabs again when another one is.</summary>
        public static readonly DependencyProperty IsCurrentProperty = DependencyProperty.RegisterAttached(
            "IsCurrent",
            typeof(bool),
            typeof(FileTabPanel),
            new FrameworkPropertyMetadata(
                false,
                FrameworkPropertyMetadataOptions.AffectsParentMeasure
                    | FrameworkPropertyMetadataOptions.AffectsParentArrange
            )
        );

        private int _first;

        /// <summary>Gets whether a container holds the tab shown.</summary>
        /// <param name="container">The container of a tab.</param>
        /// <returns>The value.</returns>
        public static bool GetIsCurrent(DependencyObject container) => (bool)container.GetValue(IsCurrentProperty);

        /// <summary>Says whether a container holds the tab shown.</summary>
        /// <param name="container">The container of a tab.</param>
        /// <param name="value">The value.</param>
        public static void SetIsCurrent(DependencyObject container, bool value) =>
            container.SetValue(IsCurrentProperty, value);

        /// <summary>Gets whether some tabs did not fit at the last measure.</summary>
        public bool Overflows { get; private set; }

        /// <summary>
        /// Which tabs are shown: all while they fit, else the pinned ones and a run of the others that holds the current one,
        /// moved as little as that takes and filled to the end.
        /// </summary>
        /// <param name="widths">The width of each tab.</param>
        /// <param name="pinned">How many tabs at the front always show: 1 for Start.</param>
        /// <param name="current">The index of the current tab, -1 for none.</param>
        /// <param name="available">The width there is for the tabs.</param>
        /// <param name="first">The first of the run shown the last time, counted among all tabs.</param>
        /// <returns>The first of the run and how many it holds.</returns>
        internal static (int First, int Count) Fit(
            IReadOnlyList<double> widths,
            int pinned,
            int current,
            double available,
            int first
        )
        {
            double room = available - widths.Take(pinned).Sum(w => w + Gap);
            int last = widths.Count - 1;
            int run = widths.Count - pinned;

            if (run <= 0)
            {
                return (pinned, 0);
            }

            int Holds(int from)
            {
                double used = 0.0;
                int n = 0;

                while (from + n <= last && used + widths[from + n] + (n > 0 ? Gap : 0.0) <= room + 0.5)
                {
                    used += widths[from + n] + (n > 0 ? Gap : 0.0);
                    n++;
                }

                return n;
            }

            first = Math.Max(pinned, Math.Min(first, last));

            if (current >= pinned && current < first)
            {
                first = current;
            }

            while (current >= pinned && first < current && first + Holds(first) <= current)
            {
                first++;
            }

            // Room at the end is filled with the tabs before.
            while (first > pinned && first - 1 + Holds(first - 1) > last && (current < 0 || Holds(first - 1) > 0))
            {
                first--;
            }

            return (first, Holds(first));
        }

        /// <inheritdoc/>
        protected override Size MeasureOverride(Size availableSize)
        {
            foreach (UIElement child in InternalChildren)
            {
                child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            }

            double[] widths = InternalChildren.Cast<UIElement>().Select(c => c.DesiredSize.Width).ToArray();
            double all = widths.Sum() + Gap * Math.Max(0, widths.Length - 1);
            Overflows = all > availableSize.Width + 0.5;
            double used = all;

            if (Overflows)
            {
                (int first, int count) = Range(widths, availableSize.Width);
                used = 0.0;

                for (int i = 0; i < widths.Length; i++)
                {
                    if (i < Pinned || (i >= first && i < first + count))
                    {
                        used += widths[i] + (used > 0.0 ? Gap : 0.0);
                    }
                }
            }

            return new Size(used, 25.0);
        }

        /// <inheritdoc/>
        protected override Size ArrangeOverride(Size finalSize)
        {
            double[] widths = InternalChildren.Cast<UIElement>().Select(c => c.DesiredSize.Width).ToArray();
            (int first, int count) = Overflows ? Range(widths, finalSize.Width) : (Pinned, widths.Length - Pinned);
            _first = first;
            double x = 0.0;

            for (int i = 0; i < widths.Length; i++)
            {
                bool shown = i < Pinned || (i >= first && i < first + count);
                InternalChildren[i].Arrange(new Rect(shown ? x : -100000.0, 0.0, widths[i], finalSize.Height));

                if (shown)
                {
                    x += widths[i] + Gap;
                }
            }

            return finalSize;
        }

        private int Pinned => InternalChildren.Count > 0 && TabAt(0)?.IsStart == true ? 1 : 0;

        private FileTabViewModel TabAt(int index) =>
            (InternalChildren[index] as FrameworkElement)?.DataContext as FileTabViewModel;

        private (int First, int Count) Range(IReadOnlyList<double> widths, double available)
        {
            int current = Enumerable.Range(0, InternalChildren.Count).FirstOrDefault(i => TabAt(i)?.IsCurrent == true);
            return Fit(widths, Pinned, TabAt(current)?.IsCurrent == true ? current : -1, available, _first);
        }
    }

    /// <summary>The strip's row: the tabs, the + after the last one shown, and » at the right end while some do not show.</summary>
    internal sealed class FileTabRow : Panel
    {
        /// <inheritdoc/>
        protected override Size MeasureOverride(Size availableSize)
        {
            UIElement tabs = InternalChildren[0],
                plus = InternalChildren[1],
                more = InternalChildren[2];
            plus.Measure(availableSize);
            more.Visibility = Visibility.Visible;
            more.Measure(availableSize);
            double width = double.IsInfinity(availableSize.Width) ? 100000.0 : availableSize.Width;
            tabs.Measure(
                new Size(Math.Max(0.0, width - plus.DesiredSize.Width - FileTabPanel.Gap), availableSize.Height)
            );

            if (Overflows(tabs))
            {
                double room = width - plus.DesiredSize.Width - more.DesiredSize.Width - 2 * FileTabPanel.Gap;
                tabs.Measure(new Size(Math.Max(0.0, room), availableSize.Height));
            }
            else
            {
                more.Visibility = Visibility.Collapsed;
            }

            return new Size(double.IsInfinity(availableSize.Width) ? tabs.DesiredSize.Width : width, 27.0);
        }

        /// <inheritdoc/>
        protected override Size ArrangeOverride(Size finalSize)
        {
            UIElement tabs = InternalChildren[0],
                plus = InternalChildren[1],
                more = InternalChildren[2];
            double width = tabs.DesiredSize.Width;
            tabs.Arrange(new Rect(0.0, finalSize.Height - 25.0, width, 25.0));
            plus.Arrange(new Rect(width + FileTabPanel.Gap, finalSize.Height - 23.0, plus.DesiredSize.Width, 22.0));
            more.Arrange(
                new Rect(
                    Math.Max(0.0, finalSize.Width - more.DesiredSize.Width),
                    finalSize.Height - 23.0,
                    more.DesiredSize.Width,
                    22.0
                )
            );
            return finalSize;
        }

        private static bool Overflows(UIElement tabs) => Panel(tabs)?.Overflows == true;

        private static FileTabPanel Panel(DependencyObject root)
        {
            if (root is FileTabPanel panel)
            {
                return panel;
            }

            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            {
                FileTabPanel found = Panel(System.Windows.Media.VisualTreeHelper.GetChild(root, i));

                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }
    }
}
