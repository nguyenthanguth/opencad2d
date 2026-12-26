using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Window-free tests for U9 M1 (E1): layout tab right-click menu (Hide before Dock), Model tab menu (layout-only
    /// items omitted), rename in place, choosing tabs, delete confirmation and last-layout replacement, Move or Copy
    /// dialog, copy message pairing, drag-to-reorder, Activate Previous Layout, Dock above Status Bar, and LAYOUTTAB.
    /// </summary>
    public sealed class LayoutTabMenuTests
    {
        private static MainViewModel OpenWithLayouts(string folder, int count)
        {
            var db = new DxfDatabase("AC1027");
            CadTemplate.UseMillimetreSheet(db);

            for (int i = 2; i <= count; i++)
            {
                var layout = new DxfLayout { LayoutName = "Layout" + i };
                layout.AddToLayoutDictionary(db, null);
                layout.Initialize();
            }

            string path = Path.Combine(folder, "layouts-" + count + ".dxf");
            CadDocument.From(db, path).SaveAs(path);

            var model = new MainViewModel { SettingsPath = Path.Combine(folder, "settings.json") };
            model.Open(path);
            return model;
        }

        private static CadMenuItemViewModel FindItem(IReadOnlyList<CadMenuItemViewModel> items, string header) =>
            items.Single(i => !i.IsSeparator && i.Header == header);

        private static void Layout(FrameworkElement element, double width, double height)
        {
            element.Width = width;
            element.Height = height;
            element.Measure(new Size(width, height));
            element.Arrange(new Rect(0, 0, width, height));
            element.UpdateLayout();
        }

        [Fact]
        public void LayoutTab_MenuListsItemsInOrder_WithExportDisabled_AndModelMenuOmitsLayoutOnlyItems()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = OpenWithLayouts(folder.FullPath, 2);

                IReadOnlyList<CadMenuItemViewModel> layoutMenu = model.SpaceTabs[1].Menu();
                string[] layoutHeaders = layoutMenu.Where(i => !i.IsSeparator).Select(i => i.Header).ToArray();
                Assert.Equal(
                    new[]
                    {
                        "New Layout",
                        "From Template…",
                        "Delete",
                        "Rename",
                        "Move or Copy…",
                        "Select All Layouts",
                        "Activate Previous Layout",
                        "Activate Model Tab",
                        "Page Setup Manager…",
                        "Plot…",
                        "Import Layout as Sheet…",
                        "Export Layout to Model…",
                        "Hide Layout and Model tabs",
                        "Dock above Status Bar",
                    },
                    layoutHeaders
                );

                CadMenuItemViewModel export = FindItem(layoutMenu, "Export Layout to Model…");
                Assert.False(export.IsEnabled);
                Assert.Equal("Not built yet.", export.ToolTip);

                CadMenuItemViewModel import = FindItem(layoutMenu, "Import Layout as Sheet…");
                Assert.False(import.IsEnabled);

                // Lead decision D-E1: layout-only items are omitted from the Model tab menu.
                IReadOnlyList<CadMenuItemViewModel> modelMenu = model.SpaceTabs[0].Menu();
                string[] modelHeaders = modelMenu.Where(i => !i.IsSeparator).Select(i => i.Header).ToArray();
                Assert.Equal(
                    new[]
                    {
                        "New Layout",
                        "From Template…",
                        "Select All Layouts",
                        "Activate Previous Layout",
                        "Page Setup Manager…",
                        "Plot…",
                        "Hide Layout and Model tabs",
                        "Dock above Status Bar",
                    },
                    modelHeaders
                );
                Assert.DoesNotContain("Delete", modelHeaders);
                Assert.DoesNotContain("Rename", modelHeaders);
                Assert.DoesNotContain("Move or Copy…", modelHeaders);
                Assert.DoesNotContain("Activate Model Tab", modelHeaders);
                Assert.DoesNotContain("Import Layout as Sheet…", modelHeaders);
                Assert.DoesNotContain("Export Layout to Model…", modelHeaders);
            }
        }

        [Fact]
        public void RenameInPlace_RenamesInOneUndoStep_AndRefusesTakenOrInvalidNamesKeepingBoxOpen()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = OpenWithLayouts(folder.FullPath, 2);
                SpaceTabViewModel layout1 = model.SpaceTabs[1];

                // Cannot rename Model.
                Assert.False(model.BeginRenameTab(model.SpaceTabs[0]));

                // Invalid name keeps the editor open and writes AutoCAD's refusal to the command line.
                Assert.True(model.BeginRenameTab(layout1));
                Assert.True(layout1.IsRenaming);
                layout1.EditName = "A/B";
                Assert.False(model.CommitRenameTab(layout1));
                Assert.True(layout1.IsRenaming);
                Assert.Contains(model.History, h => h.Contains("Invalid characters in Layout name"));

                // Taken name keeps the editor open and writes AutoCAD's refusal.
                layout1.EditName = "Layout2";
                Assert.False(model.CommitRenameTab(layout1));
                Assert.True(layout1.IsRenaming);
                Assert.Contains(model.History, h => h.Contains("Layout \"Layout2\" already exists, not renamed."));

                // Valid name renames in one undo step; U restores Layout1.
                layout1.EditName = "A1";
                Assert.True(model.CommitRenameTab(layout1));
                Assert.Equal(new[] { "Model", "A1", "Layout2" }, model.SpaceTabs.Select(t => t.Name).ToArray());
                Assert.Equal("LAYOUT", model.Document.NextUndo.Name);

                Assert.True(model.Undo());
                Assert.Equal(new[] { "Model", "Layout1", "Layout2" }, model.SpaceTabs.Select(t => t.Name).ToArray());

                // A name with spaces renames cleanly in one undo step.
                SpaceTabViewModel spaced = model.SpaceTabs[1];
                Assert.True(model.BeginRenameTab(spaced));
                spaced.EditName = "Floor 1";
                Assert.True(model.CommitRenameTab(spaced));
                Assert.Equal(new[] { "Model", "Floor 1", "Layout2" }, model.SpaceTabs.Select(t => t.Name).ToArray());
                Assert.True(model.Undo());
                Assert.Equal(new[] { "Model", "Layout1", "Layout2" }, model.SpaceTabs.Select(t => t.Name).ToArray());

                // Cancel drops the rename without touching the document.
                SpaceTabViewModel fresh = model.SpaceTabs[1];
                Assert.True(model.BeginRenameTab(fresh));
                fresh.EditName = "Draft";
                model.CancelRenameTab(fresh);
                Assert.False(fresh.IsRenaming);
                Assert.Equal("Layout1", fresh.Name);
            }
        }

        [Fact]
        public void Delete_OnOnlyOrAllLayouts_AsksReplacesWithNewLayoutAndUndoesInOneStep()
        {
            using (var folder = new TestFolder())
            {
                // Single layout: Delete confirms, deletes Layout1, leaves a new Layout1 (as LAYOUT Delete does), and one U restores the old one.
                MainViewModel single = OpenWithLayouts(folder.FullPath, 1);
                IReadOnlyList<string> singleAsked = null;
                bool singleAnswer = false;
                single.ConfirmDeleteLayouts = names =>
                {
                    singleAsked = names;
                    return singleAnswer;
                };
                Assert.False(single.DeleteLayoutTabs(single.SpaceTabs[1]));
                Assert.Equal(new[] { "Layout1" }, singleAsked);
                Assert.Equal(new[] { "Model", "Layout1" }, single.SpaceTabs.Select(t => t.Name).ToArray());

                singleAnswer = true;
                Assert.True(single.DeleteLayoutTabs(single.SpaceTabs[1]));
                Assert.Equal(new[] { "Model", "Layout1" }, single.SpaceTabs.Select(t => t.Name).ToArray());
                Assert.Contains(single.History, h => h.Contains("Layout \"Layout1\" deleted."));
                Assert.True(single.Undo());
                Assert.Equal(new[] { "Model", "Layout1" }, single.SpaceTabs.Select(t => t.Name).ToArray());

                // Three layouts: Select All > Delete confirms all three, leaves a new Layout1 (the first name no layout has, as AutoCAD 2021), and one U restores all three.
                MainViewModel three = OpenWithLayouts(folder.FullPath, 3);
                IReadOnlyList<string> askedNames = null;
                bool answer = true;
                three.ConfirmDeleteLayouts = names =>
                {
                    askedNames = names;
                    return answer;
                };

                three.SelectAllLayouts();
                Assert.False(three.SpaceTabs[0].IsChosen);
                Assert.True(three.SpaceTabs[1].IsChosen);
                Assert.True(three.SpaceTabs[2].IsChosen);
                Assert.True(three.SpaceTabs[3].IsChosen);

                Assert.True(three.DeleteLayoutTabs(three.SpaceTabs[1]));
                Assert.Equal(new[] { "Layout1", "Layout2", "Layout3" }, askedNames);
                Assert.Equal(new[] { "Model", "Layout1" }, three.SpaceTabs.Select(t => t.Name).ToArray());
                Assert.Contains(three.History, h => h.Contains("Layout \"Layout1\" deleted."));
                Assert.Contains(three.History, h => h.Contains("Layout \"Layout2\" deleted."));
                Assert.Contains(three.History, h => h.Contains("Layout \"Layout3\" deleted."));
                Assert.True(three.Undo());
                Assert.Equal(
                    new[] { "Model", "Layout1", "Layout2", "Layout3" },
                    three.SpaceTabs.Select(t => t.Name).ToArray()
                );

                // Select All, unchoose Layout1 with Ctrl+click, Cancel deletes nothing, OK deletes 2 of 3 in one undo step.
                three.SelectAllLayouts();
                three.ClickSpaceTab(three.SpaceTabs[1], ctrl: true, shift: false);
                Assert.False(three.SpaceTabs[1].IsChosen);
                Assert.True(three.SpaceTabs[2].IsChosen);
                Assert.True(three.SpaceTabs[3].IsChosen);

                answer = false;
                Assert.False(three.DeleteLayoutTabs(three.SpaceTabs[2]));
                Assert.Equal(new[] { "Layout2", "Layout3" }, askedNames);
                Assert.Equal(4, three.SpaceTabs.Count);

                // Check the confirmation question wording (window-free).
                TextWindowTextBoxTests.OnSta(() =>
                {
                    CadQuestionWindow question = CadQuestionWindow.ForDeleteLayouts(askedNames);
                    TextBlock body = RibbonWave4Harness
                        .Descendants(question.Body)
                        .OfType<TextBlock>()
                        .FirstOrDefault(t => t.Text.Contains("permanently deleted"));
                    Assert.NotNull(body);
                    Assert.Equal("The selected layouts (Layout2, Layout3) will be permanently deleted.", body.Text);
                });

                // OK deletes both in one undo step; one U restores both.
                answer = true;
                Assert.True(three.DeleteLayoutTabs(three.SpaceTabs[2]));
                Assert.Equal(new[] { "Model", "Layout1" }, three.SpaceTabs.Select(t => t.Name).ToArray());

                Assert.True(three.Undo());
                Assert.Equal(
                    new[] { "Model", "Layout1", "Layout2", "Layout3" },
                    three.SpaceTabs.Select(t => t.Name).ToArray()
                );
            }
        }

        [Fact]
        public void ChoosingTabs_ShiftClickAndPlainClick_WorkAsDesigned()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = OpenWithLayouts(folder.FullPath, 4);

                // Plain click Layout1 sets anchor, clears chosen.
                model.ClickSpaceTab(model.SpaceTabs[1], ctrl: false, shift: false);
                Assert.True(model.SpaceTabs[1].IsActive);
                Assert.All(model.SpaceTabs, t => Assert.False(t.IsChosen));

                // Shift+click Layout3 chooses Layout1..Layout3.
                model.ClickSpaceTab(model.SpaceTabs[3], ctrl: false, shift: true);
                Assert.False(model.SpaceTabs[0].IsChosen);
                Assert.True(model.SpaceTabs[1].IsChosen);
                Assert.True(model.SpaceTabs[2].IsChosen);
                Assert.True(model.SpaceTabs[3].IsChosen);
                Assert.False(model.SpaceTabs[4].IsChosen);

                // Plain click Layout4 clears chosen and activates Layout4.
                model.ClickSpaceTab(model.SpaceTabs[4], ctrl: false, shift: false);
                Assert.True(model.SpaceTabs[4].IsActive);
                Assert.All(model.SpaceTabs, t => Assert.False(t.IsChosen));
            }
        }

        [Fact]
        public void MoveOrCopyDialog_MovesToEndAndCopiesAsLayout1Two_WithWindowBodyChecks()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = OpenWithLayouts(folder.FullPath, 3);

                // Move Layout1 to (move to end) -> Layout2, Layout3, Layout1.
                MoveCopyLayoutViewModel seenDialog = null;
                model.ShowMoveCopyLayout = dialog =>
                {
                    seenDialog = dialog;
                    Assert.Equal(
                        new[] { "Layout1", "Layout2", "Layout3", MoveCopyLayoutViewModel.MoveToEnd },
                        dialog.Targets
                    );
                    dialog.SelectedTarget = MoveCopyLayoutViewModel.MoveToEnd;
                    dialog.CreateCopy = false;
                    return true;
                };

                FindItem(model.SpaceTabs[1].Menu(), "Move or Copy…").Command.Execute(null);
                Assert.NotNull(seenDialog);
                Assert.Equal(
                    new[] { "Model", "Layout2", "Layout3", "Layout1" },
                    model.SpaceTabs.Select(t => t.Name).ToArray()
                );
                Assert.Equal("TABORDER", model.Document.NextUndo.Name);

                // Copy Layout1 before Layout2 -> "Layout1 (2)" placed before Layout2.
                model.ShowMoveCopyLayout = dialog =>
                {
                    dialog.SelectedTarget = "Layout2";
                    dialog.CreateCopy = true;
                    return true;
                };

                FindItem(model.SpaceTabs[3].Menu(), "Move or Copy…").Command.Execute(null);
                Assert.Equal(
                    new[] { "Model", "Layout1 (2)", "Layout2", "Layout3", "Layout1" },
                    model.SpaceTabs.Select(t => t.Name).ToArray()
                );

                // Window builds cleanly offscreen (300 wide, targets list + Create a copy + OK/Cancel).
                TextWindowTextBoxTests.OnSta(() =>
                {
                    _ = PackUriHelper.UriSchemePack;
                    var vm = new MoveCopyLayoutViewModel(new[] { "Layout1", "Layout2" }, new[] { "Layout1" });
                    var window = new MoveCopyLayoutWindow(vm);

                    try
                    {
                        Assert.Equal(300.0, window.Width);
                        Assert.NotNull(window.Body);
                    }
                    finally
                    {
                        window.Close();
                    }
                });
            }
        }

        [Fact]
        public void CopyLayoutTabs_GivenNamesOutOfTabOrder_PairsEachMessageWithItsOwnSource()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = OpenWithLayouts(folder.FullPath, 3);

                Assert.True(model.CopyLayoutTabs(new[] { "Layout3", "Layout1" }, null));
                Assert.Equal(
                    new[] { "Model", "Layout1", "Layout2", "Layout3", "Layout1 (2)", "Layout3 (2)" },
                    model.SpaceTabs.Select(t => t.Name).ToArray()
                );
                Assert.Contains(model.History, h => h == "Layout \"Layout1\" copied to \"Layout1 (2)\".");
                Assert.Contains(model.History, h => h == "Layout \"Layout3\" copied to \"Layout3 (2)\".");
                Assert.DoesNotContain(model.History, h => h == "Layout \"Layout3\" copied to \"Layout1 (2)\".");
                Assert.DoesNotContain(model.History, h => h == "Layout \"Layout1\" copied to \"Layout3 (2)\".");
            }
        }

        [Fact]
        public void ActivatePreviousLayout_AndPageSetupAndPlotActOnRightClickedTab()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = OpenWithLayouts(folder.FullPath, 2);

                // Initially on Model with no previous space -> Activate Previous Layout disabled.
                Assert.False(FindItem(model.SpaceTabs[0].Menu(), "Activate Previous Layout").IsEnabled);

                // Switch to Layout2; Model becomes previous.
                model.SelectSpace(model.SpaceTabs[2].Space);
                Assert.True(FindItem(model.SpaceTabs[2].Menu(), "Activate Previous Layout").IsEnabled);
                FindItem(model.SpaceTabs[2].Menu(), "Activate Previous Layout").Command.Execute(null);
                Assert.Same(model.Document.ModelSpace, model.Space);

                // Right-click Layout2 while on Model: Page Setup Manager opens on Layout2 without switching Space.
                PageSetupManagerViewModel openedManager = null;
                model.ShowPageSetupManager = m => openedManager = m;
                FindItem(model.SpaceTabs[2].Menu(), "Page Setup Manager…").Command.Execute(null);
                Assert.NotNull(openedManager);
                Assert.Equal("Layout2", openedManager.Space.Name);
                Assert.Equal("Current layout: Layout2", openedManager.LayoutText);
                Assert.Same(model.Document.ModelSpace, model.Space);

                // Right-click Layout2 while on Model: Plot opens on Layout2 without switching Space.
                PlotDialogViewModel openedPlot = null;
                model.ShowPlot = p =>
                {
                    openedPlot = p;
                    return false;
                };
                FindItem(model.SpaceTabs[2].Menu(), "Plot…").Command.Execute(null);
                Assert.NotNull(openedPlot);
                Assert.Equal("Plot - Layout2", openedPlot.Title);
                Assert.Same(model.Document.ModelSpace, model.Space);

                // Multi-tab Plot opens Publish pre-filtered to the chosen layouts only.
                model.SelectAllLayouts();
                PublishViewModel openedPublish = null;
                model.ShowPublish = p =>
                {
                    openedPublish = p;
                    return false;
                };
                FindItem(model.SpaceTabs[1].Menu(), "Plot…").Command.Execute(null);
                Assert.NotNull(openedPublish);
                Assert.Equal(
                    new[] { "Layout1", "Layout2" },
                    openedPublish.List.Sheets.Select(s => s.LayoutName).ToArray()
                );

                // Editing tab actions end a running command first.
                model.StartCommand("LINE");
                Assert.True(model.IsCommandRunning);
                Assert.True(model.MoveLayoutTabs(new[] { "Layout1" }, null));
                Assert.False(model.IsCommandRunning);
                Assert.Equal(new[] { "Model", "Layout2", "Layout1" }, model.SpaceTabs.Select(t => t.Name).ToArray());
            }
        }

        [Fact]
        public void PlotFromTheMenuOfAnotherLayoutTab_TakesTheLiveViewOfThatLayout_NotItsExtents()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = OpenWithLayouts(folder.FullPath, 2);
                CadSpace layout2 = model.SpaceTabs[2].Space;
                DxfViewport sheet = layout2.Layout.GetViewports().First(v => v.Number == 1);
                sheet.ViewCenter = new GeoPoint2(50.0, 40.0);
                sheet.ViewHeight = 30.0;
                Assert.Same(model.Document.ModelSpace, model.Space);

                PlotDialogViewModel openedPlot = null;
                model.ShowPlot = p =>
                {
                    openedPlot = p;
                    return false;
                };
                FindItem(model.SpaceTabs[2].Menu(), "Plot…").Command.Execute(null);

                // As PLOT: the view the window keeps of the layout, else viewport 1's saved view; not the layout's extents.
                DisplayBox expected = CadCommands.DisplayOf(model.Session, model.Document, layout2);
                DisplayBox extents = model.Document.GetDisplay(layout2).Bounds;
                Assert.False(expected.IsEmpty);
                Assert.True(Math.Abs(expected.MaxY - expected.MinY - (extents.MaxY - extents.MinY)) > 1.0);
                Assert.Equal(expected.MinX, openedPlot.JobDisplay.MinX, 6);
                Assert.Equal(expected.MinY, openedPlot.JobDisplay.MinY, 6);
                Assert.Equal(expected.MaxX, openedPlot.JobDisplay.MaxX, 6);
                Assert.Equal(expected.MaxY, openedPlot.JobDisplay.MaxY, 6);
            }
        }

        [Fact]
        public void HideTabs_SetsLayoutTabZero_AndSpaceButtonMenuRestoresIt()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = OpenWithLayouts(folder.FullPath, 2);
                CadSystemVariable layoutTabVar = model.Session.Registry.FindVariable("LAYOUTTAB");
                Assert.NotNull(layoutTabVar);
                Assert.Equal(1, Convert.ToInt32(model.Session.Editor.GetVariable("LAYOUTTAB")));
                Assert.True(model.AreSpaceTabsShown);
                Assert.Empty(model.SpaceButtonMenu());

                // Hide via menu sets AreSpaceTabsShown false and LAYOUTTAB 0.
                FindItem(model.SpaceTabs[1].Menu(), "Hide Layout and Model tabs").Command.Execute(null);
                Assert.False(model.AreSpaceTabsShown);
                Assert.Equal(0, Convert.ToInt32(model.Session.Editor.GetVariable("LAYOUTTAB")));

                // MODEL/PAPER right-click menu offers "Display Layout and Model Tabs".
                IReadOnlyList<CadMenuItemViewModel> spaceBtnMenu = model.SpaceButtonMenu();
                CadMenuItemViewModel display = Assert.Single(spaceBtnMenu);
                Assert.Equal("Display Layout and Model Tabs", display.Header);
                display.Command.Execute(null);

                Assert.True(model.AreSpaceTabsShown);
                Assert.Equal(1, Convert.ToInt32(model.Session.Editor.GetVariable("LAYOUTTAB")));

                // Typing LAYOUTTAB 0 hides tabs, LAYOUTTAB 1 shows them.
                model.Execute("LAYOUTTAB");
                model.Execute("0");
                Assert.False(model.AreSpaceTabsShown);
                model.Execute("LAYOUTTAB");
                model.Execute("1");
                Assert.True(model.AreSpaceTabsShown);
            }
        }

        [Fact]
        public void DockAboveStatusBar_AndDragDropTarget_WorkInWorkspaceWithoutWindow()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    _ = PackUriHelper.UriSchemePack;
                    MainViewModel model = OpenWithLayouts(folder.FullPath, 3);
                    var workspace = new CadWorkspace { DataContext = model };

                    try
                    {
                        Layout(workspace, 1280, 720);

                        var aboveBar = (Border)workspace.FindName("SpaceTabsAboveBar");
                        var inlineSlot = (Grid)workspace.FindName("SpaceTabsInlineSlot");
                        var aboveSlot = (Grid)workspace.FindName("SpaceTabsAboveSlot");
                        var host = (Grid)workspace.FindName("SpaceTabsHost");
                        Assert.NotNull(aboveBar);
                        Assert.Equal(Visibility.Collapsed, aboveBar.Visibility);
                        Assert.Same(inlineSlot, host.Parent);

                        // Drag drop target at x = 0 (over Model) never lands before Model: lands before Layout1.
                        Assert.True(
                            workspace.ComputeSpaceTabDropTarget(0.0, out string beforeAtZero, out double barAtZero)
                        );
                        Assert.Equal("Layout1", beforeAtZero);
                        Assert.True(barAtZero > 0.0, "Insertion bar must stay right of Model tab.");

                        // Drag drop target past the last layout lands at end (before = null).
                        Assert.True(workspace.ComputeSpaceTabDropTarget(5000.0, out string beforeAtEnd, out _));
                        Assert.Null(beforeAtEnd);

                        // Dock above Status Bar moves SpaceTabsHost into the 24-high row above the status bar.
                        FindItem(model.SpaceTabs[1].Menu(), "Dock above Status Bar").Command.Execute(null);
                        Assert.True(model.AreSpaceTabsAbove);
                        Assert.True(model.Settings.LayoutTabsAbove);
                        Assert.Equal(
                            "Dock inline with Status Bar",
                            FindItem(model.SpaceTabs[1].Menu(), "Dock inline with Status Bar").Header
                        );

                        Layout(workspace, 1280, 720);
                        Assert.Equal(Visibility.Visible, aboveBar.Visibility);
                        Assert.Equal(24.0, aboveBar.ActualHeight, 1);
                        Assert.Same(aboveSlot, host.Parent);

                        // Dock inline puts it back in the status bar.
                        FindItem(model.SpaceTabs[1].Menu(), "Dock inline with Status Bar").Command.Execute(null);
                        Layout(workspace, 1280, 720);
                        Assert.Equal(Visibility.Collapsed, aboveBar.Visibility);
                        Assert.Same(inlineSlot, host.Parent);
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });
        }

        [Fact]
        public void DockAboveStatusBar_WithTwentyLayouts_AppliesOverflowRuleInAboveRow()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    _ = PackUriHelper.UriSchemePack;
                    MainViewModel model = OpenWithLayouts(folder.FullPath, 20);
                    model.AreSpaceTabsAbove = true;
                    var workspace = new CadWorkspace { DataContext = model };

                    try
                    {
                        Layout(workspace, 1280, 720);
                        Layout(workspace, 1280, 720);

                        var aboveBar = (Border)workspace.FindName("SpaceTabsAboveBar");
                        var overflowButton = (Button)workspace.FindName("SpaceOverflowButton");
                        Assert.Equal(Visibility.Visible, aboveBar.Visibility);
                        Assert.Equal(24.0, aboveBar.ActualHeight, 1);
                        Assert.Equal(Visibility.Visible, overflowButton.Visibility);
                    }
                    finally
                    {
                        workspace.DrawingCanvas.Dispose();
                    }
                }
            });
        }
    }
}
