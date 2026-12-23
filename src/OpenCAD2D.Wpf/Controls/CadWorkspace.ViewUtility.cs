using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Batch 4 of acad.pgp in the workspace: the Viewports, Object Selection Filters and QuickCalc windows, the tiles of model
    /// space laid out round the canvas, and the Quick Properties panel near the cursor.
    /// </summary>
    public partial class CadWorkspace
    {
        private QuickPropertiesWindow _quickProperties;
        private Point? _quickPropertiesStaticPosition;
        private bool _placingQuickProperties;

        /// <summary>Gives the view model the windows of batch 4, and follows its tiles and its Quick Properties panel.</summary>
        private void AttachViewUtility()
        {
            MainViewModel model = _model;
            model.ShowViewports = dialog => ViewportsWindow.Show(Window.GetWindow(this), dialog);
            model.ShowSelectionFilters = dialog => SelectionFiltersWindow.Show(Window.GetWindow(this), dialog);
            model.ShowQuickCalc = palette => QuickCalcWindow.ShowPalette(Window.GetWindow(this), model, palette);
            model.CloseQuickCalc = QuickCalcWindow.ClosePalette;

            // Round 2: Rename, Lineweight Settings, Check Spelling and Boundary Creation.
            model.ShowRename = dialog => RenameWindow.Show(Window.GetWindow(this), dialog);
            model.ShowLineweightSettings = dialog => LineweightSettingsWindow.Show(Window.GetWindow(this), dialog);
            model.ShowCheckSpelling = dialog => CheckSpellingWindow.Show(Window.GetWindow(this), dialog);
            model.ShowBoundaryCreation = dialog => BoundaryCreationWindow.Show(Window.GetWindow(this), dialog);
            TilesView.Attach(model, CanvasView.Options);
            TilesView.AttachHotGrips(() => CanvasView.HotGrips);
            model.TilesChanged += OnTilesChanged;
            model.PropertyChanged += OnViewUtilityChanged;

            // The view is the workspace's own, and one handler serves every model it has had.
            TilesView.SizeChanged -= OnTilesSizeChanged;
            TilesView.SizeChanged += OnTilesSizeChanged;

            // The canvas's highlight is the selection: the other tiles show it too, with its grips.
            CanvasView.HighlightChanged -= OnHighlightChanged;
            CanvasView.HighlightChanged += OnHighlightChanged;
            LayOutTiles();
        }

        private void OnHighlightChanged(object sender, EventArgs e)
        {
            if (_model?.ModelTiles?.IsTiled == true)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(TilesView.RefreshIfChanged));
            }
        }

        /// <summary>Lets go of the subscriptions <see cref="AttachViewUtility"/> made on a view model the workspace leaves.</summary>
        private void DetachViewUtility(MainViewModel model)
        {
            model.TilesChanged -= OnTilesChanged;
            model.PropertyChanged -= OnViewUtilityChanged;
            TilesView.Attach(null, null);

            if (_quickProperties != null)
            {
                QuickPropertiesWindow existing = _quickProperties;
                _quickProperties = null;
                existing.Close();
            }
        }

        private void OnTilesChanged(object sender, EventArgs e) => LayOutTiles();

        private void OnTilesSizeChanged(object sender, SizeChangedEventArgs e) => LayOutTiles();

        private void OnViewUtilityChanged(object sender, PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case nameof(MainViewModel.Document):
                case nameof(MainViewModel.Space):
                    LayOutTiles();
                    break;
                case nameof(MainViewModel.Revision):
                    // The other tiles show the drawing too: drawn again once the canvas has, where what they show changed.
                    if (_model?.ModelTiles?.IsTiled == true)
                    {
                        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(TilesView.RefreshIfChanged));
                    }

                    break;
                case nameof(MainViewModel.IsQuickPropertiesShown):
                    ShowQuickProperties(_model.IsQuickPropertiesShown);
                    break;
            }
        }

        /// <summary>The canvas laid over the current tile, the other tiles drawn behind it; the whole area where model space is one tile.</summary>
        private void LayOutTiles()
        {
            Rect place = TilesView.CurrentPlace;
            ActiveTile.Margin =
                place.IsEmpty || TilesView.ActualWidth <= 0
                    ? new Thickness(0)
                    : new Thickness(
                        place.Left,
                        place.Top,
                        Math.Max(0, TilesView.ActualWidth - place.Right),
                        Math.Max(0, TilesView.ActualHeight - place.Bottom)
                    );
            TilesView.Refresh();
            PlaceCommandBar();
        }

        /// <summary>The Quick Properties panel shown by cursor quadrant and distance (QPLOCATION 0) or at its static location (QPLOCATION 1), clamped to the monitor work area, or hidden.</summary>
        private void ShowQuickProperties(bool shown)
        {
            Window owner = Window.GetWindow(this);

            if (!shown || owner == null)
            {
                _quickProperties?.Hide();
                return;
            }

            if (_quickProperties == null)
            {
                TrackQuickProperties(new QuickPropertiesWindow(_model) { Owner = owner });
            }

            _quickProperties.ResetCollapse();
            Point at = CadWindowPlacer.PointToScreenDip(this, Mouse.GetPosition(this));
            Rect workArea = CadWindowPlacer.MonitorWorkArea(owner);
            double width = _quickProperties.ActualWidth > 0 ? _quickProperties.ActualWidth : _quickProperties.Width;
            _quickProperties.Body.Measure(new Size(width, double.PositiveInfinity));
            double height =
                _quickProperties.Body.DesiredSize.Height > 0
                    ? _quickProperties.Body.DesiredSize.Height
                    : _quickProperties.ActualHeight;
            GlobalSettings settings = _model.Settings;
            Point placed = PlacePopup(
                at,
                new Size(width, height),
                workArea,
                settings.QuickPropertiesQuadrant,
                settings.QuickPropertiesDistance,
                _model.QuickPropertiesLocation != 0,
                _quickPropertiesStaticPosition
            );
            _quickPropertiesStaticPosition = placed;
            _placingQuickProperties = true;
            try
            {
                _quickProperties.Left = placed.X;
                _quickProperties.Top = placed.Y;
                _quickProperties.Show();
            }
            finally
            {
                _placingQuickProperties = false;
            }
        }

        /// <summary>Caches a Quick Properties window and clears the reference if the user closes it (for example via Alt+F4).</summary>
        internal void TrackQuickProperties(QuickPropertiesWindow window)
        {
            _quickProperties = window;
            window.LocationChanged += (s, e) =>
            {
                if (!_placingQuickProperties && ReferenceEquals(_quickProperties, s) && window.IsVisible)
                {
                    _quickPropertiesStaticPosition = new Point(window.Left, window.Top);
                }
            };
            window.Closed += (s, e) =>
            {
                if (ReferenceEquals(_quickProperties, s))
                {
                    _quickProperties = null;
                }
            };
        }

        /// <summary>
        /// Places a cursor-relative or static floating popup (Quick Properties or Selection Cycling list) in the chosen
        /// quadrant at <paramref name="distance"/> DIPs from <paramref name="cursor"/>, or at
        /// <paramref name="staticPosition"/> when static, and clamps it inside <paramref name="workArea"/>.
        /// </summary>
        internal static Point PlacePopup(
            Point cursor,
            Size panel,
            Rect workArea,
            string quadrant,
            int distance,
            bool isStatic,
            Point? staticPosition
        )
        {
            if (isStatic && staticPosition.HasValue)
            {
                return ClampToWorkArea(staticPosition.Value, panel, workArea);
            }

            Point topLeft;

            if (string.Equals(quadrant, "Top-Left", StringComparison.OrdinalIgnoreCase))
            {
                topLeft = new Point(cursor.X - distance - panel.Width, cursor.Y - distance - panel.Height);
            }
            else if (string.Equals(quadrant, "Bottom-Right", StringComparison.OrdinalIgnoreCase))
            {
                topLeft = new Point(cursor.X + distance, cursor.Y + distance);
            }
            else if (string.Equals(quadrant, "Bottom-Left", StringComparison.OrdinalIgnoreCase))
            {
                topLeft = new Point(cursor.X - distance - panel.Width, cursor.Y + distance);
            }
            else
            {
                topLeft = new Point(cursor.X + distance, cursor.Y - distance - panel.Height);
            }

            return ClampToWorkArea(topLeft, panel, workArea);
        }

        /// <summary>Clamps a panel's top-left corner inside <paramref name="workArea"/> without flipping when smaller than the panel.</summary>
        internal static Point ClampToWorkArea(Point topLeft, Size panel, Rect workArea)
        {
            double maxLeft = workArea.Right - panel.Width;
            double maxTop = workArea.Bottom - panel.Height;
            double left =
                maxLeft < workArea.Left ? workArea.Left : Math.Max(workArea.Left, Math.Min(topLeft.X, maxLeft));
            double top = maxTop < workArea.Top ? workArea.Top : Math.Max(workArea.Top, Math.Min(topLeft.Y, maxTop));
            return new Point(left, top);
        }
    }
}
