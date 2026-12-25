using System;
using System.Linq;
using System.Threading;
using System.Windows;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Space while a lasso is drawn turns it to the next of Window, Crossing and Fence, as AutoCAD 2021 does, the command
    /// line saying "Fence Lasso  Press Spacebar to cycle options"; a fence is the line drawn, not closed back.
    /// </summary>
    public class LassoCycleTests
    {
        private static void OnCanvas(Action<MainViewModel, CadCanvas, string> test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    using (var folder = new TestFolder())
                    {
                        var model = new MainViewModel();
                        Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out _, out string column))));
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
                        test(model, canvas, column);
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

        private static void Draw(CadCanvas canvas, int spaces, params (double X, double Y)[] points)
        {
            Point At((double X, double Y) p) => CanvasMouseTests.At(canvas, p.X, p.Y);
            CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, At(points[0]));
            CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, At(points[0]));

            foreach ((double X, double Y) point in points.Skip(1))
            {
                CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, At(point));
            }

            for (int i = 0; i < spaces; i++)
            {
                Assert.True(canvas.CycleLasso());
            }

            CanvasMouseTests.Mouse(canvas, UIElement.MouseUpEvent, At(points[points.Length - 1]));
        }

        [Fact]
        public void SpaceTurnsAWindowLassoIntoACrossingAndThenAFence()
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    // Clockwise over the column's right half: a window takes nothing, a crossing takes the column.
                    var half = new (double, double)[] { (2050, 1700), (2300, 1700), (2300, 1300), (2050, 1300) };

                    Draw(canvas, 0, half);
                    Assert.Empty(model.Document.Selection.Handles);

                    Draw(canvas, 1, half);
                    Assert.Equal(new[] { column }, model.Document.Selection.Handles);
                    Assert.Contains("Crossing Lasso  Press Spacebar to cycle options", model.Session.History);

                    // A fence is the line drawn: round the column without touching it, it takes nothing.
                    model.ClearSelection();
                    Draw(canvas, 2, (1700, 1700), (2300, 1700), (2300, 1300), (1700, 1300));
                    Assert.Empty(model.Document.Selection.Handles);
                    Assert.Contains("Fence Lasso  Press Spacebar to cycle options", model.Session.History);

                    // Drawn through it, it takes it: counter-clockwise, a crossing, one Space from the fence.
                    Draw(canvas, 1, (2000, 1700), (2000, 1300), (2300, 1300), (2300, 1400));
                    Assert.Equal(new[] { column }, model.Document.Selection.Handles);

                    // No lasso drawn: Space is not the canvas's.
                    Assert.False(canvas.CycleLasso());
                }
            );
        }
    }
}
