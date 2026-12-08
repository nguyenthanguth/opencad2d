using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The circles CIRCLE draws touching objects: Ttr, tangent to two at a radius, and Tan, Tan, Tan through 3P.</summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// Asks for one point a circle passes through or one object it touches: a point picked; or, where the prompt takes a
        /// tangent only or <c>_tan</c> was typed first, a point on a line, an arc or a circle, said so where it is on none. Adds
        /// what was given to the list, nothing where the command ends.
        /// </summary>
        private static IEnumerable<CadPrompt> AskTouch(
            CadCommandContext c,
            string message,
            GeoPoint2? basePoint,
            List<Touch> touches,
            bool tangentOnly,
            Func<Touch, DxfEntity> preview = null
        )
        {
            bool tangent = tangentOnly;

            while (true)
            {
                CadPrompt asked =
                    tangent && !tangentOnly ? CadPrompt.ForPoint("to", basePoint)
                    : tangentOnly
                        ? CadPrompt
                            .ForPoint(message, basePoint)
                            .Refusing("Requires a TAN object-snap and selection of Circle, Arc, or Line.")
                    : CadPrompt.ForPoint(message, basePoint, null, null, true);

                // The circle the point at the cursor would give, or the object under it where a tangent is asked.
                if (preview != null)
                {
                    bool touching = tangent;
                    asked.Previewing(CadPreview.MakingOne(c, input =>
                        {
                            DxfEntity under = touching ? TouchedAt(c, input.Point) : null;
                            return touching && under == null
                                ? null
                                : preview(new Touch(message, input.Point, under, PointElevation(c, input)));
                        }));
                }

                yield return asked;

                if (c.Input.Kind == CadInputKind.Text && !tangent)
                {
                    string typed = c.Input.Text.Trim();

                    if (
                        string.Equals(typed, "_tan", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(typed, "tan", StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        tangent = true;
                        continue;
                    }

                    c.Write("Invalid point.");
                    continue;
                }

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 pick = c.Input.Point;

                if (!tangent)
                {
                    touches.Add(new Touch(message, pick, null, PointElevation(c)));
                    yield break;
                }

                DxfEntity touched = TouchedAt(c, pick);

                if (touched == null)
                {
                    c.Write("Requires a TAN object-snap and selection of Circle, Arc, or Line.");
                    tangent = tangentOnly;
                    continue;
                }

                touches.Add(new Touch(message, pick, touched, DrawingElevation(c)));
                yield break;
            }
        }

        /// <summary>
        /// The line, arc or circle of the plan nearest a point within the pick aperture; null where there is none. The side of a
        /// polyline of the plan is its side nearest the point (<see cref="SideAt"/>: a RECTANG's four sides are four lines).
        /// </summary>
        private static DxfEntity TouchedAt(CadCommandContext c, GeoPoint2 at)
        {
            foreach (string handle in c.Document.GetPickIndex(c.Space).Pick(at.X, at.Y, c.Session.PickAperture))
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity is DxfPolyline polyline && Flat(polyline))
                {
                    DxfEntity side = SideAt(polyline, at, c.Session.Tolerance, out _);

                    if (side != null)
                    {
                        return side;
                    }

                    continue;
                }

                if (entity is DxfPolyline2d heavy && Flat(heavy))
                {
                    DxfEntity side = SideAt2d(heavy, at, c.Session.Tolerance);

                    if (side != null)
                    {
                        return side;
                    }

                    continue;
                }

                if (
                    entity is DxfLine line
                    && (P2(line.EndPoint) - P2(line.StartPoint)).Length > c.Session.Tolerance.EqualPoint
                )
                {
                    return entity;
                }

                if ((entity is DxfArc || entity is DxfCircle) && Flat(entity))
                {
                    return entity;
                }
            }

            return null;
        }

        /// <summary>
        /// The side of a polyline nearest a point (<see cref="SegmentAt"/>, as FILLET takes it) as a line or arc of its own, in the
        /// world, with its zero-based segment index in <paramref name="chosen"/> (-1 for null); null where the polyline has no side
        /// of any length. Where the nearest point is a vertex, the side that arrives at it is taken, the first in order, but for
        /// the first vertex, where it is the side that leaves it; a side of no length (a vertex given twice) is stepped over to
        /// the next one that has length, the way the pick lay.
        /// </summary>
        private static DxfEntity SideAt(DxfPolyline polyline, GeoPoint2 at, Tolerance tolerance, out int chosen)
        {
            chosen = -1;
            int count = polyline.NumberOfVertices;

            if (count < 2)
            {
                return null;
            }

            int segments = polyline.Closed ? count : count - 1;
            int side = SegmentAt(polyline, at, segments);
            GeoPoint3 foot = polyline.GetClosestPointTo(P3(at), false);
            int vertex = -1;

            for (int v = side; v <= side + 1 && vertex < 0; v++)
            {
                if ((foot - polyline.GetPoint3dAt(v % count)).Length <= tolerance.EqualPoint)
                {
                    vertex = v % count;
                }
            }

            if (vertex < 0)
            {
                return SideRun(polyline, side, 1, segments, out chosen)
                    ?? SideRun(polyline, side - 1, -1, segments, out chosen);
            }

            return vertex == 0
                ? SideRun(polyline, 0, 1, segments, out chosen)
                    ?? SideRun(polyline, segments - 1, -1, segments, out chosen)
                : SideRun(polyline, vertex - 1, -1, segments, out chosen)
                    ?? SideRun(polyline, vertex, 1, segments, out chosen);
        }

        /// <summary>
        /// The side of an old-style 2D polyline nearest a point, taken through <see cref="SideAt"/>: converts simple and
        /// curve-fitted polylines with <see cref="DxfPolyline.ConvertFrom"/> (keeping elevation and normal), and falls back to
        /// <see cref="DxfPolyline2d.ToGeoPolylineArc3"/> for spline-fitted or R12 polylines that <c>ConvertFrom</c> refuses.
        /// </summary>
        private static DxfEntity SideAt2d(DxfPolyline2d polyline, GeoPoint2 at, Tolerance tolerance)
        {
            var light = new DxfPolyline();

            try
            {
                light.ConvertFrom(polyline, false);
            }
            catch (ArgumentException)
            {
                try
                {
                    light.Normal = polyline.Normal;
                    light.SetFromGeCurve(polyline.ToGeoPolylineArc3());
                }
                catch (Exception exception)
                    when (exception is InvalidOperationException || exception is ArgumentException)
                {
                    return null;
                }
            }
            catch (InvalidOperationException)
            {
                return null;
            }

            return SideAt(light, at, tolerance, out _);
        }

        /// <summary>The first side that has length (a line or an arc) from a segment on, going by a step, as a line or an arc of its own; null where there is none.</summary>
        private static DxfEntity SideRun(DxfPolyline polyline, int from, int step, int segments, out int chosen)
        {
            for (int side = from; side >= 0 && side < segments; side += step)
            {
                switch (polyline.GetSegmentType(side))
                {
                    case DxfSegmentType.Line:
                        chosen = side;
                        GeoLine3 line = polyline.GetLineSegmentAt(side);
                        return new DxfLine(line.StartPoint, line.EndPoint);
                    case DxfSegmentType.Arc:
                        chosen = side;
                        var arc = new DxfArc();
                        arc.SetFromGeCurve(polyline.GetArcSegmentAt(side));
                        return arc;
                }
            }

            chosen = -1;
            return null;
        }

        /// <summary>
        /// The circle through the points and touching the objects of three given, at least one an object: of the circles each
        /// way of touching gives (outside or inside a circle, either side of a line), found by Newton's method from the middle of
        /// the picks, the one whose points of touching lie nearest the picks, ties to the least centre X, then Y, then radius.
        /// </summary>
        private static bool CircleTouching(
            List<Touch> touches,
            Tolerance tolerance,
            out GeoPoint2 center,
            out double radius
        )
        {
            center = default;
            radius = 0.0;
            double best = double.PositiveInfinity;
            double mx = (touches[0].Pick.X + touches[1].Pick.X + touches[2].Pick.X) / 3.0;
            double my = (touches[0].Pick.Y + touches[1].Pick.Y + touches[2].Pick.Y) / 3.0;
            double spread = 0.0;

            foreach (Touch touch in touches)
            {
                spread = Math.Max(spread, (touch.Pick - new GeoPoint2(mx, my)).Length);
            }

            spread = Math.Max(spread, tolerance.EqualPoint);

            // Each of the eight ways of touching, from a start at the middle of the picks and a start at each pick.
            for (int sides = 0; sides < 8; sides++)
            {
                var starts = new List<GeoPoint2> { new GeoPoint2(mx, my) };

                foreach (Touch touch in touches)
                {
                    starts.Add(touch.Pick);
                }

                foreach (GeoPoint2 start in starts)
                {
                    if (!Solve(touches, sides, start, spread, tolerance, out GeoPoint2 at, out double r))
                    {
                        continue;
                    }

                    double score = 0.0;

                    foreach (Touch touch in touches)
                    {
                        score += (touch.Foot(at, r) - touch.Pick).Length;
                    }

                    bool better =
                        score < best - tolerance.EqualPoint
                        || (
                            Math.Abs(score - best) <= tolerance.EqualPoint
                            && (
                                at.X < center.X - tolerance.EqualPoint
                                || (
                                    Math.Abs(at.X - center.X) <= tolerance.EqualPoint
                                    && (
                                        at.Y < center.Y - tolerance.EqualPoint
                                        || (Math.Abs(at.Y - center.Y) <= tolerance.EqualPoint && r < radius)
                                    )
                                )
                            )
                        );

                    if (better)
                    {
                        best = score;
                        center = at;
                        radius = r;
                    }
                }
            }

            return !double.IsPositiveInfinity(best);
        }

        /// <summary>Newton's method on the three conditions of touching, one way of touching each (a bit of the sides each); false where it does not settle.</summary>
        private static bool Solve(
            List<Touch> touches,
            int sides,
            GeoPoint2 start,
            double spread,
            Tolerance tolerance,
            out GeoPoint2 center,
            out double radius
        )
        {
            double x = start.X;
            double y = start.Y;
            double r = spread / 2.0;
            var f = new double[3];
            var j = new double[3, 3];

            for (int step = 0; step < 100; step++)
            {
                for (int i = 0; i < 3; i++)
                {
                    touches[i]
                        .Condition(
                            x,
                            y,
                            r,
                            (sides >> i & 1) == 0 ? 1.0 : -1.0,
                            out f[i],
                            out j[i, 0],
                            out j[i, 1],
                            out j[i, 2]
                        );
                }

                double det =
                    j[0, 0] * (j[1, 1] * j[2, 2] - j[1, 2] * j[2, 1])
                    - j[0, 1] * (j[1, 0] * j[2, 2] - j[1, 2] * j[2, 0])
                    + j[0, 2] * (j[1, 0] * j[2, 1] - j[1, 1] * j[2, 0]);

                if (Math.Abs(det) < 1E-300)
                {
                    break;
                }

                // Cramer's rule for the step.
                double dx =
                    (
                        f[0] * (j[1, 1] * j[2, 2] - j[1, 2] * j[2, 1])
                        - j[0, 1] * (f[1] * j[2, 2] - j[1, 2] * f[2])
                        + j[0, 2] * (f[1] * j[2, 1] - j[1, 1] * f[2])
                    ) / det;
                double dy =
                    (
                        j[0, 0] * (f[1] * j[2, 2] - j[1, 2] * f[2])
                        - f[0] * (j[1, 0] * j[2, 2] - j[1, 2] * j[2, 0])
                        + j[0, 2] * (j[1, 0] * f[2] - f[1] * j[2, 0])
                    ) / det;
                double dr =
                    (
                        j[0, 0] * (j[1, 1] * f[2] - f[1] * j[2, 1])
                        - j[0, 1] * (j[1, 0] * f[2] - f[1] * j[2, 0])
                        + f[0] * (j[1, 0] * j[2, 1] - j[1, 1] * j[2, 0])
                    ) / det;
                x -= dx;
                y -= dy;
                r -= dr;

                if (double.IsNaN(x) || double.IsNaN(y) || double.IsNaN(r) || Math.Abs(r) > 1E6 * spread)
                {
                    break;
                }

                if (Math.Abs(dx) + Math.Abs(dy) + Math.Abs(dr) <= 1E-12 * spread)
                {
                    break;
                }
            }

            center = new GeoPoint2(x, y);
            radius = r;

            if (!(r > tolerance.EqualPoint))
            {
                return false;
            }

            foreach (Touch touch in touches)
            {
                if (
                    Math.Abs((touch.Foot(center, r) - center).Length - r) > tolerance.EqualPoint
                    || !touch.Touches(center, r, tolerance)
                )
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>The current construction plane's world Z: the active UCS origin's Z plus model space's <c>$ELEVATION</c> or paper space's <c>$PELEVATION</c>.</summary>
        private static double DrawingElevation(CadCommandContext c) =>
            c.Session.Ucs.Origin.Z + (c.Space.IsModel ? c.Database.Elevation : c.Database.Pelevation);

        /// <summary>A point of the plan in space, at the world elevation <paramref name="z"/>.</summary>
        private static GeoPoint3 P3(GeoPoint2 point, double z) => new GeoPoint3(point.X, point.Y, z);

        /// <summary>
        /// The world Z of a point answer: the snapped object's world Z at <see cref="CadInput.Point"/> when snapped to an
        /// object of the current space with <c>OSNAPZ = 0</c>, or <see cref="DrawingElevation"/> otherwise.
        /// </summary>
        private static double PointElevation(CadCommandContext c, CadInput input)
        {
            if (
                input?.Snap == null
                || string.IsNullOrEmpty(input.Snap.Handle)
                || input.Snap.ViewportHandle != null
                || c.Remembered("osnapz", 0.0) != 0.0
            )
            {
                return DrawingElevation(c);
            }

            if (input.Snap.ExplicitZ.HasValue)
            {
                return input.Snap.ExplicitZ.Value;
            }

            DxfEntity entity = c.Document.FindEntity(input.Snap.Handle);
            return entity != null && TryEntityZAt(entity, input.Point, out double z) ? z : DrawingElevation(c);
        }

        /// <summary><see cref="PointElevation(CadCommandContext, CadInput)"/> for <c>c.Input</c>.</summary>
        private static double PointElevation(CadCommandContext c) => PointElevation(c, c.Input);

        /// <summary><c>c.Input.Point</c> in world 3D at <see cref="PointElevation(CadCommandContext)"/>.</summary>
        private static GeoPoint3 InputPoint3(CadCommandContext c) => P3(c.Input.Point, PointElevation(c));

        /// <summary>The world Z of <paramref name="entity"/> at the plan point <paramref name="at"/>, for object-snapped points.</summary>
        internal static bool TryEntityZAt(DxfEntity entity, GeoPoint2 at, out double z)
        {
            switch (entity)
            {
                case DxfLine line:
                {
                    GeoVector2 span = P2(line.EndPoint) - P2(line.StartPoint);
                    double len2 = span.X * span.X + span.Y * span.Y;

                    if (len2 > 1E-18)
                    {
                        double t = ((at.X - line.StartPoint.X) * span.X + (at.Y - line.StartPoint.Y) * span.Y) / len2;
                        z = line.StartPoint.Z + t * (line.EndPoint.Z - line.StartPoint.Z);
                        return true;
                    }

                    z = line.StartPoint.Z;
                    return true;
                }
                case DxfArc arc:
                    z = arc.Center.Z;
                    return true;
                case DxfCircle circle:
                    z = circle.Center.Z;
                    return true;
                case DxfEllipse ellipse:
                    z = ellipse.Center.Z;
                    return true;
                case DxfPolyline polyline:
                    z = polyline.NumberOfVertices > 0 ? polyline.GetPoint3dAt(0).Z : polyline.Elevation;
                    return true;
                case DxfPolyline2d heavy:
                    z = heavy.Normal.Z < 0.0 ? -heavy.Elevation : heavy.Elevation;
                    return true;
                case DxfPolyline3d poly3d:
                {
                    GeoPoint3? first = null;
                    GeoPoint3? prev = null;
                    double bestDist2 = double.PositiveInfinity;
                    double bestZ = 0.0;

                    void ConsiderSegment(GeoPoint3 a, GeoPoint3 b)
                    {
                        double dx = b.X - a.X;
                        double dy = b.Y - a.Y;
                        double l2 = dx * dx + dy * dy;

                        if (l2 > 1E-18)
                        {
                            double t = Math.Max(0.0, Math.Min(1.0, ((at.X - a.X) * dx + (at.Y - a.Y) * dy) / l2));
                            double px = a.X + t * dx - at.X;
                            double py = a.Y + t * dy - at.Y;
                            double sd2 = px * px + py * py;

                            if (sd2 < bestDist2)
                            {
                                bestDist2 = sd2;
                                bestZ = a.Z + t * (b.Z - a.Z);
                            }
                        }
                    }

                    foreach (DxfPolylineVertex3d vertex in poly3d)
                    {
                        GeoPoint3 cur = vertex.Position;
                        double d2 = (cur.X - at.X) * (cur.X - at.X) + (cur.Y - at.Y) * (cur.Y - at.Y);

                        if (d2 < bestDist2)
                        {
                            bestDist2 = d2;
                            bestZ = cur.Z;
                        }

                        if (prev.HasValue)
                        {
                            ConsiderSegment(prev.Value, cur);
                        }
                        else
                        {
                            first = cur;
                        }

                        prev = cur;
                    }

                    if (poly3d.Closed && first.HasValue && prev.HasValue)
                    {
                        ConsiderSegment(prev.Value, first.Value);
                    }

                    if (!double.IsPositiveInfinity(bestDist2))
                    {
                        z = bestZ;
                        return true;
                    }

                    break;
                }
                case DxfDBPoint pt:
                    z = pt.Position.Z;
                    return true;
                case DxfRay ray:
                {
                    double len2 = ray.UnitDir.X * ray.UnitDir.X + ray.UnitDir.Y * ray.UnitDir.Y;
                    double t =
                        len2 > 1E-18
                            ? ((at.X - ray.BasePoint.X) * ray.UnitDir.X + (at.Y - ray.BasePoint.Y) * ray.UnitDir.Y)
                                / len2
                            : 0.0;
                    z = ray.BasePoint.Z + t * ray.UnitDir.Z;
                    return true;
                }
                case DxfXline xline:
                {
                    double len2 = xline.UnitDir.X * xline.UnitDir.X + xline.UnitDir.Y * xline.UnitDir.Y;
                    double t =
                        len2 > 1E-18
                            ? (
                                (at.X - xline.BasePoint.X) * xline.UnitDir.X
                                + (at.Y - xline.BasePoint.Y) * xline.UnitDir.Y
                            ) / len2
                            : 0.0;
                    z = xline.BasePoint.Z + t * xline.UnitDir.Z;
                    return true;
                }
                case DxfSpline spline:
                    return TrySplineZAt(spline, at, out z);
                case DxfDBText text:
                    z = text.Position.Z;
                    return true;
                case DxfMText mtext:
                    z = mtext.Location.Z;
                    return true;
                case DxfBlockReference block:
                    if (TryBlockSubEntityZAt(block, at, out z))
                    {
                        return true;
                    }

                    z = block.Position.Z;
                    return true;
                case DxfSolid solid:
                    z = solid.GetPointAt(0).Z;
                    return true;
                case DxfLeader leader when leader.NumVertices > 0:
                    z = leader.VertexAt(0).Z;
                    return true;
                case DxfHatch hatch:
                    z = hatch.Normal.Z < 0.0 ? -hatch.Elevation : hatch.Elevation;
                    return true;
                case DxfWipeout wipeout:
                    wipeout.GetOrientation(out GeoPoint3 origin, out _, out _);
                    z = origin.Z;
                    return true;
                case DxfTolerance tolerance:
                    z = tolerance.Location.Z;
                    return true;
                case DxfDimension dim:
                    z = dim.TextPosition.Z;
                    return true;
            }

            z = 0.0;
            return false;
        }

        /// <summary>
        /// Collects all world Z elevations of <paramref name="entity"/> passing within <paramref name="tolerance"/> of
        /// <paramref name="at"/> in 2D XY, walking transformed sub-entities inside a <see cref="DxfBlockReference"/>.
        /// </summary>
        internal static bool TryEntityZsAt(DxfEntity entity, GeoPoint2 at, double tolerance, List<double> zs)
        {
            if (entity is DxfBlockReference block)
            {
                CollectBlockSubEntityZsAt(block, block.BlockTransform, at, tolerance, 0, zs);
                return zs.Count > 0;
            }

            if (TryEntityZAt(entity, at, out double z))
            {
                zs.Add(z);
                return true;
            }

            return false;
        }

        private static bool TryBlockSubEntityZAt(DxfBlockReference block, GeoPoint2 at, out double z)
        {
            double bestDist = 1E-3;
            double bestZ = 0.0;
            bool found = false;
            FindClosestBlockSubEntityZ(block, block.BlockTransform, at, 0, ref bestDist, ref bestZ, ref found);
            z = bestZ;
            return found;
        }

        private static void CollectBlockSubEntityZsAt(
            DxfBlockReference reference,
            GeoTransform3 placing,
            GeoPoint2 at,
            double tolerance,
            int depth,
            List<double> zs
        )
        {
            if (depth > 16 || reference == null)
            {
                return;
            }

            DxfBlockTableRecord record = reference.BlockTableRecord;

            if (record == null)
            {
                return;
            }

            foreach (DxfEntity inside in record)
            {
                if (inside == null || inside.IsErased || !inside.Visible)
                {
                    continue;
                }

                if (!BlockChildNear(inside, placing, at, tolerance))
                {
                    continue;
                }

                if (inside is DxfBlockReference nested)
                {
                    CollectBlockSubEntityZsAt(
                        nested,
                        placing.Multiply(nested.BlockTransform),
                        at,
                        tolerance,
                        depth + 1,
                        zs
                    );
                    continue;
                }

                DxfEntity copy = TryTransformedCopy(inside, placing);

                if (copy == null)
                {
                    continue;
                }

                if (Distance2DToEntity(copy, at) <= tolerance && TryEntityZAt(copy, at, out double childZ))
                {
                    zs.Add(childZ);
                }
            }
        }

        private static void FindClosestBlockSubEntityZ(
            DxfBlockReference reference,
            GeoTransform3 placing,
            GeoPoint2 at,
            int depth,
            ref double bestDist,
            ref double bestZ,
            ref bool found
        )
        {
            if (depth > 16 || reference == null)
            {
                return;
            }

            DxfBlockTableRecord record = reference.BlockTableRecord;

            if (record == null)
            {
                return;
            }

            foreach (DxfEntity inside in record)
            {
                if (inside == null || inside.IsErased || !inside.Visible)
                {
                    continue;
                }

                if (!BlockChildNear(inside, placing, at, bestDist))
                {
                    continue;
                }

                if (inside is DxfBlockReference nested)
                {
                    FindClosestBlockSubEntityZ(
                        nested,
                        placing.Multiply(nested.BlockTransform),
                        at,
                        depth + 1,
                        ref bestDist,
                        ref bestZ,
                        ref found
                    );
                    continue;
                }

                DxfEntity copy = TryTransformedCopy(inside, placing);

                if (copy == null)
                {
                    continue;
                }

                double d = Distance2DToEntity(copy, at);

                if (d <= bestDist && TryEntityZAt(copy, at, out double childZ))
                {
                    bestDist = d;
                    bestZ = childZ;
                    found = true;
                }
            }
        }

        private static bool BlockChildNear(DxfEntity inside, GeoTransform3 placing, GeoPoint2 at, double margin)
        {
            try
            {
                GeoAabb3 box = inside is DxfBlockReference nested
                    ? nested.GeometryExtentsBestFit(placing)
                    : placing.Transform(inside.GeometricExtents);
                return !box.IsEmpty
                    && at.X >= box.Min.X - margin
                    && at.X <= box.Max.X + margin
                    && at.Y >= box.Min.Y - margin
                    && at.Y <= box.Max.Y + margin;
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is NotSupportedException
                )
            {
                return false;
            }
        }

        private static DxfEntity TryTransformedCopy(DxfEntity entity, GeoTransform3 placing)
        {
            try
            {
                return entity.GetTransformedCopy(placing);
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is NotSupportedException
                )
            {
                return null;
            }
        }

        private static double Distance2DToEntity(DxfEntity entity, GeoPoint2 at)
        {
            switch (entity)
            {
                case DxfLine line:
                    return Distance2DToSegment(
                        at,
                        new GeoPoint2(line.StartPoint.X, line.StartPoint.Y),
                        new GeoPoint2(line.EndPoint.X, line.EndPoint.Y)
                    );
                case DxfCircle circle:
                {
                    double dx = at.X - circle.Center.X;
                    double dy = at.Y - circle.Center.Y;
                    return Math.Abs(Math.Sqrt(dx * dx + dy * dy) - circle.Radius);
                }
                case DxfArc arc:
                {
                    double dx = at.X - arc.Center.X;
                    double dy = at.Y - arc.Center.Y;
                    return Math.Abs(Math.Sqrt(dx * dx + dy * dy) - arc.Radius);
                }
                case DxfDBPoint pt:
                {
                    double dx = at.X - pt.Position.X;
                    double dy = at.Y - pt.Position.Y;
                    return Math.Sqrt(dx * dx + dy * dy);
                }
                case DxfPolyline pline when pline.NumberOfVertices > 0:
                {
                    double best = double.PositiveInfinity;
                    int n = pline.NumberOfVertices;
                    int segs = pline.Closed ? n : n - 1;

                    for (int i = 0; i < segs; i++)
                    {
                        GeoPoint3 p0 = pline.GetPoint3dAt(i);
                        GeoPoint3 p1 = pline.GetPoint3dAt((i + 1) % n);
                        double d = Distance2DToSegment(at, new GeoPoint2(p0.X, p0.Y), new GeoPoint2(p1.X, p1.Y));

                        if (d < best)
                        {
                            best = d;
                        }
                    }

                    return best;
                }
                default:
                    return 0.0;
            }
        }

        private static double Distance2DToSegment(GeoPoint2 p, GeoPoint2 a, GeoPoint2 b)
        {
            double vx = b.X - a.X;
            double vy = b.Y - a.Y;
            double len2 = vx * vx + vy * vy;

            if (len2 <= 1E-18)
            {
                double dx0 = p.X - a.X;
                double dy0 = p.Y - a.Y;
                return Math.Sqrt(dx0 * dx0 + dy0 * dy0);
            }

            double t = ((p.X - a.X) * vx + (p.Y - a.Y) * vy) / len2;
            t = Math.Max(0.0, Math.Min(1.0, t));
            double dx = p.X - (a.X + t * vx);
            double dy = p.Y - (a.Y + t * vy);
            return Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>
        /// The world Z of a 3D spline at the parameter whose plan projection is closest to <paramref name="at"/>:
        /// projecting the control points to <c>Z = 0</c> preserves the NURBS basis functions and knot domain, so
        /// <see cref="DxfNurbs.Closest"/> finds the exact 2D closest parameter above <paramref name="at"/> rather than the
        /// 3D closest point to <c>(at.X, at.Y, 0)</c>.
        /// </summary>
        private static bool TrySplineZAt(DxfSpline spline, GeoPoint2 at, out double z)
        {
            z = 0.0;

            if (spline.IsNull)
            {
                return false;
            }

            try
            {
                DxfNurbsData data = spline.NurbsData;
                IReadOnlyList<GeoPoint3> points = data.GetControlPoints();
                IReadOnlyList<double> knots = data.GetKnots();
                IReadOnlyList<double> weights = data.Rational ? data.GetWeights() : null;

                if (
                    data.Degree >= 1
                    && points.Count >= data.Degree + 1
                    && knots.Count == points.Count + data.Degree + 1
                    && (weights == null || weights.Count == points.Count)
                )
                {
                    var flat = new GeoPoint3[points.Count];

                    for (int i = 0; i < points.Count; i++)
                    {
                        GeoPoint3 p = points[i];
                        flat[i] = new GeoPoint3(p.X, p.Y, 0.0);
                    }

                    var plan = new DxfNurbs(data.Degree, knots, flat, weights);
                    double u = plan.Closest(P3(at), out _);
                    z = new DxfNurbs(data.Degree, knots, points, weights).PointAt(u).Z;
                    return true;
                }
            }
            catch (Exception e) when (e is InvalidOperationException || e is ArgumentException)
            {
                // Fall back to 3D closest point on malformed spline data.
            }

            try
            {
                z = spline.GetClosestPointTo(P3(at), false).Z;
                return true;
            }
            catch (Exception e)
                when (e is InvalidOperationException || e is ArgumentException || e is NotSupportedException)
            {
                return false;
            }
        }

        /// <summary>
        /// The world Z of a circle made by CIRCLE Ttr or 3P, matching AutoCAD 2021: the common elevation of the touched
        /// objects when the first pick is a flat tangent object and every touched object lies at that same elevation
        /// (within the session's point tolerance), the first point's elevation when 3P starts with a plain/snapped point,
        /// or <see cref="DrawingElevation"/> otherwise (including when touched objects differ in elevation).
        /// </summary>
        private static double CircleElevation(CadCommandContext c, List<Touch> touches)
        {
            double fallback = DrawingElevation(c);

            if (touches.Count == 0)
            {
                return fallback;
            }

            if (!touches[0].IsObject)
            {
                return touches[0].PointZ;
            }

            if (!touches[0].Elevation.HasValue)
            {
                return fallback;
            }

            double z = touches[0].Elevation.Value;
            double equal = c.Session.Tolerance.EqualPoint;

            for (int i = 1; i < touches.Count; i++)
            {
                if (touches[i].IsObject)
                {
                    if (!touches[i].Elevation.HasValue || Math.Abs(touches[i].Elevation.Value - z) > equal)
                    {
                        return fallback;
                    }
                }
            }

            return z;
        }

        /// <summary>One thing a circle of CIRCLE passes through or touches: the point picked, and the line, arc or circle picked where it touches one.</summary>
        private sealed class Touch
        {
            private readonly bool _line;
            private readonly GeoPoint2 _origin;
            private readonly GeoVector2 _way;
            private readonly double _radius;

            public Touch(string asked, GeoPoint2 pick, DxfEntity entity, double pointZ)
            {
                Asked = asked;
                Pick = pick;
                PointZ = pointZ;

                if (entity == null)
                {
                    _origin = pick;
                    return;
                }

                Shape = Shape.Of(entity);
                IsObject = true;

                if (Flat(entity))
                {
                    Elevation = Height(entity);
                }

                if (entity is DxfLine line)
                {
                    _line = true;
                    _origin = P2(line.StartPoint);
                    GeoVector2 way = P2(line.EndPoint) - _origin;
                    _way = way / way.Length;
                }
                else
                {
                    _origin = P2(entity is DxfArc arc ? arc.Center : ((DxfCircle)entity).Center);
                    _radius = entity is DxfArc round ? round.Radius : ((DxfCircle)entity).Radius;
                }
            }

            /// <summary>The prompt it answered.</summary>
            public string Asked { get; }

            /// <summary>The point picked.</summary>
            public GeoPoint2 Pick { get; }

            /// <summary>The shape touched, as FILLET reads it; null for a point.</summary>
            public Shape Shape { get; }

            /// <summary>Whether it is an object touched rather than a point passed through.</summary>
            public bool IsObject { get; }

            /// <summary>The world Z of the flat object touched; null for a plain point or a non-flat line.</summary>
            public double? Elevation { get; }

            /// <summary>The world Z of the point pick (snapped object Z or construction plane Z).</summary>
            public double PointZ { get; }

            /// <summary>
            /// The condition of touching and its slopes by x, y and r: a point at the radius from the centre; a line at the radius
            /// on the side given; a circle the radius further out or, the side below nought, the radius in.
            /// </summary>
            public void Condition(
                double x,
                double y,
                double r,
                double side,
                out double f,
                out double fx,
                out double fy,
                out double fr
            )
            {
                if (_line)
                {
                    // The distance of the centre across the line, left of it above nought.
                    double across = -_way.Y * (x - _origin.X) + _way.X * (y - _origin.Y);
                    f = across - side * r;
                    fx = -_way.Y;
                    fy = _way.X;
                    fr = -side;
                    return;
                }

                double ex = x - _origin.X;
                double ey = y - _origin.Y;
                double reach = IsObject ? _radius + side * r : r;
                f = ex * ex + ey * ey - reach * reach;
                fx = 2.0 * ex;
                fy = 2.0 * ey;
                fr = IsObject ? -2.0 * reach * side : -2.0 * r;
            }

            /// <summary>The point the circle of a centre and radius touches it at, or the point itself.</summary>
            public GeoPoint2 Foot(GeoPoint2 center, double r)
            {
                if (!IsObject)
                {
                    return _origin;
                }

                if (_line)
                {
                    return _origin + _way * Dot(center - _origin, _way);
                }

                GeoVector2 outward = center - _origin;
                double length = outward.Length;
                return length <= 0.0 ? _origin : _origin + outward * (_radius / length);
            }

            /// <summary>Whether the circle touches it within the tolerance: at the radius from a line, the circles' centres the sum or difference of the radii apart.</summary>
            public bool Touches(GeoPoint2 center, double r, Tolerance tolerance)
            {
                if (!IsObject)
                {
                    return Math.Abs((center - _origin).Length - r) <= tolerance.EqualPoint;
                }

                if (_line)
                {
                    return Math.Abs(Math.Abs(-_way.Y * (center.X - _origin.X) + _way.X * (center.Y - _origin.Y)) - r)
                        <= tolerance.EqualPoint;
                }

                double apart = (center - _origin).Length;
                return Math.Abs(apart - (_radius + r)) <= tolerance.EqualPoint
                    || Math.Abs(apart - Math.Abs(_radius - r)) <= tolerance.EqualPoint;
            }
        }
    }
}
