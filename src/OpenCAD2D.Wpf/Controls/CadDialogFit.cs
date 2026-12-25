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
    /// the body can scroll. A dialog that sizes to its content (<c>SizeToContent</c> set), and so changes size once it is shown, is
    /// moved back inside the work area of its own monitor (<see cref="KeepInside(Rect, Rect)"/>), and a scrolling part of a dialog that sizes to its content is capped to what the work area
    /// leaves (<see cref="ReserveHeightProperty"/>). Reuses <see cref="CadWindowPlacer.MonitorWorkArea(Window)"/> and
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

        /// <summary>
        /// Identifies the <c>ReserveHeight</c> attached property on a scrolling part of a dialog that sizes to its content: binds its
        /// <c>MaxHeight</c> to the window's greatest height (the work area, set by <see cref="IsOnProperty"/>) less this height,
        /// which is what the rest of the dialog takes, so that a list of any length scrolls inside the work area and the dialog's
        /// buttons stay on the screen.
        /// </summary>
        internal static readonly DependencyProperty ReserveHeightProperty = DependencyProperty.RegisterAttached(
            "ReserveHeight",
            typeof(double),
            typeof(CadDialogFit),
            new PropertyMetadata(0.0, OnReserveHeightChanged)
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

        /// <summary>Gets the height the rest of the dialog takes, which the capped scrolling part leaves out of the window's height.</summary>
        /// <param name="element">The scrolling element.</param>
        /// <returns>The reserved height in DIP.</returns>
        internal static double GetReserveHeight(DependencyObject element)
        {
            if (element == null)
            {
                throw new ArgumentNullException(nameof(element));
            }

            return (double)element.GetValue(ReserveHeightProperty);
        }

        /// <summary>Sets the height the rest of the dialog takes, which the capped scrolling part leaves out of the window's height.</summary>
        /// <param name="element">The scrolling element.</param>
        /// <param name="value">The reserved height in DIP.</param>
        internal static void SetReserveHeight(DependencyObject element, double value)
        {
            if (element == null)
            {
                throw new ArgumentNullException(nameof(element));
            }

            element.SetValue(ReserveHeightProperty, value);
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

        /// <summary>
        /// Keeps a window that grows or shrinks after it is shown (a dialog that opens at the height of its first state and takes the
        /// height of the next) in the middle of its owner: <c>CenterOwner</c> centres it once, at the size it has then, so that a
        /// window that becomes taller keeps its top edge and ends lower than centred, and past the work area where it was already low.
        /// Each later change of size centres it again, until the user drags it.
        /// </summary>
        /// <param name="window">The window, not yet shown.</param>
        internal static void KeepCentred(Window window)
        {
            var keeper = new CentreKeeper();
            EventHandler restored = (s, e) =>
                Put(
                    window,
                    keeper,
                    keeper.OnOwnerRestored(
                        OwnerBounds(window.Owner),
                        window.Owner?.WindowState ?? WindowState.Normal,
                        CadWindowPlacer.MonitorWorkArea(window.Owner ?? window)
                    )
                );
            window.Loaded += (s, e) =>
            {
                keeper.OnLoaded(window.Left, window.Top);

                // A window that grew while its owner was minimised is put in the middle as the owner comes back.
                if (window.Owner is Window owner)
                {
                    owner.StateChanged += restored;
                    window.Closed += (sender, args) => owner.StateChanged -= restored;
                }
            };
            window.LocationChanged += (s, e) => keeper.OnLocationChanged(window.Left, window.Top);
            window.SizeChanged += (s, e) =>
            {
                if (!window.IsLoaded)
                {
                    return;
                }

                Window owner = window.Owner;
                Put(
                    window,
                    keeper,
                    keeper.OnSizeChanged(
                        e.NewSize,
                        OwnerBounds(owner),
                        owner?.WindowState ?? WindowState.Normal,
                        CadWindowPlacer.MonitorWorkArea(owner ?? window)
                    )
                );
            };
        }

        private static void Put(Window window, CentreKeeper keeper, Rect? place)
        {
            if (!place.HasValue)
            {
                return;
            }

            // Setting Left raises LocationChanged with Top not yet set: the keeper ignores it while it is placing.
            keeper.Placing = true;

            try
            {
                window.Left = place.Value.Left;
                window.Top = place.Value.Top;
            }
            finally
            {
                keeper.Placing = false;
            }
        }

        /// <summary>
        /// The state <see cref="KeepCentred"/> keeps for a window, apart from the window: where this code put it last, and whether a
        /// position that is not that one has been seen, which is the user's drag.
        /// </summary>
        internal sealed class CentreKeeper
        {
            private double _left = double.NaN;
            private double _top = double.NaN;
            private bool _dragged;
            private Size? _waiting;

            /// <summary>Gets or sets whether the window's position is being written by this code, so that its change is not a drag.</summary>
            internal bool Placing { get; set; }

            /// <summary>Gets whether the user has dragged the window.</summary>
            internal bool Dragged => _dragged;

            /// <summary>The window is loaded, at the position <c>CenterOwner</c> gave it.</summary>
            /// <param name="left">The window's left.</param>
            /// <param name="top">The window's top.</param>
            internal void OnLoaded(double left, double top)
            {
                _left = left;
                _top = top;
            }

            /// <summary>The window's position changed: one that is not where it was put, and not being put, is a drag.</summary>
            /// <param name="left">The window's left now.</param>
            /// <param name="top">The window's top now.</param>
            internal void OnLocationChanged(double left, double top)
            {
                if (!Placing && (Math.Abs(left - _left) > 1.5 || Math.Abs(top - _top) > 1.5))
                {
                    _dragged = true;
                }
            }

            /// <summary>The window changed size: where it goes to stay centred.</summary>
            /// <param name="size">The new size of the window.</param>
            /// <param name="owner">The owner's rectangle; null for no owner.</param>
            /// <param name="ownerState">The owner's window state.</param>
            /// <param name="workArea">The work area of the owner's monitor.</param>
            /// <returns>The rectangle to put the window in; null where it is to stay (dragged, or the owner is minimised, whose position is not a place).</returns>
            internal Rect? OnSizeChanged(Size size, Rect? owner, WindowState ownerState, Rect workArea)
            {
                _waiting = ownerState == WindowState.Minimized ? size : (Size?)null;

                if (_dragged || _waiting.HasValue)
                {
                    return null;
                }

                Rect place = PlaceOver(size, owner, ownerState, workArea);
                _left = place.Left;
                _top = place.Top;
                return place;
            }

            /// <summary>The owner came out of being minimised: where the window goes, having changed size while it was.</summary>
            /// <param name="owner">The owner's rectangle; null for no owner.</param>
            /// <param name="ownerState">The owner's window state.</param>
            /// <param name="workArea">The work area of the owner's monitor.</param>
            /// <returns>The rectangle to put the window in; null where no size change waits, the owner is still minimised or the user dragged the window.</returns>
            internal Rect? OnOwnerRestored(Rect? owner, WindowState ownerState, Rect workArea) =>
                _waiting is Size size ? OnSizeChanged(size, owner, ownerState, workArea) : null;
        }

        // The owner's rectangle in device-independent units, its size read from the design where it has not been laid out; null where
        // there is no owner or no size.
        private static Rect? OwnerBounds(Window owner)
        {
            if (owner == null)
            {
                return null;
            }

            double ow = owner.ActualWidth > 0.0 ? owner.ActualWidth : owner.Width;
            double oh = owner.ActualHeight > 0.0 ? owner.ActualHeight : owner.Height;
            return !double.IsNaN(ow) && !double.IsNaN(oh) && ow > 0.0 && oh > 0.0
                ? new Rect(owner.Left, owner.Top, ow, oh)
                : (Rect?)null;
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

            // A dialog centred over its owner (or not yet placed) takes its owner's monitor; one placed by hand is where it is.
            Func<Window, Rect> reader = monitorWorkArea ?? CadWindowPlacer.MonitorWorkArea;
            bool placed =
                window.WindowStartupLocation == WindowStartupLocation.Manual
                && !double.IsNaN(window.Left)
                && !double.IsNaN(window.Top);
            Rect workArea = reader(placed ? window : window.Owner ?? window);

            if (workArea.IsEmpty || workArea.Width <= 0.0 || workArea.Height <= 0.0)
            {
                return;
            }

            window.MaxWidth = workArea.Width;
            window.MaxHeight = workArea.Height;

            // A smallest size wins over the greatest in WPF: a palette whose smallest is past the work area gives way.
            window.MinWidth = Math.Min(window.MinWidth, workArea.Width);
            window.MinHeight = Math.Min(window.MinHeight, workArea.Height);

            double designWidth = !double.IsNaN(window.Width) && window.Width > 0.0 ? window.Width : window.ActualWidth;
            double designHeight =
                !double.IsNaN(window.Height) && window.Height > 0.0 ? window.Height : window.ActualHeight;

            if (designWidth <= 0.0 || designHeight <= 0.0)
            {
                return;
            }

            Rect? ownerBounds = null;
            Rect? owner = OwnerBounds(window.Owner);

            if (owner.HasValue)
            {
                ownerBounds = CadWindowPlacer.Around(owner.Value, window.Owner.WindowState, workArea);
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

        /// <summary>
        /// Gives where a window that has changed size is to stand to lie inside <paramref name="workArea"/>: moved the least that does
        /// it (a dialog that grows at the bottom, as the rows of Tool Properties do when the tool is a hatch, goes up by what it
        /// stands out), and left alone where it lies inside already.
        /// </summary>
        /// <param name="window">The window's rectangle now, in device-independent units.</param>
        /// <param name="workArea">The work area of the window's monitor, in the same units.</param>
        /// <returns>The rectangle to move the window to; null where it is to stay.</returns>
        internal static Rect? KeepInside(Rect window, Rect workArea)
        {
            Rect fitted = Fit(window.Size, workArea, window);
            return Math.Abs(fitted.Left - window.Left) > 0.5 || Math.Abs(fitted.Top - window.Top) > 0.5
                ? fitted
                : (Rect?)null;
        }

        /// <summary>
        /// Gives the greatest height a scrolling part of a dialog may have so that the dialog stays inside the work area:
        /// the window's greatest height (the work area, which <see cref="IsOnProperty"/> sets) less what the rest of the dialog takes,
        /// but not less than 80. A window with no greatest height gives no cap.
        /// </summary>
        /// <param name="windowMaxHeight">The window's <see cref="FrameworkElement.MaxHeight"/>.</param>
        /// <param name="reserve">The height the rest of the dialog takes (title bar, buttons, margins), in DIP.</param>
        /// <returns>The cap, or <see cref="double.PositiveInfinity"/> for none.</returns>
        internal static double CapFor(double windowMaxHeight, double reserve) =>
            double.IsNaN(windowMaxHeight) || double.IsInfinity(windowMaxHeight)
                ? double.PositiveInfinity
                : Math.Max(80.0, windowMaxHeight - Math.Max(0.0, reserve));

        /// <summary>
        /// Gets whether a window grows or shrinks with its content once it is shown (<c>SizeToContent</c> set), which are the
        /// windows <see cref="IsOnProperty"/> keeps inside the work area as their size changes. A window the user resizes (a palette,
        /// an editor) is left where the user puts it.
        /// </summary>
        /// <param name="window">The dialog window.</param>
        /// <returns>True where the window sizes to its content.</returns>
        internal static bool GrowsByContent(Window window) => window.SizeToContent != SizeToContent.Manual;

        private static void OnSourceInitialized(object sender, EventArgs e)
        {
            if (sender is Window window)
            {
                Apply(window);
                window.SizeChanged -= OnSizeChanged;

                if (GrowsByContent(window))
                {
                    window.SizeChanged += OnSizeChanged;
                }
            }
        }

        // A dialog that sizes to its content (rows that appear, a list that grows) is kept inside the work area once it is shown:
        // CenterOwner put it in the middle at the size it had. NOTE: fix3/upd2 adds CentreKeeper, a second SizeChanged keeper in this
        // class (it re-centres over the owner until the user drags); the two are to be unified once both are merged.
        private static void OnSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (sender is Window window && window.IsLoaded)
            {
                KeepInside(window, e.NewSize, CadWindowPlacer.MonitorWorkArea);
            }
        }

        /// <summary>
        /// Moves <paramref name="window"/>, which has changed size, back inside the work area of the monitor it is on now (not its
        /// owner's: a dialog dragged to another monitor stays on that one).
        /// </summary>
        /// <param name="window">The window, loaded.</param>
        /// <param name="size">The window's size now.</param>
        /// <param name="monitorWorkArea">Reads the work area of the monitor a window is on.</param>
        internal static void KeepInside(Window window, Size size, Func<Window, Rect> monitorWorkArea)
        {
            if (double.IsNaN(window.Left) || double.IsNaN(window.Top))
            {
                return;
            }

            Rect? moved = KeepInside(
                new Rect(window.Left, window.Top, size.Width, size.Height),
                monitorWorkArea(window)
            );

            if (moved.HasValue)
            {
                window.Left = moved.Value.Left;
                window.Top = moved.Value.Top;
            }
        }

        private static void OnReserveHeightChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (!(d is FrameworkElement element))
            {
                return;
            }

            double reserve = e.NewValue is double r ? r : 0.0;

            if (reserve <= 0.0)
            {
                BindingOperations.ClearBinding(element, FrameworkElement.MaxHeightProperty);
                return;
            }

            var binding = new Binding(nameof(FrameworkElement.MaxHeight))
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Window), 1),
                Converter = new CapConverter(reserve),
            };
            element.SetBinding(FrameworkElement.MaxHeightProperty, binding);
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

        private sealed class CapConverter : IValueConverter
        {
            private readonly double _reserve;

            internal CapConverter(double reserve)
            {
                _reserve = reserve;
            }

            public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
                CapFor(value is double max ? max : double.PositiveInfinity, _reserve);

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
                throw new NotSupportedException();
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
