using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Exact partial elliptic arc edge carried on a <see cref="CadBoundaryLoop"/> so HATCH writes DXF group <c>72 = 3</c>
    /// (elliptic arc) rather than degenerating to a spline, and BOUNDARY / HATCHGENERATEBOUNDARY / -HATCHEDIT recreate
    /// Boundary preserve exact <see cref="DxfEllipse"/> geometry.
    /// </summary>
    internal sealed class CadEllipticArcEdge
    {
        internal CadEllipticArcEdge(GeoEllipse3 ellipse, double paramFrom, double paramTo, bool ccw)
        {
            Ellipse = ellipse;
            ParamFrom = paramFrom;
            ParamTo = paramTo;
            Ccw = ccw;
        }

        internal GeoEllipse3 Ellipse { get; }

        internal double ParamFrom { get; }

        internal double ParamTo { get; }

        internal bool Ccw { get; }

        internal GeoPoint3 StartPoint => PointAtParam(Ccw ? ParamFrom : ParamTo);

        internal GeoPoint3 EndPoint => PointAtParam(Ccw ? ParamTo : ParamFrom);

        internal GeoPoint3 PointAtParam(double param)
        {
            GeoVector3 major = Ellipse.MajorAxis * Ellipse.MajorRadius;
            GeoVector3 minor = Ellipse.Normal.CrossProduct(Ellipse.MajorAxis) * Ellipse.MinorRadius;
            return Ellipse.Center + major * Math.Cos(param) + minor * Math.Sin(param);
        }

        internal CadEllipticArcEdge Reversed() => new CadEllipticArcEdge(Ellipse, ParamFrom, ParamTo, !Ccw);

        internal DxfEllipse ToDxfEllipse()
        {
            GeoVector3 major = Ellipse.MajorAxis * Ellipse.MajorRadius;
            double ratio = Ellipse.MinorRadius / Ellipse.MajorRadius;
            var entity = new DxfEllipse(Ellipse.Center, Ellipse.Normal, major, ratio, 0.0, 2.0 * Math.PI);
            double span = ParamTo - ParamFrom;

            if (span < 2.0 * Math.PI - 1E-9)
            {
                entity.StartParam = ParamFrom;
                entity.EndParam = ParamTo;
            }

            return entity;
        }

        internal GeoSpline3 ToGeoSpline3()
        {
            GeoSpline3 spline = ToDxfEllipse().ToGeoSpline3();
            return Ccw ? spline : spline.Reverse();
        }

        /// <summary>Encodes this elliptic arc as DXF HATCH edge groups (<c>72 = 3</c>) matching AutoCAD 2021 and GeometryHelper.</summary>
        internal List<KeyValuePair<int, string>> ToHatchGroups()
        {
            double ratio = Ellipse.MinorRadius / Ellipse.MajorRadius;
            GeoVector3 major = Ellipse.MajorAxis * Ellipse.MajorRadius;
            double span = ParamTo - ParamFrom;
            double g50;
            double g51;

            if (span >= 2.0 * Math.PI - 1E-9)
            {
                g50 = 0.0;
                g51 = 360.0;
            }
            else
            {
                double startDeg = PolarDeg(ParamFrom, ratio);
                double endDeg = PolarDeg(ParamTo, ratio);
                g50 = Ccw ? startDeg : NormDeg(360.0 - endDeg);
                g51 = Ccw ? endDeg : NormDeg(360.0 - startDeg);
            }

            return new List<KeyValuePair<int, string>>(9)
            {
                new KeyValuePair<int, string>(72, "3"),
                new KeyValuePair<int, string>(10, NumStr(Ellipse.Center.X)),
                new KeyValuePair<int, string>(20, NumStr(Ellipse.Center.Y)),
                new KeyValuePair<int, string>(11, NumStr(major.X)),
                new KeyValuePair<int, string>(21, NumStr(major.Y)),
                new KeyValuePair<int, string>(40, NumStr(ratio)),
                new KeyValuePair<int, string>(50, NumStr(g50)),
                new KeyValuePair<int, string>(51, NumStr(g51)),
                new KeyValuePair<int, string>(73, Ccw ? "1" : "0"),
            };
        }

        private static double PolarDeg(double param, double ratio) =>
            NormDeg(Math.Atan2(Math.Sin(param) * ratio, Math.Cos(param)) * (180.0 / Math.PI));

        private static double NormDeg(double deg)
        {
            deg %= 360.0;
            return deg < 0.0 ? deg + 360.0 : deg;
        }

        private static string NumStr(double value) => value.ToString("G17", CultureInfo.InvariantCulture);
    }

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
        /// Builds a <see cref="DxfHatchLoop"/> from <paramref name="edges"/>, preserving any <see cref="CadEllipticArcEdge"/>
        /// as an exact DXF <c>72 = 3</c> elliptic arc group in the loop's raw groups while keeping all other loops on the
        /// standard <see cref="DxfHatchLoop"/> constructor.
        /// </summary>
        internal static DxfHatchLoop BuildEdgeLoop(DxfHatchLoopTypes type, IReadOnlyList<object> edges)
        {
            bool hasEllipticArc = false;

            for (int i = 0; i < edges.Count; i++)
            {
                if (edges[i] is CadEllipticArcEdge)
                {
                    hasEllipticArc = true;
                    break;
                }
            }

            if (!hasEllipticArc)
            {
                return new DxfHatchLoop(type, edges);
            }

            DxfHatchLoopTypes cleanType = type & ~DxfHatchLoopTypes.Polyline;
            var curves = new List<object>(edges.Count);
            var groups = new List<KeyValuePair<int, string>>
            {
                new KeyValuePair<int, string>(92, ((int)cleanType).ToString(CultureInfo.InvariantCulture)),
                new KeyValuePair<int, string>(93, edges.Count.ToString(CultureInfo.InvariantCulture)),
            };

            foreach (object edge in edges)
            {
                if (edge is CadEllipticArcEdge ellArc)
                {
                    curves.Add(ellArc.ToGeoSpline3());
                    groups.AddRange(ellArc.ToHatchGroups());
                    continue;
                }

                curves.Add(edge);
                var tmp = new DxfHatch();
                tmp.AppendLoop(new DxfHatchLoop(DxfHatchLoopTypes.NotClosed, new[] { edge }));
                DxfHatchLoop encoded = tmp.GetLoopAt(0);
                List<KeyValuePair<int, string>> raw = encoded.Groups;
                int start = raw.FindIndex(g => g.Key == 72);
                int end = raw.Count;

                while (end > 1 && raw[end - 1].Key == 330)
                {
                    end--;
                }

                if (end > 1 && raw[end - 1].Key == 97)
                {
                    end--;
                }

                if (start >= 0 && end > start)
                {
                    for (int i = start; i < end; i++)
                    {
                        groups.Add(raw[i]);
                    }
                }
            }

            groups.Add(new KeyValuePair<int, string>(97, "0"));
            return new DxfHatchLoop(cleanType, null, curves.AsReadOnly(), groups, GeoVector3.ZAxis, 0.0);
        }

        /// <summary>
        /// The boundary entities of an in-memory <see cref="CadBoundaryLoop"/> (for HPBOUNDRETAIN fallback when ACIS
        /// region creation is unavailable, such as closed splines or R12 drawings).
        /// </summary>
        internal static List<DxfEntity> BoundaryEntitiesOfLoop(CadBoundaryLoop loop, Tolerance tolerance)
        {
            if (loop.Curve is GeoEllipse3 geoEllipse)
            {
                return new List<DxfEntity> { EllipseOf(geoEllipse) };
            }

            if (loop.Curve is GeoSpline3 geoSpline)
            {
                return new List<DxfEntity> { SplineOf(geoSpline, tolerance) };
            }

            if (loop.Edges != null && loop.Edges.Count > 0)
            {
                var entities = new List<DxfEntity>(loop.Edges.Count);

                foreach (object edge in loop.Edges)
                {
                    switch (edge)
                    {
                        case CadEllipticArcEdge ellArc:
                            entities.Add(ellArc.ToDxfEllipse());
                            break;
                        case GeoEllipse3 e3:
                            entities.Add(EllipseOf(e3));
                            break;
                        case GeoSpline3 s3:
                            entities.Add(SplineOf(s3, tolerance));
                            break;
                        case GeoLine3 line:
                            entities.Add(SegmentPolyline(line.StartPoint, line.EndPoint, 0.0));
                            break;
                        case GeoArc3 arc:
                            entities.Add(EdgePolyline(new GeoEdge3(arc)));
                            break;
                        case GeoEdge3 ge:
                            entities.Add(EdgePolyline(ge));
                            break;
                        default:
                            return null;
                    }
                }

                return entities;
            }

            return null;
        }

        /// <summary>Splits a non-polyline <see cref="DxfHatchLoop"/>'s raw DXF groups into one block per edge (starting at group 72).</summary>
        private static List<List<KeyValuePair<int, string>>> EdgeGroupBlocks(DxfHatchLoop loop)
        {
            List<KeyValuePair<int, string>> raw = loop.Groups;

            if (raw == null || raw.Count == 0)
            {
                return null;
            }

            int body = raw.Count;

            while (body > 1 && raw[body - 1].Key == 330)
            {
                body--;
            }

            if (body > 1 && raw[body - 1].Key == 97)
            {
                body--;
            }

            var blocks = new List<List<KeyValuePair<int, string>>>();
            List<KeyValuePair<int, string>> current = null;

            for (int i = 1; i < body; i++)
            {
                if (raw[i].Key == 72)
                {
                    if (current != null)
                    {
                        blocks.Add(current);
                    }

                    current = new List<KeyValuePair<int, string>>();
                }

                current?.Add(raw[i]);
            }

            if (current != null)
            {
                blocks.Add(current);
            }

            return blocks;
        }

        /// <summary>Reconstructs an exact <see cref="DxfEllipse"/> (whole or partial arc) from a DXF <c>72 = 3</c> edge group block.</summary>
        private static DxfEllipse TryEllipseFromEdgeGroups(
            List<KeyValuePair<int, string>> groups,
            GeoVector3 normal,
            double elevation
        )
        {
            if (groups == null || groups.Count == 0 || groups[0].Key != 72 || groups[0].Value.Trim() != "3")
            {
                return null;
            }

            double cx = 0.0;
            double cy = 0.0;
            double mx = 0.0;
            double my = 0.0;
            double ratio = 1.0;
            double a = 0.0;
            double b = 360.0;
            bool ccw = true;

            foreach (KeyValuePair<int, string> g in groups)
            {
                switch (g.Key)
                {
                    case 10:
                        double.TryParse(g.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out cx);
                        break;
                    case 20:
                        double.TryParse(g.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out cy);
                        break;
                    case 11:
                        double.TryParse(g.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out mx);
                        break;
                    case 21:
                        double.TryParse(g.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out my);
                        break;
                    case 40:
                        double.TryParse(g.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out ratio);
                        break;
                    case 50:
                        double.TryParse(g.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out a);
                        break;
                    case 51:
                        double.TryParse(g.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out b);
                        break;
                    case 73:
                        if (int.TryParse(g.Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
                        {
                            ccw = v != 0;
                        }

                        break;
                }
            }

            double majorLen = Math.Sqrt(mx * mx + my * my);

            if (!(majorLen > 0.0) || !(ratio > 0.0))
            {
                return null;
            }

            double startDeg = ccw ? a : 360.0 - b;
            double endDeg = ccw ? b : 360.0 - a;
            double spanDeg = (endDeg - startDeg) % 360.0;

            if (spanDeg <= 0.0)
            {
                spanDeg += 360.0;
            }

            GeoPoint3 center = new GeoPoint3(cx, cy, elevation);
            GeoVector3 majorVec = new GeoVector3(mx, my, 0.0);

            if (ratio > 1.0)
            {
                // Swap axes if an external DXF stored ratio > 1.0 (keeping ratio <= 1.0 as DxfEllipse requires).
                majorVec = new GeoVector3(-my * ratio, mx * ratio, 0.0);
                ratio = 1.0 / ratio;
                startDeg -= 90.0;
                endDeg -= 90.0;
            }

            var ellipse = new DxfEllipse(center, normal, majorVec, ratio, 0.0, 2.0 * Math.PI);

            if (spanDeg < 360.0 - 1E-9)
            {
                double sRad = startDeg * (Math.PI / 180.0);
                double eRad = endDeg * (Math.PI / 180.0);
                double from = Math.Atan2(Math.Sin(sRad) / ratio, Math.Cos(sRad));
                double to = Math.Atan2(Math.Sin(eRad) / ratio, Math.Cos(eRad));

                while (to <= from)
                {
                    to += 2.0 * Math.PI;
                }

                ellipse.StartParam = from;
                ellipse.EndParam = to;
            }

            return ellipse;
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

            List<List<KeyValuePair<int, string>>> edgeBlocks = EdgeGroupBlocks(loop);

            if (loop.Curves.Count == 1)
            {
                if (edgeBlocks != null && edgeBlocks.Count == 1)
                {
                    DxfEllipse fromGroup = TryEllipseFromEdgeGroups(edgeBlocks[0], loop.Normal, loop.Elevation);

                    if (fromGroup != null)
                    {
                        return new List<DxfEntity> { fromGroup };
                    }
                }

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

            for (int k = 0; k < loop.Curves.Count; k++)
            {
                if (edgeBlocks != null && k < edgeBlocks.Count)
                {
                    DxfEllipse fromGroup = TryEllipseFromEdgeGroups(edgeBlocks[k], loop.Normal, loop.Elevation);

                    if (fromGroup != null)
                    {
                        entities.Add(fromGroup);
                        continue;
                    }
                }

                switch (loop.Curves[k])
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
        /// <see cref="DxfRegionShape.Create"/> (polylines, lines, arcs, whole ellipses and partial elliptic arcs);
        /// null when the hatch is tilted or the loop contains a spline edge (not supported in ACIS region creation by
        /// GeometryHelper).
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

            List<List<KeyValuePair<int, string>>> edgeBlocks = EdgeGroupBlocks(loop);
            var curves = new List<DxfCurve>(loop.Curves.Count);

            for (int k = 0; k < loop.Curves.Count; k++)
            {
                if (edgeBlocks != null && k < edgeBlocks.Count)
                {
                    DxfEllipse fromGroup = TryEllipseFromEdgeGroups(edgeBlocks[k], loop.Normal, loop.Elevation);

                    if (fromGroup != null)
                    {
                        curves.Add(fromGroup);
                        continue;
                    }
                }

                switch (loop.Curves[k])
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

        internal static DxfPolyline EdgePolyline(GeoEdge3 edge)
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

        /// <summary>
        /// Updates associative <see cref="DxfHatch"/> loops tied to any <see cref="DxfDBText"/>, <see cref="DxfMText"/>
        /// or <see cref="DxfBlockReference"/> changed by an edit, in the same undo step (matching AutoCAD 2021
        /// probe3 F8-TEXT-AFTER-MOVE and F8-BLK-AFTER-MOVE). Unchanged loops keep their original groups verbatim.
        /// </summary>
        internal static List<CadEditRecord> FollowTextAndBlocks(
            CadDocument document,
            IReadOnlyList<CadEditRecord> planned,
            IReadOnlyList<CadEditRecord> made
        )
        {
            var followed = new List<CadEditRecord>();
            HashSet<string> touched = null;
            HashSet<string> transformedHatches = null;
            List<CadSpace> spaces = null;

            foreach (IReadOnlyList<CadEditRecord> list in new[] { planned, made })
            {
                if (list == null)
                {
                    continue;
                }

                foreach (CadEditRecord record in list)
                {
                    if (string.IsNullOrEmpty(record.Handle))
                    {
                        continue;
                    }

                    switch (record.Kind)
                    {
                        case CadEditRecordKind.Transformed:
                        case CadEditRecordKind.Reshaped:
                        case CadEditRecordKind.PropertyChanged:
                            break;
                        default:
                            continue;
                    }

                    DxfEntity entity = document.FindEntity(record.Handle);

                    if (entity is DxfHatch && record.Kind == CadEditRecordKind.Transformed)
                    {
                        (
                            transformedHatches
                            ?? (transformedHatches = new HashSet<string>(StringComparer.OrdinalIgnoreCase))
                        ).Add(record.Handle);
                        continue;
                    }

                    if (entity is DxfDBText || entity is DxfMText || entity is DxfBlockReference)
                    {
                        if (touched == null)
                        {
                            touched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        }

                        if (touched.Add(record.Handle))
                        {
                            CadSpace space = document.FindSpace(record.Handle);

                            if (space != null)
                            {
                                if (spaces == null)
                                {
                                    spaces = new List<CadSpace>();
                                }

                                if (!spaces.Contains(space))
                                {
                                    spaces.Add(space);
                                }
                            }
                        }
                    }
                }
            }

            if (touched == null || spaces == null)
            {
                return followed;
            }

            foreach (CadSpace space in spaces)
            {
                foreach (DxfEntity entity in space.Block)
                {
                    if (
                        !(entity is DxfHatch hatch)
                        || hatch.IsErased
                        || !hatch.Associative
                        || hatch.NumberOfLoops == 0
                        || (transformedHatches != null && transformedHatches.Contains(hatch.Handle))
                        || CadLayerEditor.IsLocked(document.Database, hatch.Layer)
                    )
                    {
                        continue;
                    }

                    if (UpdateHatchTextAndBlockLoops(document, hatch, touched))
                    {
                        followed.Add(
                            new CadEditRecord(CadEditRecordKind.Reshaped, hatch.Handle) { Space = space.Name }
                        );
                    }
                }
            }

            return followed;
        }

        private static bool UpdateHatchTextAndBlockLoops(CadDocument document, DxfHatch hatch, HashSet<string> touched)
        {
            bool anyTouched = false;
            int count = hatch.NumberOfLoops;

            for (int i = 0; i < count; i++)
            {
                IReadOnlyList<DxfEntity> assoc = hatch.GetAssociatedObjectsAt(i);

                if (assoc.Count == 1 && !string.IsNullOrEmpty(assoc[0].Handle) && touched.Contains(assoc[0].Handle))
                {
                    anyTouched = true;
                    break;
                }
            }

            if (!anyTouched)
            {
                return false;
            }

            var updatedLoops = new List<(DxfHatchLoop Loop, CadBoundaryLoop PolyLoop, DxfHatchLoopTypes PolyType)>(
                count
            );
            var updatedAssoc = new List<IReadOnlyList<DxfEntity>>(count);
            var rebuiltBlocks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool changed = false;

            for (int i = 0; i < count; i++)
            {
                DxfHatchLoop existing = hatch.GetLoopAt(i);
                IReadOnlyList<DxfEntity> assoc = hatch.GetAssociatedObjectsAt(i);

                if (assoc.Count == 1 && !string.IsNullOrEmpty(assoc[0].Handle) && touched.Contains(assoc[0].Handle))
                {
                    DxfEntity target = assoc[0];

                    if (target is DxfDBText || target is DxfMText)
                    {
                        CadBoundaryLoop rebuilt = CadBoundaryFinder.TextBoxLoop(
                            document,
                            target,
                            target.Handle,
                            Tolerance.Default
                        );

                        if (rebuilt != null && rebuilt.Edges != null && rebuilt.Edges.Count > 0)
                        {
                            updatedLoops.Add((BuildEdgeLoop(existing.LoopType, rebuilt.Edges), null, default));
                            updatedAssoc.Add(new DxfEntity[] { target });
                            changed = true;
                            continue;
                        }
                    }
                    else if (target is DxfBlockReference)
                    {
                        if (!rebuiltBlocks.Add(target.Handle))
                        {
                            // All loops of this block reference were already emitted when its first loop was seen.
                            changed = true;
                            continue;
                        }

                        IReadOnlyList<CadBoundaryLoop> blockLoops = CadBoundaryFinder.FromObjects(
                            document,
                            new[] { target.Handle },
                            Tolerance.Default,
                            out _
                        );

                        if (blockLoops.Count > 0)
                        {
                            foreach (CadBoundaryLoop bl in blockLoops)
                            {
                                if (bl.Edges != null && bl.Edges.Count > 0)
                                {
                                    updatedLoops.Add((BuildEdgeLoop(existing.LoopType, bl.Edges), null, default));
                                }
                                else if (bl.Curve != null)
                                {
                                    updatedLoops.Add(
                                        (new DxfHatchLoop(existing.LoopType, new[] { bl.Curve }), null, default)
                                    );
                                }
                                else if (bl.Vertices.Count > 0)
                                {
                                    if (existing.IsPolyline)
                                    {
                                        updatedLoops.Add((null, bl, existing.LoopType));
                                    }
                                    else
                                    {
                                        var up = new GeoVector3(0.0, 0.0, 1.0);
                                        var corners = new List<GeoPoint3>(bl.Vertices.Count);

                                        for (int v = 0; v < bl.Vertices.Count; v++)
                                        {
                                            corners.Add(new GeoPoint3(bl.Vertices[v].X, bl.Vertices[v].Y, 0.0));
                                        }

                                        var normals = new GeoVector3[bl.Bulges.Count];

                                        for (int v = 0; v < normals.Length; v++)
                                        {
                                            normals[v] = up;
                                        }

                                        updatedLoops.Add(
                                            (
                                                new DxfHatchLoop(
                                                    existing.LoopType,
                                                    new object[] { new GeoPolygonArc3(corners, bl.Bulges, normals) }
                                                ),
                                                null,
                                                default
                                            )
                                        );
                                    }
                                }

                                updatedAssoc.Add(new DxfEntity[] { target });
                            }

                            changed = true;
                            continue;
                        }
                    }
                }

                updatedLoops.Add((existing, null, default));
                updatedAssoc.Add(assoc);
            }

            if (!changed)
            {
                return false;
            }

            for (int i = hatch.NumberOfLoops - 1; i >= 0; i--)
            {
                hatch.RemoveLoopAt(i);
            }

            foreach ((DxfHatchLoop loop, CadBoundaryLoop polyLoop, DxfHatchLoopTypes polyType) in updatedLoops)
            {
                if (polyLoop != null)
                {
                    hatch.AppendLoop(polyType, polyLoop.Vertices, polyLoop.Bulges);
                }
                else
                {
                    hatch.AppendLoop(loop);
                }
            }

            hatch.SetAssociatedObjects(updatedAssoc);
            return true;
        }
    }
}
