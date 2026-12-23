using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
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
            var thread = WpfTestSync.NewThread(() =>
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
            WpfTestSync.JoinOrFail(thread);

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

        [Theory]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        [InlineData(8)]
        [InlineData(16)]
        public void AFrameShowingManyItemsIsDrawnInAsManyBandsAsThereAreProcessorsUpToEight(int processors)
        {
            // On 2, 3 and 4 processors the count of items left after culling was stopped at processors x 600 = at most 2 400,
            // under the 2 500 a frame needs to be banded at all, so such a machine never drew a frame in bands.
            CadDocument large = Mixed(30000);
            var view = new CadView(Width, Height);
            view.ZoomTo(large.GetDisplay(large.ModelSpace).Bounds);

            using (var renderer = new SkiaCanvasRenderer { Processors = processors })
            {
                Assert.Equal(Math.Min(8, processors), renderer.BandsFor(large, large.ModelSpace, view, Height));
            }
        }

        [Fact]
        public void AStrayFarEntityDoesNotTurnAutomaticBandsOff()
        {
            // Labels in [0, 8000] x [0, 5000] plus one far line at (1e6, 1e6): extents area is blown up by 1e4x,
            // yet the view over the labels still has thousands of items left after culling and must pick multiple bands.
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < 10000; i++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        TextString = "P" + i,
                        Position = new GeoPoint3(i % 100 * 80.0, i / 100 * 50.0, 0.0),
                        Height = 2.0,
                    }
                );
            }

            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(1e6, 1e6, 0.0), new GeoPoint3(1e6 + 100.0, 1e6, 0.0)));
            CadDocument document = CadDocument.From(db, "labels-far1.dxf");
            var view = new CadView(Width, Height);
            int expected = Environment.ProcessorCount < 2 ? 1 : Math.Min(8, Environment.ProcessorCount);

            using (var renderer = new SkiaCanvasRenderer())
            {
                // View on the labels' extents: 10 000 items remain after culling -> full band count.
                view.ZoomTo(new DisplayBox(0.0, 0.0, 8000.0, 5000.0));
                Assert.Equal(expected, renderer.BandsFor(document, document.ModelSpace, view, Height));

                // View on empty space between the labels and the stray line: 0 items remain -> 1 band.
                view.ZoomTo(new DisplayBox(400000.0, 400000.0, 410000.0, 410000.0));
                Assert.Equal(1, renderer.BandsFor(document, document.ModelSpace, view, Height));

                // Zoomed closely into a corner of the labels (< 100 items in view) -> 1 band.
                view.ZoomTo(new DisplayBox(0.0, 0.0, 400.0, 250.0));
                Assert.Equal(1, renderer.BandsFor(document, document.ModelSpace, view, Height));
            }

            // A layout viewport looking at the labels cluster (with the stray line in model space) also picks bands,
            // while zooming onto an empty corner of the sheet outside the viewport picks 1 band.
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            var vp = new DxfViewport
            {
                CenterPoint = new GeoPoint3(100.0, 100.0, 0.0),
                Width = 180.0,
                Height = 120.0,
                ViewCenter = new GeoPoint2(4000.0, 2500.0),
                ViewHeight = 5000.0,
                On = true,
            };
            layout.Block.AppendEntity(vp);
            document.Regen();

            using (var renderer = new SkiaCanvasRenderer())
            {
                view.ZoomTo(new DisplayBox(0.0, 0.0, 200.0, 200.0));
                Assert.Equal(expected, renderer.BandsFor(document, layout, view, Height));

                view.ZoomTo(new DisplayBox(500.0, 500.0, 600.0, 600.0));
                Assert.Equal(1, renderer.BandsFor(document, layout, view, Height));

                // A viewport whose Scale underflows to 0 is skipped by DrawViewport and CountVisibleItems alike.
                vp.Height = 1e-100;
                vp.ViewHeight = 1e300;
                document.Regen();
                view.ZoomTo(new DisplayBox(0.0, 0.0, 200.0, 200.0));
                Assert.Equal(1, renderer.BandsFor(document, layout, view, Height));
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
        public void ACanvasPictureSentToAProgramIsTheOneBandPictureOfABusyFrame()
        {
            // A frame drawn in bands is the live picture; what Remote and MCP send is the picture of one thread, as CadRender's.
            OnCanvas(Mixed(6000), (canvas, view) =>
            {
                byte[] single = Drawn(canvas, 1);
                byte[] banded = Drawn(canvas, 4);
                Compare(single, banded, out int differ, out _);
                Assert.True(differ > 0, "the frame is cut by seams, or the test shows nothing");

                byte[] sent = canvas.BitmapPngOfOneBand();

                Assert.True(single.SequenceEqual(sent), "the picture sent differs from the one band picture");
                Assert.Equal(4, canvas.SceneBands);

                // Drawn by one thread already, nothing is drawn again and the picture is the same.
                Assert.True(single.SequenceEqual(canvas.BitmapPngOfOneBand()));
            });
        }

        [Fact]
        public void AScreenshotOfABusyFrameIsTheOneBandPictureByteForByte()
        {
            // 6 000 entities in view: the canvas would draw them in bands, the screenshot with one thread, as CadRender does.
            string folder = Path.Combine(Path.GetTempPath(), "gk", "bands-screenshot-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string file = Path.Combine(folder, "busy.dxf");
                string window = Path.Combine(folder, "window.png");
                string canvas = Path.Combine(folder, "canvas.png");
                Mixed(6000).SaveAs(file);
                (int code, string output) = AppHostTests.RunApp(
                    "--screenshot",
                    window,
                    file,
                    "--size",
                    "1600",
                    "960",
                    "--run",
                    "UCSICON;OFF;GRIDMODE;0;ZOOM;E",
                    "--canvas",
                    canvas
                );
                Assert.True(code == 0, output);

                using (SKBitmap shot = SKBitmap.Decode(canvas))
                {
                    CadDocument opened = CadDocument.Open(file);
                    CadRender.Prepare(opened);
                    var view = new CadView(shot.Width, shot.Height);
                    view.ZoomTo(CadZoom.Extents(opened, opened.ModelSpace), CadZoom.ExtentsMarginFraction);
                    CadRenderImage drawn = CadRender.Draw(
                        opened,
                        new CadRenderOptions
                        {
                            Width = shot.Width,
                            Height = shot.Height,
                            Box = view.VisibleBox,
                        }
                    );
                    Assert.Equal(shot.Width, drawn.Width);
                    Assert.Equal(shot.Height, drawn.Height);
                    int different = 0;

                    for (int y = 0; y < shot.Height; y++)
                    {
                        for (int x = 0; x < shot.Width; x++)
                        {
                            SKColor c = shot.GetPixel(x, y);
                            int at = 3 * (y * shot.Width + x);
                            different +=
                                c.Red != drawn.Rgb[at] || c.Green != drawn.Rgb[at + 1] || c.Blue != drawn.Rgb[at + 2]
                                    ? 1
                                    : 0;
                        }
                    }

                    Assert.True(different == 0, different + " pixels of the screenshot differ from CadRender's.");
                }
            }
            finally
            {
                try
                {
                    Directory.Delete(folder, true);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        [Fact]
        public void BandsThatAFrameDoesNotUseKeepTheirPicturePassesGoingSoNoPictureStaysPinned()
        {
            CadDocument document = Mixed(6000);
            var view = new CadView(Width, Height);
            view.ZoomTo(document.GetDisplay(document.ModelSpace).Bounds);
            using var bitmap = new SKBitmap(new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul));

            using (var renderer = new SkiaCanvasRenderer())
            {
                void Frame(int bands)
                {
                    renderer.ForceBands = bands;
                    renderer.RenderSceneBanded(
                        bitmap.Info,
                        bitmap.GetPixels(),
                        bitmap.RowBytes,
                        document,
                        document.ModelSpace,
                        view,
                        new CanvasOptions()
                    );
                }

                long[] Passes() =>
                    (
                        (List<SkiaCanvasRenderer>)
                            typeof(SkiaCanvasRenderer)
                                .GetField("_bandHelpers", BindingFlags.NonPublic | BindingFlags.Instance)
                                .GetValue(renderer)
                    )
                        .Select(h =>
                            (
                                (CadImageCache.Scene)
                                    typeof(SkiaCanvasRenderer)
                                        .GetField("_scene", BindingFlags.NonPublic | BindingFlags.Instance)
                                        .GetValue(h)
                            ).Pass
                        )
                        .ToArray();

                Frame(4);
                long[] banded = Passes();
                Assert.Equal(3, banded.Length);

                // Two frames in two bands: the third renderer draws nothing and its pass goes on with the others'.
                Frame(2);
                long[] two = Passes();
                Assert.Equal(banded[0] + 1, two[0]);
                Assert.Equal(banded[1] + 1, two[1]);
                Assert.Equal(banded[2] + 1, two[2]);

                // And in one band all three go on, a frame at a time.
                Frame(1);
                Frame(1);
                long[] one = Passes();
                Assert.Equal(two[0] + 2, one[0]);
                Assert.Equal(two[1] + 2, one[1]);
                Assert.Equal(two[2] + 2, one[2]);
            }
        }

        [Fact]
        public void ABlockEditorFrameDrawnInBandsMakesNoPickIndexBeyondItsOwn()
        {
            // The Block Editor's space has no viewports, as model space has none: only a layout draws model space through its own.
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "PART" };
            db.BlockTable.Add(block);

            for (int i = 0; i < 3000; i++)
            {
                block.AppendEntity(
                    new DxfLine(
                        new GeoPoint3(i % 60 * 10.0, i / 60 * 10.0, 0),
                        new GeoPoint3(i % 60 * 10.0 + 8.0, i / 60 * 10.0 + 4.0, 0)
                    )
                );
            }

            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)));
            CadDocument document = CadDocument.From(db, "part.dxf");
            Assert.True(document.OpenBlockEditor("PART").Succeeded);
            CadSpace space = document.BlockEditor.Space;
            Assert.True(space.IsBlockEditor);
            Assert.Null(document.PeekPickIndex(document.ModelSpace));

            var view = new CadView(Width, Height);
            view.ZoomTo(document.GetDisplay(space).Bounds);
            using var bitmap = new SKBitmap(new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul));

            using (var renderer = new SkiaCanvasRenderer { ForceBands = 4 })
            {
                renderer.RenderSceneBanded(
                    bitmap.Info,
                    bitmap.GetPixels(),
                    bitmap.RowBytes,
                    document,
                    space,
                    view,
                    new CanvasOptions()
                );
                Assert.Equal(4, renderer.LastBands);
            }

            Assert.NotNull(document.PeekPickIndex(space));
            Assert.Null(document.PeekPickIndex(document.ModelSpace));
        }

        [Fact]
        public void TheHostsCanvasPictureForRemoteIsTheOneBandPictureOfABusyFrame()
        {
            // What Remote and MCP are sent is the host's CanvasPicture: where the live frame was drawn in bands, the picture of one.
            OnCanvas(Mixed(6000), (canvas, view) =>
            {
                byte[] single = Drawn(canvas, 1);
                byte[] banded = Drawn(canvas, 4);
                Compare(single, banded, out int differ, out _);
                Assert.True(differ > 0, "the frame is cut by seams, or the test shows nothing");

                var host = new CadAppRemoteHost(
                    new MainViewModel(),
                    () => "OpenCAD2D",
                    Dispatcher.CurrentDispatcher,
                    () => canvas,
                    "bands.log"
                );
                CadRemotePicture picture = host.CanvasPicture(0);

                Assert.True(single.SequenceEqual(picture.Png), "the host sent the picture drawn in bands");
            });
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void BandsAreNotSlowerThanOneBandForManySmallTextsAtACloseZoom()
        {
            if (Environment.ProcessorCount < 4)
            {
                return;
            }

            // 200 000 labels 4 high on a grid of 10: at six times the extents' zoom about 4 600 of them are in view, the frame is
            // drawn in bands, and a band must find the few texts that reach its rows without looking at all those of the drawing.
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < 200000; i++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        TextString = "P" + i,
                        Position = new GeoPoint3(i % 500 * 10.0, i / 500 * 10.0, 0),
                        Height = 4.0,
                    }
                );
            }

            CadDocument document = CadDocument.From(db, "labels.dxf");
            document.GetPickIndex(document.ModelSpace);
            double single = double.MaxValue;
            double banded = double.MaxValue;
            var attempts = new List<string>();

            OnCanvas(document, (canvas, view) =>
            {
                for (int round = 0; round < 3; round++)
                {
                    double s = Pan(canvas, view, 1, 6.0);
                    double b = Pan(canvas, view, 0, 6.0);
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
                banded <= 1.2 * single + 1.0,
                "A frame took "
                    + banded.ToString("0.0", CultureInfo.InvariantCulture)
                    + " ms in bands and "
                    + single.ToString("0.0", CultureInfo.InvariantCulture)
                    + " ms in one (rounds, one band / bands: "
                    + string.Join("; ", attempts)
                    + ")."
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

        /// <summary>The median time of a frame, in milliseconds, over pans of the whole drawing in view (zoomed in on its middle by <paramref name="zoomIn"/> where that is more than 1), in the number of bands.</summary>
        private static double Pan(CadCanvas canvas, CadView view, int bands, double zoomIn = 1.0)
        {
            canvas.SceneBands = bands;
            view.ZoomTo(canvas.Document.GetDisplay(canvas.Space).Bounds);

            if (zoomIn > 1.0)
            {
                view.ZoomAt(Width / 2.0, Height / 2.0, zoomIn);
            }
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
