using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The sizes, brushes and drawing of every grip the canvas and the tiled model viewports draw at a grip size (AutoCAD's
    /// GRIPSIZE), in device-independent pixels. The square of a plain grip is measured from AutoCAD 2021 at 96 DPI: 15 across
    /// at the default size of 5. The bar of a polyline's segment middle is 22 by 6 there; AutoCAD does not say how it grows,
    /// so it keeps those proportions.
    /// </summary>
    internal static class GripShapes
    {
        internal const int DefaultGripRgb = 0x3D9BFF;
        internal const int DefaultCustomRgb = 0x00BFFF;
        internal const int DefaultHotRgb = 0xF85149;
        internal const int DefaultHoverRgb = 0xFF7F7F;
        internal const int DefaultContourRgb = 0x5A5A5A;

        internal static readonly Brush DefaultBrush = Solid(DefaultGripRgb);
        internal static readonly Brush DefaultCustomBrush = Solid(DefaultCustomRgb);
        internal static readonly Brush HotBrush = Solid(DefaultHotRgb);

        // A grip under the cursor, AutoCAD's GRIPHOVER (colour 11), and the dark contour a plain grip is edged in
        // (GRIPCONTOUR, colour 251).
        internal static readonly Brush HoverBrush = Solid(DefaultHoverRgb);
        internal static readonly Pen Contour = Frozen(new Pen(Solid(DefaultContourRgb), 1.0));

        // A dynamic block's custom grips and triangle stretch grips, edged dark, as the design draws them.
        internal static readonly Pen CustomEdge = Frozen(new Pen(Solid(0x0B1220), 0.8));

        // The table breaking grip (not offered), drawn grey below the bottom edge.
        internal static readonly Brush NotOfferedBrush = Solid(0x5B6573);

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

        /// <summary>Resolves an AutoCAD colour index (GRIPCOLOR, GRIPHOT, GRIPHOVER, GRIPCONTOUR, GRIPDYNCOLOR) to 0xRRGGBB, keeping <paramref name="defaultRgb"/> at <paramref name="defaultAci"/>.</summary>
        internal static int ColorOf(int aci, int defaultAci, int defaultRgb) =>
            aci == defaultAci ? defaultRgb : DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)aci).ColorValue;

        /// <summary>A frozen solid brush for an RGB colour, reusing the default grip brushes when their colour matches.</summary>
        internal static Brush BrushOf(int rgb, ref int cachedRgb, ref Brush cachedBrush)
        {
            if (cachedBrush == null || cachedRgb != rgb)
            {
                cachedRgb = rgb;
                cachedBrush =
                    rgb == DefaultGripRgb ? DefaultBrush
                    : rgb == DefaultCustomRgb ? DefaultCustomBrush
                    : rgb == DefaultHotRgb ? HotBrush
                    : rgb == DefaultHoverRgb ? HoverBrush
                    : Solid(rgb);
            }

            return cachedBrush;
        }

        /// <summary>A frozen 1-px contour pen for an RGB colour, reusing <see cref="Contour"/> when the colour matches.</summary>
        internal static Pen PenOf(int rgb, ref int cachedRgb, ref Pen cachedPen)
        {
            if (cachedPen == null || cachedRgb != rgb)
            {
                cachedRgb = rgb;
                cachedPen = rgb == DefaultContourRgb ? Contour : Frozen(new Pen(Solid(rgb), 1.0));
            }

            return cachedPen;
        }

        /// <summary>Whether a hot-grip list holds the grip of an entity at an index.</summary>
        internal static bool Contains(IReadOnlyList<KeyValuePair<string, int>> hot, string handle, int index)
        {
            if (hot == null)
            {
                return false;
            }

            for (int i = 0; i < hot.Count; i++)
            {
                if (hot[i].Value == index && string.Equals(hot[i].Key, handle, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Projects a drawing point into device-independent coordinates of a view with an optional tile origin.</summary>
        internal static Point ToScreen(CadView view, GeoPoint2 point, double scale, Point origin = default)
        {
            view.DrawingToPixel(point.X, point.Y, out double px, out double py);
            return new Point(origin.X + px / scale, origin.Y + py / scale);
        }

        /// <summary>
        /// The way a segment middle's bar lies on the screen: along the segment (the chord of an arc segment, which is the
        /// tangent at its middle) as the view shows it, so that a rotated view turns the bar with it.
        /// </summary>
        internal static Vector BarAxis(CadView view, double scale, Point origin, CadGrip grip, Point at)
        {
            Point ahead = ToScreen(
                view,
                new GeoPoint2(grip.Point.X + grip.Direction.X, grip.Point.Y + grip.Direction.Y),
                scale,
                origin
            );
            Vector axis = ahead - at;

            if (axis.Length < 1E-12)
            {
                return new Vector(1.0, 0.0);
            }

            axis.Normalize();
            return axis;
        }

        /// <summary>
        /// Draws any grip as the canvas draws it: a dynamic block's custom shape, a table stretch or break triangle, an MTEXT
        /// width/height/corner or clip-flip triangle, or a plain square / segment-middle bar; hot in <see cref="HotBrush"/>,
        /// hovered in <see cref="HoverBrush"/>, otherwise in <paramref name="gripBrush"/> or <paramref name="customGripBrush"/>.
        /// </summary>
        internal static void DrawGrip(
            DrawingContext dc,
            CadView view,
            double scale,
            Point origin,
            int gripSize,
            CadGrip grip,
            Brush gripBrush,
            Brush customGripBrush,
            bool hot,
            bool hovered,
            Brush hotBrush = null,
            Brush hoverBrush = null,
            Pen contourPen = null
        )
        {
            Point at = ToScreen(view, grip.Point, scale, origin);
            bool active = hot || hovered;
            Brush hotFill = hotBrush ?? HotBrush;
            Brush hoverFill = hoverBrush ?? HoverBrush;

            // Under the cursor a grip is AutoCAD's GRIPHOVER, clicked GRIPHOT, whatever its shape.
            if (grip.Custom != null)
            {
                DrawCustom(
                    dc,
                    view,
                    scale,
                    origin,
                    gripSize,
                    grip,
                    at,
                    hot ? hotFill
                        : hovered ? hoverFill
                        : customGripBrush
                );
                return;
            }

            Brush fill =
                hot ? hotFill
                : hovered ? hoverFill
                : gripBrush;

            if (
                DrawTable(dc, view, scale, origin, gripSize, grip, at, fill)
                || DrawMText(dc, view, scale, origin, gripSize, grip, at, fill)
            )
            {
                return;
            }

            // A plain grip: the grip colour edged in GRIPCONTOUR; under the cursor or clicked, its colour and no edge.
            DrawPlainGrip(dc, view, scale, origin, gripSize, grip, at, fill, !active, contourPen);
        }

        /// <summary>
        /// A custom grip of a dynamic block, of AutoCAD's shapes: a square for a point, a polar or an XY parameter, an arrow
        /// along a linear parameter, a circle for a rotation, a bent arrow across a flip's line, a triangle pointing down for a
        /// visibility or a lookup parameter; each a little larger than a plain grip, as the design draws them on a grid of 12.
        /// </summary>
        internal static void DrawCustom(
            DrawingContext dc,
            CadView view,
            double scale,
            Point origin,
            int gripSize,
            CadGrip grip,
            Point at,
            Brush fill
        )
        {
            double k = Square(gripSize) / 12.0 * 1.25;

            // The way the arrow points on the screen: the grip's direction carried by the view, the screen's y down.
            Point ahead = ToScreen(
                view,
                new GeoPoint2(grip.Point.X + grip.Direction.X, grip.Point.Y + grip.Direction.Y),
                scale,
                origin
            );
            double angle = Math.Atan2(ahead.Y - at.Y, ahead.X - at.X);

            switch (grip.Kind)
            {
                case CadGripKind.CustomLinear:
                    dc.DrawGeometry(fill, CustomEdge, Polygon(Shape(at, angle, k, -6, -7, 8, 0, -6, 7)));
                    break;
                case CadGripKind.CustomFlip:
                    dc.DrawGeometry(
                        fill,
                        CustomEdge,
                        Polygon(Shape(at, angle, k, -9, -3, 0, -3, 0, -8, 9, 0, 0, 8, 0, 3, -9, 3))
                    );
                    break;
                case CadGripKind.CustomList:
                    dc.DrawGeometry(fill, CustomEdge, Polygon(Shape(at, 0.0, k, -8, -5, 8, -5, 0, 6)));
                    break;
                case CadGripKind.CustomRotation:
                    dc.DrawEllipse(fill, CustomEdge, at, 6.0 * k, 6.0 * k);
                    break;
                default:
                    dc.DrawRectangle(fill, CustomEdge, new Rect(at.X - 6.0 * k, at.Y - 6.0 * k, 12.0 * k, 12.0 * k));
                    break;
            }
        }

        /// <summary>
        /// A grip of a whole table: a stretch grip a triangle pointing along the table, down it, or into its corner, as large
        /// as a plain grip's square (a triangle 10 across scaled by the square's side over 10: 15 across at the default grip
        /// size of 5, 25 at 10), filled as the squares are; the table breaking grip a grey triangle under the bottom edge, never
        /// hot, a little smaller and growing with the size too; true where the grip is one of these.
        /// </summary>
        internal static bool DrawTable(
            DrawingContext dc,
            CadView view,
            double scale,
            Point origin,
            int gripSize,
            CadGrip grip,
            Point at,
            Brush fill
        )
        {
            if (
                grip.Kind != CadGripKind.TableWidth
                && grip.Kind != CadGripKind.TableHeight
                && grip.Kind != CadGripKind.TableSize
                && grip.Kind != CadGripKind.TableBreak
                && grip.Kind != CadGripKind.TablePieceHeight
            )
            {
                return false;
            }

            Point ahead = ToScreen(
                view,
                new GeoPoint2(grip.Point.X + grip.Direction.X, grip.Point.Y + grip.Direction.Y),
                scale,
                origin
            );
            double angle = Math.Atan2(ahead.Y - at.Y, ahead.X - at.X);
            double square = Square(gripSize);

            if (grip.Kind == CadGripKind.TableBreak)
            {
                // As large at the default size as it was before the grips followed the size: 8 under the edge, 14 across.
                double j = square / 15.0;
                var below = new Point(at.X + 8.0 * j * Math.Cos(angle), at.Y + 8.0 * j * Math.Sin(angle));
                dc.DrawGeometry(
                    grip.Idle ? NotOfferedBrush : fill,
                    grip.Idle ? null : CustomEdge,
                    Polygon(Shape(below, angle, j, -4, -7, 4, 0, -4, 7))
                );
                return true;
            }

            dc.DrawGeometry(fill, CustomEdge, Polygon(Shape(at, angle, square / 10.0, -5, -5, 5, 0, -5, 5)));
            return true;
        }

        /// <summary>
        /// A triangle grip of an MTEXT, as the design MTextGrips draws it: a width, a gutter or a height a triangle pointing the
        /// way the grip does, from 4 tenths of its size behind its point to 6 tenths ahead; a size, or a corner of the box
        /// pointing both ways, a right triangle pointing into the corner; each as large as a plain grip's square (15 across at
        /// the default grip size of 5, 25 at 10), filled as the squares are with a dark edge, as the table's stretch grips.
        /// True where the grip is one of these; the location and a corner of no way are squares.
        /// </summary>
        internal static bool DrawMText(
            DrawingContext dc,
            CadView view,
            double scale,
            Point origin,
            int gripSize,
            CadGrip grip,
            Point at,
            Brush fill
        )
        {
            bool triangle =
                grip.Kind == CadGripKind.MTextColumnWidth
                || grip.Kind == CadGripKind.MTextGutter
                || grip.Kind == CadGripKind.MTextHeight
                || grip.Kind == CadGripKind.MTextColumnHeight
                || grip.Kind == CadGripKind.ClipFlip
                || grip.Kind == CadGripKind.MLeaderTextWidth
                || grip.Kind == CadGripKind.SplineMethod;
            bool corner = grip.Kind == CadGripKind.MTextSize;

            // A corner of an MTEXT's box of no columns: its way along, down or both, the two at once as long as a diagonal.
            if (grip.Kind == CadGripKind.Corner && grip.Direction.Length > 0.0)
            {
                corner = grip.Direction.Length > 1.2;
                triangle = !corner;
            }

            if (!triangle && !corner)
            {
                return false;
            }

            Point ahead = ToScreen(
                view,
                new GeoPoint2(grip.Point.X + grip.Direction.X, grip.Point.Y + grip.Direction.Y),
                scale,
                origin
            );
            double angle = Math.Atan2(ahead.Y - at.Y, ahead.X - at.X);
            double square = Square(gripSize);

            // The triangle is 10 across on its grid and the corner's legs 12, so each one's scale makes its box the square's side.
            double d = 6.0 * Math.Sqrt(2.0);
            Point[] shape = triangle
                ? Shape(at, angle, square / 10.0, -4, -5, 6, 0, -4, 5)
                : Shape(at, angle, square / 12.0, d, 0, 0, d, 0, -d);
            dc.DrawGeometry(fill, CustomEdge, Polygon(shape));
            return true;
        }

        /// <summary>
        /// A plain grip: a square, or for the middle of a polyline segment a bar along it. The grip colour edged in dark; under
        /// the cursor or clicked, its colour and no edge. Placed on whole pixels where it is square to the screen.
        /// </summary>
        internal static void DrawPlainGrip(
            DrawingContext dc,
            CadView view,
            double scale,
            Point origin,
            int gripSize,
            CadGrip grip,
            Point at,
            Brush fill,
            bool edged,
            Pen contourPen = null
        )
        {
            bool bar = grip.Kind == CadGripKind.SegmentMiddle;
            Vector axis = bar ? BarAxis(view, scale, origin, grip, at) : new Vector(1.0, 0.0);
            DrawPlain(dc, gripSize, bar, axis, at, fill, edged ? (contourPen ?? Contour) : null);
        }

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

        /// <summary>The corners of a shape given as x, y pairs on the design's grid, scaled, turned by an angle on the screen and put at a point.</summary>
        internal static Point[] Shape(Point at, double angle, double k, params double[] xy)
        {
            double cos = Math.Cos(angle),
                sin = Math.Sin(angle);
            var points = new Point[xy.Length / 2];

            for (int i = 0; i < points.Length; i++)
            {
                double x = xy[2 * i] * k,
                    y = xy[2 * i + 1] * k;
                points[i] = new Point(at.X + x * cos - y * sin, at.Y + x * sin + y * cos);
            }

            return points;
        }

        /// <summary>A closed frozen polygon geometry through <paramref name="points"/>.</summary>
        internal static StreamGeometry Polygon(Point[] points)
        {
            var geometry = new StreamGeometry();

            using (StreamGeometryContext context = geometry.Open())
            {
                context.BeginFigure(points[0], true, true);
                context.PolyLineTo(points.Skip(1).ToList(), true, false);
            }

            geometry.Freeze();
            return geometry;
        }

        private static Brush Solid(int rgb) =>
            Frozen(new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)));

        private static T Frozen<T>(T freezable)
            where T : Freezable
        {
            freezable.Freeze();
            return freezable;
        }
    }
}
