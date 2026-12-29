using System;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The layout tabs clicked as the mouse clicks them: the Button takes the mouse as it is pressed and raises its Click
    /// only where it still holds it at the release. A test that calls the view model, or raises the Click, passes over that.
    /// Windows gives the mouse only to a thread of the desktop that takes input: run on a desktop of its own, hidden, the
    /// tab does not take the press and every click test here fails; they are run on the user's desktop, where no window shows.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class LayoutTabClickTests
    {
        private const int VirtualLeftButton = 0x01;

        [Fact]
        public void AClickOnEachTab_ShowsItsSpace() =>
            OnTabs(
                (model, mouse) =>
                {
                    foreach (string name in new[] { "Layout1", "Layout2", "Model", "Layout2", "Layout1", "Model" })
                    {
                        mouse.Click(name, 0);
                        Assert.Equal(name, model.Space.Name);
                        Assert.True(mouse.Tab(name).IsActive);
                    }
                }
            );

        [Fact]
        public void AClickWhoseMouseSlidesLessThanADrag_ShowsTheLayout() =>
            OnTabs(
                (model, mouse) =>
                {
                    mouse.Click("Layout1", 5);
                    Assert.Equal("Layout1", model.Space.Name);
                }
            );

        [Fact]
        public void ADragDroppedOnItsOwnTab_ShowsTheLayout_AndMovesNothing() =>
            OnTabs(
                (model, mouse) =>
                {
                    mouse.Click("Layout1", 12);
                    Assert.Equal("Layout1", model.Space.Name);
                    Assert.Equal(new[] { "Model", "Layout1", "Layout2" }, model.SpaceTabs.Select(t => t.Name));
                }
            );

        [Fact]
        public void ADragPastTheNextTab_ReordersTheTabs_AndShowsNoOtherSpace() =>
            OnTabs(
                (model, mouse) =>
                {
                    Button next = mouse.Button("Layout2");
                    double distance =
                        next.TranslatePoint(new Point(next.ActualWidth, 0), mouse.Workspace).X
                        - mouse.Middle("Layout1").X
                        + 4;
                    mouse.Click("Layout1", distance);

                    Assert.Equal(new[] { "Model", "Layout2", "Layout1" }, model.SpaceTabs.Select(t => t.Name));
                    Assert.Equal("Model", model.Space.Name);
                    model.Execute("U");
                    Assert.Equal(new[] { "Model", "Layout1", "Layout2" }, model.SpaceTabs.Select(t => t.Name));
                    model.Execute("REDO");
                    Assert.Equal(new[] { "Model", "Layout2", "Layout1" }, model.SpaceTabs.Select(t => t.Name));
                }
            );

        [Fact]
        public void ATabLetGoJustOffItsPlace_ItsOrderUnchanged_ShowsTheLayout() =>
            OnTabs(
                (model, mouse) =>
                {
                    // Below the tab, and then a little past its right end, short of the middle of the next one.
                    Button own = mouse.Button("Layout1");
                    mouse.Drag("Layout1", new Vector(12, own.ActualHeight));
                    Assert.Equal("Layout1", model.Space.Name);
                    mouse.Click("Model", 0);

                    own = mouse.Button("Layout1");
                    mouse.Drag("Layout1", new Vector(own.ActualWidth / 2 + 3, 0));
                    Assert.Equal("Layout1", model.Space.Name);
                    Assert.Equal(new[] { "Model", "Layout1", "Layout2" }, model.SpaceTabs.Select(t => t.Name));
                }
            );

        [Fact]
        public void EscDuringADrag_CancelsIt() =>
            OnTabs(
                (model, mouse) =>
                {
                    Button next = mouse.Button("Layout2");
                    double distance =
                        next.TranslatePoint(new Point(next.ActualWidth, 0), mouse.Workspace).X
                        - mouse.Middle("Layout1").X
                        + 4;
                    mouse.Drag("Layout1", new Vector(distance, 0), escape: true);

                    Assert.Equal(new[] { "Model", "Layout1", "Layout2" }, model.SpaceTabs.Select(t => t.Name));
                    Assert.Equal("Model", model.Space.Name);
                    mouse.Click("Layout2", 0);
                    Assert.Equal("Layout2", model.Space.Name);
                }
            );

        [Fact]
        public void ADoubleClick_ShowsTheLayout_AndStartsRenamingIt() =>
            OnTabs(
                (model, mouse) =>
                {
                    mouse.Click("Layout1", 0);
                    mouse.Press("Layout1", 2);
                    Assert.True(mouse.Tab("Layout1").IsRenaming);
                    Assert.Equal("Layout1", model.Space.Name);
                }
            );

        /// <summary>Runs a test on a workspace in a window never shown, a drawing of Model, Layout1 and Layout2 open.</summary>
        private static void OnTabs(Action<MainViewModel, TabMouse> test)
        {
            Exception failure = null;
            Thread thread = WpfTestSync.NewThread(() =>
            {
                var keys = new byte[256];
                GetKeyboardState(keys);

                try
                {
                    _ = PackUriHelper.UriSchemePack;
                    using (var folder = new TestFolder())
                    {
                        var db = new DxfDatabase("AC1027");
                        CadTemplate.UseMillimetreSheet(db);
                        var second = new DxfLayout { LayoutName = "Layout2" };
                        second.AddToLayoutDictionary(db, null);
                        second.Initialize();
                        string path = Path.Combine(folder.FullPath, "tabs.dxf");
                        CadDocument.From(db, path).SaveAs(path);

                        var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                        var workspace = new CadWorkspace { DataContext = model };
                        model.StubDialogs();

                        using (
                            var source = new HwndSource(
                                new HwndSourceParameters("LayoutTabClickTests")
                                {
                                    // A popup window without WS_VISIBLE, far off the screens: nothing is shown.
                                    WindowStyle = unchecked((int)0x80000000),
                                    PositionX = -20000,
                                    PositionY = -20000,
                                    Width = 1456,
                                    Height = 802,
                                }
                            )
                        )
                        {
                            source.RootVisual = workspace;
                            workspace.Measure(new Size(1456, 802));
                            workspace.Arrange(new Rect(0, 0, 1456, 802));
                            model.Open(path);
                            Settle(workspace);
                            test(model, new TabMouse(model, workspace, source));
                        }
                    }
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    SetKeyboardState(keys);
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(120)), "The test did not finish in 120 s.");
            Assert.Null(failure);
        }

        private static void Settle(CadWorkspace workspace)
        {
            workspace.UpdateLayout();
            workspace.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            workspace.UpdateLayout();
        }

        [DllImport("user32.dll")]
        private static extern bool GetKeyboardState(byte[] state);

        [DllImport("user32.dll")]
        private static extern bool SetKeyboardState(byte[] state);

        /// <summary>
        /// The mouse over the tabs. Its moves and releases go in where those of the real mouse do, as raw reports to the
        /// input manager, and take the way WPF takes them: to whichever element holds the mouse, preview first. The left
        /// button is put down in this thread's own key state, and the pointer of the screen is never touched.
        /// </summary>
        private sealed class TabMouse
        {
            private const BindingFlags Any =
                BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

            private readonly MainViewModel _model;
            private readonly HwndSource _source;

            internal TabMouse(MainViewModel model, CadWorkspace workspace, HwndSource source)
            {
                _model = model;
                Workspace = workspace;
                _source = source;
            }

            internal CadWorkspace Workspace { get; }

            internal SpaceTabViewModel Tab(string name) => _model.SpaceTabs.Single(t => t.Name == name);

            internal Button Button(string name) => Find(Workspace, Tab(name));

            internal Point Middle(string name)
            {
                Button button = Button(name);
                return button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight / 2), Workspace);
            }

            /// <summary>Presses the middle of a tab, moves the given distance to the right and lets go there.</summary>
            internal void Click(string name, double distance)
            {
                Point from = Middle(name);
                var to = new Point(from.X + distance, from.Y);
                Button button = Press(name, 1);
                Assert.True(button.IsMouseCaptured && button.IsPressed, "The tab did not take the press.");

                Report("AbsoluteMove", to);
                var bar = (UIElement)Workspace.FindName("SpaceTabInsertBar");
                Assert.Equal(Math.Abs(distance) >= 8, bar.Visibility == Visibility.Visible);
                Key(false);
                Report("Button1Release", to);
                Settle(Workspace);
                Assert.False(button.IsMouseCaptured, "The tab kept the mouse.");
            }

            /// <summary>Presses the middle of a tab, drags it by so much, presses Esc where asked, and lets go there.</summary>
            internal void Drag(string name, Vector by, bool escape = false)
            {
                Point from = Middle(name);
                Point to = from + by;
                Button button = Press(name, 1);
                Report("AbsoluteMove", to);
                var bar = (UIElement)Workspace.FindName("SpaceTabInsertBar");
                Assert.Equal(Visibility.Visible, bar.Visibility);

                if (escape)
                {
                    Workspace.RaiseEvent(
                        new KeyEventArgs(
                            Keyboard.PrimaryDevice,
                            _source,
                            Environment.TickCount,
                            System.Windows.Input.Key.Escape
                        )
                        {
                            RoutedEvent = Keyboard.PreviewKeyDownEvent,
                        }
                    );
                    Assert.Equal(Visibility.Collapsed, bar.Visibility);
                    Assert.False(button.IsMouseCaptured, "Esc did not let the tab go.");
                }

                Key(false);
                Report("Button1Release", to);
                Settle(Workspace);
                Assert.False(button.IsMouseCaptured, "The tab kept the mouse.");
            }

            /// <summary>
            /// Presses the left button on a tab. A window never shown is under no pointer, so the press is raised on the tab
            /// itself. As the Button takes the mouse WPF moves to where the screen's pointer is, wherever that is, so the
            /// button's half of a single press goes first, the pointer is put back on the tab, and then the handler of the
            /// press reads it there.
            /// </summary>
            internal Button Press(string name, int clicks)
            {
                Button button = Button(name);
                Point middle = Middle(name);
                Report("Activate, AbsoluteMove", middle);
                Key(true);

                if (clicks == 1)
                {
                    Raise(button, Mouse.MouseDownEvent, clicks);
                    Report("AbsoluteMove", middle);
                }

                Raise(button, Mouse.PreviewMouseDownEvent, clicks);
                return button;
            }

            private static void Raise(Button button, RoutedEvent routed, int clicks)
            {
                var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                {
                    RoutedEvent = routed,
                };
                typeof(MouseButtonEventArgs).GetProperty("ClickCount").SetValue(args, clicks);
                button.RaiseEvent(args);
            }

            private static void Key(bool down)
            {
                var keys = new byte[256];
                keys[VirtualLeftButton] = down ? (byte)0x80 : (byte)0;
                SetKeyboardState(keys);
            }

            private void Report(string actions, Point at)
            {
                Assembly input = typeof(InputManager).Assembly;
                Point pixel = _source.CompositionTarget.TransformToDevice.Transform(at);
                object report = Activator.CreateInstance(
                    input.GetType("System.Windows.Input.RawMouseInputReport", true),
                    Any,
                    null,
                    new object[]
                    {
                        InputMode.Foreground,
                        Environment.TickCount,
                        _source,
                        Enum.Parse(input.GetType("System.Windows.Input.RawMouseActions", true), actions),
                        (int)pixel.X,
                        (int)pixel.Y,
                        0,
                        IntPtr.Zero,
                    },
                    null
                );
                var args = (InputEventArgs)
                    Activator.CreateInstance(
                        input.GetType("System.Windows.Input.InputReportEventArgs", true),
                        Any,
                        null,
                        new[] { Mouse.PrimaryDevice, report },
                        null
                    );
                args.RoutedEvent = (RoutedEvent)
                    typeof(InputManager).GetField("PreviewInputReportEvent", Any).GetValue(null);
                InputManager.Current.ProcessInput(args);
            }

            private static Button Find(DependencyObject root, SpaceTabViewModel tab)
            {
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                {
                    DependencyObject child = VisualTreeHelper.GetChild(root, i);

                    if (child is Button button && button.DataContext == tab)
                    {
                        return button;
                    }

                    if (Find(child, tab) is Button found)
                    {
                        return found;
                    }
                }

                return null;
            }
        }
    }
}
