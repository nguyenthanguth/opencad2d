using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.RibbonTabHarness;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Express Tools tab of the ribbon, as AutoCAD 2021's: always there, between the plugins' tabs and Settings, each button
    /// running its command.
    /// </summary>
    public class RibbonExpressTabTests
    {
        private static readonly string[] Titles =
        {
            "Blocks",
            "Text",
            "Modify",
            "Layout",
            "Draw",
            "Dimension",
            "Tools",
        };

        #region The tab's place

        [Fact]
        public void TheTabStandsAfterPluginsAndThePluginTabs_AndBeforeSettings()
        {
            OnExpressTab(
                (model, workspace, strip) =>
                {
                    ToggleButton tab = TabButton(workspace, "Express Tools");
                    var row = (Panel)VisualTreeHelper.GetParent(tab);
                    List<System.Windows.UIElement> children = row.Children.Cast<System.Windows.UIElement>().ToList();
                    int plugins = children.IndexOf(TabButton(workspace, "Plugins"));
                    int added = children.FindIndex(c =>
                        c is ContentControl content
                        && c is not ToggleButton
                        && ReferenceEquals(content.Content, model.PluginTabs)
                    );
                    int express = children.IndexOf(tab);
                    int settings = children.IndexOf(TabButton(workspace, "Settings"));

                    Assert.True(plugins >= 0 && added > plugins, plugins + " " + added);
                    Assert.Equal(added + 1, express);
                    Assert.Equal(express + 1, settings);
                    Assert.Equal("Express Tools", model.ExpressToolsTab.TabHeader);
                }
            );
        }

        [Fact]
        public void TheTabIsThereWithNoDrawing_InALayout_AndInTheBlockEditor()
        {
            OnExpressTab(
                (model, workspace, strip) =>
                {
                    ToggleButton tab = TabButton(workspace, "Express Tools");
                    Assert.True(model.ExpressToolsTab.IsTabVisible);

                    model.SelectSpace(model.Document.Spaces.First(s => !s.IsModel));
                    Assert.True(model.ExpressToolsTab.IsTabVisible);
                    Assert.Same(model.ExpressToolsTab, model.SelectedTab);

                    model.Execute("-BEDIT");
                    model.Execute("DOOR");
                    Assert.True(model.IsBlockEditing);
                    Assert.True(model.ExpressToolsTab.IsTabVisible);
                    model.SelectedTab = model.ExpressToolsTab;
                    Assert.Same(model.ExpressToolsTab, model.SelectedTab);
                    model.Execute("BCLOSE");
                    model.Execute("Discard");

                    model.AskSaveChanges = d => CadSaveChoice.DontSave;
                    Assert.True(model.CloseDocument());
                    Assert.False(model.HasDocument);
                    Layout(workspace, 1600);
                    Assert.True(model.ExpressToolsTab.IsTabVisible);
                    Assert.Equal(System.Windows.Visibility.Visible, tab.Visibility);
                }
            );
        }

        #endregion

        #region The buttons

        [Fact]
        public void TheTabHoldsItsSevenPanels_AndEveryButtonRunsItsCommand()
        {
            OnExpressTab(
                (model, workspace, strip) =>
                {
                    Assert.Equal(Titles, Panels(strip).Select(p => p.Title));
                    Assert.All(Panels(strip), p => Assert.Null(p.Launcher));
                    Assert.All(Panels(strip), p => Assert.Null(p.SlideOut));

                    string[] commands = Panels(strip).SelectMany(BodyControls).Select(CommandWord).ToArray();
                    Assert.Equal(
                        new[]
                        {
                            "BURST",
                            "BLOCKREPLACE",
                            "XLIST",
                            "BLOCKTOXREF",
                            "NCOPY",
                            "BCOUNT",
                            "TXTEXP",
                            "TXT2MTXT",
                            "TCOUNT",
                            "TCIRCLE",
                            "TEXTMASK",
                            "TEXTUNMASK",
                            "COPYM",
                            "MOCORO",
                            "FLATTEN",
                            "CLIPIT",
                            "EXOFFSET",
                            "ALIGNSPACE",
                            "LAYOUTMERGE",
                            "VPSCALE",
                            "BREAKLINE",
                            "SUPERHATCH",
                            "QLATTACH",
                            "DIMIM",
                            "DIMEX",
                            "ALIASEDIT",
                            "SYSVDLG",
                        },
                        commands
                    );
                    AssertEveryButtonStartsItsCommand(model, strip);
                }
            );
        }

        [Fact]
        public void TheButtonsAreSizedAndNamedAsTheDesignHasThem()
        {
            OnExpressTab(
                (model, workspace, strip) =>
                {
                    List<System.Windows.FrameworkElement> controls = Panels(strip).SelectMany(BodyControls).ToList();
                    Assert.Equal(
                        new[]
                        {
                            "Explode Attributes to Text (BURST)",
                            "Replace Block with Another Block (BLOCKREPLACE)",
                            "List Nested Object Properties (XLIST)",
                            "Convert Block to Xref (BLOCKTOXREF)",
                            "Copy Nested Objects (NCOPY)",
                            "Count Blocks (BCOUNT)",
                            "Explode Text (TXTEXP)",
                            "Convert Text to Mtext (TXT2MTXT)",
                            "Automatic Text Numbering (TCOUNT)",
                            "Enclose Text in Object (TCIRCLE)",
                            "Mask Text (TEXTMASK)",
                            "Unmask Text (TEXTUNMASK)",
                            "Copy Multiple: Repeat, Array, Divide, Measure (COPYM)",
                            "Move, Copy, Rotate and Scale (MOCORO)",
                            "Flatten Objects (FLATTEN)",
                            "Extended Clip (CLIPIT)",
                            "Extended Offset (EXOFFSET)",
                            "Align Space (ALIGNSPACE)",
                            "Merge Layouts (LAYOUTMERGE)",
                            "List Viewport Scale (VPSCALE)",
                            "Break-line Symbol (BREAKLINE)",
                            "Super Hatch (SUPERHATCH)",
                            "Attach Leader to Annotation (QLATTACH)",
                            "Import Dimension Style (DIMIM)",
                            "Export Dimension Style (DIMEX)",
                            "Command Aliases (ALIASEDIT)",
                            "System Variables (SYSVDLG)",
                        },
                        controls.Select(c => (string)c.ToolTip)
                    );
                    Assert.Equal(
                        controls.Select(c => (string)c.ToolTip),
                        controls.Select(c => AutomationProperties.GetName(c))
                    );
                    Assert.Equal(
                        new[]
                        {
                            "Explode\nAttributes",
                            "Replace\nBlock",
                            "List Properties",
                            "Convert to Xref",
                            "Copy Nested Objects",
                            "Count Blocks",
                            "Modify\nText",
                            "Convert to Mtext",
                            "Auto Number",
                            "Enclose in Object",
                            "Text Mask",
                            "Unmask Text",
                            "Copy Multiple",
                            "Move Copy Rotate",
                            "Flatten Objects",
                            "Extended Clip",
                            "Extended Offset",
                            "Align Space",
                            "Merge Layouts",
                            "List Viewport Scale",
                            "Break-line\nSymbol",
                            "Super Hatch",
                            "Attach Leader",
                            "Import Style",
                            "Export Style",
                            "Command\nAliases",
                            "System Variables",
                        },
                        controls.Select(c => (string)((ContentControl)c).Content)
                    );

                    // Large: Explode Attributes, Replace Block, the split, Break-line Symbol, Super Hatch and Command Aliases; the others
                    // small.
                    Assert.Equal(
                        new[]
                        {
                            72,
                            72,
                            22,
                            22,
                            22,
                            22,
                            72,
                            22,
                            22,
                            22,
                            22,
                            22,
                            22,
                            22,
                            22,
                            22,
                            22,
                            22,
                            22,
                            22,
                            72,
                            72,
                            24,
                            22,
                            22,
                            72,
                            22,
                        },
                        controls.Select(c => (int)Math.Round(LargeHeightOf(c)))
                    );
                }
            );
        }

        [Theory]
        [InlineData("BURST")]
        [InlineData("BLOCKREPLACE")]
        [InlineData("XLIST")]
        [InlineData("BLOCKTOXREF")]
        [InlineData("NCOPY")]
        [InlineData("BCOUNT")]
        [InlineData("TXTEXP")]
        [InlineData("TXT2MTXT")]
        [InlineData("TCOUNT")]
        [InlineData("TCIRCLE")]
        [InlineData("TEXTMASK")]
        [InlineData("TEXTUNMASK")]
        [InlineData("COPYM")]
        [InlineData("MOCORO")]
        [InlineData("FLATTEN")]
        [InlineData("CLIPIT")]
        [InlineData("EXOFFSET")]
        [InlineData("ALIGNSPACE")]
        [InlineData("LAYOUTMERGE")]
        [InlineData("VPSCALE")]
        [InlineData("BREAKLINE")]
        [InlineData("SUPERHATCH")]
        [InlineData("QLATTACH")]
        [InlineData("DIMIM")]
        [InlineData("DIMEX")]
        public void AButtonStartsItsCommandOnTheCommandLine(string command)
        {
            OnExpressTab(
                (model, workspace, strip) =>
                {
                    var button = (ButtonBase)
                        Panels(strip).SelectMany(BodyControls).Single(c => CommandWord(c) == command);
                    int before = model.History.Count;
                    Press(button);
                    Assert.Contains("Command: " + command, model.History.Skip(before));
                    model.Escape();
                }
            );
        }

        [Fact]
        public void CommandAliasesAndSystemVariablesOpenTheirDialogs()
        {
            OnExpressTab(
                (model, workspace, strip) =>
                {
                    var asked = new List<string>();
                    int variables = 0;
                    model.SettingsRequested += (s, category) => asked.Add(category);
                    model.ShowSystemVariables = dialog =>
                    {
                        variables++;
                        dialog.Dispose();
                    };

                    Press(Button(strip, "ALIASEDIT"));
                    Press(Button(strip, "SYSVDLG"));

                    Assert.Equal(new[] { "Shortcuts" }, asked);
                    Assert.Equal(1, variables);
                }
            );
        }

        #endregion

        #region The Modify Text split

        [Fact]
        public void TheSplitHoldsTheWaysToModifyText_AndKeepsTheItemLastUsedOnTop()
        {
            OnExpressTab(
                (model, workspace, strip) =>
                {
                    var main = (Button)Button(strip, "TXTEXP");
                    ButtonBase arrow = SplitArrowOf(main);
                    Assert.NotNull(arrow);
                    Assert.Equal("Modify\nText▾", Label((System.Windows.DependencyObject)arrow));
                    Assert.Equal("Modify Text: Explode, Change Case, Rotate, Fit, Justify", arrow.ToolTip);

                    List<MenuItem> items = MenuOf(arrow);
                    Assert.Equal(new[] { "Explode", "Change Case", "Rotate", "Fit", "Justify" }, items.Select(Norm));
                    Assert.Equal(
                        new[] { "TXTEXP", "TCASE", "TORIENT", "TEXTFIT", "JUSTIFYTEXT" },
                        items.Select(i => i.InputGestureText)
                    );
                    PickEach(model, items);

                    object explodeIcon = items[0].Tag;
                    Pick(items[2]);
                    model.Escape();
                    Assert.Equal("Modify\nText", main.Content);
                    Assert.Equal("TORIENT", main.CommandParameter);
                    Assert.Equal("Rotate Text (TORIENT)", main.ToolTip);
                    Assert.Equal("Rotate Text (TORIENT)", AutomationProperties.GetName(main));
                    Assert.Same(items[2].Tag, main.Tag);
                    Assert.NotSame(explodeIcon, main.Tag);

                    int before = model.History.Count;
                    Press(main);
                    Assert.Contains("Command: TORIENT", model.History.Skip(before));
                    model.Escape();

                    // The choice stays through another tab and back.
                    object rotateIcon = main.Tag;
                    model.SelectedTab = model.ViewTab;
                    Layout(workspace, 1600);
                    model.SelectedTab = model.ExpressToolsTab;
                    Layout(workspace, 1600);
                    var again = (Button)Button(StripOf(workspace, model.ExpressToolsTab.TabContent), "TORIENT");
                    Assert.NotSame(main, again);
                    Assert.Equal("Modify\nText", again.Content);
                    Assert.Equal("Rotate Text (TORIENT)", again.ToolTip);
                    Assert.Same(rotateIcon, again.Tag);
                    Assert.NotNull(again.Tag);
                }
            );
        }

        #endregion

        #region No drawing

        [Fact]
        public void WithNoDrawingOnlyCommandAliasesStaysEnabled()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                var model = new MainViewModel();
                var workspace = new CadWorkspace { DataContext = model };
                LetGoOfTheWindow(model);
                model.SelectedTab = model.ExpressToolsTab;

                try
                {
                    Layout(workspace, 1600);
                    RibbonStrip strip = StripOf(workspace, model.ExpressToolsTab.TabContent);
                    List<System.Windows.FrameworkElement> controls = Panels(strip).SelectMany(BodyControls).ToList();
                    Assert.Equal(27, controls.Count);
                    Assert.Equal(new[] { "ALIASEDIT" }, controls.Where(c => c.IsEnabled).Select(CommandWord));
                    Assert.False(SplitArrowOf((ButtonBase)controls[6]).IsEnabled);

                    var asked = new List<string>();
                    model.SettingsRequested += (s, category) => asked.Add(category);
                    Press((ButtonBase)controls[25]);
                    model.Execute("_.aliasedit");
                    model.Settings.SetShortcuts(
                        model.Settings.Aliases,
                        model.Settings.Keys.Concat(
                            new[] { new KeyValuePair<string, string>("Ctrl+Shift+K", "ALIASEDIT") }
                        )
                    );
                    Assert.True(model.RunKey("Ctrl+Shift+K"));
                    Assert.Equal(new[] { "Shortcuts", "Shortcuts", "Shortcuts" }, asked);
                    Assert.DoesNotContain(model.History, l => l.StartsWith("No drawing", StringComparison.Ordinal));

                    // Edit Aliases of Manage runs the same command, so it is live too.
                    model.SelectedTab = model.ManageTab;
                    Layout(workspace, 1600);
                    RibbonStrip manage = StripOf(workspace, model.ManageTab.TabContent);
                    Assert.True(Button(manage, "ALIASEDIT").IsEnabled);
                    Assert.False(Button(manage, "SYSVDLG").IsEnabled);

                    // SYSVDLG needs a drawing as it did, so its button is greyed.
                    int shown = 0;
                    model.ShowSystemVariables = dialog => shown++;
                    model.Execute("SYSVDLG");
                    Assert.Equal(0, shown);
                    Assert.Contains(model.History, l => l.StartsWith("No drawing", StringComparison.Ordinal));
                }
                finally
                {
                    workspace.DrawingCanvas.Dispose();
                }
            });
        }

        #endregion

        #region Width

        [Fact]
        public void NothingCollapsesInAWindow960Wide()
        {
            OnTab(
                m => m.ExpressToolsTab,
                960,
                (model, workspace, strip) =>
                {
                    // The strip given 960 and then what a window 960 wide leaves it.
                    double around = workspace.ActualWidth - strip.ActualWidth;
                    Layout(workspace, 960);
                    Pump(workspace);
                    Assert.Equal(960 - around, strip.ActualWidth, 0.5);
                    // Narrow, the small buttons of Blocks, Modify, Layout and Dimension are their icons alone.
                    Assert.Equal("MFMMFMF", Sizes(strip));
                    Assert.All(Panels(strip), p =>
                        Assert.True(Left(p, strip) + p.ActualWidth <= strip.ActualWidth + 0.5, p.Title)
                    );

                    // The tab row too: Settings, the last tab of model space, ends inside the window.
                    ToggleButton settings = TabButton(workspace, "Settings");
                    Assert.True(Left(settings, workspace) + settings.ActualWidth <= 960);
                }
            );
        }

        #endregion

        private static ButtonBase Button(RibbonStrip strip, string command) =>
            (ButtonBase)Panels(strip).SelectMany(BodyControls).Single(c => CommandWord(c) == command);

        private static ToggleButton TabButton(CadWorkspace workspace, string header) =>
            Descendants(workspace).OfType<ToggleButton>().First(t => Equals(t.Content, header));

        private static void OnExpressTab(Action<MainViewModel, CadWorkspace, RibbonStrip> check) =>
            OnTab(m => m.ExpressToolsTab, Full, check);
    }
}
