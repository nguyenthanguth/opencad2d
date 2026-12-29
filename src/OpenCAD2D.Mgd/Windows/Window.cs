using System;
using System.Runtime.InteropServices;
using System.Text;
using OpenCAD2D.ApplicationServices;
using Wpf = System.Windows;

namespace OpenCAD2D.Windows
{
    /// <summary>A window of the app: its handle, title, place and size.</summary>
    public partial class Window : OpenCAD2D.Runtime.DisposableWrapper, System.Windows.Interop.IWin32Window
    {
        internal Window(IntPtr handle) => Handle = handle;

        /// <summary>Gets the window's handle; 0 where there is no window.</summary>
        public virtual IntPtr Handle { get; }

        /// <summary>Gets the handle, as <see cref="Handle"/>.</summary>
        public virtual IntPtr UnmanagedWindow => Handle;

        /// <summary>Gets or sets the title.</summary>
        public virtual string Text
        {
            get
            {
                var text = new StringBuilder(1024);
                return Handle == IntPtr.Zero || GetWindowText(Handle, text, text.Capacity) == 0
                    ? string.Empty
                    : text.ToString();
            }
            set => SetWindowText(Need(), value ?? string.Empty);
        }

        /// <summary>Gets or sets whether the window is shown.</summary>
        public virtual bool Visible
        {
            get => Handle != IntPtr.Zero && IsWindowVisible(Handle);
            set => ShowWindow(Need(), value ? 5 : 0);
        }

        /// <summary>Gets or sets whether the window is minimized or maximized.</summary>
        public virtual State WindowState
        {
            get =>
                Handle != IntPtr.Zero && IsIconic(Handle) ? State.Minimized
                : Handle != IntPtr.Zero && IsZoomed(Handle) ? State.Maximized
                : State.Normal;
            set =>
                ShowWindow(
                    Need(),
                    value == State.Minimized ? 6
                        : value == State.Maximized ? 3
                        : 9
                );
        }

        /// <summary>Gets or sets the size, in device-independent units: a window of 1500 pixels at 150 % is 1000 wide.</summary>
        public virtual Wpf.Size DeviceIndependentSize
        {
            get
            {
                Rect r = Bounds();
                Wpf.Vector scale = GetDeviceIndependentScale(Handle);
                return new Wpf.Size((r.Right - r.Left) / scale.X, (r.Bottom - r.Top) / scale.Y);
            }
            set
            {
                Wpf.Vector scale = GetDeviceIndependentScale(Handle);
                Rect r = Bounds();
                MoveWindow(
                    Need(),
                    r.Left,
                    r.Top,
                    (int)Math.Round(value.Width * scale.X),
                    (int)Math.Round(value.Height * scale.Y),
                    true
                );
            }
        }

        /// <summary>Gets or sets where the window's top left corner is, in device-independent units.</summary>
        public virtual Wpf.Point DeviceIndependentLocation
        {
            get
            {
                Rect r = Bounds();
                Wpf.Vector scale = GetDeviceIndependentScale(Handle);
                return new Wpf.Point(r.Left / scale.X, r.Top / scale.Y);
            }
            set
            {
                Wpf.Vector scale = GetDeviceIndependentScale(Handle);
                Rect r = Bounds();
                MoveWindow(
                    Need(),
                    (int)Math.Round(value.X * scale.X),
                    (int)Math.Round(value.Y * scale.Y),
                    r.Right - r.Left,
                    r.Bottom - r.Top,
                    true
                );
            }
        }

        /// <summary>Gives the window of a handle.</summary>
        /// <param name="handle">The handle.</param>
        /// <returns>The window; null for 0.</returns>
        public static Window FromHandle(IntPtr handle) => handle == IntPtr.Zero ? null : new Window(handle);

        /// <summary>Asks the window to close, as its cross does.</summary>
        public void Close() => Shut();

        // A palette set closes itself: docked, its handle is the app's window's.
        private protected virtual void Shut() => PostMessage(Need(), 0x0010, IntPtr.Zero, IntPtr.Zero);

        /// <summary>Gives the window the keyboard.</summary>
        /// <returns>Whether it took it.</returns>
        public bool Focus() => Handle != IntPtr.Zero && SetForegroundWindow(Handle);

        /// <summary>Gets the pixels of one device-independent unit on a window's screen: 1.5 at 150 %; 1 with no window.</summary>
        /// <param name="hWnd">The window.</param>
        /// <returns>The scale, across and down.</returns>
        public static Wpf.Vector GetDeviceIndependentScale(IntPtr hWnd)
        {
            uint dpi = hWnd == IntPtr.Zero ? 0 : GetDpiForWindow(hWnd);
            double scale = dpi == 0 ? 1 : dpi / 96.0;
            return new Wpf.Vector(scale, scale);
        }

        private IntPtr Need() =>
            Handle != IntPtr.Zero ? Handle : throw new InvalidOperationException("There is no OpenCAD2D window.");

        private Rect Bounds()
        {
            GetWindowRect(Need(), out Rect rect);
            return rect;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr window, StringBuilder text, int count);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool SetWindowText(IntPtr window, string text);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool PostMessage(IntPtr window, int message, IntPtr w, IntPtr l);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool IsZoomed(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr window, int command);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out Rect rect);

        [DllImport("user32.dll")]
        private static extern bool MoveWindow(IntPtr window, int x, int y, int width, int height, bool repaint);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr window);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr window);
    }

    // The window of a drawing: the app's window, under the drawing's name; OpenCAD2D has none of a drawing inside it.
    internal sealed class DrawingWindow : Window
    {
        private readonly Document _document;

        internal DrawingWindow(Document document)
            : base(CadCodeHost.MainWindow) => _document = document;

        public override string Text
        {
            get => _document.Session.Document.Title;
            set => throw new InvalidOperationException("A drawing's window is titled by the drawing's file.");
        }
    }
}
