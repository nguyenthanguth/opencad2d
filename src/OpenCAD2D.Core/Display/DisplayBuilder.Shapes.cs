using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The shapes the library reads from an entity, turned into display items.</summary>
    internal sealed partial class DisplayBuilder
    {
        private const double ArcStep = Math.PI / 90.0;

        /// <summary>Records the finite Z range of a 3D shape into the current run (ignoring infinite rays and xlines).</summary>
        private void NoteShapeZ(object shape, Frame frame)
        {
            switch (shape)
            {
                case GeoLine3 line:
                    NotePointZ(line.StartPoint, frame);
                    NotePointZ(line.EndPoint, frame);
                    return;
                case GeoPoint3 point:
                    NotePointZ(point, frame);
                    return;
                case GeoCircle3 circle:
                    if (frame.Transform3D != null)
                    {
                        GeoTransform3 m = frame.Transform3D;
                        double rx = m[2, 0];
                        double ry = m[2, 1];
                        double rz = m[2, 2];
                        double len = circle.Normal.Length;
                        double nx = len > 0.0 ? circle.Normal.X / len : 0.0;
                        double ny = len > 0.0 ? circle.Normal.Y / len : 0.0;
                        double nz = len > 0.0 ? circle.Normal.Z / len : 1.0;
                        double rDotN = rx * nx + ry * ny + rz * nz;
                        double rLenSq = rx * rx + ry * ry + rz * rz;
                        double dz = circle.Radius * Math.Sqrt(Math.Max(0.0, rLenSq - rDotN * rDotN));
                        double zc = rx * circle.Center.X + ry * circle.Center.Y + rz * circle.Center.Z + m[2, 3];
                        NoteWorldZ(zc - dz);
                        NoteWorldZ(zc + dz);
                    }
                    else if (IsFlat(circle.Normal))
                    {
                        NoteRunZ(circle.Center.Z, frame);
                    }
                    else
                    {
                        double len = circle.Normal.Length;
                        double nz = len > 0.0 ? Math.Abs(circle.Normal.Z) / len : 1.0;
                        double dz = circle.Radius * Math.Sqrt(Math.Max(0.0, 1.0 - nz * nz));
                        NoteRunZ(circle.Center.Z - dz, frame);
                        NoteRunZ(circle.Center.Z + dz, frame);
                    }

                    return;
                case GeoArc3 arc:
                    if (frame.Transform3D == null && IsFlat(arc.Normal))
                    {
                        NoteRunZ(arc.Center.Z, frame);
                    }
                    else
                    {
                        int steps = Math.Max(4, (int)Math.Ceiling(Math.Abs(arc.SweptAngle) / ArcStep));

                        for (int i = 0; i <= steps; i++)
                        {
                            NotePointZ(arc.GetPointAtParameter((double)i / steps), frame);
                        }
                    }

                    return;
                case GeoPolylineArc3 chain:
                    NoteArcChainZ(chain.Vertices, chain.Bulges, chain, null, false, frame);
                    return;
                case GeoPolygonArc3 polygon:
                    NoteArcChainZ(polygon.Vertices, polygon.Bulges, null, polygon, true, frame);
                    return;
                case GeoPolyline3 polyline:
                {
                    IReadOnlyList<GeoPoint3> vertices = polyline.Vertices;

                    for (int i = 0; i < vertices.Count; i++)
                    {
                        NotePointZ(vertices[i], frame);
                    }

                    return;
                }
                case GeoPolygon3 polygon3:
                {
                    IReadOnlyList<GeoPoint3> vertices = polygon3.Vertices;

                    for (int i = 0; i < vertices.Count; i++)
                    {
                        NotePointZ(vertices[i], frame);
                    }

                    return;
                }
                case GeoTriangle3 triangle:
                    NotePointZ(triangle.A, frame);
                    NotePointZ(triangle.B, frame);
                    NotePointZ(triangle.C, frame);
                    return;
                case GeoFace3 face:
                    NoteShapeZ(face.Boundary, frame);

                    foreach (GeoPolygon3 hole in face.Holes)
                    {
                        NoteShapeZ(hole, frame);
                    }

                    return;
                case GeoEllipse3 ellipse:
                    if (frame.Transform3D == null && IsFlat(ellipse.Normal))
                    {
                        NoteRunZ(ellipse.Center.Z, frame);
                    }
                    else
                    {
                        const int steps = 64;

                        for (int i = 0; i <= steps; i++)
                        {
                            NotePointZ(ellipse.GetPointAtParameter((double)i / steps), frame);
                        }
                    }

                    return;
                case GeoSpline3 spline:
                {
                    IReadOnlyList<GeoPoint3> controls = spline.ControlPoints;
                    bool sample = frame.Transform3D != null;

                    if (!sample)
                    {
                        for (int i = 0; i < controls.Count; i++)
                        {
                            if (controls[i].Z != 0.0)
                            {
                                sample = true;
                                break;
                            }
                        }
                    }

                    if (!sample)
                    {
                        NoteRunZ(0.0, frame);
                    }
                    else
                    {
                        const int steps = 64;

                        for (int i = 0; i <= steps; i++)
                        {
                            NotePointZ(spline.GetPointAtParameter((double)i / steps), frame);
                        }
                    }

                    return;
                }
            }
        }

        private void NoteArcChainZ(
            IReadOnlyList<GeoPoint3> vertices,
            IReadOnlyList<double> bulges,
            GeoPolylineArc3 chain,
            GeoPolygonArc3 polygon,
            bool closed,
            Frame frame
        )
        {
            for (int i = 0; i < vertices.Count; i++)
            {
                NotePointZ(vertices[i], frame);
            }

            if (frame.Transform3D == null || bulges == null)
            {
                return;
            }

            int edges = closed ? vertices.Count : vertices.Count - 1;

            for (int i = 0; i < edges && i < bulges.Count; i++)
            {
                if (bulges[i] == 0.0)
                {
                    continue;
                }

                GeoEdge3 edge = polygon != null ? polygon.GetEdgeAt(i) : chain.GetEdgeAt(i);

                if (edge.IsArc)
                {
                    NoteShapeZ(edge.ToArc(), frame);
                }
            }
        }

        /// <summary>
        /// The dot of a LINE of no length, a polyline of equal vertices or of one, or a circle or an arc of no size, which the library
        /// reads no shape of: AutoCAD 2021 shows one pixel for each, plots it as wide as its lineweight, takes it by a window
        /// and counts it in the extents. A LINE is a chain of its two ends, snapped by END, MID and NEA; a polyline one
        /// taken as samples, by its ends; a circle or an arc is a circle, by CEN, NEA and QUA. Nothing for any other entity.
        /// </summary>
        private void AddDot(
            DxfEntity entity,
            Frame frame,
            GeoTransform3 lifting,
            GeoTransform3 projection,
            Affine2 under,
            DisplayList2 list,
            DisplayStyle style,
            string handle,
            string layer
        )
        {
            if (!(DotOf(entity) is GeoPoint3 point))
            {
                return;
            }

            NotePointZ(point, frame);
            Affine2 at = under;
            var placed = (GeoPoint3)(lifting == null ? Projected(point, projection) : Lifted(point, lifting, ref at));
            double x = at.X(placed.X, placed.Y);
            double y = at.Y(placed.X, placed.Y);

            if (entity is DxfCircle || (entity is DxfArc swept && !IsUnswept(swept)))
            {
                double radius = (entity is DxfCircle circle ? circle.Radius : ((DxfArc)entity).Radius) * at.Scale;
                list.Add(new DisplayArc2(x, y, radius, 0.0, 2.0 * Math.PI, style, handle, layer));
                return;
            }

            list.Add(new DisplayPolyline2(x, y, x, y, style, handle, layer) { IsSampled = entity is DxfPolyline });
        }

        /// <summary>
        /// Whether an arc's record gives it no sweep, which AutoCAD 2021 draws as the one point at its start angle: of
        /// radius 10 about the origin from 30 to 30 degrees it is the point (8.66, 5), and so from 390 to 30, a whole turn
        /// written backwards. An arc from 0 to 360 degrees, or from -30 to 330, is the whole circle, so the two groups are
        /// compared as written and not turned into one turn.
        /// </summary>
        internal static bool IsUnswept(DxfArc arc)
        {
            // Angles more than that apart once turned into one turn are apart as written too.
            double turned = Math.Abs(arc.EndAngle - arc.StartAngle);

            if (turned > 1E-6 && turned < 2.0 * Math.PI - 1E-6)
            {
                return false;
            }

            double sweep = Written(51, 360.0) - Written(50, 0.0);
            return sweep <= UnsweptDegrees && Math.Abs(Math.IEEERemainder(sweep, 360.0)) <= UnsweptDegrees;

            double Written(int code, double fallback) =>
                GeometryHelper.Export.Numbers.TryRead(arc.Item.File.ValueOf(arc.Item, code), out double value)
                    ? value
                    : fallback;
        }

        // Two angles of an arc no further apart than this are one, in degrees.
        private const double UnsweptDegrees = 1E-9;

        /// <summary>Where the dot of an entity of no size is, in the coordinates of its shapes; null where it is none.</summary>
        private static GeoPoint3? DotOf(DxfEntity entity)
        {
            double slack = GeometryHelper.Tolerance.Default.EqualPoint;

            switch (entity)
            {
                case DxfLine line when line.StartPoint.GetVectorTo(line.EndPoint).Length <= slack:
                    return line.StartPoint;
                case DxfCircle circle when circle.Radius >= 0.0 && circle.Radius <= slack:
                    return circle.Center;
                case DxfArc arc when arc.Radius >= 0.0 && arc.Radius <= slack:
                    return arc.Center;
                case DxfArc arc when IsUnswept(arc):
                    return arc.StartPoint;
                case DxfPolyline polyline when polyline.NumberOfVertices > 0:
                    GeoPoint3 first = polyline.GetPoint3dAt(0);

                    for (int i = 1; i < polyline.NumberOfVertices; i++)
                    {
                        if (first.GetVectorTo(polyline.GetPoint3dAt(i)).Length > slack)
                        {
                            return null;
                        }
                    }

                    return first;
                default:
                    return null;
            }
        }

        private void AddShape(
            object shape,
            Affine2 m,
            DisplayList2 list,
            DisplayStyle style,
            string handle,
            string layer,
            bool fill,
            bool mask
        )
        {
            switch (shape)
            {
                case GeoPoint3 point:
                    list.Add(
                        new DisplayPolyline2(
                            new[] { m.X(point.X, point.Y), m.Y(point.X, point.Y) },
                            false,
                            style,
                            handle,
                            layer
                        )
                        {
                            IsPointDot = true,
                        }
                    );
                    return;
                case GeoLine3 line:
                    list.Add(
                        new DisplayPolyline2(
                            m.X(line.StartPoint.X, line.StartPoint.Y),
                            m.Y(line.StartPoint.X, line.StartPoint.Y),
                            m.X(line.EndPoint.X, line.EndPoint.Y),
                            m.Y(line.EndPoint.X, line.EndPoint.Y),
                            style,
                            handle,
                            layer
                        )
                    );
                    return;
                case GeoRay3 ray:
                    AddEndless(ray.Origin, ray.Direction, false, m, list, style, handle, layer);
                    return;
                case GeoXLine3 xline:
                    AddEndless(xline.Origin, xline.Direction, true, m, list, style, handle, layer);
                    return;
                case GeoArc3 arc:
                    AddArc(
                        arc.Center,
                        arc.Normal,
                        arc.StartPoint,
                        arc.SweptAngle,
                        arc.Radius,
                        m,
                        list,
                        style,
                        handle,
                        layer,
                        shape
                    );
                    return;
                case GeoCircle3 circle:
                    AddCircle(circle, m, list, style, handle, layer, shape);
                    return;
                case GeoPolylineArc3 chain:
                    AddArcChain(chain.Vertices, chain.Bulges, null, null, chain, false, m, list, style, handle, layer);
                    return;
                case GeoPolygonArc3 polygon:
                    if (fill || mask)
                    {
                        var ring = new List<double>();
                        FlattenInto(polygon, m, ring);
                        list.Add(
                            new DisplayFill2(new[] { ring.ToArray() }, mask, style, handle, layer)
                            {
                                IsOutlineOnly = mask,
                            }
                        );
                    }
                    else
                    {
                        AddArcChain(
                            polygon.Vertices,
                            polygon.Bulges,
                            null,
                            polygon,
                            null,
                            true,
                            m,
                            list,
                            style,
                            handle,
                            layer
                        );
                    }

                    return;
            }

            if (shape is GeoFace3 face)
            {
                // A face, as a 3DFACE of four corners is read, is drawn by its edges: its boundary and those of its holes.
                AddShape(face.Boundary, m, list, style, handle, layer, fill, mask);

                foreach (GeoPolygon3 hole in face.Holes)
                {
                    AddShape(hole, m, list, style, handle, layer, fill, mask);
                }

                return;
            }

            var xy = new List<double>();
            bool closed = false;

            switch (shape)
            {
                case GeoPolyline3 polyline:
                    FlattenInto(polyline, m, xy);

                    // The boundary of a WIPEOUT is read as a polyline that ends where it starts: a ring to fill.
                    closed = fill || mask;
                    break;
                case GeoPolygon3 polygon3:
                    FlattenInto(polygon3, m, xy);
                    closed = true;
                    break;
                case GeoTriangle3 triangle:
                    FlattenInto(triangle, m, xy);
                    closed = true;
                    break;
                case GeoEllipse3 _:
                case GeoSpline3 _:
                    FlattenInto(shape, m, xy);
                    closed = shape is GeoEllipse3;
                    break;
                default:
                    return;
            }

            if (xy.Count < 4)
            {
                return;
            }

            if (closed && (fill || mask))
            {
                list.Add(new DisplayFill2(new[] { xy.ToArray() }, mask, style, handle, layer) { IsOutlineOnly = mask });

                // The frame of a wipeout, drawn in the entity's colour over its mask until WIPEOUTFRAME is 0.
                if (mask && _wipeoutFrames)
                {
                    var border = new DisplayPolyline2(xy.ToArray(), true, style, handle, layer);

                    if (_wipeoutFramesNotPlotted)
                    {
                        border.IsNotPlotted = true;
                    }

                    list.Add(border);
                }

                return;
            }

            bool isSampled = shape is GeoEllipse3 || shape is GeoSpline3;
            DisplaySnapMeta snapMeta = null;

            if (shape is GeoEllipse3 geoEllipse)
            {
                GeoPoint3 c = geoEllipse.Center;
                GeoVector3 maj = geoEllipse.MajorAxis * geoEllipse.MajorRadius;
                GeoVector3 min = geoEllipse.MinorAxis * geoEllipse.MinorRadius;
                snapMeta = new DisplaySnapMeta
                {
                    Ellipse = new DisplaySnapEllipse(
                        new GeoPoint2(m.X(c.X, c.Y), m.Y(c.X, c.Y)),
                        new GeoVector2(m.A * maj.X + m.C * maj.Y, m.B * maj.X + m.D * maj.Y),
                        new GeoVector2(m.A * min.X + m.C * min.Y, m.B * min.X + m.D * min.Y),
                        0.0,
                        2.0 * Math.PI,
                        true
                    ),
                };
            }
            else if (shape is GeoSpline3 geoSpline)
            {
                snapMeta = new DisplaySnapMeta
                {
                    Spline = new DisplaySnapSpline(geoSpline, m, geoSpline.IsClosed(Tolerance.Default)),
                };
            }

            DisplayPolyline2 added =
                xy.Count == 4 && !closed
                    ? new DisplayPolyline2(xy[0], xy[1], xy[2], xy[3], style, handle, layer) { IsSampled = isSampled }
                    : new DisplayPolyline2(xy.ToArray(), closed, style, handle, layer) { IsSampled = isSampled };

            if (snapMeta != null)
            {
                added.SnapMeta = snapMeta;
            }

            list.Add(added);
        }

        /// <summary>
        /// Builds the parametric 2D <see cref="DisplaySnapEllipse"/> for a <see cref="DxfEllipse"/> (full ellipse or
        /// elliptical arc) without altering its drawn vertices.
        /// </summary>
        private static DisplaySnapEllipse BuildSnapEllipse(DxfEllipse ellipse, Affine2 m, GeoTransform3 projection)
        {
            GeoPoint3 center = ellipse.Center;
            GeoVector3 major = ellipse.MajorAxis;
            GeoVector3 minor = ellipse.MinorAxis;

            if (projection != null)
            {
                GeoPoint3 cProj = projection.Transform(center);
                GeoPoint3 majEnd = projection.Transform(center + major);
                GeoPoint3 minEnd = projection.Transform(center + minor);
                center = cProj;
                major = majEnd - cProj;
                minor = minEnd - cProj;
            }

            var c2 = new GeoPoint2(m.X(center.X, center.Y), m.Y(center.X, center.Y));
            var u2 = new GeoVector2(m.A * major.X + m.C * major.Y, m.B * major.X + m.D * major.Y);
            var v2 = new GeoVector2(m.A * minor.X + m.C * minor.Y, m.B * minor.X + m.D * minor.Y);
            return new DisplaySnapEllipse(c2, u2, v2, ellipse.StartParam, ellipse.EndParam, ellipse.Closed);
        }

        /// <summary>
        /// An XLINE or a RAY as a line without end from its base point the way it runs, both placed by the frame. One that
        /// runs straight out of the drawing's plane is seen end on, as the point it is drawn as.
        /// </summary>
        private static void AddEndless(
            GeoPoint3 origin,
            GeoVector3 direction,
            bool bothWays,
            Affine2 m,
            DisplayList2 list,
            DisplayStyle style,
            string handle,
            string layer
        )
        {
            double x = m.X(origin.X, origin.Y);
            double y = m.Y(origin.X, origin.Y);
            double dx = m.A * direction.X + m.C * direction.Y;
            double dy = m.B * direction.X + m.D * direction.Y;

            if (Math.Sqrt(dx * dx + dy * dy) <= 1E-12 * Math.Max(1.0, direction.Length) * Math.Max(1.0, m.Scale))
            {
                list.Add(new DisplayPolyline2(new[] { x, y }, false, style, handle, layer));
                return;
            }

            list.Add(new DisplayRay2(x, y, dx, dy, bothWays, style, handle, layer));
        }

        private void AddCircle(
            GeoCircle3 circle,
            Affine2 m,
            DisplayList2 list,
            DisplayStyle style,
            string handle,
            string layer,
            object shape = null
        )
        {
            GeoPoint3 c = circle.Center;

            if (IsFlat(circle.Normal) && m.IsSimilarity)
            {
                double radius = circle.Radius * m.Scale;
                list.Add(
                    Arc(circle.Normal, m.X(c.X, c.Y), m.Y(c.X, c.Y), radius, 0.0, 2.0 * Math.PI, style, handle, layer)
                );
                return;
            }

            list.Add(
                new DisplayPolyline2(Sampled(shape ?? circle, shape != null, m), true, style, handle, layer)
                {
                    IsSampled = true,
                    IsOval = true,
                }
            );
        }

        /// <summary>The most shapes <see cref="Sampled"/> keeps the samples of in a build: those of a block, which the INSERTs of it share.</summary>
        private const int MostSampledShapes = 4096;

        // The points of the arcs and circles of a block, before the INSERT's matrix, by the very shape (the object an entity's
        // shapes hold); cleared with each build. The shape is a value that is never changed, so a sample is never out of date.
        private readonly Dictionary<object, double[]> _sampled = new Dictionary<object, double[]>(
            ReferenceComparer.Instance
        );

        // Whether the shape being added is one of an entity in a block, which its other INSERTs draw again.
        private bool _inBlock;

        private sealed class ReferenceComparer : IEqualityComparer<object>
        {
            internal static readonly ReferenceComparer Instance = new ReferenceComparer();

            bool IEqualityComparer<object>.Equals(object x, object y) => ReferenceEquals(x, y);

            int IEqualityComparer<object>.GetHashCode(object obj) =>
                System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
        }

        /// <summary>
        /// The points of an arc or a circle sampled finely, under a matrix that does not keep it an arc or a circle: the
        /// points as the shape gives them, each put through the matrix. A shape of a block is sampled once for all the INSERTs
        /// that place it, which each sampled it again (160 µs an INSERT of a block of 20 entities with five circles and five
        /// arcs, under scale factors that are not alike).
        /// </summary>
        private double[] Sampled(object curve, bool kept, Affine2 m)
        {
            double[] local;

            if (!kept || !_inBlock)
            {
                local = SamplesOf(curve);
            }
            else if (!_sampled.TryGetValue(curve, out local))
            {
                local = SamplesOf(curve);

                if (_sampled.Count < MostSampledShapes)
                {
                    _sampled[curve] = local;
                }
            }

            var xy = new double[local.Length];

            for (int i = 0; i < xy.Length; i += 2)
            {
                xy[i] = m.X(local[i], local[i + 1]);
                xy[i + 1] = m.Y(local[i], local[i + 1]);
            }

            return xy;
        }

        /// <summary>The points of an arc or a circle as <see cref="FlattenInto"/> takes them, before a matrix: X and Y in turn.</summary>
        private static double[] SamplesOf(object curve)
        {
            if (curve is GeoArc3 arc)
            {
                int steps = Math.Max(4, (int)Math.Ceiling(Math.Abs(arc.SweptAngle) / ArcStep));
                var points = new double[2 * (steps + 1)];

                for (int i = 0; i <= steps; i++)
                {
                    GeoPoint3 p = arc.GetPointAtParameter((double)i / steps);
                    points[2 * i] = p.X;
                    points[2 * i + 1] = p.Y;
                }

                return points;
            }

            var circle = (GeoCircle3)curve;
            var around = new double[360];

            for (int i = 0; i < 180; i++)
            {
                GeoPoint3 p = circle.GetPointAtParameter(i / 180.0);
                around[2 * i] = p.X;
                around[2 * i + 1] = p.Y;
            }

            return around;
        }

        private void AddArc(
            GeoPoint3 center,
            GeoVector3 normal,
            GeoPoint3 startPoint,
            double swept,
            double radius,
            Affine2 m,
            DisplayList2 list,
            DisplayStyle style,
            string handle,
            string layer,
            object shape
        )
        {
            if (IsFlat(normal) && m.IsSimilarity)
            {
                double cx = m.X(center.X, center.Y);
                double cy = m.Y(center.X, center.Y);
                double sx = m.X(startPoint.X, startPoint.Y);
                double sy = m.Y(startPoint.X, startPoint.Y);
                double start = Math.Atan2(sy - cy, sx - cx);
                double sweep = normal.Z >= 0.0 ? swept : -swept;

                if (m.Determinant < 0.0)
                {
                    sweep = -sweep;
                }

                list.Add(Arc(normal, cx, cy, radius * m.Scale, start, sweep, style, handle, layer));
                return;
            }

            double[] xy = Sampled(shape, true, m);

            // The shape is the arc itself; its MID is the point half way round its angle.
            GeoPoint3 half = ((GeoArc3)shape).GetPointAtParameter(0.5);
            var arc = new DisplaySnapArc(
                0,
                xy.Length / 2 - 2,
                new GeoPoint2(m.X(center.X, center.Y), m.Y(center.X, center.Y)),
                new GeoPoint2(m.X(half.X, half.Y), m.Y(half.X, half.Y)),
                null
            );
            list.Add(
                new DisplayPolyline2(xy, false, style, handle, layer)
                {
                    IsSampled = true,
                    SnapMeta = new DisplaySnapMeta { Arcs = new[] { arc } },
                }
            );
        }

        /// <summary>
        /// A shape of a block that stands in a tilted block or is seen through a 3D view, as drawn at its height: the frame's
        /// matrix maps the block's plan alone, where a point z up stands off by z along the block's own Z, and through a 3D
        /// view the block's origin stands off by its height too. A shape all at one height, whatever its curves, is drawn by the
        /// matrix of the whole transform at that height; a point, a line or a 3D polyline is taken through the transform and
        /// drawn by its first two. A shape the frame's matrix draws right is drawn as it was, and so is one of no one height.
        /// </summary>
        private static object Lifted(object shape, GeoTransform3 world, ref Affine2 under)
        {
            double z;
            bool plain = IsSame(PlanOf(world, 0.0), under);

            switch (shape)
            {
                case GeoPoint3 point when !plain || Math.Abs(point.Z) > 1E-9:
                    under = Affine2.Identity;
                    return world.Transform(point);
                case GeoLine3 line
                    when !plain || Math.Abs(line.StartPoint.Z) > 1E-9 || Math.Abs(line.EndPoint.Z) > 1E-9:
                    under = Affine2.Identity;
                    return new GeoLine3(world.Transform(line.StartPoint), world.Transform(line.EndPoint));
                case GeoPolyline3 polyline when !plain || polyline.Vertices.Any(v => Math.Abs(v.Z) > 1E-9):
                    under = Affine2.Identity;
                    return polyline.TransformBy(world);
                case GeoCircle3 circle when IsFlat(circle.Normal):
                    z = circle.Center.Z;
                    break;
                case GeoArc3 arc when IsFlat(arc.Normal):
                    z = arc.Center.Z;
                    break;
                case GeoEllipse3 ellipse when IsFlat(ellipse.Normal):
                    z = ellipse.Center.Z;
                    break;
                case GeoPolylineArc3 chain when AtOneHeight(chain.Vertices):
                    z = chain.Vertices[0].Z;
                    break;
                case GeoPolygonArc3 ring when AtOneHeight(ring.Vertices):
                    z = ring.Vertices[0].Z;
                    break;
                case GeoSpline3 spline when AtOneHeight(spline.ControlPoints):
                    z = spline.ControlPoints[0].Z;
                    break;
                // A spline not at one height, a helix's among them, in a tilted block or a 3D view: taken through the transform.
                case GeoSpline3 spline when !plain || spline.ControlPoints.Any(p => Math.Abs(p.Z) > 1E-9):
                    under = Affine2.Identity;
                    return spline.TransformBy(world);
                default:
                    return shape;
            }

            under = LiftedMatrix(world, z, under);
            return shape;
        }

        /// <summary>
        /// The whole transform of a block into the drawing where heights move its points on the sheet: a 3D view, or a block
        /// tilted out of the plan; null where the block's plan is all there is to place.
        /// </summary>
        private static GeoTransform3 HeightedPlacing(
            Frame frame,
            Affine2 placed,
            double zScale,
            double zOffset,
            GeoTransform3 placed3D
        )
        {
            if (frame.Transform3D == null && placed3D == null)
            {
                return null;
            }

            GeoTransform3 world = frame.WorldTransform3D().Multiply(placed3D ?? LiftAffine3D(placed, zScale, zOffset));
            return
                IsSame(PlanOf(world, 0.0), placed.Then(frame.Matrix))
                && Math.Abs(world[0, 2]) <= 1E-9
                && Math.Abs(world[1, 2]) <= 1E-9
                ? null
                : world;
        }

        /// <summary>The matrix that takes a plan at the height <paramref name="z"/> of a block to the drawing, through the whole transform.</summary>
        private static Affine2 PlanOf(GeoTransform3 world, double z) =>
            new Affine2(
                world[0, 0],
                world[1, 0],
                world[0, 1],
                world[1, 1],
                world[0, 3] + z * world[0, 2],
                world[1, 3] + z * world[1, 2]
            );

        /// <summary>The matrix for a plan at a height, the frame's own where the two are the same.</summary>
        private static Affine2 LiftedMatrix(GeoTransform3 world, double z, Affine2 under)
        {
            Affine2 at = PlanOf(world, z);
            return IsSame(at, under) ? under : at;
        }

        private static bool IsSame(Affine2 a, Affine2 b) =>
            Math.Abs(a.A - b.A) <= 1E-9
            && Math.Abs(a.B - b.B) <= 1E-9
            && Math.Abs(a.C - b.C) <= 1E-9
            && Math.Abs(a.D - b.D) <= 1E-9
            && Math.Abs(a.E - b.E) <= 1E-9
            && Math.Abs(a.F - b.F) <= 1E-9;

        private static bool AtOneHeight(IReadOnlyList<GeoPoint3> points) =>
            points.Count > 0 && points.All(p => Math.Abs(p.Z - points[0].Z) <= 1E-9);

        private static bool IsFlat(GeoVector3 normal) =>
            Math.Abs(Math.Abs(normal.Z) - normal.Length) <= 1E-9 * Math.Max(1.0, normal.Length);

        // The frame of the block whose entity is being drawn; null for one of the space itself.
        private Frame _turnFrame;

        /// <summary>How the reference of a block stands, as the quadrants of its circles and arcs take it.</summary>
        private readonly struct FrameTurn
        {
            public FrameTurn(bool uniform, bool tilted, bool followsUcs, bool mirrored, double angle)
            {
                Uniform = uniform;
                Tilted = tilted;
                FollowsUcs = followsUcs;
                Mirrored = mirrored;
                Angle = angle;
            }

            /// <summary>Whether the three axes are scaled alike and stay square.</summary>
            public bool Uniform { get; }

            /// <summary>Whether the block's plan leaves the drawing's.</summary>
            public bool Tilted { get; }

            /// <summary>Whether the reference is not turned, so that the quadrants go by the UCS, taken in the block.</summary>
            public bool FollowsUcs { get; }

            public bool Mirrored { get; }

            /// <summary>The angle of the block's X axis, where it is turned.</summary>
            public double Angle { get; }
        }

        // How far the axes of a reference may be from alike and square and still be uniform: AutoCAD 2021 takes scales of
        // 1 and 1.000001 for one.
        private const double UniformSlack = 1E-5;

        // How far off the space's X axis the X axis of a block may be, as a share of the lengths, and the reference still count
        // as not turned: the sine of a half turn or a whole one comes out at 1E-16, and AutoCAD 2021 takes a turn of 1E-12 rad
        // for a turn.
        private const double UnturnedSlack = 1E-14;

        private static FrameTurn TurnOf(Frame frame)
        {
            if (frame.Turn is FrameTurn read)
            {
                return read;
            }

            GeoTransform3 whole = frame.Transform3D;
            Affine2 m = frame.Matrix;
            GeoVector3 x = whole == null ? new GeoVector3(m.A, m.B, 0.0) : Column(whole, 0);
            GeoVector3 y = whole == null ? new GeoVector3(m.C, m.D, 0.0) : Column(whole, 1);
            GeoVector3 z = whole == null ? new GeoVector3(0.0, 0.0, frame.ZScale) : Column(whole, 2);
            double a = x.Length;
            double b = y.Length;
            double c = z.Length;
            double most = Math.Max(a, Math.Max(b, c));
            bool uniform =
                Math.Abs(a - b) <= UniformSlack * most
                && Math.Abs(a - c) <= UniformSlack * most
                && Math.Abs(x.DotProduct(y)) <= UniformSlack * most * most
                && Math.Abs(x.DotProduct(z)) <= UniformSlack * most * most
                && Math.Abs(y.DotProduct(z)) <= UniformSlack * most * most;
            bool tilted = Math.Abs(z.X) > 1E-9 * c || Math.Abs(z.Y) > 1E-9 * c;

            // The turn is measured from the X axis of the space, in the coordinate system of the normal the reference shows:
            // that of a normal of -Z has its X along -X.
            Frame root = frame;

            while (root.Parent != null)
            {
                root = root.Parent;
            }

            double side = z.Z < 0.0 ? -1.0 : 1.0;
            var along = new GeoVector2(side * root.Matrix.A, side * root.Matrix.B);
            bool follows =
                !tilted
                && Math.Abs(x.X * along.Y - x.Y * along.X) <= UnturnedSlack * a * along.Length
                && x.X * along.X + x.Y * along.Y > 0.0;
            var turn = new FrameTurn(uniform, tilted, follows, m.Determinant < 0.0, Math.Atan2(x.Y, x.X));
            frame.Turn = turn;
            return turn;
        }

        private static GeoVector3 Column(GeoTransform3 t, int column) =>
            new GeoVector3(t[0, column], t[1, column], t[2, column]);

        private static bool IsUniform(Frame frame) => frame == null || TurnOf(frame).Uniform;

        // A circle or an arc of the entity being drawn: one whose quadrants are the UCS's, as most are, is a plain one.
        private DisplayArc2 Arc(
            GeoVector3 normal,
            double cx,
            double cy,
            double radius,
            double start,
            double sweep,
            DisplayStyle style,
            string handle,
            string layer
        )
        {
            // A normal of -Z mirrors the angles of the entity's own system.
            bool mirrored = normal.Z < 0.0;
            double? quadrant = null;

            if (_turnFrame == null)
            {
                quadrant = mirrored ? double.NaN : (double?)null;
            }
            else
            {
                FrameTurn turn = TurnOf(_turnFrame);
                quadrant =
                    !turn.Uniform ? double.PositiveInfinity
                    : !turn.FollowsUcs ? turn.Angle
                    : turn.Mirrored != mirrored ? double.NaN
                    : (double?)null;
            }

            return quadrant is double angle
                ? new DisplayTurnedArc2(angle, cx, cy, radius, start, sweep, style, handle, layer)
                : new DisplayArc2(cx, cy, radius, start, sweep, style, handle, layer);
        }

        // The quadrants of an arc of a polyline, those of the block's axes, in a reference tilted and uniformly scaled; null
        // otherwise, as AutoCAD 2021 gives a polyline's arc none in a reference not uniformly scaled.
        private GeoPoint2[] TiltedQuadrants(double cx, double cy, double radius, double start, double sweep, Affine2 m)
        {
            if (_turnFrame == null || !(TurnOf(_turnFrame) is FrameTurn turn) || !turn.Tilted || !turn.Uniform)
            {
                return null;
            }

            double from = sweep >= 0.0 ? start : start + sweep;
            var found = new List<GeoPoint2>(4);

            for (int q = 0; q < 4; q++)
            {
                double on = q * Math.PI / 2.0 - from;
                on -= Math.Floor(on / (2.0 * Math.PI)) * 2.0 * Math.PI;

                if (on <= Math.Abs(sweep) + 1E-9 || on >= 2.0 * Math.PI - 1E-9)
                {
                    double x = cx + radius * Math.Cos(q * Math.PI / 2.0);
                    double y = cy + radius * Math.Sin(q * Math.PI / 2.0);
                    found.Add(new GeoPoint2(m.X(x, y), m.Y(x, y)));
                }
            }

            return found.Count == 0 ? null : found.ToArray();
        }

        // The centre of an arc of a polyline whose plane is tilted, and the point half way round it, as seen from above.
        private static bool TryTiltedBulge(
            GeoPoint3 p0,
            GeoPoint3 p1,
            double bulge,
            GeoVector3 normal,
            Affine2 m,
            out GeoPoint2 centre,
            out GeoPoint2 middle
        )
        {
            var axes = new DxfOcsTransform.Axes(normal);
            GeoVector3 a = axes.FromWorld(new GeoVector3(p0.X, p0.Y, p0.Z));
            GeoVector3 b = axes.FromWorld(new GeoVector3(p1.X, p1.Y, p1.Z));

            if (
                !DisplayItem2.TryBulgeArc(
                    a.X,
                    a.Y,
                    b.X,
                    b.Y,
                    bulge,
                    out double cx,
                    out double cy,
                    out double radius,
                    out double start,
                    out double sweep
                )
            )
            {
                centre = default;
                middle = default;
                return false;
            }

            GeoVector3 world = axes.ToWorld(new GeoVector3(cx, cy, a.Z));
            centre = new GeoPoint2(m.X(world.X, world.Y), m.Y(world.X, world.Y));
            double half = start + sweep / 2.0;
            GeoVector3 on = axes.ToWorld(
                new GeoVector3(cx + radius * Math.Cos(half), cy + radius * Math.Sin(half), a.Z)
            );
            middle = new GeoPoint2(m.X(on.X, on.Y), m.Y(on.X, on.Y));
            return true;
        }

        /// <summary>
        /// The arcs of the chain a polyline of model space in a tilted plane is drawn as, for its END, MID and CEN: a straight
        /// segment is one piece of the chain, an arc as many as <c>SampleBulge3d</c> samples it in. Worked out as the snaps
        /// ask, so that a display of 20 000 such polylines keeps nothing more for each. Null for any other object, and where
        /// the chain is not the whole polyline in those pieces, as one broken into dashes.
        /// </summary>
        /// <param name="entity">The entity of the chain.</param>
        /// <param name="pieces">How many pieces the chain has.</param>
        internal static DisplaySnapArc[] TiltedArcsOf(DxfEntity entity, int pieces)
        {
            if (!(entity is DxfPolyline polyline) || IsFlat(polyline.Normal))
            {
                return null;
            }

            int n = polyline.NumberOfVertices;
            int edges = polyline.Closed ? n : n - 1;
            var arcs = new List<DisplaySnapArc>();
            int at = 0;

            for (int i = 0; i < edges; i++)
            {
                GeoPoint3 p0 = polyline.GetPoint3dAt(i);
                GeoPoint3 p1 = polyline.GetPoint3dAt((i + 1) % n);
                double bulge = polyline.GetBulgeAt(i);
                int taken = 1;

                if (
                    Math.Abs(bulge) >= 1E-12
                    && !double.IsInfinity(bulge)
                    && TryTiltedBulge(
                        p0,
                        p1,
                        bulge,
                        polyline.Normal,
                        Affine2.Identity,
                        out GeoPoint2 centre,
                        out GeoPoint2 middle
                    )
                )
                {
                    taken = Math.Max(2, (int)Math.Ceiling(Math.Abs(4.0 * Math.Atan(bulge)) / ArcStep));
                    arcs.Add(new DisplaySnapArc(at, at + taken - 1, centre, middle, null));
                }

                at += taken;
            }

            return at == pieces && arcs.Count > 0 ? arcs.ToArray() : null;
        }

        private List<double> _chainRun = new List<double>(64);

        /// <summary>The most numbers the list of <see cref="AddArcChain"/> keeps room for between chains: a chain of 8 000 vertices.</summary>
        private const int MostKeptChainNumbers = 16384;

        private void AddArcChain(
            IReadOnlyList<GeoPoint3> vertices,
            IReadOnlyList<double> bulges,
            IReadOnlyList<GeoVector3> normals,
            GeoPolygonArc3 loop,
            GeoPolylineArc3 chain,
            bool closed,
            Affine2 m,
            DisplayList2 list,
            DisplayStyle style,
            string handle,
            string layer
        )
        {
            // A loop or a chain is given as itself, its normals not asked for: the array of them is not kept where its arcs share one.
            int n = vertices.Count;
            int edges = closed ? n : n - 1;

            // The numbers of the run being made are kept in a list of the builder's, emptied for each chain, where a list grown
            // from nothing made three arrays of its own for each polyline of four vertices (some 300 bytes).
            List<double> run = _chainRun;
            run.Clear();
            bool sampled = false;

            // The arcs of the run being made that are drawn in pieces.
            List<DisplaySnapArc> arcs = null;

            void Flush()
            {
                DisplayPolyline2 made = null;

                if (run.Count == 4)
                {
                    // A chain of two vertices is its box and two flags: its numbers are not made an array to be dropped.
                    made = new DisplayPolyline2(run[0], run[1], run[2], run[3], style, handle, layer)
                    {
                        IsSampled = sampled,
                    };
                }
                else if (run.Count > 4)
                {
                    made = new DisplayPolyline2(run.ToArray(), false, style, handle, layer) { IsSampled = sampled };
                }

                if (made != null)
                {
                    if (arcs != null)
                    {
                        made.SnapMeta = new DisplaySnapMeta { Arcs = arcs.ToArray() };
                    }

                    list.Add(made);
                }

                arcs = null;
                run.Clear();
                sampled = false;
            }

            // Notes the arc just sampled into the run, whose first piece starts at the point given.
            void Note(int first, GeoPoint2 center, GeoPoint2 middle, GeoPoint2[] quadrants) =>
                (arcs ?? (arcs = new List<DisplaySnapArc>())).Add(
                    new DisplaySnapArc(first, run.Count / 2 - 2, center, middle, quadrants)
                );

            _firstEdgeEnd = -1;

            for (int i = 0; i < edges; i++)
            {
                if (i == 1 && run.Count >= 4)
                {
                    // Where the run holds the first edge's end, the polyline's second vertex, for the pattern of a closed polyline.
                    _firstEdgeEnd = run.Count / 2 - 1;
                }

                GeoPoint3 p0 = vertices[i];
                GeoPoint3 p1 = vertices[(i + 1) % n];
                double bulge = bulges[i];
                GeoVector3 normal =
                    normals != null ? normals[i]
                    : loop != null ? loop.GetNormalAt(i)
                    : chain.GetNormalAt(i);

                if (run.Count == 0)
                {
                    run.Add(m.X(p0.X, p0.Y));
                    run.Add(m.Y(p0.X, p0.Y));
                }

                if (!(Math.Abs(bulge) >= 1E-12) || double.IsInfinity(bulge))
                {
                    run.Add(m.X(p1.X, p1.Y));
                    run.Add(m.Y(p1.X, p1.Y));
                    continue;
                }

                if (!IsFlat(normal))
                {
                    sampled = true;
                    int before = run.Count / 2 - 1;
                    SampleBulge3d(p0, p1, bulge, normal, m, run, true);

                    // Kept for blocks; the arcs of a polyline of the space itself are worked out as the snaps ask (TiltedArcsOf).
                    if (
                        _turnFrame != null
                        && TryTiltedBulge(
                            p0,
                            p1,
                            bulge,
                            normal,
                            m,
                            out GeoPoint2 tiltedCentre,
                            out GeoPoint2 tiltedMiddle
                        )
                    )
                    {
                        Note(before, tiltedCentre, tiltedMiddle, null);
                    }

                    continue;
                }

                if (normal.Z < 0.0)
                {
                    bulge = -bulge;
                }

                if (
                    !DisplayItem2.TryBulgeArc(
                        p0.X,
                        p0.Y,
                        p1.X,
                        p1.Y,
                        bulge,
                        out double cx,
                        out double cy,
                        out double radius,
                        out double start,
                        out double sweep
                    )
                )
                {
                    run.Add(m.X(p1.X, p1.Y));
                    run.Add(m.Y(p1.X, p1.Y));
                    continue;
                }

                if (m.IsSimilarity)
                {
                    Flush();
                    double mcx = m.X(cx, cy);
                    double mcy = m.Y(cx, cy);
                    double sx = m.X(cx + radius * Math.Cos(start), cy + radius * Math.Sin(start));
                    double sy = m.Y(cx + radius * Math.Cos(start), cy + radius * Math.Sin(start));
                    list.Add(
                        Arc(
                            normal,
                            mcx,
                            mcy,
                            radius * m.Scale,
                            Math.Atan2(sy - mcy, sx - mcx),
                            m.Determinant < 0.0 ? -sweep : sweep,
                            style,
                            handle,
                            layer
                        )
                    );
                    run.Add(m.X(p1.X, p1.Y));
                    run.Add(m.Y(p1.X, p1.Y));
                }
                else
                {
                    sampled = true;
                    int before = run.Count / 2 - 1;
                    SampleBulgeArc2d(cx, cy, radius, start, sweep, m, run, includeEnd: true);

                    // Kept for the polylines of blocks alone, where AutoCAD 2021 was measured.
                    if (_turnFrame == null)
                    {
                        continue;
                    }

                    double middleX = cx + radius * Math.Cos(start + sweep / 2.0);
                    double middleY = cy + radius * Math.Sin(start + sweep / 2.0);
                    Note(
                        before,
                        new GeoPoint2(m.X(cx, cy), m.Y(cx, cy)),
                        new GeoPoint2(m.X(middleX, middleY), m.Y(middleX, middleY)),
                        TiltedQuadrants(cx, cy, radius, start, sweep, m)
                    );
                }
            }

            if (closed && run.Count >= 2 && edges > 0)
            {
                bool anyArc = false;

                for (int i = 0; i < edges; i++)
                {
                    if (Math.Abs(bulges[i]) >= 1E-12)
                    {
                        anyArc = true;
                        break;
                    }
                }

                // A closed chain that is only straight edges is one closed polyline; one with arcs keeps its last straight
                // run, which ends back at the first vertex, as it is.
                if (!anyArc)
                {
                    GeoPoint3 first = vertices[0];
                    double fx = m.X(first.X, first.Y);
                    double fy = m.Y(first.X, first.Y);
                    int last = run.Count - 2;

                    if (Math.Abs(run[last] - fx) < 1E-12 && Math.Abs(run[last + 1] - fy) < 1E-12)
                    {
                        run.RemoveRange(last, 2);
                    }

                    if (run.Count >= 6)
                    {
                        list.Add(new DisplayPolyline2(run.ToArray(), true, style, handle, layer));
                        run.Clear();
                    }
                }
            }

            Flush();

            // A chain of very many vertices does not leave its room in the list for every chain after it.
            if (run.Capacity > MostKeptChainNumbers)
            {
                _chainRun = new List<double>(64);
            }
        }

        private struct WideSegment
        {
            public double P0X,
                P0Y,
                P1X,
                P1Y,
                Z;
            public double W0,
                W1;
            public bool IsArc;
            public bool HasWidth;
            public bool JoinedNext;

            // Straight segment unit tangent, left normal and mutable quad corners (left start/end, right start/end).
            public double Tx,
                Ty,
                Nx,
                Ny;
            public double L0X,
                L0Y,
                L1X,
                L1Y,
                R0X,
                R0Y,
                R1X,
                R1Y;

            // Arc segment geometry and start/end unit tangents and radials.
            public double Cx,
                Cy,
                Radius,
                Start,
                Sweep;
            public double T0x,
                T0y,
                T1x,
                T1y;
            public double Rad0x,
                Rad0y,
                Rad1x,
                Rad1y;
        }

        // Reused buffers for wide polylines so building a display of thin entities allocates nothing for AddWide.
        private List<WideSegment> _wideSegments;
        private List<double> _wideRing;

        /// <summary>Intersects two infinite 2D lines through (ax, ay) along (adx, ady) and (bx, by) along (bdx, bdy).</summary>
        private static bool TryIntersectLines(
            double ax,
            double ay,
            double adx,
            double ady,
            double bx,
            double by,
            double bdx,
            double bdy,
            out double x,
            out double y
        )
        {
            double det = adx * bdy - ady * bdx;

            if (Math.Abs(det) < 1E-12)
            {
                x = 0.0;
                y = 0.0;
                return false;
            }

            double t = ((bx - ax) * bdy - (by - ay) * bdx) / det;
            x = ax + t * adx;
            y = ay + t * ady;
            return !double.IsNaN(x) && !double.IsInfinity(x) && !double.IsNaN(y) && !double.IsInfinity(y);
        }

        /// <summary>
        /// A LWPOLYLINE with a width, as AutoCAD fills it: each segment of a width a band about its centre line, straight or along
        /// its arc, from its start width to its end width, and a segment of none a line. Straight-to-straight corners miter where
        /// the interior angle is at least ~28.96 degrees (sin(theta/2) >= 0.25, matching AutoCAD 2021's 4x miter cutoff) and stay
        /// square-cut below it; straight segments meeting a non-tangent bulge arc trim along the arc's radial end cap. A band wider
        /// than twice its arc's radius crosses the centre, as the dot of AutoCAD's arrowhead _Dot fills a disc. False, nothing
        /// added, for a polyline whose plane is tilted out of the world's XY plane, which is drawn by its centre line.
        /// </summary>
        private bool AddWide(
            DxfPolyline polyline,
            Affine2 m,
            GeoTransform3 projection,
            DisplayList2 list,
            DisplayStyle style,
            string handle,
            string layer
        )
        {
            GeoVector3 normal = polyline.Normal;
            int n = polyline.NumberOfVertices;

            if (n < 2 || !(Math.Abs(normal.Z) > 0.0) || !IsFlat(normal))
            {
                return false;
            }

            int edges = polyline.Closed ? n : n - 1;
            bool inverted = normal.Z < 0.0;
            List<WideSegment> segs = _wideSegments ?? (_wideSegments = new List<WideSegment>(edges));
            segs.Clear();

            for (int i = 0; i < edges; i++)
            {
                GeoPoint3 p0 = polyline.GetPoint3dAt(i);
                GeoPoint3 p1 = polyline.GetPoint3dAt((i + 1) % n);
                double dx = p1.X - p0.X;
                double dy = p1.Y - p0.Y;
                double chord = Math.Sqrt(dx * dx + dy * dy);

                if (!(chord > 1E-9))
                {
                    continue;
                }

                double w0 = polyline.GetStartWidthAt(i) / 2.0;
                double w1 = polyline.GetEndWidthAt(i) / 2.0;
                double bulge = inverted ? -polyline.GetBulgeAt(i) : polyline.GetBulgeAt(i);
                double cx = 0.0,
                    cy = 0.0,
                    radius = 0.0,
                    start = 0.0,
                    sweep = 0.0;
                bool isArc =
                    Math.Abs(bulge) >= 1E-12
                    && !double.IsInfinity(bulge)
                    && DisplayItem2.TryBulgeArc(
                        p0.X,
                        p0.Y,
                        p1.X,
                        p1.Y,
                        bulge,
                        out cx,
                        out cy,
                        out radius,
                        out start,
                        out sweep
                    );

                var seg = new WideSegment
                {
                    P0X = p0.X,
                    P0Y = p0.Y,
                    P1X = p1.X,
                    P1Y = p1.Y,
                    Z = p0.Z,
                    W0 = w0,
                    W1 = w1,
                    IsArc = isArc,
                    HasWidth = w0 > 0.0 || w1 > 0.0,
                };

                if (!isArc)
                {
                    double tx = dx / chord;
                    double ty = dy / chord;
                    double nx = -ty;
                    double ny = tx;
                    seg.Tx = tx;
                    seg.Ty = ty;
                    seg.Nx = nx;
                    seg.Ny = ny;
                    seg.L0X = p0.X + nx * w0;
                    seg.L0Y = p0.Y + ny * w0;
                    seg.L1X = p1.X + nx * w1;
                    seg.L1Y = p1.Y + ny * w1;
                    seg.R0X = p0.X - nx * w0;
                    seg.R0Y = p0.Y - ny * w0;
                    seg.R1X = p1.X - nx * w1;
                    seg.R1Y = p1.Y - ny * w1;
                }
                else
                {
                    seg.Cx = cx;
                    seg.Cy = cy;
                    seg.Radius = radius;
                    seg.Start = start;
                    seg.Sweep = sweep;
                    double end = start + sweep;
                    seg.Rad0x = Math.Cos(start);
                    seg.Rad0y = Math.Sin(start);
                    seg.Rad1x = Math.Cos(end);
                    seg.Rad1y = Math.Sin(end);
                    double sign = sweep >= 0.0 ? 1.0 : -1.0;
                    seg.T0x = -sign * seg.Rad0y;
                    seg.T0y = sign * seg.Rad0x;
                    seg.T1x = -sign * seg.Rad1y;
                    seg.T1y = sign * seg.Rad1x;
                }

                segs.Add(seg);
            }

            // Join consecutive wide segments at their shared vertices (matching AutoCAD 2021).
            int joinCount = segs.Count >= 2 ? (polyline.Closed ? segs.Count : segs.Count - 1) : 0;

            for (int i = 0; i < joinCount; i++)
            {
                int j = (i + 1) % segs.Count;
                WideSegment prev = segs[i];
                WideSegment next = segs[j];

                if (
                    !(prev.W1 > 0.0 && next.W0 > 0.0)
                    || Math.Abs(prev.P1X - next.P0X) > 1E-9
                    || Math.Abs(prev.P1Y - next.P0Y) > 1E-9
                )
                {
                    continue;
                }

                if (!prev.IsArc && !next.IsArc)
                {
                    double dot = prev.Tx * next.Tx + prev.Ty * next.Ty;
                    double cross = prev.Tx * next.Ty - prev.Ty * next.Tx;

                    // AutoCAD 2021 miters line-to-line corners with sin(interior/2) >= 0.25 (dot >= -0.875, ~28.96 deg)
                    // and leaves sharper corners square-cut.
                    if (dot >= -0.875 && Math.Abs(cross) >= 1E-9)
                    {
                        double pL0x = prev.P0X + prev.Nx * prev.W0;
                        double pL0y = prev.P0Y + prev.Ny * prev.W0;
                        double pL1x = prev.P1X + prev.Nx * prev.W1;
                        double pL1y = prev.P1Y + prev.Ny * prev.W1;
                        double pR0x = prev.P0X - prev.Nx * prev.W0;
                        double pR0y = prev.P0Y - prev.Ny * prev.W0;
                        double pR1x = prev.P1X - prev.Nx * prev.W1;
                        double pR1y = prev.P1Y - prev.Ny * prev.W1;

                        double nL0x = next.P0X + next.Nx * next.W0;
                        double nL0y = next.P0Y + next.Ny * next.W0;
                        double nL1x = next.P1X + next.Nx * next.W1;
                        double nL1y = next.P1Y + next.Ny * next.W1;
                        double nR0x = next.P0X - next.Nx * next.W0;
                        double nR0y = next.P0Y - next.Ny * next.W0;
                        double nR1x = next.P1X - next.Nx * next.W1;
                        double nR1y = next.P1Y - next.Ny * next.W1;

                        if (
                            TryIntersectLines(
                                pL0x,
                                pL0y,
                                pL1x - pL0x,
                                pL1y - pL0y,
                                nL0x,
                                nL0y,
                                nL1x - nL0x,
                                nL1y - nL0y,
                                out double mlx,
                                out double mly
                            )
                            && TryIntersectLines(
                                pR0x,
                                pR0y,
                                pR1x - pR0x,
                                pR1y - pR0y,
                                nR0x,
                                nR0y,
                                nR1x - nR0x,
                                nR1y - nR0y,
                                out double mrx,
                                out double mry
                            )
                        )
                        {
                            double maxDist = 6.0 * Math.Max(prev.W1, next.W0);
                            double dl = Math.Sqrt(
                                (mlx - prev.P1X) * (mlx - prev.P1X) + (mly - prev.P1Y) * (mly - prev.P1Y)
                            );
                            double dr = Math.Sqrt(
                                (mrx - prev.P1X) * (mrx - prev.P1X) + (mry - prev.P1Y) * (mry - prev.P1Y)
                            );

                            if (dl <= maxDist && dr <= maxDist)
                            {
                                prev.L1X = mlx;
                                prev.L1Y = mly;
                                prev.R1X = mrx;
                                prev.R1Y = mry;
                                prev.JoinedNext = true;
                                next.L0X = mlx;
                                next.L0Y = mly;
                                next.R0X = mrx;
                                next.R0Y = mry;
                                segs[i] = prev;
                                segs[j] = next;
                            }
                        }
                    }
                    else if (dot > 0.0 && Math.Abs(cross) < 1E-9 && Math.Abs(prev.W1 - next.W0) <= 1E-9)
                    {
                        prev.JoinedNext = true;
                        segs[i] = prev;
                    }
                }
                else if (!prev.IsArc && next.IsArc)
                {
                    double dot = prev.Tx * next.T0x + prev.Ty * next.T0y;

                    if (dot > 0.25)
                    {
                        double pL0x = prev.P0X + prev.Nx * prev.W0;
                        double pL0y = prev.P0Y + prev.Ny * prev.W0;
                        double pL1x = prev.P1X + prev.Nx * prev.W1;
                        double pL1y = prev.P1Y + prev.Ny * prev.W1;
                        double pR0x = prev.P0X - prev.Nx * prev.W0;
                        double pR0y = prev.P0Y - prev.Ny * prev.W0;
                        double pR1x = prev.P1X - prev.Nx * prev.W1;
                        double pR1y = prev.P1Y - prev.Ny * prev.W1;

                        if (
                            TryIntersectLines(
                                pL0x,
                                pL0y,
                                pL1x - pL0x,
                                pL1y - pL0y,
                                prev.P1X,
                                prev.P1Y,
                                next.Rad0x,
                                next.Rad0y,
                                out double mlx,
                                out double mly
                            )
                            && TryIntersectLines(
                                pR0x,
                                pR0y,
                                pR1x - pR0x,
                                pR1y - pR0y,
                                prev.P1X,
                                prev.P1Y,
                                next.Rad0x,
                                next.Rad0y,
                                out double mrx,
                                out double mry
                            )
                        )
                        {
                            prev.L1X = mlx;
                            prev.L1Y = mly;
                            prev.R1X = mrx;
                            prev.R1Y = mry;
                            segs[i] = prev;
                        }
                    }
                }
                else if (prev.IsArc && !next.IsArc)
                {
                    double dot = prev.T1x * next.Tx + prev.T1y * next.Ty;

                    if (dot > 0.25)
                    {
                        double nL0x = next.P0X + next.Nx * next.W0;
                        double nL0y = next.P0Y + next.Ny * next.W0;
                        double nL1x = next.P1X + next.Nx * next.W1;
                        double nL1y = next.P1Y + next.Ny * next.W1;
                        double nR0x = next.P0X - next.Nx * next.W0;
                        double nR0y = next.P0Y - next.Ny * next.W0;
                        double nR1x = next.P1X - next.Nx * next.W1;
                        double nR1y = next.P1Y - next.Ny * next.W1;

                        if (
                            TryIntersectLines(
                                nL0x,
                                nL0y,
                                nL1x - nL0x,
                                nL1y - nL0y,
                                next.P0X,
                                next.P0Y,
                                prev.Rad1x,
                                prev.Rad1y,
                                out double mlx,
                                out double mly
                            )
                            && TryIntersectLines(
                                nR0x,
                                nR0y,
                                nR1x - nR0x,
                                nR1y - nR0y,
                                next.P0X,
                                next.P0Y,
                                prev.Rad1x,
                                prev.Rad1y,
                                out double mrx,
                                out double mry
                            )
                        )
                        {
                            next.L0X = mlx;
                            next.L0Y = mly;
                            next.R0X = mrx;
                            next.R0Y = mry;
                            segs[j] = next;
                        }
                    }
                }
            }

            List<double> ring = _wideRing ?? (_wideRing = new List<double>());

            // Special case: a closed polyline whose entire perimeter is joined straight wide segments is emitted as one
            // DisplayFill2 with two rings (left boundary and right boundary), eliminating anti-aliasing seams at every corner.
            if (polyline.Closed && segs.Count >= 3)
            {
                bool allJoinedStraight = true;

                for (int i = 0; i < segs.Count; i++)
                {
                    if (segs[i].IsArc || !segs[i].HasWidth || !segs[i].JoinedNext)
                    {
                        allJoinedStraight = false;
                        break;
                    }
                }

                if (allJoinedStraight)
                {
                    ring.Clear();

                    for (int i = 0; i < segs.Count; i++)
                    {
                        Ring(ring, m, projection, segs[i].L0X, segs[i].L0Y, segs[i].Z);
                    }

                    double[] leftLoop = ring.ToArray();
                    ring.Clear();

                    for (int i = 0; i < segs.Count; i++)
                    {
                        Ring(ring, m, projection, segs[i].R0X, segs[i].R0Y, segs[i].Z);
                    }

                    double[] rightLoop = ring.ToArray();
                    AddFilled(list, new[] { leftLoop, rightLoop }, style, handle, layer);
                    return true;
                }
            }

            // For a closed polyline with at least one unjoined corner, start right after an unjoined corner so a joined
            // straight run that wraps across vertex 0 stays in one ring.
            int firstIndex = 0;

            if (polyline.Closed && segs.Count >= 2)
            {
                for (int i = 0; i < segs.Count; i++)
                {
                    if (!segs[i].JoinedNext)
                    {
                        firstIndex = (i + 1) % segs.Count;
                        break;
                    }
                }
            }

            int visited = 0;

            while (visited < segs.Count)
            {
                int idx = (firstIndex + visited) % segs.Count;
                WideSegment seg = segs[idx];
                ring.Clear();

                if (!seg.IsArc)
                {
                    if (!seg.HasWidth)
                    {
                        Ring(ring, m, projection, seg.P0X, seg.P0Y, seg.Z);
                        Ring(ring, m, projection, seg.P1X, seg.P1Y, seg.Z);
                        list.Add(new DisplayPolyline2(ring.ToArray(), false, style, handle, layer));
                        visited++;
                        continue;
                    }

                    // Emit the maximal contiguous run of miter-joined straight wide segments as a single polygon ring
                    // so every mitered corner is interior to one fill with no anti-aliasing seam.
                    int runLen = 1;

                    while (
                        visited + runLen < segs.Count
                        && segs[(firstIndex + visited + runLen - 1) % segs.Count].JoinedNext
                    )
                    {
                        runLen++;
                    }

                    Ring(ring, m, projection, seg.L0X, seg.L0Y, seg.Z);

                    for (int k = 0; k < runLen; k++)
                    {
                        WideSegment s = segs[(firstIndex + visited + k) % segs.Count];
                        Ring(ring, m, projection, s.L1X, s.L1Y, s.Z);
                    }

                    WideSegment last = segs[(firstIndex + visited + runLen - 1) % segs.Count];
                    Ring(ring, m, projection, last.R1X, last.R1Y, last.Z);

                    for (int k = runLen - 1; k >= 0; k--)
                    {
                        WideSegment s = segs[(firstIndex + visited + k) % segs.Count];
                        Ring(ring, m, projection, s.R0X, s.R0Y, s.Z);
                    }

                    AddFilled(list, new[] { ring.ToArray() }, style, handle, layer);
                    visited += runLen;
                    continue;
                }
                else
                {
                    int steps = Math.Max(2, (int)Math.Ceiling(Math.Abs(seg.Sweep) / ArcStep));

                    if (!seg.HasWidth)
                    {
                        for (int k = 0; k <= steps; k++)
                        {
                            double angle = seg.Start + seg.Sweep * k / steps;
                            Ring(
                                ring,
                                m,
                                projection,
                                seg.Cx + seg.Radius * Math.Cos(angle),
                                seg.Cy + seg.Radius * Math.Sin(angle),
                                seg.Z
                            );
                        }

                        list.Add(
                            new DisplayPolyline2(ring.ToArray(), false, style, handle, layer) { IsSampled = true }
                        );
                        visited++;
                        continue;
                    }

                    if (seg.W0 > seg.Radius || seg.W1 > seg.Radius)
                    {
                        // Clamp half-width to the arc radius (AutoCAD 2021): keeps inner radius >= 0 and avoids a self-intersecting bowtie.
                        for (int k = 0; k <= steps; k++)
                        {
                            double angle = seg.Start + seg.Sweep * k / steps;
                            double halfW = Math.Min(Math.Max(seg.W0 + (seg.W1 - seg.W0) * k / steps, 0.0), seg.Radius);
                            double r = seg.Radius + halfW;
                            Ring(
                                ring,
                                m,
                                projection,
                                seg.Cx + r * Math.Cos(angle),
                                seg.Cy + r * Math.Sin(angle),
                                seg.Z
                            );
                        }

                        for (int k = steps; k >= 0; k--)
                        {
                            double angle = seg.Start + seg.Sweep * k / steps;
                            double halfW = Math.Min(Math.Max(seg.W0 + (seg.W1 - seg.W0) * k / steps, 0.0), seg.Radius);
                            double r = seg.Radius - halfW;
                            Ring(
                                ring,
                                m,
                                projection,
                                seg.Cx + r * Math.Cos(angle),
                                seg.Cy + r * Math.Sin(angle),
                                seg.Z
                            );
                        }
                    }
                    else
                    {
                        // The outer edge forward, then the inner back (exact base expression when half-width <= radius).
                        for (int k = 0; k <= steps; k++)
                        {
                            double angle = seg.Start + seg.Sweep * k / steps;
                            double r = seg.Radius + seg.W0 + (seg.W1 - seg.W0) * k / steps;
                            Ring(
                                ring,
                                m,
                                projection,
                                seg.Cx + r * Math.Cos(angle),
                                seg.Cy + r * Math.Sin(angle),
                                seg.Z
                            );
                        }

                        for (int k = steps; k >= 0; k--)
                        {
                            double angle = seg.Start + seg.Sweep * k / steps;
                            double r = seg.Radius - seg.W0 - (seg.W1 - seg.W0) * k / steps;
                            Ring(
                                ring,
                                m,
                                projection,
                                seg.Cx + r * Math.Cos(angle),
                                seg.Cy + r * Math.Sin(angle),
                                seg.Z
                            );
                        }
                    }

                    AddFilled(list, new[] { ring.ToArray() }, style, handle, layer);
                    visited++;
                }
            }

            return true;
        }

        /// <summary>Adds the rings of a wide polyline or a filled hatch: filled when FILLMODE is 1, or drawn by their outlines (for wide polylines) where FILLMODE is 0.</summary>
        private void AddFilled(
            DisplayList2 list,
            IReadOnlyList<double[]> rings,
            DisplayStyle style,
            string handle,
            string layer,
            bool hatchFill = false
        )
        {
            if (_fill)
            {
                list.Add(new DisplayFill2(rings, false, style, handle, layer) { IsHatchFill = hatchFill });
                return;
            }

            foreach (double[] ring in rings)
            {
                list.Add(new DisplayPolyline2(ring, true, style, handle, layer));
            }
        }

        private static void Ring(List<double> ring, Affine2 m, GeoTransform3 projection, double x, double y, double z)
        {
            if (projection != null)
            {
                GeoPoint3 projected = projection.Transform(new GeoPoint3(x, y, z));
                ring.Add(projected.X);
                ring.Add(projected.Y);
                return;
            }

            ring.Add(m.X(x, y));
            ring.Add(m.Y(x, y));
        }

        /// <summary>
        /// Draws the background fill of a multiline when FILLMODE is on and its MLINESTYLE has bit 1 (<see cref="DxfMlineStyle.Filled"/>)
        /// set, using the style's <see cref="DxfMlineStyle.FillColor"/>: one quad <see cref="DisplayFill2"/> per segment between the
        /// outermost elements plus semicircular fills for outer round end caps when enabled and not suppressed, each marked
        /// <see cref="DisplayFill2.IsDisplayOnly"/> so crossing selection and picking ignore the fill as in AutoCAD 2021.
        /// </summary>
        private void DrawMlineFill(
            DxfUnknownEntity mline,
            Frame frame,
            LayerState layer,
            DisplayStyle entityStyle,
            DisplayList2 list,
            string handle,
            string layerName
        )
        {
            if (!_fill)
            {
                return;
            }

            DxfMline record = DxfMline.Read(mline.MlineGroups());
            int vertexCount = record.Vertices.Count;

            if (vertexCount < 2)
            {
                return;
            }

            DxfMlineStyle mlineStyle;

            try
            {
                mlineStyle = mline.FindMlineStyle(record);
            }
            catch (InvalidOperationException)
            {
                return;
            }

            if (!mlineStyle.Filled)
            {
                return;
            }

            DxfMline.Style rawStyle = DxfMline.Style.Read(mlineStyle.Item.File.ObjectGroupsOf(mlineStyle.Item));
            int count = rawStyle.Elements.Count;

            if (count < 2)
            {
                return;
            }

            for (int i = 0; i < vertexCount; i++)
            {
                if (record.Vertices[i].Parameters.Count != count)
                {
                    return;
                }
            }

            List<int> ordered = rawStyle.Ordered();
            int bottom = ordered[0];
            int top = ordered[ordered.Count - 1];
            double tol = Tolerance.Default.EqualPoint;

            if (bottom == top || Math.Abs(rawStyle.Elements[top].Offset - rawStyle.Elements[bottom].Offset) <= tol)
            {
                return;
            }

            ResolveColor(mlineStyle.FillColor, frame, layer, out int fillRgb, out int fillIndex);
            DisplayStyle fillStyle = WithPlotStyle(
                PlainStyleOf(fillRgb, entityStyle.LineWeight, fillIndex, entityStyle.Alpha),
                entityStyle.PlotStyle
            );

            Affine2 under = frame.Matrix;
            GeoTransform3 projection = frame.Depth == 0 ? _projection : null;

            if (projection != null)
            {
                under = Affine2.Identity;
            }

            bool closed = (record.Flags & 2) != 0;
            int segmentCount = closed && vertexCount >= 3 ? vertexCount : vertexCount - 1;
            List<double> ring = _wideRing ?? (_wideRing = new List<double>());

            // Emit one quad per segment rather than a single even-odd ring so self-crossing overlaps stay filled
            // instead of cancelling out to a hole.
            for (int i = 0; i < segmentCount; i++)
            {
                DxfMline.Vertex v0 = record.Vertices[i];
                DxfMline.Vertex v1 = record.Vertices[(i + 1) % vertexCount];
                GeoPoint3 t0 = v0.PointOf(top);
                GeoPoint3 b0 = v0.PointOf(bottom);
                GeoPoint3 t1 = v1.PointOf(top);
                GeoPoint3 b1 = v1.PointOf(bottom);

                if (t0.DistanceTo(b0) <= tol && t1.DistanceTo(b1) <= tol)
                {
                    continue;
                }

                ring.Clear();
                Ring(ring, under, projection, t0.X, t0.Y, t0.Z);
                Ring(ring, under, projection, t1.X, t1.Y, t1.Z);
                Ring(ring, under, projection, b1.X, b1.Y, b1.Z);
                Ring(ring, under, projection, b0.X, b0.Y, b0.Z);
                list.Add(
                    new DisplayFill2(new[] { ring.ToArray() }, false, fillStyle, handle, layerName)
                    {
                        IsHatchFill = true,
                        IsDisplayOnly = true,
                    }
                );
            }

            if (!closed)
            {
                GeoVector3 normal = mline.MlineNormal();

                if ((record.Flags & 4) == 0 && mlineStyle.StartRoundCap)
                {
                    DxfMline.Vertex first = record.Vertices[0];
                    var away = new GeoVector3(-first.Along[0], -first.Along[1], -first.Along[2]);
                    AddMlineRoundCapFill(
                        first.PointOf(top),
                        first.PointOf(bottom),
                        away,
                        normal,
                        under,
                        projection,
                        ring,
                        list,
                        fillStyle,
                        handle,
                        layerName
                    );
                }

                if ((record.Flags & 8) == 0 && mlineStyle.EndRoundCap)
                {
                    DxfMline.Vertex last = record.Vertices[vertexCount - 1];
                    var away = new GeoVector3(last.Along[0], last.Along[1], last.Along[2]);
                    AddMlineRoundCapFill(
                        last.PointOf(top),
                        last.PointOf(bottom),
                        away,
                        normal,
                        under,
                        projection,
                        ring,
                        list,
                        fillStyle,
                        handle,
                        layerName
                    );
                }
            }
        }

        private static void AddMlineRoundCapFill(
            GeoPoint3 p0,
            GeoPoint3 p1,
            GeoVector3 away,
            GeoVector3 normal,
            Affine2 under,
            GeoTransform3 projection,
            List<double> ring,
            DisplayList2 list,
            DisplayStyle fillStyle,
            string handle,
            string layerName
        )
        {
            double diameter = p0.DistanceTo(p1);
            double radius = diameter * 0.5;

            if (!(radius > Tolerance.Default.EqualPoint))
            {
                return;
            }

            var center = new GeoPoint3(
                p0.X + (p1.X - p0.X) * 0.5,
                p0.Y + (p1.Y - p0.Y) * 0.5,
                p0.Z + (p1.Z - p0.Z) * 0.5
            );
            GeoVector3 u = center.GetVectorTo(p0).Multiply(1.0 / radius);
            GeoVector3 v = normal.CrossProduct(u);
            double vLen = v.Length;

            if (!(vLen > Tolerance.Default.EqualPoint))
            {
                return;
            }

            v = v.Multiply(1.0 / vLen);

            if (v.DotProduct(away) < 0.0)
            {
                v = v.Multiply(-1.0);
            }

            int steps = Math.Max(2, (int)Math.Ceiling(Math.PI / ArcStep));
            ring.Clear();

            for (int k = 0; k <= steps; k++)
            {
                double theta = Math.PI * k / steps;
                double c = Math.Cos(theta) * radius;
                double s = Math.Sin(theta) * radius;
                Ring(
                    ring,
                    under,
                    projection,
                    center.X + u.X * c + v.X * s,
                    center.Y + u.Y * c + v.Y * s,
                    center.Z + u.Z * c + v.Z * s
                );
            }

            list.Add(
                new DisplayFill2(new[] { ring.ToArray() }, false, fillStyle, handle, layerName)
                {
                    IsHatchFill = true,
                    IsDisplayOnly = true,
                }
            );
        }

        /// <summary>
        /// A POINT as PDMODE draws it, other than the dot of 0: nothing for 1, a plus for 2, a cross for 3, a tick up from the
        /// point for 4, with a circle (32), a square (64) or both (96) about it, sized from <see cref="PointSize"/> as AutoCAD
        /// 2021 sizes them (plus and cross arms of length <c>arm</c>, circle radius, square half-side and tick height of
        /// <c>arm / 2</c>) and turned back by the point's <see cref="DxfDBPoint.EcsRotation"/>, which AutoCAD measures
        /// clockwise. A mode of 5 to 31 is drawn as its dot. A point whose own layer is Defpoints does not come here: AutoCAD 2021
        /// draws it as the dot of 0 in every mode, so that with PDMODE 35 the definition points of a dimension stay dots.
        /// </summary>
        private void AddPoint(
            DxfDBPoint point,
            Affine2 m,
            GeoTransform3 projection,
            DisplayList2 list,
            DisplayStyle style,
            string handle,
            string layer
        )
        {
            GeoPoint3 at = projection != null ? projection.Transform(point.Position) : point.Position;

            if (projection != null)
            {
                m = Affine2.Identity;
            }
            int shape = _pdmode & 31;
            double arm = PointSize(m);
            double half = arm / 2.0;
            double diag = arm / Math.Sqrt(2.0);
            double turn = -point.EcsRotation;
            double cos = Math.Cos(turn);
            double sin = Math.Sin(turn);

            void Line(double u0, double v0, double u1, double v1)
            {
                double x0 = at.X + u0 * cos - v0 * sin;
                double y0 = at.Y + u0 * sin + v0 * cos;
                double x1 = at.X + u1 * cos - v1 * sin;
                double y1 = at.Y + u1 * sin + v1 * cos;
                list.Add(
                    new DisplayPolyline2(
                        new[] { m.X(x0, y0), m.Y(x0, y0), m.X(x1, y1), m.Y(x1, y1) },
                        false,
                        style,
                        handle,
                        layer
                    )
                );
            }

            switch (shape)
            {
                case 1:
                    break;
                case 2:
                    Line(-arm, 0.0, arm, 0.0);
                    Line(0.0, -arm, 0.0, arm);
                    break;
                case 3:
                    Line(-diag, -diag, diag, diag);
                    Line(-diag, diag, diag, -diag);
                    break;
                case 4:
                    Line(0.0, 0.0, 0.0, half);
                    break;
                default:
                    list.Add(
                        new DisplayPolyline2(new[] { m.X(at.X, at.Y), m.Y(at.X, at.Y) }, false, style, handle, layer)
                        {
                            IsPointDot = true,
                        }
                    );
                    break;
            }

            if ((_pdmode & 32) != 0)
            {
                AddCircle(new GeoCircle3(at, new GeoVector3(0.0, 0.0, 1.0), half), m, list, style, handle, layer);
            }

            if ((_pdmode & 64) != 0)
            {
                Line(-half, -half, half, -half);
                Line(half, -half, half, half);
                Line(half, half, -half, half);
                Line(-half, half, -half, -half);
            }
        }

        /// <summary>
        /// The arm length of a point's symbol in the units of the frame it is drawn in, as AutoCAD 2021 derives it from PDSIZE:
        /// above nought, PDSIZE in drawing units (plus and cross arms of PDSIZE, circle diameter and square side of PDSIZE, tick
        /// of PDSIZE / 2); below nought, half that percentage of the view height so the plus spans |PDSIZE|% of the view and the
        /// circle and square span half that; nought, 5% of the view height on the same scale. The view is
        /// <see cref="CadDocument.PointViewHeight"/> where it is set, else the height of the drawing's extents, else of its
        /// limits: a symbol of a relative size is of one size on the sheet whatever block it is in.
        /// </summary>
        private double PointSize(Affine2 m)
        {
            if (_pdsize > 0.0)
            {
                return _pdsize;
            }

            double percent = _pdsize < 0.0 ? -_pdsize : 5.0;
            double scale = m.Scale > 0.0 ? m.Scale : 1.0;
            return _pointViewHeight * percent / 200.0 / scale;
        }

        /// <summary>The height of the view relative point sizes are taken from: the document's, else the drawing's extents, else its limits, else 1.</summary>
        private static double ViewHeightOf(DxfDatabase database, CadDocument document)
        {
            if (document != null && document.PointViewHeight > 0.0 && !double.IsInfinity(document.PointViewHeight))
            {
                return document.PointViewHeight;
            }

            try
            {
                double extents = database.Extmax.Y - database.Extmin.Y;

                if (extents > 0.0 && extents < 1E19)
                {
                    return extents;
                }

                double limits = database.Limmax.Y - database.Limmin.Y;
                return limits > 0.0 && !double.IsInfinity(limits) ? limits : 1.0;
            }
            catch (Exception)
            {
                return 1.0;
            }
        }

        /// <summary>Appends intermediate (and optionally end) points of a 3D circular arc defined by bulge and plane normal, projected into the plan under a matrix.</summary>
        private static void SampleBulge3d(
            GeoPoint3 p0,
            GeoPoint3 p1,
            double bulge,
            GeoVector3 normal,
            Affine2 m,
            List<double> into,
            bool includeEnd
        )
        {
            double dx = p1.X - p0.X;
            double dy = p1.Y - p0.Y;
            double dz = p1.Z - p0.Z;
            double chord = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            double nLen = normal.Length;

            if (!(chord > 0.0) || !(nLen > 1E-12))
            {
                if (includeEnd)
                {
                    into.Add(m.X(p1.X, p1.Y));
                    into.Add(m.Y(p1.X, p1.Y));
                }

                return;
            }

            double nx = normal.X / nLen;
            double ny = normal.Y / nLen;
            double nz = normal.Z / nLen;
            double ux = dx / chord;
            double uy = dy / chord;
            double uz = dz / chord;
            double vx = ny * uz - nz * uy;
            double vy = nz * ux - nx * uz;
            double vz = nx * uy - ny * ux;
            double vLen = Math.Sqrt(vx * vx + vy * vy + vz * vz);

            if (!(vLen > 1E-12))
            {
                if (includeEnd)
                {
                    into.Add(m.X(p1.X, p1.Y));
                    into.Add(m.Y(p1.X, p1.Y));
                }

                return;
            }

            vx /= vLen;
            vy /= vLen;
            vz /= vLen;
            double sweep = 4.0 * Math.Atan(bulge);
            double h = chord / 2.0 / Math.Tan(sweep / 2.0);
            double cx = 0.5 * (p0.X + p1.X) + vx * h;
            double cy = 0.5 * (p0.Y + p1.Y) + vy * h;
            double cz = 0.5 * (p0.Z + p1.Z) + vz * h;
            double r0x = p0.X - cx;
            double r0y = p0.Y - cy;
            double r0z = p0.Z - cz;
            double r90x = ny * r0z - nz * r0y;
            double r90y = nz * r0x - nx * r0z;
            double r90z = nx * r0y - ny * r0x;
            int steps = Math.Max(2, (int)Math.Ceiling(Math.Abs(sweep) / ArcStep));
            int last = includeEnd ? steps : steps - 1;

            for (int k = 1; k <= last; k++)
            {
                double angle = sweep * k / steps;
                double cos = Math.Cos(angle);
                double sin = Math.Sin(angle);
                double x = cx + r0x * cos + r90x * sin;
                double y = cy + r0y * cos + r90y * sin;
                into.Add(m.X(x, y));
                into.Add(m.Y(x, y));
            }
        }

        /// <summary>Appends a shape's points, in the drawing's plane under a transformation, to a chain; a curve is sampled finely.</summary>
        private void FlattenInto(object shape, Affine2 m, List<double> xy)
        {
            void Add(GeoPoint3 p)
            {
                xy.Add(m.X(p.X, p.Y));
                xy.Add(m.Y(p.X, p.Y));
            }

            switch (shape)
            {
                case GeoLine3 line:
                    Add(line.StartPoint);
                    Add(line.EndPoint);
                    break;
                case GeoPolyline3 polyline:
                    foreach (GeoPoint3 p in polyline.Vertices)
                    {
                        Add(p);
                    }

                    break;
                case GeoPolygon3 polygon:
                    foreach (GeoPoint3 p in polygon.Vertices)
                    {
                        Add(p);
                    }

                    break;
                case GeoTriangle3 triangle:
                    Add(triangle.A);
                    Add(triangle.B);
                    Add(triangle.C);
                    break;
                case GeoArc3 arc:
                {
                    int steps = Math.Max(4, (int)Math.Ceiling(Math.Abs(arc.SweptAngle) / ArcStep));

                    for (int i = 0; i <= steps; i++)
                    {
                        Add(arc.GetPointAtParameter((double)i / steps));
                    }

                    break;
                }

                case GeoCircle3 circle:
                    for (int i = 0; i < 180; i++)
                    {
                        Add(circle.GetPointAtParameter(i / 180.0));
                    }

                    break;
                case GeoEllipse3 ellipse:
                    for (int i = 0; i < 180; i++)
                    {
                        Add(ellipse.GetPointAtAngle(2.0 * Math.PI * i / 180.0));
                    }

                    break;
                case GeoSpline3 spline:
                    for (int i = 0; i <= (int)SplineSegments; i++)
                    {
                        Add(spline.GetPointAtParameter(i / SplineSegments));
                    }

                    break;
                case GeoPolylineArc3 chain:
                    FlattenChain(chain.Vertices, chain.Bulges, chain.Normals, false, m, xy);
                    break;
                case GeoPolygonArc3 ring:
                    FlattenChain(ring.Vertices, ring.Bulges, ring.Normals, true, m, xy);
                    break;
            }
        }

        private static void SampleBulgeArc2d(
            double cx,
            double cy,
            double radius,
            double start,
            double sweep,
            Affine2 m,
            List<double> into,
            bool includeEnd
        )
        {
            int steps = Math.Max(2, (int)Math.Ceiling(Math.Abs(sweep) / ArcStep));
            int last = includeEnd ? steps : steps - 1;

            for (int k = 1; k <= last; k++)
            {
                double angle = start + sweep * k / steps;
                double x = cx + radius * Math.Cos(angle);
                double y = cy + radius * Math.Sin(angle);
                into.Add(m.X(x, y));
                into.Add(m.Y(x, y));
            }
        }

        private static void FlattenChain(
            IReadOnlyList<GeoPoint3> vertices,
            IReadOnlyList<double> bulges,
            IReadOnlyList<GeoVector3> normals,
            bool closed,
            Affine2 m,
            List<double> xy
        )
        {
            int n = vertices.Count;
            int edges = closed ? n : n - 1;

            for (int i = 0; i < edges; i++)
            {
                GeoPoint3 p0 = vertices[i];
                GeoPoint3 p1 = vertices[(i + 1) % n];
                GeoVector3 normal = normals[i];
                double bulge = bulges[i];
                xy.Add(m.X(p0.X, p0.Y));
                xy.Add(m.Y(p0.X, p0.Y));

                if (Math.Abs(bulge) >= 1E-12 && !double.IsInfinity(bulge))
                {
                    if (!IsFlat(normal))
                    {
                        SampleBulge3d(p0, p1, bulge, normal, m, xy, false);
                    }
                    else
                    {
                        if (normal.Z < 0.0)
                        {
                            bulge = -bulge;
                        }

                        if (
                            DisplayItem2.TryBulgeArc(
                                p0.X,
                                p0.Y,
                                p1.X,
                                p1.Y,
                                bulge,
                                out double cx,
                                out double cy,
                                out double radius,
                                out double start,
                                out double sweep
                            )
                        )
                        {
                            SampleBulgeArc2d(cx, cy, radius, start, sweep, m, xy, includeEnd: false);
                        }
                    }
                }
            }

            if (!closed)
            {
                GeoPoint3 last = vertices[n - 1];
                xy.Add(m.X(last.X, last.Y));
                xy.Add(m.Y(last.X, last.Y));
            }
        }
    }
}
