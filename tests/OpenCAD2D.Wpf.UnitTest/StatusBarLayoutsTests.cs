using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for UI-04 (status bar with many layouts): <see cref="SpaceTabsPanel"/> overflow and active-tab
    /// pinning, overflow button and menu, status text / progress caps, and keeping the right-hand controls unclipped at
    /// 960 and 1 280 DIP. Window-free (no window shown).
    /// </summary>
    public sealed class StatusBarLayoutsTests
    {
        [Fact]
        public void SpaceTabsPanel_WithTwentyLayouts_ShowsFittingPrefixAndSetsHasOverflow()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                // 536 = 584 - 24 (overflow) - 24 (+): 7 tabs of 70 = 490 fit (Model..Layout6); Layout7..20 overflow.
                SpaceTabsPanel panel = MakePanel(layoutCount: 20, tabWidth: 70, activeIndex: 1);
                Layout(panel, 536, 22);

                Assert.True(panel.HasOverflow);

                for (int i = 0; i <= 6; i++)
                {
                    Assert.True(panel.IsIndexShown(i), "Expected tab " + i + " shown");
                    var child = (FrameworkElement)panel.Children[i];
                    Assert.Equal(70.0, child.ActualWidth, 1);
                }

                for (int i = 7; i <= 20; i++)
                {
                    Assert.False(panel.IsIndexShown(i), "Expected tab " + i + " hidden");
                    var child = (FrameworkElement)panel.Children[i];
                    Assert.Equal(new Rect(0, 0, 0, 0), LayoutInformation.GetLayoutSlot(child));
                }

                // 3 layouts of 70 (280 total) at 584: all fit, no overflow.
                SpaceTabsPanel few = MakePanel(layoutCount: 3, tabWidth: 70, activeIndex: 0);
                Layout(few, 584, 22);
                Assert.False(few.HasOverflow);

                for (int i = 0; i <= 3; i++)
                {
                    Assert.True(few.IsIndexShown(i));
                }
            });
        }

        [Fact]
        public void SpaceTabsPanel_ActiveTabPastTheRoom_TakesLastFittingPlaceAndDropsPreviousTab()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                // 536 fits 7 tabs of 70: Model, Layout1..Layout5, and active Layout14; Layout6 is dropped.
                SpaceTabsPanel panel = MakePanel(layoutCount: 20, tabWidth: 70, activeIndex: 14);
                Layout(panel, 536, 22);

                Assert.True(panel.HasOverflow);
                int[] expectedShown = { 0, 1, 2, 3, 4, 5, 14 };

                for (int i = 0; i <= 20; i++)
                {
                    bool shouldShow = expectedShown.Contains(i);
                    Assert.Equal(shouldShow, panel.IsIndexShown(i));
                }

                // Layout14 is arranged immediately after Layout5 at x = 6 * 70 = 420.
                var layout5 = (FrameworkElement)panel.Children[5];
                var layout14 = (FrameworkElement)panel.Children[14];
                Assert.Equal(350.0, layout5.TranslatePoint(new Point(0, 0), panel).X, 1);
                Assert.Equal(420.0, layout14.TranslatePoint(new Point(0, 0), panel).X, 1);
                Assert.Equal(70.0, layout14.ActualWidth, 1);

                // Even at a tight 100 wide (< 2 * 70), the least set Model + Layout14 is attempted and clipped.
                Layout(panel, 100, 22);
                Assert.True(panel.HasOverflow);
                Assert.True(panel.IsIndexShown(0));
                Assert.True(panel.IsIndexShown(14));
                Assert.False(panel.IsIndexShown(1));
            });
        }

        [Theory]
        [InlineData(960)]
        [InlineData(1280)]
        public void StatusBarWithTwentyLayouts_KeepsRightHandControlsWholeAndFlushAtInnerRightEdge(double width)
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    _ = PackUriHelper.UriSchemePack;
                    MainViewModel model = OpenWithLayouts(folder.FullPath, 20);
                    model.SelectSpaceCommand.Execute(model.SpaceTabs[14]);
                    var workspace = new CadWorkspace { DataContext = model };

                    try
                    {
                        Layout(workspace, width, 720);

                        var spaceButton = (FrameworkElement)workspace.FindName("SpaceButton");
                        var scaleButton = (FrameworkElement)workspace.FindName("ScaleButton");
                        var controls = (FrameworkElement)workspace.FindName("StatusControls");
                        var overflowButton = (Button)workspace.FindName("SpaceOverflowButton");
                        var newLayoutButton = (Button)workspace.FindName("NewLayoutButton");
                        Assert.NotNull(spaceButton);
                        Assert.NotNull(scaleButton);
                        Assert.NotNull(controls);
                        Assert.NotNull(overflowButton);
                        Assert.NotNull(newLayoutButton);

                        Assert.Equal(Visibility.Visible, overflowButton.Visibility);
                        Assert.Equal("20 layouts: show them all", overflowButton.ToolTip);
                        Assert.Equal("20 layouts: show them all", AutomationProperties.GetName(overflowButton));
                        Assert.Equal(24.0, overflowButton.ActualWidth, 1);
                        Assert.Equal(22.0, overflowButton.ActualHeight, 1);

                        // The bottom bar has Padding="12,0", so its inner right edge is width - 12.
                        Point controlsLeft = controls.TranslatePoint(new Point(0, 0), workspace);
                        Point controlsRight = controls.TranslatePoint(new Point(controls.ActualWidth, 0), workspace);
                        Assert.Equal(width - 12.0, controlsRight.X, 1);
                        Assert.True(
                            controls.ActualWidth >= controls.DesiredSize.Width - 0.5,
                            $"Controls clipped: actual={controls.ActualWidth:0.0} desired={controls.DesiredSize.Width:0.0}"
                        );
                        Assert.True(
                            controlsLeft.X >= 12.0 && controlsLeft.X < controlsRight.X,
                            $"Controls out of bounds: left={controlsLeft.X:0.0} right={controlsRight.X:0.0}"
                        );

                        // Neither the tabs nor the + button may extend into the controls column.
                        Point plusRight = newLayoutButton.TranslatePoint(
                            new Point(newLayoutButton.ActualWidth, 0),
                            workspace
                        );
                        Assert.True(
                            plusRight.X <= controlsLeft.X + 0.5,
                            $"Tabs/+ overflowed into controls at width {width}: plusRight={plusRight.X:0.0} > controlsLeft={controlsLeft.X:0.0}"
                        );

                        List<Button> visibleTabs = RibbonWave4Harness
                            .Descendants(workspace)
                            .OfType<Button>()
                            .Where(b => b.DataContext is SpaceTabViewModel && b.ActualWidth > 0)
                            .ToList();
                        Assert.Contains(visibleTabs, b => ((SpaceTabViewModel)b.DataContext).Name == "Model");
                        Assert.Contains(visibleTabs, b => ((SpaceTabViewModel)b.DataContext).Name == "Layout14");
                        double maxTabRight = visibleTabs.Max(b =>
                            b.TranslatePoint(new Point(b.ActualWidth, 0), workspace).X
                        );
                        Assert.True(
                            maxTabRight <= controlsLeft.X + 0.5,
                            $"Tabs overflow into controls at width {width}: maxTabRight={maxTabRight:0.0} > controlsLeft={controlsLeft.X:0.0}"
                        );

                        SaveShotIfRequested(workspace, width, 720, $"ui04-bar-{width:0}-20layouts-L14.png");
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void StatusBarWithThreeLayouts_HidesOverflowButton_AndOverflowMenuListsAllSpacesWithHiddenMarks()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    _ = PackUriHelper.UriSchemePack;
                    MainViewModel few = OpenWithLayouts(folder.FullPath, 3);
                    var fewWorkspace = new CadWorkspace { DataContext = few };

                    try
                    {
                        Layout(fewWorkspace, 1280, 720);
                        var fewOverflow = (Button)fewWorkspace.FindName("SpaceOverflowButton");
                        Assert.Equal(Visibility.Collapsed, fewOverflow.Visibility);
                        SaveShotIfRequested(fewWorkspace, 1280, 720, "ui04-bar-1280-3layouts.png");
                    }
                    finally
                    {
                        fewWorkspace.DrawingCanvas.Dispose();
                    }

                    MainViewModel many = OpenWithLayouts(folder.FullPath, 20);
                    many.SelectSpaceCommand.Execute(many.SpaceTabs[1]);
                    var workspace = new CadWorkspace { DataContext = many };

                    try
                    {
                        Layout(workspace, 1280, 720);
                        SaveShotIfRequested(workspace, 1280, 720, "ui04-bar-1280-20layouts-L1.png");

                        ContextMenu menu = workspace.BuildSpaceOverflowMenu();
                        Assert.NotNull(menu);
                        Assert.Equal(PlacementMode.Top, menu.Placement);
                        Assert.Equal(200.0, menu.MinWidth);
                        Assert.Equal(528.0, menu.MaxHeight);

                        List<MenuItem> items = menu.Items.OfType<MenuItem>().ToList();
                        Assert.Equal(21, items.Count);
                        Assert.Equal("Model", items[0].Header);
                        Assert.Equal("Layout1", items[1].Header);
                        Assert.Equal("Layout20", items[20].Header);
                        Assert.True(items[1].IsChecked);
                        Assert.False(items[0].IsChecked);
                        Assert.Equal(string.Empty, items[0].InputGestureText);
                        Assert.Equal(string.Empty, items[1].InputGestureText);
                        Assert.Equal("hidden", items[14].InputGestureText);
                        Assert.Equal("hidden", items[20].InputGestureText);

                        // Choosing Layout14 from the overflow menu switches the active space and brings its tab into view.
                        items[14].Command.Execute(null);
                        Assert.True(many.SpaceTabs[14].IsActive);
                        Layout(workspace, 1280, 720);

                        ContextMenu afterMenu = workspace.BuildSpaceOverflowMenu();
                        List<MenuItem> afterItems = afterMenu.Items.OfType<MenuItem>().ToList();
                        Assert.True(afterItems[14].IsChecked);
                        Assert.Equal(string.Empty, afterItems[14].InputGestureText);
                        Assert.Equal("hidden", afterItems[20].InputGestureText);
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void StatusBar_CapsStatusTextAndProgressLabel_AndCollapsesStatusWhileProgressIsShown()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    _ = PackUriHelper.UriSchemePack;
                    MainViewModel model = OpenWithLayouts(folder.FullPath, 2);
                    var workspace = new CadWorkspace { DataContext = model };

                    try
                    {
                        Layout(workspace, 1280, 720);

                        var statusText = (TextBlock)workspace.FindName("StatusTextBlock");
                        var statusNote = (TextBlock)workspace.FindName("StatusNoteBlock");
                        var statusMessages = (FrameworkElement)workspace.FindName("StatusMessages");
                        var progressMeter = (FrameworkElement)workspace.FindName("ProgressMeter");
                        var progressLabel = (TextBlock)workspace.FindName("ProgressLabelBlock");

                        Assert.Equal(160.0, statusText.MaxWidth);
                        Assert.Equal(TextTrimming.CharacterEllipsis, statusText.TextTrimming);
                        Assert.Equal(160.0, statusNote.MaxWidth);
                        Assert.Equal(TextTrimming.CharacterEllipsis, statusNote.TextTrimming);
                        Assert.Equal(120.0, progressLabel.MaxWidth);
                        Assert.Equal(Visibility.Visible, statusMessages.Visibility);
                        Assert.Equal(Visibility.Collapsed, progressMeter.Visibility);

                        CadProgressMeter meter = model.Progress.Start("Opening a very long architectural drawing file");
                        Layout(workspace, 1280, 720);
                        Assert.Equal(Visibility.Collapsed, statusMessages.Visibility);
                        Assert.Equal(Visibility.Visible, progressMeter.Visibility);
                        Assert.True(progressLabel.ActualWidth <= 120.5);

                        meter.Stop();
                        Layout(workspace, 1280, 720);
                        Assert.Equal(Visibility.Visible, statusMessages.Visibility);
                        Assert.Equal(Visibility.Collapsed, progressMeter.Visibility);
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });
        }

        private static SpaceTabsPanel MakePanel(int layoutCount, double tabWidth, int activeIndex)
        {
            DxfDatabase db = CadTemplate.CreateMetric();

            for (int i = 2; i <= layoutCount; i++)
            {
                var layout = new DxfLayout { LayoutName = "Layout" + i };
                layout.AddToLayoutDictionary(db, null);
                layout.Initialize();
            }

            CadDocument doc = CadDocument.From(db, "tabs.dxf");
            var panel = new SpaceTabsPanel();

            for (int i = 0; i < doc.Spaces.Count; i++)
            {
                var vm = new SpaceTabViewModel(doc.Spaces[i]) { IsActive = i == activeIndex };
                var tab = new Border
                {
                    Width = tabWidth,
                    Height = 22,
                    DataContext = vm,
                };
                SpaceTabsPanel.SetIsActiveTab(tab, vm.IsActive);
                panel.Children.Add(tab);
            }

            return panel;
        }

        private static MainViewModel OpenWithLayouts(string folder, int layoutCount)
        {
            DxfDatabase db = CadTemplate.CreateMetric();

            for (int i = 2; i <= layoutCount; i++)
            {
                var layout = new DxfLayout { LayoutName = "Layout" + i };
                layout.AddToLayoutDictionary(db, null);
                layout.Initialize();
            }

            var model = new MainViewModel { SettingsPath = Path.Combine(folder, "settings.json") };
            model.OpenDocument(CadDocument.From(db, Path.Combine(folder, "many.dxf")));
            return model;
        }

        private static void Layout(FrameworkElement element, double width, double height)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                element.Measure(new Size(width, height));
                element.Arrange(new Rect(0, 0, width, height));
                element.UpdateLayout();
            }
        }

        private static void SaveShotIfRequested(CadWorkspace workspace, double width, double height, string fileName)
        {
            string dir = Environment.GetEnvironmentVariable("UICD_SHOTS_DIR");

            if (string.IsNullOrWhiteSpace(dir))
            {
                return;
            }

            Directory.CreateDirectory(dir);
            int w = (int)Math.Ceiling(width);
            int h = (int)Math.Ceiling(height);
            var full = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            full.Render(workspace);
            int stripHeight = Math.Min(48, h);
            var cropped = new CroppedBitmap(full, new Int32Rect(0, h - stripHeight, w, stripHeight));
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(cropped));

            using (FileStream stream = File.Create(Path.Combine(dir, fileName)))
            {
                encoder.Save(stream);
            }
        }
    }
}
