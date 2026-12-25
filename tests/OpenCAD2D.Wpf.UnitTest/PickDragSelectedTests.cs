using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A press on an object selected, dragged: it drags that object, as AutoCAD 2021's documentation says, and starts
    /// neither a lasso nor a box, whatever PICKAUTO's 2 says of objects not selected.
    /// </summary>
    public class PickDragSelectedTests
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

        private static void Drag(CadCanvas canvas, params (double X, double Y)[] points)
        {
            Point At((double X, double Y) p) => CanvasMouseTests.At(canvas, p.X, p.Y);
            CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, At(points[0]));
            CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, At(points[0]));

            for (int i = 1; i < points.Length; i++)
            {
                CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, At(points[i]));
            }

            CanvasMouseTests.Mouse(canvas, UIElement.MouseUpEvent, At(points[points.Length - 1]));
        }

        // From the column's circle round the whole room, counter-clockwise: a crossing lasso, or the box to the far corner.
        private static (double, double)[] Round(bool lasso) =>
            lasso
                ? new (double, double)[]
                {
                    (1900, 1500),
                    (-500, 1500),
                    (-500, -500),
                    (4500, -500),
                    (4500, 3500),
                    (-500, 3500),
                }
                : new (double, double)[] { (1900, 1500), (-500, -500) };

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ADragFromASelectedObject_DrawsNoLassoOrBox_AndFromOneNotSelectedDoes(bool lasso)
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    canvas.LassoSelection = lasso;
                    canvas.DragEndsBox = true;
                    canvas.DragOnObject = true;

                    // Not selected: PICKAUTO's 2 makes the lasso or the box, which takes more than the column.
                    Drag(canvas, Round(lasso));
                    Assert.True(model.Document.Selection.Handles.Count() > 1);

                    model.ClearSelection();
                    model.Document.Selection.Set(new[] { column });
                    Drag(canvas, Round(lasso));

                    Assert.Equal(new[] { column }, model.Document.Selection.Handles);
                }
            );
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ADragFromASelectedObject_WithShiftHeld_DrawsTheLassoOrBoxThatTakesAway(bool lasso)
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    canvas.LassoSelection = lasso;
                    canvas.DragEndsBox = true;
                    canvas.DragOnObject = true;
                    Drag(canvas, Round(lasso));
                    int all = model.Document.Selection.Handles.Count();
                    Assert.Contains(column, model.Document.Selection.Handles);
                    canvas.KeysHeld = () => System.Windows.Input.ModifierKeys.Shift;

                    Drag(canvas, Round(lasso));

                    // More than the object pressed on, which a Shift+click alone would take out.
                    Assert.True(model.Document.Selection.Handles.Count() < all - 1);
                }
            );
        }

        [Fact]
        public void ADragFromASelectedObject_IsHandedOutAsADragOfIt_WhereSomeoneTakesIt()
        {
            OnCanvas(
                (model, canvas, column) =>
                {
                    var dragged = new List<string>();
                    canvas.ObjectDragWanted = () => true;
                    canvas.ObjectsDragged += (s, e) => dragged.AddRange(e.Handles);
                    canvas.DragEndsBox = true;
                    model.Document.Selection.Set(new[] { column });

                    Drag(canvas, Round(true));

                    Assert.Equal(new[] { column }, dragged);
                }
            );
        }
    }
}
