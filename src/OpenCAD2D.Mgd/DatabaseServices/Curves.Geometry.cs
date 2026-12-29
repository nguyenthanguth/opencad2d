using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Tolerance = OpenCAD2D.Geometry.Tolerance;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    // A curve of the drawing as a curve of Geometry, and back.
    public abstract partial class Curve
    {
        /// <summary>
        /// Gets the curve as one of <c>Geometry</c>: a line as a segment whose parameter is the length, a polyline as a
        /// composite curve of segments and arcs.
        /// </summary>
        /// <returns>A new curve.</returns>
        /// <exception cref="Runtime.Exception">eDegenerateGeometry for a polyline of fewer than two vertices.</exception>
        public Curve3d GetGeCurve() => GetGeCurve(Tolerance.Global);

        /// <summary>Gets the curve as one of <c>Geometry</c>.</summary>
        /// <param name="tolerance">The tolerance a part of no length is left out by.</param>
        /// <returns>A new curve.</returns>
        public Curve3d GetGeCurve(Tolerance tolerance)
        {
            Started();

            switch (Dxf)
            {
                case DxfLine line:
                    return Segment(Wrapping.From(line.StartPoint), Wrapping.From(line.EndPoint), true, tolerance);
                case DxfRay ray:
                    return new Ray3d(Wrapping.From(ray.BasePoint), Wrapping.From(ray.UnitDir));
                case DxfXline xline:
                    return new Line3d(Wrapping.From(xline.BasePoint), Wrapping.From(xline.UnitDir));
                case DxfCircle circle:
                {
                    Vector3d normal = Wrapping.From(circle.Normal);
                    return new CircularArc3d(
                        Wrapping.From(circle.Center),
                        normal,
                        Conics.AxisOf(normal),
                        circle.Radius,
                        0.0,
                        2.0 * Math.PI
                    );
                }
                case DxfArc arc:
                {
                    Vector3d normal = Wrapping.From(arc.Normal);
                    return new CircularArc3d(
                        Wrapping.From(arc.Center),
                        normal,
                        Conics.AxisOf(normal),
                        arc.Radius,
                        arc.StartAngle,
                        Whole(arc) ? arc.StartAngle : arc.EndParam
                    );
                }
                case DxfEllipse ellipse:
                    return new EllipticalArc3d(
                        Wrapping.From(ellipse.Center),
                        Wrapping.From(ellipse.MajorAxis).GetNormal(),
                        Wrapping.From(ellipse.MinorAxis).GetNormal(),
                        ellipse.MajorRadius,
                        ellipse.MinorRadius,
                        ellipse.StartParam,
                        ellipse.EndParam
                    );
                case DxfPolyline line:
                {
                    var vertices = new List<(Point3d At, double Bulge)>();

                    for (int i = 0; i < line.NumberOfVertices; i++)
                    {
                        vertices.Add((Wrapping.From(line.GetPoint3dAt(i)), line.GetBulgeAt(i)));
                    }

                    return Composite(vertices, line.Closed, Wrapping.From(line.Normal), tolerance);
                }
                case DxfPolyline2d line:
                {
                    var vertices = new List<(Point3d At, double Bulge)>();

                    foreach (DxfVertex2d vertex in line)
                    {
                        if (vertex.VertexType != DxfVertex2dType.SplineControlVertex)
                        {
                            vertices.Add((((Polyline2d)this).World(vertex.Position), vertex.Bulge));
                        }
                    }

                    return Composite(vertices, line.Closed, Wrapping.From(line.Normal), tolerance);
                }
                case DxfPolyline3d line:
                {
                    var vertices = new List<(Point3d At, double Bulge)>();

                    foreach (DxfPolylineVertex3d vertex in line)
                    {
                        if (vertex.VertexType != DxfVertex3dType.ControlVertex)
                        {
                            vertices.Add((Wrapping.From(vertex.Position), 0.0));
                        }
                    }

                    return Composite(vertices, line.Closed, Vector3d.ZAxis, tolerance);
                }
                case DxfSpline spline:
                    return Nurb(spline);
                case DxfHelix helix:
                    return Nurb(Wrapping.Made(() => helix.Spline));
                default:
                    throw new Exception(ErrorStatus.NotImplementedYet);
            }
        }

        /// <summary>Makes a curve of the drawing of a curve of <c>Geometry</c>, in no drawing.</summary>
        /// <param name="geCurve">A line, ray, segment, arc, ellipse, spline or composite of segments and arcs.</param>
        /// <returns>The curve.</returns>
        /// <exception cref="Runtime.Exception">eNotImplementedYet for a kind that makes none.</exception>
        public static Curve CreateFromGeCurve(Curve3d geCurve) => CreateFromGeCurve(geCurve, Tolerance.Global);

        /// <summary>Makes a curve of the drawing of a curve of <c>Geometry</c>.</summary>
        /// <param name="geCurve">The curve.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>The curve.</returns>
        public static Curve CreateFromGeCurve(Curve3d geCurve, Tolerance tolerance) =>
            (Curve)Detached(Made(geCurve, null, tolerance));

        /// <summary>Makes a curve of the drawing of a curve of <c>Geometry</c>, in a plane of a normal.</summary>
        /// <param name="geCurve">The curve.</param>
        /// <param name="__unnamed001">The normal of the plane of an arc.</param>
        /// <returns>The curve.</returns>
        public static Curve CreateFromGeCurve(Curve3d geCurve, Vector3d __unnamed001) =>
            CreateFromGeCurve(geCurve, __unnamed001, Tolerance.Global);

        /// <summary>Makes a curve of the drawing of a curve of <c>Geometry</c>, in a plane of a normal.</summary>
        /// <param name="geCurve">The curve.</param>
        /// <param name="__unnamed001">The normal.</param>
        /// <param name="tolerance">The tolerance.</param>
        /// <returns>The curve.</returns>
        public static Curve CreateFromGeCurve(Curve3d geCurve, Vector3d __unnamed001, Tolerance tolerance) =>
            (Curve)Detached(Made(geCurve, __unnamed001, tolerance));

        /// <summary>Gives the curve the shape of a curve of <c>Geometry</c> of its own kind.</summary>
        /// <param name="geCurve">The curve.</param>
        /// <exception cref="Runtime.Exception">eWrongObjectType for a curve of another kind.</exception>
        public void SetFromGeCurve(Curve3d geCurve) => SetFromGeCurve(geCurve, Tolerance.Global);

        /// <summary>Gives the curve the shape of a curve of <c>Geometry</c>.</summary>
        /// <param name="geCurve">The curve.</param>
        /// <param name="tolerance">The tolerance.</param>
        public void SetFromGeCurve(Curve3d geCurve, Tolerance tolerance) => Take(Made(geCurve, null, tolerance));

        /// <summary>Gives the curve the shape of a curve of <c>Geometry</c>, in a plane of a normal.</summary>
        /// <param name="geCurve">The curve.</param>
        /// <param name="__unnamed001">The normal.</param>
        public void SetFromGeCurve(Curve3d geCurve, Vector3d __unnamed001) =>
            SetFromGeCurve(geCurve, __unnamed001, Tolerance.Global);

        /// <summary>Gives the curve the shape of a curve of <c>Geometry</c>, in a plane of a normal.</summary>
        /// <param name="geCurve">The curve.</param>
        /// <param name="__unnamed001">The normal.</param>
        /// <param name="tolerance">The tolerance.</param>
        public void SetFromGeCurve(Curve3d geCurve, Vector3d __unnamed001, Tolerance tolerance) =>
            Take(Made(geCurve, __unnamed001, tolerance));

        private static Curve3d Segment(Point3d from, Point3d to, bool byLength, Tolerance tolerance)
        {
            Vector3d way = to - from;
            double length = way.Length;

            if (!byLength || !(length > tolerance.EqualPoint))
            {
                return new LineSegment3d(from, to);
            }

            var segment = new LineSegment3d(from, way / length);
            segment.SetInterval(new Interval(0.0, length, tolerance.EqualPoint));
            return segment;
        }

        // The segments and arcs of a chain of vertices, those of no length left out.
        private static CompositeCurve3d Composite(
            List<(Point3d At, double Bulge)> vertices,
            bool closed,
            Vector3d normal,
            Tolerance tolerance
        )
        {
            var parts = new List<Curve3d>();
            int count = closed ? vertices.Count : vertices.Count - 1;

            for (int i = 0; i < count; i++)
            {
                (Point3d a, double bulge) = vertices[i];
                Point3d b = vertices[(i + 1) % vertices.Count].At;

                if (a.DistanceTo(b) <= tolerance.EqualPoint)
                {
                    continue;
                }

                if (bulge == 0.0)
                {
                    parts.Add(new LineSegment3d(a, b));
                    continue;
                }

                // The normal the arc turns left about, its angles counted from the X axis of the polyline's plane.
                Vector3d plane = normal.GetNormal();
                Vector3d up = bulge < 0.0 ? -plane : plane;
                double turn = Math.Abs(bulge);
                Point3d centre =
                    a + ((b - a) * 0.5) + (up.CrossProduct(b - a) * ((1.0 - (turn * turn)) / (4.0 * turn)));
                Vector3d reference = Conics.AxisOf(plane);
                Vector3d across = up.CrossProduct(reference);
                double start = Math.Atan2((a - centre).DotProduct(across), (a - centre).DotProduct(reference));
                start = start < 0.0 ? start + (2.0 * Math.PI) : start;
                parts.Add(
                    new CircularArc3d(
                        centre,
                        up,
                        reference,
                        (a - centre).Length,
                        start,
                        start + (4.0 * Math.Atan(turn))
                    )
                );
            }

            return parts.Count == 0
                ? throw new Exception(ErrorStatus.DegenerateGeometry)
                : new CompositeCurve3d(parts.ToArray());
        }

        // A spline: through its fit points where Geometry's fit is the same, else of its control points.
        private static NurbCurve3d Nurb(DxfSpline spline)
        {
            if (spline.HasFitData)
            {
                DxfFitData fit = spline.FitData;

                if (fit.KnotParam == DxfKnotParameterizationEnum.Chord && !fit.Periodic && fit.FitTolerance == 0.0)
                {
                    var points = new Point3dCollection();

                    foreach (GeoPoint3 point in fit.GetFitPoints())
                    {
                        points.Add(Wrapping.From(point));
                    }

                    return new NurbCurve3d(
                        points,
                        Wrapping.From(fit.StartTangent),
                        Wrapping.From(fit.EndTangent),
                        fit.StartTangent.Length > 0.0,
                        fit.EndTangent.Length > 0.0
                    );
                }
            }

            DxfNurbsData data = spline.NurbsData;
            var knots = new KnotCollection();

            foreach (double knot in data.GetKnots())
            {
                knots.Add(knot);
            }

            var control = new Point3dCollection();

            foreach (GeoPoint3 point in data.GetControlPoints())
            {
                control.Add(Wrapping.From(point));
            }

            if (!data.Rational)
            {
                return new NurbCurve3d(data.Degree, knots, control, data.Periodic);
            }

            var weights = new DoubleCollection();

            foreach (double weight in data.GetWeights())
            {
                weights.Add(weight);
            }

            return new NurbCurve3d(data.Degree, knots, control, weights, data.Periodic);
        }

        // The entity of a curve of Geometry, in no drawing.
        private static DxfCurve Made(Curve3d curve, Vector3d? normal, Tolerance tolerance)
        {
            // AutoCAD 2021 gives a NullReferenceException.
            _ = curve ?? throw new NullReferenceException();

            switch (curve)
            {
                case LineSegment3d segment:
                    return new DxfLine(Wrapping.To(segment.StartPoint), Wrapping.To(segment.EndPoint));
                case Ray3d ray:
                    return Wrapping.Made(() =>
                        new DxfRay { BasePoint = Wrapping.To(ray.PointOnLine), UnitDir = Wrapping.To(ray.Direction) }
                    );
                case Line3d line:
                    return Wrapping.Made(() =>
                        new DxfXline
                        {
                            BasePoint = Wrapping.To(line.PointOnLine),
                            UnitDir = Wrapping.To(line.Direction),
                        }
                    );
                case CircularArc3d arc:
                {
                    Vector3d up = normal ?? arc.Normal;
                    bool whole = Math.Abs(arc.EndAngle - arc.StartAngle - (2.0 * Math.PI)) <= 1e-9;

                    if (whole)
                    {
                        return new DxfCircle(Wrapping.To(arc.Center), Wrapping.To(up), arc.Radius);
                    }

                    // The angles in the arc's own plane; in another normal's they are the ones counted in its own.
                    Vector3d x = Conics.AxisOf(arc.Normal);
                    Vector3d y = arc.Normal.CrossProduct(x);
                    Vector3d from = arc.StartPoint - arc.Center;
                    double start = Math.Atan2(from.DotProduct(y), from.DotProduct(x));
                    start = start < 0.0 ? start + (2.0 * Math.PI) : start;
                    return new DxfArc(
                        Wrapping.To(arc.Center),
                        Wrapping.To(up),
                        arc.Radius,
                        start,
                        start + (arc.EndAngle - arc.StartAngle)
                    );
                }
                case EllipticalArc3d oval:
                {
                    var made = new DxfEllipse(
                        Wrapping.To(oval.Center),
                        Wrapping.To(oval.Normal),
                        Wrapping.To(oval.MajorAxis * oval.MajorRadius),
                        oval.MinorRadius / oval.MajorRadius,
                        0.0,
                        2.0 * Math.PI
                    );

                    if (Math.Abs(oval.EndAngle - oval.StartAngle - (2.0 * Math.PI)) > 1e-9)
                    {
                        made.StartParam = oval.StartAngle;
                        made.EndParam = oval.EndAngle;
                    }

                    return made;
                }
                case NurbCurve3d nurb:
                {
                    var path = (SplinePath)nurb.Path;
                    var control = new List<GeoPoint3>();

                    foreach (Point3d point in path.Control)
                    {
                        control.Add(Wrapping.To(point));
                    }

                    var made = Wrapping.Made(() =>
                        new DxfSpline(
                            path.Degree,
                            path.Weights != null,
                            path.Closed(tolerance.EqualPoint),
                            path.IsPeriodic,
                            control,
                            path.Knots,
                            path.Weights,
                            1e-10,
                            1e-10
                        )
                    );
                    return made;
                }
                case CompositeCurve3d composite:
                    return Chain(composite, normal, tolerance);
                default:
                    throw new Exception(ErrorStatus.NotImplementedYet);
            }
        }

        // A lightweight polyline of the segments and arcs of one plane.
        private static DxfPolyline Chain(CompositeCurve3d composite, Vector3d? given, Tolerance tolerance)
        {
            Curve3d[] parts = composite.GetCurves();
            Vector3d? found = given;

            foreach (Curve3d part in parts)
            {
                if (part is CircularArc3d arc)
                {
                    found ??= arc.Normal;
                }
                else if (part is not LineSegment3d)
                {
                    throw new Exception(ErrorStatus.NotImplementedYet);
                }
            }

            Vector3d up = (found ?? Vector3d.ZAxis).GetNormal();
            up = up.Z < 0.0 && given == null ? -up : up;
            Vector3d x = Conics.AxisOf(up);
            Vector3d y = up.CrossProduct(x);
            var line = new DxfPolyline { Normal = Wrapping.To(up) };
            double height = parts[0].StartPoint.GetAsVector().DotProduct(up);
            double bulge = 0.0;

            void Add(Point3d point, double turn)
            {
                Vector3d at = point.GetAsVector();

                if (Math.Abs(at.DotProduct(up) - height) > tolerance.EqualPoint)
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                line.AddVertexAt(
                    line.NumberOfVertices,
                    new GeoPoint2(at.DotProduct(x), at.DotProduct(y)),
                    turn,
                    0.0,
                    0.0
                );
            }

            foreach (Curve3d part in parts)
            {
                bulge = 0.0;

                if (part is CircularArc3d arc)
                {
                    bulge = Math.Tan((arc.EndAngle - arc.StartAngle) / 4.0);
                    bulge = arc.Normal.DotProduct(up) < 0.0 ? -bulge : bulge;
                }

                Add(part.StartPoint, bulge);
            }

            bool closed = parts[^1].EndPoint.DistanceTo(parts[0].StartPoint) <= tolerance.EqualPoint;

            if (closed)
            {
                line.Closed = true;
            }
            else
            {
                // AutoCAD 2021 gives the last vertex the bulge of the segment before it.
                Add(parts[^1].EndPoint, bulge);
            }

            line.Elevation = height;
            return line;
        }

        // Takes the shape of a new entity of the same kind.
        private void Take(DxfCurve shape)
        {
            switch (Dxf, shape)
            {
                case (DxfLine, DxfLine from):
                    Change<DxfLine>(line =>
                    {
                        line.StartPoint = from.StartPoint;
                        line.EndPoint = from.EndPoint;
                    });
                    break;
                case (DxfRay, DxfRay from):
                    Change<DxfRay>(ray =>
                    {
                        ray.BasePoint = from.BasePoint;
                        ray.UnitDir = from.UnitDir;
                    });
                    break;
                case (DxfXline, DxfXline from):
                    Change<DxfXline>(xline =>
                    {
                        xline.BasePoint = from.BasePoint;
                        xline.UnitDir = from.UnitDir;
                    });
                    break;
                case (DxfCircle, DxfCircle from):
                    Change<DxfCircle>(circle =>
                    {
                        circle.Normal = from.Normal;
                        circle.Center = from.Center;
                        circle.Radius = from.Radius;
                    });
                    break;
                case (DxfArc, DxfArc from):
                    Change<DxfArc>(arc =>
                    {
                        arc.Normal = from.Normal;
                        arc.Center = from.Center;
                        arc.Radius = from.Radius;
                        arc.StartAngle = from.StartAngle;
                        arc.EndAngle = from.EndAngle;
                    });
                    break;
                case (DxfEllipse, DxfEllipse from):
                    Change<DxfEllipse>(e =>
                    {
                        e.Set(from.Center, from.Normal, from.MajorAxis, from.RadiusRatio, 0.0, 2.0 * Math.PI);
                        e.StartParam = from.StartParam;
                        e.EndParam = from.EndParam;
                    });
                    break;
                case (DxfSpline, DxfSpline from):
                    Change<DxfSpline>(s => s.NurbsData = from.NurbsData);
                    break;
                case (DxfPolyline, DxfPolyline from):
                    Change<DxfPolyline>(line =>
                    {
                        line.Reset(false, 0);
                        line.Normal = from.Normal;
                        line.Elevation = from.Elevation;

                        for (int i = 0; i < from.NumberOfVertices; i++)
                        {
                            line.AddVertexAt(i, from.GetPoint2dAt(i), from.GetBulgeAt(i), 0.0, 0.0);
                        }

                        line.Closed = from.Closed;
                    });
                    break;
                default:
                    throw new Exception(ErrorStatus.WrongObjectType);
            }
        }
    }
}
