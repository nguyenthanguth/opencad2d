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
        }

        /// <summary>The Quick Properties panel shown up and right of the cursor, as AutoCAD's QPLOCATION 0 places it, or hidden.</summary>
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
                _quickProperties = new QuickPropertiesWindow(_model) { Owner = owner };
            }

            _quickProperties.ResetCollapse();
            Point cursor = PointToScreen(Mouse.GetPosition(this));
            PresentationSource source = PresentationSource.FromVisual(this);
            Matrix toDip = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            Point at = toDip.Transform(cursor);
            Rect workArea = CadWindowPlacer.MonitorWorkArea(owner);
            double width = _quickProperties.ActualWidth > 0 ? _quickProperties.ActualWidth : _quickProperties.Width;
            _quickProperties.Body.Measure(new Size(width, double.PositiveInfinity));
            double height =
                _quickProperties.Body.DesiredSize.Height > 0
                    ? _quickProperties.Body.DesiredSize.Height
                    : _quickProperties.ActualHeight;
            Point placed = PlaceQuickProperties(at, new Size(width, height), workArea);
            _quickProperties.Left = placed.X;
            _quickProperties.Top = placed.Y;
            _quickProperties.Show();
        }

        /// <summary>
        /// Places the Quick Properties panel up and right of the cursor (+30, -90 DIPs, as AutoCAD's QPLOCATION 0) and
        /// clamps it inside <paramref name="workArea"/> so it never opens off the owner's monitor or under the taskbar.
        /// </summary>
        internal static Point PlaceQuickProperties(Point cursor, Size panel, Rect workArea) =>
            ClampToWorkArea(new Point(cursor.X + 30, cursor.Y - 90), panel, workArea);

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
