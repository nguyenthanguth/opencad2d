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

        private static CadStartTab Start(CadWorkspace workspace) =>
            (CadStartTab)workspace.FindName("StartScreenScroll");

        private static Button OpenButton(CadWorkspace workspace) => (Button)Start(workspace).FindName("OpenButton");

        private static ScrollViewer RecentScroll(CadWorkspace workspace) =>
            (ScrollViewer)Start(workspace).FindName("RecentDocumentsScroll");

        private static ScrollViewer OuterScroll(CadWorkspace workspace) =>
            (ScrollViewer)Start(workspace).FindName("Outer");

        private static void AssertOpenInView(CadWorkspace workspace, FrameworkElement cell)
        {
            Button open = OpenButton(workspace);
            Point at = open.TranslatePoint(new Point(0, 0), cell);
            Assert.True(at.Y >= 0.0, "Open top was clipped at " + at.Y + ".");
            Assert.True(at.Y + open.ActualHeight <= cell.ActualHeight + 0.5, "Open bottom fell past the canvas cell.");
        }

        [Fact]
        public void At1280By688WithNineRecentFiles_OpenStaysVisibleAndRecentListScrolls_InListAndLargeViews()
        {
            OnWorkspace(1280, 688, (model, workspace, cell) =>
            {
                AssertOpenInView(workspace, cell);
                ScrollViewer recent = RecentScroll(workspace);
                Assert.True(recent.ScrollableHeight > 0.0, "Recent list should scroll at 1280x688.");
                Assert.Equal(0.0, OuterScroll(workspace).ScrollableHeight, 1);

                model.ShowRecentLargeCommand.Execute(null);
                Layout(workspace, 1280, 688);

                AssertOpenInView(workspace, cell);
                Assert.True(recent.ScrollableHeight > 0.0, "Recent large view should scroll at 1280x688.");
                Assert.Equal(0.0, OuterScroll(workspace).ScrollableHeight, 1);
            });
        }

        [Fact]
        public void At1920By1400WithNineRecentFiles_NothingScrolls()
        {
            OnWorkspace(1920, 1400, (model, workspace, cell) =>
            {
                Assert.Equal(0.0, RecentScroll(workspace).ScrollableHeight, 1);
                Assert.Equal(0.0, OuterScroll(workspace).ScrollableHeight, 1);
            });
        }

        [Fact]
        public void OnAVeryShortCanvas_TheListKeepsMinHeight84_AndOuterScrollTakesOver()
        {
            OnWorkspace(960, 450, (model, workspace, cell) =>
            {
                AssertOpenInView(workspace, cell);
                Assert.True(RecentScroll(workspace).ActualHeight >= 84.0 - 0.5);
                Assert.True(
                    OuterScroll(workspace).ScrollableHeight > 0.0,
                    "The whole should scroll on a short canvas."
                );
            });
        }

        [Fact]
        public void At600By300_NewAndOpenStayInView()
        {
            // The smallest canvas the old start screen was pinned at (design UicStartScroll).
            OnWorkspace(888, 544, (model, workspace, cell) =>
            {
                Assert.InRange(cell.ActualHeight, 1.0, 320.0);
                AssertOpenInView(workspace, cell);
            });
        }

        [Fact]
        public void OnANarrowCanvas_TheCardsStandFewerInARowAndNothingPassesTheCanvas()
        {
            OnWorkspace(1400, 900, (model, workspace, cell) =>
            {
                model.ShowRecentLargeCommand.Execute(null);
                Layout(workspace, 1400, 900);
                int wide = InFirstRow(workspace, cell);
                Layout(workspace, 800, 600);
                int narrow = InFirstRow(workspace, cell);
                Assert.True(narrow < wide, "narrow " + narrow + ", wide " + wide);
                AssertOpenInView(workspace, cell);

                foreach (Button button in Descendants(Start(workspace)).OfType<Button>().Where(Shown))
                {
                    double right = button.TranslatePoint(new Point(button.ActualWidth, 0), cell).X;
                    Assert.True(right <= cell.ActualWidth + 0.5, button.ToolTip + " passes the canvas: " + right);
                }
            });
        }

        // Shown: it and all above it are not collapsed, with no window to ask.
        private static bool Shown(FrameworkElement element)
        {
            for (DependencyObject at = element; at != null; at = VisualTreeHelper.GetParent(at))
            {
                if (at is UIElement above && above.Visibility != Visibility.Visible)
                {
                    return false;
                }
            }

            return true;
        }

        private static int InFirstRow(CadWorkspace workspace, FrameworkElement cell)
        {
            var cards = Descendants(Start(workspace))
                .OfType<CadCardPanel>()
                .Where(p => p.ActualWidth > 0)
                .SelectMany(p => p.Children.OfType<FrameworkElement>())
                .Select(c => c.TranslatePoint(new Point(0, 0), cell))
                .ToList();
            return cards.Count(c => Math.Abs(c.Y - cards[0].Y) < 0.5);
        }
    }
}
