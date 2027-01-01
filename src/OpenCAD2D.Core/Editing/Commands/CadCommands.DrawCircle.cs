using System;
using System.Collections.Generic;
using System.Linq;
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
            bool prefixed = false;

            while (true)
            {
                CadPrompt asked =
                    prefixed ? CadPrompt.ForPoint(CadTexts.Get("cmd.draw-circle.to"), basePoint)
                    : tangentOnly
                        ? CadPrompt
                            .ForPoint(message, basePoint, null, null, true)
                            .Refusing(CadTexts.Get("error.draw-circle.requires-a-tan-object-snap-and"))
                    : CadPrompt.ForPoint(message, basePoint, null, null, true);

                if (tangent)
                {
                    asked.Touching();
                }

                // The circle the point at the cursor would give, or the object under it where a tangent is asked.
                if (preview != null)
                {
                    bool touching = tangent;
                    asked.Previewing(CadPreview.MakingOne(c, input =>
                        {
                            DxfEntity under = touching ? TouchedAt(c, input.Point, (CadDeferredSnap)null) : null;
                            return touching && under == null
                                ? null
                                : preview(new Touch(message, input.Point, under, PointElevation(c, input)));
                        }));
                }

                // CIRCLE 3P's points: TAN or PER clicked or typed after an override takes the object.
                if (!tangentOnly)
                {
                    asked.WithDeferredSnap(true);
                }

                // The last point as it is before this answer takes its place.
                GeoPoint2 lastBefore = c.Session.CurveFrom;
                yield return asked;

                if (c.Input.Kind == CadInputKind.Text && !prefixed)
                {
                    string typed = c.Input.Text.Trim();

                    if (
                        string.Equals(typed, "_tan", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(typed, "tan", StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        tangent = true;
                        prefixed = true;
                        continue;
                    }

                    c.Write(
                        tangentOnly
                            ? CadTexts.Get("cmd.draw-circle.requires-a-tan-object-snap-and")
                            : CadTexts.Get("cmd.common.invalid-point")
                    );
                    continue;
                }

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 pick = c.Input.Point;
                bool square = false;

                if (c.Input.Snap?.DeferredSnap is CadDeferredSnap taken)
                {
                    // The object lies under the point the snap gave; the pick chooses among the circles.
                    DxfEntity under = TouchedAt(c, pick, taken);
                    square = taken.Kind == CadSnapKind.Perpendicular;

                    // AutoCAD 2021 takes PER on a line only: its circle has its centre on the line.
                    if (under == null || (square && !(under is DxfLine)))
                    {
                        c.Write(
                            square
                                ? CadTexts.Get("cmd.draw-circle.no-perpendicular-found-for-specified-point")
                                : CadTexts.Get("cmd.draw-circle.no-tangent-found-for-specified-point")
                        );
                        continue;
                    }

                    touches.Add(new Touch(message, taken.Pick, under, DrawingElevation(c), square));
                    yield break;
                }

                // TAN on an ellipse or a spline has given its point, measured from the last point: it is a point of the circle.
                if (!tangent || (!tangentOnly && c.Input.Snap?.FromLastPoint == true))
                {
                    touches.Add(new Touch(message, pick, null, PointElevation(c)));
                    yield break;
                }

                DxfEntity touched = TouchedAt(c, pick, (CadDeferredSnap)null);

                // TAN typed on an ellipse or a spline gives a point of it, measured from the last point, to CIRCLE 3P.
                if (touched == null && !tangentOnly && TangentOfCurve(c, pick, lastBefore) is GeoPoint2 on)
                {
                    c.Session.SetLastPoint(P3(on, DrawingElevation(c)));
                    touches.Add(new Touch(message, on, null, DrawingElevation(c)));
                    yield break;
                }

                if (touched == null)
                {
                    c.Write(CadTexts.Get("cmd.draw-circle.requires-a-tan-object-snap-and"));
                    tangent = tangentOnly;
                    prefixed = false;
                    continue;
                }

                touches.Add(new Touch(message, pick, touched, DrawingElevation(c)));
                yield break;
            }
        }

        /// <summary>
        /// <see cref="TouchedAt(CadCommandContext, GeoPoint2, string)"/> on the sheet, or, where nothing of it is there, in
        /// model space a viewport shows, the line, arc or circle taken to the sheet. With <paramref name="taken"/>, of the
        /// object TAN or PER has taken alone.
        /// </summary>
        private static DxfEntity TouchedAt(CadCommandContext c, GeoPoint2 at, CadDeferredSnap taken)
        {
            DxfEntity own = taken?.ViewportHandle == null ? TouchedAt(c, at, taken?.Handle) : null;

            if (own != null)
            {
                return own;
            }

            foreach (CadViewportSnap.Shown shown in CadViewportSnap.ShownAt(c.Document, at, c.Session.PickAperture))
            {
                if (taken?.ViewportHandle != null && taken.ViewportHandle != shown.Viewport.Handle)
                {
                    continue;
                }

                DxfEntity seen = TouchedAmong(c, shown.Handles, shown.At, taken?.Handle);

                if (seen != null)
                {
                    return OnSheet(seen, shown.Viewport);
                }
            }

            return null;
        }

        // The tangent point, from a point, of the ellipse or spline under the pick, on the sheet or else seen through a
        // viewport; null for none.
        private static GeoPoint2? TangentOfCurve(CadCommandContext c, GeoPoint2 pick, GeoPoint2 from)
        {
            IEnumerable<(string Handle, string Viewport)> under = c
                .Document.GetPickIndex(c.Space)
                .Pick(pick.X, pick.Y, c.Session.PickAperture)
                .Select(handle => (handle, (string)null))
                .Concat(
                    CadViewportSnap
                        .ShownAt(c.Document, pick, c.Session.PickAperture)
                        .SelectMany(shown => shown.Handles.Select(handle => (handle, shown.Viewport.Handle)))
                );

            foreach ((string handle, string viewport) in under)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (
                    (entity is DxfEllipse || entity is DxfSpline)
                    && CadCalcSnap.SnapDeferred(c.Session, CadSnapKind.Tangent, handle, viewport, pick, from)
                        is GeoPoint2 on
                )
                {
                    return on;
                }
            }

            return null;
        }

        // A line, arc or circle of model space as a viewport shows it, to be touched: not one of the drawing.
        private static DxfEntity OnSheet(DxfEntity entity, DxfViewport viewport)
        {
            GeoPoint2 To(GeoPoint2 model) => CadViewports.ToPaper(viewport, model);
            double scale = viewport.Height / viewport.ViewHeight;

            if (entity is DxfLine line)
            {
                return new DxfLine(P3(To(P2(line.StartPoint)), 0.0), P3(To(P2(line.EndPoint)), 0.0));
            }

            if (entity is DxfCircle circle)
            {
                return new DxfCircle(P3(To(P2(circle.Center)), 0.0), Up, circle.Radius * scale);
            }

            var arc = (DxfArc)entity;
            GeoPoint2 middle = P2(arc.Center);
            GeoPoint2 center = To(middle);
            bool down = arc.Normal.Z < 0.0;

            // The angle the sheet shows an end of the arc at.
            double Shown(double angle)
            {
                GeoPoint2 on = To(middle + new GeoVector2(Math.Cos(angle), Math.Sin(angle)) * arc.Radius);
                return Math.Atan2(on.Y - center.Y, on.X - center.X);
            }

            return new DxfArc(
                P3(center, 0.0),
                arc.Radius * scale,
                Shown(down ? Math.PI - arc.EndAngle : arc.StartAngle),
                Shown(down ? Math.PI - arc.StartAngle : arc.EndAngle)
            );
        }

        /// <summary>
        /// The line, arc or circle of the plan nearest a point within the pick aperture; null where there is none. The side of a
        /// polyline of the plan is its side nearest the point (<see cref="SideAt"/>: a RECTANG's four sides are four lines).
        /// With <paramref name="only"/>, of the object of that handle alone, one TAN or PER has already taken.
        /// </summary>
        private static DxfEntity TouchedAt(CadCommandContext c, GeoPoint2 at, string only) =>
            TouchedAmong(c, c.Document.GetPickIndex(c.Space).Pick(at.X, at.Y, c.Session.PickAperture), at, only);

        // TouchedAt among the objects of these handles.
        private static DxfEntity TouchedAmong(
            CadCommandContext c,
            IEnumerable<string> handles,
            GeoPoint2 at,
            string only
        )
        {
            foreach (string handle in handles)
            {
                if (only != null && !string.Equals(handle, only, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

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
        /// The least difference, in squared millimetres, between the scores of two circles (the sum of the squared distances of their
        /// points of touching from the picks) for one to be nearer the picks than the other; scores closer than this tie, as those
        /// of circles that mirror one another do to rounding. Shared by <c>CIRCLE</c> 3P and Ttr.
        /// </summary>
        private const double TouchScoreSlack = 1E-9;

        /// <summary>
        /// The circle through the points and touching the objects of three given, at least one an object: of the circles each
        /// way of touching gives (outside or inside a circle, either side of a line), found by Newton's method from the middle of
        /// the picks, the one whose points of touching lie the least squared distance from the picks in all (as AutoCAD 2021
        /// takes it), ties to the least centre X, then Y, then radius.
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
                        score += (touch.Foot(at, r) - touch.Pick).LengthSquared;
                    }

                    bool better =
                        score < best - TouchScoreSlack
                        || (
                            Math.Abs(score - best) <= TouchScoreSlack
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
        internal static double DrawingElevation(CadCommandSession session) =>
            session.Ucs.Origin.Z
            + (
                session.Document.WorkingSpace.IsModel
                    ? session.Document.Database.Elevation
                    : session.Document.Database.Pelevation
            );

        /// <summary><see cref="DrawingElevation(CadCommandSession)"/> for <c>c.Session</c>.</summary>
        private static double DrawingElevation(CadCommandContext c) => DrawingElevation(c.Session);

        /// <summary>A point of the plan in space, at the world elevation <paramref name="z"/>.</summary>
        private static GeoPoint3 P3(GeoPoint2 point, double z) => new GeoPoint3(point.X, point.Y, z);

        /// <summary>
        /// The world Z of a point answer: the snapped object's world Z at <see cref="CadInput.Point"/> when snapped to an
        /// object of the current space with <c>OSNAPZ = 0</c>, or <see cref="DrawingElevation(CadCommandSession)"/> otherwise.
        /// </summary>
        internal static double PointElevation(CadCommandSession session, CadInput input)
        {
            if (input?.TypedZ != null)
            {
                return input.TypedZ.Value;
            }

            if (
                input?.Snap == null
                || string.IsNullOrEmpty(input.Snap.Handle)
                || input.Snap.ViewportHandle != null
                || Kept(session, "osnapz", 0.0) != 0.0
            )
            {
                return DrawingElevation(session);
            }

            if (input.Snap.ExplicitZ.HasValue)
            {
                return input.Snap.ExplicitZ.Value;
            }

            DxfEntity entity = session.Document.FindEntity(input.Snap.Handle);
            DisplayList2 list = session.Document.GetPickIndex(session.Document.WorkingSpace).List;
            bool preferOrigin = input.Snap.Kind == CadSnapKind.Insertion;
            return entity != null && TryEntityZAt(entity, input.Point, out double z, list, preferOrigin)
                ? z
                : DrawingElevation(session);
        }

        /// <summary><see cref="PointElevation(CadCommandSession, CadInput)"/> for <c>c.Session</c>.</summary>
        private static double PointElevation(CadCommandContext c, CadInput input) => PointElevation(c.Session, input);

        /// <summary><see cref="PointElevation(CadCommandContext, CadInput)"/> for <c>c.Input</c>.</summary>
        private static double PointElevation(CadCommandContext c) => PointElevation(c.Session, c.Input);

        /// <summary><paramref name="input"/>'s point in world 3D at <see cref="PointElevation(CadCommandContext, CadInput)"/>.</summary>
        internal static GeoPoint3 InputPoint3(CadCommandContext c, CadInput input) =>
            P3(input.Point, PointElevation(c.Session, input));

        /// <summary><c>c.Input.Point</c> in world 3D at <see cref="PointElevation(CadCommandContext)"/>.</summary>
        internal static GeoPoint3 InputPoint3(CadCommandContext c) => InputPoint3(c, c.Input);

        /// <summary>The world Z of <paramref name="entity"/> at the plan point <paramref name="at"/>, for object-snapped points.</summary>
        internal static bool TryEntityZAt(
            DxfEntity entity,
            GeoPoint2 at,
            out double z,
            DisplayList2 list = null,
            bool preferBlockOrigin = false
        )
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
                    z = PlaneZAt(arc.Center, arc.Normal, at);
                    return true;
                case DxfCircle circle:
                    z = PlaneZAt(circle.Center, circle.Normal, at);
                    return true;
                case DxfEllipse ellipse:
                    z = PlaneZAt(ellipse.Center, ellipse.Normal, at);
                    return true;
                case DxfPolyline polyline:
                    z =
                        polyline.NumberOfVertices > 0
                            ? PlaneZAt(polyline.GetPoint3dAt(0), polyline.Normal, at)
                            : polyline.Elevation;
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
                case DxfHelix helix:
                    // The centre of the base, which CEN gives, lies on no point of the curve.
                    GeoPoint3 centre = helix.AxisBasePoint;

                    if ((P2(centre) - at).Length <= Tolerance.Default.EqualPoint)
                    {
                        z = centre.Z;
                        return true;
                    }

                    return TrySplineZAt(helix.Spline, at, out z);
                case DxfDBText text:
                    z = text.Position.Z;
                    return true;
                case DxfMText mtext:
                    z = mtext.Location.Z;
                    return true;
                case DxfBlockReference block:
                    if (!preferBlockOrigin && TryBlockSubEntityZAt(list, block, at, out z))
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

        // The height, above a point of the plan, of the plane through a point with a normal: the point's own height where
        // the plane is level, or stands upright and has no height of its own there.
        private static double PlaneZAt(GeoPoint3 through, GeoVector3 normal, GeoPoint2 at) =>
            (Math.Abs(normal.X) <= 1E-9 && Math.Abs(normal.Y) <= 1E-9) || Math.Abs(normal.Z) <= 1E-9
                ? through.Z
                : through.Z - (normal.X * (at.X - through.X) + normal.Y * (at.Y - through.Y)) / normal.Z;

        private sealed class BlockZEntry
        {
            public readonly double MinX;
            public readonly double MinY;
            public readonly double MaxX;
            public readonly double MaxY;
            public readonly DxfEntity Copy;

            public BlockZEntry(double minX, double minY, double maxX, double maxY, DxfEntity copy)
            {
                MinX = minX;
                MinY = minY;
                MaxX = maxX;
                MaxY = maxY;
                Copy = copy;
            }
        }

        private sealed class BlockZInfo
        {
            public readonly bool IsUniform;
            public readonly double UniformZ;
            public readonly BlockZEntry[] Entries;

            // The boxes of Entries side by side, four numbers each (MinX, MinY, MaxX, MaxY): a walk of thousands of entries
            // that nearly all miss reads one run of memory, not an object each.
            public readonly double[] Boxes;

            public BlockZInfo(double uniformZ)
            {
                IsUniform = true;
                UniformZ = uniformZ;
                Entries = Array.Empty<BlockZEntry>();
                Boxes = Array.Empty<double>();
            }

            public BlockZInfo(BlockZEntry[] entries)
            {
                IsUniform = false;
                Entries = entries;
                Boxes = new double[entries.Length * 4];

                for (int i = 0; i < entries.Length; i++)
                {
                    Boxes[4 * i] = entries[i].MinX;
                    Boxes[4 * i + 1] = entries[i].MinY;
                    Boxes[4 * i + 2] = entries[i].MaxX;
                    Boxes[4 * i + 3] = entries[i].MaxY;
                }
            }
        }

        /// <summary>
        /// Collects all world Z elevations of <paramref name="entity"/> passing within <paramref name="tolerance"/> of
        /// <paramref name="at"/> in 2D XY, using the cached <see cref="BlockZInfo"/> on <paramref name="list"/> for
        /// <see cref="DxfBlockReference"/>s.
        /// </summary>
        internal static bool TryEntityZsAt(
            DisplayList2 list,
            DxfEntity entity,
            GeoPoint2 at,
            double tolerance,
            List<double> zs
        )
        {
            if (entity is DxfBlockReference block)
            {
                BlockZInfo info = GetOrBuildBlockZInfo(list, block);

                if (info.IsUniform)
                {
                    zs.Add(info.UniformZ);
                    return true;
                }

                BlockZEntry[] entries = info.Entries;
                double[] boxes = info.Boxes;

                for (int i = 0; i < entries.Length; i++)
                {
                    if (
                        at.X < boxes[4 * i] - tolerance
                        || at.X > boxes[4 * i + 2] + tolerance
                        || at.Y < boxes[4 * i + 1] - tolerance
                        || at.Y > boxes[4 * i + 3] + tolerance
                    )
                    {
                        continue;
                    }

                    BlockZEntry e = entries[i];

                    if (Distance2DToEntity(e.Copy, at) <= tolerance && TryEntityZAt(e.Copy, at, out double childZ))
                    {
                        zs.Add(childZ);
                    }
                }

                return zs.Count > 0;
            }

            if (TryEntityZAt(entity, at, out double z, list))
            {
                zs.Add(z);
                return true;
            }

            return false;
        }

        private static bool TryBlockSubEntityZAt(DisplayList2 list, DxfBlockReference block, GeoPoint2 at, out double z)
        {
            BlockZInfo info = GetOrBuildBlockZInfo(list, block);

            if (info.IsUniform)
            {
                z = info.UniformZ;
                return true;
            }

            double bestDist = 1E-3;
            double bestZ = 0.0;
            bool found = false;
            BlockZEntry[] entries = info.Entries;
            double[] boxes = info.Boxes;

            for (int i = 0; i < entries.Length; i++)
            {
                if (
                    at.X < boxes[4 * i] - bestDist
                    || at.X > boxes[4 * i + 2] + bestDist
                    || at.Y < boxes[4 * i + 1] - bestDist
                    || at.Y > boxes[4 * i + 3] + bestDist
                )
                {
                    continue;
                }

                BlockZEntry e = entries[i];
                double d = Distance2DToEntity(e.Copy, at);

                if (d <= bestDist && TryEntityZAt(e.Copy, at, out double childZ))
                {
                    bestDist = d;
                    bestZ = childZ;
                    found = true;
                }
            }

            z = bestZ;
            return found;
        }

        private static BlockZInfo GetOrBuildBlockZInfo(DisplayList2 list, DxfBlockReference block)
        {
            string key = block.Handle;

            if (list != null && !string.IsNullOrEmpty(key))
            {
                if (list.BlockZCache != null && list.BlockZCache.TryGetValue(key, out object cached))
                {
                    return (BlockZInfo)cached;
                }
            }

            BlockZInfo built = BuildBlockZInfo(block);

            if (list != null && !string.IsNullOrEmpty(key))
            {
                if (list.BlockZCache == null)
                {
                    list.BlockZCache = new Dictionary<string, object>(StringComparer.Ordinal);
                }

                list.BlockZCache[key] = built;
            }

            return built;
        }

        private static BlockZInfo BuildBlockZInfo(DxfBlockReference block)
        {
            bool hasZ = false;
            double uniformZ = 0.0;

            if (TryFindUniformBlockZ(block, block.BlockTransform, 0, null, ref hasZ, ref uniformZ))
            {
                return new BlockZInfo(hasZ ? uniformZ : block.Position.Z);
            }

            var entries = new List<BlockZEntry>();
            CollectBlockZEntries(block, block.BlockTransform, 0, null, entries);
            return new BlockZInfo(entries.ToArray());
        }

        /// <summary>
        /// Zero-allocation check whether every entity inside <paramref name="reference"/> lies at a single uniform
        /// world Z under <paramref name="placing"/>.
        /// </summary>
        private static bool TryFindUniformBlockZ(
            DxfBlockReference reference,
            GeoTransform3 placing,
            int depth,
            CadBlockPath path,
            ref bool hasZ,
            ref double uniformZ
        )
        {
            if (depth > 16 || reference == null)
            {
                return true;
            }

            DxfBlockTableRecord record = reference.BlockTableRecord;

            if (record == null)
            {
                return true;
            }

            // A block that holds an INSERT of itself, as a damaged file can, is gone into once: the INSERT that closes the loop adds nothing.
            if (!CadBlockPath.TryEnter(path, record, out CadBlockPath within))
            {
                return true;
            }

            if (Math.Abs(placing[2, 0]) > 1E-9 || Math.Abs(placing[2, 1]) > 1E-9)
            {
                return false;
            }

            double zScale = placing[2, 2];
            double zOffset = placing[2, 3];
            bool seenZ = hasZ;
            double seenUniformZ = uniformZ;

            bool CheckWorldZ(double localZ)
            {
                double wz = localZ * zScale + zOffset;

                if (!seenZ)
                {
                    seenUniformZ = wz;
                    seenZ = true;
                    return true;
                }

                return Math.Abs(wz - seenUniformZ) <= 1E-6;
            }

            foreach (DxfEntity inside in record)
            {
                if (inside == null || inside.IsErased || !inside.Visible)
                {
                    continue;
                }

                switch (inside)
                {
                    case DxfLine line:
                        if (!CheckWorldZ(line.StartPoint.Z) || !CheckWorldZ(line.EndPoint.Z))
                        {
                            return false;
                        }

                        break;
                    case DxfCircle circle:
                        if (
                            Math.Abs(circle.Normal.X) > 1E-9
                            || Math.Abs(circle.Normal.Y) > 1E-9
                            || !CheckWorldZ(circle.Center.Z)
                        )
                        {
                            return false;
                        }

                        break;
                    case DxfArc arc:
                        if (
                            Math.Abs(arc.Normal.X) > 1E-9
                            || Math.Abs(arc.Normal.Y) > 1E-9
                            || !CheckWorldZ(arc.Center.Z)
                        )
                        {
                            return false;
                        }

                        break;
                    case DxfEllipse ellipse:
                        if (
                            Math.Abs(ellipse.Normal.X) > 1E-9
                            || Math.Abs(ellipse.Normal.Y) > 1E-9
                            || !CheckWorldZ(ellipse.Center.Z)
                        )
                        {
                            return false;
                        }

                        break;
                    case DxfPolyline pline:
                    {
                        double localZ = pline.NumberOfVertices > 0 ? pline.GetPoint3dAt(0).Z : pline.Elevation;

                        if (Math.Abs(pline.Normal.X) > 1E-9 || Math.Abs(pline.Normal.Y) > 1E-9 || !CheckWorldZ(localZ))
                        {
                            return false;
                        }

                        break;
                    }
                    case DxfPolyline2d heavy:
                    {
                        double localZ = heavy.Normal.Z < 0.0 ? -heavy.Elevation : heavy.Elevation;

                        if (Math.Abs(heavy.Normal.X) > 1E-9 || Math.Abs(heavy.Normal.Y) > 1E-9 || !CheckWorldZ(localZ))
                        {
                            return false;
                        }

                        break;
                    }
                    case DxfDBPoint pt:
                        if (!CheckWorldZ(pt.Position.Z))
                        {
                            return false;
                        }

                        break;
                    case DxfDBText text:
                        if (!CheckWorldZ(text.Position.Z))
                        {
                            return false;
                        }

                        break;
                    case DxfMText mtext:
                        if (!CheckWorldZ(mtext.Location.Z))
                        {
                            return false;
                        }

                        break;
                    case DxfHatch hatch:
                    {
                        double localZ = hatch.Normal.Z < 0.0 ? -hatch.Elevation : hatch.Elevation;

                        if (Math.Abs(hatch.Normal.X) > 1E-9 || Math.Abs(hatch.Normal.Y) > 1E-9 || !CheckWorldZ(localZ))
                        {
                            return false;
                        }

                        break;
                    }
                    case DxfSolid solid:
                        if (!CheckWorldZ(solid.GetPointAt(0).Z))
                        {
                            return false;
                        }

                        break;
                    case DxfBlockReference nested:
                        if (
                            !TryFindUniformBlockZ(
                                nested,
                                placing.Multiply(nested.BlockTransform),
                                depth + 1,
                                within,
                                ref seenZ,
                                ref seenUniformZ
                            )
                        )
                        {
                            return false;
                        }

                        break;
                    default:
                        return false;
                }
            }

            hasZ = seenZ;
            uniformZ = seenUniformZ;
            return true;
        }

        private static void CollectBlockZEntries(
            DxfBlockReference reference,
            GeoTransform3 placing,
            int depth,
            CadBlockPath path,
            List<BlockZEntry> entries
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

            // A block that holds an INSERT of itself, as a damaged file can, is gone into once: the INSERT that closes the loop adds nothing.
            if (!CadBlockPath.TryEnter(path, record, out CadBlockPath within))
            {
                return;
            }

            foreach (DxfEntity inside in record)
            {
                if (inside == null || inside.IsErased || !inside.Visible)
                {
                    continue;
                }

                if (inside is DxfBlockReference nested)
                {
                    CollectBlockZEntries(nested, placing.Multiply(nested.BlockTransform), depth + 1, within, entries);
                    continue;
                }

                // A helix scaled unevenly is no helix any more: the height is read from its spline, which any scale carries.
                DxfEntity copy = TryTransformedCopy(inside, placing)
                    ?? (
                        inside is DxfHelix helix && CadHelix.Ends(helix).Count > 0
                            ? TryTransformedCopy(helix.Spline, placing)
                            : null
                    );

                if (copy == null)
                {
                    continue;
                }

                try
                {
                    GeoAabb3 box = copy.GeometricExtents;

                    if (!box.IsEmpty)
                    {
                        entries.Add(new BlockZEntry(box.Min.X, box.Min.Y, box.Max.X, box.Max.Y, copy));
                    }
                }
                catch (Exception exception)
                    when (exception is ArgumentException
                        || exception is InvalidOperationException
                        || exception is NotSupportedException
                    )
                {
                    // Skip entities without finite extents.
                }
            }
        }

        /// <summary>
        /// The curves of the block of one reference that lie near a point, placed in the drawing, as the Intersection snap
        /// reads them to tell the heights of two curves of that reference where they cross (AutoCAD 2021's (osnap) gives no
        /// Intersection for a line at 0 and a line at 10 of one block). Found from <see cref="CurvesIn"/>, so a nested reference
        /// whose box is far from the point is not entered, each cell of an array is looked at where it lies, and a block of
        /// 34,000 references is no slower to ask than one of 4. What is not counted, and so can make two curves meet that
        /// should not: a curve drawn twice (the second stands at the same height), a hatch edge, a dimension, an MLINE or a
        /// LEADER (not curves here), a curve cut off by the front or back plane of an XCLIP (its depth is not applied; its
        /// region is, since a crossing that is drawn lies inside it), and a curve whose layer is frozen only in a viewport, and
        /// the curves of an external reference (its block record holds none; its drawing is read by the display). A nested
        /// reference on a layer turned off is left out whole, where AutoCAD still draws its objects on other layers.
        /// A polyline that crosses itself at the point is one curve, at one height.
        /// </summary>
        internal sealed class BlockCurvesNear
        {
            private readonly List<DxfEntity> _curves = new List<DxfEntity>();
            private readonly double _minX;
            private readonly double _minY;
            private readonly double _maxX;
            private readonly double _maxY;

            internal BlockCurvesNear(
                DxfBlockReference reference,
                DxfDatabase database,
                int edits,
                GeoPoint2 centre,
                double half
            )
            {
                Reference = reference;
                Edits = edits;
                _minX = centre.X - half;
                _maxX = centre.X + half;
                _minY = centre.Y - half;
                _maxY = centre.Y + half;
                double margin = half + 1E-6;

                if (reference.BlockTableRecord != null)
                {
                    GeoAabb3 held = CurvesIn(reference.BlockTableRecord).Box;

                    foreach (
                        GeoTransform3 cell in CellPlacingsNear(reference, GeoTransform3.Identity, held, centre, margin)
                    )
                    {
                        if (!(reference is DxfMInsertBlock) || BoxNear(cell.Transform(held), centre, margin))
                        {
                            Collect(reference, cell, 0, null, reference.Layer, database, centre, margin);
                        }
                    }
                }
            }

            internal DxfBlockReference Reference { get; }

            internal int Edits { get; }

            /// <summary>Whether every curve within <paramref name="margin"/> of <paramref name="at"/> is in the list.</summary>
            internal bool Covers(GeoPoint2 at, double margin) =>
                at.X - margin >= _minX && at.X + margin <= _maxX && at.Y - margin >= _minY && at.Y + margin <= _maxY;

            /// <summary>Adds the height of each curve that passes within <paramref name="tolerance"/> of <paramref name="at"/> in the plan.</summary>
            internal void AddZsAt(GeoPoint2 at, double tolerance, List<double> zs)
            {
                foreach (DxfEntity curve in _curves)
                {
                    if (Distance2DToEntity(curve, at) <= tolerance && TryEntityZAt(curve, at, out double z))
                    {
                        zs.Add(z);
                    }
                }
            }

            private void Collect(
                DxfBlockReference reference,
                GeoTransform3 placing,
                int depth,
                CadBlockPath path,
                string carrier,
                DxfDatabase database,
                GeoPoint2 centre,
                double margin
            )
            {
                DxfBlockTableRecord record = depth > 16 || reference == null ? null : reference.BlockTableRecord;

                // A block that holds an INSERT of itself, as a damaged file can, is gone into once.
                if (record == null || !CadBlockPath.TryEnter(path, record, out CadBlockPath within))
                {
                    return;
                }

                foreach (ClosedPolylineChild child in CurvesIn(record).Children)
                {
                    DxfEntity inside = child.Entity;

                    if (
                        inside.IsErased
                        || !BoxNear(placing.Transform(child.Box), centre, margin)
                        || !(database != null ? CadDocument.IsDrawn(database, inside, carrier) : inside.Visible)
                    )
                    {
                        continue;
                    }

                    if (inside is DxfBlockReference nested)
                    {
                        GeoAabb3 held = CurvesIn(nested.BlockTableRecord).Box;
                        string inner = string.Equals(nested.Layer, "0", StringComparison.Ordinal)
                            ? carrier
                            : nested.Layer;
                        bool array = nested is DxfMInsertBlock;

                        foreach (GeoTransform3 cell in CellPlacingsNear(nested, placing, held, centre, margin))
                        {
                            GeoTransform3 cellPlacing = placing.Multiply(cell);

                            // The box of the child holds every cell: a cell of an array is looked at on its own.
                            if (!array || BoxNear(cellPlacing.Transform(held), centre, margin))
                            {
                                Collect(nested, cellPlacing, depth + 1, within, inner, database, centre, margin);
                            }
                        }

                        continue;
                    }

                    DxfEntity copy = TryTransformedCopy(inside, placing);

                    if (copy != null)
                    {
                        _curves.Add(copy);
                    }
                }
            }
        }

        private static bool IsCurve(DxfEntity entity) =>
            entity is DxfLine
            || entity is DxfCircle
            || entity is DxfArc
            || entity is DxfEllipse
            || entity is DxfSpline
            || entity is DxfPolyline
            || entity is DxfPolyline2d
            || entity is DxfPolyline3d;

        /// <summary>
        /// What a block holds of closed polylines, and the edit count of its file when that was worked out: the closed polylines
        /// in it and the references in it to blocks that hold some, each with its box in the space of the block, in the order
        /// they stand in it, and the box of them all (empty where there are none).
        /// </summary>
        private sealed class ClosedPolylines
        {
            public ClosedPolylines(int edits, List<ClosedPolylineChild> children)
            {
                Edits = edits;
                Children = children.ToArray();
                Box = GeoAabb3.Empty;

                foreach (ClosedPolylineChild child in Children)
                {
                    Box = Box.Union(child.Box);
                }
            }

            public int Edits { get; }

            public ClosedPolylineChild[] Children { get; }

            public GeoAabb3 Box { get; }
        }

        private readonly struct ClosedPolylineChild
        {
            public ClosedPolylineChild(DxfEntity entity, GeoAabb3 box)
            {
                Entity = entity;
                Box = box;
            }

            public DxfEntity Entity { get; }

            public GeoAabb3 Box { get; }
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
            DxfBlockTableRecord,
            ClosedPolylines
        > ClosedPolylinesKept = new System.Runtime.CompilerServices.ConditionalWeakTable<
            DxfBlockTableRecord,
            ClosedPolylines
        >();

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
            DxfBlockTableRecord,
            ClosedPolylines
        > CurvesKept = new System.Runtime.CompilerServices.ConditionalWeakTable<DxfBlockTableRecord, ClosedPolylines>();

        /// <summary>
        /// The closed <see cref="DxfPolyline"/>s and <see cref="DxfPolyline2d"/>s in <paramref name="record"/> or in a block
        /// nested in it as <see cref="FindBlockBulgeCentroid"/> reaches them. The search then goes only where the cursor is
        /// near one, and not at all into a block with none, where it re-placed each nested reference to find that out and
        /// took the extents of each polyline again. In a block of 169,570 objects, 34,072 of them references to other
        /// blocks and 5,784 of those to blocks that hold a closed polyline, that took 1.6 ms for each of the 5,784 (9.3 s) of
        /// the 5.1 to 10.2 s a move took. The list of a block is kept until the next edit of the file, any edit of it, and is
        /// then worked out again by the next call (0.6 s for that block): the cost comes back once after each edit.
        /// </summary>
        private static ClosedPolylines ClosedPolylinesIn(DxfBlockTableRecord record) => ChildrenIn(record, false);

        /// <summary>
        /// The same listing for the curves of a block (<see cref="IsCurve"/>), which the Intersection snap reads to tell the
        /// heights of the curves of one reference where they cross: the curves in <paramref name="record"/> and the references
        /// in it to blocks that hold some, each with its box, kept until the next edit of the file.
        /// </summary>
        private static ClosedPolylines CurvesIn(DxfBlockTableRecord record) => ChildrenIn(record, true);

        private static ClosedPolylines ChildrenIn(DxfBlockTableRecord record, bool curves)
        {
            if (record == null)
            {
                return new ClosedPolylines(-1, new List<ClosedPolylineChild>());
            }

            bool cut = false;
            return ChildrenIn(record, curves, 0, null, record.IsResident ? record.File.EditCount : -1, ref cut);
        }

        // Taken from the keeping if it is there, else by a walk, which is kept where no block was left unvisited (for being
        // nested too deep or in itself) so that it is what a walk from the block gives.
        private static ClosedPolylines ChildrenIn(
            DxfBlockTableRecord record,
            bool curves,
            int depth,
            CadBlockPath path,
            int edits,
            ref bool cut
        )
        {
            var keeping = curves ? CurvesKept : ClosedPolylinesKept;

            if (edits >= 0 && keeping.TryGetValue(record, out ClosedPolylines kept) && kept.Edits == edits)
            {
                return kept;
            }

            var children = new List<ClosedPolylineChild>();

            if (depth > 16 || !CadBlockPath.TryEnter(path, record, out CadBlockPath within))
            {
                cut = true;
                return new ClosedPolylines(edits, children);
            }

            bool cutBelow = false;

            foreach (DxfEntity inside in record)
            {
                if (inside == null || inside.IsErased || !inside.Visible)
                {
                    continue;
                }

                if (inside is DxfBlockReference nested)
                {
                    if (nested.BlockTableRecord != null)
                    {
                        GeoAabb3 held = ChildrenIn(
                            nested.BlockTableRecord,
                            curves,
                            depth + 1,
                            within,
                            edits,
                            ref cutBelow
                        ).Box;

                        if (!held.IsEmpty)
                        {
                            // The box of every cell of an array, as for one INSERT the box of its block placed.
                            children.Add(new ClosedPolylineChild(nested, BoxOfCells(nested, held)));
                        }
                    }
                }
                else if (
                    curves
                        ? IsCurve(inside)
                        : (inside is DxfPolyline lw && lw.Closed) || (inside is DxfPolyline2d heavy && heavy.Closed)
                )
                {
                    try
                    {
                        GeoAabb3 own = inside.GeometricExtents;

                        if (!own.IsEmpty)
                        {
                            children.Add(new ClosedPolylineChild(inside, own));
                        }
                    }
                    catch (Exception exception)
                        when (exception is ArgumentException
                            || exception is InvalidOperationException
                            || exception is NotSupportedException
                        )
                    {
                        // A polyline without finite extents is not near anything.
                    }
                }
            }

            var made = new ClosedPolylines(edits, children);

            if (cutBelow)
            {
                cut = true;
            }
            else if (edits >= 0)
            {
                lock (keeping)
                {
                    keeping.Remove(record);
                    keeping.Add(record, made);
                }
            }

            return made;
        }

        /// <summary>
        /// Finds the analytical area centroid of a single closed <see cref="DxfPolyline"/> or
        /// <see cref="DxfPolyline2d"/> inside <paramref name="block"/> whose transformed boundary passes within
        /// <paramref name="aperture"/> of <paramref name="cursor"/>. Separate lines in a block never pair up.
        /// </summary>
        internal static bool TryBlockBulgeCentroid(
            DxfBlockReference block,
            GeoPoint2 cursor,
            double aperture,
            out GeoPoint2 centroid
        )
        {
            centroid = default;

            if (block.BlockTableRecord == null || ClosedPolylinesIn(block.BlockTableRecord).Box.IsEmpty)
            {
                return false;
            }

            double bestDist = aperture + 1E-6;
            GeoPoint2 bestGce = default;
            bool found = false;

            GeoAabb3 held = ClosedPolylinesIn(block.BlockTableRecord).Box;

            foreach (GeoTransform3 cell in CellPlacingsNear(block, GeoTransform3.Identity, held, cursor, bestDist))
            {
                if (block is DxfMInsertBlock && !BoxNear(cell.Transform(held), cursor, bestDist))
                {
                    continue;
                }

                FindBlockBulgeCentroid(block, cell, cursor, 0, null, ref bestDist, ref bestGce, ref found);
            }

            centroid = bestGce;
            return found;
        }

        /// <summary>
        /// The cells an array draws its block in, as a lattice: for an array of columns by rows, the placing of its first cell
        /// in <paramref name="own"/>, the steps (of length 1) along its columns and along its rows, and the spacing of each,
        /// each cell moved from the first by its column times the column spacing along the column step plus its row times the
        /// row spacing along the row step, in the order the drawing works it out (a block in an array of 2 rows by 3 columns
        /// stands in six cells). False for a plain INSERT, or an array of one cell, which stands in
        /// <paramref name="own"/> alone.
        /// </summary>
        private static bool TryCellLattice(
            DxfBlockReference reference,
            out GeoTransform3 own,
            out GeoVector3 columnStep,
            out GeoVector3 rowStep,
            out double columnSpacing,
            out double rowSpacing,
            out int columns,
            out int rows
        )
        {
            own = reference.BlockTransform;
            columnStep = default;
            rowStep = default;
            columnSpacing = 0.0;
            rowSpacing = 0.0;
            columns = 1;
            rows = 1;

            if (!(reference is DxfMInsertBlock array) || (array.Columns <= 1 && array.Rows <= 1))
            {
                return false;
            }

            columns = Math.Max(1, (int)array.Columns);
            rows = Math.Max(1, (int)array.Rows);

            columnSpacing = array.ColumnSpacing;
            rowSpacing = array.RowSpacing;

            if (!DisplayBuilder.TryTiltedSteps(reference, out columnStep, out rowStep))
            {
                double cos = Math.Cos(array.Rotation);
                double sin = Math.Sin(array.Rotation);
                columnStep = new GeoVector3(cos, sin, 0.0);
                rowStep = new GeoVector3(-sin, cos, 0.0);
            }

            return true;
        }

        /// <summary>
        /// The placing of the block in one cell of an array, the cell moved from the first as the drawing moves it (the column
        /// times its spacing, then along the step), so that it is the placing the drawing gives that cell, bit for bit.
        /// </summary>
        private static GeoTransform3 CellPlacing(
            GeoTransform3 own,
            GeoVector3 columnStep,
            GeoVector3 rowStep,
            double columnSpacing,
            double rowSpacing,
            int column,
            int row
        )
        {
            double dx = column * columnSpacing;
            double dy = row * rowSpacing;
            var shift = new GeoVector3(
                dx * columnStep.X + dy * rowStep.X,
                dx * columnStep.Y + dy * rowStep.Y,
                dx * columnStep.Z + dy * rowStep.Z
            );
            return shift.X == 0.0 && shift.Y == 0.0 && shift.Z == 0.0
                ? own
                : GeoTransform3.Translation(shift).Multiply(own);
        }

        /// <summary>
        /// The box, in the space of the block that holds <paramref name="reference"/>, of what <paramref name="held"/> (a box in
        /// the space of the referenced block) comes to in every cell the reference draws: the cells are translations of one
        /// another, so the four corner cells hold the box of them all.
        /// </summary>
        private static GeoAabb3 BoxOfCells(DxfBlockReference reference, GeoAabb3 held)
        {
            if (
                !TryCellLattice(
                    reference,
                    out GeoTransform3 own,
                    out GeoVector3 columnStep,
                    out GeoVector3 rowStep,
                    out double columnSpacing,
                    out double rowSpacing,
                    out int columns,
                    out int rows
                )
            )
            {
                return own.Transform(held);
            }

            GeoAabb3 box = GeoAabb3.Empty;

            foreach (int row in new[] { 0, rows - 1 })
            {
                foreach (int column in new[] { 0, columns - 1 })
                {
                    box = box.Union(
                        CellPlacing(own, columnStep, rowStep, columnSpacing, rowSpacing, column, row).Transform(held)
                    );
                }
            }

            return box;
        }

        /// <summary>
        /// Where the block of <paramref name="reference"/> stands in each cell it draws, in the order they are drawn (rows, and
        /// in each row its columns), but only in the cells where <paramref name="held"/>, a box in the space of that block,
        /// placed by <paramref name="outer"/> and the cell comes within <paramref name="margin"/> of
        /// <paramref name="cursor"/>. A plain INSERT is its one cell. The cells are translations of one another, so the cell
        /// moves are inverted, with the plan of <paramref name="outer"/> taken in, to the range of columns and rows whose box
        /// can reach the cursor, and only those are looked at: an array of 90,000 cells is no slower to ask than one of 4.
        /// </summary>
        private static List<GeoTransform3> CellPlacingsNear(
            DxfBlockReference reference,
            GeoTransform3 outer,
            GeoAabb3 held,
            GeoPoint2 cursor,
            double margin
        )
        {
            var cells = new List<GeoTransform3>();

            if (
                !TryCellLattice(
                    reference,
                    out GeoTransform3 own,
                    out GeoVector3 columnStep,
                    out GeoVector3 rowStep,
                    out double columnSpacing,
                    out double rowSpacing,
                    out int columns,
                    out int rows
                )
            )
            {
                cells.Add(own);
                return cells;
            }

            // The first cell's box as it stands in the plan, and where one column and one row move it there.
            GeoAabb3 first = outer.Multiply(own).Transform(held);

            if (first.IsEmpty)
            {
                return cells;
            }

            GeoPoint3 origin = outer.Transform(GeoPoint3.Origin);
            GeoPoint3 alongColumn = outer.Transform(
                new GeoPoint3(columnStep.X * columnSpacing, columnStep.Y * columnSpacing, columnStep.Z * columnSpacing)
            );
            GeoPoint3 alongRow = outer.Transform(
                new GeoPoint3(rowStep.X * rowSpacing, rowStep.Y * rowSpacing, rowStep.Z * rowSpacing)
            );
            double ax = alongColumn.X - origin.X;
            double ay = alongColumn.Y - origin.Y;
            double bx = alongRow.X - origin.X;
            double by = alongRow.Y - origin.Y;

            // A cell (c, r) is near where (c * a + r * b) lies in the rectangle of moves that bring the first box to the cursor.
            double minX = cursor.X - first.Max.X - margin;
            double maxX = cursor.X - first.Min.X + margin;
            double minY = cursor.Y - first.Max.Y - margin;
            double maxY = cursor.Y - first.Min.Y + margin;
            int firstColumn = 0;
            int lastColumn = columns - 1;
            int firstRow = 0;
            int lastRow = rows - 1;
            double det = ax * by - bx * ay;
            double scale = Math.Sqrt(ax * ax + ay * ay) * Math.Sqrt(bx * bx + by * by);

            // A reach that is not a finite number, or any bound that is not one, leaves the whole array to the box test.
            if (
                scale > 0.0
                && Math.Abs(det) > 1E-9 * scale
                && Guard.IsFinite(minX)
                && Guard.IsFinite(maxX)
                && Guard.IsFinite(minY)
                && Guard.IsFinite(maxY)
            )
            {
                double lowColumn = double.MaxValue;
                double highColumn = double.MinValue;
                double lowRow = double.MaxValue;
                double highRow = double.MinValue;

                foreach (double x in new[] { minX, maxX })
                {
                    foreach (double y in new[] { minY, maxY })
                    {
                        double c = (x * by - bx * y) / det;
                        double r = (ax * y - x * ay) / det;
                        lowColumn = Math.Min(lowColumn, c);
                        highColumn = Math.Max(highColumn, c);
                        lowRow = Math.Min(lowRow, r);
                        highRow = Math.Max(highRow, r);
                    }
                }

                if (
                    Guard.IsFinite(lowColumn)
                    && Guard.IsFinite(highColumn)
                    && Guard.IsFinite(lowRow)
                    && Guard.IsFinite(highRow)
                )
                {
                    // A cell either side is looked at as well, against rounding.
                    firstColumn = (int)Math.Max(0.0, Math.Min(columns, Math.Floor(lowColumn) - 1.0));
                    lastColumn = (int)Math.Min(columns - 1, Math.Max(-1.0, Math.Ceiling(highColumn) + 1.0));
                    firstRow = (int)Math.Max(0.0, Math.Min(rows, Math.Floor(lowRow) - 1.0));
                    lastRow = (int)Math.Min(rows - 1, Math.Max(-1.0, Math.Ceiling(highRow) + 1.0));
                }
            }

            for (int row = firstRow; row <= lastRow; row++)
            {
                for (int column = firstColumn; column <= lastColumn; column++)
                {
                    double moveX = column * ax + row * bx;
                    double moveY = column * ay + row * by;

                    if (moveX >= minX && moveX <= maxX && moveY >= minY && moveY <= maxY)
                    {
                        cells.Add(CellPlacing(own, columnStep, rowStep, columnSpacing, rowSpacing, column, row));
                    }
                }
            }

            return cells;
        }

        private static void FindBlockBulgeCentroid(
            DxfBlockReference reference,
            GeoTransform3 placing,
            GeoPoint2 cursor,
            int depth,
            CadBlockPath path,
            ref double bestDist,
            ref GeoPoint2 bestGce,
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

            // A block that holds an INSERT of itself, as a damaged file can, is gone into once: the INSERT that closes the loop adds nothing.
            if (!CadBlockPath.TryEnter(path, record, out CadBlockPath within))
            {
                return;
            }

            foreach (ClosedPolylineChild child in ClosedPolylinesIn(record).Children)
            {
                DxfEntity inside = child.Entity;

                if (inside.IsErased || !inside.Visible || !BoxNear(placing.Transform(child.Box), cursor, bestDist))
                {
                    continue;
                }

                if (inside is DxfBlockReference nested)
                {
                    GeoAabb3 held = ClosedPolylinesIn(nested.BlockTableRecord).Box;
                    bool array = nested is DxfMInsertBlock;

                    foreach (GeoTransform3 cell in CellPlacingsNear(nested, placing, held, cursor, bestDist))
                    {
                        GeoTransform3 cellPlacing = placing.Multiply(cell);

                        // The box of the child holds every cell: a cell of an array is looked at on its own.
                        if (array && !BoxNear(cellPlacing.Transform(held), cursor, bestDist))
                        {
                            continue;
                        }

                        FindBlockBulgeCentroid(
                            nested,
                            cellPlacing,
                            cursor,
                            depth + 1,
                            within,
                            ref bestDist,
                            ref bestGce,
                            ref found
                        );
                    }

                    continue;
                }

                if (!((inside is DxfPolyline lw && lw.Closed) || (inside is DxfPolyline2d heavy && heavy.Closed)))
                {
                    continue;
                }

                DxfEntity copy = TryTransformedCopy(inside, placing);

                if (copy == null)
                {
                    continue;
                }

                double dist = Distance2DToEntity(copy, cursor);

                if (dist <= bestDist && DisplaySnapMeta.TryEntityBulgeCentroid(copy, out GeoPoint2 gce))
                {
                    bestDist = dist;
                    bestGce = gce;
                    found = true;
                }
            }
        }

        private static bool BoxNear(GeoAabb3 box, GeoPoint2 at, double margin) =>
            !box.IsEmpty
            && at.X >= box.Min.X - margin
            && at.X <= box.Max.X + margin
            && at.Y >= box.Min.Y - margin
            && at.Y <= box.Max.Y + margin;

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

        // What nothing here can measure, as a hatch or a dimension, stands this far off: it gives its height only where no
        // curve passes closer. A distance of nought would let it, merely by its box, give the height of every snap in it.
        private const double Unmeasured = 1E-3;

        /// <summary>
        /// How far an entity of a block passes from a point as seen from above; nought at the centre of a circle, an arc, an
        /// ellipse or a helix, which CEN gives.
        /// </summary>
        private static double Distance2DToEntity(DxfEntity entity, GeoPoint2 at)
        {
            double eps = Tolerance.Default.EqualPoint;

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
                    if ((P2(circle.Center) - at).Length <= eps)
                    {
                        return 0.0;
                    }

                    if (!TryConstantZ(circle, out _))
                    {
                        return Distance2DToCurve(circle, at);
                    }

                    double dx = at.X - circle.Center.X;
                    double dy = at.Y - circle.Center.Y;
                    return Math.Abs(Math.Sqrt(dx * dx + dy * dy) - circle.Radius);
                }
                case DxfArc arc:
                    return (P2(arc.Center) - at).Length <= eps ? 0.0 : Distance2DToCurve(arc, at);
                case DxfEllipse ellipse:
                    return (P2(ellipse.Center) - at).Length <= eps ? 0.0 : Distance2DToCurve(ellipse, at);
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
                    bool flipped = pline.Normal.Z < 0.0;

                    for (int i = 0; i < segs; i++)
                    {
                        GeoPoint3 p0 = pline.GetPoint3dAt(i);
                        GeoPoint3 p1 = pline.GetPoint3dAt((i + 1) % n);
                        double bulge = pline.GetBulgeAt(i);

                        if (flipped)
                        {
                            bulge = -bulge;
                        }

                        double d;

                        if (
                            Math.Abs(bulge) >= 1E-12
                            && DisplayItem2.TryBulgeArc(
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
                            d = Distance2DToArc(at, cx, cy, radius, start, sweep, p0, p1);
                        }
                        else
                        {
                            d = Distance2DToSegment(at, new GeoPoint2(p0.X, p0.Y), new GeoPoint2(p1.X, p1.Y));
                        }

                        if (d < best)
                        {
                            best = d;
                        }
                    }

                    return best;
                }
                case DxfXline xline:
                {
                    var way = new GeoVector2(xline.UnitDir.X, xline.UnitDir.Y);
                    GeoVector2 to = at - P2(xline.BasePoint);
                    return way.Length > eps ? Math.Abs(way.X * to.Y - way.Y * to.X) / way.Length : to.Length;
                }
                case DxfSolid solid:
                    // A solid's third and fourth corners cross: its outline runs 0, 1, 3, 2.
                    return Distance2DToOutline(
                        at,
                        new[] { solid.GetPointAt(0), solid.GetPointAt(1), solid.GetPointAt(3), solid.GetPointAt(2) },
                        true
                    );
                case DxfFace face:
                    return Distance2DToOutline(
                        at,
                        new[] { face.GetVertexAt(0), face.GetVertexAt(1), face.GetVertexAt(2), face.GetVertexAt(3) },
                        true
                    );
                case DxfLeader leader when leader.NumVertices > 0:
                    return Distance2DToOutline(
                        at,
                        Enumerable.Range(0, leader.NumVertices).Select(leader.VertexAt).ToArray(),
                        false
                    );
                case DxfDBText text:
                    return (P2(text.Position) - at).Length;
                case DxfMText mtext:
                    return (P2(mtext.Location) - at).Length;
                case DxfSpline spline:
                    TrySplineZAt(spline, at, out _, out double off);
                    return off;
                case DxfHelix helix:
                    // The centre of the base, which CEN gives, is taken as on it.
                    if ((P2(helix.AxisBasePoint) - at).Length <= Tolerance.Default.EqualPoint)
                    {
                        return 0.0;
                    }

                    TrySplineZAt(helix.Spline, at, out _, out double away);
                    return away;
                case DxfCurve curve:
                    return Distance2DToCurve(curve, at);
                default:
                    return Unmeasured;
            }
        }

        // A curve as it is seen from above: its shadow where it has one, itself where it is flat.
        private static double Distance2DToCurve(DxfCurve curve, GeoPoint2 at)
        {
            try
            {
                DxfCurve shadow = Shadow(curve);
                double z = 0.0;

                if (shadow == null && !TryConstantZ(curve, out z))
                {
                    return Unmeasured;
                }

                GeoPoint3 nearest = (shadow ?? curve).GetClosestPointTo(new GeoPoint3(at.X, at.Y, z), false);
                return (P2(nearest) - at).Length;
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is NotSupportedException
                )
            {
                return Unmeasured;
            }
        }

        private static double Distance2DToOutline(GeoPoint2 at, IReadOnlyList<GeoPoint3> corners, bool closed)
        {
            double best = corners.Count == 1 ? (P2(corners[0]) - at).Length : double.PositiveInfinity;

            for (int i = 0; i < (closed ? corners.Count : corners.Count - 1); i++)
            {
                double d = Distance2DToSegment(at, P2(corners[i]), P2(corners[(i + 1) % corners.Count]));
                best = Math.Min(best, d);
            }

            return best;
        }

        private static double Distance2DToArc(
            GeoPoint2 p,
            double cx,
            double cy,
            double radius,
            double start,
            double sweep,
            GeoPoint3 p0,
            GeoPoint3 p1
        )
        {
            double dx = p.X - cx;
            double dy = p.Y - cy;
            double ang = Math.Atan2(dy, dx);
            double twoPi = 2.0 * Math.PI;
            double delta = sweep >= 0.0 ? ang - start : start - ang;
            delta -= Math.Floor(delta / twoPi) * twoPi;

            if (delta <= Math.Abs(sweep) + 1E-9)
            {
                return Math.Abs(Math.Sqrt(dx * dx + dy * dy) - radius);
            }

            double d0 = Math.Sqrt((p.X - p0.X) * (p.X - p0.X) + (p.Y - p0.Y) * (p.Y - p0.Y));
            double d1 = Math.Sqrt((p.X - p1.X) * (p.X - p1.X) + (p.Y - p1.Y) * (p.Y - p1.Y));
            return Math.Min(d0, d1);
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
        private static bool TrySplineZAt(DxfSpline spline, GeoPoint2 at, out double z) =>
            TrySplineZAt(spline, at, out z, out _);

        // With the height, how far from the point the curve passes as seen from above; infinity where that is not found.
        private static bool TrySplineZAt(DxfSpline spline, GeoPoint2 at, out double z, out double apart)
        {
            z = 0.0;
            apart = double.PositiveInfinity;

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
                    double u = plan.Closest(P3(at), out GeoPoint3 nearest);
                    apart = (P2(nearest) - at).Length;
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
        /// or <see cref="DrawingElevation(CadCommandContext)"/> otherwise (including when touched objects differ in elevation).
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

            private readonly bool _square;

            public Touch(string asked, GeoPoint2 pick, DxfEntity entity, double pointZ, bool square = false)
            {
                _square = square;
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
                    // Square to the line (PER), the centre lies on it, whatever the radius.
                    f = _square ? across : across - side * r;
                    fx = -_way.Y;
                    fy = _way.X;
                    fr = _square ? 0.0 : -side;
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
                    GeoPoint2 foot = _origin + _way * Dot(center - _origin, _way);

                    if (!_square)
                    {
                        return foot;
                    }

                    // Where the circle crosses the line square, the crossing nearer the pick.
                    return foot + _way * (Dot(Pick - foot, _way) < 0.0 ? -r : r);
                }

                GeoVector2 outward = center - _origin;
                double length = outward.Length;

                if (length <= 0.0)
                {
                    return _origin;
                }

                // A circle that encloses this one touches it on the side away from its centre.
                return Math.Abs(length + _radius - r) < Math.Abs(Math.Abs(length - _radius) - r)
                    ? _origin - outward * (_radius / length)
                    : _origin + outward * (_radius / length);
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
                    double across = Math.Abs(-_way.Y * (center.X - _origin.X) + _way.X * (center.Y - _origin.Y));
                    return Math.Abs(_square ? across : across - r) <= tolerance.EqualPoint;
                }

                double apart = (center - _origin).Length;
                return Math.Abs(apart - (_radius + r)) <= tolerance.EqualPoint
                    || Math.Abs(apart - Math.Abs(_radius - r)) <= tolerance.EqualPoint;
            }
        }
    }
}
