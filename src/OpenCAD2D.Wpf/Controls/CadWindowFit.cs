using System;
using System.Collections.Generic;

namespace OpenCAD2D.Wpf
{
    /// <summary>The work area of a monitor, the screen less the taskbar, in pixels of the virtual screen.</summary>
    internal readonly struct CadScreenArea
    {
        /// <summary>Makes a work area.</summary>
        /// <param name="left">The left edge.</param>
        /// <param name="top">The top edge.</param>
        /// <param name="width">The width.</param>
        /// <param name="height">The height.</param>
        /// <param name="isPrimary">Whether the monitor is the main one.</param>
        public CadScreenArea(int left, int top, int width, int height, bool isPrimary)
        {
            Left = left;
            Top = top;
            Width = width;
            Height = height;
            IsPrimary = isPrimary;
        }

        /// <summary>Gets the left edge.</summary>
        public int Left { get; }

        /// <summary>Gets the top edge.</summary>
        public int Top { get; }

        /// <summary>Gets the width.</summary>
        public int Width { get; }

        /// <summary>Gets the height.</summary>
        public int Height { get; }

        /// <summary>Gets whether the monitor is the main one.</summary>
        public bool IsPrimary { get; }

        /// <summary>Gets the right edge.</summary>
        public int Right => Left + Width;

        /// <summary>Gets the bottom edge.</summary>
        public int Bottom => Top + Height;
    }

    /// <summary>Where the main window is to open: its restored rectangle in pixels, and whether it opens maximised.</summary>
    internal readonly struct CadFittedWindow : IEquatable<CadFittedWindow>
    {
        /// <summary>Makes a placement.</summary>
        /// <param name="left">The left edge.</param>
        /// <param name="top">The top edge.</param>
        /// <param name="width">The width.</param>
        /// <param name="height">The height.</param>
        /// <param name="isMaximized">Whether the window opens maximised.</param>
        public CadFittedWindow(int left, int top, int width, int height, bool isMaximized)
        {
            Left = left;
            Top = top;
            Width = width;
            Height = height;
            IsMaximized = isMaximized;
        }

        /// <summary>Gets the left edge of the restored window.</summary>
        public int Left { get; }

        /// <summary>Gets the top edge of the restored window.</summary>
        public int Top { get; }

        /// <summary>Gets the width of the restored window.</summary>
        public int Width { get; }

        /// <summary>Gets the height of the restored window.</summary>
        public int Height { get; }

        /// <summary>Gets whether the window opens maximised.</summary>
        public bool IsMaximized { get; }

        /// <inheritdoc/>
        public bool Equals(CadFittedWindow other) =>
            Left == other.Left
            && Top == other.Top
            && Width == other.Width
            && Height == other.Height
            && IsMaximized == other.IsMaximized;

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is CadFittedWindow other && Equals(other);

        /// <inheritdoc/>
        public override int GetHashCode()
        {
            unchecked
            {
                return (((((Left * 397) ^ Top) * 397) ^ Width) * 397) ^ Height;
            }
        }
    }

    /// <summary>
    /// Fits the rectangle a window was closed at to the monitors there are now, so that it never opens where it cannot be seen.
    /// Whole pixels throughout, so nothing here compares a coordinate that has a fraction.
    /// </summary>
    internal static class CadWindowFit
    {
        /// <summary>
        /// The least a window must show on a monitor, in each direction, to count as on it: 100 pixels, enough to find and grab
        /// its title bar. A window that shows less is taken as off the screen.
        /// </summary>
        internal const int MinVisible = 100;

        /// <summary>
        /// Fits a saved rectangle to the monitors. The size is kept as large in device-independent units where the scale has
        /// changed, raised to the window's least size and cut to the work area. The monitor is the one the rectangle covers most
        /// (the main one where two cover it as much, then the one more to the left, then the higher); the window is pushed inside
        /// its work area. A rectangle that shows <see cref="MinVisible"/> pixels on no monitor is centred on the main one, the
        /// monitor marked main or, where none is, the first by position. A window closed maximised opens maximised, on the monitor
        /// its restored rectangle lies on.
        /// </summary>
        /// <param name="saved">What was saved at the last close.</param>
        /// <param name="areas">The work area of every monitor now.</param>
        /// <param name="scale">The system scale now, 1 for 96 dpi.</param>
        /// <param name="minWidth">The least width the window may have, in pixels.</param>
        /// <param name="minHeight">The least height the window may have, in pixels.</param>
        /// <param name="fitted">Where the window opens.</param>
        /// <returns>False where no monitor is listed, so that the window keeps its own place.</returns>
        internal static bool TryFit(
            CadWindowPlacement saved,
            IReadOnlyList<CadScreenArea> areas,
            double scale,
            int minWidth,
            int minHeight,
            out CadFittedWindow fitted
        )
        {
            fitted = default(CadFittedWindow);

            if (areas == null || areas.Count == 0)
            {
                return false;
            }

            double ratio = scale / saved.DpiScale;
            int width = Math.Max(1, (int)Math.Round(saved.Width * ratio, MidpointRounding.AwayFromZero));
            int height = Math.Max(1, (int)Math.Round(saved.Height * ratio, MidpointRounding.AwayFromZero));
            bool found = TryFindArea(saved.Left, saved.Top, width, height, areas, out CadScreenArea area);

            if (!found)
            {
                area = MainArea(areas);
            }

            width = Math.Min(Math.Max(width, minWidth), area.Width);
            height = Math.Min(Math.Max(height, minHeight), area.Height);

            int left;
            int top;

            if (found)
            {
                left = Math.Min(Math.Max(saved.Left, area.Left), area.Right - width);
                top = Math.Min(Math.Max(saved.Top, area.Top), area.Bottom - height);
            }
            else
            {
                left = area.Left + (area.Width - width) / 2;
                top = area.Top + (area.Height - height) / 2;
            }

            fitted = new CadFittedWindow(left, top, width, height, saved.IsMaximized);
            return true;
        }

        /// <summary>
        /// Gives the place the main window opens at the first start, when no placement is kept: maximised on the main monitor, and
        /// with a restored rectangle (the one the window goes back to) of its design size, raised to the window's least size, cut to
        /// the work area and centred in it. A window of 1 600 by 960 on a work area of 1 280 by 693 (1 920 by 1 080 at a scale of
        /// 150 %) is therefore restored at 1 280 by 693, whole on the screen, and not at 1 600 by 960 with its caption above the top
        /// of it. The rectangle is cut to the work area even below the least size; the window itself never goes below its least
        /// size (960 by 600), so on a work area lower than that (582 on 1 366 by 768 at 125 %) the restored window is 18 too high.
        /// </summary>
        /// <param name="areas">The work area of every monitor now.</param>
        /// <param name="designWidth">The width the window is designed at, in pixels.</param>
        /// <param name="designHeight">The height the window is designed at, in pixels.</param>
        /// <param name="minWidth">The least width the window may have, in pixels.</param>
        /// <param name="minHeight">The least height the window may have, in pixels.</param>
        /// <param name="fitted">Where the window opens.</param>
        /// <returns>False where no monitor is listed, so that the window keeps its own place.</returns>
        internal static bool TryFirstRun(
            IReadOnlyList<CadScreenArea> areas,
            int designWidth,
            int designHeight,
            int minWidth,
            int minHeight,
            out CadFittedWindow fitted
        )
        {
            fitted = default(CadFittedWindow);

            if (areas == null || areas.Count == 0)
            {
                return false;
            }

            CadScreenArea area = MainArea(areas);
            int width = Math.Min(Math.Max(Math.Max(1, designWidth), minWidth), area.Width);
            int height = Math.Min(Math.Max(Math.Max(1, designHeight), minHeight), area.Height);
            fitted = new CadFittedWindow(
                area.Left + (area.Width - width) / 2,
                area.Top + (area.Height - height) / 2,
                width,
                height,
                true
            );
            return true;
        }

        private static bool TryFindArea(
            int left,
            int top,
            int width,
            int height,
            IReadOnlyList<CadScreenArea> areas,
            out CadScreenArea best
        )
        {
            best = default(CadScreenArea);
            bool any = false;
            long bestCovered = 0;

            foreach (CadScreenArea area in areas)
            {
                int shownWidth = Math.Min(left + width, area.Right) - Math.Max(left, area.Left);
                int shownHeight = Math.Min(top + height, area.Bottom) - Math.Max(top, area.Top);

                if (shownWidth < Math.Min(MinVisible, width) || shownHeight < Math.Min(MinVisible, height))
                {
                    continue;
                }

                long covered = (long)shownWidth * shownHeight;

                if (!any || covered > bestCovered || (covered == bestCovered && Before(area, best)))
                {
                    best = area;
                    bestCovered = covered;
                    any = true;
                }
            }

            return any;
        }

        /// <summary>The main monitor; where none is marked, the first by position, left then top.</summary>
        private static CadScreenArea MainArea(IReadOnlyList<CadScreenArea> areas)
        {
            CadScreenArea main = areas[0];

            for (int i = 1; i < areas.Count; i++)
            {
                if (Before(areas[i], main))
                {
                    main = areas[i];
                }
            }

            return main;
        }

        /// <summary>Whether a monitor is preferred to another: the main one, then the more to the left, then the higher.</summary>
        private static bool Before(CadScreenArea a, CadScreenArea b)
        {
            if (a.IsPrimary != b.IsPrimary)
            {
                return a.IsPrimary;
            }

            return a.Left != b.Left ? a.Left < b.Left : a.Top < b.Top;
        }
    }
}
