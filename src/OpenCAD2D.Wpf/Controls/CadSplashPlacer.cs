using System;
using System.Collections.Generic;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Chooses where the start-up window goes: on the monitor the main window opens on, in the middle of its work area. The
    /// main window opens where it was closed (<see cref="CadWindowFit"/>), so that is the monitor of the placement the settings
    /// keep, fitted to the monitors there are now; with no placement the main window is centred by Windows and so is this one.
    /// </summary>
    internal static class CadSplashPlacer
    {
        /// <summary>
        /// Finds the work area of the monitor the main window opens on: the one its fitted rectangle (<see cref="CadWindowFit.TryFit"/>,
        /// which gives a window on no monitor the main one) has its middle on. A window saved maximised opens on the monitor its
        /// restored rectangle lies on, which is the one found here.
        /// </summary>
        /// <param name="saved">The placement the settings keep; null for none.</param>
        /// <param name="areas">The work area of every monitor now, in pixels of the virtual screen.</param>
        /// <param name="scale">The system scale now, 1 for 96 dpi.</param>
        /// <param name="area">The work area of that monitor.</param>
        /// <returns>False where there is no placement or no monitor is listed: the start-up window is then centred by Windows, as the main window is.</returns>
        internal static bool TryChooseArea(
            CadWindowPlacement saved,
            IReadOnlyList<CadScreenArea> areas,
            double scale,
            out CadScreenArea area
        )
        {
            area = default(CadScreenArea);

            if (
                saved == null
                || areas == null
                || !CadWindowFit.TryFit(saved, areas, scale, 0, 0, out CadFittedWindow fitted)
            )
            {
                return false;
            }

            long middleX = fitted.Left + fitted.Width / 2L;
            long middleY = fitted.Top + fitted.Height / 2L;

            foreach (CadScreenArea candidate in areas)
            {
                if (
                    middleX >= candidate.Left
                    && middleX < candidate.Right
                    && middleY >= candidate.Top
                    && middleY < candidate.Bottom
                )
                {
                    area = candidate;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The top left corner of a window of the given size in the middle of a work area, to whole pixels, in device-independent
        /// units. A window wider or higher than the area is put at its top left.
        /// </summary>
        /// <param name="area">The work area, in pixels.</param>
        /// <param name="scale">The system scale, 1 for 96 dpi.</param>
        /// <param name="width">The window's width, in device-independent units.</param>
        /// <param name="height">The window's height, in device-independent units.</param>
        /// <param name="left">The left edge, in device-independent units.</param>
        /// <param name="top">The top edge, in device-independent units.</param>
        internal static void Centre(
            CadScreenArea area,
            double scale,
            double width,
            double height,
            out double left,
            out double top
        )
        {
            if (!(scale > 0.0) || double.IsInfinity(scale))
            {
                scale = 1.0;
            }

            double pixelsLeft = area.Left + Math.Max(0.0, (area.Width - width * scale) / 2.0);
            double pixelsTop = area.Top + Math.Max(0.0, (area.Height - height * scale) / 2.0);
            left = Math.Round(pixelsLeft) / scale;
            top = Math.Round(pixelsTop) / scale;
        }
    }
}
