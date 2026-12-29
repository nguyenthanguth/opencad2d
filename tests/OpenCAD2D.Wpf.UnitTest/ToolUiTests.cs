using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// What the window shows for a tool of OpenCAD2D.Mgd: its dialogs of colour, linetype and lineweight, its items of the
    /// right-click menu, its panes, tray items and bubbles of the status bar. No window is shown.
    /// </summary>
    public sealed class ToolUiTests
    {
        private static CadDocument Metric() => CadDocument.From(CadTemplate.CreateMetric(), "tool.dxf");

        // Runs the dialog the tool asked for with what a user would do in it, nothing shown.
        private static CadToolPick Ask(
            CadToolPick pick,
            Func<Window, bool> user,
            CadDocument document = null,
            Func<DxfLineWeight, LineweightSettingsViewModel> lineweights = null
        )
        {
            Func<Window, IntPtr, bool?> before = CadToolPickDialog.ShowDialog;
            CadToolPickDialog.ShowDialog = (dialog, owner) => user(dialog);

            try
            {
                CadToolPickDialog.Show(
                    null,
                    pick,
                    document ?? Metric(),
                    lineweights ?? (w => new LineweightSettingsViewModel(w, true, false, 25, 1.0))
                );
                return pick;
            }
            finally
            {
                CadToolPickDialog.ShowDialog = before;
            }
        }

        [Fact]
        public void The_colour_dialog_opens_on_the_tools_colour_and_gives_back_the_one_picked() =>
            TextWindowTextBoxTests.OnSta(() =>
            {
                var start = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3);
                CadToolPick picked = Ask(new CadToolPick(CadToolPickKind.Color) { Color = start }, window =>
                {
                    SelectColorViewModel model = ((SelectColorWindow)window).Model;
                    Assert.Same(start, model.Color);
                    Assert.True(model.OffersByLayerAndByBlock && model.OffersIndexColorTab);
                    model.Color = DxfColor.FromRgb(1, 2, 3);
                    return true;
                });
                Assert.True(picked.Accepted);
                Assert.Equal(1, picked.Color.Red);

                CadToolPick cancelled = Ask(new CadToolPick(CadToolPickKind.Color) { Color = start }, window =>
                {
                    ((SelectColorWindow)window).Model.Color = DxfColor.ByLayer;
                    return false;
                });
                Assert.False(cancelled.Accepted);
                Assert.Same(start, cancelled.Color);
            });

        [Theory]
        [InlineData(true, false, false)]
        [InlineData(false, true, true)]
        public void The_colour_dialog_shows_the_tabs_the_tool_asked_for(bool index, bool trueColor, bool opensOnTrue) =>
            TextWindowTextBoxTests.OnSta(() =>
            {
                var pick = new CadToolPick(CadToolPickKind.Color)
                {
                    Color = DxfColor.FromRgb(9, 9, 9),
                    IndexTab = index,
                    TrueColorTab = trueColor,
                };
                Ask(pick, window =>
                {
                    var dialog = (SelectColorWindow)window;
                    Assert.Equal(opensOnTrue, dialog.Model.IsTrueColorTab);
                    dialog.Body.Measure(new Size(dialog.Width, dialog.Height));
                    dialog.Body.Arrange(new Rect(0, 0, dialog.Width, dialog.Height));
                    Bind(dialog.Body);
                    Assert.Equal(
                        new[] { index, trueColor },
                        Descendants<RadioButton>(dialog.Body)
                            .Where(r => r.Content is "Index Color" or "True Color")
                            .Select(r => r.Visibility == Visibility.Visible)
                    );
                    return false;
                });
            });

        [Fact]
        public void The_linetype_dialog_lists_the_drawings_and_ByLayer_only_where_asked() =>
            TextWindowTextBoxTests.OnSta(() =>
            {
                CadDocument document = Metric();
                var rows = new List<string>();

                foreach (bool offers in new[] { true, false })
                {
                    CadToolPick pick = Ask(
                        new CadToolPick(CadToolPickKind.Linetype) { OffersByLayerAndByBlock = offers },
                        window =>
                        {
                            SelectLinetypeViewModel model = ((SelectLinetypeWindow)window).Model;
                            rows.Add(string.Join(",", model.Rows.Select(r => r.Name)));
                            model.SelectedRow = model.Rows.First(r => r.Name == "Continuous");
                            return true;
                        },
                        document
                    );
                    Assert.True(pick.Accepted);
                    Assert.Equal("Continuous", pick.Linetype);
                }

                Assert.Equal(new[] { "BYLAYER,BYBLOCK,Continuous", "Continuous" }, rows);
            });

        [Fact]
        public void The_lineweight_dialog_is_the_list_alone() =>
            TextWindowTextBoxTests.OnSta(() =>
            {
                foreach (bool offers in new[] { true, false })
                {
                    CadToolPick pick = Ask(
                        new CadToolPick(CadToolPickKind.Lineweight)
                        {
                            OffersByLayerAndByBlock = offers,
                            Lineweight = (DxfLineWeight)50,
                        },
                        window =>
                        {
                            var dialog = (LineweightSettingsWindow)window;
                            Assert.Equal("Lineweight", dialog.Title);
                            Assert.Equal((DxfLineWeight)50, dialog.Model.Selected.Weight);
                            Assert.Equal(offers ? 27 : 25, dialog.Model.Items.Count);
                            dialog.Body.Measure(new Size(dialog.Width, dialog.Height));
                            dialog.Body.Arrange(new Rect(0, 0, dialog.Width, dialog.Height));
                            Bind(dialog.Body);
                            // None of the window's own settings is drawn.
                            Assert.DoesNotContain(Descendants<CheckBox>(dialog.Body), c => c.IsVisibleIn(dialog.Body));
                            dialog.Model.Selected = dialog.Model.Items.First(i => (int)i.Weight == 100);
                            return true;
                        }
                    );
                    Assert.Equal((DxfLineWeight)100, pick.Lineweight);
                }
            });

        [Fact]
        public void The_tools_items_stand_before_Options_and_with_the_objects_own() =>
            TextWindowTextBoxTests.OnSta(() =>
            {
                var asked = new List<int>();
                int ran = 0;
                var before = CadCodeHost.CanvasMenu;
                CadCodeHost.CanvasMenu = (document, handles) =>
                {
                    asked.Add(handles.Count);
                    return new[]
                    {
                        new CadToolMenuItem
                        {
                            Text = "Tool item",
                            IsChecked = true,
                            Run = () => ran++,
                        },
                        new CadToolMenuItem { IsSeparator = true },
                        new CadToolMenuItem
                        {
                            Text = "More",
                            Items = new[]
                            {
                                new CadToolMenuItem { Text = "Sub", IsEnabled = false },
                            },
                        },
                    };
                };

                try
                {
                    var model = new MainViewModel();
                    model.OpenDocument(Metric());
                    List<CadMenuItemViewModel> menu = model.CanvasMenu().ToList();
                    int at = menu.FindIndex(i => i.Header == "Tool item");
                    Assert.True(at > 0 && at < menu.FindIndex(i => i.Header == "Options..."));
                    Assert.True(menu[at].IsCheckable && menu[at].IsChecked);
                    Assert.Equal("Sub", menu.Single(i => i.Header == "More").Items.Single().Header);
                    menu[at].Command.Execute(null);
                    Assert.Equal(1, ran);

                    var line = new DxfLine(
                        new GeometryHelper.Geometry.GeoPoint3(0, 0, 0),
                        new GeometryHelper.Geometry.GeoPoint3(1, 0, 0)
                    );
                    model.Document.Database.ModelSpace.AppendEntity(line);
                    model.Document.Selection.Set(new[] { line.Handle });
                    menu = model.CanvasMenu().ToList();
                    Assert.True(
                        menu.FindIndex(i => i.Header == "Tool item") < menu.FindIndex(i => i.Header == "Erase")
                    );
                    Assert.Equal(new[] { 0, 1 }, asked);
                }
                finally
                {
                    CadCodeHost.CanvasMenu = before;
                }
            });

        [Fact]
        public void A_tools_panes_and_tray_items_stand_on_the_status_bar_and_are_pressed() =>
            TextWindowTextBoxTests.OnSta(() =>
            {
                using var folder = new TestFolder();
                _ = PackUriHelper.UriSchemePack;
                var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                model.OpenDocument(Metric());
                var workspace = new CadWorkspace { DataContext = model };
                var items = new List<CadStatusItem>();
                var pressed = new List<string>();
                var opened = new List<Popup>();
                var reasons = new List<int>();
                var links = new List<string>();
                var before = CadCodeHost.StatusItems;

                try
                {
                    CadCodeHost.StatusItems = () => items;
                    workspace.OpenBubble = opened.Add;
                    workspace.OpenLink = links.Add;
                    workspace.AttachToolStatus();

                    var source = new object();
                    items.Add(
                        new CadStatusItem
                        {
                            Text = "Grid A",
                            ToolTip = "The grid",
                            MinimumWidth = 90,
                            Pressed = (b, twice, x, y) => pressed.Add($"{b} {twice}"),
                        }
                    );
                    items.Add(
                        new CadStatusItem
                        {
                            Text = "Off",
                            IsEnabled = false,
                            Pressed = (b, t, x, y) => { },
                        }
                    );
                    items.Add(new CadStatusItem { IsTray = true, Source = source });
                    CadCodeHost.StatusChanged();
                    Layout(workspace);

                    var controls = (StackPanel)workspace.FindName("StatusControls");
                    var panes = (StackPanel)controls.Children[0];
                    var tray = (StackPanel)controls.Children[controls.Children.Count - 1];
                    Assert.Equal(2, panes.Children.Count);
                    Assert.Single(tray.Children);
                    var first = (Border)panes.Children[0];
                    Assert.Equal("The grid", first.ToolTip);
                    Assert.True(first.ActualWidth >= 90);
                    Assert.True(((Border)panes.Children[1]).Opacity < 1);
                    first.RaiseEvent(
                        new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right)
                        {
                            RoutedEvent = UIElement.MouseDownEvent,
                        }
                    );
                    Assert.Equal(new[] { "1 False" }, pressed);

                    var bubble = new CadStatusBubble
                    {
                        Title = "Done",
                        Text = "12 blocks",
                        HyperText = "report",
                        HyperLink = "file:///c:/windows/notepad.exe",
                        IconType = 1,
                        Source = source,
                        Closed = reasons.Add,
                    };
                    Assert.True(CadCodeHost.ShowBubble(bubble));
                    Popup popup = Assert.Single(opened);
                    Assert.False(popup.IsOpen);
                    Assert.Same(tray.Children[0], popup.PlacementTarget);
                    var body = (FrameworkElement)popup.Child;
                    body.Measure(new Size(400, 400));
                    body.Arrange(new Rect(body.DesiredSize));
                    Assert.Contains(Descendants<TextBlock>(body), t => t.Text == "12 blocks");
                    System.Windows.Documents.Hyperlink link = Descendants<TextBlock>(body)
                        .SelectMany(t => t.Inlines.OfType<System.Windows.Documents.Hyperlink>())
                        .Single();

                    // A link that is no web page starts nothing.
                    link.DoClick();
                    Assert.Empty(links);
                    Assert.Equal(new[] { 5 }, reasons);

                    bubble.HyperLink = "https://example.org/x";
                    Assert.True(CadCodeHost.ShowBubble(bubble));
                    Descendants<TextBlock>((FrameworkElement)opened[1].Child)
                        .SelectMany(t => t.Inlines.OfType<System.Windows.Documents.Hyperlink>())
                        .Single()
                        .DoClick();
                    Assert.Equal(new[] { "https://example.org/x" }, links);

                    Assert.True(CadCodeHost.ShowBubble(bubble));
                    CadCodeHost.CloseBubbles(null);
                    Assert.Equal(new[] { 5, 5, 3 }, reasons);

                    // An item gone from the bar takes its bubble with it, and none shows for it.
                    Assert.True(CadCodeHost.ShowBubble(bubble));
                    items.Clear();
                    CadCodeHost.StatusChanged();
                    Assert.Equal(new[] { 5, 5, 3, 3 }, reasons);
                    Assert.False(CadCodeHost.ShowBubble(bubble));
                    Assert.Empty(panes.Children);
                }
                finally
                {
                    CadCodeHost.StatusItems = before;
                    CadCodeHost.StatusChanged = null;
                    CadCodeHost.ShowBubble = null;
                    CadCodeHost.CloseBubbles = null;
                    CadCodeHost.StatusOrigin = null;
                    workspace.DrawingCanvas.Dispose();
                }
            });

        [Fact]
        public void A_long_pane_is_cut_with_dots_and_a_bubble_stays_over_its_item_as_the_bar_is_drawn_again() =>
            TextWindowTextBoxTests.OnSta(() =>
            {
                using var folder = new TestFolder();
                _ = PackUriHelper.UriSchemePack;
                var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                model.OpenDocument(Metric());
                var workspace = new CadWorkspace { DataContext = model };
                var items = new List<CadStatusItem>();
                var opened = new List<Popup>();
                var before = CadCodeHost.StatusItems;

                try
                {
                    CadCodeHost.StatusItems = () => items;
                    workspace.OpenBubble = opened.Add;
                    workspace.AttachToolStatus();
                    var source = new object();
                    items.Add(new CadStatusItem { Text = new string('w', 200), MaximumWidth = 120 });
                    items.Add(new CadStatusItem { Text = new string('m', 200) });
                    items.Add(new CadStatusItem { IsTray = true, Source = source });
                    CadCodeHost.StatusChanged();
                    Layout(workspace);

                    var controls = (StackPanel)workspace.FindName("StatusControls");
                    Assert.True(((Border)((StackPanel)controls.Children[0]).Children[1]).ActualWidth <= 300);
                    var pane = (Border)((StackPanel)controls.Children[0]).Children[0];
                    TextBlock words = Descendants<TextBlock>(pane).Single();
                    Assert.True(pane.ActualWidth <= 120, "pane " + pane.ActualWidth);
                    Assert.True(words.ActualWidth <= 108, "words " + words.ActualWidth);

                    Assert.True(CadCodeHost.ShowBubble(new CadStatusBubble { Title = "T", Source = source }));
                    CadCodeHost.StatusChanged();
                    var tray = (StackPanel)controls.Children[controls.Children.Count - 1];
                    Assert.Same(tray.Children[0], Assert.Single(opened).PlacementTarget);
                }
                finally
                {
                    CadCodeHost.CloseBubbles?.Invoke(null);
                    CadCodeHost.StatusItems = before;
                    CadCodeHost.StatusChanged = null;
                    CadCodeHost.ShowBubble = null;
                    CadCodeHost.CloseBubbles = null;
                    CadCodeHost.StatusOrigin = null;
                    workspace.DrawingCanvas.Dispose();
                }
            });

        [Fact]
        public void A_tool_dialog_request_is_answered_only_where_the_window_can_show_one() =>
            TextWindowTextBoxTests.OnSta(() =>
            {
                var model = new MainViewModel();
                model.OpenDocument(Metric());
                var pick = new CadToolPick(CadToolPickKind.Lineweight);
                Assert.False(model.Session.Ask("TOOLPICK", model.Session.Document, pick).Handled);

                CadDocument shown = null;
                model.AskToolPick = (asked, document) => shown = document;
                Assert.True(model.Session.Ask("TOOLPICK", model.Session.Document, pick).Handled);
                Assert.Same(model.Document, shown);
            });

        // The bindings of a dialog never shown are applied as the dispatcher comes to them.
        private static void Bind(FrameworkElement element)
        {
            element.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            element.UpdateLayout();
        }

        private static void Layout(FrameworkElement element)
        {
            element.Measure(new Size(1600, 800));
            element.Arrange(new Rect(0, 0, 1600, 800));
            element.UpdateLayout();
        }

        private static IEnumerable<T> Descendants<T>(DependencyObject root)
            where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);

                if (child is T found)
                {
                    yield return found;
                }

                foreach (T under in Descendants<T>(child))
                {
                    yield return under;
                }
            }
        }
    }

    internal static class ToolUiVisibility
    {
        // Whether an element and every one above it up to the root is shown.
        internal static bool IsVisibleIn(this UIElement element, DependencyObject root)
        {
            for (DependencyObject at = element; at != null && at != root; at = VisualTreeHelper.GetParent(at))
            {
                if (at is UIElement ui && ui.Visibility != Visibility.Visible)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
