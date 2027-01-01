using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using GeometryHelper;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Puts the main window back where it was closed and notes where it stands as it closes: <see cref="Restore"/> before the
    /// window is shown, <see cref="Capture"/> as it closes. The rectangle is kept in pixels of the virtual screen and the
    /// monitors are read as work areas in the same pixels, so that a monitor removed, or a lower resolution, is seen (the fit is
    /// <see cref="CadWindowFit"/>). The window itself is placed in device-independent units, the pixels divided by the scale it
    /// has before it is shown, and once it has a handle the rectangle is given in pixels again, which a monitor of another scale
    /// does not change.
    /// </summary>
    internal static class CadWindowPlacer
    {
        /// <summary>
        /// Puts a window where the settings say it stood, fitted to the monitors there are now: its rectangle set, and maximised
        /// where it was. Nothing is done where no placement is kept (the window then opens at its own size in the middle of the
        /// screen) or no monitor is found. The window is never made minimised. Called before the window is shown.
        /// </summary>
        /// <param name="window">The window, not yet shown.</param>
        /// <param name="saved">The placement saved at the last close; null for none.</param>
        /// <returns>True when <paramref name="saved"/> was fitted and applied; otherwise false.</returns>
        internal static bool Restore(Window window, CadWindowPlacement saved)
        {
            if (saved == null)
            {
                return false;
            }

            double scale = ScaleOf(window);
            int minWidth = (int)Math.Ceiling(window.MinWidth * scale);
            int minHeight = (int)Math.Ceiling(window.MinHeight * scale);

            if (CadWindowFit.TryFit(saved, Monitors(), scale, minWidth, minHeight, out CadFittedWindow fitted))
            {
                Apply(window, fitted, scale);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Puts the main window where it opens at the first start, when no placement is kept: maximised on the main monitor, with the
        /// rectangle it goes back to inside the work area (<see cref="CadWindowFit.TryFirstRun"/>), so that its caption is never above
        /// the top of a small or a scaled screen. Nothing is done where no monitor is found. Called before the window is shown.
        /// </summary>
        /// <param name="window">The window, not yet shown.</param>
        /// <returns>True when the window was placed; otherwise false.</returns>
        internal static bool FirstRun(Window window)
        {
            double scale = ScaleOf(window);
            int designWidth = (int)Math.Ceiling(window.Width * scale);
            int designHeight = (int)Math.Ceiling(window.Height * scale);
            int minWidth = (int)Math.Ceiling(window.MinWidth * scale);
            int minHeight = (int)Math.Ceiling(window.MinHeight * scale);

            if (
                CadWindowFit.TryFirstRun(
                    Monitors(),
                    designWidth,
                    designHeight,
                    minWidth,
                    minHeight,
                    out CadFittedWindow fitted
                )
            )
            {
                Apply(window, fitted, scale);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Sets a window to a fitted rectangle: placed by hand (not in the middle of the screen), the rectangle given in
        /// device-independent units, and either normal or maximised, which keeps the rectangle as the one it is restored to.
        /// </summary>
        /// <param name="window">The window, not yet shown.</param>
        /// <param name="fitted">Where it opens, in pixels.</param>
        /// <param name="scale">The scale of the screen, 1 for 96 dpi.</param>
        internal static void Apply(Window window, CadFittedWindow fitted, double scale)
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = fitted.Left / scale;
            window.Top = fitted.Top / scale;
            window.Width = fitted.Width / scale;
            window.Height = fitted.Height / scale;
            window.WindowState = fitted.IsMaximized ? WindowState.Maximized : WindowState.Normal;

            // The app is aware of each monitor's scale: a window that lands on a monitor of another scale than the one it was
            // placed by is sized again by that scale. The rectangle is given in pixels once the window has a handle, twice, for
            // the first may move it to the other monitor and have it sized for that one.
            void Pin(object sender, EventArgs e)
            {
                window.SourceInitialized -= Pin;
                IntPtr handle = new WindowInteropHelper(window).Handle;
                WindowState state = window.WindowState;
                window.WindowState = WindowState.Normal;

                for (int i = 0; i < 2; i++)
                {
                    SetWindowPos(
                        handle,
                        IntPtr.Zero,
                        fitted.Left,
                        fitted.Top,
                        fitted.Width,
                        fitted.Height,
                        NoZOrder | NoActivate
                    );
                }

                window.WindowState = state;
            }

            window.SourceInitialized += Pin;
        }

        /// <summary>
        /// The window is closing: where it stands is kept in the settings in use and saved, unless the close was cancelled (at the
        /// question about drawings with changes), which keeps and writes nothing. Where the settings file is there and reads, it is read
        /// again and only <c>mainWindow</c> is changed in it, so that what a second running copy of the app saved since this one
        /// started is not written over by this one's older copy of the settings. The settings in use are written instead where there
        /// is no file, where the file does not parse (the defaults would then be written over it), and where a save of this run failed
        /// (<see cref="MainViewModel.SettingsSaveFailed"/>).
        /// </summary>
        /// <param name="model">The view model whose settings keep the placement and are saved to its settings file.</param>
        /// <param name="e">The closing event; a cancelled one keeps nothing.</param>
        /// <param name="capture">Gives where the window stands, as <see cref="Capture"/> does; not asked for a cancelled close.</param>
        internal static void OnClosing(MainViewModel model, CancelEventArgs e, Func<CadWindowPlacement> capture)
        {
            CadWindowPlacement placement = e.Cancel ? null : capture();

            if (placement == null)
            {
                return;
            }

            // not translated: written into a log
            model.ChangeSettings(settings => settings.MainWindow = placement, "the window was closed");
        }

        /// <summary>
        /// Gives a palette, not yet shown, the place and size it was left at (<see cref="Restore"/>; one never closed keeps its own,
        /// in the middle of its owner) and keeps them in the settings as it closes. Its owner closing keeps them too: a window owned
        /// by another is closed with it and raises no <see cref="Window.Closing"/> of its own, so a palette left open as the app
        /// quits would be forgotten.
        /// </summary>
        /// <param name="palette">The palette, its owner set.</param>
        /// <param name="model">The view model whose settings keep the placement and are saved to its settings file.</param>
        /// <param name="saved">Reads the placement of the palette from the settings.</param>
        /// <param name="keep">Writes the placement of the palette into the settings.</param>
        internal static void Remember(
            Window palette,
            MainViewModel model,
            Func<GlobalSettings, CadWindowPlacement> saved,
            Action<GlobalSettings, CadWindowPlacement> keep
        )
        {
            Restore(palette, saved(model.Settings));

            void Keep(object sender, CancelEventArgs e)
            {
                CadWindowPlacement placement = e.Cancel ? null : Capture(palette);

                if (placement != null)
                {
                    // not translated: written into a log
                    model.ChangeSettings(settings => keep(settings, placement), "a palette was closed");
                }
            }

            Window owner = palette.Owner;
            palette.Closing += Keep;

            if (owner != null)
            {
                owner.Closing += Keep;
                palette.Closed += (s, e) => owner.Closing -= Keep;
            }
        }

        /// <summary>
        /// Notes where a window stands: its rectangle when not maximised (<see cref="Window.RestoreBounds"/>, which is the one it
        /// goes back to for a window maximised or minimised), whether it is maximised, and its scale. A window closed while
        /// minimised is noted as maximised if it was maximised before it was minimised.
        /// </summary>
        /// <param name="window">The window, still open.</param>
        /// <returns>The placement; null where the window has no rectangle yet.</returns>
        internal static CadWindowPlacement Capture(Window window)
        {
            Rect bounds = window.RestoreBounds;

            if (bounds.IsEmpty || bounds.Width <= 0.0 || bounds.Height <= 0.0)
            {
                return null;
            }

            double scale = ScaleOf(window);
            bool maximised =
                window.WindowState == WindowState.Maximized
                || (window.WindowState == WindowState.Minimized && RestoresMaximised(window));
            return new CadWindowPlacement(
                (int)Math.Round(bounds.Left * scale, MidpointRounding.AwayFromZero),
                (int)Math.Round(bounds.Top * scale, MidpointRounding.AwayFromZero),
                Math.Max(1, (int)Math.Round(bounds.Width * scale, MidpointRounding.AwayFromZero)),
                Math.Max(1, (int)Math.Round(bounds.Height * scale, MidpointRounding.AwayFromZero)),
                maximised,
                scale
            );
        }

        /// <summary>Converts a point in a visual's coordinates to virtual-screen device-independent units.</summary>
        internal static Point PointToScreenDip(Visual visual, Point point)
        {
            Point px = visual.PointToScreen(point);
            DpiScaleOf(visual, out double scaleX, out double scaleY);
            return new Point(px.X / scaleX, px.Y / scaleY);
        }

        /// <summary>Converts a point in virtual-screen device-independent units to a visual's coordinates.</summary>
        internal static Point PointFromScreenDip(Visual visual, Point screenDip)
        {
            DpiScaleOf(visual, out double scaleX, out double scaleY);
            return visual.PointFromScreen(new Point(screenDip.X * scaleX, screenDip.Y * scaleY));
        }

        private static void DpiScaleOf(Visual visual, out double scaleX, out double scaleY)
        {
            DpiScale dpi = VisualTreeHelper.GetDpi(visual);
            scaleX = dpi.DpiScaleX > 0.0 ? dpi.DpiScaleX : 1.0;
            scaleY = dpi.DpiScaleY > 0.0 ? dpi.DpiScaleY : 1.0;
        }

        /// <summary>The scale a window is laid out at: 1 for 96 dpi, 1.5 for 144 dpi; before it is shown, that of the main monitor.</summary>
        private static double ScaleOf(Window window)
        {
            DpiScaleOf(window, out double scaleX, out _);
            return scaleX;
        }

        /// <summary>Whether a minimised window goes back to maximised when it is restored.</summary>
        internal static bool RestoresMaximised(Window window)
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            var placement = new WindowPlacement { Length = Marshal.SizeOf(typeof(WindowPlacement)) };
            return handle != IntPtr.Zero
                && GetWindowPlacement(handle, ref placement)
                && (placement.Flags & RestoreToMaximized) != 0;
        }

        /// <summary>
        /// Gives the rectangle a dialog or preview uses over its owner: the owner's own where it is not maximised, else
        /// the work area of the monitor the owner is on.
        /// </summary>
        /// <param name="restored">The owner's rectangle, in device-independent units.</param>
        /// <param name="state">The owner's window state.</param>
        /// <param name="monitorWorkArea">The work area of the owner's monitor, in the same units.</param>
        /// <returns>The rectangle to cover or centre over.</returns>
        internal static Rect Around(Rect restored, WindowState state, Rect monitorWorkArea) =>
            state == WindowState.Maximized ? monitorWorkArea : restored;

        /// <summary>
        /// Gets the work area (the monitor less the taskbar) of the monitor a window is on, in device-independent units;
        /// the primary monitor's where the window is null, has no handle, or the monitor cannot be read.
        /// </summary>
        /// <param name="window">The window whose monitor is queried, or null for the primary monitor.</param>
        /// <param name="dpi">The DPI scale used to convert physical pixels to device-independent units.</param>
        /// <returns>The monitor work area in device-independent units.</returns>
        internal static Rect MonitorWorkArea(Window window, DpiScale dpi)
        {
            if (window == null)
            {
                return SystemParameters.WorkArea;
            }

            IntPtr handle = new WindowInteropHelper(window).Handle;
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };

            if (handle == IntPtr.Zero || !GetMonitorInfo(MonitorFromWindow(handle, MonitorDefaultToNearest), ref info))
            {
                return SystemParameters.WorkArea;
            }

            double scaleX = dpi.DpiScaleX > 0.0 ? dpi.DpiScaleX : 1.0;
            double scaleY = dpi.DpiScaleY > 0.0 ? dpi.DpiScaleY : 1.0;
            return new Rect(
                info.Work.Left / scaleX,
                info.Work.Top / scaleY,
                (info.Work.Right - info.Work.Left) / scaleX,
                (info.Work.Bottom - info.Work.Top) / scaleY
            );
        }

        /// <summary>
        /// Gets the work area (the monitor less the taskbar) of the monitor a window is on, in device-independent units,
        /// using the window's DPI scale; the primary monitor's where the window is null, has no handle, or the monitor
        /// cannot be read.
        /// </summary>
        /// <param name="window">The window whose monitor is queried, or null for the primary monitor.</param>
        /// <returns>The monitor work area in device-independent units.</returns>
        internal static Rect MonitorWorkArea(Window window) =>
            window == null ? SystemParameters.WorkArea : MonitorWorkArea(window, VisualTreeHelper.GetDpi(window));

        /// <summary>The work area of every monitor, in pixels of the virtual screen, in the order Windows lists them.</summary>
        /// <returns>The work areas; none where Windows lists none.</returns>
        internal static IReadOnlyList<CadScreenArea> Monitors()
        {
            var areas = new List<CadScreenArea>();
            MonitorEnumProc collect = (IntPtr monitor, IntPtr dc, ref NativeRect rect, IntPtr data) =>
            {
                var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };

                if (GetMonitorInfo(monitor, ref info))
                {
                    areas.Add(
                        new CadScreenArea(
                            info.Work.Left,
                            info.Work.Top,
                            info.Work.Right - info.Work.Left,
                            info.Work.Bottom - info.Work.Top,
                            (info.Flags & PrimaryMonitor) != 0
                        )
                    );
                }

                return true;
            };
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, collect, IntPtr.Zero);
            GC.KeepAlive(collect);
            return areas;
        }

        private const uint NoZOrder = 0x0004;
        private const uint NoActivate = 0x0010;
        private const int PrimaryMonitor = 1;
        private const int MonitorDefaultToNearest = 2;
        private const int RestoreToMaximized = 2;

        private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr dc, ref NativeRect rect, IntPtr data);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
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
            public NativeRect Monitor;
            public NativeRect Work;
            public int Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WindowPlacement
        {
            public int Length;
            public int Flags;
            public int ShowCommand;
            public NativePoint MinPosition;
            public NativePoint MaxPosition;
            public NativeRect NormalPosition;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hWnd, int flags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowPlacement(IntPtr window, ref WindowPlacement placement);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(
            IntPtr window,
            IntPtr after,
            int left,
            int top,
            int width,
            int height,
            uint flags
        );
    }
}
