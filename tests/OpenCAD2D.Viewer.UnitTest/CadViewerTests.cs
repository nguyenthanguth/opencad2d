using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms.Integration;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OpenCAD2D.UnitTest;
using Xunit;

namespace OpenCAD2D.Viewer.UnitTest
{
    /// <summary>The control, laid out and drawn with no window, alone and as the child of a Windows Forms ElementHost.</summary>
    public class CadViewerTests
    {
        private const int Red = 0xFF0000;

        // A line across a drawing 100 by 50: red, from (0, 25.0) to (100, 25), its corners at (0, 0) and (100, 50).
        private static DisplayList2 Bar()
        {
            var list = new DisplayList2();
            var red = new DisplayStyle(Red, 2.0, null);
            var faint = new DisplayStyle(0x303030, 0.25, null);
            list.Add(new DisplayPolyline2(new[] { 0.0, 25, 100, 25 }, false, red, "1", "0"));
            list.Add(new DisplayPolyline2(new[] { 0.0, 0 }, false, faint, "2", "0"));
            list.Add(new DisplayPolyline2(new[] { 100.0, 50 }, false, faint, "3", "0"));
            return list;
        }

        private static void Lay(CadViewer viewer, double width, double height)
        {
            viewer.Measure(new Size(width, height));
            viewer.Arrange(new Rect(0, 0, width, height));
            viewer.UpdateLayout();
        }

        private static bool IsRed(int c) => (c >> 16) > 200 && ((c >> 8) & 0xFF) < 60;

        [Fact]
        public void TheDrawingIsFittedToItsExtentsOnceItHasASize()
        {
            Sta.Run(() =>
            {
                var viewer = new CadViewer { Drawing = Bar() };
                Lay(viewer, 400, 300);
                Picture picture = Picture.Of(400, 300, viewer);
                picture.Save("control");

                // 100 wide in 400, a twentieth left on each side: 3.6 pixels a unit, the line from x 20 to 380 at the middle.
                Assert.Equal(3.6, viewer.View.PixelsPerUnit, 9);
                Assert.True(IsRed(picture[200, 150]));
                Assert.True(IsRed(picture[22, 150]));
                Assert.False(IsRed(picture[10, 150]));
                Assert.Equal(0x212830, picture[200, 20]);
            });
        }

        [Fact]
        public void ADragMovesTheDrawingAndTheWheelZoomsAboutThePoint()
        {
            Sta.Run(() =>
            {
                var viewer = new CadViewer { Drawing = Bar() };
                Lay(viewer, 400, 300);
                viewer.PanBy(0, 100);
                Lay(viewer, 400, 300);
                Picture moved = Picture.Of(400, 300, viewer);

                Assert.True(IsRed(moved[200, 250]));
                Assert.False(IsRed(moved[200, 150]));

                viewer.ZoomAt(new Point(20, 250), 2.0);
                viewer.View.ScreenToDrawing(20, 250, out double x, out double y);
                Assert.Equal(0.0, x, 9);
                Assert.Equal(25.0, y, 9);

                viewer.ZoomExtents();
                Assert.Equal(3.6, viewer.View.PixelsPerUnit, 9);
            });
        }

        [Fact]
        public void TheBackgroundAndTheDrawingMayBeChangedAndTakenAway()
        {
            Sta.Run(() =>
            {
                var viewer = new CadViewer { Drawing = Bar() };
                Lay(viewer, 400, 300);
                viewer.BackgroundColor = Colors.White;
                viewer.ShowLineWeights = false;
                viewer.UpdateLayout();
                Picture white = Picture.Of(400, 300, viewer);

                Assert.Equal(0xFFFFFF, white[200, 20]);
                // One pixel wide on the middle of the picture: half of it on either row beside.
                Assert.InRange(white.Count(c => (c >> 16) - ((c >> 8) & 0xFF) > 80, 200, 0, 200, 299), 1, 2);

                viewer.Drawing = null;
                viewer.UpdateLayout();
                Assert.Equal(0, Picture.Of(400, 300, viewer).Count(IsRed));
            });
        }

        [Fact]
        public void LaidOutWithNoWindowItRendersStraightIntoABitmapAsTheGuideDoes()
        {
            Sta.Run(() =>
            {
                var viewer = new CadViewer { Drawing = Bar(), BackgroundColor = Colors.White };
                viewer.Measure(new Size(800, 600));
                viewer.Arrange(new Rect(0, 0, 800, 600));
                var bitmap = new RenderTargetBitmap(800, 600, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(viewer);
                var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
                using var stream = new MemoryStream();
                encoder.Save(stream);
                using var picture = new System.Drawing.Bitmap(stream);

                // The line, 100 wide in 800: across the middle of the picture, on white.
                Assert.Equal(System.Drawing.Color.White.ToArgb(), picture.GetPixel(400, 40).ToArgb());
                Assert.True(picture.GetPixel(400, 300).R > 200 && picture.GetPixel(400, 300).G < 60);
            });
        }

        [Fact]
        public void AnEmptyDrawingAndOneOfASinglePointAreShownAndZoomed()
        {
            Sta.Run(() =>
            {
                var viewer = new CadViewer { Drawing = new DisplayList2() };
                Lay(viewer, 400, 300);
                viewer.ZoomAt(new Point(10, 10), 2.0);
                viewer.ZoomExtents();
                Assert.Equal(0, Picture.Of(400, 300, viewer).Count(c => c != 0x212830));

                var point = new DisplayList2();
                var red = new DisplayStyle(Red, 0.25, null);
                point.Add(new DisplayPolyline2(new[] { 5000.0, 7000 }, false, red, "1", "0"));
                viewer.Drawing = point;
                viewer.UpdateLayout();
                Picture picture = Picture.Of(400, 300, viewer);
                Assert.True(IsRed(picture[200, 150]));
                viewer.View.ScreenToDrawing(200, 150, out double x, out double y);
                Assert.Equal(5000.0, x, 6);
                Assert.Equal(7000.0, y, 6);
            });
        }

        [Fact]
        public void OfFiftyDrawingsShownOneAfterAnotherNoneIsHeld()
        {
            Sta.Run(() =>
            {
                var viewer = new CadViewer();
                Lay(viewer, 200, 150);
                var held = new WeakReference[50];

                for (int i = 0; i < held.Length; i++)
                {
                    held[i] = Show(viewer);
                }

                viewer.Drawing = null;

                for (int i = 0; i < 5; i++)
                {
                    viewer.UpdateLayout();
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                }

                Assert.Equal(0, held.Count(r => r.IsAlive));
            });
        }

        // The app's canvas was once held for good by an event of the whole program, where its Unloaded never came. The viewer
        // listens to none: one loaded, drawn and dropped, never unloaded, is collected.
        [Fact]
        public void AViewerLoadedAndNeverUnloadedIsCollected()
        {
            Sta.Run(() =>
            {
                WeakReference held = LoadOne();

                for (int i = 0; i < 5 && held.IsAlive; i++)
                {
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                }

                Assert.False(held.IsAlive);
            });
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference LoadOne()
        {
            var viewer = new CadViewer { Drawing = Bar() };
            viewer.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            Lay(viewer, 200, 150);
            Picture.Of(200, 150, viewer);
            return new WeakReference(viewer);
        }

        // A drawing opened, readied and shown, and nothing of the test holding it afterwards.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference Show(CadViewer viewer)
        {
            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(null, null, TestDrawings.Text(10, 10, 10, "ABC"), TestDrawings.Line(0, 0, 100, 50))
            );
            CadDrawing.Prepare(document);
            viewer.Drawing = document.GetDisplay(document.ModelSpace);
            viewer.UpdateLayout();
            Picture.Of(200, 150, viewer);
            return new WeakReference(document);
        }

        // Words in a TrueType font, an MTEXT that wraps and a line, in a file.
        private static string Plan()
        {
            string path = Path.Combine(Path.GetTempPath(), "viewer-" + Guid.NewGuid().ToString("N") + ".dxf");
            TestDrawings
                .Drawing(
                    null,
                    null,
                    TestDrawings.Line(0, 0, 200, 100),
                    TestDrawings.Text(10, 60, 10, "Plan of level 2"),
                    TestDrawings.Entity(
                        "MTEXT",
                        "0",
                        256,
                        null,
                        "10",
                        10.0,
                        "20",
                        50.0,
                        "40",
                        8.0,
                        "41",
                        90.0,
                        "71",
                        1,
                        "1",
                        "words that wrap onto several lines"
                    )
                )
                .Save(path);
            return path;
        }

        private static DisplayList2 Read(string path)
        {
            CadDocument document = CadDocument.Open(path);
            CadDrawing.Prepare(document);
            return document.GetDisplay(document.ModelSpace);
        }

        [Fact]
        public void TheListIsReadOnAnotherThreadAndOnlyShownOnTheWindows()
        {
            string path = Plan();

            try
            {
                Sta.Run(() =>
                {
                    CadTrueTypeFonts.WarmUp();
                    int window = Thread.CurrentThread.ManagedThreadId;
                    var viewer = new CadViewer();
                    var frame = new DispatcherFrame();
                    int reader = window;
                    int shown = 0;
                    Exception failed = null;
                    SynchronizationContext.SetSynchronizationContext(
                        new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher)
                    );

                    // As the guide's examples: read on a thread of the pool, set on the window's.
                    async void Show()
                    {
                        try
                        {
                            viewer.Drawing = await Task.Run(() =>
                            {
                                reader = Thread.CurrentThread.ManagedThreadId;
                                return Read(path);
                            });
                            shown = Thread.CurrentThread.ManagedThreadId;
                        }
                        catch (Exception exception)
                        {
                            failed = exception;
                        }

                        frame.Continue = false;
                    }

                    Show();
                    Dispatcher.PushFrame(frame);
                    Assert.Null(failed);
                    Assert.NotEqual(window, reader);
                    Assert.Equal(window, shown);

                    var here = new CadViewer { Drawing = Read(path) };
                    Lay(viewer, 400, 300);
                    Lay(here, 400, 300);
                    Picture one = Picture.Of(400, 300, viewer);
                    Picture other = Picture.Of(400, 300, here);
                    int different = 0;

                    for (int y = 0; y < 300; y++)
                    {
                        for (int x = 0; x < 400; x++)
                        {
                            different += one[x, y] == other[x, y] ? 0 : 1;
                        }
                    }

                    Assert.Equal(0, different);
                    Assert.True(one.Count(c => c != 0x212830) > 500);
                });
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void TwoThreadsEachShowADrawingOfTheirOwnAndTheSameGroup()
        {
            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(null, null, TestDrawings.Text(10, 10, 10, "ABC"), TestDrawings.Line(0, 0, 100, 50))
            );
            CadDrawing.Prepare(document);
            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            DrawingGroup shared = null;
            Sta.Run(() => shared = CadDrawing.ToWpf(list, 2.0, Colors.Black));
            using var both = new Barrier(2);

            void Show()
            {
                both.SignalAndWait();

                for (int i = 0; i < 20; i++)
                {
                    var viewer = new CadViewer { Drawing = list };
                    Lay(viewer, 200, 150);
                    Assert.True(Picture.Of(200, 150, viewer).Count(c => c != 0x212830) > 100);
                    Assert.True(Picture.Of(200, 150, shared, 2.0, 0, 0, Colors.Black).Count(c => c != 0) > 100);
                }
            }

            Thread one = Sta.Start(Show, out Func<Exception> first);
            Thread other = Sta.Start(Show, out Func<Exception> second);
            Sta.Join(one, first);
            Sta.Join(other, second);
        }

        [Fact]
        public void InAnElementHostWithNoWindowAndNoApplicationItShowsTheSamePictureAndIsLetGo()
        {
            Sta.Run(() =>
            {
                Assert.Null(Application.Current);
                var alone = new CadViewer { Drawing = Bar() };
                Lay(alone, 400, 300);
                Picture expected = Picture.Of(400, 300, alone);
                WeakReference held = Hosted(expected);

                for (int i = 0; i < 5 && held.IsAlive; i++)
                {
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                }

                Assert.False(held.IsAlive, "The viewer is still held after its host is disposed.");
            });
        }

        // In a method of its own, so that nothing of the test holds the viewer afterwards.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference Hosted(Picture expected)
        {
            var viewer = new CadViewer();
            var host = new ElementHost { Child = viewer, Size = new System.Drawing.Size(400, 300) };

            // The handle, with no form and nothing shown: what makes the WPF side of the host.
            Assert.NotEqual(IntPtr.Zero, host.Handle);
            viewer.Drawing = Bar();
            host.PerformLayout();
            viewer.UpdateLayout();
            Assert.Null(Window.GetWindow(viewer));

            // The host sizes its child in units of its screen's scale: laid out at 400 by 300 units where that is not 1.
            if (viewer.RenderSize != new Size(400, 300))
            {
                Lay(viewer, 400, 300);
            }

            Picture picture = Picture.Of(400, 300, viewer);
            picture.Save("element-host");
            int different = 0;

            for (int y = 0; y < 300; y++)
            {
                for (int x = 0; x < 400; x++)
                {
                    different += picture[x, y] == expected[x, y] ? 0 : 1;
                }
            }

            Assert.Equal(0, different);

            double before = viewer.View.PixelsPerUnit;
            viewer.RaiseEvent(
                new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 120) { RoutedEvent = UIElement.MouseWheelEvent }
            );
            Assert.Equal(before * 1.2, viewer.View.PixelsPerUnit, 9);

            host.Dispose();
            return new WeakReference(viewer);
        }
    }
}
