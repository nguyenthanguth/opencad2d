using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using OpenCAD2D.Hosting;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    // The grip and stretch points of the kinds of a 2D drawing, in the order AutoCAD 2021 gives them.
    public abstract partial class Entity
    {
        /// <summary>
        /// Adds the grip points of the entity to a list: a line's start, end and middle; a circle's centre and its four
        /// quadrants; a polyline's vertices with the middle of each segment between them.
        /// </summary>
        /// <param name="gripPoints">Where the points are added.</param>
        /// <param name="snapModes">Left as it is, as AutoCAD leaves it.</param>
        /// <param name="geometryIds">Left as it is.</param>
        /// <exception cref="Runtime.Exception">eNotImplementedYet for a kind whose grips are not made.</exception>
        public void GetGripPoints(
            Point3dCollection gripPoints,
            IntegerCollection snapModes,
            IntegerCollection geometryIds
        )
        {
            ArgumentNullException.ThrowIfNull(gripPoints);

            if (Overruled.First<GripOverrule>(this) is { } first)
            {
                first.GetGripPoints(this, gripPoints, snapModes, geometryIds);
                return;
            }

            GripPointsOwn(gripPoints);
        }

        internal void GripPointsOwn(Point3dCollection gripPoints)
        {
            foreach (Point3d point in this is Mline mline ? mline.Points() : Grips(Shape))
            {
                gripPoints.Add(point);
            }
        }

        /// <summary>Adds to a list the points STRETCH moves.</summary>
        /// <param name="stretchPoints">Where the points are added.</param>
        /// <exception cref="Runtime.Exception">eNotImplementedYet for a kind whose points are not made.</exception>
        public void GetStretchPoints(Point3dCollection stretchPoints)
        {
            ArgumentNullException.ThrowIfNull(stretchPoints);

            if (OwnOf<Action<Point3dCollection>>.For(this) == null && Overruled.First<GripOverrule>(this) is { } first)
            {
                first.GetStretchPoints(this, stretchPoints);
                return;
            }

            StretchPointsOwn(stretchPoints);
        }

        internal void StretchPointsOwn(Point3dCollection stretchPoints)
        {
            foreach (Point3d point in this is Mline mline ? mline.Points() : Stretches(Shape))
            {
                stretchPoints.Add(point);
            }
        }

        /// <summary>Moves grips of the entity by an offset, as dragging them does.</summary>
        /// <param name="indices">Which of <see cref="GetGripPoints(Point3dCollection, IntegerCollection, IntegerCollection)"/>, from 0.</param>
        /// <param name="offset">How far.</param>
        public void MoveGripPointsAt(IntegerCollection indices, Vector3d offset)
        {
            if (Overruled.First<GripOverrule>(this) is { } first)
            {
                RequireWrite();
                first.MoveGripPointsAt(this, indices, offset);
                return;
            }

            MoveGripsOwn(indices, offset);
        }

        internal void MoveGripsOwn(IntegerCollection indices, Vector3d offset) => Drag(indices, offset, false);

        /// <summary>Moves stretch points of the entity by an offset, as STRETCH does.</summary>
        /// <param name="indices">Which of <see cref="GetStretchPoints"/>, from 0.</param>
        /// <param name="offset">How far.</param>
        public void MoveStretchPointsAt(IntegerCollection indices, Vector3d offset)
        {
            if (
                OwnOf<Action<IntegerCollection, Vector3d>>.For(this) == null
                && Overruled.First<GripOverrule>(this) is { } first
            )
            {
                RequireWrite();
                first.MoveStretchPointsAt(this, indices, offset);
                return;
            }

            MoveStretchOwn(indices, offset);
        }

        internal void MoveStretchOwn(IntegerCollection indices, Vector3d offset) => Drag(indices, offset, true);

        /// <summary>
        /// Adds to a list the grips a <see cref="GripOverrule"/> gives the entity as <see cref="GripData"/>. The entity has
        /// none of this kind of its own, as AutoCAD 2021's line has none.
        /// </summary>
        /// <param name="grips">Where the grips are added.</param>
        /// <param name="curViewUnitSize">The drawing units of one pixel.</param>
        /// <param name="gripSize">GRIPSIZE, in pixels.</param>
        /// <param name="curViewDir">The way the view looks.</param>
        /// <param name="bitFlags">Which grips are asked for.</param>
        /// <returns>True where a grip was added.</returns>
        public bool GetGripPoints(
            GripDataCollection grips,
            double curViewUnitSize,
            int gripSize,
            Vector3d curViewDir,
            GetGripPointsFlags bitFlags
        )
        {
            ArgumentNullException.ThrowIfNull(grips);
            int before = grips.Count;
            Overruled
                .First<GripOverrule>(this)
                ?.GetGripPoints(this, grips, curViewUnitSize, gripSize, curViewDir, bitFlags);
            return grips.Count > before;
        }

        /// <summary>Moves grips a <see cref="GripOverrule"/> gave as <see cref="GripData"/>.</summary>
        /// <param name="grips">The grips.</param>
        /// <param name="offset">How far.</param>
        /// <param name="bitFlags">How the point was found.</param>
        public void MoveGripPointsAt(GripDataCollection grips, Vector3d offset, MoveGripPointsFlags bitFlags)
        {
            ArgumentNullException.ThrowIfNull(grips);
            RequireWrite();
            Overruled.First<GripOverrule>(this)?.MoveGripPointsAt(this, grips, offset, bitFlags);
        }

        private void Drag(IntegerCollection indices, Vector3d offset, bool stretch)
        {
            ArgumentNullException.ThrowIfNull(indices);
            var given = new List<int>();
            var moved = new SortedSet<int>();

            foreach (int index in indices)
            {
                given.Add(index);
                moved.Add(index);
            }

            var vertices = this as Mline;
            int count = vertices?.NumberOfVertices ?? (stretch ? Stretches(Shape) : Grips(Shape)).Count;

            foreach (int index in moved)
            {
                if (index < 0 || index >= count)
                {
                    throw new Exception(ErrorStatus.InvalidIndex);
                }
            }

            if (moved.Count > 0 && vertices != null)
            {
                vertices.DragVertices(moved, offset);
            }
            else if (moved.Count > 0)
            {
                Change<DxfEntity>(entity => Refusals.Run(() => Move(entity, given, moved, offset, stretch)));
            }
        }

        private static Point3d At(GeoPoint3 point) => Wrapping.From(point);

        private static Point3d Middle(Point3d a, Point3d b) => a + ((b - a) * 0.5);

        // The axes of an entity's plane, by AutoCAD's arbitrary axis.
        private static (Vector3d X, Vector3d Y, Vector3d Z) Axes(GeoVector3 normal)
        {
            Vector3d up = Wrapping.From(normal).GetNormal();
            Vector3d x =
                Math.Abs(up.X) < 1.0 / 64.0 && Math.Abs(up.Y) < 1.0 / 64.0
                    ? Vector3d.YAxis.CrossProduct(up).GetNormal()
                    : Vector3d.ZAxis.CrossProduct(up).GetNormal();
            return (x, up.CrossProduct(x).GetNormal(), up);
        }

        private static Point3d OnArc(Point3d center, double radius, GeoVector3 normal, double angle)
        {
            (Vector3d x, Vector3d y, _) = Axes(normal);
            return center + (x * (radius * Math.Cos(angle))) + (y * (radius * Math.Sin(angle)));
        }

        private static double Turned(double start, double end)
        {
            double sweep = (end - start) % (2.0 * Math.PI);
            return sweep <= 0.0 ? sweep + (2.0 * Math.PI) : sweep;
        }

        private static (Point3d Start, Point3d Middle, Point3d End) Three(DxfArc arc)
        {
            Point3d center = At(arc.Center);
            double sweep = Turned(arc.StartAngle, arc.EndAngle);
            return (
                OnArc(center, arc.Radius, arc.Normal, arc.StartAngle),
                OnArc(center, arc.Radius, arc.Normal, arc.StartAngle + (0.5 * sweep)),
                OnArc(center, arc.Radius, arc.Normal, arc.StartAngle + sweep)
            );
        }

        // The middle of a polyline's segment from vertex i: of the chord, or of its arc.
        private static Point3d SegmentMiddle(DxfPolyline polyline, int i)
        {
            int next = (i + 1) % polyline.NumberOfVertices;
            Point3d a = At(polyline.GetPoint3dAt(i));
            Point3d b = At(polyline.GetPoint3dAt(next));
            Vector3d chord = b - a;
            double bulge = polyline.GetBulgeAt(i);

            if (bulge == 0.0 || chord.Length == 0.0)
            {
                return Middle(a, b);
            }

            // To the right of the way for a bulge turning counter-clockwise.
            Vector3d right = chord.CrossProduct(Wrapping.From(polyline.Normal).GetNormal()).GetNormal();
            return Middle(a, b) + (right * (0.5 * bulge * chord.Length));
        }

        private static Point3d OnEllipse(DxfEllipse ellipse, double parameter) =>
            At(ellipse.Center)
            + (Wrapping.From(ellipse.MajorAxis) * Math.Cos(parameter))
            + (Wrapping.From(ellipse.MinorAxis) * Math.Sin(parameter));

        private static List<Point3d> Grips(DxfEntity entity)
        {
            var points = new List<Point3d>();

            switch (entity)
            {
                case DxfLine line:
                    points.Add(At(line.StartPoint));
                    points.Add(At(line.EndPoint));
                    points.Add(Middle(At(line.StartPoint), At(line.EndPoint)));
                    break;
                case DxfArc arc:
                    (Point3d start, Point3d middle, Point3d end) = Three(arc);
                    points.AddRange(new[] { start, middle, end, At(arc.Center) });
                    break;
                case DxfCircle circle:
                    points.Add(At(circle.Center));

                    foreach (double angle in new[] { 0.0, Math.PI, 0.5 * Math.PI, 1.5 * Math.PI })
                    {
                        points.Add(OnArc(At(circle.Center), circle.Radius, circle.Normal, angle));
                    }

                    break;
                case DxfPolyline polyline:
                    for (int i = 0; i < polyline.NumberOfVertices; i++)
                    {
                        points.Add(At(polyline.GetPoint3dAt(i)));

                        if (i < polyline.NumberOfVertices - 1 || polyline.Closed)
                        {
                            points.Add(SegmentMiddle(polyline, i));
                        }
                    }

                    break;
                case DxfEllipse ellipse when !ellipse.Closed:
                    // AutoCAD 2021 gives an elliptical arc its centre, start, middle and end.
                    double turn = Turned(ellipse.StartParam, ellipse.EndParam);
                    points.Add(At(ellipse.Center));
                    points.Add(OnEllipse(ellipse, ellipse.StartParam));
                    points.Add(OnEllipse(ellipse, ellipse.StartParam + (0.5 * turn)));
                    points.Add(OnEllipse(ellipse, ellipse.StartParam + turn));
                    break;
                case DxfEllipse ellipse:
                    Point3d center = At(ellipse.Center);
                    Vector3d major = Wrapping.From(ellipse.MajorAxis);
                    Vector3d minor = Wrapping.From(ellipse.MinorAxis);
                    points.AddRange(new[] { center, center + major, center - major, center + minor, center - minor });
                    break;
                case DxfRay ray:
                    points.Add(At(ray.BasePoint));
                    points.Add(At(ray.BasePoint) + Wrapping.From(ray.UnitDir));
                    break;
                case DxfXline xline:
                    points.Add(At(xline.BasePoint));
                    points.Add(At(xline.BasePoint) + Wrapping.From(xline.UnitDir));
                    points.Add(At(xline.BasePoint) - Wrapping.From(xline.UnitDir));
                    break;
                case DxfSolid solid:
                    for (short i = 0; i < 4; i++)
                    {
                        points.Add(At(solid.GetPointAt(i)));
                    }

                    break;
                case DxfDBPoint point:
                    points.Add(At(point.Position));
                    break;
                case DxfDBText text
                    when text.HorizontalMode == DxfTextHorizontalMode.TextLeft
                        && text.VerticalMode == DxfTextVerticalMode.TextBase:
                    points.Add(At(text.Position));
                    break;
                case DxfBlockReference reference:
                    points.Add(At(reference.Position));
                    break;
                default:
                    throw new Exception(ErrorStatus.NotImplementedYet, "The grips of this kind are not made yet.");
            }

            return points;
        }

        private static List<Point3d> Stretches(DxfEntity entity)
        {
            var points = new List<Point3d>();

            switch (entity)
            {
                case DxfLine line:
                    points.Add(At(line.StartPoint));
                    points.Add(At(line.EndPoint));
                    break;
                case DxfArc arc:
                    (Point3d start, _, Point3d end) = Three(arc);
                    points.Add(start);
                    points.Add(end);
                    break;
                case DxfCircle circle:
                    points.Add(At(circle.Center));
                    break;
                case DxfPolyline polyline:
                    for (int i = 0; i < polyline.NumberOfVertices; i++)
                    {
                        points.Add(At(polyline.GetPoint3dAt(i)));
                    }

                    break;
                default:
                    return Grips(entity);
            }

            return points;
        }

        // As AutoCAD 2021 moves them. The order of the indices and one given twice count for a circle and an arc alone.
        private static void Move(DxfEntity entity, List<int> given, SortedSet<int> moved, Vector3d by, bool stretch)
        {
            // Every point moved is the whole entity moved.
            var shift = GeoTransform3.Translation(Wrapping.To(by));
            int count = (stretch ? Stretches(entity) : Grips(entity)).Count;

            if (moved.Count == count && !(entity is DxfCircle))
            {
                entity.TransformBy(shift);
                return;
            }

            switch (entity)
            {
                case DxfLine line:
                    if (moved.Contains(2))
                    {
                        line.TransformBy(shift);
                        return;
                    }

                    if (moved.Contains(0))
                    {
                        line.StartPoint = Wrapping.To(At(line.StartPoint) + by);
                    }

                    if (moved.Contains(1))
                    {
                        line.EndPoint = Wrapping.To(At(line.EndPoint) + by);
                    }

                    return;
                case DxfArc arc:
                    if (!stretch && moved.Contains(3))
                    {
                        arc.TransformBy(GeoTransform3.Translation(Wrapping.To(CentreGrip(arc, by))));
                        return;
                    }

                    // STRETCH moves a point once however often it is named.
                    DragArc(arc, stretch ? moved.ToList() : given, by, stretch);
                    return;
                case DxfCircle circle:
                    // The centre moves it as often as it is named; of the quadrants the last one gives the radius.
                    if (stretch)
                    {
                        circle.TransformBy(shift);
                        return;
                    }

                    List<Point3d> was = Grips(circle);

                    foreach (int index in given)
                    {
                        if (index == 0)
                        {
                            circle.TransformBy(shift);
                        }
                        else
                        {
                            // From where the centre is by then: named first it moves before the radius is taken.
                            circle.Radius = (was[index] + by - At(circle.Center)).Length;
                        }
                    }

                    return;
                case DxfPolyline polyline:
                    DragPolyline(polyline, moved, by, stretch);
                    return;
                case DxfSolid solid:
                    List<Point3d> corners = Grips(solid);

                    foreach (int index in moved)
                    {
                        solid.SetPointAt((short)index, Wrapping.To(corners[index] + by));
                    }

                    return;
                case DxfRay ray:
                    if (moved.Contains(0))
                    {
                        ray.BasePoint = Wrapping.To(At(ray.BasePoint) + by);
                    }
                    else
                    {
                        ray.UnitDir = Wrapping.To((Wrapping.From(ray.UnitDir) + by).GetNormal());
                    }

                    return;
                case DxfXline xline:
                    if (moved.Contains(0) || moved.Count > 1)
                    {
                        xline.TransformBy(shift);
                    }
                    else
                    {
                        // The point dragged, on either side of the base, is where the line then goes.
                        Vector3d along = Wrapping.From(xline.UnitDir);
                        xline.UnitDir = Wrapping.To(((moved.Min == 2 ? -along : along) + by).GetNormal());
                    }

                    return;
                case DxfEllipse ellipse:
                    DragEllipse(ellipse, moved, given.Count, shift, by, stretch);
                    return;
                default:
                    throw new Exception(ErrorStatus.NotImplementedYet, "These grips of this kind are not moved yet.");
            }
        }

        // AutoCAD 2021 moves an arc by its centre grip as if the offset, laid on the arc's plane, were in the arc's own
        // coordinates: an arc turned over goes left where the drag goes right.
        private static Vector3d CentreGrip(DxfArc arc, Vector3d by)
        {
            (Vector3d x, Vector3d y, Vector3d z) = Axes(arc.Normal);
            double outward = by.DotProduct(z);
            Vector3d flat = by - (z * outward);
            return (x * flat.X) + (y * flat.Y) + (z * outward);
        }

        // STRETCH moves an ellipse by its centre alone. A grip moves it whole, or sets the length of its axis where one end
        // of an axis is dragged. An elliptical arc dragged by some of its points is not made.
        private static void DragEllipse(
            DxfEllipse ellipse,
            SortedSet<int> moved,
            int named,
            GeoTransform3 shift,
            Vector3d by,
            bool stretch
        )
        {
            if (!ellipse.Closed)
            {
                if (stretch && !moved.Contains(1) && !moved.Contains(3))
                {
                    return;
                }

                throw new Exception(
                    ErrorStatus.NotImplementedYet,
                    "These grips of an elliptical arc are not moved yet."
                );
            }

            if (moved.Contains(0) || (!stretch && named > 1))
            {
                ellipse.TransformBy(shift);
                return;
            }

            if (stretch)
            {
                return;
            }

            Vector3d major = Wrapping.From(ellipse.MajorAxis);
            Vector3d minor = Wrapping.From(ellipse.MinorAxis);
            bool first = moved.Min < 3;
            Vector3d axis = first ? major : minor;
            Vector3d other = first ? minor : major;
            Vector3d dragged = (moved.Min % 2 == 0 ? -axis : axis) + by;
            double length = Math.Abs(dragged.DotProduct(axis.GetNormal()));

            // The longer of the two is the major axis from then on.
            bool longer = length >= other.Length;
            ellipse.Set(
                ellipse.Center,
                ellipse.Normal,
                Wrapping.To(longer ? axis.GetNormal() * length : other),
                longer ? other.Length / length : length / other.Length,
                0.0,
                2.0 * Math.PI
            );
        }

        // A grip of an arc takes it through the three points anew; STRETCH keeps the height of the arc over its chord.
        private static void DragArc(DxfArc arc, List<int> moved, Vector3d by, bool stretch)
        {
            (Point3d a, Point3d m, Point3d b) = Three(arc);
            (Vector3d x, Vector3d y, Vector3d z) = Axes(arc.Normal);

            if (stretch)
            {
                double height = arc.Radius * (1.0 - Math.Cos(0.5 * Turned(arc.StartAngle, arc.EndAngle)));
                a += by * moved.Count(i => i == 0);
                b += by * moved.Count(i => i == 1);
                Vector3d chord = b - a;
                m = Middle(a, b) + (chord.CrossProduct(z).GetNormal() * height);
            }
            else
            {
                a += by * moved.Count(i => i == 0);
                m += by * moved.Count(i => i == 1);
                b += by * moved.Count(i => i == 2);
            }

            // The circle through the three, in the arc's own plane.
            double ux = (m - a).DotProduct(x);
            double uy = (m - a).DotProduct(y);
            double vx = (b - a).DotProduct(x);
            double vy = (b - a).DotProduct(y);
            double twice = 2.0 * ((ux * vy) - (uy * vx));

            if (Math.Abs(twice) <= Tolerance.Global.EqualPoint * Tolerance.Global.EqualPoint)
            {
                throw new Exception(ErrorStatus.DegenerateGeometry);
            }

            double u = (ux * ux) + (uy * uy);
            double v = (vx * vx) + (vy * vy);
            Point3d center = a + (x * (((vy * u) - (uy * v)) / twice)) + (y * (((ux * v) - (vx * u)) / twice));

            // An arc runs counter-clockwise: three points the other way round start at the last.
            Point3d from = twice > 0.0 ? a : b;
            Point3d to = twice > 0.0 ? b : a;
            double Angle(Point3d p) => Math.Atan2((p - center).DotProduct(y), (p - center).DotProduct(x));
            arc.Center = Wrapping.To(center);
            arc.Radius = (a - center).Length;
            arc.StartAngle = Angle(from);
            arc.EndAngle = Angle(to);
        }

        // A vertex dragged takes the arcs beside it through where their middles were, an arc dragged by its middle goes
        // through the new point, and STRETCH keeps the height of an arc over its chord.
        private static void DragPolyline(DxfPolyline polyline, SortedSet<int> moved, Vector3d by, bool stretch)
        {
            (Vector3d x, Vector3d y, _) = Axes(polyline.Normal);
            int count = polyline.NumberOfVertices;
            int segments = polyline.Closed ? count : count - 1;
            var vertices = new HashSet<int>();
            var dragged = new HashSet<int>();
            bool closing = false;

            foreach (int index in moved)
            {
                if (stretch)
                {
                    vertices.Add(index);
                }
                else if (index % 2 == 0)
                {
                    vertices.Add(index / 2);
                }
                else if (polyline.GetBulgeAt(index / 2) == 0.0)
                {
                    // The middle of a straight segment moves its two ends.
                    vertices.Add(index / 2);
                    vertices.Add(((index / 2) + 1) % count);
                    closing |= index / 2 == count - 1;
                }
                else
                {
                    dragged.Add(index / 2);
                }
            }

            Point3d Vertex(int i) => At(polyline.GetPoint3dAt(i));
            Point3d Moved(int i) => vertices.Contains(i) ? Vertex(i) + by : Vertex(i);

            // What the arcs take, worked out over the vertices as they were.
            var bulges = new List<(int Segment, double Bulge)>();

            for (int segment = 0; segment < segments; segment++)
            {
                double bulge = polyline.GetBulgeAt(segment);
                int next = (segment + 1) % count;

                if (
                    bulge == 0.0
                    // AutoCAD 2021: the first arc keeps its bulge where the closing straight segment is dragged.
                    || (closing && segment == 0 && !moved.Contains(0) && !dragged.Contains(0))
                    || !(vertices.Contains(segment) || vertices.Contains(next) || dragged.Contains(segment))
                )
                {
                    continue;
                }

                Point3d a = Moved(segment);
                Point3d b = Moved(next);

                if (stretch)
                {
                    double chord = (b - a).Length;
                    bulges.Add(
                        (segment, chord == 0.0 ? bulge : bulge * (Vertex(next) - Vertex(segment)).Length / chord)
                    );
                    continue;
                }

                Point3d through = SegmentMiddle(polyline, segment);
                through = dragged.Contains(segment) ? through + by : through;
                Vector3d u = a - through;
                Vector3d v = b - through;

                // The bulge is the tangent of a quarter of the angle the arc turns, which is twice what is left of half a
                // turn by the angle its chord is seen under from a point of it.
                double cross = u.CrossProduct(v).DotProduct(Wrapping.From(polyline.Normal).GetNormal());
                double seen = Math.Atan2(Math.Abs(cross), u.DotProduct(v));
                bulges.Add((segment, (cross < 0.0 ? 1.0 : -1.0) * Math.Tan(0.5 * (Math.PI - seen))));
            }

            foreach (int vertex in vertices)
            {
                GeoPoint2 own = polyline.GetPoint2dAt(vertex);
                polyline.SetPointAt(vertex, new GeoPoint2(own.X + by.DotProduct(x), own.Y + by.DotProduct(y)));
            }

            foreach ((int segment, double bulge) in bulges)
            {
                polyline.SetBulgeAt(segment, bulge);
            }
        }
    }
}
