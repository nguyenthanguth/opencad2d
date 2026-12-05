using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using SkiaSharp;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.RibbonTabHarness;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Package u78f fixes from uireview-u78: status bar coordinates hidden without a drawing (U78-04), Properties panel and
    /// its ribbon toggle hidden without a drawing and restored when one opens (U78-07), dimension and hatch color, linetype
    /// and lineweight dropdowns in Properties (U78-09), Quick Properties clamped inside the owner's monitor work area
    /// (U78-10), External References Reload All grouped into one undo step (U78-17), Select New Path disabled on nested rows
    /// and Change Path actions across every selected own row in one undo step (U78-18), single Attach DWG menu entry
    /// (U78-19), and updated drawing-open wording instead of DXF-only text (U78-24).
    /// </summary>
    public sealed class ShellAndXrefU78FFixesTests
    {
        // ---- U78-04: Status bar coordinates hidden when no drawing is open

        [Fact]
        public void StatusBarCoordinates_AreCollapsedWithNoDrawing_AndVisibleOnceADrawingOpens()
        {
            using (var folder = new TestFolder())
            {
                PythonWindowKit.OnWindowThread(() =>
                {
                    var model = NewModel(folder);
                    var workspace = new CadWorkspace { DataContext = model };
                    LetGoOfTheWindow(model);

                    try
                    {
                        Layout(workspace, 1600);
                        Pump(workspace);

                        TextBlock coords = FindCursorTextBlock(workspace);
                        Assert.False(model.HasDocument);
                        Assert.Equal(Visibility.Collapsed, coords.Visibility);

                        model.NewDrawing();
                        Pump(workspace);
                        Assert.True(model.HasDocument);
                        Assert.Equal(Visibility.Visible, coords.Visibility);

                        Assert.True(model.CloseDocument());
                        Pump(workspace);
                        Assert.False(model.HasDocument);
                        Assert.Equal(Visibility.Collapsed, coords.Visibility);
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                });
            }
        }

        // ---- U78-07: Properties panel hidden without a drawing, toggle & commands off, restored on open

        [Fact]
        public void PropertiesPanelAndRibbonToggle_AreOffWithNoDrawing_AndRestoreStateWhenADrawingOpens()
        {
            using (var folder = new TestFolder())
            {
                PythonWindowKit.OnWindowThread(() =>
                {
                    var model = NewModel(folder);
                    var workspace = new CadWorkspace { DataContext = model };
                    LetGoOfTheWindow(model);
                    model.SelectedTab = model.ViewTab;

                    try
                    {
                        Layout(workspace, 3200);
                        Pump(workspace);

                        var dock = (FrameworkElement)workspace.FindName("PropertiesDock");
                        Assert.NotNull(dock);
                        RibbonStrip strip = StripOf(workspace, model.ViewTab.TabContent);
                        RibbonPanel palettes = Panel(strip, "Palettes");
                        var toggle = Assert.IsAssignableFrom<ToggleButton>(
                            Assert.Single(BodyControls(palettes), c => NameOf(c) == "Properties")
                        );

                        // No drawing open: panel hidden, ribbon toggle disabled and unlit, commands refused.
                        Assert.False(model.HasDocument);
                        Assert.True(model.IsPropertiesPanelShown);
                        Assert.Equal(Visibility.Collapsed, dock.Visibility);
                        Assert.False(toggle.IsEnabled);
                        Assert.False(toggle.IsChecked);

                        model.Execute("PROPERTIESCLOSE");
                        Assert.Contains("No drawing is open: Ctrl+O opens a drawing.", model.History);
                        Assert.True(model.IsPropertiesPanelShown);
                        Assert.Equal(Visibility.Collapsed, dock.Visibility);

                        // Ctrl+1 on the start screen leaves Properties' remembered state alone.
                        Assert.True(model.RunKey("Ctrl+1"));
                        Pump(workspace);
                        Assert.True(model.IsPropertiesPanelShown);
                        Assert.Equal(Visibility.Collapsed, dock.Visibility);

                        // Opening a drawing brings Properties back as it was (shown).
                        model.NewDrawing();
                        Pump(workspace);
                        Assert.Equal(Visibility.Visible, dock.Visibility);
                        Assert.True(toggle.IsEnabled);
                        Assert.True(toggle.IsChecked);

                        // Hiding Properties while open stays hidden across close + reopen.
                        model.Execute("PROPERTIESCLOSE");
                        Pump(workspace);
                        Assert.Equal(Visibility.Collapsed, dock.Visibility);
                        Assert.False(toggle.IsChecked);

                        Assert.True(model.CloseDocument());
                        Pump(workspace);
                        Assert.Equal(Visibility.Collapsed, dock.Visibility);
                        Assert.False(toggle.IsEnabled);
                        Assert.False(toggle.IsChecked);
                        Assert.True(model.RunKey("Ctrl+1"));
                        Assert.False(model.IsPropertiesPanelShown);

                        model.NewDrawing();
                        Pump(workspace);
                        Assert.Equal(Visibility.Collapsed, dock.Visibility);
                        Assert.True(toggle.IsEnabled);
                        Assert.False(toggle.IsChecked);

                        // Showing Properties again, then closing and reopening restores it visible.
                        model.Execute("PROPERTIES");
                        Pump(workspace);
                        Assert.Equal(Visibility.Visible, dock.Visibility);
                        Assert.True(toggle.IsChecked);

                        Assert.True(model.CloseDocument());
                        Pump(workspace);
                        Assert.Equal(Visibility.Collapsed, dock.Visibility);
                        Assert.False(toggle.IsEnabled);
                        Assert.False(toggle.IsChecked);
                        Assert.True(model.RunKey("Ctrl+1"));
                        Assert.True(model.IsPropertiesPanelShown);

                        model.NewDrawing();
                        Pump(workspace);
                        Assert.Equal(Visibility.Visible, dock.Visibility);
                        Assert.True(toggle.IsEnabled);
                        Assert.True(toggle.IsChecked);
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                });
            }
        }

        // ---- U78-09: Dimension color/linetype/lineweight rows and Hatch Background color

        [Fact]
        public void DimensionColorLinetypeLineweightRows_HaveDropdownOptionsAndColorSwatches()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = NewModel(folder);
                model.NewDrawing();
                model.Execute("DIMLINEAR");
                model.Execute("0,0");
                model.Execute("100,0");
                model.Execute("50,20");
                Assert.False(model.IsCommandRunning);
                DxfRotatedDimension dim = Assert.Single(
                    model.Document.Database.ModelSpace.OfType<DxfRotatedDimension>()
                );
                model.Document.Selection.Set(new[] { dim.Handle });

                foreach (string colorLabel in new[] { "Dim line color", "Ext line color", "Text color" })
                {
                    PropertyRowViewModel row = Row(model, colorLabel);
                    Assert.True(row.HasOptions, colorLabel);
                    Assert.True(row.IsColor, colorLabel);
                    Assert.Contains("ByBlock", row.Options);
                    Assert.Contains("ByLayer", row.Options);
                    Assert.Contains("Red", row.Options);
                    Assert.Contains(MainViewModel.SelectColorOption, row.Options);
                }

                PropertyRowViewModel fill = Row(model, "Fill color");
                Assert.True(fill.HasOptions);
                Assert.True(fill.IsColor);
                Assert.Equal("None", fill.Options[0]);
                Assert.Equal("Background", fill.Options[1]);
                Assert.Contains("Red", fill.Options);
                Assert.Contains(MainViewModel.SelectColorOption, fill.Options);
                Assert.Null(fill.SwatchRgb);

                fill.Value = "Red";
                Assert.Equal(2, dim.Dimtfill);
                Assert.Equal(1, dim.Dimtfillclr.ColorIndex);
                Assert.NotNull(Row(model, "Fill color").SwatchRgb);

                foreach (string ltLabel in new[] { "Dim line linetype", "Ext line 1 linetype", "Ext line 2 linetype" })
                {
                    PropertyRowViewModel row = Row(model, ltLabel);
                    Assert.True(row.HasOptions, ltLabel);
                    Assert.False(row.IsColor, ltLabel);
                    Assert.Contains("ByLayer", row.Options);
                    Assert.Contains("ByBlock", row.Options);
                    Assert.Contains("Continuous", row.Options);
                }

                foreach (string lwLabel in new[] { "Dim line lineweight", "Ext line lineweight" })
                {
                    PropertyRowViewModel row = Row(model, lwLabel);
                    Assert.True(row.HasOptions, lwLabel);
                    Assert.False(row.IsColor, lwLabel);
                    Assert.Contains("ByBlock", row.Options);
                    Assert.Contains("ByLayer", row.Options);
                    Assert.Contains("Default", row.Options);
                    Assert.Contains("0.25 mm", row.Options);
                }

                // Select Color... opens the color picker for dimension color rows too.
                int pickerCalls = 0;
                model.PickColor = dialog =>
                {
                    pickerCalls++;
                    dialog.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3);
                    return true;
                };
                Row(model, "Dim line color").Value = MainViewModel.SelectColorOption;
                Assert.Equal(1, pickerCalls);
                Assert.Equal(3, dim.Dimclrd.ColorIndex);
            }
        }

        [Fact]
        public void HatchBackgroundColorRow_ListsNoneAndColorsWithSwatches_AndSupportsSelectColor()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = NewModel(folder);
                model.NewDrawing();
                model.Execute("RECTANG");
                model.Execute("0,0");
                model.Execute("100,100");
                model.Execute("-HATCH");
                model.Execute("S");
                model.Execute("ALL");
                model.Execute(string.Empty);
                model.Execute(string.Empty);
                Assert.False(model.IsCommandRunning);
                DxfHatch hatch = Assert.Single(model.Document.Database.ModelSpace.OfType<DxfHatch>());
                model.Document.Selection.Set(new[] { hatch.Handle });

                PropertyRowViewModel bg = Row(model, "Background color");
                Assert.True(bg.HasOptions);
                Assert.True(bg.IsColor);
                Assert.Equal("None", bg.Options[0]);
                Assert.Contains("ByLayer", bg.Options);
                Assert.Contains("Red", bg.Options);
                Assert.Contains(MainViewModel.SelectColorOption, bg.Options);
                Assert.Null(bg.SwatchRgb);

                bg.Value = "Red";
                Assert.Equal(1, hatch.BackgroundColor.ColorIndex);
                Assert.NotNull(Row(model, "Background color").SwatchRgb);

                int pickerCalls = 0;
                model.PickColor = dialog =>
                {
                    pickerCalls++;
                    dialog.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5);
                    return true;
                };
                Row(model, "Background color").Value = MainViewModel.SelectColorOption;
                Assert.Equal(1, pickerCalls);
                Assert.Equal(5, hatch.BackgroundColor.ColorIndex);

                Row(model, "Background color").Value = "None";
                Assert.True(hatch.BackgroundColor == null || hatch.BackgroundColor.IsNone);
            }
        }

        // ---- U78-10: Quick Properties clamped inside the owner's monitor work area

        [Fact]
        public void PlaceQuickProperties_ClampsInsideTheOwnersMonitorWorkArea()
        {
            var primary = new Rect(0, 0, 1920, 1040);
            var panel = new Size(240, 120);

            // Middle of the work area keeps the default Top-Right, distance 50 offset (+50, -50 - panel.Height).
            Assert.Equal(
                new Point(550, 330),
                CadWorkspace.PlacePopup(new Point(500, 500), panel, primary, "Top-Right", 50, false, null)
            );

            // Near the top edge: clamped down to workArea.Top.
            Assert.Equal(
                new Point(550, 0),
                CadWorkspace.PlacePopup(new Point(500, 30), panel, primary, "Top-Right", 50, false, null)
            );

            // Near the right edge: clamped left so the right edge stays inside workArea.Right.
            Assert.Equal(
                new Point(1680, 330),
                CadWorkspace.PlacePopup(new Point(1850, 500), panel, primary, "Top-Right", 50, false, null)
            );

            // Near the bottom edge: clamped up so the bottom edge stays above the taskbar (workArea.Bottom).
            Assert.Equal(
                new Point(550, 920),
                CadWorkspace.PlacePopup(new Point(500, 1000), panel, primary, "Bottom-Right", 50, false, null)
            );

            // Near the left edge of a secondary monitor on the left (negative coordinates).
            var leftMonitor = new Rect(-1920, 0, 1920, 1040);
            Assert.Equal(
                new Point(-1920, 0),
                CadWorkspace.PlacePopup(new Point(-1960, 20), panel, leftMonitor, "Top-Left", 50, false, null)
            );
            Assert.Equal(
                new Point(-240, 330),
                CadWorkspace.PlacePopup(new Point(-50, 500), panel, leftMonitor, "Top-Right", 50, false, null)
            );

            // Work area narrower or shorter than the panel pins to top-left without flipping.
            var tiny = new Rect(100, 50, 150, 80);
            Assert.Equal(
                new Point(100, 50),
                CadWorkspace.PlacePopup(new Point(120, 90), panel, tiny, "Top-Right", 50, false, null)
            );
        }

        // ---- U78-17: Reload All References runs as one undo group

        [Fact]
        public void ReloadAllReferences_GroupsXrefAndImageReloadsIntoOneUndoStep()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = PlanWithXrefAndImage(folder, out _, out _);
                var palette = new ExternalReferencesViewModel(model);

                // Unload both xref and image first.
                palette.Selected = palette.Rows[1];
                palette.SelectedRows = new[] { palette.Rows[1], palette.Rows[2] };
                palette.UnloadCommand.Execute(null);
                Assert.Equal(
                    new[] { "Opened", "Unloaded", "Unloaded" },
                    palette.Rows.Select(r => r.StatusText).ToArray()
                );

                // Reload All brings both back to Loaded.
                palette.ReloadAllCommand.Execute(null);
                Assert.Equal(new[] { "Opened", "Loaded", "Loaded" }, palette.Rows.Select(r => r.StatusText).ToArray());

                // One U leaves both unloaded again.
                model.Execute("U");
                palette.Refresh();
                Assert.Equal(
                    new[] { "Opened", "Unloaded", "Unloaded" },
                    palette.Rows.Select(r => r.StatusText).ToArray()
                );
            }
        }

        // ---- U78-18: Select New Path disabled on nested rows; Change Path across multi-selection in one undo group

        [Fact]
        public void SelectNewPathMenuItem_IsDisabledForNestedReference_AndEnabledForOwnReference()
        {
            using (var folder = new TestFolder())
            {
                WriteGrid(folder);
                DxfDatabase plan = CadTemplate.CreateMetric();
                plan.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 5000, 0), plan.AttachXref("grid.dxf", "grid"))
                );
                string planPath = folder.Write(Path.Combine("xref", "plan.dxf"), plan);

                PythonWindowKit.OnWindowThread(() =>
                {
                    _ = PackUriHelper.UriSchemePack;
                    MainViewModel model = NewModel(folder);
                    Assert.True(model.Open(folder.Write("site.dxf", CadTemplate.CreateMetric())));

                    foreach (
                        string answer in new[]
                        {
                            "-XREF",
                            "A",
                            planPath,
                            "0,0",
                            string.Empty,
                            string.Empty,
                            string.Empty,
                        }
                    )
                    {
                        model.Execute(answer);
                    }

                    var vm = new ExternalReferencesViewModel(model);
                    var window = new ExternalReferencesWindow(vm);

                    try
                    {
                        var pathMenu = (ContextMenu)window.FindResource("PathMenu");
                        pathMenu.DataContext = vm;
                        MenuItem selectNewPath = pathMenu
                            .Items.OfType<MenuItem>()
                            .Single(i =>
                                string.Equals(i.Header as string, "Select New Path…", StringComparison.Ordinal)
                            );

                        // Own row selected -> enabled.
                        vm.Selected = vm.Rows[1];
                        Assert.False(vm.Selected.IsNested);
                        Pump(pathMenu);
                        Assert.True(selectNewPath.IsEnabled);

                        // Nested row selected -> disabled.
                        vm.Selected = vm.Rows[2];
                        Assert.True(vm.Selected.IsNested);
                        Pump(pathMenu);
                        Assert.False(selectNewPath.IsEnabled);

                        // Current drawing row selected -> disabled.
                        vm.Selected = vm.Rows[0];
                        Assert.True(vm.Selected.IsCurrent);
                        Pump(pathMenu);
                        Assert.False(selectNewPath.IsEnabled);
                    }
                    finally
                    {
                        window.Close();
                    }
                });
            }
        }

        [Fact]
        public void ChangePathCommands_ActOnEverySelectedOwnRowInOneUndoStep()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = PlanWithXrefAndImage(folder, out string grid, out string logo);
                var palette = new ExternalReferencesViewModel(model);
                Assert.Equal(new[] { "plan-level2", "grid", "logo" }, palette.Rows.Select(r => r.Name).ToArray());

                // Both start relative.
                Assert.Equal(CadPathType.Relative, palette.Rows[1].Reference.PathType);
                Assert.Equal(CadPathType.Relative, palette.Rows[2].Reference.PathType);

                // Select both and Make Absolute: both become Full path in one undo step.
                palette.Selected = palette.Rows[1];
                palette.SelectedRows = new[] { palette.Rows[1], palette.Rows[2] };
                Assert.True(palette.MakeAbsoluteCommand.CanExecute(null));
                palette.MakeAbsoluteCommand.Execute(null);

                Assert.Equal(CadPathType.Full, palette.Rows[1].Reference.PathType);
                Assert.Equal(CadPathType.Full, palette.Rows[2].Reference.PathType);
                Assert.Equal(Path.GetFullPath(grid), palette.Rows[1].Reference.SavedPath);
                Assert.Equal(Path.GetFullPath(logo), palette.Rows[2].Reference.SavedPath);

                // One U reverts both back to Relative path.
                model.Execute("U");
                palette.Refresh();
                Assert.Equal(CadPathType.Relative, palette.Rows[1].Reference.PathType);
                Assert.Equal(CadPathType.Relative, palette.Rows[2].Reference.PathType);

                // Remove Path on both -> both become No path, one U reverts both.
                palette.Selected = palette.Rows[1];
                palette.SelectedRows = new[] { palette.Rows[1], palette.Rows[2] };
                palette.RemovePathCommand.Execute(null);
                Assert.Equal(CadPathType.None, palette.Rows[1].Reference.PathType);
                Assert.Equal(CadPathType.None, palette.Rows[2].Reference.PathType);

                model.Execute("U");
                palette.Refresh();
                Assert.Equal(CadPathType.Relative, palette.Rows[1].Reference.PathType);
                Assert.Equal(CadPathType.Relative, palette.Rows[2].Reference.PathType);

                // From Full path, Make Relative on both -> both become Relative in one undo step.
                palette.Selected = palette.Rows[1];
                palette.SelectedRows = new[] { palette.Rows[1], palette.Rows[2] };
                palette.MakeAbsoluteCommand.Execute(null);
                palette.Selected = palette.Rows[1];
                palette.SelectedRows = new[] { palette.Rows[1], palette.Rows[2] };
                palette.MakeRelativeCommand.Execute(null);
                Assert.Equal(CadPathType.Relative, palette.Rows[1].Reference.PathType);
                Assert.Equal(CadPathType.Relative, palette.Rows[2].Reference.PathType);

                model.Execute("U");
                palette.Refresh();
                Assert.Equal(CadPathType.Full, palette.Rows[1].Reference.PathType);
                Assert.Equal(CadPathType.Full, palette.Rows[2].Reference.PathType);
            }
        }

        // ---- U78-19: Single enabled Attach DWG… menu item in External References palette

        [Fact]
        public void ExternalReferencesAttachMenu_OffersAttachDwgOnceAndNoAttachDxf()
        {
            using (var folder = new TestFolder())
            {
                PythonWindowKit.OnWindowThread(() =>
                {
                    _ = PackUriHelper.UriSchemePack;
                    MainViewModel model = PlanWithXrefAndImage(folder, out _, out _);
                    var window = new ExternalReferencesWindow(new ExternalReferencesViewModel(model));

                    try
                    {
                        var attach = (ContextMenu)window.FindResource("AttachMenu");
                        List<MenuItem> items = attach.Items.OfType<MenuItem>().ToList();
                        List<string> labels = items
                            .Select(i =>
                                i.Header is string s
                                    ? s
                                    : string.Join(
                                        " ",
                                        Descendants((DependencyObject)i.Header).OfType<TextBlock>().Select(t => t.Text)
                                    )
                            )
                            .ToList();

                        Assert.Single(labels, l => l.Contains("Attach DWG…"));
                        Assert.DoesNotContain(labels, l => l.Contains("Attach DXF"));
                        Assert.True(items[0].IsEnabled);
                    }
                    finally
                    {
                        window.Close();
                    }
                });
            }
        }

        // ---- U78-24: Wording updated from DXF-only to drawing

        [Fact]
        public void ShellWording_SaysOpenDrawingAndOpenInsteadOfDxfOnly()
        {
            using (var folder = new TestFolder())
            {
                PythonWindowKit.OnWindowThread(() =>
                {
                    MainViewModel model = NewModel(folder);
                    var workspace = new CadWorkspace { DataContext = model };
                    LetGoOfTheWindow(model);

                    try
                    {
                        Layout(workspace, 1600);
                        Pump(workspace);

                        var files = (FrameworkElement)workspace.FindName("FileListPanel");
                        Button openFileButton = Assert.Single(Descendants(files).OfType<Button>(), b =>
                            ReferenceEquals(b.Command, model.OpenCommand)
                        );
                        Assert.Equal("Open a drawing (Ctrl+O)", openFileButton.ToolTip);

                        var primaryStyle = (Style)workspace.FindResource("PrimaryButton");
                        Button startOpenButton = Assert.Single(Descendants(workspace).OfType<Button>(), b =>
                            ReferenceEquals(b.Style, primaryStyle) && ReferenceEquals(b.Command, model.OpenCommand)
                        );
                        Assert.Equal("Open…  ·  Ctrl+O", startOpenButton.Content);

                        model.Execute("foo");
                        Assert.Equal("No drawing is open: Ctrl+O opens a drawing.", model.History.Last());
                        Assert.Equal(
                            "Welcome. Ctrl+O opens a drawing, Ctrl+N starts a new drawing.",
                            MainViewModel.NewDrawingWelcomeText
                        );
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                });
            }
        }

        // ---- Helpers

        private static MainViewModel NewModel(TestFolder folder) =>
            new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };

        private static PropertyRowViewModel Row(MainViewModel model, string label) =>
            Assert.Single(model.PropertyGroups.SelectMany(g => g.Rows), r => r.Label == label);

        private static TextBlock FindCursorTextBlock(CadWorkspace workspace) =>
            Assert.Single(Descendants(workspace).OfType<TextBlock>(), tb =>
                BindingOperations.GetBinding(tb, TextBlock.TextProperty)?.Path?.Path == nameof(MainViewModel.CursorText)
            );

        private static string WriteGrid(TestFolder folder)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "GRID" });
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0)) { Layer = "GRID" }
            );
            Directory.CreateDirectory(Path.Combine(folder.FullPath, "xref"));
            return folder.Write(Path.Combine("xref", "grid.dxf"), database);
        }

        private static string WriteLogo(TestFolder folder)
        {
            string path = Path.Combine(folder.FullPath, "logo.png");

            using (var bitmap = new SKBitmap(new SKImageInfo(40, 30, SKColorType.Rgba8888, SKAlphaType.Unpremul)))
            using (var canvas = new SKCanvas(bitmap))
            using (var red = new SKPaint { Color = SKColors.Red })
            {
                bitmap.Erase(SKColors.Transparent);
                canvas.DrawCircle(20, 15, 10, red);

                using (SKData data = bitmap.Encode(SKEncodedImageFormat.Png, 100))
                {
                    File.WriteAllBytes(path, data.ToArray());
                }
            }

            return path;
        }

        private static MainViewModel PlanWithXrefAndImage(TestFolder folder, out string grid, out string logo)
        {
            grid = WriteGrid(folder);
            logo = WriteLogo(folder);
            MainViewModel model = NewModel(folder);
            Assert.True(model.Open(folder.Write("plan-level2.dxf", CadTemplate.CreateMetric())));

            foreach (
                string answer in new[]
                {
                    "-XREF",
                    "A",
                    grid,
                    "0,0",
                    string.Empty,
                    string.Empty,
                    string.Empty,
                    "-IMAGE",
                    "A",
                    logo,
                    "10,20",
                    string.Empty,
                    string.Empty,
                }
            )
            {
                model.Execute(answer);
            }

            return model;
        }
    }
}
