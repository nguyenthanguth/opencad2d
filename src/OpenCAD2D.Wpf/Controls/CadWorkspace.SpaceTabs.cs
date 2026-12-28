using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    public partial class CadWorkspace
    {
        private const double SpaceTabDragThreshold = 8.0;

        private SpaceTabViewModel _dragSpaceTab;
        private Point _dragSpaceStart;
        private bool _isDraggingSpaceTab;
        private bool _committingSpaceTabRename;

        /// <summary>Moves the single <c>SpaceTabsHost</c> between the inline status bar slot and the 24-high row above it.</summary>
        internal void SyncSpaceTabsPlacement()
        {
            if (SpaceTabsHost == null || SpaceTabsInlineSlot == null || SpaceTabsAboveSlot == null)
            {
                return;
            }

            bool above = _model != null && _model.AreSpaceTabsAbove;
            Panel desired = above ? (Panel)SpaceTabsAboveSlot : SpaceTabsInlineSlot;

            if (ReferenceEquals(SpaceTabsHost.Parent, desired))
            {
                return;
            }

            if (SpaceTabsHost.Parent is Panel previous)
            {
                previous.Children.Remove(SpaceTabsHost);
            }

            desired.Children.Add(SpaceTabsHost);
        }

        /// <summary>
        /// Computes where a layout tab dropped at <paramref name="x"/> (relative to <c>SpaceTabsControl</c>) lands:
        /// returns the layout name to insert before (or null for the end) and the horizontal DIP coordinate of the
        /// 2-wide insertion bar. Never places a tab before Model.
        /// </summary>
        internal bool ComputeSpaceTabDropTarget(double x, out string beforeLayout, out double barX)
        {
            beforeLayout = null;
            barX = 0.0;

            if (_model == null || _spaceTabsPanel == null || _model.SpaceTabs.Count < 2)
            {
                return false;
            }

            int count = Math.Min(_model.SpaceTabs.Count, _spaceTabsPanel.Children.Count);
            double modelRight = 0.0;
            int lastVisibleLayout = -1;
            double lastVisibleRight = 0.0;

            for (int i = 0; i < count; i++)
            {
                if (!_spaceTabsPanel.IsIndexShown(i))
                {
                    continue;
                }

                if (!(_spaceTabsPanel.Children[i] is FrameworkElement child) || child.ActualWidth <= 0.0)
                {
                    continue;
                }

                double left = child.TranslatePoint(new Point(0, 0), SpaceTabsControl).X;
                double right = left + child.ActualWidth;

                if (i == 0)
                {
                    modelRight = right;
                    continue;
                }

                double mid = left + child.ActualWidth * 0.5;

                if (x < mid)
                {
                    beforeLayout = _model.SpaceTabs[i].Name;
                    barX = Math.Max(modelRight, left);
                    return true;
                }

                lastVisibleLayout = i;
                lastVisibleRight = right;
            }

            if (lastVisibleLayout < 0)
            {
                return false;
            }

            beforeLayout =
                lastVisibleLayout + 1 < _model.SpaceTabs.Count ? _model.SpaceTabs[lastVisibleLayout + 1].Name : null;
            barX = Math.Max(modelRight, lastVisibleRight);
            return true;
        }

        private void OnSpaceTabRightUp(object sender, MouseButtonEventArgs e)
        {
            if (_model == null || !(((FrameworkElement)sender).DataContext is SpaceTabViewModel tab) || tab.IsRenaming)
            {
                return;
            }

            ShowMenu(_model.SpaceTabMenu(tab), (UIElement)sender);
            e.Handled = true;
        }

        private void OnSpaceButtonRightUp(object sender, MouseButtonEventArgs e)
        {
            if (_model == null)
            {
                return;
            }

            IReadOnlyList<CadMenuItemViewModel> items = _model.SpaceButtonMenu();

            if (items.Count > 0)
            {
                ShowMenu(items, (UIElement)sender);
                e.Handled = true;
            }
        }

        private void OnSpaceTabPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_model == null || !(((FrameworkElement)sender).DataContext is SpaceTabViewModel tab))
            {
                return;
            }

            if (tab.IsRenaming)
            {
                return;
            }

            if (e.ClickCount == 2)
            {
                if (!tab.IsModel && _model.BeginRenameTab(tab))
                {
                    e.Handled = true;
                }

                return;
            }

            ModifierKeys mods = Keyboard.Modifiers;
            bool ctrl = (mods & ModifierKeys.Control) != 0;
            bool shift = (mods & ModifierKeys.Shift) != 0;

            if (ctrl || shift)
            {
                _model.ClickSpaceTab(tab, ctrl, shift);
                e.Handled = true;
                return;
            }

            if (!tab.IsModel && !_model.IsBlockEditing)
            {
                _dragSpaceTab = tab;
                _dragSpaceStart = e.GetPosition(SpaceTabsControl);
                _isDraggingSpaceTab = false;
            }
        }

        private void OnSpaceTabPreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (_dragSpaceTab == null || _model == null)
            {
                return;
            }

            if (e.LeftButton != MouseButtonState.Pressed)
            {
                ClearSpaceTabDrag();
                return;
            }

            Point pos = e.GetPosition(SpaceTabsControl);

            if (!_isDraggingSpaceTab)
            {
                if (Math.Abs(pos.X - _dragSpaceStart.X) < SpaceTabDragThreshold)
                {
                    return;
                }

                _isDraggingSpaceTab = true;
                ((UIElement)sender).CaptureMouse();
            }

            if (ComputeSpaceTabDropTarget(pos.X, out _, out double barX))
            {
                SpaceTabInsertBar.Margin = new Thickness(Math.Max(0.0, barX - 1.0), 0, 0, 0);
                SpaceTabInsertBar.Visibility = Visibility.Visible;
            }
            else
            {
                SpaceTabInsertBar.Visibility = Visibility.Collapsed;
            }
        }

        private void OnSpaceTabPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_dragSpaceTab == null)
            {
                return;
            }

            SpaceTabViewModel dragged = _dragSpaceTab;
            bool wasDragging = _isDraggingSpaceTab;
            Point pos = e.GetPosition(SpaceTabsControl);
            ClearSpaceTabDrag();

            // A press that became no drag is a click, and the Button's own: it holds the mouse since the press, and a
            // Button that loses it before the release raises no Click.
            if (!wasDragging)
            {
                return;
            }

            var button = (FrameworkElement)sender;
            Point on = e.GetPosition(button);
            button.ReleaseMouseCapture();

            if (_model != null)
            {
                e.Handled = true;

                IReadOnlyList<string> targets = _model.TargetLayoutNames(dragged);
                bool placed = ComputeSpaceTabDropTarget(pos.X, out string beforeLayout, out _);

                // Let go on the tab it was taken from, or where the order stays as it is: nothing is moved, so it was a
                // click of a hand that slid.
                if (
                    new Rect(button.RenderSize).Contains(on)
                    || (placed && targets.Count > 0 && _model.KeepsTabOrder(targets, beforeLayout))
                )
                {
                    _model.ClickSpaceTab(dragged, false, false);
                }
                else if (placed && targets.Count > 0)
                {
                    _model.MoveLayoutTabs(targets, beforeLayout);
                }
            }
        }

        // Esc while a layout tab is dragged lets it go where it was; the release that follows is no click.
        private bool CancelSpaceTabDrag()
        {
            if (!_isDraggingSpaceTab)
            {
                return false;
            }

            ClearSpaceTabDrag();
            (Mouse.Captured as Button)?.ReleaseMouseCapture();
            return true;
        }

        private void OnSpaceTabLostMouseCapture(object sender, MouseEventArgs e)
        {
            if (_isDraggingSpaceTab)
            {
                ClearSpaceTabDrag();
            }
        }

        private void ClearSpaceTabDrag()
        {
            _dragSpaceTab = null;
            _isDraggingSpaceTab = false;

            if (SpaceTabInsertBar != null)
            {
                SpaceTabInsertBar.Visibility = Visibility.Collapsed;
            }
        }

        private void OnSpaceTabRenameVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is TextBox box && e.NewValue is bool visible && visible)
            {
                Dispatcher.BeginInvoke(
                    new Action(() =>
                    {
                        if (box.IsVisible)
                        {
                            box.Focus();
                            box.SelectAll();
                        }
                    }),
                    DispatcherPriority.Input
                );
            }
        }

        private void OnSpaceTabRenameKeyDown(object sender, KeyEventArgs e)
        {
            if (_model == null || !(sender is TextBox box) || !(box.DataContext is SpaceTabViewModel tab))
            {
                return;
            }

            if (e.Key == Key.Enter)
            {
                e.Handled = true;

                if (_committingSpaceTabRename)
                {
                    return;
                }

                _committingSpaceTabRename = true;
                bool ok;

                try
                {
                    ok = _model.CommitRenameTab(tab);
                }
                finally
                {
                    _committingSpaceTabRename = false;
                }

                if (ok)
                {
                    QueueCanvasFocus(true);
                }
                else
                {
                    box.Focus();
                    box.SelectAll();
                }
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                _model.CancelRenameTab(tab);
                QueueCanvasFocus(true);
            }
        }

        private void OnSpaceTabRenameLostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (
                _committingSpaceTabRename
                || _model == null
                || !(sender is TextBox box)
                || !(box.DataContext is SpaceTabViewModel tab)
                || !tab.IsRenaming
            )
            {
                return;
            }

            string trimmed = (tab.EditName ?? string.Empty).Trim();

            if (string.Equals(trimmed, tab.Name, StringComparison.Ordinal))
            {
                _model.CancelRenameTab(tab);
                return;
            }

            _committingSpaceTabRename = true;

            try
            {
                _model.CommitRenameTab(tab);
            }
            finally
            {
                _committingSpaceTabRename = false;
            }
        }
    }
}
