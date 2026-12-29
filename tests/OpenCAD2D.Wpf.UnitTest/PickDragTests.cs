using System;
using System.Threading;
using System.Windows;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// PICKDRAG and PICKAUTO's 2 on the canvas, as AutoCAD 2021: with PICKDRAG 2 and no lasso a box dragged is made as the
    /// button is let go; with PICKDRAG 1 a click on nothing starts no box; PICKAUTO's 2 starts a box or a lasso on an object
    /// with PICKDRAG 2 as with PICKDRAG 1.
    /// </summary>
    public class PickDragTests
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

        // A press at the first place, moves through the others and a release at the last, held past AutoCAD's half second: with
        // PICKDRAG 2 a press on nothing let go sooner is the first click of a box (AutoCAD 2021, measured for C66).
        private static void Drag(CadCanvas canvas, params (double X, double Y)[] points)
        {
            Point At((double X, double Y) p) => CanvasMouseTests.At(canvas, p.X, p.Y);
            CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, At(points[0]));
            CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, At(points[0]));

            for (int i = 1; i < points.Length; i++)
            {
                CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, At(points[i]), time: 600);
            }

            CanvasMouseTests.Mouse(canvas, UIElement.MouseUpEvent, At(points[points.Length - 1]), time: 700);
        }

        [Fact]
        public void WithPickDragTwoAndNoLasso_ABoxDraggedIsMadeAsTheButtonIsLetGo()
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    canvas.LassoSelection = false;
                    canvas.DragEndsBox = true;

                    Drag(canvas, (1700, 1700), (2300, 1300));
                    Assert.Equal(new[] { column }, model.Document.Selection.Handles);

                    // Two clicks make one too.
                    model.ClearSelection();
                    Drag(canvas, (1700, 1700));
                    Drag(canvas, (2300, 1300));
                    Assert.Equal(new[] { column }, model.Document.Selection.Handles);
                }
            );
        }

        [Fact]
        public void WithPickDragOne_AClickOnNothingStartsNoBox()
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    canvas.SelectByDragging = true;

                    Drag(canvas, (1700, 1700));
                    Drag(canvas, (2300, 1300));
                    Assert.Empty(model.Document.Selection.Handles);

                    Drag(canvas, (1700, 1700), (2300, 1300));
                    Assert.Equal(new[] { column }, model.Document.Selection.Handles);
                }
            );
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void PickAutoTwo_StartsABoxOrALassoOnAnObjectWithPickDragTwo(bool lasso)
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    canvas.LassoSelection = lasso;
                    canvas.DragEndsBox = true;

                    // Pressed on the column's circle and dragged round it, clockwise: a window.
                    var round = lasso
                        ? new (double, double)[]
                        {
                            (1900, 1500),
                            (1700, 1700),
                            (2300, 1700),
                            (2300, 1300),
                            (1700, 1300),
                        }
                        : new (double, double)[] { (1900, 1500), (1900, 1500), (2300, 1300) };

                    canvas.DragOnObject = false;
                    Drag(canvas, round);
                    Assert.Equal(new[] { column }, model.Document.Selection.Handles);

                    // With PICKAUTO's 2 off the object pressed is the one picked; with it on the drag makes the window, which
                    // takes nothing when it holds the column only in part.
                    model.ClearSelection();
                    canvas.DragOnObject = true;
                    var half = lasso
                        ? new (double, double)[]
                        {
                            (1900, 1500),
                            (1700, 1700),
                            (1950, 1700),
                            (1950, 1300),
                            (1700, 1300),
                        }
                        : new (double, double)[] { (1900, 1500), (1950, 1300) };
                    Drag(canvas, half);
                    Assert.Empty(model.Document.Selection.Handles);
                }
            );
        }
    }
}
