using System;
using System.IO;
using System.IO.Packaging;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A window and a canvas carried to a monitor of another scale, with no window shown: the app says it is aware of each
    /// monitor's scale, a window placed is given its rectangle in pixels, the canvas keeps the part of the drawing it shows, and
    /// a maximised window keeps its workspace inside the screen by the width of the resize border.
    /// </summary>
    public sealed class MonitorScaleTests
    {
        private static void OnSta(Action test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    _ = PackUriHelper.UriSchemePack;
                    test();
                }
                catch (Exception e)
                {
                    failure = e;
                }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            thread.Join();
            Assert.Null(failure);
        }

        [Fact]
        public void TheAppSaysItIsAwareOfTheScaleOfEachMonitor()
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);

            while (folder != null && !File.Exists(Path.Combine(folder.FullName, "OpenCAD2D.slnx")))
            {
                folder = folder.Parent;
            }

            string app = Path.Combine(folder.FullName, "src", "OpenCAD2D.App");

            Assert.Contains("PerMonitorV2", File.ReadAllText(Path.Combine(app, "app.manifest")));
            Assert.Contains(
                "<ApplicationManifest>app.manifest</ApplicationManifest>",
                File.ReadAllText(Path.Combine(app, "OpenCAD2D.App.csproj"))
            );
        }

        [Theory]
        // A scale of 2 where the window's own is the screen's: what a window that lands on another monitor meets.
        [InlineData(1.0)]
        [InlineData(2.0)]
        public void APlacedWindowIsGivenItsRectangleInPixels(double placedBy)
        {
            OnSta(() =>
            {
                var window = new Window();

                try
                {
                    double own = VisualTreeHelper.GetDpi(window).DpiScaleX;

                    CadWindowPlacer.Apply(window, new CadFittedWindow(120, 90, 700, 500, false), own * placedBy);
                    IntPtr handle = new WindowInteropHelper(window).EnsureHandle();

                    Assert.True(GetWindowRect(handle, out Rectangle at));
                    Assert.Equal((120, 90, 820, 590), (at.Left, at.Top, at.Right, at.Bottom));
                    Assert.Equal(WindowState.Normal, window.WindowState);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void APlacedMaximisedWindowIsStillMaximisedOnceItHasAHandle()
        {
            OnSta(() =>
            {
                var window = new Window();

                try
                {
                    double scale = VisualTreeHelper.GetDpi(window).DpiScaleX;

                    CadWindowPlacer.Apply(window, new CadFittedWindow(120, 90, 700, 500, true), scale);
                    new WindowInteropHelper(window).EnsureHandle();

                    Assert.Equal(WindowState.Maximized, window.WindowState);
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void ACanvasCarriedToAMonitorOfAnotherScaleShowsTheSamePartOfTheDrawing()
        {
            OnSta(() =>
            {
                var view = new CadView(800, 600);
                view.ZoomToHeight(10, 20, 100);
                var canvas = new CadCanvas { View = view };

                try
                {
                    double before = view.PixelsPerUnit;

                    VisualTreeHelper.SetRootDpi(canvas, new DpiScale(1.5, 1.5));

                    Assert.Equal(before * 1.5, view.PixelsPerUnit, 9);
                    Assert.Equal(10.0, view.CenterX, 9);
                    Assert.Equal(20.0, view.CenterY, 9);
                }
                finally
                {
                    canvas.Dispose();
                }
            });
        }

        [Theory]
        // 4 and 4 pixels at 96 dots per inch, 8 units of the window; the pixels Windows gives at 144 come to about as many.
        [InlineData(1.0, 8.0, 8.0)]
        [InlineData(1.5, 7.0, 8.5)]
        public void AMaximisedWindowIsKeptInByItsResizeBorder(double scale, double least, double most)
        {
            Assert.InRange(CadAppWindow.ResizeBorder(new DpiScale(scale, scale)), least, most);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rectangle
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr window, out Rectangle rectangle);
    }
}
