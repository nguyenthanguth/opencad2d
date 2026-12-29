using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// What else a hand does while the button of a PICKDRAG 2 press is held: the wheel, a pan, another button, Esc, a command,
    /// the mouse taken, the drawing or the canvas closed. No press is lost, no box is left and no wait is left running.
    /// </summary>
    public class ReviewC66CanvasTests
    {
        private static void OnCanvas(Action<MainViewModel, CadCanvas, string> test) =>
            PythonWindowKit.OnWindowThread(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out _, out string column))));
                    var canvas = new CadCanvas
                    {
                        Document = model.Document,
                        Space = model.Space,
                        View = model.View,
                        Session = model.Session,
                        Snap = model.Snap,
                        KeysHeld = () => ModifierKeys.None,
                        DragEndsBox = true,
                        LassoSelection = true,
                    };

                    try
                    {
                        canvas.PixelSizeChanged += (s, e) => model.SetCanvasSize(canvas.PixelWidth, canvas.PixelHeight);
                        canvas.Measure(new Size(800, 600));
                        canvas.Arrange(new Rect(0, 0, 800, 600));
                        canvas.RenderNow();
                        test(model, canvas, column);
                    }
                    finally
                    {
                        canvas.Dispose();
                    }
                }
            });

        private static void Send(
            CadCanvas canvas,
            RoutedEvent routed,
            Point at,
            int time,
            MouseButton button = MouseButton.Left
        )
        {
            canvas.Pointer = _ => at;
            MouseEventArgs args =
                routed == UIElement.MouseMoveEvent || routed == Mouse.LostMouseCaptureEvent
                    ? new MouseEventArgs(Mouse.PrimaryDevice, time)
                : routed == UIElement.MouseWheelEvent ? new MouseWheelEventArgs(Mouse.PrimaryDevice, time, 360)
                : new MouseButtonEventArgs(Mouse.PrimaryDevice, time, button);
            args.RoutedEvent = routed;
            canvas.RaiseEvent(args);
        }

        private static void Press(CadCanvas canvas, Point at, int time = 1000)
        {
            Send(canvas, UIElement.MouseMoveEvent, at, time);
            Send(canvas, UIElement.MouseDownEvent, at, time);
        }

        private static void Move(CadCanvas canvas, Point at, int time) =>
            Send(canvas, UIElement.MouseMoveEvent, at, time);

        private static void Release(CadCanvas canvas, Point at, int time) =>
            Send(canvas, UIElement.MouseUpEvent, at, time);

        private static Point TopLeft(CadCanvas canvas) => CanvasMouseTests.At(canvas, 1700, 1700);

        private static Point BottomRight(CadCanvas canvas) => CanvasMouseTests.At(canvas, 2300, 1300);

        [Fact]
        public void TheWheelTurnedWhileThePointerRestsIsNoDragOfThePointer()
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    Point a = TopLeft(canvas);

                    Press(canvas, a);
                    // Zoomed about a point far from the press: the corner moves on the canvas, the pointer does not.
                    Send(canvas, UIElement.MouseWheelEvent, new Point(700, 500), 1100);
                    canvas.Pointer = _ => a;
                    canvas.HoldElapsed(500);
                    Assert.False(canvas.IsLassoing);
                    Release(canvas, a, 1700);
                    Assert.True(model.Session.IsWindowOpen);
                }
            );
        }

        [Fact]
        public void APanOfTheWheelButtonWhileThePressWaitsStartsNoLasso()
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    Point a = TopLeft(canvas);

                    Press(canvas, a);
                    Send(canvas, UIElement.MouseDownEvent, a, 1100, MouseButton.Middle);
                    Move(canvas, a + new Vector(100, 60), 1200);
                    canvas.HoldElapsed(500);
                    Assert.False(canvas.IsLassoing);
                    Send(canvas, UIElement.MouseUpEvent, a + new Vector(100, 60), 1300, MouseButton.Middle);
                    canvas.Cancel();
                }
            );
        }

        [Fact]
        public void TheRightButtonClickedWhileThePressWaitsLosesNothing()
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    Point a = TopLeft(canvas);

                    Press(canvas, a);
                    Send(canvas, UIElement.MouseDownEvent, a, 1050, MouseButton.Right);
                    Send(canvas, UIElement.MouseUpEvent, a, 1100, MouseButton.Right);
                    Release(canvas, a, 1200);
                    Assert.True(model.Session.IsWindowOpen);
                }
            );
        }

        [Fact]
        public void ACommandBegunWhileThePressWaitsIsNotAnsweredByALasso()
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    Point a = TopLeft(canvas);

                    Press(canvas, a);
                    Move(canvas, BottomRight(canvas), 1100);
                    model.StartCommand("LINE");
                    canvas.HoldElapsed(500);
                    Assert.False(canvas.IsLassoing);
                    Release(canvas, BottomRight(canvas), 1200);
                    Assert.True(model.Session.IsRunning);
                    Assert.Empty(model.Document.Selection.Handles);
                }
            );
        }

        [Fact]
        public void TheDrawingClosedWhileThePressWaitsLeavesNothing()
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    Point a = TopLeft(canvas);

                    Press(canvas, a);
                    Move(canvas, BottomRight(canvas), 1100);
                    canvas.Document = null;
                    canvas.HoldElapsed(500);
                    Assert.False(canvas.IsLassoing);
                    Release(canvas, BottomRight(canvas), 1900);
                    Assert.False(canvas.IsLassoing);
                }
            );
        }

        [Fact]
        public void TheMouseTakenFromTheCanvasDropsThePress()
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    Point a = TopLeft(canvas);
                    canvas.LeftButtonHeld = () => false;

                    Press(canvas, a);
                    Move(canvas, BottomRight(canvas), 1100);
                    Send(canvas, Mouse.LostMouseCaptureEvent, a, 1150);
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    canvas.HoldElapsed(500);
                    Assert.False(canvas.IsLassoing);
                    Release(canvas, BottomRight(canvas), 1900);
                    Assert.False(model.Session.IsWindowOpen);
                    Assert.Empty(model.Document.Selection.Handles);
                }
            );
        }

        [Fact]
        public void TheWaitGoesOnToTheSecondTimeForAPressThatHasNotGoneFar()
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    Point a = TopLeft(canvas);
                    Press(canvas, a);
                    Move(canvas, a + new Vector(20, 0), 1100);

                    canvas.HoldElapsed(500);
                    Assert.True(canvas.IsHoldPending);
                    canvas.HoldElapsed(1000);
                    Assert.False(canvas.IsHoldPending);
                }
            );
        }

        [Theory]
        [InlineData("dispose")]
        [InlineData("esc")]
        [InlineData("release")]
        public void NoWaitIsLeftRunning(string way)
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    Press(canvas, TopLeft(canvas));
                    Assert.True(canvas.IsHoldPending);

                    if (way == "dispose")
                    {
                        canvas.Dispose();
                    }
                    else if (way == "esc")
                    {
                        canvas.Cancel();
                    }
                    else
                    {
                        Release(canvas, TopLeft(canvas), 1100);
                    }

                    Assert.False(canvas.IsHoldPending);
                }
            );
        }

        [Theory]
        // AutoCAD's: 28 across and 14 down (31.3 in a straight line) is still a click and click.
        [InlineData(28, 14, false)]
        [InlineData(-31, 0, true)]
        [InlineData(0, -31, true)]
        public void TheDistanceIsAcrossAndDownEachByItself(int across, int down, bool drag)
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    canvas.LassoSelection = false;
                    Point a = BottomRight(canvas);

                    Press(canvas, a);
                    Move(canvas, a + new Vector(across, down), 1100);
                    Release(canvas, a + new Vector(across, down), 1700);
                    Assert.Equal(!drag, model.Session.IsWindowOpen);
                }
            );
        }

        [Fact]
        public void PickDragNoughtNeverMakesABoxByDragging()
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    canvas.DragEndsBox = false;
                    canvas.LassoSelection = false;

                    Press(canvas, TopLeft(canvas));
                    Move(canvas, BottomRight(canvas), 2000);
                    Release(canvas, BottomRight(canvas), 3000);
                    Assert.True(model.Session.IsWindowOpen);
                }
            );
        }
    }
}
