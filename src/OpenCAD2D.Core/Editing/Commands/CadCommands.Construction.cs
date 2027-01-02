using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The draw commands of the Draw panel's second row: XLINE and RAY, lines without end; POLYGON, a closed polyline of 3 to
    /// 1024 equal sides; DONUT, a closed polyline of two arcs as wide as the ring, so that a donut of inside diameter 10 and
    /// outside diameter 20 is a polyline of width 5 round a circle of diameter 15.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>XLINE through points, horizontal, vertical, at an angle (or from a line object, Reference) or bisecting one, or offset from a line object, each through-point a line, until Enter.</summary>
        private static IEnumerable<CadPrompt> XLine(CadCommandContext c)
        {
            yield return CadPrompt
                .ForPoint(
                    CadTexts.Get("cmd.construction.specify-a-point"),
                    null,
                    new[] { "Hor", "Ver", "Ang", "Bisect", "Offset" }
                )
                .WithoutSnapFromLastPoint();
            GeoPoint3? from = null;
            GeoVector2 way = new GeoVector2(1.0, 0.0);
            bool inWorld = false;

            if (c.Input.IsPoint)
            {
                from = InputPoint3(c);
            }
            else if (c.Input.Is("Ver"))
            {
                way = new GeoVector2(0.0, 1.0);
            }
            else if (c.Input.Is("Ang"))
            {
                yield return CadPrompt.ForAngle(
                    CadTexts.Format("cmd.construction.enter-angle-of-xline", Counted(c, 0.0)),
                    null,
                    new[] { "Reference" }
                );

                if (c.Input.Is("Reference"))
                {
                    // The angle is counted from the line object picked, which is already in the world, so it is not turned by the UCS.
                    var reference = new LineWayChoice();

                    foreach (CadPrompt prompt in AskLineObject(c, reference))
                    {
                        yield return prompt;
                    }

                    if (reference.Way == null)
                    {
                        yield break;
                    }

                    yield return CadPrompt
                        .ForAngle(CadTexts.Get("cmd.construction.enter-angle-of-xline-2"), null, null, Counted(c, 0.0))
                        .Turning();
                    double start = Math.Atan2(reference.Way.Value.Way.Y, reference.Way.Value.Way.X);
                    double turn = 0.0;

                    if (c.Input.Kind == CadInputKind.Number)
                    {
                        turn = c.Input.Number;
                    }
                    else if (!c.Input.IsNone)
                    {
                        yield break;
                    }

                    way = new GeoVector2(Math.Cos(start + turn), Math.Sin(start + turn));
                    inWorld = true;
                }
                else if (c.Input.Kind == CadInputKind.Number)
                {
                    way = new GeoVector2(Math.Cos(c.Input.Number), Math.Sin(c.Input.Number));
                }
                else if (!c.Input.IsNone)
                {
                    yield break;
                }
            }
            else if (c.Input.Is("Offset"))
            {
                foreach (CadPrompt prompt in XLineOffset(c))
                {
                    yield return prompt;
                }

                yield break;
            }
            else if (c.Input.Is("Bisect"))
            {
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.construction.specify-angle-vertex-point"));

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint3 vertex = InputPoint3(c);
                GeoPoint2 vertex2 = P2(vertex);
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.construction.specify-angle-start-point"), vertex2)
                    .FromZ(vertex.Z);

                // A start point so far from the vertex that the distance is no number (-1e308,0 from 1e308,0) is asked for again.
                while (c.Input.IsPoint && !Guard.IsFinite((c.Input.Point - vertex2).Length))
                {
                    c.Write(CadTexts.Get("cmd.common.invalid-point"));
                    yield return CadPrompt
                        .ForPoint(CadTexts.Get("cmd.construction.specify-angle-start-point"), vertex2)
                        .FromZ(vertex.Z);
                }

                if (!c.Input.IsPoint || (c.Input.Point - vertex2).Length <= c.Session.Tolerance.EqualPoint)
                {
                    yield break;
                }

                GeoVector2 start = (c.Input.Point - vertex2) / (c.Input.Point - vertex2).Length;

                // The half of the turn counter-clockwise from the start point's way to the end point's.
                GeoVector2 Bisecting(GeoPoint2 end)
                {
                    double half =
                        CadGrips.Sweep(Math.Atan2(start.Y, start.X), Math.Atan2(end.Y - vertex2.Y, end.X - vertex2.X))
                        / 2.0;
                    double angle = Math.Atan2(start.Y, start.X) + half;
                    return new GeoVector2(Math.Cos(angle), Math.Sin(angle));
                }

                while (true)
                {
                    yield return CadPrompt
                        .ForPoint(CadTexts.Get("cmd.construction.specify-angle-end-point"), vertex2)
                        .FromZ(vertex.Z)
                        .Previewing(
                            CadPreview.MakingOne(c, input =>
                                Guard.IsFinite((input.Point - vertex2).Length)
                                && (input.Point - vertex2).Length > c.Session.Tolerance.EqualPoint
                                    ? Current(c, Aimed(new DxfXline(), vertex, Bisecting(input.Point)))
                                    : null
                            )
                        );

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    if (
                        !Guard.IsFinite((c.Input.Point - vertex2).Length)
                        || (c.Input.Point - vertex2).Length <= c.Session.Tolerance.EqualPoint
                    )
                    {
                        c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                        continue;
                    }

                    AddEndless(c, new DxfXline(), vertex, Bisecting(c.Input.Point));
                }
            }
            else if (!c.Input.Is("Hor"))
            {
                yield break;
            }

            // Hor, Ver and Ang are along the axes of the UCS and from its X axis.
            if (!inWorld)
            {
                way = c.Session.Ucs.ToWorld(way);
            }

            GeoPoint3? through = from;
            GeoPoint2? from2 = from.HasValue ? P2(from.Value) : (GeoPoint2?)null;
            GeoVector2 along = way;

            // The XLINE through the point at the cursor, as it is made: along the way of Hor, Ver or Ang, or from the first point.
            DxfEntity Previewed(CadInput input)
            {
                GeoPoint3 at = P3(input.Point, PointElevation(c, input));
                return through == null ? Current(c, Aimed(new DxfXline(), at, along))
                    : (at - through.Value).Length > c.Session.Tolerance.EqualPoint
                        ? Current(c, Aimed(new DxfXline(), through.Value, at - through.Value))
                    : null;
            }

            while (true)
            {
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.common.specify-through-point"), from2)
                    .FromZ(from?.Z)
                    .Previewing(CadPreview.MakingOne(c, Previewed));

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint3 next = InputPoint3(c);

                if (from == null)
                {
                    AddEndless(c, new DxfXline(), next, way);
                }
                else if ((next - from.Value).Length > c.Session.Tolerance.EqualPoint)
                {
                    AddEndless(c, new DxfXline(), from.Value, next - from.Value);
                }
            }
        }

        /// <summary>RAY from a start point through each point given, until Enter.</summary>
        private static IEnumerable<CadPrompt> Ray(CadCommandContext c)
        {
            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-start-point"));

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint3 from = InputPoint3(c);
            GeoPoint2 from2 = P2(from);

            while (true)
            {
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.common.specify-through-point"), from2)
                    .FromZ(from.Z)
                    .Previewing(CadPreview.MakingOne(c, input =>
                        {
                            GeoPoint3 next = P3(input.Point, PointElevation(c, input));
                            return (next - from).Length > c.Session.Tolerance.EqualPoint
                                ? Current(c, Aimed(new DxfRay(), from, next - from))
                                : null;
                        }));

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint3 to = InputPoint3(c);

                if ((to - from).Length > c.Session.Tolerance.EqualPoint)
                {
                    AddEndless(c, new DxfRay(), from, to - from);
                }
            }
        }

        private static void AddEndless(CadCommandContext c, DxfCurve endless, GeoPoint3 at, GeoVector2 way) =>
            AddEndless(c, endless, at, new GeoVector3(way.X, way.Y, 0.0));

        private static void AddEndless(CadCommandContext c, DxfCurve endless, GeoPoint3 at, GeoVector3 way)
        {
            Aimed(endless, at, way);
            c.Apply(null, s => s.Append(c.Space, Current(c, endless)));
        }

        /// <summary>An XLINE or a RAY placed through a point along a horizontal way, as XLINE and RAY make and preview it.</summary>
        private static DxfCurve Aimed(DxfCurve endless, GeoPoint3 at, GeoVector2 way) =>
            Aimed(endless, at, new GeoVector3(way.X, way.Y, 0.0));

        /// <summary>An XLINE or a RAY placed through a point along a 3D way, as XLINE and RAY make and preview it.</summary>
        private static DxfCurve Aimed(DxfCurve endless, GeoPoint3 at, GeoVector3 way)
        {
            if (endless is DxfRay ray)
            {
                ray.BasePoint = at;
                ray.UnitDir = way;
            }
            else if (endless is DxfXline xline)
            {
                xline.BasePoint = at;
                xline.UnitDir = way;
            }

            return endless;
        }

        /// <summary>
        /// POLYGON of 3 to 1024 sides about a centre, inscribed in a circle or circumscribed about it, or on an edge given: a
        /// radius picked turns a corner (inscribed) or the middle of a side (circumscribed) towards the point, a radius typed lays
        /// the bottom side level, as AutoCAD lays it.
        /// </summary>
        private static IEnumerable<CadPrompt> Polygon(CadCommandContext c)
        {
            int sides = (int)c.Remembered("polygon.sides", 4.0);

            while (true)
            {
                yield return CadPrompt
                    .ForInteger(
                        CadTexts.Get("cmd.construction.enter-number-of-sides"),
                        null,
                        sides.ToString(CultureInfo.InvariantCulture)
                    )
                    .Refusing(CadTexts.Get("error.construction.requires-an-integer-between-3-and"));

                if (c.Input.IsNone)
                {
                    break;
                }

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                if (c.Input.Number >= 3 && c.Input.Number <= 1024)
                {
                    sides = (int)c.Input.Number;
                    break;
                }

                c.Write(CadTexts.Get("cmd.construction.requires-an-integer-between-3-and"));
            }

            c.Remember("polygon.sides", sides);
            yield return CadPrompt
                .ForPoint(CadTexts.Get("cmd.construction.specify-center-of-polygon"), null, new[] { "Edge" })
                .RefusingEmpty();
            var corners = new GeoPoint2[sides];
            double step = 2.0 * Math.PI / sides;
            double elevation;

            if (c.Input.Is("Edge"))
            {
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.construction.specify-first-endpoint-of-edge"))
                    .RefusingEmpty();

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 first = c.Input.Point;
                elevation = PointElevation(c);
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.construction.specify-second-endpoint-of-edge"), first)
                    .Refusing(CadTexts.Get("cmd.common.invalid-2d-point"))
                    .RefusingEmpty()
                    .Previewing(
                        CadPreview.MakingOne(c, input =>
                            (input.Point - first).Length <= c.Session.Tolerance.EqualPoint
                                ? null
                                : PolygonOf(c, OnEdge(first, input.Point, sides), elevation)
                        )
                    );

                if (!c.Input.IsPoint || (c.Input.Point - first).Length <= c.Session.Tolerance.EqualPoint)
                {
                    yield break;
                }

                corners = OnEdge(first, c.Input.Point, sides);
            }
            else if (c.Input.IsPoint)
            {
                GeoPoint2 center = c.Input.Point;
                elevation = PointElevation(c);
                string offered = c.Remembered("polygon.circumscribed", 0.0) != 0.0 ? "C" : "I";
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.common.enter-an-option"),
                    new[] { "Inscribed in circle", "Circumscribed about circle" },
                    offered
                );

                if (c.Input.Kind != CadInputKind.Keyword)
                {
                    yield break;
                }

                bool about = c.Input.Is("Circumscribed about circle");
                c.Remember("polygon.circumscribed", about ? 1.0 : 0.0);

                // A radius picked points a corner, or the middle of a side, at the point; one typed lays the bottom side level in the UCS,
                // starting at the top vertex (+90 deg) for odd sides or top-left (+90 deg + step/2) for even sides, as AutoCAD 2021 does.
                GeoPoint2[] Round(CadInput input)
                {
                    var round = new GeoPoint2[sides];
                    double first = TypedLength(input, c.Database.Lunits)
                        ? c.Session.Ucs.AngleToWorld(Math.PI / 2.0 + (sides % 2 == 0 ? step / 2.0 : 0.0))
                        : Math.Atan2(input.Point.Y - center.Y, input.Point.X - center.X) - (about ? step / 2.0 : 0.0);
                    double reach = input.Number / (about ? Math.Cos(step / 2.0) : 1.0);

                    if (!Guard.IsFinite(reach) || !(reach > c.Session.Tolerance.EqualPoint))
                    {
                        return null;
                    }

                    for (int i = 0; i < sides; i++)
                    {
                        double angle = first + i * step;
                        double x = center.X + reach * Math.Cos(angle);
                        double y = center.Y + reach * Math.Sin(angle);

                        if (!Guard.IsFinite(x) || !Guard.IsFinite(y))
                        {
                            return null;
                        }

                        round[i] = new GeoPoint2(x, y);
                    }

                    return round;
                }

                while (true)
                {
                    yield return CadPrompt
                        .ForDistance(CadTexts.Get("cmd.construction.specify-radius-of-circle"), center)
                        .RefusingEmpty()
                        .Previewing(
                            CadPreview.MakingOne(
                                c,
                                input =>
                                    input.Number > c.Session.Tolerance.EqualPoint
                                    && Round(input) is GeoPoint2[] previewCorners
                                        ? PolygonOf(c, previewCorners, elevation)
                                        : null,
                                true
                            )
                        );

                    if (c.Input.Kind != CadInputKind.Number)
                    {
                        yield break;
                    }

                    if (!(c.Input.Number > c.Session.Tolerance.EqualPoint) || !Guard.IsFinite(c.Input.Number))
                    {
                        c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                        continue;
                    }

                    corners = Round(c.Input);

                    if (corners == null)
                    {
                        c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                        yield break;
                    }

                    break;
                }
            }
            else
            {
                yield break;
            }

            c.Apply(null, s => s.Append(c.Space, OfPlineType(c, PolygonOf(c, corners, elevation))));
        }

        /// <summary>The corners of a polygon on an edge given, counter-clockwise from it, each side the last turned by a sides' share of a turn.</summary>
        private static GeoPoint2[] OnEdge(GeoPoint2 first, GeoPoint2 second, int sides)
        {
            var corners = new GeoPoint2[sides];
            double step = 2.0 * Math.PI / sides;
            GeoVector2 side = second - first;
            corners[0] = first;

            for (int i = 1; i < sides; i++)
            {
                corners[i] = corners[i - 1] + side;
                side = new GeoVector2(
                    side.X * Math.Cos(step) - side.Y * Math.Sin(step),
                    side.X * Math.Sin(step) + side.Y * Math.Cos(step)
                );
            }

            return corners;
        }

        /// <summary>The closed polyline of a polygon's corners, as POLYGON makes and previews it.</summary>
        private static DxfPolyline PolygonOf(CadCommandContext c, GeoPoint2[] corners, double elevation)
        {
            var polygon = new DxfPolyline();

            for (int i = 0; i < corners.Length; i++)
            {
                polygon.AddVertexAt(i, corners[i], 0.0, 0.0, 0.0);
            }

            polygon.Closed = true;

            if (elevation != 0.0)
            {
                polygon.Elevation = elevation;
            }

            if (c.Database.Plinegen)
            {
                polygon.Plinegen = true;
            }

            return Current(c, polygon);
        }

        private const string DonutInsideKey = "donut.inside";
        private const string DonutOutsideKey = "donut.outside";

        /// <summary>DONUT: the two diameters (DONUTID/DONUTOD, AutoCAD's 0.5 and 1 until changed, swapped if inside exceeds outside), then a donut at each centre given until Enter.</summary>
        private static IEnumerable<CadPrompt> Donut(CadCommandContext c)
        {
            double inside = c.Remembered(DonutInsideKey, 0.5);
            double outside = c.Remembered(DonutOutsideKey, 1.0);

            // The inside may be nought and the outside may not; below nought either is refused and asked again, as AutoCAD
            // 2021 asks them ("Value must be positive." and "Value must be positive and nonzero.").
            while (true)
            {
                yield return CadPrompt.ForDistance(
                    CadTexts.Get("cmd.construction.specify-inside-diameter-of-donut"),
                    null,
                    null,
                    Length(c, inside)
                );

                if (c.Input.Kind != CadInputKind.Number || c.Input.Number >= 0.0)
                {
                    break;
                }

                c.Write(CadTexts.Get("cmd.common.value-positive"));
            }

            if (c.Input.Kind == CadInputKind.Number)
            {
                inside = c.Input.Number;
            }
            else if (!c.Input.IsNone)
            {
                yield break;
            }

            do
            {
                yield return CadPrompt.ForDistance(
                    CadTexts.Get("cmd.construction.specify-outside-diameter-of-donut"),
                    null,
                    null,
                    Length(c, outside)
                );
            } while (NotPositive(c));

            if (c.Input.Kind == CadInputKind.Number)
            {
                outside = c.Input.Number;
            }
            else if (!c.Input.IsNone)
            {
                yield break;
            }

            if (Math.Max(inside, outside) <= c.Session.Tolerance.EqualPoint)
            {
                c.Write(CadTexts.Get("cmd.construction.invalid-the-donut-has-no-size"));
                yield break;
            }

            if (inside > outside)
            {
                double swap = inside;
                inside = outside;
                outside = swap;
            }

            c.Remember(DonutInsideKey, inside);
            c.Remember(DonutOutsideKey, outside);

            // The ring's middle circle, drawn as two half circles as wide as the ring; an inside of nought fills it.
            double radius = inside / 4.0 + outside / 4.0;
            double width = Math.Abs(outside / 2.0 - inside / 2.0);

            if (!Guard.IsFinite(radius) || !Guard.IsFinite(width))
            {
                c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                yield break;
            }

            // The donut about a centre, as it is dragged at the cursor and made.
            DxfPolyline Make(GeoPoint2 center, double elevation)
            {
                double left = center.X - radius;
                double right = center.X + radius;

                if (!Guard.IsFinite(left) || !Guard.IsFinite(right) || !Guard.IsFinite(center.Y))
                {
                    return null;
                }

                var donut = new DxfPolyline();
                donut.AddVertexAt(0, new GeoPoint2(left, center.Y), 1.0, 0.0, 0.0);
                donut.AddVertexAt(1, new GeoPoint2(right, center.Y), 1.0, 0.0, 0.0);
                donut.Closed = true;
                donut.ConstantWidth = width;

                if (elevation != 0.0)
                {
                    donut.Elevation = elevation;
                }

                if (c.Database.Plinegen)
                {
                    donut.Plinegen = true;
                }

                return Current(c, donut);
            }

            while (true)
            {
                yield return CadPrompt
                    .ForPoint(CadTexts.Prompt("cmd.construction.specify-center-of-donut-or", null, "<exit>"))
                    .Previewing(CadPreview.MakingOne(c, input => Make(input.Point, PointElevation(c, input))));

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 at = c.Input.Point;
                double elevation = PointElevation(c);
                DxfPolyline made = Make(at, elevation);

                if (made == null)
                {
                    c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                    continue;
                }

                c.Apply(null, s => s.Append(c.Space, OfPlineType(c, made)));
            }
        }

        /// <summary>Whether a length was typed, in the drawing's units (1'6" in architectural ones), rather than a point picked or typed.</summary>
        private static bool TypedLength(CadInput input, int lunits) =>
            input.Text != null && CadUnits.TryLength(input.Text, lunits, out _);
    }
}
