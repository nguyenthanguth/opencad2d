using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The boundaries of a hatch read back as shapes and made into objects, for HATCHGENERATEBOUNDARY, the Recreate of
    /// -HATCHEDIT and the Hatch Editor tab. A loop of a polyline, or of lines and arcs that run end to end, is a closed chain
    /// of corners and bulges; a loop that is one whole circle is a circle; an ellipse or spline loop (or composite loop with
    /// ellipse or spline edges) becomes the corresponding ellipse, spline and polyline entities. A loop of a hatch that does
    /// not lie flat to the plan is passed over.
    /// </summary>
    internal static class CadHatchBoundaries
    {
        /// <summary>Whether a hatch lies flat to the XY plan (+Z normal).</summary>
        private static bool IsFlatPlan(DxfHatch hatch)
        {
            GeoVector3 normal = hatch.Normal;
            return normal.Z > 0.0 && Math.Abs(normal.X) <= 1E-6 && Math.Abs(normal.Y) <= 1E-6;
        }

        /// <summary>
        /// The loops of a hatch as shapes, one for each loop in the order the hatch has them; null where a loop is no shape
        /// (<see cref="CadGrips.BoundaryOf"/> says which).
        /// </summary>
        /// <param name="hatch">The hatch.</param>
        /// <returns>The shapes, as many as the hatch has loops.</returns>
        internal static CadGrips.HatchBoundary[] Shapes(DxfHatch hatch)
        {
            var shapes = new CadGrips.HatchBoundary[hatch.NumberOfLoops];

            if (!IsFlatPlan(hatch))
            {
                return shapes;
            }

            for (int i = 0; i < shapes.Length; i++)
            {
                try
                {
                    shapes[i] = CadGrips.BoundaryOf(hatch.GetLoopAt(i), i);
                }
                catch (InvalidOperationException)
                {
                    // An edge that is no shape: the loop is passed over.
                }
            }

            return shapes;
        }

        /// <summary>A whole <see cref="DxfEllipse"/> matching <paramref name="ellipse"/>, in no drawing yet.</summary>
        internal static DxfEllipse EllipseOf(GeoEllipse3 ellipse) =>
            new DxfEllipse(
                ellipse.Center,
                ellipse.Normal,
                ellipse.MajorAxis * ellipse.MajorRadius,
                ellipse.MinorRadius / ellipse.MajorRadius,
                0.0,
                2.0 * Math.PI
            );

        /// <summary>A <see cref="DxfSpline"/> matching <paramref name="spline"/>, in no drawing yet.</summary>
        internal static DxfSpline SplineOf(GeoSpline3 spline, Tolerance tolerance)
        {
            bool closed = spline.StartPoint.IsEqualTo(spline.EndPoint, tolerance);
            return new DxfSpline(
                spline.Degree,
                spline.IsRational,
                closed,
                false,
                spline.ControlPoints,
                spline.Knots,
                spline.IsRational ? spline.Weights : null,
                1E-10,
                1E-10
            );
        }

        /// <summary>
        /// The boundary entities of loop <paramref name="loopIndex"/> of <paramref name="hatch"/>, in no drawing yet:
        /// a circle (when <paramref name="wholeCircle"/> is true) or closed polyline for plain polyline/line+arc loops,
        /// a <see cref="DxfEllipse"/> or <see cref="DxfSpline"/> for single-curve loops, or individual polylines and
        /// ellipses/splines for composite curve loops (matching AutoCAD 2021 HATCHGENERATEBOUNDARY and -HATCHEDIT recreate
        /// Boundary). Null when the hatch is tilted or the loop cannot be converted.
        /// </summary>
        internal static List<DxfEntity> BoundaryEntitiesOf(
            DxfHatch hatch,
            int loopIndex,
            bool wholeCircle,
            Tolerance tolerance
        )
        {
            if (!IsFlatPlan(hatch))
            {
                return null;
            }

            DxfHatchLoop loop;

            try
            {
                loop = hatch.GetLoopAt(loopIndex);
            }
            catch (InvalidOperationException)
            {
                return null;
            }

            CadGrips.HatchBoundary shape = CadGrips.BoundaryOf(loop, loopIndex);

            if (shape != null)
            {
                DxfEntity circle = wholeCircle ? WholeCircle(shape, tolerance) : null;
                return new List<DxfEntity> { circle ?? PolylineOf(shape) };
            }

            if (loop.IsPolyline || loop.Curves.Count == 0)
            {
                return null;
            }

            if (loop.Curves.Count == 1)
            {
                switch (loop.Curves[0])
                {
                    case GeoEllipse3 ellipse:
                        return new List<DxfEntity> { EllipseOf(ellipse) };
                    case GeoSpline3 spline:
                        return new List<DxfEntity> { SplineOf(spline, tolerance) };
                    default:
                        return null;
                }
            }

            var entities = new List<DxfEntity>(loop.Curves.Count);

            foreach (object curve in loop.Curves)
            {
                switch (curve)
                {
                    case GeoLine3 line:
                        entities.Add(SegmentPolyline(line.StartPoint, line.EndPoint, 0.0));
                        break;
                    case GeoArc3 arc:
                        entities.Add(EdgePolyline(new GeoEdge3(arc)));
                        break;
                    case GeoEdge3 edge:
                        entities.Add(EdgePolyline(edge));
                        break;
                    case GeoEllipse3 ellipse:
                        entities.Add(EllipseOf(ellipse));
                        break;
                    case GeoSpline3 spline:
                        entities.Add(SplineOf(spline, tolerance));
                        break;
                    default:
                        return null;
                }
            }

            return entities;
        }

        /// <summary>
        /// The boundary curves of loop <paramref name="loopIndex"/> of <paramref name="hatch"/> suitable for
        /// <see cref="DxfRegionShape.Create"/> (polylines, lines, arcs and whole ellipses); null when the hatch is tilted
        /// or the loop contains a spline edge (not supported in ACIS region creation by GeometryHelper).
        /// </summary>
        internal static List<DxfCurve> RegionCurvesOf(DxfHatch hatch, int loopIndex)
        {
            if (!IsFlatPlan(hatch))
            {
                return null;
            }

            DxfHatchLoop loop;

            try
            {
                loop = hatch.GetLoopAt(loopIndex);
            }
            catch (InvalidOperationException)
            {
                return null;
            }

            CadGrips.HatchBoundary shape = CadGrips.BoundaryOf(loop, loopIndex);

            if (shape != null)
            {
                return new List<DxfCurve> { PolylineOf(shape) };
            }

            if (loop.IsPolyline || loop.Curves.Count == 0)
            {
                return null;
            }

            var curves = new List<DxfCurve>(loop.Curves.Count);

            foreach (object curve in loop.Curves)
            {
                switch (curve)
                {
                    case GeoEllipse3 ellipse:
                        curves.Add(EllipseOf(ellipse));
                        break;
                    case GeoLine3 line:
                        curves.Add(new DxfLine(line.StartPoint, line.EndPoint));
                        break;
                    case GeoArc3 arc:
                        curves.Add(EdgePolyline(new GeoEdge3(arc)));
                        break;
                    case GeoEdge3 edge:
                        curves.Add(EdgePolyline(edge));
                        break;
                    default:
                        return null;
                }
            }

            return curves;
        }

        private static DxfPolyline EdgePolyline(GeoEdge3 edge)
        {
            double bulge = edge.Bulge != 0.0 ? edge.Bulge * (edge.Normal.Z < 0.0 ? -1.0 : 1.0) : 0.0;
            return SegmentPolyline(edge.StartPoint, edge.EndPoint, bulge);
        }

        private static DxfPolyline SegmentPolyline(GeoPoint3 start, GeoPoint3 end, double bulge)
        {
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, new GeoPoint2(start.X, start.Y), bulge, 0.0, 0.0);
            polyline.AddVertexAt(1, new GeoPoint2(end.X, end.Y), 0.0, 0.0, 0.0);
            polyline.Closed = false;
            polyline.Elevation = start.Z;
            return polyline;
        }

        /// <summary>
        /// The closed polyline of a shape: its corners and the bulges of its edges, a circle as two half circles. The first corner
        /// of a polyline is where the loop starts.
        /// </summary>
        /// <param name="shape">The shape.</param>
        /// <returns>The polyline, in no drawing yet.</returns>
        internal static DxfPolyline PolylineOf(CadGrips.HatchBoundary shape)
        {
            var polyline = new DxfPolyline();

            if (shape.IsCircle)
            {
                polyline.AddVertexAt(0, new GeoPoint2(shape.Center.X + shape.Radius, shape.Center.Y), 1.0, 0.0, 0.0);
                polyline.AddVertexAt(1, new GeoPoint2(shape.Center.X - shape.Radius, shape.Center.Y), 1.0, 0.0, 0.0);
            }
            else
            {
                for (int i = 0; i < shape.Points.Count; i++)
                {
                    polyline.AddVertexAt(i, shape.Points[i], shape.Bulges[i], 0.0, 0.0);
                }
            }

            polyline.Closed = true;
            polyline.Elevation = shape.Elevation;
            return polyline;
        }

        /// <summary>
        /// The circle of a shape that is one whole circle, in no drawing yet: a loop of one circle edge, or a loop of arcs that all
        /// turn the same way about one centre and add up to a whole turn, as the loop HATCH finds round a circle is (a circle
        /// cut at the points where other objects cross it is two or three arcs). Null for any other shape.
        /// </summary>
        /// <param name="shape">The shape.</param>
        /// <param name="tolerance">The tolerance: centres within its point tolerance are one.</param>
        /// <returns>The circle, or null.</returns>
        internal static DxfCircle WholeCircle(CadGrips.HatchBoundary shape, Tolerance tolerance)
        {
            GeoPoint2 center = shape.Center;
            double radius = shape.Radius;

            if (!shape.IsCircle)
            {
                double turn = 0.0;
                int n = shape.Points.Count;
                var centers = new GeoPoint2[n];

                for (int i = 0; i < n; i++)
                {
                    double bulge = shape.Bulges[i];

                    if (!CadBoundaryFinder.IsArcBulge(bulge) || (bulge > 0.0) != (shape.Bulges[0] > 0.0))
                    {
                        return null;
                    }

                    GeoPoint2 from = shape.Points[i];
                    GeoPoint2 to = shape.Points[(i + 1) % n];

                    if (
                        !CadBoundaryFinder.Arc(from, to, bulge, out GeoPoint2 arcCenter, out _, out _, out double sweep)
                    )
                    {
                        return null;
                    }

                    turn += Math.Abs(sweep);
                    centers[i] = arcCenter;
                }

                if (Math.Abs(turn - 2.0 * Math.PI) > 1E-6)
                {
                    return null;
                }

                center = centers[0];

                foreach (GeoPoint2 other in centers)
                {
                    if (
                        Math.Abs(other.X - center.X) > tolerance.EqualPoint
                        || Math.Abs(other.Y - center.Y) > tolerance.EqualPoint
                    )
                    {
                        return null;
                    }
                }

                double ex = shape.Points[0].X - center.X;
                double ey = shape.Points[0].Y - center.Y;
                radius = Math.Sqrt(ex * ex + ey * ey);

                if (radius <= tolerance.EqualPoint || double.IsNaN(radius) || double.IsInfinity(radius))
                {
                    return null;
                }
            }

            return new DxfCircle(
                new GeoPoint3(center.X, center.Y, shape.Elevation),
                new GeoVector3(0.0, 0.0, 1.0),
                radius
            );
        }

        /// <summary>
        /// Whether a loop the finder made is the loop of a shape of a hatch: the same corners within the point tolerance, as many
        /// as each other, or the same full circle (whether stored as a circle edge or as circular polyline arcs), which is how a
        /// loop of a hatch that follows no object is told from the objects a pick or a selection found.
        /// </summary>
        /// <param name="shape">The shape of a hatch's loop.</param>
        /// <param name="loop">The loop a pick or a selection found.</param>
        /// <param name="tolerance">The tolerance: corners within its point tolerance are one.</param>
        internal static bool Same(CadGrips.HatchBoundary shape, CadBoundaryLoop loop, Tolerance tolerance)
        {
            if (shape == null || loop == null || loop.Curve != null)
            {
                return false;
            }

            DxfCircle shapeCircle = WholeCircle(shape, tolerance);

            if (shapeCircle != null)
            {
                if (loop.Vertices.Count < 2)
                {
                    return false;
                }

                var asShape = new CadGrips.HatchBoundary { IsCircle = false };

                for (int i = 0; i < loop.Vertices.Count; i++)
                {
                    asShape.Points.Add(loop.Vertices[i]);
                    asShape.Bulges.Add(loop.Bulges[i]);
                }

                DxfCircle circle = WholeCircle(asShape, tolerance);
                return circle != null
                    && Math.Abs(circle.Center.X - shapeCircle.Center.X) <= tolerance.EqualPoint
                    && Math.Abs(circle.Center.Y - shapeCircle.Center.Y) <= tolerance.EqualPoint
                    && Math.Abs(circle.Radius - shapeCircle.Radius) <= tolerance.EqualPoint;
            }

            int n = shape.Points.Count;

            if (n == 0 || n != loop.Vertices.Count)
            {
                return false;
            }

            for (int shift = 0; shift < n; shift++)
            {
                bool forward = true;
                bool reverse = true;

                for (int i = 0; i < n && (forward || reverse); i++)
                {
                    GeoPoint2 lp = loop.Vertices[i];
                    double lb = loop.Bulges[i];

                    if (forward)
                    {
                        int si = (shift + i) % n;
                        GeoPoint2 sp = shape.Points[si];
                        forward =
                            Math.Abs(sp.X - lp.X) <= tolerance.EqualPoint
                            && Math.Abs(sp.Y - lp.Y) <= tolerance.EqualPoint
                            && Math.Abs(shape.Bulges[si] - lb) <= 1E-6;
                    }

                    if (reverse)
                    {
                        int si = (shift - i + n) % n;
                        int prev = (si - 1 + n) % n;
                        GeoPoint2 sp = shape.Points[si];
                        reverse =
                            Math.Abs(sp.X - lp.X) <= tolerance.EqualPoint
                            && Math.Abs(sp.Y - lp.Y) <= tolerance.EqualPoint
                            && Math.Abs(shape.Bulges[prev] + lb) <= 1E-6;
                    }
                }

                if (forward || reverse)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The corners of the box round the outer loops of a hatch's shapes, for the origin a hatch is laid from: a circle by its
        /// centre and radius, the rest by the outline drawn through their arcs, as HATCH boxes the loops it makes.
        /// </summary>
        /// <param name="shapes">The shapes.</param>
        /// <param name="minX">The least X.</param>
        /// <param name="minY">The least Y.</param>
        /// <param name="maxX">The greatest X.</param>
        /// <param name="maxY">The greatest Y.</param>
        /// <returns>False where there is no shape.</returns>
        internal static bool Box(
            IEnumerable<CadGrips.HatchBoundary> shapes,
            out double minX,
            out double minY,
            out double maxX,
            out double maxY
        )
        {
            minX = minY = double.MaxValue;
            maxX = maxY = double.MinValue;
            bool any = false;
            var all = new List<CadGrips.HatchBoundary>(shapes);

            // A hatch whose loops are flagged none of them External (a file of another maker's) is boxed by every loop.
            bool outer = all.Exists(s => s != null && (s.Type & DxfHatchLoopTypes.External) != 0);

            foreach (CadGrips.HatchBoundary shape in all)
            {
                if (shape == null || (outer && (shape.Type & DxfHatchLoopTypes.External) == 0))
                {
                    continue;
                }

                any = true;

                if (shape.IsCircle)
                {
                    minX = Math.Min(minX, shape.Center.X - shape.Radius);
                    maxX = Math.Max(maxX, shape.Center.X + shape.Radius);
                    minY = Math.Min(minY, shape.Center.Y - shape.Radius);
                    maxY = Math.Max(maxY, shape.Center.Y + shape.Radius);
                    continue;
                }

                // The outline drawn through the arcs, as HATCH boxes the loops it makes: a loop with a bulge is boxed past its corners.
                foreach (
                    GeoPoint2 point in CadBoundaryFinder
                        .Corners(shape.Points, shape.Bulges, Array.Empty<string>())
                        .Outline
                )
                {
                    minX = Math.Min(minX, point.X);
                    maxX = Math.Max(maxX, point.X);
                    minY = Math.Min(minY, point.Y);
                    maxY = Math.Max(maxY, point.Y);
                }
            }

            return any;
        }
    }
}
