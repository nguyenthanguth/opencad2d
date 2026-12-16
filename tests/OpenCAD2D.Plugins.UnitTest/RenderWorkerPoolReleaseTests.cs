using System;
using System.Runtime.CompilerServices;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Plugins.UnitTest
{
    /// <summary>
    /// The render worker threads that draw a frame in bands keep nothing of a frame once it is drawn: a drawing that was the last
    /// one drawn on the canvas is freed when it is closed and the memory collected, not held by a worker's last band until some
    /// later frame happens to run on that worker. Every check collects until the drawing is
    /// gone or fails after a fixed number of rounds, with a short pause between rounds so a worker that is just leaving its band is not caught on its way out. The tests are in this project because it also runs on .NET 8, the runtime the
    /// app ships on, where a worker thread's loop runs in unoptimised code and holds on to what it last ran.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class RenderWorkerPoolReleaseTests
    {
        private const int Width = 1200;
        private const int Height = 800;

        /// <summary>A drawing of <paramref name="count"/> short lines on a grid 10 mm apart.</summary>
        private static CadDocument Lines(int count)
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < count; i++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfLine(
                        new GeoPoint3(i % 60 * 10.0, i / 60 * 10.0, 0),
                        new GeoPoint3(i % 60 * 10.0 + 8.0, i / 60 * 10.0 + 4.0, 0)
                    )
                );
            }

            return CadDocument.From(db, "lines.dxf");
        }

        /// <summary>Draws a document in <paramref name="bands"/> bands on <paramref name="renderer"/>, and holds nothing of it afterwards.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Draw(SkiaCanvasRenderer renderer, CadDocument document, int bands)
        {
            var view = new CadView(Width, Height);
            view.ZoomTo(document.GetDisplay(document.ModelSpace).Bounds);

            using (var bitmap = new SKBitmap(new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul)))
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
                Assert.Equal(bands, renderer.LastBands);
            }
        }

        /// <summary>Makes a drawing of <paramref name="count"/> lines, draws it, and returns a reference that does not keep it alive.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference DrawnAndDropped(SkiaCanvasRenderer renderer, int count, int bands)
        {
            CadDocument document = Lines(count);
            Draw(renderer, document, bands);
            return new WeakReference(document);
        }

        /// <summary>Collects up to 20 rounds until the object is gone; true if it went.</summary>
        private static bool Collected(WeakReference reference)
        {
            for (int round = 0; round < 20 && reference.IsAlive; round++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();

                if (reference.IsAlive)
                {
                    System.Threading.Thread.Sleep(10);
                }
            }

            return !reference.IsAlive;
        }

        [Fact]
        public void ADrawingDrawnInBandsIsFreedOnceNothingElseHoldsIt()
        {
            using (var renderer = new SkiaCanvasRenderer())
            {
                WeakReference drawing = DrawnAndDropped(renderer, 6000, 8);
                Assert.True(Collected(drawing), "a render worker still holds the last drawing it drew");
            }
        }

        [Fact]
        public void ADrawingIsFreedAlthoughALaterFrameWithFewerBandsLeavesSomeWorkersIdle()
        {
            using (var renderer = new SkiaCanvasRenderer())
            {
                WeakReference first = DrawnAndDropped(renderer, 6000, 8);
                CadDocument second = Lines(3000);
                Draw(renderer, second, 2);

                Assert.True(Collected(first), "a worker the later frame did not use still holds the first drawing");
                GC.KeepAlive(second);
            }
        }
    }
}
