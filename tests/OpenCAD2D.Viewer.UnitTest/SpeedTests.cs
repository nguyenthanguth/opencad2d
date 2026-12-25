using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Viewer.UnitTest
{
    /// <summary>A drawing of 100 000 lines made, drawn and moved.</summary>
    [Collection(OpenCAD2D.ViewerSpeedCollection.Name)]
    public class SpeedTests
    {
        private readonly ITestOutputHelper _output;

        public SpeedTests(ITestOutputHelper output) => _output = output;

        [Fact]
        [Trait("Category", "Timing")]
        public void AHundredThousandStrokesAreMadeDrawnAndMovedInTime()
        {
            var list = new DisplayList2();
            var random = new Random(1);
            var styles = new[] { new DisplayStyle(0xFF0000, 0.25, null), new DisplayStyle(0x00FF00, 0.25, null) };

            for (int i = 0; i < 100000; i++)
            {
                double x = random.NextDouble() * 10000.0;
                double y = random.NextDouble() * 7000.0;

                // The two colours in runs of 500, as a drawing's layers come.
                list.Add(
                    new DisplayPolyline2(
                        new[] { x, y, x + random.NextDouble() * 50.0, y + random.NextDouble() * 50.0 },
                        false,
                        styles[i / 500 % 2],
                        "1",
                        "0"
                    )
                );
            }

            Sta.Run(() =>
            {
                double group = 0;
                double first = 0;
                double zoomed = 0;

                for (int pass = 0; pass < 3; pass++)
                {
                    var watch = Stopwatch.StartNew();
                    DrawingGroup made = CadDrawing.ToWpf(list, 0.1, Colors.Black);
                    group = watch.Elapsed.TotalMilliseconds;
                    Assert.False(made.Bounds.IsEmpty);

                    watch.Restart();
                    var viewer = new CadViewer { Drawing = list };
                    viewer.Measure(new Size(1200, 800));
                    viewer.Arrange(new Rect(0, 0, 1200, 800));
                    viewer.UpdateLayout();
                    Picture.Of(1200, 800, viewer);
                    first = watch.Elapsed.TotalMilliseconds;

                    watch.Restart();
                    viewer.ZoomAt(new Point(600, 400), 1.2);
                    viewer.UpdateLayout();
                    Picture picture = Picture.Of(1200, 800, viewer);
                    zoomed = watch.Elapsed.TotalMilliseconds;
                    picture.Save("strokes");

                    _output.WriteLine(
                        "100 000 strokes: ToWpf {0:0} ms, first picture of the control {1:0} ms, after a zoom {2:0} ms",
                        group,
                        first,
                        zoomed
                    );
                }

                Assert.InRange(group, 0.0, 3000.0);
                Assert.InRange(first, 0.0, 20000.0);
                Assert.InRange(zoomed, 0.0, 20000.0);
            });
        }

        // A contour that weaves in and out of the window of a deep zoom is cut into as many parts as it has teeth.
        [Fact]
        [Trait("Category", "Timing")]
        public void ALineThatWeavesInAndOutOfTheWindowIsCutInTime()
        {
            var xy = new double[200000];

            for (int i = 0; i < 100000; i++)
            {
                xy[2 * i] = i;
                xy[2 * i + 1] = i % 2 == 0 ? 0.0 : 2000.0;
            }

            var window = new ViewerWindow(new DisplayBox(-1.0, -1000.0, 1e9, 1000.0), 1.0);
            var watch = Stopwatch.StartNew();
            int parts = window.Pieces(xy, false, 0.0).Count();
            _output.WriteLine(
                "100 000 vertices cut into {0} parts in {1:0} ms",
                parts,
                watch.Elapsed.TotalMilliseconds
            );

            Assert.Equal(50000, parts);
            Assert.InRange(watch.Elapsed.TotalMilliseconds, 0.0, 1000.0);
        }
    }
}
