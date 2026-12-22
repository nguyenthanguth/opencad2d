using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The plot preview draws the plot once for a view and lets that picture follow the pan and the zoom (PB-12): every step of
    /// a pan drew the plot again, 0.54 seconds a frame for a plan of 288 000 items, and 2.06 seconds with transparency on. At rest
    /// the preview is the plot as it was always drawn, pixel for pixel.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class PlotPreviewPictureTests
    {
        private const int Width = 900;
        private const int Height = 600;

        private static void OnSta(Action work)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    work();
                }
                catch (Exception exception)
                {
                    failure = exception;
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

        /// <summary>A plan of <paramref name="lines"/> lines and as many circles across 20 000 by 12 000, and one text.</summary>
        private static CadDocument Plan(int lines)
        {
            var database = new DxfDatabase("AC1027");
            database.TextStyleTable["Standard"].Font = new DxfFontDescriptor("Arial", false, false, 0, 34);
            var random = new Random(5);

            for (int i = 0; i < lines; i++)
            {
                double x = random.Next(0, 19000);
                double y = random.Next(0, 11000);
                var line = new DxfLine(
                    new GeoPoint3(x, y, 0),
                    new GeoPoint3(x + random.Next(50, 900), y + random.Next(-400, 400), 0)
                );
                line.ColorIndex = 1 + i % 7;
                database.ModelSpace.AppendEntity(line);
                database.ModelSpace.AppendEntity(
                    new DxfCircle(
                        new GeoPoint3(random.Next(0, 20000), random.Next(0, 12000), 0),
                        GeoVector3.ZAxis,
                        20 + random.Next(0, 80)
                    )
                );
            }

            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "ROOM 1",
                    Position = new GeoPoint3(9000, 6000, 0),
                    Height = 400,
                }
            );
            return CadDocument.From(database, "preview-picture.dxf");
        }

        private static PlotPreviewCanvas CanvasOf(CadDocument document, PlotPreviewViewModel model = null)
        {
            model = model
                ?? new PlotPreviewViewModel(
                    document,
                    document.ModelSpace,
                    new CadPlotSettings { Area = CadPlotArea.Extents, FitToPaper = true },
                    DisplayBox.Empty
                );
            model.ZoomOriginal(Width, Height);
            return new PlotPreviewCanvas { Model = model };
        }

        private static byte[] Bytes(SKBitmap bitmap)
        {
            var bytes = new byte[bitmap.ByteCount];
            System.Runtime.InteropServices.Marshal.Copy(bitmap.GetPixels(), bytes, 0, bytes.Length);
            return bytes;
        }

        [Fact]
        public void ThePanStepsOfAPreview_DoNotDrawThePlotAgain_OnlyTheRestDoes()
        {
            OnSta(() =>
            {
                CadDocument document = Plan(300);
                PlotPreviewCanvas canvas = CanvasOf(document);

                canvas.Present(Width, Height, false).Dispose();
                Assert.Equal(1, canvas.RenderCount);

                for (int step = 0; step < 12; step++)
                {
                    canvas.Model.PanBy(9, 4);

                    using (SKBitmap shown = canvas.Present(Width, Height, true))
                    {
                        Assert.Equal(Width, shown.Width);
                    }
                }

                Assert.Equal(1, canvas.RenderCount);

                canvas.Present(Width, Height, false).Dispose();
                Assert.Equal(2, canvas.RenderCount);

                // At rest again, with nothing moved: the picture is kept.
                canvas.Present(Width, Height, false).Dispose();
                Assert.Equal(2, canvas.RenderCount);
            });
        }

        [Fact]
        public void TheWheelAndARealTimeZoom_FollowThePicture_Too()
        {
            OnSta(() =>
            {
                CadDocument document = Plan(300);
                PlotPreviewCanvas canvas = CanvasOf(document);
                canvas.Present(Width, Height, false).Dispose();

                canvas.Model.ZoomAt(300, 200, 1.25, Width, Height);
                canvas.Present(Width, Height, true).Dispose();
                canvas.Model.ZoomAt(Width / 2.0, Height / 2.0, 0.8, Width, Height);
                canvas.Present(Width, Height, true).Dispose();

                Assert.Equal(1, canvas.RenderCount);
            });
        }

        [Fact]
        public void APanStep_IsThePictureOfTheRestMovedByWholePixels_WithTheGroundBehindIt()
        {
            OnSta(() =>
            {
                CadDocument document = Plan(300);
                PlotPreviewCanvas canvas = CanvasOf(document);

                using (SKBitmap before = canvas.Present(Width, Height, false))
                {
                    canvas.Model.PanBy(40, 25);

                    using (SKBitmap after = canvas.Present(Width, Height, true))
                    {
                        int compared = 0;

                        for (int y = 0; y < Height - 25; y += 3)
                        {
                            for (int x = 0; x < Width - 40; x += 3)
                            {
                                Assert.Equal(before.GetPixel(x, y), after.GetPixel(x + 40, y + 25));
                                compared++;
                            }
                        }

                        Assert.True(compared > 50000);

                        // The strip the picture left uncovered is the ground of the window.
                        Assert.Equal(new SKColor(0x5B, 0x65, 0x73), after.GetPixel(10, 10));
                        Assert.Equal(new SKColor(0x5B, 0x65, 0x73), after.GetPixel(300, 10));
                        Assert.Equal(new SKColor(0x5B, 0x65, 0x73), after.GetPixel(10, 300));
                    }
                }
            });
        }

        [Fact]
        public void AtRest_ThePreviewIsTheFrameDrawnFromTheStart_PixelForPixel_AfterAnyPanAndZoom()
        {
            OnSta(() =>
            {
                CadDocument document = Plan(300);
                PlotPreviewCanvas canvas = CanvasOf(document);
                canvas.Present(Width, Height, false).Dispose();

                canvas.Model.PanBy(120, -75);
                canvas.Present(Width, Height, true).Dispose();
                canvas.Model.ZoomAt(450, 300, 2.0, Width, Height);
                canvas.Present(Width, Height, true).Dispose();
                canvas.Model.PanBy(-33, 17);
                canvas.Present(Width, Height, true).Dispose();

                byte[] atRest;

                using (SKBitmap rest = canvas.Present(Width, Height, false))
                {
                    atRest = Bytes(rest);
                }

                // The same view in a canvas that has never drawn the plot, by the way the preview was drawn before.
                var fresh = new PlotPreviewCanvas { Model = canvas.Model };

                using (SKBitmap drawn = fresh.Draw(Width, Height))
                {
                    Assert.Equal(Bytes(drawn), atRest);
                }

                Assert.Equal(2, canvas.RenderCount);
            });
        }

        [Fact]
        public void TheFrameOfAZoomWindow_IsDrawnOverThePicture_WithoutDrawingThePlotAgain_AndIsNotKeptInIt()
        {
            OnSta(() =>
            {
                CadDocument document = Plan(300);
                PlotPreviewCanvas canvas = CanvasOf(document);
                canvas.Model.Mode = PlotPreviewMode.ZoomWindow;
                byte[] plain;

                using (SKBitmap rest = canvas.Present(Width, Height, false))
                {
                    plain = Bytes(rest);
                }

                var from = typeof(PlotPreviewCanvas).GetField(
                    "_from",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
                );
                var to = typeof(PlotPreviewCanvas).GetField(
                    "_to",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
                );
                from.SetValue(canvas, (System.Windows.Point?)new System.Windows.Point(100, 100));
                to.SetValue(canvas, new System.Windows.Point(400, 300));

                using (SKBitmap banded = canvas.Present(Width, Height, false))
                {
                    Assert.Equal(new SKColor(0x3D, 0x9B, 0xFF), banded.GetPixel(100, 200));
                    Assert.NotEqual(plain, Bytes(banded));
                }

                Assert.Equal(1, canvas.RenderCount);

                from.SetValue(canvas, null);

                using (SKBitmap again = canvas.Present(Width, Height, false))
                {
                    Assert.Equal(plain, Bytes(again));
                }

                Assert.Equal(1, canvas.RenderCount);
            });
        }

        [Fact]
        public void AnotherPreview_OrAnotherWindowSize_DrawsThePlotAgain()
        {
            OnSta(() =>
            {
                CadDocument document = Plan(100);
                PlotPreviewCanvas canvas = CanvasOf(document);
                canvas.Present(Width, Height, false).Dispose();

                // A window of another size while the sheet moves: the picture does not fit it, the plot is drawn.
                canvas.Present(Width + 50, Height, true).Dispose();
                Assert.Equal(2, canvas.RenderCount);

                canvas.Model = new PlotPreviewViewModel(
                    document,
                    document.ModelSpace,
                    new CadPlotSettings { Area = CadPlotArea.Extents, FitToPaper = true },
                    DisplayBox.Empty
                );
                canvas.Model.ZoomOriginal(Width + 50, Height);
                canvas.Present(Width + 50, Height, true).Dispose();
                Assert.Equal(3, canvas.RenderCount);
            });
        }

        /// <summary>Lets the dispatcher of the thread run for a while, as the window's would: timers fall due.</summary>
        private static void Pump(int milliseconds)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(DispatcherPriority.Normal)
            {
                Interval = TimeSpan.FromMilliseconds(milliseconds),
            };
            timer.Tick += (sender, e) =>
            {
                timer.Stop();
                frame.Continue = false;
            };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        private static PlotPreviewCanvas Arranged(PlotPreviewCanvas canvas)
        {
            canvas.Measure(new Size(Width, Height));
            canvas.Arrange(new Rect(0, 0, Width, Height));
            return canvas;
        }

        private static void HoldTheButton(PlotPreviewCanvas canvas, bool held)
        {
            typeof(PlotPreviewCanvas)
                .GetField("_from", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(canvas, held ? (Point?)new Point(100, 100) : null);
        }

        [Fact]
        public void AfterTheWheelStops_TheSheetIsStill_AndThePlotIsDrawnAgain()
        {
            OnSta(() =>
            {
                CadDocument document = Plan(100);
                PlotPreviewCanvas canvas = Arranged(CanvasOf(document));
                canvas.Present(Width, Height, false).Dispose();

                canvas.Wheel(new Point(300, 200), 120);

                Assert.True(canvas.IsMoving);
                Assert.True(canvas.IsSettling);
                canvas.Present(Width, Height, canvas.IsMoving).Dispose();
                Assert.Equal(1, canvas.RenderCount);

                Pump(400);

                Assert.False(canvas.IsMoving);
                Assert.False(canvas.IsSettling);
                canvas.Present(Width, Height, canvas.IsMoving).Dispose();
                Assert.Equal(2, canvas.RenderCount);
            });
        }

        [Fact]
        public void ADragHeldStill_IsNotSettledByTheClock_OnlyByTheButton()
        {
            OnSta(() =>
            {
                CadDocument document = Plan(100);
                PlotPreviewCanvas canvas = Arranged(CanvasOf(document));
                canvas.Present(Width, Height, false).Dispose();
                HoldTheButton(canvas, true);

                canvas.DragTo(new Point(130, 110));

                Assert.True(canvas.IsMoving);
                Assert.False(canvas.IsSettling);

                Pump(400);

                Assert.True(canvas.IsMoving);
                canvas.Present(Width, Height, canvas.IsMoving).Dispose();
                Assert.Equal(1, canvas.RenderCount);

                HoldTheButton(canvas, false);
                canvas.Settle();

                Assert.False(canvas.IsMoving);
                canvas.Present(Width, Height, canvas.IsMoving).Dispose();
                Assert.Equal(2, canvas.RenderCount);
            });
        }

        [Fact]
        public void AWheelTurnedUnderAHeldButton_LeavesTheSettlingToTheButton()
        {
            OnSta(() =>
            {
                CadDocument document = Plan(100);
                PlotPreviewCanvas canvas = Arranged(CanvasOf(document));
                canvas.Present(Width, Height, false).Dispose();
                HoldTheButton(canvas, true);

                canvas.Wheel(new Point(300, 200), 120);
                Pump(400);

                Assert.True(canvas.IsMoving);
                Assert.False(canvas.IsSettling);

                HoldTheButton(canvas, false);
                canvas.Settle();
                Assert.False(canvas.IsMoving);
            });
        }

        [Fact]
        public void WhenThePreviewIsUnloaded_TheTimerIsStopped_AndNoRedrawIsOwed()
        {
            OnSta(() =>
            {
                CadDocument document = Plan(100);
                PlotPreviewCanvas canvas = Arranged(CanvasOf(document));
                canvas.Present(Width, Height, false).Dispose();
                canvas.Wheel(new Point(300, 200), 120);
                Assert.True(canvas.IsSettling);

                canvas.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));

                Assert.False(canvas.IsSettling);
                Assert.False(canvas.IsMoving);
                Pump(300);
                Assert.False(canvas.IsMoving);
            });
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TwelvePanStepsOfALargePlan_TakeUnderASecond_WhereTwelveDrawsOfThePlotTakeOver()
        {
            OnSta(() =>
            {
                // A plan whose plot takes about 0.3 seconds to draw: twelve draws are over three seconds, twelve pan steps a few
                // hundredths. The limit is a second: the draws are over twice it, the steps under half of it.
                CadDocument document = Plan(120000);
                PlotPreviewCanvas canvas = CanvasOf(document);
                canvas.Present(Width, Height, false).Dispose();
                canvas.Present(Width, Height, false).Dispose();

                var watch = System.Diagnostics.Stopwatch.StartNew();

                for (int step = 0; step < 12; step++)
                {
                    canvas.Model.PanBy(9, 4);
                    canvas.Present(Width, Height, true).Dispose();
                }

                watch.Stop();
                Assert.True(
                    watch.Elapsed.TotalSeconds < 1.0,
                    "Twelve pan steps took " + watch.Elapsed.TotalSeconds.ToString("0.00") + " s."
                );
                Assert.Equal(1, canvas.RenderCount);
            });
        }
    }
}
