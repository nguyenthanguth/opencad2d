using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Tests for D3 / U7 M4 status bar controls, Customization menu, and narrow-width hiding (D-D10..D-D13). Window-free.
    /// </summary>
    public sealed class StatusBarControlsTests
    {
        [Fact]
        public void StatusBar_HasNewControlsInOrder_WithLwtShownAndQpScHiddenByDefault()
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

                        Assert.Equal(
                            new[]
                            {
                                "GRID",
                                "SNAP",
                                "DYN",
                                "ORTHO",
                                "POLAR",
                                "ISODRAFT",
                                "OTRACK",
                                "OSNAP",
                                "LWT",
                                "TPY",
                                "SC",
                                "QP",
                            },
                            model.Toggles.Select(t => t.Name)
                        );

                        Assert.True(model.Toggles.Single(t => t.Name == "ISODRAFT").HasArrow);
                        Assert.Equal(
                            "Isometric drafting (SNAPSTYL)",
                            model.Toggles.Single(t => t.Name == "ISODRAFT").ToolTip
                        );
                        Assert.True(model.Toggles.Single(t => t.Name == "LWT").IsShown);
                        Assert.False(model.Toggles.Single(t => t.Name == "QP").IsShown);
                        Assert.False(model.Toggles.Single(t => t.Name == "SC").IsShown);
                        Assert.False(model.Toggles.Single(t => t.Name == "TPY").IsShown);

                        Assert.NotNull(workspace.FindName("AnnotationVisibilityButton"));
                        Assert.NotNull(workspace.FindName("AutoScaleButton"));
                        Assert.NotNull(workspace.FindName("IsolateButton"));
                        Assert.NotNull(workspace.FindName("CleanScreenButton"));
                        Assert.NotNull(workspace.FindName("CustomizationButton"));
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void PressingStatusButtons_SetsBackingVariables_AndTypingVariablesMovesTheButtons()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    model.OpenDocument(
                        CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder.FullPath, "a.dxf"))
                    );

                    StatusToggleViewModel lwt = model.Toggles.Single(t => t.Name == "LWT");
                    StatusToggleViewModel iso = model.Toggles.Single(t => t.Name == "ISODRAFT");
                    StatusToggleViewModel qp = model.Toggles.Single(t => t.Name == "QP");
                    StatusToggleViewModel sc = model.Toggles.Single(t => t.Name == "SC");

                    // Pressing LWT toggles LWDISPLAY OFF/ON and writes $LWDISPLAY in the drawing.
                    Assert.True(lwt.IsOn);
                    lwt.IsOn = false;
                    Assert.False(model.ShowLineWeights);
                    Assert.False(model.Document.Database.LineWeightDisplay);
                    Assert.Equal("OFF", model.Session.Registry.FindVariable("LWDISPLAY").GetValue(model.Session));
                    lwt.IsOn = true;
                    Assert.True(model.ShowLineWeights);
                    Assert.True(model.Document.Database.LineWeightDisplay);
                    Assert.Equal("ON", model.Session.Registry.FindVariable("LWDISPLAY").GetValue(model.Session));

                    // Typing (setvar "LWDISPLAY" 0) and (setvar "LWDISPLAY" 1) moves the LWT button.
                    model.Execute("(setvar \"LWDISPLAY\" 0)");
                    Assert.False(lwt.IsOn);
                    model.Execute("(setvar \"LWDISPLAY\" 1)");
                    Assert.True(lwt.IsOn);

                    // Pressing ISODRAFT sets SNAPSTYL 1; typing SNAPSTYL 0 moves ISODRAFT off.
                    Assert.False(iso.IsOn);
                    iso.IsOn = true;
                    Assert.Equal("1", model.Session.Registry.FindVariable("SNAPSTYL").GetValue(model.Session));
                    model.Execute("(setvar \"SNAPSTYL\" 0)");
                    Assert.False(iso.IsOn);

                    // Pressing Annotation Visibility toggles ANNOALLVISIBLE; typing moves it back.
                    model.IsAnnotationVisibilityOn = false;
                    Assert.False(model.Document.Database.AnnoAllVisible);
                    model.IsAnnotationVisibilityOn = true;
                    Assert.True(model.Document.Database.AnnoAllVisible);
                    model.Execute("(setvar \"ANNOALLVISIBLE\" 0)");
                    Assert.False(model.IsAnnotationVisibilityOn);

                    // Pressing AutoScale flips ANNOAUTOSCALE sign (-4 -> 4 -> -4); typing moves it.
                    Assert.False(model.IsAutoScaleOn);
                    Assert.Equal(-4, model.Document.AnnoAutoScale);
                    model.IsAutoScaleOn = true;
                    Assert.Equal(4, model.Document.AnnoAutoScale);
                    model.Execute("(setvar \"ANNOAUTOSCALE\" -2)");
                    Assert.False(model.IsAutoScaleOn);
                    model.IsAutoScaleOn = true;
                    Assert.Equal(2, model.Document.AnnoAutoScale);

                    // QP and SC buttons flip QPMODE and SELECTIONCYCLING.
                    Assert.False(qp.IsOn);
                    qp.IsOn = true;
                    Assert.Equal(1, model.QuickPropertiesMode);
                    model.Execute("(setvar \"QPMODE\" -1)");
                    Assert.False(qp.IsOn);

                    Assert.True(sc.IsOn);
                    sc.IsOn = false;
                    Assert.Equal(-2, model.Document.SelectionCycling);
                    model.Execute("(setvar \"SELECTIONCYCLING\" 2)");
                    Assert.True(sc.IsOn);

                    // Clean Screen button toggles IsCleanScreen.
                    Assert.False(model.IsCleanScreen);
                    model.ToggleCleanScreenCommand.Execute(null);
                    Assert.True(model.IsCleanScreen);
                    model.ToggleCleanScreenCommand.Execute(null);
                    Assert.False(model.IsCleanScreen);
                }
            });
        }

        [Fact]
        public void CustomizationMenu_StaysOpenOnClick_HidesCleanScreenAndRoundTripsSettings()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    _ = PackUriHelper.UriSchemePack;
                    string settingsPath = Path.Combine(folder.FullPath, "settings.json");
                    var model = new MainViewModel { SettingsPath = settingsPath };
                    model.OpenDocument(
                        CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder.FullPath, "a.dxf"))
                    );
                    var workspace = new CadWorkspace { DataContext = model };

                    try
                    {
                        Layout(workspace, 1280, 720);

                        ContextMenu menu = workspace.BuildStatusCustomizationMenu();
                        Assert.NotNull(menu);
                        List<MenuItem> items = menu.Items.OfType<MenuItem>().ToList();
                        Assert.Equal(21, items.Count);
                        Assert.Equal(MainViewModel.StatusBarCustomizationItems, items.Select(i => (string)i.Header));
                        Assert.All(items, i => Assert.True(i.StaysOpenOnClick));

                        // Default ticks: Quick Properties and Selection Cycling unticked, LineWeight and Clean Screen ticked.
                        Assert.True(items.Single(i => (string)i.Header == "LineWeight").IsChecked);
                        Assert.True(items.Single(i => (string)i.Header == "Clean Screen").IsChecked);
                        Assert.False(items.Single(i => (string)i.Header == "Quick Properties").IsChecked);
                        Assert.False(items.Single(i => (string)i.Header == "Selection Cycling").IsChecked);
                        Assert.False(items.Single(i => (string)i.Header == "Transparency").IsChecked);

                        // Unticking Clean Screen hides it and saves sorted StatusBarItems.
                        items.Single(i => (string)i.Header == "Clean Screen").Command.Execute(null);
                        Assert.False(model.IsCleanScreenStatusShown);
                        Assert.Equal(
                            new[] { "Clean Screen", "Quick Properties", "Selection Cycling" },
                            model.Settings.StatusBarItems
                        );

                        // Settings round trip on reload.
                        GlobalSettings reloaded = GlobalSettings.Load(settingsPath);
                        Assert.Equal(
                            new[] { "Clean Screen", "Quick Properties", "Selection Cycling" },
                            reloaded.StatusBarItems
                        );

                        // Ticking Quick Properties shows QP.
                        items.Single(i => (string)i.Header == "Quick Properties").Command.Execute(null);
                        Assert.True(model.Toggles.Single(t => t.Name == "QP").IsShown);
                        Assert.DoesNotContain("Quick Properties", GlobalSettings.Load(settingsPath).StatusBarItems);
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void Transparency_IsHiddenForAListSavedBeforeItWas_UntilItIsAskedFor()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    string settingsPath = Path.Combine(folder.FullPath, "settings.json");
                    var old = new GlobalSettings { StatusBarItems = new[] { "Clean Screen", "Selection Cycling" } };
                    old.Save(settingsPath);
                    var model = new MainViewModel { SettingsPath = settingsPath };
                    model.ApplySettings(GlobalSettings.Load(settingsPath));
                    StatusToggleViewModel tpy = model.Toggles.Single(t => t.Name == "TPY");

                    Assert.False(tpy.IsShown);
                    CadMenuItemViewModel row = model
                        .StatusBarCustomizationMenu()
                        .Single(i => i.Header == "Transparency");
                    Assert.False(row.IsChecked);

                    row.Command.Execute(null);
                    Assert.True(tpy.IsShown);

                    var again = new MainViewModel { SettingsPath = settingsPath };
                    again.ApplySettings(GlobalSettings.Load(settingsPath));
                    Assert.True(again.Toggles.Single(t => t.Name == "TPY").IsShown);

                    again.StatusBarCustomizationMenu().Single(i => i.Header == "Transparency").Command.Execute(null);
                    Assert.False(again.Toggles.Single(t => t.Name == "TPY").IsShown);
                    Assert.Equal(
                        new[] { "Clean Screen", "Selection Cycling" },
                        GlobalSettings.Load(settingsPath).StatusBarItems
                    );
                }
            });
        }

        [Fact]
        public void IsolateButton_TurnsRedAfterIsolateObjects_AndPlainAfterUnisolateObjects()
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
                        // Draw two lines so isolating one hides the other.
                        model.Execute("LINE");
                        model.Execute("0,0");
                        model.Execute("10,0");
                        model.Execute(string.Empty);
                        model.Execute("LINE");
                        model.Execute("0,10");
                        model.Execute("10,10");
                        model.Execute(string.Empty);

                        Layout(workspace, 1280, 720);

                        IReadOnlyList<CadMenuItemViewModel> isolateMenu = model.IsolateObjectsMenu();
                        Assert.Equal(
                            new[] { "Isolate Objects", "Hide Objects", "End Object Isolation" },
                            isolateMenu.Select(i => i.Header)
                        );
                        Assert.False(model.IsObjectsIsolated);

                        var isolateButton = (Button)workspace.FindName("IsolateButton");
                        Assert.NotNull(isolateButton);
                        var chrome = (Border)isolateButton.Template.FindName("Chrome", isolateButton);
                        var bulb = (System.Windows.Shapes.Path)isolateButton.Template.FindName("Bulb", isolateButton);
                        Assert.NotNull(chrome);
                        Assert.NotNull(bulb);
                        Assert.Equal(Colors.Transparent, ((SolidColorBrush)chrome.Background).Color);

                        // Isolate the last line; button turns red bulb (#F2584B) on #3A1E1C fill.
                        model.Execute("ISOLATEOBJECTS");
                        model.Execute("L");
                        model.Execute(string.Empty);
                        Layout(workspace, 1280, 720);

                        Assert.True(model.IsObjectsIsolated);
                        Assert.Equal(Color.FromRgb(0x3A, 0x1E, 0x1C), ((SolidColorBrush)chrome.Background).Color);
                        Assert.Equal(Color.FromRgb(0xF2, 0x58, 0x4B), ((SolidColorBrush)bulb.Stroke).Color);

                        // Unisolate returns the indicator to plain.
                        model.Execute("UNISOLATEOBJECTS");
                        Layout(workspace, 1280, 720);

                        Assert.False(model.IsObjectsIsolated);
                        Assert.Equal(Colors.Transparent, ((SolidColorBrush)chrome.Background).Color);
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void NarrowStatusBar_HidesItemsInRightToLeftOrder_MarksNoRoom_AndNeverHidesDraftingToggles()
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
                        // Wide bar: nothing auto-hidden.
                        Layout(workspace, 1400, 720);
                        Assert.True(model.IsCleanScreenStatusShown);
                        Assert.True(model.IsAutoScaleStatusShown);
                        Assert.True(model.IsAnnotationVisibilityStatusShown);
                        Assert.True(model.IsIsolateStatusShown);
                        Assert.True(model.Toggles.Single(t => t.Name == "LWT").IsShown);

                        // Intermediate width measured from the 1400 layout: only Clean Screen and AutoScale hide,
                        // leaving Annotation Visibility, Isolate Objects and LWT visible.
                        var statusBarGrid = (FrameworkElement)workspace.FindName("StatusBarGrid");
                        var statusControls = (FrameworkElement)workspace.FindName("StatusControls");
                        var statusMessages = (FrameworkElement)workspace.FindName("StatusMessages");
                        var cleanScreen = (FrameworkElement)workspace.FindName("CleanScreenButton");
                        var autoScale = (FrameworkElement)workspace.FindName("AutoScaleButton");
                        double barPadding = 1400.0 - statusBarGrid.ActualWidth;
                        double twoHiddenWidth =
                            barPadding
                            + workspace.LeastStatusTabsWidth()
                            + statusMessages.DesiredSize.Width
                            + statusControls.DesiredSize.Width
                            - cleanScreen.DesiredSize.Width
                            - (autoScale.DesiredSize.Width * 0.5);

                        Layout(workspace, twoHiddenWidth, 720);
                        Assert.False(model.IsCleanScreenStatusShown);
                        Assert.False(model.IsAutoScaleStatusShown);
                        Assert.True(model.IsAnnotationVisibilityStatusShown);
                        Assert.True(model.IsIsolateStatusShown);
                        Assert.True(model.Toggles.Single(t => t.Name == "LWT").IsShown);

                        IReadOnlyList<CadMenuItemViewModel> partialMenu = model.StatusBarCustomizationMenu();
                        Assert.Equal("no room", partialMenu.Single(i => i.Header == "Clean Screen").Shortcut);
                        Assert.Equal("no room", partialMenu.Single(i => i.Header == "AutoScale").Shortcut);
                        Assert.Equal(
                            string.Empty,
                            partialMenu.Single(i => i.Header == "Annotation Visibility").Shortcut
                        );
                        Assert.Equal(string.Empty, partialMenu.Single(i => i.Header == "Isolate Objects").Shortcut);
                        Assert.Equal(string.Empty, partialMenu.Single(i => i.Header == "LineWeight").Shortcut);

                        // Very narrow bar: hides Clean Screen, AutoScale, Annotation Visibility, Isolate Objects, LWT
                        // in D-D13 order, marks them "no room", and keeps every drafting toggle visible.
                        Layout(workspace, 700, 720);
                        Assert.False(model.IsCleanScreenStatusShown);
                        Assert.False(model.IsAutoScaleStatusShown);
                        Assert.False(model.IsAnnotationVisibilityStatusShown);
                        Assert.False(model.IsIsolateStatusShown);
                        Assert.False(model.Toggles.Single(t => t.Name == "LWT").IsShown);

                        foreach (
                            string drafting in new[]
                            {
                                "GRID",
                                "SNAP",
                                "ORTHO",
                                "POLAR",
                                "ISODRAFT",
                                "OTRACK",
                                "OSNAP",
                                "DYN",
                            }
                        )
                        {
                            Assert.True(model.Toggles.Single(t => t.Name == drafting).IsShown, drafting);
                        }

                        IReadOnlyList<CadMenuItemViewModel> customMenu = model.StatusBarCustomizationMenu();
                        // What the user hides is not marked: Transparency is not shown until asked for.
                        Assert.Equal(string.Empty, customMenu.Single(i => i.Header == "Transparency").Shortcut);

                        foreach (
                            string hiddenName in MainViewModel.StatusBarAutoHideOrder.Where(n => n != "Transparency")
                        )
                        {
                            CadMenuItemViewModel item = customMenu.Single(i => i.Header == hiddenName);
                            Assert.Equal("no room", item.Shortcut);
                        }
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void LineweightAndSelectionCyclingMenus_OpenTheirSettings()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    model.OpenDocument(
                        CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder.FullPath, "a.dxf"))
                    );

                    bool lineweightShown = false;
                    model.ShowLineweightSettings = _ =>
                    {
                        lineweightShown = true;
                        return false;
                    };

                    IReadOnlyList<CadMenuItemViewModel> lwtMenu = model.StatusToggleMenu("LWT");
                    Assert.NotNull(lwtMenu);
                    Assert.Equal("Lineweight Settings\u2026", Assert.Single(lwtMenu).Header);
                    lwtMenu[0].Command.Execute(null);
                    Assert.True(lineweightShown);

                    string requestedTab = null;
                    model.DraftingSettingsRequested += (_, e) =>
                        requestedTab = ((DraftingSettingsRequestedEventArgs)e).Tab;
                    IReadOnlyList<CadMenuItemViewModel> scMenu = model.StatusToggleMenu("SC");
                    Assert.NotNull(scMenu);
                    Assert.Equal("Selection Cycling Settings\u2026", Assert.Single(scMenu).Header);
                    scMenu[0].Command.Execute(null);
                    Assert.Equal("Selection Cycling", requestedTab);
                }
            });
        }

        [Fact]
        public void ScreenshotToggleDyn_FlipsDynamicInputOnce_AndSystemVariablesFollowsEachToggleOnce()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    model.OpenDocument(
                        CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder.FullPath, "a.dxf"))
                    );

                    bool start = model.DynamicInput.IsOn;
                    int dynFlips = 0;
                    model.DynamicInput.PropertyChanged += (_, e) =>
                    {
                        if (e.PropertyName == nameof(StatusToggleViewModel.IsOn))
                        {
                            dynFlips++;
                        }
                    };

                    CadAppHost.ApplyScreenshotToggles(model, new[] { "DYN" });
                    Assert.Equal(!start, model.DynamicInput.IsOn);
                    Assert.Equal(1, dynFlips);

                    using (var sysvars = new SystemVariablesViewModel(model))
                    {
                        Assert.Equal(1, sysvars.FollowedToggles.Count(t => ReferenceEquals(t, model.DynamicInput)));
                        Assert.Equal(model.Toggles.Count, sysvars.FollowedToggles.Count);
                    }
                }
            });
        }

        [Fact]
        public void StatusBarOverflowFit_RerunsWhenLayoutTabsChangeAtFixedWidth()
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
                        Layout(workspace, 1400, 720);
                        var statusBarGrid = (FrameworkElement)workspace.FindName("StatusBarGrid");
                        var statusControls = (FrameworkElement)workspace.FindName("StatusControls");
                        var statusMessages = (FrameworkElement)workspace.FindName("StatusMessages");
                        double barPadding = 1400.0 - statusBarGrid.ActualWidth;

                        // Pick a fixed width with ~10 DIP spare on Model + Layout1 so adding a layout (which adds the
                        // 26 DIP overflow button) makes the bar too tight without any window resize.
                        double fixedWidth =
                            barPadding
                            + workspace.LeastStatusTabsWidth()
                            + statusMessages.DesiredSize.Width
                            + statusControls.DesiredSize.Width
                            + 10.0;
                        Layout(workspace, fixedWidth, 720);
                        Assert.True(model.IsCleanScreenStatusShown);

                        model.Execute("LAYOUT");
                        model.Execute("New");
                        model.Execute("VeryLongLayoutTabNameForNarrowBar");
                        workspace.UpdateLayout();
                        Assert.False(model.IsCleanScreenStatusShown);
                        Assert.True(model.IsStatusBarItemAutoHidden("Clean Screen"));

                        // Switch to Layout1 (paper space, no viewport), measure a tight width where Layout1 fits,
                        // then switch active tab to the long-named layout (still paper space, HasStatusScale unchanged).
                        model.SelectSpaceCommand.Execute(model.SpaceTabs.Single(t => t.Name == "Layout1"));
                        Layout(workspace, 1400, 720);
                        double paperFixedWidth =
                            barPadding
                            + workspace.LeastStatusTabsWidth()
                            + statusMessages.DesiredSize.Width
                            + statusControls.DesiredSize.Width
                            + 10.0;
                        Layout(workspace, paperFixedWidth, 720);
                        Assert.True(model.IsCleanScreenStatusShown);

                        model.SelectSpaceCommand.Execute(
                            model.SpaceTabs.Single(t => t.Name == "VeryLongLayoutTabNameForNarrowBar")
                        );
                        workspace.UpdateLayout();
                        Assert.False(model.IsCleanScreenStatusShown);
                        Assert.True(model.IsStatusBarItemAutoHidden("Clean Screen"));

                        // Switching back to short Layout1 restores Clean Screen; renaming Layout1 to a long name
                        // at the same fixed width hides Clean Screen again.
                        model.SelectSpaceCommand.Execute(model.SpaceTabs.Single(t => t.Name == "Layout1"));
                        workspace.UpdateLayout();
                        Assert.True(model.IsCleanScreenStatusShown);

                        model.Execute("LAYOUT");
                        model.Execute("Rename");
                        model.Execute("Layout1");
                        model.Execute("RenamedVeryLongLayoutNameForBar");
                        workspace.UpdateLayout();
                        Assert.False(model.IsCleanScreenStatusShown);
                        Assert.True(model.IsStatusBarItemAutoHidden("Clean Screen"));
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void StatusBarOverflowFit_CountsNoTabWidthWhenTheTabsAreDockedAbove()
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
                        Layout(workspace, 1400, 720);
                        var statusBarGrid = (FrameworkElement)workspace.FindName("StatusBarGrid");
                        var statusControls = (FrameworkElement)workspace.FindName("StatusControls");
                        var statusMessages = (FrameworkElement)workspace.FindName("StatusMessages");
                        double barPadding = 1400.0 - statusBarGrid.ActualWidth;
                        double inlineTabs = workspace.LeastStatusTabsWidth();
                        Assert.True(inlineTabs > 40.0, $"inline tabs {inlineTabs}");

                        // 20 DIP short of what the inline tabs need: Clean Screen auto-hides while the tabs are inline.
                        double fixedWidth =
                            barPadding
                            + inlineTabs
                            + statusMessages.DesiredSize.Width
                            + statusControls.DesiredSize.Width
                            - 20.0;
                        Layout(workspace, fixedWidth, 720);
                        Assert.True(model.IsStatusBarItemAutoHidden("Clean Screen"));

                        // Docked above, the tabs and their "+" leave the bar, so the same width has room again.
                        model.AreSpaceTabsAbove = true;
                        workspace.UpdateLayout();
                        Assert.Equal(0.0, workspace.LeastStatusTabsWidth());
                        Assert.False(model.IsStatusBarItemAutoHidden("Clean Screen"));
                        Assert.True(model.IsCleanScreenStatusShown);
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void StatusBarOverflowFit_RerunsAfterLayoutWhenCustomizationTickShowsHiddenToggles()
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
                        Layout(workspace, 1400, 720);
                        var statusBarGrid = (FrameworkElement)workspace.FindName("StatusBarGrid");
                        var statusControls = (FrameworkElement)workspace.FindName("StatusControls");
                        var statusMessages = (FrameworkElement)workspace.FindName("StatusMessages");
                        double barPadding = 1400.0 - statusBarGrid.ActualWidth;

                        // Fixed width with ~10 DIP spare while QP and SC are hidden by default.
                        double fixedWidth =
                            barPadding
                            + workspace.LeastStatusTabsWidth()
                            + statusMessages.DesiredSize.Width
                            + statusControls.DesiredSize.Width
                            + 10.0;
                        Layout(workspace, fixedWidth, 720);
                        Assert.True(model.IsCleanScreenStatusShown);

                        // Tick Quick Properties and Selection Cycling in Customization; after layout measures their new
                        // buttons at the same fixed width, narrow-bar hiding must hide Clean Screen.
                        ContextMenu menu = workspace.BuildStatusCustomizationMenu();
                        List<MenuItem> items = menu.Items.OfType<MenuItem>().ToList();
                        items.Single(i => (string)i.Header == "Quick Properties").Command.Execute(null);
                        items.Single(i => (string)i.Header == "Selection Cycling").Command.Execute(null);
                        workspace.UpdateLayout();

                        Assert.False(model.IsCleanScreenStatusShown);
                        Assert.True(model.IsStatusBarItemAutoHidden("Clean Screen"));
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
