using System;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using OpenCAD2D.Wpf;
using Xunit;
using Path = System.IO.Path;
using Window = System.Windows.Window;

namespace OpenCAD2D.Mgd.UnitTest
{
    // A view model a window has taken asks for its dialogs for real. Those of the app fail a test instead of showing.
    [Collection(DrawingCollection.Name)]
    public sealed class DialogGuardTests
    {
        [Fact]
        public void A_drawing_with_a_missing_shx_shows_no_dialog_in_a_window_that_forgot_its_hook()
        {
            using var built = new BuiltTool();
            string file = built.At("missing.dxf");
            var database = new DxfDatabase("AC1027");
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Dims", FileName = "nosuchfont.shx" });
            database.Save(file);
            bool shown = false;
            Exception thrown = null;

            WindowTests.InWindow(() =>
            {
                var model = new MainViewModel { SettingsPath = built.At("settings.json") };
                var workspace = new CadWorkspace { DataContext = model };

                // Where nothing stops it, the dialog waits for a person: this closes it, and says that it showed.
                var watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
                watch.Tick += (s, e) =>
                {
                    foreach (Window window in ComponentWindows())
                    {
                        shown |= IsWindowVisible(new System.Windows.Interop.WindowInteropHelper(window).Handle);
                        window.Close();
                    }
                };
                watch.Start();

                try
                {
                    model.Open(file);
                }
                catch (Exception exception)
                {
                    thrown = exception;
                }
                finally
                {
                    watch.Stop();
                    GC.KeepAlive(workspace);
                }
            });

            Assert.False(shown, "the Missing SHX dialog was shown");
            Assert.Contains("A test showed a real window", thrown?.ToString() ?? string.Empty);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);

        // The windows of this thread, those of no Application.
        private static Window[] ComponentWindows() =>
            System
                .Windows.PresentationSource.CurrentSources.OfType<System.Windows.Interop.HwndSource>()
                .Where(s => !s.IsDisposed && s.CheckAccess())
                .Select(s => s.RootVisual)
                .OfType<Window>()
                .ToArray();
    }
}
