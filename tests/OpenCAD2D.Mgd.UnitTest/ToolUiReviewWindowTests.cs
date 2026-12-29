using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using OpenCAD2D.Plugins;
using OpenCAD2D.Wpf;
using Xunit;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    // A tool's menus, panes, tray items and bubbles in the app's window: real tools built from source and loaded as
    // plugins, on a thread with a real dispatcher and no window.
    [Collection(DrawingCollection.Name)]
    public sealed class ToolUiReviewWindowTests : IDisposable
    {
        private readonly BuiltTool _built = new BuiltTool();

        public void Dispose()
        {
            Windows.ToolStatus.Bar.Panes.Clear();
            Windows.ToolStatus.Bar.TrayItems.Clear();
            CadCodeHost.StatusChanged = null;
            CadCodeHost.ShowBubble = null;
            CadCodeHost.CloseBubbles = null;
            CadCodeHost.StatusOrigin = null;
            CadCodeHost.ActiveSession = null;
            CadCodeHost.Documents = null;
            _built.Dispose();
        }

        private static string Source(string name) =>
            @"
using System;
using System.Drawing;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using OpenCAD2D.Windows;
using Application = OpenCAD2D.ApplicationServices.Application;

[assembly: ExtensionApplication(typeof(__NAME__.App))]

namespace __NAME__
{
    public class App : IExtensionApplication
    {
        public void Initialize()
        {
            var menu = new ContextMenuExtension { Title = ""Grid"" };
            var draw = new MenuItem(""&Draw"", SystemIcons.Warning);
            draw.Click += (s, e) => Line(new Point3d(10, 0, 0));
            var point = new MenuItem(""Point"");
            point.Click += (s, e) =>
            {
                PromptPointResult at = Application.DocumentManager.MdiActiveDocument.Editor.GetPoint(""\nWhere: "");

                if (at.Status == PromptStatus.OK)
                {
                    Line(at.Value);
                }
            };
            menu.MenuItems.Add(draw);
            menu.MenuItems.Add(point);
            menu.Popup += (s, e) => draw.Checked = !draw.Checked;
            Application.AddDefaultContextMenuExtension(menu);

            var onLines = new ContextMenuExtension();
            onLines.MenuItems.Add(new MenuItem(""__NAME__ line""));
            Application.AddObjectContextMenuExtension(RXObject.GetClass(typeof(Line)), onLines);

            var pane = new Pane { Text = ""__NAME__"", Icon = SystemIcons.Information };
            pane.MouseDown += (s, e) => { };
            pane.Deleted += (s, e) => { };
            Application.StatusBar.Panes.Add(pane);

            var tray = new TrayItem { Icon = SystemIcons.Warning };
            Application.StatusBar.TrayItems.Add(tray);
            var bubble = new TrayItemBubbleWindow { Title = ""__NAME__"", HyperText = ""x"" };
            bubble.Closed += (s, e) => { };
            tray.ShowBubbleWindow(bubble);
        }

        public void Terminate() { }

        private static void Line(Point3d to)
        {
            Document document = Application.DocumentManager.MdiActiveDocument;

            using (document.LockDocument())
            using (Transaction tr = document.Database.TransactionManager.StartTransaction())
            {
                var space = (BlockTableRecord)tr.GetObject(document.Database.CurrentSpaceId, OpenMode.ForWrite);
                var line = new Line(new Point3d(0, 0, 0), to);
                space.AppendEntity(line);
                tr.AddNewlyCreatedDBObject(line, true);
                tr.Commit();
            }
        }
    }
}
".Replace("__NAME__", name);

        private MainViewModel Model()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_built.Folder, "settings.json") };
            CadCodeHost.ActiveSession = () => model.Session;
            CadCodeHost.Documents = () => model.PluginDocuments;
            return model;
        }

        private string Drawing()
        {
            string file = _built.At("a.dxf");
            new DxfDatabase("AC1032").Save(file);
            return file;
        }

        private static List<DxfLine> Lines(MainViewModel model) =>
            model.Session.Document.Database.ModelSpace.OfType<DxfLine>().Where(l => !l.IsErased).ToList();

        private static string Words(IEnumerable<CadMenuItemViewModel> items) =>
            string.Join(" ", items.Select(i => i.Items.Count > 0 ? $"{i.Header}[{Words(i.Items)}]" : i.Header));

        private static List<CadMenuItemViewModel> Grids(MainViewModel model) =>
            model.CanvasMenu().Where(i => i.Header == "Grid").ToList();

        private static int Bubbles(CadWorkspace workspace) =>
            (
                (ICollection)
                    typeof(CadWorkspace)
                        .GetField("_bubbles", BindingFlags.NonPublic | BindingFlags.Instance)
                        .GetValue(workspace)
            ).Count;

        // The assemblies of a tool's name still loaded, each held weakly.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Note(string name, List<WeakReference> seen)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name == name && !seen.Any(w => ReferenceEquals(w.Target, assembly)))
                {
                    seen.Add(new WeakReference(assembly));
                }
            }
        }

        private static void Collect()
        {
            for (int i = 0; i < 20; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }

        [Fact]
        public void Two_tools_with_one_title_reloaded_ten_times_leave_only_what_is_loaded()
        {
            string first = _built.Dll("UiOne", Source("UiOne"));
            string second = _built.Dll("UiTwo", Source("UiTwo"));
            MainViewModel model = null;
            CadWorkspace workspace = null;
            var seen = new List<WeakReference>();
            using CadPluginManager manager = _built.Manager();

            var steps = new List<Action>
            {
                () =>
                {
                    model = Model();
                    model.Open(Drawing());
                    workspace = new CadWorkspace { DataContext = model };
                    WindowHooks.Silence(model);
                    workspace.OpenBubble = _ => { };
                    workspace.AttachToolStatus();
                    model.UsePlugins(manager, false);

                    // The window's own themes are read before a tool is loaded, as in the app: WPF keeps a hold on every
                    // assembly loaded at the time it looks a XAML address up.
                    CadMenus.Make(model.CanvasMenu());
                    Assert.True(model.LoadPlugin(first).Succeeded);
                    Assert.True(model.LoadPlugin(second).Succeeded);
                },
            };

            for (int i = 0; i < 10; i++)
            {
                steps.Add(() =>
                {
                    Note("UiOne", seen);
                    List<CadMenuItemViewModel> grids = Grids(model);
                    Assert.Equal(new[] { "Draw Point", "Draw Point" }, grids.Select(g => Words(g.Items)));
                    CadMenus.Make(model.CanvasMenu());
                    Assert.Equal(2, Windows.ToolStatus.Bar.Panes.Count);
                    Assert.Equal(2, Windows.ToolStatus.Bar.TrayItems.Count);
                    Assert.Equal(2, Bubbles(workspace));
                    Assert.True(model.ReloadPlugin("UiOne").Succeeded);
                });
            }

            steps.Add(() =>
            {
                Note("UiOne", seen);
                Note("UiTwo", seen);
                Assert.Equal(2, Grids(model).Count);
                Assert.Equal(2, Windows.ToolStatus.Bar.Panes.Count);
                Assert.Equal(2, Windows.ToolStatus.Bar.TrayItems.Count);
                Assert.Equal(2, Bubbles(workspace));
                Assert.True(model.UnloadPlugin("UiOne").Succeeded);
                Assert.Single(Grids(model));
                Assert.Single(Windows.ToolStatus.Bar.Panes);
                Assert.Equal(1, Bubbles(workspace));
                Assert.True(model.UnloadPlugin("UiTwo").Succeeded);
                Assert.Empty(Grids(model));
                Assert.Empty(Windows.ToolStatus.Bar.Panes);
                Assert.Empty(Windows.ToolStatus.Bar.TrayItems);
                Assert.Equal(0, Bubbles(workspace));
            });
            steps.Add(() => { });
            steps.Add(() =>
            {
                Collect();
                Assert.True(seen.Count >= 2, "noted " + seen.Count);
                Assert.True(
                    seen.All(w => !w.IsAlive),
                    "still held: "
                        + string.Join(
                            " ",
                            seen.Select((w, i) => w.Target is Assembly a ? i + ":" + a.GetName().Name : null)
                                .Where(n => n != null)
                        )
                );
            });

            WindowTests.InWindow(steps.ToArray());
        }

        [Fact]
        public void A_menus_click_draws_one_undo_step_and_may_ask_for_a_point()
        {
            string dll = _built.Dll("UiClick", Source("UiClick"));
            MainViewModel model = null;
            using CadPluginManager manager = _built.Manager();
            string dxf = Environment.GetEnvironmentVariable("M28_OUT");

            CadMenuItemViewModel Item(string header) => Grids(model).Single().Items.Single(i => i.Header == header);

            WindowTests.InWindow(
                () =>
                {
                    model = Model();
                    model.Open(Drawing());
                    model.UsePlugins(manager, false);
                    Assert.True(model.LoadPlugin(dll).Succeeded);
                },
                () =>
                {
                    CadMenuItemViewModel draw = Item("Draw");
                    Assert.Equal('D', draw.AccessKey);
                    draw.Command.Execute(null);
                },
                () =>
                {
                    Assert.Single(Lines(model));
                    model.Undo();
                    Assert.Empty(Lines(model));
                    model.Redo();
                    Assert.Single(Lines(model));

                    // Asked inside the click, answered from the loop the click waits in.
                    Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() => model.Session.Feed("3,4")));
                    Item("Point").Command.Execute(null);
                },
                () =>
                {
                    Assert.Equal(2, Lines(model).Count);
                    Assert.False(model.IsCommandRunning);
                    Assert.Contains(Lines(model), l =>
                        Math.Abs(l.EndPoint.X - 3) < 1e-9 && Math.Abs(l.EndPoint.Y - 4) < 1e-9
                    );

                    if (dxf != null)
                    {
                        foreach (string version in new[] { "AC1024", "AC1032" })
                        {
                            foreach (string kind in new[] { "dxf", "dwg" })
                            {
                                model.Session.Document.SaveAs(
                                    Path.Combine(dxf, $"click-{version}.{kind}"),
                                    version,
                                    null
                                );
                            }
                        }
                    }

                    // While LINE waits, a click that asks interrupts it, and Esc ends the question alone.
                    CadMenuItemViewModel point = Item("Point");
                    model.Session.Feed("LINE");
                    model.Session.Feed("0,0");
                    Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() => model.Session.Escape()));
                    point.Command.Execute(null);
                },
                () => Assert.Equal(2, Lines(model).Count)
            );
        }
    }
}
