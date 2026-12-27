using System;
using System.IO.Packaging;
using System.Reflection;
using System.Windows;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A window carried to a monitor of another scale, with no window shown: the views kept of the other drawings take the new
    /// scale with the one shown.
    /// </summary>
    public sealed class KeptViewMonitorScaleTests
    {
        [Fact]
        public void TheViewKeptOfAnotherDrawingShowsTheSamePartOfItOnTheNewMonitor()
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    _ = PackUriHelper.UriSchemePack;
                    var model = new MainViewModel();
                    var workspace = new CadWorkspace { DataContext = model };
                    workspace.Measure(new Size(1600, 960));
                    workspace.Arrange(new Rect(0, 0, 1600, 960));
                    workspace.UpdateLayout();
                    model.NewDrawing();
                    CadView first = model.View;
                    first.ZoomToHeight(10, 20, 100);
                    model.NewDrawing();
                    workspace.UpdateLayout();
                    CadView second = model.View;
                    Assert.NotSame(first, second);
                    double kept = first.PixelsPerUnit;
                    double shown = second.PixelsPerUnit;

                    // WPF tells the canvas of its new scale by OnDpiChanged, which SetRootDpi raises for a root alone.
                    var canvas = (CadCanvas)workspace.FindName("CanvasView");
                    typeof(CadCanvas)
                        .GetMethod("OnDpiChanged", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(canvas, new object[] { new DpiScale(1.0, 1.0), new DpiScale(1.5, 1.5) });

                    Assert.Equal(shown * 1.5, second.PixelsPerUnit, 9);
                    Assert.Equal(kept * 1.5, first.PixelsPerUnit, 9);
                    Assert.Equal(10.0, first.CenterX, 9);
                    Assert.Equal(20.0, first.CenterY, 9);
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
    }
}
