using System;
using System.Collections.Generic;
using System.IO;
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
    /// U12-04: Layer Properties Manager as a modeless palette (floating or docked), following the active drawing,
    /// locking edits while a command runs, toggling from the ribbon and LAYER/LAYERCLOSE, and persisting its
    /// dock side, docked width, floating bounds and open state across sessions.
    /// </summary>
    public sealed class LayerManagerPaletteTests
    {
        private static MainViewModel OpenTwo(TestFolder folder, out CadDocument first, out CadDocument second)
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
            first = CadDocument.From(TestFiles.Room(out _, out _), Path.Combine(folder.FullPath, "plan-level2.dxf"));
            second = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder.FullPath, "plan-level3.dxf"));
            second.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "HVAC", ColorIndex = 4 });
            model.OpenDocument(first);
            model.OpenDocument(second);
            model.OpenDocument(first);
            return model;
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                yield return child;

                foreach (DependencyObject below in Descendants(child))
                {
                    yield return below;
                }
            }
        }

        [Fact]
        public void LayerCloseCommand_IsRecognisedAtTheCommandPrompt()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = OpenTwo(folder, out _, out _);

                model.Execute("LAYERCLOSE");

                Assert.DoesNotContain(model.History, line =>
                    line.StartsWith("Unknown command", StringComparison.Ordinal)
                );
            }
        }

        [Fact]
        public void LayerTwice_KeepsOneManagerInstance_LayerCloseCloses_AndRibbonToggleToggles()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = OpenTwo(folder, out CadDocument first, out _);
                int requested = 0;
                model.LayerManagerRequested += (s, e) => requested++;

                Assert.False(model.IsLayerManagerShown);
                Assert.Null(model.LayerManager);

                model.Execute("LAYER");

                Assert.True(model.IsLayerManagerShown);
                LayerManagerViewModel manager = model.LayerManager;
                Assert.NotNull(manager);
                Assert.Same(first, manager.Document);
                Assert.Equal(1, requested);

                // Second LAYER keeps the same manager instance and brings it forward.
                model.Execute("LAYER");

                Assert.True(model.IsLayerManagerShown);
                Assert.Same(manager, model.LayerManager);
                Assert.Equal(2, requested);

                // LAYERCLOSE closes it.
                model.Execute("LAYERCLOSE");

                Assert.False(model.IsLayerManagerShown);
                Assert.Null(model.LayerManager);

                // Ribbon toggle (Home › Layers LayerManagerCommand) opens then closes it.
                model.LayerManagerCommand.Execute(null);
                Assert.True(model.IsLayerManagerShown);
                Assert.NotNull(model.LayerManager);

                model.LayerManagerCommand.Execute(null);
                Assert.False(model.IsLayerManagerShown);
                Assert.Null(model.LayerManager);

                // View › Palettes toggle (StartCommandCommand with "LAYER") also toggles it.
                model.StartCommandCommand.Execute("LAYER");
                Assert.True(model.IsLayerManagerShown);

                model.StartCommandCommand.Execute("LAYER");
                Assert.False(model.IsLayerManagerShown);
            }
        }

        [Fact]
        public void SwitchingDrawings_RebuildsManager_DisposesOldOne_AndCarriesFilterSortAndNameWidth()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = OpenTwo(folder, out CadDocument first, out CadDocument second);
                CadLayerFilters.AddProperty(first, null, "Shared", "NAME==\"*\"");
                CadLayerFilters.AddProperty(second, null, "Shared", "NAME==\"*\"");

                model.Execute("LAYER");
                LayerManagerViewModel oldManager = model.LayerManager;
                Assert.Same(first, oldManager.Document);

                oldManager.SearchText = "WALL";
                oldManager.NameWidth = 220.0;
                oldManager.SortBy("Colour");
                oldManager.SortBy("Colour"); // descending
                oldManager.SelectedFilter = oldManager.Find(new[] { "Shared" });

                // Switch to second drawing: rebuilt, old disposed, filter/sort/width carried, search/selection cleared.
                model.OpenDocument(second);
                LayerManagerViewModel newManager = model.LayerManager;
                Assert.NotNull(newManager);
                Assert.NotSame(oldManager, newManager);
                Assert.Same(second, newManager.Document);
                Assert.Equal(string.Empty, newManager.SearchText);
                Assert.Equal(220.0, newManager.NameWidth);
                Assert.Equal("Colour", newManager.SortColumn);
                Assert.True(newManager.SortDescending);
                Assert.Equal("Shared", newManager.SelectedFilter.Name);
                Assert.Contains(newManager.Rows, r => r.Name == "HVAC");

                // Modifying the old drawing's layers does not trigger a refresh on either the disposed old manager or the new one.
                int oldRefreshes = 0;
                int newRefreshes = 0;
                oldManager.Rows.CollectionChanged += (s, e) => oldRefreshes++;
                newManager.Rows.CollectionChanged += (s, e) => newRefreshes++;

                Assert.True(CadLayerEditor.Add(first, "OLD_ONLY").Succeeded);

                Assert.Equal(0, oldRefreshes);
                Assert.Equal(0, newRefreshes);
                Assert.DoesNotContain(newManager.Rows, r => r.Name == "OLD_ONLY");

                // Closing all drawings hides the palette while IsLayerManagerShown stays true, and opening a drawing brings it back.
                model.AskSaveChanges = _ => CadSaveChoice.DontSave;
                Assert.True(model.CloseDocument());
                Assert.True(model.CloseDocument());

                Assert.False(model.HasDocument);
                Assert.True(model.IsLayerManagerShown);
                Assert.False(model.IsLayerManagerFloating);
                Assert.False(model.IsLayerManagerDocked);
                Assert.Null(model.LayerManager);

                CadDocument third = CadDocument.From(
                    CadTemplate.CreateMetric(),
                    Path.Combine(folder.FullPath, "plan-level4.dxf")
                );
                model.OpenDocument(third);

                Assert.True(model.IsLayerManagerShown);
                Assert.NotNull(model.LayerManager);
                Assert.Same(third, model.LayerManager.Document);
                // Third drawing has no "Shared" filter, so it falls back to All.
                Assert.Equal("All", model.LayerManager.SelectedFilter.Name);
            }
        }

        [Fact]
        public void WhileLineRuns_IsEditableAndEditCommandsAreFalse_AndAfterEscTheyReEnable()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = OpenTwo(folder, out _, out _);
                model.Execute("LAYER");
                LayerManagerViewModel manager = model.LayerManager;
                manager.SelectedRow = manager.Rows.First(r => r.Name == "COLUMNS");

                Assert.True(manager.IsEditable);
                Assert.Equal(string.Empty, manager.RunningCommand);
                Assert.True(manager.NewLayerCommand.CanExecute(null));
                Assert.True(manager.DeleteCommand.CanExecute(null));
                Assert.True(manager.SetCurrentCommand.CanExecute(null));
                Assert.True(manager.NewLayerVpFrozenCommand.CanExecute(null));
                Assert.True(manager.NewPropertyFilterCommand.CanExecute(null));
                Assert.True(manager.NewGroupFilterCommand.CanExecute(null));

                model.Execute("LINE");
                model.Execute("0,0");

                Assert.False(manager.IsEditable);
                Assert.Equal("LINE", manager.RunningCommand);
                Assert.Equal(
                    "LINE is running. Changes can be made when it ends (Esc ends it).",
                    manager.RunningCommandBanner
                );
                Assert.False(manager.NewLayerCommand.CanExecute(null));
                Assert.False(manager.DeleteCommand.CanExecute(null));
                Assert.False(manager.SetCurrentCommand.CanExecute(null));
                Assert.False(manager.RenameCommand.CanExecute(null));
                Assert.False(manager.NewLayerVpFrozenCommand.CanExecute(null));
                Assert.False(manager.NewPropertyFilterCommand.CanExecute(null));
                Assert.False(manager.NewGroupFilterCommand.CanExecute(null));
                Assert.Null(manager.NewLayer());

                // Search, sort and column width stay live while a command runs.
                manager.SearchText = "COL";
                Assert.Single(manager.Rows);
                manager.SearchText = string.Empty;
                manager.SelectedRow = manager.Rows.First(r => r.Name == "COLUMNS");
                manager.SortBy("Name");
                Assert.True(manager.SortDescending);
                manager.NameWidth = 200.0;
                Assert.Equal(200.0, manager.NameWidth);

                model.Escape();

                Assert.True(manager.IsEditable);
                Assert.Equal(string.Empty, manager.RunningCommand);
                Assert.True(manager.NewLayerCommand.CanExecute(null));
                Assert.True(manager.DeleteCommand.CanExecute(null));
                Assert.True(manager.SetCurrentCommand.CanExecute(null));
            }
        }

        [Fact]
        public void MinusLayerTypedWhilePaletteIsOpen_ShowsTheNewLayerInRowsAtOnce()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = OpenTwo(folder, out _, out _);
                model.Execute("LAYER");
                LayerManagerViewModel manager = model.LayerManager;
                Assert.DoesNotContain(manager.Rows, r => r.Name == "PLUMBING");

                model.Execute("-LAYER");
                model.Execute("New");
                model.Execute("PLUMBING");
                model.Execute("");

                Assert.Contains(manager.Rows, r => r.Name == "PLUMBING");
            }
        }

        [Fact]
        public void TransparentLayerInsideLine_LeavesLineRunningAndRequestsPaletteInsteadOfMinusLayer()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = OpenTwo(folder, out _, out _);
                int requests = 0;
                model.LayerManagerRequested += (s, e) => requests++;

                model.Execute("LINE");
                model.Execute("0,0");
                model.Execute("'LAYER");

                Assert.True(model.IsCommandRunning);
                Assert.Equal("LINE", model.Session.Current?.Name);
                Assert.True(model.IsLayerManagerShown);
                Assert.NotNull(model.LayerManager);
                Assert.False(model.LayerManager.IsEditable);
                Assert.Equal(1, requests);
                Assert.Contains("Resuming LINE command.", model.History);

                // 'LAYERCLOSE inside LINE also leaves LINE running and closes the palette.
                model.Execute("'LAYERCLOSE");

                Assert.True(model.IsCommandRunning);
                Assert.Equal("LINE", model.Session.Current?.Name);
                Assert.False(model.IsLayerManagerShown);

                // Ribbon Layer Properties button ends LINE first (^C^C'_Layer) and opens the palette editable.
                model.LayerManagerCommand.Execute(null);

                Assert.False(model.IsCommandRunning);
                Assert.True(model.IsLayerManagerShown);
                Assert.NotNull(model.LayerManager);
                Assert.True(model.LayerManager.IsEditable);
            }
        }

        [Fact]
        public void SettingsRoundTrip_PersistsDockWidthBoundsAndOpenState_AndReopensAtStartup()
        {
            using (var folder = new TestFolder())
            {
                string path = Path.Combine(folder.FullPath, "settings.json");
                var saved = new GlobalSettings
                {
                    LayerManagerDock = "Left",
                    LayerManagerWidth = 700.0,
                    LayerManagerOpen = true,
                    LayerManagerBounds = new CadWindowPlacement(120, 90, 900, 520, false, 1.0),
                };
                saved.Save(path);

                GlobalSettings loaded = GlobalSettings.Load(path);
                Assert.Equal("Left", loaded.LayerManagerDock);
                Assert.Equal(700.0, loaded.LayerManagerWidth);
                Assert.True(loaded.LayerManagerOpen);
                Assert.NotNull(loaded.LayerManagerBounds);
                Assert.Equal(120, loaded.LayerManagerBounds.Left);
                Assert.Equal(90, loaded.LayerManagerBounds.Top);
                Assert.Equal(900, loaded.LayerManagerBounds.Width);
                Assert.Equal(520, loaded.LayerManagerBounds.Height);

                // Fresh MainViewModel with these settings reopens the palette when a drawing is shown.
                var fresh = new MainViewModel { SettingsPath = path };
                fresh.ApplySettings(loaded);
                Assert.False(fresh.IsLayerManagerShown);
                Assert.Null(fresh.LayerManager);

                CadDocument doc = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(folder.FullPath, "a.dxf"));
                fresh.OpenDocument(doc);

                Assert.True(fresh.IsLayerManagerShown);
                Assert.True(fresh.IsLayerManagerDocked);
                Assert.NotNull(fresh.LayerManager);
                Assert.Same(doc, fresh.LayerManager.Document);
                // Docked mode defaults filter tree folded behind ».
                Assert.False(fresh.LayerManager.IsFilterTreeExpanded);
            }
        }

        [Fact]
        public void LayerManagerWindow_HasNoFooterCloseButton_UprightTitleBar_AndDefaultsToFloatingPaletteSize()
        {
            using (var folder = new TestFolder())
            {
                TextWindowTextBoxTests.OnSta(() =>
                {
                    MainViewModel model = OpenTwo(folder, out _, out _);

                    using (LayerManagerViewModel manager = model.CreateLayerManager())
                    {
                        var window = new LayerManagerWindow(manager);

                        try
                        {
                            Assert.Equal(860.0, window.Width);
                            Assert.Equal(480.0, window.Height);
                            Assert.Equal(520.0, window.MinWidth);
                            Assert.Equal(300.0, window.MinHeight);

                            FrameworkElement body = window.Body;
                            object context = window.DataContext;
                            window.Content = null;
                            body.DataContext = context;
                            body.Measure(new Size(860, 480));
                            body.Arrange(new Rect(0, 0, 860, 480));
                            body.UpdateLayout();

                            // No footer Close button (D-A2), upright title bar with vertical title and close cross (D-A1).
                            Assert.DoesNotContain(Descendants(body).OfType<Button>(), b => "Close".Equals(b.Content));
                            Assert.Contains(Descendants(body).OfType<TextBlock>(), t =>
                                t.Text == "LAYER PROPERTIES MANAGER"
                            );
                            Assert.Contains(Descendants(body).OfType<TextBlock>(), t =>
                                t.Text.StartsWith("Current layer: ", StringComparison.Ordinal)
                            );

                            // Title-bar palette menu has the items from Board State 4.
                            ContextMenu menu = LayerManagerWindow.BuildPaletteMenu(
                                body,
                                isDocked: false,
                                currentDock: "Float",
                                allowDocking: true,
                                rememberPosition: true,
                                onMove: () => { },
                                onSize: () => { },
                                onClose: () => { },
                                onAllowDocking: _ => { },
                                onDock: _ => { },
                                onRememberPosition: _ => { }
                            );
                            List<string> headers = menu.Items.OfType<MenuItem>().Select(i => (string)i.Header).ToList();
                            Assert.Equal(
                                new[]
                                {
                                    "Move",
                                    "Size",
                                    "Close",
                                    "Allow Docking",
                                    "Dock Left",
                                    "Dock Right",
                                    "Remember position",
                                },
                                headers
                            );
                        }
                        finally
                        {
                            window.Close();
                        }
                    }
                });
            }
        }
    }
}
