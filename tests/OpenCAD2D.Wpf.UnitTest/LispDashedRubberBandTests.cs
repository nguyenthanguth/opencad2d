using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Row 18 of audit66: <c>(initget 32)</c> requests a dashed rubber-band line or box for <c>getpoint</c>,
    /// <c>getcorner</c>, <c>getdist</c>, <c>getangle</c> and <c>getorient</c>. Window-free canvas render tests.
    /// </summary>
    public sealed class LispDashedRubberBandTests
    {
        private const int Width = 800;
        private const int Height = 600;

        private static void OnCanvas(Action<MainViewModel, CadCanvas> test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    using (var folder = new TestFolder())
                    {
                        var model = new MainViewModel();
                        Assert.True(model.Open(folder.Write("room.dxf", TestFiles.Room(out _, out _))));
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
                        test(model, canvas);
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

        private static int[] Picture(CadCanvas canvas)
        {
            canvas.RenderNow();
            canvas.UpdateLayout();
            var bitmap = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(canvas);
            var pixels = new int[Width * Height];
            bitmap.CopyPixels(pixels, Width * 4, 0);
            return pixels.Select(p => p & 0xFFFFFF).ToArray();
        }

        private static int At(int[] pixels, int x, int y) => pixels[y * Width + x];

        private static int[] HorizontalSpan(int[] pixels, double ax, double bx, double y)
        {
            int x0 = (int)Math.Round(Math.Min(ax, bx)) + 8;
            int x1 = (int)Math.Round(Math.Max(ax, bx)) - 8;
            int row = (int)Math.Round(y);
            return Enumerable.Range(x0, Math.Max(1, x1 - x0)).Select(x => At(pixels, x, row)).ToArray();
        }

        [Fact]
        public void Row18_InitgetBit32OnGetpoint_DrawsDistinctDashedRubberBandFromPlainGetpoint()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    model.SnapModes = CadSnapModes.None;
                    canvas.View.DrawingToPixel(500, 1500, out double ax, out double ay);
                    canvas.View.DrawingToPixel(1500, 1500, out double bx, out double by);

                    model.Execute("(getpoint '(500 1500) \"P: \")");
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(bx, by));
                    int[] plainPixels = Picture(canvas);
                    int[] plainSpan = HorizontalSpan(plainPixels, ax, bx, ay);
                    model.Escape();

                    model.Execute("(progn (initget 32) (getpoint '(500 1500) \"P: \"))");
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(bx, by));
                    int[] dashedPixels = Picture(canvas);
                    int[] dashedSpan = HorizontalSpan(dashedPixels, ax, bx, ay);
                    model.Escape();

                    // Both draw the rubber band, and bit 32 uses a distinct shorter dash cadence from the default band.
                    Assert.True(dashedSpan.Distinct().Count() >= 2, "Expected dashed band pixels on the line.");
                    Assert.NotEqual(plainSpan, dashedSpan);
                }
            );
        }

        [Fact]
        public void Row18_InitgetBit32OnGetcorner_DrawsDashedRectangleBoxEvenWithoutWordCornerInPrompt()
        {
            OnCanvas(
                (model, canvas) =>
                {
                    model.SnapModes = CadSnapModes.None;
                    canvas.View.DrawingToPixel(500, 2500, out double ax, out double ay);
                    canvas.View.DrawingToPixel(1500, 500, out double bx, out double by);

                    model.Execute("(progn (initget 32) (getcorner '(500 2500) \"Other: \"))");
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(bx, by));
                    int[] pixels = Picture(canvas);
                    model.Escape();

                    // A getcorner prompt draws a rectangle (no diagonal line) with dashed edges.
                    int[] diagonal = Enumerable
                        .Range(15, 70)
                        .Select(i => i / 100.0)
                        .Select(t =>
                            At(pixels, (int)Math.Round(ax + t * (bx - ax)), (int)Math.Round(ay + t * (by - ay)))
                        )
                        .ToArray();
                    Assert.Single(diagonal.Distinct());
                    int inside = diagonal[0];
                    int[] topEdge = HorizontalSpan(pixels, ax, bx, ay);
                    Assert.Contains(topEdge, p => p != inside);
                    Assert.Contains(topEdge, p => p == inside);
                }
            );
        }
    }
}
