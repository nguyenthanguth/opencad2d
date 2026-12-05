using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Horizontal tab strip for the status bar's Model and layout tabs (UI-04). Measures every tab at infinite width,
    /// arranges Model (index 0) first followed by layouts in tab order while they fit, always keeps the active tab
    /// visible (displacing the last earlier layout if needed), and arranges hidden tabs at a zero rectangle so measuring
    /// stays stable.
    /// </summary>
    public sealed class SpaceTabsPanel : Panel
    {
        private const double FitEpsilon = 0.01;

        private static readonly DependencyPropertyKey HasOverflowPropertyKey = DependencyProperty.RegisterReadOnly(
            nameof(HasOverflow),
            typeof(bool),
            typeof(SpaceTabsPanel),
            new FrameworkPropertyMetadata(false)
        );

        /// <summary>Identifies the read-only <see cref="HasOverflow"/> dependency property.</summary>
        public static readonly DependencyProperty HasOverflowProperty = HasOverflowPropertyKey.DependencyProperty;

        /// <summary>
        /// Identifies the <c>IsActiveTab</c> attached property bound on each item container so changing the active space
        /// re-runs measure and arrange without rebuilding the collection.
        /// </summary>
        public static readonly DependencyProperty IsActiveTabProperty = DependencyProperty.RegisterAttached(
            "IsActiveTab",
            typeof(bool),
            typeof(SpaceTabsPanel),
            new FrameworkPropertyMetadata(
                false,
                FrameworkPropertyMetadataOptions.AffectsParentMeasure
                    | FrameworkPropertyMetadataOptions.AffectsParentArrange
            )
        );

        private bool[] _shown = Array.Empty<bool>();

        /// <summary>Initializes a new <see cref="SpaceTabsPanel"/> clipped to its own bounds.</summary>
        public SpaceTabsPanel()
        {
            ClipToBounds = true;
        }

        /// <summary>Gets whether at least one tab does not fit in the available width.</summary>
        public bool HasOverflow => (bool)GetValue(HasOverflowProperty);

        /// <summary>Gets whether the given child container represents the active space tab.</summary>
        /// <param name="element">The child element.</param>
        /// <returns><see langword="true"/> when the child is active.</returns>
        public static bool GetIsActiveTab(DependencyObject element)
        {
            if (element == null)
            {
                throw new ArgumentNullException(nameof(element));
            }

            return (bool)element.GetValue(IsActiveTabProperty);
        }

        /// <summary>Sets whether the given child container represents the active space tab.</summary>
        /// <param name="element">The child element.</param>
        /// <param name="value"><see langword="true"/> when the child is active.</param>
        public static void SetIsActiveTab(DependencyObject element, bool value)
        {
            if (element == null)
            {
                throw new ArgumentNullException(nameof(element));
            }

            element.SetValue(IsActiveTabProperty, value);
        }

        /// <summary>Gets whether the child at <paramref name="index"/> was arranged visibly in the last layout pass.</summary>
        /// <param name="index">Zero-based tab index.</param>
        /// <returns><see langword="true"/> when the tab has a non-zero slot on screen.</returns>
        public bool IsIndexShown(int index) => index >= 0 && index < _shown.Length && _shown[index];

        /// <inheritdoc/>
        protected override Size MeasureOverride(Size availableSize)
        {
            int count = InternalChildren.Count;

            if (count == 0)
            {
                SetHasOverflow(false);
                return new Size(0, 0);
            }

            var childConstraint = new Size(double.PositiveInfinity, availableSize.Height);
            double maxHeight = 0.0;

            for (int i = 0; i < count; i++)
            {
                UIElement child = InternalChildren[i];
                child.Measure(childConstraint);

                if (child.DesiredSize.Height > maxHeight)
                {
                    maxHeight = child.DesiredSize.Height;
                }
            }

            ComputeShown(availableSize.Width, out double shownWidth, out bool hasOverflow);

            if (!double.IsInfinity(availableSize.Width))
            {
                SetHasOverflow(hasOverflow);
            }

            double width = double.IsInfinity(availableSize.Width)
                ? shownWidth
                : Math.Min(shownWidth, availableSize.Width);
            return new Size(Math.Max(0.0, width), maxHeight);
        }

        /// <inheritdoc/>
        protected override Size ArrangeOverride(Size finalSize)
        {
            int count = InternalChildren.Count;

            if (count == 0)
            {
                _shown = Array.Empty<bool>();
                SetHasOverflow(false);
                return finalSize;
            }

            List<int> shownIndices = ComputeShown(finalSize.Width, out _, out bool hasOverflow);
            var shownFlags = new bool[count];

            for (int k = 0; k < shownIndices.Count; k++)
            {
                shownFlags[shownIndices[k]] = true;
            }

            _shown = shownFlags;
            SetHasOverflow(hasOverflow);

            for (int i = 0; i < count; i++)
            {
                if (!shownFlags[i])
                {
                    InternalChildren[i].Arrange(new Rect(0, 0, 0, 0));
                }
            }

            double x = 0.0;

            for (int k = 0; k < shownIndices.Count; k++)
            {
                UIElement child = InternalChildren[shownIndices[k]];
                double width = child.DesiredSize.Width;
                child.Arrange(new Rect(x, 0, width, finalSize.Height));
                x += width;
            }

            return finalSize;
        }

        private List<int> ComputeShown(double availableWidth, out double shownWidth, out bool hasOverflow)
        {
            int count = InternalChildren.Count;
            var shown = new List<int>(count);

            if (count == 0)
            {
                shownWidth = 0.0;
                hasOverflow = false;
                return shown;
            }

            double totalWidth = 0.0;
            int activeIndex = -1;

            for (int i = 0; i < count; i++)
            {
                UIElement child = InternalChildren[i];
                totalWidth += child.DesiredSize.Width;

                if (activeIndex < 0 && IsChildActive(child))
                {
                    activeIndex = i;
                }
            }

            if (double.IsInfinity(availableWidth) || totalWidth <= availableWidth + FitEpsilon)
            {
                for (int i = 0; i < count; i++)
                {
                    shown.Add(i);
                }

                shownWidth = totalWidth;
                hasOverflow = false;
                return shown;
            }

            // Overflow: Model (index 0) is always first, then layouts in tab order while they fit.
            shown.Add(0);
            double used = InternalChildren[0].DesiredSize.Width;

            for (int i = 1; i < count; i++)
            {
                double w = InternalChildren[i].DesiredSize.Width;

                if (used + w <= availableWidth + FitEpsilon)
                {
                    shown.Add(i);
                    used += w;
                }
                else
                {
                    break;
                }
            }

            // The active tab is always shown: if it did not fit in the prefix, drop from the end (keeping index 0)
            // until it fits, then place it after the remaining earlier tabs.
            if (activeIndex > 0 && activeIndex >= shown.Count)
            {
                double activeWidth = InternalChildren[activeIndex].DesiredSize.Width;

                while (shown.Count > 1 && used + activeWidth > availableWidth + FitEpsilon)
                {
                    int dropped = shown[shown.Count - 1];
                    used -= InternalChildren[dropped].DesiredSize.Width;
                    shown.RemoveAt(shown.Count - 1);
                }

                shown.Add(activeIndex);
                used += activeWidth;
            }

            shownWidth = used;
            hasOverflow = shown.Count < count;
            return shown;
        }

        private static bool IsChildActive(UIElement child)
        {
            if (GetIsActiveTab(child))
            {
                return true;
            }

            return child is FrameworkElement element && element.DataContext is SpaceTabViewModel tab && tab.IsActive;
        }

        private void SetHasOverflow(bool value)
        {
            if (HasOverflow != value)
            {
                SetValue(HasOverflowPropertyKey, value);
            }
        }
    }

    /// <summary>
    /// Formats the status bar layout overflow button's tooltip and accessible name from <c>SpaceTabs.Count</c>
    /// (excluding Model): <c>"20 layouts: show them all"</c>.
    /// </summary>
    public sealed class LayoutOverflowLabelConverter : IValueConverter
    {
        /// <inheritdoc/>
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            int count = value is int n ? Math.Max(0, n - 1) : 0;
            return count == 1
                ? "1 layout: show them all"
                : count.ToString(CultureInfo.InvariantCulture) + " layouts: show them all";
        }

        /// <inheritdoc/>
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
