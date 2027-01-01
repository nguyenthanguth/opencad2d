using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The main window, every tab of the ribbon, the menus and every tab of Options, off the screen, in the made-up language:
    /// every text shown comes from a key.
    /// </summary>
    [Collection(LanguageCollection.Name)]
    public sealed class LanguageMarksTests
    {
        private static void InTheMarks(Action<MainViewModel> body)
        {
            using (var folder = new TestFolder())
            {
                string room = folder.Write("room.dxf", TestFiles.Room(out _, out _));
                Exception failure = null;
                Thread thread = WpfTestSync.NewThread(() =>
                {
                    try
                    {
                        _ = PackUriHelper.UriSchemePack;
                        LanguageMarks.Load();
                        CadUiLanguage.Use(LanguageMarks.Language);
                        var model = new MainViewModel();
                        Assert.True(model.Open(room));
                        body(model);
                    }
                    catch (Exception exception)
                    {
                        failure = exception;
                    }
                    finally
                    {
                        LanguageMarks.Unload();
                    }
                });
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                WpfTestSync.JoinOrFail(thread);
                Assert.True(failure == null, failure?.ToString());
            }
        }

        private static void Lay(FrameworkElement element, double width = 1920, double height = 1080)
        {
            element.Measure(new Size(width, height));
            element.Arrange(new Rect(0, 0, width, height));
            element.UpdateLayout();
            element.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }

        // The palette of Properties shows the engine's rows (C93 and after), and the Layer manager is a later bundle's.
        private static bool LaterBundle(DependencyObject element) =>
            element is LayerManagerPanel
            || element is CadPaletteFrame
            || element is FrameworkElement { Name: "PropertiesHolder" };

        [Fact]
        public void TheMainWindowAndEveryRibbonTabSayTheirTextsByKey() =>
            InTheMarks(model =>
            {
                var workspace = new CadWorkspace { DataContext = model };
                var found = new SortedSet<string>(StringComparer.Ordinal);

                try
                {
                    CadWorkspaceExtension[] tabs =
                    {
                        null,
                        model.InsertTab,
                        model.AnnotateTab,
                        model.ParametricTab,
                        model.ViewTab,
                        model.ManageTab,
                        model.OutputTab,
                        model.PluginsTab,
                        model.ExpressToolsTab,
                        model.SettingsTab,
                        model.LayoutTab,
                    };

                    foreach (CadWorkspaceExtension tab in tabs)
                    {
                        model.SelectedTab = tab;
                        Lay(workspace);
                        found.UnionWith(LanguageMarks.Unmarked(workspace, LaterBundle));
                    }

                    FrameworkElement[] contextual =
                    {
                        new ArrayRibbon(),
                        new BlockEditorRibbon(),
                        new HatchRibbon(),
                        new ImageRibbon(),
                        new PdfRibbon(),
                        new TableCellRibbon(),
                    };

                    foreach (FrameworkElement ribbon in contextual)
                    {
                        Lay(ribbon, 1920, 200);
                        found.UnionWith(LanguageMarks.Unmarked(ribbon));
                    }
                }
                finally
                {
                    workspace.DrawingCanvas.Dispose();
                }

                Assert.True(found.Count == 0, string.Join(Environment.NewLine, found));
            });

        [Fact]
        public void TheMenusSayTheirTextsByKey() =>
            InTheMarks(model =>
            {
                var found = new SortedSet<string>(StringComparer.Ordinal);
                var menus = new[] { model.OsnapMenu(), model.CanvasMenu(), model.CommandLineMenu(), model.ScaleMenu() };

                foreach (IReadOnlyList<CadMenuItemViewModel> items in menus.Where(m => m != null && m.Count > 0))
                {
                    found.UnionWith(LanguageMarks.Unmarked(CadMenus.Make(items)));
                }

                AppMenuViewModel app = model.CreateAppMenu("OpenCAD2D");

                foreach (AppMenuItemViewModel item in app.Items.Where(i => !i.IsSeparator))
                {
                    app.ShownItem = item;
                    var view = new AppMenuView { DataContext = app };
                    Lay(view, 620, 700);
                    found.UnionWith(LanguageMarks.Unmarked(view));
                }

                Assert.True(found.Count == 0, string.Join(Environment.NewLine, found));
            });

        [Fact]
        public void EveryTabOfOptionsSaysItsTextsByKey() =>
            InTheMarks(model =>
            {
                var found = new SortedSet<string>(StringComparer.Ordinal);

                foreach (string tab in GlobalSettingsViewModel.TabNames)
                {
                    var window = new GlobalSettingsWindow(model.CreateGlobalSettings(tab));
                    var content = (FrameworkElement)window.Content;
                    Lay(content, 840, 680);
                    found.UnionWith(LanguageMarks.Unmarked(content));
                }

                Assert.True(found.Count == 0, string.Join(Environment.NewLine, found));
            });
    }
}
