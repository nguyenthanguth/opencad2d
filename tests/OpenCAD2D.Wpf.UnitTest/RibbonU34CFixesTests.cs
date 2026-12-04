using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using GeometryHelper.Dxf;
using OpenCAD2D.Plugins;
using OpenCAD2D.Wpf.Plugins;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.RibbonTabHarness;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Package u34c ribbon fixes from uireview-u34: Annotate Text Angle (DIMTEDIT \ A, U34-06), View Drafting toggles disabled
    /// with no drawing open (U34-08), ShowOnDisabled tooltips on Annotate and View ribbon boxes (U34-09), Model Viewports and
    /// Views Model/Layout disabled in the Block Editor (U34-03), Parameters Manager as a BigToggle bound to IsParametersShown
    /// (U34-07), and Manage Load Plugin / Load Python enabled only when attached with a drawing open (U34-12).
    /// </summary>
    public sealed class RibbonU34CFixesTests
    {
        // ---- U34-06: Annotate > Dimensions > Text Angle runs DIMTEDIT \ A with its tooltip

        [Fact]
        public void AnnotateDimensionsTextAngle_RunsDimteditAngleWithTooltip_AndRotatesPickedDimensionText()
        {
            OnTab(
                m => m.AnnotateTab,
                Full,
                (model, workspace, strip) =>
                {
                    model.Execute("DIMLINEAR");
                    model.Execute("0,0");
                    model.Execute("100,0");
                    model.Execute("50,-40");
                    Assert.False(model.IsCommandRunning);
                    string handle = Assert
                        .Single(model.Document.Database.ModelSpace.OfType<DxfRotatedDimension>())
                        .Handle;

                    RibbonPanel dimensions = Panel(strip, "Dimensions");
                    OpenSlideOut(dimensions);
                    List<FrameworkElement> tiles = SlideOutControls(dimensions)
                        .OrderBy(c => Left(c, dimensions.SlideOut))
                        .ToList();
                    var textAngle = Assert.IsAssignableFrom<ButtonBase>(
                        Assert.Single(tiles, t => NameOf(t) == "Text Angle")
                    );

                    Assert.Same(model.StartCommandWithOptionCommand, textAngle.Command);
                    Assert.Equal("DIMTEDIT \\ A", textAngle.CommandParameter);
                    Assert.Equal("Text Angle (DIMTEDIT, Angle)", textAngle.ToolTip);

                    Press(textAngle);

                    Assert.True(model.IsCommandRunning);
                    Assert.Equal("Select dimension:", model.Prompt);

                    model.Session.FeedSelection(new[] { handle });

                    Assert.True(model.IsCommandRunning);
                    Assert.Contains("angle", model.Prompt, StringComparison.OrdinalIgnoreCase);

                    model.Execute("30");

                    Assert.False(model.IsCommandRunning, model.Prompt);
                    var dim = (DxfRotatedDimension)model.Document.FindEntity(handle);
                    Assert.Equal(Math.PI / 6.0, dim.TextRotation, 9);
                }
            );
        }

        // ---- U34-08: View > Drafting toggles are disabled with no drawing open

        [Fact]
        public void ViewDraftingToggles_AreDisabledWithNoDrawing_AndEnabledOnceADrawingOpens()
        {
            using (var folder = new TestFolder())
            {
                PythonWindowKit.OnWindowThread(() =>
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    var workspace = new CadWorkspace { DataContext = model };
                    LetGoOfTheWindow(model);
                    model.SelectedTab = model.ViewTab;

                    try
                    {
                        Layout(workspace, 3200);
                        Pump(workspace);

                        RibbonStrip strip = StripOf(workspace, model.ViewTab.TabContent);
                        RibbonPanel drafting = Panel(strip, "Drafting");
                        List<ToggleButton> toggles = BodyControls(drafting).OfType<ToggleButton>().ToList();

                        Assert.Equal(new[] { "Grid", "Snap", "Ortho", "Polar", "Osnap" }, toggles.Select(NameOf));
                        Assert.False(model.HasDocument);
                        Assert.All(toggles, t => Assert.False(t.IsEnabled, NameOf(t) + " is enabled with no drawing."));
                        Assert.All(toggles, t =>
                            Assert.True(
                                ToolTipService.GetShowOnDisabled(t),
                                NameOf(t) + " has no ShowOnDisabled tooltip."
                            )
                        );

                        model.NewDrawing();
                        Pump(workspace);

                        Assert.True(model.HasDocument);
                        Assert.All(toggles, t =>
                            Assert.True(t.IsEnabled, NameOf(t) + " stayed disabled with a drawing.")
                        );
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                });
            }
        }

        // ---- U34-09: ShowOnDisabled tooltips on Annotate and View ribbon boxes

        [Fact]
        public void AnnotateAndViewRibbonBoxes_ShowTooltipsWhenDisabled()
        {
            using (var folder = new TestFolder())
            {
                PythonWindowKit.OnWindowThread(() =>
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    var workspace = new CadWorkspace { DataContext = model };
                    LetGoOfTheWindow(model);

                    try
                    {
                        model.SelectedTab = model.AnnotateTab;
                        Layout(workspace, 3200);
                        Pump(workspace);

                        RibbonStrip annotate = StripOf(workspace, model.AnnotateTab.TabContent);
                        RibbonPanel text = Panel(annotate, "Text");
                        OpenSlideOut(text);
                        var boxes = new List<FrameworkElement>();
                        boxes.AddRange(
                            Descendants(text.SlideOut)
                                .OfType<FrameworkElement>()
                                .Where(e => (e is ComboBox || e is TextBox) && !InsideCompound(e))
                        );

                        foreach (string title in new[] { "Text", "Dimensions", "Leaders", "Tables" })
                        {
                            boxes.AddRange(
                                Descendants(Panel(annotate, title).Body)
                                    .OfType<FrameworkElement>()
                                    .Where(e => (e is ComboBox || e is TextBox) && !InsideCompound(e))
                            );
                        }

                        Assert.Equal(8, boxes.Count);
                        Assert.All(boxes, box =>
                        {
                            Assert.False(box.IsEnabled, NameOf(box) + " should be disabled with no drawing.");
                            Assert.False(string.IsNullOrEmpty(box.ToolTip as string), NameOf(box) + " has no tooltip.");
                            Assert.True(
                                ToolTipService.GetShowOnDisabled(box),
                                NameOf(box) + " does not set ToolTipService.ShowOnDisabled."
                            );
                        });

                        model.SelectedTab = model.ViewTab;
                        Layout(workspace, 3200);
                        Pump(workspace);

                        RibbonStrip view = StripOf(workspace, model.ViewTab.TabContent);
                        List<FrameworkElement> viewBoxes = Descendants(Panel(view, "Named Views").Body)
                            .OfType<FrameworkElement>()
                            .Where(e => (e is ComboBox || e is TextBox) && !InsideCompound(e))
                            .ToList();

                        Assert.Single(viewBoxes);
                        Assert.All(viewBoxes, box =>
                        {
                            Assert.False(box.IsEnabled, NameOf(box) + " should be disabled with no drawing.");
                            Assert.False(string.IsNullOrEmpty(box.ToolTip as string), NameOf(box) + " has no tooltip.");
                            Assert.True(
                                ToolTipService.GetShowOnDisabled(box),
                                NameOf(box) + " does not set ToolTipService.ShowOnDisabled."
                            );
                        });
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                });
            }
        }

        // ---- U34-03: Model Viewports and Views > Model/Layout are disabled in the Block Editor

        [Fact]
        public void ModelViewportsAndViewsButtons_AreDisabledInBlockEditor_AndReenabledAfterBclose()
        {
            OnTab(
                m => m.ViewTab,
                Full,
                (model, workspace, strip) =>
                {
                    var viewRibbon = (ViewRibbonViewModel)model.ViewTab.TabContent;
                    RibbonPanel viewports = Panel(strip, "Model Viewports");
                    List<FrameworkElement> vpControls = BodyControls(viewports);
                    var configuration = (ButtonBase)vpControls[0];
                    ButtonBase arrow = SplitArrowOf(configuration);
                    RibbonPanel views = Panel(strip, "Views");
                    List<FrameworkElement> spaceButtons = BodyControls(views);

                    Assert.Equal(
                        new[] { "Viewport Configuration", "Named", "Join", "Restore" },
                        vpControls.Select(NameOf)
                    );
                    Assert.NotNull(arrow);
                    Assert.Equal(new[] { "Model", "Layout" }, spaceButtons.Select(NameOf));

                    // Model space outside Block Editor: everything enabled.
                    Assert.True(viewRibbon.CanUseModelViewports);
                    Assert.All(vpControls, c => Assert.True(c.IsEnabled, NameOf(c) + " should be enabled in model."));
                    Assert.True(arrow.IsEnabled);
                    Assert.All(spaceButtons, c => Assert.True(c.IsEnabled, NameOf(c) + " should be enabled in model."));
                    Assert.True(viewRibbon.ModelSpaceCommand.CanExecute(null));
                    Assert.True(viewRibbon.LayoutCommand.CanExecute(null));

                    // Enter Block Editor: IsModelSpace stays true, but Model Viewports and Views > Model/Layout turn off.
                    model.Execute("-BEDIT");
                    model.Execute("B1");
                    model.SelectedTab = model.ViewTab;
                    Layout(workspace, 3200);
                    Pump(workspace);

                    strip = StripOf(workspace, model.ViewTab.TabContent);
                    vpControls = BodyControls(Panel(strip, "Model Viewports"));
                    arrow = SplitArrowOf((ButtonBase)vpControls[0]);
                    spaceButtons = BodyControls(Panel(strip, "Views"));

                    Assert.True(model.IsBlockEditing);
                    Assert.True(model.IsModelSpace);
                    Assert.False(viewRibbon.CanUseModelViewports);
                    Assert.All(vpControls, c => Assert.False(c.IsEnabled, NameOf(c) + " stayed enabled in BEDIT."));
                    Assert.False(arrow.IsEnabled);
                    Assert.All(spaceButtons, c => Assert.False(c.IsEnabled, NameOf(c) + " stayed enabled in BEDIT."));
                    Assert.False(viewRibbon.ModelSpaceCommand.CanExecute(null));
                    Assert.False(viewRibbon.LayoutCommand.CanExecute(null));

                    // Leave Block Editor: back in model space, everything re-enabled.
                    model.Execute("BCLOSE");
                    model.Execute("D");
                    model.SelectedTab = model.ViewTab;
                    Layout(workspace, 3200);
                    Pump(workspace);

                    strip = StripOf(workspace, model.ViewTab.TabContent);
                    vpControls = BodyControls(Panel(strip, "Model Viewports"));
                    arrow = SplitArrowOf((ButtonBase)vpControls[0]);
                    spaceButtons = BodyControls(Panel(strip, "Views"));

                    Assert.False(model.IsBlockEditing);
                    Assert.True(viewRibbon.CanUseModelViewports);
                    Assert.All(vpControls, c => Assert.True(c.IsEnabled, NameOf(c) + " stayed off after BCLOSE."));
                    Assert.True(arrow.IsEnabled);
                    Assert.All(spaceButtons, c => Assert.True(c.IsEnabled, NameOf(c) + " stayed off after BCLOSE."));
                    Assert.True(viewRibbon.ModelSpaceCommand.CanExecute(null));
                    Assert.True(viewRibbon.LayoutCommand.CanExecute(null));

                    // On a layout tab: Model Viewports off, Views > Model/Layout still enabled.
                    model.SelectSpace(model.Document.Spaces.Single(s => s.Name == "Layout1"));
                    Pump(workspace);

                    Assert.False(viewRibbon.CanUseModelViewports);
                    Assert.All(vpControls, c => Assert.False(c.IsEnabled, NameOf(c) + " stayed on in Layout."));
                    Assert.False(arrow.IsEnabled);
                    Assert.All(spaceButtons, c => Assert.True(c.IsEnabled, NameOf(c) + " turned off in Layout."));
                    Assert.True(viewRibbon.ModelSpaceCommand.CanExecute(null));
                    Assert.True(viewRibbon.LayoutCommand.CanExecute(null));
                }
            );
        }

        [Fact]
        public void ViewModelSpaceAndLayoutCommands_CannotExecuteWithNoDrawingOpen()
        {
            var model = new MainViewModel();
            var viewRibbon = (ViewRibbonViewModel)model.ViewTab.TabContent;

            Assert.False(viewRibbon.CanUseModelViewports);
            Assert.False(viewRibbon.ModelSpaceCommand.CanExecute(null));
            Assert.False(viewRibbon.LayoutCommand.CanExecute(null));
        }

        // ---- U34-07: Parametric > Manage > Parameters Manager is a BigToggle reflecting IsParametersShown

        [Fact]
        public void ParametricParametersManager_IsBigToggleReflectingPaletteOpenState()
        {
            OnTab(
                m => m.ParametricTab,
                Full,
                (model, workspace, strip) =>
                {
                    var shown = new List<bool>();
                    ParametersPaletteViewModel palette = null;
                    model.ShowParameters = (p, show) =>
                    {
                        palette = p;
                        shown.Add(show);
                    };

                    RibbonPanel manage = Panel(strip, "Manage");
                    List<FrameworkElement> controls = BodyControls(manage);
                    var toggle = Assert.IsAssignableFrom<ToggleButton>(
                        Assert.Single(controls, c => NameOf(c) == "Parameters Manager")
                    );

                    Assert.Equal(LargeHeight, toggle.ActualHeight, 0.5);
                    Assert.Same(model.StartCommandCommand, toggle.Command);
                    Assert.Equal("PARAMETERS", toggle.CommandParameter);
                    Assert.False(toggle.IsChecked);

                    RibbonWave4Harness.Click(toggle);

                    Assert.Equal(new[] { true }, shown);
                    Assert.True(model.IsParametersShown);
                    Assert.True(toggle.IsChecked);

                    RibbonWave4Harness.Click(toggle);

                    Assert.Equal(new[] { true, false }, shown);
                    Assert.False(model.IsParametersShown);
                    Assert.False(toggle.IsChecked);
                    Assert.Contains("Command: PARAMETERSCLOSE", model.History);

                    // External close (palette's X) unchecks the toggle as well.
                    RibbonWave4Harness.Click(toggle);
                    Assert.True(toggle.IsChecked);
                    palette.NoteClosed();
                    Pump(toggle);
                    Assert.False(toggle.IsChecked);
                }
            );
        }

        // ---- U34-12: Manage > Applications > Load Plugin / Load Python enabled only when attached

        [Fact]
        public void ManageLoadPluginAndLoadPython_AreEnabledOnlyWhenAttachedWithDocument()
        {
            using (var folder = new TestFolder())
            {
                string file = folder.Write("room.dxf", TestFiles.Room(out _, out _));

                PythonWindowKit.OnWindowThread(() =>
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    Assert.True(model.Open(file));
                    var workspace = new CadWorkspace { DataContext = model };
                    LetGoOfTheWindow(model);
                    model.SelectedTab = model.ManageTab;

                    using (
                        var manager = new CadPluginManager(
                            new CadPluginAssemblyLoader(),
                            Path.Combine(folder.FullPath, "plugins"),
                            Path.Combine(folder.FullPath, "plugins.json"),
                            Path.Combine(folder.FullPath, "copies")
                        )
                    )
                    {
                        try
                        {
                            Layout(workspace, 3200);
                            Pump(workspace);

                            var ribbon = (ManageRibbonViewModel)model.ManageTab.TabContent;
                            RibbonStrip strip = StripOf(workspace, ribbon);
                            List<FrameworkElement> controls = BodyControls(Panel(strip, "Applications"));
                            var loadPlugin = Assert.IsAssignableFrom<ButtonBase>(
                                Assert.Single(controls, c => NameOf(c) == "Load Plugin")
                            );
                            var loadPython = Assert.IsAssignableFrom<ButtonBase>(
                                Assert.Single(controls, c => NameOf(c) == "Load Python")
                            );

                            // Neither plugins nor Python attached: both disabled, with disabled tooltips enabled.
                            Assert.False(ribbon.CanLoadPlugin);
                            Assert.False(ribbon.CanLoadPython);
                            Assert.False(loadPlugin.IsEnabled);
                            Assert.False(loadPython.IsEnabled);
                            Assert.True(ToolTipService.GetShowOnDisabled(loadPlugin));
                            Assert.True(ToolTipService.GetShowOnDisabled(loadPython));

                            // Attach plugins: Load Plugin enables; Load Python stays disabled.
                            model.UsePlugins(manager, loadAtStart: false);
                            Pump(workspace);

                            Assert.True(ribbon.CanLoadPlugin);
                            Assert.False(ribbon.CanLoadPython);
                            Assert.True(loadPlugin.IsEnabled);
                            Assert.False(loadPython.IsEnabled);

                            // Attach Python: Load Python enables as well.
                            var setup = new PythonToolSetup
                            {
                                Environments = new PythonEnvironments(
                                    Path.Combine(folder.FullPath, "envs"),
                                    Path.Combine(folder.FullPath, "base"),
                                    PythonEnvTestSupport.AppPython,
                                    PythonEnvTestSupport.ShippedWheels
                                ),
                                MakeHost = (host, dispatcher) =>
                                    new CadToolHost(
                                        host,
                                        dispatcher,
                                        PythonEnvTestSupport.Library,
                                        Guid.NewGuid().ToString("N").Substring(0, 8)
                                    ),
                            };
                            model.UsePython(workspace.Dispatcher, setup);
                            Pump(workspace);

                            Assert.True(ribbon.CanLoadPlugin);
                            Assert.True(ribbon.CanLoadPython);
                            Assert.True(loadPlugin.IsEnabled);
                            Assert.True(loadPython.IsEnabled);

                            // Close the drawing: both turn off again even while plugins and Python remain attached.
                            Assert.True(model.CloseDocument());
                            Pump(workspace);

                            Assert.False(model.HasDocument);
                            Assert.False(ribbon.CanLoadPlugin);
                            Assert.False(ribbon.CanLoadPython);
                            Assert.False(loadPlugin.IsEnabled);
                            Assert.False(loadPython.IsEnabled);
                        }
                        finally
                        {
                            model.DisposePython();
                            workspace.DrawingCanvas.Dispose();
                        }
                    }
                });
            }
        }
    }
}
