using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using OpenCAD2D.Plugins;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// A tool's command as a user of the app runs it: typed into the view model, answered by clicks on a canvas that is never
    /// shown, with the loop and the active session wired as the app's host wires them.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class AppWiringTests
    {
        private static void Mouse(CadCanvas canvas, RoutedEvent routed, Point at, MouseButton button, int delta = 0)
        {
            canvas.Pointer = _ => at;
            MouseEventArgs args =
                routed == UIElement.MouseWheelEvent
                    ? new MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, delta)
                : routed == UIElement.MouseMoveEvent ? new MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0)
                : new MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, button);
            args.RoutedEvent = routed;
            canvas.RaiseEvent(args);
        }

        private static void Click(CadCanvas canvas, double x, double y)
        {
            var at = new Point(x, y);
            Mouse(canvas, UIElement.MouseMoveEvent, at, MouseButton.Left);
            Mouse(canvas, UIElement.MouseDownEvent, at, MouseButton.Left);
            Mouse(canvas, UIElement.MouseUpEvent, at, MouseButton.Left);
        }

        private static void Type(MainViewModel model, string line)
        {
            model.CommandText = line;
            model.SubmitCommand();
        }

        [Fact]
        public void ATypedToolCommand_IsAnsweredByClicks_WhileTheViewMoves_AndByAWindowsButton()
        {
            string folder = Path.Combine(Path.GetTempPath(), "mgd-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            MainViewModel model = null;
            CadCanvas canvas = null;
            var button = new Action(() => { });

            string History() => string.Join("\n", model.Session.History);
            int Count(string part) => model.Session.History.Count(line => line.Contains(part));

            try
            {
                WindowTests.InWindow(
                    () =>
                    {
                        Hosting.MgdHost.Register();
                        model = new MainViewModel { SettingsPath = Path.Combine(folder, "settings.json") };
                        CadCodeHost.ActiveSession = () => model.Session;
                        string file = Path.Combine(folder, "empty.dxf");
                        new DxfDatabase("AC1032").Save(file);
                        model.Open(file);
                        canvas = new CadCanvas
                        {
                            Document = model.Document,
                            Space = model.Space,
                            View = model.View,
                            Session = model.Session,
                            Snap = model.Snap,
                            KeysHeld = () => ModifierKeys.None,
                        };
                        canvas.PixelSizeChanged += (s, e) => model.SetCanvasSize(canvas.PixelWidth, canvas.PixelHeight);
                        canvas.Measure(new Size(800, 600));
                        canvas.Arrange(new Rect(0, 0, 800, 600));
                        canvas.RenderNow();
                        CadPlugin
                            .FromAssemblies("Sample", new[] { typeof(SampleTool.Commands).Assembly })
                            .AddTo(model.Session.Registry);
                        Type(model, "TWO");
                    },
                    () =>
                    {
                        Assert.Equal("A:", model.Session.Prompt.Text);
                        Assert.Equal(1, CadCodeRun.Waits);
                        Assert.Equal(0, CadCodeRun.Threads);

                        // The wheel zooms and the middle button pans while the question waits.
                        double zoom = canvas.View.PixelsPerUnit;
                        Mouse(canvas, UIElement.MouseWheelEvent, new Point(300, 200), MouseButton.Middle, 120);
                        Assert.True(canvas.View.PixelsPerUnit > zoom);
                        Mouse(canvas, UIElement.MouseDownEvent, new Point(300, 200), MouseButton.Middle);
                        Mouse(canvas, UIElement.MouseMoveEvent, new Point(340, 220), MouseButton.Middle);
                        Mouse(canvas, UIElement.MouseUpEvent, new Point(340, 220), MouseButton.Middle);
                        Assert.Equal("A:", model.Session.Prompt.Text);
                        Click(canvas, 400, 300);
                    },
                    () =>
                    {
                        Assert.Equal("B:", model.Session.Prompt.Text);
                        Assert.Equal(1, Count("status=OK"));
                        Click(canvas, 500, 300);
                    },
                    () =>
                    {
                        Assert.False(model.Session.IsRunning, History());
                        Assert.Equal(2, Count("status=OK"));
                        Assert.Equal(0, CadCodeRun.Waits);

                        // A modeless window's button, with no command running.
                        var modeless = new Button();
                        modeless.Click += (s, e) => SampleTool.Commands.AskByButton();
                        button = () => modeless.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                        Dispatcher.CurrentDispatcher.BeginInvoke(button);
                    },
                    () =>
                    {
                        Assert.Equal("Button point:", model.Session.Prompt.Text);
                        Click(canvas, 420, 300);
                    },
                    () =>
                    {
                        Assert.False(model.Session.IsRunning, History());
                        Assert.Equal(3, Count("status=OK"));

                        // A modal window of the tool's own command, whose button asks: a frame inside the command's code.
                        var modal = new Button();
                        var dialog = new DispatcherFrame();
                        modal.Click += (s, e) =>
                        {
                            SampleTool.Commands.AskByButton();
                            dialog.Continue = false;
                        };
                        SampleTool.Commands.ShowDialog = () =>
                        {
                            Dispatcher.CurrentDispatcher.BeginInvoke(
                                (Action)(() => modal.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)))
                            );
                            Dispatcher.PushFrame(dialog);
                        };
                        Type(model, "DIALOG");
                    },
                    () => { },
                    () =>
                    {
                        Assert.Equal("Button point:", model.Session.Prompt.Text);
                        Assert.Equal("DIALOG", model.Session.Current.Name);
                        Click(canvas, 440, 320);
                    },
                    () => { },
                    () =>
                    {
                        Assert.False(model.Session.IsRunning, History());
                        Assert.Equal(4, Count("status=OK"));
                        Assert.Equal(1, Count("Dialog closed."));
                        Assert.Equal(0, CadCodeRun.Waits);
                        Assert.Equal(0, CadCodeRun.Threads);
                        canvas.Dispose();
                        CadCodeHost.ActiveSession = null;
                    }
                );
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
