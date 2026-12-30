using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A popup a test opens, as a ribbon panel's slide-out or a drop-down list, has a window of its own, which the guard holds
    /// off the screen: nothing of a test is seen there.
    /// </summary>
    public class PopupOffScreenTests
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Rectangle
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out Rectangle rectangle);

        [Fact]
        public void APopupOpenedByATest_LiesOffTheScreen() =>
            PythonWindowKit.OnWindowThread(() =>
            {
                var popup = new Popup
                {
                    Child = new Border { Width = 200, Height = 100 },
                    Placement = PlacementMode.Absolute,
                    HorizontalOffset = 100,
                    VerticalOffset = 100,
                };

                popup.IsOpen = true;
                popup.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

                try
                {
                    var source = (HwndSource)PresentationSource.FromVisual(popup.Child);
                    Assert.True(GetWindowRect(source.Handle, out Rectangle at));
                    Assert.True(at.Left >= NoWindowsGuard.OffScreen, "at " + at.Left);

                    // Moved by WPF again, it stays off.
                    popup.HorizontalOffset = 300;
                    popup.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    Assert.True(GetWindowRect(source.Handle, out at));
                    Assert.True(at.Left >= NoWindowsGuard.OffScreen, "at " + at.Left);
                }
                finally
                {
                    popup.IsOpen = false;
                }
            });
    }
}
