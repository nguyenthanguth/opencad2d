using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Start screen scroll and layout (U56-05, design UicStartScroll): at 1 280 by 688 with 9 recent files, Open stays
    /// visible at the top and the Recent Documents list scrolls; at 1 920 by 1 050 there is no scroll and the block is
    /// vertically centred; at 960 by 600 and very short heights Open stays reachable, compact margins apply, buttons wrap
    /// when narrow, and the outer ScrollViewer takes over once the list reaches its minimum height of 84.
    /// </summary>
    public sealed class StartScreenScrollTests
    {
        private static MainViewModel ModelWithNineRecent(TestFolder folder)
        {
            var model = new MainViewModel { SettingsPath = System.IO.Path.Combine(folder.FullPath, "settings.json") };
            GlobalSettings settings = model.Settings.Clone();
            DateTime opened = new DateTime(2026, 12, 5, 9, 0, 0, DateTimeKind.Utc);

            for (int i = 1; i <= 9; i++)
            {
                settings.NoteFileOpened(
                    System.IO.Path.Combine(folder.FullPath, "plan-level" + i + ".dxf"),
                    opened.AddMinutes(i)
                );
            }

            model.ApplySettings(settings);
            Assert.Equal(9, model.RecentDocuments.Count);
            return model;
        }

        private static void OnWorkspace(
            double width,
            double height,
            Action<MainViewModel, CadWorkspace, FrameworkElement> check
        )
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    _ = PackUriHelper.UriSchemePack;

                    using (var folder = new TestFolder())
                    {
                        MainViewModel model = ModelWithNineRecent(folder);
                        var workspace = new CadWorkspace { DataContext = model };

                        try
                        {
                            Layout(workspace, width, height);
                            var cell = (FrameworkElement)VisualTreeHelper.GetParent(workspace.DrawingCanvas);
                            check(model, workspace, cell);
                        }
                        finally
                        {
                            workspace.DrawingCanvas.Dispose();
                        }
                    }
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            if (failure != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }

        private static void Layout(CadWorkspace workspace, double width, double height)
        {
            workspace.Measure(new Size(width, height));
            workspace.Arrange(new Rect(0, 0, width, height));
            workspace.UpdateLayout();
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
        {
            int count = VisualTreeHelper.GetChildrenCount(root);

            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                yield return child;

                foreach (DependencyObject below in Descendants(child))
                {
                    yield return below;
                }
            }
        }

        private static Button OpenButton(CadWorkspace workspace) =>
            Descendants(workspace).OfType<Button>().Single(b => "Open…  ·  Ctrl+O".Equals(b.Content));

        private static ScrollViewer RecentScroll(CadWorkspace workspace) =>
            (ScrollViewer)workspace.FindName("RecentDocumentsScroll");

        private static ScrollViewer OuterScroll(CadWorkspace workspace) =>
            (ScrollViewer)workspace.FindName("StartScreenScroll");

        [Fact]
        public void At1280By688WithNineRecentFiles_OpenStaysVisibleAndRecentListScrolls_InListAndLargeViews()
        {
            OnWorkspace(1280, 688, (model, workspace, cell) =>
            {
                Button open = OpenButton(workspace);
                TextBlock title = Descendants(workspace).OfType<TextBlock>().First(t => t.Text == workspace.AppName);
                Assert.Equal(24.0, title.TranslatePoint(new Point(0, 0), cell).Y, 1);

                Point openAt = open.TranslatePoint(new Point(0, 0), cell);
                Assert.True(openAt.Y >= 0.0, "Open top was clipped at " + openAt.Y + ".");
                Assert.True(
                    openAt.Y + open.ActualHeight <= cell.ActualHeight + 0.5,
                    "Open bottom fell past the canvas cell."
                );

                ScrollViewer recent = RecentScroll(workspace);
                Assert.NotNull(recent);
                Assert.True(recent.ScrollableHeight > 0.0, "Recent list should scroll at 1280x688.");

                ScrollViewer outer = OuterScroll(workspace);
                Assert.NotNull(outer);
                Assert.Equal(0.0, outer.ScrollableHeight, 1);

                // Large images view also keeps Open visible and scrolls inside the Recent box.
                model.ShowRecentLargeCommand.Execute(null);
                Layout(workspace, 1280, 688);

                openAt = open.TranslatePoint(new Point(0, 0), cell);
                Assert.True(openAt.Y >= 0.0, "Open top was clipped in large view at " + openAt.Y + ".");
                Assert.True(recent.ScrollableHeight > 0.0, "Recent large view should scroll at 1280x688.");
                Assert.Equal(0.0, outer.ScrollableHeight, 1);
            });
        }

        [Fact]
        public void At1920By1050WithNineRecentFiles_NoScrollOccursAndTheBlockIsVerticallyCentred()
        {
            OnWorkspace(1920, 1050, (model, workspace, cell) =>
            {
                ScrollViewer recent = RecentScroll(workspace);
                ScrollViewer outer = OuterScroll(workspace);
                Assert.NotNull(recent);
                Assert.NotNull(outer);
                Assert.Equal(0.0, recent.ScrollableHeight, 1);
                Assert.Equal(0.0, outer.ScrollableHeight, 1);

                TextBlock title = Descendants(workspace).OfType<TextBlock>().First(t => t.Text == workspace.AppName);
                var recentBorder = (FrameworkElement)workspace.FindName("RecentDocumentsBox");
                Assert.NotNull(recentBorder);

                double topMargin = title.TranslatePoint(new Point(0, 0), cell).Y;
                double bottomEdge = recentBorder.TranslatePoint(new Point(0, 0), cell).Y + recentBorder.ActualHeight;
                double bottomMargin = cell.ActualHeight - bottomEdge;

                Assert.True(topMargin > 0.0, "Expected positive top margin at 1920x1050.");
                Assert.InRange(Math.Abs(topMargin - bottomMargin), 0.0, 1.5);
            });
        }

        [Fact]
        public void At960By600AndVeryShortCanvas_OpenStaysVisible_ListKeepsMinHeight84_AndOuterScrollTakesOver()
        {
            OnWorkspace(960, 600, (model, workspace, cell) =>
            {
                Button open = OpenButton(workspace);
                TextBlock title = Descendants(workspace).OfType<TextBlock>().First(t => t.Text == workspace.AppName);
                Assert.Equal(16.0, title.TranslatePoint(new Point(0, 0), cell).Y, 1);

                Point openAt = open.TranslatePoint(new Point(0, 0), cell);
                Assert.True(openAt.Y >= 0.0, "Open top was clipped at 960x600: " + openAt.Y + ".");
                Assert.True(openAt.Y + open.ActualHeight <= cell.ActualHeight + 0.5);

                ScrollViewer recent = RecentScroll(workspace);
                Assert.NotNull(recent);
                Assert.True(recent.ActualHeight >= 84.0 - 0.5, "Recent list height was " + recent.ActualHeight);

                // Below ~260 canvas height (960x450 workspace leaves a ~165-high canvas cell), the recent list
                // stays at MinHeight 84 and the outer ScrollViewer takes over while Open stays reachable at top.
                Layout(workspace, 960, 450);

                openAt = open.TranslatePoint(new Point(0, 0), cell);
                Assert.True(openAt.Y >= 0.0, "Open top was clipped on a very short canvas: " + openAt.Y + ".");
                Assert.True(
                    openAt.Y + open.ActualHeight <= cell.ActualHeight + 0.5,
                    "Open bottom fell past the short canvas cell."
                );
                Assert.True(
                    recent.ActualHeight >= 84.0 - 0.5,
                    "Recent list fell below MinHeight 84: " + recent.ActualHeight
                );
                ScrollViewer outer = OuterScroll(workspace);
                Assert.NotNull(outer);
                Assert.True(outer.ScrollableHeight > 0.0, "Outer ScrollViewer should take over on short canvas.");
            });
        }

        [Fact]
        public void OnANarrowCanvas_StartScreenButtonsWrapInsideTheCanvasWidth()
        {
            OnWorkspace(800, 600, (model, workspace, cell) =>
            {
                Button open = OpenButton(workspace);
                Button fromTemplate = Descendants(workspace)
                    .OfType<Button>()
                    .Single(b => "New from template  ·  Ctrl+Shift+N".Equals(b.Content));

                Assert.IsType<WrapPanel>(VisualTreeHelper.GetParent(open));
                Point openAt = open.TranslatePoint(new Point(0, 0), cell);
                Point templateAt = fromTemplate.TranslatePoint(new Point(0, 0), cell);
                Assert.True(
                    templateAt.X + fromTemplate.ActualWidth <= cell.ActualWidth + 0.5,
                    "New from template overflowed the narrow canvas."
                );
                Assert.True(
                    templateAt.Y > openAt.Y + 1.0,
                    "Expected buttons to wrap onto a second line on a narrow canvas."
                );
            });
        }

        [Fact]
        public void At600By300Canvas_OpenStaysVisible_CompactMargin16AndGap12Apply_AndListKeepsTwoRows()
        {
            OnWorkspace(960, 600, (model, workspace, cell) =>
            {
                // Size the workspace so the canvas cell itself is 600 x 300 (design UicStartScroll state 3).
                double chromeW = 960.0 - cell.ActualWidth;
                double chromeH = 600.0 - cell.ActualHeight;
                Layout(workspace, 600.0 + chromeW, 300.0 + chromeH);

                Assert.InRange(cell.ActualWidth, 599.0, 601.0);
                Assert.InRange(cell.ActualHeight, 299.0, 301.0);

                Button open = OpenButton(workspace);
                var buttons = (WrapPanel)VisualTreeHelper.GetParent(open);
                var panel = (StartScreenPanel)VisualTreeHelper.GetParent(buttons);
                var title = (FrameworkElement)panel.Children[0];
                var subtitle = (FrameworkElement)panel.Children[1];
                var recentBox = (FrameworkElement)panel.Children[3];

                // Compact margins (16 top and left) and compact gaps (12 subtitle->buttons and last-button->recent).
                Point titleAt = title.TranslatePoint(new Point(0, 0), cell);
                Assert.Equal(16.0, titleAt.Y, 1);
                Assert.Equal(16.0, titleAt.X, 1);

                double subtitleBottom = subtitle.TranslatePoint(new Point(0, 0), cell).Y + subtitle.ActualHeight;
                double buttonsTop = buttons.TranslatePoint(new Point(0, 0), cell).Y;
                Assert.Equal(12.0, buttonsTop - subtitleBottom, 1);

                double lastButtonBottom = buttons
                    .Children.OfType<FrameworkElement>()
                    .Where(c => c.Visibility == Visibility.Visible)
                    .Max(c => c.TranslatePoint(new Point(0, 0), cell).Y + c.ActualHeight);
                double recentBoxTop = recentBox.TranslatePoint(new Point(0, 0), cell).Y;
                Assert.Equal(12.0, recentBoxTop - lastButtonBottom, 1);

                // Open stays visible at the top, all buttons fit inside the 600-wide canvas, and the recent list keeps its 84-pixel (two-row) minimum.
                Point openAt = open.TranslatePoint(new Point(0, 0), cell);
                Assert.True(openAt.Y >= 0.0, "Open top was clipped at 600x300: " + openAt.Y + ".");
                Assert.True(
                    openAt.Y + open.ActualHeight <= cell.ActualHeight + 0.5,
                    "Open bottom fell past the 600x300 canvas cell."
                );

                Button fromTemplate = Descendants(workspace)
                    .OfType<Button>()
                    .Single(b => "New from template  ·  Ctrl+Shift+N".Equals(b.Content));
                Point templateAt = fromTemplate.TranslatePoint(new Point(0, 0), cell);
                Assert.True(templateAt.X + fromTemplate.ActualWidth <= cell.ActualWidth + 0.5);

                ScrollViewer recent = RecentScroll(workspace);
                Assert.NotNull(recent);
                Assert.True(recent.ActualHeight >= 84.0 - 0.5, "Recent list height was " + recent.ActualHeight);
            });
        }
    }
}
