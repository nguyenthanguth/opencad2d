using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using OpenCAD2D.Dcl;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// What shows the DCL dialogs of a window's routines (D329, D330, D334): <see cref="Open"/> makes a
    /// <see cref="DclDialogWindow"/> over the main window (or over the dialog it is a child of) and shows it without
    /// waiting, with the window under it switched off; <see cref="Next"/> shows the tiles' values again and pushes a dispatcher
    /// frame until the user does something; <see cref="Close"/> takes the window away and gives the window under it its input
    /// back. Every call comes on the UI thread, one at a time, as the interpreter's owner thread makes them.
    /// </summary>
    internal sealed class DclWindowHost : IDclHost
    {
        private readonly Func<Window> _main;
        private readonly Action _keyboardToWorkspace;
        private readonly Func<IEnumerable<Window>> _windows;
        private DclMetrics _metrics;
        private int _opened;
        private readonly Dictionary<DclDialog, Shown> _open = new Dictionary<DclDialog, Shown>();

        /// <summary>Makes a host.</summary>
        /// <param name="main">Gives the window the dialogs open over; it may give null, and a window not shown is not used.</param>
        /// <param name="keyboardToWorkspace">Gives the keyboard to the workspace (its canvas, where typing goes to the command line) when a dialog closes and the element that held it cannot take it back; it may be null.</param>
        /// <param name="windows">Gives every window of the app, the ones a dialog switches off while it is shown, as <c>ShowDialog</c> does; null for the windows of <see cref="Application.Current"/>.</param>
        internal DclWindowHost(
            Func<Window> main,
            Action keyboardToWorkspace = null,
            Func<IEnumerable<Window>> windows = null
        )
        {
            _main = main;
            _keyboardToWorkspace = keyboardToWorkspace;
            _windows = windows;
        }

        /// <summary>
        /// Gets the metrics the windows draw with (<see cref="DclDialogWindow.CreateMetrics"/>), so that <c>dimx_tile</c> of OK
        /// gives the 49 the window draws.
        /// </summary>
        public DclMetrics Metrics => _metrics ??= DclDialogWindow.CreateMetrics();

        /// <summary>Gets the windows of the dialogs open now, the oldest first.</summary>
        internal IEnumerable<DclDialogWindow> Windows =>
            _open.Values.OrderBy(shown => shown.Sequence).Select(shown => shown.Window);

        /// <summary>Gives the window of an open dialog; null where none is.</summary>
        /// <param name="dialog">The dialog.</param>
        /// <returns>Its window.</returns>
        internal DclDialogWindow WindowOf(DclDialog dialog) =>
            _open.TryGetValue(dialog, out Shown shown) ? shown.Window : null;

        /// <inheritdoc />
        public void Open(DclDialog dialog)
        {
            Window below =
                dialog.Parent != null && _open.TryGetValue(dialog.Parent, out Shown parent)
                    ? parent.Window
                    : _main?.Invoke();

            if (below != null && !below.IsVisible)
            {
                below = null;
            }

            var window = new DclDialogWindow(dialog);
            var shown = new Shown(window, below, WindowsToSwitchOff(window, below))
            {
                Sequence = ++_opened,
                Held = below == null ? null : Keyboard.FocusedElement as UIElement,
            };
            window.Raised += shown.Add;
            _open[dialog] = shown;

            if (below != null)
            {
                window.Owner = below;
            }

            Place(window, dialog, below);
            window.Refresh();

            // Every other window of the app takes no input while the dialog is shown: DCL dialogs are modal to the app, so a palette
            // cannot start a command under a routine that waits in start_dialog, nor the taskbar close the window under it.
            foreach (Window off in shown.SwitchedOff)
            {
                SetEnabled(off, false);
            }

            window.Show();
            window.Activate();
            window.Refresh();
        }

        /// <inheritdoc />
        public DclEvent Next(DclDialog dialog)
        {
            if (!_open.TryGetValue(dialog, out Shown shown))
            {
                return DclEvent.Escape();
            }

            shown.Window.Refresh();

            if (shown.Events.Count == 0 && !Dispatcher.CurrentDispatcher.HasShutdownStarted)
            {
                shown.Frame = new DispatcherFrame();
                Dispatcher.PushFrame(shown.Frame);
                shown.Frame = null;
            }

            if (shown.Events.Count == 0)
            {
                return DclEvent.Escape();
            }

            DclEvent next = shown.Events[0];
            shown.Events.RemoveAt(0);
            shown.Window.RememberPosition();
            return next;
        }

        /// <inheritdoc />
        public void Close(DclDialog dialog)
        {
            if (!_open.TryGetValue(dialog, out Shown shown))
            {
                return;
            }

            _open.Remove(dialog);
            shown.Window.Raised -= shown.Add;

            // The windows this dialog switched off, in the order it did, have their input back before its window closes, as with
            // ShowDialog, so that closing gives the activation to the owner; the ones off before it opened stay off.
            foreach (Window off in shown.SwitchedOff)
            {
                SetEnabled(off, true);
            }

            shown.Window.Release();

            if (shown.Below != null)
            {
                if (shown.Below.IsVisible)
                {
                    shown.Below.Activate();

                    // Switching the window off took the keyboard from the element that held it, and keys that reach no element of
                    // the window never reach the workspace: Esc would not cancel the routine's next prompt. Where that element cannot
                    // take it back (it was in a popup or another window, or held nothing), the workspace takes it, as AutoCAD
                    // returns to the command line; a dialog over another dialog gives it to the dialog below.
                    bool back = shown.Held != null && shown.Below.IsAncestorOf(shown.Held) && shown.Held.Focus();

                    if (!back && !(shown.Below is DclDialogWindow))
                    {
                        _keyboardToWorkspace?.Invoke();
                    }
                }
            }
        }

        /// <summary>Gives the rectangle a dialog is centred over: the window's own where it is not maximized, else the work area of the monitor the window is on.</summary>
        /// <param name="restored">The window's rectangle, in device-independent units.</param>
        /// <param name="state">The window's state.</param>
        /// <param name="monitorWorkArea">The work area of the window's monitor, in the same units.</param>
        /// <returns>The rectangle to centre over.</returns>
        internal static Rect Around(Rect restored, WindowState state, Rect monitorWorkArea) =>
            state == WindowState.Maximized ? monitorWorkArea : restored;

        // The windows a dialog over this one switches off: the window below (where it takes input) first, then every other visible
        // window of the app that takes input, in the order the app made them.
        private IReadOnlyList<Window> WindowsToSwitchOff(DclDialogWindow shown, Window below)
        {
            var off = new List<Window>();

            if (below != null && below.IsEnabled)
            {
                off.Add(below);
            }

            IEnumerable<Window> all = _windows?.Invoke()
                ?? Application.Current?.Windows.OfType<Window>()
                ?? Enumerable.Empty<Window>();

            foreach (Window other in all)
            {
                if (!ReferenceEquals(other, shown) && other.IsVisible && other.IsEnabled && !off.Contains(other))
                {
                    off.Add(other);
                }
            }

            return off;
        }

        // The window's WPF input and its own: a disabled WPF window still has a working close box and taskbar menu, as
        // ShowDialog leaves none.
        private static void SetEnabled(Window window, bool enabled)
        {
            window.IsEnabled = enabled;
            IntPtr handle = new WindowInteropHelper(window).Handle;

            if (handle != IntPtr.Zero)
            {
                EnableWindow(handle, enabled);
            }
        }

        /// <summary>
        /// Gets the work area (the monitor less the taskbar) of the monitor a window is on, in device-independent units;
        /// the primary monitor's where the window has no handle or the monitor cannot be read.
        /// </summary>
        /// <param name="window">The window whose monitor is queried.</param>
        /// <param name="dpi">The DPI scale used to convert physical pixels to device-independent units.</param>
        /// <returns>The monitor work area in device-independent units.</returns>
        internal static Rect MonitorWorkArea(Window window, DpiScale dpi)
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };

            if (handle == IntPtr.Zero || !GetMonitorInfo(MonitorFromWindow(handle, MonitorDefaultToNearest), ref info))
            {
                return SystemParameters.WorkArea;
            }

            return new Rect(
                info.Work.Left / dpi.DpiScaleX,
                info.Work.Top / dpi.DpiScaleY,
                (info.Work.Right - info.Work.Left) / dpi.DpiScaleX,
                (info.Work.Bottom - info.Work.Top) / dpi.DpiScaleY
            );
        }

        private const int MonitorDefaultToNearest = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct PixelRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public PixelRect Monitor;
            public PixelRect Work;
            public int Flags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hWnd, int flags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnableWindow(IntPtr hWnd, [MarshalAs(UnmanagedType.Bool)] bool enable);

        // The dialog where it was asked for, or centred over the window below it, or over the screen.
        private static void Place(DclDialogWindow window, DclDialog dialog, Window below)
        {
            window.Chrome.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Size size = window.Chrome.DesiredSize;
            DpiScale dpi = VisualTreeHelper.GetDpi(below ?? (Visual)window);
            Rect around =
                below == null
                    ? SystemParameters.WorkArea
                    : Around(
                        new Rect(below.Left, below.Top, below.ActualWidth, below.ActualHeight),
                        below.WindowState,
                        MonitorWorkArea(below, dpi)
                    );
            double left = around.Left + (around.Width - size.Width) / 2;
            double top = around.Top + (around.Height - size.Height) / 2;

            if (dialog.ScreenX.HasValue)
            {
                left = dialog.ScreenX.Value / dpi.DpiScaleX;
            }

            if (dialog.ScreenY.HasValue)
            {
                top = dialog.ScreenY.Value / dpi.DpiScaleY;
            }

            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = left;
            window.Top = top;
        }

        // One dialog being shown: its window, the one under it, what the user did that Next has not given yet.
        private sealed class Shown
        {
            internal Shown(DclDialogWindow window, Window below, IReadOnlyList<Window> switchedOff)
            {
                Window = window;
                Below = below;
                SwitchedOff = switchedOff;
            }

            internal DclDialogWindow Window { get; }

            internal Window Below { get; }

            // The windows that took input when the dialog opened and take none until it closes: the one below first.
            internal IReadOnlyList<Window> SwitchedOff { get; }

            internal int Sequence { get; set; }

            // The element of the window below that held the keyboard when the dialog opened.
            internal UIElement Held { get; set; }

            internal List<DclEvent> Events { get; } = new List<DclEvent>();

            internal DispatcherFrame Frame { get; set; }

            // A slider dragged reports every step: only the last of a run of them for one slider is kept.
            internal void Add(DclEvent dclEvent)
            {
                int last = Events.Count - 1;

                if (
                    last >= 0
                    && dclEvent.Kind == DclEventKind.Tile
                    && dclEvent.Reason == 3
                    && Events[last].Kind == DclEventKind.Tile
                    && Events[last].Reason == 3
                    && string.Equals(Events[last].Key, dclEvent.Key, StringComparison.Ordinal)
                )
                {
                    Events[last] = dclEvent;
                }
                else
                {
                    Events.Add(dclEvent);
                }

                if (Frame != null)
                {
                    Frame.Continue = false;
                }
            }
        }
    }
}
