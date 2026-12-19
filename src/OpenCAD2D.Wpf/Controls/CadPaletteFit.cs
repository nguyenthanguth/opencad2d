using System;
using System.Windows;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Places a floating palette (Tool Palettes, the Parameters palette, the Block Authoring palettes) beside the window it floats
    /// over, on the monitor that window is on. The window's real bounds are used: the rectangle a maximised or minimised window goes
    /// back to is not where it stands, so a maximised window gives the work area of its monitor, and the palette is kept inside that
    /// work area, which may lie left of or above the main monitor.
    /// </summary>
    internal static class CadPaletteFit
    {
        /// <summary>
        /// Gives the rectangle a palette takes beside its owner: its right edge <paramref name="inset"/> inside the owner's right edge
        /// (or its left edge <paramref name="inset"/> inside the owner's left edge), <paramref name="topInset"/> below the owner's top,
        /// cut to the work area and kept inside it. A palette 340 by 640 beside a window maximised on a work area of 1 920 by 1 040
        /// that was restored at 960 wide goes to left 1 556 and top 96 (right edge 24 inside the screen's), where the restored
        /// rectangle would put it at 2 530, off the screen.
        /// </summary>
        /// <param name="size">The palette's size, in device-independent units.</param>
        /// <param name="owner">The rectangle the owner goes back to (<see cref="Window.RestoreBounds"/>), in the same units.</param>
        /// <param name="ownerState">The owner's window state; a maximised one is taken as its monitor's work area.</param>
        /// <param name="workArea">The work area of the owner's monitor, in the same units.</param>
        /// <param name="atRight">True to put the palette at the owner's right edge, false at its left edge.</param>
        /// <param name="inset">How far inside that edge the palette's edge stands.</param>
        /// <param name="topInset">How far below the owner's top the palette's top stands.</param>
        /// <returns>The palette's rectangle, inside <paramref name="workArea"/>.</returns>
        internal static Rect Place(
            Size size,
            Rect owner,
            WindowState ownerState,
            Rect workArea,
            bool atRight,
            double inset,
            double topInset
        )
        {
            Rect around = CadWindowPlacer.Around(owner, ownerState, workArea);
            double width = Math.Min(Math.Max(0.0, size.Width), Math.Max(0.0, workArea.Width));
            double height = Math.Min(Math.Max(0.0, size.Height), Math.Max(0.0, workArea.Height));
            double left = atRight ? around.Right - width - inset : around.Left + inset;
            double top = around.Top + topInset;
            left = Math.Max(workArea.Left, Math.Min(left, workArea.Right - width));
            top = Math.Max(workArea.Top, Math.Min(top, workArea.Bottom - height));
            return new Rect(left, top, width, height);
        }

        /// <summary>
        /// Gives the state a palette is placed by: a minimised owner that goes back to maximised is a maximised one, whose
        /// rectangle is the work area, not the restored rectangle it also keeps.
        /// </summary>
        /// <param name="state">The owner's window state.</param>
        /// <param name="restoresMaximised">Whether a minimised owner goes back to maximised.</param>
        /// <returns>The state to place by.</returns>
        internal static WindowState PlacedBy(WindowState state, bool restoresMaximised) =>
            state == WindowState.Minimized && restoresMaximised ? WindowState.Maximized : state;

        /// <summary>
        /// Puts a palette, not yet shown, beside its owner as <see cref="Place"/> does, on the monitor the owner is on: its position set
        /// by hand, and its width and height cut where they are larger than that monitor's work area.
        /// </summary>
        /// <param name="palette">The palette, not yet shown.</param>
        /// <param name="owner">The window it floats over; shown.</param>
        /// <param name="atRight">True to put the palette at the owner's right edge, false at its left edge.</param>
        /// <param name="inset">How far inside that edge the palette's edge stands.</param>
        /// <param name="topInset">How far below the owner's top the palette's top stands.</param>
        internal static void PlaceBeside(Window palette, Window owner, bool atRight, double inset, double topInset)
        {
            Rect workArea = CadWindowPlacer.MonitorWorkArea(owner);
            Rect bounds = owner.RestoreBounds;

            if (bounds.IsEmpty || bounds.Width <= 0.0 || bounds.Height <= 0.0)
            {
                bounds = workArea;
            }

            Rect place = Place(
                new Size(palette.Width, palette.Height),
                bounds,
                PlacedBy(owner.WindowState, CadWindowPlacer.RestoresMaximised(owner)),
                workArea,
                atRight,
                inset,
                topInset
            );
            palette.WindowStartupLocation = WindowStartupLocation.Manual;
            palette.Left = place.Left;
            palette.Top = place.Top;

            if (place.Width < palette.Width)
            {
                palette.Width = place.Width;
            }

            if (place.Height < palette.Height)
            {
                palette.Height = place.Height;
            }
        }
    }
}
