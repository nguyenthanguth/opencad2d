using System;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The grips of an xline stand 60 pixels from its base point as the canvas shows it, whatever the zoom, so that the one
    /// that turns it can be picked at any zoom; and where several grips are under the cursor the nearest is the one picked.
    /// </summary>
    public sealed class GripViewDistanceCanvasTests
    {
        private const int Width = 800;
        private const int Height = 600;

        private static void OnSta(Action test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    test();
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

        /// <summary>A canvas of 800 by 600 over a drawing of one entity, selected, showing the box given.</summary>
        private static void OnCanvas(DxfEntity entity, DisplayBox shown, Action<MainViewModel, CadCanvas> test) =>
            OnSta(() =>
            {
                var database = new DxfDatabase("AC1027");
                database.ModelSpace.AppendEntity(entity);
                var model = new MainViewModel();
                model.OpenDocument(CadDocument.From(database, "grips.dxf"), "grips.dxf");
                model.Document.Selection.Set(new[] { entity.Handle });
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
                canvas.View.ZoomTo(shown);
                canvas.RenderNow();
                test(model, canvas);
                canvas.Dispose();
            });

        /// <summary>Presses and lets go at a point of the canvas, as a click does.</summary>
        private static void Click(CadCanvas canvas, Point at)
        {
            CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, at);
            CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, at);
            CanvasMouseTests.Mouse(canvas, UIElement.MouseUpEvent, at);
        }

        [Theory]
        [InlineData(-20.0, 120.0)]
        [InlineData(-20000.0, 120000.0)]
        [InlineData(-0.2, 1.2)]
        public void TheGripThatTurnsAnXline_IsSixtyPixelsFromItsBasePoint_AtAnyZoom_AndAClickOnItPicksIt(
            double from,
            double to
        )
        {
            var xline = new DxfXline { BasePoint = new GeoPoint3(0, 0, 0), UnitDir = new GeoVector3(1, 0, 0) };
            OnCanvas(xline, new DisplayBox(from, from, to, to), (model, canvas) =>
            {
                Point root = CanvasMouseTests.At(canvas, 0, 0);
                double unit = 1.0 / canvas.View.PixelsPerUnit;
                Point turner = new Point(root.X + 60.0, root.Y);

                // A click on the grip 60 pixels along the line: its grip edit starts there, not at the base point.
                Click(canvas, turner);
                Assert.True(model.Session.IsGripEditing);
                GeoPoint2 base1 = model.Session.Prompt.BasePoint.Value;
                Assert.Equal(60.0 * unit, base1.X, 6);
                Assert.Equal(0.0, base1.Y, 6);
            });
        }

        [Fact]
        public void WhereSeveralGripsAreUnderTheCursor_TheNearestIsPicked()
        {
            // A line 1 long shown at 5.7 pixels to the unit: its two ends and its middle are within one grip's square of the
            // cursor 0.4 from the start, the middle (0.5) the nearest.
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0));
            OnCanvas(line, new DisplayBox(-20, -20, 120, 120), (model, canvas) =>
            {
                Click(canvas, CanvasMouseTests.At(canvas, 0.4, 0));
                Assert.True(model.Session.IsGripEditing);
                Assert.Equal(0.5, model.Session.Prompt.BasePoint.Value.X, 6);
            });
        }
    }
}
