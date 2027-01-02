using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    // The panes and tray items a tool of OpenCAD2D.Mgd puts on the status bar, in the bar's own look: the panes before the
    // app's controls, the tray items after them, a tray item's bubble above it.
    public partial class CadWorkspace
    {
        private const double UnboundedPaneWidth = 300;

        private StackPanel _toolPanes;
        private StackPanel _toolTray;
        private readonly List<(object Source, Popup Popup, Action<int> Closed)> _bubbles =
            new List<(object, Popup, Action<int>)>();

        /// <summary>Gets or sets what opens a bubble; a test puts its own, so that no window is made.</summary>
        internal Action<Popup> OpenBubble { get; set; } = popup => popup.IsOpen = true;

        /// <summary>Gets or sets what opens the page of a bubble's link; a test puts its own.</summary>
        internal Action<string> OpenLink { get; set; } =
            address => Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });

        /// <summary>Makes this workspace's status bar the one the tools' panes, tray items and bubbles are shown on.</summary>
        internal void AttachToolStatus()
        {
            CadCodeHost.StatusChanged = () => OnWindowThread(RefreshToolStatus);
            CadCodeHost.ShowBubble = bubble =>
            {
                if (Dispatcher.CheckAccess())
                {
                    return Bubble(bubble);
                }

                // Not waited for: a thread of the tool that the window's waits for would never be let on.
                Dispatcher.BeginInvoke(
                    new Action(() =>
                    {
                        if (!Bubble(bubble))
                        {
                            bubble.Closed?.Invoke(0);
                        }
                    })
                );
                return true;
            };
            CadCodeHost.CloseBubbles = source => OnWindowThread(() => CloseToolBubbles(source, 3));
            CadCodeHost.StatusOrigin = () =>
                Dispatcher.CheckAccess() ? StatusBarOrigin() : Dispatcher.Invoke(StatusBarOrigin);
            RefreshToolStatus();
        }

        private (int X, int Y) StatusBarOrigin()
        {
            if (PresentationSource.FromVisual(StatusBarGrid) == null)
            {
                return (0, 0);
            }

            Point at = StatusBarGrid.PointToScreen(new Point(0, 0));
            return ((int)at.X, (int)at.Y);
        }

        private void OnWindowThread(Action work)
        {
            // A tool's pane taken away as its plugin ends with the app: the window has gone, and drawing it then ends the
            // process.
            if (Dispatcher.HasShutdownStarted)
            {
                return;
            }

            if (Dispatcher.CheckAccess())
            {
                work();
            }
            else
            {
                Dispatcher.BeginInvoke(work);
            }
        }

        /// <summary>Draws the tools' panes and tray items as they are now.</summary>
        internal void RefreshToolStatus()
        {
            IReadOnlyList<CadStatusItem> items = CadCodeHost.StatusItems?.Invoke() ?? Array.Empty<CadStatusItem>();

            if (_toolPanes == null)
            {
                if (items.Count == 0)
                {
                    return;
                }

                _toolPanes = new StackPanel { Name = "ToolPanes", Orientation = Orientation.Horizontal };
                _toolTray = new StackPanel { Name = "ToolTray", Orientation = Orientation.Horizontal };
                StatusControls.Children.Insert(0, _toolPanes);
                StatusControls.Children.Add(_toolTray);
            }

            _toolPanes.Children.Clear();
            _toolTray.Children.Clear();

            foreach (CadStatusItem item in items)
            {
                (item.IsTray ? _toolTray : _toolPanes).Children.Add(ToolStatusElement(item));
            }

            // A bubble stands over its item as it is drawn now; one of an item that left the bar goes with it.
            foreach (var bubble in _bubbles.ToList())
            {
                Border target = TrayElement(bubble.Source);

                if (target == null)
                {
                    CloseToolBubbles(bubble.Source, 3);
                }
                else
                {
                    bubble.Popup.PlacementTarget = target;
                }
            }

            ScheduleStatusBarOverflowFit();
        }

        private Border TrayElement(object source) =>
            _toolTray?.Children.OfType<Border>().FirstOrDefault(e => e.Tag == source);

        private Border ToolStatusElement(CadStatusItem item)
        {
            // The words are given what the picture leaves of the pane's greatest width, so that long ones end in dots.
            var row = new DockPanel { VerticalAlignment = VerticalAlignment.Center };

            if (item.Icon != null)
            {
                row.Children.Add(
                    new Image
                    {
                        Source = CadMenus.Pictured(item.Icon),
                        Width = 14,
                        Height = 14,
                        Margin = new Thickness(0, 0, item.Text.Length > 0 ? 4 : 0, 0),
                    }
                );
            }

            if (item.Text.Length > 0 || item.Icon == null)
            {
                // A tray item with no picture is a dot, so that it is there to press and to stand a bubble on.
                row.Children.Add(
                    new TextBlock
                    {
                        Text = item.IsTray && item.Text.Length == 0 ? "●" : item.Text,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        Foreground = (Brush)FindResource("GhText"),
                        VerticalAlignment = VerticalAlignment.Center,
                    }
                );
            }

            var element = new Border
            {
                Tag = item.Source,
                Child = row,
                Height = 18,
                Margin = new Thickness(1, 0, 1, 0),
                Padding = new Thickness(item.IsTray ? 2 : 6, 0, item.IsTray ? 2 : 6, 0),
                CornerRadius = new CornerRadius(3),
                BorderThickness = new Thickness(!item.IsTray && item.HasBorder ? 1 : 0),
                BorderBrush = (Brush)FindResource("GhBorder"),
                Background = item.IsPoppedOut
                    ? new SolidColorBrush(Color.FromRgb(0x24, 0x38, 0x4D))
                    : Brushes.Transparent,
                Opacity = item.IsEnabled ? 1.0 : 0.45,
                MinWidth = item.MinimumWidth,
                // A pane with no greatest width of its own stops at 300, so that long words leave the app's buttons on the bar.
                MaxWidth = item.MaximumWidth > 0 ? item.MaximumWidth : UnboundedPaneWidth,
                ToolTip = item.ToolTip.Length > 0 ? item.ToolTip : null,
                VerticalAlignment = VerticalAlignment.Center,
            };

            if (item.IsEnabled && item.Pressed != null)
            {
                element.Cursor = Cursors.Hand;
                element.MouseDown += (sender, e) =>
                {
                    Point at = e.GetPosition(StatusBarGrid);
                    item.Pressed(
                        e.ChangedButton == MouseButton.Left ? 0
                            : e.ChangedButton == MouseButton.Right ? 1
                            : 2,
                        e.ClickCount == 2,
                        (int)at.X,
                        (int)at.Y
                    );
                    e.Handled = true;
                };
            }

            return element;
        }

        // The bubble above its tray item; false where the item is not drawn.
        private bool Bubble(CadStatusBubble bubble)
        {
            RefreshToolStatus();
            Border target = TrayElement(bubble.Source);

            if (target == null)
            {
                return false;
            }

            CloseToolBubbles(bubble.Source, 3);
            var popup = new Popup
            {
                PlacementTarget = target,
                Placement = PlacementMode.Top,
                AllowsTransparency = true,
                StaysOpen = true,
            };
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            var closed = new Action<int>(reason =>
            {
                int at = _bubbles.FindIndex(b => b.Popup == popup);

                if (at < 0)
                {
                    return;
                }

                _bubbles.RemoveAt(at);
                timer.Stop();
                popup.IsOpen = false;
                bubble.Closed?.Invoke(reason);
            });
            timer.Tick += (sender, e) => closed(4);
            popup.Child = BubbleBody(bubble, closed);
            _bubbles.Add((bubble.Source, popup, closed));
            OpenBubble(popup);
            timer.Start();
            return true;
        }

        private Border BubbleBody(CadStatusBubble bubble, Action<int> closed)
        {
            var muted = (Brush)FindResource("GhTextMuted");
            var words = (Brush)FindResource("GhText");
            var body = new StackPanel();
            var head = new DockPanel();
            var cross = new Button
            {
                Name = "BubbleClose",
                Content = "✕",
                Style = (Style)FindResource("GhFlatButton"),
                Foreground = muted,
                Padding = new Thickness(4, 0, 4, 0),
                Focusable = false,
                ToolTip = CadUiLanguage.Show(CadTexts.Get("ui.workspace.tip.close")),
            };
            cross.Click += (sender, e) => closed(3);
            DockPanel.SetDock(cross, Dock.Right);
            head.Children.Add(cross);

            if (bubble.IconType > 0)
            {
                head.Children.Add(
                    new TextBlock
                    {
                        Text =
                            bubble.IconType == 1 ? "ℹ"
                            : bubble.IconType == 2 ? "✖"
                            : "⚠",
                        Foreground = bubble.IconType == 1 ? words : (Brush)FindResource("GhWarn"),
                        Margin = new Thickness(0, 0, 6, 0),
                    }
                );
            }

            head.Children.Add(
                new TextBlock
                {
                    Text = bubble.Title,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = words,
                }
            );
            body.Children.Add(head);
            Line(body, bubble.Text, words);

            if (bubble.HyperText.Length > 0)
            {
                var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(bubble.HyperText));
                link.Click += (sender, e) =>
                {
                    // A page of the web alone: a bubble's link never starts a program or opens a file.
                    if (
                        Uri.TryCreate(bubble.HyperLink, UriKind.Absolute, out Uri address)
                        && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps)
                    )
                    {
                        OpenLink(address.AbsoluteUri);
                    }

                    closed(5);
                };
                body.Children.Add(new TextBlock(link) { Margin = new Thickness(0, 6, 0, 0) });
            }

            Line(body, bubble.Text2, muted);
            return new Border
            {
                Child = body,
                Width = 280,
                Padding = new Thickness(10, 8, 10, 10),
                Margin = new Thickness(0, 0, 0, 6),
                Background = (Brush)FindResource("GhPanel"),
                BorderBrush = (Brush)FindResource("GhBorder"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
            };
        }

        private static void Line(Panel body, string text, Brush ink)
        {
            if (text.Length > 0)
            {
                body.Children.Add(
                    new TextBlock
                    {
                        Text = text,
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = ink,
                        Margin = new Thickness(0, 6, 0, 0),
                    }
                );
            }
        }

        // Every bubble, or those of one item.
        private void CloseToolBubbles(object source, int reason)
        {
            foreach (var bubble in _bubbles.Where(b => source == null || b.Source == source).ToList())
            {
                bubble.Closed(reason);
            }
        }
    }
}
