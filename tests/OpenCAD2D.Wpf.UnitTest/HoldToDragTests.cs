using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// PICKDRAG 2 on the canvas, "Both - Automatic detection", as AutoCAD 2021 measured in its window: a press on nothing is a
    /// click and click until the button has been held. Let go within half a second the box stays open for a second click,
    /// however far the pointer went; from half a second past 30 pixels, and from one second past 5, it is a press and drag.
    /// The clock is the time each mouse event carries, in milliseconds, so no test sleeps.
    /// </summary>
    public class HoldToDragTests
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
                        // PICKDRAG 2, as the window's settings set it.
                        DragEndsBox = true,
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

        // A mouse event of a canvas at a place and at a time of the clock, in milliseconds.
        private static void Send(CadCanvas canvas, RoutedEvent routed, Point at, int time)
        {
            canvas.Pointer = _ => at;
            MouseEventArgs args =
                routed == UIElement.MouseMoveEvent
                    ? new MouseEventArgs(Mouse.PrimaryDevice, time)
                    : new MouseButtonEventArgs(Mouse.PrimaryDevice, time, MouseButton.Left);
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

        private static void Click(CadCanvas canvas, Point at, int time)
        {
            Press(canvas, at, time);
            Release(canvas, at, time + 20);
        }

        // The corners of a box round the column, the first at the top left: a window dragged from it takes the column.
        private static Point TopLeft(CadCanvas canvas) => CanvasMouseTests.At(canvas, 1700, 1700);

        private static Point BottomRight(CadCanvas canvas) => CanvasMouseTests.At(canvas, 2300, 1300);

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AHastyPressMoveAndReleaseIsTheFirstClickOfABoxHoweverFarThePointerWent(bool lasso)
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    canvas.LassoSelection = lasso;
                    Point a = TopLeft(canvas);
                    Point b = BottomRight(canvas);

                    // A loop round the column in under half a second: no lasso, nothing taken yet.
                    Press(canvas, a);
                    Move(canvas, new Point(b.X, a.Y), 1100);
                    Move(canvas, b, 1200);
                    Move(canvas, new Point(a.X, b.Y), 1300);
                    Release(canvas, new Point(a.X, b.Y), 1499);
                    Assert.Empty(model.Document.Selection.Handles);
                    Assert.True(model.Session.IsWindowOpen);

                    // The second click ends the box from the corner pressed.
                    Click(canvas, b, 3000);
                    Assert.False(model.Session.IsWindowOpen);
                    Assert.Equal(new[] { column }, model.Document.Selection.Handles);
                }
            );
        }

        [Theory]
        [InlineData(499, 200, false)]
        [InlineData(500, 30, false)]
        [InlineData(500, 31, true)]
        [InlineData(999, 30, false)]
        [InlineData(999, 31, true)]
        [InlineData(1000, 5, false)]
        [InlineData(1000, 6, true)]
        [InlineData(2000, 0, false)]
        public void HeldLongEnoughAndMovedFarEnoughItIsAPressAndDrag(int held, int pixels, bool drag)
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    canvas.LassoSelection = false;
                    Point a = TopLeft(canvas);

                    // Across alone, and down alone: each way counts by itself, as the system's drag distance does.
                    foreach (Vector way in new[] { new Vector(pixels, 0), new Vector(0, pixels) })
                    {
                        Press(canvas, a);
                        Move(canvas, a + way, 1010);
                        Release(canvas, a + way, 1000 + held);
                        Assert.Equal(!drag, model.Session.IsWindowOpen);
                        canvas.Cancel();
                    }
                }
            );
        }

        [Fact]
        public void WithNoLassoAHeldDragMakesTheBoxAsTheButtonIsLetGo_AndOneBroughtBackStaysAClickAndClick()
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    canvas.LassoSelection = false;
                    Point a = TopLeft(canvas);
                    Point b = BottomRight(canvas);

                    Press(canvas, a);
                    Move(canvas, b, 1010);
                    Release(canvas, b, 1600);
                    Assert.Equal(new[] { column }, model.Document.Selection.Handles);
                    Assert.False(model.Session.IsWindowOpen);

                    // AutoCAD looks at where the pointer is as the button is let go.
                    model.ClearSelection();
                    Press(canvas, a, 5000);
                    Move(canvas, b, 5600);
                    Move(canvas, a + new Vector(2, 0), 5700);
                    Release(canvas, a + new Vector(2, 0), 5800);
                    Assert.True(model.Session.IsWindowOpen);
                }
            );
        }

        [Fact]
        public void HeldPastTheTimeTheBoxBecomesALassoOfThePathDrawnSinceThePress()
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    Point a = TopLeft(canvas);
                    Point b = BottomRight(canvas);

                    Press(canvas, a);
                    Move(canvas, new Point(b.X, a.Y), 1100);
                    Move(canvas, b, 1200);
                    Assert.False(canvas.IsLassoing);

                    // The time passes while the pointer rests: the lasso is shown, the path since the press in it.
                    canvas.HoldElapsed(500);
                    Assert.True(canvas.IsLassoing);

                    Move(canvas, new Point(a.X, b.Y), 1600);
                    Release(canvas, new Point(a.X, b.Y), 1700);
                    Assert.False(canvas.IsLassoing);
                    Assert.Equal(new[] { column }, model.Document.Selection.Handles);
                }
            );
        }

        [Fact]
        public void TheLassoBeginsWithTheFirstMoveOrReleaseAfterTheTimeThoughNoTimerFired()
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    Point a = TopLeft(canvas);
                    Point b = BottomRight(canvas);

                    Press(canvas, a);
                    Move(canvas, new Point(b.X, a.Y), 1100);
                    Move(canvas, b, 1600);
                    Assert.True(canvas.IsLassoing);
                    canvas.Cancel();

                    // Clockwise round the column before the time, let go after it: a window lasso all the same.
                    Press(canvas, a, 5000);
                    Move(canvas, new Point(b.X, a.Y), 5100);
                    Move(canvas, b, 5200);
                    Move(canvas, new Point(a.X, b.Y), 5300);
                    Release(canvas, new Point(a.X, b.Y), 5900);
                    Assert.Equal(new[] { column }, model.Document.Selection.Handles);
                    Assert.False(model.Session.IsWindowOpen);
                }
            );
        }

        [Fact]
        public void ASlowSmallDragWaitsForTheSecondTime()
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    Point a = TopLeft(canvas);

                    Press(canvas, a);
                    Move(canvas, a + new Vector(20, 10), 1100);
                    canvas.HoldElapsed(500);
                    Assert.False(canvas.IsLassoing);
                    canvas.HoldElapsed(1000);
                    Assert.True(canvas.IsLassoing);
                }
            );
        }

        [Fact]
        public void EscWhileTheButtonIsHeldLeavesNothingToTurnIntoALasso()
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    Point a = TopLeft(canvas);

                    Press(canvas, a);
                    Move(canvas, BottomRight(canvas), 1100);
                    canvas.Cancel();
                    canvas.HoldElapsed(500);
                    Assert.False(canvas.IsLassoing);
                    Release(canvas, BottomRight(canvas), 2000);
                    Assert.Empty(model.Document.Selection.Handles);
                    Assert.False(model.Session.IsWindowOpen);
                }
            );
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ASelectObjectsPromptAsksTheSame(bool lasso)
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    canvas.LassoSelection = lasso;
                    model.StartCommand("ERASE");
                    Point a = TopLeft(canvas);
                    Point b = BottomRight(canvas);

                    Press(canvas, a);
                    Move(canvas, b, 1100);
                    Release(canvas, b, 1200);
                    Assert.True(model.Session.IsWindowOpen);
                    Click(canvas, b, 3000);
                    Assert.Contains(model.Session.History, line => line.Contains("1 found"));
                }
            );
        }

        [Fact]
        public void APressOnAnObjectDraggedKeepsItsWayWhateverTheTime()
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    canvas.LassoSelection = false;
                    canvas.DragOnObject = true;

                    // PICKAUTO's 2: pressed on the column's circle, a box dragged at once is made at the release.
                    Point on = CanvasMouseTests.At(canvas, 1900, 1500);
                    Point corner = CanvasMouseTests.At(canvas, 2300, 1300);
                    Press(canvas, on);
                    Move(canvas, corner, 1050);
                    Release(canvas, corner, 1100);
                    Assert.False(model.Session.IsWindowOpen);
                }
            );
        }

        [Fact]
        public void ShiftHeldDoesNotChangeTheWait_AHeldDragTakesAway_AHastyOneOpensTheBoxThatDoes()
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    canvas.LassoSelection = false;
                    Point a = TopLeft(canvas);
                    Point b = BottomRight(canvas);
                    model.Document.Selection.Set(new[] { column });
                    canvas.KeysHeld = () => ModifierKeys.Shift;

                    Press(canvas, a);
                    Move(canvas, b, 1100);
                    Release(canvas, b, 1200);
                    Assert.Equal(new[] { column }, model.Document.Selection.Handles);
                    Click(canvas, b, 3000);
                    Assert.Empty(model.Document.Selection.Handles);

                    model.Document.Selection.Set(new[] { column });
                    Press(canvas, a, 5000);
                    Move(canvas, b, 5600);
                    Release(canvas, b, 5700);
                    Assert.Empty(model.Document.Selection.Handles);
                }
            );
        }

        [Fact]
        public void PickDragOneDragsAtOnce()
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    canvas.DragEndsBox = false;
                    canvas.SelectByDragging = true;

                    Press(canvas, TopLeft(canvas));
                    Move(canvas, BottomRight(canvas), 1050);
                    Release(canvas, BottomRight(canvas), 1100);
                    Assert.Equal(new[] { column }, model.Document.Selection.Handles);
                }
            );
        }
    }
}
