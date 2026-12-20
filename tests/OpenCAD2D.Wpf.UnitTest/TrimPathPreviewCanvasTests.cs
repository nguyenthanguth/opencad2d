using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A press and drag on nothing at TRIM in Quick mode draws the pieces the path crosses faded while it is dragged, as the
    /// fence it becomes will cut them, and the canvas gives the preview the path so far; Shift held at the drag does not turn
    /// it into EXTEND's, as the fence takes no Shift.
    /// </summary>
    public class TrimPathPreviewCanvasTests
    {
        private const int Width = 800;
        private const int Height = 600;

        private static DxfLine Line(double x1, double y1, double x2, double y2) =>
            new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));

        /// <summary>A pair of walls 10 apart (y = 0 and y = 10) crossed by two lines 40 apart (x = 20 and x = 60).</summary>
        private static DxfDatabase WallPair()
        {
            var database = new DxfDatabase("AC1027");

            foreach (
                DxfLine line in new[]
                {
                    Line(-50, 0, 100, 0),
                    Line(-50, 10, 100, 10),
                    Line(20, -20, 20, 30),
                    Line(60, -20, 60, 30),
                }
            )
            {
                database.ModelSpace.AppendEntity(line);
            }

            return database;
        }

        [Fact]
        public void WhileAPathIsDragged_TheCanvasGivesThePreviewThePath_AndTheTwoPiecesItCrossesAreDrawnFaded()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                using (var folder = new TestFolder())
                {
                    var model = new MainViewModel { SettingsPath = Path.Combine(folder.FullPath, "settings.json") };
                    model.Open(folder.Write("walls.dxf", WallPair()));
                    var shift = ModifierKeys.None;
                    var canvas = new CadCanvas
                    {
                        Document = model.Document,
                        Space = model.Space,
                        View = model.View,
                        Session = model.Session,
                        Snap = model.Snap,
                        KeysHeld = () => shift,
                    };

                    try
                    {
                        canvas.PixelSizeChanged += (s, e) => model.SetCanvasSize(canvas.PixelWidth, canvas.PixelHeight);
                        canvas.Measure(new Size(Width, Height));
                        canvas.Arrange(new Rect(0, 0, Width, Height));
                        canvas.RenderNow();
                        model.Session.Feed("TRIM");
                        CadPreview preview = model.Session.Prompt.Preview;
                        Assert.True(preview != null, "the prompt of TRIM: " + model.Session.PromptText);
                        Assert.Null(preview.Dragged);

                        var target = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
                        Point from = CanvasMouseTests.At(canvas, 5, 5);
                        CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, from);
                        CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, from);
                        CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, CanvasMouseTests.At(canvas, 20, 6));
                        CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, CanvasMouseTests.At(canvas, 40, 3));
                        CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, CanvasMouseTests.At(canvas, 70, 5));
                        shift = ModifierKeys.Shift;
                        canvas.RenderNow();
                        canvas.UpdateLayout();
                        target.Render(canvas);

                        // The path so far reaches the preview, and with it the pieces of the two lines between the walls.
                        Assert.True(preview.Dragged != null, "the path reached the preview");
                        Assert.True(preview.Dragged.Count >= 3);
                        Assert.False(preview.Shift);
                        Assert.True(preview.Fades);
                        Assert.Equal(2, preview.Items(new GeoPoint2(70, 5)).Count);

                        CanvasMouseTests.Mouse(canvas, UIElement.MouseUpEvent, CanvasMouseTests.At(canvas, 70, 5));
                        Assert.Equal(
                            2,
                            model
                                .Document.ModelSpace.Block.OfType<DxfLine>()
                                .Count(l => Math.Abs(l.StartPoint.X - 20) < 1E-6 && Math.Abs(l.EndPoint.X - 20) < 1E-6)
                        );
                    }
                    finally
                    {
                        canvas.Dispose();
                    }
                }
            });
        }
    }
}
