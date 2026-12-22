using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.CanvasMouseTests;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Real-time pan and zoom on the paper of a layout and through its viewport, offscreen on an STA thread: through an unlocked
    /// viewport the drag zooms its view about the middle of its frame on the canvas, as it pans it; where its display is locked
    /// the paper is zoomed. The room's viewport is 200 by 150 about (150, 100) on the sheet, showing the room at 1:20 about
    /// (2 000, 1 500).
    /// </summary>
    public class RealtimePanZoomViewportTests
    {
        private const int Width = 800;
        private const int Height = 600;

        private static void OnLayout(Action<MainViewModel, CadCanvas, string> test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    using (var folder = new TestFolder())
                    {
                        var model = new MainViewModel();
                        model.Open(
                            folder.Write("room.dxf", TestFiles.RoomWithViewport(folder, out _, out string viewport))
                        );
                        model.SelectSpace(model.Document.Spaces.Single(s => s.Name == "Layout1"));
                        var canvas = new CadCanvas
                        {
                            Document = model.Document,
                            Space = model.Space,
                            View = model.View,
                            Session = model.Session,
                            Snap = model.Snap,
                        };
                        canvas.PixelSizeChanged += (s, e) => model.SetCanvasSize(canvas.PixelWidth, canvas.PixelHeight);
                        canvas.Measure(new Size(Width, Height));
                        canvas.Arrange(new Rect(0, 0, Width, Height));
                        canvas.RenderNow();
                        model.Toggles.Single(t => t.Name == "OSNAP").IsOn = false;
                        test(model, canvas, viewport);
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

        private static DxfViewport Frame(MainViewModel model, string handle) =>
            (DxfViewport)model.Document.FindEntity(handle);

        /// <summary>Drags up by half the height of the frame on the canvas, from its middle: the scale doubles.</summary>
        private static void DragUpHalfTheFrame(CadCanvas canvas)
        {
            Point middle = At(canvas, 150, 100);
            Point top = At(canvas, 150, 100 + 75);
            Drag(canvas, middle, top);
        }

        [Fact]
        public void RealtimeZoomThroughAnUnlockedViewport_ZoomsItsViewAboutTheMiddleOfItsFrame()
        {
            OnLayout(
                (model, canvas, viewport) =>
                {
                    model.Document.EnterViewport(viewport);
                    canvas.RenderNow();
                    model.StartCommand("ZOOM");
                    model.Enter();
                    Assert.Equal(CadRealtimeMode.Zoom, model.Session.Prompt.Realtime);

                    DragUpHalfTheFrame(canvas);
                    canvas.RenderNow();

                    // The frame's middle is not the window's; the view keeps its centre, the scale doubles.
                    Assert.Equal(1500.0, Frame(model, viewport).ViewHeight, 6);
                    Assert.Equal(2000.0, Frame(model, viewport).ViewCenter.X, 6);
                    Assert.Equal(1500.0, Frame(model, viewport).ViewCenter.Y, 6);
                    Assert.True(model.IsCommandRunning);
                }
            );
        }

        [Fact]
        public void RealtimeZoomThroughATwistedViewport_ZoomsItsViewAboutTheMiddleOfItsFrameToo()
        {
            OnLayout(
                (model, canvas, viewport) =>
                {
                    DxfViewport frame = Frame(model, viewport);
                    frame.TwistAngle = Math.PI / 2.0;
                    model.Document.Regen();
                    model.Document.EnterViewport(viewport);
                    canvas.RenderNow();
                    model.StartCommand("ZOOM");
                    model.Enter();

                    DragUpHalfTheFrame(canvas);
                    canvas.RenderNow();

                    Assert.Equal(1500.0, Frame(model, viewport).ViewHeight, 6);
                    Assert.Equal(2000.0, Frame(model, viewport).ViewCenter.X, 6);
                    Assert.Equal(1500.0, Frame(model, viewport).ViewCenter.Y, 6);
                }
            );
        }

        [Fact]
        public void RealtimePanThroughAnUnlockedViewport_MovesItsView_ThePaperStays()
        {
            OnLayout(
                (model, canvas, viewport) =>
                {
                    model.Document.EnterViewport(viewport);
                    canvas.RenderNow();
                    double paper = canvas.View.CenterX;
                    model.StartCommand("PAN");

                    Drag(canvas, At(canvas, 150, 100), At(canvas, 170, 100));
                    canvas.RenderNow();

                    Assert.NotEqual(2000.0, Frame(model, viewport).ViewCenter.X, 6);
                    Assert.Equal(paper, canvas.View.CenterX, 9);
                    Assert.True(model.IsCommandRunning);
                }
            );
        }

        [Fact]
        public void RealtimeZoomOnALockedViewport_ZoomsThePaper_TheViewportsViewStays()
        {
            OnLayout(
                (model, canvas, viewport) =>
                {
                    Frame(model, viewport).Locked = true;
                    model.Document.EnterViewport(viewport);
                    double paperZoom = canvas.View.PixelsPerUnit;
                    model.StartCommand("ZOOM");
                    model.Enter();

                    Drag(canvas, new Point(400, 300), new Point(400, 0));
                    canvas.RenderNow();

                    Assert.Equal(paperZoom * 2.0, canvas.View.PixelsPerUnit, 6);
                    Assert.Equal(3000.0, Frame(model, viewport).ViewHeight, 9);
                }
            );
        }
    }
}
