using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// WPF tests never register their STA threads with the Windows Text Services Framework (TSF): every thread that activates
    /// TSF loads <c>msctfmonitor.dll</c> and registers a client with <c>MsCtfMonitor</c> (<c>taskhostw.exe</c>), which leaks
    /// gigabytes of private memory across the thousands of offscreen WPF tests. Both entry points—Win32 <c>Imm32</c>/<c>CtfImm</c>
    /// on <c>CreateWindowEx</c> and WPF's <c>MS.Internal.TextServicesLoader</c>—must stay disabled for the test process, and the
    /// shared ribbon harness must shut down each STA thread's dispatcher when the test finishes.
    /// </summary>
    public sealed class WpfTestTsfTests
    {
        [Fact]
        public void WpfTextServicesLoaderReportsNotInstalledInTestProcess()
        {
            Assert.False(WpfTestTsf.ServicesInstalled);
        }

        [Fact]
        public void OffscreenHwndSourceWithFocusedTextBox_RegistersNoTsfThreadManager()
        {
            bool hasThreadManager = false;
            bool wpfActivated = false;

            PythonWindowKit.OnWindowThread(() =>
            {
                var box = new TextBox { Text = "LINE 0,0 100,100" };
                using (HwndSource source = PythonWindowKit.Host(box, 400, 100))
                {
                    box.Focus();
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    hasThreadManager = WpfTestTsf.CurrentThreadHasThreadManager();
                    wpfActivated = WpfTestTsf.CurrentThreadActivatedWpfTextServices();
                }
            });

            Assert.False(hasThreadManager);
            Assert.False(wpfActivated);
            Assert.Empty(WpfTestTsf.LoadedMonitorModules());
        }

        [Fact]
        public void OffscreenWindowWithFocusedTextBox_RegistersNoTsfThreadManager()
        {
            bool hasThreadManager = false;
            bool wpfActivated = false;

            PythonWindowKit.OnWindowThread(() =>
            {
                var box = new TextBox { Text = "LINE 0,0 100,100" };
                var window = new Window
                {
                    Width = 400,
                    Height = 300,
                    Left = NoWindowsGuard.OffScreen,
                    Top = NoWindowsGuard.OffScreen,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                    Content = box,
                };
                window.Show();

                try
                {
                    box.Focus();
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    hasThreadManager = WpfTestTsf.CurrentThreadHasThreadManager();
                    wpfActivated = WpfTestTsf.CurrentThreadActivatedWpfTextServices();
                }
                finally
                {
                    window.Close();
                }
            });

            Assert.False(hasThreadManager);
            Assert.False(wpfActivated);
            Assert.Empty(WpfTestTsf.LoadedMonitorModules());
        }

        [Fact]
        public void RibbonTabHarnessOnTab_RegistersNoTsfAndShutsDownItsDispatcher()
        {
            bool hasThreadManager = false;
            Dispatcher used = null;

            RibbonTabHarness.OnTab(
                model => model.ManageTab,
                RibbonTabHarness.Full,
                (model, workspace, strip) =>
                {
                    used = workspace.Dispatcher;
                    hasThreadManager = WpfTestTsf.CurrentThreadHasThreadManager();
                }
            );

            Assert.False(hasThreadManager);
            Assert.NotNull(used);
            Assert.True(used.HasShutdownFinished);
            Assert.Empty(WpfTestTsf.LoadedMonitorModules());
        }
    }
}
