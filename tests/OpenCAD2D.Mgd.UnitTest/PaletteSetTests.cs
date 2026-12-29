using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Forms.Integration;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Hosting;
using OpenCAD2D.Plugins;
using OpenCAD2D.Windows;
using OpenCAD2D.Wpf;
using Xunit;
using Forms = System.Windows.Forms;
using MenuItem = System.Windows.Controls.MenuItem;
using Path = System.IO.Path;
using ToolItem = OpenCAD2D.Windows.MenuItem;
using Visibility = System.Windows.Visibility;
using Window = System.Windows.Window;

namespace OpenCAD2D.Mgd.UnitTest
{
    // PaletteSet: one of the app's own palettes. A thread with a real dispatcher, windows that get a handle and are never
    // shown, settings of the test's own.
    [Collection(DrawingCollection.Name)]
    public sealed class PaletteSetTests : IDisposable
    {
        private readonly BuiltTool _built = new BuiltTool();
        private readonly List<PaletteSet> _sets = new List<PaletteSet>();
        private readonly string _toolSettings;
        private MainViewModel _model;
        private CadWorkspace _workspace;

        public PaletteSetTests()
        {
            _toolSettings = ToolSettings.Folder;
            ToolSettings.Folder = _built.Folder;
        }

        public void Dispose()
        {
            CadCodeHost.Palettes = null;

            // Those of a test with no window.
            foreach (PaletteSet set in _sets)
            {
                set.Dispose();
            }

            CadCodeHost.ActiveSession = null;
            CadCodeHost.Documents = null;
            ToolSettings.Folder = _toolSettings;
            _built.Dispose();
        }

        private PaletteSet Made(PaletteSet set)
        {
            _sets.Add(set);
            return set;
        }

        private string SettingsFile => Path.Combine(_built.Folder, "settings.json");

        // The window of a run: the model over the settings of the test, a workspace laid out 1400 by 900.
        private void Open(bool drawing = true)
        {
            _model = new MainViewModel { SettingsPath = SettingsFile };
            _model.ApplySettings(GlobalSettings.Load(SettingsFile));
            CadAppHost.AttachSettingsPersistence(_model);
            CadCodeHost.ActiveSession = () => _model.Session;
            CadCodeHost.Documents = () => _model.PluginDocuments;

            if (drawing)
            {
                Drawing("a.dxf");
            }

            _workspace = new CadWorkspace
            {
                ShowPaletteWindow = w => new WindowInteropHelper(w).EnsureHandle(),
                DataContext = _model,
            };
            // The workspace shows its dialogs for real: a drawing opened from here on must ask for none.
            _model.ShowMissingShx = null;
            Lay();
            _workspace.AttachToolPalettes();
            Lay();
        }

        private void Keep(Action<GlobalSettings> change) => _model.ChangeSettings(change, "a test's change");

        private void Drawing(string name)
        {
            string file = _built.At(name);
            new DxfDatabase("AC1032").Save(file);
            _model.Open(file);
        }

        private void Lay()
        {
            _workspace.Measure(new Size(1400, 900));
            _workspace.Arrange(new Rect(0, 0, 1400, 900));
            _workspace.UpdateLayout();
            // Not lower: the next step of the window waits below this, and would run inside this one.
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
            _workspace.UpdateLayout();
        }

        // The sets of a test end on the thread of their window, where their controls are.
        private void InWindow(params Action[] steps)
        {
            var all = new List<Action>();

            // A step that fails ends the sets too: none is left for another test's window.
            foreach (Action step in steps)
            {
                all.Add(() =>
                {
                    try
                    {
                        step();
                    }
                    catch
                    {
                        EndSets();
                        throw;
                    }
                });
            }

            all.Add(EndSets);

            try
            {
                WindowTests.InWindow(all.ToArray());
            }
            finally
            {
                CadCodeHost.Palettes = null;
            }
        }

        private void EndSets()
        {
            CadCodeHost.Palettes = null;

            foreach (PaletteSet set in _sets)
            {
                set.Dispose();
            }

            _sets.Clear();
        }

        private static string Key(PaletteSet set) => set.Model.Key;

        private List<DxfLine> Lines() =>
            _model.Session.Document.Database.ModelSpace.OfType<DxfLine>().Where(l => !l.IsErased).ToList();

        private static void Draw()
        {
            Document document = ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument;

            using (document.LockDocument())
            using (Transaction tr = document.Database.TransactionManager.StartTransaction())
            {
                var space = (BlockTableRecord)tr.GetObject(document.Database.CurrentSpaceId, OpenMode.ForWrite);
                var line = new DatabaseServices.Line(new Point3d(0, 0, 0), new Point3d(10, 5, 0));
                space.AppendEntity(line);
                tr.AddNewlyCreatedDBObject(line, true);
                tr.Commit();
            }
        }

        [Fact]
        public void With_no_window_a_set_keeps_what_the_tool_says_and_shows_nothing()
        {
            var set = Made(new PaletteSet("Alone"));
            var states = new List<StateEventIndex>();
            set.StateChanged += (s, e) => states.Add(e.NewState);
            set.Add("One", new Forms.UserControl());

            Assert.False(set.Visible);
            set.Visible = true;
            set.Visible = true;
            set.Dock = DockSides.Left;
            set.Size = new System.Drawing.Size(400, 500);

            Assert.True(set.Visible);
            Assert.Equal(DockSides.Left, set.Dock);
            Assert.Equal(new System.Drawing.Size(400, 500), set.Size);
            Assert.Single(set);
            Assert.Equal("One", set[0].Name);
            Assert.Same(set, set[0].PaletteSet);
            Assert.Equal(IntPtr.Zero, set.Handle);
            set.Visible = !set.Visible;
            Assert.False(set.Visible);
            Assert.Equal(new[] { StateEventIndex.Show, StateEventIndex.Hide }, states);
        }

        [Fact]
        public void What_is_no_palette_is_refused()
        {
            var set = Made(new PaletteSet("Refused"));

            Assert.Throws<ArgumentNullException>(() => set.Add("x", (Forms.Control)null));
            Assert.Throws<ArgumentException>(() => set.Add("x", new Forms.Form()));
            Assert.Throws<ArgumentNullException>(() => set.AddVisual("x", null));
            Assert.Throws<ArgumentException>(() => set.AddVisual("x", new System.Windows.Media.DrawingVisual()));
            Assert.Throws<ArgumentOutOfRangeException>(() => set.Activate(0));
            set.Dispose();
            Assert.Throws<ObjectDisposedException>(() => set.Visible = true);
            Assert.Throws<ObjectDisposedException>(() => set.Add("x", new Forms.UserControl()));
        }

        [Fact]
        public void A_set_floats_as_a_palette_of_the_app_with_tabs_from_the_second_palette()
        {
            PaletteSet set = null;
            var seen = new List<string>();

            InWindow(
                () =>
                {
                    Open();
                    set = Made(new PaletteSet("Plates"));
                    set.StateChanged += (s, e) => seen.Add(e.NewState.ToString());
                    set.SizeChanged += (s, e) => seen.Add($"size {e.Width}x{e.Height}");
                    set.PaletteActivated += (s, e) => seen.Add($"{e.Deactivated.Name}>{e.Activated.Name}");
                    set.MinimumSize = new System.Drawing.Size(300, 200);
                    set.Add("One", new Forms.UserControl());
                    set.Visible = true;
                    Lay();
                },
                () =>
                {
                    CadToolSetView view = _workspace.ToolSetViewOf(Key(set));
                    Window window = _workspace.ToolSetWindow(Key(set));
                    Assert.Equal("Float", _workspace.PaletteWhere(Key(set)));
                    Assert.Equal("Plates", _workspace.PaletteFrame(Key(set)).Title);
                    Assert.Equal(Visibility.Collapsed, view.Tabs.Visibility);
                    Assert.True(set.Visible);
                    Assert.Equal(DockSides.None, set.Dock);
                    Assert.Equal(300, window.MinWidth);
                    Assert.Equal(new[] { "Show", "size 334x600" }, seen.Take(2));
                    Assert.False(window.IsVisible);
                    Assert.Equal(new WindowInteropHelper(window).Handle, set.Handle);

                    seen.Clear();
                    set.AddVisual("Two", new TextBox());
                    Assert.Equal(Visibility.Visible, view.Tabs.Visibility);
                    set.Activate(1);
                    view.Choose(0);
                    set.Name = "Bolts";
                    set.Size = new System.Drawing.Size(500, 400);
                    Lay();
                    Assert.Equal("Bolts", _workspace.PaletteFrame(Key(set)).Title);
                    Assert.Equal("Bolts", set.Text);
                    Assert.Equal(new[] { "One>Two", "Two>One", "size 500x400" }, seen);
                    Assert.Equal(500, window.Width);
                    Assert.InRange(set.PaletteSize.Width, 1, 500);
                }
            );
        }

        [Fact]
        public void A_set_docks_left_and_right_and_not_where_it_may_not()
        {
            PaletteSet set = null;

            InWindow(
                () =>
                {
                    Open();
                    set = Made(new PaletteSet("Docked"));
                    set.DockEnabled = DockSides.Left;
                    set.Add("One", new Forms.UserControl());
                    // As tools are written: shown, then docked.
                    set.Visible = true;
                    set.Dock = DockSides.Left;
                    Lay();
                },
                () =>
                {
                    string key = Key(set);
                    Assert.Equal("Left", _workspace.PaletteWhere(key));
                    Assert.Equal(DockSides.Left, set.Dock);
                    Assert.True(set.Visible);
                    ContextMenu menu = _workspace.BuildPaletteMenu(key);
                    MenuItem right = menu.Items.OfType<MenuItem>().Single(i => (string)i.Header == "Dock Right");
                    Assert.False(right.IsEnabled);

                    _workspace.DockPalette(key, "Float");
                    Assert.Equal(DockSides.None, set.Dock);
                    set.Dock = DockSides.Right;
                    Lay();
                    Assert.Equal("Right", _workspace.PaletteWhere(key));
                    set.Dock = DockSides.Top;
                    Lay();
                    Assert.Equal("Float", _workspace.PaletteWhere(key));
                    Assert.Equal(DockSides.None, set.Dock);
                }
            );
        }

        [Fact]
        public void The_cross_hides_it_and_CleanScreen_and_HidePalettes_hide_and_give_it_back()
        {
            PaletteSet set = null;
            var states = new List<StateEventIndex>();

            InWindow(
                () =>
                {
                    Open();
                    set = Made(new PaletteSet("Hidden", Guid.NewGuid()));
                    set.StateChanged += (s, e) => states.Add(e.NewState);
                    set.Add("One", new Forms.UserControl());
                    set.Visible = true;
                    set.Dock = DockSides.Right;
                    Lay();
                },
                () =>
                {
                    _model.Execute("HIDEPALETTES");
                    Lay();
                    Assert.False(set.Visible);
                    _model.Execute("SHOWPALETTES");
                    Lay();
                    Assert.True(set.Visible);

                    _model.Execute("CLEANSCREENON");
                    Lay();
                    Assert.False(set.Visible);
                    // The command of the tool, run again, shows what is hidden.
                    set.Visible = !set.Visible;
                    Lay();
                    Assert.True(set.Visible);
                    _model.Execute("CLEANSCREENOFF");
                    Lay();

                    states.Clear();
                    _workspace.ClosePaletteByTitle(Key(set));
                    Lay();
                    Assert.False(set.Visible);
                    Assert.Equal(new[] { StateEventIndex.Hide }, states);
                    Assert.Null(_workspace.ToolSetWindow(Key(set)));
                    Assert.False(_model.Settings.ToolPalette(Key(set)).Open);

                    set.Visible = true;
                    Lay();
                    Assert.Equal("Right", _workspace.PaletteWhere(Key(set)));
                    Assert.True(_model.Settings.ToolPalette(Key(set)).Open);
                }
            );
        }

        [Fact]
        public void A_set_with_a_Guid_opens_where_it_was_left_and_on_a_screen_there_is()
        {
            var id = Guid.NewGuid();
            var floating = Guid.NewGuid();

            PaletteSet Show(Guid guid)
            {
                var set = Made(new PaletteSet("Kept", guid));
                set.Add("One", new Forms.UserControl());
                set.Visible = true;
                Lay();
                return set;
            }

            InWindow(
                () =>
                {
                    Open();
                    PaletteSet docked = Show(id);
                    docked.Dock = DockSides.Left;
                    PaletteSet moved = Show(floating);
                    moved.Location = new System.Drawing.Point(120, 80);
                    moved.Size = new System.Drawing.Size(450, 500);
                    // As the app ends: the window's places are read, and nothing tells of a close.
                    CadCodeHost.Palettes = null;
                    docked.Dispose();
                    Keep(s =>
                        s.KeepToolPalette(
                            Key(moved),
                            s.ToolPalette(Key(moved)).WithWindow(new CadWindowPlacement(120, 80, 450, 500, false, 1.0))
                        )
                    );
                    _model.FlushSettings();
                    moved.Dispose();
                },
                () =>
                {
                    Open();
                    PaletteSet docked = Show(id);
                    Assert.Equal(DockSides.Left, docked.Dock);
                    PaletteSet moved = Show(floating);
                    Assert.Equal(DockSides.None, moved.Dock);
                    Assert.Equal(new System.Drawing.Point(120, 80), moved.Location);
                    Assert.Equal(new System.Drawing.Size(450, 500), moved.Size);
                    CadCodeHost.Palettes = null;
                    Keep(s =>
                        s.KeepToolPalette(
                            Key(moved),
                            s.ToolPalette(Key(moved))
                                .WithWindow(new CadWindowPlacement(90000, 80, 450, 500, false, 1.0))
                        )
                    );
                    _model.FlushSettings();
                    moved.Dispose();
                },
                () =>
                {
                    Open();
                    PaletteSet moved = Show(floating);
                    Assert.InRange(moved.Location.X, -20000, 20000);
                    Assert.Equal(new System.Drawing.Size(450, 500), moved.Size);
                }
            );
        }

        [Fact]
        public void What_a_tool_saves_is_given_back_at_the_next_run()
        {
            var id = Guid.NewGuid();
            var loaded = new List<string>();
            var events = new List<string>();

            PaletteSet Tool(string value)
            {
                var set = Made(new PaletteSet("Saved", id));
                set.Load += (s, e) => loaded.Add((string)e.ConfigurationSection.ReadProperty("last", "none"));
                set.Saving += (s, e) => events.Add("saving");
                set.Save += (s, e) =>
                {
                    events.Add("save");
                    e.ConfigurationSection.WriteProperty("last", value);
                };
                set.PaletteSetDestroy += (s, e) => events.Add("destroy");
                set.Add("One", new Forms.UserControl());
                set.Visible = true;
                return set;
            }

            InWindow(() =>
            {
                Open();
                PaletteSet first = Tool("12.5");
                Assert.Empty(loaded);
                ApplicationServices.Core.Application.Quitting(true);
                Assert.Equal(new[] { "saving", "save" }, events);
                // Once for one end of the app.
                first.Dispose();
                Assert.Equal(new[] { "saving", "save", "destroy" }, events);
                Tool("7").Dispose();
                Assert.Equal(new[] { "12.5" }, loaded);
            });
        }

        [Fact]
        public void A_set_left_open_is_shown_by_its_command_at_the_start_where_the_command_is_there()
        {
            var id = Guid.NewGuid();
            var other = Guid.NewGuid();
            int runs = 0;

            InWindow(
                () =>
                {
                    var kept = new GlobalSettings();
                    kept.KeepToolPalette(
                        CadToolPaletteSet.KeptPrefix + id.ToString("N"),
                        new CadToolPaletteKept(true, "MYPALETTE", null)
                    );
                    kept.KeepToolPalette(
                        CadToolPaletteSet.KeptPrefix + other.ToString("N"),
                        new CadToolPaletteKept(true, "NOTLOADED", null)
                    );
                    kept.Save(SettingsFile);

                    Open(drawing: false);
                },
                () =>
                {
                    // With the drawing the command of the tool is there.
                    Drawing("a.dxf");
                    _model.Session.Registry.Add(new CadCommand("MYPALETTE", c =>
                        {
                            runs++;
                            var set = Made(new PaletteSet("Mine", "MYPALETTE", id));
                            set.Add("One", new Forms.UserControl());
                            set.Visible = true;
                            return Enumerable.Empty<CadPrompt>();
                        }));
                    _workspace.OpenToolPalettes();
                    Lay();
                },
                () =>
                {
                    Assert.Equal(1, runs);
                    Assert.Equal("Float", _workspace.PaletteWhere(Key(_sets.Single())));
                    _workspace.OpenToolPalettes();
                    Assert.Equal(1, runs);
                }
            );
        }

        [Fact]
        public void A_workspace_keeps_a_set_and_shows_it_again()
        {
            PaletteSet set = null;

            InWindow(
                () =>
                {
                    Open();
                    set = Made(new PaletteSet("In a workspace", Guid.NewGuid()));
                    set.Add("One", new Forms.UserControl());
                    set.Visible = true;
                    set.Dock = DockSides.Right;
                    Lay();
                    Assert.True(_model.SaveWorkspace("With it"));
                    set.Dock = DockSides.None;
                    set.Visible = false;
                    Assert.True(_model.SaveWorkspace("Without it"));
                },
                () =>
                {
                    Assert.True(_model.SwitchWorkspace("With it"));
                    Lay();
                    Assert.True(set.Visible);
                    Assert.Equal(DockSides.Right, set.Dock);
                    Assert.True(_model.SwitchWorkspace("Without it"));
                    Lay();
                    Assert.False(set.Visible);
                }
            );
        }

        [Fact]
        public void A_handler_that_throws_ends_neither_the_others_nor_the_app()
        {
            PaletteSet set = null;
            int heard = 0;

            InWindow(
                () =>
                {
                    Open();
                    set = Made(new PaletteSet("Throws"));
                    set.StateChanged += (s, e) => throw new InvalidOperationException("boom in the tool");
                    set.StateChanged += (s, e) => heard++;
                    set.Add("One", new Forms.UserControl());
                    set.Visible = true;
                },
                () =>
                {
                    Assert.Equal(1, heard);
                    Assert.True(set.Visible);
                    Assert.Contains(_model.Session.History, l => l.Contains("boom in the tool"));
                }
            );
        }

        [Fact]
        public void The_tool_adds_items_to_the_menu_and_hears_of_the_title_and_of_F1()
        {
            PaletteSet set = null;
            var seen = new List<string>();

            InWindow(
                () =>
                {
                    Open();
                    set = Made(new PaletteSet("Menu"));
                    set.PaletteAddContextMenu += (s, e) =>
                    {
                        var item = new ToolItem("&Refresh");
                        item.Click += (o, args) => seen.Add("chosen");
                        e.MenuItems.Add(item);
                    };
                    set.PaletteSetEnterSizeMove += (s, e) => seen.Add("move " + e.EnterSizeMove);
                    set.Help += (s, e) => seen.Add("help");
                    set.AddVisual("One", new TextBox());
                    set.Visible = true;
                },
                () =>
                {
                    MenuItem added = _workspace
                        .BuildPaletteMenu(Key(set))
                        .Items.OfType<MenuItem>()
                        .Single(i => (string)i.Header == "Refresh");
                    added.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    Assert.True(set.Model.Owner.Help());
                    set.Model.Owner.Moving(true);
                    set.Model.Owner.Moving(false);
                    Assert.Equal(new[] { "chosen", "help", "move True", "move False" }, seen);
                }
            );
        }

        [Fact]
        public void A_control_of_Windows_Forms_keeps_the_keyboard_as_a_box_does()
        {
            InWindow(() =>
            {
                var host = new WindowsFormsHost();

                Assert.False(CadWorkspace.CanvasTakesKeyboard(host, host, drawingShown: true));
                Assert.True(CadWorkspace.CanvasTakesKeyboard(new Button(), null, drawingShown: true));
                host.Dispose();
            });
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetFocus();

        [DllImport("user32.dll")]
        private static extern IntPtr SetActiveWindow(IntPtr window);

        [DllImport("user32.dll")]
        private static extern IntPtr SetFocus(IntPtr window);

        [Fact]
        public void With_a_box_of_Windows_Forms_typed_in_Delete_and_letters_are_the_boxes()
        {
            PaletteSet set = null;
            Forms.TextBox box = null;
            HwndSource source = null;

            InWindow(
                () =>
                {
                    Open();
                    Draw();
                    var control = new Forms.UserControl();
                    box = new Forms.TextBox();
                    control.Controls.Add(box);
                    set = Made(new PaletteSet("Keys"));
                    set.Add("One", control);
                    set.Visible = true;
                    set.Dock = DockSides.Right;
                    // A window never shown, so that the control has a window of its own and can hold the keyboard.
                    source = new HwndSource(
                        new HwndSourceParameters("keys")
                        {
                            WindowStyle = unchecked((int)0x80000000),
                            Width = 1400,
                            Height = 900,
                        }
                    )
                    {
                        RootVisual = _workspace,
                    };
                    Lay();
                },
                () =>
                {
                    _model.Execute("SELECTALL");
                    // Active to this thread only: it takes nothing from the window the machine's user works in.
                    SetActiveWindow(source.Handle);
                    SetFocus(box.Handle);
                    Assert.Equal(box.Handle, GetFocus());

                    Assert.False(_workspace.TakePaletteText("x"));
                    var host = (WindowsFormsHost)set.Model.Tabs[0].View();

                    foreach (
                        System.Windows.Input.Key pressed in new[]
                        {
                            System.Windows.Input.Key.Delete,
                            System.Windows.Input.Key.Space,
                        }
                    )
                    {
                        host.RaiseEvent(
                            new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, pressed)
                            {
                                RoutedEvent = Keyboard.PreviewKeyDownEvent,
                            }
                        );
                        host.RaiseEvent(
                            new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, pressed)
                            {
                                RoutedEvent = Keyboard.KeyDownEvent,
                            }
                        );
                    }

                    Assert.Single(Lines());
                    Assert.Equal(string.Empty, _model.CommandText);
                    Assert.False(_model.IsCommandRunning);
                    source.RootVisual = null;
                    source.Dispose();
                }
            );
        }

        [Fact]
        public void A_control_of_a_palette_keeps_its_own_colours_and_font()
        {
            PaletteSet set = null;
            Forms.UserControl control = null;
            var label = (Forms.Label)null;
            string font = null;

            InWindow(
                () =>
                {
                    Open();
                    control = new Forms.UserControl();
                    label = new Forms.Label { Text = "Thickness" };
                    control.Controls.Add(label);
                    font = label.Font.ToString();
                    set = Made(new PaletteSet("Colours"));
                    set.Add("One", control);
                    set.Visible = true;
                    Lay();
                },
                () =>
                {
                    Assert.Equal(System.Drawing.SystemColors.Control.ToArgb(), control.BackColor.ToArgb());
                    Assert.Equal(System.Drawing.SystemColors.ControlText.ToArgb(), label.ForeColor.ToArgb());
                    Assert.Equal(font, label.Font.ToString());
                }
            );
        }

        [Fact]
        public void A_button_of_a_palette_draws_in_the_drawing_shown_and_one_U_takes_it_back()
        {
            PaletteSet set = null;
            var button = new List<Button>();

            InWindow(
                () =>
                {
                    Open();
                    set = Made(new PaletteSet("Draws"));
                    var draw = new Button { Content = "Draw" };
                    draw.Click += (s, e) => Draw();
                    button.Add(draw);
                    set.AddVisual("One", draw);
                    set.Visible = true;
                    Lay();
                },
                () =>
                {
                    button[0].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Assert.Single(Lines());
                    _model.Undo();
                    Assert.Empty(Lines());
                    _model.Redo();
                    Assert.Single(Lines());

                    Drawing("b.dxf");
                    Lay();
                    Assert.Empty(Lines());
                    button[0].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Assert.Single(Lines());

                    string folder = Environment.GetEnvironmentVariable("M25_OUT");

                    if (folder != null)
                    {
                        foreach (string version in new[] { "AC1024", "AC1032" })
                        {
                            foreach (string kind in new[] { "dxf", "dwg" })
                            {
                                _model.Session.Document.SaveAs(
                                    Path.Combine(folder, $"palette-{version}.{kind}"),
                                    version,
                                    null
                                );
                            }
                        }
                    }
                }
            );
        }

        [Fact]
        public void A_second_set_of_a_Guid_takes_the_place_of_the_first()
        {
            var id = Guid.NewGuid();
            PaletteSet first = null;
            PaletteSet second = null;

            InWindow(
                () =>
                {
                    Open();
                    first = Made(new PaletteSet("First", id));
                    first.Add("One", new Forms.UserControl());
                    first.Visible = true;
                    second = Made(new PaletteSet("Second", id));
                    second.Add("One", new Forms.UserControl());
                    second.Visible = true;
                },
                () =>
                {
                    Assert.False(first.Visible);
                    Assert.True(second.Visible);
                    Assert.Equal("Second", _workspace.PaletteFrame(Key(second)).Title);
                }
            );
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void The_command_of_a_set_left_open_waits_for_the_command_line_to_be_free(bool bySwitch)
        {
            var id = Guid.NewGuid();
            string key = CadToolPaletteSet.KeptPrefix + id.ToString("N");
            int runs = 0;

            void Register() => _model.Session.Registry.Add(new CadCommand("MYPALETTE", c =>
                    {
                        runs++;
                        return Enumerable.Empty<CadPrompt>();
                    }));

            void KeepOpen(bool open) =>
                Keep(s => s.KeepToolPalette(key, new CadToolPaletteKept(open, "MYPALETTE", null)));

            var steps = new List<Action>
            {
                () =>
                {
                    Open(drawing: false);

                    if (!bySwitch)
                    {
                        KeepOpen(true);
                    }

                    // A command asks before the window has looked for what was left open.
                    Drawing("a.dxf");
                    Register();

                    if (!bySwitch)
                    {
                        _model.Execute("LINE");
                    }
                },
            };

            if (bySwitch)
            {
                // The workspace is switched by a command, which is still asking as the palettes are arranged.
                steps.Add(() =>
                {
                    KeepOpen(true);
                    Assert.True(_model.SaveWorkspace("With it"));
                    KeepOpen(false);
                    Assert.True(_model.SaveWorkspace("Without it"));
                    _model.Execute("WSCURRENT");
                    _model.Execute("With it");
                });
            }
            else
            {
                steps.Add(() =>
                {
                    Lay();
                    Assert.True(_model.IsCommandRunning);
                    Assert.Equal(0, runs);
                    Assert.DoesNotContain(_model.Session.History, l => l.Contains("Invalid point"));
                    _model.Session.Escape();
                });
            }

            steps.Add(() => Lay());
            steps.Add(() =>
            {
                Assert.Equal(1, runs);
                Assert.False(_model.IsCommandRunning);
            });
            InWindow(steps.ToArray());
        }

        [Fact]
        public void The_app_closed_with_sets_open_keeps_them_open()
        {
            var floating = Guid.NewGuid();
            var docked = Guid.NewGuid();
            Window main = null;
            PaletteSet early = null;

            PaletteSet Show(string name, Guid id)
            {
                var set = Made(new PaletteSet(name, id));
                set.Add("One", new Forms.UserControl());
                set.Visible = true;
                return set;
            }

            InWindow(
                () =>
                {
                    Open();
                    CadCodeHost.Palettes = null;
                    _workspace.DataContext = null;
                    _workspace = new CadWorkspace { DataContext = _model };
                    _model.ShowMissingShx = null;
                    // The app's own window, far off the screen.
                    main = new Window
                    {
                        Left = NoWindowsGuard.OffScreen,
                        Top = NoWindowsGuard.OffScreen,
                        Width = 1400,
                        Height = 900,
                        Content = _workspace,
                        ShowInTaskbar = false,
                        ShowActivated = false,
                    };
                    _workspace.AttachToolPalettes();
                    // As from Initialize: before the window is there.
                    early = Show("Early", floating);
                    Assert.True(early.Visible);
                    Assert.Null(_workspace.ToolSetWindow(Key(early)));
                    Assert.DoesNotContain(_model.Session.History, l => l.Contains("needs the window"));
                    main.Show();
                },
                () => { },
                () =>
                {
                    Assert.NotNull(_workspace.ToolSetWindow(Key(early)));
                    Show("Docked", docked).Dock = DockSides.Left;
                },
                () => main.Close(),
                () =>
                {
                    _model.FlushSettings();
                    GlobalSettings read = GlobalSettings.Load(SettingsFile);
                    Assert.Equal(2, read.ToolPaletteKeys.Count);
                    Assert.All(read.ToolPaletteKeys, k => Assert.True(read.ToolPalette(k).Open));
                }
            );
        }

        [Fact]
        public void Two_running_apps_keep_each_the_sets_the_other_saved()
        {
            string one = CadToolPaletteSet.KeptPrefix + Guid.NewGuid().ToString("N");
            string two = CadToolPaletteSet.KeptPrefix + Guid.NewGuid().ToString("N");
            new GlobalSettings().Save(SettingsFile);
            GlobalSettings first = GlobalSettings.Load(SettingsFile);
            GlobalSettings second = GlobalSettings.Load(SettingsFile);

            first.KeepToolPalette(one, new CadToolPaletteKept(true, "ONE", null));
            first.KeepPaletteState(one, first.PaletteState(one).WithDock("Left", 0));
            first.SaveChanged(SettingsFile);
            second.KeepToolPalette(two, new CadToolPaletteKept(true, "TWO", null));
            second.SaveChanged(SettingsFile);

            GlobalSettings read = GlobalSettings.Load(SettingsFile);
            Assert.Equal("ONE", read.ToolPalette(one).Command);
            Assert.Equal("Left", read.PaletteState(one).Dock);
            Assert.Equal("TWO", read.ToolPalette(two).Command);
        }

        [Fact]
        public void With_a_password_box_or_a_cell_of_a_grid_typed_in_the_command_line_takes_nothing()
        {
            PaletteSet set = null;
            PasswordBox password = null;
            DataGrid grid = null;
            HwndSource source = null;
            var rows = new[] { new Plate { Mark = "p1" } };

            InWindow(
                () =>
                {
                    Open();
                    Draw();
                    password = new PasswordBox();
                    grid = new DataGrid { ItemsSource = rows, CanUserAddRows = false };
                    set = Made(new PaletteSet("Typed"));
                    set.AddVisual("One", new StackPanel { Children = { password, grid } });
                    set.Visible = true;
                    set.Dock = DockSides.Right;
                    source = new HwndSource(
                        new HwndSourceParameters("typed")
                        {
                            WindowStyle = unchecked((int)0x80000000),
                            Width = 1400,
                            Height = 900,
                        }
                    )
                    {
                        RootVisual = _workspace,
                    };
                    Lay();
                },
                () =>
                {
                    _model.Execute("SELECTALL");
                    SetActiveWindow(source.Handle);
                    var cell = (DataGridCell)grid.Columns[0].GetCellContent(rows[0]).Parent;

                    foreach (IInputElement typedIn in new IInputElement[] { password, cell })
                    {
                        Keyboard.Focus(typedIn);
                        Assert.Same(typedIn, Keyboard.FocusedElement);
                        Assert.False(_workspace.TakePaletteText("x"));
                        ((UIElement)typedIn).RaiseEvent(
                            new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, System.Windows.Input.Key.Delete)
                            {
                                RoutedEvent = Keyboard.KeyDownEvent,
                            }
                        );
                        Assert.Single(Lines());
                        Assert.Equal(string.Empty, _model.CommandText);
                    }

                    source.RootVisual = null;
                    source.Dispose();
                }
            );
        }

        public sealed class Plate
        {
            public string Mark { get; set; }
        }

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);

        [Fact]
        public void A_tool_that_hides_a_docked_set_to_pick_a_point_does_not_hide_the_app()
        {
            InWindow(() =>
            {
                var main = new Window
                {
                    Left = NoWindowsGuard.OffScreen,
                    Top = NoWindowsGuard.OffScreen,
                    Width = 300,
                    Height = 200,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                };
                main.Show();
                IntPtr was = CadCodeHost.MainWindow;
                CadCodeHost.MainWindow = new WindowInteropHelper(main).Handle;

                try
                {
                    Open();
                    var set = Made(new PaletteSet("Picks"));
                    set.Add("One", new Forms.UserControl());
                    set.Visible = true;
                    set.Dock = DockSides.Right;
                    Lay();
                    // Docked, the set has no window of its own: its handle is the app's.
                    Assert.Equal(CadCodeHost.MainWindow, set.Handle);

                    using (new EditorInput.EditorUserInteraction(set.Handle))
                    {
                        Assert.True(IsWindowVisible(CadCodeHost.MainWindow));
                    }
                }
                finally
                {
                    CadCodeHost.MainWindow = was;
                    main.Close();
                }
            });
        }

        private sealed class Dropped : DropTarget
        {
            public readonly List<string> Said = new List<string>();
            public bool Refuses;
            public bool Draws;

            public override void OnDragEnter(Forms.DragEventArgs e) =>
                Said.Add("enter " + e.Data.GetData(typeof(string)));

            public override void OnDragOver(Forms.DragEventArgs e)
            {
                Said.Add("over");

                if (Refuses)
                {
                    e.Effect = Forms.DragDropEffects.None;
                }
            }

            public override void OnDragLeave() => Said.Add("leave");

            public override void OnDrop(Forms.DragEventArgs e)
            {
                Said.Add("drop " + e.Effect);

                if (Draws)
                {
                    Draw();
                }

                throw new InvalidOperationException("boom at the drop");
            }
        }

        // What Windows tells the window as a drag passes over a point of the drawing, or is let go there.
        private System.Windows.DragDropEffects At(object data, double x, double y, bool drop)
        {
            CadCanvas canvas = _workspace.CanvasView;
            var carried =
                data as System.Windows.IDataObject ?? new System.Windows.DataObject("OpenCAD2D.ToolDrag", "tool");
            var e = (System.Windows.DragEventArgs)
                Activator.CreateInstance(
                    typeof(System.Windows.DragEventArgs),
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                    null,
                    new object[]
                    {
                        carried,
                        System.Windows.DragDropKeyStates.LeftMouseButton,
                        System.Windows.DragDropEffects.Copy,
                        canvas,
                        new Point(x, y),
                    },
                    null
                );
            e.RoutedEvent = drop ? DragDrop.DropEvent : DragDrop.DragOverEvent;
            canvas.RaiseEvent(e);
            return e.Effects;
        }

        [Fact]
        public void A_drag_from_a_palette_is_told_to_its_target_over_the_drawing()
        {
            HwndSource source = null;
            var target = new Dropped { Draws = true };
            var button = new Forms.Button();
            Action<Forms.Control, object, Forms.DragDropEffects> was = ApplicationServices.Application.FormsDrag;

            InWindow(
                () =>
                {
                    Open();
                    source = new HwndSource(
                        new HwndSourceParameters("drag")
                        {
                            WindowStyle = unchecked((int)0x80000000),
                            Width = 1400,
                            Height = 900,
                        }
                    )
                    {
                        RootVisual = _workspace,
                    };
                    Lay();
                },
                () =>
                {
                    try
                    {
                        ApplicationServices.Application.FormsDrag = (control, data, allowed) =>
                        {
                            Assert.True(((Forms.IDataObject)data).GetDataPresent("OpenCAD2D.ToolDrag"));
                            Assert.Equal(System.Windows.DragDropEffects.Copy, At(null, 100, 100, drop: false));
                            // Off the drawing and back.
                            Assert.Equal(System.Windows.DragDropEffects.None, At(null, -50, 100, drop: false));
                            At(null, 100, 100, drop: false);
                            At(null, 120, 100, drop: true);
                        };
                        ApplicationServices.Application.DoDragDrop(button, "M20", Forms.DragDropEffects.Copy, target);
                        Assert.Equal(
                            new[] { "enter M20", "over", "leave", "enter M20", "over", "over", "drop Copy" },
                            target.Said
                        );
                        Assert.Contains(_model.Session.History, l => l.Contains("boom at the drop"));
                        Assert.Single(Lines());
                        _model.Undo();
                        Assert.Empty(Lines());

                        // Given up with nothing dropped: the target is told it left. Refused: no drop.
                        target.Said.Clear();
                        ApplicationServices.Application.FormsDrag = (control, data, allowed) =>
                            At(null, 100, 100, drop: false);
                        ApplicationServices.Application.DoDragDrop(button, "M20", Forms.DragDropEffects.Copy, target);
                        Assert.Equal(new[] { "enter M20", "over", "leave" }, target.Said);

                        target.Said.Clear();
                        target.Refuses = true;
                        ApplicationServices.Application.FormsDrag = (control, data, allowed) =>
                            Assert.Equal(System.Windows.DragDropEffects.None, At(null, 100, 100, drop: true));
                        ApplicationServices.Application.DoDragDrop(button, "M20", Forms.DragDropEffects.Copy, target);
                        Assert.Equal(new[] { "enter M20", "over", "leave" }, target.Said);
                        Assert.Null(CadCodeHost.Drag);
                    }
                    finally
                    {
                        ApplicationServices.Application.FormsDrag = was;
                        button.Dispose();
                        source.RootVisual = null;
                        source.Dispose();
                    }
                }
            );
        }

        // Asked of AutoCAD 2021 in accoreconsole, where a set is made and never shown.
        [Fact]
        public void A_set_never_shown_answers_as_AutoCADs_does()
        {
            var set = Made(new PaletteSet("Asked", Guid.NewGuid()));

            Assert.Empty(set);
            Assert.False(set.Visible);
            Assert.Equal(DockSides.None, set.Dock);
            Assert.Equal(DockSides.Left | DockSides.Top | DockSides.Right | DockSides.Bottom, set.DockEnabled);
            Assert.Equal(
                PaletteSetStyles.ShowPropertiesMenu
                    | PaletteSetStyles.ShowAutoHideButton
                    | PaletteSetStyles.ShowCloseButton,
                set.Style
            );
            Assert.Equal(new System.Drawing.Size(334, 600), set.Size);
            Assert.Equal(new System.Drawing.Size(0, 0), set.MinimumSize);
            Assert.False(set.KeepFocus);
            Assert.Equal("Asked", set.Text);
            Assert.Throws<ArgumentOutOfRangeException>(() => set[0]);
            Assert.Throws<ArgumentOutOfRangeException>(() => set.Activate(-1));

            set.Dock = DockSides.Right;
            set.Size = new System.Drawing.Size(500, 400);
            set.MinimumSize = new System.Drawing.Size(300, 200);
            Assert.Equal(DockSides.Right, set.Dock);
            Assert.Equal(new System.Drawing.Size(500, 400), set.Size);
            Assert.Equal(new System.Drawing.Size(300, 200), set.MinimumSize);
        }

        [Fact]
        public void The_tab_of_the_palette_in_front_is_in_sight()
        {
            PaletteSet set = null;

            bool InSight(int index)
            {
                ListBox tabs = _workspace.ToolSetViewOf(Key(set)).Tabs;
                var item = (ListBoxItem)tabs.ItemContainerGenerator.ContainerFromIndex(index);
                double top = item?.TransformToAncestor(tabs).Transform(new Point(0, 0)).Y ?? -1;
                return top >= 0 && top + item.ActualHeight <= tabs.ActualHeight + 0.5;
            }

            InWindow(
                () =>
                {
                    Open();
                    set = Made(new PaletteSet("Many"));

                    for (int i = 0; i < 9; i++)
                    {
                        set.AddVisual("Palette number " + i, new TextBox());
                    }

                    set.Visible = true;
                    set.Size = new System.Drawing.Size(300, 260);
                    set.Dock = DockSides.Right;
                    Lay();
                },
                () =>
                {
                    Assert.False(InSight(8));
                    set.Activate(8);
                    Lay();
                    Assert.True(InSight(8), "activated by the tool");
                    _workspace.ToolSetViewOf(Key(set)).Choose(7);
                    Lay();
                    Assert.True(InSight(7), "chosen by the user");
                }
            );
        }

        private static string Source =>
            @"
using System;
using System.Windows.Controls;
using OpenCAD2D.Runtime;
using OpenCAD2D.Windows;
using Forms = System.Windows.Forms;

[assembly: ExtensionApplication(typeof(PaletteTool.App))]

namespace PaletteTool
{
    public class App : IExtensionApplication
    {
        private static PaletteSet _set;

        public void Initialize()
        {
            _set = new PaletteSet(""Tool"", ""PALTOOL"", new Guid(""5F0E2B4C-2A0E-4E0B-8C55-0D5C0B1B2A11""));
            var control = new Forms.UserControl();
            control.Controls.Add(new Forms.Button { Text = ""Draw"" });
            control.Controls.Add(new Forms.TextBox());
            _set.Add(""Forms"", control);
            var panel = new StackPanel();
            panel.Children.Add(new TextBox());
            _set.AddVisual(""Visual"", panel);
            _set.StateChanged += (s, e) => { };
            _set.SizeChanged += (s, e) => { };
            _set.PaletteActivated += (s, e) => { };
            _set.Focused += (s, e) => { };
            _set.Save += (s, e) => e.ConfigurationSection.WriteProperty(""n"", 1);
            _set.PaletteSetDestroy += (s, e) => { };
            _set.Visible = true;
            _set.Activate(1);
            _set.Activate(0);
        }

        public void Terminate() { }
    }
}
";

        [Fact]
        public void A_tool_reloaded_ten_times_with_its_set_open_leaves_one_set_and_no_assembly()
        {
            string dll = _built.Dll("PaletteTool", Source);
            var seen = new List<WeakReference>();
            var controls = new List<WeakReference>();
            using CadPluginManager manager = _built.Manager();

            var steps = new List<Action>
            {
                () =>
                {
                    Open();
                    _model.UsePlugins(manager, false);
                    Assert.True(_model.LoadPlugin(dll).Succeeded);
                    Lay();
                },
            };

            for (int i = 0; i < 10; i++)
            {
                steps.Add(() =>
                {
                    Note("PaletteTool", seen);
                    Assert.Equal(1, Shown(controls));
                    Assert.True(_model.ReloadPlugin("PaletteTool").Succeeded);
                    Lay();
                });
            }

            steps.Add(() =>
            {
                Note("PaletteTool", seen);
                Assert.Equal(1, Shown(controls));
                Assert.True(_model.UnloadPlugin("PaletteTool").Succeeded);
                Lay();
                Assert.Empty(CadCodeHost.PaletteSets());
            });
            steps.Add(() => { });
            steps.Add(() =>
            {
                Collect();
                Assert.True(controls.Count >= 2, "controls " + controls.Count);
                Assert.True(controls.All(c => c.Target is not Forms.Control control || control.IsDisposed));
                Assert.True(seen.Count >= 2, "noted " + seen.Count);
                Assert.True(seen.All(w => !w.IsAlive), "assemblies held: " + seen.Count(w => w.IsAlive));
            });

            InWindow(steps.ToArray());
        }

        // How many sets the tools have, and the control of the one open noted.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private int Shown(List<WeakReference> controls)
        {
            IReadOnlyList<CadToolPaletteSet> sets = CadCodeHost.PaletteSets();

            foreach (CadToolPaletteSet set in sets)
            {
                Assert.True(set.Open);
                var host = (WindowsFormsHost)set.Tabs[0].View();
                controls.Add(new WeakReference(host.Child));
            }

            return sets.Count;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Note(string name, List<WeakReference> seen)
        {
            foreach (System.Reflection.Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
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
    }
}
