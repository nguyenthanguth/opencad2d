using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The file tabs over the canvas and the Start tab, without a window shown.</summary>
    public sealed class FileTabsTests
    {
        private static void OnSta(Action work)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    _ = PackUriHelper.UriSchemePack;
                    work();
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

        private static MainViewModel Open(params string[] names)
        {
            var model = new MainViewModel { IsFileListShown = true };

            foreach (string name in names)
            {
                DxfDatabase db = CadTemplate.CreateMetric();
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 50, 0)));
                model.OpenDocument(CadDocument.From(db, name));
            }

            return model;
        }

        private static string[] Labels(MainViewModel model) => model.FileTabs.Select(t => t.Label).ToArray();

        private static FileTabViewModel Tab(MainViewModel model, string name) =>
            model.FileTabs.Single(t => t.Name == name);

        [Fact]
        public void StartStandsFirstAndTheDrawingsFollowInTheOrderOpened()
        {
            MainViewModel model = Open("b.dxf", "a.dxf", "c.dxf");

            Assert.Equal(new[] { "Start", "b.dxf", "a.dxf", "c.dxf" }, Labels(model));
            Assert.Equal("c.dxf", model.FileTabs.Single(t => t.IsCurrent).Name);
        }

        [Fact]
        public void AChangeNotSavedPutsAnAsteriskAfterTheName()
        {
            MainViewModel model = Open("a.dxf");

            model.Execute("LINE 0,0 10,10 ");

            Assert.Equal("a.dxf*", Tab(model, "a.dxf").Label);
        }

        [Fact]
        public void ADraggedTabKeepsItsPlaceAndNeverGoesBeforeStart()
        {
            MainViewModel model = Open("a.dxf", "b.dxf", "c.dxf");

            model.MoveTab(Tab(model, "c.dxf"), 0);
            Assert.Equal(new[] { "Start", "c.dxf", "a.dxf", "b.dxf" }, Labels(model));

            model.MoveTab(Tab(model, "c.dxf"), -5);
            Assert.Equal("Start", model.FileTabs[0].Name);
        }

        [Fact]
        public void TheStartTabIsNoDrawingAndATabBringsItsDrawingBackWithItsCommand()
        {
            MainViewModel model = Open("a.dxf", "b.dxf");
            model.Execute("LINE 0,0");
            CadDocument b = model.Document;

            model.ActivateTab(model.FileTabs[0]);

            Assert.True(model.IsStartShown);
            Assert.False(model.HasDocument);
            Assert.Null(model.Document);
            Assert.Null(model.Session);
            Assert.True(model.FileTabs[0].IsCurrent);
            Assert.Equal(3, model.FileTabs.Count);

            model.ActivateTab(Tab(model, "b.dxf"));

            Assert.Same(b, model.Document);
            Assert.True(model.IsCommandRunning);
        }

        [Fact]
        public void ClosingAnotherTabFromStartLeavesStartShown()
        {
            MainViewModel model = Open("a.dxf", "b.dxf");
            model.ShowStart();

            Assert.True(model.CloseTab(Tab(model, "a.dxf")));

            Assert.True(model.IsStartShown);
            Assert.Equal(new[] { "Start", "b.dxf" }, Labels(model));
            Assert.False(model.CloseTab(model.FileTabs[0]));
        }

        [Fact]
        public void ClosingTheLastDrawingShowsStart()
        {
            MainViewModel model = Open("a.dxf");

            model.CloseTab(Tab(model, "a.dxf"));

            Assert.True(model.IsStartShown);
            Assert.Equal(new[] { "Start" }, Labels(model));
        }

        [Fact]
        public void CtrlTabStepsThroughTheDrawingsInTabOrderPassingStart()
        {
            MainViewModel model = Open("a.dxf", "b.dxf", "c.dxf");
            model.MoveTab(Tab(model, "c.dxf"), 0);

            model.NextDrawing(1);
            Assert.Equal("a.dxf", model.FileTabs.Single(t => t.IsCurrent).Name);
            model.NextDrawing(-1);
            Assert.Equal("c.dxf", model.FileTabs.Single(t => t.IsCurrent).Name);
            model.NextDrawing(-1);
            Assert.Equal("b.dxf", model.FileTabs.Single(t => t.IsCurrent).Name);
        }

        [Fact]
        public void FiletabAndFiletabcloseDriveTheStripAndNotTheDrawingsList()
        {
            MainViewModel model = Open("a.dxf");

            model.Execute("FILETABCLOSE");

            Assert.False(model.IsFileTabsShown);
            Assert.True(model.IsFileListShown);
            Assert.Equal(0, Convert.ToInt32(model.Session.Editor.GetVariable("FILETABSTATE")));
            Assert.False(model.Settings.FileTabsShown);

            model.Execute("FILETAB");

            Assert.True(model.IsFileTabsShown);
            Assert.Equal(1, Convert.ToInt32(model.Session.Editor.GetVariable("FILETABSTATE")));
        }

        [Fact]
        public void TurningTheStripOffOnStartShowsADrawingAgain()
        {
            MainViewModel model = Open("a.dxf", "b.dxf");
            model.ShowStart();

            model.IsFileTabsShown = false;

            Assert.False(model.IsStartShown);
        }

        [Fact]
        public void Startmode0LeavesTheStartTabOut()
        {
            MainViewModel model = Open("a.dxf");

            model.Session.Editor.SetVariable("STARTMODE", 0);

            Assert.Equal(new[] { "a.dxf" }, Labels(model));
        }

        [Fact]
        public void TheAutoCadVariablesOfTheStripHaveAutoCadsDefaults()
        {
            MainViewModel model = Open("a.dxf");

            Assert.Equal(1, Convert.ToInt32(model.Session.Editor.GetVariable("FILETABPREVIEW")));
            Assert.Equal(0, Convert.ToInt32(model.Session.Editor.GetVariable("FILETABTHUMBHOVER")));
            Assert.Equal(1, Convert.ToInt32(model.Session.Editor.GetVariable("STARTMODE")));
        }

        [Fact]
        public void TheMenuOfATabIsTheRowsMenuAndStartsHasFourItems()
        {
            MainViewModel model = Open("a.dxf", "b.dxf");

            string[] tab = model
                .TabMenu(Tab(model, "a.dxf"))
                .Where(i => !i.IsSeparator)
                .Select(i => i.Header)
                .ToArray();

            Assert.Equal(
                new[]
                {
                    "New...",
                    "Open...",
                    "Save",
                    "Save As...",
                    "Save All",
                    "Close",
                    "Close All",
                    "Close All Other Drawings",
                    "Copy Full File Path",
                    "Open File Location",
                },
                tab
            );
            Assert.Equal(
                new[] { "New...", "Open...", "Save All", "Close All" },
                model.TabMenu(model.FileTabs[0]).Select(i => i.Header)
            );
        }

        [Fact]
        public void CloseOfATabsMenuClosesThatDrawingAndKeepsTheOneShown()
        {
            MainViewModel model = Open("a.dxf", "b.dxf");

            model.TabMenu(Tab(model, "a.dxf")).Single(i => i.Header == "Close").Command.Execute(null);

            Assert.Equal(new[] { "Start", "b.dxf" }, Labels(model));
            Assert.Equal("b.dxf", model.FileTabs.Single(t => t.IsCurrent).Name);
        }

        [Fact]
        public void TheListOfEveryDrawingTicksTheOneShown()
        {
            MainViewModel model = Open("a.dxf", "b.dxf");

            IReadOnlyList<CadMenuItemViewModel> list = model.TabListMenu();

            Assert.Equal(new[] { "a.dxf", "b.dxf" }, list.Select(i => i.Header));
            Assert.Equal(new[] { false, true }, list.Select(i => i.IsChecked));
        }

        [Fact]
        public void ThePreviewHasModelAndEachLayoutDrawnAndChangesNothing()
        {
            OnSta(() =>
            {
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                MainViewModel model = Open("a.dxf", "b.dxf");
                FileTabViewModel a = Tab(model, "a.dxf");
                CadDocument shown = model.Document;

                FileTabPreviewViewModel preview = model.TabPreview(a);

                Assert.Equal("Model", preview.Spaces[0].Name);
                Assert.True(preview.Spaces.Count > 1);
                Pump(() => preview.Spaces.All(s => s.Picture != null));
                Assert.Equal(134.0, preview.Spaces[0].Picture.Width);
                Assert.Equal(86.0, preview.Spaces[0].Picture.Height);
                Assert.Same(shown, model.Document);
                Assert.NotNull(model.TabPreview(a).Spaces[0].Picture);

                model.ActivateTabSpace(a, preview.Spaces[1].Name);
                Assert.Equal("a.dxf", model.FileTabs.Single(t => t.IsCurrent).Name);
                Assert.Equal(preview.Spaces[1].Name, model.Space.Name);
                Assert.Null(model.TabPreview(model.FileTabs[0]));
            });
        }

        [Theory]
        // All fit.
        [InlineData(500.0, 1, 1, 1, 3)]
        // Two of three drawings fit beside Start: the current one is brought in.
        [InlineData(262.0, 3, 1, 2, 2)]
        // The run moves back as little as it takes.
        [InlineData(262.0, 1, 2, 1, 2)]
        public void TabsThatDoNotFitLeaveWholeAndTheCurrentOneStays(
            double available,
            int current,
            int first,
            int expectedFirst,
            int expectedCount
        )
        {
            var widths = new[] { 60.0, 98.0, 98.0, 98.0 };

            Assert.Equal((expectedFirst, expectedCount), FileTabPanel.Fit(widths, 1, current, available, first));
        }

        [Fact]
        public void ADropLandsBeforeTheFirstTabWhoseMiddleIsPastTheCursor()
        {
            var others = new[] { new Rect(62, 0, 100, 25), new Rect(164, 0, 100, 25) };

            Assert.Equal(0, CadFileTabStrip.DropIndex(70, others));
            Assert.Equal(1, CadFileTabStrip.DropIndex(130, others));
            Assert.Equal(2, CadFileTabStrip.DropIndex(400, others));
        }

        [Fact]
        public void TheStripStandsOverTheCanvasTwentyEightHighAndGoesWithFiletabclose()
        {
            OnSta(() =>
            {
                MainViewModel model = Open("a.dxf", "b.dxf");
                var workspace = new CadWorkspace { DataContext = model };

                try
                {
                    Layout(workspace);
                    var strip = (CadFileTabStrip)workspace.FindName("FileTabStrip");
                    var cell = (FrameworkElement)VisualTreeHelper.GetParent(workspace.DrawingCanvas);
                    double canvas = cell.ActualHeight;

                    Assert.Equal(28.0, strip.ActualHeight);
                    Assert.Equal(
                        strip.TranslatePoint(new Point(0, 28), workspace).Y,
                        cell.TranslatePoint(new Point(), workspace).Y
                    );

                    model.IsFileTabsShown = false;
                    Layout(workspace);

                    Assert.Equal(canvas + 28.0, cell.ActualHeight);
                }
                finally
                {
                    workspace.DrawingCanvas.Dispose();
                }
            });
        }

        private static void Layout(CadWorkspace workspace)
        {
            workspace.Measure(new Size(1400, 700));
            workspace.Arrange(new Rect(0, 0, 1400, 700));
            workspace.UpdateLayout();
        }

        private static void Pump(Func<bool> until)
        {
            DateTime end = DateTime.UtcNow.AddSeconds(30);

            while (!until())
            {
                Assert.True(DateTime.UtcNow < end, "Timed out.");
                var frame = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(
                    DispatcherPriority.Background,
                    new Action(() => frame.Continue = false)
                );
                Dispatcher.PushFrame(frame);
                Thread.Sleep(5);
            }
        }
    }
}
