using System;
using System.Windows;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The sizes of the grips the canvas draws at a grip size (AutoCAD's GRIPSIZE), in device-independent pixels. The square
    /// of a plain grip is measured from AutoCAD 2021 at 96 DPI: 15 across at the default size of 5. The bar of a polyline's
    /// segment middle is 22 by 6 there; AutoCAD does not say how it grows, so it keeps those proportions.
    /// </summary>
    internal static class GripShapes
    {
        /// <summary>The side of a plain grip's square at a grip size: <c>2 × size + 5</c>, 7 at 1, 15 at 5, 25 at 10.</summary>
        internal static double Square(int gripSize) => 2.0 * gripSize + 5.0;

        /// <summary>
        /// The long side of the bar at a grip size: 22 at 5 (the square's side times 22/15, rounded), 10 at 1, 31 at 8, 43 at 12.
        /// </summary>
        internal static double BarLength(int gripSize) =>
            Math.Round(Square(gripSize) * 22.0 / 15.0, MidpointRounding.AwayFromZero);

        /// <summary>
        /// The short side of the bar at a grip size: 6 at 5 (the square's side times 6/15, rounded), at least 3; 4 at 3, 8 at 8.
        /// </summary>
        internal static double BarThickness(int gripSize) =>
            Math.Max(3.0, Math.Round(Square(gripSize) * 6.0 / 15.0, MidpointRounding.AwayFromZero));

        /// <summary>
        /// Draws a plain grip: a square, or for the middle of a polyline segment a bar along it, placed on whole pixels where it is
        /// square to the screen, the fill edged by the contour where one is given.
        /// </summary>
        /// <param name="dc">Where it is drawn.</param>
        /// <param name="gripSize">The grip size (GRIPSIZE).</param>
        /// <param name="bar">Whether it is a segment middle's bar.</param>
        /// <param name="axis">The unit vector the bar lies along on the screen; not asked of a square.</param>
        /// <param name="at">The centre.</param>
        /// <param name="fill">The fill.</param>
        /// <param name="contour">The edge, drawn 1 wide about the shape's edge so that it keeps its outer size; null for none.</param>
        internal static void DrawPlain(
            DrawingContext dc,
            int gripSize,
            bool bar,
            Vector axis,
            Point at,
            Brush fill,
            Pen contour
        )
        {
            double width = bar ? BarLength(gripSize) : Square(gripSize);
            double height = bar ? BarThickness(gripSize) : Square(gripSize);
            bool turned = Math.Abs(axis.Y) > 1E-9 && Math.Abs(axis.X) > 1E-9;

            // Along the y axis the bar's sides swap; along a slant it is turned about the grip.
            if (bar && !turned && Math.Abs(axis.Y) > 0.5)
            {
                double side = width;
                width = height;
                height = side;
            }

            Rect box = turned
                ? new Rect(at.X - width / 2.0, at.Y - height / 2.0, width, height)
                : new Rect(Math.Round(at.X - width / 2.0), Math.Round(at.Y - height / 2.0), width, height);

            if (turned)
            {
                dc.PushTransform(new RotateTransform(Math.Atan2(axis.Y, axis.X) * 180.0 / Math.PI, at.X, at.Y));
            }

            if (contour != null)
            {
                dc.DrawRectangle(fill, contour, new Rect(box.X + 0.5, box.Y + 0.5, width - 1.0, height - 1.0));
            }
            else
            {
                dc.DrawRectangle(fill, null, box);
            }

            if (turned)
            {
                dc.Pop();
            }
        }
    }
}
