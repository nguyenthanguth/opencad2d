using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The arithmetic of docked palettes, in device-independent units: the edge a title dragged would dock at, how many
    /// palettes a side holds, the heights a bar dragged leaves, and the side a floating palette's title strip stands on.
    /// </summary>
    internal static class CadPaletteLayout
    {
        /// <summary>The least height a docked palette has.</summary>
        internal const double MinHeight = 120.0;

        /// <summary>The thickness of the bar between two palettes of a side.</summary>
        internal const double Bar = 5.0;

        /// <summary>How near the left or the right edge a title dragged docks.</summary>
        internal const double EdgeZone = 40.0;

        /// <summary>How far outside an edge a title dragged still docks at it.</summary>
        private const double Outside = 20.0;

        /// <summary>
        /// Gives Left or Right for a point within 40 of that edge of the area, or 20 outside it; null elsewhere, and where
        /// docking is not allowed or Ctrl is held. In an area 1 400 by 700, (1 360, 300) is Right and (1 359, 300) is null.
        /// </summary>
        internal static string SideAt(Point at, Size area, bool allowDocking, bool ctrlHeld)
        {
            if (!allowDocking || ctrlHeld || at.Y < 0.0 || at.Y > area.Height)
            {
                return null;
            }

            if (at.X >= -Outside && at.X <= EdgeZone)
            {
                return CadPaletteState.Left;
            }

            return at.X >= area.Width - EdgeZone && at.X <= area.Width + Outside ? CadPaletteState.Right : null;
        }

        /// <summary>
        /// Gives how many palettes a side of a height holds, each 120 high at least with a bar between two: 2 in 245, 1 in
        /// 244, none under 120. A height not known yet (0) holds any number.
        /// </summary>
        internal static int Capacity(double height) =>
            height > 0.0 ? (int)Math.Floor((height + Bar) / (MinHeight + Bar)) : int.MaxValue;

        /// <summary>
        /// Gives the heights after the bar under palette <paramref name="bar"/> was dragged down by <paramref name="delta"/>:
        /// the two beside it change, neither under 120, and the others stay.
        /// </summary>
        internal static double[] DragBar(IReadOnlyList<double> heights, int bar, double delta)
        {
            double[] result = heights.ToArray();

            if (bar < 0 || bar + 1 >= result.Length)
            {
                return result;
            }

            double most = Math.Max(0.0, result[bar + 1] - MinHeight);
            double least = Math.Min(0.0, MinHeight - result[bar]);
            double move = Math.Max(least, Math.Min(most, delta));
            result[bar] += move;
            result[bar + 1] -= move;
            return result;
        }

        /// <summary>
        /// Gives the side a floating palette's title strip stands on: the side of the edge of the window nearest it, so Left
        /// for a palette whose middle is left of the window's.
        /// </summary>
        internal static string StripSide(double paletteMiddle, double windowMiddle) =>
            paletteMiddle < windowMiddle ? CadPaletteState.Left : CadPaletteState.Right;

        /// <summary>Gets whether a key is one a palette's list takes for itself, which the drawing then does not.</summary>
        internal static bool IsListKey(Key key, ModifierKeys modifiers)
        {
            if (modifiers == ModifierKeys.Control)
            {
                return key == Key.X || key == Key.C || key == Key.V || key == Key.A;
            }

            return modifiers == ModifierKeys.None
                && (
                    key == Key.Delete
                    || key == Key.Enter
                    || key == Key.F2
                    || key == Key.Left
                    || key == Key.Right
                    || key == Key.Up
                    || key == Key.Down
                );
        }
    }
}
