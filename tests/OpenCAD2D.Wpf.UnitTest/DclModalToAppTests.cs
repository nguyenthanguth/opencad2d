using System;
using System.IO.Packaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using OpenCAD2D.Dcl;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A DCL dialog is modal to the whole app, as AutoCAD's are (R12): every other window of the app, a floating palette as well as
    /// the main window, takes no input while a dialog is shown (as <c>ShowDialog</c> leaves them), and has it again when the dialog
    /// closes, the nested dialogs closing from the inside out; and a dialog over a maximized window is centred on that window's
    /// monitor, not the primary one.
    /// </summary>
    public sealed class DclModalToAppTests
    {
        private const string Kit = """
            ghedit : dialog {
                label = "Edit text";
                : edit_box { label = "Text:"; key = "text"; edit_width = 20; }
                ok_cancel;
            }
            ghplain : dialog {
                label = "Plain";
                : button { key = "b1"; label = "One"; }
                ok_cancel;
            }
            """;

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowEnabled(IntPtr hWnd);

        private static DclDialog Make(string name, DclDialog parent = null)
        {
            DclFile file = DclParser.Parse(Kit, @"C:\dcl\kit.dcl", null);
            var dialog = new DclDialog(file.NewDialog(name), 1, name, parent);
            dialog.Initialise();
            dialog.ScreenX = 30000;
            dialog.ScreenY = 30000;
            return dialog;
        }

        private static void OnSta(Action test)
        {
            Exception failure = null;
            var thread = new Thread(() =>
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
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            Assert.Null(failure);
        }

        private static Window Shown(double left)
        {
            var window = new Window
            {
                Width = 200,
                Height = 150,
                Left = left,
                Top = 30100,
                ShowInTaskbar = false,
            };
            window.Show();
            return window;
        }

        private static bool OsEnabled(Window window) => IsWindowEnabled(new WindowInteropHelper(window).Handle);

        [Fact]
        public void AnotherWindowOfTheApp_TakesNoInputWhileADialogIsShown_AndHasItAgainWhenItCloses()
        {
            OnSta(() =>
            {
                Window main = Shown(30100);
                Window palette = Shown(30400);
                var hidden = new Window
                {
                    Width = 100,
                    Height = 100,
                    ShowInTaskbar = false,
                };
                var host = new DclWindowHost(() => main, null, () => new[] { main, palette, hidden });
                DclDialog dialog = Make("ghedit");

                host.Open(dialog);

                Assert.False(main.IsEnabled);
                Assert.False(OsEnabled(main));
                Assert.False(palette.IsEnabled);
                Assert.False(OsEnabled(palette));
                Assert.True(host.WindowOf(dialog).IsEnabled);
                Assert.True(OsEnabled(host.WindowOf(dialog)));
                Assert.True(hidden.IsEnabled);

                host.Close(dialog);

                Assert.True(main.IsEnabled);
                Assert.True(OsEnabled(main));
                Assert.True(palette.IsEnabled);
                Assert.True(OsEnabled(palette));
                main.Close();
                palette.Close();
            });
        }

        [Fact]
        public void TheWindowsHaveTheirInputBack_BeforeTheDialogWindowCloses()
        {
            // As ShowDialog does: where the owner is still off as the dialog closes, Windows activates some other app's window.
            OnSta(() =>
            {
                Window main = Shown(30100);
                Window palette = Shown(30400);
                var host = new DclWindowHost(() => main, null, () => new[] { main, palette });
                DclDialog dialog = Make("ghedit");
                host.Open(dialog);
                bool mainOnAtClose = false;
                bool paletteOnAtClose = false;
                host.WindowOf(dialog).Closing += (sender, e) =>
                {
                    mainOnAtClose = main.IsEnabled && OsEnabled(main);
                    paletteOnAtClose = palette.IsEnabled && OsEnabled(palette);
                };

                host.Close(dialog);

                Assert.True(mainOnAtClose);
                Assert.True(paletteOnAtClose);
                main.Close();
                palette.Close();
            });
        }

        [Fact]
        public void AWindowThatWasOffBeforeTheDialog_IsStillOffAfterIt()
        {
            OnSta(() =>
            {
                Window main = Shown(30100);
                Window busy = Shown(30400);
                busy.IsEnabled = false;
                var host = new DclWindowHost(() => main, null, () => new[] { main, busy });
                DclDialog dialog = Make("ghedit");

                host.Open(dialog);
                host.Close(dialog);

                Assert.True(main.IsEnabled);
                Assert.False(busy.IsEnabled);
                main.Close();
                busy.Close();
            });
        }

        [Fact]
        public void NestedDialogs_SwitchTheAppOffOnce_AndGiveItBackOnlyWhenTheOutermostCloses()
        {
            OnSta(() =>
            {
                Window main = Shown(30100);
                Window palette = Shown(30400);
                var host = new DclWindowHost(() => main, null, () => new[] { main, palette });
                DclDialog outer = Make("ghedit");
                host.Open(outer);
                DclDialog inner = Make("ghplain", outer);
                host.Open(inner);
                DclDialogWindow outerWindow = host.WindowOf(outer);
                DclDialogWindow innerWindow = host.WindowOf(inner);

                Assert.False(outerWindow.IsEnabled);
                Assert.True(innerWindow.IsEnabled);

                host.Close(inner);

                Assert.True(outerWindow.IsEnabled);
                Assert.True(OsEnabled(outerWindow));
                Assert.False(main.IsEnabled);
                Assert.False(OsEnabled(palette));

                host.Close(outer);

                Assert.True(main.IsEnabled);
                Assert.True(OsEnabled(main));
                Assert.True(palette.IsEnabled);
                main.Close();
                palette.Close();
            });
        }

        [Fact]
        public void AMaximizedWindowOnASecondMonitor_HasTheDialogCentredOnThatMonitor()
        {
            // The second monitor sits right of a primary one 1920 wide; a window not maximized is centred on itself.
            var second = new Rect(1920, 0, 2560, 1400);
            var restored = new Rect(2100, 100, 800, 600);

            Rect maximized = DclWindowHost.Around(restored, WindowState.Maximized, second);
            Rect normal = DclWindowHost.Around(restored, WindowState.Normal, second);

            Assert.Equal(second, maximized);
            Assert.Equal(restored, normal);
        }
    }
}
