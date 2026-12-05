using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Tests for D1 / U7 M2 clickable prompt keywords on the command line (D-D1..D-D5). Window-free (no window shown).
    /// </summary>
    public sealed class PromptKeywordsTests
    {
        [Fact]
        public void LineAtThirdPoint_ShowsClickableCloseAndUndoButtonsInCommandInput()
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
                        model.Execute("LINE");
                        model.Execute("0,0");
                        model.Execute("100,0");
                        model.Execute("100,100");
                        Layout(workspace, 1280, 720);

                        // Model PromptRuns has Close and Undo keyword runs and reconstructs Prompt verbatim.
                        Assert.Equal(model.Prompt, string.Concat(model.PromptRuns.Select(r => r.Text)));
                        List<PromptRunViewModel> keywords = model.PromptRuns.Where(r => r.IsKeyword).ToList();
                        Assert.Equal(new[] { "Close", "Undo" }, keywords.Select(k => k.Keyword));
                        Assert.Equal("C", keywords[0].Key);
                        Assert.Equal("lose", keywords[0].After);
                        Assert.Equal("U", keywords[1].Key);
                        Assert.Equal("ndo", keywords[1].After);

                        var commandInput = (FrameworkElement)workspace.FindName("CommandInput");
                        Assert.NotNull(commandInput);

                        List<Button> keywordButtons = RibbonWave4Harness
                            .Descendants(commandInput)
                            .OfType<Button>()
                            .Where(b =>
                                (AutomationProperties.GetName(b) ?? string.Empty).StartsWith(
                                    "Answer ",
                                    StringComparison.Ordinal
                                )
                            )
                            .ToList();

                        Assert.Equal(2, keywordButtons.Count);
                        Assert.Equal("Answer Close", AutomationProperties.GetName(keywordButtons[0]));
                        Assert.Equal("Answer Undo", AutomationProperties.GetName(keywordButtons[1]));
                        Assert.False(keywordButtons[0].Focusable);
                        Assert.Equal(18.0, keywordButtons[0].Height);

                        keywordButtons[0].Command.Execute(null);
                        Assert.False(model.IsCommandRunning);
                        Assert.EndsWith("[Close/Undo]: Close", model.History.Last(), StringComparison.Ordinal);
                        Assert.Empty(model.PromptRuns);
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void CirclePrompt_ClickingTtrDropsTypedCommandText_AndAdvancesToTtrPrompt()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    model.OpenDocument(
                        CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder.FullPath, "a.dxf"))
                    );

                    model.Execute("CIRCLE");
                    List<PromptRunViewModel> keywords = model.PromptRuns.Where(r => r.IsKeyword).ToList();
                    Assert.Equal(3, keywords.Count);
                    Assert.Equal(new[] { "3P", "2P", "T" }, keywords.Select(k => k.Key));

                    PromptRunViewModel ttr = keywords.Single(k =>
                        k.Keyword.StartsWith("Ttr", StringComparison.OrdinalIgnoreCase)
                    );
                    model.CommandText = "12";
                    ttr.Command.Execute(null);

                    Assert.Equal(string.Empty, model.CommandText);
                    Assert.True(model.IsCommandRunning);
                    Assert.Contains("first tangent", model.Prompt, StringComparison.OrdinalIgnoreCase);
                }
            });
        }

        [Fact]
        public void PromptWithNoBrackets_HasNoKeywordRuns_AndKeyPartRuleMatchesSpec()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    model.OpenDocument(
                        CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder.FullPath, "a.dxf"))
                    );

                    model.Execute("LINE");
                    Assert.Single(model.PromptRuns);
                    Assert.False(model.PromptRuns[0].IsKeyword);
                    Assert.Equal(model.Prompt, model.PromptRuns[0].Text);

                    PromptRunViewModel.SplitKeyPart("3P", out string b1, out string k1, out string a1);
                    Assert.Equal(string.Empty, b1);
                    Assert.Equal("3P", k1);
                    Assert.Equal(string.Empty, a1);

                    PromptRunViewModel.SplitKeyPart("2P", out string b2, out string k2, out string a2);
                    Assert.Equal(string.Empty, b2);
                    Assert.Equal("2P", k2);
                    Assert.Equal(string.Empty, a2);

                    PromptRunViewModel.SplitKeyPart("Ttr", out string b3, out string k3, out string a3);
                    Assert.Equal(string.Empty, b3);
                    Assert.Equal("T", k3);
                    Assert.Equal("tr", a3);

                    PromptRunViewModel.SplitKeyPart("mOde", out string b4, out string k4, out string a4);
                    Assert.Equal("m", b4);
                    Assert.Equal("O", k4);
                    Assert.Equal("de", a4);

                    PromptRunViewModel.SplitKeyPart("plain", out string b5, out string k5, out string a5);
                    Assert.Equal(string.Empty, b5);
                    Assert.Equal("p", k5);
                    Assert.Equal("lain", a5);
                }
            });
        }

        [Fact]
        public void LongZoomPrompt_WrapsToMultipleLines_KeepsInputAtLeast80_AndShrinksHistoryLines()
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
                        Layout(workspace, 960, 720);
                        int idleHistoryLines = workspace.HistoryLinesShown;
                        Assert.Equal(3, idleHistoryLines);

                        // Hide side panels so narrow canvas width forces ZOOM's long prompt to wrap.
                        model.Execute("ZOOM");
                        Layout(workspace, 600, 720);

                        var promptItems = (FrameworkElement)workspace.FindName("PromptItems");
                        var commandBox = (TextBox)workspace.FindName("CommandBox");
                        Assert.NotNull(promptItems);
                        Assert.NotNull(commandBox);

                        Assert.True(commandBox.ActualWidth >= 80.0 - 0.5, $"CommandBox width={commandBox.ActualWidth}");
                        Assert.True(
                            promptItems.ActualHeight > 22.0,
                            $"Expected wrap, height={promptItems.ActualHeight}"
                        );
                        Assert.True(
                            promptItems.ActualHeight <= 60.5,
                            $"Exceeded 3 lines, height={promptItems.ActualHeight}"
                        );
                        Assert.True(
                            workspace.HistoryLinesShown < idleHistoryLines,
                            $"Expected history lines < {idleHistoryLines}, got {workspace.HistoryLinesShown}"
                        );

                        // History stays plain text; ending ZOOM restores the 3 history lines.
                        model.Escape();
                        Layout(workspace, 600, 720);
                        Assert.Equal(idleHistoryLines, workspace.HistoryLinesShown);
                        Assert.IsType<TextBox>(workspace.HistoryText);
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });
        }

        private static void Layout(FrameworkElement element, double width, double height)
        {
            for (int pass = 0; pass < 3; pass++)
            {
                element.Measure(new Size(width, height));
                element.Arrange(new Rect(0, 0, width, height));
                element.UpdateLayout();
            }
        }
    }
}
