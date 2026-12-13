using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Frame timing for selection preview during a box drag over 10 000 lines on an 800 by 600 canvas.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class SelectionPreviewSpeedTests
    {
        private const int Width = 800;
        private const int Height = 600;
        private readonly ITestOutputHelper _output;

        /// <summary>Initializes the timing tests with xUnit output.</summary>
        public SelectionPreviewSpeedTests(ITestOutputHelper output) => _output = output;

        private static CadDocument MakeTenThousandLines()
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < 10_000; i++)
            {
                double x = (i % 100) * 10.0;
                double y = (i / 100) * 10.0;
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 8.0, y, 0)));
            }

            return CadDocument.From(db, "sel-preview-10k.dxf");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void BoxDragFrame_OverTenThousandLines_StaysWithinFrameBudget()
        {
            CadDocument document = MakeTenThousandLines();
            document.GetDisplay(document.ModelSpace);
            document.GetPickIndex(document.ModelSpace);

            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var view = new CadView(Width, Height);
                    view.ZoomTo(document.GetDisplay(document.ModelSpace).Bounds);
                    var canvas = new CadCanvas
                    {
                        Document = document,
                        Space = document.ModelSpace,
                        View = view,
                        SelectByDragging = true,
                    };

                    try
                    {
                        canvas.Measure(new Size(Width, Height));
                        canvas.Arrange(new Rect(0, 0, Width, Height));
                        canvas.RenderNow();

                        Point start = new Point(50, 50);
                        Point mid = new Point(400, 350);
                        Point end = new Point(750, 550);
                        var target = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);

                        // Press to start a drag box and warm up one frame.
                        CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, start);
                        CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, start);
                        CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, mid);
                        canvas.RenderNow();
                        target.Render(canvas);

                        var runs = new List<double>();
                        TimeSpan best = SpeedGuard.AssertWithin(
                            0.15,
                            () =>
                            {
                                var sw = Stopwatch.StartNew();
                                CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, end);
                                canvas.RenderNow();
                                target.Render(canvas);
                                sw.Stop();
                                runs.Add(sw.Elapsed.TotalMilliseconds);
                            },
                            attempts: 5
                        );

                        Assert.Equal(CadCanvas.PreviewLimit, canvas.Options.Preview.Count);

                        _output.WriteLine(
                            "10k lines box drag frame (Preview="
                                + canvas.Options.Preview.Count
                                + "): best="
                                + best.TotalMilliseconds.ToString("F2", CultureInfo.InvariantCulture)
                                + " ms (runs: "
                                + string.Join(
                                    ", ",
                                    runs.ConvertAll(r => r.ToString("F2", CultureInfo.InvariantCulture) + " ms")
                                )
                                + ")"
                        );
                    }
                    finally
                    {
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
    }
}
