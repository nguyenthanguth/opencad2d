using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The file tabs over the canvas: a click shows a drawing, the cross or the middle button closes it, + makes a new one, the
    /// right button gives the menu, a drag changes the order, » lists every drawing while some tabs do not fit, and resting on a
    /// tab shows its path and pictures of its spaces. It never takes the keyboard.
    /// </summary>
    public sealed partial class CadFileTabStrip : UserControl
    {
        private const double DragStart = 4.0;

        private readonly DispatcherTimer _hover = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        private readonly Popup _popup = new Popup
        {
            Placement = PlacementMode.Bottom,
            AllowsTransparency = true,
            StaysOpen = true,
        };
        private FileTabViewModel _pressed;
        private FileTabViewModel _hovered;
        private Point _pressedAt;
        private bool _dragging;
        private Window _window;

        /// <summary>Makes the strip; its data context is the <see cref="MainViewModel"/>.</summary>
        public CadFileTabStrip()
        {
            InitializeComponent();
            Tabs.PreviewMouseDown += OnDown;
            Tabs.MouseMove += OnMove;
            Tabs.PreviewMouseLeftButtonUp += OnUp;
            Tabs.LostMouseCapture += (_, __) => EndDrag();
            Tabs.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnCross));
            Plus.Click += (_, __) => Model?.NewCommand.Execute(null);
            Plus.MouseRightButtonUp += (_, e) => ShowMenu(Model?.TabMenu(null), e);
            More.Click += (_, __) => OpenList();
            MouseRightButtonUp += (_, e) => ShowMenu(Model?.TabMenu(TabOf(e.OriginalSource)), e);
            MouseLeave += (_, __) => LeaveHover();
            _popup.MouseLeave += (_, __) => LeaveHover();
            _hover.Tick += (_, __) => OpenPreview();
            Unloaded += (_, __) => ClosePreview();
        }

        private MainViewModel Model => DataContext as MainViewModel;

        /// <summary>
        /// Where a tab dropped at <paramref name="x"/> lands among the drawings: before the first tab whose middle is past it.
        /// </summary>
        /// <param name="x">The cursor, from the left of the tabs.</param>
        /// <param name="others">The places of the other drawings' tabs, in order.</param>
        /// <returns>The index, 0 before the first.</returns>
        internal static int DropIndex(double x, IReadOnlyList<Rect> others) =>
            others.Count(r => r.Left + r.Width / 2.0 < x);

        /// <summary>The content of the preview of a tab, as the popup shows it; null for Start.</summary>
        internal FrameworkElement PreviewContent(FileTabViewModel tab)
        {
            FileTabPreviewViewModel preview = Model?.TabPreview(tab);

            if (preview == null)
            {
                return null;
            }

            var content = new ContentControl
            {
                Content = preview,
                ContentTemplate = (DataTemplate)Resources["Preview"],
                Focusable = false,
            };
            content.AddHandler(
                ButtonBase.ClickEvent,
                new RoutedEventHandler(
                    (_, e) =>
                    {
                        if ((e.OriginalSource as FrameworkElement)?.DataContext is FileTabSpaceViewModel space)
                        {
                            ClosePreview();
                            Model.ActivateTabSpace(tab, space.Name);
                        }
                    }
                )
            );
            return content;
        }

        private static FileTabViewModel TabOf(object source)
        {
            for (var element = source as DependencyObject; element != null; element = Above(element))
            {
                if ((element as FrameworkElement)?.DataContext is FileTabViewModel tab)
                {
                    return tab;
                }
            }

            return null;
        }

        private static DependencyObject Above(DependencyObject element) =>
            element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);

        private static bool IsCross(object source)
        {
            for (var element = source as DependencyObject; element != null; element = Above(element))
            {
                if (element is Button button && (button.Tag as string) == "FileTabCross")
                {
                    return true;
                }
            }

            return false;
        }

        private void OnDown(object sender, MouseButtonEventArgs e)
        {
            FileTabViewModel tab = TabOf(e.OriginalSource);
            ClosePreview();

            if (tab == null || Model == null)
            {
                return;
            }

            if (e.ChangedButton == MouseButton.Middle)
            {
                Model.CloseTab(tab);
                e.Handled = true;
            }
            else if (e.ChangedButton == MouseButton.Left && !IsCross(e.OriginalSource))
            {
                _pressed = tab;
                _pressedAt = e.GetPosition(Tabs);
                Model.ActivateTab(tab);
            }
        }

        private void OnCross(object sender, RoutedEventArgs e)
        {
            FileTabViewModel tab = TabOf(e.OriginalSource);

            if (tab != null)
            {
                Model?.CloseTab(tab);
            }
        }

        private void OnMove(object sender, MouseEventArgs e)
        {
            if (_pressed == null || _pressed.IsStart || e.LeftButton != MouseButtonState.Pressed)
            {
                _pressed = null;
                Rest(TabOf(e.OriginalSource));
                return;
            }

            Point at = e.GetPosition(Tabs);

            if (!_dragging && Math.Abs(at.X - _pressedAt.X) <= DragStart)
            {
                return;
            }

            if (!_dragging)
            {
                _dragging = Tabs.CaptureMouse();
                _window = Window.GetWindow(this);

                if (_window != null)
                {
                    _window.PreviewKeyDown += OnDragKey;
                }
            }

            DrawDrag(_pressed, at.X);
        }

        /// <summary>The lifted tab at the cursor, its place at 40 per cent, and the 2 px bar where it lands.</summary>
        internal void DrawDrag(FileTabViewModel tab, double x)
        {
            Overlay.Children.Clear();

            if (!(Tabs.ItemContainerGenerator.ContainerFromItem(tab) is FrameworkElement own))
            {
                return;
            }

            own.Opacity = 0.4;
            List<Rect> others = OtherPlaces(tab).Shown;
            int at = DropIndex(x, others);
            double bar =
                others.Count == 0 ? own.TranslatePoint(new Point(), Tabs).X
                : at < others.Count ? others[at].Left - 1.0
                : others[others.Count - 1].Right + 1.0;
            var mark = new Rectangle
            {
                Width = 2.0,
                Height = 25.0,
                Fill = (Brush)FindResource("GhAccent"),
            };
            Canvas.SetLeft(mark, bar - 1.0);
            Canvas.SetTop(mark, 2.0);
            var lifted = new Border
            {
                Padding = new Thickness(12, 4, 12, 4),
                Background = (Brush)FindResource("GhHeader"),
                Child = new TextBlock
                {
                    Text = tab.Label,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)FindResource("GhText"),
                },
            };
            Canvas.SetLeft(lifted, Math.Max(0.0, x - 40.0));
            Canvas.SetTop(lifted, 12.0);
            Overlay.Children.Add(mark);
            Overlay.Children.Add(lifted);
        }

        // The places of the other drawings' tabs that are shown, and how many of the others are scrolled out before them; a
        // tab not shown is arranged far to the left, whichever side of those shown it is on.
        private (int Before, List<Rect> Shown) OtherPlaces(FileTabViewModel dragged)
        {
            int before = 0;
            var shown = new List<Rect>();

            foreach (FileTabViewModel tab in Tabs.Items.Cast<FileTabViewModel>())
            {
                if (
                    tab.IsStart
                    || tab == dragged
                    || !(Tabs.ItemContainerGenerator.ContainerFromItem(tab) is FrameworkElement own)
                )
                {
                    continue;
                }

                var place = new Rect(own.TranslatePoint(new Point(), Tabs), own.RenderSize);

                if (place.Left >= -1000.0)
                {
                    shown.Add(place);
                }
                else if (shown.Count == 0)
                {
                    before++;
                }
            }

            return (before, shown);
        }

        private void OnUp(object sender, MouseButtonEventArgs e)
        {
            FileTabViewModel tab = _pressed;
            bool dropped = _dragging;
            double x = e.GetPosition(Tabs).X;
            int index = 0;

            if (dropped)
            {
                index = DropPlace(tab, x);
            }

            EndDrag();

            if (dropped)
            {
                Model?.MoveTab(tab, index);
            }
        }

        /// <summary>The place among the drawings a tab dropped at <paramref name="x"/> takes.</summary>
        internal int DropPlace(FileTabViewModel tab, double x)
        {
            // Among the drawings shown; those scrolled out before them stay before. With no other shown it keeps its place.
            (int before, List<Rect> shown) = OtherPlaces(tab);
            return shown.Count == 0
                ? Model.FileTabs.Where(t => !t.IsStart).ToList().IndexOf(tab)
                : before + DropIndex(x, shown);
        }

        private void OnDragKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                EndDrag();
                e.Handled = true;
            }
        }

        private void EndDrag()
        {
            if (_pressed != null && Tabs.ItemContainerGenerator.ContainerFromItem(_pressed) is FrameworkElement own)
            {
                own.Opacity = 1.0;
            }

            _pressed = null;
            Overlay.Children.Clear();

            if (_window != null)
            {
                _window.PreviewKeyDown -= OnDragKey;
                _window = null;
            }

            if (_dragging)
            {
                _dragging = false;
                Tabs.ReleaseMouseCapture();
            }
        }

        private void Rest(FileTabViewModel tab)
        {
            if (tab == _hovered)
            {
                return;
            }

            ClosePreview();
            _hovered = tab;

            if (tab != null && !tab.IsStart)
            {
                _hover.Start();
            }
        }

        private void OpenPreview()
        {
            _hover.Stop();

            if (_hovered == null || !(Tabs.ItemContainerGenerator.ContainerFromItem(_hovered) is FrameworkElement own))
            {
                return;
            }

            _popup.Child = PreviewContent(_hovered);
            _popup.PlacementTarget = own;
            _popup.IsOpen = _popup.Child != null;
        }

        private void LeaveHover()
        {
            // The cursor on its way from the tab to the pictures is over neither for a moment.
            Dispatcher.BeginInvoke(
                new Action(() =>
                {
                    if (!IsMouseOver && !_popup.IsMouseOver)
                    {
                        ClosePreview();
                    }
                }),
                DispatcherPriority.Input
            );
        }

        private void ClosePreview()
        {
            _hover.Stop();
            _hovered = null;
            _popup.IsOpen = false;
            _popup.Child = null;
        }

        private void OpenList()
        {
            if (Model == null)
            {
                return;
            }

            ContextMenu menu = CadMenus.Make(Model.TabListMenu());
            menu.PlacementTarget = More;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        private void ShowMenu(IReadOnlyList<CadMenuItemViewModel> items, MouseButtonEventArgs e)
        {
            e.Handled = true;

            if (items == null)
            {
                return;
            }

            ClosePreview();
            CadMenus.Make(items).IsOpen = true;
        }
    }
}
