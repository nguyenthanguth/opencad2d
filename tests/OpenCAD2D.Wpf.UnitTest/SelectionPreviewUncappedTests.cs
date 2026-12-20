using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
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
    /// The window, crossing and lasso preview highlights every object the box would take, as AutoCAD 2021 does, not the first
    /// 2 000 of them by the order of their handles' text; and a box dragged over 300 000 lines costs a frame what the
    /// highlight of 300 000 lines costs and no more.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class SelectionPreviewUncappedTests
    {
        private const int Width = 800;
        private const int Height = 600;
        private readonly ITestOutputHelper _output;

        /// <summary>Initializes the tests with xUnit output.</summary>
        public SelectionPreviewUncappedTests(ITestOutputHelper output) => _output = output;

        private static void OnSta(Action work)
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    work();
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

        /// <summary>A grid of lines 8 long every 10 units, columns by rows of them, and the handles they have.</summary>
        private static CadDocument Grid(int columns, int rows, List<string> handles)
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < columns * rows; i++)
            {
                double x = 20 + (i % columns) * 10.0;
                double y = 20 + (i / columns) * 10.0;
                var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 8.0, y, 0));
                db.ModelSpace.AppendEntity(line);
                handles?.Add(line.Handle);
            }

            return CadDocument.From(db, "grid.dxf");
        }

        private static CadCanvas CanvasOver(CadDocument document, bool zoomToDrawing)
        {
            var view = new CadView(Width, Height);

            if (zoomToDrawing)
            {
                view.ZoomTo(document.GetDisplay(document.ModelSpace).Bounds);
            }
            else
            {
                view.ZoomTo(new DisplayBox(0, 0, Width, Height), 0.0);
            }

            var canvas = new CadCanvas
            {
                Document = document,
                Space = document.ModelSpace,
                View = view,
                SelectByDragging = true,
            };
            canvas.Measure(new Size(Width, Height));
            canvas.Arrange(new Rect(0, 0, Width, Height));
            canvas.RenderNow();
            return canvas;
        }

        [Fact]
        public void BoxPreview_OverThreeThousandLines_HighlightsEveryOneTheBoxTakes()
        {
            var handles = new List<string>();
            CadDocument document = Grid(60, 50, handles);

            OnSta(() =>
            {
                CadCanvas canvas = CanvasOver(document, false);

                try
                {
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(5, 5));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, new Point(5, 5));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(790, 590));
                    canvas.RenderNow();

                    Assert.Equal(3000, canvas.Options.Preview.Count);
                    Assert.Equal(
                        handles.OrderBy(h => h, StringComparer.Ordinal),
                        canvas.Options.Preview.OrderBy(h => h, StringComparer.Ordinal)
                    );
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }

        [Fact]
        public void CrossingPreview_OverThreeThousandLines_HighlightsEveryOneTheBoxTouches()
        {
            var handles = new List<string>();
            CadDocument document = Grid(60, 50, handles);

            OnSta(() =>
            {
                CadCanvas canvas = CanvasOver(document, false);

                try
                {
                    // Dragged right to left, a box touches what it only crosses: from the lower right corner to the upper left.
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(790, 590));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, new Point(790, 590));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(300, 300));
                    canvas.RenderNow();
                    int partway = canvas.Options.Preview.Count;
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(5, 5));
                    canvas.RenderNow();

                    Assert.True(partway > 0 && partway < 3000);
                    Assert.Equal(3000, canvas.Options.Preview.Count);
                    Assert.Equal(
                        handles.OrderBy(h => h, StringComparer.Ordinal),
                        canvas.Options.Preview.OrderBy(h => h, StringComparer.Ordinal)
                    );
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }

        [Fact]
        public void BoxPreview_TakesTheSameObjectsTwiceRunning_InTheSameOrder()
        {
            CadDocument document = Grid(60, 50, null);

            OnSta(() =>
            {
                CadCanvas canvas = CanvasOver(document, false);

                try
                {
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(5, 5));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, new Point(5, 5));
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(790, 590));
                    canvas.RenderNow();
                    var first = canvas.Options.Preview.ToList();
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, new Point(789, 589));
                    canvas.RenderNow();

                    Assert.Equal(first, canvas.Options.Preview.ToList());
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void BoxDragFrame_OverThreeHundredThousandLines_HighlightsAllOfThemWithinHalfASecond()
        {
            CadDocument document = Grid(600, 500, null);
            document.GetDisplay(document.ModelSpace);
            document.GetPickIndex(document.ModelSpace);

            OnSta(() =>
            {
                CadCanvas canvas = CanvasOver(document, true);

                try
                {
                    var target = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
                    var start = new Point(5, 5);
                    var mid = new Point(400, 300);
                    var end = new Point(790, 590);
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, start);
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseDownEvent, start);
                    CanvasMouseTests.Mouse(canvas, UIElement.MouseMoveEvent, mid);
                    canvas.RenderNow();
                    target.Render(canvas);

                    var runs = new List<double>();

                    for (int i = 0; i < 5; i++)
                    {
                        GC.Collect();
                        var watch = Stopwatch.StartNew();
                        CanvasMouseTests.Mouse(
                            canvas,
                            UIElement.MouseMoveEvent,
                            i % 2 == 0 ? end : new Point(789, 589)
                        );
                        canvas.RenderNow();
                        target.Render(canvas);
                        watch.Stop();
                        runs.Add(watch.Elapsed.TotalMilliseconds);
                    }

                    Assert.Equal(300_000, canvas.Options.Preview.Count);
                    _output.WriteLine(
                        "300 000 lines box drag frame (Preview="
                            + canvas.Options.Preview.Count
                            + "): best="
                            + runs.Min().ToString("F1", CultureInfo.InvariantCulture)
                            + " ms (runs: "
                            + string.Join(
                                ", ",
                                runs.ConvertAll(r => r.ToString("F1", CultureInfo.InvariantCulture) + " ms")
                            )
                            + ")"
                    );
                    Assert.True(
                        runs.Min() < 500.0,
                        "the best frame took " + runs.Min().ToString("F0", CultureInfo.InvariantCulture) + " ms"
                    );
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }
    }
}
