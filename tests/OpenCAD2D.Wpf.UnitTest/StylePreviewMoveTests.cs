using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using OpenCAD2D;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The preview of the style dialogs moved: the left or the wheel button drags the sample under the pointer, some of it staying
    /// in sight; the wheel zooms at the pointer; a double click and Fit show all; arrows, + and - and Home when it has the focus.
    /// </summary>
    public sealed class StylePreviewMoveTests
    {
        private const double Width = 432;
        private const double Height = 340;

        private static void OnView(Action<DimStyleEditViewModel, StylePreviewView> test) =>
            PythonWindowKit.OnWindowThread(() =>
            {
                CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "move.dxf");
                var editor = new DimStyleEditViewModel(
                    document,
                    DimStyleEditMode.Modify,
                    CadDimStyleEditor.Current(document.Database)
                )
                {
                    Tab = "Lines",
                };
                var view = new StylePreviewView { Model = editor.PreviewModel, DpiOverride = 1.0 };
                view.Measure(new Size(Width, Height));
                view.Arrange(new Rect(0, 0, Width, Height));
                view.Redraw();
                test(editor, view);
            });

        private static void Send(
            StylePreviewView view,
            RoutedEvent routed,
            Point at,
            MouseButton button,
            int clicks = 1
        )
        {
            view.Pointer = _ => at;
            MouseEventArgs args;

            if (routed == UIElement.MouseMoveEvent)
            {
                args = new MouseEventArgs(Mouse.PrimaryDevice, 0);
            }
            else
            {
                args = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, button);
                typeof(MouseButtonEventArgs).GetProperty("ClickCount").SetValue(args, clicks);
            }

            args.RoutedEvent = routed;
            view.RaiseEvent(args);
        }

        private static void Down(
            StylePreviewView view,
            Point at,
            MouseButton button = MouseButton.Left,
            int clicks = 1
        ) => Send(view, UIElement.MouseDownEvent, at, button, clicks);

        private static void Move(StylePreviewView view, Point at) =>
            Send(view, UIElement.MouseMoveEvent, at, MouseButton.Left);

        private static void Up(StylePreviewView view, Point at, MouseButton button = MouseButton.Left) =>
            Send(view, UIElement.MouseUpEvent, at, button);

        private static void Drag(StylePreviewView view, Point from, Point to, MouseButton button = MouseButton.Left)
        {
            Move(view, from);
            Down(view, from, button);
            Move(view, to);
            Up(view, to, button);
        }

        // The point of the drawing shown at a point of the frame.
        private static Point Shown(StylePreviewView view, Point at)
        {
            view.View.ScreenToDrawing(at.X, at.Y, out double x, out double y);
            return new Point(x, y);
        }

        // Whether an item of the sample lies at least partly inside the frame.
        private static bool InSight(StylePreviewViewModel model, StylePreviewView view)
        {
            CadDocument document = CadStylePreview.DocumentOf(model.Sample, model.Fonts);
            var frame = new Rect(0, 0, Width, Height);

            return document
                .GetDisplay(document.ModelSpace)
                .Items.Any(item =>
                {
                    view.View.DrawingToPixel(item.Bounds.MinX, item.Bounds.MaxY, out double x0, out double y0);
                    view.View.DrawingToPixel(item.Bounds.MaxX, item.Bounds.MinY, out double x1, out double y1);
                    return frame.IntersectsWith(new Rect(new Point(x0, y0), new Point(x1, y1)));
                });
        }

        private static void AssertSame(Point expected, Point actual)
        {
            Assert.Equal(expected.X, actual.X, 6);
            Assert.Equal(expected.Y, actual.Y, 6);
        }

        [Theory]
        [InlineData(MouseButton.Left)]
        [InlineData(MouseButton.Middle)]
        public void ADragMovesTheSampleUnderThePointer_AndIsNoClick(MouseButton button)
        {
            OnView(
                (editor, view) =>
                {
                    var asked = 0;
                    editor.PreviewModel.FieldRequested += (s, key) => asked++;
                    Point from = OnAPart(editor.PreviewModel, view);
                    Point to = from + new Vector(40, 25);
                    Point drawing = Shown(view, from);

                    Drag(view, from, to, button);

                    AssertSame(drawing, Shown(view, to));
                    Assert.Equal(100.0, editor.PreviewModel.ZoomPercent);
                    Assert.Equal(0, asked);
                }
            );
        }

        [Fact]
        public void APressLetGoWithinTheDragDistanceIsStillTheClickOfTheParts()
        {
            OnView(
                (editor, view) =>
                {
                    var asked = 0;
                    editor.PreviewModel.FieldRequested += (s, key) => asked++;
                    Point on = OnAPart(editor.PreviewModel, view);
                    Point drawing = Shown(view, on);

                    Drag(view, on, on + new Vector(SystemParameters.MinimumHorizontalDragDistance, 0));

                    AssertSame(drawing, Shown(view, on));
                    Assert.Equal(1, asked);
                }
            );
        }

        // A point of the frame on a part of the sample, so that a click there goes to a field.
        private static Point OnAPart(StylePreviewViewModel model, StylePreviewView view)
        {
            for (double y = 8; y < Height; y += 4)
            {
                for (double x = 8; x < Width; x += 4)
                {
                    if (view.HoverAt(new Point(x, y)) != CadStylePart.None)
                    {
                        model.PointerAt(CadStylePart.None);
                        return new Point(x, y);
                    }
                }
            }

            throw new InvalidOperationException("no part in the frame");
        }

        [Theory]
        [InlineData(5000, 0)]
        [InlineData(-5000, 0)]
        [InlineData(0, 5000)]
        [InlineData(4000, -4000)]
        public void NoMoveTakesTheSampleWhollyOutOfSight(double dx, double dy)
        {
            OnView(
                (editor, view) =>
                {
                    Drag(view, new Point(200, 170), new Point(200 + dx, 170 + dy));
                    Assert.True(InSight(editor.PreviewModel, view));

                    // Zoomed far in, in a corner: still something to see, and Fit shows all again.
                    view.ZoomAtDip(new Point(2, 2), 40.0);
                    Assert.True(InSight(editor.PreviewModel, view));
                    editor.PreviewModel.FitCommand.Execute(null);
                    Assert.Equal(100.0, editor.PreviewModel.ZoomPercent);
                }
            );
        }

        [Fact]
        public void AChangedValueKeepsTheViewTheUserLeft_AndFitStaysFitWhileNobodyMoved()
        {
            OnView(
                (editor, view) =>
                {
                    DimFieldViewModel size = editor.FieldsOf("Lines").First(f => f.PreviewKey == "DIMEXO");

                    // Nobody has moved: the sample grown is shown whole.
                    size.Text = "20";
                    view.Redraw();
                    Assert.Equal(100.0, editor.PreviewModel.ZoomPercent);
                    size.Text = "0.625";
                    view.Redraw();

                    Drag(view, new Point(200, 170), new Point(230, 150));
                    Point middle = Shown(view, new Point(Width / 2, Height / 2));
                    double zoom = view.View.PixelsPerUnit;

                    // A change that makes the sample much larger leaves the view as it was.
                    size.Text = "20";
                    view.Redraw();
                    AssertSame(middle, Shown(view, new Point(Width / 2, Height / 2)));
                    Assert.Equal(zoom, view.View.PixelsPerUnit, 9);
                }
            );
        }

        [Fact]
        public void ADoubleClickOfTheWheelShowsAll()
        {
            OnView(
                (editor, view) =>
                {
                    Point drawing = Shown(view, new Point(100, 100));
                    Drag(view, new Point(200, 170), new Point(260, 200), MouseButton.Middle);

                    Down(view, new Point(200, 170), MouseButton.Middle, 2);
                    Up(view, new Point(200, 170), MouseButton.Middle);

                    AssertSame(drawing, Shown(view, new Point(100, 100)));
                }
            );
        }

        [Fact]
        public void WithTheFocusArrowsMove_PlusAndMinusZoom_HomeShowsAll()
        {
            OnView(
                (editor, view) =>
                {
                    Assert.True(view.Focusable);

                    using (var source = new HwndSource(new HwndSourceParameters("keys") { WindowStyle = 0 }))
                    {
                        bool Press(Key key)
                        {
                            var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key)
                            {
                                RoutedEvent = Keyboard.KeyDownEvent,
                            };
                            view.RaiseEvent(args);
                            return args.Handled;
                        }

                        var middle = new Point(Width / 2, Height / 2);
                        Point at = Shown(view, middle);

                        // The arrows move the sample as a drag would, the way of the arrow.
                        Assert.True(Press(Key.Right));
                        Assert.True(Shown(view, middle).X < at.X);
                        Assert.True(Press(Key.Down));
                        Assert.True(Shown(view, middle).Y > at.Y);
                        Assert.True(Press(Key.Home));
                        AssertSame(at, Shown(view, middle));

                        Assert.True(Press(Key.OemPlus));
                        Assert.Equal(120.0, editor.PreviewModel.ZoomPercent);
                        Assert.True(Press(Key.Subtract));
                        Assert.Equal(100.0, editor.PreviewModel.ZoomPercent);

                        // Esc with nothing being dragged is the dialog's.
                        Assert.False(Press(Key.Escape));
                    }
                }
            );
        }

        [Fact]
        public void EscDuringADragPutsTheViewBack_AndTheDialogDoesNotHearIt()
        {
            OnView(
                (editor, view) =>
                {
                    var field = new TextBox();
                    var root = new StackPanel();
                    root.Children.Add(field);
                    root.Children.Add(view);
                    Point drawing = Shown(view, new Point(100, 100));

                    Move(view, new Point(200, 170));
                    Down(view, new Point(200, 170));
                    Move(view, new Point(260, 200));
                    Assert.True(view.IsMoving);

                    using (var source = new HwndSource(new HwndSourceParameters("keys") { WindowStyle = 0 }))
                    {
                        // The focus stays in the field the user was at: the key arrives there.
                        var escape = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Escape)
                        {
                            RoutedEvent = Keyboard.PreviewKeyDownEvent,
                        };
                        field.RaiseEvent(escape);
                        Assert.True(escape.Handled);
                    }

                    Assert.False(view.IsMoving);
                    AssertSame(drawing, Shown(view, new Point(100, 100)));

                    // The button let go after it is no click.
                    var asked = 0;
                    editor.PreviewModel.FieldRequested += (s, key) => asked++;
                    Up(view, new Point(260, 200));
                    Assert.Equal(0, asked);
                }
            );
        }

        [Fact]
        public void TheMagnifierAndTheTooltipAreOutOfTheWayWhileTheSampleMoves()
        {
            OnView(
                (editor, view) =>
                {
                    DimFieldViewModel extend = editor.FieldsOf("Lines").First(f => f.PreviewKey == "DIMEXE");
                    editor.SetFocused(extend, true);
                    view.Redraw();
                    Assert.NotNull(view.Magnified);

                    Move(view, new Point(200, 170));
                    Down(view, new Point(200, 170));
                    Move(view, new Point(230, 200));
                    Assert.Null(view.Magnified);
                    Assert.Equal(CadStylePart.None, editor.PreviewModel.HoverPart);

                    Up(view, new Point(230, 200));
                    Assert.NotNull(view.Magnified);
                }
            );
        }
    }
}
