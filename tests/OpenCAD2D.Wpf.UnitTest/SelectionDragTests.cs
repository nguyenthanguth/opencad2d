using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The drag of the objects selected on the drawing (<c>CadCanvas.SelectionDrag.cs</c>): the left button moves them, Ctrl
    /// at the release copies, the right button opens Move Here, Copy Here, Paste as Block, Cancel.
    /// </summary>
    public class SelectionDragTests
    {
        private static void OnCanvas(Action<MainViewModel, CadCanvas, string, string> test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    using (var folder = new TestFolder())
                    {
                        var model = new MainViewModel();
                        Assert.True(
                            model.Open(folder.Write("room.dxf", TestFiles.Room(out string bottom, out string column)))
                        );
                        var canvas = new CadCanvas
                        {
                            Document = model.Document,
                            Space = model.Space,
                            View = model.View,
                            Session = model.Session,
                            Snap = model.Snap,
                        };
                        canvas.PixelSizeChanged += (s, e) => model.SetCanvasSize(canvas.PixelWidth, canvas.PixelHeight);
                        canvas.Measure(new Size(800, 600));
                        canvas.Arrange(new Rect(0, 0, 800, 600));
                        canvas.RenderNow();
                        test(model, canvas, bottom, column);
                        canvas.Dispose();
                    }
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.Null(failure);
        }

        private static Point At(CadCanvas canvas, double x, double y) => CanvasMouseTests.At(canvas, x, y);

        private static void Press(CadCanvas canvas, Point at, MouseButton button = MouseButton.Left)
        {
            CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, at);
            CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, at, button);
        }

        private static void Move(CadCanvas canvas, Point at) =>
            CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, at);

        private static void Release(CadCanvas canvas, Point at, MouseButton button = MouseButton.Left) =>
            CanvasMouseTests.Mouse(canvas, UIElement.MouseUpEvent, at, button);

        private static DxfLine Line(MainViewModel model, string handle) => (DxfLine)model.Document.FindEntity(handle);

        private static int Lines(MainViewModel model) =>
            model.Document.Database.ModelSpace.OfType<DxfLine>().Count(l => !l.IsErased);

        // The bottom wall, selected, is pressed a quarter along, clear of its grips at the ends and the middle.
        private static (Point From, Point To) Grab(MainViewModel model, CadCanvas canvas, string bottom)
        {
            model.Document.Selection.Set(new[] { bottom });
            return (At(canvas, 1000, 0), At(canvas, 1400, 800));
        }

        private static void Near(double x, double y, DxfLine line, CadCanvas canvas)
        {
            // A click lands on a whole pixel: within two of them.
            double pixel = 2.0 / canvas.View.PixelsPerUnit;
            Assert.InRange(line.StartPoint.X, x - pixel, x + pixel);
            Assert.InRange(line.StartPoint.Y, y - pixel, y + pixel);
        }

        [Fact]
        public void ASelectedObjectDragged_IsMovedFromThePointPressedToThePointLetGo_InOneUndoStep()
        {
            OnCanvas(
                (model, canvas, bottom, column) =>
                {
                    (Point from, Point to) = Grab(model, canvas, bottom);

                    Press(canvas, from);
                    Move(canvas, to);
                    Assert.True(canvas.IsDraggingSelection);
                    Assert.Equal(new[] { bottom }, canvas.Faded());
                    Release(canvas, to);

                    Assert.False(canvas.IsDraggingSelection);
                    Assert.False(model.Session.IsRunning);
                    Near(400, 800, Line(model, bottom), canvas);
                    Assert.Equal(3, Lines(model) + 1);
                    model.Execute("U");
                    Near(0, 0, Line(model, bottom), canvas);
                }
            );
        }

        [Fact]
        public void CtrlHeldAsTheButtonIsLetGo_Copies()
        {
            OnCanvas(
                (model, canvas, bottom, column) =>
                {
                    (Point from, Point to) = Grab(model, canvas, bottom);

                    Press(canvas, from);
                    Move(canvas, to);
                    canvas.KeysHeld = () => ModifierKeys.Control;
                    Release(canvas, to);

                    Assert.Equal(3, Lines(model));
                    Near(0, 0, Line(model, bottom), canvas);
                    model.Execute("U");
                    Assert.Equal(2, Lines(model));
                }
            );
        }

        [Fact]
        public void Esc_CancelsTheDrag_KeepsTheSelection_AndTheReleaseThatFollowsDoesNothing()
        {
            OnCanvas(
                (model, canvas, bottom, column) =>
                {
                    (Point from, Point to) = Grab(model, canvas, bottom);

                    Press(canvas, from);
                    Move(canvas, to);
                    canvas.Cancel();
                    Assert.False(canvas.IsDraggingSelection);
                    Move(canvas, to);
                    Release(canvas, to);

                    Near(0, 0, Line(model, bottom), canvas);
                    Assert.Equal(2, Lines(model));
                    Assert.Equal(new[] { bottom }, model.Document.Selection.Handles);
                }
            );
        }

        [Fact]
        public void ATwitchOfTwoPixels_AndAReleaseOffTheCanvas_MoveNothing()
        {
            OnCanvas(
                (model, canvas, bottom, column) =>
                {
                    (Point from, Point to) = Grab(model, canvas, bottom);

                    Press(canvas, from);
                    Move(canvas, new Point(from.X + 2, from.Y + 2));
                    Assert.False(canvas.IsDraggingSelection);
                    Release(canvas, new Point(from.X + 2, from.Y + 2));
                    Near(0, 0, Line(model, bottom), canvas);
                    Assert.False(model.Document.CanUndo);

                    model.Document.Selection.Set(new[] { bottom });
                    Press(canvas, from);
                    Move(canvas, to);
                    Release(canvas, new Point(-50, -50));
                    Near(0, 0, Line(model, bottom), canvas);
                    Assert.False(model.Document.CanUndo);
                    Assert.False(canvas.IsDraggingSelection);
                }
            );
        }

        [Fact]
        public void TheRightButtonDragged_OpensTheMenuWhereItIsLetGo_AndEachItemDoesWhatItSays()
        {
            OnCanvas(
                (model, canvas, bottom, column) =>
                {
                    ContextMenu menu = null;
                    canvas.OpenDragMenu = m => menu = m;
                    int shortcuts = 0;
                    canvas.ShortcutMenuRequested += (s, e) => shortcuts++;
                    (Point from, Point to) = Grab(model, canvas, bottom);

                    void RightDrag()
                    {
                        model.Document.Selection.Set(new[] { bottom });
                        menu = null;
                        Press(canvas, from, MouseButton.Right);
                        Move(canvas, to);
                        Release(canvas, to, MouseButton.Right);
                        Assert.NotNull(menu);
                    }

                    void Choose(string header)
                    {
                        MenuItem item = menu.Items.OfType<MenuItem>().Single(i => header.Equals(i.Header));
                        item.Command.Execute(null);
                    }

                    RightDrag();
                    Assert.Equal(
                        new[] { "Move Here", "Copy Here", "Paste as Block", "Cancel" },
                        menu.Items.OfType<MenuItem>().Select(i => i.Header.ToString())
                    );
                    Near(0, 0, Line(model, bottom), canvas);
                    Choose("Cancel");
                    Assert.False(canvas.IsDraggingSelection);
                    Assert.False(model.Document.CanUndo);

                    RightDrag();
                    Choose("Move Here");
                    Near(400, 800, Line(model, bottom), canvas);
                    model.Execute("U");

                    RightDrag();
                    Choose("Copy Here");
                    Assert.Equal(3, Lines(model));
                    model.Execute("U");

                    RightDrag();
                    Choose("Paste as Block");
                    Assert.Equal(2, Lines(model));
                    Assert.Single(model.Document.Database.ModelSpace.OfType<DxfBlockReference>());
                    Assert.Equal(0, shortcuts);
                }
            );
        }

        [Fact]
        public void ARightClickOnASelectedObject_IsStillARightClick()
        {
            OnCanvas(
                (model, canvas, bottom, column) =>
                {
                    int shortcuts = 0;
                    canvas.ShortcutMenuRequested += (s, e) => shortcuts++;
                    (Point from, _) = Grab(model, canvas, bottom);

                    Press(canvas, from, MouseButton.Right);
                    Release(canvas, from, MouseButton.Right);

                    Assert.Equal(1, shortcuts);
                    Assert.False(canvas.IsDraggingSelection);
                }
            );
        }

        [Fact]
        public void WhereSomethingTakesObjects_TheDragIsOneOfWindows_AndWhatIsLetGoOnTheDrawingIsMoved()
        {
            OnCanvas(
                (model, canvas, bottom, column) =>
                {
                    (Point from, Point to) = Grab(model, canvas, bottom);
                    var taken = new List<string>();
                    canvas.ObjectDragWanted = () => true;
                    canvas.ObjectsDragged += (s, e) =>
                    {
                        // As the window's DoDragDrop: the canvas is over, then dropped on.
                        taken.AddRange(e.Handles);
                        Assert.True(canvas.DragSelectionOver(to));
                        canvas.DropSelection(to, false);
                    };

                    Press(canvas, from);
                    Move(canvas, to);
                    Release(canvas, to);

                    Assert.Equal(new[] { bottom }, taken);
                    Near(400, 800, Line(model, bottom), canvas);
                    Assert.False(canvas.IsDraggingSelection);
                }
            );
        }

        [Fact]
        public void ADragOfWindowsEndedElsewhere_MovesNothing()
        {
            OnCanvas(
                (model, canvas, bottom, column) =>
                {
                    (Point from, Point to) = Grab(model, canvas, bottom);
                    canvas.ObjectDragWanted = () => true;
                    canvas.ObjectsDragged += (s, e) => { };

                    Press(canvas, from);
                    Move(canvas, to);

                    Near(0, 0, Line(model, bottom), canvas);
                    Assert.False(canvas.IsDraggingSelection);
                    Assert.False(model.Document.CanUndo);
                }
            );
        }

        [Fact]
        public void TheCopiesFollowTheCursor_WithNoObjectSnap()
        {
            OnCanvas(
                (model, canvas, bottom, column) =>
                {
                    (Point from, Point to) = Grab(model, canvas, bottom);
                    Press(canvas, from);
                    Move(canvas, to);

                    canvas.InvalidateVisual();
                    canvas.UpdateLayout();
                    var bitmap = new RenderTargetBitmap(800, 600, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(canvas);
                    Assert.True(canvas.LastGhostPathsDrawn > 0);

                    Release(canvas, to);
                }
            );
        }

        [Theory]
        [InlineData(true, false, false)]
        [InlineData(false, true, true)]
        [InlineData(false, false, true)]
        public void WhateverPickDragSays_ADragFromASelectedObjectMovesIt(bool drag, bool both, bool lasso)
        {
            OnCanvas(
                (model, canvas, bottom, column) =>
                {
                    canvas.SelectByDragging = drag;
                    canvas.DragEndsBox = both;
                    canvas.LassoSelection = lasso;
                    canvas.DragOnObject = true;
                    (Point from, Point to) = Grab(model, canvas, bottom);

                    CanvasMouseTests.Drag(canvas, from, to);

                    Near(400, 800, Line(model, bottom), canvas);
                }
            );
        }

        [Fact]
        public void WithPickFirstOff_ADragMovesNothing()
        {
            OnCanvas(
                (model, canvas, bottom, column) =>
                {
                    model.Document.PickFirst = 0;
                    (Point from, Point to) = Grab(model, canvas, bottom);

                    CanvasMouseTests.Drag(canvas, from, to);

                    Near(0, 0, Line(model, bottom), canvas);
                    Assert.False(model.Document.CanUndo);
                }
            );
        }

        [Fact]
        public void APressOnAGripStretches_AndDoesNotDragTheSelection()
        {
            OnCanvas(
                (model, canvas, bottom, column) =>
                {
                    model.Document.Selection.Set(new[] { bottom });
                    canvas.RenderNow();

                    CanvasMouseTests.Drag(canvas, At(canvas, 4000, 0), At(canvas, 4000, 800));

                    Near(0, 0, Line(model, bottom), canvas);
                    Assert.InRange(Line(model, bottom).EndPoint.Y, 790.0, 810.0);
                }
            );
        }

        [Fact]
        public void ADragTurnedUcs_MovesByTheWayTheCursorWent()
        {
            OnCanvas(
                (model, canvas, bottom, column) =>
                {
                    model.Execute("UCS");
                    model.Execute("Z");
                    model.Execute("30");
                    Assert.False(model.Session.IsRunning);
                    (Point from, Point to) = Grab(model, canvas, bottom);

                    CanvasMouseTests.Drag(canvas, from, to);

                    Near(400, 800, Line(model, bottom), canvas);
                }
            );
        }

        [Fact]
        public void ThroughAViewportTheModelObjectIsDragged_AndOnThePaperThePaperObject()
        {
            string paper = null;
            CanvasViewportDoubleClickTests.OnLayout(
                (db, viewport) =>
                {
                    db.ModelSpace.AppendEntity(
                        new DxfLine(new GeoPoint3(1000, 500, 0), new GeoPoint3(3000, 2500, 0)) { Layer = "WALLS" }
                    );
                    var line = new DxfLine(new GeoPoint3(20, 30, 0), new GeoPoint3(40, 30, 0));
                    ((DxfBlockTableRecord)CanvasViewportDoubleClickTests.FrameOf(db, viewport).Owner).AppendEntity(
                        line
                    );
                    paper = line.Handle;
                },
                (model, canvas, viewport) =>
                {
                    model.ZoomExtents();
                    model.Document.Selection.Set(new[] { paper });

                    CanvasMouseTests.Drag(canvas, At(canvas, 25, 30), At(canvas, 25, 50));

                    Assert.InRange(Line(model, paper).StartPoint.Y, 49.0, 51.0);

                    CanvasViewportDoubleClickTests.DoubleClick(canvas, At(canvas, 150, 120));
                    Assert.Equal(viewport, canvas.ThroughHandle);
                    DxfLine wall = model
                        .Document.Database.ModelSpace.OfType<DxfLine>()
                        .Single(l => l.StartPoint.X > 500 && l.StartPoint.Y > 100 && l.StartPoint.Y < 2000);
                    model.Document.Selection.Set(new[] { wall.Handle });

                    // (125, 75) on the sheet is a quarter along the model line; 20 on the sheet is 400 in the model at 1:20.
                    CanvasMouseTests.Drag(canvas, At(canvas, 125, 75), At(canvas, 145, 75));

                    Assert.InRange(wall.StartPoint.X, 1380.0, 1420.0);
                    Assert.InRange(wall.StartPoint.Y, 480.0, 520.0);
                }
            );
        }

        [Theory]
        [InlineData(1, 2)]
        [InlineData(0, 2)]
        [InlineData(0, 0)]
        public void SelectionCyclingAndPickAddLeaveADragAsItIs(int pickAdd, int cycling)
        {
            OnCanvas(
                (model, canvas, bottom, column) =>
                {
                    model.Document.PickAdd = pickAdd;
                    model.Document.SelectionCycling = cycling;
                    model.Document.Selection.Set(new[] { bottom, column });
                    Point from = At(canvas, 1000, 0);

                    CanvasMouseTests.Drag(canvas, from, At(canvas, 1400, 800));

                    Near(400, 800, Line(model, bottom), canvas);
                    Assert.InRange(((DxfCircle)model.Document.FindEntity(column)).Center.Y, 2290.0, 2310.0);
                }
            );
        }

        [Fact]
        public void TheSecondPressOfADoubleClick_DragsNothing()
        {
            OnCanvas(
                (model, canvas, bottom, column) =>
                {
                    int edits = 0;
                    canvas.ObjectDoubleClicked += (s, e) => edits++;
                    (Point from, Point to) = Grab(model, canvas, bottom);

                    CanvasViewportDoubleClickTests.DoubleClick(canvas, from);
                    Move(canvas, to);

                    Assert.Equal(1, edits);
                    Assert.False(canvas.IsDraggingSelection);
                    Assert.False(model.Document.CanUndo);
                }
            );
        }

        private static void LoseCapture(CadCanvas canvas)
        {
            canvas.RaiseEvent(
                new MouseEventArgs(Mouse.PrimaryDevice, 0)
                {
                    RoutedEvent = Mouse.LostMouseCaptureEvent,
                    Source = canvas,
                }
            );
            var frame = new DispatcherFrame();
            canvas.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
        }

        [Fact]
        public void ADragThatLosesTheMouse_IsDroppedThoughTheButtonIsStillDown()
        {
            OnCanvas(
                (model, canvas, bottom, column) =>
                {
                    (Point from, Point to) = Grab(model, canvas, bottom);
                    canvas.LeftButtonHeld = () => true;
                    Press(canvas, from);
                    Move(canvas, to);

                    // Alt+Tab with the button down: its release goes to the other program.
                    LoseCapture(canvas);

                    Assert.False(canvas.IsDraggingSelection);
                    Press(canvas, to);
                    Release(canvas, to);
                    Near(0, 0, Line(model, bottom), canvas);
                    Assert.False(model.Document.CanUndo);
                }
            );
        }

        [Fact]
        public void APanOfTheMiddleButtonInADrag_KeepsTheMouse_AndTheDragGoesOn()
        {
            OnCanvas(
                (model, canvas, bottom, column) =>
                {
                    (Point from, Point to) = Grab(model, canvas, bottom);
                    int letGo = 0;
                    canvas.LetGoOfMouse = () => letGo++;
                    Press(canvas, from);
                    Move(canvas, to);
                    Press(canvas, to, MouseButton.Middle);
                    Release(canvas, to, MouseButton.Middle);

                    Assert.Equal(0, letGo);
                    Assert.True(canvas.IsDraggingSelection);
                    Release(canvas, to);
                    Near(400, 800, Line(model, bottom), canvas);
                }
            );
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void WhatIsSelectedOtherwiseWhileItIsDragged_IsNotMoved(bool right)
        {
            OnCanvas(
                (model, canvas, bottom, column) =>
                {
                    ContextMenu menu = null;
                    canvas.OpenDragMenu = m => menu = m;
                    MouseButton button = right ? MouseButton.Right : MouseButton.Left;
                    (Point from, Point to) = Grab(model, canvas, bottom);
                    Press(canvas, from, button);
                    Move(canvas, to);

                    // Remote, or a key, selects something else while the objects are held.
                    model.Document.Selection.Set(new[] { column });

                    Assert.False(canvas.IsDraggingSelection);
                    Release(canvas, to, button);
                    Assert.Null(menu);
                    Assert.False(model.Document.CanUndo);
                }
            );
        }

        [Fact]
        public void ACommandStartedWhileObjectsAreDragged_DropsTheDrag()
        {
            OnCanvas(
                (model, canvas, bottom, column) =>
                {
                    (Point from, Point to) = Grab(model, canvas, bottom);
                    Press(canvas, from);
                    Move(canvas, to);

                    model.Execute("LINE");

                    Assert.False(canvas.IsDraggingSelection);
                    model.Escape();
                    Release(canvas, to);
                    Near(0, 0, Line(model, bottom), canvas);
                }
            );
        }

        [Theory]
        [InlineData(MouseButton.Left, MouseButton.Right)]
        [InlineData(MouseButton.Right, MouseButton.Left)]
        public void ASecondButtonPressedBeforeTheDragDistance_LeavesNoDrag(MouseButton first, MouseButton second)
        {
            OnCanvas(
                (model, canvas, bottom, column) =>
                {
                    ContextMenu menu = null;
                    canvas.OpenDragMenu = m => menu = m;
                    (Point from, Point to) = Grab(model, canvas, bottom);

                    Press(canvas, from, first);
                    Press(canvas, from, second);
                    Move(canvas, to);
                    Assert.False(canvas.IsDraggingSelection);
                    Release(canvas, to, first);
                    Release(canvas, to, second);

                    Assert.Null(menu);
                    Assert.False(model.Document.CanUndo);
                }
            );
        }

        [Fact]
        public void LetGoOverWhatCoversTheDrawing_MovesNothing()
        {
            OnCanvas(
                (model, canvas, bottom, column) =>
                {
                    (Point from, Point to) = Grab(model, canvas, bottom);
                    canvas.CoveredAt = p => p == to;

                    CanvasMouseTests.Drag(canvas, from, to);

                    Assert.False(canvas.IsDraggingSelection);
                    Assert.False(model.Document.CanUndo);
                }
            );
        }

        [Fact]
        public void ARightDragFromOutsideTheFrameEntered_TakesNothing()
        {
            DxfLine far = null;
            CanvasViewportDoubleClickTests.OnLayout(
                (db, viewport) =>
                {
                    far = new DxfLine(new GeoPoint3(-20000, 1000, 0), new GeoPoint3(20000, 1000, 0))
                    {
                        Layer = "WALLS",
                    };
                    db.ModelSpace.AppendEntity(far);
                },
                (model, canvas, viewport) =>
                {
                    model.ZoomExtents();
                    CanvasViewportDoubleClickTests.DoubleClick(canvas, At(canvas, 150, 120));
                    Assert.Equal(viewport, canvas.ThroughHandle);
                    model.Document.Selection.Set(new[] { far.Handle });
                    var through = (CadView)
                        typeof(CadCanvas)
                            .GetProperty("WorkView", BindingFlags.Instance | BindingFlags.NonPublic)
                            .GetValue(canvas);
                    double y = GripShapes.ToScreen(through, new GeoPoint2(0, 1000), canvas.PixelScale).Y;

                    // On the paper left of the frame (50 to 250), where the line would be if the frame did not cut it off.
                    var from = new Point(At(canvas, 30, 100).X, y);
                    object picked = typeof(CadCanvas)
                        .GetMethod("SelectedAt", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(canvas, new object[] { from });
                    Assert.True((bool)picked, "the pick finds the line outside the frame");
                    ContextMenu menu = null;
                    canvas.OpenDragMenu = m => menu = m;
                    Press(canvas, from, MouseButton.Right);
                    var held = typeof(CadCanvas).GetField("_drag", BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert.Null(held.GetValue(canvas));
                    Move(canvas, new Point(from.X, y - 60));
                    Release(canvas, new Point(from.X, y - 60), MouseButton.Right);

                    Assert.Null(menu);
                    Assert.False(canvas.IsDraggingSelection);
                }
            );
        }
    }
}
