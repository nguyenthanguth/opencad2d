using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// AutoCAD's Quick Properties panel: a small window near the cursor over the objects selected, shown while
    /// <see cref="MainViewModel.IsQuickPropertiesShown"/> says so, without taking the keyboard from the canvas.
    /// Shows up to 12 rows (scrolling beyond that), and collapses to the first
    /// <see cref="GlobalSettings.QuickPropertiesMinRows"/> rows with a 12-high grip when
    /// <see cref="GlobalSettings.QuickPropertiesCollapse"/> is enabled, unrolling on hover and rolling up 1 s after leave.
    /// </summary>
    public partial class QuickPropertiesWindow : Window
    {
        /// <summary>Row height in DIPs, matching the UicQuickPropsKinds board.</summary>
        internal const double RowHeight = 22.0;

        /// <summary>Maximum visible rows before the list scrolls (12 × 22 = 264 DIPs).</summary>
        internal const int MaxVisibleRows = 12;

        private readonly DispatcherTimer _collapseTimer;
        private IReadOnlyList<PropertyRowViewModel> _displayedRows = Array.Empty<PropertyRowViewModel>();
        private bool _isExpanded;

        /// <summary>Makes the panel over the main view model.</summary>
        /// <param name="model">The main view model, whose <see cref="MainViewModel.QuickPropertyRows"/> it shows.</param>
        public QuickPropertiesWindow(MainViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
            _collapseTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _collapseTimer.Tick += OnCollapseTimerTick;
            Model.PropertyChanged += OnModelPropertyChanged;
            Model.SettingsChanged += OnSettingsChanged;
            RefreshRows();
        }

        /// <summary>Gets the main view model.</summary>
        public MainViewModel Model { get; }

        /// <summary>Gets the panel's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Gets the rows currently shown in the panel (the collapsed subset or the full list).</summary>
        internal IReadOnlyList<PropertyRowViewModel> DisplayedRows => _displayedRows;

        /// <summary>Gets whether the panel is currently collapsed to its first N rows.</summary>
        internal bool IsCollapsed => CanCollapse && !_isExpanded;

        /// <summary>Gets whether the 12-high collapse grip is visible at the bottom of the panel.</summary>
        internal bool IsGripShown => CollapseGrip.Visibility == Visibility.Visible;

        /// <summary>Gets whether the 1 s roll-up delay timer is currently running.</summary>
        internal bool IsCollapseTimerRunning => _collapseTimer.IsEnabled;

        /// <summary>
        /// Optional test seam returning the monitor work area when simulating a visible window without calling
        /// <see cref="Window.Show"/>; null in production, where <see cref="CadWindowPlacer.MonitorWorkArea(Window)"/> is used.
        /// </summary>
        internal Func<Rect?> VisibleWorkArea { get; set; }

        /// <summary>Gets whether the current row count and settings allow collapsing.</summary>
        private bool CanCollapse =>
            Model.Settings.QuickPropertiesCollapse
            && Model.QuickPropertyRows.Count > Model.Settings.QuickPropertiesMinRows;

        /// <summary>Resets the panel to its collapsed state before it is measured and shown (unless the mouse is already over it).</summary>
        internal void ResetCollapse()
        {
            _collapseTimer.Stop();

            if (!Root.IsMouseOver)
            {
                _isExpanded = false;
            }

            RefreshRows();
        }

        /// <summary>Unrolls the panel as when the mouse enters it.</summary>
        internal void OnHoverEnter()
        {
            _collapseTimer.Stop();

            if (!_isExpanded)
            {
                _isExpanded = true;
                RefreshRows();
            }
        }

        /// <summary>Starts the 1 s roll-up delay as when the mouse leaves the panel.</summary>
        internal void OnHoverLeave()
        {
            if (_isExpanded)
            {
                _collapseTimer.Stop();
                _collapseTimer.Start();
            }
        }

        /// <summary>Completes the 1 s roll-up delay, collapsing the panel unless the user is still hovering or editing it.</summary>
        internal void CompleteCollapseDelay()
        {
            _collapseTimer.Stop();

            if (Root.IsMouseOver || Root.IsKeyboardFocusWithin || HasOpenDropDown(Root))
            {
                return;
            }

            if (_isExpanded)
            {
                _isExpanded = false;
                RefreshRows();
            }
        }

        /// <inheritdoc/>
        protected override void OnClosed(EventArgs e)
        {
            _collapseTimer.Stop();
            _collapseTimer.Tick -= OnCollapseTimerTick;
            Model.PropertyChanged -= OnModelPropertyChanged;
            Model.SettingsChanged -= OnSettingsChanged;
            base.OnClosed(e);
        }

        private void OnModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case nameof(MainViewModel.QuickPropertyRows):
                case nameof(MainViewModel.Settings):
                    RefreshRows();
                    break;
                case nameof(MainViewModel.IsQuickPropertiesShown):
                    if (!Model.IsQuickPropertiesShown)
                    {
                        _collapseTimer.Stop();
                        _isExpanded = false;
                    }

                    RefreshRows();
                    break;
            }
        }

        private void OnSettingsChanged(object sender, EventArgs e) => RefreshRows();

        private void RefreshRows()
        {
            IReadOnlyList<PropertyRowViewModel> all = Model.QuickPropertyRows ?? Array.Empty<PropertyRowViewModel>();
            bool collapse = CanCollapse && !_isExpanded;
            IReadOnlyList<PropertyRowViewModel> shown = collapse
                ? all.Take(Model.Settings.QuickPropertiesMinRows).ToList()
                : all;
            _displayedRows = shown;
            RowsList.ItemsSource = shown;
            CollapseGrip.Visibility = collapse ? Visibility.Visible : Visibility.Collapsed;
            ClampVisibleWindow();
        }

        /// <summary>Keeps a visible panel inside the owner's monitor work area using the shared placer helper.</summary>
        private void ClampVisibleWindow()
        {
            Rect workArea;

            if (VisibleWorkArea != null)
            {
                Rect? simulated = VisibleWorkArea();

                if (!simulated.HasValue)
                {
                    return;
                }

                workArea = simulated.Value;
            }
            else
            {
                if (!IsLoaded || !IsVisible || Owner == null)
                {
                    return;
                }

                workArea = CadWindowPlacer.MonitorWorkArea(Owner);
            }

            double width = ActualWidth > 0 ? ActualWidth : Width;
            Root.Measure(new Size(width, double.PositiveInfinity));
            double height = Root.DesiredSize.Height > 0 ? Root.DesiredSize.Height : ActualHeight;
            Point clamped = CadWorkspace.ClampToWorkArea(new Point(Left, Top), new Size(width, height), workArea);
            Left = clamped.X;
            Top = clamped.Y;
        }

        private static bool HasOpenDropDown(DependencyObject root)
        {
            if (root is ComboBox combo && combo.IsDropDownOpen)
            {
                return true;
            }

            int count = VisualTreeHelper.GetChildrenCount(root);

            for (int i = 0; i < count; i++)
            {
                if (HasOpenDropDown(VisualTreeHelper.GetChild(root, i)))
                {
                    return true;
                }
            }

            return false;
        }

        private void OnRootMouseEnter(object sender, MouseEventArgs e) => OnHoverEnter();

        private void OnRootMouseLeave(object sender, MouseEventArgs e) => OnHoverLeave();

        private void OnFocusWithinChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!Root.IsKeyboardFocusWithin && !Root.IsMouseOver && _isExpanded)
            {
                _collapseTimer.Stop();
                _collapseTimer.Start();
            }
        }

        private void OnComboDropDownClosed(object sender, EventArgs e)
        {
            if (!Root.IsMouseOver && !Root.IsKeyboardFocusWithin && _isExpanded)
            {
                _collapseTimer.Stop();
                _collapseTimer.Start();
            }
        }

        private void OnCollapseTimerTick(object sender, EventArgs e) => CompleteCollapseDelay();

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnClose(object sender, RoutedEventArgs e) => Model.CloseQuickProperties();
    }
}
