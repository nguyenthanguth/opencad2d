using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Matrix3d = OpenCAD2D.Geometry.Matrix3d;
using Point2d = OpenCAD2D.Geometry.Point2d;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector2d = OpenCAD2D.Geometry.Vector2d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    // The edges of hatch loops: entities and curves of the plane to the library's shapes in world coordinates, and back.
    internal static class HatchEdges
    {
        private const double FullTurn = 2.0 * Math.PI;

        // The loops entities make: a region gives each of its own, the curves of all the others one loop, end to end.
        internal static List<DxfHatchLoop> Of(DxfHatchLoopTypes type, IReadOnlyList<DxfEntity> entities)
        {
            var loops = new List<DxfHatchLoop>();
            var edges = new List<object>();

            foreach (DxfEntity entity in entities)
            {
                if (entity is DxfUnknownEntity region && region.GetRegionShape() is DxfRegionShape shape)
                {
                    foreach (DxfRegionLoop part in shape.Loops)
                    {
                        loops.Add(new DxfHatchLoop(type, Chained(part.Curves.SelectMany(Shapes).ToList())));
                    }
                }
                else
                {
                    edges.AddRange(Shapes(entity));
                }
            }

            if (edges.Count > 0)
            {
                loops.Insert(0, new DxfHatchLoop(type, Chained(edges)));
            }

            return loops.Count > 0 ? loops : throw new Exception(ErrorStatus.InvalidInput);
        }

        private static IEnumerable<object> Shapes(DxfEntity entity)
        {
            switch (entity)
            {
                case DxfLine line:
                    return new object[] { line.ToGeoLine3() };
                case DxfArc arc:
                    return new object[] { arc.ToGeoArc3() };
                case DxfCircle circle:
                    return new object[] { circle.ToGeoCircle3() };
                case DxfEllipse ellipse:
                    return new object[] { ellipse.Closed ? ellipse.ToGeoEllipse3() : ellipse.ToGeoSpline3() };
                case DxfSpline spline:
                    return new object[] { spline.ToGeoSpline3() };
                case DxfPolyline:
                case DxfPolyline2d:
                    return entity.Explode().SelectMany(Shapes).ToList();
                default:
                    throw new Exception(ErrorStatus.InvalidInput);
            }
        }

        // The edges in the order they run round, each turned the way the one before ends.
        private static List<object> Chained(List<object> edges)
        {
            double close = GeometryHelper.Tolerance.Default.EqualPoint;

            if (edges.Count == 1 && edges[0] is GeoCircle3 or GeoEllipse3)
            {
                return edges;
            }

            var left = new List<object>(edges);
            var chain = new List<object> { left[0] };
            left.RemoveAt(0);
            (GeoPoint3 start, GeoPoint3 end) = Ends(chain[0]);

            while (left.Count > 0)
            {
                int next = left.FindIndex(e => Ends(e).Start.DistanceTo(end) <= close);
                object turned = next >= 0 ? left[next] : null;

                if (next < 0)
                {
                    next = left.FindIndex(e => Ends(e).End.DistanceTo(end) <= close);

                    if (next < 0)
                    {
                        throw new Exception(ErrorStatus.InvalidInput);
                    }

                    turned = Reversed(left[next]);
                }

                chain.Add(turned);
                end = Ends(turned).End;
                left.RemoveAt(next);
            }

            return end.DistanceTo(start) <= close ? chain : throw new Exception(ErrorStatus.InvalidInput);
        }

        private static bool Closes(List<object> edges)
        {
            if (edges.Exists(e => e is GeoCircle3 or GeoEllipse3))
            {
                return true;
            }

            return Ends(edges[^1]).End.DistanceTo(Ends(edges[0]).Start) <= GeometryHelper.Tolerance.Default.EqualPoint;
        }

        private static (GeoPoint3 Start, GeoPoint3 End) Ends(object edge) =>
            edge switch
            {
                GeoLine3 line => (line.StartPoint, line.EndPoint),
                GeoArc3 arc => (arc.StartPoint, arc.EndPoint),
                GeoSpline3 spline => (spline.StartPoint, spline.EndPoint),
                _ => throw new Exception(ErrorStatus.InvalidInput),
            };

        private static object Reversed(object edge) =>
            edge switch
            {
                GeoLine3 line => line.Reverse(),
                GeoArc3 arc => arc.Reverse(),
                GeoSpline3 spline => spline.Reverse(),
                _ => edge,
            };

        // A loop of ours as the library's, at a height of its plane; null for one of nothing.
        internal static DxfHatchLoop To(HatchLoop loop, Matrix3d world, double elevation)
        {
            var type = (DxfHatchLoopTypes)loop.LoopType;
            GeoPoint3 At(Point2d p) => Wrapping.To(new Point3d(p.X, p.Y, elevation).TransformBy(world));

            if (loop.IsPolyline)
            {
                if (loop.Polyline.Count == 0)
                {
                    return null;
                }

                GeoVector3 up = Wrapping.To(Vector3d.ZAxis.TransformBy(world));
                var points = new List<GeoPoint3>();
                var bulges = new List<double>();

                for (int i = 0; i < loop.Polyline.Count; i++)
                {
                    points.Add(At(loop.Polyline[i].Vertex));
                    bulges.Add(loop.Polyline[i].Bulge);
                }

                var normals = Enumerable.Repeat(up, points.Count).ToList();
                DxfHatchLoop made = null;
                Refusals.Run(() => made = new DxfHatchLoop(type, new GeoPolygonArc3(points, bulges, normals)));
                return made;
            }

            if (loop.Curves.Count == 0)
            {
                return null;
            }

            var edges = new List<object>();

            foreach (Curve2d curve in loop.Curves)
            {
                Refusals.Run(() => edges.Add(Edge(curve, world, elevation)));
            }

            // Edges that do not come back to where they start are a loop flagged as not closed, as AutoCAD 2021 takes them.
            if (!Closes(edges))
            {
                type |= DxfHatchLoopTypes.NotClosed;
            }

            DxfHatchLoop whole = null;
            Refusals.Run(() => whole = new DxfHatchLoop(type, edges));
            return whole;
        }

        private static object Edge(Curve2d curve, Matrix3d world, double elevation)
        {
            GeoPoint3 At(Point2d p) => Wrapping.To(new Point3d(p.X, p.Y, elevation).TransformBy(world));
            GeoVector3 Along(Vector2d v) => Wrapping.To(new Vector3d(v.X, v.Y, 0.0).TransformBy(world));
            GeoVector3 up = Wrapping.To(Vector3d.ZAxis.TransformBy(world));

            switch (curve)
            {
                case LineSegment2d line:
                    return new GeoLine3(At(line.StartPoint), At(line.EndPoint));

                case CircularArc2d arc:
                {
                    Interval run = arc.GetInterval();
                    double sweep = run.UpperBound - run.LowerBound;

                    if (sweep >= FullTurn - 1e-9)
                    {
                        return new GeoCircle3(At(arc.Center), arc.IsClockWise ? up.Multiply(-1.0) : up, arc.Radius);
                    }

                    return GeoArc3.FromThreePoints(
                        At(arc.EvaluatePoint(run.LowerBound)),
                        At(arc.EvaluatePoint(run.LowerBound + sweep / 2.0)),
                        At(arc.EvaluatePoint(run.UpperBound))
                    );
                }

                case EllipticalArc2d oval:
                {
                    GeoVector3 normal = oval.IsClockWise ? up.Multiply(-1.0) : up;

                    if (oval.EndAngle - oval.StartAngle >= FullTurn - 1e-9)
                    {
                        return new GeoEllipse3(
                            At(oval.Center),
                            normal,
                            Along(oval.MajorAxis),
                            oval.MajorRadius,
                            oval.MinorRadius
                        );
                    }

                    var piece = new DxfEllipse(
                        At(oval.Center),
                        normal,
                        Along(oval.MajorAxis) * oval.MajorRadius,
                        oval.MinorRadius / oval.MajorRadius,
                        oval.StartAngle,
                        oval.EndAngle
                    );
                    return piece.ToGeoSpline3();
                }

                case NurbCurve2d spline:
                {
                    NurbCurve2dData data = spline.DefinitionData;
                    return new GeoSpline3(
                        data.Degree,
                        data.ControlPoints.Cast<Point2d>().Select(At).ToList(),
                        data.Knots.Cast<double>().ToList(),
                        data.Rational ? data.Weights.Cast<double>().ToList() : null
                    );
                }

                default:
                    throw new Exception(ErrorStatus.InvalidInput);
            }
        }

        // The library's loop as ours, in the plane's own coordinates.
        internal static HatchLoop From(DxfHatchLoop loop, Matrix3d plane)
        {
            var made = new HatchLoop((HatchLoopTypes)loop.LoopType);
            Point2d At(GeoPoint3 p)
            {
                Point3d flat = Wrapping.From(p).TransformBy(plane);
                return new Point2d(flat.X, flat.Y);
            }

            if (made.IsPolyline)
            {
                (IReadOnlyList<GeoPoint3> points, IReadOnlyList<double> bulges) = loop.Polyline switch
                {
                    GeoPolygonArc3 closed => (closed.Vertices, closed.Bulges),
                    GeoPolylineArc3 open => (open.Vertices, open.Bulges),
                    _ => throw new Exception(ErrorStatus.NotApplicable),
                };

                for (int i = 0; i < points.Count; i++)
                {
                    made.Polyline.Add(new BulgeVertex(At(points[i]), bulges[i]));
                }

                return made;
            }

            foreach (object edge in loop.Curves)
            {
                foreach (object part in Parts(edge))
                {
                    made.Curves.Add(Flat(part, At, plane));
                }
            }

            return made;
        }

        private static IEnumerable<object> Parts(object edge)
        {
            switch (edge)
            {
                case GeoEdge3 one:
                    yield return one.IsArc ? one.ToArc() : one.ToLine();
                    break;
                case GeoPolylineArc3 chain:
                    for (int i = 0; i < chain.EdgeCount; i++)
                    {
                        GeoEdge3 part = chain.GetEdgeAt(i);
                        yield return part.IsArc ? part.ToArc() : part.ToLine();
                    }

                    break;
                default:
                    yield return edge;
                    break;
            }
        }

        private static Curve2d Flat(object edge, Func<GeoPoint3, Point2d> at, Matrix3d plane)
        {
            Vector2d Along(GeoVector3 v)
            {
                Vector3d flat = Wrapping.From(v).TransformBy(plane);
                return new Vector2d(flat.X, flat.Y);
            }

            double Angle(Point2d center, Point2d p, bool clockwise)
            {
                double angle = Math.Atan2(p.Y - center.Y, p.X - center.X) * (clockwise ? -1.0 : 1.0);
                return angle < -1e-9 ? angle + FullTurn : Math.Max(angle, 0.0);
            }

            switch (edge)
            {
                case GeoLine3 line:
                    return new LineSegment2d(at(line.StartPoint), at(line.EndPoint));

                case GeoArc3 arc:
                {
                    Point2d center = at(arc.Center);
                    Point2d start = at(arc.StartPoint);
                    Point2d middle = at(arc.MidPoint);
                    bool clockwise =
                        (start.X - center.X) * (middle.Y - center.Y) - (start.Y - center.Y) * (middle.X - center.X)
                        < 0.0;
                    double from = Angle(center, start, clockwise);
                    return new CircularArc2d(
                        center,
                        arc.Radius,
                        from,
                        from + arc.Length / arc.Radius,
                        new Vector2d(1.0, 0.0),
                        clockwise
                    );
                }

                case GeoCircle3 circle:
                    return new CircularArc2d(
                        at(circle.Center),
                        circle.Radius,
                        0.0,
                        FullTurn,
                        new Vector2d(1.0, 0.0),
                        Wrapping.From(circle.Normal).TransformBy(plane).Z < 0.0
                    );

                case GeoEllipse3 oval:
                {
                    Vector2d major = Along(oval.MajorAxis).GetNormal();
                    bool clockwise = Wrapping.From(oval.Normal).TransformBy(plane).Z < 0.0;
                    Vector2d minor = clockwise ? new Vector2d(major.Y, -major.X) : new Vector2d(-major.Y, major.X);
                    return new EllipticalArc2d(at(oval.Center), major, minor, oval.MajorRadius, oval.MinorRadius);
                }

                case GeoSpline3 spline:
                {
                    var knots = new KnotCollection();

                    foreach (double knot in spline.Knots)
                    {
                        knots.Add(knot);
                    }

                    var points = new Point2dCollection();

                    foreach (GeoPoint3 point in spline.ControlPoints)
                    {
                        points.Add(at(point));
                    }

                    if (spline.Weights == null || spline.Weights.Count == 0 || spline.Weights.All(w => w == 1.0))
                    {
                        return new NurbCurve2d(spline.Degree, knots, points, false);
                    }

                    var weights = new DoubleCollection();

                    foreach (double weight in spline.Weights)
                    {
                        weights.Add(weight);
                    }

                    return new NurbCurve2d(spline.Degree, knots, points, weights, false);
                }

                default:
                    throw new Exception(ErrorStatus.NotApplicable);
            }
        }
    }
}
