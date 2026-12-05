using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The canvas drawing its drawing in bands of rows, a thread each (<see cref="CadCanvas.SceneBands"/>): the picture is the
    /// one a single thread draws, but for the rows a band's edge cuts through a stroke, the same every time whatever the
    /// timing, and made again by one thread where a band fails; and the speed it brings, which a processor count of four or
    /// more must show.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class CanvasBandsTests
    {
        private const int Width = 1200;
        private const int Height = 800;

        /// <summary>
        /// A drawing of <paramref name="count"/> entities on a grid 100 mm apart, six kinds in turn: a line, a wide polyline with
        /// arcs, a circle, an arc, a text and a hatch (of ANSI31 lines or solid), in six colours and two lineweights, some dashed.
        /// </summary>
        private static CadDocument Mixed(int count)
        {
            var db = new DxfDatabase("AC1027");
            var dashed = new DxfLinetypeTableRecord
            {
                Name = "DASHED",
                AsciiDescription = "Dashed",
                NumDashes = 2,
            };
            dashed.SetDashLengthAt(0, 12.7);
            dashed.SetDashLengthAt(1, -6.35);
            dashed.PatternLength = 19.05;
            db.LinetypeTable.Add(dashed);

            for (int i = 0; i < count; i++)
            {
                double x = i % 120 * 100.0;
                double y = i / 120 * 100.0;
                DxfEntity entity;

                switch (i % 6)
                {
                    case 0:
                        entity = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 70.0, y + 35.0 + i % 11, 0));
                        break;
                    case 1:
                        var polyline = new DxfPolyline();

                        for (int v = 0; v < 6; v++)
                        {
                            polyline.AddVertexAt(
                                v,
                                new GeoPoint2(x + v * 11.0, y + v % 2 * 20.0),
                                v == 2 ? 0.4 : 0.0,
                                3.0,
                                3.0
                            );
                        }

                        entity = polyline;
                        break;
                    case 2:
                        entity = new DxfCircle(
                            new GeoPoint3(x + 30.0, y + 30.0, 0),
                            new GeoVector3(0, 0, 1),
                            5.0 + i % 23
                        );
                        break;
                    case 3:
                        entity = new DxfArc(new GeoPoint3(x + 30.0, y + 30.0, 0), 25.0, 0.3 * (i % 5), 2.0 + i % 4);
                        break;
                    case 4:
                        entity = new DxfDBText
                        {
                            TextString = "Beam B" + i,
                            Position = new GeoPoint3(x, y + 10.0, 0),
                            Height = 8 + i % 4 * 3,
                            Rotation = i % 7 * 0.2,
                        };
                        break;
                    default:
                        var hatch = new DxfHatch();
                        hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, i % 12 == 5 ? "SOLID" : "ANSI31");

                        if (i % 12 != 5)
                        {
                            hatch.PatternScale = 1.0;
                            hatch.SetPatternDefinitions(
                                new[]
                                {
                                    new DxfPatternDefinition(
                                        Math.PI / 4.0,
                                        0.0,
                                        0.0,
                                        -2.245 * (1 + i % 3),
                                        2.245 * (1 + i % 3),
                                        new double[0]
                                    ),
                                }
                            );
                        }

                        hatch.AppendLoop(
                            DxfHatchLoopTypes.External,
                            new[]
                            {
                                new GeoPoint2(x, y),
                                new GeoPoint2(x + 45, y),
                                new GeoPoint2(x + 45, y + 30),
                                new GeoPoint2(x, y + 30),
                            },
                            null
                        );
                        entity = hatch;
                        break;
                }

                entity.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)(1 + i % 6));
                entity.LineWeight = i % 3 == 0 ? DxfLineWeight.LineWeight050 : DxfLineWeight.LineWeight025;

                if (i % 4 == 0 && !(entity is DxfHatch))
                {
                    entity.Linetype = "DASHED";
                }

                db.ModelSpace.AppendEntity(entity);
            }

            return CadDocument.From(db, "bands.dxf");
        }

        /// <summary>Runs a test on an STA thread with a canvas of 1200 by 800 over a document, never in a window.</summary>
        private static void OnCanvas(CadDocument document, Action<CadCanvas, CadView> test, string layout = null)
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    CadSpace space =
                        layout == null ? document.ModelSpace : document.Spaces.Single(s => s.Name == layout);
                    var view = new CadView(Width, Height);
                    var canvas = new CadCanvas
                    {
                        Document = document,
                        Space = space,
                        View = view,
                    };
                    canvas.Options.ShowLineWeights = true;
                    canvas.Measure(new Size(Width, Height));
                    canvas.Arrange(new Rect(0, 0, Width, Height));

                    try
                    {
                        view.Resize(canvas.ActualWidth, canvas.ActualHeight);
                        view.ZoomTo(space.IsModel ? document.GetDisplay(space).Bounds : space.PaperBounds);
                        test(canvas, view);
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
            thread.Join();

            if (failure != null)
            {
                throw new InvalidOperationException(failure.Message, failure);
            }
        }

        /// <summary>The canvas drawn again in a number of bands, its picture as PNG bytes.</summary>
        private static byte[] Drawn(CadCanvas canvas, int bands)
        {
            canvas.SceneBands = bands;
            canvas.RenderNowWithImages();
            return canvas.BitmapPng();
        }

        /// <summary>How many pixels differ between two pictures, and how many of them by more than 128 in a channel.</summary>
        private static void Compare(byte[] a, byte[] b, out int differ, out int far)
        {
            using (SKBitmap one = SKBitmap.Decode(a))
            using (SKBitmap two = SKBitmap.Decode(b))
            {
                Assert.Equal(one.Width, two.Width);
                Assert.Equal(one.Height, two.Height);
                differ = 0;
                far = 0;

                for (int y = 0; y < one.Height; y++)
                {
                    for (int x = 0; x < one.Width; x++)
                    {
                        SKColor p = one.GetPixel(x, y);
                        SKColor q = two.GetPixel(x, y);
                        int d = Math.Max(
                            Math.Abs(p.Red - q.Red),
                            Math.Max(Math.Abs(p.Green - q.Green), Math.Abs(p.Blue - q.Blue))
                        );

                        if (d > 0)
                        {
                            differ++;
                        }

                        if (d > 128)
                        {
                            far++;
                        }
                    }
                }
            }
        }

        [Fact]
        public void ABandedPictureIsTheSinglePictureExceptAtTheSeams()
        {
            CadDocument document = Mixed(9000);

            OnCanvas(document, (canvas, view) =>
            {
                double total = (double)Width * Height;

                foreach (double zoom in new[] { 1.0, 4.0 })
                {
                    view.ZoomTo(document.GetDisplay(document.ModelSpace).Bounds);
                    view.ZoomAt(Width / 2.0, Height / 2.0, zoom);
                    byte[] single = Drawn(canvas, 1);

                    foreach (int bands in new[] { 2, 4, 8 })
                    {
                        byte[] banded = Drawn(canvas, bands);
                        Compare(single, banded, out int differ, out int far);
                        Assert.True(
                            differ <= 0.008 * total,
                            string.Format(
                                CultureInfo.InvariantCulture,
                                "{0} bands at {1}: {2} pixels differ",
                                bands,
                                zoom,
                                differ
                            )
                        );
                        Assert.True(
                            far <= 0.0003 * total,
                            string.Format(
                                CultureInfo.InvariantCulture,
                                "{0} bands at {1}: {2} pixels differ by more than 128",
                                bands,
                                zoom,
                                far
                            )
                        );
                    }
                }
            });
        }

        [Fact]
        public void WithNothingAntialiasedABandedPictureDiffersFromTheSingleOneOnlyWhereAnItemCrossesASeam()
        {
            // In id mode a pixel holds the id of one item or none, nothing blended. An item a band's edge cuts may come out a
            // pixel or two different (a curve cut is flattened in pieces); an item it does not cut comes out the same.
            CadDocument document = Mixed(6000);

            OnCanvas(document, (canvas, view) =>
            {
                canvas.Options.IdOf = item => 0x010000 | (item.Handle?.GetHashCode() & 0xFFFF ?? 0);
                byte[] single = Drawn(canvas, 1);
                Affine2 m = view.DrawingToScreen;
                DisplayItem2[] items = document.GetDisplay(document.ModelSpace).Items.ToArray();

                foreach (int bands in new[] { 2, 3, 5, 8 })
                {
                    byte[] banded = Drawn(canvas, bands);
                    var seams = new List<int>();

                    for (int k = 1; k < bands; k++)
                    {
                        seams.Add((int)((long)k * Height / bands));
                    }

                    // The boxes, on the canvas and grown by 3 pixels, of the items a seam runs through.
                    var cut = new List<DisplayBox>();

                    foreach (DisplayItem2 item in items)
                    {
                        DisplayBox box = m.Transform(item.Bounds);
                        double reach = 3.0 + (item is DisplayText2 text ? 0.5 * text.Height * m.Scale : 0.0);

                        if (seams.Any(s => box.MinY - reach <= s && box.MaxY + reach >= s))
                        {
                            cut.Add(box.Inflate(reach));
                        }
                    }

                    int differ = 0;
                    int away = 0;

                    using (SKBitmap one = SKBitmap.Decode(single))
                    using (SKBitmap two = SKBitmap.Decode(banded))
                    {
                        for (int y = 0; y < Height; y++)
                        {
                            for (int x = 0; x < Width; x++)
                            {
                                if (one.GetPixel(x, y) != two.GetPixel(x, y))
                                {
                                    differ++;
                                    away += cut.Any(b => b.Contains(x + 0.5, y + 0.5)) ? 0 : 1;
                                }
                            }
                        }
                    }

                    Assert.Equal(0, away);
                    Assert.True(differ <= 0.0005 * Width * Height, bands + " bands: " + differ + " pixels differ");
                }
            });
        }

        [Fact]
        public void TheSamePictureIsDrawnWhateverTheTimingOfTheBands()
        {
            CadDocument document = Mixed(9000);

            OnCanvas(document, (canvas, view) =>
            {
                byte[] first = Drawn(canvas, 8);
                int threads = System.Diagnostics.Process.GetCurrentProcess().Threads.Count;

                // Many frames over views that move: each is drawn again in bands, twice, and the two pictures are one.
                for (int i = 0; i < 24; i++)
                {
                    view.Pan(i % 2 == 0 ? 37.0 : -41.0, i % 3 == 0 ? 23.0 : -19.0);

                    if (i % 5 == 4)
                    {
                        view.ZoomAt(Width / 2.0, Height / 2.0, i % 2 == 0 ? 1.3 : 1.0 / 1.3);
                    }

                    byte[] a = Drawn(canvas, 2 + i % 7);
                    byte[] b = Drawn(canvas, 2 + i % 7);
                    Assert.True(a.SequenceEqual(b), "frame " + i + " drawn twice in " + (2 + i % 7) + " bands");
                }

                // The threads of the bands are gone: 24 frames in up to 8 bands, twice each, would leave over a hundred.
                Assert.InRange(System.Diagnostics.Process.GetCurrentProcess().Threads.Count, 0, threads + 6);
                Assert.NotEmpty(first);
            });
        }

        [Fact]
        public void ABandThatFailsLeavesTheFrameDrawnByOneThread()
        {
            CadDocument document = Mixed(6000);

            OnCanvas(document, (canvas, view) =>
            {
                int main = Thread.CurrentThread.ManagedThreadId;
                int failures = 0;

                // The ids of the items are asked for by every thread; a thread but the window's throws.
                canvas.Options.IdOf = item =>
                {
                    if (Thread.CurrentThread.ManagedThreadId != main)
                    {
                        Interlocked.Increment(ref failures);
                        throw new InvalidOperationException("A band fails.");
                    }

                    return 0x010000 | (item.Handle?.GetHashCode() & 0xFFFF ?? 0);
                };
                byte[] single = Drawn(canvas, 1);
                Assert.Equal(0, failures);
                byte[] banded = Drawn(canvas, 4);

                Assert.True(failures > 0, "the bands drew on other threads");
                Assert.True(single.SequenceEqual(banded));
            });
        }

        [Fact]
        public void FewItemsAreDrawnInOneBandAndManyInSeveralWhereThereAreProcessors()
        {
            CadDocument small = Mixed(300);
            CadDocument large = Mixed(30000);
            var view = new CadView(Width, Height);
            using (var renderer = new SkiaCanvasRenderer())
            {
                view.ZoomTo(small.GetDisplay(small.ModelSpace).Bounds);
                Assert.Equal(1, renderer.BandsFor(small, small.ModelSpace, view, Height));
                view.ZoomTo(large.GetDisplay(large.ModelSpace).Bounds);
                int bands = renderer.BandsFor(large, large.ModelSpace, view, Height);
                Assert.Equal(Environment.ProcessorCount < 2 ? 1 : Math.Min(8, Environment.ProcessorCount), bands);

                // Zoomed in on a corner of it the frame shows few of them.
                view.ZoomAt(Width / 2.0, Height / 2.0, 200.0);
                Assert.Equal(1, renderer.BandsFor(large, large.ModelSpace, view, Height));

                renderer.ForceBands = 5;
                Assert.Equal(5, renderer.BandsFor(small, small.ModelSpace, view, Height));
                Assert.Equal(1, renderer.BandsFor(small, small.ModelSpace, view, 1));
            }
        }

        [Fact]
        public void ALayoutWithAViewportIsDrawnInBandsAsItIsInOne()
        {
            // The viewport draws model space through its own transform and frame: each band looks into it only as far as its rows.
            CadDocument document;

            using (var folder = new TestFolder())
            {
                document = CadDocument.From(TestFiles.RoomWithViewport(folder, out _, out _), "room.dxf");
            }

            OnCanvas(
                document,
                (canvas, view) =>
                {
                    double total = (double)Width * Height;
                    byte[] single = Drawn(canvas, 1);

                    foreach (int bands in new[] { 2, 3, 8 })
                    {
                        byte[] banded = Drawn(canvas, bands);
                        Compare(single, banded, out int differ, out int far);
                        Assert.True(differ <= 0.008 * total, bands + " bands: " + differ + " pixels differ");
                        Assert.True(far <= 0.0003 * total, bands + " bands: " + far + " pixels differ a lot");
                    }

                    // Through the viewport the picture is not empty: the room's walls are in it.
                    using (SKBitmap picture = SKBitmap.Decode(single))
                    {
                        int ink = 0;

                        for (int y = 0; y < picture.Height; y += 2)
                        {
                            for (int x = 0; x < picture.Width; x += 2)
                            {
                                SKColor c = picture.GetPixel(x, y);
                                ink += c.Red + c.Green + c.Blue < 300 ? 0 : 1;
                            }
                        }

                        Assert.True(ink > 200, "ink " + ink);
                    }
                },
                "Layout1"
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void BandsMakeAPanOfAMediumDrawingFasterWhereThereAreFourProcessorsOrMore()
        {
            if (Environment.ProcessorCount < 4)
            {
                return;
            }

            CadDocument document = Mixed(60000);
            document.GetPickIndex(document.ModelSpace);
            double single = double.MaxValue;
            double banded = double.MaxValue;
            var attempts = new List<string>();

            OnCanvas(document, (canvas, view) =>
            {
                // The best of three rounds of 8 pans each, so that a busy machine for one round does not fail the test.
                for (int round = 0; round < 3; round++)
                {
                    double s = Pan(canvas, view, 1);
                    double b = Pan(canvas, view, 0);
                    attempts.Add(
                        s.ToString("0.0", CultureInfo.InvariantCulture)
                            + " / "
                            + b.ToString("0.0", CultureInfo.InvariantCulture)
                            + " ms"
                    );
                    single = Math.Min(single, s);
                    banded = Math.Min(banded, b);
                }
            });

            Assert.True(
                banded < 0.8 * single,
                "A frame took "
                    + banded.ToString("0.0", CultureInfo.InvariantCulture)
                    + " ms in bands and "
                    + single.ToString("0.0", CultureInfo.InvariantCulture)
                    + " ms in one (rounds, one band / bands: "
                    + string.Join("; ", attempts)
                    + ")."
            );
        }

        /// <summary>The median time of a frame, in milliseconds, over pans of the whole drawing in view, in the number of bands.</summary>
        private static double Pan(CadCanvas canvas, CadView view, int bands)
        {
            canvas.SceneBands = bands;
            view.ZoomTo(canvas.Document.GetDisplay(canvas.Space).Bounds);
            var times = new List<double>();

            for (int i = -2; i < 8; i++)
            {
                view.Pan(i % 2 == 0 ? 40.0 : -40.0, i % 2 == 0 ? 25.0 : -25.0);
                var watch = Stopwatch.StartNew();
                canvas.RenderNow();

                if (i >= 0)
                {
                    times.Add(watch.Elapsed.TotalMilliseconds);
                }
            }

            times.Sort();
            return times[times.Count / 2];
        }
    }
}
