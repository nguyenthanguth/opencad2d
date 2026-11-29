using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>
    /// Where the main window stood when the app was closed: the rectangle it has when not maximised, in pixels of the virtual
    /// screen (the screens of all monitors side by side), and whether it was maximised. Kept in the Global settings file so that
    /// the window opens again as it was left. The monitor is the one the rectangle lies on, so no name of a monitor is kept.
    /// </summary>
    /// <remarks>
    /// The rectangle is the restored one: a window closed maximised keeps the size and place it goes back to when the user
    /// restores it. The system scale it stood at (1 at 96 dpi, 1.5 at 144; the app is system-DPI aware, so this is one
    /// scale for every monitor, not the monitor's own) is kept with it, so that the window comes back as large, in
    /// device-independent units, if the Windows scale has changed since.
    /// </remarks>
    internal sealed class CadWindowPlacement
    {
        /// <summary>Makes a placement.</summary>
        /// <param name="left">The left edge of the restored window, in pixels of the virtual screen.</param>
        /// <param name="top">The top edge of the restored window, in pixels of the virtual screen.</param>
        /// <param name="width">The width of the restored window, in pixels; more than 0.</param>
        /// <param name="height">The height of the restored window, in pixels; more than 0.</param>
        /// <param name="isMaximized">Whether the window was maximised when it was closed.</param>
        /// <param name="dpiScale">The system scale the window stood at, 1 for 96 dpi; more than 0.</param>
        /// <exception cref="System.ArgumentException">Thrown when the width, the height or the scale is not more than 0.</exception>
        public CadWindowPlacement(int left, int top, int width, int height, bool isMaximized, double dpiScale)
        {
            Guard.Argument(width > 0, nameof(width), "The width of a window is more than 0 pixels.");
            Guard.Argument(height > 0, nameof(height), "The height of a window is more than 0 pixels.");
            Guard.Argument(
                Guard.IsFinite(dpiScale) && dpiScale > 0.0,
                nameof(dpiScale),
                "The scale of a screen is a number more than 0."
            );
            Left = left;
            Top = top;
            Width = width;
            Height = height;
            IsMaximized = isMaximized;
            DpiScale = dpiScale;
        }

        /// <summary>Gets the left edge of the restored window, in pixels of the virtual screen.</summary>
        public int Left { get; }

        /// <summary>Gets the top edge of the restored window, in pixels of the virtual screen.</summary>
        public int Top { get; }

        /// <summary>Gets the width of the restored window, in pixels.</summary>
        public int Width { get; }

        /// <summary>Gets the height of the restored window, in pixels.</summary>
        public int Height { get; }

        /// <summary>Gets whether the window was maximised when it was closed.</summary>
        public bool IsMaximized { get; }

        /// <summary>Gets the system scale the window stood at: 1 for 96 dpi, 1.5 for 144 dpi.</summary>
        public double DpiScale { get; }
    }
}
