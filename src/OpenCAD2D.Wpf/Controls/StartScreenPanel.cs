using System;
using System.Windows;
using System.Windows.Controls;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Arranges the start screen's four blocks (app title, subtitle, action buttons, Recent Documents box) inside its
    /// outer <see cref="ScrollViewer"/> (U56-05, design UicStartScroll): centred vertically while the whole block fits the
    /// canvas cell with no scrollbar; pinned at the top with the Recent Documents box filling the remaining height (so its
    /// inner list scrolls) when taller than the cell; and letting the outer <see cref="ScrollViewer"/> take over once the
    /// list reaches its minimum height of 84 DIP (two rows of 42), so Open stays reachable. Switches from 24/20 to 16/12
    /// margins and gaps when the cell is under 700 wide or 360 high.
    /// </summary>
    internal sealed class StartScreenPanel : Panel
    {
        /// <summary>Identifies <see cref="ViewportWidth"/>.</summary>
        public static readonly DependencyProperty ViewportWidthProperty = DependencyProperty.Register(
            nameof(ViewportWidth),
            typeof(double),
            typeof(StartScreenPanel),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure)
        );

        /// <summary>Identifies <see cref="ViewportHeight"/>.</summary>
        public static readonly DependencyProperty ViewportHeightProperty = DependencyProperty.Register(
            nameof(ViewportHeight),
            typeof(double),
            typeof(StartScreenPanel),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure)
        );

        /// <summary>Identifies <see cref="MaxContentWidth"/>.</summary>
        public static readonly DependencyProperty MaxContentWidthProperty = DependencyProperty.Register(
            nameof(MaxContentWidth),
            typeof(double),
            typeof(StartScreenPanel),
            new FrameworkPropertyMetadata(760.0, FrameworkPropertyMetadataOptions.AffectsMeasure)
        );

        /// <summary>Identifies <see cref="ButtonRowBottomMargin"/>.</summary>
        public static readonly DependencyProperty ButtonRowBottomMarginProperty = DependencyProperty.Register(
            nameof(ButtonRowBottomMargin),
            typeof(double),
            typeof(StartScreenPanel),
            new FrameworkPropertyMetadata(6.0, FrameworkPropertyMetadataOptions.AffectsMeasure)
        );

        private const double TitleToSubtitleGap = 6.0;
        private const double CompactWidthLimit = 700.0;
        private const double CompactHeightLimit = 360.0;
        private const double NormalMargin = 24.0;
        private const double CompactMargin = 16.0;
        private const double NormalGap = 20.0;
        private const double CompactGap = 12.0;

        private bool _centred;
        private double _pad = NormalMargin;
        private double _gap = NormalGap;
        private double _buttonToRecent = NormalGap - 6.0;
        private double _recentHeight;

        /// <summary>Gets or sets the enclosing <see cref="ScrollViewer"/>'s viewport width.</summary>
        public double ViewportWidth
        {
            get => (double)GetValue(ViewportWidthProperty);
            set => SetValue(ViewportWidthProperty, value);
        }

        /// <summary>Gets or sets the enclosing <see cref="ScrollViewer"/>'s viewport height.</summary>
        public double ViewportHeight
        {
            get => (double)GetValue(ViewportHeightProperty);
            set => SetValue(ViewportHeightProperty, value);
        }

        /// <summary>Gets or sets the maximum width of the start screen block (760 DIP).</summary>
        public double MaxContentWidth
        {
            get => (double)GetValue(MaxContentWidthProperty);
            set => SetValue(MaxContentWidthProperty, value);
        }

        /// <summary>Gets or sets the bottom margin carried by each wrapped button, subtracted from the gap below the button row.</summary>
        public double ButtonRowBottomMargin
        {
            get => (double)GetValue(ButtonRowBottomMarginProperty);
            set => SetValue(ButtonRowBottomMarginProperty, value);
        }

        /// <inheritdoc />
        protected override Size MeasureOverride(Size availableSize)
        {
            if (InternalChildren.Count < 4)
            {
                return base.MeasureOverride(availableSize);
            }

            double viewW = ViewportWidth > 0.0 ? ViewportWidth : availableSize.Width;
            double viewH = ViewportHeight > 0.0 ? ViewportHeight : availableSize.Height;
            bool finiteW = !double.IsInfinity(viewW) && !double.IsNaN(viewW) && viewW > 0.0;
            bool finiteH = !double.IsInfinity(viewH) && !double.IsNaN(viewH) && viewH > 0.0;

            bool compact = (finiteW && viewW < CompactWidthLimit) || (finiteH && viewH < CompactHeightLimit);
            double pad = compact ? CompactMargin : NormalMargin;
            double gap = compact ? CompactGap : NormalGap;
            double buttonToRecent = Math.Max(0.0, gap - ButtonRowBottomMargin);
            double contentW = finiteW ? Math.Max(0.0, Math.Min(MaxContentWidth, viewW - (2.0 * pad))) : MaxContentWidth;

            UIElement title = InternalChildren[0];
            UIElement subtitle = InternalChildren[1];
            UIElement buttons = InternalChildren[2];
            UIElement recent = InternalChildren[3];

            var unconstrained = new Size(contentW, double.PositiveInfinity);
            title.Measure(unconstrained);
            subtitle.Measure(unconstrained);
            buttons.Measure(unconstrained);
            recent.Measure(unconstrained);

            double headerH =
                title.DesiredSize.Height
                + TitleToSubtitleGap
                + subtitle.DesiredSize.Height
                + gap
                + buttons.DesiredSize.Height
                + buttonToRecent;
            double naturalRecentH = recent.DesiredSize.Height;

            _pad = pad;
            _gap = gap;
            _buttonToRecent = buttonToRecent;

            if (!finiteH || (2.0 * pad) + headerH + naturalRecentH <= viewH)
            {
                _centred = finiteH;
                _recentHeight = naturalRecentH;
                return new Size(contentW, finiteH ? viewH : (2.0 * pad) + headerH + naturalRecentH);
            }

            double minRecentH = Math.Min(naturalRecentH, MinimumRecentHeight(recent));
            double availableForRecent = viewH - (2.0 * pad) - headerH;
            double recentH = Math.Max(availableForRecent, minRecentH);

            recent.Measure(new Size(contentW, recentH));
            _centred = false;
            _recentHeight = recentH;

            double totalH = (2.0 * pad) + headerH + recentH;
            return new Size(contentW, Math.Max(viewH, totalH));
        }

        /// <inheritdoc />
        protected override Size ArrangeOverride(Size finalSize)
        {
            if (InternalChildren.Count < 4)
            {
                return base.ArrangeOverride(finalSize);
            }

            UIElement title = InternalChildren[0];
            UIElement subtitle = InternalChildren[1];
            UIElement buttons = InternalChildren[2];
            UIElement recent = InternalChildren[3];

            double w = finalSize.Width;
            double headerH =
                title.DesiredSize.Height
                + TitleToSubtitleGap
                + subtitle.DesiredSize.Height
                + _gap
                + buttons.DesiredSize.Height
                + _buttonToRecent;
            double blockH = headerH + _recentHeight;
            double y = _centred ? Math.Floor(Math.Max(0.0, (finalSize.Height - blockH) / 2.0)) : _pad;

            title.Arrange(new Rect(0.0, y, w, title.DesiredSize.Height));
            y += title.DesiredSize.Height + TitleToSubtitleGap;

            subtitle.Arrange(new Rect(0.0, y, w, subtitle.DesiredSize.Height));
            y += subtitle.DesiredSize.Height + _gap;

            buttons.Arrange(new Rect(0.0, y, w, buttons.DesiredSize.Height));
            y += buttons.DesiredSize.Height + _buttonToRecent;

            recent.Arrange(new Rect(0.0, y, w, _recentHeight));
            return finalSize;
        }

        /// <summary>
        /// Computes the minimum height of the Recent Documents border: its border/padding plus its Auto rows (header and
        /// empty notice) and the inner ScrollViewer's MinHeight (84 DIP for two rows of 42) when visible.
        /// </summary>
        private static double MinimumRecentHeight(UIElement recent)
        {
            if (!(recent is Border border) || !(border.Child is Grid grid))
            {
                return recent.DesiredSize.Height;
            }

            double height =
                border.Padding.Top + border.Padding.Bottom + border.BorderThickness.Top + border.BorderThickness.Bottom;

            foreach (UIElement child in grid.Children)
            {
                if (child.Visibility == Visibility.Collapsed)
                {
                    continue;
                }

                if (child is ScrollViewer scroll)
                {
                    height += scroll.MinHeight;
                }
                else
                {
                    height += child.DesiredSize.Height;
                }
            }

            return height;
        }
    }
}
