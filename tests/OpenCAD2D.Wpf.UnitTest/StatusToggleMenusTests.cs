using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Tests for D2 / U7 M3 status toggle menus and split arrows (D-D6..D-D9). Window-free (no window shown).
    /// </summary>
    public sealed class StatusToggleMenusTests
    {
        [Fact]
        public void StatusBarToggleTemplate_Shows12WideArrowForSnapPolarAndOsnap_AndHidesForGridOrthoOtrack()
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

                        var controls = (FrameworkElement)workspace.FindName("StatusControls");
                        Assert.NotNull(controls);

                        List<Button> visibleArrows = RibbonWave4Harness
                            .Descendants(controls)
                            .OfType<Button>()
                            .Where(b => b.DataContext is StatusToggleViewModel && b.Visibility == Visibility.Visible)
                            .ToList();

                        string[] arrowOwners = visibleArrows
                            .Select(b => ((StatusToggleViewModel)b.DataContext).Name)
                            .ToArray();

                        Assert.Contains("SNAP", arrowOwners);
                        Assert.Contains("POLAR", arrowOwners);
                        Assert.Contains("OSNAP", arrowOwners);
                        Assert.DoesNotContain("GRID", arrowOwners);
                        Assert.DoesNotContain("ORTHO", arrowOwners);
                        Assert.DoesNotContain("OTRACK", arrowOwners);

                        foreach (Button arrow in visibleArrows)
                        {
                            Assert.Equal(12.0, arrow.Width);
                            Assert.Equal(new Thickness(1, 0, 0, 0), arrow.BorderThickness);
                            Assert.Equal(((StatusToggleViewModel)arrow.DataContext).ToolTip, arrow.ToolTip);
                        }

                        Assert.Null(model.StatusToggleMenu("ORTHO"));
                        Assert.NotNull(model.DynamicInput.ToolTip);
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void GridOtrackAndDynMenus_RaiseDraftingSettingsTransparentlyWhileLineRuns()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    model.OpenDocument(
                        CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder.FullPath, "a.dxf"))
                    );

                    var requestedTabs = new List<string>();
                    model.DraftingSettingsRequested += (_, e) =>
                        requestedTabs.Add(((DraftingSettingsRequestedEventArgs)e).Tab);

                    model.Execute("LINE");
                    model.Execute("0,0");
                    string prompt = model.Prompt;

                    CadMenuItemViewModel gridSettings = Assert.Single(model.GridMenu());
                    Assert.Equal("Grid Settings\u2026", gridSettings.Header);
                    gridSettings.Command.Execute(null);

                    CadMenuItemViewModel otrackSettings = Assert.Single(model.OtrackMenu());
                    Assert.Equal("Object Snap Tracking Settings\u2026", otrackSettings.Header);
                    otrackSettings.Command.Execute(null);

                    CadMenuItemViewModel dynSettings = Assert.Single(model.DynMenu());
                    Assert.Equal("Dynamic Input Settings\u2026", dynSettings.Header);
                    dynSettings.Command.Execute(null);

                    Assert.Equal(
                        new[]
                        {
                            DraftingSettingsViewModel.SnapAndGridTab,
                            DraftingSettingsViewModel.PolarTrackingTab,
                            "Dynamic Input",
                        },
                        requestedTabs
                    );
                    Assert.True(model.IsCommandRunning);
                    Assert.Equal(prompt, model.Prompt);
                }
            });
        }

        [Fact]
        public void PolarMenu_ListsEightAnglesWithCustomNinth_SetsPolarangTurnsPolarOnAndOrthoOff()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    model.OpenDocument(
                        CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder.FullPath, "a.dxf"))
                    );

                    IReadOnlyList<CadMenuItemViewModel> initial = model.PolarMenu();
                    string[] angleHeaders = initial.TakeWhile(i => !i.IsSeparator).Select(i => i.Header).ToArray();
                    Assert.Equal(new[] { "90", "45", "30", "22.5", "18", "15", "10", "5" }, angleHeaders);
                    Assert.True(initial[0].IsChecked);
                    Assert.All(initial.Skip(1).Take(7), i => Assert.False(i.IsChecked));
                    Assert.Equal("Tracking Settings\u2026", initial.Last().Header);

                    // Turn ORTHO on (which turns POLAR off); picking 45 sets POLARANG 45, POLAR on, ORTHO off.
                    model.Toggles.Single(t => t.Name == "ORTHO").IsOn = true;
                    Assert.True(model.Toggles.Single(t => t.Name == "ORTHO").IsOn);
                    Assert.False(model.Toggles.Single(t => t.Name == "POLAR").IsOn);

                    int before = model.History.Count;
                    initial.Single(i => i.Header == "45").Command.Execute(null);
                    Assert.Equal(45.0, model.Settings.PolarAngle, 6);
                    Assert.True(model.Toggles.Single(t => t.Name == "POLAR").IsOn);
                    Assert.False(model.Toggles.Single(t => t.Name == "ORTHO").IsOn);
                    Assert.Contains("POLARANG 45", model.History.Skip(before));

                    // Custom POLARANG 12 adds a ninth angle item ticked before the separator.
                    model.Execute("POLARANG");
                    model.Execute("12");
                    IReadOnlyList<CadMenuItemViewModel> custom = model.PolarMenu();
                    List<CadMenuItemViewModel> customAngles = custom.TakeWhile(i => !i.IsSeparator).ToList();
                    Assert.Equal(9, customAngles.Count);
                    Assert.Equal("12", customAngles[8].Header);
                    Assert.True(customAngles[8].IsChecked);
                    Assert.All(customAngles.Take(8), i => Assert.False(i.IsChecked));
                }
            });
        }

        [Fact]
        public void SnapMenu_SwitchesPolarAndGridSnap_AndWritesSnaptypeLine()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    model.OpenDocument(
                        CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder.FullPath, "a.dxf"))
                    );

                    IReadOnlyList<CadMenuItemViewModel> menu = model.SnapMenu();
                    Assert.False(menu.Single(i => i.Header == "Polar Snap").IsChecked);
                    Assert.True(menu.Single(i => i.Header == "Grid Snap").IsChecked);
                    Assert.Equal("Snap Settings\u2026", menu.Last().Header);

                    int before = model.History.Count;
                    menu.Single(i => i.Header == "Polar Snap").Command.Execute(null);
                    Assert.True(model.Settings.PolarSnap);
                    Assert.Equal("1", model.Session.Registry.FindVariable("SNAPTYPE").GetValue(model.Session));
                    Assert.Contains("SNAPTYPE 1", model.History.Skip(before));

                    IReadOnlyList<CadMenuItemViewModel> after = model.SnapMenu();
                    Assert.True(after.Single(i => i.Header == "Polar Snap").IsChecked);
                    Assert.False(after.Single(i => i.Header == "Grid Snap").IsChecked);
                }
            });
        }

        [Fact]
        public void IsoDraftMenu_PickingTop_SetsSnapisopair1AndSnapstyl1()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    model.OpenDocument(
                        CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder.FullPath, "a.dxf"))
                    );

                    IReadOnlyList<CadMenuItemViewModel> menu = model.IsoDraftMenu();
                    Assert.Equal(
                        new[] { "Isoplane Left", "Isoplane Top", "Isoplane Right" },
                        menu.Select(i => i.Header)
                    );
                    Assert.True(menu[0].IsChecked);

                    int before = model.History.Count;
                    menu.Single(i => i.Header == "Isoplane Top").Command.Execute(null);
                    Assert.Equal("1", model.Session.Registry.FindVariable("SNAPISOPAIR").GetValue(model.Session));
                    Assert.Equal("1", model.Session.Registry.FindVariable("SNAPSTYL").GetValue(model.Session));
                    Assert.Contains("SNAPISOPAIR 1", model.History.Skip(before));
                    Assert.Contains("SNAPSTYL 1", model.History.Skip(before));

                    IReadOnlyList<CadMenuItemViewModel> after = model.IsoDraftMenu();
                    Assert.False(after[0].IsChecked);
                    Assert.True(after[1].IsChecked);
                    Assert.False(after[2].IsChecked);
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
    }
}
