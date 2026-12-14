using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.CanvasMouseTests;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Real-time pan and zoom on the canvas, offscreen on an STA thread: PAN, the ribbon's Pan, the Default menu's Pan and
    /// Zoom, and ZOOM's Enter ask "Press ESC or ENTER to exit, or right-click to display shortcut menu."; the left button
    /// held and dragged moves the view, again and again, until Esc, Enter or Space; the right-click menu is AutoCAD's without
    /// 3D Orbit; the whole session is one view change for ZOOM Previous and U; the middle button pans as before.
    /// </summary>
    public class RealtimePanZoomCanvasTests
    {
        private const int Width = 800;
        private const int Height = 600;
        private const string RealtimeText = "Press ESC or ENTER to exit, or right-click to display shortcut menu.";

        private static void OnCanvas(Action<MainViewModel, CadCanvas> test) =>
            PythonWindowKit.OnWindowThread(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    model.Open(folder.Write("room.dxf", TestFiles.Room(out _, out _)));
                    var canvas = new CadCanvas
                    {
                        Document = model.Document,
                        Space = model.Space,
                        View = model.View,
                        Session = model.Session,
                        Snap = model.Snap,
                        KeysHeld = () => ModifierKeys.None,
                    };

                    try
                    {
                        canvas.PixelSizeChanged += (s, e) => model.SetCanvasSize(canvas.PixelWidth, canvas.PixelHeight);
                        canvas.Measure(new Size(Width, Height));
                        canvas.Arrange(new Rect(0, 0, Width, Height));
                        canvas.RenderNow();
                        model.Toggles.Single(t => t.Name == "OSNAP").IsOn = false;
                        test(model, canvas);
                    }
                    finally
                    {
                        canvas.Dispose();
                    }
                }
            });

        private static string[] Headers(MainViewModel model) =>
            model.CanvasMenu().Select(i => i.IsSeparator ? "-" : i.Header).ToArray();

        private static CadMenuItemViewModel Item(MainViewModel model, string header) =>
            model.CanvasMenu().Single(i => i.Header == header);

        [Fact]
        public void PanTyped_ShowsTheRealtimePrompt_AndTheHandCursor()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    model.StartCommand("PAN");

                    Assert.Equal(RealtimeText, model.Prompt);
                    Assert.Equal(CadRealtimeMode.Pan, model.Session.Prompt.Realtime);
                    Assert.Same(Cursors.Hand, canvas.Cursor);
                    Assert.False(model.IsDynamicInputShown);
                }
            );
        }

        [Fact]
        public void TheLeftButtonDragged_MovesTheViewByTheDrag_AndAgainAfterLettingGo()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    CadView view = canvas.View;
                    model.StartCommand("PAN");
                    double scale = canvas.PixelScale;
                    view.ScreenToDrawing(300 * scale, 200 * scale, out double x0, out double y0);
                    double before = view.CenterX;

                    Drag(canvas, new Point(300, 200), new Point(350, 230));

                    // The point that was under the cursor is under it still: the view followed the hand.
                    view.ScreenToDrawing(350 * scale, 230 * scale, out double x1, out double y1);
                    Assert.Equal(x0, x1, 6);
                    Assert.Equal(y0, y1, 6);
                    Assert.NotEqual(before, view.CenterX, 6);
                    Assert.True(model.IsCommandRunning);
                    Assert.Equal(RealtimeText, model.Prompt);

                    Drag(canvas, new Point(350, 230), new Point(320, 260));

                    view.ScreenToDrawing(320 * scale, 260 * scale, out double x2, out double y2);
                    Assert.Equal(x0, x2, 6);
                    Assert.Equal(y0, y2, 6);
                    Assert.True(model.IsCommandRunning);
                }
            );
        }

        [Fact]
        public void EnterEscAndSpace_EndTheSession_AndTheIdleCursorComesBack()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    model.StartCommand("PAN");
                    model.Enter();
                    Assert.False(model.IsCommandRunning);
                    Assert.NotSame(Cursors.Hand, canvas.Cursor);

                    model.StartCommand("PAN");
                    canvas.Cancel();
                    Assert.False(model.IsCommandRunning);
                    Assert.DoesNotContain(model.History, line => line.Contains("*Cancel*"));

                    model.StartCommand("PAN");
                    model.Session.Feed(" ");
                    Assert.False(model.IsCommandRunning);
                }
            );
        }

        [Fact]
        public void EscInTheMiddleOfADrag_EndsTheDragAndTheCommand()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    model.StartCommand("PAN");
                    Mouse(canvas, UIElement.MouseMoveEvent, new Point(300, 200));
                    Mouse(canvas, UIElement.MouseDownEvent, new Point(300, 200));
                    Mouse(canvas, UIElement.MouseMoveEvent, new Point(320, 210));

                    // The window's Esc asks the canvas to stop a gesture first, and the command only where there was none.
                    Assert.False(canvas.CancelGesture());
                    model.Escape();

                    Assert.False(model.IsCommandRunning);
                    double x = canvas.View.CenterX;
                    Mouse(canvas, UIElement.MouseMoveEvent, new Point(360, 210));
                    Assert.Equal(x, canvas.View.CenterX, 9);
                }
            );
        }

        [Fact]
        public void ZoomsEnter_AsksForRealtimeZoom_ADragUpZoomsInAndDownZoomsOut_AboutTheCentre()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    CadView view = canvas.View;
                    model.StartCommand("ZOOM");
                    model.Enter();

                    Assert.Equal(RealtimeText, model.Prompt);
                    Assert.Equal(CadRealtimeMode.Zoom, model.Session.Prompt.Realtime);
                    Assert.Same(CadCursors.Magnifier, canvas.Cursor);

                    double scale = view.PixelsPerUnit;
                    double centreX = view.CenterX;
                    double centreY = view.CenterY;
                    double half = view.Height / 2.0 / canvas.PixelScale;

                    // From the middle of the window to its top doubles the scale; the centre of the view stays.
                    Drag(canvas, new Point(400, half), new Point(400, 0));
                    Assert.Equal(scale * 2.0, view.PixelsPerUnit, 6);
                    Assert.Equal(centreX, view.CenterX, 6);
                    Assert.Equal(centreY, view.CenterY, 6);

                    // And as far down halves it.
                    Drag(canvas, new Point(400, 0), new Point(400, half));
                    Assert.Equal(scale, view.PixelsPerUnit, 6);
                    Assert.True(model.IsCommandRunning);
                }
            );
        }

        [Fact]
        public void TheSession_IsOneViewChange_ForZoomPreviousAndUndo_HoweverManyDragsAndPauses()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    CadView view = canvas.View;
                    double x = view.CenterX;
                    double scale = view.PixelsPerUnit;
                    CadUndoStep start = model.Document.NextUndo;
                    model.StartCommand("PAN");

                    Drag(canvas, new Point(300, 200), new Point(350, 230));
                    canvas.RenderNow();
                    Drag(canvas, new Point(350, 230), new Point(380, 200));
                    canvas.RenderNow();
                    model.Session.Feed("Zoom");
                    Drag(canvas, new Point(400, 100), new Point(400, 50));
                    canvas.RenderNow();
                    double endX = view.CenterX;
                    double endScale = view.PixelsPerUnit;
                    model.Enter();

                    Assert.False(model.IsCommandRunning);
                    Assert.Equal("PAN", model.Document.NextUndo.Name);
                    Assert.Equal(endX, view.CenterX, 9);

                    // One step: U takes the whole session back, and the one after it is what came before.
                    Assert.True(model.Document.Undo());
                    Assert.Equal(x, view.CenterX, 9);
                    Assert.Equal(scale, view.PixelsPerUnit, 9);
                    Assert.Same(start, model.Document.NextUndo);

                    Assert.True(model.Document.Redo());
                    Assert.Equal(endScale, view.PixelsPerUnit, 9);

                    // ZOOM Previous: the view before the session, in one go.
                    model.StartCommand("ZOOM");
                    model.Execute("P");
                    Assert.Equal(x, view.CenterX, 9);
                    Assert.Equal(scale, view.PixelsPerUnit, 9);
                    model.StartCommand("ZOOM");
                    model.Execute("P");
                    Assert.Equal("No previous view saved.", model.Session.History.Last());
                }
            );
        }

        [Fact]
        public void TheMiddleButton_PansInTheSession_AsBefore_AndTheSessionGoesOn()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    CadView view = canvas.View;
                    double x = view.CenterX;
                    model.StartCommand("PAN");

                    Drag(canvas, new Point(100, 100), new Point(150, 130), MouseButton.Middle);

                    Assert.NotEqual(x, view.CenterX, 6);
                    Assert.True(model.IsCommandRunning);
                    Assert.Equal(RealtimeText, model.Prompt);
                }
            );
        }

        [Fact]
        public void TheMenuOfARightClick_IsAutoCADsRealtimeMenu_WithoutThreeDOrbit()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    model.StartCommand("PAN");

                    Assert.Equal(
                        new[] { "Exit", "-", "Pan", "Zoom", "-", "Zoom Window", "Zoom Original", "Zoom Extents" },
                        Headers(model)
                    );
                    Assert.Equal(
                        new[] { 'x', 'P', 'Z', 'W', 'O', 'E' },
                        model.CanvasMenu().Where(i => !i.IsSeparator).Select(i => i.AccessKey).ToArray()
                    );
                    Assert.True(Item(model, "Pan").IsChecked);
                    Assert.False(Item(model, "Zoom").IsChecked);

                    Item(model, "Zoom").Command.Execute(null);

                    Assert.True(model.IsCommandRunning);
                    Assert.Equal(CadRealtimeMode.Zoom, model.Session.Prompt.Realtime);
                    Assert.False(Item(model, "Pan").IsChecked);
                    Assert.True(Item(model, "Zoom").IsChecked);
                    Assert.Same(CadCursors.Magnifier, canvas.Cursor);

                    Item(model, "Pan").Command.Execute(null);

                    Assert.Equal(CadRealtimeMode.Pan, model.Session.Prompt.Realtime);
                    Assert.Same(Cursors.Hand, canvas.Cursor);

                    Item(model, "Exit").Command.Execute(null);

                    Assert.False(model.IsCommandRunning);
                }
            );
        }

        [Fact]
        public void ARightClickInTheSession_ShowsTheMenu_NotEnter()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    int asked = 0;
                    canvas.ShortcutMenuRequested += (s, e) => asked++;
                    model.StartCommand("PAN");

                    Click(canvas, new Point(300, 200), MouseButton.Right);

                    Assert.Equal(1, asked);
                    Assert.True(model.IsCommandRunning);
                }
            );
        }

        [Fact]
        public void ZoomOriginal_PutsTheViewBackAsTheSessionFoundIt_AndTheModeGoesOn()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    CadView view = canvas.View;
                    double x = view.CenterX;
                    double scale = view.PixelsPerUnit;
                    model.StartCommand("PAN");
                    Drag(canvas, new Point(300, 200), new Point(380, 260));
                    canvas.RenderNow();
                    Assert.NotEqual(x, view.CenterX, 6);

                    Item(model, "Zoom Original").Command.Execute(null);

                    Assert.Equal(x, view.CenterX, 6);
                    Assert.Equal(scale, view.PixelsPerUnit, 9);
                    Assert.True(model.IsCommandRunning);
                    Assert.Equal(CadRealtimeMode.Pan, model.Session.Prompt.Realtime);
                }
            );
        }

        [Fact]
        public void ZoomExtentsAndZoomWindow_ActAndReturnToTheModeThatRan()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    CadView view = canvas.View;
                    model.StartCommand("ZOOM");
                    model.Enter();
                    Drag(canvas, new Point(400, 200), new Point(400, 100));
                    double zoomed = view.PixelsPerUnit;

                    Item(model, "Zoom Extents").Command.Execute(null);

                    Assert.NotEqual(zoomed, view.PixelsPerUnit, 6);
                    Assert.True(model.IsCommandRunning);
                    Assert.Equal(CadRealtimeMode.Zoom, model.Session.Prompt.Realtime);

                    double extents = view.PixelsPerUnit;
                    Item(model, "Zoom Window").Command.Execute(null);

                    Assert.Equal(">>Specify first corner:", model.Prompt);

                    view.ScreenToDrawing(200, 150, out double ax, out double ay);
                    view.ScreenToDrawing(400, 300, out double bx, out double by);
                    model.Execute(
                        ax.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                            + ","
                            + ay.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                    );
                    model.Execute(
                        bx.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                            + ","
                            + by.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                    );

                    Assert.True(view.PixelsPerUnit > extents * 1.5);
                    Assert.True(model.IsCommandRunning);
                    Assert.Equal(CadRealtimeMode.Zoom, model.Session.Prompt.Realtime);
                }
            );
        }

        [Fact]
        public void RibbonPan_AndTheDefaultMenusPanAndZoom_AreRealtime()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    model.PanCommand.Execute(null);
                    Assert.Equal(CadRealtimeMode.Pan, model.Session.Prompt.Realtime);
                    model.Enter();

                    Item(model, "Pan").Command.Execute(null);
                    Assert.Equal(CadRealtimeMode.Pan, model.Session.Prompt.Realtime);
                    model.Enter();

                    Item(model, "Zoom").Command.Execute(null);
                    Assert.Equal(CadRealtimeMode.Zoom, model.Session.Prompt.Realtime);
                    Assert.Equal(RealtimeText, model.Prompt);
                }
            );
        }

        [Fact]
        public void AMiddleDoubleClickZoomExtentsInTheSession_IsPartOfTheOneViewChange()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    CadView view = canvas.View;
                    double x = view.CenterX;
                    double scale = view.PixelsPerUnit;
                    CadUndoStep start = model.Document.NextUndo;
                    model.StartCommand("PAN");
                    Drag(canvas, new Point(300, 200), new Point(350, 230));
                    canvas.RenderNow();

                    Mouse(canvas, UIElement.MouseMoveEvent, new Point(100, 100));
                    canvas.Pointer = _ => new Point(100, 100);
                    var args = new MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, MouseButton.Middle)
                    {
                        RoutedEvent = UIElement.MouseDownEvent,
                    };
                    typeof(MouseButtonEventArgs)
                        .GetProperty(nameof(MouseButtonEventArgs.ClickCount))
                        .GetSetMethod(true)
                        .Invoke(args, new object[] { 2 });
                    canvas.RaiseEvent(args);
                    Drag(canvas, new Point(300, 200), new Point(320, 200));
                    canvas.RenderNow();
                    model.Enter();

                    Assert.True(model.Document.Undo());
                    Assert.Equal(x, view.CenterX, 9);
                    Assert.Equal(scale, view.PixelsPerUnit, 9);
                    Assert.Same(start, model.Document.NextUndo);
                }
            );
        }

        [Fact]
        public void TheMiddleButton_DuringALeftDrag_IsLeftAlone_AndTheLeftDragGoesOn()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    CadView view = canvas.View;
                    model.StartCommand("PAN");
                    Mouse(canvas, UIElement.MouseMoveEvent, new Point(300, 200));
                    Mouse(canvas, UIElement.MouseDownEvent, new Point(300, 200));
                    Mouse(canvas, UIElement.MouseDownEvent, new Point(300, 200), MouseButton.Middle);
                    Mouse(canvas, UIElement.MouseUpEvent, new Point(300, 200), MouseButton.Middle);

                    double x = view.CenterX;
                    Mouse(canvas, UIElement.MouseMoveEvent, new Point(340, 200));

                    Assert.NotEqual(x, view.CenterX, 6);

                    Mouse(canvas, UIElement.MouseUpEvent, new Point(340, 200));
                    x = view.CenterX;
                    Mouse(canvas, UIElement.MouseMoveEvent, new Point(380, 200));

                    Assert.Equal(x, view.CenterX, 9);
                }
            );
        }

        [Fact]
        public void OriginalTyped_PutsTheViewBack_AsTheMenuDoes()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    CadView view = canvas.View;
                    double x = view.CenterX;
                    model.StartCommand("PAN");
                    Drag(canvas, new Point(300, 200), new Point(380, 260));

                    model.Execute("Original");

                    Assert.Equal(x, view.CenterX, 6);
                    Assert.True(model.IsCommandRunning);
                }
            );
        }

        [Fact]
        public void TheCanvasGivenAnotherSession_ShowsTheIdleCursorAgain()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    model.StartCommand("PAN");
                    Assert.Same(Cursors.Hand, canvas.Cursor);

                    canvas.Session = null;

                    Assert.NotSame(Cursors.Hand, canvas.Cursor);
                }
            );
        }

        [Fact]
        public void MinusPan_StaysTwoPoints_OnTheCanvas()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    model.StartCommand("-PAN");

                    Assert.Equal("Specify base point or displacement:", model.Prompt);
                    Assert.NotSame(Cursors.Hand, canvas.Cursor);
                }
            );
        }
    }
}
