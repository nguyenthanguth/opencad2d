using System;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Viewer.UnitTest
{
    /// <summary>A picture drawn with no window: its pixels, read back.</summary>
    internal sealed class Picture
    {
        private readonly byte[] _pixels;

        private Picture(BitmapSource bitmap)
        {
            Bitmap = bitmap;
            Width = bitmap.PixelWidth;
            Height = bitmap.PixelHeight;
            _pixels = new byte[Width * Height * 4];
            bitmap.CopyPixels(_pixels, Width * 4, 0);
        }

        public BitmapSource Bitmap { get; }

        public int Width { get; }

        public int Height { get; }

        /// <summary>The colour of a pixel as 0xRRGGBB.</summary>
        public int this[int x, int y]
        {
            get
            {
                int i = (y * Width + x) * 4;
                return (_pixels[i + 2] << 16) | (_pixels[i + 1] << 8) | _pixels[i];
            }
        }

        public static Picture Of(int width, int height, Visual visual)
        {
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            return new Picture(bitmap);
        }

        /// <summary>
        /// A group of <see cref="CadDrawing.ToWpf"/> on its ground, a pixel to <paramref name="scale"/> units, the corner of
        /// the drawing's extents at (<paramref name="left"/>, <paramref name="top"/>).
        /// </summary>
        public static Picture Of(
            int width,
            int height,
            DrawingGroup group,
            double scale,
            double left,
            double top,
            Color ground
        )
        {
            var visual = new DrawingVisual();

            using (DrawingContext context = visual.RenderOpen())
            {
                context.DrawRectangle(new SolidColorBrush(ground), null, new Rect(0, 0, width, height));
                context.PushTransform(new MatrixTransform(scale, 0, 0, scale, left, top));
                context.DrawDrawing(group);
                context.Pop();
            }

            return Of(width, height, visual);
        }

        public static Picture FromRgb(int width, int height, byte[] rgb)
        {
            var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Rgb24, null, rgb, width * 3);
            return new Picture(new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0));
        }

        public int Count(Func<int, bool> test, int x0 = 0, int y0 = 0, int x1 = int.MaxValue, int y1 = int.MaxValue)
        {
            int count = 0;

            for (int y = Math.Max(0, y0); y <= Math.Min(Height - 1, y1); y++)
            {
                for (int x = Math.Max(0, x0); x <= Math.Min(Width - 1, x1); x++)
                {
                    if (test(this[x, y]))
                    {
                        count++;
                    }
                }
            }

            return count;
        }

        /// <summary>Writes the picture as a PNG in the folder of <c>OPENCAD2D_VIEWER_PICTURES</c>, where it is set.</summary>
        public void Save(string name)
        {
            string folder = Environment.GetEnvironmentVariable("OPENCAD2D_VIEWER_PICTURES");

            if (string.IsNullOrEmpty(folder))
            {
                return;
            }

            Directory.CreateDirectory(folder);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(Bitmap));

            using (FileStream file = File.Create(Path.Combine(folder, name + ".png")))
            {
                encoder.Save(file);
            }
        }
    }

    /// <summary>The window (STA) threads of the tests.</summary>
    internal static class Sta
    {
        public static void Run(Action body)
        {
            Thread thread = Start(body, out Func<Exception> failure);
            Join(thread, failure);
        }

        public static Thread Start(Action body, out Func<Exception> failure)
        {
            Exception thrown = null;
            var thread = new Thread(() =>
            {
                try
                {
                    body();
                }
                catch (Exception e)
                {
                    thrown = e;
                }
                finally
                {
                    Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown();
                }
            })
            {
                IsBackground = true,
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            failure = () => thrown;
            return thread;
        }

        public static void Join(Thread thread, Func<Exception> failure)
        {
            Assert.True(thread.Join(TimeSpan.FromSeconds(300)), "The test's thread did not end within 300 seconds.");

            if (failure() != null)
            {
                ExceptionDispatchInfo.Capture(failure()).Throw();
            }
        }
    }
}
