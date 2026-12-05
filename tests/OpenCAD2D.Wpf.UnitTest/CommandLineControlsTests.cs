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
    /// Regression tests for UI-07 / U7 L5 (command line close cross, confirm dialog + setting, and prompt mark Recent
    /// Commands button). Window-free (no window shown).
    /// </summary>
    public sealed class CommandLineControlsTests
    {
        [Fact]
        public void CommandLineCrossesAndPromptMark_AreAccessibleNonFocusableButtons()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    _ = PackUriHelper.UriSchemePack;
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    model.OpenDocument(
                        CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder.FullPath, "a.dxf"))
                    );
                    var workspace = new CadWorkspace { DataContext = model };

                    try
                    {
                        Layout(workspace, 1280, 720);

                        var historyClose = workspace.FindName("HistoryCloseButton") as Button;
                        var inputClose = workspace.FindName("InputClose") as Button;
                        var promptMark = workspace.FindName("PromptMarkButton") as Button;

                        Assert.NotNull(historyClose);
                        Assert.NotNull(inputClose);
                        Assert.NotNull(promptMark);

                        Assert.False(historyClose.Focusable);
                        Assert.False(inputClose.Focusable);
                        Assert.False(promptMark.Focusable);

                        Assert.Equal(20.0, historyClose.Width);
                        Assert.Equal(20.0, historyClose.Height);
                        Assert.Equal(20.0, inputClose.Width);
                        Assert.Equal(20.0, inputClose.Height);
                        Assert.Equal(22.0, promptMark.Height);

                        Assert.Equal("Close (COMMANDLINEHIDE) · Ctrl+9 shows it again", historyClose.ToolTip);
                        Assert.Equal("Close (COMMANDLINEHIDE) · Ctrl+9 shows it again", inputClose.ToolTip);
                        Assert.Equal(
                            "Close the command line (COMMANDLINEHIDE, Ctrl+9)",
                            AutomationProperties.GetName(historyClose)
                        );
                        Assert.Equal(
                            "Close the command line (COMMANDLINEHIDE, Ctrl+9)",
                            AutomationProperties.GetName(inputClose)
                        );
                        Assert.Equal("Recent commands", promptMark.ToolTip);
                        Assert.Equal("Recent commands", AutomationProperties.GetName(promptMark));

                        SaveWorkspaceBottomShotIfRequested(workspace, 1280, 720, 140, "ui07-cmdline-rest.png");

                        // Hidden state: command line hidden, status bar remains.
                        model.Execute("COMMANDLINEHIDE");
                        Layout(workspace, 1280, 720);
                        SaveWorkspaceBottomShotIfRequested(workspace, 1280, 720, 100, "ui07-cmdline-hidden.png");
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void CommandLineCloseButtons_ClickEvent_InvokesConfirmHideHookThroughXamlWiring()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    _ = PackUriHelper.UriSchemePack;
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    model.OpenDocument(
                        CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder.FullPath, "a.dxf"))
                    );

                    var workspace = new CadWorkspace { DataContext = model };

                    int calls = 0;
                    model.ConfirmHideCommandLine = () =>
                    {
                        calls++;
                        return CommandLineCloseChoice.Cancel;
                    };

                    try
                    {
                        Layout(workspace, 1280, 720);

                        var historyClose = workspace.FindName("HistoryCloseButton") as Button;
                        var inputClose = workspace.FindName("InputClose") as Button;
                        Assert.NotNull(historyClose);
                        Assert.NotNull(inputClose);

                        historyClose.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                        inputClose.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

                        Assert.Equal(2, calls);
                        Assert.True(model.IsCommandLineShown);
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void CommandLineCloseCross_HonoursConfirmHook_SavesSuppressionSetting_AndNeverCancelsRunningCommand()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    string settingsPath = Path.Combine(folder.FullPath, "settings.json");
                    var model = new MainViewModel { SettingsPath = settingsPath };
                    model.OpenDocument(
                        CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder.FullPath, "a.dxf"))
                    );
                    Assert.True(model.IsCommandLineShown);
                    Assert.True(model.Settings.AskBeforeHidingCommandLine);

                    int calls = 0;
                    CommandLineCloseChoice nextChoice = CommandLineCloseChoice.Cancel;
                    model.ConfirmHideCommandLine = () =>
                    {
                        calls++;
                        return nextChoice;
                    };

                    // Start LINE so we verify the close cross never cancels a running command (D18).
                    model.Execute("LINE");
                    Assert.True(model.IsCommandRunning);

                    // No / Esc / title cross -> still shown, setting unchanged.
                    nextChoice = CommandLineCloseChoice.Cancel;
                    model.CloseCommandLineFromButton();
                    Assert.Equal(1, calls);
                    Assert.True(model.IsCommandLineShown);
                    Assert.True(model.Settings.AskBeforeHidingCommandLine);
                    Assert.True(model.IsCommandRunning);

                    // Yes without tick -> hides command line, keeps setting true, LINE stays running.
                    nextChoice = CommandLineCloseChoice.Hide;
                    model.CloseCommandLineFromButton();
                    Assert.Equal(2, calls);
                    Assert.False(model.IsCommandLineShown);
                    Assert.True(model.Settings.AskBeforeHidingCommandLine);
                    Assert.True(model.IsCommandRunning);

                    // Ctrl+9 brings it back and hides it again without ever calling the confirm hook (D17).
                    Assert.True(model.RunKey("Ctrl+9"));
                    Assert.True(model.IsCommandLineShown);
                    Assert.True(model.RunKey("Ctrl+9"));
                    Assert.False(model.IsCommandLineShown);
                    Assert.Equal(2, calls);

                    // Bring back via Ctrl+9; Yes + ticked -> hides, sets AskBeforeHidingCommandLine false and saves.
                    Assert.True(model.RunKey("Ctrl+9"));
                    Assert.True(model.IsCommandLineShown);
                    nextChoice = CommandLineCloseChoice.HideAndDontAsk;
                    model.CloseCommandLineFromButton();
                    Assert.Equal(3, calls);
                    Assert.False(model.IsCommandLineShown);
                    Assert.False(model.Settings.AskBeforeHidingCommandLine);
                    Assert.False(GlobalSettings.Load(settingsPath).AskBeforeHidingCommandLine);
                    Assert.True(model.IsCommandRunning);

                    // With setting false, clicking the cross again hides immediately with no call to the hook.
                    Assert.True(model.RunKey("Ctrl+9"));
                    Assert.True(model.IsCommandLineShown);
                    model.CloseCommandLineFromButton();
                    Assert.Equal(3, calls);
                    Assert.False(model.IsCommandLineShown);

                    // Typed COMMANDLINEHIDE also never calls the hook even if AskBeforeHidingCommandLine is true.
                    model.ChangeSettings(s => s.AskBeforeHidingCommandLine = true, "test reset");
                    Assert.True(model.RunKey("Ctrl+9"));
                    model.Escape();
                    model.Execute("COMMANDLINEHIDE");
                    Assert.False(model.IsCommandLineShown);
                    Assert.Equal(3, calls);
                }
            });
        }

        [Fact]
        public void PromptMarkMenu_ListsRecentCommandsNewestAtBottom_AndDisabledPlaceholderWhenEmpty()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    _ = PackUriHelper.UriSchemePack;
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    model.OpenDocument(
                        CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder.FullPath, "a.dxf"))
                    );
                    var workspace = new CadWorkspace { DataContext = model };

                    try
                    {
                        Layout(workspace, 1280, 720);

                        // Empty list: caption + disabled "No recent commands".
                        ContextMenu emptyMenu = workspace.BuildRecentCommandsMenu();
                        Assert.NotNull(emptyMenu);
                        Assert.Equal(PlacementMode.Top, emptyMenu.Placement);
                        Assert.Equal(190.0, emptyMenu.MinWidth);
                        List<MenuItem> emptyItems = emptyMenu.Items.OfType<MenuItem>().ToList();
                        Assert.Equal(2, emptyItems.Count);
                        Assert.Equal("Recent commands", emptyItems[0].Header);
                        Assert.False(emptyItems[0].IsEnabled);
                        Assert.Equal("No recent commands", emptyItems[1].Header);
                        Assert.False(emptyItems[1].IsEnabled);

                        // Populate RecentCommands as ["COPY", "MOVE", "DIMLINEAR"] (newest first in model).
                        model.Settings.NoteRecentCommand("DIMLINEAR");
                        model.Settings.NoteRecentCommand("MOVE");
                        model.Settings.NoteRecentCommand("COPY");
                        Assert.Equal(new[] { "COPY", "MOVE", "DIMLINEAR" }, model.RecentCommands);

                        // Menu lists caption, DIMLINEAR, MOVE, COPY (newest at bottom nearest the input).
                        ContextMenu menu = workspace.BuildRecentCommandsMenu();
                        List<MenuItem> items = menu.Items.OfType<MenuItem>().ToList();
                        Assert.Equal(
                            new object[] { "Recent commands", "DIMLINEAR", "MOVE", "COPY" },
                            items.Select(i => i.Header).ToArray()
                        );
                        Assert.False(items[0].IsEnabled);
                        Assert.True(items[1].IsEnabled);
                        Assert.True(items[2].IsEnabled);
                        Assert.True(items[3].IsEnabled);

                        // Picking MOVE runs MOVE.
                        items[2].Command.Execute(null);
                        Assert.True(model.IsCommandRunning);
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void CommandLineCloseWindow_RendersAt400Wide_WithSpecCopyAndButtons()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;
                var dialog = new CommandLineCloseWindow();

                try
                {
                    Assert.Equal(400.0, dialog.Width);
                    Assert.Equal("Command Line - Close Window", dialog.Title);

                    FrameworkElement body = dialog.Body;
                    body.Measure(new Size(400, double.PositiveInfinity));
                    double h = Math.Ceiling(body.DesiredSize.Height);
                    body.Arrange(new Rect(0, 0, 400, h));
                    body.UpdateLayout();

                    List<TextBlock> texts = RibbonWave4Harness.Descendants(body).OfType<TextBlock>().ToList();
                    Assert.Contains(texts, t => t.Text == "Do you want to close the command line?");
                    Assert.Contains(texts, t =>
                        t.Text
                        == "To show it again, press Ctrl+9, type COMMANDLINE, or click View tab › Palettes panel › Command Line."
                    );

                    CheckBox check = RibbonWave4Harness.Descendants(body).OfType<CheckBox>().Single();
                    Assert.Equal("Do not show this message again", check.Content);
                    Assert.False(check.IsChecked == true);

                    List<Button> footerButtons = RibbonWave4Harness
                        .Descendants(body)
                        .OfType<Button>()
                        .Where(b => "Yes".Equals(b.Content) || "No".Equals(b.Content))
                        .ToList();
                    Assert.Equal(2, footerButtons.Count);
                    Assert.Equal("Yes", footerButtons[0].Content);
                    Assert.True(footerButtons[0].IsDefault);
                    Assert.Equal("No", footerButtons[1].Content);
                    Assert.True(footerButtons[1].IsCancel);

                    SaveElementShotIfRequested(body, 400, h, "ui07-close-dialog.png");
                }
                finally
                {
                    dialog.Close();
                }
            });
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

        private static void SaveWorkspaceBottomShotIfRequested(
            CadWorkspace workspace,
            double width,
            double height,
            int stripHeight,
            string fileName
        )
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
            int cropH = Math.Min(stripHeight, h);
            var cropped = new CroppedBitmap(full, new Int32Rect(0, h - cropH, w, cropH));
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(cropped));

            using (FileStream stream = File.Create(Path.Combine(dir, fileName)))
            {
                encoder.Save(stream);
            }
        }

        private static void SaveElementShotIfRequested(
            FrameworkElement element,
            double width,
            double height,
            string fileName
        )
        {
            string dir = Environment.GetEnvironmentVariable("UICD_SHOTS_DIR");

            if (string.IsNullOrWhiteSpace(dir))
            {
                return;
            }

            Directory.CreateDirectory(dir);
            int w = (int)Math.Ceiling(width);
            int h = (int)Math.Ceiling(height);
            var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(element);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));

            using (FileStream stream = File.Create(Path.Combine(dir, fileName)))
            {
                encoder.Save(stream);
            }
        }
    }
}
