using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// How an object of a selection was taken, as <c>ssnamex</c> tells it (AutoCAD 2021, console): by a pick (method 1, the
    /// point picked), a window (2) or a crossing (3, its corners or polygon points) or a fence (4, the places it crosses the
    /// object), handed over as a value (6) or with its group (9). One window has one of these, shared by what it took, which
    /// is how <c>ssnamex</c> numbers it; an object with none (ALL, Last) is method 0.
    /// </summary>
    internal sealed class CadSelectionHow
    {
        internal CadSelectionHow(int method, IReadOnlyList<GeoPoint2> points)
        {
            Method = method;
            Points = points;
        }

        /// <summary>The method as <c>ssnamex</c> numbers it.</summary>
        internal int Method { get; }

        /// <summary>The point picked, the places a fence crosses, or the corners of a window or polygon.</summary>
        internal IReadOnlyList<GeoPoint2> Points { get; }

        /// <summary>An object handed over as a value, a set or an entity name, or selected before the routine asked.</summary>
        internal static CadSelectionHow Given { get; } = new CadSelectionHow(6, Array.Empty<GeoPoint2>());

        /// <summary>
        /// The segment of a polyline <c>ssnamex</c> names, the first being 1, as AutoCAD 2021 does: the lowest a pick lies
        /// on, the lowest a crossing meets, the highest a fence crosses; 0 for the other methods, a window among them.
        /// </summary>
        internal int Segment(DxfPolyline polyline, Tolerance tolerance)
        {
            if (Method != 1 && Method != 3 && Method != 4)
            {
                return 0;
            }

            int count = polyline.NumberOfVertices;
            int segments = polyline.Closed ? count : count - 1;
            double side = polyline.Normal.Z < 0.0 ? -1.0 : 1.0;
            var edges = new GeoEdge2[Math.Max(segments, 0)];

            for (int i = 0; i < edges.Length; i++)
            {
                GeoPoint3 a = polyline.GetPoint3dAt(i);
                GeoPoint3 b = polyline.GetPoint3dAt((i + 1) % count);
                edges[i] = new GeoEdge2(
                    new GeoPoint2(a.X, a.Y),
                    new GeoPoint2(b.X, b.Y),
                    side * polyline.GetBulgeAt(i)
                );
            }

            if (Method == 3)
            {
                var area = new GeoPolygon2(Points);
                return Array.FindIndex(edges, e => e.CollidesWith(area, tolerance)) + 1;
            }

            int segment = 0;

            foreach (GeoPoint2 point in Points)
            {
                double nearest = double.MaxValue;
                int first = 0;
                int last = 0;

                for (int i = 0; i < edges.Length; i++)
                {
                    double distance = edges[i].DistanceTo(point, tolerance);

                    if (distance < nearest - tolerance.EqualPoint)
                    {
                        nearest = distance;
                        first = i + 1;
                        last = i + 1;
                    }
                    else if (distance <= nearest + tolerance.EqualPoint)
                    {
                        last = i + 1;
                    }
                }

                segment = Method == 1 ? first : Math.Max(segment, last);
            }

            return segment;
        }

        /// <summary>A pick at a point.</summary>
        internal static CadSelectionHow Pick(GeoPoint2 point) => new CadSelectionHow(1, new[] { point });

        /// <summary>
        /// A window or crossing box, its corners from the top left round, as AutoCAD 2021 lists them (console): half a pixel of
        /// the view outside those given, and cut to the view where the box reaches past its edge. In a view 120 high on a
        /// screen 534 pixels high the window (-2,-5) to (12,7) has its corners 0.1124 further out. A box wholly off the view,
        /// which AutoCAD takes nothing by, and any box through a twisted view are not cut.
        /// </summary>
        internal static CadSelectionHow Box(
            double left,
            double bottom,
            double right,
            double top,
            bool crossing,
            CadView view
        )
        {
            double half = view == null ? 0.0 : 0.5 / view.PixelsPerUnit;
            left -= half;
            bottom -= half;
            right += half;
            top += half;

            if (view != null && view.Twist == 0.0)
            {
                DisplayBox seen = view.VisibleBox;

                if (left < seen.MaxX && right > seen.MinX && bottom < seen.MaxY && top > seen.MinY)
                {
                    left = Math.Max(left, seen.MinX);
                    bottom = Math.Max(bottom, seen.MinY);
                    right = Math.Min(right, seen.MaxX);
                    top = Math.Min(top, seen.MaxY);
                }
            }

            return new CadSelectionHow(
                crossing ? 3 : 2,
                new[]
                {
                    new GeoPoint2(left, top),
                    new GeoPoint2(right, top),
                    new GeoPoint2(right, bottom),
                    new GeoPoint2(left, bottom),
                }
            );
        }

        /// <summary>A window or crossing polygon, its points from the last back to the first.</summary>
        internal static CadSelectionHow Polygon(IReadOnlyList<GeoPoint2> points, bool crossing)
        {
            var reversed = new GeoPoint2[points.Count];

            for (int i = 0; i < points.Count; i++)
            {
                reversed[i] = points[points.Count - 1 - i];
            }

            return new CadSelectionHow(crossing ? 3 : 2, reversed);
        }
    }
}
