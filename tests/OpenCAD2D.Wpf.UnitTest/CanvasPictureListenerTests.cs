using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The canvas listens for pictures decoded off the window's thread on a static event, without being held by it: one whose
    /// Unloaded never fires, as of a window ended without being closed, is collected.
    /// </summary>
    public sealed class CanvasPictureListenerTests
    {
        [Fact]
        public void ACanvasLoadedAndNeverUnloaded_IsNotKeptByThePictureCache() =>
            TextWindowTextBoxTests.OnSta(() =>
            {
                WeakReference canvas = LoadOne();
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

                for (int i = 0; i < 5 && canvas.IsAlive; i++)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                }

                Assert.False(canvas.IsAlive);
            });

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference LoadOne()
        {
            var canvas = new CadCanvas();
            canvas.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            return new WeakReference(canvas);
        }
    }
}
