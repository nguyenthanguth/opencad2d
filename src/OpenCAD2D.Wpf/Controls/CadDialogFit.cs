using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Fits fixed-size dialogs to the owner monitor's work area (UI-05): clamps width and height on small screens,
    /// keeps the dialog inside the work area after centring, sizes scrolling bodies so star-sized lists stretch when
    /// room permits and shrink to their minimum before the body scrolls, and toggles the footer divider line while
    /// the body can scroll. Reuses <see cref="CadWindowPlacer.MonitorWorkArea(Window)"/> and
    /// <see cref="CadWindowPlacer.Around(Rect, WindowState, Rect)"/>.
    /// </summary>
    public static class CadDialogFit
    {
        /// <summary>Identifies the <c>IsOn</c> attached property that fits a <see cref="Window"/> on <c>SourceInitialized</c>.</summary>
        public static readonly DependencyProperty IsOnProperty = DependencyProperty.RegisterAttached(
            "IsOn",
            typeof(bool),
            typeof(CadDialogFit),
            new PropertyMetadata(false, OnIsOnChanged)
        );

        /// <summary>
        /// Identifies the <c>MinBodyHeight</c> attached property on a scrolling body element: binds its <c>Height</c> to
        /// the ancestor <see cref="ScrollViewer"/>'s <see cref="ScrollViewer.ViewportHeight"/> (less vertical margin)
        /// floored at this height, so star-sized lists stretch when room permits and shrink first before the body scrolls.
        /// </summary>
        public static readonly DependencyProperty MinBodyHeightProperty = DependencyProperty.RegisterAttached(
            "MinBodyHeight",
            typeof(double),
            typeof(CadDialogFit),
            new PropertyMetadata(0.0, OnMinBodyHeightChanged)
        );

        /// <summary>
        /// Identifies the <c>DividerFor</c> attached property on a footer <see cref="Border"/>: bind to the body
        /// <see cref="ScrollViewer.ScrollableHeight"/> to show a <c>GhBorder</c> top line while the body can scroll and
        /// keep it transparent otherwise.
        /// </summary>
        public static readonly DependencyProperty DividerForProperty = DependencyProperty.RegisterAttached(
            "DividerFor",
            typeof(double),
            typeof(CadDialogFit),
            new PropertyMetadata(double.NaN, OnDividerForChanged)
        );

        /// <summary>Gets whether automatic work-area fitting is enabled on <paramref name="window"/>.</summary>
        /// <param name="window">The dialog window.</param>
        /// <returns><see langword="true"/> when enabled.</returns>
        public static bool GetIsOn(DependencyObject window)
        {
            if (window == null)
            {
                throw new ArgumentNullException(nameof(window));
            }

            return (bool)window.GetValue(IsOnProperty);
        }

        /// <summary>Enables or disables automatic work-area fitting on <paramref name="window"/>.</summary>
        /// <param name="window">The dialog window.</param>
        /// <param name="value"><see langword="true"/> to enable fitting.</param>
        public static void SetIsOn(DependencyObject window, bool value)
        {
            if (window == null)
            {
                throw new ArgumentNullException(nameof(window));
            }

            window.SetValue(IsOnProperty, value);
        }

        /// <summary>Gets the minimum height of a scrolling dialog body.</summary>
        /// <param name="element">The body element inside the dialog's <see cref="ScrollViewer"/>.</param>
        /// <returns>The minimum height in DIP.</returns>
        public static double GetMinBodyHeight(DependencyObject element)
        {
            if (element == null)
            {
                throw new ArgumentNullException(nameof(element));
            }

            return (double)element.GetValue(MinBodyHeightProperty);
        }

        /// <summary>Sets the minimum height of a scrolling dialog body.</summary>
        /// <param name="element">The body element inside the dialog's <see cref="ScrollViewer"/>.</param>
        /// <param name="value">The minimum height in DIP.</param>
        public static void SetMinBodyHeight(DependencyObject element, double value)
        {
            if (element == null)
            {
                throw new ArgumentNullException(nameof(element));
            }

            element.SetValue(MinBodyHeightProperty, value);
        }

        /// <summary>Gets the bound <see cref="ScrollViewer.ScrollableHeight"/> driving the footer divider brush.</summary>
        /// <param name="element">The footer border.</param>
        /// <returns>The scrollable height in DIP.</returns>
        public static double GetDividerFor(DependencyObject element)
        {
            if (element == null)
            {
                throw new ArgumentNullException(nameof(element));
            }

            return (double)element.GetValue(DividerForProperty);
        }

        /// <summary>Sets the bound <see cref="ScrollViewer.ScrollableHeight"/> driving the footer divider brush.</summary>
        /// <param name="element">The footer border.</param>
        /// <param name="value">The scrollable height in DIP.</param>
        public static void SetDividerFor(DependencyObject element, double value)
        {
            if (element == null)
            {
                throw new ArgumentNullException(nameof(element));
            }

            element.SetValue(DividerForProperty, value);
        }

        /// <summary>
        /// Computes the fitted rectangle for a dialog of <paramref name="design"/> size inside
        /// <paramref name="workArea"/>, centred over <paramref name="ownerBounds"/> when provided (or over
        /// <paramref name="workArea"/> otherwise) and clamped so every edge lies inside <paramref name="workArea"/>.
        /// </summary>
        /// <param name="design">The dialog's design width and height in DIP.</param>
        /// <param name="workArea">The target monitor's work area in DIP.</param>
        /// <param name="ownerBounds">The owner's rectangle in DIP, or <see langword="null"/> when unowned.</param>
        /// <returns>The clamped rectangle in DIP.</returns>
        internal static Rect Fit(Size design, Rect workArea, Rect? ownerBounds)
        {
            double width = Math.Min(Math.Max(0.0, design.Width), Math.Max(0.0, workArea.Width));
            double height = Math.Min(Math.Max(0.0, design.Height), Math.Max(0.0, workArea.Height));
            Rect reference = ownerBounds ?? workArea;

            double left = reference.Left + (reference.Width - width) / 2.0;
            double top = reference.Top + (reference.Height - height) / 2.0;

            if (left + width > workArea.Right)
            {
                left = workArea.Right - width;
            }

            if (left < workArea.Left)
            {
                left = workArea.Left;
            }

            if (top + height > workArea.Bottom)
            {
                top = workArea.Bottom - height;
            }

            if (top < workArea.Top)
            {
                top = workArea.Top;
            }

            return new Rect(left, top, width, height);
        }

        /// <summary>
        /// Gives the rectangle a window of a size takes when it is centred over its owner (over the work area of the owner's monitor
        /// where the owner is maximised, or there is none) and kept inside that work area.
        /// </summary>
        /// <param name="size">The size of the window, in device-independent units.</param>
        /// <param name="owner">The owner's rectangle, in the same units; null for no owner.</param>
        /// <param name="ownerState">The owner's window state.</param>
        /// <param name="workArea">The work area of the owner's monitor, in the same units.</param>
        /// <returns>The rectangle the window takes.</returns>
        internal static Rect PlaceOver(Size size, Rect? owner, WindowState ownerState, Rect workArea) =>
            Fit(
                size,
                workArea,
                owner.HasValue ? CadWindowPlacer.Around(owner.Value, ownerState, workArea) : (Rect?)null
            );

        /// <summary>Puts a window where <see cref="PlaceOver"/> says, which sets its <c>Left</c> and <c>Top</c> and nothing else.</summary>
        /// <param name="window">The window.</param>
        /// <param name="size">The size of the window, in device-independent units.</param>
        /// <param name="owner">The owner's rectangle, in the same units; null for no owner.</param>
        /// <param name="ownerState">The owner's window state.</param>
        /// <param name="workArea">The work area of the owner's monitor, in the same units.</param>
        internal static void Place(Window window, Size size, Rect? owner, WindowState ownerState, Rect workArea)
        {
            Rect place = PlaceOver(size, owner, ownerState, workArea);
            window.Left = place.Left;
            window.Top = place.Top;
        }

        /// <summary>
        /// Keeps a window that grows or shrinks after it is shown (a dialog that opens at the height of its first state and takes the
        /// height of the next) in the middle of its owner: <c>CenterOwner</c> centres it once, at the size it has then, so that a
        /// window that becomes taller keeps its top edge and ends lower than centred, and past the work area where it was already low.
        /// Each later change of size centres it again, until the user drags it.
        /// </summary>
        /// <param name="window">The window, not yet shown.</param>
        internal static void KeepCentred(Window window)
        {
            // Where this code put the window last: a position that is another one was the user's.
            double placedLeft = double.NaN;
            double placedTop = double.NaN;
            bool dragged = false;
            window.Loaded += (s, e) =>
            {
                placedLeft = window.Left;
                placedTop = window.Top;
                window.LocationChanged += (s2, e2) =>
                {
                    dragged |= Math.Abs(window.Left - placedLeft) > 1.5 || Math.Abs(window.Top - placedTop) > 1.5;
                };
            };
            window.SizeChanged += (s, e) =>
            {
                if (!window.IsLoaded || dragged)
                {
                    return;
                }

                Window owner = window.Owner;
                Rect? ownerBounds =
                    owner != null && owner.ActualWidth > 0.0 && owner.ActualHeight > 0.0
                        ? new Rect(owner.Left, owner.Top, owner.ActualWidth, owner.ActualHeight)
                        : (Rect?)null;
                Place(
                    window,
                    e.NewSize,
                    ownerBounds,
                    owner?.WindowState ?? WindowState.Normal,
                    CadWindowPlacer.MonitorWorkArea(owner ?? window)
                );
                placedLeft = window.Left;
                placedTop = window.Top;
            };
        }

        /// <summary>
        /// Fits <paramref name="window"/> to its owner's (or own) monitor work area: sets <c>MaxWidth</c>/<c>MaxHeight</c>,
        /// clamps <c>Width</c>/<c>Height</c> when larger than the work area, and keeps the window inside the work area.
        /// </summary>
        /// <param name="window">The dialog window.</param>
        /// <param name="monitorWorkArea">Optional work-area reader for window-free tests; defaults to <see cref="CadWindowPlacer.MonitorWorkArea(Window)"/>.</param>
        internal static void Apply(Window window, Func<Window, Rect> monitorWorkArea = null)
        {
            if (window == null)
            {
                return;
            }

            Func<Window, Rect> reader = monitorWorkArea ?? CadWindowPlacer.MonitorWorkArea;
            Rect workArea = reader(window.Owner ?? window);

            if (workArea.IsEmpty || workArea.Width <= 0.0 || workArea.Height <= 0.0)
            {
                return;
            }

            window.MaxWidth = workArea.Width;
            window.MaxHeight = workArea.Height;

            double designWidth = !double.IsNaN(window.Width) && window.Width > 0.0 ? window.Width : window.ActualWidth;
            double designHeight =
                !double.IsNaN(window.Height) && window.Height > 0.0 ? window.Height : window.ActualHeight;

            if (designWidth <= 0.0 || designHeight <= 0.0)
            {
                return;
            }

            Rect? ownerBounds = null;

            if (window.Owner != null)
            {
                double ow = window.Owner.ActualWidth > 0.0 ? window.Owner.ActualWidth : window.Owner.Width;
                double oh = window.Owner.ActualHeight > 0.0 ? window.Owner.ActualHeight : window.Owner.Height;

                if (!double.IsNaN(ow) && !double.IsNaN(oh) && ow > 0.0 && oh > 0.0)
                {
                    ownerBounds = CadWindowPlacer.Around(
                        new Rect(window.Owner.Left, window.Owner.Top, ow, oh),
                        window.Owner.WindowState,
                        workArea
                    );
                }
            }

            Rect fitted = Fit(new Size(designWidth, designHeight), workArea, ownerBounds);

            if (fitted.Width < designWidth)
            {
                window.Width = fitted.Width;
            }

            if (fitted.Height < designHeight)
            {
                window.Height = fitted.Height;
            }

            bool clamped = fitted.Width < designWidth || fitted.Height < designHeight;
            bool outside =
                double.IsNaN(window.Left)
                || double.IsNaN(window.Top)
                || window.Left < workArea.Left
                || window.Top < workArea.Top
                || window.Left + fitted.Width > workArea.Right
                || window.Top + fitted.Height > workArea.Bottom;

            if (clamped || outside)
            {
                window.WindowStartupLocation = WindowStartupLocation.Manual;
                window.Left = fitted.Left;
                window.Top = fitted.Top;
            }
        }

        private static void OnIsOnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is Window window)
            {
                window.SourceInitialized -= OnSourceInitialized;

                if (e.NewValue is bool on && on)
                {
                    window.SourceInitialized += OnSourceInitialized;
                }
            }
        }

        private static void OnSourceInitialized(object sender, EventArgs e)
        {
            if (sender is Window window)
            {
                Apply(window);
            }
        }

        private static void OnMinBodyHeightChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (!(d is FrameworkElement element))
            {
                return;
            }

            double minHeight = e.NewValue is double h ? h : 0.0;

            if (minHeight <= 0.0)
            {
                BindingOperations.ClearBinding(element, FrameworkElement.HeightProperty);
                return;
            }

            element.MinHeight = minHeight;
            var binding = new Binding(nameof(ScrollViewer.ViewportHeight))
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(ScrollViewer), 1),
                Converter = new ViewportOrMinConverter(element, minHeight),
            };
            element.SetBinding(FrameworkElement.HeightProperty, binding);
        }

        private static void OnDividerForChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (!(d is Border border))
            {
                return;
            }

            double scrollable = e.NewValue is double h ? h : 0.0;
            bool canScroll = !double.IsNaN(scrollable) && scrollable > 0.5;
            border.BorderBrush = canScroll
                ? (border.TryFindResource("GhBorder") as Brush) ?? Brushes.Transparent
                : Brushes.Transparent;
        }

        private sealed class ViewportOrMinConverter : IValueConverter
        {
            private readonly FrameworkElement _element;
            private readonly double _minHeight;

            internal ViewportOrMinConverter(FrameworkElement element, double minHeight)
            {
                _element = element;
                _minHeight = minHeight;
            }

            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                double verticalMargin = _element.Margin.Top + _element.Margin.Bottom;

                if (value is double viewport && !double.IsNaN(viewport) && !double.IsInfinity(viewport) && viewport > 0)
                {
                    return Math.Max(viewport - verticalMargin, _minHeight);
                }

                return _minHeight;
            }

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
                throw new NotSupportedException();
        }
    }
}
